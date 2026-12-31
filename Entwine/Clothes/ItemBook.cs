using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Entwine.Clothes;

/// <summary> One piece of the game's clothes: its number, its name, which piece it is, and whether a top goes over the legs too, as a robe does. </summary>
internal readonly record struct ClothItem(ulong Id, string Name, Piece Piece, bool CoversLegs);

/// <summary> The game's tops and bottoms by name, read once, beside the game's own thread. </summary>
internal sealed class ItemBook
{
    private readonly Func<IEnumerable<ClothItem>> source;
    private volatile Book? book;
    private int begun;

    private sealed record Book(List<ClothItem> Tops, List<ClothItem> Bottoms, HashSet<ulong> Long);

    public ItemBook(Func<IEnumerable<ClothItem>>? source = null) => this.source = source ?? Sheet;

    /// <summary> The names are there; asked for the first time they begin to be read. </summary>
    public bool Ready
    {
        get
        {
            if (book == null && Interlocked.Exchange(ref begun, 1) == 0)
                Task.Run(Read);
            return book != null;
        }
    }

    internal void Read()
    {
        try
        {
            var (tops, bottoms, over) = (new List<ClothItem>(), new List<ClothItem>(), new HashSet<ulong>());
            foreach (var item in source())
            {
                if (item.Name.Length == 0)
                    continue;

                (item.Piece == Piece.Top ? tops : bottoms).Add(item);
                if (item is { Piece: Piece.Top, CoversLegs: true })
                    over.Add(item.Id);
            }

            tops.Sort(static (a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            bottoms.Sort(static (a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            book = new Book(tops, bottoms, over);
            FileLog.Write($"clothes: {tops.Count} tops and {bottoms.Count} bottoms of the game by name");
        }
        catch (Exception e)
        {
            book = new Book([], [], []);
            FileLog.Write($"clothes: the game's items could not be read: {e.GetType().Name}: {e.Message}");
        }
    }

    private static IEnumerable<ClothItem> Sheet()
    {
        if (Plugin.Data is not { } data)
            yield break;

        foreach (var item in data.GetExcelSheet<Lumina.Excel.Sheets.Item>())
        {
            if (item.EquipSlotCategory.ValueNullable is not { } slots)
                continue;
            if (slots.Body == 1)
                yield return new ClothItem(item.RowId, item.Name.ExtractText(), Piece.Top, slots.Legs != 0);
            else if (slots.Legs == 1)
                yield return new ClothItem(item.RowId, item.Name.ExtractText(), Piece.Bottom, false);
        }
    }

    /// <summary> A robe or a dress: with it on there is no bottom to take hold of. </summary>
    public bool CoversLegs(ulong item) => Ready && book!.Long.Contains(item);

    public string NameOf(ulong item, Piece piece)
        => Ready && (piece == Piece.Top ? book!.Tops : book!.Bottoms).Find(one => one.Id == item) is { Name.Length: > 0 } found ? found.Name : string.Empty;

    /// <summary> The pieces with every word of a text in their name, as many as fit in "into"; how many there are in all. </summary>
    public int Find(string text, Piece piece, List<ClothItem> into, int most)
    {
        into.Clear();
        if (!Ready)
            return 0;

        var (words, all) = (text.Split(' ', StringSplitOptions.RemoveEmptyEntries), 0);
        foreach (var item in piece == Piece.Top ? book!.Tops : book!.Bottoms)
        {
            if (!Array.TrueForAll(words, word => item.Name.Contains(word, StringComparison.OrdinalIgnoreCase)))
                continue;

            all++;
            if (into.Count < most)
                into.Add(item);
        }

        return all;
    }
}
