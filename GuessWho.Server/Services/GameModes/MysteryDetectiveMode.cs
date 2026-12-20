namespace GuessWho.Server.Services.GameModes;

public sealed class MysteryDetectiveMode : GameModeBase
{
    public override string Name => "MysteryDetective";

    public override IReadOnlyList<RoomPlayerSeat> GetQuestionTargets(
        GameRoom room,
        RoomPlayerSeat actor,
        string? requestedTargetPlayerId)
    {
        return GetRivals(room, actor)
            .Where(p => !actor.GuessedTargetPlayerIds.Contains(p.PlayerId))
            .ToList();
    }

    public override string GetNextTurnPlayerId(GameRoom room, string? currentPlayerId)
    {
        var ordered = room.GetOrderedPlayers();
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

        for (var offset = 0; offset < ordered.Count; offset++)
        {
            var candidate = ordered[(startIndex + offset) % ordered.Count];
            if (!room.HasGuessedAllRivals(candidate))
            {
                return candidate.PlayerId;
            }
        }

        return fallbackId;
    }

    public override RoomPlayerSeat? DetermineWinner(GameRoom room, RoomPlayerSeat guesser)
    {
        var ordered = room.GetOrderedPlayers();
        if (ordered.Count == 0)
        {
            return guesser;
        }

        return ordered
            .OrderByDescending(p => p.Score)
            .ThenByDescending(p => room.GetBonusPoints(p.PlayerId))
            .ThenBy(p => room.QuestionHistory.Count(q =>
                string.Equals(q.AskedByPlayerId, p.PlayerId, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(q.AskedByRole, p.Role, StringComparison.OrdinalIgnoreCase)))
            .ThenBy(p => p.SeatIndex)
            .FirstOrDefault() ?? guesser;
    }

    public override GuessOutcome ApplyGuess(
        GameRoom room,
        RoomPlayerSeat guesser,
        RoomPlayerSeat targetOpponent,
        string? guessedCardId)
    {
        bool isCorrect = !string.IsNullOrWhiteSpace(guessedCardId) &&
                         !string.IsNullOrWhiteSpace(targetOpponent.TargetCardId) &&
                         guessedCardId.Equals(targetOpponent.TargetCardId, StringComparison.OrdinalIgnoreCase);

        if (isCorrect)
        {
            guesser.Score += 1;
            guesser.GuessedTargetPlayerIds.Add(targetOpponent.PlayerId);

            var questionsAskedByGuesser = room.QuestionHistory.Count(q =>
                string.Equals(q.AskedByPlayerId, guesser.PlayerId, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(q.AskedByRole, guesser.Role, StringComparison.OrdinalIgnoreCase));

            if (questionsAskedByGuesser <= GameRoom.MysteryDetectiveBonusQuestionThreshold)
            {
                guesser.Score += GameRoom.MysteryDetectiveBonusPoints;
                room.AddBonusPoints(guesser.PlayerId, GameRoom.MysteryDetectiveBonusPoints);
            }

            ClearLastWrongGuess(room);
            bool shouldEndGame = room.AllPlayersGuessedAllOpponents();
            var winner = shouldEndGame ? DetermineWinner(room, guesser) : null;
            return new GuessOutcome(true, shouldEndGame, winner);
        }

        guesser.Score -= GameRoom.MysteryDetectiveWrongGuessPenalty;
        RecordWrongGuess(room, guesser, targetOpponent, guessedCardId);
        return new GuessOutcome(false, false, null);
    }
}
