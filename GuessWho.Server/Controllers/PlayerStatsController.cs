using System.Security.Claims;
using GuessWho.Server.Models;
using GuessWho.Server.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GuessWho.Server.Controllers;

[ApiController]
[Authorize]
[Route("api/player-stats")]
public sealed class PlayerStatsController(IPlayerStatsService playerStatsService) : ControllerBase
{
    /// <summary>Gets the authenticated player's completed-game statistics.</summary>
    [HttpGet("me")]
    [ProducesResponseType<PlayerStatsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<PlayerStatsResponse>> GetMyStats(CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return Unauthorized();
        }

        return Ok(await playerStatsService.GetForUserAsync(userId, cancellationToken));
    }
}
