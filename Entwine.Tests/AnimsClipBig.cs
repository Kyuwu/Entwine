using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Entwine.Anims;

namespace Entwine.Tests;

/// <summary> "anims-clip big [count]": the largest animation files one after another as the plugin would take them, with the time and the memory of each step.
/// "anims-clip damage [count] [seed]": real files with bytes changed at random, to see that nothing but a refusal comes of it. </summary>
internal static class AnimsClipBig
{
    public static int Run(string[] args)
    {
        var count = args.Length > 0 ? int.Parse(args[0]) : 30;
        var files = AnimsClipWord.Paps().Select(p => (Path: p, new FileInfo(p).Length)).OrderByDescending(f => f.Length).ToArray();
        Console.WriteLine($"{files.Length} files: {files[files.Length / 2].Length / 1e3:F0} kB in the middle, {files[files.Length / 20].Length / 1e6:F1} MB at 95 in 100, {files[0].Length / 1e6:F0} MB the largest; {files.Count(f => f.Length > ClipFile.LargestFile)} too large to be read");
        // The largest, and as many of the usual ones.
        foreach (var (what, pick) in new[] { ("the largest", files.Take(count).ToArray()), ("usual ones", files.Where((_, i) => i % (files.Length / (4 * count)) == 0).Skip(3).ToArray()) })
        {
            var reader = new ClipReader();
            var steps = new Dictionary<string, List<double>>();
            var memory = new Dictionary<string, List<double>>();
            var refused = 0;
            for (var round = 0; round < 2; round++)
            {
                steps.Clear();
                memory.Clear();
                foreach (var (path, _) in pick)
                {
                    try
                    {
                        T1 Do<T1>(string step, Func<T1> of)
                        {
                            var before = GC.GetAllocatedBytesForCurrentThread();
                            var watch = Stopwatch.StartNew();
                            var result = of();
                            var ms = watch.Elapsed.TotalMilliseconds;
                            (steps.TryGetValue(step, out var list) ? list : steps[step] = new()).Add(ms);
                            (memory.TryGetValue(step, out var used) ? used : memory[step] = new()).Add((GC.GetAllocatedBytesForCurrentThread() - before) / 1024d);
                            return result;
                        }

                        var bytes = Do("from the disk", () => reader.Load(path));
                        Do("its key", () => PreviewCache.Key(bytes.Span, 0));
                        var file = Do("reading", () => ClipFile.Read(bytes));
                        if (!file.Pap.IsHuman || AnimsClipWord.Dressed(file.Pap.ModelId) is not { } body)
                            continue;
                        var clip = file.Of(file.Pap.Entries[0]);
                        if (ClipTracks.Open(clip, body) is { } tracks)
                            Do("a preview", () => PreviewClip.Make(clip, tracks, body)?.Write());
                    }
                    catch (InvalidDataException)
                    {
                        refused++;
                    }
                }
            }

            Console.WriteLine($"{what}: {pick.Length} files of {pick.Min(p => p.Length) / 1e3:F0} kB to {pick.Max(p => p.Length) / 1e6:F0} MB, {refused / 2} refused");
            foreach (var (step, list) in steps)
                Console.WriteLine($"    {step}: {AnimsClipWord.Mid(list):F2} ms in the middle, {AnimsClipWord.High(list):F1} at 95 in 100, {list.Max():F1} most; {AnimsClipWord.Mid(memory[step]):F0} kB of memory in the middle, {memory[step].Max():F0} most");
        }

        return 0;
    }

    public static int Damage(string[] args)
    {
        var count = args.Length > 0 ? int.Parse(args[0]) : 200;
        var random = new Random(args.Length > 1 ? int.Parse(args[1]) : 1);
        var (read, refused) = (0, 0);
        var other = new Dictionary<string, int>();
        var slow = 0d;
        var body = AnimsClipWord.Dressed(801)!;
        foreach (var path in AnimsClipWord.Paps().OrderBy(_ => random.Next()).Where(p => new FileInfo(p).Length is > 100 and < 1 << 20).Take(count))
        {
            var whole = File.ReadAllBytes(path);
            for (var n = 0; n < 20; n++)
            {
                var bytes = (byte[])whole.Clone();
                var most = n % 2 == 0 ? Math.Min(6000, bytes.Length) : bytes.Length;
                for (var k = random.Next(1, 7); k > 0; k--)
                    bytes[random.Next(26, most)] = (byte)random.Next(256);
                if (n % 7 == 6)
                    bytes = bytes[..random.Next(bytes.Length)];
                var watch = Stopwatch.StartNew();
                try
                {
                    var file = ClipFile.Read(bytes);
                    foreach (var clip in file.Clips.Take(3))
                        if (ClipTracks.Open(clip, body) is { } tracks)
                        {
                            PreviewClip.Make(clip, tracks, body)?.Write();
                            if (n % 4 == 0 && clip.Duration < 5f)
                                BoneMotion.Make(clip, tracks, body)?.Write();
                        }

                    read++;
                }
                catch (InvalidDataException)
                {
                    refused++;
                }
                catch (Exception e)
                {
                    var what = $"{e.GetType().Name} {e.StackTrace?.Split('\n')[0].Trim()}";
                    other[what] = other.GetValueOrDefault(what) + 1;
                }

                slow = Math.Max(slow, watch.Elapsed.TotalMilliseconds);
            }
        }

        Console.WriteLine($"{read + refused + other.Values.Sum()} damaged files: {refused} refused, {read} still read, {other.Values.Sum()} went wrong; the slowest took {slow:F0} ms");
        foreach (var (what, n) in other)
            Console.WriteLine($"{n,5} {what}");
        return other.Count == 0 ? 0 : 1;
    }
}
