using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Entwine.Anims;
using Entwine.Cum;

namespace Entwine.Tests;

/// <summary> "anims-clip [count] [seed]": reads a random sample of the animations in the mods on this computer (read only) and says how many of each format are read,
/// sampled and pass each proof. Only where those mods are. </summary>
internal static class AnimsClipWord
{
    public const string Mods = "E:/DAWNTRAILMODS";

    /// <summary> The joints that are looked at: what a figure is drawn with. </summary>
    private static readonly string[] Limbs = ["j_ude_b_l", "j_ude_b_r", "j_te_l", "j_te_r", "j_asi_b_l", "j_asi_b_r", "j_asi_d_l", "j_asi_d_r", "j_kao", "j_sebo_c"];

    private sealed class Tally
    {
        public int Read, Body, Sampled, Unit, Smooth, Lengths, Long, Closes, Loops;
        public readonly List<double> Read_ms = new(), Sample_us = new(), Stretch = new(), Gap = new(), Preview_ms = new(), Preview_bytes = new(), Preview_off = new();
    }

    public static ClipBody? Body(int model) => AnimsBodies.Body(model);

    public static ClipBody? Dressed(int model) => AnimsBodies.Dressed(model);

    public static string[] Paps() => Directory.EnumerateFiles(Mods, "*.pap", SearchOption.AllDirectories).ToArray();

    public static int Run(string[] args)
    {
        if (!Directory.Exists(Mods) || GameInstall.Data == null)
        {
            Console.WriteLine("note  the mods or the game are not on this computer");
            return 0;
        }

        var count = args.Length > 0 ? int.Parse(args[0]) : 300;
        var seed = args.Length > 1 ? int.Parse(args[1]) : 1;
        var clock = Stopwatch.StartNew();
        var all = Paps();
        var random = new Random(seed);
        var pick = all.OrderBy(_ => random.Next()).Take(count).ToArray();
        Console.WriteLine($"{all.Length} files, {pick.Length} picked; c0801 has {Body(801)?.Names.Length} bones in the game and {Dressed(801)?.Names.Length} with the largest skeleton mod ({clock.Elapsed.TotalSeconds:F1} s)");

        var tallies = new Dictionary<string, Tally>();
        var why = new SortedDictionary<string, int>();
        var refused = 0;
        void Say(string what)
        {
            lock (why)
                why[what] = why.GetValueOrDefault(what) + 1;
        }

        Parallel.ForEach(pick, new ParallelOptions { MaxDegreeOfParallelism = 6 }, path =>
        {
            ClipFile file;
            var watch = Stopwatch.StartNew();
            double ms;
            try
            {
                if (new FileInfo(path).Length > ClipFile.LargestFile)
                {
                    Say("not read: too large");
                    Interlocked.Increment(ref refused);
                    return;
                }

                var bytes = File.ReadAllBytes(path);
                watch.Restart();
                file = ClipFile.Read(bytes);
                ms = watch.Elapsed.TotalMilliseconds;
            }
            catch (InvalidDataException e)
            {
                Say("not read: " + e.Message);
                Interlocked.Increment(ref refused);
                return;
            }

            var own = file.Pap.IsHuman ? Body(file.Pap.ModelId) : null;
            var played = own != null ? Dressed(file.Pap.ModelId) : null;
            foreach (var entry in file.Pap.Entries)
            {
                var clip = file.Of(entry);
                Tally tally;
                lock (tallies)
                    if (!tallies.TryGetValue(clip.Format.ToString(), out tally!))
                        tallies[clip.Format.ToString()] = tally = new Tally();
                lock (tally)
                {
                    tally.Read++;
                    tally.Read_ms.Add(ms);
                }

                if (played == null || entry.Face != 0)
                    continue;

                try
                {
                    if (ClipTracks.Open(clip, played) is not { } tracks)
                    {
                        lock (tally)
                            tally.Body++;
                        continue;
                    }

                    tracks.Check();
                    var proof = Prove(clip, tracks, played);
                    var watch2 = Stopwatch.StartNew();
                    var preview = PreviewClip.Make(clip, ClipTracks.Open(clip, played)!, played);
                    var kept = preview?.Write();
                    var took = watch2.Elapsed.TotalMilliseconds;
                    var off = kept != null ? Off(PreviewClip.Read(kept), clip, tracks, played) : 0f;
                    lock (tally)
                    {
                        tally.Body++;
                        tally.Sampled++;
                        if (proof.Unit) tally.Unit++;
                        if (clip.Additive || clip.Duration < 0.3f)
                            continue;
                        tally.Long++;
                        if (kept != null)
                        {
                            tally.Preview_ms.Add(took);
                            tally.Preview_bytes.Add(kept.Length);
                            tally.Preview_off.Add(off * 100);
                        }

                        tally.Sample_us.Add(proof.Microseconds);
                        if (proof.Jump < 1) tally.Smooth++; else Say($"{clip.Format} jumps {Path.GetFileName(Path.GetDirectoryName(path))}/{Path.GetFileName(path)} {proof.Jumped}");
                        if (proof.Stretch < 0.02f) tally.Lengths++;
                        tally.Stretch.Add(proof.Stretch * 100);
                        if (entry.Name.Contains("lp") || entry.Name.Contains("loop") || path.Contains("loop"))
                        {
                            tally.Loops++;
                            tally.Gap.Add(proof.Gap * 100);
                            if (proof.Gap < 0.02f) tally.Closes++;
                        }
                    }
                }
                catch (InvalidDataException e)
                {
                    Say($"{clip.Format} not sampled: {e.Message}");
                }
            }
        });

        foreach (var (format, t) in tallies.OrderBy(x => x.Key))
        {
            Console.WriteLine($"{format}: {t.Read} read; {t.Body} on a body, {t.Sampled} sampled, turns of length 1 in {t.Unit}");
            Console.WriteLine($"    of {t.Long} longer than 0.3 s: smooth {t.Smooth}, limbs as long as at rest {t.Lengths} (stretched {Mid(t.Stretch):F2}% in the middle, {High(t.Stretch):F1}% at 95 in 100); of {t.Loops} loops {t.Closes} close within 2 cm ({Mid(t.Gap):F2} cm in the middle)");
            Console.WriteLine($"    reading {Mid(t.Read_ms):F2} ms in the middle, {High(t.Read_ms):F1} at 95 in 100, {t.Read_ms.DefaultIfEmpty(0).Max():F1} most; a pose of all bones {Mid(t.Sample_us):F0} us");
            if (t.Preview_bytes.Count > 0)
                Console.WriteLine($"    {t.Preview_bytes.Count} previews: {Mid(t.Preview_bytes):F0} bytes in the middle, {High(t.Preview_bytes):F0} at 95 in 100, {t.Preview_bytes.Max():F0} most; made in {Mid(t.Preview_ms):F1} ms ({High(t.Preview_ms):F1}, {t.Preview_ms.Max():F0} most); joints off {Mid(t.Preview_off):F1} cm at the worst moment ({High(t.Preview_off):F1})");
        }

        foreach (var (what, n) in why.OrderByDescending(x => x.Value).Take(40))
            Console.WriteLine($"{n,5} {what}");
        Console.WriteLine($"{refused} files not read; {clock.Elapsed.TotalSeconds:F1} s in all");
        return 0;
    }

    public static double Mid(List<double> of) => At(of, 0.5);
    public static double High(List<double> of) => At(of, 0.95);

    public static double At(List<double> of, double part)
    {
        if (of.Count == 0)
            return 0;
        var sorted = of.Order().ToArray();
        return sorted[Math.Min((int)(part * sorted.Length), sorted.Length - 1)];
    }

    /// <summary> How far a preview's joints are from the animation at the worst moment, over the first part of it where nothing is blended. </summary>
    private static float Off(PreviewClip preview, Clip clip, IClipTracks tracks, ClipBody body)
    {
        var joints = new Vector3[PreviewClip.Joints];
        (FigureJoint Joint, int Bone)[] at = [(FigureJoint.Hips, body.IndexOf("j_kosi")), (FigureJoint.Head, body.IndexOf("j_kao")), (FigureJoint.HandL, body.IndexOf("j_te_l")), (FigureJoint.HandR, body.IndexOf("j_te_r")),
            (FigureJoint.FootL, body.IndexOf("j_asi_d_l")), (FigureJoint.FootR, body.IndexOf("j_asi_d_r"))];
        var pose = new ClipPose(clip, tracks, body, at.Select(a => a.Bone).ToArray());
        var (start, length) = PreviewClip.Window(clip.Duration);
        var worst = 0f;
        for (var k = 1; k < 60; k++)
        {
            var time = 0.78f * length * k / 60f;
            preview.At(time, joints);
            pose.Move(start + time);
            foreach (var (joint, bone) in at)
                worst = MathF.Max(worst, Vector3.Distance(joints[(int)joint], pose.Place(bone)));
        }

        return worst;
    }

    public readonly record struct Proof(bool Unit, int Jump, string Jumped, float Stretch, float Gap, double Microseconds);

    /// <summary> Every frame of a clip: whether its turns have length 1, how often a bone jumps away for one frame and back, how far limbs are from their length at rest, and how far the end is from the beginning. </summary>
    public static Proof Prove(Clip clip, IClipTracks tracks, ClipBody body)
    {
        var frames = Math.Max(tracks.Frames, 1);
        var local = new QsTransform[clip.Tracks];
        QsTransform[]? before = null, last = null;
        var unit = true;
        var jumps = 0;
        var jumped = "";
        var watch = new Stopwatch();
        for (var f = 0; f < Math.Min(frames, 1200); f++)
        {
            var time = frames > 1 ? clip.Duration * f / (frames - 1) : 0f;
            watch.Start();
            tracks.Sample(time, default, local);
            watch.Stop();
            for (var i = 0; i < local.Length; i++)
            {
                var l = local[i];
                unit &= MathF.Abs(l.Rotation.Length() - 1f) < 1e-3f && float.IsFinite(l.Translation.X + l.Translation.Y + l.Translation.Z + l.Scale.X + l.Scale.Y + l.Scale.Z);
                if (before != null && last != null)
                {
                    var there = Angle(last[i].Rotation, l.Rotation);
                    var back = Angle(before[i].Rotation, l.Rotation);
                    if (there > 0.35f && back < 0.25f * there && Angle(before[i].Rotation, last[i].Rotation) > 0.35f)
                    {
                        jumps++;
                        jumped = $"{(clip.Bones[i] < body.Names.Length ? body.Names[clip.Bones[i]] : clip.Bones[i])} at frame {f - 1} of {frames}, {there * 57.3f:F0} degrees";
                    }
                }
            }

            (before, last) = (last, local);
            local = new QsTransform[clip.Tracks];
        }

        var micro = watch.Elapsed.TotalMicroseconds / Math.Min(frames, 1200);
        var bones = Limbs.Select(body.IndexOf).ToArray();
        var pose = new ClipPose(clip, tracks, body, bones);
        var stretch = 0f;
        for (var k = 0; k <= 10; k++)
        {
            pose.Move(clip.Duration * k / 10f);
            foreach (var bone in bones)
                stretch = MathF.Max(stretch, MathF.Abs(Length(pose.Local(bone)) / Length(body.Rest[bone]) - 1f));
        }

        pose.Move(0f);
        var start = bones.Select(pose.Place).ToArray();
        pose.Move(clip.Duration);
        var gap = bones.Select((b, i) => Vector3.Distance(pose.Place(b), start[i])).Max();
        return new Proof(unit, jumps, jumped, stretch, gap, micro);
    }

    private static float Length(QsTransform t) => new Vector3(t.Translation.X, t.Translation.Y, t.Translation.Z).Length();

    public static float Angle(Quaternion a, Quaternion b) => 2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(a, b)), 0f, 1f));
}
