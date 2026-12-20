namespace GuessWho.Server.Services;

public interface IGameTurnNotifier
{
    Task BroadcastAsync(GameRoom room, string? timedOutRole = null, CancellationToken cancellationToken = default);
}
