using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Entwine.Anims;

/// <summary> One option the user can pick for an animation; <paramref name="At"/> is its place in its group in the mod. </summary>
internal sealed record AnimOption(int At, string Name, string Description, bool On);

/// <summary> A setting of a mod that matters for an animation: one option of it at a time, or switches (<paramref name="Many"/>). <paramref name="At"/> is its place in the mod. </summary>
internal sealed record AnimSetting(int At, string Name, string Description, bool Many, IReadOnlyList<AnimOption> Options);

/// <summary> Where a sound or an effect that an animation asks for comes from. </summary>
internal enum CueFrom : byte
{
    /// <summary> The mod says nothing of it: out of any other mod, or the game. </summary>
    Any,

    /// <summary> This file of the mod. </summary>
    File,

    /// <summary> The mod has one, but not with what is picked. </summary>
    Off,
}

/// <summary> What an animation file asks for: its sounds and effects, by their paths. </summary>
internal sealed record ClipAsks(IReadOnlyList<string> Sounds, IReadOnlyList<string> Effects)
{
    public static readonly ClipAsks Nothing = new([], []);

    /// <summary> The file most of its faces are in, as its timeline names it; empty for none. </summary>
    public string Library { get; init; } = string.Empty;
}

/// <summary> What is picked in the mod of an animation, as far as it matters for that one: which make plays, and which files its sounds and effects are.
/// Every option is tried, and only what really changes something for these bodies counts as a setting. </summary>
internal sealed class TileChoice
{
    /// <summary> Reads what lies in the mod's folder, both by the place a file has in it. </summary>
    internal readonly record struct Reads(Func<string, ClipAsks> Clip, Func<string, IReadOnlyList<string>> Effect);

    private readonly ModOptions? options;
    private readonly Reads reads;
    private readonly FoundAnim anim;
    private readonly ulong[] set = [];
    private readonly HashSet<(int, int)> home = [];

    /// <summary> The files of this animation, each with the game paths it stands behind in any option. </summary>
    private readonly Dictionary<string, HashSet<string>> own = new(StringComparer.OrdinalIgnoreCase);

    public string Mod { get; }
    public (int First, int Second) Races { get; }

    /// <summary> What was picked when this was made. </summary>
    public object? Stamp { get; init; }

    /// <summary> The settings that matter; none for most animations. </summary>
    public IReadOnlyList<AnimSetting> Settings { get; private set; } = [];

    /// <summary> What comes of it all: another one as soon as this animation moves, sounds or looks another way. </summary>
    public string Print { get; } = string.Empty;

    /// <param name="options"> Null where the mod's lists cannot be read: then nothing is said of anything. </param>
    public TileChoice(FoundAnim anim, ModOptions? options, IReadOnlyDictionary<string, IReadOnlyList<string>>? picked, (int First, int Second) races, Reads reads)
    {
        (this.anim, this.options, this.reads, Mod, Races) = (anim, options, reads, anim.Mod, races);
        if (options == null)
            return;

        foreach (var make in anim.Variants.Where(OfMod))
            foreach (var part in make.Parts)
                foreach (var file in part.Files.Values)
                    own.TryAdd(file, new HashSet<string>(options.PathsOf(file), StringComparer.Ordinal));

        set = Reached(options.Set(picked), home);
        Print = Outcome(set);

        // With what is picked, and as the mod comes: a setting that another one covers up for now stays in its place.
        var start = Reached(options.Set(null), []);
        var found = new List<AnimSetting>();
        for (var g = 0; g < options.Groups.Count; g++)
            if (SettingOf(g, start) is { } setting)
                found.Add(setting);
        Settings = found;
    }

    private bool OfMod(AnimVariant make) => make.Parts.All(p => string.Equals(p.Mod, Mod, StringComparison.OrdinalIgnoreCase));

    // ---- which make plays ----

    /// <summary> The make that plays for these bodies: the one that fits them best, and of those that fit as well the one that is picked. </summary>
    public AnimVariant Make(ReadOnlySpan<int> races)
    {
        var now = set;
        return options == null ? anim.For(races) : anim.For(races, make => Likes(make, now));
    }

    private AnimVariant Make(ulong[] with)
    {
        ReadOnlySpan<int> races = anim.People == 1 ? [Races.First] : [Races.First, Races.Second];
        return anim.For(races, make => Likes(make, with));
    }

    /// <summary> How many of the people in a make play a file that is picked. </summary>
    private int Likes(AnimVariant make, ulong[] with) => !OfMod(make) ? 0 : make.Parts.Count(part => part.Files.Values.Any(file => Picked(file, with)));

    private bool Picked(string file, ulong[] with)
    {
        if (own.TryGetValue(file, out var paths))
            foreach (var path in paths)
                if (string.Equals(options!.FileOf(path, with), file, StringComparison.OrdinalIgnoreCase))
                    return true;
        return false;
    }

    private bool Whole(ulong[] with) => Make(with) is var make && (!OfMod(make) || Likes(make, with) == make.Parts.Count);

    /// <summary> What is picked, but with this animation in it: in a pack of many another one is picked mostly, and each has its own sounds beside it. <paramref name="from"/> takes the options it is out of. </summary>
    private ulong[] Reached(ulong[] picked, HashSet<(int, int)> from)
    {
        var with = (ulong[])picked.Clone();
        var make = Make(with);
        if (!OfMod(make))
            return with;

        for (var p = 0; p < make.Parts.Count; p++)
        {
            var (part, race) = (make.Parts[p], p == 0 ? Races.First : Races.Second);
            var stands = part.Files.Values.Distinct(StringComparer.OrdinalIgnoreCase).SelectMany(file => own[file].SelectMany(options!.Of).Where(o => o.Group >= 0 && string.Equals(o.File, file, StringComparison.OrdinalIgnoreCase))).ToList();
            if (!part.Files.Values.Any(file => Picked(file, with)))
            {
                // Out of the option that has the file for this body, and of those the one that has the most of this part; the first in the mod where it is all the same.
                var played = race != 0 ? part.FileFor(race) : null;
                var best = stands.GroupBy(o => (o.Group, o.Option, o.Mix)).OrderByDescending(g => g.Any(o => string.Equals(o.File, played, StringComparison.OrdinalIgnoreCase)))
                    .ThenByDescending(g => g.Count()).ThenBy(g => g.Key.Group).ThenBy(g => g.Key.Option).FirstOrDefault();
                if (best is { Key: var (g, o, mix) })
                    with[g] = mix || !options!.Groups[g].Many ? (ulong)o : o < 64 ? with[g] | 1ul << o : with[g];
            }

            foreach (var one in stands)
                if (options!.On(one, with))
                    from.Add((one.Group, one.Option));
        }

        return with;
    }

    // ---- what it asks for ----

    /// <summary> Where a sound or an effect of this animation comes from, and which file of the mod it is then. </summary>
    public (CueFrom From, string File) Of(string path) => Of(path, set);

    private (CueFrom From, string File) Of(string path, ulong[] with)
        => options == null || !options.Knows(path) ? (CueFrom.Any, string.Empty) : options.FileOf(path, with, home) is { } file ? (CueFrom.File, file) : (CueFrom.Off, string.Empty);

    /// <summary> How a pair is told which file is meant: null where the path alone says it, as for who has the same mod the first file with that path is it. </summary>
    public string? Exactly(string path) => Of(path) is (CueFrom.File, var file) && !string.Equals(file, options!.FirstOf(path), StringComparison.OrdinalIgnoreCase) ? Exactly(path, file) : null;

    public static string Exactly(string path, string file) => $"{path}|{file.Replace('/', '\\').ToLowerInvariant()}";

    /// <summary> Everything of this animation that is seen and heard, in words. </summary>
    private string Outcome(ulong[] with)
    {
        var (said, make) = (new StringBuilder(), Make(with));
        for (var p = 0; p < make.Parts.Count; p++)
        {
            var (part, race) = (make.Parts[p], p == 0 ? Races.First : Races.Second);
            var file = (race != 0 ? part.FileFor(race) : null) ?? part.Shown ?? part.Files.Values.First();
            said.Append(part.Mod).Append('/').Append(file).Append('\n');
            if (!string.Equals(part.Mod, Mod, StringComparison.OrdinalIgnoreCase))
                continue;

            var asks = reads.Clip(file);
            foreach (var sound in asks.Sounds)
                Say(sound);
            if (asks.Library.Length > 0 && race != 0)
                foreach (var face in options!.FacesOf(race, asks.Library))
                    Say(face);
            foreach (var effect in asks.Effects)
                if (Say(effect) is { } shows)
                    foreach (var name in reads.Effect(shows))
                        Say(name);
        }

        return said.ToString();

        string? Say(string path)
        {
            var (from, file) = Of(path, with);
            said.Append(path).Append(from switch { CueFrom.File => ">", CueFrom.Off => " off", _ => "" }).Append(file).Append('\n');
            return from == CueFrom.File ? file : null;
        }
    }

    // ---- which settings matter ----

    private const int MostOptions = 128;

    private AnimSetting? SettingOf(int g, ulong[] start)
    {
        var group = options!.Groups[g];
        if (group.Kind == ModGroupKind.Other || group.Options.Count == 0)
            return null;

        var shown = new List<AnimOption>();
        var count = Math.Min(group.Options.Count, group.Many ? 64 : MostOptions);
        if (group.Many)
        {
            for (var o = 0; o < count; o++)
                if (Switches(set, o) || Switches(start, o))
                    shown.Add(Shown(o, (set[g] >> o & 1) != 0));
            return shown.Count > 0 ? Made() : null;
        }

        // An option that leads away from this animation, to another one of a pack or to none, is none of its own.
        for (var o = 0; o < count; o++)
            if (Whole(With(set, (ulong)o)) || !Whole(set))
                shown.Add(Shown(o, set[g] == (ulong)o));
        return shown.Count > 1 && (Differ(set) || Differ(start)) ? Made() : null;

        AnimSetting Made() => new(g, group.Name, group.Description, group.Many, shown);
        AnimOption Shown(int o, bool on) => new(o, group.Options[o].Name, group.Options[o].Description, on);

        ulong[] With(ulong[] of, ulong value)
        {
            var with = (ulong[])of.Clone();
            with[g] = value;
            return with;
        }

        bool Differ(ulong[] of) => shown.Select(o => Outcome(With(of, (ulong)o.At))).Distinct(StringComparer.Ordinal).Skip(1).Any();

        // As the others are, and alone with those this animation is out of: two that have the same file cover each other up. Without the one that has the animation itself there would be nothing to play.
        bool Switches(ulong[] of, int o)
        {
            var bit = 1ul << o;
            var least = home.Where(h => h.Item1 == g && group.Kind == ModGroupKind.Multi).Aggregate(0ul, (bits, h) => bits | 1ul << h.Item2) & ~bit;
            return Apart(of[g] & ~bit) || Apart(least);

            bool Apart(ulong rest)
            {
                var (without, with) = (With(of, rest), With(of, rest | bit));
                return (Whole(without) || !Whole(with)) && Outcome(without) != Outcome(with);
            }
        }
    }

    /// <summary> What has to be picked in a group of the mod for an option to be on, or to be switched: by the names Penumbra knows. The other switches stay as they are in <paramref name="picked"/>. </summary>
    public (string Group, List<string> Options)? After(AnimSetting setting, AnimOption option, IReadOnlyDictionary<string, IReadOnlyList<string>>? picked)
    {
        if (options == null || setting.At >= options.Groups.Count || options.Groups[setting.At] is not { } group || option.At >= group.Options.Count)
            return null;
        if (!setting.Many)
            return (group.Key, [group.Options[option.At].Key]);

        var now = options.Set(picked)[setting.At];
        var bits = option.On ? now & ~(1ul << option.At) : now | 1ul << option.At;
        return (group.Key, [.. Enumerable.Range(0, Math.Min(group.Options.Count, 64)).Where(o => (bits >> o & 1) != 0).Select(o => group.Options[o].Key)]);
    }
}
