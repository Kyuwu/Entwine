using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace Entwine.Anims;

/// <summary>
/// Entwine's own animations among those of the mods: they are in no file, and are worked out for the bodies that play them (<see cref="OwnMotion"/>). Everything else goes the same way as with
/// one out of a mod: laid, sent to a pair, swapped, set apart. In a folder of their own, and only with Developer tools on, until they are good enough for everybody.
/// </summary>
internal static partial class OwnAnims
{
    /// <summary> What stands for the mod they come from, and what a file of theirs begins with. </summary>
    private const string Mod = "entwine", Files = "own:";

    private sealed record One(string Name, AnimPlace Place, AnimFolder Folder, float Seconds, int People, Func<float, (FigurePose, FigurePose?)> At, bool Adult = false)
    {
        public bool OnChair => Place == AnimPlace.Chair;
    }

    /// <summary> Who smiles in them: it suits those who hold each other. </summary>
    private static readonly HashSet<string> Smiles = new(StringComparer.Ordinal)
    {
        "Slow dance", "Long hug", "Piggyback", "Princess carry", "Hand in hand", "Head pats", "Waltz", "Back hug", "High five", "Shoulder ride", "Jump for joy", "Spin around", "Say cheese",
        "Hands in the air", "Clap along", "Conga line", "Learn to fly", "Snow angel", "Clapping game",
    };

    /// <summary> And who smirks, with the mouth shut. </summary>
    private static readonly HashSet<string> Smirks = new(StringComparer.Ordinal) { "Middle finger" };

    private static One Two(Made made, AnimPlace place) => new(made.Name, place, AnimFolder.Own, made.Seconds, 2, t =>
    {
        var (a, b) = made.At(t);
        return (a, b);
    });

    // Made the first time somebody asks: the lists they are made of are in other files, and which of those is there first is nobody's to say.
    private static readonly Lazy<One[]> Listed = new(() =>
    [
        .. All.Select(made => Two(made, made.Name == "Couch cuddle" ? AnimPlace.Chair : AnimPlace.Free)), .. More.Select(more => Two(more.Made, more.Place)),
        .. Singles.Select(one => new One(one.Name, one.Place, one.Folder, one.Seconds, 1, t => (one.At(t), null), one.Adult)),
    ]);

    private static readonly Lazy<AnimTile[]> Tiled = new(() => [.. Listed.Value.Select(TileOf)]);

    /// <summary> All of them, as the finder would make them. </summary>
    public static IReadOnlyList<AnimTile> Tiles => Tiled.Value;

    public static bool Is(AnimTile tile) => tile.Anim.Mod == Mod;

    /// <summary> One of these is called so. Nearly all are everyday ones; what the two do under such a name is looked at all the same. </summary>
    public static bool Named(string title) => Array.Exists(Listed.Value, one => one.Name == title);

    private static AnimTile TileOf(One one)
    {
        AnimPart Part(PartSide side) => new(Mod, "", new EmoteId { Place = one.Place }, new Dictionary<int, string>(), side, one.People == 2 ? 1f : 0f, "");
        var facts = new ClipFacts(null, Files + one.Name, one.Seconds, 101, 0f, 0f, 0f);
        var anim = new FoundAnim
        {
            Id = $"entwine/{one.Name}", Name = one.Name, Title = one.Name, Mod = Mod, ModName = "Entwine's own", Author = "Entwine", Maker = "Entwine", Sure = 1f, Why = "Entwine's own", Adult = one.Adult, AdultWhy = one.Adult ? "Entwine's own" : "",
            Variants = [new AnimVariant("", one.People == 2 ? [Part(PartSide.Gives), Part(PartSide.Takes)] : [Part(PartSide.Unknown)])],
        };
        return new AnimTile(anim, one.People == 2 ? [facts, facts with { }] : [facts], false) { Kind = new AnimKind(one.Folder, AnimWays.None, true) };
    }

    /// <summary> What stands for the file of a part, for these bodies in the order of the parts: which animation, which part, whose bones and whose the other one has. </summary>
    public static string PathFor(AnimTile tile, int part, ReadOnlySpan<int> races)
        => string.Create(CultureInfo.InvariantCulture, $"{Files}{tile.Name}/{part}/{races[part]}/{(races.Length == 2 ? races[1 - part] : 0)}");

    /// <summary> The movement behind one of those; null for a file of a mod, and where a body has no bones for it. For a worker. </summary>
    public static OwnMotion? Open(string path, Func<int, ClipBody?> bodyOf)
    {
        if (!path.StartsWith(Files, StringComparison.Ordinal) || path[Files.Length..].Split('/') is not [var name, var part, var race, var other])
            return null;

        int Number(string text) => int.Parse(text, CultureInfo.InvariantCulture);
        return bodyOf(Number(race)) is { } mine && (other == "0" || bodyOf(Number(other)) != null) ? Make(name, Number(part), mine, other == "0" ? null : bodyOf(Number(other))) : null;
    }

    public static OwnMotion? Make(string name, int part, ClipBody mine, ClipBody? theirs)
    {
        if (Array.Find(Listed.Value, one => one.Name == name) is not { } one || one.People == 2 != (theirs != null))
            return null;

        IReadOnlyList<FaceCue> faces = Smiles.Contains(name) ? [new FaceCue(0f, one.Seconds, "smile")] : Smirks.Contains(name) ? [new FaceCue(0f, one.Seconds, "bossy")] : [];
        return new OwnMotion(mine, theirs, one.Seconds, one.OnChair, faces, t =>
        {
            var (a, b) = one.At(t);
            return part == 0 || b is not { } second ? (a, b) : (second, a);
        });
    }

    // ---- previews ----

    private static readonly ConcurrentDictionary<string, Task<IReadOnlyList<PreviewClip>?>> Shown = new(StringComparer.Ordinal);

    /// <summary> What to draw for one; null for the moment it takes. Made of a man's bones for the first and a woman's for the second, as those of mods are. </summary>
    public static IReadOnlyList<PreviewClip>? Preview(AnimTile tile, Func<int, ClipBody?> bodyOf)
    {
        var made = Shown.GetOrAdd(tile.Name, name => Task.Run(() => Clips(name, tile.People, bodyOf)));
        if (!made.IsCompletedSuccessfully)
            return null;

        // The skeletons were not there yet: asked again.
        if (made.Result == null)
            Shown.TryRemove(tile.Name, out _);
        return made.Result;
    }

    public static IReadOnlyList<PreviewClip>? Clips(string name, int people, Func<int, ClipBody?> bodyOf)
    {
        if (bodyOf(101) is not { } man || bodyOf(801) is not { } woman)
            return null;

        var clips = new PreviewClip[people];
        for (var i = 0; i < people; i++)
        {
            if (Make(name, i, i == 0 ? man : woman, people == 1 ? null : i == 0 ? woman : man) is not { } motion || PreviewClip.Make(motion.Clip, motion, motion.Body) is not { } clip)
                return null;
            clips[i] = clip;
        }

        return clips;
    }
}
