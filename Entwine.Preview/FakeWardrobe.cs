using System.Collections.Generic;
using Entwine.Clothes;
using Entwine.Companions;

namespace Entwine.Preview;

/// <summary> Stands in for Glamourer: what each character of a made-up game wears, by its place in the game's memory. </summary>
internal sealed class FakeWardrobe : IWardrobe
{
    public const ulong Shirt = 5001, Trousers = 6001, Lace = 5002, LaceBottom = 6002, Robe = 5003;

    private readonly Dictionary<(int Index, Piece Piece), WornNow> worn = new();

    /// <summary> Everything that was put on, in order. </summary>
    public readonly List<(int Index, Piece Piece, ulong Item)> Log = new();

    /// <summary> How often dyes were put back. </summary>
    public int Dyed;

    public bool Present { get; set; } = true;

    /// <summary> What it answers in place of doing it. </summary>
    public LookResult? Refuses;

    public WornNow this[int index, Piece piece]
    {
        get => worn.TryGetValue((index, piece), out var now) ? now : new WornNow(piece == Piece.Top ? Shirt : Trousers, 7, 0, string.Empty);
        set => worn[(index, piece)] = value;
    }

    /// <summary> Whose look is one of a small body, by place in memory. </summary>
    public readonly HashSet<int> Small = new();

    public LookResult Read(int objectIndex, out WornNow top, out WornNow bottom, out bool small)
    {
        (top, bottom, small) = (this[objectIndex, Piece.Top], this[objectIndex, Piece.Bottom], Small.Contains(objectIndex));
        return Present ? LookResult.Fine : LookResult.NoPlugin;
    }

    public LookResult Put(int objectIndex, Piece piece, ulong item, byte stain, byte stain2)
    {
        if (Refuses is { } no)
            return no;

        Log.Add((objectIndex, piece, item));
        this[objectIndex, piece] = new WornNow(item, stain, stain2, string.Empty);
        return LookResult.Fine;
    }

    public LookResult Dye(int objectIndex, Piece piece, in WornNow now)
    {
        Dyed++;
        this[objectIndex, piece] = now;
        return LookResult.Fine;
    }

    /// <summary> A few made-up tops and bottoms, read at once. </summary>
    public static ItemBook Book()
    {
        var book = new ItemBook(static () =>
        [
            new ClothItem(Shirt, "Linen Shirt", Piece.Top, false), new ClothItem(Lace, "Lace Top", Piece.Top, false), new ClothItem(Robe, "Evening Robe", Piece.Top, true),
            new ClothItem(5004, "Silk Blouse", Piece.Top, false), new ClothItem(Trousers, "Linen Trousers", Piece.Bottom, false), new ClothItem(LaceBottom, "Lace Bottoms", Piece.Bottom, false), new ClothItem(6003, "Silk Skirt", Piece.Bottom, false),
        ]);
        book.Read();
        return book;
    }
}
