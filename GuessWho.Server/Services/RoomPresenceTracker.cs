using System.Collections.Concurrent;

namespace GuessWho.Server.Services;

public sealed class RoomPresenceTracker
{
    public static readonly TimeSpan ReconnectionGracePeriod = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan PresenceOnlineWindow = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan PresenceUnstableWindow = TimeSpan.FromSeconds(15);

    private readonly ConcurrentDictionary<string, byte> _connectedConnections = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, ConnectionMembership> _connectionMemberships = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<PlayerKey, PlayerConnectionState> _playerConnections = new();
    private readonly ConcurrentDictionary<PlayerKey, byte> _forfeitedPlayers = new();
    private readonly ConcurrentDictionary<PlayerKey, DateTime> _playerLastSeen = new();

    public void MarkPlayerSeen(string roomCode, string playerId, DateTime seenAtUtc) =>
        _playerLastSeen[CreatePresenceKey(roomCode, playerId)] = seenAtUtc;

    public DateTime? GetPlayerLastSeen(string roomCode, string playerId) =>
        _playerLastSeen.TryGetValue(CreatePresenceKey(roomCode, playerId), out var seenAt) ? seenAt : null;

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

    public void ConnectionOpened(string connectionId) =>
        _connectedConnections.TryAdd(connectionId, 0);

    public bool IsConnectionOpen(string connectionId) =>
        _connectedConnections.ContainsKey(connectionId);

    public bool TryRegisterPlayerConnection(string roomCode, string playerId, string connectionId)
    {
        var key = CreatePlayerKey(roomCode, playerId);
        if (_forfeitedPlayers.ContainsKey(key))
        {
            return false;
        }

        var membership = new ConnectionMembership(roomCode, playerId);
        if (_connectionMemberships.TryGetValue(connectionId, out var existingMembership) &&
            (existingMembership.RoomCode != membership.RoomCode ||
             !string.Equals(existingMembership.PlayerId, membership.PlayerId, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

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

    public bool TryRemoveConnection(string connectionId, out string roomCode, out string playerId)
    {
        _connectedConnections.TryRemove(connectionId, out _);
        if (!_connectionMemberships.TryRemove(connectionId, out var membership))
        {
            roomCode = string.Empty;
            playerId = string.Empty;
            return false;
        }

        roomCode = membership.RoomCode;
        playerId = membership.PlayerId;
        return true;
    }

    public void MarkConnectionClosedLocked(string roomCode, string playerId, string connectionId, DateTime? disconnectedAtUtc = null)
    {
        var key = CreatePlayerKey(roomCode, playerId);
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

    public IReadOnlyList<KeyValuePair<PlayerKey, PlayerConnectionState>> GetConnectionSnapshot() =>
        _playerConnections.ToArray();

    public bool IsExpiredLocked(PlayerKey key, PlayerConnectionState observedState, DateTime nowUtc, out PlayerConnectionState state)
    {
        if (!_playerConnections.TryGetValue(key, out var currentState) ||
            !ReferenceEquals(currentState, observedState) ||
            currentState.ConnectionIds.Count > 0 ||
            currentState.DisconnectedUntilUtc is not DateTime deadline ||
            deadline > nowUtc ||
            currentState.IsFinalized)
        {
            state = observedState;
            return false;
        }

        state = currentState;
        return true;
    }

    public void RemoveConnectionEntry(PlayerKey key) =>
        _playerConnections.TryRemove(key, out _);

    public void MarkForfeitedLocked(PlayerKey key, PlayerConnectionState state)
    {
        state.IsFinalized = true;
        state.DisconnectedUntilUtc = null;
        _forfeitedPlayers[key] = 0;
    }

    public void SeedDisconnectedPlayer(string roomCode, string playerId, DateTime nowUtc)
    {
        _playerConnections[CreatePlayerKey(roomCode, playerId)] = new PlayerConnectionState
        {
            DisconnectedUntilUtc = nowUtc.Add(ReconnectionGracePeriod)
        };
    }

    public void RemoveRoom(string roomCode)
    {
        var normalizedCode = roomCode.ToUpperInvariant();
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
            if (string.Equals(membership.RoomCode, roomCode, StringComparison.OrdinalIgnoreCase))
            {
                _connectionMemberships.TryRemove(connectionId, out _);
            }
        }
    }

    private static PlayerKey CreatePresenceKey(string roomCode, string playerId) =>
        new(roomCode.Trim().ToUpperInvariant(), playerId.Trim().ToLowerInvariant());

    private static PlayerKey CreatePlayerKey(string roomCode, string playerId) =>
        new(roomCode.ToUpperInvariant(), playerId.ToUpperInvariant());

    public readonly record struct PlayerKey(string RoomCode, string PlayerId);
    private sealed record ConnectionMembership(string RoomCode, string PlayerId);

    public sealed class PlayerConnectionState
    {
        public HashSet<string> ConnectionIds { get; } = new(StringComparer.Ordinal);
        public DateTime? DisconnectedUntilUtc { get; set; }
        public bool IsFinalized { get; set; }
    }
}
