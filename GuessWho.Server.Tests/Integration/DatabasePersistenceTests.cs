using GuessWho.Server.Database;
using GuessWho.Server.Models;
using GuessWho.Server.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace GuessWho.Server.Tests.Integration;

public sealed class DatabasePersistenceTests
{
    [Fact]
    public async Task DatabaseAppliesMigrationsSuccessfully()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        using var db = new AppDbContext(options);
        await db.Database.MigrateAsync();

        var canConnect = await db.Database.CanConnectAsync();
        Assert.True(canConnect);
    }

    [Fact]
    public async Task MultiplayerMigrationBackfillsUniqueSeatIndexesForExistingPlayers()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        using var db = new AppDbContext(options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261207084528_AddBoardLayoutPersistence");

        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO "GameRooms" ("Code", "CreatedAt") VALUES ('ABC123', '2026-12-08T00:00:00Z');
            INSERT INTO "RoomPlayers" ("PlayerId", "RoomCode", "Role", "Name") VALUES
                ('creator-id', 'ABC123', 'creator', 'Creator'),
                ('joiner-id', 'ABC123', 'joiner', 'Joiner'),
                ('player3-id', 'ABC123', 'player3', 'Player 3'),
                ('player4-id', 'ABC123', 'player4', 'Player 4');
            """);

        await migrator.MigrateAsync("20261207114314_MultiPlayerEveryoneVsEveryone");

        var seatIndexes = await db.RoomPlayers
            .OrderBy(player => player.SeatIndex)
            .Select(player => new { player.Role, player.SeatIndex })
            .ToDictionaryAsync(player => player.Role, player => player.SeatIndex);

        Assert.Equal(0, seatIndexes["creator"]);
        Assert.Equal(1, seatIndexes["joiner"]);
        Assert.Equal(2, seatIndexes["player3"]);
        Assert.Equal(3, seatIndexes["player4"]);
    }
}