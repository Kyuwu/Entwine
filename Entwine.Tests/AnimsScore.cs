using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Entwine.Anims;

namespace Entwine.Tests;

/// <summary>
/// "anims-score [name]": holds the list of animations for two against mods sorted by hand (label-*.json next to the notes), prints what was found, missed and wrong, and writes the
/// lines behind the counts to score-[name].txt. Reads only. A label's file counts as found when the find has that file, or another body's file of the same option and emote.
/// </summary>
internal static class AnimsScore
{
    internal static readonly string Notes = Environment.GetEnvironmentVariable("ENTWINE_NOTES") ?? "animations-notes";

    private sealed record Role(string File, string Option, string Emote);

    private sealed record Sorted(string Name, List<Role> Roles);

    private sealed record Mod(string Folder, bool Partner, string Adult, bool More, float Sure, List<Sorted> Animations);

    private sealed class Count
    {
        public int Labels, Main, OtherMake, TooUnsure, Missed;
        public int Tiles, Right, RightOther, Wrong, Extra;
        public int SoloMods, SoloShown, SoloTiles;
        public int AdultAsEveryday, EverydayAsAdult, AdultRight, EverydayRight, UnclearAsEveryday;
        public int Makes, MakesRight;
        public int Modes, ModsWhole, ModsSome;
    }

    public static int Run(string name)
    {
        var labels = Directory.Exists(Notes) ? Directory.GetFiles(Notes, "label-?.json") : [];
        if (labels.Length == 0 || !Directory.Exists(AnimsFind.Mods))
        {
            Console.WriteLine("no labels or no mods here");
            return 1;
        }

        Array.Sort(labels, StringComparer.Ordinal);
        Score(Finder.Find(ModFiles.ReadAll(AnimsFind.Mods)), labels, name);
        return 0;
    }

    public static void Score(IReadOnlyList<FoundAnim> found, string[] labels, string name)
    {
        var lines = new StringBuilder();
        var all = new List<Mod>();
        foreach (var file in labels)
        {
            var mods = Read(file);
            all.AddRange(mods);
            Print(Path.GetFileNameWithoutExtension(file), Compare(found, mods, lines, Path.GetFileNameWithoutExtension(file)));
        }

        // Mods that are in both samples count once, with every animation either of the two wrote down.
        var once = all.GroupBy(m => m.Folder.ToLowerInvariant()).Select(g => g.First() with
        {
            Partner = g.Any(m => m.Partner), More = g.Any(m => m.More),
            Animations = g.SelectMany(m => m.Animations).DistinctBy(a => string.Join('|', a.Roles.Select(r => $"{r.File}#{r.Emote}#{r.Option}").Order(StringComparer.OrdinalIgnoreCase)), StringComparer.OrdinalIgnoreCase).ToList(),
        }).ToList();
        Print("both, each mod and animation once", Compare(found, once, new StringBuilder(), "both"));
        File.WriteAllText(Path.Combine(Notes, $"score-{name}.txt"), lines.ToString());
        Console.WriteLine($"lines in {Notes}/score-{name}.txt");
    }

    private static void Print(string title, Count c)
    {
        Console.WriteLine($"{title}");
        Console.WriteLine($"  labelled animations {c.Labels}: found {c.Main + c.OtherMake} ({c.Main} as the make shown, {c.OtherMake} as another make of the tile), found but under {FoundAnim.SureEnough} {c.TooUnsure}, missed {c.Missed}");
        Console.WriteLine($"  tiles out of the partner mods {c.Tiles}: right {c.Right}, right in another make {c.RightOther}, wrong {c.Wrong}, not in a list that is not whole {c.Extra}");
        Console.WriteLine($"  makes of the mods whose list is whole: {c.Makes}, right {c.MakesRight}");
        Console.WriteLine($"  partner mods with animations written down {c.Modes}: every labelled one found {c.ModsWhole}, some {c.ModsSome}");
        Console.WriteLine($"  solo mods {c.SoloMods}: shown as partner {c.SoloShown} ({c.SoloTiles} tiles)");
        Console.WriteLine($"  adult called adult {c.AdultRight}, ADULT CALLED EVERYDAY {c.AdultAsEveryday}, everyday called everyday {c.EverydayRight}, everyday called adult {c.EverydayAsAdult}, unclear called everyday {c.UnclearAsEveryday}");
    }

    private static Count Compare(IReadOnlyList<FoundAnim> found, List<Mod> mods, StringBuilder lines, string title)
    {
        var c = new Count();
        lines.AppendLine($"==== {title}");
        foreach (var mod in mods)
        {
            bool Has(FoundAnim f) => f.Variants.Any(v => v.Parts.Any(p => Same(p.Mod, mod.Folder))) || Same(f.Mod, mod.Folder) || f.AlsoIn.Any(m => Same(m, mod.Folder));
            var here = found.Where(Has).ToList();
            var shown = here.Where(f => f.Sure >= FoundAnim.SureEnough).ToList();
            foreach (var tile in shown)
                switch (mod.Adult, tile.Adult)
                {
                    case ("adult", true): c.AdultRight++; break;
                    case ("adult", false): c.AdultAsEveryday++; lines.AppendLine($"!! ADULT AS EVERYDAY {mod.Folder}: {tile.Name}"); break;
                    case ("everyday", false): c.EverydayRight++; break;
                    case ("everyday", true): c.EverydayAsAdult++; lines.AppendLine($"everyday as adult {mod.Folder}: {tile.Name} ({tile.AdultWhy})"); break;
                    case (_, false): c.UnclearAsEveryday++; lines.AppendLine($"unclear as everyday {mod.Folder}: {tile.Name} ({tile.AdultWhy})"); break;
                }

            if (!mod.Partner)
            {
                c.SoloMods++;
                c.SoloShown += shown.Count > 0 ? 1 : 0;
                c.SoloTiles += shown.Count;
                foreach (var tile in shown)
                    lines.AppendLine($"solo shown {mod.Folder}: {tile.Name} {tile.Sure} {tile.Why} :: {Of(tile.Variants[0])}");
                continue;
            }

            var hit = 0;
            foreach (var label in mod.Animations)
            {
                c.Labels++;
                if (shown.Any(f => Is(f.Variants[0], label, mod.Folder)))
                    (c.Main, hit) = (c.Main + 1, hit + 1);
                else if (shown.FirstOrDefault(f => f.Variants.Any(v => Is(v, label, mod.Folder))) is not null)
                    (c.OtherMake, hit) = (c.OtherMake + 1, hit + 1);
                else if (here.FirstOrDefault(f => f.Variants.Any(v => Is(v, label, mod.Folder))) is { } low)
                {
                    c.TooUnsure++;
                    lines.AppendLine($"too unsure {mod.Folder}: {label.Name} = {low.Name} {low.Sure} {low.Why}");
                }
                else
                {
                    c.Missed++;
                    lines.AppendLine($"missed {mod.Folder}: {label.Name} :: {string.Join(" + ", label.Roles.Select(r => Short(r.Emote, r.File, r.Option)))}");
                }
            }

            // Two of them are for two people and have only one of these in their files: nothing there to find.
            if (mod.Animations.Count > 0)
                c.Modes++;
            c.ModsWhole += hit > 0 && hit == mod.Animations.Count ? 1 : 0;
            c.ModsSome += hit > 0 && hit < mod.Animations.Count ? 1 : 0;
            foreach (var tile in shown)
            {
                c.Tiles++;
                if (mod.Animations.Any(l => Is(tile.Variants[0], l, mod.Folder)))
                    c.Right++;
                else if (tile.Variants.Any(v => mod.Animations.Any(l => Is(v, l, mod.Folder))))
                {
                    c.RightOther++;
                    lines.AppendLine($"right in another make {mod.Folder}: {tile.Name} shows {Of(tile.Variants[0])}");
                }
                else if (mod.More)
                    c.Extra++;
                else
                {
                    c.Wrong++;
                    lines.AppendLine($"wrong {mod.Folder}: {tile.Name} {tile.Sure} {tile.Why} :: {Of(tile.Variants[0])}");
                }

                if (mod.More)
                    continue;
                foreach (var make in tile.Variants.Where(v => v.Parts.All(p => Same(p.Mod, mod.Folder))))
                {
                    c.Makes++;
                    if (mod.Animations.Any(l => Is(make, l, mod.Folder)))
                        c.MakesRight++;
                    else
                        lines.AppendLine($"make not in the labels {mod.Folder}: {tile.Name} :: {Of(make)}");
                }
            }
        }

        return c;
    }

    private static string Of(AnimVariant make) => string.Join(" + ", make.Parts.Select(p => Short(p.Emote.Key, p.Files.Values.First(), p.Option)));

    private static string Short(string emote, string file, string option) => $"{emote[(emote.IndexOf('/') + 1)..].Replace("_loop", "")} <{option.Replace(" > ", "/")}> {string.Join('/', file.Split('\\').TakeLast(2))}";

    /// <summary> True when a make has as many people as the label, and one part for each of its roles. </summary>
    private static bool Is(AnimVariant make, Sorted label, string folder)
    {
        if (make.Parts.Count != label.Roles.Count)
            return false;

        return Fits(0, 0);

        bool Fits(int role, int used)
        {
            if (role == label.Roles.Count)
                return true;
            for (var i = 0; i < make.Parts.Count; i++)
                if ((used >> i & 1) == 0 && Plays(make.Parts[i], label.Roles[role], folder) && Fits(role + 1, used | 1 << i))
                    return true;
            return false;
        }
    }

    private static bool Plays(AnimPart part, Role role, string folder)
    {
        if (!Same(part.Mod, folder) || !Same(part.Emote.Key, role.Emote))
            return false;
        return part.Files.Values.Any(f => Same(f, role.File)) || Words.Squeeze(part.Option) == Words.Squeeze(role.Option) && role.Option.Length > 0;
    }

    private static bool Same(string a, string b) => string.Equals(a.Replace('/', '\\'), b.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase);

    private static List<Mod> Read(string file)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(file));
        return json.RootElement.EnumerateArray().Select(m => new Mod(m.GetProperty("mod").GetString()!, m.GetProperty("kind").GetString() == "partner", m.GetProperty("adult").GetString()!, m.GetProperty("more").GetBoolean(),
            m.GetProperty("sure").GetSingle(), m.GetProperty("animations").EnumerateArray().Select(a => new Sorted(a.GetProperty("name").GetString()!,
                a.GetProperty("roles").EnumerateArray().Select(r => new Role(r.GetProperty("file").GetString()!, r.GetProperty("option").GetString() ?? "", r.GetProperty("emote").GetString()!)).ToList())).ToList())).ToList();
    }
}
