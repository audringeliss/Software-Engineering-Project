using System.Collections.Concurrent;
using System.Security.Cryptography;
using GuessWho.Server.Database;
using Microsoft.EntityFrameworkCore;

namespace GuessWho.Server.Services;

public sealed class GameRoomStore : IGameRoomStore
{
    private const string CodeCharacters = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    public static readonly TimeSpan ReconnectionGracePeriod = RoomPresenceTracker.ReconnectionGracePeriod;
    public static readonly TimeSpan PresenceOnlineWindow = RoomPresenceTracker.PresenceOnlineWindow;
    public static readonly TimeSpan PresenceUnstableWindow = RoomPresenceTracker.PresenceUnstableWindow;

    private readonly ConcurrentDictionary<string, GameRoom> _rooms = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, object> _roomLocks = new(StringComparer.OrdinalIgnoreCase);
    private readonly GameRoomPersistence _persistence;
    private readonly RoomPresenceTracker _presence;

    public GameRoomStore(IDbContextFactory<AppDbContext> dbContextFactory)
    {
        _persistence = new GameRoomPersistence(dbContextFactory);
        _presence = new RoomPresenceTracker();
        RestoreRooms();
    }

    private object GetRoomLock(string code) =>
        _roomLocks.GetOrAdd(code, _ => new object());

    public void MarkPlayerSeen(string roomCode, string playerId, DateTime seenAtUtc) =>
        _presence.MarkPlayerSeen(roomCode, playerId, seenAtUtc);

    public DateTime? GetPlayerLastSeen(string roomCode, string playerId) =>
        _presence.GetPlayerLastSeen(roomCode, playerId);

    public string GetPresenceStatus(string roomCode, string playerId, DateTime nowUtc) =>
        _presence.GetPresenceStatus(roomCode, playerId, nowUtc);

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

    public GameRoom? Find(string code) =>
        _rooms.TryGetValue(code.Trim(), out var room) ? room : null;

    public IReadOnlyList<GameRoom> GetRoomsSnapshot() => _rooms.Values.ToList();

    public void ConnectionOpened(string connectionId) =>
        _presence.ConnectionOpened(connectionId);

    public bool ConnectPlayer(string roomCode, string playerId, string connectionId)
    {
        var room = Find(roomCode);
        if (room is null || !_presence.IsConnectionOpen(connectionId))
        {
            return false;
        }

        var roomLock = GetRoomLock(room.Code);
        lock (roomLock)
        {
            room = Find(room.Code);
            if (room is null || room.GetPlayerById(playerId) is null)
            {
                return false;
            }

            return _presence.TryRegisterPlayerConnection(room.Code, playerId, connectionId);
        }
    }

    public void ConnectionClosed(string connectionId, DateTime? disconnectedAtUtc = null)
    {
        if (!_presence.TryRemoveConnection(connectionId, out var roomCode, out var playerId))
        {
            return;
        }

        var roomLock = GetRoomLock(roomCode);
        lock (roomLock)
        {
            _presence.MarkConnectionClosedLocked(roomCode, playerId, connectionId, disconnectedAtUtc);
        }
    }

    public IReadOnlyList<ExpiredPlayerDisconnect> ExpireDisconnectedPlayers(DateTime nowUtc)
    {
        var expired = new List<ExpiredPlayerDisconnect>();
        foreach (var (key, observedState) in _presence.GetConnectionSnapshot())
        {
            var roomLock = GetRoomLock(key.RoomCode);
            lock (roomLock)
            {
                if (!_presence.IsExpiredLocked(key, observedState, nowUtc, out var state))
                {
                    continue;
                }

                var room = Find(key.RoomCode);
                var disconnectedPlayer = room?.GetPlayerById(key.PlayerId);
                if (room is null || disconnectedPlayer is null)
                {
                    _presence.RemoveConnectionEntry(key);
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

                    _presence.MarkForfeitedLocked(key, state);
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
            _persistence.Save(room);
        }
    }

    public static string? GetRole(GameRoom room, string playerId) =>
        room.GetPlayerById(playerId)?.Role;

    private void RestoreRooms()
    {
        var nowUtc = DateTime.UtcNow;
        foreach (var room in _persistence.LoadActiveRooms())
        {
            _rooms.AddOrUpdate(room.Code, room, (_, _) =>
                throw new InvalidOperationException($"Duplicate room code {room.Code} in database."));

            foreach (var player in room.Players)
            {
                _presence.SeedDisconnectedPlayer(room.Code, player.PlayerId, nowUtc);
            }
        }
    }

    private void RemoveRoomLocked(GameRoom room)
    {
        _persistence.DeleteRoom(room.Code);
        _rooms.TryRemove(room.Code, out _);
        _presence.RemoveRoom(room.Code);
    }

    public sealed record ExpiredPlayerDisconnect(
        GameRoom Room,
        string PlayerId,
        string PlayerName,
        bool RoomClosed,
        bool MatchForfeited);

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
