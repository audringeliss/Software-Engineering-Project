using GuessWho.Server.Models;

namespace GuessWho.Server.Services;

public sealed class GameRoom
{
    public const int TurnDurationSeconds = 60;

    public string Code { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public DateTime LastActivityAt { get; set; } = DateTime.UtcNow;
    public string CreatorId { get; init; } = string.Empty;
    public string CreatorName { get; init; } = string.Empty;
    public string? JoinerId { get; set; }
    public string? JoinerName { get; set; }
    public string Status { get; set; } = "WaitingForPlayer";
    public int RoundNumber { get; set; } = 1;
    public string? Category { get; set; }
    public int? LayoutSeed { get; set; }
    public int? BoardSize { get; set; }
    public List<string> BoardCardIds { get; set; } = new();
    public bool RematchCreatorAccepted { get; set; }
    public bool RematchJoinerAccepted { get; set; }

    // Category proposal states
    public string? ProposedCategory { get; set; }
    public int? ProposedBoardSize { get; set; }
    public string? ProposedCategoryByRole { get; set; }

    public List<Card> Board { get; set; } = new();

    // Secret targets
    public string? TargetCardId { get; set; }
    public string? CreatorTargetCardId { get; set; }
    public string? JoinerTargetCardId { get; set; }

    // Independent board states (flipped card IDs per role)
    public HashSet<string> CreatorFlippedCardIds { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> JoinerFlippedCardIds { get; } = new(StringComparer.OrdinalIgnoreCase);

    // Turn tracking and Q&A routing
    public string CurrentTurnRole { get; set; } = "creator";
    public DateTime? TurnDeadlineAt { get; set; }
    public string? PendingQuestion { get; set; }
    public string? PendingQuestionAskedByRole { get; set; }

    public string? LastWrongGuessId { get; set; }
    public string? LastWrongGuessByRole { get; set; }
    public string? LastWrongGuessCardId { get; set; }
    public string? LastWrongGuessCardName { get; set; }
    public string? LastWrongGuessCardImageUrl { get; set; }

    public List<RoomQuestionHistoryResponse> QuestionHistory { get; } = new();
    public List<RoomChatMessage> ChatMessages { get; } = new();
    public List<CompletedGameRecord> CompletedGames { get; } = new();

    // Game Over / Winner tracking for the guessing mechanic
    public string? WinnerRole { get; set; }

    public TimedOutTurn? AdvanceExpiredTurn(DateTime now)
    {
        if (Status != "Playing" || TurnDeadlineAt is not DateTime deadline || deadline > now)
        {
            return null;
        }

        var timedOutRole = PendingQuestion is null
            ? CurrentTurnRole
            : PendingQuestionAskedByRole == "creator" ? "joiner" : "creator";
        CurrentTurnRole = CurrentTurnRole == "creator" ? "joiner" : "creator";
        PendingQuestion = null;
        PendingQuestionAskedByRole = null;
        LastWrongGuessId = null;
        LastWrongGuessByRole = null;
        LastWrongGuessCardId = null;
        LastWrongGuessCardName = null;
        LastWrongGuessCardImageUrl = null;
        TurnDeadlineAt = now.AddSeconds(TurnDurationSeconds);

        return new TimedOutTurn(timedOutRole, CurrentTurnRole, TurnDeadlineAt.Value);
    }

    public void RequestRematch(string role)
    {
        if (role == "creator")
        {
            RematchCreatorAccepted = true;
        }
        else if (role == "joiner")
        {
            RematchJoinerAccepted = true;
        }
        else
        {
            throw new ArgumentOutOfRangeException(nameof(role));
        }

        if (!RematchCreatorAccepted || !RematchJoinerAccepted)
        {
            return;
        }

        CompletedGames.Add(new CompletedGameRecord(
            RoundNumber,
            DateTime.UtcNow,
            Category,
            WinnerRole ?? throw new InvalidOperationException("A completed game must have a winner."),
            CreatorName,
            JoinerName,
            CreatorTargetCardId,
            JoinerTargetCardId,
            Board.Select(card => new Card
            {
                Id = card.Id,
                Name = card.Name,
                Category = card.Category,
                ImageUrl = card.ImageUrl,
                Attributes = card.Attributes.ToList(),
                IsFlipped = card.IsFlipped,
                Position = card.Position
            }).ToList(),
            CreatorFlippedCardIds.ToList(),
            JoinerFlippedCardIds.ToList(),
            QuestionHistory.ToList()));

        RoundNumber++;
        Status = "WaitingForCategory";
        Category = null;
        LayoutSeed = null;
        BoardSize = null;
        BoardCardIds.Clear();
        ProposedCategory = null;
        ProposedBoardSize = null;
        ProposedCategoryByRole = null;
        Board = new List<Card>();
        TargetCardId = null;
        CreatorTargetCardId = null;
        JoinerTargetCardId = null;
        CreatorFlippedCardIds.Clear();
        JoinerFlippedCardIds.Clear();
        CurrentTurnRole = "creator";
        TurnDeadlineAt = null;
        PendingQuestion = null;
        PendingQuestionAskedByRole = null;
        LastWrongGuessId = null;
        LastWrongGuessByRole = null;
        LastWrongGuessCardId = null;
        LastWrongGuessCardName = null;
        LastWrongGuessCardImageUrl = null;
        QuestionHistory.Clear();
        WinnerRole = null;
        RematchCreatorAccepted = false;
        RematchJoinerAccepted = false;
    }
}