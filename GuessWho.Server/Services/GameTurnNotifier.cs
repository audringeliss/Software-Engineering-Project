using GuessWho.Server.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace GuessWho.Server.Services;

public sealed class GameTurnNotifier : IGameTurnNotifier
{
    private readonly IHubContext<GameHub> _hubContext;

    public GameTurnNotifier(IHubContext<GameHub> hubContext)
    {
        _hubContext = hubContext;
    }

    public Task BroadcastAsync(GameRoom room, string? timedOutRole = null, CancellationToken cancellationToken = default)
    {
        room.SyncLegacySeatFields();
        var orderedPlayers = room.GetOrderedPlayers();
        var currentTurnPlayer = room.GetPlayerById(room.CurrentTurnPlayerId)
            ?? room.GetPlayerByRole(room.CurrentTurnRole);

        return _hubContext.Clients.Group(room.Code).SendAsync(
            "TurnStateChanged",
            new
            {
                RoomCode = room.Code,
                GameMode = room.GameMode,
                TargetPlayerCount = room.TargetPlayerCount,
                PlayersCount = orderedPlayers.Count,
                TeamAScore = room.IsTeamGuessWho ? room.GetTeamScore("teamA") : (double?)null,
                TeamBScore = room.IsTeamGuessWho ? room.GetTeamScore("teamB") : (double?)null,
                Status = room.Status,
                RoundNumber = room.RoundNumber,
                Category = room.Category,
                ProposedCategory = room.ProposedCategory,
                ProposedCategoryByRole = room.ProposedCategoryByRole,
                CurrentTurnRole = room.CurrentTurnRole,
                CurrentTurnPlayerId = room.CurrentTurnPlayerId,
                CurrentTurnPlayerName = currentTurnPlayer?.Name,
                TurnDeadlineAt = room.TurnDeadlineAt,
                TimedOutRole = timedOutRole,
                PendingQuestion = room.PendingQuestion,
                PendingQuestionAskedByRole = room.PendingQuestionAskedByRole,
                PendingQuestionAskedByPlayerId = room.PendingQuestionAskedByPlayerId,
                PendingQuestionTargetPlayerId = room.PendingQuestionTargetPlayerId,
                PendingQuestionTargetPlayerIds = room.PendingQuestionTargetPlayerIds.ToList(),
                PendingQuestionAnsweredPlayerIds = room.PendingQuestionAnsweredPlayerIds.ToList(),
                PendingQuestionAnswers = room.PendingQuestionAnswers.ToList(),
                WinnerRole = room.WinnerRole,
                WinnerPlayerId = room.WinnerPlayerId,
                Players = orderedPlayers.Select(p =>
                {
                    var pTeamKey = room.IsTeamGuessWho ? GameRoom.GetTeamKeyForSeat(p.SeatIndex) : null;
                    return new
                    {
                        p.PlayerId,
                        p.Name,
                        p.Role,
                        p.SeatIndex,
                        p.IsHost,
                        TeamKey = pTeamKey,
                        TeamName = room.IsTeamGuessWho ? GameRoom.GetTeamNameForKey(pTeamKey) : null,
                        TeamScore = room.IsTeamGuessWho ? room.GetTeamScore(pTeamKey) : p.Score,
                        p.Score,
                        BonusPoints = room.GetBonusPoints(p.PlayerId),
                        HasSelectedTarget = !string.IsNullOrWhiteSpace(p.TargetCardId),
                        OpenCardsCount = Math.Max(0, room.Board.Count - p.FlippedCardIds.Count),
                        GuessedTargetPlayerIds = p.GuessedTargetPlayerIds.ToList(),
                        IsCurrentTurn = string.Equals(room.CurrentTurnPlayerId, p.PlayerId, StringComparison.OrdinalIgnoreCase)
                    };
                }).ToList()
            },
            cancellationToken);
    }
}
