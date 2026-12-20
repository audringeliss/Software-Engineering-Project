namespace GuessWho.Server.Database;

public sealed class RoomPlayerEntity
{
    public string PlayerId { get; set; } = string.Empty;
    public int? UserId { get; set; }
    public string RoomCode { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int SeatIndex { get; set; }
    public bool IsHost { get; set; }
    public string? TargetCardId { get; set; }
    public double Score { get; set; }
    public string FlippedCardIdsJson { get; set; } = "[]";
    public string GuessedTargetPlayerIdsJson { get; set; } = "[]";

    public GameRoomEntity Room { get; set; } = null!;
}
