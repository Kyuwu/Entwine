using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Entwine.Tests;

/// <summary>
/// Seen in the game (0.18, walking with a companion that "Holds my hand when walking"): "its still trying weird hand
/// holds", "and breaking arms". Side by side both pairs of hands took hold at once, same-side pairs too, holds came and
/// went every second or two, an arm went behind the back or across the body to hold the companion's hand, and elbows
/// bent the wrong way. Kept from coming back: which pairs hold and how often holds come and go (<see cref="PairScan"/>),
/// and what the held arms do (<see cref="ArmScan"/>), at 30, 60 and 144 frames a second.
/// </summary>
internal static class HandInHandTests
{
    private static string N(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    // ---- which pairs, how often ----

    /// <summary> Firm holds of anything but the two hands nearest each other, in seconds, while two do not face each other: none. A moment is allowed for the hand-over as one turns round. </summary>
    private const float OddHeldMost = 0.5f;

    /// <summary> Seconds a firmly held wrist may be behind its own back at most, as one turns right round and the hold lets go. </summary>
    private const float BehindHeldMost = 0.5f;

    /// <summary>
    /// Hands taking hold, a minute, at most: walking a course with turns, stops, a run and turning round on the spot; and
    /// the course of walking, a stop, a run and turns. That one takes hold three times at most: at the start, after a
    /// running turn the companion drifts apart in, and after a quick turn on the spot (six notes, a hand's each, in 28 s).
    /// </summary>
    private const float TurnsTakesMost = 20f, CourseTakesMost = 13f;

    public static void Run(T t)
    {
        Pairs(t);
        Arms(t);
        Walks(t);
        Steering(t);
        FromAbove(t);
    }

    /// <summary>
    /// Seen in the review of 0.19.1's fix: walking hand in hand let go and took hold again on every steering turn of 10 to
    /// 45 degrees, and a companion 1.33 times the user's size lost its hold every 5 to 8 seconds. The scenes of that
    /// review (<see cref="SteerWalks"/>), each held to <see cref="SteerWalks.Checks"/>: walking with ordinary steering
    /// takes hold at most twice a minute after the first time and holds firmly at least 85 percent of the time the two
    /// are beside each other, at 30, 60 and 144 frames a second.
    /// </summary>
    private static void Steering(T t)
    {
        foreach (var (spec, fps) in SteerWalks.Held())
        {
            var r = SteerWalks.Play(spec, fps, 0.2f);
            var checks = SteerWalks.Checks(spec, r).ToList();
            var failed = checks.Where(c => !c.Ok).Select(c => c.What).ToList();
            t.Check(N($"hand in hand, steering: {spec.Name}, {fps:F0} fps: all {checks.Count} checks met{(failed.Count > 0 ? ": not " + string.Join("; not ", failed) : string.Empty)}"), failed.Count == 0);
        }
    }

    /// <summary>
    /// The 0.19 wrist check's companion whose hand comes from above (HoldWristTests: the user 30 cm lower, the companion
    /// x1.15, walk-holding), as far out as the host walks one of these two bodies hand in hand (see HandInHand.BesideFor).
    /// 42 cm beside, as that check has it, the user's arm could only meet the hand folded up at the shoulder, so the hold
    /// stays loose there; out where the host walks it, it holds, palm to palm, and the wrists keep to 0.19's checks.
    /// </summary>
    private static void FromAbove(T t)
    {
        float beside;
        using (var one = ActWristTests.Actor(System.Numerics.Vector3.Zero, 0f, drop: 0.3f))
        using (var two = ActWristTests.Target(new System.Numerics.Vector3(-0.42f, 0f, 0f), 0f, scale: 1.15f))
        {
            var world = new World { HandsEnabled = true };
            var a = world.Add(one, "One");
            var b = world.Add(two, "Two");
            world.Run(1);
            beside = Companions.HandInHand.BesideFor(a, b);
        }

        var spaced = new HoldWristTests.Case("walking hand in hand, a companion from above", () => ActWristTests.Actor(System.Numerics.Vector3.Zero, 0f, drop: 0.3f),
            () => ActWristTests.Target(new System.Numerics.Vector3(-beside, 0f, 0f), 0f, scale: 1.15f), Walk: true);
        foreach (var fps in new[] { 60f, 30f, 144f })
        {
            var r = HoldWristTests.Play(spaced, fps)!;
            var w = r.Worst;
            var seconds = r.Held / fps;
            t.Check(N($"hand in hand, a companion from above, {beside * 100f:F0} cm out as the host walks it, at {fps:F0}: holds ({seconds:F1} s firmly), palm to palm ({r.PalmApart * 100f:F1} cm apart at most, {r.OnForearm * 100f:F1} cm nearer a forearm), wrists as 0.19 checks them ({w.Past:F1} past, {w.Flicks} flicks, step {w.Step:F1} changing by {w.Jolt:F1}, wrung {w.Wring:F0}; {r.Where})"),
                seconds > 2f && r.PalmApart < 0.1f && r.OnForearm <= 0.005f && w.Past <= 0.5f && w.Flicks == 0 && w.Jolt < 10f && w.Step < 18f && w.Wring < HoldWristTests.HeldWringMost);
        }
    }

    // ---- walking hand in hand, steered as the plugin steers a companion ----

    /// <summary>
    /// Every walk of <see cref="HandInHandWalks"/> (circles, stop and go, weaving, steering with flicks of 10 to 45 degrees
    /// at 360 and 720 degrees a second, mouse steering and street corners with the same size and the user's 1.33
    /// companion, sprints, courses with companions and users of other sizes, snap turns, stairs, a companion stuck,
    /// strafing, U-turns, turns on the spot, emotes, odd frame times, three bodies) at 60 frames a second, and every
    /// fourth also at 30 and 144 and with the grab distance doubled, each held to all of
    /// <see cref="HandInHandWalks.Checks"/>: only the near pair, no churn or pumping, steering keeps hold, holding where it
    /// should, elbows and shoulders within what they do, no jumps (letting go too) and held hands that touch.
    /// </summary>
    private static void Walks(T t)
    {
        var specs = HandInHandWalks.Specs();
        for (var i = 0; i < specs.Count; i++)
        {
            var spec = specs[i];
            var runs = new List<(float Fps, float Grab)> { (60f, 0.2f) };
            if (i % 4 == 0 && spec.Jitter == null)
                runs.AddRange([(30f, 0.2f), (144f, 0.2f), (60f, 0.4f)]);
            foreach (var (fps, grab) in runs)
            {
                var r = HandInHandWalks.Play(spec, fps, grab);
                var checks = HandInHandWalks.Checks(spec, r).ToList();
                var failed = checks.Where(c => !c.Ok).Select(c => c.What).ToList();
                t.Check(N($"hand in hand, walks: {spec.Name}, grab {grab:F1}, {fps:F0} fps: all {checks.Count} checks met{(failed.Count > 0 ? ": not " + string.Join("; not ", failed) : string.Empty)}"), failed.Count == 0);
            }
        }
    }

    private static void Pairs(T t)
    {
        var scenes = PairScan.Scenes();
        PairScan.Scene Find(string name) => scenes.First(s => s.Name == name);

        // Side by side, not hand in hand: the near pair only, as ever.
        foreach (var (name, grab) in new[] { ("beside walk, B right 62 cm", 0.2f), ("beside still, B right 45 cm", 0.6f), ("beside walk, B right 45 cm, B behind 20", 0.4f) })
        {
            var r = PairScan.Play(Find(name), 60f, grab);
            t.Check(N($"hand in hand, pairs: {name}, grab {grab:F1}: only the two hands nearest each other hold ({Says(r)})"),
                r.HeldBy[0] > 0.6f * r.Seconds && Odd(r) == 0f && r.BothAtOnce == 0f && r.LetGoNotes == 0);
        }

        // Walking hand in hand: courses with turns, a bigger companion, at three frame rates.
        var runs = new List<(string Name, float Grab, float Fps, float TakesMost)>
        {
            ("hand in hand turns, B left", 0.2f, 60f, TurnsTakesMost),
            ("hand in hand turns, B left", 0.4f, 60f, TurnsTakesMost),
            ("hand in hand turns, B right", 0.4f, 60f, TurnsTakesMost),
            ("hand in hand turns, B left, B x1.33", 0.2f, 60f, TurnsTakesMost),
            ("hand in hand turns, B left, B x1.33", 0.4f, 30f, TurnsTakesMost),
            ("hand in hand turns, B left", 0.4f, 144f, TurnsTakesMost),
            ("hand in hand course, B left, B x1.33", 0.2f, 60f, CourseTakesMost),
            ("hand in hand course, B right", 0.2f, 30f, CourseTakesMost),
            ("hand in hand course, B right, B x1.33", 0.2f, 144f, CourseTakesMost),
        };
        foreach (var (name, grab, fps, most) in runs)
        {
            var r = PairScan.Play(Find(name), fps, grab);
            var takes = r.TakeNotes / (r.Seconds / 60f);
            t.Check(N($"hand in hand, pairs: {name}, grab {grab:F1}, {fps:F0} fps: only the hands beside each other hold, never both pairs, never an arm across the body or behind the back ({Says(r)})"),
                Odd(r) <= OddHeldMost && r.BothAtOnce <= OddHeldMost && r.PairsSwitch == 0 && r.AcrossTime <= BehindHeldMost && r.BehindTime <= BehindHeldMost);
            t.Check(N($"hand in hand, pairs: {name}, grab {grab:F1}, {fps:F0} fps: holds last ({takes:F1} takes a minute, at most {most:F0}; held {r.HeldBy.Sum():F1} of {r.Seconds:F0} s)"),
                takes <= most && r.HeldBy.Sum() > 0.5f * r.Seconds);
        }

        // A bigger companion, arms swinging wide in and out of step. As far out as the host walks one of that size (see
        // HandInHand.BesideFor): one hold, taken once, never let go, and steady: no firm hold shorter than a second, as a
        // hold that eases off and back with every step shows (the 0.19 review: 19 of 20 holds under a second). Closer
        // in, as far apart as two of these shoulders stand, the arms could only meet strained: a steady hold or none, but
        // never one that comes and goes with every step.
        foreach (var (scale, what) in new[] { (1.33f, "walk, B left {0} cm, B x1.33, in step +3.1, swing x1.4"), (1.45f, "walk, B left {0} cm, B x1.45, in step +3.1"), (1.33f, "run, B left {0} cm, B x1.33") })
        {
            var host = N($"beside {string.Format(CultureInfo.InvariantCulture, what, MathF.Round(HandInHandWalks.BesideOf(1f, scale) * 100f))}, hand in hand");
            var near = N($"beside {string.Format(CultureInfo.InvariantCulture, what, MathF.Round(Companions.HandInHand.BesideFor(0.36f, 0.36f * scale) * 100f))}, hand in hand");
            foreach (var grab in new[] { 0.2f, 0.4f })
            {
                var r = PairScan.Play(Find(host), 60f, grab);
                t.Check(N($"hand in hand, pairs: {host}, grab {grab:F1}: one steady hold, never let go ({Says(r)}; {Short(r)} firm holds under 1 s)"),
                    r.Pairs == 1 && r.LetGoNotes == 0 && r.HeldBy[0] > 0.75f * r.Seconds && Odd(r) == 0f && Short(r) == 0);

                var s = PairScan.Play(Find(near), 60f, grab);
                t.Check(N($"hand in hand, pairs: {near}, grab {grab:F1}: a steady hold or none, never one that comes and goes with every step ({Says(s)}; {Short(s)} firm holds under 1 s)"),
                    s.Pairs <= 1 && s.LetGoNotes <= 2 && Odd(s) == 0f && Short(s) <= 1);
            }
        }

        // One a step behind and off to the side: led by the hand with the near hands, not both same-side pairs reaching back.
        var behind = PairScan.Play(Find("B behind 35 cm, 25 cm right, walk"), 60f, 0.4f);
        t.Check(N($"hand in hand, pairs: one a step behind and off to the side holds the near hand only ({Says(behind)})"), Odd(behind) == 0f && behind.BothAtOnce == 0f);

        // Face to face both hands still hold, each the one straight across.
        var facing = PairScan.Play(Find("face to face 45 cm"), 60f, 0.6f);
        t.Check(N($"hand in hand, pairs: face to face, both hands hold, straight across ({Says(facing)})"),
            facing.BothAtOnce > 0.6f * facing.Seconds && facing.Holds.All(h => h.Names is "R-L" or "L-R"));
    }

    /// <summary> Firm holds shorter than a second. </summary>
    private static int Short(PairScan.Result r) => r.Holds.Count(h => h.Length < 1f && h.Start + h.Length < r.Seconds - 0.05f);

    /// <summary> Seconds of firm holds by anything but the near pair. </summary>
    private static float Odd(PairScan.Result r) => r.HeldBy[1] + r.HeldBy[2] + r.HeldBy[3];

    private static string Says(PairScan.Result r)
        => N($"near {r.HeldBy[0]:F1} s, others {Odd(r):F1} s, both at once {r.BothAtOnce:F1} s; {r.TakeNotes} takes, {r.LetGoNotes} lets go; new pairs {r.Pairs}, switching {r.PairsSwitch}, same side {r.PairsSameSide}; across {r.AcrossTime:F1} s, behind {r.BehindTime:F1} s");

    // ---- the arms ----

    /// <summary> The upper arm behind the line of the shoulders, at most, in degrees: as far as a shoulder goes, and the moment it may take to get back there. </summary>
    private const float BehindMost = Entwine.Deform.LinkEngine.UpperBackMost + Entwine.Deform.LinkEngine.UpperBackOver + 1f;

    /// <summary> The same walking hand in hand. </summary>
    private const float WalkBehindMost = Entwine.Deform.LinkEngine.WalkUpperBackMost + Entwine.Deform.LinkEngine.WalkUpperBackOver + 1f;

    /// <summary> How far an elbow moves in a frame at 60 frames a second beyond the animation, at most, in millimetres; and how far round its hinge goes, in degrees (0.19: 30.8 on the companion's walks). </summary>
    private const float ElbowStepMost = 60f, HingeStepMost = 22f;

    /// <summary> Frames with the wrist behind the back, at most, as one turns right round and the hold lets go. </summary>
    private const int BackFramesMost = 30;

    private static void Arms(T t)
    {
        var companions = ArmScenes.Companions();
        var twist = TwistTests.Scenes();
        var runs = new List<(TwistTests.Scene Scene, float Fps, bool Companion)>();
        foreach (var name in new[]
                 {
                     "companion walk, starts on the left, companion size 1.00, grab 0.20, phase 1.5",
                     "companion walk, starts on the right, companion size 1.00, grab 0.20, phase 1.5",
                     "companion walk, starts on the left, companion size 1.33, grab 0.20, phase 1.5",
                     "companion walk, starts on the right, companion size 1.33, grab 0.20, phase 1.5",
                     "companion drifting beside, on the right, size 1.33, grab 0.20, lag 0.45",
                 })
            runs.Add((companions.First(s => s.Name == name), 60f, true));
        runs.Add((companions.First(s => s.Name == "companion walk, starts on the left, companion size 1.33, grab 0.35, phase 3.1"), 30f, true));
        runs.Add((companions.First(s => s.Name == "companion walk, starts on the right, companion size 1.00, grab 0.35, phase 3.1"), 144f, true));
        foreach (var scene in twist.Where(s => s.Name.StartsWith("hold, ", StringComparison.Ordinal) || s.Name.StartsWith("walking side by side", StringComparison.Ordinal)))
            runs.Add((scene, 60f, false));

        foreach (var (scene, fps, companion) in runs)
        {
            var w = ArmScan.Play(scene, fps, companion ? ArmScenes.Companion : null);
            var name = N($"hand in hand, arms: {scene.Name} at {fps:F0} fps");
            t.Check(N($"{name}: no elbow bends the wrong way or folds past what an elbow does ({w.WrongFrames} frames the wrong way, hinge {w.Hinge:F0} degrees at most; {w.Folded} folded, flex {w.Flex:F0} at most)"),
                w.WrongFrames == 0 && w.Folded == 0);
            // Walking hand in hand the shoulder keeps well within what it does (LinkEngine.WalkUpperBackMost); any other
            // hold as far as a shoulder goes (LinkEngine.UpperBackMost). The approved seated left hand in left hand look
            // holds her hand round behind her back, as 0.19 does (70 frames there).
            var most = companion ? WalkBehindMost : BehindMost;
            var backMost = scene.Name.Contains("left hand in left hand", StringComparison.Ordinal) ? int.MaxValue : BackFramesMost;
            t.Check(N($"{name}: the upper arm stays within what a shoulder does ({w.Behind:F0} degrees behind at most, {most:F0} allowed; {w.BehindFrames} frames past {ArmScan.BehindMost:F0}), the wrist out of the back ({w.BackFrames} frames behind it)"),
                w.Behind <= most && (!companion || w.BehindFrames == 0) && w.BackFrames <= backMost);
            t.Check(N($"{name}: no jumps (elbow {w.ElbowStep:F1} mm and hinge {w.HingeStep:F1} degrees a frame as at 60 at most, letting go {w.LetGoStep:F1} mm)"),
                w.ElbowStep <= ElbowStepMost && w.HingeStep <= HingeStepMost);
        }
    }
}
