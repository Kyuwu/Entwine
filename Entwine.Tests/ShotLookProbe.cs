using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Entwine.Anims;
using Entwine.Cum;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> "shots-seen FOLDER [each=N] [out=FILE]": the good shot on the animations for two in the mods on this computer, against a camera behind them: how much of the time where they meet and their heads are to be seen.
/// Reads the mods; writes only what was seen of them into the folder, and to the file the first moment of each, to draw. </summary>
internal static class ShotLookProbe
{
    private const float Wide = 16f / 9f, GameHigh = 45f * MathF.PI / 180f, Step = 1f / 30f;

    private static readonly string[] Drawn = ["j_kosi", "j_sebo_a", "j_sebo_b", "j_sebo_c", "j_kubi", "j_kao", "j_ude_a_l", "j_ude_b_l", "j_te_l", "j_ude_a_r", "j_ude_b_r", "j_te_r", "j_asi_a_l", "j_asi_b_l", "j_asi_d_l", "j_asi_a_r", "j_asi_b_r", "j_asi_d_r"];

    private sealed class Seen
    {
        public int All, Face, Heads, Meet;
        public readonly List<double> Turns = new();
    }

    private static bool In(in Matrix4x4 view, float high, Vector3 at)
    {
        var there = Vector3.Transform(at, view);
        var tall = MathF.Tan(high * 0.5f) * 0.95f;
        return there.Z < -0.1f && MathF.Abs(there.Y) < -there.Z * tall && MathF.Abs(there.X) < -there.Z * tall * Wide;
    }

    /// <summary> How near two stretches come to each other. </summary>
    private static float Gap(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        var least = float.MaxValue;
        for (var k = 0; k <= 12; k++)
        {
            var p = Vector3.Lerp(a, b, k / 12f);
            var way = d - c;
            var on = c + way * Math.Clamp(Vector3.Dot(p - c, way) / MathF.Max(way.LengthSquared(), 1e-6f), 0f, 1f);
            least = MathF.Min(least, Vector3.Distance(p, on));
        }

        return least;
    }

    public static int Run(string folder, string[] args)
    {
        var each = args.FirstOrDefault(a => a.StartsWith("each=")) is { } e ? int.Parse(e[5..]) : 1;
        var file = args.FirstOrDefault(a => a.StartsWith("out="))?[4..];
        using var library = AnimsPlay.Library(folder);
        var (tiles, apart, bad, same) = (0, 0, 0, 0);
        var shots = new List<object>();
        var (outside, usual) = (new Seen(), new Seen());
        foreach (var tile in library.Tiles.Where(t => t.People == 2 && !t.OwnSpots).Where((_, i) => i % each == 0))
        {
            var two = new List<(ClipPose Pose, ClipBody Body, float Long)>();
            var used = new List<string>();
            try
            {
                // Whoever plays the one and the other, as the plugin picks them for a man and a woman, or two of the one or the other.
                var files = new[] { (101, 201), (201, 101), (201, 201), (101, 101) }.Select(races => library.FilesFor(tile, [races.Item1, races.Item2]).Files).FirstOrDefault(found => found.All(one => one != null)) ?? [];
                foreach (var path in files)
                {
                    used.Add(path!);
                    // One reader each: it reads the next file into the same room, and both are played at once.
                    var pap = ClipFile.Read(new ClipReader().Load(path!));
                    var clip = pap.Of(pap.Pap.Entries[Array.FindIndex(pap.Pap.Entries, entry => entry.Face == 0)]);
                    if (AnimsClipWord.Dressed(pap.Pap.ModelId) is { } body && ClipTracks.Open(clip, body) is { } tracks)
                        two.Add((new ClipPose(clip, tracks, body, default), body, clip.Duration));
                }

                // A damaged file only says so where it is read.
                foreach (var one in two)
                    for (var time = 0f; time < one.Long; time += 0.1f)
                        one.Pose.Move(time);
            }
            catch (Exception wrong)
            {
                if (args.Contains("why"))
                    Console.WriteLine($"not read: {wrong.GetType().Name}: {wrong.Message}");
                two.Clear();
            }

            if (two.Count < 2)
            {
                if (args.Contains("why"))
                    Console.WriteLine($"  {two.Count} of its bodies, {tile.Anim.Parts.Count()} parts");
                bad++;
                continue;
            }

            Vector3 Of(int who, string bone) => two[who].Pose.Place(two[who].Body.IndexOf(bone));
            void At(float time)
            {
                foreach (var one in two)
                    one.Pose.Move(one.Long > 0f ? time % one.Long : 0f);
            }

            At(0f);
            if (Drawn.Any(bone => !float.IsFinite((Of(0, bone) + Of(1, bone)).Length())))
            {
                bad++;
                continue;
            }

            if (Vector3.Distance(Of(0, "j_kosi"), Of(1, "j_kosi")) > 1.4f)
            {
                apart++;
                continue;
            }

            if (Drawn.All(bone => Vector3.Distance(Of(0, bone), Of(1, bone)) < 0.05f))
            {
                if (args.Contains("why"))
                    Console.WriteLine($"in one place: {string.Join(" | ", used.Select(Path.GetFileName))} of {tile.Anim.Parts.Count()} parts");
                same++;
                continue;
            }

            tiles++;
            {
                // The shot from outside against the game's own camera behind the one who gives, 2.5 m off.
                var shot = new ShotLook();
                ShotBody[] bodies = [new() { Here = true }, new() { Here = true }];
                var was = Vector3.Zero;
                for (var time = 0f; time < MathF.Min(two.Max(o => o.Long), 12f) + 0.01f; time += Step)
                {
                    At(time);
                    for (var p = 0; p < 2; p++)
                        for (var k = 0; k < ShotBody.Bones.Length; k++)
                            bodies[p].At[k] = Of(p, ShotBody.Bones[k]);
                    var meet = ShotLook.Meets(bodies[0], bodies[1]);
                    shot.Follow(new ShotSight(bodies[0], bodies[1], meet, Vector3.Zero), Step);
                    var view = shot.View();
                    var centre = (Of(0, "j_kosi") + Of(1, "j_kosi")) * 0.5f;
                    var behind = centre - Vector3.UnitZ * 2.4f + Vector3.UnitY * 0.7f;
                    foreach (var (v, from, of) in new[] { (view, shot.From, outside), (Matrix4x4.CreateLookAt(behind, centre, Vector3.UnitY), behind, usual) })
                    {
                        of.All++;
                        of.Meet += In(v, GameHigh, meet) && Open(from, meet) ? 1 : 0;
                        of.Heads += In(v, GameHigh, Of(0, "j_kao")) && In(v, GameHigh, Of(1, "j_kao")) ? 1 : 0;
                        of.Face += In(v, GameHigh, Of(0, "j_kao")) && Open(from, Of(0, "j_kao")) || In(v, GameHigh, Of(1, "j_kao")) && Open(from, Of(1, "j_kao")) ? 1 : 0;
                    }

                    var way = new Vector3(-view.M13, -view.M23, -view.M33);
                    if (time > 0f)
                        outside.Turns.Add(MathF.Acos(Math.Clamp(Vector3.Dot(way, was), -1f, 1f)) * 57.3f / Step);
                    was = way;
                    if (file != null && time == 0f)
                    {
                        float[] Flat(Matrix4x4 m) => [m.M11, m.M12, m.M13, m.M21, m.M22, m.M23, m.M31, m.M32, m.M33, m.M41, m.M42, m.M43];
                        shots.Add(new { name = tiles, who = -1, old = Flat(Matrix4x4.CreateLookAt(behind, centre, Vector3.UnitY)), now = Flat(view), meet = new[] { meet.X, meet.Y, meet.Z }, bones = Enumerable.Range(0, 2).Select(p => Drawn.Select(b => Of(p, b)).Select(x => new[] { x.X, x.Y, x.Z }).ToArray()).ToArray() });
                    }

                    bool Open(Vector3 from, Vector3 to)
                    {
                        to = Vector3.Lerp(from, to, 1f - 0.14f / Vector3.Distance(from, to));
                        return bodies.All(body => ShotBody.Limbs.All(limb => Gap(from, to, body.At[limb.From], body.At[limb.To]) > limb.Thick));
                    }
                }
            }
        }

        Shots();
        Console.WriteLine($"{tiles} animations for two ({apart} left out as far apart, {bad} not read, {same} with both in one place)");
        if (file != null)
            File.WriteAllText(file, JsonSerializer.Serialize(shots));
        void Shots()
        {
            foreach (var (word, s) in new[] { ("the game's camera behind them", usual), ("the shot from outside", outside) })
                Console.WriteLine($"{word}: where they meet is seen, with nothing before it, {100f * s.Meet / s.All:F0} %, a face or the back of a head {100f * s.Face / s.All:F0} %, both heads in the picture {100f * s.Heads / s.All:F0} %"
                    + (s.Turns.Count > 0 ? $"; it turns {AnimsClipWord.Mid(s.Turns):F1} degrees a second in the middle, {AnimsClipWord.At(s.Turns, 0.95):F0} at 95 in 100, {s.Turns.Max():F0} most" : string.Empty));
        }

        return 0;
    }
}
