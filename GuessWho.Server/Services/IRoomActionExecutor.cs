using Microsoft.AspNetCore.Mvc;

namespace GuessWho.Server.Services;

public interface IRoomActionExecutor<TRoom> where TRoom : class
{
    IActionResult ExecuteForPlayer<TResult>(
        string roomCode,
        string playerId,
        Func<TRoom, string, TResult?> mutation,
        string errorMessage = "Room not found or unauthorized.",
        bool returnBadRequestOnNull = false);
}
