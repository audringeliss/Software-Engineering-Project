namespace GuessWho.Server.Services;

public sealed class GameTurnTimerService : BackgroundService
{
    private readonly GameRoomStore _roomStore;
    private readonly GameTurnNotifier _turnNotifier;

    public GameTurnTimerService(GameRoomStore roomStore, GameTurnNotifier turnNotifier)
    {
        _roomStore = roomStore;
        _turnNotifier = turnNotifier;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            foreach (var candidate in _roomStore.GetRoomsSnapshot())
            {
                if (candidate.TurnDeadlineAt is not DateTime deadline || deadline > DateTime.UtcNow)
                {
                    continue;
                }

                var timedOutTurn = _roomStore.ExecuteAtomic(
                    candidate.Code,
                    room => room.AdvanceExpiredTurn(DateTime.UtcNow));
                if (timedOutTurn is null)
                {
                    continue;
                }

                var room = _roomStore.Find(candidate.Code);
                if (room is not null)
                {
                    await _turnNotifier.BroadcastAsync(room, timedOutTurn.TimedOutRole, stoppingToken);
                }
            }
        }
    }
}
