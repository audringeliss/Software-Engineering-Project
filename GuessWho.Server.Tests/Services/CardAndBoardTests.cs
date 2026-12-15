using System.Text;
using System.Text.Json;
using GuessWho.Server.Extensions;
using GuessWho.Server.Models;
using GuessWho.Server.Services;
using Microsoft.AspNetCore.Hosting;
using NSubstitute;

namespace GuessWho.Server.Tests.Services;

public sealed class CardAndBoardTests
{
    private static CardDataLoader CreateLoader()
    {
        var environment = Substitute.For<IWebHostEnvironment>();
        environment.ContentRootPath.Returns(Path.GetTempPath());
        return new CardDataLoader(environment);
    }

    private static MemoryStream Json(string json) => new(Encoding.UTF8.GetBytes(json));

    [Fact]
    public void Cards_AreEqualByIdAndSortedByName()
    {
        var lion = new Card("1", "Lion", "animals", ["mane"], new BoardPosition(1, 2));
        var renamedLion = new Card { Id = "1", Name = "Big cat" };
        var bear = new Card { Id = "2", Name = "bear" };

        Assert.True(lion.Equals(renamedLion));
        Assert.True(lion.Equals((object)renamedLion));
        Assert.Equal(lion.GetHashCode(), renamedLion.GetHashCode());
        Assert.False(lion.Equals(bear));
        Assert.False(lion.Equals((Card?)null));
        Assert.False(lion.Equals((object)"1"));
        Assert.True(lion.CompareTo(bear) > 0);
        Assert.Equal(1, lion.CompareTo(null));
        Assert.Equal(2, lion.Position.Column);
        Assert.False(lion.IsFlipped);
    }

    [Fact]
    public void HasAttribute_ReturnsFalseForMissingInput()
    {
        Assert.False(((Card)null!).HasAttribute("mane"));
        Assert.False(new Card().HasAttribute(" "));
    }

    [Fact]
    public void Player_CountsWins()
    {
        var player = new Player("p1", "Alice");
        player.IncrementWins();
        player.IncrementWins();

        Assert.Equal("p1", player.Id);
        Assert.Equal("Alice", player.Name);
        Assert.Equal(2, player.GamesWon);
    }

    [Fact]
    public async Task Loader_AcceptsNumericIdsAndEmptyDocuments()
    {
        var cards = await CreateLoader().LoadCardsFromStreamAsync(Json("""[{"id": 7, "name": "Lion"}]"""));
        Assert.Equal("7", Assert.Single(cards).Id);
        Assert.Empty(await CreateLoader().LoadCardsFromStreamAsync(Json("null")));
    }

    [Fact]
    public async Task Loader_RejectsUnsupportedValues()
    {
        await Assert.ThrowsAsync<JsonException>(() =>
            CreateLoader().LoadCardsFromStreamAsync(Json("""[{"id": true}]""")));
    }

    [Fact]
    public void ApplyDeterministicBoard_FillsMissingCategoryAndPositions()
    {
        var room = new GameRoom { Code = "ABC123" };
        var cards = Enumerable.Range(0, 7).Select(i => new Card { Id = $"c{i}", Attributes = null! });

        var board = BoardLayoutHelper.ApplyDeterministicBoard(room, "animals", cards);

        Assert.Equal(7, board.Count);
        Assert.All(board, card => Assert.Equal("animals", card.Category));
        Assert.All(board, card => Assert.Empty(card.Attributes));
        Assert.Equal((1, 1), (board[6].Position.Row, board[6].Position.Column));
        Assert.NotNull(room.LayoutSeed);
    }

    [Fact]
    public void ReconstructPersistedBoard_KeepsTheSavedOrderAndSkipsRemovedCards()
    {
        var room = new GameRoom { BoardCardIds = ["c2", "gone", "c1"] };
        Card[] cards = [new() { Id = "c1", Attributes = null! }, new() { Id = "c2" }];

        var board = BoardLayoutHelper.ReconstructPersistedBoard(room, cards);

        Assert.Equal(["c2", "c1"], board.Select(c => c.Id));
        Assert.Equal(2, room.BoardSize);
    }

    [Fact]
    public void ReconstructPersistedBoard_FallsBackToTheCurrentBoard()
    {
        var room = new GameRoom
        {
            BoardCardIds = ["gone"],
            Board = Enumerable.Range(0, 6).Select(i => new Card { Id = $"b{i}" }).ToList()
        };

        BoardLayoutHelper.ReconstructPersistedBoard(room, [new Card { Id = "other" }]);

        Assert.Equal(6, room.BoardSize);
        Assert.Equal("b5", room.BoardCardIds[5]);
        Assert.Equal((1, 0), (room.Board[5].Position.Row, room.Board[5].Position.Column));
        Assert.Empty(BoardLayoutHelper.ReconstructPersistedBoard(new GameRoom(), null!));
    }
}
