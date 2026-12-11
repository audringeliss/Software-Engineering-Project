using GuessWho.Server.Models;

namespace GuessWho.Server.Services;

public interface IPlayerStatsService
{
    Task<PlayerStatsResponse> GetForUserAsync(int userId, CancellationToken cancellationToken);
}
