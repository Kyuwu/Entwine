using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> Where between the legs a hand is asked to hold: at the middle of the place, as a plain press lands; brought well above the real clitoris, where the fingers
    /// rub; or well below it, where two fingers go in. </summary>
    internal enum SoloAsk
    {
        Middle,
        High,
        Low,
    }

    /// <summary> How far over and under the clitoris the high and the low hold are asked for, in metres on a body of usual size. </summary>
    private const float SoloAbove = 0.03f;

    /// <summary> What came of one hand of a saved real body at one of its own private places, in a round alone. Fingers: what the fingers did between the legs, in words;
    /// Notes: what the engine itself said of them, where the try failed. </summary>
    internal sealed record SoloPlayed(string What, bool Penis, bool Held, string Why, float Reach, float Off, float Near, float Stroke, float Fastest, float Slowest, float Jump, float Lean, float Lost,
        SoloAsk At = SoloAsk.Middle, float Middle = float.NaN, string Fingers = "", string Notes = "");

    /// <summary> What the fingers of a hand between the legs did from the second second on. Heights in centimetres over the clitoris on a body of usual size; times in seconds. </summary>
    private sealed class FingersSeen
    {
        public float Low = float.MaxValue, High = float.MinValue, First = float.NaN;
        public float InLeast = float.MaxValue, InMost, Locked, Played, NotPlayed, Depth, Miss, Short, Steep = -1f, Felt = float.MaxValue;

        /// <summary> How far the shown hand is turned from how it was asked to lie, in degrees at the most: its palm's facing and the way its fingers point. </summary>
        public float PalmOff, FingersOff;

        /// <summary> Frame by frame: how far the tips are off, how far the fingers point from how they were asked, and how the wrist is bent against the forearm, as asked and
        /// as shown: toward the palm and to a side, in degrees. </summary>
        public readonly List<float> Misses = [], Offs = [], FlexAsked = [], SideAsked = [], FlexShown = [], SideShown = [], Slants = [];

        /// <summary> How the arm lies on the last frame, in the body's own terms (to its left, up, ahead): the upper arm, the forearm, and the way the fingers point as asked and as shown. </summary>
        public string Arm = string.Empty;
        public float Fingers, Rests, None;

        /// <summary> The fingers' own clock and the stage's, at three, five, seven and nine seconds. </summary>
        public readonly (float Own, float Stage)[] Clock = new (float, float)[4];

        /// <summary> How far the fingertips went over the body, and for how long: at the usual pace, at twice that, and nearly still. </summary>
        public readonly float[] Went = new float[3], For = new float[3];
    }

    /// <summary> Every saved real body with each hand at its own penis and between its own legs, in the animation it was saved in, at sizes and frame rates drawn by lot.
    /// Between the legs three holds: where a plain press lands, one brought above the clitoris and one brought below it. </summary>
    internal static List<SoloPlayed> PlaySolo(string[] scenes, int seed, int each, bool? lean = null)
    {
        var played = new List<SoloPlayed>();
        foreach (var folder in scenes)
        {
            var scene = ReadScene(folder);
            var random = new Random(seed);
            for (var who = 0; who < scene.Bodies.Count; who++)
            {
                for (var n = 0; n < each; n++)
                {
                    foreach (var right in new[] { true, false })
                    {
                        if (SoloOnce(scene, folder, who, right, true, SoloAsk.Middle, random, lean) is { } stroked)
                            played.Add(stroked);
                        foreach (var at in new[] { SoloAsk.Middle, SoloAsk.High, SoloAsk.Low })
                        {
                            if (SoloOnce(scene, folder, who, right, false, at, random, lean) is { } one)
                                played.Add(one);
                        }
                    }
                }
            }
        }

        return played;
    }

    private static SoloPlayed? SoloOnce(SavedScene scene, string folder, int who, bool right, bool penis, SoloAsk at, Random random, bool? lean)
    {
        var (plugs, sockets) = (scene.Bodies[who].Setup.Plugs, scene.Bodies[who].Setup.Sockets);
        using var stage = new SavedStage(scene, who, random);
        var me = stage.Me;
        (me.Setup.Plugs, me.Setup.Sockets) = (plugs, sockets);
        if (lean is { } leans)
            me.Setup.LeanOver = leans;
        var engine = stage.World.Engine;
        engine.AllowAdult = engine.AllowSelfActs = engine.SelfPaced = me.OwnPlaces = true;
        for (var k = 0; k < 20; k++)
            stage.Step([]);
        var spot = me.Spots.Find(s => s.Found && (penis ? s.IsShaft : s.Setup.Template == PartTemplates.Crotch));
        (scene.Bodies[who].Setup.Plugs, scene.Bodies[who].Setup.Sockets) = (plugs, sockets);
        var hand = me.Hands.Find(h => h.Standard && h.IsRight == right);
        if (spot == null || hand == null)
            return null;

        // Between the legs of a body with its penis out there is no place for fingers.
        if (!penis && me.Spots.Exists(s => s.Found && s.IsShaft && LinkEngine.GivesAlone(me, false)))
            return null;

        var how = penis ? "penis" : at switch { SoloAsk.High => "pussy held high", SoloAsk.Low => "pussy held low", _ => "pussy" };
        var what = $"{Path.GetFileName(folder)[9..]} {stage.Body.Label[..Math.Min(5, stage.Body.Label.Length)]} x{stage.Size:F2} at {(stage.Pace > 0f ? $"{stage.Pace:F0} fps" : "uneven")}, {(right ? "right" : "left")} hand, {how}, leans {me.Setup.LeanOver}";
        var reach = Vector3.Distance(hand.ShoulderPlain, spot.WorldPos) / hand.ReachWorld;
        var ask = new ActAsk { Serial = ++soloSerial, Kind = ActKind.Hold, Target = me, Spot = spot, Strength = 1f };
        hand.Asked = ask;
        var (off, jump, fastest, slowest, low, high, leanMost, lost) = (float.MinValue, 0f, 0f, 0f, float.MaxValue, float.MinValue, 0f, 0f);
        var near = float.MaxValue;
        var (last, lastSpeed) = (Vector3.Zero, 0f);
        var clock = 0f;

        // Between the legs: the opening the fingers play at, the clitoris they rub, and what they were seen to do.
        var opening = penis ? null : me.Sockets.Find(s => s.Found && s.Setup.Enabled && s.Setup.Template == PartTemplates.Vagina);

        // A body with no vagina that is on and found has nothing there for fingers to play at: the hand rests, and there is no higher or lower to hold it.
        if (!penis && opening == null && at != SoloAsk.Middle)
        {
            hand.Asked = null;
            return null;
        }

        var wanted = at switch { SoloAsk.High => SoloAbove, SoloAsk.Low => -SoloAbove, _ => float.NaN };
        var seen = new FingersSeen();
        var (tipWas, tipKnown, marks) = (Vector3.Zero, false, 0);
        var hasClitoris = stage.Body.Skeletons.Any(skeleton => Array.IndexOf(skeleton.Names, "iv_kuritto") >= 0);
        var trace = new List<string>();
        var whyNone = string.Empty;
        Vector3 Clitoris(PoseEditor editor) => hasClitoris ? stage.Fake.Now("iv_kuritto").Pos : opening != null ? editor.ToModel(opening.WorldPos) : Vector3.Zero;

        while (clock < 9f)
        {
            // Two seconds to get there, then the usual pace, twice that, and nearly still.
            me.Tempo = clock < 5f ? 1f : clock < 7f ? 2f : 0.25f;
            var dt = stage.Step([ask]);
            clock += dt;
            var root = stage.Fake.WorldNow("j_kosi");
            var grip = hand.ShownGripWorld - root;
            var speed = clock > dt * 1.5f ? Vector3.Distance(grip, last) / dt : 0f;
            (last, lastSpeed) = (grip, speed);
            leanMost = MathF.Max(leanMost, me.Lean.Length() * 57.3f);

            // Frame by frame, for a try that fails: what the hold and its fingers were at.
            if (!penis && hand.Act is { } running)
            {
                var by = LinkEngine.AcrossBy(hand, running.Point);

                // The same against the line of the back itself, which a shoulder held higher than the other does not tilt.
                var spineWise = string.Empty;
                if (me.HasLeanPivot && me.Hands.Find(h => h.Standard && h.IsRight != right) is { } otherHand && Vector3.Distance(hand.ShoulderWorld, otherHand.ShoulderWorld) > 1e-4f)
                {
                    var middle = 0.5f * (hand.ShoulderWorld + otherHand.ShoulderWorld);
                    var (across, spine) = (Vector3.Normalize(hand.ShoulderWorld - otherHand.ShoulderWorld), Vector3.Normalize(middle - me.LeanPivot));
                    var sideways = across - spine * Vector3.Dot(across, spine);
                    if (sideways.LengthSquared() > 1e-8f)
                        spineWise = FormattableString.Invariant($" [by the back's line: own side {Vector3.Dot(running.Point - middle, Vector3.Normalize(sideways)) / stage.Size * 100f:F1} cm at size 1, {Vector3.Dot(middle - running.Point, spine) / stage.Size * 100f:F0} cm down, shoulders tilted {MathF.Asin(Math.Clamp(Vector3.Dot(across, spine), -1f, 1f)) * 57.3f:F1} deg; by the shoulders' line {(by?.Lateral ?? float.NaN) / stage.Size * 100f:F1}]");
                }
                trace.Add(FormattableString.Invariant($"{clock:F2}s {running.Phase}{(running.Fingering ? " fingers" : string.Empty)}{(running.FingerLocked ? " in" : string.Empty)} in {running.FingerIn:F2} held {running.FingerHeld / stage.Size * 100f:F1} turned {(float.IsFinite(running.FingerSlant) ? running.FingerSlant * 57.3f : float.NaN):F0} ")
                          + FormattableString.Invariant($"across {(by?.Sine ?? float.NaN):F2} (own side {(by?.Lateral ?? float.NaN) * 100f:F1} cm, ahead {(by?.Forward ?? float.NaN) * 100f:F1} cm) away {Vector3.Distance(hand.ShoulderPlain, running.Point) / hand.ReachWorld:F2} out {running.OutFor:F2}s gap {hand.Gap * 100f:F1} short {hand.Shortfall * 100f:F1} on {ask.On.Y * 100f:F1}") + spineWise);
            }
            else if (!penis && clock < 2.5f)
            {
                trace.Add(FormattableString.Invariant($"{clock:F2}s no act ({hand.Refused ?? "-"})"));
            }

            // Why no fingers play, where none do: by the engine's own rules.
            if (!penis && whyNone.Length == 0 && clock > 2f && hand.Act is { Phase: ActPhase.Held, Fingering: false } && me.Editor is { } own)
            {
                var none = opening == null ? "no vagina that is on and found" : LinkEngine.PenisShown(me) ? "its penis is shown" : string.Empty;
                if (opening is { HasIntoBody: true })
                {
                    var (into, clit) = (Vector3.Normalize(opening.WorldIntoBody), own.ToWorld(Clitoris(own)));
                    var back = opening.WorldPos - clit;
                    back -= into * Vector3.Dot(back, into);
                    var comes = clit - hand.ShoulderWorld;
                    var arm = back.LengthSquared() > 1e-10f ? MathF.Atan2(-Vector3.Dot(comes, into), Vector3.Dot(comes, Vector3.Normalize(back))) * 57.3f : float.NaN;
                    none += FormattableString.Invariant($"{(none.Length > 0 ? "; " : string.Empty)}the arm comes at {(arm < -90f ? arm + 360f : arm):F0} deg (fingers play from 30 to 115)");
                }

                whyNone = none.Length > 0 ? none : "nothing found against it";
            }

            if (!penis && hand.Act is { Fingering: true, FingerMouth: false } begun)
            {
                // Where a plain press at the middle of the place lands, by the engine's own measure: how high over the clitoris.
                if (!float.IsFinite(seen.First))
                    seen.First = begun.FingerHeld / stage.Size * 100f;

                // In the first second and a half the hold is brought as far over or under the real clitoris as asked, again by the engine's own measure.
                if (float.IsFinite(wanted) && clock < 1.5f && opening is { HasIntoBody: true })
                {
                    LinkEngine.SkinFrame(spot, out _, out var along);
                    var per = Vector3.Dot(along, Vector3.Normalize(opening.WorldIntoBody));
                    if (MathF.Abs(per) > 0.2f)
                        ask.On = new Vector2(0f, Math.Clamp(ask.On.Y + (wanted * stage.Size - begun.FingerHeld) / per, -LinkEngine.OnMost, LinkEngine.OnMost));
                }
            }

            if (clock < 2f)
                continue;

            if (hand.Act is not { Phase: ActPhase.Held } act)
            {
                lost += dt;
                tipKnown = false;
                continue;
            }

            if (penis)
            {
                // What the eye sees: how far the shown palm is from the skin it goes along.
                var line = LinkEngine.ShaftAt(act.Spot, LinkEngine.ShaftNearest(act.Spot, hand.ShownGripWorld));
                var clear = Vector3.Distance(line.At, hand.ShownGripWorld) - line.Radius;
                off = MathF.Max(off, clear);
                near = MathF.Min(near, clear);
            }
            else
            {
                off = MathF.Max(off, hand.Gap);
                var plays = act is { Fingering: true, FingerMouth: false };
                (seen.Played, seen.NotPlayed) = (seen.Played + (plays ? dt : 0f), seen.NotPlayed + (plays ? 0f : dt));
                switch (LinkEngine.SoloBy(me, me).Does)
                {
                    case SoloHand.Fingers: seen.Fingers += dt; break;
                    case SoloHand.Rests: seen.Rests += dt; break;
                    default: seen.None += dt; break;
                }

                if (plays && me.Editor is { } editor)
                {
                    var height = act.FingerHeld / stage.Size * 100f;
                    (seen.Low, seen.High) = (MathF.Min(seen.Low, height), MathF.Max(seen.High, height));
                    (seen.InLeast, seen.InMost) = (MathF.Min(seen.InLeast, act.FingerIn), MathF.Max(seen.InMost, act.FingerIn));
                    seen.Locked += act.FingerLocked ? dt : 0f;
                    (seen.Depth, seen.Miss, seen.Steep) = (MathF.Max(seen.Depth, act.FingerDepth), MathF.Max(seen.Miss, act.FingerMiss), act.FingerSteep);
                    seen.Short += act.FingerShortSaid ? dt : 0f;
                    float Off(Vector3 shown, Vector3 asked) => shown.LengthSquared() > 1e-8f && asked.LengthSquared() > 1e-8f ? MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(shown), Vector3.Normalize(asked)), -1f, 1f)) * 57.3f : 0f;
                    (seen.PalmOff, seen.FingersOff) = (MathF.Max(seen.PalmOff, Off(hand.ShownPalmModel, act.GoalPalm)), MathF.Max(seen.FingersOff, Off(hand.ShownFingersModel, act.GoalFingers)));
                    seen.Misses.Add(act.FingerMiss * 100f);
                    seen.Offs.Add(Off(hand.ShownFingersModel, act.GoalFingers));
                    var (elbow, wrist) = (stage.Fake.Now(hand.Setup.Lower).Pos, stage.Fake.Now(hand.Setup.End).Pos);
                    seen.Slants.Add(float.IsFinite(act.FingerSlant) ? act.FingerSlant * 57.3f : 0f);
                    if ((wrist - elbow).LengthSquared() > 1e-10f)
                    {
                        var frame = BodyFrame.Of(editor);
                        string Own(Vector3 way) => way.LengthSquared() > 1e-10f ? FormattableString.Invariant($"({Vector3.Dot(Vector3.Normalize(way), frame.Side):+0.00;-0.00} {Vector3.Dot(Vector3.Normalize(way), frame.Up):+0.00;-0.00} {Vector3.Dot(Vector3.Normalize(way), frame.Front):+0.00;-0.00})") : "(none)";
                        seen.Arm = $"upper arm {Own(elbow - stage.Fake.Now(hand.Setup.Upper).Pos)}, forearm {Own(wrist - elbow)}, fingers asked {Own(act.GoalFingers)} shown {Own(hand.ShownFingersModel)}, as the arm leaves them {Own(Vector3.Transform(hand.FingersModel, Quaternion.Normalize(hand.ArmLower * Quaternion.Conjugate(hand.RestLower.Rot))))}, in the animation {Own(hand.FingersModel)} on a forearm {Own(hand.RestEnd.Pos - hand.RestLower.Pos)}, palm asked {Own(act.GoalPalm)} shown {Own(hand.ShownPalmModel)}";
                        // How a hand is bent against its forearm: toward the palm, and to a side.
                        var forearm = Vector3.Normalize(wrist - elbow);
                        (float Flex, float Side) Bent(Vector3 palm, Vector3 fingers)
                        {
                            if (palm.LengthSquared() < 1e-8f || fingers.LengthSquared() < 1e-8f)
                                return (0f, 0f);

                            (palm, fingers) = (Vector3.Normalize(palm), Vector3.Normalize(fingers));
                            return (MathF.Atan2(-Vector3.Dot(forearm, palm), Vector3.Dot(forearm, fingers)) * 57.3f, MathF.Asin(Math.Clamp(MathF.Abs(Vector3.Dot(forearm, Vector3.Cross(palm, fingers))), 0f, 1f)) * 57.3f);
                        }

                        var (asked, shown) = (Bent(act.GoalPalm, act.GoalFingers), Bent(hand.ShownPalmModel, hand.ShownFingersModel));
                        seen.FlexAsked.Add(asked.Flex);
                        seen.SideAsked.Add(asked.Side);
                        seen.FlexShown.Add(shown.Flex);
                        seen.SideShown.Add(shown.Side);
                    }
                    if (clock > 2.5f)
                        seen.Felt = MathF.Min(seen.Felt, me.Sensitive);

                    // How far the fingertips go over the body by themselves: against the clitoris, so what the animation does with the hips is not counted.
                    var tip = act.FingerTipModel - Clitoris(editor);
                    var window = clock is > 3f and < 5f ? 0 : clock is > 5.5f and < 7f ? 1 : clock > 7.5f ? 2 : -1;
                    if (window >= 0 && tipKnown && act.FingerTipSet)
                        (seen.Went[window], seen.For[window]) = (seen.Went[window] + Vector3.Distance(tip, tipWas) * editor.WorldPerModel, seen.For[window] + dt);
                    (tipWas, tipKnown) = (tip, act.FingerTipSet);
                    while (marks < 4 && clock >= 3f + 2f * marks - (marks == 3 ? 0.05f : 0f))
                        seen.Clock[marks++] = (act.FingerClock, clock);
                }
                else
                {
                    tipKnown = false;
                }
            }

            jump = MathF.Max(jump, speed * dt);
            if (penis && clock < 5f)
                (low, high) = (MathF.Min(low, act.ShaftS), MathF.Max(high, act.ShaftS));
            if (clock is > 5.7f and < 7f)
                fastest = MathF.Max(fastest, speed);
            if (clock > 8f)
                slowest = MathF.Max(slowest, speed);
        }

        var held = hand.Act is { Phase: ActPhase.Held };
        var does = LinkEngine.SoloBy(me, me).Does;
        var word = held ? does.ToString() : hand.Refused is { Length: > 0 } refused ? refused : hand.Ended is { Length: > 0 } ended ? ended : "not held";
        if (penis)
            return new SoloPlayed(what, true, held && does is SoloHand.Strokes or SoloHand.Fingers, word, reach, off, near, high > low ? high - low : 0f, fastest, slowest, jump, leanMost, lost);

        // Between the legs it is judged by what the fingers did, not by a word alone: they play all the time, as the hold's height asks (rubbing up high, two fingers in
        // down low), they get where they are sent, the body feels them, they go by the pace, and the engine calls that fingers playing.
        float Rate(int from) => marks > from + 1 && seen.Clock[from + 1].Stage > seen.Clock[from].Stage ? (seen.Clock[from + 1].Own - seen.Clock[from].Own) / (seen.Clock[from + 1].Stage - seen.Clock[from].Stage) : float.NaN;
        float Pace(int window) => seen.For[window] > 0f ? seen.Went[window] / seen.For[window] * 100f : float.NaN;
        var ending = hand.Act;
        var mode = ending is not { Fingering: true } ? "no fingers" : ending.FingerLocked ? "two fingers in" : ending.FingerIn > 0.15f ? "slides to the opening" : "rubs";
        var (usual, twice, still) = (Rate(0), Rate(1), Rate(2));
        var bare = opening == null;
        if (bare)
            mode = "rests, as there is no vagina on this body";
        var fault = !held ? word
            : lost > 0f ? "let go for a while"
            : bare ? (seen.Played > 0f ? "fingers play with no opening" : does != SoloHand.None ? $"called {does}" : string.Empty)
            : seen.NotPlayed > 0f || seen.Played <= 0f ? "fingers do not play"
            : at == SoloAsk.High && (seen.Locked > 0f || seen.InMost >= 0.15f) ? "goes in though held high"
            : at == SoloAsk.Low && !(ending is { FingerLocked: true } && seen.Depth > 0f) ? "does not go in though held low"
            : seen.Short > 0f ? "fingers fall short"
            : !(seen.Felt > 0.3f) ? "not felt"
            : !(MathF.Abs(usual - 1f) < 0.05f && MathF.Abs(twice - 2f) < 0.1f && MathF.Abs(still - 0.25f) < 0.03f) ? "not by the pace"
            : seen.Rests > 0f || seen.None > 0f || seen.Fingers <= 0f ? $"called {(seen.Rests > 0f ? "Rests" : "None")}"
            : string.Empty;
        static float Middle(List<float> of)
        {
            if (of.Count == 0)
                return float.NaN;

            var sorted = of.OrderBy(v => v).ToList();
            return sorted[sorted.Count / 2];
        }

        var fingers = seen.Played > 0f
            ? FormattableString.Invariant($"held {seen.Low:F1} to {seen.High:F1} cm over the clitoris{(float.IsFinite(wanted) ? $" (asked {wanted * 100f:+0.0;-0.0})" : string.Empty)}, the middle of the place {seen.First:F1}; ")
              + FormattableString.Invariant($"{mode} (in {seen.InLeast:F2} to {seen.InMost:F2}, locked {seen.Locked:F1} s, {seen.Depth * 100f:F1} cm deep at the most); arm {seen.Steep:F0} deg; the hand's palm {seen.PalmOff:F0} deg and its fingers {seen.FingersOff:F0} deg from how it was asked to lie at the most (fingers usually {Middle(seen.Offs):F0}); ")
              + FormattableString.Invariant($"the wrist asked {Middle(seen.FlexAsked):F0} deg toward the palm and {Middle(seen.SideAsked):F0} to a side, shown {Middle(seen.FlexShown):F0} and {Middle(seen.SideShown):F0}; turned {Middle(seen.Slants):F0} deg on the body; tips {seen.Miss * 100f:F1} cm off at the most, usually {Middle(seen.Misses):F1}, ")
              + FormattableString.Invariant($"going {Pace(0):F1}, {Pace(1):F1} and {Pace(2):F1} cm/s over the body at the usual pace, twice that and nearly still (their clock x{usual:F2}, x{twice:F2}, x{still:F2}); felt {seen.Felt:F2} at the least; ")
              + FormattableString.Invariant($"called Fingers {seen.Fingers:F1} s, Rests {seen.Rests:F1} s, nothing {seen.None:F1} s")
            : FormattableString.Invariant($"no fingers played ({seen.NotPlayed:F1} s held without){(whyNone.Length > 0 ? ": " + whyNone : string.Empty)}");
        if ((fault.Length > 0 || soloTracedAll) && trace.Count > 0 && soloTraced)
        {
            var until = trace.FindLastIndex(line => line.Contains(" fingers", StringComparison.Ordinal));
            until = until < 0 ? trace.Count - 1 : Math.Min(until + 3, trace.Count - 1);
            var every = Math.Max(1, (int)(0.15f / MathF.Max(stage.Pace > 0f ? 1f / stage.Pace : 1f / 60f, 1e-3f)));
            var lines = new List<string>();
            for (var k = until; k >= 0 && lines.Count < 12; k -= every)
                lines.Insert(0, trace[k]);
            fingers += "\n        " + string.Join("\n        ", lines);
        }
        if (fault.Length > 0 && seen.Arm.Length > 0)
            fingers += "; the arm, to its left / up / ahead: " + seen.Arm;
        var notes = fault.Length > 0 ? string.Join(" | ", stage.World.Notes.Where(n => n.Contains("finger", StringComparison.OrdinalIgnoreCase) || n.Contains("lets go", StringComparison.Ordinal) || n.Contains("does not", StringComparison.Ordinal)).TakeLast(3)) : string.Empty;
        return new SoloPlayed(what, false, fault.Length == 0, fault.Length == 0 ? mode : fault, reach, off, off, 0f, fastest, slowest, jump, leanMost, lost, at, seen.First, fingers, notes);
    }

    private static int soloSerial = 871000;

    /// <summary> With "trace": a try that fails also says what its hold and its fingers were at in its last moments. </summary>
    private static bool soloTraced, soloTracedAll;

    /// <summary> "solo-everywhere SCENE.. [each=N] [seed=N] [lean=yes|no] [trace]": what comes of the own hand on saved real bodies. Says 1 when a try did not go as it should. </summary>
    public static int SoloEverywhere(string[] args)
    {
        var scenes = args.Where(Directory.Exists).ToArray();
        int Number(string name, int usual) => args.FirstOrDefault(a => a.StartsWith(name + "=", StringComparison.Ordinal)) is { } a ? int.Parse(a[(name.Length + 1)..]) : usual;
        bool? lean = args.Contains("lean=yes") ? true : args.Contains("lean=no") ? false : null;
        soloTraced = args.Contains("trace") || args.Contains("trace=all");
        soloTracedAll = args.Contains("trace=all");
        var played = PlaySolo(scenes, Number("seed", 1), Number("each", 2), lean);
        foreach (var one in played.OrderBy(p => p.Penis).ThenBy(p => p.At).ThenBy(p => p.What, StringComparer.Ordinal))
        {
            Console.WriteLine($"{(one.Held ? "ok  " : "NO  ")}{one.What}: {one.Why}, {one.Reach:F2} of the arm away, palm {one.Near * 100f:F1} to {one.Off * 100f:F1} cm from the skin, stroke {one.Stroke * 100f:F1} cm, {one.Fastest * 100f:F0} then {one.Slowest * 100f:F0} cm/s, {one.Jump * 1000f:F0} mm a frame, back {one.Lean:F0} deg, lost {one.Lost:F1} s");
            if (one.Fingers.Length > 0)
                Console.WriteLine($"      {one.Fingers}");
            if (one.Notes.Length > 0)
                Console.WriteLine($"      the engine: {one.Notes}");
        }

        string NotThere(List<SoloPlayed> of) => string.Join(", ", of.Where(p => !p.Held).GroupBy(p => p.Why).Select(g => $"{g.Count()} {g.Key}"));
        var strokes = played.Where(p => p.Penis).ToList();
        Console.WriteLine($"penis: {strokes.Count(p => p.Held)} of {strokes.Count} there and going; off at the most {strokes.Where(p => p.Held).Select(p => p.Off).DefaultIfEmpty().Max() * 100f:F1} cm; not there: {NotThere(strokes)}");
        foreach (var at in new[] { SoloAsk.Middle, SoloAsk.High, SoloAsk.Low })
        {
            var of = played.Where(p => !p.Penis && p.At == at).ToList();
            var name = at switch { SoloAsk.High => "pussy, held above the clitoris", SoloAsk.Low => "pussy, held below the clitoris", _ => "pussy, a plain press at the middle of the place" };
            var middles = of.Select(p => p.Middle).Where(float.IsFinite).DefaultIfEmpty(float.NaN).ToList();
            Console.WriteLine(FormattableString.Invariant($"{name}: {of.Count(p => p.Held)} of {of.Count} there and going ({string.Join(", ", of.Where(p => p.Held).GroupBy(p => p.Why).Select(g => $"{g.Count()} {g.Key}"))}); off at the most {of.Where(p => p.Held).Select(p => p.Off).DefaultIfEmpty().Max() * 100f:F1} cm; ")
                              + FormattableString.Invariant($"the middle of the place lies {middles.Min():F1} to {middles.Max():F1} cm over the clitoris; not there: {NotThere(of)}"));
        }

        return played.All(p => p.Held) ? 0 : 1;
    }
}
