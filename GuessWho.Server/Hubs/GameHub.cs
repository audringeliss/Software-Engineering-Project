using GuessWho.Server.Models;
using GuessWho.Server.Services;
using Microsoft.AspNetCore.SignalR;

namespace GuessWho.Server.Hubs;

public class GameHub : Hub
{
    private const int MaxRoomMessageLength = 500;
    private readonly GameRoomStore _roomStore;
    private readonly GameTurnNotifier _turnNotifier;
    private readonly GuessWhoMetrics _metrics;
    private readonly ILogger<GameHub> _logger;

    public GameHub(
        GameRoomStore roomStore,
        GameTurnNotifier turnNotifier,
        GuessWhoMetrics metrics,
        ILogger<GameHub> logger)
    {
        _roomStore = roomStore;
        _turnNotifier = turnNotifier;
        _metrics = metrics;
        _logger = logger;
    }

    public override Task OnConnectedAsync()
    {
        _roomStore.ConnectionOpened(Context.ConnectionId);
        return base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        _roomStore.ConnectionClosed(Context.ConnectionId);
        return base.OnDisconnectedAsync(exception);
    }

    public async Task JoinRoom(string roomCode, string playerId)
    {
        var room = GetRoomForPlayer(roomCode, playerId);
        if (!_roomStore.ConnectPlayer(room.Code, playerId, Context.ConnectionId))
        {
            throw new HubException("This connection cannot rejoin the room.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, room.Code);

        if (room.IsTeamGuessWho)
        {
            var teamKey = room.GetTeamKeyForPlayerId(playerId);
            if (!string.IsNullOrWhiteSpace(teamKey))
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, $"{room.Code}:{teamKey}");
            }
        }

        await _turnNotifier.BroadcastAsync(room);
    }

    public async Task SendRoomMessage(string roomCode, string playerId, string text, string scope = "all")
    {
        var room = GetRoomForPlayer(roomCode, playerId);
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new HubException("Message cannot be empty.");
        }

        var message = text.Trim();
        if (message.Length > MaxRoomMessageLength)
        {
            throw new HubException($"Message cannot exceed {MaxRoomMessageLength} characters.");
        }

        var sender = room.GetPlayerById(playerId)
            ?? throw new HubException("You are not a member of this room.");

        var isTeamScope = room.IsTeamGuessWho &&
                          string.Equals(scope, "team", StringComparison.OrdinalIgnoreCase);
        var teamKey = room.IsTeamGuessWho ? GameRoom.GetTeamKeyForSeat(sender.SeatIndex) : null;
        var targetGroup = isTeamScope && !string.IsNullOrWhiteSpace(teamKey)
            ? $"{room.Code}:{teamKey}"
            : room.Code;

        await Clients.Group(targetGroup).SendAsync("RoomMessage", new
        {
            SenderName = sender.Name,
            SenderRole = sender.Role,
            Scope = isTeamScope ? "team" : "all",
            TeamKey = teamKey,
            Text = message,
            SentAt = DateTime.UtcNow
        });
    }

    public async Task SubmitGuess(string roomCode, string playerId, string cardId, string? targetPlayerId = null)
    {
        var room = GetRoomForPlayer(roomCode, playerId);

        var updatedRoom = _roomStore.ExecuteAtomic(room.Code, r =>
        {
            var guesser = r.GetPlayerById(playerId);
            if (guesser is null ||
                r.Status != "Playing" ||
                !string.Equals(r.CurrentTurnPlayerId, guesser.PlayerId, StringComparison.OrdinalIgnoreCase) ||
                !string.IsNullOrEmpty(r.PendingQuestion) ||
                r.TurnDeadlineAt is not DateTime deadline ||
                deadline <= DateTime.UtcNow)
            {
                return null;
            }

            var opponents = r.GetRivals(guesser);
            var guesserTeam = r.IsTeamGuessWho ? r.GetTeamKeyForPlayer(guesser) : null;
            var teamGuessedIds = r.IsTeamGuessWho
                ? r.GetOrderedPlayers()
                    .Where(p => string.Equals(r.GetTeamKeyForPlayer(p), guesserTeam, StringComparison.OrdinalIgnoreCase))
                    .SelectMany(p => p.GuessedTargetPlayerIds)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase)
                : guesser.GuessedTargetPlayerIds;

            var targetOpponent = !string.IsNullOrWhiteSpace(targetPlayerId)
                ? opponents.FirstOrDefault(p => string.Equals(p.PlayerId, targetPlayerId, StringComparison.OrdinalIgnoreCase))
                : opponents.FirstOrDefault(p => !teamGuessedIds.Contains(p.PlayerId));

            if (targetOpponent is null || teamGuessedIds.Contains(targetOpponent.PlayerId))
            {
                return null;
            }

            var guessedCard = r.Board.FirstOrDefault(c => string.Equals(c.Id, cardId, StringComparison.OrdinalIgnoreCase));
            bool isCorrect = guessedCard is not null &&
                             !string.IsNullOrWhiteSpace(targetOpponent.TargetCardId) &&
                             guessedCard.Id.Equals(targetOpponent.TargetCardId, StringComparison.OrdinalIgnoreCase);

            _metrics.GuessesSubmitted.Add(
                1,
                new KeyValuePair<string, object?>("mode", r.GameMode),
                new KeyValuePair<string, object?>("correct", isCorrect));

            if (isCorrect)
            {
                guesser.Score += 1;
                guesser.GuessedTargetPlayerIds.Add(targetOpponent.PlayerId);

                if (r.IsMysteryDetective)
                {
                    var questionsAskedByGuesser = r.QuestionHistory.Count(q =>
                        string.Equals(q.AskedByPlayerId, guesser.PlayerId, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(q.AskedByRole, guesser.Role, StringComparison.OrdinalIgnoreCase));

                    if (questionsAskedByGuesser <= GameRoom.MysteryDetectiveBonusQuestionThreshold)
                    {
                        guesser.Score += GameRoom.MysteryDetectiveBonusPoints;
                        r.AddBonusPoints(guesser.PlayerId, GameRoom.MysteryDetectiveBonusPoints);
                    }
                }

                r.LastWrongGuessId = null;
                r.LastWrongGuessByRole = null;
                r.LastWrongGuessByPlayerId = null;
                r.LastWrongGuessTargetPlayerId = null;
                r.LastWrongGuessCardId = null;
                r.LastWrongGuessCardName = null;
                r.LastWrongGuessCardImageUrl = null;

                bool shouldEndGame = r.IsMysteryDetective
                    ? r.AllPlayersGuessedAllOpponents()
                    : r.IsTeamGuessWho
                        ? r.HasTeamGuessedAllRivals(guesserTeam)
                        : opponents.All(opp => guesser.GuessedTargetPlayerIds.Contains(opp.PlayerId));

                if (shouldEndGame)
                {
                    var winner = r.IsMysteryDetective
                        ? (r.DetermineMysteryDetectiveWinner() ?? guesser)
                        : guesser;
                    r.Status = "GameOver";
                    r.WinnerRole = winner.Role;
                    r.WinnerPlayerId = winner.PlayerId;
                    r.TurnDeadlineAt = null;
                }
                else
                {
                    r.SetCurrentTurnPlayer(r.GetNextTurnPlayerId(guesser.PlayerId));
                    r.TurnDeadlineAt = DateTime.UtcNow.AddSeconds(GameRoom.TurnDurationSeconds);
                }
            }
            else
            {
                if (r.IsMysteryDetective)
                {
                    guesser.Score -= GameRoom.MysteryDetectiveWrongGuessPenalty;
                }

                r.LastWrongGuessByRole = guesser.Role;
                r.LastWrongGuessByPlayerId = guesser.PlayerId;
                r.LastWrongGuessTargetPlayerId = targetOpponent.PlayerId;
                r.LastWrongGuessCardId = guessedCard?.Id ?? cardId;
                r.LastWrongGuessCardName = guessedCard?.Name ?? "that character";
                r.LastWrongGuessCardImageUrl = guessedCard?.ImageUrl ?? string.Empty;
                r.LastWrongGuessId = Guid.NewGuid().ToString("N");

                r.SetCurrentTurnPlayer(r.GetNextTurnPlayerId(guesser.PlayerId));
                r.TurnDeadlineAt = DateTime.UtcNow.AddSeconds(GameRoom.TurnDurationSeconds);
            }

            return r;
        });

        if (updatedRoom is null)
        {
            await Clients.Caller.SendAsync("GuessResult", new
            {
                Success = false,
                Message = "Invalid guess or not your turn."
            });
            return;
        }

        _logger.LogInformation(
            "Hub guess processed in room {RoomCode} in mode {GameMode} (status: {Status})",
            updatedRoom.Code,
            updatedRoom.GameMode,
            updatedRoom.Status);

        await _turnNotifier.BroadcastAsync(updatedRoom);

        if (updatedRoom.Status == "GameOver")
        {
            var winner = updatedRoom.GetPlayerById(updatedRoom.WinnerPlayerId);
            var winningTeamKey = updatedRoom.IsTeamGuessWho ? updatedRoom.GetTeamKeyForPlayer(winner) : null;
            var winningCard = updatedRoom.Board.FirstOrDefault(c =>
                string.Equals(c.Id, cardId, StringComparison.OrdinalIgnoreCase));

            await Clients.Group(updatedRoom.Code).SendAsync("GameOver", new
            {
                WinnerPlayerId = updatedRoom.WinnerPlayerId,
                WinnerRole = updatedRoom.WinnerRole,
                WinningTeamKey = winningTeamKey,
                WinnerName = updatedRoom.IsTeamGuessWho && !string.IsNullOrWhiteSpace(winningTeamKey)
                    ? GameRoom.GetTeamNameForKey(winningTeamKey)
                    : winner?.Name,
                WinningCard = winningCard
            });
        }
    }

    private GameRoom GetRoomForPlayer(string roomCode, string playerId)
    {
        if (string.IsNullOrWhiteSpace(roomCode) || string.IsNullOrWhiteSpace(playerId))
        {
            throw new HubException("You are not a member of this room.");
        }

        var room = _roomStore.Find(roomCode);
        if (room is null || GameRoomStore.GetRole(room, playerId) is null)
        {
            throw new HubException("You are not a member of this room.");
        }

        return room;
    }
}
