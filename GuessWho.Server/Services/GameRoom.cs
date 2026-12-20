using GuessWho.Server.Models;

namespace GuessWho.Server.Services;

public sealed class RoomPlayerSeat
{
    public string PlayerId { get; init; } = string.Empty;
    public int? UserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public int SeatIndex { get; set; }
    public bool IsHost { get; set; }
    public string? TargetCardId { get; set; }
    public double Score { get; set; }
    public HashSet<string> FlippedCardIds { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> GuessedTargetPlayerIds { get; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class GameRoom
{
    public const int TurnDurationSeconds = 60;
    public const int MinPlayers = 2;
    public const int MaxPlayers = 4;
    public const int TeamModePlayerCount = 4;
    public const int MysteryDetectiveBonusQuestionThreshold = 4;
    public const int MysteryDetectiveBonusPoints = 1;
    public const double MysteryDetectiveWrongGuessPenalty = 0.5;

    public string Code { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public DateTime LastActivityAt { get; set; } = DateTime.UtcNow;
    public string GameMode { get; set; } = "EveryoneVsEveryone";
    public int TargetPlayerCount { get; set; } = MinPlayers;

    public bool IsMysteryDetective =>
        string.Equals(GameMode, "MysteryDetective", StringComparison.OrdinalIgnoreCase);

    public bool IsTeamGuessWho =>
        string.Equals(GameMode, "TeamGuessWho", StringComparison.OrdinalIgnoreCase);

    public static string GetTeamKeyForSeat(int seatIndex) =>
        seatIndex % 2 == 0 ? "teamA" : "teamB";

    public static string GetTeamNameForKey(string? teamKey) =>
        string.Equals(teamKey, "teamB", StringComparison.OrdinalIgnoreCase) ? "Team B" : "Team A";

    public string? GetTeamKeyForPlayer(RoomPlayerSeat? player) =>
        player is null ? null : GetTeamKeyForSeat(player.SeatIndex);

    public string? GetTeamKeyForPlayerId(string? playerId) =>
        GetTeamKeyForPlayer(GetPlayerById(playerId));

    public bool AreTeammates(RoomPlayerSeat? first, RoomPlayerSeat? second)
    {
        if (!IsTeamGuessWho || first is null || second is null)
        {
            return false;
        }

        if (string.Equals(first.PlayerId, second.PlayerId, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return string.Equals(GetTeamKeyForSeat(first.SeatIndex), GetTeamKeyForSeat(second.SeatIndex), StringComparison.OrdinalIgnoreCase);
    }

    public List<RoomPlayerSeat> GetTeammates(RoomPlayerSeat? player)
    {
        if (!IsTeamGuessWho || player is null)
        {
            return new List<RoomPlayerSeat>();
        }

        var teamKey = GetTeamKeyForSeat(player.SeatIndex);
        return GetOrderedPlayers()
            .Where(p => !string.Equals(p.PlayerId, player.PlayerId, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(GetTeamKeyForSeat(p.SeatIndex), teamKey, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    public List<RoomPlayerSeat> GetRivals(RoomPlayerSeat? player)
    {
        var ordered = GetOrderedPlayers();
        if (player is null)
        {
            return ordered.ToList();
        }

        if (IsTeamGuessWho)
        {
            var myTeam = GetTeamKeyForSeat(player.SeatIndex);
            return ordered
                .Where(p => !string.Equals(GetTeamKeyForSeat(p.SeatIndex), myTeam, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        return ordered
            .Where(p => !string.Equals(p.PlayerId, player.PlayerId, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    public double GetTeamScore(string? teamKey)
    {
        if (string.IsNullOrWhiteSpace(teamKey))
        {
            return 0;
        }

        return GetOrderedPlayers()
            .Where(p => string.Equals(GetTeamKeyForSeat(p.SeatIndex), teamKey, StringComparison.OrdinalIgnoreCase))
            .Sum(p => p.Score);
    }

    public bool HasTeamGuessedAllRivals(string? teamKey)
    {
        if (string.IsNullOrWhiteSpace(teamKey))
        {
            return false;
        }

        var ordered = GetOrderedPlayers();
        var teammates = ordered
            .Where(p => string.Equals(GetTeamKeyForSeat(p.SeatIndex), teamKey, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var rivals = ordered
            .Where(p => !string.Equals(GetTeamKeyForSeat(p.SeatIndex), teamKey, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (teammates.Count == 0 || rivals.Count == 0)
        {
            return false;
        }

        var combinedGuessed = teammates
            .SelectMany(t => t.GuessedTargetPlayerIds)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return rivals.All(r => combinedGuessed.Contains(r.PlayerId));
    }

    public void SyncTeamBoard(RoomPlayerSeat? actor)
    {
        if (!IsTeamGuessWho || actor is null)
        {
            return;
        }

        var teamKey = GetTeamKeyForSeat(actor.SeatIndex);
        var teamMembers = GetOrderedPlayers()
            .Where(p => string.Equals(GetTeamKeyForSeat(p.SeatIndex), teamKey, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var unionFlipped = teamMembers
            .SelectMany(m => m.FlippedCardIds)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var member in teamMembers)
        {
            member.FlippedCardIds.Clear();
            foreach (var cardId in unionFlipped)
            {
                member.FlippedCardIds.Add(cardId);
            }
        }
    }

    public List<RoomPlayerSeat> Players { get; } = new();

    public string CreatorId => Players.FirstOrDefault(p => p.SeatIndex == 0)?.PlayerId
        ?? Players.FirstOrDefault()?.PlayerId
        ?? string.Empty;

    public string CreatorName => Players.FirstOrDefault(p => p.SeatIndex == 0)?.Name
        ?? Players.FirstOrDefault()?.Name
        ?? string.Empty;

    public string? JoinerId => Players.FirstOrDefault(p => p.SeatIndex == 1)?.PlayerId;
    public string? JoinerName => Players.FirstOrDefault(p => p.SeatIndex == 1)?.Name;

    public string Status { get; set; } = "WaitingForPlayer";
    public int RoundNumber { get; set; } = 1;
    public int QuestionsAskedCount { get; set; }
    public string? Category { get; set; }
    public int? LayoutSeed { get; set; }
    public int? BoardSize { get; set; }
    public List<string> BoardCardIds { get; set; } = new();
    public bool RematchCreatorAccepted { get; set; }
    public bool RematchJoinerAccepted { get; set; }
    public HashSet<string> RematchAcceptedPlayerIds { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string? ProposedCategory { get; set; }
    public int? ProposedBoardSize { get; set; }
    public string? ProposedCategoryByRole { get; set; }
    public string? ProposedCategoryByPlayerId { get; set; }
    public HashSet<string> CategoryAcceptedPlayerIds { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<Card> Board { get; set; } = new();

    public string? TargetCardId { get; set; }
    public string? CreatorTargetCardId { get; set; }
    public string? JoinerTargetCardId { get; set; }

    public HashSet<string> CreatorFlippedCardIds { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> JoinerFlippedCardIds { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string CurrentTurnRole { get; set; } = "creator";
    public string? CurrentTurnPlayerId { get; set; }
    public DateTime? TurnDeadlineAt { get; set; }
    public string? PendingQuestion { get; set; }
    public string? PendingQuestionAskedByRole { get; set; }
    public string? PendingQuestionAskedByPlayerId { get; set; }
    public string? PendingQuestionTargetPlayerId { get; set; }
    public List<string> PendingQuestionTargetPlayerIds { get; } = new();
    public List<string> PendingQuestionAnsweredPlayerIds { get; } = new();
    public List<RoomPollAnswerResponse> PendingQuestionAnswers { get; } = new();
    public Dictionary<string, int> PlayerBonusPoints { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string? LastWrongGuessId { get; set; }
    public string? LastWrongGuessByRole { get; set; }
    public string? LastWrongGuessByPlayerId { get; set; }
    public string? LastWrongGuessTargetPlayerId { get; set; }
    public string? LastWrongGuessCardId { get; set; }
    public string? LastWrongGuessCardName { get; set; }
    public string? LastWrongGuessCardImageUrl { get; set; }

    public List<RoomQuestionHistoryResponse> QuestionHistory { get; } = new();
    public List<RoomChatMessage> ChatMessages { get; } = new();
    public List<CompletedGameRecord> CompletedGames { get; } = new();

    public string? WinnerRole { get; set; }
    public string? WinnerPlayerId { get; set; }

    public IReadOnlyList<RoomPlayerSeat> GetOrderedPlayers() =>
        Players.OrderBy(p => p.SeatIndex).ToList();

    public RoomPlayerSeat? GetPlayerById(string? playerId) =>
        string.IsNullOrWhiteSpace(playerId)
            ? null
            : Players.FirstOrDefault(p => string.Equals(p.PlayerId, playerId, StringComparison.OrdinalIgnoreCase));

    public RoomPlayerSeat? GetPlayerByRole(string? role) =>
        string.IsNullOrWhiteSpace(role)
            ? null
            : Players.FirstOrDefault(p => string.Equals(p.Role, role, StringComparison.OrdinalIgnoreCase));

    public int GetBonusPoints(string? playerId) =>
        !string.IsNullOrWhiteSpace(playerId) && PlayerBonusPoints.TryGetValue(playerId, out var pts)
            ? pts
            : 0;

    public void AddBonusPoints(string playerId, int delta)
    {
        if (string.IsNullOrWhiteSpace(playerId) || delta == 0) return;
        PlayerBonusPoints[playerId] = GetBonusPoints(playerId) + delta;
    }

    public void ClearPendingQuestion()
    {
        PendingQuestion = null;
        PendingQuestionAskedByRole = null;
        PendingQuestionAskedByPlayerId = null;
        PendingQuestionTargetPlayerId = null;
        PendingQuestionTargetPlayerIds.Clear();
        PendingQuestionAnsweredPlayerIds.Clear();
        PendingQuestionAnswers.Clear();
    }

    public IReadOnlyList<string> GetEffectivePendingTargets()
    {
        if (PendingQuestionTargetPlayerIds.Count > 0)
        {
            return PendingQuestionTargetPlayerIds;
        }

        if (!string.IsNullOrWhiteSpace(PendingQuestionTargetPlayerId))
        {
            return new[] { PendingQuestionTargetPlayerId };
        }

        return Array.Empty<string>();
    }

    public bool HasGuessedAllRivals(RoomPlayerSeat? player)
    {
        if (player is null) return false;
        var rivals = GetRivals(player);
        return rivals.Count > 0 && rivals.All(rival => player.GuessedTargetPlayerIds.Contains(rival.PlayerId));
    }

    public bool AllPlayersGuessedAllOpponents()
    {
        var ordered = GetOrderedPlayers();
        if (ordered.Count < MinPlayers) return false;

        foreach (var player in ordered)
        {
            var opps = GetRivals(player);
            if (opps.Any(opp => !player.GuessedTargetPlayerIds.Contains(opp.PlayerId)))
            {
                return false;
            }
        }

        return true;
    }

    public RoomPlayerSeat? DetermineMysteryDetectiveWinner()
    {
        var ordered = GetOrderedPlayers();
        if (ordered.Count == 0) return null;

        return ordered
            .OrderByDescending(p => p.Score)
            .ThenByDescending(p => GetBonusPoints(p.PlayerId))
            .ThenBy(p => QuestionHistory.Count(q =>
                string.Equals(q.AskedByPlayerId, p.PlayerId, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(q.AskedByRole, p.Role, StringComparison.OrdinalIgnoreCase)))
            .ThenBy(p => p.SeatIndex)
            .FirstOrDefault();
    }

    public string GetNextTurnPlayerId(string? currentPlayerId)
    {
        var ordered = GetOrderedPlayers();
        if (ordered.Count == 0)
        {
            return string.Empty;
        }

        var idx = -1;
        if (!string.IsNullOrWhiteSpace(currentPlayerId))
        {
            for (var i = 0; i < ordered.Count; i++)
            {
                if (string.Equals(ordered[i].PlayerId, currentPlayerId, StringComparison.OrdinalIgnoreCase))
                {
                    idx = i;
                    break;
                }
            }
        }

        var startIndex = idx < 0 ? 0 : (idx + 1) % ordered.Count;
        var fallbackId = ordered[startIndex].PlayerId;

        if (!IsMysteryDetective)
        {
            return fallbackId;
        }

        for (var offset = 0; offset < ordered.Count; offset++)
        {
            var candidate = ordered[(startIndex + offset) % ordered.Count];
            if (!HasGuessedAllRivals(candidate))
            {
                return candidate.PlayerId;
            }
        }

        return fallbackId;
    }

    public void SetCurrentTurnPlayer(string playerId)
    {
        var player = GetPlayerById(playerId) ?? GetOrderedPlayers().FirstOrDefault();
        CurrentTurnPlayerId = player?.PlayerId;
        CurrentTurnRole = player?.Role ?? "creator";
    }

    public void SyncLegacySeatFields()
    {
        var ordered = GetOrderedPlayers();
        for (var i = 0; i < ordered.Count; i++)
        {
            ordered[i].SeatIndex = i;
            ordered[i].IsHost = i == 0;
            ordered[i].Role = i == 0 ? "creator" : i == 1 ? "joiner" : $"player{i + 1}";
        }

        if (IsTeamGuessWho)
        {
            var teamA = ordered.Where(p => string.Equals(GetTeamKeyForSeat(p.SeatIndex), "teamA", StringComparison.OrdinalIgnoreCase)).ToList();
            var teamB = ordered.Where(p => string.Equals(GetTeamKeyForSeat(p.SeatIndex), "teamB", StringComparison.OrdinalIgnoreCase)).ToList();

            var teamAFlips = teamA.SelectMany(p => p.FlippedCardIds).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var p in teamA)
            {
                p.FlippedCardIds.Clear();
                foreach (var id in teamAFlips) p.FlippedCardIds.Add(id);
            }

            var teamBFlips = teamB.SelectMany(p => p.FlippedCardIds).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var p in teamB)
            {
                p.FlippedCardIds.Clear();
                foreach (var id in teamBFlips) p.FlippedCardIds.Add(id);
            }
        }

        var seat0 = ordered.ElementAtOrDefault(0);
        var seat1 = ordered.ElementAtOrDefault(1);

        CreatorTargetCardId = seat0?.TargetCardId ?? CreatorTargetCardId;
        JoinerTargetCardId = seat1?.TargetCardId ?? JoinerTargetCardId;

        if (seat0 != null && !string.IsNullOrWhiteSpace(CreatorTargetCardId) && string.IsNullOrWhiteSpace(seat0.TargetCardId))
        {
            seat0.TargetCardId = CreatorTargetCardId;
        }
        if (seat1 != null && !string.IsNullOrWhiteSpace(JoinerTargetCardId) && string.IsNullOrWhiteSpace(seat1.TargetCardId))
        {
            seat1.TargetCardId = JoinerTargetCardId;
        }

        if (seat0 != null)
        {
            if (seat0.FlippedCardIds.Count == 0 && CreatorFlippedCardIds.Count > 0)
            {
                foreach (var id in CreatorFlippedCardIds) seat0.FlippedCardIds.Add(id);
            }
            else if (seat0.FlippedCardIds.Count > 0 || CreatorFlippedCardIds.Count > 0)
            {
                CreatorFlippedCardIds.Clear();
                foreach (var id in seat0.FlippedCardIds) CreatorFlippedCardIds.Add(id);
            }
        }

        if (seat1 != null)
        {
            if (seat1.FlippedCardIds.Count == 0 && JoinerFlippedCardIds.Count > 0)
            {
                foreach (var id in JoinerFlippedCardIds) seat1.FlippedCardIds.Add(id);
            }
            else if (seat1.FlippedCardIds.Count > 0 || JoinerFlippedCardIds.Count > 0)
            {
                JoinerFlippedCardIds.Clear();
                foreach (var id in seat1.FlippedCardIds) JoinerFlippedCardIds.Add(id);
            }
        }

        if (string.IsNullOrWhiteSpace(CurrentTurnPlayerId) && ordered.Count > 0)
        {
            var byRole = GetPlayerByRole(CurrentTurnRole);
            CurrentTurnPlayerId = byRole?.PlayerId ?? ordered[0].PlayerId;
        }

        if (!string.IsNullOrWhiteSpace(CurrentTurnPlayerId))
        {
            var turnPlayer = GetPlayerById(CurrentTurnPlayerId);
            if (turnPlayer != null)
            {
                CurrentTurnRole = turnPlayer.Role;
            }
        }

        if (!string.IsNullOrWhiteSpace(WinnerPlayerId) && string.IsNullOrWhiteSpace(WinnerRole))
        {
            WinnerRole = GetPlayerById(WinnerPlayerId)?.Role;
        }
        else if (!string.IsNullOrWhiteSpace(WinnerRole) && string.IsNullOrWhiteSpace(WinnerPlayerId))
        {
            WinnerPlayerId = GetPlayerByRole(WinnerRole)?.PlayerId;
        }

        if (string.IsNullOrWhiteSpace(ProposedCategoryByPlayerId) && !string.IsNullOrWhiteSpace(ProposedCategoryByRole))
        {
            ProposedCategoryByPlayerId = GetPlayerByRole(ProposedCategoryByRole)?.PlayerId;
        }
        if (!string.IsNullOrWhiteSpace(ProposedCategoryByPlayerId) && CategoryAcceptedPlayerIds.Count == 0)
        {
            CategoryAcceptedPlayerIds.Add(ProposedCategoryByPlayerId);
        }

        RematchCreatorAccepted = seat0 != null && RematchAcceptedPlayerIds.Contains(seat0.PlayerId);
        RematchJoinerAccepted = seat1 != null && RematchAcceptedPlayerIds.Contains(seat1.PlayerId);
    }

    public bool AllPlayersAcceptedCategory()
    {
        var ordered = GetOrderedPlayers();
        return ordered.Count >= MinPlayers && ordered.All(p => CategoryAcceptedPlayerIds.Contains(p.PlayerId));
    }

    public bool AllPlayersSelectedTargets()
    {
        var ordered = GetOrderedPlayers();
        return ordered.Count >= MinPlayers && ordered.All(p => !string.IsNullOrWhiteSpace(p.TargetCardId));
    }

    public TimedOutTurn? AdvanceExpiredTurn(DateTime now)
    {
        if (Status != "Playing" || TurnDeadlineAt is not DateTime deadline || deadline > now)
        {
            return null;
        }

        SyncLegacySeatFields();
        var ordered = GetOrderedPlayers();
        if (ordered.Count == 0)
        {
            return null;
        }

        var askerId = PendingQuestionAskedByPlayerId ?? GetPlayerByRole(PendingQuestionAskedByRole)?.PlayerId;
        var expectedTargets = GetEffectivePendingTargets();
        var unansweredTarget = expectedTargets
            .Select(id => GetPlayerById(id))
            .FirstOrDefault(p => p is not null && !PendingQuestionAnsweredPlayerIds.Contains(p.PlayerId, StringComparer.OrdinalIgnoreCase));

        var timedOutPlayer = PendingQuestion is null
            ? GetPlayerById(CurrentTurnPlayerId) ?? GetPlayerByRole(CurrentTurnRole) ?? ordered[0]
            : unansweredTarget
              ?? GetPlayerById(PendingQuestionTargetPlayerId)
              ?? ordered.FirstOrDefault(p => !string.Equals(p.PlayerId, askerId, StringComparison.OrdinalIgnoreCase))
              ?? ordered[0];

        var nextPlayerId = GetNextTurnPlayerId(CurrentTurnPlayerId ?? GetPlayerByRole(CurrentTurnRole)?.PlayerId);
        SetCurrentTurnPlayer(nextPlayerId);

        ClearPendingQuestion();
        LastWrongGuessId = null;
        LastWrongGuessByRole = null;
        LastWrongGuessByPlayerId = null;
        LastWrongGuessTargetPlayerId = null;
        LastWrongGuessCardId = null;
        LastWrongGuessCardName = null;
        LastWrongGuessCardImageUrl = null;
        TurnDeadlineAt = now.AddSeconds(TurnDurationSeconds);

        return new TimedOutTurn(timedOutPlayer.Role, CurrentTurnRole, TurnDeadlineAt.Value);
    }

    public void RequestRematch(string roleOrPlayerId)
    {
        SyncLegacySeatFields();
        var player = GetPlayerById(roleOrPlayerId) ?? GetPlayerByRole(roleOrPlayerId);
        if (player is null)
        {
            throw new ArgumentOutOfRangeException(nameof(roleOrPlayerId));
        }

        RematchAcceptedPlayerIds.Add(player.PlayerId);
        SyncLegacySeatFields();

        var ordered = GetOrderedPlayers();
        if (ordered.Count == 0 || !ordered.All(p => RematchAcceptedPlayerIds.Contains(p.PlayerId)))
        {
            return;
        }

        var seat0 = ordered.ElementAtOrDefault(0);
        var seat1 = ordered.ElementAtOrDefault(1);
        var winnerSeat = ordered.FirstOrDefault(p =>
            (!string.IsNullOrWhiteSpace(WinnerPlayerId) && string.Equals(p.PlayerId, WinnerPlayerId, StringComparison.OrdinalIgnoreCase)) ||
            (!string.IsNullOrWhiteSpace(WinnerRole) && string.Equals(p.Role, WinnerRole, StringComparison.OrdinalIgnoreCase)));

        CompletedGames.Add(new CompletedGameRecord(
            RoundNumber,
            DateTime.UtcNow,
            Category,
            WinnerRole ?? throw new InvalidOperationException("A completed game must have a winner."),
            CreatorName,
            JoinerName,
            seat0?.TargetCardId ?? CreatorTargetCardId,
            seat1?.TargetCardId ?? JoinerTargetCardId,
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
            (seat0?.FlippedCardIds ?? CreatorFlippedCardIds).ToList(),
            (seat1?.FlippedCardIds ?? JoinerFlippedCardIds).ToList(),
            QuestionHistory.ToList(),
            WinnerPlayerId: winnerSeat?.PlayerId ?? WinnerPlayerId,
            WinnerName: winnerSeat?.Name,
            Players: ordered.Select(p => new PlayerRoundSnapshot(
                p.PlayerId,
                p.Name,
                p.Role,
                p.SeatIndex,
                p.Score,
                p.TargetCardId,
                p.FlippedCardIds.ToList(),
                p.GuessedTargetPlayerIds.ToList()
            )).ToList()));

        RoundNumber++;
        Status = "WaitingForCategory";
        Category = null;
        LayoutSeed = null;
        BoardSize = null;
        BoardCardIds.Clear();
        ProposedCategory = null;
        ProposedBoardSize = null;
        ProposedCategoryByRole = null;
        ProposedCategoryByPlayerId = null;
        CategoryAcceptedPlayerIds.Clear();
        Board = new List<Card>();
        TargetCardId = null;
        CreatorTargetCardId = null;
        JoinerTargetCardId = null;
        CreatorFlippedCardIds.Clear();
        JoinerFlippedCardIds.Clear();
        PlayerBonusPoints.Clear();
        foreach (var p in ordered)
        {
            p.TargetCardId = null;
            p.Score = 0;
            p.FlippedCardIds.Clear();
            p.GuessedTargetPlayerIds.Clear();
        }
        TurnDeadlineAt = null;
        ClearPendingQuestion();
        LastWrongGuessId = null;
        LastWrongGuessByRole = null;
        LastWrongGuessByPlayerId = null;
        LastWrongGuessTargetPlayerId = null;
        LastWrongGuessCardId = null;
        LastWrongGuessCardName = null;
        LastWrongGuessCardImageUrl = null;
        QuestionHistory.Clear();
        QuestionsAskedCount = 0;
        WinnerRole = null;
        WinnerPlayerId = null;
        RematchCreatorAccepted = false;
        RematchJoinerAccepted = false;
        RematchAcceptedPlayerIds.Clear();
        SetCurrentTurnPlayer(ordered[0].PlayerId);
    }
}
