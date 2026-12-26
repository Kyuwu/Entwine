using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using Entwine.Anims;

namespace Entwine.Tests;

/// <summary> "anims-solo FOLDER": makes the list out of the mods on this computer, keeps what it saw in the folder given, and writes down there what it has for two (pairs.txt) and for one (solo.json).
/// Says how long each half takes, how much memory and how large what is kept gets, and which cannot be played. Reads the mods, writes only into that folder. </summary>
internal static class AnimsSolo
{
    public static int Run(string folder, string[] args)
    {
        if (!Directory.Exists(AnimsFind.Mods))
            return 1;

        AnimsClipWord.Dressed(101);
        GameInstall.Read("chara/human/c0101/animation/a0001/bt_common/emote/sit.pap");
        var began = GC.GetTotalMemory(true);
        var clock = Stopwatch.StartNew();
        using var library = new AnimLibrary(AnimsFind.Mods, folder, AnimsClipWord.Dressed) { GameFile = GameInstall.Read };
        var work = library.Refresh();
        while (!library.Ready && !work.IsCompleted)
            System.Threading.Thread.Sleep(2);
        var (two, opened, most) = (clock.Elapsed.TotalSeconds, library.Opened, Process.GetCurrentProcess().PeakWorkingSet64 >> 20);
        work.Wait();
        Console.WriteLine($"for two after {two:F1} s, {opened} files opened; for one as well after {clock.Elapsed.TotalSeconds:F1} s, {library.Opened} opened{(library.Failed is { } bad ? $"; FAILED: {bad}" : "")}");
        Console.WriteLine($"memory {(GC.GetTotalMemory(true) - began) / 1048576f:F1} MB more; {most} MB at the most until those for two are there, {Process.GetCurrentProcess().PeakWorkingSet64 >> 20} MB until all are; index {new FileInfo(Path.Combine(folder, "animations.index")).Length / 1048576f:F1} MB");
        clock.Restart();
        library.Refresh().Wait();
        Console.WriteLine($"nothing changed: {clock.Elapsed.TotalMilliseconds:F0} ms");

        var solos = library.Tiles.Where(t => t.Solo).ToList();
        File.WriteAllLines(Path.Combine(folder, "pairs.txt"), library.Tiles.Where(t => t.People > 1).OrderBy(t => t.Id, StringComparer.Ordinal).Select(Line));
        Console.WriteLine($"{library.Tiles.Count(t => t.People > 1)} for two and more; for one {solos.Count}: {string.Join(", ", solos.GroupBy(t => t.Kind.Folder).Select(g => $"{g.Key} {g.Count()} (calm {g.Count(t => (t.Kind.Ways & AnimWays.Calm) != 0)}, lively {g.Count(t => (t.Kind.Ways & AnimWays.Lively) != 0)})"))}, everyday {solos.Count(t => !t.Adult)}, "
            + $"out of {solos.Select(t => t.Anim.Mod).Distinct().Count()} mods, names over 24 letters {solos.Count(t => t.Name.Length > 24)}, longest {solos.Max(t => t.Name.Length)}, not once {library.Tiles.GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase).Count(g => g.Count() > 1)}, ids not once {library.Tiles.GroupBy(t => t.Id).Count(g => g.Count() > 1)}");

        // Whether each of them can be played at all, by a man and by a woman.
        var mute = new System.Collections.Concurrent.ConcurrentBag<string>();
        System.Threading.Tasks.Parallel.ForEach(solos, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 4 }, t =>
        {
            foreach (var race in new[] { 101, 801 })
                if (AnimCast.Open(library, t, [new AnimBody(AnimsClipWord.Dressed(race)!, 1f, true)], [0], AnimsClipWord.Dressed, out var why) == null)
                    mute.Add($"{t.Anim.Cover} for c{race:D4}: {why}");
        });
        Console.WriteLine($"cannot be played: {mute.Count} {string.Join("; ", mute.Take(9))}");
        var cache = new PreviewCache(Path.Combine(folder, "previews"));
        File.WriteAllText(Path.Combine(folder, "solo.json"), JsonSerializer.Serialize(solos.Select(t => new
        {
            t.Id, t.Name, t.Anim.Cover, Folder = t.Kind.Folder.ToString(), Ways = t.Kind.Ways.ToString(), t.Adult, t.Anim.AdultWhy, t.Sure, t.Anim.Mod, t.Anim.ModName, t.Anim.Parts[0].Option, Emote = EmoteNames.Name(t.Anim.Parts[0].Emote), Place = t.Anim.Place.ToString(), Makes = t.Anim.Variants.Count, t.Anim.AlsoIn,
            Options = t.Anim.Variants.Select(v => v.Parts[0].Option).Distinct(), t.Clips[0].Seconds, t.Clips[0].Lewd, t.Clips[0].Key, Look = LoneLook.Of(cache.Find(t.Clips[0].Key)!).ToString(),
        }), new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        if (args is ["look", ..])
            Look(folder, solos, cache, args.Length > 1 ? int.Parse(args[1]) : 1);
        return 0;
    }

    /// <summary> Sixty by chance as figures of bones, three moments of each, three to a row; which they are is printed. Only of everyday things: nothing in their names or their clips is for adults. </summary>
    private static void Look(string folder, List<AnimTile> solos, PreviewCache cache, int seed)
    {
        const int size = 120, across = 3, down = 10;
        var random = new Random(seed);
        var some = solos.Where(t => !t.Clips[0].Lewd && !t.Anim.AdultWhy.Contains("for adults", StringComparison.Ordinal) && (LoneLook.Of(cache.Find(t.Clips[0].Key)!).Signs & LoneSigns.Grown) == 0).OrderBy(_ => random.Next()).Take(60).ToList();
        for (var sheet = 0; sheet * across * down < some.Count; sheet++)
        {
            var width = across * 3 * size;
            var rgb = new byte[width * down * size * 3];
            foreach (var (tile, nth) in some.Skip(sheet * across * down).Take(across * down).Select((t, i) => (t, i)))
            {
                var clip = cache.Find(tile.Clips[0].Key)!;
                var (joints, low, high) = (new System.Numerics.Vector3[PreviewClip.Joints], new System.Numerics.Vector3(99f), new System.Numerics.Vector3(-99f));
                for (var k = 0; k < 20; k++)
                {
                    clip.At(clip.Shown * k / 20f, joints);
                    foreach (var j in joints)
                        (low, high) = (System.Numerics.Vector3.Min(low, j), System.Numerics.Vector3.Max(high, j));
                }

                for (var k = 0; k < 3; k++)
                {
                    clip.At(clip.Shown * k / 3f, joints);
                    AnimsClipLook.Panel(rgb, width, (nth % across * 3 + k) * size, nth / across * size, size, [joints], (low + high) * 0.5f, MathF.Max((high - low).Length(), 1.2f), 0.6f);
                }

                Console.WriteLine($"{sheet}.{nth / across}.{nth % across} {tile.Name} | {tile.Kind.Folder} {tile.Kind.Ways} | {EmoteNames.Name(tile.Anim.Parts[0].Emote)} | {tile.Clips[0].Seconds:F0} s");
            }

            File.WriteAllBytes(Path.Combine(folder, $"look-{seed}-{sheet}.png"), HandPicture.Png(width, down * size, rgb));
        }
    }

    /// <summary> Everything of a tile that somebody could see or play. </summary>
    private static string Line(AnimTile t) => string.Join(" | ", t.Id, t.Name, t.Anim.Cover, t.Adult, t.Sure, t.People, t.OwnSpots, t.Kind, string.Join(',', t.Anim.SameIds), string.Join(',', t.Anim.AlsoIn), t.Anim.Variants.Count,
        string.Join(' ', t.Anim.Variants.Select(v => $"{Finder.Print(v):x}/{v.Off}")), string.Join(' ', t.Clips.Select(c => c.Key)), string.Join(' ', t.Anim.Parts.Select(p => $"{p.Mod}>{p.Option}>{p.Emote.Key}>{p.Side}{p.SideSure}")));
}
