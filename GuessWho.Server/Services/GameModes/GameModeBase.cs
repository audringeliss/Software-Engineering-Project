using GuessWho.Server.Models;

namespace GuessWho.Server.Services.GameModes;

public abstract class GameModeBase : IGameMode
{
    public abstract string Name { get; }
    public virtual bool UsesTeams => false;
    public virtual int DefaultPlayerCount => GameRoom.MinPlayers;
    public virtual int MinPlayersToStart => GameRoom.MinPlayers;

    public virtual string? GetTeamKey(RoomPlayerSeat? player) => null;

    public virtual string GetTeamDisplayName(string? teamKey) =>
        string.Equals(teamKey, "teamB", StringComparison.OrdinalIgnoreCase) ? "Team B" : "Team A";

    public virtual bool AreTeammates(GameRoom room, RoomPlayerSeat? first, RoomPlayerSeat? second) => false;

    public virtual IReadOnlyList<RoomPlayerSeat> GetTeammates(GameRoom room, RoomPlayerSeat? player) =>
        Array.Empty<RoomPlayerSeat>();

    public virtual IReadOnlyList<RoomPlayerSeat> GetRivals(GameRoom room, RoomPlayerSeat? player)
    {
        var ordered = room.GetOrderedPlayers();
        if (player is null)
        {
            return ordered;
        }

        return ordered
            .Where(p => !string.Equals(p.PlayerId, player.PlayerId, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    public virtual void SyncTeamBoard(GameRoom room, RoomPlayerSeat? actor)
    {
    }

    public virtual bool HasTeamGuessedAllRivals(GameRoom room, string? teamKey) => false;

    public virtual IReadOnlyList<RoomPlayerSeat> GetQuestionTargets(
        GameRoom room,
        RoomPlayerSeat actor,
        string? requestedTargetPlayerId)
    {
        var rivals = GetRivals(room, actor);
        var singleTarget = !string.IsNullOrWhiteSpace(requestedTargetPlayerId)
            ? rivals.FirstOrDefault(p => string.Equals(p.PlayerId, requestedTargetPlayerId, StringComparison.OrdinalIgnoreCase))
            : rivals.FirstOrDefault();

        return singleTarget is null ? Array.Empty<RoomPlayerSeat>() : new[] { singleTarget };
    }

    public virtual string GetNextTurnPlayerId(GameRoom room, string? currentPlayerId)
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
        return ordered[startIndex].PlayerId;
    }

    public virtual RoomPlayerSeat? DetermineWinner(GameRoom room, RoomPlayerSeat guesser) => guesser;

    public virtual GuessOutcome ApplyGuess(
        GameRoom room,
        RoomPlayerSeat guesser,
        RoomPlayerSeat targetOpponent,
        string? guessedCardId)
    {
        var rivals = GetRivals(room, guesser);
        bool isCorrect = !string.IsNullOrWhiteSpace(guessedCardId) &&
                         !string.IsNullOrWhiteSpace(targetOpponent.TargetCardId) &&
                         guessedCardId.Equals(targetOpponent.TargetCardId, StringComparison.OrdinalIgnoreCase);

        if (isCorrect)
        {
            guesser.Score += 1;
            guesser.GuessedTargetPlayerIds.Add(targetOpponent.PlayerId);
            ClearLastWrongGuess(room);

            bool shouldEndGame = rivals.All(opp => guesser.GuessedTargetPlayerIds.Contains(opp.PlayerId));
            var winner = shouldEndGame ? DetermineWinner(room, guesser) : null;
            return new GuessOutcome(true, shouldEndGame, winner);
        }

        RecordWrongGuess(room, guesser, targetOpponent, guessedCardId);
        return new GuessOutcome(false, false, null);
    }

    protected static void ClearLastWrongGuess(GameRoom room)
    {
        room.LastWrongGuessId = null;
        room.LastWrongGuessByRole = null;
        room.LastWrongGuessByPlayerId = null;
        room.LastWrongGuessTargetPlayerId = null;
        room.LastWrongGuessCardId = null;
        room.LastWrongGuessCardName = null;
        room.LastWrongGuessCardImageUrl = null;
    }

    protected static void RecordWrongGuess(
        GameRoom room,
        RoomPlayerSeat guesser,
        RoomPlayerSeat targetOpponent,
        string? guessedCardId)
    {
        var guessedCard = !string.IsNullOrWhiteSpace(guessedCardId)
            ? room.Board.FirstOrDefault(c => string.Equals(c.Id, guessedCardId, StringComparison.OrdinalIgnoreCase))
            : null;

        room.LastWrongGuessByRole = guesser.Role;
        room.LastWrongGuessByPlayerId = guesser.PlayerId;
        room.LastWrongGuessTargetPlayerId = targetOpponent.PlayerId;
        room.LastWrongGuessCardId = guessedCard?.Id ?? guessedCardId;
        room.LastWrongGuessCardName = guessedCard?.Name ?? "that character";
        room.LastWrongGuessCardImageUrl = guessedCard?.ImageUrl ?? string.Empty;
        room.LastWrongGuessId = Guid.NewGuid().ToString("N");
    }
}
