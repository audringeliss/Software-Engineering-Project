using GuessWho.Server.Database;
using GuessWho.Server.Models;
using GuessWho.Server.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace GuessWho.Server.Tests.Services;

public sealed class PlayerStatsTests : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly IDbContextFactory<AppDbContext> _factory;

    public PlayerStatsTests()
    {
        _connection.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;
        _factory = new PooledDbContextFactory<AppDbContext>(options);
        using var db = _factory.CreateDbContext();
        db.Database.EnsureCreated();
    }

    [Fact]
    public async Task CompletedMatchesAreRecordedOnceAndAggregatedForLinkedUsers()
    {
        int creatorUserId;
        int joinerUserId;
        using (var db = _factory.CreateDbContext())
        {
            var creator = new User { Username = "creator", Email = "creator@example.com" };
            var joiner = new User { Username = "joiner", Email = "joiner@example.com" };
            db.Users.AddRange(creator, joiner);
            db.SaveChanges();
            creatorUserId = creator.Id;
            joinerUserId = joiner.Id;
        }

        var roomStore = new GameRoomStore(_factory);
        var firstRoom = roomStore.Create("Creator", userId: creatorUserId);
        var firstJoinerId = roomStore.Join(firstRoom, "Joiner", joinerUserId)!;
        CompleteGame(roomStore, firstRoom.Code, firstRoom.CreatorId, firstRoom.CreatorId, "animals", 2);
        roomStore.ExecuteAtomic(firstRoom.Code, _ => true);

        var secondRoom = roomStore.Create("Creator", userId: creatorUserId);
        var secondJoinerId = roomStore.Join(secondRoom, "Joiner", joinerUserId)!;
        CompleteGame(roomStore, secondRoom.Code, secondRoom.CreatorId, secondJoinerId, "animals", 3);

        var creatorStats = await new PlayerStatsService(_factory).GetForUserAsync(creatorUserId, CancellationToken.None);
        var joinerStats = await new PlayerStatsService(_factory).GetForUserAsync(joinerUserId, CancellationToken.None);

        Assert.Equal(2, creatorStats.GamesPlayed);
        Assert.Equal(1, creatorStats.Wins);
        Assert.Equal(1, creatorStats.Losses);
        Assert.Equal(0.5, creatorStats.WinRate);
        Assert.Equal(2d, creatorStats.AverageQuestionsPerWin!.Value);
        Assert.Equal(new PlayerCategoryStatsResponse("animals", 2), Assert.Single(creatorStats.MostPlayedCategories));

        Assert.Equal(2, joinerStats.GamesPlayed);
        Assert.Equal(1, joinerStats.Wins);
        Assert.Equal(1, joinerStats.Losses);
        Assert.Equal(0.5, joinerStats.WinRate);
        Assert.Equal(3d, joinerStats.AverageQuestionsPerWin!.Value);

        using var verifyDb = _factory.CreateDbContext();
        Assert.Equal(4, verifyDb.PlayerGameResults.Count());
    }

    [Fact]
    public async Task FourPlayerMatchRecordsWinOnlyForTheWinner()
    {
        var userIds = new List<int>();
        using (var db = _factory.CreateDbContext())
        {
            var users = Enumerable.Range(1, 4)
                .Select(index => new User { Username = $"player{index}", Email = $"player{index}@example.com" })
                .ToList();
            db.Users.AddRange(users);
            db.SaveChanges();
            userIds.AddRange(users.Select(user => user.Id));
        }

        var roomStore = new GameRoomStore(_factory);
        var room = roomStore.Create("Player1", maxPlayers: 4, userId: userIds[0]);
        var playerIds = new List<string> { room.CreatorId };
        for (var index = 1; index < 4; index++)
        {
            playerIds.Add(roomStore.Join(room, $"Player{index + 1}", userIds[index])!);
        }

        CompleteGame(roomStore, room.Code, room.CreatorId, playerIds[2], "animals", 4);

        var service = new PlayerStatsService(_factory);
        for (var index = 0; index < 4; index++)
        {
            var stats = await service.GetForUserAsync(userIds[index], CancellationToken.None);
            Assert.Equal(1, stats.GamesPlayed);
            Assert.Equal(index == 2 ? 1 : 0, stats.Wins);
        }
    }

    private static void CompleteGame(
        GameRoomStore roomStore,
        string roomCode,
        string creatorId,
        string winnerPlayerId,
        string category,
        int questionCount)
    {
        roomStore.ExecuteAtomic(roomCode, room =>
        {
            room.Category = category;
            room.QuestionsAskedCount = questionCount;
            for (var index = 0; index < questionCount; index++)
            {
                room.QuestionHistory.Add(new RoomQuestionHistoryResponse(
                    $"Question {index}",
                    "Yes",
                    "creator",
                    creatorId));
            }

            room.WinnerPlayerId = winnerPlayerId;
            room.Status = "GameOver";
            return true;
        });
    }

    public void Dispose() => _connection.Dispose();
}
