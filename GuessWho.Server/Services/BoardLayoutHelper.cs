using System.Reflection;
using GuessWho.Server.Models;

namespace GuessWho.Server.Services;

public static class BoardLayoutHelper
{
    public static List<Card> ApplyDeterministicBoard(
        GameRoom room,
        string category,
        IEnumerable<Card> categoryCards,
        int? requestedBoardSize = null,
        int? existingSeed = null)
    {
        ArgumentNullException.ThrowIfNull(room);

        int seed = existingSeed ?? DeckLayoutService.CreateRoundSeed(room.Code, room.RoundNumber);

        var sampledCards = DeckLayoutService.BuildDeterministicBoard(
            categoryCards,
            card => card.Id,
            seed,
            requestedBoardSize);

        var roomBoard = sampledCards
            .Select((card, index) => new Card
            {
                Id = card.Id,
                Name = card.Name,
                Category = string.IsNullOrWhiteSpace(card.Category) ? category : card.Category,
                ImageUrl = card.ImageUrl,
                Attributes = card.Attributes?.ToList() ?? new List<string>(),
                IsFlipped = false,
                Position = CreateBoardPosition(index, card.Position)
            })
            .ToList();

        room.Category = category;
        room.LayoutSeed = seed;
        room.BoardSize = roomBoard.Count;
        room.BoardCardIds = roomBoard.Select(c => c.Id).ToList();
        room.Board = roomBoard;

        return room.Board;
    }

    public static List<Card> ReconstructPersistedBoard(
        GameRoom room,
        IEnumerable<Card> categoryCards)
    {
        ArgumentNullException.ThrowIfNull(room);

        var cardsById = (categoryCards ?? Enumerable.Empty<Card>())
            .ToDictionary(c => c.Id, StringComparer.Ordinal);

        if (room.BoardCardIds.Count > 0 && cardsById.Count > 0)
        {
            var ordered = room.BoardCardIds
                .Where(id => cardsById.ContainsKey(id))
                .Select((id, index) =>
                {
                    var source = cardsById[id];
                    return new Card
                    {
                        Id = source.Id,
                        Name = source.Name,
                        Category = source.Category,
                        ImageUrl = source.ImageUrl,
                        Attributes = source.Attributes?.ToList() ?? new List<string>(),
                        IsFlipped = false,
                        Position = CreateBoardPosition(index, source.Position)
                    };
                })
                .ToList();

            if (ordered.Count > 0)
            {
                room.BoardSize = ordered.Count;
                room.Board = ordered;
                return room.Board;
            }
        }

        if (room.Board.Count > 0)
        {
            for (int i = 0; i < room.Board.Count; i++)
            {
                room.Board[i].Position = CreateBoardPosition(i, room.Board[i].Position);
            }
            room.BoardSize = room.Board.Count;
            room.BoardCardIds = room.Board.Select(c => c.Id).ToList();
        }

        return room.Board;
    }

    private static BoardPosition CreateBoardPosition(int index, BoardPosition? fallback)
    {
        var type = typeof(BoardPosition);

        var singleIntCtor = type.GetConstructor(new[] { typeof(int) });
        if (singleIntCtor is not null)
        {
            return (BoardPosition)singleIntCtor.Invoke(new object[] { index });
        }

        var twoIntCtor = type.GetConstructor(new[] { typeof(int), typeof(int) });
        if (twoIntCtor is not null)
        {
            int cols = 5;
            return (BoardPosition)twoIntCtor.Invoke(new object[] { index / cols, index % cols });
        }

        var parameterlessCtor = type.GetConstructor(Type.EmptyTypes);
        if (parameterlessCtor is not null)
        {
            var instance = (BoardPosition)parameterlessCtor.Invoke(null);
            var intProp = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .FirstOrDefault(p => p.CanWrite && (p.PropertyType == typeof(int) || p.PropertyType == typeof(int?)));
            intProp?.SetValue(instance, index);
            return instance;
        }

        return fallback ?? default;
    }
}
