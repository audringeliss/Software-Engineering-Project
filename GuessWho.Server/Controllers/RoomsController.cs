using System.Security.Claims;
using GuessWho.Server.Exceptions;
using GuessWho.Server.Models;
using GuessWho.Server.Services;
using Microsoft.AspNetCore.Mvc;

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
    private readonly IRoomStateBuilder _stateBuilder;
    private readonly GuessWhoMetrics _metrics;
    private readonly ILogger<RoomsController> _logger;

    public RoomsController(
        GameRoomStore roomStore,
        CardDataLoader cardLoader,
        RoomActionExecutor<GameRoom> executor,
        GameTurnNotifier turnNotifier,
        IRoomStateBuilder stateBuilder,
        GuessWhoMetrics metrics,
        ILogger<RoomsController> logger)
    {
        _roomStore = roomStore;
        _cardLoader = cardLoader;
        _executor = executor;
        _turnNotifier = turnNotifier;
        _stateBuilder = stateBuilder;
        _metrics = metrics;
        _logger = logger;
    }

    [HttpPost]
    public IActionResult CreateRoom([FromBody] CreateRoomRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.PlayerName))
        {
            return BadRequest("Player name is required.");
        }

        var room = _roomStore.Create(
            request.PlayerName,
            request.MaxPlayers,
            request.GameMode,
            GetAuthenticatedUserId());
        var role = GameRoomStore.GetRole(room, room.CreatorId);

        _metrics.RoomsCreated.Add(1, new KeyValuePair<string, object?>("mode", room.GameMode));
        _logger.LogInformation("Created room {RoomCode} in mode {GameMode}", room.Code, room.GameMode);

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
            joinerId = _roomStore.Join(baseRoom, request.PlayerName, GetAuthenticatedUserId());
            return joinerId == null ? null : baseRoom;
        });

        if (room == null || joinerId == null)
        {
            throw new RoomFullException(targetCode);
        }

        var role = GameRoomStore.GetRole(room, joinerId);
        return Ok(new RoomMembershipResponse(targetCode, joinerId, role ?? string.Empty));
    }

    [HttpPost("{code}/start")]
    public async Task<IActionResult> StartRoomMatch(string code, [FromBody] StartRoomRequest request)
    {
        var result = _executor.ExecuteForPlayer<object>(
            code,
            request.PlayerId,
            (room, role) =>
            {
                if (!_roomStore.StartMatchEarly(room, request.PlayerId))
                {
                    return null;
                }

                return _stateBuilder.Build(room, role, request.PlayerId);
            },
            errorMessage: "Only the room host can start once the required number of players has joined.",
            returnBadRequestOnNull: true);

        return await BroadcastTurnStateAfterAsync(code, result);
    }

    [HttpPost("{code}/switch-team")]
    public async Task<IActionResult> SwitchTeam(string code, [FromBody] SwitchTeamRequest request)
    {
        var result = _executor.ExecuteForPlayer<object>(
            code,
            request.PlayerId,
            (room, role) =>
            {
                if (!_roomStore.SwitchTeam(room, request.PlayerId))
                {
                    return null;
                }

                return _stateBuilder.Build(room, role, request.PlayerId);
            },
            errorMessage: "Unable to switch teams right now.",
            returnBadRequestOnNull: true);

        return await BroadcastTurnStateAfterAsync(code, result);
    }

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

        _roomStore.MarkPlayerSeen(room.Code, playerId, DateTime.UtcNow);
        return Ok(_stateBuilder.Build(room, role, playerId));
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

        var viewer = room.GetPlayerById(playerId) ?? room.GetPlayerByRole(role);
        var viewerTeam = room.IsTeamGuessWho ? room.GetTeamKeyForPlayer(viewer) : null;

        lock (room.ChatMessages)
        {
            var visible = room.ChatMessages
                .Where(m =>
                    !string.Equals(m.Scope, "team", StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrWhiteSpace(viewerTeam) &&
                     string.Equals(m.TeamKey, viewerTeam, StringComparison.OrdinalIgnoreCase)))
                .TakeLast(100)
                .ToList();

            return Ok(visible);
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

                var isTeamScope = room.IsTeamGuessWho &&
                                  string.Equals(request.Scope, "team", StringComparison.OrdinalIgnoreCase);
                var teamKey = room.IsTeamGuessWho ? room.GetTeamKeyForPlayer(sender) : null;

                var message = new RoomChatMessage(
                    Id: Guid.NewGuid().ToString("N"),
                    SenderName: senderName,
                    SenderRole: role,
                    Text: text.Length > 300 ? text[..300] : text,
                    CreatedAt: DateTime.UtcNow,
                    Scope: isTeamScope ? "team" : "all",
                    TeamKey: teamKey);

                lock (room.ChatMessages)
                {
                    room.ChatMessages.Add(message);
                }

                return message;
            },
            errorMessage: "Message cannot be empty.",
            returnBadRequestOnNull: true);

    [HttpPost("{code}/category/propose")]
    public async Task<IActionResult> ProposeCategory(string code, [FromBody] ProposeCategoryRequest request)
    {
        var result = _executor.ExecuteForPlayer<object>(code, request.PlayerId, (room, role) =>
        {
            if (string.IsNullOrWhiteSpace(request.Category))
            {
                return null;
            }

            if ((room.Status != "WaitingForCategory" && room.Status != "CategoryProposed") ||
                !string.IsNullOrWhiteSpace(room.Category) ||
                room.Board.Count > 0)
            {
                return null;
            }

            room.SyncLegacySeatFields();
            var proposer = room.GetPlayerById(request.PlayerId) ?? room.GetPlayerByRole(role);
            var proposerId = proposer?.PlayerId ?? request.PlayerId;

            room.ProposedCategory = request.Category.Trim();
            room.ProposedBoardSize = NormalizeProposedBoardSize(request.BoardSize);
            room.ProposedCategoryByRole = proposer?.Role ?? role;
            room.ProposedCategoryByPlayerId = proposerId;
            room.CategoryAcceptedPlayerIds.Clear();
            if (!string.IsNullOrWhiteSpace(proposerId))
            {
                room.CategoryAcceptedPlayerIds.Add(proposerId);
            }
            room.Status = "CategoryProposed";

            return _stateBuilder.Build(room, role, request.PlayerId);
        }, errorMessage: "Category cannot be proposed after a category is locked or outside category selection.", returnBadRequestOnNull: true);

        return await BroadcastTurnStateAfterAsync(code, result);
    }

    [HttpPost("{code}/category/respond")]
    public async Task<IActionResult> RespondCategory(string code, [FromBody] RespondCategoryRequest request)
    {
        List<Card>? categoryCards = null;
        if (request.Accept)
        {
            var tempRoom = _roomStore.Find(code);
            if (tempRoom?.Status == "CategoryProposed" &&
                string.IsNullOrWhiteSpace(tempRoom.Category) &&
                tempRoom.Board.Count == 0 &&
                !string.IsNullOrWhiteSpace(tempRoom.ProposedCategory))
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

        var result = _executor.ExecuteForPlayer<object>(code, request.PlayerId, (room, role) =>
        {
            room.SyncLegacySeatFields();

            if (room.Status != "CategoryProposed" ||
                !string.IsNullOrWhiteSpace(room.Category) ||
                room.Board.Count > 0 ||
                string.IsNullOrWhiteSpace(room.ProposedCategory))
            {
                return _stateBuilder.Build(room, role, request.PlayerId);
            }

            var responder = room.GetPlayerById(request.PlayerId) ?? room.GetPlayerByRole(role);
            if (responder is null)
            {
                return _stateBuilder.Build(room, role, request.PlayerId);
            }

            if (!request.Accept)
            {
                room.ProposedCategory = null;
                room.ProposedBoardSize = null;
                room.ProposedCategoryByRole = null;
                room.ProposedCategoryByPlayerId = null;
                room.CategoryAcceptedPlayerIds.Clear();
                room.Status = "WaitingForCategory";
                return _stateBuilder.Build(room, role, request.PlayerId);
            }

            room.CategoryAcceptedPlayerIds.Add(responder.PlayerId);

            if (room.AllPlayersAcceptedCategory() && categoryCards != null)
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
                room.ProposedCategoryByPlayerId = null;
                room.CategoryAcceptedPlayerIds.Clear();
            }

            return _stateBuilder.Build(room, role, request.PlayerId);
        });

        return await BroadcastTurnStateAfterAsync(code, result);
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
            if (!string.Equals(room.Status, "SelectingTarget", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var requestedTargetId = request.TargetId?.Trim();
            if (string.IsNullOrWhiteSpace(requestedTargetId))
            {
                return null;
            }

            var matchedCard = room.Board.FirstOrDefault(c =>
                string.Equals(c.Id?.Trim(), requestedTargetId, StringComparison.OrdinalIgnoreCase));
            if (matchedCard is null)
            {
                return null;
            }

            var orderedPlayers = room.GetOrderedPlayers();
            var seat = orderedPlayers.FirstOrDefault(p =>
                string.Equals(p.PlayerId, request.PlayerId, StringComparison.OrdinalIgnoreCase))
                ?? room.GetPlayerById(request.PlayerId)
                ?? room.GetPlayerByRole(role);

            if (seat is null)
            {
                return null;
            }

            seat.TargetCardId = matchedCard.Id;

            if (seat.SeatIndex == 0 || string.Equals(seat.Role, "creator", StringComparison.OrdinalIgnoreCase))
            {
                room.CreatorTargetCardId = matchedCard.Id;
            }
            if (seat.SeatIndex == 1 || string.Equals(seat.Role, "joiner", StringComparison.OrdinalIgnoreCase))
            {
                room.JoinerTargetCardId = matchedCard.Id;
            }

            room.SyncLegacySeatFields();

            var refreshedPlayers = room.GetOrderedPlayers();
            bool everyoneSelected = refreshedPlayers.Count >= 2 &&
                                    refreshedPlayers.All(p => !string.IsNullOrWhiteSpace(p.TargetCardId));

            if (everyoneSelected && !string.Equals(room.Status, "Playing", StringComparison.OrdinalIgnoreCase))
            {
                var firstPlayerId = refreshedPlayers.First().PlayerId;
                room.Status = "Playing";
                room.SetCurrentTurnPlayer(firstPlayerId);
                room.TurnDeadlineAt = DateTime.UtcNow.AddSeconds(GameRoom.TurnDurationSeconds);
            }

            return _stateBuilder.Build(room, role, request.PlayerId);
        }, errorMessage: "Invalid target card or phase.", returnBadRequestOnNull: true);

        return await BroadcastTurnStateAfterAsync(code, result);
    }

    [HttpPost("{code}/questions")]
    public async Task<IActionResult> SubmitQuestion(string code, [FromBody] AskRoomQuestionRequest request)
    {
        var result = _executor.ExecuteForPlayer<object>(
            code,
            request.PlayerId,
            (room, role) =>
            {
                var now = DateTime.UtcNow;
                var actor = room.GetPlayerById(request.PlayerId) ?? room.GetPlayerByRole(role);
                var currentTurnPlayerId = room.CurrentTurnPlayerId ?? room.GetPlayerByRole(room.CurrentTurnRole)?.PlayerId;
                var text = request.QuestionText?.Trim();

                if (actor is null ||
                    string.IsNullOrWhiteSpace(text) ||
                    room.Status != "Playing" ||
                    !string.Equals(currentTurnPlayerId, actor.PlayerId, StringComparison.OrdinalIgnoreCase) ||
                    !string.IsNullOrWhiteSpace(room.PendingQuestion) ||
                    room.TurnDeadlineAt is not DateTime deadline ||
                    deadline <= now)
                {
                    return null;
                }

                var opponents = room.GetRivals(actor);

                List<RoomPlayerSeat> targetPlayers;
                if (room.IsMysteryDetective)
                {
                    targetPlayers = opponents
                        .Where(p => !actor.GuessedTargetPlayerIds.Contains(p.PlayerId))
                        .ToList();
                }
                else
                {
                    var singleTarget = !string.IsNullOrWhiteSpace(request.TargetPlayerId)
                        ? opponents.FirstOrDefault(p => string.Equals(p.PlayerId, request.TargetPlayerId, StringComparison.OrdinalIgnoreCase))
                        : opponents.FirstOrDefault();

                    if (singleTarget is null)
                    {
                        return null;
                    }

                    targetPlayers = new List<RoomPlayerSeat> { singleTarget };
                }

                if (targetPlayers.Count == 0)
                {
                    return null;
                }

                room.ClearPendingQuestion();
                room.QuestionsAskedCount++;
                room.PendingQuestion = text;
                room.PendingQuestionAskedByRole = actor.Role;
                room.PendingQuestionAskedByPlayerId = actor.PlayerId;
                room.PendingQuestionTargetPlayerIds.AddRange(targetPlayers.Select(p => p.PlayerId));
                room.PendingQuestionTargetPlayerId = targetPlayers.Count == 1 ? targetPlayers[0].PlayerId : null;
                room.TurnDeadlineAt = now.AddSeconds(GameRoom.TurnDurationSeconds);
                room.LastWrongGuessId = null;
                room.LastWrongGuessByRole = null;
                room.LastWrongGuessByPlayerId = null;
                room.LastWrongGuessTargetPlayerId = null;
                room.LastWrongGuessCardId = null;
                room.LastWrongGuessCardName = null;
                room.LastWrongGuessCardImageUrl = null;

                return _stateBuilder.Build(room, role, request.PlayerId);
            },
            errorMessage: "You can only ask a question on your active turn before its deadline.",
            returnBadRequestOnNull: true);

        return await BroadcastTurnStateAfterAsync(code, result);
    }

    [HttpPost("{code}/answers")]
    public async Task<IActionResult> SubmitAnswer(string code, [FromBody] AnswerRoomQuestionRequest request)
    {
        var result = _executor.ExecuteForPlayer<object>(
            code,
            request.PlayerId,
            (room, role) =>
            {
                var now = DateTime.UtcNow;
                var responder = room.GetPlayerById(request.PlayerId) ?? room.GetPlayerByRole(role);
                var askerId = room.PendingQuestionAskedByPlayerId ?? room.GetPlayerByRole(room.PendingQuestionAskedByRole)?.PlayerId;
                var expectedTargets = room.GetEffectivePendingTargets();

                if (responder is null ||
                    room.Status != "Playing" ||
                    string.IsNullOrWhiteSpace(room.PendingQuestion) ||
                    string.Equals(responder.PlayerId, askerId, StringComparison.OrdinalIgnoreCase) ||
                    !expectedTargets.Contains(responder.PlayerId, StringComparer.OrdinalIgnoreCase) ||
                    room.PendingQuestionAnsweredPlayerIds.Contains(responder.PlayerId, StringComparer.OrdinalIgnoreCase) ||
                    room.TurnDeadlineAt is not DateTime deadline ||
                    deadline <= now)
                {
                    return null;
                }

                room.PendingQuestionAnsweredPlayerIds.Add(responder.PlayerId);
                room.PendingQuestionAnswers.Add(new RoomPollAnswerResponse(
                    PlayerId: responder.PlayerId,
                    PlayerName: responder.Name,
                    IsTrue: request.IsTrue));

                room.QuestionHistory.Add(new RoomQuestionHistoryResponse(
                    Question: room.PendingQuestion,
                    Answer: request.IsTrue ? "True" : "False",
                    AskedByRole: room.PendingQuestionAskedByRole ?? ActorRoleOrDefault(room, askerId),
                    AskedByPlayerId: askerId,
                    TargetPlayerId: responder.PlayerId,
                    TargetPlayerName: responder.Name));

                bool allAnswered = expectedTargets.All(targetId =>
                    room.PendingQuestionAnsweredPlayerIds.Contains(targetId, StringComparer.OrdinalIgnoreCase));

                if (allAnswered)
                {
                    var previousTurnId = room.CurrentTurnPlayerId;
                    var nextTurnId = room.GetNextTurnPlayerId(askerId ?? room.CurrentTurnPlayerId);
                    room.ClearPendingQuestion();
                    room.SetCurrentTurnPlayer(nextTurnId);

                    if (!string.Equals(previousTurnId, room.CurrentTurnPlayerId, StringComparison.OrdinalIgnoreCase))
                    {
                        room.TurnDeadlineAt = now.AddSeconds(GameRoom.TurnDurationSeconds);
                    }
                }

                return _stateBuilder.Build(room, role, request.PlayerId);
            },
            errorMessage: "There is no question for you to answer or its deadline has passed.",
            returnBadRequestOnNull: true);

        return await BroadcastTurnStateAfterAsync(code, result);
    }

    private static string ActorRoleOrDefault(GameRoom room, string? playerId) =>
        room.GetPlayerById(playerId)?.Role ?? room.CurrentTurnRole;

    [HttpPost("{code}/guess")]
    public async Task<IActionResult> SubmitGuess(string code, [FromBody] GuessRoomCardRequest request)
    {
        bool? guessOutcome = null;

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

                var opponents = room.GetRivals(guesser);
                var guesserTeam = room.IsTeamGuessWho ? room.GetTeamKeyForPlayer(guesser) : null;
                var teamGuessedIds = room.IsTeamGuessWho
                    ? room.GetOrderedPlayers()
                        .Where(p => string.Equals(room.GetTeamKeyForPlayer(p), guesserTeam, StringComparison.OrdinalIgnoreCase))
                        .SelectMany(p => p.GuessedTargetPlayerIds)
                        .ToHashSet(StringComparer.OrdinalIgnoreCase)
                    : guesser.GuessedTargetPlayerIds;

                RoomPlayerSeat? targetOpponent;
                if (!string.IsNullOrWhiteSpace(request.TargetPlayerId))
                {
                    targetOpponent = opponents.FirstOrDefault(p =>
                        string.Equals(p.PlayerId, request.TargetPlayerId, StringComparison.OrdinalIgnoreCase));
                    if (targetOpponent is null || teamGuessedIds.Contains(targetOpponent.PlayerId))
                    {
                        return null;
                    }
                }
                else
                {
                    targetOpponent = opponents.FirstOrDefault(p => !teamGuessedIds.Contains(p.PlayerId));
                    if (targetOpponent is null)
                    {
                        return null;
                    }
                }

                bool isCorrect = !string.IsNullOrWhiteSpace(request.CardId) &&
                                 !string.IsNullOrWhiteSpace(targetOpponent.TargetCardId) &&
                                 request.CardId.Equals(targetOpponent.TargetCardId, StringComparison.OrdinalIgnoreCase);

                guessOutcome = isCorrect;
                _metrics.GuessesSubmitted.Add(
                    1,
                    new KeyValuePair<string, object?>("mode", room.GameMode),
                    new KeyValuePair<string, object?>("correct", isCorrect));

                if (isCorrect)
                {
                    guesser.Score += 1;
                    guesser.GuessedTargetPlayerIds.Add(targetOpponent.PlayerId);

                    if (room.IsMysteryDetective)
                    {
                        var questionsAskedByGuesser = room.QuestionHistory.Count(q =>
                            string.Equals(q.AskedByPlayerId, guesser.PlayerId, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(q.AskedByRole, guesser.Role, StringComparison.OrdinalIgnoreCase));

                        if (questionsAskedByGuesser <= GameRoom.MysteryDetectiveBonusQuestionThreshold)
                        {
                            guesser.Score += GameRoom.MysteryDetectiveBonusPoints;
                            room.AddBonusPoints(guesser.PlayerId, GameRoom.MysteryDetectiveBonusPoints);
                        }
                    }

                    room.LastWrongGuessId = null;
                    room.LastWrongGuessByRole = null;
                    room.LastWrongGuessByPlayerId = null;
                    room.LastWrongGuessTargetPlayerId = null;
                    room.LastWrongGuessCardId = null;
                    room.LastWrongGuessCardName = null;
                    room.LastWrongGuessCardImageUrl = null;

                    bool shouldEndGame = room.IsMysteryDetective
                        ? room.AllPlayersGuessedAllOpponents()
                        : room.IsTeamGuessWho
                            ? room.HasTeamGuessedAllRivals(guesserTeam)
                            : opponents.All(opp => guesser.GuessedTargetPlayerIds.Contains(opp.PlayerId));

                    if (shouldEndGame)
                    {
                        var winner = room.IsMysteryDetective
                            ? (room.DetermineMysteryDetectiveWinner() ?? guesser)
                            : guesser;
                        room.Status = "GameOver";
                        room.WinnerRole = winner.Role;
                        room.WinnerPlayerId = winner.PlayerId;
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
                    if (room.IsMysteryDetective)
                    {
                        guesser.Score -= GameRoom.MysteryDetectiveWrongGuessPenalty;
                    }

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

                return _stateBuilder.Build(room, role, request.PlayerId);
            },
            errorMessage: "You can only make a guess on your active turn before its deadline with no pending question.",
            returnBadRequestOnNull: true);

        if (result is OkObjectResult && _roomStore.Find(code) is { } updatedRoom)
        {
            _logger.LogInformation(
                "Guess submitted in room {RoomCode} in mode {GameMode} (correct: {IsCorrect}, status: {Status})",
                updatedRoom.Code,
                updatedRoom.GameMode,
                guessOutcome ?? false,
                updatedRoom.Status);
        }

        return await BroadcastTurnStateAfterAsync(code, result);
    }

    [HttpPost("{code}/cards/flip")]
    public IActionResult FlipCard(string code, [FromBody] FlipRoomCardRequest request) =>
        _executor.ExecuteForPlayer<object>(code, request.PlayerId, (room, role) =>
        {
            var seat = room.GetPlayerById(request.PlayerId) ?? room.GetPlayerByRole(role);
            if (seat != null)
            {
                if (seat.FlippedCardIds.Contains(request.CardId))
                    seat.FlippedCardIds.Remove(request.CardId);
                else
                    seat.FlippedCardIds.Add(request.CardId);

                room.SyncTeamBoard(seat);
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
            return _stateBuilder.Build(room, role, request.PlayerId);
        });

    [HttpPost("{code}/reset")]
    public IActionResult ResetBoard(string code, [FromQuery] string playerId) =>
        _executor.ExecuteForPlayer<object>(code, playerId, (room, role) =>
        {
            var seat = room.GetPlayerById(playerId) ?? room.GetPlayerByRole(role);
            if (seat != null)
            {
                if (room.IsTeamGuessWho)
                {
                    var teamKey = room.GetTeamKeyForPlayer(seat);
                    foreach (var teammate in room.GetOrderedPlayers().Where(p =>
                        string.Equals(room.GetTeamKeyForPlayer(p), teamKey, StringComparison.OrdinalIgnoreCase)))
                    {
                        teammate.FlippedCardIds.Clear();
                    }
                }
                else
                {
                    seat.FlippedCardIds.Clear();
                }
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
            return _stateBuilder.Build(room, role, playerId);
        });

    [HttpPost("{code}/rematch")]
    public async Task<IActionResult> RequestRematch(string code, [FromBody] RematchRequest request)
    {
        var result = _executor.ExecuteForPlayer<object>(
            code,
            request.PlayerId,
            (room, role) =>
            {
                if (room.Status != "GameOver")
                {
                    return null;
                }

                room.RequestRematch(request.PlayerId);
                return _stateBuilder.Build(room, role, request.PlayerId);
            },
            errorMessage: "A rematch can only be requested after the match is over.",
            returnBadRequestOnNull: true);

        return await BroadcastTurnStateAfterAsync(code, result);
    }

    private async Task<IActionResult> BroadcastTurnStateAfterAsync(string roomCode, IActionResult result)
    {
        if (result is OkObjectResult && _roomStore.Find(roomCode) is { } room)
        {
            await _turnNotifier.BroadcastAsync(room);
        }

        return result;
    }

    private int? GetAuthenticatedUserId() =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) ? userId : null;
}
