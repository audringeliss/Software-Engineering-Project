using GuessWho.Server.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace GuessWho.Server.Services;

public sealed class GameTurnNotifier
{
    private readonly IHubContext<GameHub> _hubContext;

    public GameTurnNotifier(IHubContext<GameHub> hubContext)
    {
        _hubContext = hubContext;
    }

    public Task BroadcastAsync(GameRoom room, string? timedOutRole = null, CancellationToken cancellationToken = default)
    {
        return _hubContext.Clients.Group(room.Code).SendAsync("TurnStateUpdated", new
        {
            RoomCode = room.Code,
            room.Status,
            room.CurrentTurnRole,
            room.TurnDeadlineAt,
            room.PendingQuestion,
            room.PendingQuestionAskedByRole,
            TimedOutRole = timedOutRole
        }, cancellationToken);
    }
}
