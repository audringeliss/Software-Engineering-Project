using GuessWho.Server.Models;

namespace GuessWho.Server.Services.GameModes;

public interface IGameMode
{
    string Name { get; }
    bool UsesTeams { get; }
    int DefaultPlayerCount { get; }
    int MinPlayersToStart { get; }

    string? GetTeamKey(RoomPlayerSeat? player);
    string GetTeamDisplayName(string? teamKey);
    bool AreTeammates(GameRoom room, RoomPlayerSeat? first, RoomPlayerSeat? second);
    IReadOnlyList<RoomPlayerSeat> GetTeammates(GameRoom room, RoomPlayerSeat? player);
    IReadOnlyList<RoomPlayerSeat> GetRivals(GameRoom room, RoomPlayerSeat? player);
    void SyncTeamBoard(GameRoom room, RoomPlayerSeat? actor);
    bool HasTeamGuessedAllRivals(GameRoom room, string? teamKey);

    IReadOnlyList<RoomPlayerSeat> GetQuestionTargets(
        GameRoom room,
        RoomPlayerSeat actor,
        string? requestedTargetPlayerId);

    string GetNextTurnPlayerId(GameRoom room, string? currentPlayerId);
    RoomPlayerSeat? DetermineWinner(GameRoom room, RoomPlayerSeat guesser);
    GuessOutcome ApplyGuess(
        GameRoom room,
        RoomPlayerSeat guesser,
        RoomPlayerSeat targetOpponent,
        string? guessedCardId);
}

public sealed record GuessOutcome(
    bool IsCorrect,
    bool ShouldEndGame,
    RoomPlayerSeat? Winner);
