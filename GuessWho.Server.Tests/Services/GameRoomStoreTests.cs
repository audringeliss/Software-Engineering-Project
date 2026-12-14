using GuessWho.Server.Database;
using GuessWho.Server.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace GuessWho.Server.Tests.Services;

public sealed class GameRoomStoreTests
{
    private readonly IDbContextFactory<AppDbContext> _factory;

    public GameRoomStoreTests()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        _factory = new PooledDbContextFactory<AppDbContext>(options);
        using var db = _factory.CreateDbContext();
        db.Database.EnsureCreated();
    }

    [Fact]
    public void Create_GeneratesValidRoomWithCorrectDefaults()
    {
        var store = new GameRoomStore(_factory);
        var room = store.Create("HostPlayer");

        Assert.NotNull(room);
        Assert.Equal(6, room.Code.Length);
        Assert.Equal("HostPlayer", room.CreatorName);
        Assert.Equal("WaitingForPlayer", room.Status);
    }

    [Fact]
    public void Join_SucceedsForEmptyRoomAndUpdatesStatus()
    {
        var store = new GameRoomStore(_factory);
        var room = store.Create("HostPlayer");

        var joinerId = store.Join(room, "GuestPlayer");

        Assert.NotNull(joinerId);
        Assert.Equal("GuestPlayer", room.JoinerName);
        Assert.Equal("WaitingForCategory", room.Status);
    }

    [Fact]
    public void Join_ReturnsNullWhenRoomIsAlreadyFull()
    {
        var store = new GameRoomStore(_factory);
        var room = store.Create("HostPlayer");

        store.Join(room, "FirstGuest");
        var secondJoinerId = store.Join(room, "SecondGuest");

        Assert.Null(secondJoinerId);
    }

    [Fact]
    public async Task ConcurrentRoomUpdatesAreThreadSafe()
    {
        var store = new GameRoomStore(_factory);
        var room = store.Create("HostPlayer");

        var tasks = Enumerable.Range(0, 30).Select(_ => Task.Run(() =>
        {
            store.ExecuteAtomic(room.Code, r =>
            {
                r.GetPlayerById(r.CreatorId)!.FlippedCardIds.Add(Guid.NewGuid().ToString());
                return true;
            });
        }));

        await Task.WhenAll(tasks);

        var finalRoom = store.Find(room.Code);
        Assert.NotNull(finalRoom);
        Assert.Equal(30, finalRoom.GetPlayerById(finalRoom.CreatorId)!.FlippedCardIds.Count);
        Assert.Equal(30, finalRoom.CreatorFlippedCardIds.Count);
    }

    [Fact]
    public void PresenceStatusReflectsHowRecentlyThePlayerWasSeen()
    {
        var store = new GameRoomStore(_factory);
        var room = store.Create("HostPlayer");
        var guestId = store.Join(room, "GuestPlayer")!;
        var seenAt = DateTime.UtcNow;

        Assert.Equal("offline", store.GetPresenceStatus(room.Code, guestId, seenAt));

        store.MarkPlayerSeen(room.Code.ToLowerInvariant(), guestId.ToUpperInvariant(), seenAt);

        Assert.Equal("online", store.GetPresenceStatus(room.Code, guestId, seenAt.AddSeconds(4)));
        Assert.Equal("unstable", store.GetPresenceStatus(room.Code, guestId, seenAt.AddSeconds(10)));
        Assert.Equal("offline", store.GetPresenceStatus(room.Code, guestId, seenAt.AddSeconds(20)));
    }

    [Fact]
    public void ReconnectingWithinGracePeriodCancelsPendingDisconnect()
    {
        var store = new GameRoomStore(_factory);
        var room = store.Create("HostPlayer");
        var playerId = room.CreatorId;
        var disconnectedAt = DateTime.UtcNow;

        store.ConnectionOpened("first-connection");
        Assert.True(store.ConnectPlayer(room.Code, playerId, "first-connection"));
        store.ConnectionClosed("first-connection", disconnectedAt);

        Assert.Empty(store.ExpireDisconnectedPlayers(disconnectedAt.Add(GameRoomStore.ReconnectionGracePeriod).AddTicks(-1)));

        store.ConnectionOpened("reconnected");
        Assert.True(store.ConnectPlayer(room.Code, playerId, "reconnected"));
        Assert.Empty(store.ExpireDisconnectedPlayers(disconnectedAt.Add(GameRoomStore.ReconnectionGracePeriod).AddSeconds(1)));
        Assert.NotNull(store.Find(room.Code));
    }

    [Fact]
    public void ExpiredDisconnectForfeitsActiveMatchAndRejectsLateReconnect()
    {
        var store = new GameRoomStore(_factory);
        var room = store.Create("HostPlayer");
        var opponentId = store.Join(room, "GuestPlayer")!;
        store.ExecuteAtomic(room.Code, currentRoom =>
        {
            currentRoom.Status = "Playing";
            return true;
        });

        store.ConnectionOpened("disconnected-player");
        store.ConnectionOpened("opponent");
        Assert.True(store.ConnectPlayer(room.Code, room.CreatorId, "disconnected-player"));
        Assert.True(store.ConnectPlayer(room.Code, opponentId, "opponent"));
        var disconnectedAt = DateTime.UtcNow;
        store.ConnectionClosed("disconnected-player", disconnectedAt);

        var expired = store.ExpireDisconnectedPlayers(disconnectedAt.Add(GameRoomStore.ReconnectionGracePeriod));

        var resolution = Assert.Single(expired);
        Assert.False(resolution.RoomClosed);
        Assert.True(resolution.MatchForfeited);
        Assert.Equal("GameOver", resolution.Room.Status);
        Assert.Equal(opponentId, resolution.Room.WinnerPlayerId);
        Assert.Null(resolution.Room.TurnDeadlineAt);

        store.ConnectionOpened("late-reconnect");
        Assert.False(store.ConnectPlayer(room.Code, room.CreatorId, "late-reconnect"));
    }

    [Fact]
    public void ExpiredDisconnectClosesAndDeletesAbandonedWaitingRoom()
    {
        var store = new GameRoomStore(_factory);
        var room = store.Create("HostPlayer");
        store.ConnectionOpened("waiting-player");
        Assert.True(store.ConnectPlayer(room.Code, room.CreatorId, "waiting-player"));
        var disconnectedAt = DateTime.UtcNow;
        store.ConnectionClosed("waiting-player", disconnectedAt);

        var expired = store.ExpireDisconnectedPlayers(disconnectedAt.Add(GameRoomStore.ReconnectionGracePeriod));

        var resolution = Assert.Single(expired);
        Assert.True(resolution.RoomClosed);
        Assert.False(resolution.MatchForfeited);
        Assert.Null(store.Find(room.Code));
        using var db = _factory.CreateDbContext();
        Assert.False(db.GameRooms.Any(entity => entity.Code == room.Code));
    }
}