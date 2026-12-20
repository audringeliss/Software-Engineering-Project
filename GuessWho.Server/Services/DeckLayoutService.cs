using System.Security.Cryptography;
using System.Text;

namespace GuessWho.Server.Services;

public static class DeckLayoutService
{
    public const int SamplingThreshold = 25;
    public const int DefaultSampledBoardSize = 25;

    public static int CreateRoundSeed(string roomCode, int roundNumber)
    {
        Span<byte> randomBytes = stackalloc byte[4];
        RandomNumberGenerator.Fill(randomBytes);
        int salt = BitConverter.ToInt32(randomBytes);

        string input = $"{roomCode}:{roundNumber}:{salt}";
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return BitConverter.ToInt32(hash, 0);
    }

    public static List<int> GetBoardSizeOptions(int totalCardsInCategory)
    {
        if (totalCardsInCategory <= SamplingThreshold)
            return new List<int>();

        var options = new List<int>();
        for (int size = 20; size <= totalCardsInCategory; size += 5)
        {
            options.Add(size);
        }

        if (!options.Contains(totalCardsInCategory))
        {
            options.Add(totalCardsInCategory);
        }

        return options;
    }

    public static int ResolveBoardSize(int totalCardsInCategory, int? requestedBoardSize)
    {
        if (totalCardsInCategory <= SamplingThreshold)
            return totalCardsInCategory;

        var validOptions = GetBoardSizeOptions(totalCardsInCategory);

        if (requestedBoardSize.HasValue && validOptions.Contains(requestedBoardSize.Value))
            return requestedBoardSize.Value;

        return validOptions.Contains(DefaultSampledBoardSize)
            ? DefaultSampledBoardSize
            : validOptions.Last();
    }

    public static List<T> BuildDeterministicBoard<T>(
        IEnumerable<T> categoryCards,
        Func<T, string> getId,
        int seed,
        int? requestedBoardSize = null)
    {
        var allCards = categoryCards?.ToList() ?? new List<T>();
        if (allCards.Count == 0)
            return new List<T>();

        var ordered = allCards
            .OrderBy(getId, StringComparer.Ordinal)
            .ToList();

        var rng = new Random(seed);
        for (int i = ordered.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (ordered[i], ordered[j]) = (ordered[j], ordered[i]);
        }

        int targetCount = ResolveBoardSize(ordered.Count, requestedBoardSize);
        return ordered.Take(targetCount).ToList();
    }
}
