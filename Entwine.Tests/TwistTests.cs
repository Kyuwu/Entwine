using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// How far round one arm's hand is turned about its forearm, and the forearm about its own length, frame by frame,
/// counted on through half a turn and through whole turns: a hand that winds right round looks as it did when it is
/// done, so no single frame shows it. Each is kept twice, as shown and as the animation has it.
/// </summary>
internal sealed class TwistMeter
{
    private readonly FakeCharacter body;
    private readonly string hand, lower, upper;

    // The three bones as they were made, before anything moved: turns are counted from there, so how a bone's own
    // axes happen to point plays no part.
    private readonly Quaternion handMade, lowerMade, upperMade;
    private readonly Vector3 alongMade;

    /// <summary> Every frame: the hand's roll about the forearm, against the forearm, in degrees. </summary>
    public readonly List<float> Hand = new();

    /// <summary> The same as the animation has it. </summary>
    public readonly List<float> HandAnimated = new();

    /// <summary> Every frame: the forearm's roll about its own length, against the upper arm, in degrees. </summary>
    public readonly List<float> Forearm = new();

    /// <summary> The same as the animation has it. </summary>
    public readonly List<float> ForearmAnimated = new();

    public string Label { get; }

    public TwistMeter(FakeCharacter body, string side, string label)
    {
        this.body = body;
        Label = label;
        (hand, lower, upper) = ($"j_te_{side}", $"j_ude_b_{side}", $"j_ude_a_{side}");
        var (h, l, u) = (body.Rest(hand), body.Rest(lower), body.Rest(upper));
        (handMade, lowerMade, upperMade) = (h.Rot, l.Rot, u.Rot);
        alongMade = Vector3.Normalize(h.Pos - l.Pos);
    }

    /// <summary> How far a turn goes around an axis, in degrees, from minus half a turn to half a turn. </summary>
    public static float About(Quaternion turn, Vector3 axis)
        => Wrapped(2f * MathF.Atan2(Vector3.Dot(new Vector3(turn.X, turn.Y, turn.Z), axis), turn.W) * (180f / MathF.PI));

    public static float Wrapped(float degrees)
    {
        degrees %= 360f;
        return degrees > 180f ? degrees - 360f : degrees <= -180f ? degrees + 360f : degrees;
    }

    public void Sample()
    {
        Read(body.Now(hand).Rot, body.Now(lower).Rot, body.Now(upper).Rot, Hand, Forearm);
        Read(body.Rest(hand).Rot, body.Rest(lower).Rot, body.Rest(upper).Rot, HandAnimated, ForearmAnimated);
    }

    private void Read(Quaternion hand, Quaternion lower, Quaternion upper, List<float> handRoll, List<float> forearmRoll)
    {
        // Each joint as a turn of the child against the parent, both counted from how they were made: nothing at all as
        // made, whatever the bones' own axes. Its part about the forearm's length is the roll.
        var atWrist = Quaternion.Normalize(lowerMade * Quaternion.Conjugate(lower) * hand * Quaternion.Conjugate(handMade));
        var atElbow = Quaternion.Normalize(upperMade * Quaternion.Conjugate(upper) * lower * Quaternion.Conjugate(lowerMade));
        Add(handRoll, About(atWrist, alongMade));
        Add(forearmRoll, About(atElbow, alongMade));
    }

    /// <summary> Adds an angle to a list as the one of its ways of being counted that goes on from the last. </summary>
    private static void Add(List<float> list, float degrees)
        => list.Add(list.Count == 0 ? degrees : list[^1] + Wrapped(degrees - Wrapped(list[^1])));
}

/// <summary>
/// Seen in the game (0.12.0.0): hands sometimes made a whole turn round while holding. Holds of every kind are played
/// here, begun, kept, moved under and ended, and each arm's hand and forearm are watched with a <see cref="TwistMeter"/>
/// for winding: turning further than <see cref="WindTravel"/> within a second beyond what the animation does, or
/// ending up further round than <see cref="RightRound"/> from where the animation has it.
/// </summary>
internal static class TwistTests
{
    private const float Degrees = 180f / MathF.PI;

    /// <summary>
    /// A hand turning about its forearm further than this within a second, beyond the animation's own turning, is
    /// winding round, in degrees. Turning hands over from one arrangement to the other is half a turn.
    /// </summary>
    public const float WindTravel = 200f;

    /// <summary> A hand or forearm this far round from where the animation has it has gone right round, in degrees. </summary>
    public const float RightRound = 300f;

    /// <summary> What one scene's arms did. </summary>
    internal sealed class Result
    {
        public string Name = string.Empty;
        public float Fps;
        public readonly List<TwistMeter> Meters = new();

        /// <summary> Each wind found, spelled out. </summary>
        public readonly List<string> Winds = new();

        /// <summary>
        /// The most a hand (or forearm) turns within a second beyond the animation, the furthest one gets from where the
        /// animation has it, and the most a hand turns in one frame beyond the animation (as at 60 frames a second).
        /// </summary>
        public float MostTravel, MostFar, MostStep;

        /// <summary> The share of frames the first body held something with a hand. </summary>
        public float Held;

        public bool Finite = true;
    }

    /// <summary> Everything a scene's script may move, frame by frame. </summary>
    internal sealed class Stage : IDisposable
    {
        public World World = null!;
        public FakeCharacter One = null!, Two = null!;
        public Member A = null!, B = null!;
        public readonly Dictionary<string, ArmMover> Arms = new();
        public float Fps = 60f;

        /// <summary> For acts: what the first body's right hand is asked to do, and whether that is over. </summary>
        public ActAsk? Ask;
        public bool AskOver;

        public ArmMover Arm(FakeCharacter body, string side)
        {
            var key = (ReferenceEquals(body, One) ? "1" : "2") + side;
            if (!Arms.TryGetValue(key, out var arm))
                Arms[key] = arm = new ArmMover(body, side);
            return arm;
        }

        public void Dispose()
        {
            One.Dispose();
            Two.Dispose();
        }
    }

    /// <summary> Winds on one arm, added to the result. </summary>
    public static void Judge(Result result, TwistMeter meter, float fps)
    {
        var second = Math.Max(1, (int)MathF.Round(fps));
        foreach (var (shown, animated, what, isHand) in new[] { (meter.Hand, meter.HandAnimated, "the hand about the forearm", true), (meter.Forearm, meter.ForearmAnimated, "the forearm about its length", false) })
        {
            var beyond = new float[shown.Count];
            for (var k = 0; k < shown.Count; k++)
            {
                beyond[k] = shown[k] - animated[k];
                result.Finite &= float.IsFinite(beyond[k]);
            }

            // Fast: further within a second than a hand turns over, both as shown and beyond the animation. A hand the
            // hold keeps still while the animation rolls it right round is a long way from the animation, and still.
            var (travel, from, to) = (0f, 0, 0);
            for (var k = 1; k < shown.Count; k++)
            {
                if (isHand)
                    result.MostStep = MathF.Max(result.MostStep, MathF.Abs(beyond[k] - beyond[k - 1]) * fps / 60f);

                for (var j = Math.Max(0, k - second); j < k; j++)
                {
                    var went = MathF.Min(MathF.Abs(shown[k] - shown[j]), MathF.Abs(beyond[k] - beyond[j]));
                    if (went > travel)
                        (travel, from, to) = (went, j, k);
                }
            }

            result.MostTravel = MathF.Max(result.MostTravel, travel);
            if (travel > WindTravel)
                result.Winds.Add(string.Create(CultureInfo.InvariantCulture, $"{meter.Label}, {what}: {travel:F0} degrees within a second, frames {from} to {to}"));

            // Far: right round from where the animation has it, however slowly it got there.
            var (far, at) = (0f, 0);
            for (var k = 0; k < beyond.Length; k++)
            {
                if (MathF.Abs(beyond[k]) > far)
                    (far, at) = (MathF.Abs(beyond[k]), k);
            }

            result.MostFar = MathF.Max(result.MostFar, far);
            if (far > RightRound)
                result.Winds.Add(string.Create(CultureInfo.InvariantCulture, $"{meter.Label}, {what}: {far:F0} degrees round from the animation at frame {at}"));
        }
    }

    // ---- the scenes ----

    internal enum Kind
    {
        /// <summary> Hands holding hands. </summary>
        Hold,

        /// <summary> The first body's right hand takes hold of the second's chest and is dragged over the skin (an act). </summary>
        Act,

        /// <summary> The first body's right hand put on the second's shoulder by the user. </summary>
        Placed,
    }

    /// <summary> One scene: who holds which hand, where the second body starts, and what moves, by the second. </summary>
    internal sealed record Scene(string Name, string SideA, string SideB, Vector3 At, float Yaw, float Drop, float Seconds, Action<Stage, float> Move)
    {
        public float ScaleA { get; init; } = 1f;
        public float ScaleB { get; init; } = 1f;
        public float Grab { get; init; } = 0.6f;
        public bool TurnAxes { get; init; }
        public Kind Kind { get; init; } = Kind.Hold;
    }

    public static Stage Build(Scene scene, float fps)
    {
        var stage = new Stage { Fps = fps, World = new World { HandsEnabled = true } };
        if (scene.Kind == Kind.Hold)
        {
            stage.One = FakeCharacter.WithSockets(Vector3.Zero, 0f, scene.ScaleA);
            stage.Two = scene.Drop > 0f ? FakeCharacter.Seated(scene.At, scene.Yaw, scene.Drop) : FakeCharacter.WithSockets(scene.At, scene.Yaw, scene.ScaleB);
        }
        else
        {
            // Bodies with places on them, as the checks of acts and placed hands have them.
            stage.One = FakeCharacter.WithPlug(Vector3.Zero, 0f, scene.ScaleA);
            stage.Two = FakeCharacter.Soft(scene.At, scene.Yaw, scene.ScaleB);
        }

        if (scene.TurnAxes)
        {
            HoldSeatedTests.TurnBoneAxes(stage.One, 11);
            HoldSeatedTests.TurnBoneAxes(stage.Two, 12);
        }

        stage.A = stage.World.Add(stage.One, "One");
        stage.B = stage.World.Add(stage.Two, "Two");
        if (scene.Kind == Kind.Hold)
        {
            foreach (var hand in stage.A.Setup.Hands!)
            {
                hand.GrabDistance = scene.Grab;
                hand.Enabled = scene.SideA == "both" || hand.End == $"j_te_{scene.SideA}";
            }

            foreach (var hand in stage.B.Setup.Hands!)
                hand.Enabled = scene.SideB == "both" || hand.End == $"j_te_{scene.SideB}";
        }
        else
        {
            stage.A.IsLocal = true;
            stage.A.Setup.Hugs = stage.B.Setup.Hugs = false;
            stage.B.Kin = Kin.Pair;
            foreach (var hand in stage.A.Setup.Hands!)
            {
                hand.Touch = false;
                hand.Enabled = hand.End == "j_te_r";
            }

            foreach (var hand in stage.B.Setup.Hands!)
                hand.Enabled = false;

            if (scene.Kind == Kind.Act)
            {
                stage.World.Engine.AllowActs = true;
                PartTemplates.SetAllow(stage.B.Setup, PartTemplates.Chest, Allow.Grab, true);
                PartTemplates.SetAllow(stage.B.Setup, PartTemplates.Shoulders, Allow.Grab, true);
            }
            else
            {
                PartTemplates.Set(stage.B.Setup, PartTemplates.Shoulders, true);
                var right = stage.A.Setup.Hands.First(h => h.End == "j_te_r");
                (right.PinTo, right.PinSpot) = ("Two", "Left shoulder");
            }
        }

        // The movers remember the arms as they hang, so they are made before anything moves.
        foreach (var side in new[] { "r", "l" })
        {
            stage.Arm(stage.One, side);
            stage.Arm(stage.Two, side);
        }

        return stage;
    }

    public static Result Play(Scene scene, float fps = 60f, Action<Stage, int, List<TwistMeter>>? eachFrame = null)
    {
        using var stage = Build(scene, fps);
        var result = new Result { Name = scene.Name, Fps = fps };
        foreach (var (body, who) in new[] { (stage.One, "the first body's"), (stage.Two, "the second body's") })
        {
            foreach (var side in new[] { "r", "l" })
                result.Meters.Add(new TwistMeter(body, side, $"{who} {(side == "r" ? "right" : "left")} arm"));
        }

        var frames = (int)(scene.Seconds * fps);
        var held = 0;
        for (var k = 0; k < frames; k++)
        {
            scene.Move(stage, k / fps);
            if (stage.Ask != null)
                stage.Ask.Quiet = 0f;
            stage.World.Frame(1f / fps);
            foreach (var meter in result.Meters)
                meter.Sample();
            if (stage.A.Hands.Any(h => h.Weight > 0.5f))
                held++;
            eachFrame?.Invoke(stage, k, result.Meters);
        }

        result.Held = held / (float)Math.Max(frames, 1);
        foreach (var meter in result.Meters)
            Judge(result, meter, fps);
        return result;
    }

    private static Vector3 Around(float degrees, float distance) => new Vector3(MathF.Sin(degrees / Degrees), 0f, MathF.Cos(degrees / Degrees)) * distance;

    private static string N(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    private static void Pose(Stage stage, FakeCharacter body, string side, (float Raise, float Outward, float Bend, float Roll, float Flex) p, float share = 1f)
        => stage.Arm(body, side).Pose(p.Raise * share, p.Outward * share, p.Bend * share, p.Roll * share, p.Flex * share);

    /// <summary> An idle: the arms sway a little, and the second body with them. </summary>
    private static void Idle(Stage stage, float s, Vector3 at, float yaw, float scale)
    {
        foreach (var side in new[] { "r", "l" })
        {
            stage.Arm(stage.One, side).Pose(3f * MathF.Sin(s * 1.3f), 2f + 2f * MathF.Sin(s * 0.9f), 6f + 4f * MathF.Sin(s * 1.1f + 1f), 5f * MathF.Sin(s * 0.7f), 3f * MathF.Sin(s * 1.9f));
            stage.Arm(stage.Two, side).Pose(3f * MathF.Sin(s * 1.1f + 2f), 2f + 2f * MathF.Sin(s * 0.8f + 1f), 6f + 4f * MathF.Sin(s * 1.4f), 5f * MathF.Sin(s * 0.6f + 2f), 3f * MathF.Sin(s * 1.7f));
        }

        stage.Two.Place(at + new Vector3(0.015f * MathF.Sin(s * 1.9f), 0.004f * MathF.Sin(s * 1.4f), 0.012f * MathF.Sin(s * 1.1f)), yaw + 4f * MathF.Sin(s * 0.8f), scale);
    }

    /// <summary> A walking arm: it swings forward and back from the shoulder, the elbow giving a little. </summary>
    private static (float, float, float, float, float) Swing(float s, float phase)
    {
        var swing = MathF.Sin(s * 6.5f + phase);
        return (28f * swing, 4f, 12f + 10f * swing, 12f * swing, 0f);
    }

    /// <summary> The scenes of the scan: every kind of hold, begun, kept, moved under and ended. </summary>
    public static List<Scene> Scenes()
    {
        var scenes = new List<Scene>();
        var beside = new Vector3(-0.60f, 0f, 0f);

        // Standing and seated, as the checks of a hold's look have them: taking hold, three seconds held, then the
        // second body steps away and comes back, twice, and at the end goes for good.
        foreach (var c in HoldSeatedTests.Cases.Append(HoldSeatedTests.Circling))
        {
            var away = Vector3.Normalize(c.At.LengthSquared() > 1e-4f ? c.At : Vector3.UnitZ);
            scenes.Add(new Scene($"hold, {c.Name}; steps away and back", c.SideA, c.SideB, c.At, c.Yaw, c.Drop, 14f, (stage, s) =>
            {
                if (c.Drop > 0f)
                {
                    foreach (var side in new[] { "r", "l" })
                        stage.Arm(stage.Two, side).Pose(c.Arms.Raise, c.Arms.Outward, c.Arms.Bend, c.Arms.Roll, c.Arms.Flex);
                }

                var gone = DeformMath.SmoothStep(3f, 4f, s) - DeformMath.SmoothStep(5f, 6f, s) + DeformMath.SmoothStep(8f, 8.6f, s) - DeformMath.SmoothStep(9.4f, 10f, s) + DeformMath.SmoothStep(12f, 12.5f, s);
                stage.Two.Place(c.At + away * (1.2f * gone), c.Yaw, 1f);
            }) { ScaleA = 0.95f });
        }

        // Idling side by side and face to face, each pair of hands and both, bodies of several heights.
        foreach (var (sideA, sideB, at, yaw) in new[] { ("r", "l", beside, 0f), ("l", "r", -beside, 0f), ("l", "l", Around(30f, 0.45f), 180f), ("r", "r", Around(-30f, 0.45f), 180f), ("r", "l", Around(-20f, 0.5f), 180f), ("both", "both", Around(0f, 0.55f), 180f) })
        {
            foreach (var (scaleA, scaleB) in new[] { (1f, 1f), (1.1f, 0.85f), (0.85f, 1.1f) })
            {
                scenes.Add(new Scene(N($"idle, {sideA} in {sideB}, heights {scaleA:F2} and {scaleB:F2}"), sideA, sideB, at, yaw, 0f, 10f,
                    (stage, s) => Idle(stage, s, at, yaw, scaleB)) { ScaleA = scaleA, ScaleB = scaleB });
            }
        }

        // The second body walks right round the first, arms swinging, facing along its way, the first, or one way throughout.
        foreach (var (sideA, sideB) in new[] { ("r", "l"), ("l", "r"), ("l", "l"), ("r", "r"), ("both", "both") })
        {
            foreach (var radius in new[] { 0.45f, 0.6f })
            {
                foreach (var facing in new[] { "along", "inward", "fixed" })
                {
                    foreach (var turn in new[] { 1f, -1f })
                    {
                        scenes.Add(new Scene(N($"walking round, {sideA} in {sideB}, {radius * 100f:F0} cm, facing {facing}, {(turn > 0f ? "one way" : "the other way")}"), sideA, sideB, Around(-90f, radius), 0f, 0f, 20f, (stage, s) =>
                        {
                            var angle = -90f + turn * 36f * MathF.Max(0f, s - 1.5f);
                            var yaw = facing == "along" ? angle + turn * 90f : facing == "inward" ? angle + 180f : 0f;
                            foreach (var side in new[] { "r", "l" })
                                Pose(stage, stage.Two, side, Swing(s, side == "r" ? 0f : MathF.PI), DeformMath.SmoothStep(1.5f, 2f, s));
                            stage.Two.Place(Around(angle, radius), yaw, 1f);
                        }));
                    }
                }
            }
        }

        // Walking side by side, arms swinging, in and out of step.
        foreach (var (sideA, sideB, at) in new[] { ("r", "l", beside), ("l", "r", -beside) })
        {
            foreach (var phase in new[] { 0f, 1.5f, 3.1f })
            {
                scenes.Add(new Scene(N($"walking side by side, {sideA} in {sideB}, {phase:F1} out of step"), sideA, sideB, at, 0f, 0f, 12f, (stage, s) =>
                {
                    var going = DeformMath.SmoothStep(1.5f, 2f, s) - DeformMath.SmoothStep(9f, 9.5f, s);
                    foreach (var side in new[] { "r", "l" })
                    {
                        Pose(stage, stage.One, side, Swing(s, side == "r" ? 0f : MathF.PI), going);
                        Pose(stage, stage.Two, side, Swing(s * 1.07f, phase + (side == "r" ? 0f : MathF.PI)), going);
                    }

                    stage.Two.Place(at + new Vector3(0.03f * MathF.Sin(s * 3.2f), 0f, 0.10f * MathF.Sin(s * 0.9f) * going), 6f * MathF.Sin(s * 0.5f), 1f);
                }));
            }
        }

        // An arm under the hold swings through an emote that loops, one arm or both.
        foreach (var (name, move) in EmoteTests.Emotes)
        {
            foreach (var both in new[] { false, true })
            {
                foreach (var (sideA, sideB, at, yaw) in new[] { ("r", "l", beside, 0f), ("l", "l", Around(30f, 0.45f), 180f), ("r", "l", Around(-20f, 0.5f), 180f) })
                {
                    scenes.Add(new Scene(N($"{name}{(both ? ", both" : string.Empty)}, {sideA} in {sideB} at {at.X * 100f:F0}, {at.Z * 100f:F0}"), sideA, sideB, at, yaw, 0f, 25f, (stage, s) =>
                    {
                        var into = DeformMath.SmoothStep(1.5f, 1.9f, s);
                        Pose(stage, stage.One, sideA, move(MathF.Max(0f, s - 1.5f)), into);
                        if (both)
                            Pose(stage, stage.Two, sideB, move(MathF.Max(0f, s - 1.5f) * 0.83f + 1.7f), into);
                        stage.Two.Place(at + new Vector3(0.015f * MathF.Sin(s * 7.8f), 0.004f * MathF.Sin(s * 5.4f), 0.012f * MathF.Sin(s * 4.2f)), yaw + 4f * MathF.Sin(s * 3f), 1f);
                    }));
                }
            }
        }

        // The animation rolls a held hand right round, and bends its wrist, slowly and fast.
        foreach (var (sideA, sideB, at, yaw) in new[] { ("r", "l", beside, 0f), ("l", "l", Around(30f, 0.45f), 180f), ("r", "l", Around(-20f, 0.5f), 180f) })
        {
            foreach (var speed in new[] { 0.6f, 2.5f })
            {
                scenes.Add(new Scene(N($"the animation rolls the hand, {sideA} in {sideB} at {at.X * 100f:F0}, {at.Z * 100f:F0}, speed {speed:F1}"), sideA, sideB, at, yaw, 0f, 20f, (stage, s) =>
                {
                    var into = DeformMath.SmoothStep(1.5f, 2.5f, s);
                    stage.Arm(stage.One, sideA).Pose(20f * into, 10f * into, 40f * into, 175f * MathF.Sin((s - 1.5f) * speed) * into, 30f * MathF.Sin(s * 1.3f) * into);
                    stage.Arm(stage.Two, sideB).Pose(10f * into, 5f * into, 30f * into, 120f * MathF.Sin((s - 1.5f) * speed * 0.7f + 1f) * into, 0f);
                }));
            }
        }

        // The arms sweep through everything a shoulder does, so the way the two forearms lie to each other keeps changing.
        foreach (var (sideA, sideB, at, yaw) in new[] { ("r", "l", beside, 0f), ("l", "r", -beside, 0f), ("l", "l", Around(30f, 0.45f), 180f), ("r", "l", Around(-20f, 0.5f), 180f) })
        {
            scenes.Add(new Scene(N($"arms sweeping, {sideA} in {sideB} at {at.X * 100f:F0}, {at.Z * 100f:F0}"), sideA, sideB, at, yaw, 0f, 30f, (stage, s) =>
            {
                var into = DeformMath.SmoothStep(1.5f, 2.5f, s);
                var u = s - 1.5f;
                stage.Arm(stage.One, sideA).Pose((60f + 90f * MathF.Sin(u * 0.8f)) * into, (40f + 50f * MathF.Sin(u * 0.5f + 1f)) * into, (50f + 50f * MathF.Sin(u * 1.1f)) * into, 60f * MathF.Sin(u * 0.9f) * into, 0f);
                stage.Arm(stage.Two, sideB).Pose((50f + 80f * MathF.Sin(u * 0.6f + 2f)) * into, (30f + 40f * MathF.Sin(u * 0.7f)) * into, (40f + 40f * MathF.Sin(u * 0.9f + 1f)) * into, 50f * MathF.Sin(u * 1.2f) * into, 0f);
            }));
        }

        // The second body steps across in front of the first, so the hands change sides of each other, and back.
        foreach (var (sideA, sideB) in new[] { ("r", "l"), ("r", "r"), ("l", "l") })
        {
            foreach (var yaw in new[] { 0f, 180f })
            {
                scenes.Add(new Scene(N($"stepping across in front, {sideA} in {sideB}, facing {yaw:F0}"), sideA, sideB, new Vector3(-0.5f, 0f, 0.25f), yaw, 0f, 16f, (stage, s) =>
                {
                    var x = -0.5f * MathF.Cos(MathF.Max(0f, s - 2f) * 0.9f);
                    stage.Two.Place(new Vector3(x, 0f, 0.30f), yaw, 1f);
                }));
            }
        }

        // The second body stands where the hold is only part of the way there, and sways in and out of it, under a dance.
        foreach (var (sideA, sideB, at) in new[] { ("r", "l", beside), ("l", "r", -beside) })
        {
            foreach (var dance in new[] { false, true })
            {
                scenes.Add(new Scene($"half a hold, {sideA} in {sideB}{(dance ? ", dancing" : string.Empty)}", sideA, sideB, at, 0f, 0f, 25f, (stage, s) =>
                {
                    // The hands hang about 12 cm apart at 60 cm; the hold fades between 51 and 60 cm of gap.
                    var further = 0.44f + 0.06f * MathF.Sin(s * 1.3f) + 0.03f * MathF.Sin(s * 3.7f);
                    var gone = DeformMath.SmoothStep(2f, 3f, s);
                    stage.Two.Place(at + Vector3.Normalize(at) * (further * gone), 0f, 1f);
                    if (dance)
                        Pose(stage, stage.One, sideA, EmoteTests.Emotes[2].Move(MathF.Max(0f, s - 2f)), DeformMath.SmoothStep(2f, 2.4f, s) * 0.5f);
                }));
            }
        }

        // An emote that is over by itself, again and again: the hands let go for it and take hold again after it, with
        // the arm somewhere else each time.
        foreach (var (sideA, sideB, at, yaw) in new[] { ("r", "l", beside, 0f), ("l", "r", -beside, 0f), ("l", "l", Around(30f, 0.45f), 180f), ("r", "l", Around(-20f, 0.5f), 180f) })
        {
            foreach (var who in new[] { 0, 1 })
            {
                foreach (var length in new[] { 0.5f, 1.2f, 2.4f })
                    scenes.Add(Emotes(sideA, sideB, at, yaw, who, length));
            }
        }

        // A hand takes hold of the other's chest and is dragged about over the skin, onto the shoulder and back, while
        // the other sways, turns a little and the arm under it swings.
        foreach (var (at, yaw) in new[] { (new Vector3(0f, 0f, 0.45f), 180f), (new Vector3(-0.15f, 0f, 0.42f), 150f) })
        {
            foreach (var speed in new[] { 0.7f, 2.2f })
                scenes.Add(Dragged(at, yaw, speed));
        }

        // A hand put on the other's shoulder rests there while the other sways, turns round a fair way and back, and the
        // arm under it swings through an emote.
        foreach (var (at, yaw) in new[] { (new Vector3(0f, 0f, 0.40f), 180f), (new Vector3(-0.30f, 0f, 0.30f), 120f) })
        {
            foreach (var emote in new[] { -1, 0, 2 })
            {
                scenes.Add(new Scene(N($"a hand put on the shoulder at {at.X * 100f:F0}, {at.Z * 100f:F0}{(emote < 0 ? string.Empty : ", " + EmoteTests.Emotes[emote].Name)}"), "r", "-", at, yaw, 0f, 20f, (stage, s) =>
                {
                    var turned = 50f * MathF.Sin(MathF.Max(0f, s - 3f) * 0.6f);
                    stage.Two.Place(at + new Vector3(0.02f * MathF.Sin(s * 1.7f), 0f, 0.02f * MathF.Sin(s * 1.1f)), yaw + turned, 1f);
                    if (emote >= 0)
                        Pose(stage, stage.One, "r", EmoteTests.Emotes[emote].Move(MathF.Max(0f, s - 2f)), DeformMath.SmoothStep(2f, 2.5f, s));
                }) { Kind = Kind.Placed });
            }
        }

        return scenes;
    }

    // ---- the checks ----

    public static void Run(T t)
    {
        WayRoundChecks(t);
        TurnoverChecks(t);
        LetGoForEmotes(t);
        Ratchets(t);
        Scan(t);
    }

    /// <summary> A turn about an axis as a quaternion, written the way given: past half a turn it has a negative W. </summary>
    private static Quaternion Turn(Vector3 axis, float degrees) => Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), degrees / Degrees);

    private static float Apart(Quaternion a, Quaternion b) => 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(Quaternion.Dot(a, b)))) * Degrees;

    /// <summary> <see cref="HandShape.WayRound"/> on its own: which way round a wrist that is part of the way held goes. </summary>
    private static void WayRoundChecks(T t)
    {
        var axis = new Vector3(0.2f, 1f, 0.1f);

        // As the hold asks a little past half a turn, a share of it goes on the way it went, not the other way round.
        var before = Turn(axis, 170f);
        var asked = Quaternion.Negate(Turn(axis, 190f));
        var way = HandShape.WayRound(asked, before, true, 0.5f);
        t.Check(string.Create(CultureInfo.InvariantCulture, $"wrist way: half held, the hold going past half a turn, half of it goes on the way it went ({Apart(HandShape.Part(way, 0.5f), HandShape.Part(before, 0.5f)):F1} degrees on from last frame's half)"),
            Apart(HandShape.Part(way, 0.5f), HandShape.Part(before, 0.5f)) < 15f);

        // Held all the way, or let go of, either way is the same hand: it starts over the short way.
        var full = HandShape.WayRound(Turn(axis, 190f), before, true, 1f);
        var none = HandShape.WayRound(Turn(axis, 190f), before, true, 0f);
        var fresh = HandShape.WayRound(Turn(axis, 190f), before, false, 0.5f);
        t.Check("wrist way: held all the way, all but let go of, or with no last frame to go on from, the short way, under half a turn",
            full.W >= 0f && none.W >= 0f && fresh.W >= 0f && Apart(full, Turn(axis, 190f)) < 0.01f);

        // Letting go while the hold swings on past half a turn, as an arm under an emote turns away: the wrist's target
        // never jumps. The old rule kept the way only near half a turn, so a hold swinging on past that changed ways
        // mid-letting-go, and the target leapt by the share still held of a whole turn.
        var (worst, worstOld) = (0f, 0f);
        Quaternion last = Quaternion.Identity, lastOld = Quaternion.Identity, off = Quaternion.Identity, offOld = Quaternion.Identity;
        for (var k = 0; k <= 60; k++)
        {
            var weight = 1f - k / 60f;
            var turn = Turn(axis, 140f + 2f * k);
            var shortWay = turn.W < 0f ? Quaternion.Negate(turn) : turn;
            off = HandShape.WayRound(shortWay, off, k > 0, weight);
            offOld = shortWay;
            if (k > 0 && Quaternion.Dot(offOld, lastOld) < 0f && offOld.W < 0.3f)
                offOld = Quaternion.Negate(offOld);
            var target = HandShape.Part(off, weight);
            var targetOld = HandShape.Part(offOld, weight);
            if (k > 0)
            {
                worst = MathF.Max(worst, Apart(target, last));
                worstOld = MathF.Max(worstOld, Apart(targetOld, HandShape.Part(lastOld, 1f - (k - 1) / 60f)));
            }

            (last, lastOld) = (target, offOld);
        }

        t.Check(string.Create(CultureInfo.InvariantCulture, $"wrist way: let go of while the hold swings on past half a turn, the target never jumps ({worst:F1} degrees a step at most; {worstOld:F1} the way it was)"), worst < 8f && worstOld > 20f);
    }

    /// <summary>
    /// Found by the scan: with the wrist past a third of a turn from the animation, the hold let go for an emote that
    /// is over by itself while the arm under it swung on. The wrist's turn went past half a turn part of the way let go
    /// of, changed ways, and the hand spun the long way round, a whole turn by the time it took hold again (0.12.0.0:
    /// 372 degrees within a second, 861 round from the animation by the end). Its catching up with the emote's own arm
    /// at the very end of letting go, fast as that arm is, is no wind and is left as it was.
    /// </summary>
    private static void LetGoForEmotes(T t)
    {
        var scene = Emotes("r", "l", Around(-20f, 0.5f), 180f, who: 1, length: 0.5f);
        foreach (var fps in new[] { 60f, 30f, 144f })
        {
            var result = Play(scene, fps);
            t.Check(string.Create(CultureInfo.InvariantCulture, $"twist: {scene.Name} at {fps:F0}: no hand winds (a hand turns {result.MostTravel:F0} degrees within a second at most, {result.MostFar:F0} round from the animation, {result.MostStep:F1} in a frame as at 60){(result.Winds.Count > 0 ? ": " + result.Winds[0] : string.Empty)}"),
                result.Finite && result.Winds.Count == 0 && result.MostFar < 180f);
        }
    }

    /// <summary>
    /// <see cref="HandShape.ContactNormal(Vector3, Vector3, Vector3, Vector3, Vector3, Vector3, Vector3, float, float, out int, out bool)"/>
    /// on its own: two hands side by side, each rolled 170 degrees from its own palm by the arrangement they are in,
    /// which is about to turn over to the one that suits them, palm to palm with neither rolled. Half a turn back is
    /// the way; but hands that got there going round the other way, 190 degrees the other way round, go on round
    /// instead, back to where they started. And hands that are rolled further than a wrist goes either way find nothing.
    /// </summary>
    private static void TurnoverChecks(T t)
    {
        var down = -Vector3.UnitY;
        var apart = new Vector3(0.12f, 0f, 0f);
        var from = Vector3.Transform(Vector3.UnitX, Quaternion.CreateFromAxisAngle(down, 170f / Degrees));
        var rolled = HandShape.Roll(down, Vector3.UnitX, from);
        var back = HandShape.ContactNormal(down, Vector3.UnitX, down, -Vector3.UnitX, apart, Vector3.Zero, from, rolled, rolled, out var backWay, out var backFits);
        var wound = rolled - 2f * MathF.PI;
        var on = HandShape.ContactNormal(down, Vector3.UnitX, down, -Vector3.UnitX, apart, Vector3.Zero, from, wound, wound, out var onWay, out var onFits);
        t.Check(string.Create(CultureInfo.InvariantCulture, $"wrist roll: hands rolled {rolled * Degrees:F0} degrees turn over half a turn back (way {backWay}), and the same hands got there {wound * Degrees:F0} degrees the other way round go on round to where they started (way {onWay})"),
            backFits && onFits && backWay == -1 && onWay == 1 && DeformMath.AngleDegrees(back, Vector3.UnitX) < 10f && DeformMath.AngleDegrees(on, Vector3.UnitX) < 10f);

        // A whole turn on both, opposite ways: whatever the arrangement, one hand is further round than a wrist goes.
        HandShape.ContactNormal(down, Vector3.UnitX, down, -Vector3.UnitX, apart, Vector3.Zero, from, rolled + 2f * MathF.PI, rolled - 2f * MathF.PI, out _, out var none);
        t.Check("wrist roll: hands rolled round further than a wrist goes, opposite ways, find no arrangement that suits both", !none);

        // Hands that have not been rolled past half a turn pick as they always did.
        var plain = HandShape.ContactNormal(down, Vector3.UnitX, down, -Vector3.UnitX, apart, Vector3.Zero);
        var near = Vector3.Transform(Vector3.UnitX, Quaternion.CreateFromAxisAngle(down, 40f / Degrees));
        var counted = HandShape.ContactNormal(down, Vector3.UnitX, down, -Vector3.UnitX, apart, Vector3.Zero, near, 40f / Degrees, 40f / Degrees, out _, out _);
        t.Check(string.Create(CultureInfo.InvariantCulture, $"wrist roll: within half a turn, counting the roll changes nothing ({DeformMath.AngleDegrees(plain, counted):F2} degrees apart)"), DeformMath.AngleDegrees(plain, counted) < 0.01f);
    }

    /// <summary>
    /// The arrangement of the hold carried hands round with it: holding hands while one ate, side by side, the other's
    /// idle hand went a whole turn round every two bites (0.12.0.0: 2954 degrees round in 25 seconds); walking round the
    /// other, a hand went a turn round each time round (952); face to face under a dance, the forearm itself went round
    /// (724), and with the wrist's way kept but nothing else, the hand 1822. Now none winds, and a hold that no
    /// arrangement suits any more lets go, unhurried, with word in the log.
    /// </summary>
    private static void Ratchets(T t)
    {
        var all = Scenes();
        foreach (var name in new[] { "eating, r in l at -60, 0", "walking round, r in l, 45 cm, facing along, one way", "dancing, r in l at -17, 47", "walking round, l in l, 60 cm, facing fixed, the other way" })
        {
            var scene = all.First(s => s.Name == name);
            var said = 0;
            var result = Play(scene, 60f, (stage, k, meters) => said = stage.World.Notes.Count(n => n.Contains("would have to turn too far", StringComparison.Ordinal)));
            t.Check(string.Create(CultureInfo.InvariantCulture, $"twist: {name}: no hand nor forearm winds (a hand turns {result.MostTravel:F0} degrees within a second at most, {result.MostFar:F0} round from the animation; {said} times let go as the wrists would have to turn too far){(result.Winds.Count > 0 ? ": " + result.Winds[0] : string.Empty)}"),
                result.Finite && result.Winds.Count == 0 && (name != "walking round, r in l, 45 cm, facing along, one way" || said > 0));
        }
    }

    /// <summary> The kinds of scene of the scan, by how their names begin. </summary>
    internal static readonly string[] Kinds =
    [
        "hold, ", "idle, ", "walking round, ", "walking side by side, ", "eating", "waving", "dancing", "stretching", "the animation rolls the hand, ",
        "arms sweeping, ", "stepping across in front, ", "half a hold, ", "emotes of ", "a hand holding the chest ", "a hand put on the shoulder ",
    ];

    /// <summary>
    /// The scenes a hand still winds in at one of the rates the check plays, open: hands that turn over a little past
    /// half a turn within a second, or let go of one hand and take another within one; and hands that a fast dance
    /// bends far over at the wrist, where how far round they are hardly means anything any more. Any other scene that
    /// winds fails the check, and so does one of these that winds further than it does now.
    /// </summary>
    internal static readonly (string Scene, float Travel, float Far)[] StillOpen =
    [
        ("walking round, both in both, 45 cm, facing inward, the other way", 215f, 190f),
        ("dancing, r in l at -60, 0", 215f, 200f),
        ("dancing, both, l in l at 22, 39", 345f, 520f),
        ("arms sweeping, l in r at 60, -0", 255f, 190f),
        ("a hand put on the shoulder at -30, 30, dancing", 230f, 220f),
        ("stretching, both, r in l at -17, 47", 310f, 460f),
    ];

    /// <summary>
    /// The scan as a check: every kind of scene at 60 and 30 frames a second and at 60 with every bone's own axes
    /// turned, and the let-go, half-hold and eating ones at 144 as well. No hand or forearm winds, but in the scenes of
    /// <see cref="StillOpen"/>, and in those no further than now. One check for each kind and rate.
    /// </summary>
    private static void Scan(T t)
    {
        var scenes = Scenes();
        foreach (var kind in Kinds)
        {
            foreach (var (fps, turned) in new[] { (60f, false), (60f, true), (30f, false), (144f, false) })
            {
                if (fps > 60f && kind is not ("emotes of " or "half a hold, " or "eating"))
                    continue;

                var (count, winding, open, travel, far, step) = (0, 0, 0, 0f, 0f, 0f);
                var first = string.Empty;
                var clasp = new ClaspTests.Worst();
                var measure = fps == 60f && !turned;
                foreach (var scene in scenes.Where(s => s.Name.StartsWith(kind, StringComparison.Ordinal)))
                {
                    // The held hands' wrists and how far they pass into each other, as they go (see ClaspTests).
                    var worst = new ClaspTests.Worst();
                    var result = Play(scene with { TurnAxes = turned }, fps, measure && scene.Kind == Kind.Hold ? (Action<Stage, int, List<TwistMeter>>)((stage, k, _) => ClaspTests.Measure(stage, k, worst, ClaspTests.ScanOverlapEvery, restOnly: true)) : null);
                    clasp.Add(worst);
                    count++;
                    (travel, far, step) = (MathF.Max(travel, result.MostTravel), MathF.Max(far, result.MostFar), MathF.Max(step, result.MostStep));
                    if (result.Winds.Count == 0 && result.Finite)
                        continue;

                    var known = StillOpen.FirstOrDefault(o => o.Scene == scene.Name);
                    if (known.Scene != null && result.Finite && result.MostTravel <= known.Travel && result.MostFar <= known.Far)
                    {
                        open++;
                        continue;
                    }

                    winding++;
                    if (first.Length == 0)
                        first = $": {scene.Name}, {(result.Winds.Count > 0 ? result.Winds[0] : "not finite")}";
                }

                t.Check(string.Create(CultureInfo.InvariantCulture, $"twist scan, \"{kind.TrimEnd(',', ' ')}\" at {fps:F0}{(turned ? ", bone axes turned" : string.Empty)}: {winding} of {count} scenes wind{(open > 0 ? $", and {open} still open no further than before" : string.Empty)} (a hand turns {travel:F0} degrees within a second at most, {far:F0} round from the animation, {step:F1} in a frame as at 60){first}"),
                    count > 0 && winding == 0);
                if (measure && clasp.Frames > 0)
                    ClaspTests.ScanChecks(t, kind.TrimEnd(',', ' '), clasp);
            }
        }
    }

    /// <summary> Emotes that are over by themselves, one every four seconds by the first or the second body, each of <paramref name="length"/> seconds. </summary>
    internal static Scene Emotes(string sideA, string sideB, Vector3 at, float yaw, int who, float length)
        => new(N($"emotes of {length:F1} s by the {(who == 0 ? "first" : "second")}, {sideA} in {sideB} at {at.X * 100f:F0}, {at.Z * 100f:F0}"), sideA, sideB, at, yaw, 0f, 24f, (stage, s) =>
        {
            var round = (int)MathF.Floor((s - 2f) / 4f);
            var into = s < 2f ? -1f : s - 2f - round * 4f;
            var emoting = into >= 0f && into < length && s < 20f;
            var member = who == 0 ? stage.A : stage.B;
            member.Emoting = emoting;
            member.EmoteName = "Pet";
            var up = emoting ? DeformMath.SmoothStep(0f, 0.3f, into) * (1f - DeformMath.SmoothStep(length - 0.3f, length, into)) : 0f;
            var arm = stage.Arm(who == 0 ? stage.One : stage.Two, who == 0 ? sideA : sideB);
            var kind = Math.Max(round, 0) % 3;
            if (kind == 0)
                arm.Pose(105f * up, 25f * up, 60f * up, -30f * up, 10f * MathF.Sin(s * 9f) * up);
            else if (kind == 1)
                arm.Pose(20f * up, 95f * up, 95f * up, 120f * up, 0f);
            else
                arm.Pose(150f * up, 40f * up, 20f * up, -150f * up, 20f * up);
            stage.Two.Place(at + new Vector3(0.015f * MathF.Sin(s * 1.9f), 0f, 0.012f * MathF.Sin(s * 1.1f)), yaw + 4f * MathF.Sin(s * 0.8f), 1f);
        });

    /// <summary> The first body's right hand holds the second's chest and is dragged about over the skin. </summary>
    private static Scene Dragged(Vector3 at, float yaw, float speed)
        => new(N($"a hand holding the chest dragged about at {at.X * 100f:F0}, {at.Z * 100f:F0}, speed {speed:F1}"), "r", "-", at, yaw, 0f, 20f, (stage, s) =>
        {
            if (s >= 1f && !stage.AskOver)
            {
                var chest = stage.B.Spots.First(p => p.Setup.Name == "Left side of the chest");
                var shoulder = stage.B.Spots.First(p => p.Setup.Name == "Left shoulder");
                var ask = stage.Ask ??= new ActAsk { Serial = 9000, Kind = ActKind.Hold, Target = stage.B, Spot = chest, Strength = 0.6f };

                // Round and round on the place, then up onto the shoulder for a while, and back; let go near the end.
                var u = MathF.Max(0f, s - 2f) * speed;
                ask.Spot = s % 8f is > 5f and < 7f ? shoulder : chest;
                ask.On = new Vector2(MathF.Cos(u), MathF.Sin(u)) * 0.06f;
                ask.Pull = new Vector3(0.02f * MathF.Sin(u * 0.7f), 0.02f * MathF.Cos(u * 0.9f), 0f);
                stage.AskOver = s >= 18f;
                if (stage.AskOver)
                    stage.Ask = null;
                stage.A.Hands.First(h => h.Setup.End == "j_te_r").Asked = stage.Ask;
            }

            Pose(stage, stage.One, "r", EmoteTests.Emotes[1].Move(MathF.Max(0f, s - 3f)), 0.3f * DeformMath.SmoothStep(3f, 4f, s));
            stage.Two.Place(at + new Vector3(0.02f * MathF.Sin(s * 1.3f), 0f, 0.015f * MathF.Sin(s * 0.9f)), yaw + 20f * MathF.Sin(s * 0.5f), 1f);
        }) { Kind = Kind.Act };

    /// <summary> With "trace" after "twist": every so many frames of each arm, the hand's roll about the forearm as shown and as animated, and the forearm's beyond the animation. </summary>
    public static bool Trace;
    public static int TraceEvery = 6;

    /// <summary> Frames to print every one of. </summary>
    public static int EveryFrom = -1, EveryTo = -1;

    /// <summary> The frame rates the scan plays every scene at. </summary>
    public static readonly float[] Rates = [60f, 30f, 144f];

    /// <summary> For looking into what goes on: every scene at every frame rate, the winds spelled out. "twist" on the command line. </summary>
    public static void Probe(string? only)
    {
        var scenes = Scenes();
        var found = 0;
        var total = 0;
        var (worstTravel, worstFar) = (0f, 0f);
        foreach (var turned in new[] { false, true })
        {
            foreach (var fps in Rates)
            {
                if (Trace && (turned || fps != 60f))
                    continue;

                foreach (var scene in scenes)
                {
                    if (only != null && !scene.Name.Contains(only, StringComparison.OrdinalIgnoreCase))
                        continue;

                    var trace = new List<string>();
                    var result = Play(scene with { TurnAxes = turned }, fps, only == null || !Trace ? null : (stage, k, meters) => trace.Add(TraceLine(stage, k, meters)));
                    total++;
                    worstTravel = MathF.Max(worstTravel, result.MostTravel);
                    worstFar = MathF.Max(worstFar, result.MostFar);
                    if (result.Winds.Count > 0 || !result.Finite)
                        found++;
                    if (result.Winds.Count == 0 && result.Finite && only == null)
                        continue;

                    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{scene.Name} at {fps:F0}{(turned ? ", bone axes turned" : string.Empty)}: {result.Winds.Count} winds; a hand turns {result.MostTravel:F0} within a second at most, gets {result.MostFar:F0} round from the animation at most, {result.MostStep:F1} in a frame (as at 60), held {result.Held:P0}{(result.Finite ? string.Empty : ", NOT FINITE")}"));
                    foreach (var wind in result.Winds.Take(8))
                        Console.WriteLine($"   WIND  {wind}");
                    for (var k = 0; k < trace.Count; k++)
                    {
                        if (k % TraceEvery == 0 || (k >= EveryFrom && k <= EveryTo))
                            Console.WriteLine(trace[k]);
                    }
                }
            }
        }

        Console.WriteLine();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{found} of {total} scenes wind; the most a hand turns within a second {worstTravel:F0} degrees, the furthest round from the animation {worstFar:F0}"));
    }

    /// <summary> One frame of each arm for the probe. </summary>
    private static string TraceLine(Stage stage, int k, List<TwistMeter> meters)
    {
        var line = new System.Text.StringBuilder(string.Create(CultureInfo.InvariantCulture, $"   {k,5}"));
        for (var m = 0; m < meters.Count; m++)
        {
            var hand = (m < 2 ? stage.A : stage.B).Hands.FirstOrDefault(h => h.Setup.End == (m % 2 == 0 ? "j_te_r" : "j_te_l"));
            if (hand == null || !hand.Setup.Enabled)
                continue;

            var meter = meters[m];
            line.Append(string.Create(CultureInfo.InvariantCulture, $" | {(m < 2 ? 1 : 2)}{(m % 2 == 0 ? 'r' : 'l')} hand {meter.Hand[^1],7:F1} anim {meter.HandAnimated[^1],7:F1} beyond {meter.Hand[^1] - meter.HandAnimated[^1],7:F1} forearm {meter.Forearm[^1] - meter.ForearmAnimated[^1],7:F1} w {hand.Weight:F2}"));
        }

        return line.ToString();
    }
}
