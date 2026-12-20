using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using GuessWho.Server.Database;
using GuessWho.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace GuessWho.Server.Services;

public sealed class GameRoomStore
{
    private const string CodeCharacters = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    public static readonly TimeSpan ReconnectionGracePeriod = TimeSpan.FromSeconds(30);

    private readonly ConcurrentDictionary<string, GameRoom> _rooms = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, object> _roomLocks = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, byte> _connectedConnections = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, ConnectionMembership> _connectionMemberships = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<PlayerKey, PlayerConnectionState> _playerConnections = new();
    private readonly ConcurrentDictionary<PlayerKey, byte> _forfeitedPlayers = new();
    private readonly ConcurrentDictionary<PlayerKey, DateTime> _playerLastSeen = new();
    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;

    public GameRoomStore(IDbContextFactory<AppDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
        RestoreRooms();
    }

    private object GetRoomLock(string code) =>
        _roomLocks.GetOrAdd(code, _ => new object());

    private static PlayerKey CreatePresenceKey(string roomCode, string playerId) =>
        new(roomCode.Trim().ToUpperInvariant(), playerId.Trim().ToLowerInvariant());

    public void MarkPlayerSeen(string roomCode, string playerId, DateTime seenAtUtc) =>
        _playerLastSeen[CreatePresenceKey(roomCode, playerId)] = seenAtUtc;

    public DateTime? GetPlayerLastSeen(string roomCode, string playerId) =>
        _playerLastSeen.TryGetValue(CreatePresenceKey(roomCode, playerId), out var seenAt) ? seenAt : null;

    public static readonly TimeSpan PresenceOnlineWindow = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan PresenceUnstableWindow = TimeSpan.FromSeconds(15);

    public string GetPresenceStatus(string roomCode, string playerId, DateTime nowUtc)
    {
        if (GetPlayerLastSeen(roomCode, playerId) is not DateTime seenAt)
        {
            return "offline";
        }

        var elapsed = nowUtc - seenAt;
        return elapsed <= PresenceOnlineWindow
            ? "online"
            : elapsed <= PresenceUnstableWindow
                ? "unstable"
                : "offline";
    }

    public GameRoom Create(
        string creatorName,
        int maxPlayers = GameRoom.MinPlayers,
        string gameMode = "EveryoneVsEveryone",
        int? userId = null)
    {
        var normalizedMode = string.IsNullOrWhiteSpace(gameMode) ? "EveryoneVsEveryone" : gameMode.Trim();
        var isTeamMode = string.Equals(normalizedMode, "TeamGuessWho", StringComparison.OrdinalIgnoreCase);
        var desiredSize = isTeamMode
            ? GameRoom.TeamModePlayerCount
            : Math.Clamp(maxPlayers, GameRoom.MinPlayers, GameRoom.MaxPlayers);

        while (true)
        {
            var code = CreateCode();
            var creatorId = Guid.NewGuid().ToString("N");
            var room = new GameRoom
            {
                Code = code,
                GameMode = normalizedMode,
                TargetPlayerCount = desiredSize,
                Status = "WaitingForPlayer",
                CreatedAt = DateTime.UtcNow,
                LastActivityAt = DateTime.UtcNow
            };

            room.Players.Add(new RoomPlayerSeat
            {
                PlayerId = creatorId,
                UserId = userId,
                Name = creatorName.Trim(),
                Role = "creator",
                SeatIndex = 0,
                IsHost = true
            });
            room.CurrentTurnPlayerId = creatorId;
            room.SyncLegacySeatFields();

            if (_rooms.TryAdd(code, room))
            {
                var roomLock = GetRoomLock(code);
                lock (roomLock)
                {
                    try
                    {
                        Save(room);
                        return room;
                    }
                    catch
                    {
                        _rooms.TryRemove(code, out _);
                        _roomLocks.TryRemove(code, out _);
                        throw;
                    }
                }
            }
        }
    }

    public GameRoom? Find(string code)
    {
        return _rooms.TryGetValue(code.Trim(), out var room) ? room : null;
    }

    public IReadOnlyList<GameRoom> GetRoomsSnapshot() => _rooms.Values.ToList();

    public void ConnectionOpened(string connectionId)
    {
        _connectedConnections.TryAdd(connectionId, 0);
    }

    public bool ConnectPlayer(string roomCode, string playerId, string connectionId)
    {
        var room = Find(roomCode);
        if (room is null || !_connectedConnections.ContainsKey(connectionId))
        {
            return false;
        }

        var roomLock = GetRoomLock(room.Code);
        lock (roomLock)
        {
            room = Find(room.Code);
            if (room is null ||
                room.GetPlayerById(playerId) is null ||
                _forfeitedPlayers.ContainsKey(CreatePlayerKey(room.Code, playerId)))
            {
                return false;
            }

            var membership = new ConnectionMembership(room.Code, playerId);
            if (_connectionMemberships.TryGetValue(connectionId, out var existingMembership) &&
                (existingMembership.RoomCode != membership.RoomCode ||
                 !string.Equals(existingMembership.PlayerId, membership.PlayerId, StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            var key = CreatePlayerKey(room.Code, playerId);
            if (!_playerConnections.TryGetValue(key, out var state))
            {
                state = new PlayerConnectionState();
                _playerConnections[key] = state;
            }

            if (state.DisconnectedUntilUtc is DateTime deadline && deadline <= DateTime.UtcNow)
            {
                return false;
            }

            state.ConnectionIds.Add(connectionId);
            state.DisconnectedUntilUtc = null;
            _connectionMemberships[connectionId] = membership;
            return true;
        }
    }

    public void ConnectionClosed(string connectionId, DateTime? disconnectedAtUtc = null)
    {
        _connectedConnections.TryRemove(connectionId, out _);
        if (!_connectionMemberships.TryRemove(connectionId, out var membership))
        {
            return;
        }

        var roomLock = GetRoomLock(membership.RoomCode);
        lock (roomLock)
        {
            var key = CreatePlayerKey(membership.RoomCode, membership.PlayerId);
            if (!_playerConnections.TryGetValue(key, out var state))
            {
                return;
            }

            state.ConnectionIds.Remove(connectionId);
            if (state.ConnectionIds.Count == 0 && !state.IsFinalized)
            {
                state.DisconnectedUntilUtc = (disconnectedAtUtc ?? DateTime.UtcNow).Add(ReconnectionGracePeriod);
            }
        }
    }

    public IReadOnlyList<ExpiredPlayerDisconnect> ExpireDisconnectedPlayers(DateTime nowUtc)
    {
        var expired = new List<ExpiredPlayerDisconnect>();
        foreach (var (key, observedState) in _playerConnections.ToArray())
        {
            var roomLock = GetRoomLock(key.RoomCode);
            lock (roomLock)
            {
                if (!_playerConnections.TryGetValue(key, out var state) ||
                    !ReferenceEquals(state, observedState) ||
                    state.ConnectionIds.Count > 0 ||
                    state.DisconnectedUntilUtc is not DateTime deadline ||
                    deadline > nowUtc ||
                    state.IsFinalized)
                {
                    continue;
                }

                var room = Find(key.RoomCode);
                var disconnectedPlayer = room?.GetPlayerById(key.PlayerId);
                if (room is null || disconnectedPlayer is null)
                {
                    _playerConnections.TryRemove(key, out _);
                    continue;
                }

                if (string.Equals(room.Status, "Playing", StringComparison.OrdinalIgnoreCase))
                {
                    var disconnectedTeam = room.IsTeamGuessWho ? room.GetTeamKeyForPlayer(disconnectedPlayer) : null;
                    var winner = room.GetOrderedPlayers()
                        .Where(player => room.IsTeamGuessWho
                            ? !string.Equals(room.GetTeamKeyForPlayer(player), disconnectedTeam, StringComparison.OrdinalIgnoreCase)
                            : !string.Equals(player.PlayerId, disconnectedPlayer.PlayerId, StringComparison.OrdinalIgnoreCase))
                        .OrderByDescending(player => player.Score)
                        .ThenBy(player => player.SeatIndex)
                        .FirstOrDefault()
                        ?? room.GetOrderedPlayers()
                            .Where(player => !string.Equals(player.PlayerId, disconnectedPlayer.PlayerId, StringComparison.OrdinalIgnoreCase))
                            .OrderByDescending(player => player.Score)
                            .ThenBy(player => player.SeatIndex)
                            .FirstOrDefault();

                    room.Status = "GameOver";
                    room.WinnerPlayerId = winner?.PlayerId;
                    room.WinnerRole = winner?.Role;
                    room.TurnDeadlineAt = null;
                    room.ClearPendingQuestion();
                    room.LastActivityAt = nowUtc;
                    Save(room);

                    state.IsFinalized = true;
                    state.DisconnectedUntilUtc = null;
                    _forfeitedPlayers[key] = 0;
                    expired.Add(new ExpiredPlayerDisconnect(room, disconnectedPlayer.PlayerId, disconnectedPlayer.Name, false, true));
                    continue;
                }

                RemoveRoomLocked(room);
                expired.Add(new ExpiredPlayerDisconnect(room, disconnectedPlayer.PlayerId, disconnectedPlayer.Name, true, false));
            }
        }

        return expired;
    }

    public string? Join(GameRoom room, string playerName, int? userId = null)
    {
        var roomLock = GetRoomLock(room.Code);
        lock (roomLock)
        {
            room.SyncLegacySeatFields();
            if (!string.Equals(room.Status, "WaitingForPlayer", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var capacity = room.IsTeamGuessWho
                ? GameRoom.TeamModePlayerCount
                : Math.Clamp(room.TargetPlayerCount, GameRoom.MinPlayers, GameRoom.MaxPlayers);
            if (room.Players.Count >= capacity)
            {
                return null;
            }

            var nextSeatIndex = room.Players.Count;
            var playerId = Guid.NewGuid().ToString("N");
            room.Players.Add(new RoomPlayerSeat
            {
                PlayerId = playerId,
                UserId = userId,
                Name = playerName.Trim(),
                Role = nextSeatIndex == 1 ? "joiner" : $"player{nextSeatIndex + 1}",
                SeatIndex = nextSeatIndex,
                IsHost = false
            });

            room.SyncLegacySeatFields();
            if (room.Players.Count >= capacity)
            {
                room.Status = "WaitingForCategory";
            }

            room.LastActivityAt = DateTime.UtcNow;
            Save(room);
            return playerId;
        }
    }

    public bool StartMatchEarly(GameRoom room, string requestingPlayerId)
    {
        var roomLock = GetRoomLock(room.Code);
        lock (roomLock)
        {
            room.SyncLegacySeatFields();
            var player = room.GetPlayerById(requestingPlayerId);
            if (player is null || !player.IsHost)
            {
                return false;
            }

            var requiredMinPlayers = room.IsTeamGuessWho
                ? GameRoom.TeamModePlayerCount
                : GameRoom.MinPlayers;

            if (!string.Equals(room.Status, "WaitingForPlayer", StringComparison.OrdinalIgnoreCase) ||
                room.Players.Count < requiredMinPlayers)
            {
                return false;
            }

            room.TargetPlayerCount = room.Players.Count;
            room.Status = "WaitingForCategory";
            room.LastActivityAt = DateTime.UtcNow;
            Save(room);
            return true;
        }
    }

    public bool SwitchTeam(GameRoom room, string requestingPlayerId)
    {
        var roomLock = GetRoomLock(room.Code);
        lock (roomLock)
        {
            room.SyncLegacySeatFields();
            if (!room.IsTeamGuessWho ||
                !string.Equals(room.Status, "WaitingForPlayer", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var ordered = room.GetOrderedPlayers().ToList();
            var player = ordered.FirstOrDefault(p =>
                string.Equals(p.PlayerId, requestingPlayerId, StringComparison.OrdinalIgnoreCase));
            if (player is null)
            {
                return false;
            }

            var currentTeam = GameRoom.GetTeamKeyForSeat(player.SeatIndex);
            var targetTeam = string.Equals(currentTeam, "teamA", StringComparison.OrdinalIgnoreCase)
                ? "teamB"
                : "teamA";

            var targetTeamCount = ordered.Count(p =>
                string.Equals(GameRoom.GetTeamKeyForSeat(p.SeatIndex), targetTeam, StringComparison.OrdinalIgnoreCase));

            if (targetTeamCount < 2)
            {
                var candidateSeats = targetTeam == "teamA" ? new[] { 0, 2 } : new[] { 1, 3 };
                var openSeat = candidateSeats.FirstOrDefault(s => ordered.All(p => p.SeatIndex != s));
                player.SeatIndex = openSeat;
                room.SyncLegacySeatFields();
                room.LastActivityAt = DateTime.UtcNow;
                Save(room);
                return true;
            }

            var swapPartner = ordered.FirstOrDefault(p =>
                !p.IsHost &&
                string.Equals(GameRoom.GetTeamKeyForSeat(p.SeatIndex), targetTeam, StringComparison.OrdinalIgnoreCase));

            if (swapPartner is null)
            {
                return false;
            }

            (player.SeatIndex, swapPartner.SeatIndex) = (swapPartner.SeatIndex, player.SeatIndex);
            room.SyncLegacySeatFields();
            room.LastActivityAt = DateTime.UtcNow;
            Save(room);
            return true;
        }
    }

    public T? ExecuteAtomic<T>(string code, Func<GameRoom, T> action)
    {
        var room = Find(code);
        if (room == null) return default;

        var roomLock = GetRoomLock(code);
        lock (roomLock)
        {
            room = Find(code);
            if (room == null) return default;

            room.SyncLegacySeatFields();
            var result = action(room);
            room.SyncLegacySeatFields();
            room.LastActivityAt = DateTime.UtcNow;
            Save(room);
            return result;
        }
    }

    public void Save(GameRoom room)
    {
        var roomLock = GetRoomLock(room.Code);
        lock (roomLock)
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
    }

    public static string? GetRole(GameRoom room, string playerId)
    {
        return room.GetPlayerById(playerId)?.Role;
    }

    private void RestoreRooms()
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

            _rooms.AddOrUpdate(room.Code, room, (_, _) =>
                throw new InvalidOperationException($"Duplicate room code {room.Code} in database."));

            foreach (var player in room.Players)
            {
                _playerConnections[CreatePlayerKey(room.Code, player.PlayerId)] = new PlayerConnectionState
                {
                    DisconnectedUntilUtc = DateTime.UtcNow.Add(ReconnectionGracePeriod)
                };
            }
        }
    }

    private void RemoveRoomLocked(GameRoom room)
    {
        using (var db = _dbContextFactory.CreateDbContext())
        {
            var storedRoom = db.GameRooms.SingleOrDefault(entity => entity.Code == room.Code);
            if (storedRoom is not null)
            {
                db.GameRooms.Remove(storedRoom);
                db.SaveChanges();
            }
        }

        _rooms.TryRemove(room.Code, out _);
        var normalizedCode = room.Code.ToUpperInvariant();
        foreach (var key in _playerConnections.Keys.Where(key => key.RoomCode == normalizedCode).ToList())
        {
            _playerConnections.TryRemove(key, out _);
        }

        foreach (var key in _playerLastSeen.Keys.Where(key => key.RoomCode == normalizedCode).ToList())
        {
            _playerLastSeen.TryRemove(key, out _);
        }

        foreach (var (connectionId, membership) in _connectionMemberships.ToArray())
        {
            if (string.Equals(membership.RoomCode, room.Code, StringComparison.OrdinalIgnoreCase))
            {
                _connectionMemberships.TryRemove(connectionId, out _);
            }
        }
    }

    private static PlayerKey CreatePlayerKey(string roomCode, string playerId) =>
        new(roomCode.ToUpperInvariant(), playerId.ToUpperInvariant());

    private readonly record struct PlayerKey(string RoomCode, string PlayerId);
    private sealed record ConnectionMembership(string RoomCode, string PlayerId);

    private sealed class PlayerConnectionState
    {
        public HashSet<string> ConnectionIds { get; } = new(StringComparer.Ordinal);
        public DateTime? DisconnectedUntilUtc { get; set; }
        public bool IsFinalized { get; set; }
    }

    public sealed record ExpiredPlayerDisconnect(
        GameRoom Room,
        string PlayerId,
        string PlayerName,
        bool RoomClosed,
        bool MatchForfeited);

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

    private static string CreateCode()
    {
        return string.Create(6, CodeCharacters, static (span, characters) =>
        {
            for (var index = 0; index < span.Length; index++)
            {
                span[index] = characters[RandomNumberGenerator.GetInt32(characters.Length)];
            }
        });
    }
}
