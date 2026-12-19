using System.Diagnostics.Metrics;
using GuessWho.Server.Database;
using GuessWho.Server.Hubs;
using GuessWho.Server.Models;
using GuessWho.Server.Services;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace GuessWho.Server.Tests.Unit;

public sealed class GameHubGuessTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly GameRoomStore _store;
    private readonly TestMeterFactory _meterFactory;
    private readonly GameHub _hub;
    private readonly IHubCallerClients _clients = Substitute.For<IHubCallerClients>();
    private readonly IGroupManager _groups = Substitute.For<IGroupManager>();
    private readonly ISingleClientProxy _caller = Substitute.For<ISingleClientProxy>();
    private readonly IClientProxy _group = Substitute.For<IClientProxy>();

    public GameHubGuessTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;
        var factory = new PooledDbContextFactory<AppDbContext>(options);
        using (var db = factory.CreateDbContext())
        {
            db.Database.EnsureCreated();
        }

        _store = new GameRoomStore(factory);
        _meterFactory = new TestMeterFactory();
        var metrics = new GuessWhoMetrics(_meterFactory);

        _clients.Caller.Returns(_caller);
        _clients.Group(Arg.Any<string>()).Returns(_group);
        var context = Substitute.For<HubCallerContext>();
        context.ConnectionId.Returns("conn-1");
        _hub = new GameHub(
            _store,
            new GameTurnNotifier(Substitute.For<IHubContext<GameHub>>()),
            metrics,
            NullLogger<GameHub>.Instance)
        {
            Clients = _clients,
            Groups = _groups,
            Context = context
        };
    }

    public void Dispose()
    {
        _hub.Dispose();
        _meterFactory.Dispose();
        _connection.Dispose();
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

    private GameRoom StartMatch(string mode, int playerCount)
    {
        var room = _store.Create("Player0", playerCount, mode);
        for (var i = 1; i < playerCount; i++)
        {
            Assert.NotNull(_store.Join(room, $"Player{i}"));
        }

        return _store.ExecuteAtomic(room.Code, r =>
        {
            r.Category = "animals";
            r.Board = Enumerable.Range(0, 6)
                .Select(i => new Card { Id = $"c{i}", Name = $"Card {i}", Category = "animals", ImageUrl = $"c{i}.png" })
                .ToList();
            r.BoardCardIds = r.Board.Select(c => c.Id).ToList();
            r.BoardSize = r.Board.Count;
            foreach (var player in r.GetOrderedPlayers())
            {
                player.TargetCardId = $"c{player.SeatIndex}";
            }

            r.Status = "Playing";
            r.SetCurrentTurnPlayer(r.GetOrderedPlayers()[0].PlayerId);
            r.TurnDeadlineAt = DateTime.UtcNow.AddMinutes(1);
            return r;
        })!;
    }

    private static string IdOf(GameRoom room, int seat) => room.GetOrderedPlayers()[seat].PlayerId;

    private Task AssertRejected() =>
        _caller.Received(1).SendCoreAsync("GuessResult", Arg.Any<object?[]>(), Arg.Any<CancellationToken>());

    private Task AssertGameOver(int times) =>
        _group.Received(times).SendCoreAsync("GameOver", Arg.Any<object?[]>(), Arg.Any<CancellationToken>());

    [Fact]
    public async Task WrongGuess_RecordsTheCardAndPassesTheTurn()
    {
        var room = StartMatch("EveryoneVsEveryone", 2);

        await _hub.SubmitGuess(room.Code, IdOf(room, 0), "C4");

        var updated = _store.Find(room.Code)!;
        Assert.Equal("Playing", updated.Status);
        Assert.Equal(IdOf(room, 1), updated.CurrentTurnPlayerId);
        Assert.Equal("c4", updated.LastWrongGuessCardId);
        Assert.Equal("Card 4", updated.LastWrongGuessCardName);
        Assert.Equal(IdOf(room, 1), updated.LastWrongGuessTargetPlayerId);
        Assert.NotNull(updated.LastWrongGuessId);
        Assert.Equal(0, updated.GetOrderedPlayers()[0].Score);
        await AssertGameOver(0);
    }

    [Fact]
    public async Task WrongGuess_InDetectiveMode_CostsPointsEvenForAnUnknownCard()
    {
        var room = StartMatch("MysteryDetective", 3);

        await _hub.SubmitGuess(room.Code, IdOf(room, 0), "missing", IdOf(room, 2));

        var updated = _store.Find(room.Code)!;
        Assert.Equal(-GameRoom.MysteryDetectiveWrongGuessPenalty, updated.GetOrderedPlayers()[0].Score);
        Assert.Equal("missing", updated.LastWrongGuessCardId);
        Assert.Equal("that character", updated.LastWrongGuessCardName);
    }

    [Fact]
    public async Task CorrectGuess_WithRivalsRemaining_ScoresAndContinues()
    {
        var room = StartMatch("EveryoneVsEveryone", 3);

        await _hub.SubmitGuess(room.Code, IdOf(room, 0), "c1", IdOf(room, 1));

        var updated = _store.Find(room.Code)!;
        Assert.Equal("Playing", updated.Status);
        Assert.Equal(1, updated.GetOrderedPlayers()[0].Score);
        Assert.Contains(IdOf(room, 1), updated.GetOrderedPlayers()[0].GuessedTargetPlayerIds);
        Assert.Equal(IdOf(room, 1), updated.CurrentTurnPlayerId);
        await AssertGameOver(0);
    }

    [Theory]
    [InlineData(GameRoom.MysteryDetectiveBonusQuestionThreshold, 2)]
    [InlineData(GameRoom.MysteryDetectiveBonusQuestionThreshold + 1, 1)]
    public async Task CorrectDetectiveGuess_OnlyAwardsBonusWithinTheQuestionLimit(int questionsAsked, double expectedScore)
    {
        var room = StartMatch("MysteryDetective", 3);
        _store.ExecuteAtomic(room.Code, r =>
        {
            for (var i = 0; i < questionsAsked; i++)
            {
                r.QuestionHistory.Add(new RoomQuestionHistoryResponse($"Q{i}", "true", "creator", IdOf(r, 0), IdOf(r, 1)));
            }

            return r;
        });

        await _hub.SubmitGuess(room.Code, IdOf(room, 0), "c1", IdOf(room, 1));

        var updated = _store.Find(room.Code)!;
        Assert.Equal(expectedScore, updated.GetOrderedPlayers()[0].Score);
        Assert.Equal(expectedScore - 1, updated.GetBonusPoints(IdOf(room, 0)));
        Assert.Equal("Playing", updated.Status);
    }

    [Fact]
    public async Task DetectiveMatch_EndsWhenEveryoneHasGuessed_AndTheHighestScoreWins()
    {
        var room = StartMatch("MysteryDetective", 2);
        _store.ExecuteAtomic(room.Code, r =>
        {
            r.GetOrderedPlayers()[1].GuessedTargetPlayerIds.Add(IdOf(r, 0));
            r.GetOrderedPlayers()[1].Score = 10;
            return r;
        });

        await _hub.SubmitGuess(room.Code, IdOf(room, 0), "c1");

        var updated = _store.Find(room.Code)!;
        Assert.Equal("GameOver", updated.Status);
        Assert.Equal(IdOf(room, 1), updated.WinnerPlayerId);
        Assert.Null(updated.TurnDeadlineAt);
        await AssertGameOver(1);
    }

    [Fact]
    public async Task TeamMatch_EndsWhenTeammatesHaveGuessedBothRivals()
    {
        var room = StartMatch("TeamGuessWho", 4);
        _store.ExecuteAtomic(room.Code, r =>
        {
            r.GetOrderedPlayers()[2].GuessedTargetPlayerIds.Add(IdOf(r, 1));
            return r;
        });

        await _hub.SubmitGuess(room.Code, IdOf(room, 0), "c3");

        var updated = _store.Find(room.Code)!;
        Assert.Equal("GameOver", updated.Status);
        Assert.Equal(IdOf(room, 0), updated.WinnerPlayerId);
        Assert.True(updated.HasTeamGuessedAllRivals("teamA"));
        await AssertGameOver(1);
    }

    [Fact]
    public async Task TeamMatch_RejectsGuessingATeammateOrAnAlreadySolvedRival()
    {
        var room = StartMatch("TeamGuessWho", 4);
        _store.ExecuteAtomic(room.Code, r =>
        {
            r.GetOrderedPlayers()[2].GuessedTargetPlayerIds.Add(IdOf(r, 1));
            return r;
        });

        await _hub.SubmitGuess(room.Code, IdOf(room, 0), "c2", IdOf(room, 2));
        await AssertRejected();
        _caller.ClearReceivedCalls();

        await _hub.SubmitGuess(room.Code, IdOf(room, 0), "c1", IdOf(room, 1));
        await AssertRejected();
        Assert.Equal(IdOf(room, 0), _store.Find(room.Code)!.CurrentTurnPlayerId);
    }

    [Theory]
    [InlineData("status")]
    [InlineData("turn")]
    [InlineData("question")]
    [InlineData("no-deadline")]
    [InlineData("expired")]
    public async Task Guess_IsRejectedWhenTheRoomIsNotReadyForIt(string reason)
    {
        var room = StartMatch("EveryoneVsEveryone", 2);
        _store.ExecuteAtomic(room.Code, r =>
        {
            switch (reason)
            {
                case "status": r.Status = "SelectingTarget"; break;
                case "turn": r.SetCurrentTurnPlayer(IdOf(r, 1)); break;
                case "question": r.PendingQuestion = "Is it big?"; break;
                case "no-deadline": r.TurnDeadlineAt = null; break;
                default: r.TurnDeadlineAt = DateTime.UtcNow.AddSeconds(-1); break;
            }

            return r;
        });

        await _hub.SubmitGuess(room.Code, IdOf(room, 0), "c1");

        await AssertRejected();
        Assert.Equal(0, _store.Find(room.Code)!.GetOrderedPlayers()[0].Score);
    }

    [Fact]
    public async Task JoinRoom_InTeamMode_AddsTheConnectionToTheTeamGroup()
    {
        var room = StartMatch("TeamGuessWho", 4);
        await _hub.OnConnectedAsync();

        await _hub.JoinRoom(room.Code, IdOf(room, 1));

        await _groups.Received(1).AddToGroupAsync("conn-1", room.Code, Arg.Any<CancellationToken>());
        await _groups.Received(1).AddToGroupAsync("conn-1", $"{room.Code}:teamB", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task JoinRoom_RejectsConnectionsThatWereNeverOpened()
    {
        var room = StartMatch("EveryoneVsEveryone", 2);

        await Assert.ThrowsAsync<HubException>(() => _hub.JoinRoom(room.Code, IdOf(room, 0)));
    }

    [Theory]
    [InlineData("TeamGuessWho", 4, "TEAM", ":teamA")]
    [InlineData("TeamGuessWho", 4, "all", "")]
    [InlineData("EveryoneVsEveryone", 2, "team", "")]
    public async Task SendRoomMessage_OnlyUsesTheTeamGroupForTeamScope(string mode, int players, string scope, string suffix)
    {
        var room = StartMatch(mode, players);

        await _hub.SendRoomMessage(room.Code, IdOf(room, 0), " hello ", scope);

        _clients.Received(1).Group(room.Code + suffix);
        await _group.Received(1).SendCoreAsync("RoomMessage", Arg.Any<object?[]>(), Arg.Any<CancellationToken>());
    }
}