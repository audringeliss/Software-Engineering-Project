using System.ComponentModel.DataAnnotations.Schema;

namespace GuessWho.Server.Database;

public sealed class GameSessionEntity
{
    public string RoomCode { get; set; } = string.Empty;
    public string GameMode { get; set; } = "EveryoneVsEveryone";
    public int TargetPlayerCount { get; set; } = 2;
    public string Status { get; set; } = string.Empty;
    public int RoundNumber { get; set; } = 1;
    public int QuestionsAskedCount { get; set; }
    public bool RematchCreatorAccepted { get; set; }
    public bool RematchJoinerAccepted { get; set; }
    public string RematchAcceptedPlayerIdsJson { get; set; } = "[]";
    public string CompletedGamesJson { get; set; } = "[]";
    public string? Category { get; set; }
    public int? BoardSize { get; set; }
    public int? LayoutSeed { get; set; }
    public string BoardCardIdsJson { get; set; } = "[]";
    public string? ProposedCategory { get; set; }
    public int? ProposedBoardSize { get; set; }
    public string? ProposedCategoryByRole { get; set; }
    public string BoardJson { get; set; } = "[]";
    public string? TargetCardId { get; set; }
    public string? CreatorTargetCardId { get; set; }
    public string? JoinerTargetCardId { get; set; }
    public string CreatorFlippedCardIdsJson { get; set; } = "[]";
    public string JoinerFlippedCardIdsJson { get; set; } = "[]";
    public string CurrentTurnRole { get; set; } = "creator";
    public string? CurrentTurnPlayerId { get; set; }
    public DateTime? TurnDeadlineAt { get; set; }
    public string? PendingQuestion { get; set; }
    public string? PendingQuestionAskedByRole { get; set; }
    public string? PendingQuestionAskedByPlayerId { get; set; }
    public string? PendingQuestionTargetPlayerId { get; set; }
    public string PendingQuestionTargetPlayerIdsJson { get; set; } = "[]";
    public string PendingQuestionAnsweredPlayerIdsJson { get; set; } = "[]";
    public string PendingQuestionAnswersJson { get; set; } = "[]";
    public string PlayerBonusPointsJson { get; set; } = "{}";
    public string? LastWrongGuessId { get; set; }
    public string? LastWrongGuessByRole { get; set; }
    public string? LastWrongGuessByPlayerId { get; set; }
    public string? LastWrongGuessTargetPlayerId { get; set; }
    public string? LastWrongGuessCardId { get; set; }
    public string? LastWrongGuessCardName { get; set; }
    public string? LastWrongGuessCardImageUrl { get; set; }
    public string? WinnerRole { get; set; }
    public string? WinnerPlayerId { get; set; }

    [NotMapped]
    public DateTime LastActivityAt { get; set; } = DateTime.UtcNow;

    public GameRoomEntity Room { get; set; } = null!;
    public ICollection<QuestionHistoryEntity> QuestionHistory { get; set; } = new List<QuestionHistoryEntity>();
}
