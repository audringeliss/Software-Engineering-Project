using Microsoft.AspNetCore.Mvc;

namespace GuessWho.Server.Services;

/// <summary>
/// Generic room command executor that centralizes room lookup, player role authorization,
/// atomic state persistence, and HTTP response projection.
/// </summary>
public sealed class RoomActionExecutor<TRoom> : IRoomActionExecutor<TRoom> where TRoom : class
{
    private readonly IGameRoomStore _roomStore;

    public RoomActionExecutor(IGameRoomStore roomStore)
    {
        _roomStore = roomStore;
    }

    public IActionResult ExecuteForPlayer<TResult>(
        string roomCode,
        string playerId,
        Func<TRoom, string, TResult?> mutation,
        string errorMessage = "Room not found or unauthorized.",
        bool returnBadRequestOnNull = false)
    {
        var playerFound = false;
        var result = _roomStore.ExecuteAtomic(roomCode, baseRoom =>
        {
            if (baseRoom is not TRoom typedRoom)
            {
                return default;
            }

            var role = GameRoomStore.GetRole(baseRoom, playerId);
            if (role is null)
            {
                return default;
            }

            playerFound = true;
            _roomStore.MarkPlayerSeen(roomCode, playerId, DateTime.UtcNow);
            return mutation(typedRoom, role);
        });

        if (result is null)
        {
            return returnBadRequestOnNull && playerFound
                ? new BadRequestObjectResult(errorMessage)
                : new NotFoundObjectResult(errorMessage);
        }

        return new OkObjectResult(result);
    }
}
