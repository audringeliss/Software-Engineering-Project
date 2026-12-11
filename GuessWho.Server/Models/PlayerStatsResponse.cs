namespace GuessWho.Server.Models;

/// <summary>Statistics for the authenticated player.</summary>
/// <param name="WinRate">Wins divided by games played, from 0 to 1.</param>
/// <param name="AverageQuestionsPerWin">Average match questions for wins, or null when there are no wins.</param>
/// <param name="MostPlayedCategories">Categories ranked by completed games played.</param>
public sealed record PlayerStatsResponse(
    int GamesPlayed,
    int Wins,
    int Losses,
    double WinRate,
    double? AverageQuestionsPerWin,
    IReadOnlyList<PlayerCategoryStatsResponse> MostPlayedCategories);

/// <summary>Completed games played in a category.</summary>
public sealed record PlayerCategoryStatsResponse(string Category, int GamesPlayed);
