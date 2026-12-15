using GuessWho.Server.Database;
using GuessWho.Server.Models;
using GuessWho.Server.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace GuessWho.Server.Tests.Services;

public sealed partial class GameRoomAndEngineBranchTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly IDbContextFactory<AppDbContext> _factory;

    public GameRoomAndEngineBranchTests()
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

    public void Dispose()
    {
        _connection.Dispose();
    }

    [Fact]
    public void GameEngine_ProcessAnswerAndFilter_CoversBothTrueAndFalseBranches()
    {
        var cards = new List<Card>
        {
            new() { Id = "c1", Name = "Dog", Attributes = ["fur", "tail"], IsFlipped = false },
            new() { Id = "c2", Name = "Snake", Attributes = ["scales"], IsFlipped = false }
        };

        var engine = new GameEngine(cards);
        engine.ProcessAnswer("fur", true);

        Assert.False(cards[0].IsFlipped);
        Assert.True(cards[1].IsFlipped);

        var unflippedOnly = engine.GetFilteredCards(includeFlipped: false);
        Assert.Single(unflippedOnly);
        Assert.Equal("c1", unflippedOnly[0].Id);

        var allCards = engine.GetFilteredCards(includeFlipped: true);
        Assert.Equal(2, allCards.Count);

        cards[0].IsFlipped = false;
        cards[1].IsFlipped = false;

        engine.ProcessAnswer("fur", false);
        Assert.True(cards[0].IsFlipped);
        Assert.False(cards[1].IsFlipped);

        var remaining = engine.GetRemainingTarget();
        Assert.NotNull(remaining);
        Assert.Equal("c2", remaining!.Id);
    }

    [Fact]
    public void GameRoom_ExpiredTurnDeadline_AdvancesTurnAndClearsPendingQuestion()
    {
        var store = new GameRoomStore(_factory);

        var room = store.Create("Host");
        var hostId = room.CreatorId;
        var guestId = store.Join(room, "Guest");
        Assert.NotNull(guestId);

        var now = DateTime.UtcNow;
        room.Status = "Playing";
        room.CurrentTurnPlayerId = hostId;
        room.CurrentTurnRole = "creator";
        room.PendingQuestion = "Is it big?";
        room.PendingQuestionAskedByPlayerId = hostId;
        room.PendingQuestionAskedByRole = "creator";
        room.PendingQuestionTargetPlayerId = guestId;
        room.TurnDeadlineAt = now.AddSeconds(-5);

        var timedOut = room.AdvanceExpiredTurn(now);

        Assert.NotNull(timedOut);
        Assert.Equal("joiner", timedOut!.TimedOutRole);
        Assert.Equal("joiner", room.CurrentTurnRole);
        Assert.Equal(guestId, room.CurrentTurnPlayerId);
        Assert.Null(room.PendingQuestion);
        Assert.Equal(now.AddSeconds(GameRoom.TurnDurationSeconds), room.TurnDeadlineAt);
    }
}