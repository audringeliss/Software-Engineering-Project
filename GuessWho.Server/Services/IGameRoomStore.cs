using GuessWho.Server.Database;

namespace GuessWho.Server.Services;

public interface IGameRoomStore
{
    void MarkPlayerSeen(string roomCode, string playerId, DateTime seenAtUtc);
    DateTime? GetPlayerLastSeen(string roomCode, string playerId);
    string GetPresenceStatus(string roomCode, string playerId, DateTime nowUtc);

    GameRoom Create(
        string creatorName,
        int maxPlayers = GameRoom.MinPlayers,
        string gameMode = "EveryoneVsEveryone",
        int? userId = null);

    GameRoom? Find(string code);
    IReadOnlyList<GameRoom> GetRoomsSnapshot();

    void ConnectionOpened(string connectionId);
    bool ConnectPlayer(string roomCode, string playerId, string connectionId);
    void ConnectionClosed(string connectionId, DateTime? disconnectedAtUtc = null);
    IReadOnlyList<GameRoomStore.ExpiredPlayerDisconnect> ExpireDisconnectedPlayers(DateTime nowUtc);

    string? Join(GameRoom room, string playerName, int? userId = null);
    bool StartMatchEarly(GameRoom room, string requestingPlayerId);
    bool SwitchTeam(GameRoom room, string requestingPlayerId);
    T? ExecuteAtomic<T>(string code, Func<GameRoom, T> action);
    void Save(GameRoom room);
}
