using GuessWho.Server.Database;
using GuessWho.Server.Hubs;
using GuessWho.Server.Models;
using GuessWho.Server.Services;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace GuessWho.Server.Tests.Services;

public sealed class DeckBoardAndDisconnectionTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly IDbContextFactory<AppDbContext> _factory;

    public DeckBoardAndDisconnectionTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _factory = new PooledDbContextFactory<AppDbContext>(options);
        using var db = _factory.CreateDbContext();
        db.Database.EnsureCreated();
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public void DeckLayoutService_GetBoardSizeOptions_CoversThresholdsAndMultiples()
    {
        Assert.Empty(DeckLayoutService.GetBoardSizeOptions(0));
        Assert.Empty(DeckLayoutService.GetBoardSizeOptions(15));
        Assert.Empty(DeckLayoutService.GetBoardSizeOptions(DeckLayoutService.SamplingThreshold));

        var options26 = DeckLayoutService.GetBoardSizeOptions(26);
        Assert.Equal(new[] { 20, 25, 26 }, options26);

        var options30 = DeckLayoutService.GetBoardSizeOptions(30);
        Assert.Equal(new[] { 20, 25, 30 }, options30);

        var options33 = DeckLayoutService.GetBoardSizeOptions(33);
        Assert.Equal(new[] { 20, 25, 30, 33 }, options33);
    }

    [Fact]
    public void DeckLayoutService_ResolveBoardSize_CoversAllSelectionBranches()
    {
        // Below or equal to SamplingThreshold (25): always returns totalCardsInCategory
        Assert.Equal(0, DeckLayoutService.ResolveBoardSize(0, 10));
        Assert.Equal(12, DeckLayoutService.ResolveBoardSize(12, 5));
        Assert.Equal(12, DeckLayoutService.ResolveBoardSize(12, 30));
        Assert.Equal(25, DeckLayoutService.ResolveBoardSize(25, 10));
        Assert.Equal(25, DeckLayoutService.ResolveBoardSize(25, null));

        // Above SamplingThreshold (> 25): valid option, out-of-range options, and null
        Assert.Equal(20, DeckLayoutService.ResolveBoardSize(33, 20));
        Assert.Equal(30, DeckLayoutService.ResolveBoardSize(33, 30));
        Assert.Equal(33, DeckLayoutService.ResolveBoardSize(33, 33));
        Assert.Equal(25, DeckLayoutService.ResolveBoardSize(33, 5));
        Assert.Equal(25, DeckLayoutService.ResolveBoardSize(33, 999));
        Assert.Equal(25, DeckLayoutService.ResolveBoardSize(33, null));
    }

    [Fact]
    public void DeckLayoutService_BuildDeterministicBoard_HandlesEmptyNullAndShuffling()
    {
        Assert.Empty(DeckLayoutService.BuildDeterministicBoard(Array.Empty<Card>(), c => c.Id, 123));
        Assert.Empty(DeckLayoutService.BuildDeterministicBoard<Card>(null!, c => c.Id, 123));

        var smallCards = Enumerable.Range(1, 8)
            .Select(i => new Card { Id = $"c-{i}", Name = $"Card {i}", Category = "animals" })
            .ToList();

        var smallBoard = DeckLayoutService.BuildDeterministicBoard(smallCards, c => c.Id, 99, requestedBoardSize: 4);
        Assert.Equal(8, smallBoard.Count);

        var largeCards = Enumerable.Range(1, 30)
            .Select(i => new Card { Id = $"id-{i:D2}", Name = $"Card {i}", Category = "animals" })
            .ToList();

        var seed1 = DeckLayoutService.CreateRoundSeed("ROOM01", 1);
        var seed2 = DeckLayoutService.CreateRoundSeed("ROOM01", 2);

        var boardA = DeckLayoutService.BuildDeterministicBoard(largeCards, c => c.Id, seed1, 20);
        var boardB = DeckLayoutService.BuildDeterministicBoard(largeCards, c => c.Id, seed1, 20);
        var boardDifferentSeed = DeckLayoutService.BuildDeterministicBoard(largeCards, c => c.Id, seed2, 20);

        Assert.Equal(20, boardA.Count);
        Assert.Equal(boardA.Select(c => c.Id), boardB.Select(c => c.Id));
        Assert.NotEqual(boardA.Select(c => c.Id), boardDifferentSeed.Select(c => c.Id));
    }

    [Fact]
    public void BoardLayoutHelper_ApplyDeterministicBoard_CoversSeedCategoryAndAttributes()
    {
        var store = new GameRoomStore(_factory);
        var room = store.Create("Host");

        Assert.Throws<ArgumentNullException>(() =>
            BoardLayoutHelper.ApplyDeterministicBoard(null!, "animals", Array.Empty<Card>()));

        var cards = Enumerable.Range(1, 30)
            .Select(i => new Card
            {
                Id = $"card-{i:D2}",
                Name = $"Name {i}",
                Category = i % 2 == 0 ? "existing-cat" : "",
                Attributes = i % 2 == 0 ? new List<string> { "trait-a" } : null!
            })
            .ToList();

        // Explicit seed + requested size
        var appliedExplicit = BoardLayoutHelper.ApplyDeterministicBoard(
            room,
            "animals",
            cards,
            requestedBoardSize: 20,
            existingSeed: 4242);

        Assert.Equal(20, appliedExplicit.Count);
        Assert.Equal(4242, room.LayoutSeed);
        Assert.Equal(20, room.BoardSize);
        Assert.Equal("animals", room.Category);
        Assert.Equal(appliedExplicit.Select(c => c.Id).ToList(), room.BoardCardIds);
        Assert.All(appliedExplicit, c =>
        {
            Assert.False(string.IsNullOrWhiteSpace(c.Category));
            Assert.NotNull(c.Attributes);
        });

        // Auto-generated seed when existingSeed is null
        var appliedAuto = BoardLayoutHelper.ApplyDeterministicBoard(
            room,
            "animals",
            cards,
            requestedBoardSize: 25,
            existingSeed: null);

        Assert.Equal(25, appliedAuto.Count);
        Assert.NotNull(room.LayoutSeed);
        Assert.Equal(25, room.BoardSize);
    }

    [Fact]
    public void BoardLayoutHelper_ReconstructPersistedBoard_CoversAllFallbackBranches()
    {
        var store = new GameRoomStore(_factory);
        var room = store.Create("Host");

        Assert.Throws<ArgumentNullException>(() =>
            BoardLayoutHelper.ReconstructPersistedBoard(null!, Array.Empty<Card>()));

        var cards = Enumerable.Range(1, 10)
            .Select(i => new Card
            {
                Id = $"card-{i:D2}",
                Name = $"Card {i}",
                Category = "animals",
                Attributes = new List<string> { "attr" }
            })
            .ToList();

        BoardLayoutHelper.ApplyDeterministicBoard(room, "animals", cards, requestedBoardSize: 6, existingSeed: 100);

        // 1. Reconstruct from BoardCardIds (including a missing ID to test filtering)
        var desiredOrder = new List<string> { "card-05", "missing-id", "card-02", "card-08" };
        room.BoardCardIds = desiredOrder;
        var fromIds = BoardLayoutHelper.ReconstructPersistedBoard(room, cards);
        Assert.Equal(new[] { "card-05", "card-02", "card-08" }, fromIds.Select(c => c.Id).ToList());
        Assert.Equal(3, room.BoardSize);

        // 2. BoardCardIds has no matching catalog IDs -> falls back to room.Board and syncs BoardCardIds
        room.BoardCardIds = new List<string> { "does-not-exist-1", "does-not-exist-2" };
        var fromBoard = BoardLayoutHelper.ReconstructPersistedBoard(room, cards);
        Assert.Equal(room.Board.Count, fromBoard.Count);
        Assert.Equal(room.Board.Select(c => c.Id).ToList(), room.BoardCardIds);
        Assert.Equal(room.Board.Count, room.BoardSize);

        // 3. Both BoardCardIds and room.Board empty -> returns empty
        var emptyRoom = store.Create("Solo");
        emptyRoom.Board.Clear();
        emptyRoom.BoardCardIds.Clear();
        Assert.Empty(BoardLayoutHelper.ReconstructPersistedBoard(emptyRoom, cards));
        Assert.Empty(BoardLayoutHelper.ReconstructPersistedBoard(emptyRoom, Array.Empty<Card>()));
    }

    [Fact]
    public async Task GameDisconnectionService_StartAndStop_HandlesWaitingCloseAndPlayingForfeit()
    {
        var store = new GameRoomStore(_factory);
        var hubContext = new StubHubContext();
        var notifier = new GameTurnNotifier(hubContext);
        var service = new GameDisconnectionService(store, notifier, hubContext);

        var now = DateTime.UtcNow;

        // 1. Waiting room with expired disconnection -> RoomClosed
        var waitingRoom = store.Create("Solo");
        store.ConnectionOpened("w-conn");
        Assert.True(store.ConnectPlayer(waitingRoom.Code, waitingRoom.CreatorId, "w-conn"));
        store.ConnectionClosed("w-conn", now.AddSeconds(-40));

        // 2. Playing room where host disconnects past grace period -> guest wins via forfeit
        var playingRoom = store.Create("Host");
        var guestId = store.Join(playingRoom, "Guest")!;
        store.ExecuteAtomic(playingRoom.Code, r =>
        {
            r.Status = "Playing";
            r.TurnDeadlineAt = now.AddSeconds(30);
            return true;
        });

        store.ConnectionOpened("p-host");
        store.ConnectionOpened("p-guest");
        Assert.True(store.ConnectPlayer(playingRoom.Code, playingRoom.CreatorId, "p-host"));
        Assert.True(store.ConnectPlayer(playingRoom.Code, guestId, "p-guest"));
        store.ConnectionClosed("p-host", now.AddSeconds(-40));

        // 3. Another waiting room where player disconnected only 5s ago -> stays open
        var recentDisconnectRoom = store.Create("Recent");
        store.ConnectionOpened("r-conn");
        Assert.True(store.ConnectPlayer(recentDisconnectRoom.Code, recentDisconnectRoom.CreatorId, "r-conn"));
        store.ConnectionClosed("r-conn", now.AddSeconds(-5));

        await service.StartAsync(CancellationToken.None);
        await Task.Delay(1300);
        await service.StopAsync(CancellationToken.None);

        Assert.Null(store.Find(waitingRoom.Code));
        Assert.NotNull(store.Find(recentDisconnectRoom.Code));
        Assert.Equal("GameOver", playingRoom.Status);
        Assert.Equal(guestId, playingRoom.WinnerPlayerId);
        Assert.Contains("PlayerDisconnected", hubContext.SentEvents);
        Assert.Contains("RoomClosed", hubContext.SentEvents);
        Assert.Contains("GameOver", hubContext.SentEvents);
    }

    [Fact]
    public async Task GameDisconnectionService_ReconnectedPlayerBeforeGracePeriod_DoesNotExpire()
    {
        var store = new GameRoomStore(_factory);
        var hubContext = new StubHubContext();
        var notifier = new GameTurnNotifier(hubContext);
        var service = new GameDisconnectionService(store, notifier, hubContext);

        var now = DateTime.UtcNow;
        var room = store.Create("Host");
        var guestId = store.Join(room, "Guest")!;
        store.ExecuteAtomic(room.Code, r =>
        {
            r.Status = "Playing";
            r.TurnDeadlineAt = now.AddSeconds(30);
            return true;
        });

        store.ConnectionOpened("c1");
        store.ConnectionOpened("c2");
        Assert.True(store.ConnectPlayer(room.Code, room.CreatorId, "c1"));
        Assert.True(store.ConnectPlayer(room.Code, guestId, "c2"));

        // Disconnect host inside the 30s grace period, then reconnect before deadline passes
        store.ConnectionClosed("c1", now.AddSeconds(-5));
        store.ConnectionOpened("c1-reconnected");
        Assert.True(store.ConnectPlayer(room.Code, room.CreatorId, "c1-reconnected"));

        // Even past the original 30s window, the reconnected player should not be expired
        var expired = store.ExpireDisconnectedPlayers(now.AddSeconds(40));
        Assert.Empty(expired);

        await service.StartAsync(CancellationToken.None);
        await Task.Delay(1200);
        await service.StopAsync(CancellationToken.None);

        Assert.Equal("Playing", room.Status);
        Assert.Null(room.WinnerPlayerId);
    }

    private sealed class StubHubContext : IHubContext<GameHub>
    {
        public List<string> SentEvents { get; } = new();
        public IHubClients Clients { get; }
        public IGroupManager Groups => throw new NotImplementedException();

        public StubHubContext()
        {
            Clients = new StubHubClients(SentEvents);
        }
    }

    private sealed class StubHubClients(List<string> events) : IHubClients
    {
        public IClientProxy All => new StubClientProxy(events);
        public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => new StubClientProxy(events);
        public IClientProxy Client(string connectionId) => new StubClientProxy(events);
        public IClientProxy Clients(IReadOnlyList<string> connectionIds) => new StubClientProxy(events);
        public IClientProxy Group(string groupName) => new StubClientProxy(events);
        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => new StubClientProxy(events);
        public IClientProxy Groups(IReadOnlyList<string> groupNames) => new StubClientProxy(events);
        public IClientProxy User(string userId) => new StubClientProxy(events);
        public IClientProxy Users(IReadOnlyList<string> userIds) => new StubClientProxy(events);
    }

    private sealed class StubClientProxy(List<string> events) : IClientProxy
    {
        public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
        {
            events.Add(method);
            return Task.CompletedTask;
        }
    }
}