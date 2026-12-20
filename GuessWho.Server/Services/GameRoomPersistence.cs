using System.Text.Json;
using GuessWho.Server.Database;
using GuessWho.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace GuessWho.Server.Services;

public sealed class GameRoomPersistence
{
    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;

    public GameRoomPersistence(IDbContextFactory<AppDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public void Save(GameRoom room)
    {
        room.SyncLegacySeatFields();
        using var db = _dbContextFactory.CreateDbContext();
        using var transaction = db.Database.BeginTransaction();

        var roomEntity = db.GameRooms
            .Include(entity => entity.Players)
            .Include(entity => entity.GameSession)
                .ThenInclude(session => session!.QuestionHistory)
            .SingleOrDefault(entity => entity.Code == room.Code);

        if (roomEntity is null)
        {
            roomEntity = new GameRoomEntity
            {
                Code = room.Code,
                CreatedAt = room.CreatedAt
            };
            db.GameRooms.Add(roomEntity);
        }

        var orderedPlayers = room.GetOrderedPlayers();
        foreach (var seat in orderedPlayers)
        {
            UpdatePlayer(roomEntity, seat);
        }

        var activeIds = orderedPlayers.Select(p => p.PlayerId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var stalePlayer in roomEntity.Players.Where(player => !activeIds.Contains(player.PlayerId)).ToList())
        {
            db.RoomPlayers.Remove(stalePlayer);
        }

        var session = roomEntity.GameSession ?? new GameSessionEntity { RoomCode = room.Code };
        roomEntity.GameSession = session;
        session.GameMode = room.GameMode;
        session.TargetPlayerCount = room.TargetPlayerCount;
        session.Status = room.Status;
        session.RoundNumber = room.RoundNumber;
        session.QuestionsAskedCount = room.QuestionsAskedCount;
        session.RematchCreatorAccepted = room.RematchCreatorAccepted;
        session.RematchJoinerAccepted = room.RematchJoinerAccepted;
        session.RematchAcceptedPlayerIdsJson = JsonSerializer.Serialize(room.RematchAcceptedPlayerIds);
        session.CompletedGamesJson = JsonSerializer.Serialize(room.CompletedGames);
        session.Category = room.Category;
        session.BoardSize = room.BoardSize;
        session.LayoutSeed = room.LayoutSeed;
        session.BoardCardIdsJson = JsonSerializer.Serialize(room.BoardCardIds);
        session.ProposedCategory = room.ProposedCategory;
        session.ProposedBoardSize = room.ProposedBoardSize;
        session.ProposedCategoryByRole = room.ProposedCategoryByRole;
        session.BoardJson = JsonSerializer.Serialize(room.Board);
        session.TargetCardId = room.TargetCardId;
        session.CreatorTargetCardId = room.CreatorTargetCardId;
        session.JoinerTargetCardId = room.JoinerTargetCardId;
        session.CreatorFlippedCardIdsJson = JsonSerializer.Serialize(room.CreatorFlippedCardIds);
        session.JoinerFlippedCardIdsJson = JsonSerializer.Serialize(room.JoinerFlippedCardIds);
        session.CurrentTurnRole = room.CurrentTurnRole;
        session.CurrentTurnPlayerId = room.CurrentTurnPlayerId;
        session.TurnDeadlineAt = room.TurnDeadlineAt;
        session.PendingQuestion = room.PendingQuestion;
        session.PendingQuestionAskedByRole = room.PendingQuestionAskedByRole;
        session.PendingQuestionAskedByPlayerId = room.PendingQuestionAskedByPlayerId;
        session.PendingQuestionTargetPlayerId = room.PendingQuestionTargetPlayerId;
        session.PendingQuestionTargetPlayerIdsJson = JsonSerializer.Serialize(room.PendingQuestionTargetPlayerIds);
        session.PendingQuestionAnsweredPlayerIdsJson = JsonSerializer.Serialize(room.PendingQuestionAnsweredPlayerIds);
        session.PendingQuestionAnswersJson = JsonSerializer.Serialize(room.PendingQuestionAnswers);
        session.PlayerBonusPointsJson = JsonSerializer.Serialize(room.PlayerBonusPoints);
        session.LastWrongGuessId = room.LastWrongGuessId;
        session.LastWrongGuessByRole = room.LastWrongGuessByRole;
        session.LastWrongGuessByPlayerId = room.LastWrongGuessByPlayerId;
        session.LastWrongGuessTargetPlayerId = room.LastWrongGuessTargetPlayerId;
        session.LastWrongGuessCardId = room.LastWrongGuessCardId;
        session.LastWrongGuessCardName = room.LastWrongGuessCardName;
        session.LastWrongGuessCardImageUrl = room.LastWrongGuessCardImageUrl;
        session.WinnerRole = room.WinnerRole;
        session.WinnerPlayerId = room.WinnerPlayerId;
        session.LastActivityAt = room.LastActivityAt;

        var historyEntities = session.QuestionHistory.OrderBy(history => history.Sequence).ToList();
        for (var index = 0; index < room.QuestionHistory.Count; index++)
        {
            var entry = room.QuestionHistory[index];
            var history = index < historyEntities.Count
                ? historyEntities[index]
                : new QuestionHistoryEntity { RoomCode = room.Code, Sequence = index };
            history.Sequence = index;
            history.Question = entry.Question;
            history.Answer = entry.Answer;
            history.AskedByRole = entry.AskedByRole;
            history.AskedByPlayerId = entry.AskedByPlayerId;
            history.TargetPlayerId = entry.TargetPlayerId;
            history.TargetPlayerName = entry.TargetPlayerName;
            if (index >= historyEntities.Count)
            {
                session.QuestionHistory.Add(history);
            }
        }

        foreach (var extraHistory in historyEntities.Skip(room.QuestionHistory.Count))
        {
            db.QuestionHistories.Remove(extraHistory);
        }

        if (string.Equals(room.Status, "GameOver", StringComparison.OrdinalIgnoreCase))
        {
            var existingResultUserIds = db.PlayerGameResults
                .Where(result => result.RoomCode == room.Code && result.RoundNumber == room.RoundNumber)
                .Select(result => result.UserId)
                .ToHashSet();
            var winner = room.GetPlayerById(room.WinnerPlayerId) ?? room.GetPlayerByRole(room.WinnerRole)
                ?? throw new InvalidOperationException("A completed game must have a winner.");
            var winningTeam = room.IsTeamGuessWho ? room.GetTeamKeyForPlayer(winner) : null;

            foreach (var playerGroup in orderedPlayers
                .Where(player => player.UserId.HasValue)
                .GroupBy(player => player.UserId!.Value))
            {
                if (existingResultUserIds.Contains(playerGroup.Key))
                {
                    continue;
                }

                bool isWin = room.IsTeamGuessWho && !string.IsNullOrWhiteSpace(winningTeam)
                    ? playerGroup.Any(player => string.Equals(room.GetTeamKeyForPlayer(player), winningTeam, StringComparison.OrdinalIgnoreCase))
                    : playerGroup.Any(player => player.PlayerId == winner.PlayerId);

                db.PlayerGameResults.Add(new PlayerGameResultEntity
                {
                    UserId = playerGroup.Key,
                    RoomCode = room.Code,
                    RoundNumber = room.RoundNumber,
                    IsWin = isWin,
                    Category = room.Category,
                    QuestionCount = room.QuestionsAskedCount
                });
            }
        }

        db.SaveChanges();
        transaction.Commit();
    }

    public List<GameRoom> LoadActiveRooms()
    {
        using var db = _dbContextFactory.CreateDbContext();

        var storedRooms = db.GameRooms
            .AsNoTracking()
            .AsSplitQuery()
            .Include(room => room.Players)
            .Include(room => room.GameSession)
                .ThenInclude(session => session!.QuestionHistory)
            .ToList();

        var cutoffTime = DateTime.UtcNow.AddHours(-2);
        var gameOverCutoff = DateTime.UtcNow.AddMinutes(-15);

        var staleRoomCodes = storedRooms
            .Where(room => room.GameSession != null &&
                (room.CreatedAt < cutoffTime ||
                 (room.GameSession.Status == "GameOver" && room.CreatedAt < gameOverCutoff)))
            .Select(room => room.Code)
            .ToList();

        if (staleRoomCodes.Count > 0)
        {
            var entitiesToRemove = db.GameRooms.Where(room => staleRoomCodes.Contains(room.Code)).ToList();
            db.GameRooms.RemoveRange(entitiesToRemove);
            db.SaveChanges();
        }

        var activeRooms = storedRooms.Where(room => !staleRoomCodes.Contains(room.Code)).ToList();
        var result = new List<GameRoom>(activeRooms.Count);

        foreach (var storedRoom in activeRooms)
        {
            var session = storedRoom.GameSession
                ?? throw new InvalidOperationException($"Room {storedRoom.Code} has no game session.");

            var restoredBoard = JsonSerializer.Deserialize<List<Card>>(session.BoardJson)
                ?? throw new InvalidOperationException($"Room {storedRoom.Code} has invalid board data.");
            var restoredBoardCardIds = string.IsNullOrWhiteSpace(session.BoardCardIdsJson)
                ? restoredBoard.Select(card => card.Id).ToList()
                : (JsonSerializer.Deserialize<List<string>>(session.BoardCardIdsJson)
                    ?? throw new InvalidOperationException($"Room {storedRoom.Code} has invalid board card IDs."));

            var orderedStoredPlayers = storedRoom.Players
                .OrderBy(p => p.SeatIndex)
                .ThenBy(p => p.Role == "creator" ? 0 : p.Role == "joiner" ? 1 : 2)
                .ToList();

            var room = new GameRoom
            {
                Code = storedRoom.Code,
                GameMode = string.IsNullOrWhiteSpace(session.GameMode) ? "EveryoneVsEveryone" : session.GameMode,
                TargetPlayerCount = Math.Clamp(
                    session.TargetPlayerCount <= 0 ? Math.Max(GameRoom.MinPlayers, orderedStoredPlayers.Count) : session.TargetPlayerCount,
                    GameRoom.MinPlayers,
                    GameRoom.MaxPlayers),
                CreatedAt = storedRoom.CreatedAt,
                LastActivityAt = session.LastActivityAt,
                Status = session.Status,
                RoundNumber = session.RoundNumber,
                QuestionsAskedCount = session.QuestionsAskedCount,
                RematchCreatorAccepted = session.RematchCreatorAccepted,
                RematchJoinerAccepted = session.RematchJoinerAccepted,
                Category = session.Category,
                BoardSize = session.BoardSize ?? restoredBoard.Count,
                LayoutSeed = session.LayoutSeed,
                BoardCardIds = restoredBoardCardIds,
                ProposedCategory = session.ProposedCategory,
                ProposedBoardSize = session.ProposedBoardSize,
                ProposedCategoryByRole = session.ProposedCategoryByRole,
                Board = restoredBoard,
                TargetCardId = session.TargetCardId,
                CreatorTargetCardId = session.CreatorTargetCardId,
                JoinerTargetCardId = session.JoinerTargetCardId,
                CurrentTurnRole = session.CurrentTurnRole,
                CurrentTurnPlayerId = session.CurrentTurnPlayerId,
                TurnDeadlineAt = session.TurnDeadlineAt is DateTime storedDeadline
                    ? DateTime.SpecifyKind(storedDeadline, DateTimeKind.Utc)
                    : (session.Status == "Playing"
                        ? DateTime.UtcNow.AddSeconds(GameRoom.TurnDurationSeconds)
                        : null),
                PendingQuestion = session.PendingQuestion,
                PendingQuestionAskedByRole = session.PendingQuestionAskedByRole,
                PendingQuestionAskedByPlayerId = session.PendingQuestionAskedByPlayerId,
                PendingQuestionTargetPlayerId = session.PendingQuestionTargetPlayerId,
                LastWrongGuessId = session.LastWrongGuessId,
                LastWrongGuessByRole = session.LastWrongGuessByRole,
                LastWrongGuessByPlayerId = session.LastWrongGuessByPlayerId,
                LastWrongGuessTargetPlayerId = session.LastWrongGuessTargetPlayerId,
                LastWrongGuessCardId = session.LastWrongGuessCardId,
                LastWrongGuessCardName = session.LastWrongGuessCardName,
                LastWrongGuessCardImageUrl = session.LastWrongGuessCardImageUrl,
                WinnerRole = session.WinnerRole,
                WinnerPlayerId = session.WinnerPlayerId
            };

            var pendingTargetIds = string.IsNullOrWhiteSpace(session.PendingQuestionTargetPlayerIdsJson)
                ? new List<string>()
                : (JsonSerializer.Deserialize<List<string>>(session.PendingQuestionTargetPlayerIdsJson) ?? new List<string>());
            room.PendingQuestionTargetPlayerIds.AddRange(pendingTargetIds);

            var pendingAnsweredIds = string.IsNullOrWhiteSpace(session.PendingQuestionAnsweredPlayerIdsJson)
                ? new List<string>()
                : (JsonSerializer.Deserialize<List<string>>(session.PendingQuestionAnsweredPlayerIdsJson) ?? new List<string>());
            room.PendingQuestionAnsweredPlayerIds.AddRange(pendingAnsweredIds);

            var pendingAnswers = string.IsNullOrWhiteSpace(session.PendingQuestionAnswersJson)
                ? new List<RoomPollAnswerResponse>()
                : (JsonSerializer.Deserialize<List<RoomPollAnswerResponse>>(session.PendingQuestionAnswersJson) ?? new List<RoomPollAnswerResponse>());
            room.PendingQuestionAnswers.AddRange(pendingAnswers);

            var bonusPoints = string.IsNullOrWhiteSpace(session.PlayerBonusPointsJson)
                ? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
                : (JsonSerializer.Deserialize<Dictionary<string, int>>(session.PlayerBonusPointsJson)
                    ?? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase));
            foreach (var (pid, pts) in bonusPoints)
            {
                room.PlayerBonusPoints[pid] = pts;
            }

            for (var i = 0; i < orderedStoredPlayers.Count; i++)
            {
                var p = orderedStoredPlayers[i];
                var seat = new RoomPlayerSeat
                {
                    PlayerId = p.PlayerId,
                    UserId = p.UserId,
                    Name = p.Name,
                    Role = string.IsNullOrWhiteSpace(p.Role) ? (i == 0 ? "creator" : i == 1 ? "joiner" : $"player{i + 1}") : p.Role,
                    SeatIndex = i,
                    IsHost = i == 0 || p.IsHost,
                    TargetCardId = p.TargetCardId ?? (i == 0 ? session.CreatorTargetCardId : i == 1 ? session.JoinerTargetCardId : null),
                    Score = p.Score
                };

                var flippedIds = string.IsNullOrWhiteSpace(p.FlippedCardIdsJson)
                    ? new List<string>()
                    : (JsonSerializer.Deserialize<List<string>>(p.FlippedCardIdsJson) ?? new List<string>());
                foreach (var cardId in flippedIds)
                {
                    seat.FlippedCardIds.Add(cardId);
                }

                var guessedIds = string.IsNullOrWhiteSpace(p.GuessedTargetPlayerIdsJson)
                    ? new List<string>()
                    : (JsonSerializer.Deserialize<List<string>>(p.GuessedTargetPlayerIdsJson) ?? new List<string>());
                foreach (var targetPlayerId in guessedIds)
                {
                    seat.GuessedTargetPlayerIds.Add(targetPlayerId);
                }

                room.Players.Add(seat);
            }

            var creatorFlips = JsonSerializer.Deserialize<List<string>>(session.CreatorFlippedCardIdsJson)
                ?? throw new InvalidOperationException($"Room {storedRoom.Code} has invalid creator card state.");
            foreach (var cardId in creatorFlips)
            {
                room.CreatorFlippedCardIds.Add(cardId);
                if (room.Players.ElementAtOrDefault(0) is { } seat0 && seat0.FlippedCardIds.Count == 0)
                {
                    seat0.FlippedCardIds.Add(cardId);
                }
            }

            var joinerFlips = JsonSerializer.Deserialize<List<string>>(session.JoinerFlippedCardIdsJson)
                ?? throw new InvalidOperationException($"Room {storedRoom.Code} has invalid joiner card state.");
            foreach (var cardId in joinerFlips)
            {
                room.JoinerFlippedCardIds.Add(cardId);
                if (room.Players.ElementAtOrDefault(1) is { } seat1 && seat1.FlippedCardIds.Count == 0)
                {
                    seat1.FlippedCardIds.Add(cardId);
                }
            }

            var acceptedIds = string.IsNullOrWhiteSpace(session.RematchAcceptedPlayerIdsJson)
                ? new List<string>()
                : (JsonSerializer.Deserialize<List<string>>(session.RematchAcceptedPlayerIdsJson) ?? new List<string>());
            foreach (var acceptedId in acceptedIds)
            {
                room.RematchAcceptedPlayerIds.Add(acceptedId);
            }

            if (session.RematchCreatorAccepted && room.Players.ElementAtOrDefault(0) is { } hostSeat)
            {
                room.RematchAcceptedPlayerIds.Add(hostSeat.PlayerId);
            }
            if (session.RematchJoinerAccepted && room.Players.ElementAtOrDefault(1) is { } secondSeat)
            {
                room.RematchAcceptedPlayerIds.Add(secondSeat.PlayerId);
            }

            room.SyncLegacySeatFields();

            foreach (var history in session.QuestionHistory.OrderBy(history => history.Sequence))
            {
                room.QuestionHistory.Add(new RoomQuestionHistoryResponse(
                    Question: history.Question,
                    Answer: history.Answer,
                    AskedByRole: history.AskedByRole,
                    AskedByPlayerId: history.AskedByPlayerId,
                    TargetPlayerId: history.TargetPlayerId,
                    TargetPlayerName: history.TargetPlayerName));
            }

            foreach (var completedGame in JsonSerializer.Deserialize<List<CompletedGameRecord>>(session.CompletedGamesJson)
                    ?? throw new InvalidOperationException($"Room {storedRoom.Code} has invalid completed game data."))
            {
                room.CompletedGames.Add(completedGame);
            }

            result.Add(room);
        }

        return result;
    }

    public void DeleteRoom(string roomCode)
    {
        using var db = _dbContextFactory.CreateDbContext();
        var storedRoom = db.GameRooms.SingleOrDefault(entity => entity.Code == roomCode);
        if (storedRoom is not null)
        {
            db.GameRooms.Remove(storedRoom);
            db.SaveChanges();
        }
    }

    private static void UpdatePlayer(GameRoomEntity roomEntity, RoomPlayerSeat seat)
    {
        var player = roomEntity.Players.SingleOrDefault(existing => existing.PlayerId == seat.PlayerId);
        if (player is null)
        {
            player = new RoomPlayerEntity
            {
                PlayerId = seat.PlayerId,
                RoomCode = roomEntity.Code
            };
            roomEntity.Players.Add(player);
        }

        player.Role = seat.Role;
        player.UserId = seat.UserId;
        player.Name = seat.Name;
        player.SeatIndex = seat.SeatIndex;
        player.IsHost = seat.IsHost;
        player.TargetCardId = seat.TargetCardId;
        player.Score = seat.Score;
        player.FlippedCardIdsJson = JsonSerializer.Serialize(seat.FlippedCardIds);
        player.GuessedTargetPlayerIdsJson = JsonSerializer.Serialize(seat.GuessedTargetPlayerIds);
    }
}
