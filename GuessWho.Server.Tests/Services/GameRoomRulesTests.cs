using GuessWho.Server.Models;
using GuessWho.Server.Services;

namespace GuessWho.Server.Tests.Services;

public sealed class GameRoomRulesTests
{
    private static GameRoom CreateRoom(int players, string mode = "EveryoneVsEveryone")
    {
        var room = new GameRoom { Code = "ABC123", GameMode = mode, TargetPlayerCount = players };
        for (var i = 0; i < players; i++)
        {
            room.Players.Add(new RoomPlayerSeat { PlayerId = $"p{i}", Name = $"Player{i}", SeatIndex = i });
        }

        room.SyncLegacySeatFields();
        return room;
    }

    [Fact]
    public void TeamHelpers_SeparateTeammatesFromRivals()
    {
        var room = CreateRoom(4, "TeamGuessWho");
        var seats = room.GetOrderedPlayers();

        Assert.True(room.AreTeammates(seats[0], seats[2]));
        Assert.False(room.AreTeammates(seats[0], seats[1]));
        Assert.False(room.AreTeammates(seats[0], seats[0]));
        Assert.False(room.AreTeammates(null, seats[0]));
        Assert.Equal("p2", Assert.Single(room.GetTeammates(seats[0])).PlayerId);
        Assert.Empty(room.GetTeammates(null));
        Assert.Equal(["p1", "p3"], room.GetRivals(seats[0]).Select(p => p.PlayerId));
        Assert.Equal(4, room.GetRivals(null).Count);
        Assert.Equal("teamB", room.GetTeamKeyForPlayerId("P3"));
        Assert.Null(room.GetTeamKeyForPlayerId("unknown"));
        Assert.Equal("Team B", GameRoom.GetTeamNameForKey("TEAMB"));
        Assert.Equal("Team A", GameRoom.GetTeamNameForKey(null));
    }

    [Fact]
    public void TeamHelpers_AreInactiveOutsideTeamMode()
    {
        var room = CreateRoom(3);
        var seats = room.GetOrderedPlayers();
        seats[0].FlippedCardIds.Add("c1");

        room.SyncTeamBoard(seats[0]);

        Assert.False(room.AreTeammates(seats[0], seats[2]));
        Assert.Empty(room.GetTeammates(seats[0]));
        Assert.Empty(seats[2].FlippedCardIds);
    }

    [Fact]
    public void TeamProgress_CombinesScoresGuessesAndFlippedCards()
    {
        var room = CreateRoom(4, "TeamGuessWho");
        var seats = room.GetOrderedPlayers();
        seats[0].Score = 1;
        seats[2].Score = 0.5;
        seats[0].GuessedTargetPlayerIds.Add("p1");
        Assert.False(room.HasTeamGuessedAllRivals("teamA"));
        seats[2].GuessedTargetPlayerIds.Add("p3");
        seats[0].FlippedCardIds.Add("c1");
        seats[2].FlippedCardIds.Add("c2");

        room.SyncTeamBoard(seats[0]);
        room.SyncTeamBoard(null);

        Assert.Equal(1.5, room.GetTeamScore("teamA"));
        Assert.Equal(0, room.GetTeamScore(" "));
        Assert.True(room.HasTeamGuessedAllRivals("teamA"));
        Assert.False(room.HasTeamGuessedAllRivals("teamB"));
        Assert.False(room.HasTeamGuessedAllRivals(null));
        Assert.False(CreateRoom(1, "TeamGuessWho").HasTeamGuessedAllRivals("teamA"));
        Assert.True(seats[0].FlippedCardIds.SetEquals(["c1", "c2"]));
        Assert.True(seats[2].FlippedCardIds.SetEquals(["c1", "c2"]));
        Assert.Empty(seats[1].FlippedCardIds);
    }

    [Fact]
    public void NextTurn_WrapsAroundAndSkipsFinishedDetectives()
    {
        var classic = CreateRoom(3);
        Assert.Equal("p1", classic.GetNextTurnPlayerId("p0"));
        Assert.Equal("p0", classic.GetNextTurnPlayerId("p2"));
        Assert.Equal("p0", classic.GetNextTurnPlayerId("unknown"));
        Assert.Equal(string.Empty, new GameRoom().GetNextTurnPlayerId("p0"));

        var detective = CreateRoom(3, "MysteryDetective");
        detective.GetPlayerById("p1")!.GuessedTargetPlayerIds.UnionWith(["p0", "p2"]);
        Assert.Equal("p2", detective.GetNextTurnPlayerId("p0"));

        detective.GetPlayerById("p0")!.GuessedTargetPlayerIds.UnionWith(["p1", "p2"]);
        Assert.False(detective.AllPlayersGuessedAllOpponents());
        detective.GetPlayerById("p2")!.GuessedTargetPlayerIds.UnionWith(["p0", "p1"]);
        Assert.True(detective.AllPlayersGuessedAllOpponents());
        Assert.Equal("p1", detective.GetNextTurnPlayerId("p0"));
    }

    [Fact]
    public void DetectiveWinner_IsDecidedByScoreThenBonusThenQuestions()
    {
        var room = CreateRoom(3, "MysteryDetective");
        Assert.Null(new GameRoom().DetermineMysteryDetectiveWinner());

        room.QuestionHistory.Add(new RoomQuestionHistoryResponse("Q", "true", "creator", "p0", "p1"));
        Assert.Equal("p1", room.DetermineMysteryDetectiveWinner()!.PlayerId);

        room.AddBonusPoints("p2", 1);
        room.AddBonusPoints("p1", 0);
        Assert.Equal("p2", room.DetermineMysteryDetectiveWinner()!.PlayerId);
        Assert.Equal(0, room.GetBonusPoints("p1"));
        Assert.Equal(0, room.GetBonusPoints(null));

        room.GetPlayerById("p0")!.Score = 3;
        Assert.Equal("p0", room.DetermineMysteryDetectiveWinner()!.PlayerId);
    }

    [Fact]
    public void PendingTargets_PreferTheListOverTheSingleTarget()
    {
        var room = CreateRoom(3);
        Assert.Empty(room.GetEffectivePendingTargets());
        room.PendingQuestionTargetPlayerId = "p1";
        Assert.Equal(["p1"], room.GetEffectivePendingTargets());
        room.PendingQuestionTargetPlayerIds.AddRange(["p1", "p2"]);
        Assert.Equal(["p1", "p2"], room.GetEffectivePendingTargets());
    }

    [Fact]
    public void SyncLegacySeatFields_RestoresSeatsFromLegacyValues()
    {
        var room = CreateRoom(2);
        room.CreatorTargetCardId = "c1";
        room.JoinerTargetCardId = "c2";
        room.CreatorFlippedCardIds.Add("c3");
        room.JoinerFlippedCardIds.Add("c4");
        room.WinnerRole = "joiner";
        room.ProposedCategoryByRole = "creator";
        room.CurrentTurnPlayerId = null;
        room.CurrentTurnRole = "joiner";

        room.SyncLegacySeatFields();

        var seats = room.GetOrderedPlayers();
        Assert.Equal("c1", seats[0].TargetCardId);
        Assert.Equal("c2", seats[1].TargetCardId);
        Assert.Contains("c3", seats[0].FlippedCardIds);
        Assert.Contains("c4", seats[1].FlippedCardIds);
        Assert.Equal("p1", room.WinnerPlayerId);
        Assert.Equal("p0", room.ProposedCategoryByPlayerId);
        Assert.Contains("p0", room.CategoryAcceptedPlayerIds);
        Assert.Equal("p1", room.CurrentTurnPlayerId);

        room.WinnerRole = null;
        room.SyncLegacySeatFields();
        Assert.Equal("joiner", room.WinnerRole);
    }

    [Fact]
    public void AdvanceExpiredTurn_OnlyActsOnExpiredRunningTurns()
    {
        var now = DateTime.UtcNow;
        var room = CreateRoom(2);
        Assert.Null(room.AdvanceExpiredTurn(now));
        room.Status = "Playing";
        Assert.Null(room.AdvanceExpiredTurn(now));
        room.TurnDeadlineAt = now.AddSeconds(1);
        Assert.Null(room.AdvanceExpiredTurn(now));
        Assert.Null(new GameRoom { Status = "Playing", TurnDeadlineAt = now }.AdvanceExpiredTurn(now));

        room.TurnDeadlineAt = now;
        var timedOut = room.AdvanceExpiredTurn(now);
        Assert.Equal("creator", timedOut!.TimedOutRole);
        Assert.Equal("p1", room.CurrentTurnPlayerId);
    }

    [Fact]
    public void RequestRematch_StartsANewRoundOnceEveryoneAccepts()
    {
        var room = CreateRoom(2);
        room.Status = "GameOver";
        room.WinnerPlayerId = "p1";
        room.Board = [new Card { Id = "c1", Name = "Lion" }];
        room.GetPlayerById("p1")!.Score = 1;
        Assert.Throws<ArgumentOutOfRangeException>(() => room.RequestRematch("stranger"));

        room.RequestRematch("p0");
        Assert.True(room.RematchCreatorAccepted);
        Assert.Equal("GameOver", room.Status);

        room.RequestRematch("joiner");
        Assert.Equal("WaitingForCategory", room.Status);
        Assert.Equal(2, room.RoundNumber);
        Assert.Empty(room.Board);
        Assert.Equal(0, room.GetPlayerById("p1")!.Score);
        Assert.Empty(room.RematchAcceptedPlayerIds);
        Assert.Equal("Player1", Assert.Single(room.CompletedGames).WinnerName);
    }
}
