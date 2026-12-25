using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Entwine.Anims;
using Entwine.Cum;

namespace Entwine.Tests;

/// <summary> "anims-clip motion [count] [seed] [near in mm]": packs lively real clips of 2 to 30 seconds to send them, reads them back and says how large they are and how far off. </summary>
internal static class AnimsClipMotion
{
    private static readonly string[] Ends = ["j_te_l", "j_te_r", "j_asi_d_l", "j_asi_d_r", "j_kao", "j_kosi", "j_hito_b_l", "j_hito_b_r"];

    private sealed record Row(string Name, float Seconds, int Bytes, float Moved, float Speed, int Bones, bool Loops, float Middle, float High, float Most, double Ms, double Read_us, float Scaled, float Frames99, int Small, float SmallOff);

    public static int Run(string[] args)
    {
        var count = args.Length > 0 ? int.Parse(args[0]) : 200;
        var seed = args.Length > 1 ? int.Parse(args[1]) : 1;
        var near = args.Length > 2 && float.TryParse(args[2], CultureInfo.InvariantCulture, out var mm) ? mm / 1000f : 0.001f;
        var random = new Random(seed);
        var paths = AnimsClipWord.Paps().OrderBy(_ => random.Next()).Take(count).ToArray();
        var rows = new List<Row>();
        var clock = Stopwatch.StartNew();
        Parallel.ForEach(paths, new ParallelOptions { MaxDegreeOfParallelism = 6 }, path =>
        {
            try
            {
                if (new FileInfo(path).Length > ClipFile.LargestFile)
                    return;
                var file = ClipFile.Read(File.ReadAllBytes(path));
                if (!file.Pap.IsHuman || AnimsClipWord.Dressed(file.Pap.ModelId) is not { } body)
                    return;
                var entry = file.Pap.Entries[0];
                var clip = file.Of(entry);
                if (entry.Face != 0 || clip.Additive || clip.Tracks < 40 || clip.Duration is < 2f or > 30f || ClipTracks.Open(clip, body) is not { } tracks)
                    return;

                var watch = Stopwatch.StartNew();
                if (BoneMotion.Make(clip, tracks, body, near) is not { } motion)
                    return;
                var bytes = motion.Write();
                var ms = watch.Elapsed.TotalMilliseconds;
                var row = Compare(Path.GetFileName(path), clip, tracks, body, bytes, ms) with { Frames99 = motion.Off.Most99 };
                if (bytes.Length > 8000)
                    row = BoneMotion.MakeWithin(clip, tracks, body, 8000) is { } small ? row with { Small = small.Write().Length, SmallOff = small.Off.Most99 } : row with { Small = -1 };
                lock (rows)
                    rows.Add(row);
            }
            catch (InvalidDataException)
            {
                // Counted by the other word.
            }
        });

        Say("all", rows);
        Say("lively (hands, feet or head faster than 0.5 m/s on average)", rows.Where(r => r.Speed > 0.5f).ToList());
        Say("calm", rows.Where(r => r.Speed <= 0.5f).ToList());
        Say("loops that move (0.15 m/s and more)", rows.Where(r => r.Speed > 0.15f && r.Name.Contains("loop")).ToList());
        foreach (var (from, to) in new[] { (2f, 5f), (5f, 10f), (10f, 20f), (20f, 30.1f) })
            Say($"{from:F0} to {to:F0} s", rows.Where(r => r.Seconds >= from && r.Seconds < to).ToList());
        foreach (var most in new[] { 4000, 8000, 12000 })
            Console.WriteLine($"in {most / 4000} boxes of 4 kB fit {100f * rows.Count(r => r.Bytes <= most) / Math.Max(rows.Count, 1):F0}% of all, {100f * rows.Count(r => r.Bytes <= most && r.Speed > 0.5f) / Math.Max(rows.Count(r => r.Speed > 0.5f), 1):F0}% of the lively ones");
        var large = rows.Where(r => r.Bytes > 8000).ToList();
        Console.WriteLine($"of {large.Count} larger than 8 kB {large.Count(r => r.Small > 0)} can be made to fit, then 99 in 100 within {AnimsClipWord.Mid(large.Where(r => r.Small > 0).Select(r => (double)r.SmallOff).ToList()):F1} mm in the middle, {large.Max(r => r.SmallOff):F1} at worst");
        Console.WriteLine($"a body bone is stretched by more than 1% in {rows.Count(r => r.Scaled > 0.01f)} of {rows.Count}; {rows.Count(r => r.Loops)} go round");
        foreach (var r in rows.OrderByDescending(r => r.Bytes).Take(4).Concat(rows.OrderByDescending(r => r.High).Take(4)))
            Console.WriteLine($"  {r.Name}: {r.Seconds:F1} s, {r.Bytes / 1024f:F1} kB, {r.Bones} bones, {r.Speed:F2} m/s, off {r.High:F1} mm (99 in 100), {r.Most:F1} most, {r.Ms:F0} ms");
        Console.WriteLine($"{clock.Elapsed.TotalSeconds:F1} s");
        return 0;
    }

    private static Vector3 V(QsTransform t) => new(t.Translation.X, t.Translation.Y, t.Translation.Z);

    private static void Say(string what, List<Row> rows)
    {
        if (rows.Count == 0)
            return;
        double Q(Func<Row, double> of, double part) => AnimsClipWord.At(rows.Select(of).ToList(), part);
        Console.WriteLine($"{what}: {rows.Count} clips, {Q(r => r.Seconds, .5):F1} s in the middle; {Q(r => r.Bytes / 1024d, .5):F1} kB in the middle, {Q(r => r.Bytes / 1024d, .9):F1} at 90 in 100, {rows.Max(r => r.Bytes) / 1024d:F1} most, {Q(r => r.Bytes / 1024d / r.Seconds, .5):F2} kB a second; "
            + $"ends off {Q(r => r.Middle, .5):F2} mm in the middle, 99 in 100 within {Q(r => r.High, .5):F2} (clip at 90 in 100: {Q(r => r.High, .9):F2}), most {Q(r => r.Most, .5):F1} / {rows.Max(r => r.Most):F1}; at the frames themselves {Q(r => r.Frames99, .5):F2} ({Q(r => r.Frames99, .9):F2}); packing {Q(r => r.Ms, .5):F0} ms ({rows.Max(r => r.Ms):F0} most), reading {Q(r => r.Read_us, .5):F0} us");
    }

    private static Row Compare(string name, Clip clip, IClipTracks tracks, ClipBody body, byte[] bytes, double ms)
    {
        var watch = Stopwatch.StartNew();
        var motion = BoneMotion.Read(bytes);
        var us = watch.Elapsed.TotalMicroseconds;
        var at = Enumerable.Range(0, motion.Count).Select(i => body.IndexOf(motion.Bone(i))).ToArray();
        var pose = new ClipPose(clip, tracks, body, default);
        var ends = Ends.Select(body.IndexOf).ToArray();
        var turns = new BoneTurn[motion.Count];
        var off = new List<float>();
        var made = new (Vector3 At, Quaternion Turn)[body.Names.Length];
        var (moved, travelled, scaled) = (0f, 0f, 0f);
        var first = new Vector3[ends.Length];
        var last = new Vector3[ends.Length];
        var frames = (int)(clip.Duration * 30f);
        for (var f = 0; f <= frames; f++)
        {
            // Between the frames it was fitted to as well, and not the very last moment, where a loop is at its beginning again.
            var time = clip.Duration * (f + 0.37f) / (frames + 1);
            pose.Move(time);
            motion.Sample(time, turns);
            for (var b = 0; b < made.Length; b++)
            {
                var local = pose.Local(b);
                var i = Array.IndexOf(at, b);
                var (place, turn) = (V(local), local.Rotation);
                if (i >= 0)
                {
                    scaled = MathF.Max(scaled, MathF.Max(MathF.Abs(local.Scale.X - 1f), MathF.Max(MathF.Abs(local.Scale.Y - 1f), MathF.Abs(local.Scale.Z - 1f))));
                    var rest = body.Rest[b];
                    (place, turn) = (V(rest) + turns[i].Move, turns[i].Unturned ? rest.Rotation : turns[i].Turn);
                }

                var on = body.Parents[b] < 0 ? (At: Vector3.Zero, Turn: Quaternion.Identity) : made[body.Parents[b]];
                made[b] = (on.At + Vector3.Transform(place, on.Turn), Quaternion.Normalize(on.Turn * turn));
            }

            for (var e = 0; e < ends.Length; e++)
            {
                var place = pose.Place(ends[e]);
                off.Add(1000f * Vector3.Distance(place, made[ends[e]].At));
                if (f == 0)
                    first[e] = place;
                else if (e < 5)
                    travelled += Vector3.Distance(place, last[e]);
                moved = MathF.Max(moved, Vector3.Distance(place, first[e]));
                last[e] = place;
            }
        }

        off.Sort();
        return new Row(name, clip.Duration, bytes.Length, moved, travelled / 5f / clip.Duration, motion.Count, motion.Loops, off[off.Count / 2], off[(int)(0.99 * (off.Count - 1))], off[^1], ms, us, scaled, 0f, 0, 0f);
    }
}
