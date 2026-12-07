using Microsoft.AspNetCore.Mvc;
using System.Text.Json.Serialization;
using GuessWho.Server.Models;
using GuessWho.Server.Services;
using GuessWho.Server.Exceptions;

namespace GuessWho.Server.Controllers;

[ApiController]
[Route("api/rooms")]
public class RoomsController : ControllerBase
{
    private const int SamplingThreshold = 25;
    private const int DefaultSampledBoardSize = 25;
    private const int MinSampledBoardSize = 5;

    private readonly GameRoomStore _roomStore;
    private readonly CardDataLoader _cardLoader;
    private readonly RoomActionExecutor<GameRoom> _executor;
    private readonly GameTurnNotifier _turnNotifier;

    public RoomsController(
        GameRoomStore roomStore,
        CardDataLoader cardLoader,
        RoomActionExecutor<GameRoom> executor,
        GameTurnNotifier turnNotifier)
    {
        _roomStore = roomStore;
        _cardLoader = cardLoader;
        _executor = executor;
        _turnNotifier = turnNotifier;
    }

    [HttpPost]
    public IActionResult CreateRoom([FromBody] CreateRoomRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.PlayerName))
        {
            return BadRequest("Player name is required.");
        }

        var room = _roomStore.Create(request.PlayerName, request.MaxPlayers, request.GameMode);
        var role = GameRoomStore.GetRole(room, room.CreatorId);

        return Ok(new RoomMembershipResponse(room.Code, room.CreatorId, role ?? string.Empty));
    }

    [HttpPost("join")]
    [HttpPost("{code}/join")]
    public IActionResult JoinRoom(string? code, [FromBody] JoinRoomRequest request)
    {
        string targetCode = !string.IsNullOrWhiteSpace(code)
            ? code
            : (!string.IsNullOrWhiteSpace(request.Code) ? request.Code : request.RoomCode);

        if (string.IsNullOrWhiteSpace(targetCode))
        {
            throw new RoomNotFoundException(string.Empty);
        }

        _ = _roomStore.Find(targetCode)
            ?? throw new RoomNotFoundException(targetCode);

        string? joinerId = null;

        var room = _roomStore.ExecuteAtomic(targetCode, baseRoom =>
        {
            if (baseRoom == null) return null;
            joinerId = _roomStore.Join(baseRoom, request.PlayerName);
            if (joinerId == null) return null;
            return baseRoom;
        });

        if (room == null || joinerId == null)
        {
            throw new RoomFullException(targetCode);
        }

        var role = GameRoomStore.GetRole(room, joinerId);
        return Ok(new RoomMembershipResponse(targetCode, joinerId, role ?? string.Empty));
    }

    [HttpPost("{code}/start")]
    public IActionResult StartRoomMatch(string code, [FromBody] StartRoomRequest request) =>
        _executor.ExecuteForPlayer<object>(
            code,
            request.PlayerId,
            (room, role) =>
            {
                if (!_roomStore.StartMatchEarly(room, request.PlayerId))
                {
                    return null;
                }

                return BuildRoomStateResponse(room, role, request.PlayerId);
            },
            errorMessage: "Only the room host can start once at least 2 players have joined.",
            returnBadRequestOnNull: true);

    [HttpGet("{code}/state")]
    public IActionResult GetRoomState(string code, [FromQuery] string playerId)
    {
        var room = _roomStore.Find(code);
        if (room == null)
        {
            return NotFound("Room not found.");
        }

        var role = GameRoomStore.GetRole(room, playerId);
        if (role == null)
        {
            return Unauthorized("Invalid player.");
        }

        return Ok(BuildRoomStateResponse(room, role, playerId));
    }

    [HttpGet("{code}/chat")]
    public IActionResult GetRoomChat(string code, [FromQuery] string playerId)
    {
        var room = _roomStore.Find(code);
        if (room == null)
        {
            return NotFound("Room not found.");
        }

        var role = GameRoomStore.GetRole(room, playerId);
        if (role == null)
        {
            return Unauthorized("Invalid player.");
        }

        lock (room.ChatMessages)
        {
            return Ok(room.ChatMessages.TakeLast(100).ToList());
        }
    }

    [HttpPost("{code}/chat")]
    public IActionResult PostRoomChat(string code, [FromBody] SendRoomChatRequest request) =>
        _executor.ExecuteForPlayer<object>(
            code,
            request.PlayerId,
            (room, role) =>
            {
                var text = request.Text?.Trim();
                if (string.IsNullOrWhiteSpace(text))
                {
                    return null;
                }

                var sender = room.GetPlayerById(request.PlayerId) ?? room.GetPlayerByRole(role);
                string senderName = !string.IsNullOrWhiteSpace(sender?.Name)
                    ? sender!.Name
                    : (role == "creator"
                        ? (string.IsNullOrWhiteSpace(room.CreatorName) ? "Player 1" : room.CreatorName)
                        : (string.IsNullOrWhiteSpace(room.JoinerName) ? "Player 2" : room.JoinerName));

                var message = new RoomChatMessage(
                    Id: Guid.NewGuid().ToString("N"),
                    SenderName: senderName,
                    SenderRole: role,
                    Text: text.Length > 300 ? text[..300] : text,
                    CreatedAt: DateTime.UtcNow);

                lock (room.ChatMessages)
                {
                    room.ChatMessages.Add(message);
                }

                return message;
            },
            errorMessage: "Message cannot be empty.",
            returnBadRequestOnNull: true);

    [HttpPost("{code}/category/propose")]
    public IActionResult ProposeCategory(string code, [FromBody] ProposeCategoryRequest request) =>
        _executor.ExecuteForPlayer<object>(code, request.PlayerId, (room, role) =>
        {
            room.ProposedCategory = request.Category;
            room.ProposedBoardSize = NormalizeProposedBoardSize(request.BoardSize);
            room.ProposedCategoryByRole = role;
            room.Status = "CategoryProposed";

            return BuildRoomStateResponse(room, role, request.PlayerId);
        });

    [HttpPost("{code}/category/respond")]
    public async Task<IActionResult> RespondCategory(string code, [FromBody] RespondCategoryRequest request)
    {
        List<Card>? categoryCards = null;
        if (request.Accept)
        {
            var tempRoom = _roomStore.Find(code);
            if (tempRoom?.ProposedCategory != null)
            {
                var rawCards = await _cardLoader.GetCategoryCardsAsync(tempRoom.ProposedCategory);
                categoryCards = rawCards.Select(c => new Card
                {
                    Id = c.Id,
                    Name = c.Name,
                    Category = c.Category,
                    ImageUrl = c.ImageUrl,
                    Attributes = c.Attributes
                }).ToList();
            }
        }

        return _executor.ExecuteForPlayer<object>(code, request.PlayerId, (room, role) =>
        {
            if (request.Accept && room.ProposedCategory != null && categoryCards != null)
            {
                int? effectiveBoardSize = ResolveEffectiveBoardSize(room.ProposedBoardSize, categoryCards.Count);
                room.Category = room.ProposedCategory;
                room.Status = "SelectingTarget";
                BoardLayoutHelper.ApplyDeterministicBoard(
                    room,
                    room.ProposedCategory,
                    categoryCards,
                    effectiveBoardSize);
                room.ProposedCategory = null;
                room.ProposedBoardSize = null;
                room.ProposedCategoryByRole = null;
            }
            else
            {
                room.ProposedCategory = null;
                room.ProposedBoardSize = null;
                room.ProposedCategoryByRole = null;
                room.Status = "WaitingForCategory";
            }

            return BuildRoomStateResponse(room, role, request.PlayerId);
        });
    }

    private static int? NormalizeProposedBoardSize(int? requestedSize)
    {
        if (requestedSize is null or <= 0)
        {
            return null;
        }

        return Math.Clamp(requestedSize.Value, MinSampledBoardSize, 500);
    }

    private static int? ResolveEffectiveBoardSize(int? requestedSize, int totalAvailableCards)
    {
        if (totalAvailableCards <= 0)
        {
            return null;
        }

        if (totalAvailableCards <= SamplingThreshold)
        {
            return totalAvailableCards;
        }

        int desired = requestedSize ?? DefaultSampledBoardSize;
        int minAllowed = Math.Min(MinSampledBoardSize, totalAvailableCards);
        return Math.Clamp(desired, minAllowed, totalAvailableCards);
    }

    [HttpPost("{code}/select-target")]
    public async Task<IActionResult> SelectTarget(string code, [FromBody] SelectTargetRequest request)
    {
        var result = _executor.ExecuteForPlayer<object>(code, request.PlayerId, (room, role) =>
        {
            var seat = room.GetPlayerById(request.PlayerId) ?? room.GetPlayerByRole(role);
            if (seat != null)
            {
                seat.TargetCardId = request.TargetId;
            }

            if (seat?.SeatIndex == 0 || role == "creator")
            {
                room.CreatorTargetCardId = request.TargetId;
            }
            if (seat?.SeatIndex == 1 || role == "joiner")
            {
                room.JoinerTargetCardId = request.TargetId;
            }

            room.SyncLegacySeatFields();

            if (room.AllPlayersSelectedTargets() && room.Status != "Playing")
            {
                var firstPlayerId = room.GetOrderedPlayers().FirstOrDefault()?.PlayerId ?? room.CreatorId;
                room.Status = "Playing";
                room.SetCurrentTurnPlayer(firstPlayerId);
                room.TurnDeadlineAt = DateTime.UtcNow.AddSeconds(GameRoom.TurnDurationSeconds);
            }

            return BuildRoomStateResponse(room, role, request.PlayerId);
        });

        return await BroadcastTurnStateAfterAsync(code, result);
    }

    [HttpPost("{code}/questions")]
    public async Task<IActionResult> SubmitQuestion(string code, [FromBody] QuestionRequest request)
    {
        var result = _executor.ExecuteForPlayer<object>(
            code,
            request.PlayerId,
            (room, role) =>
            {
                var now = DateTime.UtcNow;
                var actor = room.GetPlayerById(request.PlayerId) ?? room.GetPlayerByRole(role);
                var currentTurnPlayerId = room.CurrentTurnPlayerId ?? room.GetPlayerByRole(room.CurrentTurnRole)?.PlayerId;

                if (actor is null ||
                    room.Status != "Playing" ||
                    !string.Equals(currentTurnPlayerId, actor.PlayerId, StringComparison.OrdinalIgnoreCase) ||
                    !string.IsNullOrWhiteSpace(room.PendingQuestion) ||
                    room.TurnDeadlineAt is not DateTime deadline ||
                    deadline <= now)
                {
                    return null;
                }

                var opponents = room.GetOrderedPlayers()
                    .Where(p => !string.Equals(p.PlayerId, actor.PlayerId, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                var targetPlayer = !string.IsNullOrWhiteSpace(request.TargetPlayerId)
                    ? opponents.FirstOrDefault(p => string.Equals(p.PlayerId, request.TargetPlayerId, StringComparison.OrdinalIgnoreCase))
                    : opponents.FirstOrDefault();

                if (targetPlayer is null)
                {
                    return null;
                }

                room.PendingQuestion = request.QuestionText;
                room.PendingQuestionAskedByRole = actor.Role;
                room.PendingQuestionAskedByPlayerId = actor.PlayerId;
                room.PendingQuestionTargetPlayerId = targetPlayer.PlayerId;
                room.TurnDeadlineAt = now.AddSeconds(GameRoom.TurnDurationSeconds);
                room.LastWrongGuessId = null;
                room.LastWrongGuessByRole = null;
                room.LastWrongGuessByPlayerId = null;
                room.LastWrongGuessTargetPlayerId = null;
                room.LastWrongGuessCardId = null;
                room.LastWrongGuessCardName = null;
                room.LastWrongGuessCardImageUrl = null;

                return BuildRoomStateResponse(room, role, request.PlayerId);
            },
            errorMessage: "You can only ask a question on your active turn before its deadline.",
            returnBadRequestOnNull: true);

        return await BroadcastTurnStateAfterAsync(code, result);
    }

    [HttpPost("{code}/answers")]
    public async Task<IActionResult> SubmitAnswer(string code, [FromBody] AnswerRequest request)
    {
        var result = _executor.ExecuteForPlayer<object>(
            code,
            request.PlayerId,
            (room, role) =>
            {
                var now = DateTime.UtcNow;
                var responder = room.GetPlayerById(request.PlayerId) ?? room.GetPlayerByRole(role);
                var askerId = room.PendingQuestionAskedByPlayerId ?? room.GetPlayerByRole(room.PendingQuestionAskedByRole)?.PlayerId;
                var expectedResponderId = room.PendingQuestionTargetPlayerId
                    ?? room.GetOrderedPlayers().FirstOrDefault(p => !string.Equals(p.PlayerId, askerId, StringComparison.OrdinalIgnoreCase))?.PlayerId;

                if (responder is null ||
                    room.Status != "Playing" ||
                    string.IsNullOrWhiteSpace(room.PendingQuestion) ||
                    string.Equals(responder.PlayerId, askerId, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrWhiteSpace(expectedResponderId) &&
                     !string.Equals(responder.PlayerId, expectedResponderId, StringComparison.OrdinalIgnoreCase)) ||
                    room.TurnDeadlineAt is not DateTime deadline ||
                    deadline <= now)
                {
                    return null;
                }

                room.QuestionHistory.Add(new RoomQuestionHistoryResponse(
                    room.PendingQuestion,
                    request.IsTrue ? "True" : "False",
                    room.PendingQuestionAskedByRole ?? actorRoleOrDefault(room, askerId)
                ));

                var nextTurnId = room.GetNextTurnPlayerId(askerId ?? room.CurrentTurnPlayerId);
                room.PendingQuestion = null;
                room.PendingQuestionAskedByRole = null;
                room.PendingQuestionAskedByPlayerId = null;
                room.PendingQuestionTargetPlayerId = null;
                room.SetCurrentTurnPlayer(nextTurnId);
                room.TurnDeadlineAt = now.AddSeconds(GameRoom.TurnDurationSeconds);

                return BuildRoomStateResponse(room, role, request.PlayerId);
            },
            errorMessage: "There is no question for you to answer or its deadline has passed.",
            returnBadRequestOnNull: true);

        return await BroadcastTurnStateAfterAsync(code, result);
    }

    private static string actorRoleOrDefault(GameRoom room, string? playerId) =>
        room.GetPlayerById(playerId)?.Role ?? room.CurrentTurnRole;

    [HttpPost("{code}/guess")]
    public async Task<IActionResult> SubmitGuess(string code, [FromBody] GuessRequest request)
    {
        var result = _executor.ExecuteForPlayer<object>(
            code,
            request.PlayerId,
            (room, role) =>
            {
                var guesser = room.GetPlayerById(request.PlayerId) ?? room.GetPlayerByRole(role);
                var currentTurnPlayerId = room.CurrentTurnPlayerId ?? room.GetPlayerByRole(room.CurrentTurnRole)?.PlayerId;

                if (guesser is null ||
                    room.Status != "Playing" ||
                    !string.Equals(currentTurnPlayerId, guesser.PlayerId, StringComparison.OrdinalIgnoreCase) ||
                    !string.IsNullOrEmpty(room.PendingQuestion) ||
                    room.TurnDeadlineAt is not DateTime deadline ||
                    deadline <= DateTime.UtcNow)
                {
                    return null;
                }

                var opponents = room.GetOrderedPlayers()
                    .Where(p => !string.Equals(p.PlayerId, guesser.PlayerId, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                var targetOpponent = !string.IsNullOrWhiteSpace(request.TargetPlayerId)
                    ? opponents.FirstOrDefault(p => string.Equals(p.PlayerId, request.TargetPlayerId, StringComparison.OrdinalIgnoreCase))
                    : opponents.FirstOrDefault(p => !guesser.GuessedTargetPlayerIds.Contains(p.PlayerId))
                      ?? opponents.FirstOrDefault();

                if (targetOpponent is null || guesser.GuessedTargetPlayerIds.Contains(targetOpponent.PlayerId))
                {
                    return null;
                }

                bool isCorrect = !string.IsNullOrWhiteSpace(request.CardId) &&
                                 !string.IsNullOrWhiteSpace(targetOpponent.TargetCardId) &&
                                 request.CardId.Equals(targetOpponent.TargetCardId, StringComparison.OrdinalIgnoreCase);

                if (isCorrect)
                {
                    guesser.Score += 1;
                    guesser.GuessedTargetPlayerIds.Add(targetOpponent.PlayerId);
                    room.LastWrongGuessId = null;
                    room.LastWrongGuessByRole = null;
                    room.LastWrongGuessByPlayerId = null;
                    room.LastWrongGuessTargetPlayerId = null;
                    room.LastWrongGuessCardId = null;
                    room.LastWrongGuessCardName = null;
                    room.LastWrongGuessCardImageUrl = null;

                    var guessedAllOpponents = opponents.All(opp => guesser.GuessedTargetPlayerIds.Contains(opp.PlayerId));
                    if (guessedAllOpponents)
                    {
                        room.Status = "GameOver";
                        room.WinnerRole = guesser.Role;
                        room.WinnerPlayerId = guesser.PlayerId;
                        room.TurnDeadlineAt = null;
                    }
                    else
                    {
                        var nextTurnId = room.GetNextTurnPlayerId(guesser.PlayerId);
                        room.SetCurrentTurnPlayer(nextTurnId);
                        room.TurnDeadlineAt = DateTime.UtcNow.AddSeconds(GameRoom.TurnDurationSeconds);
                    }
                }
                else
                {
                    var guessedCard = !string.IsNullOrWhiteSpace(request.CardId)
                        ? room.Board.FirstOrDefault(c => string.Equals(c.Id, request.CardId, StringComparison.OrdinalIgnoreCase))
                        : null;

                    room.LastWrongGuessByRole = guesser.Role;
                    room.LastWrongGuessByPlayerId = guesser.PlayerId;
                    room.LastWrongGuessTargetPlayerId = targetOpponent.PlayerId;
                    room.LastWrongGuessCardId = guessedCard?.Id ?? request.CardId;
                    room.LastWrongGuessCardName = guessedCard?.Name ?? "that character";
                    room.LastWrongGuessCardImageUrl = guessedCard?.ImageUrl ?? string.Empty;
                    room.LastWrongGuessId = Guid.NewGuid().ToString("N");

                    var nextTurnId = room.GetNextTurnPlayerId(guesser.PlayerId);
                    room.SetCurrentTurnPlayer(nextTurnId);
                    room.TurnDeadlineAt = DateTime.UtcNow.AddSeconds(GameRoom.TurnDurationSeconds);
                }

                return BuildRoomStateResponse(room, role, request.PlayerId);
            },
            errorMessage: "You can only make a guess on your active turn before its deadline with no pending question.",
            returnBadRequestOnNull: true);

        return await BroadcastTurnStateAfterAsync(code, result);
    }

    [HttpPost("{code}/cards/flip")]
    public IActionResult FlipCard(string code, [FromBody] FlipCardRequest request) =>
        _executor.ExecuteForPlayer<object>(code, request.PlayerId, (room, role) =>
        {
            var seat = room.GetPlayerById(request.PlayerId) ?? room.GetPlayerByRole(role);
            if (seat != null)
            {
                if (seat.FlippedCardIds.Contains(request.CardId))
                    seat.FlippedCardIds.Remove(request.CardId);
                else
                    seat.FlippedCardIds.Add(request.CardId);
            }
            else if (role == "creator")
            {
                if (room.CreatorFlippedCardIds.Contains(request.CardId))
                    room.CreatorFlippedCardIds.Remove(request.CardId);
                else
                    room.CreatorFlippedCardIds.Add(request.CardId);
            }
            else
            {
                if (room.JoinerFlippedCardIds.Contains(request.CardId))
                    room.JoinerFlippedCardIds.Remove(request.CardId);
                else
                    room.JoinerFlippedCardIds.Add(request.CardId);
            }

            room.SyncLegacySeatFields();
            return BuildRoomStateResponse(room, role, request.PlayerId);
        });

    [HttpPost("{code}/reset")]
    public IActionResult ResetBoard(string code, [FromQuery] string playerId) =>
        _executor.ExecuteForPlayer<object>(code, playerId, (room, role) =>
        {
            var seat = room.GetPlayerById(playerId) ?? room.GetPlayerByRole(role);
            if (seat != null)
            {
                seat.FlippedCardIds.Clear();
            }
            else if (role == "creator")
            {
                room.CreatorFlippedCardIds.Clear();
            }
            else
            {
                room.JoinerFlippedCardIds.Clear();
            }

            room.SyncLegacySeatFields();
            return BuildRoomStateResponse(room, role, playerId);
        });

    [HttpPost("{code}/rematch")]
    public IActionResult RequestRematch(string code, [FromBody] RematchRequest request) =>
        _executor.ExecuteForPlayer<object>(
            code,
            request.PlayerId,
            (room, role) =>
            {
                if (room.Status != "GameOver")
                {
                    return null;
                }

                room.RequestRematch(request.PlayerId);
                return BuildRoomStateResponse(room, role, request.PlayerId);
            },
            errorMessage: "A rematch can only be requested after the match is over.",
            returnBadRequestOnNull: true);

    private static object BuildRoomStateResponse(GameRoom room, string role, string? viewerPlayerId = null)
    {
        room.SyncLegacySeatFields();
        var orderedPlayers = room.GetOrderedPlayers();
        var viewer = room.GetPlayerById(viewerPlayerId) ?? room.GetPlayerByRole(role) ?? orderedPlayers.FirstOrDefault();
        var effectiveRole = viewer?.Role ?? role;

        var flippedSet = viewer?.FlippedCardIds
            ?? (effectiveRole == "creator" ? room.CreatorFlippedCardIds : room.JoinerFlippedCardIds);

        var otherPlayers = orderedPlayers
            .Where(p => viewer is null || !string.Equals(p.PlayerId, viewer.PlayerId, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var primaryOpponent = otherPlayers.FirstOrDefault();
        var opponentFlippedSet = primaryOpponent?.FlippedCardIds
            ?? (effectiveRole == "creator" ? room.JoinerFlippedCardIds : room.CreatorFlippedCardIds);

        var boardWithFlipState = room.Board.Select(c => new
        {
            c.Id,
            c.Name,
            c.Category,
            c.ImageUrl,
            c.Attributes,
            IsFlipped = flippedSet.Contains(c.Id)
        }).ToList();

        string? myTargetId = viewer?.TargetCardId
            ?? (effectiveRole == "creator" ? room.CreatorTargetCardId : room.JoinerTargetCardId);

        var myTargetCard = !string.IsNullOrWhiteSpace(myTargetId)
            ? room.Board.FirstOrDefault(c => string.Equals(c.Id, myTargetId, StringComparison.OrdinalIgnoreCase))
            : null;

        var opponentTargets = otherPlayers
            .Where(opp => room.Status == "GameOver" || (viewer != null && viewer.GuessedTargetPlayerIds.Contains(opp.PlayerId)))
            .Where(opp => !string.IsNullOrWhiteSpace(opp.TargetCardId))
            .Select(opp => new
            {
                opp.PlayerId,
                opp.Name,
                opp.Role,
                opp.SeatIndex,
                TargetCard = room.Board.FirstOrDefault(c => string.Equals(c.Id, opp.TargetCardId, StringComparison.OrdinalIgnoreCase))
            })
            .ToList();

        var opponentTargetCard = opponentTargets.FirstOrDefault()?.TargetCard;
        var opponentGuessTargetCard = room.Status == "GameOver" ? myTargetCard : null;

        var winnerPlayer = room.GetPlayerById(room.WinnerPlayerId) ?? room.GetPlayerByRole(room.WinnerRole);
        string? winnerName = winnerPlayer?.Name
            ?? (room.WinnerRole == "creator"
                ? room.CreatorName
                : (room.WinnerRole == "joiner" ? room.JoinerName : null));

        var playersSummary = orderedPlayers.Select(p => new
        {
            p.PlayerId,
            p.Name,
            p.Role,
            p.SeatIndex,
            p.IsHost,
            p.Score,
            HasSelectedTarget = !string.IsNullOrWhiteSpace(p.TargetCardId),
            OpenCardsCount = Math.Max(0, room.Board.Count - p.FlippedCardIds.Count),
            GuessedTargetPlayerIds = p.GuessedTargetPlayerIds.ToList(),
            IsCurrentTurn = string.Equals(room.CurrentTurnPlayerId, p.PlayerId, StringComparison.OrdinalIgnoreCase)
        }).ToList();

        var seat0 = orderedPlayers.ElementAtOrDefault(0);
        var seat1 = orderedPlayers.ElementAtOrDefault(1);

        return new
        {
            room.Code,
            room.GameMode,
            room.TargetPlayerCount,
            PlayersCount = orderedPlayers.Count,
            Players = playersSummary,
            room.Status,
            room.RoundNumber,
            room.RematchCreatorAccepted,
            room.RematchJoinerAccepted,
            RematchAcceptedPlayerIds = room.RematchAcceptedPlayerIds.ToList(),
            CompletedGamesCount = room.CompletedGames.Count,
            room.Category,
            BoardSize = room.BoardSize ?? room.Board.Count,
            room.LayoutSeed,
            room.ProposedCategory,
            room.ProposedBoardSize,
            room.ProposedCategoryByRole,
            room.CurrentTurnRole,
            room.CurrentTurnPlayerId,
            room.TurnDeadlineAt,
            room.PendingQuestion,
            room.PendingQuestionAskedByRole,
            room.PendingQuestionAskedByPlayerId,
            room.PendingQuestionTargetPlayerId,
            room.WinnerRole,
            room.WinnerPlayerId,
            WinnerName = winnerName,
            CreatorName = room.CreatorName,
            JoinerName = room.JoinerName,
            Role = effectiveRole,
            PlayerId = viewer?.PlayerId ?? viewerPlayerId,
            MyScore = viewer?.Score ?? 0,
            HasSelectedTarget = myTargetId != null,
            BothTargetsSelected = room.AllPlayersSelectedTargets(),
            MyTargetCard = myTargetCard,
            OpponentTargetCard = opponentTargetCard,
            OpponentGuessTargetCard = opponentGuessTargetCard,
            RevealedOpponentTargets = opponentTargets,
            room.LastWrongGuessId,
            room.LastWrongGuessByRole,
            room.LastWrongGuessByPlayerId,
            room.LastWrongGuessTargetPlayerId,
            room.LastWrongGuessCardId,
            room.LastWrongGuessCardName,
            room.LastWrongGuessCardImageUrl,
            Board = boardWithFlipState,
            TotalCardsCount = room.Board.Count,
            CreatorOpenCardsCount = room.Board.Count - (seat0?.FlippedCardIds.Count ?? room.CreatorFlippedCardIds.Count),
            JoinerOpenCardsCount = room.Board.Count - (seat1?.FlippedCardIds.Count ?? room.JoinerFlippedCardIds.Count),
            OpponentFlippedCardIds = opponentFlippedSet,
            room.QuestionHistory
        };
    }

    private async Task<IActionResult> BroadcastTurnStateAfterAsync(string roomCode, IActionResult result)
    {
        if (result is OkObjectResult && _roomStore.Find(roomCode) is { } room)
        {
            await _turnNotifier.BroadcastAsync(room);
        }

        return result;
    }
}

public class CreateRoomRequest
{
    [JsonPropertyName("playerName")]
    public string PlayerName { get; set; } = string.Empty;

    [JsonPropertyName("maxPlayers")]
    public int MaxPlayers { get; set; } = GameRoom.MinPlayers;

    [JsonPropertyName("gameMode")]
    public string GameMode { get; set; } = "EveryoneVsEveryone";
}

public class StartRoomRequest
{
    [JsonPropertyName("playerId")]
    public string PlayerId { get; set; } = string.Empty;
}

public class JoinRoomRequest
{
    [JsonPropertyName("code")]
    public string Code { get; set; } = string.Empty;

    [JsonPropertyName("roomCode")]
    public string RoomCode
    {
        get => Code;
        set => Code = value;
    }

    [JsonPropertyName("playerName")]
    public string PlayerName { get; set; } = string.Empty;
}

public class ProposeCategoryRequest
{
    [JsonPropertyName("playerId")]
    public string PlayerId { get; set; } = string.Empty;

    [JsonPropertyName("category")]
    public string Category { get; set; } = string.Empty;

    [JsonPropertyName("boardSize")]
    public int? BoardSize { get; set; }
}

public class RespondCategoryRequest
{
    [JsonPropertyName("playerId")]
    public string PlayerId { get; set; } = string.Empty;

    [JsonPropertyName("accept")]
    public bool Accept { get; set; }
}

public class SelectTargetRequest
{
    [JsonPropertyName("playerId")]
    public string PlayerId { get; set; } = string.Empty;

    [JsonPropertyName("category")]
    public string Category { get; set; } = string.Empty;

    [JsonPropertyName("targetId")]
    public string TargetId { get; set; } = string.Empty;
}

public class QuestionRequest
{
    [JsonPropertyName("playerId")]
    public string PlayerId { get; set; } = string.Empty;

    [JsonPropertyName("questionText")]
    public string QuestionText { get; set; } = string.Empty;

    [JsonPropertyName("targetPlayerId")]
    public string? TargetPlayerId { get; set; }
}

public class AnswerRequest
{
    [JsonPropertyName("playerId")]
    public string PlayerId { get; set; } = string.Empty;

    [JsonPropertyName("isTrue")]
    public bool IsTrue { get; set; }
}

public class GuessRequest
{
    [JsonPropertyName("playerId")]
    public string PlayerId { get; set; } = string.Empty;

    [JsonPropertyName("cardId")]
    public string CardId { get; set; } = string.Empty;

    [JsonPropertyName("targetPlayerId")]
    public string? TargetPlayerId { get; set; }
}

public class FlipCardRequest
{
    [JsonPropertyName("playerId")]
    public string PlayerId { get; set; } = string.Empty;

    [JsonPropertyName("cardId")]
    public string CardId { get; set; } = string.Empty;
}

public class SendRoomChatRequest
{
    [JsonPropertyName("playerId")]
    public string PlayerId { get; set; } = string.Empty;

    [JsonPropertyName("text")]
    public string Text { get; set; } = string.Empty;
}

public class RoomMembershipResponse
{
    public RoomMembershipResponse() { }

    public RoomMembershipResponse(string roomCode, string playerId, string role)
    {
        RoomCode = roomCode;
        PlayerId = playerId;
        Role = role;
    }

    [JsonPropertyName("roomCode")]
    public string RoomCode { get; set; } = string.Empty;

    [JsonPropertyName("playerId")]
    public string PlayerId { get; set; } = string.Empty;

    [JsonPropertyName("role")]
    public string Role { get; set; } = string.Empty;
}