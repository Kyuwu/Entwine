using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Entwine.Anims;

namespace Entwine.Tests;

/// <summary> "anims-library FOLDER [name]": makes the whole list out of the mods on this computer three times (nothing kept yet, all of it kept, nothing changed), says how long each takes and
/// what the clips settled, and scores the list as "anims-score" does. Reads the mods, writes only into the folder given. </summary>
internal static class AnimsLibrary
{
    public static int Run(string folder, string name)
    {
        if (!Directory.Exists(AnimsFind.Mods))
            return 1;

        AnimsClipWord.Dressed(101);
        var clock = Stopwatch.StartNew();
        using (var first = new AnimLibrary(AnimsFind.Mods, folder, AnimsClipWord.Dressed))
        {
            first.Refresh().Wait();
            Console.WriteLine($"list of {first.Tiles.Count} in {clock.Elapsed.TotalMilliseconds:F0} ms with what {folder} had{(first.Failed is { } bad ? $"; FAILED: {bad}" : "")}");
        }

        clock.Restart();
        using var library = new AnimLibrary(AnimsFind.Mods, folder, AnimsClipWord.Dressed);
        library.Refresh().Wait();
        Console.WriteLine($"again from the disk: {clock.Elapsed.TotalMilliseconds:F0} ms");
        for (var i = 0; i < 2; i++)
        {
            clock.Restart();
            library.Refresh().Wait();
            Console.WriteLine($"nothing changed: {clock.Elapsed.TotalMilliseconds:F1} ms");
        }

        var tiles = library.Tiles;
        Times(library, tiles, folder);
        var names = Finder.Find(ModFiles.ReadAll(AnimsFind.Mods));
        var had = names.Where(f => f.Sure >= FoundAnim.SureEnough).ToList();
        Console.WriteLine($"by names alone {had.Count}, with the clips {tiles.Count}; everyday {tiles.Count(t => !t.Adult)}, for two {tiles.Count(t => t.People == 2)}, on spots of their own {tiles.Count(t => t.OwnSpots)}");
        bool Has(string id) => tiles.Any(t => t.Is(id));
        foreach (var gone in had.Where(f => !Has(f.Id)))
            Console.WriteLine($"  left out: {gone.Name} | {gone.Mod} | {gone.Sure} {gone.Why} | {library.WhyNot(gone)}");
        foreach (var come in tiles.Where(t => names.FirstOrDefault(f => f.Id == t.Id) is { Sure: < FoundAnim.SureEnough }))
            Console.WriteLine($"  let in: {come.Name} | {come.Anim.Mod} | {come.Sure} {come.Anim.Why}");
        foreach (var turned in tiles.Where(t => t.Adult && names.FirstOrDefault(f => f.Id == t.Id) is { Adult: false }))
            Console.WriteLine($"  adult after all: {turned.Name} | {turned.Anim.Mod} | {turned.Anim.AdultWhy}");
        var two = tiles.Where(t => t.People == 2).ToList();
        Folders(two, folder);
        Leads(names, folder);
        string Sides(Func<AnimTile, float> of) => string.Join(", ", new[] { (0.7f, 1.1f), (0.4f, 0.7f), (0.01f, 0.4f), (-1f, 0.01f) }.Select(b => $"{two.Count(t => of(t) >= b.Item1 && of(t) < b.Item2)} at {MathF.Max(b.Item1, 0f):F1} up"));
        Console.WriteLine($"who gives, by the less sure of the two: {Sides(t => t.Anim.Parts.Min(p => p.SideSure))}; by names alone {Sides(t => names.FirstOrDefault(f => f.Id == t.Id) is { People: 2 } f ? f.Parts.Min(p => p.SideSure) : 0f)}");
        AnimsScore.Score(tiles.Select(t => t.Anim).ToList(), Directory.GetFiles(AnimsScore.Notes, "label-?.json"), name);
        foreach (var plain in tiles.Where(t => !t.Adult))
            Console.WriteLine($"  everyday: {plain.Name} | {plain.Sure} | {string.Join(" + ", plain.Clips.Select(c => $"c{c.Model:D4} {c.Seconds:F1} s"))} | {string.Join(", ", plain.Anim.AlsoIn.Prepend(plain.Anim.Mod))}{(plain.OwnSpots ? " | own spots" : "")}");
        return 0;
    }

    /// <summary> How many each folder of the tab has, of each kind it can be narrowed to and that could be its picture; and what sorting costs, for the first time that something is seen. </summary>
    private static void Folders(IReadOnlyList<AnimTile> two, string folder)
    {
        foreach (var group in two.GroupBy(t => t.Adult || t.Kind.Folder == AnimFolder.Carrying ? t.Kind.Folder : AnimFolder.Cuddles).OrderBy(g => g.Key))
            Console.WriteLine($"  {group.Key} {group.Count()}: {string.Join(", ", new[] { AnimWays.Facing, AnimWays.Behind, AnimWays.Calm, AnimWays.Lively }.Select(way => $"{way} {group.Count(t => (t.Kind.Ways & way) != 0)}"))}; plain {group.Count(t => t.Kind.Plain)}");

        var (cache, read, sort) = (new PreviewCache(Path.Combine(folder, "previews")), 0.0, 0.0);
        foreach (var tile in two)
        {
            var began = Stopwatch.GetTimestamp();
            var clips = tile.Clips.Select(c => cache.Find(c.Key)).ToArray();
            read += Stopwatch.GetElapsedTime(began).TotalMilliseconds;
            began = Stopwatch.GetTimestamp();
            if (AnimKind.Of(tile.Anim.Place, tile.OwnSpots, clips) != tile.Kind)
                Console.WriteLine($"  sorted another way now: {tile.Kind}");
            sort += Stopwatch.GetElapsedTime(began).TotalMilliseconds;
        }

        Console.WriteLine($"sorting them once more, one after another: {read:F0} ms for reading their previews and {sort:F0} ms for looking at them");
    }

    /// <summary> How often the clips point at the one the names say gives, where they say it plainly. These are the animations the weights were made from, so it only shows that the sum is the same here. </summary>
    private static void Leads(IReadOnlyList<FoundAnim> names, string folder)
    {
        var (cache, reader) = (new PreviewCache(Path.Combine(folder, "previews")), new ClipReader());
        var (right, wrong, sureRight, sureWrong) = (0, 0, 0, 0);
        var seen = new HashSet<string>();
        foreach (var find in names.Where(f => f.People == 2 && f.Parts.All(p => p.SideSure >= 0.75f) && f.Parts[0].Side != f.Parts[1].Side))
        {
            var facts = find.Parts.Select(p => ClipFacts.Read(reader, Path.Combine(AnimsFind.Mods, p.Mod, p.Files.TryGetValue(p.Side == PartSide.Gives ? 101 : 801, out var own) ? own : p.Files.First().Value), AnimsClipWord.Dressed, cache, out _)).ToArray();
            if (facts.Any(f => f.Why != null) || !seen.Add(facts[0].Key + facts[1].Key))
                continue;

            var fit = PairFit.Of(cache.Find(facts[0].Key)!, cache.Find(facts[1].Key)!, facts[0], facts[1]);
            var good = fit.Lead > 0f == (find.Parts[0].Side == PartSide.Gives);
            (right, wrong) = good ? (right + 1, wrong) : (right, wrong + 1);
            if (fit.LeadSure >= 0.7f)
                (sureRight, sureWrong) = good ? (sureRight + 1, sureWrong) : (sureRight, sureWrong + 1);
        }

        Console.WriteLine($"who gives, clips against plain names: right {right}, wrong {wrong}; of those the clips give 0.7 or more right {sureRight}, wrong {sureWrong}");
    }

    /// <summary> What one clip and one preview cost, on one thread: opened for the first time, and only fetched. </summary>
    private static void Times(AnimLibrary library, IReadOnlyList<AnimTile> tiles, string folder)
    {
        var random = new Random(3);
        var files = tiles.SelectMany(t => t.Anim.Parts.Select(p => library.PathOf(p, p.Files.First().Value))).Where(File.Exists).Distinct().OrderBy(_ => random.Next()).Take(200).ToList();
        var fresh = Path.Combine(folder, $"once-{Environment.ProcessId}");
        try
        {
            var (cache, reader) = (new PreviewCache(fresh), new ClipReader());
            var (open, fetch, fit) = (new List<double>(), new List<double>(), new List<double>());
            foreach (var file in files)
            {
                var began = Stopwatch.GetTimestamp();
                var facts = ClipFacts.Read(reader, file, AnimsClipWord.Dressed, cache, out _);
                open.Add(Stopwatch.GetElapsedTime(began).TotalMilliseconds);
                if (facts.Why != null)
                    continue;
                began = Stopwatch.GetTimestamp();
                var clip = cache.Find(facts.Key)!;
                fetch.Add(Stopwatch.GetElapsedTime(began).TotalMilliseconds);
                began = Stopwatch.GetTimestamp();
                PairFit.Of(clip, clip, facts, facts);
                fit.Add(Stopwatch.GetElapsedTime(began).TotalMilliseconds);
            }

            string Say(List<double> of) => $"{AnimsClipWord.Mid(of):F2} ms in the middle, {AnimsClipWord.High(of):F1} at 95 in 100, {of.Max():F1} most";
            Console.WriteLine($"one clip of {files.Count}, {files.Sum(f => new FileInfo(f).Length) / files.Count >> 10} kB on average: opened, looked at and its preview made and written {Say(open)}; the preview fetched {Say(fetch)}; two held against each other {Say(fit)}");
        }
        finally
        {
            if (Directory.Exists(fresh))
                Directory.Delete(fresh, true);
        }
    }
}
