using GuessWho.Server.Models;
using GuessWho.Server.Services;

namespace GuessWho.Server.Tests.Services;

public sealed partial class GameRoomAndEngineBranchTests
{
    [Fact]
    public void SwitchTeam_MovesPlayerBetweenTeams_AndRejectsInvalidStateOrUnknownPlayer()
    {
        var store = new GameRoomStore(_factory);
        var room = store.Create("Host", gameMode: "TeamGuessWho");
        var p2 = store.Join(room, "Player2")!;
        var p3 = store.Join(room, "Player3")!;

        Assert.NotNull(p2);
        Assert.NotNull(p3);

        // Unknown player returns false
        Assert.False(store.SwitchTeam(room, "unknown-player"));

        // Switching p3 while WaitingForPlayer succeeds
        Assert.True(store.SwitchTeam(room, p3));

        // Once the 4th player joins, status becomes "WaitingForCategory", so SwitchTeam returns false
        var p4 = store.Join(room, "Player4")!;
        Assert.NotNull(p4);
        Assert.Equal("WaitingForCategory", room.Status);
        Assert.False(store.SwitchTeam(room, p3));
    }

    [Fact]
    public void StartMatchEarly_RejectsNonHostOrInsufficientPlayers_AndStartsWhenHostAndReady()
    {
        var store = new GameRoomStore(_factory);
        var room = store.Create("Host", maxPlayers: 4);
        var guestId = store.Join(room, "Guest")!;

        Assert.False(store.StartMatchEarly(room, guestId));

        Assert.True(store.StartMatchEarly(room, room.CreatorId));
        Assert.Equal("WaitingForCategory", room.Status);
        Assert.Equal(2, room.TargetPlayerCount);
    }

    [Fact]
    public void ExecuteAtomic_ReturnsDefaultWhenRoomDoesNotExist()
    {
        var store = new GameRoomStore(_factory);

        var result = store.ExecuteAtomic("MISSING", _ => "should-not-run");

        Assert.Null(result);
    }

    [Fact]
    public void RequestRematch_ThrowsForUnknownPlayer_AndResetsStateWhenAllAccept()
    {
        var store = new GameRoomStore(_factory);
        var room = store.Create("Host");
        var guestId = store.Join(room, "Guest")!;

        Assert.Throws<ArgumentOutOfRangeException>(() => room.RequestRematch("unknown-player"));

        room.Status = "GameOver";
        room.Category = "Animals";
        room.RoundNumber = 1;
        room.QuestionsAskedCount = 5;
        room.WinnerPlayerId = room.CreatorId;
        room.WinnerRole = "creator";
        room.Board = [new Card { Id = "c1", Name = "Fox", Category = "Animals", Attributes = ["tail"] }];

        room.RequestRematch(room.CreatorId);
        Assert.Equal("GameOver", room.Status);
        Assert.Equal(1, room.RoundNumber);

        room.RequestRematch(guestId);
        Assert.Single(room.CompletedGames);
        Assert.Equal("WaitingForCategory", room.Status);
        Assert.Equal(2, room.RoundNumber);
        Assert.Equal(0, room.QuestionsAskedCount);
        Assert.Empty(room.Board);
    }

    [Fact]
    public void ConnectPlayer_RejectsInvalidRoomPlayerOrConflictingConnection()
    {
        var store = new GameRoomStore(_factory);
        var room = store.Create("Host");
        var secondRoom = store.Create("OtherHost");
        var secondGuestId = store.Join(secondRoom, "OtherGuest")!;

        Assert.False(store.ConnectPlayer(room.Code, room.CreatorId, "unopened-conn"));

        store.ConnectionOpened("conn-1");
        Assert.False(store.ConnectPlayer("NOPE01", room.CreatorId, "conn-1"));
        Assert.False(store.ConnectPlayer(room.Code, "missing-player", "conn-1"));

        Assert.True(store.ConnectPlayer(room.Code, room.CreatorId, "conn-1"));
        Assert.False(store.ConnectPlayer(secondRoom.Code, secondGuestId, "conn-1"));
    }

    [Fact]
    public void DetermineMysteryDetectiveWinner_BreaksTiesByBonusPointsAndFewestQuestions()
    {
        var room = new GameRoom { GameMode = "MysteryDetective" };
        var p1 = new RoomPlayerSeat { PlayerId = "p1", Name = "Alice", Role = "creator", SeatIndex = 0, Score = 2 };
        var p2 = new RoomPlayerSeat { PlayerId = "p2", Name = "Bob", Role = "joiner", SeatIndex = 1, Score = 2 };
        room.Players.AddRange([p1, p2]);

        room.AddBonusPoints("p2", 1);
        var winnerWithBonus = room.DetermineMysteryDetectiveWinner();
        Assert.Equal("p2", winnerWithBonus!.PlayerId);

        room.AddBonusPoints("p1", 1);
        room.QuestionHistory.Add(new RoomQuestionHistoryResponse("Q1", "Yes", "joiner", "p2", "p1", "Alice"));
        var winnerWithFewerQuestions = room.DetermineMysteryDetectiveWinner();
        Assert.Equal("p1", winnerWithFewerQuestions!.PlayerId);
    }

    [Fact]
    public void AdvanceExpiredTurn_ReturnsNullWhenNotPlayingOrNotExpired()
    {
        var store = new GameRoomStore(_factory);
        var room = store.Create("Host");
        var guestId = store.Join(room, "Guest")!;
        Assert.NotNull(guestId);

        var now = DateTime.UtcNow;

        room.Status = "WaitingForCategory";
        room.TurnDeadlineAt = now.AddSeconds(-10);
        Assert.Null(room.AdvanceExpiredTurn(now));

        room.Status = "Playing";
        room.CurrentTurnPlayerId = room.CreatorId;
        room.CurrentTurnRole = "creator";
        room.TurnDeadlineAt = now.AddSeconds(30);
        Assert.Null(room.AdvanceExpiredTurn(now));
    }

    [Fact]
    public void ConnectionLifecycle_AndExpireDisconnectedPlayers_RunWithoutError()
    {
        var store = new GameRoomStore(_factory);
        var room = store.Create("Host");
        var guestId = store.Join(room, "Guest")!;

        store.ConnectionOpened("conn-guest");
        Assert.True(store.ConnectPlayer(room.Code, guestId, "conn-guest"));
        store.ConnectionClosed("conn-guest");

        _ = store.ExpireDisconnectedPlayers(DateTime.UtcNow.AddMinutes(10));
    }
}