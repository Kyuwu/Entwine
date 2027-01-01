using System;
using System.Collections.Generic;
using System.Linq;

namespace Entwine.Anims;

/// <summary> Which file of a mod stands behind a game path for what is picked in it, by Penumbra's own rules: the higher priority first,
/// of two alike the later group, and files without an option last. Knows only animations, sounds, effects and their pictures. </summary>
internal sealed class ModOptions
{
    private static readonly string[] Counts = [".pap", ".scd", ".avfx", ".atex"];

    /// <summary> One option that has a file for a path. Without a group (-1) it is what the mod always has; <paramref name="Mix"/>: it is one mix of switches, not a switch. </summary>
    internal readonly record struct Has(int Group, int Option, bool Mix, string File);

    public IReadOnlyList<ModGroup> Groups { get; }

    /// <summary> By game path, in the order they are asked. </summary>
    private readonly Dictionary<string, List<Has>> has = new(StringComparer.Ordinal);

    /// <summary> And the file that stands first in the mod's lists: what somebody hears who is told only the path. </summary>
    private readonly Dictionary<string, string> first = new(StringComparer.Ordinal);

    private readonly Dictionary<string, HashSet<string>> clips = new(StringComparer.OrdinalIgnoreCase);

    public ModOptions(ModFiles mod)
    {
        Groups = mod.Groups;
        foreach (var option in mod.Groups.SelectMany(g => g.Options.Concat(g.Containers)).Prepend(mod.Default))
            foreach (var (path, file) in option.Files)
                if (Known(path))
                    first.TryAdd(path, file);

        foreach (var g in Enumerable.Range(0, Groups.Count).Reverse().OrderByDescending(g => Groups[g].Priority))
        {
            var group = Groups[g];
            if (group.Kind == ModGroupKind.Combining)
                for (var c = 0; c < group.Containers.Count; c++)
                    Add(g, c, true, group.Containers[c]);
            else
                foreach (var o in Enumerable.Range(0, group.Options.Count).OrderByDescending(o => group.Kind == ModGroupKind.Multi ? group.Options[o].Priority : 0))
                    Add(g, o, false, group.Options[o]);
        }

        Add(-1, 0, false, mod.Default);

        void Add(int g, int o, bool mix, ModOption option)
        {
            foreach (var (path, file) in option.Files)
            {
                if (!Known(path))
                    continue;
                if (!has.TryGetValue(path, out var all))
                    has[path] = all = [];
                all.Add(new Has(g, o, mix, file));
                if (!path.EndsWith(".pap", StringComparison.Ordinal))
                    continue;
                if (!clips.TryGetValue(file, out var paths))
                    clips[file] = paths = new HashSet<string>(StringComparer.Ordinal);
                paths.Add(path);
            }
        }
    }

    /// <summary> The game paths of the files of faces with this name that any option has for a body, whichever of its faces they are for. </summary>
    public IReadOnlyList<string> FacesOf(int race, string library)
    {
        var (begins, ends) = ($"chara/human/c{race:D4}/animation/f", AnimLibrary.PathOf(library, 0, 0)["chara/human/c0000/animation/f0000".Length..]);
        lock (faces)
        {
            if (!faces.TryGetValue((race, library), out var found))
                faces[(race, library)] = found = [.. has.Keys.Where(path => path.StartsWith(begins, StringComparison.Ordinal) && path.EndsWith(ends, StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
            return found;
        }
    }

    private readonly Dictionary<(int, string), string[]> faces = new();

    private static bool Known(string path) => Array.Exists(Counts, path.EndsWith);

    /// <summary> Whether any option of the mod has a file for this path; and every one that has. </summary>
    public bool Knows(string path) => has.ContainsKey(path);
    public IReadOnlyList<Has> Of(string path) => has.GetValueOrDefault(path) ?? (IReadOnlyList<Has>)[];

    /// <summary> The game paths of an animation file, whatever option it is in. </summary>
    public IReadOnlyCollection<string> PathsOf(string file) => clips.GetValueOrDefault(file) ?? (IReadOnlyCollection<string>)[];
    public string? FirstOf(string path) => first.GetValueOrDefault(path);

    // ---- what is picked ----

    /// <summary> What is picked in each group, as Penumbra keeps it: the number of the option, or a bit for each switch. Where nothing is said of a group, or something that it does not have, it is as
    /// the mod's author set it. </summary>
    public ulong[] Set(IReadOnlyDictionary<string, IReadOnlyList<string>>? picked)
    {
        var set = new ulong[Groups.Count];
        for (var g = 0; g < set.Length; g++)
        {
            var group = Groups[g];
            set[g] = Within(group, group.Default);
            if (picked == null || !picked.TryGetValue(group.Key, out var names))
                continue;

            if (group.Many)
            {
                set[g] = 0;
                foreach (var name in names)
                    if (At(group, name) is >= 0 and < 64 and var o)
                        set[g] |= 1ul << o;
            }
            else if (names.Count > 0 && At(group, names[^1]) is >= 0 and var o)
            {
                set[g] = (ulong)o;
            }
        }

        return set;

        static int At(ModGroup group, string name)
        {
            for (var o = 0; o < group.Options.Count; o++)
                if (group.Options[o].Key == name)
                    return o;
            return -1;
        }

        static ulong Within(ModGroup group, ulong set) => group.Many
            ? group.Options.Count >= 64 ? set : set & ((1ul << group.Options.Count) - 1)
            : Math.Min(set, (ulong)Math.Max(group.Options.Count - 1, 0));
    }

    /// <summary> An option, or a mix of switches, is what is picked. </summary>
    public bool On(in Has one, ulong[] set)
        => one.Group < 0 || (one.Mix || !Groups[one.Group].Many ? set[one.Group] == (ulong)one.Option : one.Option < 64 && (set[one.Group] >> one.Option & 1) != 0);

    /// <summary> The file behind a path, null where nothing that is picked has one. <paramref name="home"/>: the options the animation itself is out of; of several switches in one group that are on
    /// and have a file for the path, that one's counts, for the others belong to other animations. </summary>
    public string? FileOf(string path, ulong[] set, IReadOnlyCollection<(int Group, int Option)>? home = null)
    {
        if (!has.TryGetValue(path, out var all))
            return null;

        foreach (var one in all)
        {
            if (!On(one, set))
                continue;
            if (home is { Count: > 0 } && one.Group >= 0 && !home.Contains((one.Group, one.Option)))
                foreach (var other in all)
                    if (other.Group == one.Group && home.Contains((other.Group, other.Option)) && On(other, set))
                        return other.File;
            return one.File;
        }

        return null;
    }
}
