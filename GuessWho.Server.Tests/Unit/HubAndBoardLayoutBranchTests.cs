using System.Diagnostics.Metrics;
using GuessWho.Server.Hubs;
using GuessWho.Server.Models;
using GuessWho.Server.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace GuessWho.Server.Tests.Unit;

[Collection("IntegrationTests")]
public sealed class HubAndBoardLayoutBranchTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public HubAndBoardLayoutBranchTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(12)]
    [InlineData(20)]
    [InlineData(25)]
    [InlineData(30)]
    public void BoardLayoutHelper_DeterministicAndReconstruct_CoversSizesAndPositions(int count)
    {
        using var scope = _factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<GameRoomStore>();
        var room = store.Create($"Layout{count}");

        var cards = Enumerable.Range(0, count)
            .Select(i => new Card
            {
                Id = $"c-{i}",
                Name = $"Card {i}",
                Category = "animals",
                Attributes = new List<string> { "attr" }
            })
            .ToList();

        var applied = BoardLayoutHelper.ApplyDeterministicBoard(
            room,
            "animals",
            cards,
            requestedBoardSize: count > 25 ? 25 : null,
            existingSeed: 777);

        Assert.Equal(applied.Count, room.Board.Count);

        var reconstructed = BoardLayoutHelper.ReconstructPersistedBoard(room, cards);
        Assert.Equal(applied.Count, reconstructed.Count);
    }

    [Fact]
    public async Task GameHub_JoinLeaveReconnectMessageGuessAndErrors_ExercisesHubBranches()
    {
        using var scope = _factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<GameRoomStore>();
        var hubContext = scope.ServiceProvider.GetRequiredService<IHubContext<GameHub>>();
        var notifier = new GameTurnNotifier(hubContext);
        using var meterFactory = new TestMeterFactory();
        var metrics = new GuessWhoMetrics(meterFactory);

        var room = store.Create("HubHost", 2, "Classic");
        var guestId = store.Join(room, "HubGuest")!;

        var groups = new StubGroupManager();
        var clients = new StubHubCallerClients();

        var hub = new GameHub(store, notifier, metrics, NullLogger<GameHub>.Instance)
        {
            Groups = groups,
            Clients = clients,
            Context = new StubHubCallerContext("conn-1")
        };

        await hub.OnConnectedAsync();

        await Assert.ThrowsAnyAsync<HubException>(() => hub.JoinRoom("", room.CreatorId));
        await Assert.ThrowsAnyAsync<HubException>(() => hub.JoinRoom("NOPE99", room.CreatorId));

        store.ConnectionOpened("conn-1");
        await hub.JoinRoom(room.Code, room.CreatorId);
        Assert.Contains(groups.Added, g => g.GroupName == room.Code && g.ConnectionId == "conn-1");

        store.ConnectionOpened("conn-2");
        hub.Context = new StubHubCallerContext("conn-2");
        await hub.JoinRoom(room.Code, guestId);

        await Assert.ThrowsAnyAsync<HubException>(() => hub.SendRoomMessage(room.Code, guestId, "   ", "all"));
        await Assert.ThrowsAnyAsync<HubException>(() => hub.SendRoomMessage(room.Code, guestId, new string('x', 501), "all"));
        await hub.SendRoomMessage(room.Code, guestId, "Hello in hub!", "all");
        Assert.Contains(clients.SentMethods, m => m == "RoomMessage");

        await hub.SubmitGuess(room.Code, guestId, "non-existent-card");
        Assert.Contains(clients.SentMethods, m => m == "GuessResult");

        store.ConnectionOpened("conn-1-reconnected");
        hub.Context = new StubHubCallerContext("conn-1-reconnected");
        await hub.JoinRoom(room.Code, room.CreatorId);

        hub.Context = new StubHubCallerContext("conn-2");
        await hub.OnDisconnectedAsync(null);

        hub.Context = new StubHubCallerContext("conn-1-reconnected");
        await hub.OnDisconnectedAsync(new InvalidOperationException("Simulated drop"));

        hub.Context = new StubHubCallerContext("unknown-conn");
        await hub.OnDisconnectedAsync(null);
    }

    private sealed class TestMeterFactory : IMeterFactory
    {
        private readonly List<Meter> _meters = [];

        public Meter Create(MeterOptions options)
        {
            var meter = new Meter(options);
            _meters.Add(meter);
            return meter;
        }

        public void Dispose()
        {
            foreach (var meter in _meters)
            {
                meter.Dispose();
            }
        }
    }

    private sealed class StubGroupManager : IGroupManager
    {
        public List<(string ConnectionId, string GroupName)> Added { get; } = [];
        public List<(string ConnectionId, string GroupName)> Removed { get; } = [];

        public Task AddToGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
        {
            Added.Add((connectionId, groupName));
            return Task.CompletedTask;
        }

        public Task RemoveFromGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
        {
            Removed.Add((connectionId, groupName));
            return Task.CompletedTask;
        }
    }

    private sealed class StubHubCallerClients : IHubCallerClients
    {
        public List<string> SentMethods { get; } = [];
        private readonly IClientProxy _proxy;

        public StubHubCallerClients()
        {
            _proxy = new RecordingClientProxy(SentMethods);
        }

        public IClientProxy All => _proxy;
        public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => _proxy;
        public IClientProxy Caller => _proxy;
        public IClientProxy Client(string connectionId) => _proxy;
        public IClientProxy Clients(IReadOnlyList<string> connectionIds) => _proxy;
        public IClientProxy Group(string groupName) => _proxy;
        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => _proxy;
        public IClientProxy Groups(IReadOnlyList<string> groupNames) => _proxy;
        public IClientProxy Others => _proxy;
        public IClientProxy OthersInGroup(string groupName) => _proxy;
        public IClientProxy User(string userId) => _proxy;
        public IClientProxy Users(IReadOnlyList<string> userIds) => _proxy;
    }

    private sealed class RecordingClientProxy(List<string> sentMethods) : IClientProxy
    {
        public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
        {
            sentMethods.Add(method);
            return Task.CompletedTask;
        }
    }

    private sealed class StubHubCallerContext(string connectionId) : HubCallerContext
    {
        public override string ConnectionId => connectionId;
        public override string? UserIdentifier => null;
        public override System.Security.Claims.ClaimsPrincipal? User => null;
        public override IDictionary<object, object?> Items { get; } = new Dictionary<object, object?>();
        public override Microsoft.AspNetCore.Http.Features.IFeatureCollection Features { get; } =
            new Microsoft.AspNetCore.Http.Features.FeatureCollection();
        public override CancellationToken ConnectionAborted => CancellationToken.None;
        public override void Abort() { }
    }
}