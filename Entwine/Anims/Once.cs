using System;
using System.Collections.Generic;
using System.Linq;

namespace Entwine.Anims;

/// <summary>
/// Makes one tile of an animation that is there several times: in two mods, once for the bed and once for the floor, or under two names. Any make of one being the very same movement as any
/// make of the other is enough, whatever they are called; what only has the same name has to move about the same.
/// </summary>
internal static class Once
{
    private const int MostMakes = 256;

    /// <summary> One make of a tile, by its clips. </summary>
    private readonly record struct Kept(int Tile, ClipFacts[] Clips, float Seconds);

    /// <summary> <paramref name="clipOf"/> gives the clip a part is shown with. Of several the surest is shown, and one with a mod of its own before one out of a pack. </summary>
    public static List<AnimTile> Of(IEnumerable<AnimTile> all, Func<AnimPart, ClipFacts> clipOf)
    {
        var tiles = all.OrderByDescending(t => t.Sure).ThenBy(t => t.Anim.Pack).ThenBy(t => t.Id, StringComparer.Ordinal).ToArray();
        var first = Enumerable.Range(0, tiles.Length).ToArray();
        ByName(tiles, Join);
        ByMovement(tiles, clipOf, (a, b) => Root(a) == Root(b), Join);

        var made = new List<AnimTile>();
        foreach (var same in Enumerable.Range(0, tiles.Length).GroupBy(Root))
            made.Add(Merged([.. same.Select(i => tiles[i])], clipOf));
        return made;

        // The lowest number of a set stands for all of it: that is the surest.
        int Root(int tile)
        {
            while (first[tile] != tile)
                tile = first[tile] = first[first[tile]];
            return tile;
        }

        void Join(int a, int b)
        {
            (a, b) = (Root(a), Root(b));
            first[Math.Max(a, b)] = Math.Min(a, b);
        }
    }

    private static void ByName(AnimTile[] tiles, Action<int, int> join)
    {
        foreach (var named in Enumerable.Range(0, tiles.Length).SelectMany(i => tiles[i].Anim.Signs.Select(s => (Sign: s, Tile: i))).GroupBy(s => (s.Sign, tiles[s.Tile].People), s => s.Tile))
        {
            var known = new List<int>();
            foreach (var tile in named)
            {
                foreach (var other in known)
                {
                    Makes.Order(tiles[other].Clips, tiles[tile].Clips, out var off);
                    if (!Makes.Another(off))
                        join(other, tile);
                }

                known.Add(tile);
            }
        }
    }

    private static void ByMovement(AnimTile[] tiles, Func<AnimPart, ClipFacts> clipOf, Func<int, int, bool> joined, Action<int, int> join)
    {
        var makes = new List<Kept>();
        for (var i = 0; i < tiles.Length; i++)
            makes.AddRange(tiles[i].Anim.Variants.Select(v => v.Parts.Select(clipOf).ToArray()).DistinctBy(c => string.Join(' ', c.Select(k => k.Key))).Select(c => new Kept(i, c, c.Sum(k => k.Seconds))));

        // Only what is as long can be the same, which leaves a handful to hold it against.
        makes.Sort((a, b) => a.Seconds != b.Seconds ? a.Seconds.CompareTo(b.Seconds) : a.Tile.CompareTo(b.Tile));
        for (var i = 0; i < makes.Count; i++)
            for (var j = i + 1; j < makes.Count && makes[j].Seconds - makes[i].Seconds < Makes.Late * makes[i].Clips.Length; j++)
                if (!joined(makes[i].Tile, makes[j].Tile) && Makes.Same(makes[i].Clips, makes[j].Clips))
                    join(makes[i].Tile, makes[j].Tile);
    }

    /// <summary> The first is the one that is shown. </summary>
    private static AnimTile Merged(AnimTile[] same, Func<AnimPart, ClipFacts> clipOf)
    {
        var into = same[0];
        if (same.Length == 1)
            return into;

        var anim = into.Anim;
        var makes = anim.Variants.ToList();
        var seen = makes.Select(Finder.Print).ToHashSet();
        foreach (var other in same.Skip(1))
        {
            foreach (var make in other.Anim.Variants)
            {
                if (makes.Count >= MostMakes || !seen.Add(Finder.Print(make)))
                    continue;
                var turn = Makes.Order(into.Clips, [.. make.Parts.Select(clipOf)], out var off);
                makes.Add(Makes.Turned(make, turn, off));
            }
        }

        // Whose names say most plainly who gives, says it for all of them. They move alike, so their clips all say the same.
        var plainest = same.MaxBy(t => t.Anim.Told)!;
        if (anim.People == 2 && plainest.Anim.Told > anim.Told + 0.15f)
        {
            var turn = Makes.Order(into.Clips, plainest.Clips, out _);
            makes[0] = makes[0] with { Parts = [.. makes[0].Parts.Select((p, i) => p with { Side = plainest.Anim.Parts[turn[i]].Side, SideSure = plainest.Anim.Parts[turn[i]].SideSure })] };
        }

        // The best name of them all: one that says what happens, then one of a mod that is about nothing else, then the shortest.
        var name = same.MinBy(t => ((Finder.Tells(t.Anim.Title) ? 0 : 2) + (t.Anim.Pack ? 1 : 0), t.Anim.Title.Length))!.Anim;
        anim = Settle.GiverFirst(Settle.AsShown(anim with
        {
            // For adults when any of what is under it is.
            Adult = same.Any(t => t.Adult),
            AdultWhy = same.FirstOrDefault(t => t.Adult)?.Anim.AdultWhy ?? anim.AdultWhy,
            Variants = makes, Title = name.Title, Maker = name.Maker,
            SameIds = [.. same.SelectMany(t => t.Anim.SameIds.Append(t.Id)).Where(i => i != anim.Id).Distinct()],
            AlsoIn = [.. same.SelectMany(t => t.Anim.AlsoIn.Append(t.Anim.Mod)).Where(m => m != anim.Mod).Distinct()],
        }));
        return into with { Anim = anim, Clips = [.. anim.Parts.Select(clipOf)] };
    }
}
