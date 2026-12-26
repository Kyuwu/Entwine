using System;
using System.Collections.Generic;
using System.Linq;

namespace Entwine.Anims;

/// <summary>
/// Makes one tile of what one person plays in many files: for each body one, with every face and tail, in the mod itself and in a pack. The very same movement is one whatever it is called; within a
/// mod also what hardly differs, and what has the same name.
/// </summary>
internal static class Solos
{
    /// <summary> One find with the clip it is shown with. </summary>
    public sealed record Seen(Finder.Lone Lone, ClipFacts Clip, LoneSigns Signs);

    /// <summary> Metres a joint: nearer than this two clips of one mod are one with other hands, and nearer than the second when they are makes of one thing, or have one name. Two ways of sitting or
    /// standing out of one mod that somebody would tell apart are 0.1 and more. </summary>
    private const float Near = 0.05f, Nearly = 0.09f;

    private const int MostMakes = 128;

    /// <summary> A tile that is being put together: the first is the one that is shown. </summary>
    private sealed class Tile
    {
        public readonly List<Seen> All = [];

        /// <summary> Its clips, each once. </summary>
        public readonly List<ClipFacts> Clips = [];
        public Seen First => All[0];
    }

    /// <summary> The surest first, then a mod of its own, then what is the plainest make, then as the mods have them. <paramref name="stop"/> is asked now and then. </summary>
    public static List<AnimTile> Of(IReadOnlyList<Seen> all, HashSet<string> names, Action stop)
    {
        var tiles = new List<Tile>();
        var byClip = new Dictionary<string, Tile>(StringComparer.Ordinal);
        foreach (var one in all.Select((s, i) => (Seen: s, At: i)).OrderByDescending(s => s.Seen.Lone.Anim.Sure).ThenBy(s => s.Seen.Lone.Anim.Pack).ThenByDescending(s => s.Seen.Lone.Good).ThenBy(s => s.At).Select(s => s.Seen))
        {
            stop();
            if (!byClip.TryGetValue(one.Clip.Key, out var home))
            {
                if ((home = tiles.Find(t => IsOne(t, one))) == null)
                    tiles.Add(home = new Tile());
                home.Clips.Add(one.Clip);
                byClip[one.Clip.Key] = home;
            }

            home.All.Add(one);
        }

        return Named(tiles, names);
    }

    private static bool IsOne(Tile tile, Seen one)
    {
        foreach (var clip in tile.Clips)
            if (Makes.Same(clip, one.Clip))
                return true;

        var (first, second) = (tile.First.Lone, one.Lone);
        var alike = first.Set == second.Set || first.OfOption == second.OfOption && Finder.IsName(first.OfOption);
        return (alike || first.Anim.Mod == second.Anim.Mod) && tile.First.Clip.Shape is { } shown && one.Clip.Shape is { } shape && shown.Near(shape, alike ? Nearly : Near);
    }

    private static List<AnimTile> Named(List<Tile> tiles, HashSet<string> names)
    {
        // What tells the tiles of one mod apart: words that only one of them has.
        ILookup<(string, string), int> TilesWith(Func<Finder.Lone, string> words) => tiles.SelectMany((t, i) => t.All.Select(s => (s.Lone.Family, Words: words(s.Lone), Tile: i))).Distinct().ToLookup(w => (w.Family, w.Words), w => w.Tile);
        var (all, options, groups) = (TilesWith(_ => ""), TilesWith(l => l.OfOption), TilesWith(l => l.OfGroup));
        bool One(IEnumerable<int> of) => !of.Skip(1).Any();
        string Title(Finder.Lone l) => Finder.TitleOf(l, !One(all[(l.Family, "")]), One(options[(l.Family, l.OfOption)]), One(groups[(l.Family, l.OfGroup)]));

        var made = new List<AnimTile>();
        foreach (var tile in tiles)
        {
            // The best name of them all: one that says what happens, then one of a mod that is about nothing else, then the shortest.
            var (title, maker, _) = tile.All.Select(s => s.Lone).DistinctBy(l => (l.Family, l.OfOption, l.OfGroup)).Select(l => (Name: Title(l), l.Anim.Maker, l.Anim.Pack)).MinBy(n => ((Finder.Tells(n.Name) ? 0 : 2) + (n.Pack ? 1 : 0), n.Name.Length));
            var (first, prints, makes) = (tile.First, new HashSet<ulong>(), new List<AnimVariant>());
            foreach (var one in tile.All)
                if (makes.Count < MostMakes && one.Lone.Anim.Variants[0] is var make && prints.Add(Finder.Print(make)))
                    makes.Add(make with { Off = first.Clip.Shape is { } a && one.Clip.Shape is { } b ? a.Off(b) : 0f });

            var grown = tile.All.Find(s => s.Lone.Anim.Adult)?.Lone.Anim;
            var anim = first.Lone.Anim with
            {
                // For adults when any of what is under it is.
                Adult = grown != null, AdultWhy = grown?.AdultWhy ?? first.Lone.Anim.AdultWhy, Title = title, Maker = maker, Variants = makes,
                SameIds = [.. tile.All.Skip(1).Select(s => s.Lone.Anim.Id)], AlsoIn = [.. tile.All.Select(s => s.Lone.Anim.Mod).Where(m => m != first.Lone.Anim.Mod).Distinct()],
            };
            made.Add(new AnimTile(anim, [first.Clip], false) { Kind = KindOf(tile) });
        }

        var tileOf = made.ToDictionary(t => t.Id);
        return [.. Finder.NamedAlone(made.Select(t => (t.Anim, t.Kind.Folder == AnimFolder.Dances)), names).Select(a => tileOf[a.Id] with { Anim = a })];
    }

    /// <summary> Seconds: nobody stands there and moves as in a dance for so long, but in a dance. </summary>
    private const float Song = 40f;

    /// <summary> A dance is what somebody calls one, or what stands in for one of the game's or goes on for half a song, and also moves like one. </summary>
    private static AnimKind KindOf(Tile tile)
    {
        var signs = tile.First.Signs;
        var dances = tile.All.Exists(s => s.Lone.Dance == DanceBy.Name) && (signs & LoneSigns.Moves) != 0 || (tile.All.Exists(s => s.Lone.Dance == DanceBy.Emote) || tile.First.Clip.Seconds >= Song && (signs & LoneSigns.Grown) == 0) && (signs & LoneSigns.Dances) != 0;
        var (calm, lively) = dances ? (LoneSigns.Gentle, LoneSigns.Swift) : (LoneSigns.Calm, LoneSigns.Lively);
        return new AnimKind(dances ? AnimFolder.Dances : AnimFolder.Solo, ((signs & calm) != 0 ? AnimWays.Calm : AnimWays.None) | ((signs & lively) != 0 ? AnimWays.Lively : AnimWays.None), true);
    }
}
