using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Companions;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// The scenes of the arm scan beyond the twist scan's: walking with a companion that has "Holds my hand when walking",
/// steered as the plugin steers it (Steering.FollowBeside to HandInHand.Spot), both hands of both free; holds that
/// start and stop as it drifts beside the user; and the companion standing all round the user, to see which pairs the
/// engine takes (the far and same-side pairs of the 0.18 log) and what the arms do in them.
/// </summary>
internal static class ArmScenes
{
    private const float Rad = MathF.PI / 180f;

    private static string N(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    private static Vector3 Around(float degrees, float distance) => new Vector3(MathF.Sin(degrees * Rad), 0f, MathF.Cos(degrees * Rad)) * distance;

    /// <summary> A walking arm, as the twist scan swings it, scaled by how fast the body goes. </summary>
    private static (float, float, float, float, float) Swing(float s, float phase, float share)
    {
        var swing = MathF.Sin(s * 6.5f + phase);
        return (28f * swing * share, 4f * share, (12f + 10f * swing) * share, 12f * swing * share, 0f);
    }

    private static void Pose(TwistTests.Stage stage, FakeCharacter body, string side, (float Raise, float Outward, float Bend, float Roll, float Flex) p)
        => stage.Arm(body, side).Pose(p.Raise, p.Outward, p.Bend, p.Roll, p.Flex);

    /// <summary> The second body as a companion walking hand in hand with the first, the user; both hands of both free. </summary>
    public static void Companion(TwistTests.Stage stage)
    {
        stage.A.IsLocal = true;
        stage.B.Kin = Kin.Pair;
        stage.B.HandInHand = true;
    }

    /// <summary> One leg of the user's walk: from this time on, this speed and this way to face (degrees, the game's: 0 looks along +Z). </summary>
    private readonly record struct Leg(float From, float Speed, float Yaw);

    /// <summary> The user walks, turns while walking, stops, turns round on the spot, walks back, turns the other way. </summary>
    private static readonly Leg[] Walk =
    [
        new(0f, 0f, 0f), new(1f, 2.4f, 0f), new(5f, 2.4f, 90f), new(9f, 0f, 90f), new(10.5f, 0f, 270f), new(12f, 2.4f, 270f), new(16f, 0f, 270f),
        new(18.5f, 2.4f, 180f), new(22.5f, 2.4f, 270f), new(25f, 0f, 270f), new(27f, 6f, 270f), new(30f, 0f, 270f), new(31.5f, 2.4f, 90f), new(35f, 0f, 90f),
    ];

    /// <summary> The companion's whole walk, steered as the plugin does, starting on the user's left or right. </summary>
    private static TwistTests.Scene Walking(bool startRight, float scaleB, float grab, float phase)
    {
        var steer = new Steering();
        var heading = new Heading();
        var user = Vector3.Zero;
        var (speed, yaw) = (0f, 0f);
        bool? side = startRight;
        var beside = HandInHandWalks.BesideOf(1f, scaleB);
        var name = N($"companion walk, starts on the {(startRight ? "right" : "left")}, companion size {scaleB:F2}, grab {grab:F2}, phase {phase:F1}");
        return new TwistTests.Scene(name, "both", "both", HandInHand.Spot(Vector3.Zero, 0f, startRight, beside), 0f, 0f, 37f, (stage, s) =>
        {
            var dt = 1f / stage.Fps;
            if (s <= 0f)
            {
                (user, speed, yaw) = (Vector3.Zero, 0f, 0f);
                side = startRight;
                heading.Reset();
                steer.Place(HandInHand.Spot(user, 0f, startRight, beside), 0f);
            }

            var leg = Walk.Last(l => l.From <= s);
            speed += Math.Clamp(leg.Speed - speed, -8f * dt, 8f * dt);
            var turn = TwistMeter.Wrapped(leg.Yaw - yaw);
            yaw += Math.Clamp(turn, -360f * dt, 360f * dt);
            user += new Vector3(MathF.Sin(yaw * Rad), 0f, MathF.Cos(yaw * Rad)) * (speed * dt);
            heading.Update(user, yaw * Rad, dt);
            side = HandInHand.Side(true, true, side, HandInHand.OnRight(user, heading.Angle, steer.Position));
            stage.B.HandInHandSide = stage.B.HandInHand ? (side ?? startRight) ? 1 : -1 : 0;
            steer.FollowBeside(HandInHand.Spot(user, heading.Angle, side ?? startRight, HandInHandWalks.BesideOf(stage.A, stage.B, beside)), user, heading.Angle, dt, heading.Speed);

            stage.One.Place(user, yaw, 1f);
            stage.Two.Place(steer.Position, steer.Facing / Rad, scaleB);
            var shareA = Math.Clamp(speed / Steering.WalkSpeed, 0f, 1.4f);
            var shareB = Math.Clamp(steer.Speed / Steering.WalkSpeed, 0f, 1.4f);
            foreach (var arm in new[] { "r", "l" })
            {
                Pose(stage, stage.One, arm, Swing(s, arm == "r" ? 0f : MathF.PI, shareA));
                Pose(stage, stage.Two, arm, Swing(s * 1.07f, phase + (arm == "r" ? 0f : MathF.PI), shareB));
            }
        }) { ScaleB = scaleB, Grab = grab };
    }

    /// <summary> The user walks straight on; the companion drifts in and out beside the hand, so holds start and stop. </summary>
    private static TwistTests.Scene Drifting(bool right, float scaleB, float grab, float lag)
    {
        var beside = HandInHandWalks.BesideOf(1f, scaleB);
        var name = N($"companion drifting beside, on the {(right ? "right" : "left")}, size {scaleB:F2}, grab {grab:F2}, lag {lag:F2}");
        return new TwistTests.Scene(name, "both", "both", HandInHand.Spot(Vector3.Zero, 0f, right, beside), 0f, 0f, 20f, (stage, s) =>
        {
            var z = 2.4f * MathF.Max(0f, s - 1f);
            var user = new Vector3(0f, 0f, z);
            var spot = HandInHand.Spot(user, 0f, right, beside + 0.14f * MathF.Sin(s * 2.9f));
            spot.Z += lag * MathF.Sin(s * 2.0f + 0.5f) + 0.05f * MathF.Sin(s * 7f);
            stage.One.Place(user, 0f, 1f);
            stage.Two.Place(spot, 10f * MathF.Sin(s * 1.3f), scaleB);
            var share = DeformMath.SmoothStep(1f, 1.5f, s);
            foreach (var arm in new[] { "r", "l" })
            {
                Pose(stage, stage.One, arm, Swing(s, arm == "r" ? 0f : MathF.PI, share));
                Pose(stage, stage.Two, arm, Swing(s * 1.07f, 1.5f + (arm == "r" ? 0f : MathF.PI), share));
            }
        }) { ScaleB = scaleB, Grab = grab };
    }

    /// <summary> The companion standing at one place round the user, facing one way, swaying; both hands of both free. </summary>
    private static TwistTests.Scene Standing(float angle, float radius, string facing, float scaleB, float grab)
    {
        var at = Around(angle, radius);
        var yaw = facing switch { "user" => angle + 180f, "away" => angle, _ => 0f };
        var name = N($"companion standing at {angle:F0} deg {radius * 100f:F0} cm, facing {facing}, size {scaleB:F2}, grab {grab:F2}");
        return new TwistTests.Scene(name, "both", "both", at, yaw, 0f, 6f, (stage, s) =>
        {
            foreach (var arm in new[] { "r", "l" })
            {
                stage.Arm(stage.One, arm).Pose(3f * MathF.Sin(s * 1.3f), 2f + 2f * MathF.Sin(s * 0.9f), 6f + 4f * MathF.Sin(s * 1.1f + 1f), 5f * MathF.Sin(s * 0.7f), 3f * MathF.Sin(s * 1.9f));
                stage.Arm(stage.Two, arm).Pose(3f * MathF.Sin(s * 1.1f + 2f), 2f + 2f * MathF.Sin(s * 0.8f + 1f), 6f + 4f * MathF.Sin(s * 1.4f), 5f * MathF.Sin(s * 0.6f + 2f), 3f * MathF.Sin(s * 1.7f));
            }

            stage.Two.Place(at + new Vector3(0.015f * MathF.Sin(s * 1.9f), 0f, 0.012f * MathF.Sin(s * 1.1f)), yaw + 4f * MathF.Sin(s * 0.8f), scaleB);
        }) { ScaleB = scaleB, Grab = grab };
    }

    public static List<TwistTests.Scene> Companions()
    {
        var scenes = new List<TwistTests.Scene>();
        foreach (var right in new[] { false, true })
        {
            foreach (var scale in new[] { 1f, 1.33f })
            {
                foreach (var grab in new[] { 0.2f, 0.35f })
                {
                    scenes.Add(Walking(right, scale, grab, 1.5f));
                    scenes.Add(Walking(right, scale, grab, 3.1f));
                    scenes.Add(Drifting(right, scale, grab, 0.25f));
                    scenes.Add(Drifting(right, scale, grab, 0.45f));
                }
            }
        }

        return scenes;
    }

    public static List<TwistTests.Scene> Around()
    {
        var scenes = new List<TwistTests.Scene>();
        foreach (var scale in new[] { 1f, 1.33f })
        {
            foreach (var radius in new[] { 0.45f, 0.62f })
            {
                for (var angle = 0f; angle < 360f; angle += 30f)
                {
                    foreach (var facing in new[] { "same", "user", "away" })
                        scenes.Add(Standing(angle, radius, facing, scale, 0.2f));
                }
            }
        }

        return scenes;
    }

    // ---- the probe ----

    /// <summary>
    /// "arms pairs": the companion's walking and drifting scenes split by which pair holds: the pair beside each other
    /// (the user's hand on the companion's side and the companion's hand on the user's side), and every other pair (the
    /// far pair, same-side pairs). What the arms do in each.
    /// </summary>
    public static void PairSplit()
    {
        var totals = new Dictionary<string, (int Frames, int Wrong, int WrongBent, int Behind, int Back, int Forward, float Hinge, float BehindMost, float BackMost, float Step)>();
        foreach (var scene in Companions())
        {
            var left = scene.Name.Contains("on the left", StringComparison.Ordinal);
            bool Beside(ArmMeter m, ArmMeter.Frame f)
                => left ? (m.Label == "1l" && f.Partner == "Two Right hand") || (m.Label == "2r" && f.Partner == "One Left hand")
                        : (m.Label == "1r" && f.Partner == "Two Left hand") || (m.Label == "2l" && f.Partner == "One Right hand");
            foreach (var (what, filter) in new (string, Func<ArmMeter, ArmMeter.Frame, bool>)[] { ("beside pair", Beside), ("other pairs", (m, f) => !Beside(m, f)) })
            {
                var w = ArmScan.Play(scene, 60f, Companion, null, filter);
                var key = (scene.Name.StartsWith("companion walk", StringComparison.Ordinal) ? "walk" : "drifting") + ", " + what;
                totals.TryGetValue(key, out var t);
                totals[key] = (t.Frames + w.Frames, t.Wrong + w.WrongFrames, t.WrongBent + w.WrongBent, t.Behind + w.BehindFrames, t.Back + w.BackFrames, t.Forward + w.FrontFrames,
                    MathF.Max(t.Hinge, w.Hinge), MathF.Max(t.BehindMost, w.Behind), MathF.Max(t.BackMost, w.WristBack), MathF.Max(t.Step, w.ElbowStep));
            }
        }

        foreach (var (key, t) in totals)
            Console.WriteLine(N($"{key}: frames with a share {t.Frames}; wrong-way elbow {t.Wrong} fr ({t.WrongBent} bent past 30), hinge most {t.Hinge:F0}; upper arm past {ArmScan.BehindMost:F0} behind {t.Behind} fr (most {t.BehindMost:F0}); wrist behind the back {t.Back} fr (most {t.BackMost * 100f:F1} cm); elbow forward {t.Forward} fr; elbow step most {t.Step:F1} mm/fr"));
    }

    /// <summary>
    /// "arms [word] [out=FILE]": every scene of the twist scan (holds, acts, placed hands), the companion's walking and
    /// drifting ones and the companion standing round the user, each arm measured; the worst per scene, and per kind.
    /// </summary>
    public static void Probe(string? only, string? file, bool trace)
    {
        var writer = file != null ? new StreamWriter(file) : null;
        void Say(string line)
        {
            Console.WriteLine(line);
            writer?.WriteLine(line);
        }

        var groups = new List<(string Group, TwistTests.Scene Scene, bool Companion)>();
        foreach (var scene in TwistTests.Scenes())
            groups.Add((TwistTests.Kinds.FirstOrDefault(k => scene.Name.StartsWith(k, StringComparison.Ordinal))?.TrimEnd(',', ' ') ?? "other", scene, false));
        foreach (var scene in Companions())
            groups.Add((scene.Name.StartsWith("companion walk", StringComparison.Ordinal) ? "companion walk" : "companion drifting", scene, true));
        foreach (var scene in Around())
            groups.Add(("companion standing round", scene, true));

        var byGroup = new Dictionary<string, List<ArmScan.Worst>>();
        foreach (var (group, scene, companion) in groups)
        {
            if (only != null && !scene.Name.Contains(only, StringComparison.OrdinalIgnoreCase) && !group.Contains(only, StringComparison.OrdinalIgnoreCase))
                continue;

            var traceLines = new List<string>();
            var worst = ArmScan.Play(scene, 60f, companion ? ArmScenes.Companion : null, trace ? (stage, k, meters) => traceLines.Add(TraceLine(k, meters)) : null);
            if (!byGroup.TryGetValue(group, out var list))
                byGroup[group] = list = new List<ArmScan.Worst>();
            list.Add(worst);
            if (only != null || worst.Wrong || worst.Hinge > ArmScan.Sideways || worst.ElbowStep > 15f)
                Say(ArmScan.Line(worst));
            foreach (var note in worst.Notes.Where(n => n.Contains("hand\" takes") || n.Contains("hand\" lets go")).Take(only != null ? 80 : 0))
                Say("      NOTE " + note);
            foreach (var line in traceLines)
                Say(line);
        }

        Say(string.Empty);
        Say("---- worst per kind (frames with a hold's share) ----");
        foreach (var (group, list) in byGroup)
        {
            var wrongScenes = list.Count(w => w.WrongFrames > 0);
            var foldedScenes = list.Count(w => w.Folded > 0);
            var behindScenes = list.Count(w => w.BehindFrames > 0);
            var backScenes = list.Count(w => w.BackFrames > 0);
            var acrossScenes = list.Count(w => w.AcrossFrames > 0);
            float Max(Func<ArmScan.Worst, float> f) => list.Count == 0 ? 0f : list.Max(f);
            Say(N($"{group}: {list.Count} scenes; wrong-way elbow in {wrongScenes} ({list.Sum(w => w.WrongFrames)} fr, {list.Sum(w => w.WrongBent)} bent past 30 in {list.Count(w => w.WrongBent > 0)} scenes), folded in {foldedScenes}, upper arm past {ArmScan.BehindMost:F0} deg behind in {behindScenes}, wrist behind the back in {backScenes}, wrist past the middle in {acrossScenes}"));
            Say(N($"      most: hinge {Max(w => w.Hinge):F0} deg, flex {Max(w => w.Flex):F0}, behind {Max(w => w.Behind):F0} (beyond {Max(w => w.BehindBeyond):F0}), behind+in {Max(w => w.BehindIn):F0}, wrist back {Max(w => w.WristBack) * 100f:F1} cm, inward {Max(w => w.WristAcross):F2}, upper roll {Max(w => w.UpperRoll):F0}, forearm roll {Max(w => w.ForearmRoll):F0} (at 120: {list.Sum(w => w.ForearmAtLimit)} fr), elbow up {Max(w => w.ElbowUp):F2}"));
            Say(N($"      jumps: elbow {Max(w => w.ElbowStep):F1} mm/fr, flex {Max(w => w.FlexStep):F1}, hinge {Max(w => w.HingeStep):F1} deg/fr, hinge travel {Max(w => w.HingeTravel):F0}/s; letting go: hinge {Max(w => w.LetGoHinge):F0}, wrong {list.Sum(w => w.LetGoWrong)} fr, elbow {Max(w => w.LetGoStep):F1} mm/fr, flex {Max(w => w.LetGoFlexStep):F1}, hinge {Max(w => w.LetGoHingeStep):F1}"));
            Say(N($"      holds: takes {list.Sum(w => w.Takes)}, same-side {list.Sum(w => w.SameSide)}, lets go {list.Sum(w => w.LetGos)}, too far {list.Sum(w => w.TooFar)}"));
            Say(N($"      shown: elbow forward {list.Sum(w => w.FrontFrames)} fr, up {list.Sum(w => w.UpFrames)} fr; inside the torso: wrist {list.Sum(w => w.WristInBody)} fr ({list.Sum(w => w.LetGoWristInBody)} letting go; on an arc round the shoulder instead: {list.Sum(w => w.LetGoArcInBody)} of {list.Sum(w => w.LetGoMeasured)} let-go frames measured), elbow {list.Sum(w => w.ElbowInBody)} fr; frames with a share {list.Sum(w => w.Frames)}"));
            for (var r = 0; r < ArmMeter.Rules.Length; r++)
                Say(N($"      what-if {r} ({ArmMeter.Rules[r]}): wrong {list.Sum(w => w.AltWrong[r])} fr ({list.Sum(w => w.AltWrongBent[r])} bent, in {list.Count(w => w.AltWrongBent[r] > 0)} scenes), sideways {list.Sum(w => w.AltSideways[r])}, hinge most {Max(w => w.AltHinge[r]):F0}, elbow forward {list.Sum(w => w.AltFront[r])}, up {list.Sum(w => w.AltUp[r])} (of them with the arm behind {list.Sum(w => w.AltUpBehind[r])}), elbow step {Max(w => w.AltStep[r]):F1} mm/fr, hinge step {Max(w => w.AltHingeStep[r]):F1} deg/fr, elbow in the torso {list.Sum(w => w.AltElbowInBody[r])} fr"));
        }

        writer?.Dispose();
    }

    private static string TraceLine(int k, List<ArmMeter> meters)
    {
        var line = new System.Text.StringBuilder(N($"   {k,5}"));
        foreach (var m in meters)
        {
            var f = m.Frames[^1];
            if (f.Weight <= 0.0f)
                continue;
            line.Append(N($" | {m.Label} w {f.Weight:F2} flex {f.Flex,4:F0}/{f.FlexAnim,3:F0} hinge {f.Hinge,5:F0} behind {f.Behind,4:F0}/{f.BehindAnim,3:F0} across {f.Across,4:F0} elev {f.Elevation,4:F0} wrist b {f.WristBehind * 100f,5:F1} in {f.WristInward,5:F2} elbow up {f.ElbowUp,5:F2} fr {f.ElbowFront,5:F2} roll {f.UpperRoll,5:F0} -> {f.Partner}"));
        }

        return line.ToString();
    }
}
