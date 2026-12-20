using GuessWho.Server.Models;

namespace GuessWho.Server.Services;

public sealed record PlayerRoundSnapshot(
    string PlayerId,
    string Name,
    string Role,
    int SeatIndex,
    double Score,
    string? TargetCardId,
    List<string> FlippedCardIds,
    List<string> GuessedTargetPlayerIds);

public sealed record CompletedGameRecord(
    int RoundNumber,
    DateTime CompletedAt,
    string? Category,
    string WinnerRole,
    string CreatorName,
    string? JoinerName,
    string? CreatorTargetCardId,
    string? JoinerTargetCardId,
    List<Card> Board,
    List<string> CreatorFlippedCardIds,
    List<string> JoinerFlippedCardIds,
    List<RoomQuestionHistoryResponse> QuestionHistory,
    string? WinnerPlayerId = null,
    string? WinnerName = null,
    List<PlayerRoundSnapshot>? Players = null);
