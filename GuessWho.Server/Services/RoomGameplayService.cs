using GuessWho.Server.Models;

namespace GuessWho.Server.Services;

public sealed record GameplayActionResult(
    bool IsSuccess,
    string? ErrorMessage,
    object? State);

public sealed record GuessExecutionResult(
    GameplayActionResult Action,
    bool? GuessCorrect,
    string? RoomCode,
    string? GameMode,
    string? Status);

public sealed class RoomGameplayService
{
    private const int SamplingThreshold = 25;
    private const int DefaultSampledBoardSize = 25;
    private const int MinSampledBoardSize = 5;

    private readonly IGameRoomStore _roomStore;
    private readonly CardDataLoader _cardLoader;
    private readonly IRoomActionExecutor<GameRoom> _executor;
    private readonly IRoomStateBuilder _stateBuilder;

    public RoomGameplayService(
        IGameRoomStore roomStore,
        CardDataLoader cardLoader,
        IRoomActionExecutor<GameRoom> executor,
        IRoomStateBuilder stateBuilder)
    {
        _roomStore = roomStore;
        _cardLoader = cardLoader;
        _executor = executor;
        _stateBuilder = stateBuilder;
    }

    public IReadOnlyList<RoomChatMessage>? GetChatMessages(GameRoom room, string playerId, string role)
    {
        var viewer = room.GetPlayerById(playerId) ?? room.GetPlayerByRole(role);
        var viewerTeam = room.IsTeamGuessWho ? room.GetTeamKeyForPlayer(viewer) : null;

        lock (room.ChatMessages)
        {
            return room.ChatMessages
                .Where(m =>
                    !string.Equals(m.Scope, "team", StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrWhiteSpace(viewerTeam) &&
                     string.Equals(m.TeamKey, viewerTeam, StringComparison.OrdinalIgnoreCase)))
                .TakeLast(100)
                .ToList();
        }
    }

    public GameplayActionResult PostChatMessage(string code, SendRoomChatRequest request)
    {
        RoomChatMessage? created = null;
        var actionResult = _executor.ExecuteForPlayer<object>(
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
                var senderName = !string.IsNullOrWhiteSpace(sender?.Name)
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

                created = message;
                return message;
            },
            errorMessage: "Message cannot be empty.",
            returnBadRequestOnNull: true);

        return created is not null
            ? new GameplayActionResult(true, null, created)
            : new GameplayActionResult(false, "Message cannot be empty.", actionResult);
    }

    public GameplayActionResult ProposeCategory(string code, ProposeCategoryRequest request)
    {
        object? payload = null;
        var actionResult = _executor.ExecuteForPlayer<object>(
            code,
            request.PlayerId,
            (room, role) =>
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

                payload = _stateBuilder.Build(room, role, request.PlayerId);
                return payload;
            },
            errorMessage: "Category cannot be proposed after a category is locked or outside category selection.",
            returnBadRequestOnNull: true);

        return payload is not null
            ? new GameplayActionResult(true, null, payload)
            : new GameplayActionResult(false, "Category cannot be proposed after a category is locked or outside category selection.", actionResult);
    }

    public async Task<GameplayActionResult> RespondCategoryAsync(string code, RespondCategoryRequest request)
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

        object? payload = null;
        var actionResult = _executor.ExecuteForPlayer<object>(code, request.PlayerId, (room, role) =>
        {
            room.SyncLegacySeatFields();

            if (room.Status != "CategoryProposed" ||
                !string.IsNullOrWhiteSpace(room.Category) ||
                room.Board.Count > 0 ||
                string.IsNullOrWhiteSpace(room.ProposedCategory))
            {
                payload = _stateBuilder.Build(room, role, request.PlayerId);
                return payload;
            }

            var responder = room.GetPlayerById(request.PlayerId) ?? room.GetPlayerByRole(role);
            if (responder is null)
            {
                payload = _stateBuilder.Build(room, role, request.PlayerId);
                return payload;
            }

            if (!request.Accept)
            {
                room.ProposedCategory = null;
                room.ProposedBoardSize = null;
                room.ProposedCategoryByRole = null;
                room.ProposedCategoryByPlayerId = null;
                room.CategoryAcceptedPlayerIds.Clear();
                room.Status = "WaitingForCategory";
                payload = _stateBuilder.Build(room, role, request.PlayerId);
                return payload;
            }

            room.CategoryAcceptedPlayerIds.Add(responder.PlayerId);

            if (room.AllPlayersAcceptedCategory() && categoryCards != null)
            {
                var effectiveBoardSize = ResolveEffectiveBoardSize(room.ProposedBoardSize, categoryCards.Count);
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

            payload = _stateBuilder.Build(room, role, request.PlayerId);
            return payload;
        });

        return payload is not null
            ? new GameplayActionResult(true, null, payload)
            : new GameplayActionResult(false, "Unable to respond to category.", actionResult);
    }

    public GameplayActionResult SelectTarget(string code, SelectTargetRequest request)
    {
        object? payload = null;
        var actionResult = _executor.ExecuteForPlayer<object>(code, request.PlayerId, (room, role) =>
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
            var everyoneSelected = refreshedPlayers.Count >= 2 &&
                                   refreshedPlayers.All(p => !string.IsNullOrWhiteSpace(p.TargetCardId));

            if (everyoneSelected && !string.Equals(room.Status, "Playing", StringComparison.OrdinalIgnoreCase))
            {
                var firstPlayerId = refreshedPlayers.First().PlayerId;
                room.Status = "Playing";
                room.SetCurrentTurnPlayer(firstPlayerId);
                room.TurnDeadlineAt = DateTime.UtcNow.AddSeconds(GameRoom.TurnDurationSeconds);
            }

            payload = _stateBuilder.Build(room, role, request.PlayerId);
            return payload;
        }, errorMessage: "Invalid target card or phase.", returnBadRequestOnNull: true);

        return payload is not null
            ? new GameplayActionResult(true, null, payload)
            : new GameplayActionResult(false, "Invalid target card or phase.", actionResult);
    }

    public GameplayActionResult SubmitQuestion(string code, AskRoomQuestionRequest request)
    {
        object? payload = null;
        var actionResult = _executor.ExecuteForPlayer<object>(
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

                var targetPlayers = room.Mode.GetQuestionTargets(room, actor, request.TargetPlayerId).ToList();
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

                payload = _stateBuilder.Build(room, role, request.PlayerId);
                return payload;
            },
            errorMessage: "You can only ask a question on your active turn before its deadline.",
            returnBadRequestOnNull: true);

        return payload is not null
            ? new GameplayActionResult(true, null, payload)
            : new GameplayActionResult(false, "You can only ask a question on your active turn before its deadline.", actionResult);
    }

    public GameplayActionResult SubmitAnswer(string code, AnswerRoomQuestionRequest request)
    {
        object? payload = null;
        var actionResult = _executor.ExecuteForPlayer<object>(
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

                var allAnswered = expectedTargets.All(targetId =>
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

                payload = _stateBuilder.Build(room, role, request.PlayerId);
                return payload;
            },
            errorMessage: "There is no question for you to answer or its deadline has passed.",
            returnBadRequestOnNull: true);

        return payload is not null
            ? new GameplayActionResult(true, null, payload)
            : new GameplayActionResult(false, "There is no question for you to answer or its deadline has passed.", actionResult);
    }

    public GuessExecutionResult SubmitGuess(string code, GuessRoomCardRequest request)
    {
        bool? guessOutcome = null;
        string? roomCode = null;
        string? gameMode = null;
        string? status = null;
        object? payload = null;

        var actionResult = _executor.ExecuteForPlayer<object>(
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

                var outcome = room.Mode.ApplyGuess(room, guesser, targetOpponent, request.CardId);
                guessOutcome = outcome.IsCorrect;

                if (outcome.ShouldEndGame)
                {
                    var winner = outcome.Winner ?? guesser;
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

                roomCode = room.Code;
                gameMode = room.GameMode;
                status = room.Status;
                payload = _stateBuilder.Build(room, role, request.PlayerId);
                return payload;
            },
            errorMessage: "You can only make a guess on your active turn before its deadline with no pending question.",
            returnBadRequestOnNull: true);

        const string error = "You can only make a guess on your active turn before its deadline with no pending question.";
        var action = payload is not null
            ? new GameplayActionResult(true, null, payload)
            : new GameplayActionResult(false, error, actionResult);

        return new GuessExecutionResult(action, guessOutcome, roomCode, gameMode, status);
    }

    public GameplayActionResult FlipCard(string code, FlipRoomCardRequest request)
    {
        object? payload = null;
        var actionResult = _executor.ExecuteForPlayer<object>(code, request.PlayerId, (room, role) =>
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
            payload = _stateBuilder.Build(room, role, request.PlayerId);
            return payload;
        });

        return new GameplayActionResult(payload is not null, null, payload ?? actionResult);
    }

    public GameplayActionResult ResetBoard(string code, string playerId)
    {
        object? payload = null;
        var actionResult = _executor.ExecuteForPlayer<object>(code, playerId, (room, role) =>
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
            payload = _stateBuilder.Build(room, role, playerId);
            return payload;
        });

        return new GameplayActionResult(payload is not null, null, payload ?? actionResult);
    }

    private static string ActorRoleOrDefault(GameRoom room, string? playerId) =>
        room.GetPlayerById(playerId)?.Role ?? room.CurrentTurnRole;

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

        var desired = requestedSize ?? DefaultSampledBoardSize;
        var minAllowed = Math.Min(MinSampledBoardSize, totalAvailableCards);
        return Math.Clamp(desired, minAllowed, totalAvailableCards);
    }
}
