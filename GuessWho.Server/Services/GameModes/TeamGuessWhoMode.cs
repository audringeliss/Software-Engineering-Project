namespace GuessWho.Server.Services.GameModes;

public sealed class TeamGuessWhoMode : GameModeBase
{
    public override string Name => "TeamGuessWho";
    public override bool UsesTeams => true;
    public override int DefaultPlayerCount => GameRoom.TeamModePlayerCount;
    public override int MinPlayersToStart => GameRoom.TeamModePlayerCount;

    public override string? GetTeamKey(RoomPlayerSeat? player) =>
        player is null ? null : GameRoom.GetTeamKeyForSeat(player.SeatIndex);

    public override bool AreTeammates(GameRoom room, RoomPlayerSeat? first, RoomPlayerSeat? second)
    {
        if (first is null || second is null)
        {
            return false;
        }

        if (string.Equals(first.PlayerId, second.PlayerId, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return string.Equals(
            GameRoom.GetTeamKeyForSeat(first.SeatIndex),
            GameRoom.GetTeamKeyForSeat(second.SeatIndex),
            StringComparison.OrdinalIgnoreCase);
    }

    public override IReadOnlyList<RoomPlayerSeat> GetTeammates(GameRoom room, RoomPlayerSeat? player)
    {
        if (player is null)
        {
            return Array.Empty<RoomPlayerSeat>();
        }

        var teamKey = GameRoom.GetTeamKeyForSeat(player.SeatIndex);
        return room.GetOrderedPlayers()
            .Where(p => !string.Equals(p.PlayerId, player.PlayerId, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(GameRoom.GetTeamKeyForSeat(p.SeatIndex), teamKey, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    public override IReadOnlyList<RoomPlayerSeat> GetRivals(GameRoom room, RoomPlayerSeat? player)
    {
        var ordered = room.GetOrderedPlayers();
        if (player is null)
        {
            return ordered;
        }

        var myTeam = GameRoom.GetTeamKeyForSeat(player.SeatIndex);
        return ordered
            .Where(p => !string.Equals(GameRoom.GetTeamKeyForSeat(p.SeatIndex), myTeam, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    public override void SyncTeamBoard(GameRoom room, RoomPlayerSeat? actor)
    {
        if (actor is null)
        {
            return;
        }

        var teamKey = GameRoom.GetTeamKeyForSeat(actor.SeatIndex);
        var teamMembers = room.GetOrderedPlayers()
            .Where(p => string.Equals(GameRoom.GetTeamKeyForSeat(p.SeatIndex), teamKey, StringComparison.OrdinalIgnoreCase))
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

    public override bool HasTeamGuessedAllRivals(GameRoom room, string? teamKey)
    {
        if (string.IsNullOrWhiteSpace(teamKey))
        {
            return false;
        }

        var ordered = room.GetOrderedPlayers();
        var teammates = ordered
            .Where(p => string.Equals(GameRoom.GetTeamKeyForSeat(p.SeatIndex), teamKey, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var rivals = ordered
            .Where(p => !string.Equals(GameRoom.GetTeamKeyForSeat(p.SeatIndex), teamKey, StringComparison.OrdinalIgnoreCase))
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
            ClearLastWrongGuess(room);

            var guesserTeam = GetTeamKey(guesser);
            bool shouldEndGame = HasTeamGuessedAllRivals(room, guesserTeam);
            var winner = shouldEndGame ? DetermineWinner(room, guesser) : null;
            return new GuessOutcome(true, shouldEndGame, winner);
        }

        RecordWrongGuess(room, guesser, targetOpponent, guessedCardId);
        return new GuessOutcome(false, false, null);
    }
}
