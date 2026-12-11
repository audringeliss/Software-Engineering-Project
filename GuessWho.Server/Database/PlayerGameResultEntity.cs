namespace GuessWho.Server.Database;

public sealed class PlayerGameResultEntity
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string RoomCode { get; set; } = string.Empty;
    public int RoundNumber { get; set; }
    public bool IsWin { get; set; }
    public string? Category { get; set; }
    public int QuestionCount { get; set; }
}
