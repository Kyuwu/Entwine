using System;
using System.Collections.Generic;
using System.Linq;

namespace Entwine.Anims;

/// <summary> Which part somebody plays, as far as names tell. </summary>
internal enum PartSide
{
    Unknown,

    /// <summary> Goes in, holds, carries, or is on top. </summary>
    Gives,

    /// <summary> Is gone into, held or carried, or is below. </summary>
    Takes,
}

/// <summary>
/// What one person plays in one make of an animation: the emote it stands in for, and the file for each body, as a path in the folder of <paramref name="Mod"/>.
/// <paramref name="Side"/> is a hint from names alone, <paramref name="SideSure"/> how much it is worth (0 to 1), and <paramref name="Label"/> the word it comes from.
/// </summary>
internal sealed record AnimPart(string Mod, string Option, EmoteId Emote, IReadOnlyDictionary<int, string> Files, PartSide Side, float SideSure, string Label)
{
    /// <summary> The bodies its option says it is made for, a bit each (<see cref="Bodies.Bit"/>); 0 when it does not say. Many emotes have one file for everybody, and then only this tells them apart. </summary>
    public int MadeFor { get; init; }

    /// <summary> The way into it that the same option has, by body as <see cref="Files"/>; empty for one that has none. </summary>
    public IReadOnlyDictionary<int, string> Starts { get; init; } = NoStarts;
    private static readonly Dictionary<int, string> NoStarts = [];

    /// <summary> The way in for a body that plays the file for this body, or that of the nearest one that has one; null for none. </summary>
    public string? StartFor(int race)
    {
        if (Starts.Count == 0 || Bodies.TakesNoPart(race))
            return null;
        if (Starts.TryGetValue(race, out var own))
            return own;
        foreach (var near in Bodies.Nearest(race))
            if (Starts.TryGetValue(near, out var file))
                return file;
        return null;
    }

    /// <summary> The file its picture is drawn from, once somebody looked which are there. </summary>
    public string? Shown { get; init; }

    /// <summary>
    /// The file a body plays, or null when there is none for it, and for a body that has no part in this (<see cref="Bodies.TakesNoPart"/>).
    /// Without one of its own it plays that of the nearest body that has one.
    /// </summary>
    public string? FileFor(int race)
    {
        if (Bodies.TakesNoPart(race))
            return null;
        if (Files.TryGetValue(race, out var own))
            return own;

        foreach (var near in Bodies.Nearest(race))
            if (Files.TryGetValue(near, out var file))
                return file;
        return null;
    }
}

/// <summary> One make of an animation: for bodies of a size, slower, without sound. <paramref name="Note"/> is what the mod's author calls it. </summary>
internal sealed record AnimVariant(string Note, IReadOnlyList<AnimPart> Parts)
{
    /// <summary> How far its movement is from the one that is shown, in metres a joint; 0 as long as nobody looked. </summary>
    public float Off { get; init; }
}

/// <summary> An animation for two or more that a mod has, as the list shows it: one tile, however many makes there are of it. </summary>
internal sealed record FoundAnim
{
    /// <summary> Stays the same as long as the mod keeps its name: what a heart is remembered by. Made from words, never from places in a list. </summary>
    public required string Id { get; init; }

    /// <summary> The ids of the same animation in other mods: a heart on any of them counts. </summary>
    public IReadOnlyList<string> SameIds { get; init; } = [];

    /// <summary> The mod's folder, its own name, and who made it. </summary>
    public required string Mod { get; init; }
    public required string ModName { get; init; }
    public required string Author { get; init; }

    /// <summary> Who made the animation: in a pack of other people's work the mark in its name, otherwise the mod's author, in one word. </summary>
    public string Maker { get; init; } = "";

    /// <summary> A short name, and one that says nothing: for where the names of animations for adults are not to be seen. Both once in the list. </summary>
    public required string Name { get; init; }
    public string Cover { get; init; } = "";

    /// <summary> The name before others with the same one were in the list: what <see cref="Name"/> is made from. </summary>
    public string Title { get; init; } = "";

    /// <summary> One out of a pack; and one whose words say that the other is nobody: a pillow, a toy, a monster. </summary>
    public bool Pack { get; init; }
    public bool Alone { get; init; }

    /// <summary> Its option has more emotes that keep going than there are people in it: a party for seven, of which these are any two. </summary>
    public bool Crowd { get; init; }

    /// <summary> What it has in common with the same animation in other mods, by its words. </summary>
    public IReadOnlyList<string> Signs { get; init; } = [];

    /// <summary> How sure it is that these files belong together and are for this many (0 to 1), and why. </summary>
    public required float Sure { get; init; }
    public required string Why { get; init; }

    /// <summary> True unless it is plainly an everyday one. </summary>
    public required bool Adult { get; init; }
    public required string AdultWhy { get; init; }

    /// <summary> How plainly the names say who of two gives, 0 to 1; the sides of <see cref="Parts"/> can be the clips' word instead. </summary>
    public float Told { get; init; }

    /// <summary> For adults only because a word that is not known stands beside an everyday one: its clips can show that it is an everyday one (<see cref="Settle.Adults"/>). </summary>
    public bool Doubt { get; init; }

    /// <summary> Every make of it, the one to show first. </summary>
    public required IReadOnlyList<AnimVariant> Variants { get; init; }

    /// <summary> Other mods that have the same one, by folder. </summary>
    public IReadOnlyList<string> AlsoIn { get; init; } = [];

    /// <summary> What each person plays in the make that is shown. </summary>
    public IReadOnlyList<AnimPart> Parts => Variants[0].Parts;

    public int People => Parts.Count;

    public AnimPlace Place => Parts[0].Emote.Place;

    /// <summary> Sure enough to stand among the others; what is less sure goes last, or is left out. </summary>
    public const float SureEnough = 0.5f;

    /// <summary>
    /// The make that fits these bodies best, in the order of the parts: one made for them goes before one that does not say, and one with a file for each body itself
    /// before one with a file it would borrow. Of what fits as well, one that moves like the picture.
    /// </summary>
    public AnimVariant For(params ReadOnlySpan<int> races) => For(races, null);

    /// <summary> The same, and of makes that fit as well the one that is liked most. </summary>
    public AnimVariant For(ReadOnlySpan<int> races, Func<AnimVariant, int>? likes)
    {
        var (best, most, liked) = (Variants[0], int.MinValue, int.MinValue);
        foreach (var variant in Variants)
        {
            var points = Points(variant, races);
            if (points < most || points == most && likes == null)
                continue;
            var likes1 = likes?.Invoke(variant) ?? 0;
            if (points > most || likes1 > liked)
                (best, most, liked) = (variant, points, likes1);
        }

        return best;
    }

    /// <summary> How well the make that fits these bodies best does so, in points; only for holding one order of the same bodies against another. A race of 0 is a body that is not known yet. </summary>
    public int Fits(params ReadOnlySpan<int> races)
    {
        var most = int.MinValue;
        foreach (var variant in Variants)
            most = Math.Max(most, Points(variant, races));
        return most;
    }

    private static int Points(AnimVariant variant, ReadOnlySpan<int> races)
    {
        var points = 0;
        for (var i = 0; i < variant.Parts.Count && i < races.Length; i++)
        {
            if (races[i] == 0)
                continue;
            var part = variant.Parts[i];
            points += part.Files.ContainsKey(races[i]) ? 3 : part.Files.Keys.Any(new SameSex(races[i]).Is) ? 1 : 0;
            points += part.MadeFor == 0 ? 0 : (part.MadeFor & Bodies.Bit(races[i])) != 0 ? 4 : -4;
        }

        return points - (variant.Off > Makes.Unlike ? 3 : 0);
    }

    private readonly record struct SameSex(int Race)
    {
        public bool Is(int other) => Bodies.IsFemale(Race) == Bodies.IsFemale(other);
    }
}
