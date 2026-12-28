using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading.Tasks;
using Entwine.Anims;

namespace Entwine.Tests;

/// <summary>
/// "anims-makes FOLDER": for every tile for two and every two bodies, is what would be played the movement that is shown, and with the same person as who gives? Measured on the skeleton itself with sums of its
/// own, not with the ones the list is made by. Writes tiles.json and makes.json into the folder. Reads the mods only.
/// </summary>
internal static class AnimsMakes
{
    private static readonly string[] Bones = ["j_kosi", "j_sebo_b", "j_kubi", "j_kao", "j_ude_a_l", "j_ude_b_l", "j_te_l", "j_ude_a_r", "j_ude_b_r", "j_te_r", "j_asi_a_l", "j_asi_b_l", "j_asi_d_l", "j_asi_a_r", "j_asi_b_r", "j_asi_d_r"];
    private const int Moments = 12;

    private sealed record Pose(float Seconds, Vector3[] At);

    private static readonly ConcurrentDictionary<string, Pose?> Known = new();

    public static int Run(string folder)
    {
        if (!Directory.Exists(AnimsFind.Mods))
            return 1;

        AnimsClipWord.Dressed(101);
        using var library = new AnimLibrary(AnimsFind.Mods, folder, AnimsClipWord.Dressed);
        library.Refresh().Wait();
        Console.WriteLine($"{library.Tiles.Count} tiles, everyday {library.Tiles.Count(t => !t.Adult)}; {library.Failed}{string.Concat(library.Notes.Select(n => $"\n  {n}"))}");
        Dump(library, folder);

        var rows = new ConcurrentBag<object>();
        var (swapped, other, swappedTiles, otherTiles, pairs, none) = (0, 0, new ConcurrentBag<string>(), new ConcurrentBag<string>(), 0, 0);
        var races = Bodies.All.Where(r => !Bodies.TakesNoPart(r)).ToArray();
        Parallel.ForEach(library.Tiles.Where(t => t.People == 2), new ParallelOptions { MaxDegreeOfParallelism = 8 }, tile =>
        {
            var shown = tile.Anim.Parts.Select(p => Read(library.PathOf(p, p.Shown!))).ToArray();
            var made = new List<object>();
            foreach (var a in races)
                foreach (var b in races)
                {
                    var (make, files) = library.FilesFor(tile, [a, b]);
                    var plays = files.Select(f => f == null ? null : Read(f)).ToArray();
                    System.Threading.Interlocked.Increment(ref pairs);
                    if (files.Contains(null))
                        System.Threading.Interlocked.Increment(ref none);
                    float? F(int i, int j) => shown[i] is { } x && plays[j] is { } y ? Off(x, y) : null;
                    var (off0, off1, x0, x1) = (F(0, 0), F(1, 1), F(0, 1), F(1, 0));
                    made.Add(new { x0, x1, a, b, make = tile.Anim.Variants.ToList().IndexOf(make), note = make.Note, off0, off1, t0 = plays[0]?.Seconds, t1 = plays[1]?.Seconds, f0 = files[0], f1 = files[1] });
                    if (off0 is not { } o0 || off1 is not { } o1 || x0 is not { } c0 || x1 is not { } c1)
                        continue;
                    if (c0 + c1 < 0.6f * (o0 + o1) && o0 + o1 > 0.35f)
                    {
                        System.Threading.Interlocked.Increment(ref swapped);
                        swappedTiles.Add(tile.Name);
                    }
                    else if (MathF.Min(o0, o1) > 0.28f || MathF.Min(o0, o1) > 0.2f && MathF.Max(o0, o1) > 0.4f)
                    {
                        System.Threading.Interlocked.Increment(ref other);
                        otherTiles.Add(tile.Name);
                    }
                }

            rows.Add(new { name = tile.Name, id = tile.Id, adult = tile.Adult, s0 = shown[0]?.Seconds, s1 = shown[1]?.Seconds, pairs = made });
        });
        File.WriteAllText(Path.Combine(folder, "makes.json"), JsonSerializer.Serialize(rows));
        Console.WriteLine($"{rows.Count} tiles for two with {pairs} pairs of bodies: {none} without a file for somebody; the two the other way round {swapped} in {swappedTiles.Distinct().Count()} tiles, another movement {other} in {otherTiles.Distinct().Count()} tiles");
        Console.WriteLine($"  other way round: {string.Join(", ", swappedTiles.GroupBy(n => n).Select(g => $"{g.Key} {g.Count()}"))}");
        Console.WriteLine($"  another movement: {string.Join(", ", otherTiles.GroupBy(n => n).Select(g => $"{g.Key} {g.Count()}"))}");
        return 0;
    }

    /// <summary> "anims-makes facts TEXT": what every clip of the mods whose folder has this in its name shows. </summary>
    public static int Facts(string text)
    {
        var (reader, cache) = (new ClipReader(), new PreviewCache(Path.Combine(Path.GetTempPath(), $"entwine-facts-{Environment.ProcessId}")));
        foreach (var mod in Directory.GetDirectories(AnimsFind.Mods).Where(m => Path.GetFileName(m).Contains(text, StringComparison.OrdinalIgnoreCase)))
            foreach (var file in Directory.EnumerateFiles(mod, "*.pap", SearchOption.AllDirectories))
                if (ClipFacts.Read(reader, file, AnimsClipWord.Dressed, cache, out _) is var facts)
                    Console.WriteLine($"{Path.GetRelativePath(mod, file)} | {facts.Why ?? "fine"} | c{facts.Asked:D4} {facts.Seconds:F2} s shaft {facts.Shaft:F0} moves {facts.ShaftMoves:F0} open {facts.Open:F2} seen {facts.Seen}");
        return 0;
    }

    /// <summary> "anims-makes for TEXT": the makes the finder has of the mods whose folder has this in its name, and which of them plays for some bodies, who gives first. Reads only. </summary>
    public static int For(string text)
    {
        foreach (var folder in Directory.GetDirectories(AnimsFind.Mods).Where(m => Path.GetFileName(m).Contains(text, StringComparison.OrdinalIgnoreCase)))
        {
            if (ModFiles.Read(folder) is not { } mod)
                continue;
            foreach (var found in Finder.Find([mod]))
            {
                Console.WriteLine($"{found.Name} | {found.People} people | sure {found.Sure:F2} | {found.Variants.Count} makes");
                foreach (var make in found.Variants)
                    Console.WriteLine($"  {make.Note} || {string.Join(" || ", make.Parts.Select(p => $"{p.Side} \"{p.Option}\" for {Convert.ToString(p.MadeFor, 2)}: {string.Join(' ', p.Files.Select(f => $"c{f.Key:D4}={f.Value}"))}"))}");
                int[][] bodies = [[101, 801], [101, 201], [101, 1401], [801, 801], [201, 201], [1401, 1401], [801, 201], [101, 601], [501, 201], [101, 101]];
                foreach (var races in bodies.Where(b => found.People == 2))
                {
                    var make = found.For(races);
                    Console.WriteLine($"    c{races[0]:D4} with c{races[1]:D4}: {make.Note} -> {make.Parts[0].FileFor(races[0])} + {make.Parts[1].FileFor(races[1])}");
                }

                // Every two bodies there are: who gets a make that is not for them, or a file that is another body's.
                var (pairs, wrong) = (0, new List<string>());
                foreach (var first in Bodies.All.Where(b => !Bodies.TakesNoPart(b) && found.People == 2))
                    foreach (var second in Bodies.All.Where(b => !Bodies.TakesNoPart(b)))
                    {
                        pairs++;
                        var make = found.For(first, second);
                        int[] races = [first, second];
                        if (Enumerable.Range(0, 2).Any(i => make.Parts[i].MadeFor != 0 && (make.Parts[i].MadeFor & Bodies.Bit(races[i])) == 0 || !make.Parts[i].Files.ContainsKey(races[i])))
                            wrong.Add($"c{first:D4}+c{second:D4} {make.Note}");
                    }
                Console.WriteLine($"    all bodies: {pairs - wrong.Count} of {pairs} pairs get a make and files of their own{(wrong.Count > 0 ? ": not " + string.Join("; ", wrong.Take(12)) : "")}");
            }
        }

        return 0;
    }

    /// <summary> "anims-makes send FOLDER": how large the movements behind the tiles for two are when they are packed for a pair, as they come and made to fit in two and three boxes of the mailbox, and how far joints are off then. </summary>
    public static int Send(string folder)
    {
        AnimsClipWord.Dressed(101);
        using var library = new AnimLibrary(AnimsFind.Mods, folder, AnimsClipWord.Dressed);
        library.Refresh().Wait();
        const int box = 4000;
        var rows = new ConcurrentBag<(int Size, float Seconds, float Off, float?[] Within)>();
        var none = 0;
        Parallel.ForEach(library.Tiles.Where(t => t.People == 2).SelectMany(t => t.Anim.Parts).Select(p => library.PathOf(p, p.Shown!)).Distinct(), new ParallelOptions { MaxDegreeOfParallelism = 8 }, path =>
        {
            var file = ClipFile.Read(File.ReadAllBytes(path));
            var clip = file.Clips[0];
            if (AnimsClipWord.Dressed(file.Pap.ModelId) is not { } body || ClipTracks.Open(clip, body) is not { } tracks || BoneMotion.Make(clip, tracks, body) is not { } made)
            {
                System.Threading.Interlocked.Increment(ref none);
                return;
            }

            var size = made.Write().Length;
            float? Within(int boxes) => size <= boxes * box ? made.Off.Most99 : BoneMotion.MakeWithin(clip, tracks, body, boxes * box)?.Off.Most99;
            rows.Add((size, clip.Duration, made.Off.Most99, [Within(1), Within(2), Within(3), Within(6)]));
        });

        var sizes = rows.Select(r => (double)r.Size / 1000).Order().ToList();
        Console.WriteLine($"{rows.Count} movements ({none} cannot be packed): {AnimsClipWord.Mid(sizes):F1} kB in the middle, {AnimsClipWord.High(sizes):F1} at 95 in 100, {sizes[^1]:F1} most");
        foreach (var (at, boxes) in new[] { (0, 1), (1, 2), (2, 3), (3, 6) })
        {
            var tight = rows.Where(r => r.Size > boxes * box).ToList();
            var off = tight.Where(r => r.Within[at] != null).Select(r => (double)r.Within[at]!.Value).Order().ToList();
            Console.WriteLine($"  {boxes} of 4 kB: {rows.Count - tight.Count} fit as they are, {off.Count} are made to fit{(off.Count > 0 ? $" with 99 in 100 joints within {AnimsClipWord.Mid(off):F0} mm in the middle and {off[^1]:F0} at most" : "")}, {tight.Count - off.Count} cannot ({string.Join(", ", tight.Where(r => r.Within[at] == null).Select(r => $"{r.Seconds:F0} s").Order().Take(12))})");
        }

        return 0;
    }

    private static void Dump(AnimLibrary library, string folder)
    {
        object Part(AnimPart p) => new { mod = p.Mod, option = p.Option, emote = p.Emote.Key, side = p.Side.ToString(), sideSure = p.SideSure, label = p.Label, shown = p.Shown, files = p.Files.ToDictionary(f => $"{f.Key:D4}", f => f.Value) };
        object One(FoundAnim f, AnimTile? t) => new
        {
            id = f.Id, mod = f.Mod, name = f.Name, cover = f.Cover, sure = f.Sure, why = f.Why, adult = f.Adult, adultWhy = f.AdultWhy, people = f.People, alsoIn = f.AlsoIn, same = f.SameIds, own = t?.OwnSpots,
            clips = t?.Clips.Select(c => new { c.Key, c.Seconds, c.Model }), variants = f.Variants.Select(v => new { note = v.Note, off = v.Off, parts = v.Parts.Select(Part) }),
        };
        var how = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        File.WriteAllText(Path.Combine(folder, "tiles.json"), JsonSerializer.Serialize(library.Tiles.Select(t => One(t.Anim, t)), how));
        File.WriteAllText(Path.Combine(folder, "tiles.json.names.json"), JsonSerializer.Serialize(Finder.Find(ModFiles.ReadAll(AnimsFind.Mods)).Select(f => One(f, null)), how));
    }

    private static Pose? Read(string path) => Known.GetOrAdd(path, static p =>
    {
        try
        {
            var file = ClipFile.Read(File.ReadAllBytes(p));
            var clip = file.Of(file.Pap.Entries[0]);
            if (AnimsClipWord.Dressed(file.Pap.ModelId) is not { } body || clip.Additive || ClipTracks.Open(clip, body) is not { } tracks)
                return null;

            var pose = new ClipPose(clip, tracks, body, default);
            var at = new Vector3[Bones.Length * Moments];
            for (var k = 0; k < Moments; k++)
            {
                pose.Move(clip.Duration * k / Moments);
                for (var b = 0; b < Bones.Length; b++)
                    at[k * Bones.Length + b] = pose.Place(body.IndexOf(Bones[b]));
            }

            return new Pose(clip.Duration, at);
        }
        catch (Exception e) when (e is InvalidDataException or IOException)
        {
            return null;
        }
    });

    /// <summary> How far joints are apart on average when both hips are held on one spot: metres. </summary>
    private static float Off(Pose a, Pose b)
    {
        var sum = 0f;
        for (var k = 0; k < Moments; k++)
            for (var i = 0; i < Bones.Length; i++)
                sum += Vector3.Distance(a.At[k * Bones.Length + i] - a.At[k * Bones.Length], b.At[k * Bones.Length + i] - b.At[k * Bones.Length]);
        return sum / (Moments * Bones.Length);
    }
}
