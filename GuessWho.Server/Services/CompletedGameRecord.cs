using GuessWho.Server.Models;

namespace GuessWho.Server.Services;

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
    List<RoomQuestionHistoryResponse> QuestionHistory);
