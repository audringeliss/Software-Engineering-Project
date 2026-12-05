using Microsoft.AspNetCore.SignalR;
using GuessWho.Server.Models;
using GuessWho.Server.Services;

namespace GuessWho.Server.Hubs;

public class GameHub : Hub
{
    private const int MaxRoomMessageLength = 500;
    private readonly GameRoomStore _roomStore;

    public GameHub(GameRoomStore roomStore)
    {
        _roomStore = roomStore;
    }

    public async Task JoinRoom(string roomCode, string playerId)
    {
        var room = GetRoomForPlayer(roomCode, playerId);
        await Groups.AddToGroupAsync(Context.ConnectionId, room.Code);
    }

    public async Task SendRoomMessage(string roomCode, string playerId, string text)
    {
        var room = GetRoomForPlayer(roomCode, playerId);
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new HubException("Message cannot be empty.");
        }

        var message = text.Trim();
        if (message.Length > MaxRoomMessageLength)
        {
            throw new HubException($"Message cannot exceed {MaxRoomMessageLength} characters.");
        }

        var senderName = GameRoomStore.GetRole(room, playerId) switch
        {
            "creator" => room.CreatorName,
            "joiner" => room.JoinerName!,
            _ => throw new HubException("You are not a member of this room.")
        };

        await Clients.Group(room.Code).SendAsync("RoomMessage", new
        {
            SenderName = senderName,
            Text = message,
            SentAt = DateTime.UtcNow
        });
    }

    public async Task SubmitGuess(string roomCode, Card guessedCard)
    {
        var room = _roomStore.Find(roomCode);
        if (room == null) return;

        var currentPlayerRole = Context.ConnectionId == room.CreatorId ? "creator" : "joiner";
        var opponentTargetId = currentPlayerRole == "creator" ? room.JoinerTargetCardId : room.CreatorTargetCardId;

        // Check if the guessed card matches the opponent's secret target card ID
        bool isCorrect = guessedCard.Id.Equals(opponentTargetId, StringComparison.OrdinalIgnoreCase);

        if (isCorrect)
        {
            room.Status = "GameOver";
            room.WinnerRole = currentPlayerRole;
            _roomStore.Save(room);

            await Clients.Group(roomCode).SendAsync("GameOver", new
            {
                WinnerRole = currentPlayerRole,
                WinningCard = guessedCard
            });
        }
        else
        {
            await Clients.Caller.SendAsync("GuessResult", new
            {
                Success = false,
                Message = "Incorrect guess!"
            });
        }
    }

    private GameRoom GetRoomForPlayer(string roomCode, string playerId)
    {
        if (string.IsNullOrWhiteSpace(roomCode) || string.IsNullOrWhiteSpace(playerId))
        {
            throw new HubException("You are not a member of this room.");
        }

        var room = _roomStore.Find(roomCode);
        if (room is null || GameRoomStore.GetRole(room, playerId) is null)
        {
            throw new HubException("You are not a member of this room.");
        }

        return room;
    }
}