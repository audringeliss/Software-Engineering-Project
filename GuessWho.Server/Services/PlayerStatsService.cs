using GuessWho.Server.Database;
using GuessWho.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace GuessWho.Server.Services;

public sealed class PlayerStatsService(IDbContextFactory<AppDbContext> dbContextFactory) : IPlayerStatsService
{
    public async Task<PlayerStatsResponse> GetForUserAsync(int userId, CancellationToken cancellationToken)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var results = await db.PlayerGameResults
            .AsNoTracking()
            .Where(result => result.UserId == userId)
            .Select(result => new
            {
                result.IsWin,
                result.Category,
                result.QuestionCount
            })
            .ToListAsync(cancellationToken);

        var gamesPlayed = results.Count;
        var wins = results.Count(result => result.IsWin);
        var losses = gamesPlayed - wins;
        var questionsInWins = results
            .Where(result => result.IsWin)
            .Select(result => result.QuestionCount)
            .ToList();
        var categories = results
            .Where(result => !string.IsNullOrWhiteSpace(result.Category))
            .GroupBy(result => result.Category!.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(group => new PlayerCategoryStatsResponse(group.Key, group.Count()))
            .OrderByDescending(category => category.GamesPlayed)
            .ThenBy(category => category.Category, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new PlayerStatsResponse(
            gamesPlayed,
            wins,
            losses,
            gamesPlayed == 0 ? 0 : (double)wins / gamesPlayed,
            questionsInWins.Count == 0 ? null : questionsInWins.Average(),
            categories);
    }
}
