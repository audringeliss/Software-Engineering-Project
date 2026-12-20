using GuessWho.Server.Models;

namespace GuessWho.Server.Services;

public interface IRoomStateBuilder
{
    object Build(GameRoom room, string role, string? viewerPlayerId = null);
}

public sealed class RoomStateBuilder : IRoomStateBuilder
{
    private readonly GameRoomStore _roomStore;

    public RoomStateBuilder(GameRoomStore roomStore)
    {
        _roomStore = roomStore;
    }

    public object Build(GameRoom room, string role, string? viewerPlayerId = null)
    {
        room.SyncLegacySeatFields();
        var orderedPlayers = room.GetOrderedPlayers();
        var viewer = room.GetPlayerById(viewerPlayerId) ?? room.GetPlayerByRole(role) ?? orderedPlayers.FirstOrDefault();
        var effectiveRole = viewer?.Role ?? role;
        var viewerTeamKey = room.GetTeamKeyForPlayer(viewer);

        var flippedSet = viewer?.FlippedCardIds
            ?? (effectiveRole == "creator" ? room.CreatorFlippedCardIds : room.JoinerFlippedCardIds);

        var otherPlayers = orderedPlayers
            .Where(p => viewer is null || !string.Equals(p.PlayerId, viewer.PlayerId, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var teammates = room.GetTeammates(viewer);
        var primaryTeammate = teammates.FirstOrDefault();
        var teammateTargetCard = primaryTeammate is not null && !string.IsNullOrWhiteSpace(primaryTeammate.TargetCardId)
            ? room.Board.FirstOrDefault(c => string.Equals(c.Id, primaryTeammate.TargetCardId, StringComparison.OrdinalIgnoreCase))
            : null;

        var primaryOpponent = otherPlayers.FirstOrDefault();
        var opponentFlippedSet = primaryOpponent?.FlippedCardIds
            ?? (effectiveRole == "creator" ? room.JoinerFlippedCardIds : room.CreatorFlippedCardIds);

        var boardWithFlipState = room.Board.Select(c => new
        {
            c.Id,
            c.Name,
            c.Category,
            c.ImageUrl,
            c.Attributes,
            IsFlipped = flippedSet.Contains(c.Id)
        }).ToList();

        string? myTargetId = !string.IsNullOrWhiteSpace(viewer?.TargetCardId)
            ? viewer!.TargetCardId
            : (effectiveRole == "creator"
                ? room.CreatorTargetCardId
                : (effectiveRole == "joiner" ? room.JoinerTargetCardId : null));

        var myTargetCard = !string.IsNullOrWhiteSpace(myTargetId)
            ? room.Board.FirstOrDefault(c => string.Equals(c.Id, myTargetId, StringComparison.OrdinalIgnoreCase))
            : null;

        bool allPlayersSelected = orderedPlayers.Count >= 2 &&
                                orderedPlayers.All(p => !string.IsNullOrWhiteSpace(p.TargetCardId));

        var opponentTargets = otherPlayers
            .Where(opp =>
                room.Status == "GameOver" ||
                room.AreTeammates(viewer, opp) ||
                (viewer != null && viewer.GuessedTargetPlayerIds.Contains(opp.PlayerId)))
            .Where(opp => !string.IsNullOrWhiteSpace(opp.TargetCardId))
            .Select(opp => new
            {
                opp.PlayerId,
                opp.Name,
                opp.Role,
                opp.SeatIndex,
                TeamKey = room.IsTeamGuessWho ? GameRoom.GetTeamKeyForSeat(opp.SeatIndex) : null,
                TeamName = room.IsTeamGuessWho ? GameRoom.GetTeamNameForKey(GameRoom.GetTeamKeyForSeat(opp.SeatIndex)) : null,
                IsTeammate = room.AreTeammates(viewer, opp),
                TargetCard = room.Board.FirstOrDefault(c => string.Equals(c.Id, opp.TargetCardId, StringComparison.OrdinalIgnoreCase))
            })
            .ToList();

        var opponentTargetCard =
            opponentTargets.FirstOrDefault(t =>
                !t.IsTeammate &&
                !string.IsNullOrWhiteSpace(room.WinnerPlayerId) &&
                string.Equals(t.PlayerId, room.WinnerPlayerId, StringComparison.OrdinalIgnoreCase))?.TargetCard
            ?? opponentTargets.FirstOrDefault(t =>
                !t.IsTeammate &&
                !string.IsNullOrWhiteSpace(room.LastWrongGuessTargetPlayerId) &&
                string.Equals(t.PlayerId, room.LastWrongGuessTargetPlayerId, StringComparison.OrdinalIgnoreCase))?.TargetCard
            ?? opponentTargets.FirstOrDefault(t => !t.IsTeammate)?.TargetCard
            ?? opponentTargets.FirstOrDefault()?.TargetCard;

        var opponentGuessTargetCard = room.Status == "GameOver" ? myTargetCard : null;

        var winnerPlayer = room.GetPlayerById(room.WinnerPlayerId) ?? room.GetPlayerByRole(room.WinnerRole);
        var winningTeamKey = room.IsTeamGuessWho ? room.GetTeamKeyForPlayer(winnerPlayer) : null;
        string? winnerName = room.IsTeamGuessWho && !string.IsNullOrWhiteSpace(winningTeamKey)
            ? GameRoom.GetTeamNameForKey(winningTeamKey)
            : (winnerPlayer?.Name
                ?? (room.WinnerRole == "creator"
                    ? room.CreatorName
                    : (room.WinnerRole == "joiner" ? room.JoinerName : null)));

        var playerFlippedCardIds = orderedPlayers
            .Where(p => !string.IsNullOrWhiteSpace(p.PlayerId))
            .ToDictionary(
                p => p.PlayerId,
                p => p.FlippedCardIds.ToList(),
                StringComparer.OrdinalIgnoreCase);

        var presenceCheckedAt = DateTime.UtcNow;
        var questionsAskedByPlayer = CountQuestionsByAsker(room);
        var playersSummary = orderedPlayers.Select(p =>
        {
            var pTeamKey = room.IsTeamGuessWho ? GameRoom.GetTeamKeyForSeat(p.SeatIndex) : null;
            var isViewer = string.Equals(p.PlayerId, viewerPlayerId, StringComparison.OrdinalIgnoreCase);
            return new
            {
                p.PlayerId,
                p.Name,
                p.Role,
                p.SeatIndex,
                p.IsHost,
                TeamKey = pTeamKey,
                TeamName = room.IsTeamGuessWho ? GameRoom.GetTeamNameForKey(pTeamKey) : null,
                TeamScore = room.IsTeamGuessWho ? room.GetTeamScore(pTeamKey) : p.Score,
                p.Score,
                BonusPoints = room.GetBonusPoints(p.PlayerId),
                HasSelectedTarget = !string.IsNullOrWhiteSpace(p.TargetCardId),
                OpenCardsCount = Math.Max(0, room.Board.Count - p.FlippedCardIds.Count),
                FlippedCardIds = p.FlippedCardIds.ToList(),
                GuessedTargetPlayerIds = p.GuessedTargetPlayerIds.ToList(),
                IsCurrentTurn = string.Equals(room.CurrentTurnPlayerId, p.PlayerId, StringComparison.OrdinalIgnoreCase),
                QuestionsAsked = questionsAskedByPlayer.GetValueOrDefault(p.PlayerId),
                ConnectionStatus = isViewer
                    ? "online"
                    : _roomStore.GetPresenceStatus(room.Code, p.PlayerId, presenceCheckedAt)
            };
        }).ToList();

        var seat0 = orderedPlayers.ElementAtOrDefault(0);
        var seat1 = orderedPlayers.ElementAtOrDefault(1);
        var hasAcceptedProposedCategory = viewer != null && room.CategoryAcceptedPlayerIds.Contains(viewer.PlayerId);

        return new
        {
            room.Code,
            room.GameMode,
            room.TargetPlayerCount,
            PlayersCount = orderedPlayers.Count,
            Players = playersSummary,
            ViewerTeamKey = viewerTeamKey,
            ViewerTeamName = room.IsTeamGuessWho ? GameRoom.GetTeamNameForKey(viewerTeamKey) : null,
            TeamAScore = room.IsTeamGuessWho ? room.GetTeamScore("teamA") : (double?)null,
            TeamBScore = room.IsTeamGuessWho ? room.GetTeamScore("teamB") : (double?)null,
            room.Status,
            room.RoundNumber,
            room.RematchCreatorAccepted,
            room.RematchJoinerAccepted,
            RematchAcceptedPlayerIds = room.RematchAcceptedPlayerIds.ToList(),
            CompletedGamesCount = room.CompletedGames.Count,
            room.Category,
            BoardSize = room.BoardSize ?? room.Board.Count,
            room.LayoutSeed,
            room.ProposedCategory,
            room.ProposedBoardSize,
            room.ProposedCategoryByRole,
            room.ProposedCategoryByPlayerId,
            CategoryAcceptedPlayerIds = room.CategoryAcceptedPlayerIds.ToList(),
            HasAcceptedProposedCategory = hasAcceptedProposedCategory,
            room.CurrentTurnRole,
            room.CurrentTurnPlayerId,
            room.TurnDeadlineAt,
            ServerTime = DateTime.UtcNow,
            room.QuestionsAskedCount,
            room.PendingQuestion,
            room.PendingQuestionAskedByRole,
            room.PendingQuestionAskedByPlayerId,
            room.PendingQuestionTargetPlayerId,
            PendingQuestionTargetPlayerIds = room.PendingQuestionTargetPlayerIds.ToList(),
            PendingQuestionAnsweredPlayerIds = room.PendingQuestionAnsweredPlayerIds.ToList(),
            PendingQuestionAnswers = room.PendingQuestionAnswers.ToList(),
            room.WinnerRole,
            room.WinnerPlayerId,
            WinningTeamKey = winningTeamKey,
            WinnerName = winnerName,
            CreatorName = room.CreatorName,
            JoinerName = room.JoinerName,
            Role = effectiveRole,
            PlayerId = viewer?.PlayerId ?? viewerPlayerId,
            MyScore = viewer?.Score ?? 0,
            MyTeamScore = room.IsTeamGuessWho ? room.GetTeamScore(viewerTeamKey) : (viewer?.Score ?? 0),
            MyBonusPoints = room.GetBonusPoints(viewer?.PlayerId),
            HasSelectedTarget = !string.IsNullOrWhiteSpace(myTargetId),
            BothTargetsSelected = allPlayersSelected,
            MyTargetCard = myTargetCard,
            TeammateTargetCard = teammateTargetCard,
            OpponentTargetCard = opponentTargetCard,
            OpponentGuessTargetCard = opponentGuessTargetCard,
            RevealedOpponentTargets = opponentTargets,
            room.LastWrongGuessId,
            room.LastWrongGuessByRole,
            room.LastWrongGuessByPlayerId,
            room.LastWrongGuessTargetPlayerId,
            room.LastWrongGuessCardId,
            room.LastWrongGuessCardName,
            room.LastWrongGuessCardImageUrl,
            Board = boardWithFlipState,
            TotalCardsCount = room.Board.Count,
            CreatorOpenCardsCount = room.Board.Count - (seat0?.FlippedCardIds.Count ?? room.CreatorFlippedCardIds.Count),
            JoinerOpenCardsCount = room.Board.Count - (seat1?.FlippedCardIds.Count ?? room.JoinerFlippedCardIds.Count),
            OpponentFlippedCardIds = opponentFlippedSet,
            PlayerFlippedCardIds = playerFlippedCardIds,
            room.QuestionHistory
        };
    }

    private static Dictionary<string, int> CountQuestionsByAsker(GameRoom room)
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        RoomQuestionHistoryResponse? previous = null;
        foreach (var entry in room.QuestionHistory)
        {
            var askerId = entry.AskedByPlayerId
                ?? room.GetPlayerByRole(entry.AskedByRole)?.PlayerId;
            var isSamePoll = previous is not null &&
                string.Equals(previous.AskedByPlayerId, entry.AskedByPlayerId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(previous.AskedByRole, entry.AskedByRole, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(previous.Question, entry.Question, StringComparison.Ordinal) &&
                !string.Equals(previous.TargetPlayerId, entry.TargetPlayerId, StringComparison.OrdinalIgnoreCase);
            previous = entry;

            if (isSamePoll || string.IsNullOrWhiteSpace(askerId))
            {
                continue;
            }

            counts[askerId] = counts.GetValueOrDefault(askerId) + 1;
        }

        return counts;
    }
}
