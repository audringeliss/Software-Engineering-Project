namespace GuessWho.Server.Models;

public sealed record RoomMembershipResponse(string RoomCode, string PlayerId, string Role);

public sealed record RoomCardResponse(
    string Id,
    string Name,
    string Category,
    string ImageUrl,
    IReadOnlyList<string> Attributes,
    bool IsFlipped);

public sealed record RoomQuestionHistoryResponse(string Question, string Answer, string AskedByRole);

public sealed record RoomChatMessage(
    string Id,
    string SenderName,
    string SenderRole,
    string Text,
    DateTime CreatedAt);

public sealed record RoomStateResponse(
    string RoomCode,
    string Role,
    string CreatorName,
    string JoinerName,
    string Status,
    string? Category,
    string? ProposedCategory,
    string? ProposedCategoryByRole,
    bool HasSelectedTarget,
    bool BothTargetsSelected,
    string CurrentTurnRole,
    List<RoomCardResponse> Board,
    string? PendingQuestion,
    string? PendingQuestionAskedByRole,
    List<RoomQuestionHistoryResponse> QuestionHistory,
    int CreatorOpenCardsCount,
    int JoinerOpenCardsCount,
    int TotalCardsCount,
    RoomCardResponse? MyTargetCard
);