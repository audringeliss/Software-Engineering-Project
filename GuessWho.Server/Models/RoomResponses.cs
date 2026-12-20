namespace GuessWho.Server.Models;

public sealed record RoomMembershipResponse(string RoomCode, string PlayerId, string Role);

public sealed record RoomCardResponse(
    string Id,
    string Name,
    string Category,
    string ImageUrl,
    IReadOnlyList<string> Attributes,
    bool IsFlipped);

public sealed record RoomQuestionHistoryResponse(
    string Question,
    string Answer,
    string AskedByRole,
    string? AskedByPlayerId = null,
    string? TargetPlayerId = null,
    string? TargetPlayerName = null);

public sealed record RoomPollAnswerResponse(
    string PlayerId,
    string PlayerName,
    bool IsTrue);

public sealed record RoomChatMessage(
    string Id,
    string SenderName,
    string SenderRole,
    string Text,
    DateTime CreatedAt,
    string Scope = "all",
    string? TeamKey = null);

public sealed record RoomPlayerSummaryResponse(
    string PlayerId,
    string Name,
    string Role,
    int SeatIndex,
    bool IsHost,
    double Score,
    bool HasSelectedTarget,
    int OpenCardsCount,
    IReadOnlyList<string> GuessedTargetPlayerIds,
    bool IsCurrentTurn,
    int BonusPoints = 0,
    string? TeamKey = null,
    string? TeamName = null,
    double TeamScore = 0);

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
    RoomCardResponse? MyTargetCard,
    string GameMode = "EveryoneVsEveryone",
    int TargetPlayerCount = 2,
    string? CurrentTurnPlayerId = null,
    IReadOnlyList<RoomPlayerSummaryResponse>? Players = null,
    string? PendingQuestionAskedByPlayerId = null,
    string? PendingQuestionTargetPlayerId = null,
    IReadOnlyList<string>? PendingQuestionTargetPlayerIds = null,
    IReadOnlyList<string>? PendingQuestionAnsweredPlayerIds = null,
    IReadOnlyList<RoomPollAnswerResponse>? PendingQuestionAnswers = null,
    int MyBonusPoints = 0);
