using GuessWho.Server.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace GuessWho.Server.Services;

public sealed class GameDisconnectionService : BackgroundService
{
    private readonly GameRoomStore _roomStore;
    private readonly GameTurnNotifier _turnNotifier;
    private readonly IHubContext<GameHub> _hubContext;

    public GameDisconnectionService(
        GameRoomStore roomStore,
        GameTurnNotifier turnNotifier,
        IHubContext<GameHub> hubContext)
    {
        _roomStore = roomStore;
        _turnNotifier = turnNotifier;
        _hubContext = hubContext;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            var expiredPlayers = _roomStore.ExpireDisconnectedPlayers(DateTime.UtcNow);
            foreach (var expiredPlayer in expiredPlayers)
            {
                var room = expiredPlayer.Room;
                await _hubContext.Clients.Group(room.Code).SendAsync("PlayerDisconnected", new
                {
                    RoomCode = room.Code,
                    expiredPlayer.PlayerId,
                    expiredPlayer.PlayerName,
                    RoomClosed = expiredPlayer.RoomClosed,
                    MatchForfeited = expiredPlayer.MatchForfeited
                }, stoppingToken);

                if (expiredPlayer.RoomClosed)
                {
                    await _hubContext.Clients.Group(room.Code).SendAsync("RoomClosed", new
                    {
                        RoomCode = room.Code,
                        Reason = "PlayerDisconnected",
                        expiredPlayer.PlayerId,
                        expiredPlayer.PlayerName
                    }, stoppingToken);
                    continue;
                }

                if (expiredPlayer.MatchForfeited)
                {
                    var winner = room.GetPlayerById(room.WinnerPlayerId);
                    await _hubContext.Clients.Group(room.Code).SendAsync("GameOver", new
                    {
                        WinnerPlayerId = room.WinnerPlayerId,
                        WinnerRole = room.WinnerRole,
                        WinnerName = winner?.Name,
                        WinningCard = (object?)null,
                        ForfeitedPlayerId = expiredPlayer.PlayerId,
                        Reason = "PlayerDisconnected"
                    }, stoppingToken);
                    await _turnNotifier.BroadcastAsync(room, cancellationToken: stoppingToken);
                }
            }
        }
    }
}
