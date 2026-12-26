using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Entwine.Anims;

namespace Entwine.Tests;

/// <summary> "anims-clip pairs [mods]": whether two people of an animation meet when both are put on the same spot. Goes through the mods with an everyday name (hug, cuddle and the like),
/// takes every two clips of one length for two emotes or bodies, and measures how near the two get. </summary>
internal static class AnimsClipPairs
{
    private static readonly Regex Everyday = new("hug|cuddl|carry|piggy|hold.?hand|hand.?hold|slow ?danc|waltz|snuggl|embrace|nap|sleep|lap ?pillow|head ?pat", RegexOptions.IgnoreCase);
    private static readonly Regex NotEveryday = new("nsfw|sex|lewd|18\\+|xxx|erp", RegexOptions.IgnoreCase);

    private static readonly string[] Joints = ["j_kosi", "j_sebo_b", "j_sebo_c", "j_kubi", "j_kao", "j_ude_a_l", "j_ude_b_l", "j_te_l", "j_ude_a_r", "j_ude_b_r", "j_te_r",
        "j_asi_a_l", "j_asi_b_l", "j_asi_d_l", "j_asi_a_r", "j_asi_b_r", "j_asi_d_r"];
    private static readonly (int, int)[] Lines = [(0, 1), (1, 2), (2, 3), (3, 4), (3, 5), (5, 6), (6, 7), (3, 8), (8, 9), (9, 10), (0, 11), (11, 12), (12, 13), (0, 14), (14, 15), (15, 16)];

    private const int Moments = 16;

    private sealed record One(string Path, float Duration, Vector3[][] Poses, float Root);

    public static int Run(string[] args)
    {
        var clock = Stopwatch.StartNew();
        var random = new Random(5);
        var mods = AnimsClipWord.Paps().GroupBy(p => p.Replace('\\', '/').Split('/')[2]).Where(g => Everyday.IsMatch(g.Key) && !NotEveryday.IsMatch(g.Key)).ToArray();
        var clips = new List<One>[mods.Length];
        Parallel.For(0, mods.Length, new ParallelOptions { MaxDegreeOfParallelism = 6 }, m =>
        {
            clips[m] = new List<One>();
            foreach (var path in mods[m])
            {
                try
                {
                    if (new FileInfo(path).Length > 16 << 20)
                        continue;
                    var file = ClipFile.Read(File.ReadAllBytes(path));
                    if (!file.Pap.IsHuman || AnimsClipWord.Dressed(file.Pap.ModelId) is not { } body)
                        continue;
                    var bones = Joints.Select(body.IndexOf).ToArray();
                    var entry = file.Pap.Entries[0];
                    var clip = file.Of(entry);
                    if (entry.Face != 0 || clip.Additive || clip.Duration < 0.3f || clip.Tracks < 40 || ClipTracks.Open(clip, body) is not { } tracks)
                        continue;
                    var pose = new ClipPose(clip, tracks, body, bones);
                    var poses = new Vector3[Moments][];
                    for (var k = 0; k < Moments; k++)
                    {
                        pose.Move(clip.Duration * k / Moments);
                        poses[k] = bones.Select(pose.Place).ToArray();
                    }

                    clips[m].Add(new One(path, clip.Duration, poses, pose.Place(0).Length()));
                }
                catch (InvalidDataException)
                {
                    // Counted by the other word.
                }
            }
        });

        var near = new List<double>();
        var other = new List<double>();
        var pairs = 0;
        var said = 0;
        for (var m = 0; m < clips.Length; m++)
        {
            // Of all combinations of one length, the two that are not the same person: their hips are apart, or they face each other.
            var best = new Dictionary<string, (double Near, One A, One B, double Hips)>();
            for (var i = 0; i < clips[m].Count; i++)
                for (var j = i + 1; j < clips[m].Count; j++)
                {
                    var (a, b) = (clips[m][i], clips[m][j]);
                    if (MathF.Abs(a.Duration - b.Duration) > 0.02f)
                        continue;
                    var hips = Enumerable.Range(0, Moments).Average(k => Vector3.Distance(a.Poses[k][0], b.Poses[k][0]));
                    if (hips < 0.08)
                        continue;
                    var key = a.Duration.ToString("F2");
                    var gap = Gap(a, b);
                    if (!best.TryGetValue(key, out var known) || gap < known.Near)
                        best[key] = (gap, a, b, hips);
                }

            foreach (var (_, (gap, a, b, hips)) in best)
            {
                pairs++;
                near.Add(gap * 100);
                if (said++ < 14)
                    Console.WriteLine($"  {mods[m].Key[..Math.Min(40, mods[m].Key.Length)]}: {Path.GetFileName(a.Path)} and {Path.GetFileName(b.Path)}, {a.Duration:F1} s: nearest {gap * 100:F1} cm on average, hips {hips * 100:F0} cm apart");
                // The same person with somebody from another mod.
                for (var n = 0; n < 3; n++)
                {
                    var from = clips[random.Next(clips.Length)];
                    if (from.Count > 0)
                        other.Add(Gap(a, from[random.Next(from.Count)]) * 100);
                }
            }
        }

        var all = clips.SelectMany(c => c).ToArray();
        Console.WriteLine($"{mods.Length} mods with an everyday name, {all.Length} clips, {pairs} pairs of one length: their bones come within {AnimsClipWord.Mid(near):F1} cm in the middle ({AnimsClipWord.At(near, .1):F1} to {AnimsClipWord.At(near, .9):F1} for 8 in 10)");
        Console.WriteLine($"the same people with somebody of another mod: {AnimsClipWord.Mid(other):F1} cm ({AnimsClipWord.At(other, .1):F1} to {AnimsClipWord.At(other, .9):F1})");
        Console.WriteLine($"the first bone (n_root) is off the spot in {all.Count(c => c.Root > 0.001f)} of {all.Length}; {clock.Elapsed.TotalSeconds:F1} s");
        return 0;
    }

    /// <summary> How near two people come, averaged over the clip: the least distance between a bone of one and a bone of the other. </summary>
    private static double Gap(One a, One b)
    {
        var sum = 0d;
        for (var k = 0; k < Moments; k++)
        {
            var least = float.MaxValue;
            foreach (var (p, q) in Lines)
                foreach (var (r, s) in Lines)
                    least = MathF.Min(least, Between(a.Poses[k][p], a.Poses[k][q], b.Poses[k][r], b.Poses[k][s]));
            sum += least;
        }

        return sum / Moments;
    }

    private static float Between(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        var least = float.MaxValue;
        for (var i = 0; i <= 6; i++)
        {
            var p = Vector3.Lerp(a, b, i / 6f);
            var way = d - c;
            var t = Math.Clamp(Vector3.Dot(p - c, way) / MathF.Max(way.LengthSquared(), 1e-9f), 0f, 1f);
            least = MathF.Min(least, Vector3.Distance(p, c + way * t));
        }

        return least;
    }
}
