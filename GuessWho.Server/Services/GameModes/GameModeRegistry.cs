namespace GuessWho.Server.Services.GameModes;

public sealed class GameModeRegistry
{
    private readonly Dictionary<string, IGameMode> _modes;
    private readonly IGameMode _defaultMode;

    public GameModeRegistry(IEnumerable<IGameMode> modes)
    {
        _modes = modes.ToDictionary(m => m.Name, StringComparer.OrdinalIgnoreCase);
        _defaultMode = _modes.TryGetValue("EveryoneVsEveryone", out var everyone)
            ? everyone
            : _modes.Values.First();
    }

    public IGameMode Resolve(string? modeName)
    {
        if (!string.IsNullOrWhiteSpace(modeName) && _modes.TryGetValue(modeName.Trim(), out var mode))
        {
            return mode;
        }

        return _defaultMode;
    }
}
