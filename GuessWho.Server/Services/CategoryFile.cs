namespace GuessWho.Server.Services;

public static class CategoryFile
{
    private static readonly char[] PathCharacters = ['/', '\\', ':', '\0'];

    public static string? FindPath(string dataFolderPath, string? category)
    {
        if (string.IsNullOrWhiteSpace(category) || category.IndexOfAny(PathCharacters) >= 0)
        {
            return null;
        }

        var filePath = Path.Combine(dataFolderPath, $"{category.ToLower()}.json");
        return File.Exists(filePath) ? filePath : null;
    }
}
