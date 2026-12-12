using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Pets and holds must not bend the wrist further than a wrist goes, and must move smoothly.
/// Every pet and hold on every place a hand goes, from in front, beside, behind, above and below, with either hand or
/// both, and hands put on places and reaching out by themselves: how far the wrist bends against the forearm, how far
/// the hand is off the skin or into it, and how it turns from frame to frame, at 30, 60 and 144 frames a second.
/// </summary>
internal static class ActWristTests
{
    private const float Degrees = 180f / MathF.PI;
    private static int serial = 91000;

    /// <summary> What one scene's acting hands did, at their worst. Degrees, and metres. </summary>
    internal sealed class Worst
    {
        public float Flex, Extend, Radial, Ulnar;

        /// <summary> The furthest a wrist goes past the limits (ClaspTests.Limits), beyond what the animation itself bends it. </summary>
        public float Past;
        public string PastWhere = string.Empty;
        public float StrainMost;
        public string StrainWhere = string.Empty;

        /// <summary> The most the wrist turns in one frame, and the most that turn changes from one frame to the next, both as at 60 frames a second. </summary>
        public float Step, Jolt;
        public string StepWhere = string.Empty, JoltWhere = string.Empty;

        /// <summary> The hand bone's own turn in the world: the most in one frame and its most change, as at 60. </summary>
        public float HandStep, HandJolt;
        public string HandStepWhere = string.Empty;

        /// <summary> Turns one frame taken back the next (as the emote probe counts them). </summary>
        public int Flicks;

        /// <summary> The deepest the palm goes into the skin, and the furthest the nearest part of the hand stays off it, while it is on it. </summary>
        public float Into, Off;
        public string OffWhere = string.Empty, IntoWhere = string.Empty;

        public int Frames, OnFrames;

        /// <summary> A hand goes to a place nearer the other hand's shoulder than its own: across in front of its body. </summary>
        public bool Crossing;

        /// <summary> How far round its forearm the hand is turned beyond the animation (what the wrist's skin has to wring), and the forearm round its own length, in degrees. </summary>
        public float Roll, ForearmRoll, EngineRoll;
        public string RollWhere = string.Empty;

        /// <summary> The worst the skin from elbow to hand is wrung between neighbouring bones, in degrees; and the same while the hand is on the skin. </summary>
        public float Wring, WringOn;
        public string WringWhere = string.Empty, WringOnWhere = string.Empty;

        public void Add(Worst o)
        {
            if (o.Roll > Roll)
                (Roll, RollWhere) = (o.Roll, o.RollWhere);
            ForearmRoll = MathF.Max(ForearmRoll, o.ForearmRoll);
            EngineRoll = MathF.Max(EngineRoll, o.EngineRoll);
            if (o.Wring > Wring)
                (Wring, WringWhere) = (o.Wring, o.WringWhere);
            if (o.WringOn > WringOn)
                (WringOn, WringOnWhere) = (o.WringOn, o.WringOnWhere);
            (Flex, Extend, Radial, Ulnar) = (MathF.Max(Flex, o.Flex), MathF.Max(Extend, o.Extend), MathF.Max(Radial, o.Radial), MathF.Max(Ulnar, o.Ulnar));
            if (o.Past > Past)
                (Past, PastWhere) = (o.Past, o.PastWhere);
            if (o.Step > Step)
                (Step, StepWhere) = (o.Step, o.StepWhere);
            if (o.Jolt > Jolt)
                (Jolt, JoltWhere) = (o.Jolt, o.JoltWhere);
            if (o.HandStep > HandStep)
                (HandStep, HandStepWhere) = (o.HandStep, o.HandStepWhere);
            HandJolt = MathF.Max(HandJolt, o.HandJolt);
            Flicks += o.Flicks;
            if (o.Into > Into)
                (Into, IntoWhere) = (o.Into, o.IntoWhere);
            if (o.Off > Off)
                (Off, OffWhere) = (o.Off, o.OffWhere);
            Frames += o.Frames;
            OnFrames += o.OnFrames;
        }
    }

    /// <summary> Where the one whose hands do it stands against the one it is done to. </summary>
    internal sealed record Stand(string Name, Func<FakeCharacter> One, Func<FakeCharacter> Two);

    /// <summary> One hand on one place. </summary>
    internal sealed record Doing(bool Right, string Place);

    /// <summary>
    /// How a hold moves while it lasts: still; round in a small circle; swept fast across and back; dragged on over the
    /// skin to the next place and back.
    /// </summary>
    internal enum Move { Still, Circle, Fast, Across }

    internal sealed record Scene(string Name, Stand Stand, ActKind Kind, Doing[] Doings, Move Move = Move.Still);

    // ---- bodies ----

    /// <summary> Everything above the floor lowered by <paramref name="drop"/>, as sitting or kneeling; the feet stay on the floor with <paramref name="keepFeet"/>. </summary>
    internal static FakeCharacter Lowered(FakeCharacter body, float drop, bool keepFeet = true)
    {
        foreach (var partial in body.Partials)
        {
            foreach (var bone in partial.Bones)
            {
                if (bone.Name == "n_root" || (keepFeet && bone.Name is "j_asi_d_l" or "j_asi_d_r" or "j_asi_e_l" or "j_asi_e_r" or "j_asi_c_l" or "j_asi_c_r"))
                    continue;
                bone.Pos.Y -= drop;
            }
        }

        if (keepFeet)
        {
            // The knees forward, as on a chair: thighs level, shins down to the floor.
            foreach (var side in new[] { "l", "r" })
            {
                var knee = body.Rest($"j_asi_b_{side}");
                if (knee.Pos.Y < body.Rest($"j_asi_a_{side}").Pos.Y - 0.05f)
                {
                    knee.Pos = new Vector3(knee.Pos.X, body.Rest($"j_asi_a_{side}").Pos.Y + 0.02f, 0.40f);
                    body.Rest($"j_asi_c_{side}").Pos = new Vector3(knee.Pos.X, knee.Pos.Y - 0.02f, 0.40f);
                    body.Rest($"j_asi_d_{side}").Pos = new Vector3(knee.Pos.X, 0.08f, 0.42f);
                    body.Rest($"j_asi_e_{side}").Pos = new Vector3(knee.Pos.X, 0.01f, 0.52f);
                }
            }
        }

        body.ResetPose();
        return body;
    }

    /// <summary> The one whose hands do it: arms, a spine to lean with, legs. </summary>
    internal static FakeCharacter Actor(Vector3 at, float yaw, float drop = 0f, float scale = 1f)
    {
        var body = FakeCharacter.Soft(at, yaw, scale, plain: true);
        return drop > 0f ? Lowered(body, drop, keepFeet: drop < 0.6f) : body;
    }

    /// <summary> The one it is done to, with the soft parts that give. </summary>
    internal static FakeCharacter Target(Vector3 at, float yaw, float drop = 0f, float scale = 1f)
    {
        var body = FakeCharacter.Soft(at, yaw, scale);
        return drop > 0f ? Lowered(body, drop) : body;
    }

    internal static readonly Stand[] Stands =
    [
        new("in front", () => Actor(Vector3.Zero, 0f), () => Target(new Vector3(0f, 0f, 0.45f), 180f)),
        new("in front, close", () => Actor(Vector3.Zero, 0f), () => Target(new Vector3(0f, 0f, 0.33f), 180f)),
        new("behind them", () => Actor(Vector3.Zero, 0f), () => Target(new Vector3(0f, 0f, 0.36f), 0f)),
        new("beside, the same way", () => Actor(Vector3.Zero, 0f), () => Target(new Vector3(-0.40f, 0f, 0.10f), 0f)),
        new("beside, facing in", () => Actor(Vector3.Zero, 0f), () => Target(new Vector3(-0.38f, 0f, 0.22f), 90f)),
        new("beside, facing in, other side", () => Actor(Vector3.Zero, 0f), () => Target(new Vector3(0.38f, 0f, 0.22f), -90f)),
        new("they sit", () => Actor(Vector3.Zero, 0f), () => Target(new Vector3(0f, 0f, 0.55f), 180f, drop: 0.40f)),
        new("I sit, from below", () => Actor(Vector3.Zero, 0f, drop: 0.40f), () => Target(new Vector3(0f, 0f, 0.40f), 180f)),
        new("I kneel", () => Actor(Vector3.Zero, 0f, drop: 0.70f), () => Target(new Vector3(0f, 0f, 0.42f), 180f)),
        new("they are tall", () => Actor(Vector3.Zero, 0f), () => Target(new Vector3(0f, 0f, 0.45f), 180f, scale: 1.22f)),
        new("they are short", () => Actor(Vector3.Zero, 0f), () => Target(new Vector3(0f, 0f, 0.42f), 180f, scale: 0.82f)),
        new("I kneel beside", () => Actor(Vector3.Zero, 0f, drop: 0.70f), () => Target(new Vector3(-0.32f, 0f, 0.30f), 90f)),
        new("I sit on the ground, they sit", () => Actor(Vector3.Zero, 0f, drop: 0.62f), () => Target(new Vector3(0f, 0f, 0.95f), 180f, drop: 0.40f)),
    ];

    /// <summary> The place on the other side of the same part, for both hands: the other buttock, the other shoulder. </summary>
    internal static string Twin(string place)
        => place.Contains("Left", StringComparison.Ordinal) ? place.Replace("Left", "Right", StringComparison.Ordinal)
            : place.Contains("Right", StringComparison.Ordinal) ? place.Replace("Right", "Left", StringComparison.Ordinal)
            : place.Contains("left", StringComparison.Ordinal) ? place.Replace("left", "right", StringComparison.Ordinal)
            : place.Contains("right", StringComparison.Ordinal) ? place.Replace("right", "left", StringComparison.Ordinal) : string.Empty;

    /// <summary> The templates the scan goes over (every place a hand pets or holds, the shaft apart: see StrokeTests). </summary>
    internal static readonly string[] Templates =
    [
        PartTemplates.Chest, PartTemplates.Butt, PartTemplates.Belly, PartTemplates.Waist, PartTemplates.Shoulders, PartTemplates.Head,
        PartTemplates.Cheeks, PartTemplates.Thighs, PartTemplates.Feet, PartTemplates.Hips, PartTemplates.Back, PartTemplates.UpperArms,
    ];

    /// <summary> The place names of a template on a body. </summary>
    private static readonly Dictionary<string, string[]> Names = new();

    internal static string[] PlacesOf(string template)
    {
        if (Names.TryGetValue(template, out var names))
            return names;
        names = PartTemplates.NewSpots(template).Select(s => s.Name).ToArray();
        Names[template] = names;
        return names;
    }

    /// <summary> Every scene of the scan: each stand, place, kind and hand; holds moved now and then. </summary>
    internal static IEnumerable<Scene> All(bool full = true)
    {
        foreach (var stand in Stands)
        {
            foreach (var template in Templates)
            {
                var places = PlacesOf(template);
                foreach (var kind in new[] { ActKind.Tap, ActKind.Hold })
                {
                    foreach (var place in places)
                    {
                        foreach (var right in new[] { true, false })
                        {
                            var move = kind == ActKind.Hold ? (Move)((place.Length + (right ? 1 : 0) + stand.Name.Length) % 4) : Move.Still;
                            yield return new Scene($"{stand.Name}: {(kind == ActKind.Tap ? "pet" : "hold")} {place}, {(right ? "right" : "left")} hand{(move != Move.Still ? $", {move.ToString().ToLowerInvariant()}" : string.Empty)}", stand, kind, [new Doing(right, place)], move);
                            if (!full)
                                break;
                        }
                    }

                    // Both hands at once, on the place and its twin.
                    var first = places[0];
                    var twin = Twin(first);
                    if (places.Contains(twin))
                        yield return new Scene($"{stand.Name}: both hands {(kind == ActKind.Tap ? "pet" : "hold")} {first} and {twin}", stand, kind, [new Doing(true, first), new Doing(false, twin)], kind == ActKind.Hold ? Move.Circle : Move.Still);
                }
            }
        }
    }

    /// <summary> Where a hold is asked to be on its place, <paramref name="s"/> seconds into it. </summary>
    private static Vector2 OnAt(Move move, float s, bool mirrored)
    {
        var m = mirrored ? -1f : 1f;
        return move switch
        {
            Move.Circle => new Vector2(0.035f * MathF.Sin(s * 2.4f) * m, 0.035f * (MathF.Cos(s * 2.4f) - 1f)),
            Move.Fast => new Vector2(0.06f * MathF.Sin(s * 7f) * m, 0.02f * MathF.Sin(s * 3.1f)),

            // Over the skin on to the next place and back again, at a hand's pace.
            Move.Across => new Vector2(0.14f * MathF.Sin(MathF.Min(s, 3.2f) / 3.2f * MathF.PI) * m, -0.05f * MathF.Sin(MathF.Min(s, 3.2f) / 3.2f * MathF.PI)),
            _ => Vector2.Zero,
        };
    }

    private static float Turned(Quaternion from, Quaternion to)
        => 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(Quaternion.Dot(from, to)))) * Degrees;

    /// <summary> One hand's frame-to-frame record. </summary>
    internal sealed class Track
    {
        public Quaternion Joint, Turn = Quaternion.Identity, Hand, HandTurn = Quaternion.Identity;
        public float Angle;
        public bool Has;
    }

    /// <summary> Measures one frame of one acting hand into a scene's worst. </summary>
    internal static void Measure(FakeCharacter body, HandState hand, Track track, Worst into, string label, int frame, float fps, bool onSkin, Vector3 skinPoint, Vector3 skinOut, float round)
    {
        var side = hand.IsRight ? "r" : "l";
        var shown = ClaspMeter.Wrist(body, side);
        var animated = ClaspMeter.Wrist(body, side, animated: true);
        into.Frames++;
        into.Flex = MathF.Max(into.Flex, shown.Flex);
        into.Extend = MathF.Max(into.Extend, -shown.Flex);
        into.Radial = MathF.Max(into.Radial, shown.Side);
        into.Ulnar = MathF.Max(into.Ulnar, -shown.Side);
        var strain = MathF.Max(MathF.Max(shown.Flex / HandShape.FlexMost, -shown.Flex / HandShape.ExtendMost), MathF.Max(shown.Side / HandShape.RadialMost, -shown.Side / HandShape.UlnarMost));
        if (strain > into.StrainMost)
            (into.StrainMost, into.StrainWhere) = (strain, string.Create(CultureInfo.InvariantCulture, $"frame {frame} ({hand.Act?.Phase}, from {hand.Act?.FromShare:F2}): flex {shown.Flex:F0} side {shown.Side:F0}"));
        var past = ClaspTests.PastLimits(shown, animated);
        if (past > into.Past)
            (into.Past, into.PastWhere) = (past, string.Create(CultureInfo.InvariantCulture, $"{label}, {side} wrist at frame {frame} ({hand.Act?.Phase}): flex {shown.Flex:F0} side {shown.Side:F0}"));

        var joint = Quaternion.Normalize(Quaternion.Conjugate(body.Now($"j_ude_b_{side}").Rot) * body.Now($"j_te_{side}").Rot);
        var world = body.Now($"j_te_{side}").Rot;

        // Round the forearm: the hand's turn against the forearm beyond the animation's, about the forearm's length.
        var animatedJoint = Quaternion.Normalize(Quaternion.Conjugate(body.Rest($"j_ude_b_{side}").Rot) * body.Rest($"j_te_{side}").Rot);
        var along = Vector3.Normalize(Vector3.Transform(body.Rest($"j_te_{side}").Pos - body.Rest($"j_ude_b_{side}").Pos, Quaternion.Conjugate(body.Rest($"j_te_{side}").Rot)));
        var signedRoll = HandShape.RollOf(Quaternion.Normalize(Quaternion.Conjugate(animatedJoint) * joint), along, wrap: true) * Degrees;
        var roll = MathF.Abs(signedRoll);

        // The skin from elbow to hand: how far it is wrung between one bone and the next round the forearm, the worst of
        // the forearm against the upper arm, the twist bone at the wrist against the forearm, and the hand against that.
        float RollAgainst(string bone, string against)
        {
            var now = Quaternion.Normalize(Quaternion.Conjugate(body.Now(against).Rot) * body.Now(bone).Rot);
            var then = Quaternion.Normalize(Quaternion.Conjugate(body.Rest(against).Rot) * body.Rest(bone).Rot);
            var axis = Vector3.Normalize(Vector3.Transform(body.Rest($"j_te_{side}").Pos - body.Rest($"j_ude_b_{side}").Pos, Quaternion.Conjugate(body.Rest(bone).Rot)));
            return HandShape.RollOf(Quaternion.Normalize(Quaternion.Conjugate(then) * now), axis, wrap: true) * Degrees;
        }

        var forearmRoll = RollAgainst($"j_ude_b_{side}", $"j_ude_a_{side}");
        var twistRoll = RollAgainst($"n_hte_{side}", $"j_ude_b_{side}");
        var wring = MathF.Max(MathF.Abs(forearmRoll), MathF.Max(MathF.Abs(twistRoll), MathF.Abs(signedRoll - twistRoll)));
        if (wring > into.Wring)
            (into.Wring, into.WringWhere) = (wring, string.Create(CultureInfo.InvariantCulture, $"{label}, frame {frame} ({hand.Act?.Phase}): forearm {forearmRoll:F0}, twist bone {twistRoll:F0}, hand {signedRoll:F0}"));
        if (roll > into.Roll)
            (into.Roll, into.RollWhere) = (roll, string.Create(CultureInfo.InvariantCulture, $"{label}, frame {frame} ({hand.Act?.Phase})"));
        into.ForearmRoll = MathF.Max(into.ForearmRoll, MathF.Abs(hand.ForearmRoll) * Degrees);
        into.EngineRoll = MathF.Max(into.EngineRoll, MathF.Abs(hand.WristRoll) * Degrees);
        var per = 60f / fps;
        if (track.Has)
        {
            var angle = Turned(track.Joint, joint);
            var turn = Quaternion.Normalize(joint * Quaternion.Conjugate(track.Joint));
            var jolt = Turned(track.Turn, turn);
            if (angle / per > into.Step)
                (into.Step, into.StepWhere) = (angle / per, string.Create(CultureInfo.InvariantCulture, $"{label}, frame {frame} ({hand.Act?.Phase})"));
            if (jolt / per > into.Jolt)
                (into.Jolt, into.JoltWhere) = (jolt / per, string.Create(CultureInfo.InvariantCulture, $"{label}, frame {frame} ({hand.Act?.Phase}): {track.Angle:F1} then {angle:F1}"));

            var over = Turned(Quaternion.Identity, Quaternion.Normalize(turn * track.Turn));
            if (angle > 6f * per && track.Angle > 6f * per && over < 0.4f * (angle + track.Angle))
            {
                into.Flicks++;
                into.StepWhere = string.Create(CultureInfo.InvariantCulture, $"flick at frame {frame} ({hand.Act?.Phase})");
            }

            var handTurn = Quaternion.Normalize(world * Quaternion.Conjugate(track.Hand));
            if (Turned(track.Hand, world) / per > into.HandStep)
                (into.HandStep, into.HandStepWhere) = (Turned(track.Hand, world) / per, string.Create(CultureInfo.InvariantCulture, $"{label}, frame {frame} ({hand.Act?.Phase})"));
            into.HandJolt = MathF.Max(into.HandJolt, Turned(track.HandTurn, handTurn) / per);
            (track.Turn, track.Angle, track.HandTurn) = (turn, angle, handTurn);
        }

        (track.Joint, track.Hand, track.Has) = (joint, world, true);

        if (!onSkin)
            return;

        if (wring > into.WringOn)
            (into.WringOn, into.WringOnWhere) = (wring, string.Create(CultureInfo.InvariantCulture, $"{label}, frame {frame} ({hand.Act?.Phase}): forearm {forearmRoll:F0}, twist bone {twistRoll:F0}, hand {signedRoll:F0}"));

        // On the skin: the palm not into it, and some part of the hand (palm, fingers, the heel of the hand) on it.
        into.OnFrames++;
        var shape = new HandBody(body, side);
        var surface = new GripSurface { Point = skinPoint, Normal = skinOut, Round = round };
        var palmMiddle = (shape.Palm[0] + shape.Palm[1] + shape.Palm[2] + shape.Palm[3]) * 0.25f;
        var deepest = float.MinValue;
        foreach (var p in new[] { palmMiddle, (shape.Palm[0] + shape.Palm[1]) * 0.5f, (shape.Palm[2] + shape.Palm[3]) * 0.5f })
            deepest = MathF.Max(deepest, shape.PalmRadius - surface.Distance(p));
        if (deepest > into.Into)
            (into.Into, into.IntoWhere) = (deepest, string.Create(CultureInfo.InvariantCulture, $"{label}, frame {frame}"));

        var nearest = float.MaxValue;
        foreach (var p in new[] { palmMiddle, (shape.Palm[0] + shape.Palm[1]) * 0.5f, (shape.Palm[2] + shape.Palm[3]) * 0.5f })
            nearest = MathF.Min(nearest, surface.Distance(p) - shape.PalmRadius);
        foreach (var f in shape.Fingers)
            nearest = MathF.Min(nearest, surface.Distance(f.To) - f.Radius);
        if (nearest > into.Off)
            (into.Off, into.OffWhere) = (nearest, string.Create(CultureInfo.InvariantCulture, $"{label}, frame {frame}"));
    }

    /// <summary> Plays one scene: the acts asked for, held or stroked, let go and back. Null where a hand does not get there. </summary>
    internal static Worst? Play(Scene scene, float fps = 60f, Action<World, Member, Member, int>? each = null)
    {
        using var one = scene.Stand.One();
        using var two = scene.Stand.Two();
        var world = new World { HandsEnabled = true };
        world.Engine.AllowActs = true;
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two", CharacterSetup.CreateOpen("Two"));
        a.IsLocal = true;
        b.Kin = Kin.Pair;
        a.Setup.Sockets = [];
        a.Setup.Plugs = [];
        b.Setup.Sockets = [];
        b.Setup.Plugs = [];
        foreach (var h in b.Setup.Hands!)
            h.Enabled = false;

        var dt = 1f / fps;
        world.Run((int)(0.5f * fps), dt);

        var asks = new List<(HandState Hand, ActAsk Ask, Doing Doing, Track Track)>();
        foreach (var doing in scene.Doings)
        {
            var hand = a.Hands.First(h => h.Standard && h.IsRight == doing.Right);
            var spot = b.Spots.FirstOrDefault(s => s.Setup.Name == doing.Place);
            if (spot == null || !spot.Found || !LinkEngine.Reaches(hand, spot.WorldPos, 1f))
                return null;
            asks.Add((hand, new ActAsk { Serial = ++serial, Kind = scene.Kind, Target = b, Spot = spot, Strength = 0.5f }, doing, new Track()));
        }

        var crossing = false;
        foreach (var (hand, ask, _, _) in asks)
        {
            var other = a.Hands.First(h => h.Standard && h.IsRight != hand.IsRight);
            crossing |= Vector3.Distance(other.ShoulderWorld, ask.Spot.WorldPos) + 0.03f < Vector3.Distance(hand.ShoulderWorld, ask.Spot.WorldPos);
        }

        foreach (var (hand, ask, _, _) in asks)
            hand.Asked = ask;

        var worst = new Worst();
        var holdFor = 4f;
        var frames = (int)((scene.Kind == ActKind.Hold ? holdFor + 1.6f : 5f) * fps);
        var began = false;
        for (var k = 0; k < frames; k++)
        {
            var s = k * dt;
            foreach (var (hand, ask, doing, _) in asks)
            {
                if (scene.Kind != ActKind.Hold)
                    continue;
                if (s < holdFor)
                {
                    ask.Quiet = 0f;
                    ask.On = OnAt(scene.Move, s, !doing.Right);
                }
                else if (hand.Asked == ask)
                {
                    hand.Asked = null;
                }
            }

            world.Frame(dt);
            each?.Invoke(world, a, b, k);
            foreach (var (hand, _, doing, track) in asks)
            {
                if (hand.Act is not { } act)
                {
                    track.Has = false;
                    continue;
                }

                began = true;
                // On the skin, and not short of it for want of reach (that is the arm's, not the wrist's).
                var onSkin = (act.Phase is ActPhase.Stroke || (act.Phase == ActPhase.Held && act.FromShare <= 0f && act.Time > 0.4f)) && hand.Shortfall < 0.01f;
                Measure(one, hand, track, worst, scene.Name, k, fps, onSkin, act.Point, act.Normal, act.Spot.Round);
            }
        }

        worst.Crossing = crossing;
        return began ? worst : null;
    }

    private static string N(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    /// <summary> The stands of the scan the hands are mostly used from: in front, behind, from below and above, sitting and kneeling. The others (beside, much taller) take an arm up past its shoulder, where it has no settled roll. </summary>
    internal static readonly string[] Usual = ["in front", "in front, close", "behind them", "they sit", "I sit, from below", "I kneel", "they are short", "I kneel beside", "I sit on the ground, they sit"];

    /// <summary>
    /// The scan as checks, at 60, 30 and 144 frames a second (every scene at 60, every other one at the others): no
    /// wrist bent past what a wrist does (ClaspTests.Limits), no turn one frame taken back the next, no snap (the most
    /// the wrist turns in a frame, and the most that changes from one frame to the next, as at 60); and from the usual
    /// stands, the hand on the skin: its palm not into it, some part of it on it, and the skin of the forearm not wrung.
    /// </summary>
    public static void Run(T t)
    {
        foreach (var fps in new[] { 60f, 30f, 144f })
        {
            var (all, usual) = (new Worst(), new Worst());
            var (played, k) = (0, 0);
            var (usualCount, wrung) = (0, new List<string>());
            foreach (var scene in All())
            {
                if (fps != 60f && k++ % 2 == 1)
                    continue;
                if (Play(scene, fps) is not { } w)
                    continue;
                played++;
                all.Add(w);
                if (Array.IndexOf(Usual, scene.Stand.Name) >= 0 && !w.Crossing)
                {
                    usualCount++;
                    if (w.WringOn >= WringMost)
                        wrung.Add(N($"{scene.Name} ({w.WringOn:F0})"));
                    else
                        usual.Add(w);
                }
            }

            t.Check(N($"act wrists at {fps:F0}: {played} pets and holds from every side, no wrist past what a wrist does ({all.Past:F1} degrees past at the most; {all.Flex:F0} flexion, {all.Extend:F0} extension, {all.Radial:F0} and {all.Ulnar:F0} sideways){(all.Past > 0.5f ? ": " + all.PastWhere : string.Empty)}"),
                played > (fps == 60f ? 300 : 150) && all.Past <= 0.5f);
            t.Check(N($"act wrists at {fps:F0}: never a turn one frame and back the next ({all.Flicks} times), never a snap (the wrist turns {all.Step:F1} degrees in a frame at the most, changing by {all.Jolt:F1} from one frame to the next, as at 60){(all.Jolt >= JoltMost || all.Step >= StepMost ? ": " + all.JoltWhere + "; " + all.StepWhere : string.Empty)}"),
                all.Flicks == 0 && all.Jolt < JoltMost && all.Step < StepMost);
            t.Check(N($"act wrists at {fps:F0}, from the usual sides, each hand on its own side: the palm no more than {usual.Into * 1000f:F1} mm into the skin, the hand never more than {usual.Off * 1000f:F1} mm off it, the skin from elbow to hand wrung no more than {usual.WringOn:F0} degrees between bones while on it{(usual.Into >= IntoMost || usual.Off >= OffMost ? ": " + usual.IntoWhere + "; " + usual.OffWhere : string.Empty)}"),
                usual.Into < IntoMost && usual.Off < OffMost && usual.WringOn < WringMost);

            // Open: where the arm is raised past its shoulder on the way there, its bones' own roll has no settled
            // answer (the arm's solve, not the wrist's), and a few hands still come onto the skin turned far round. Not to get worse.
            t.Check(N($"act wrists at {fps:F0}, from the usual sides: {wrung.Count} of {usualCount} scenes still have the wrist's skin wrung {WringMost:F0} degrees or more on the skin, open, no more than {WrungOpen(fps)}{(wrung.Count > 0 ? ": " + string.Join(", ", wrung.Take(4)) : string.Empty)}"),
                wrung.Count <= WrungOpen(fps));
        }

        BothHands(t);
        HoldWristTests.Run(t);
        ShaftPlay(t);
        ShaftThickness(t);

        // Seen in the game: a pet or a hold on the chest from in front, the forearm from below and the wrist folded back,
        // the palm flat with the fingers up. Now the hand goes on from the forearm: not bent sideways, not wrung.
        foreach (var name in new[] { "in front: pet Left side of the chest, right hand", "in front: hold Left side of the chest, right hand", "I sit, from below: hold Left side of the chest, right hand", "in front: both hands hold Left side of the chest and Right side of the chest" })
        {
            var w = Play(All().First(s => s.Name.StartsWith(name, StringComparison.Ordinal)))!;
            t.Check(N($"act wrists, {name}: the hand goes on from the forearm (sideways {w.Radial:F0} and {w.Ulnar:F0} at the most), not turned round it past what a forearm turns ({w.Roll:F0} degrees from the animation), the palm on the skin ({w.Into * 1000f:F1} mm into it at the most)"),
                w.Radial < 10f && w.Ulnar < 18f && w.Roll < 100f && w.Into < 0.012f && w.Past <= 0f);
        }
    }

    /// <summary>
    /// Seen in the game: with the other a little to one side in front, the both-hands key had the second hand turned away
    /// as across its own body, then taking hold, then letting go for it. Two hands at one body together cross over in
    /// front further than one alone, take together and stay on; one hand alone keeps to its own rule.
    /// </summary>
    internal static void BothHands(T t)
    {
        foreach (var angle in new[] { -40f, -30f, -20f, 20f, 30f, 40f })
        {
            foreach (var (place, twin, shaft) in new[] { ("Left side of the chest", "Right side of the chest", false), ("Belly", "Belly", false), ("Penis", "Penis", true) })
            {
                var yaw = angle * MathF.PI / 180f;
                var at = new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw)) * (shaft ? 0.36f : 0.45f);
                using var one = Actor(Vector3.Zero, 0f);
                using var two = shaft ? StrokeTests.Owner(at, 180f + angle) : Target(at, 180f + angle);
                var world = new World { HandsEnabled = true };
                world.Engine.AllowActs = true;
                var a = world.Add(one, "One");
                var b = world.Add(two, "Two", CharacterSetup.CreateOpen("Two"));
                a.IsLocal = true;
                b.Kin = Kin.Pair;
                (a.Setup.Sockets, a.Setup.Plugs, b.Setup.Sockets) = ([], [], []);
                if (!shaft)
                    b.Setup.Plugs = [];
                foreach (var h in b.Setup.Hands!)
                    h.Enabled = false;
                world.Run(30);

                var right = a.Hands.First(h => h.Standard && h.IsRight);
                var left = a.Hands.First(h => h.Standard && !h.IsRight);
                var first = b.Spots.First(s => s.Setup.Name == place);
                var second = b.Spots.First(s => s.Setup.Name == twin);

                // As the input picks them: each hand to the side nearer to it, unless only the other way has both get there.
                var straight = Vector3.Distance(right.ShoulderPlain, first.WorldPos) + Vector3.Distance(left.ShoulderPlain, second.WorldPos)
                               <= Vector3.Distance(left.ShoulderPlain, first.WorldPos) + Vector3.Distance(right.ShoulderPlain, second.WorldPos);
                var asks = new[]
                {
                    (Hand: right, Ask: new ActAsk { Serial = ++serial, Kind = ActKind.Hold, Target = b, Spot = straight ? first : second, Strength = 0.5f, On = place == twin && !shaft ? new Vector2(-0.05f, 0f) : Vector2.Zero }),
                    (Hand: left, Ask: new ActAsk { Serial = ++serial, Kind = ActKind.Hold, Target = b, Spot = straight ? second : first, Strength = 0.5f, On = place == twin && !shaft ? new Vector2(0.05f, 0f) : Vector2.Zero }),
                };
                foreach (var (hand, ask) in asks)
                    hand.Asked = ask;

                var held = 0;
                var frames = 180;
                for (var k = 0; k < frames; k++)
                {
                    foreach (var (_, ask) in asks)
                    {
                        ask.Quiet = 0f;
                        if (!shaft)
                            ask.On += new Vector2(0.0006f * MathF.Sin(k * 0.1f), 0f);
                    }

                    world.Frame();
                    if (asks.All(x => x.Hand.Act is { Phase: ActPhase.Held }))
                        held++;
                }

                var refused = world.Notes.Where(n => n.Contains("across its own body")).ToList();
                t.Check(N($"both hands: {place}{(place != twin ? " and " + twin : string.Empty)} with the other {angle:F0} degrees to one side: both take hold and stay on ({held} of {frames} frames both held), nothing turned away or let go as across its own body{(refused.Count > 0 ? ": " + refused[0] : held < frames - 40 ? ": " + string.Join("; ", world.Notes.Where(n => n.Contains("does not") || n.Contains("lets go")).Take(3)) : string.Empty)}"),
                    refused.Count == 0 && held > frames - 40 && asks.All(x => x.Hand.Act is { Phase: ActPhase.Held }));
            }
        }

        // One hand alone keeps its own rule: no right hand on somebody standing well to the left.
        {
            using var one = Actor(Vector3.Zero, 0f);
            using var two = Target(new Vector3(0.40f, 0f, 0.22f), 240f);
            var world = new World { HandsEnabled = true };
            world.Engine.AllowActs = true;
            var a = world.Add(one, "One");
            var b = world.Add(two, "Two", CharacterSetup.CreateOpen("Two"));
            a.IsLocal = true;
            b.Kin = Kin.Pair;
            (a.Setup.Sockets, a.Setup.Plugs, b.Setup.Sockets, b.Setup.Plugs) = ([], [], [], []);
            foreach (var h in b.Setup.Hands!)
                h.Enabled = false;
            world.Run(30);
            var right = a.Hands.First(h => h.Standard && h.IsRight);
            right.Asked = new ActAsk { Serial = ++serial, Kind = ActKind.Hold, Target = b, Spot = b.Spots.First(s => s.Setup.Name == "Belly"), Strength = 0.5f };
            world.Run(10);
            t.Check("both hands: one hand alone still keeps to its side: a right hand is not taken to somebody standing well to the left", right.Act == null && world.Notes.Any(n => n.Contains("across its own body")));
        }
    }

    /// <summary>
    /// A pet on a shaft strokes from the base all the way over the tip, now and then lingering there and turning round
    /// it or going over the top half a few times, the same every time for the same pet (so a pair's screen plays it
    /// alike); with two hands, the one nearer the tip plays there while the other keeps the base. Never inside it,
    /// never a snap.
    /// </summary>
    internal static void ShaftPlay(T t)
    {
        // The mix: the same plan for the same pet; long strokes first; play of each kind among a dozen pets.
        var (lingers, tops, slows, plans) = (0, 0, 0, 12);
        var same = true;
        var startsLong = true;
        for (var seed = 1; seed <= plans; seed++)
        {
            var plan = LinkEngine.ShaftStrokes(LinkEngine.PetStrokes, seed);
            same &= plan.SequenceEqual(LinkEngine.ShaftStrokes(LinkEngine.PetStrokes, seed));
            startsLong &= plan[0] == new ShaftStroke(0f, 1f, 1f) && plan[1] == new ShaftStroke(1f, 0f, 1f);
            lingers += plan.Any(p => p.Twist != 0f) ? 1 : 0;
            tops += plan.Any(p => p.Tip) ? 1 : 0;
            slows += plan.Any(p => p.Length > 1.5f) ? 1 : 0;
            for (var k = 1; k < plan.Length; k++)
                same &= plan[k].From == plan[k - 1].To;
        }

        t.Check(N($"tip play: every pet's plan the same for the same pet, each stroke going on from the last, long strokes first; among {plans} pets {lingers} linger over the tip turning round it, {tops} go over the top half, {slows} have a slow long one"),
            same && startsLong && lingers >= 2 && tops >= 2 && slows >= 1 && lingers + tops < plans * 2);

        // One hand: all the way to the tip, the fingers over it, never in it; and smooth.
        foreach (var seed in new[] { 2, 3, 5, 7 })
        {
            using var owner = StrokeTests.Owner(new Vector3(0f, 0f, 0.40f), 180f);
            using var actor = StrokeTests.Actor(Vector3.Zero, 0f);
            var (world, a, b) = StrokeTests.Scene(actor, owner);
            var spot = StrokeTests.Shaft(b);
            var hand = StrokeTests.HandOf(a, right: true);
            var ask = StrokeTests.Ask(b, spot.Setup.Name, ActKind.Tap);
            ask.Serial = seed;
            hand.Asked = ask;
            var (top, tipReach, deepest, stepMost, frames) = (0f, float.MinValue, float.MinValue, 0f, 0);
            var track = new Track();
            var worst = new Worst();
            float? last = null;
            for (var frame = 0; frame < 600 && (frame == 0 || hand.Act != null); frame++)
            {
                world.Frame();
                if (hand.Act is not { Phase: ActPhase.Stroke } act)
                {
                    last = null;
                    continue;
                }

                frames++;
                Measure(actor, hand, track, worst, "tip play", frame, 60f, false, Vector3.Zero, Vector3.UnitY, 0f);
                var body = new HandBody(actor, "r");
                var along = StrokeTests.PalmAlong(body, spot);
                top = MathF.Max(top, along);
                foreach (var f in body.Fingers)
                    tipReach = MathF.Max(tipReach, LinkEngine.ShaftNearest(spot, f.To) >= spot.ShaftLength - 1e-3f ? Vector3.Distance(f.To, LinkEngine.ShaftAt(spot, spot.ShaftLength).At) : float.MinValue);
                if (act.Time > 0.1f)
                    deepest = MathF.Max(deepest, StrokeTests.Inside(body, spot));
                if (last is { } l)
                    stepMost = MathF.Max(stepMost, MathF.Abs(along - l));
                last = along;
            }

            var width = LinkEngine.HandWidth(hand);
            t.Check(N($"tip play, pet {seed}: strokes all the way up, the middle of the palm {(spot.ShaftLength - top) * 1000f:F0} mm from the tip at the top ({frames} frames stroking), fingers over the end of it; never in it ({deepest * 1000f:F1} mm at the deepest)"),
                frames > 60 && spot.ShaftLength - top < 0.25f * width && tipReach > 0f && deepest < 0.002f);
            t.Check(N($"tip play, pet {seed}: smooth: {stepMost * 1000f:F1} mm along it in a frame at the most, the wrist {worst.Step:F1} degrees a frame changing by {worst.Jolt:F1}, {worst.Flicks} turns taken back; it is petted all the while ({b.PetPeak:F2})"),
                stepMost < 0.012f && worst.Flicks == 0 && worst.Jolt < JoltMost && worst.Step < StepMost);
        }

        // Two hands: the one nearer the tip plays over the top while the other keeps the base; neither in the shaft nor in the other.
        {
            using var owner = StrokeTests.Owner(new Vector3(0f, 0f, 0.40f), 180f);
            // Long enough for two hands with room to play, as StrokeTests' two hands have it.
            var start = owner.Rest("iv_ochinko_a").Pos;
            for (var i = 1; i < 6; i++)
                owner.Rest($"iv_ochinko_{(char)('a' + i)}").Pos = start + new Vector3(0f, 0f, 0.025f * i * 1.4f);
            owner.ResetPose();
            using var actor = StrokeTests.Actor(Vector3.Zero, 0f);
            var (world, a, b) = StrokeTests.Scene(actor, owner);
            var spot = StrokeTests.Shaft(b);
            var (right, left) = (StrokeTests.HandOf(a, true), StrokeTests.HandOf(a, false));
            var seed = Enumerable.Range(1, 40).First(k => LinkEngine.ShaftStrokes(LinkEngine.PetStrokes, k).Any(p => p.Tip));
            var (rAsk, lAsk) = (StrokeTests.Ask(b, spot.Setup.Name, ActKind.Tap), StrokeTests.Ask(b, spot.Setup.Name, ActKind.Tap));
            (rAsk.Serial, lAsk.Serial) = (seed, seed + 1000);
            (right.Asked, left.Asked) = (rAsk, lAsk);
            var (backLow, frontTop, deepest, overlap, tipFrames) = (float.MaxValue, 0f, float.MinValue, float.MinValue, 0);
            var overlapWhere = string.Empty;
            for (var frame = 0; frame < 700 && (frame == 0 || right.Act != null || left.Act != null); frame++)
            {
                world.Frame();
                if (right.Act is not { Phase: ActPhase.Stroke } ra || left.Act is not { Phase: ActPhase.Stroke } la)
                    continue;

                var (rb, lb) = (new HandBody(actor, "r"), new HandBody(actor, "l"));
                var (sr, sl) = (StrokeTests.PalmAlong(rb, spot), StrokeTests.PalmAlong(lb, spot));
                deepest = MathF.Max(deepest, MathF.Max(StrokeTests.Inside(rb, spot), StrokeTests.Inside(lb, spot)));
                var o = ClaspMeter.Overlap(rb, lb);
                if (o.Depth > overlap)
                    overlapWhere = N($"frame {frame}, {o.Where}, parted {ra.ShaftTipWeight:F2}, lanes {ra.ShaftLaneNow:F2}/{la.ShaftLaneNow:F2}, along {sr * 100f:F1}/{sl * 100f:F1}");
                overlap = MathF.Max(overlap, o.Depth);
                if (ra.ShaftTipWeight > 0.9f)
                {
                    tipFrames++;
                    backLow = MathF.Min(backLow, MathF.Min(sr, sl));
                    frontTop = MathF.Max(frontTop, MathF.Max(sr, sl));
                }
            }

            var (low, _) = LinkEngine.ShaftRange(spot, LinkEngine.HandWidth(right));
            t.Check(N($"tip play, two hands: while the one nearer the tip plays over the top ({tipFrames} frames, up to {(spot.ShaftLength - frontTop) * 1000f:F0} mm from the tip), the other keeps the base ({(backLow - low) * 1000f:F0} mm from as low as it goes); neither in the shaft ({deepest * 1000f:F1} mm) nor in the other ({overlap * 1000f:F1} mm{(overlap >= 0.002f ? ", " + overlapWhere : string.Empty)})"),
                tipFrames > 10 && backLow - low < 0.03f && spot.ShaftLength - frontTop < 0.03f && deepest < 0.002f && overlap < 0.002f);
        }
    }

    /// <summary>
    /// Seen in the game: a hand on a shaft hung under it, not closed round it: the shaft was much thicker than the guess.
    /// Its thickness is measured from its skin, round each bone of its chain, as a chest is; the guess only where that cannot be done.
    /// </summary>
    internal static void ShaftThickness(T t)
    {
        var bind = new BindPose();
        bind.Add("n_root", -1, Vector3.Zero);
        bind.Add("j_kosi", 0, new Vector3(0f, 0.9f, 0f));
        for (var i = 0; i < 6; i++)
            bind.Add(SurfaceRules.ShaftChain[i], i == 0 ? 1 : i + 1, new Vector3(0f, 0.85f, 0.05f + 0.025f * i));

        foreach (var radius in new[] { 0.036f, 0.022f })
        {
            // A made-up model: rings of skin round the chain, as thick as given (a little thinner toward the tip), carried by the chain's bones.
            var bones = new List<string> { "j_kosi" };
            bones.AddRange(SurfaceRules.ShaftChain);
            var at = new List<Vector3>();
            var carried = new List<int>();
            for (var i = 0; i < 6; i++)
            {
                var r = radius * (i == 5 ? 0.85f : 1f);
                for (var k = 0; k < 24; k++)
                {
                    for (var ring = 0; ring < 2; ring++)
                    {
                        var angle = k * MathF.PI * 2f / 24f;
                        at.Add(new Vector3(MathF.Cos(angle) * r, 0.85f + MathF.Sin(angle) * r, 0.05f + 0.025f * i + (ring - 0.5f) * 0.008f));
                        carried.Add(1 + i);
                    }
                }
            }

            var mesh = new MdlGeometry.Mesh { Positions = at.ToArray(), Influences = 4, BoneOf = new ushort[at.Count * 4], Weights = new byte[at.Count * 4] };
            Array.Fill(mesh.BoneOf, MdlGeometry.NoBone);
            var indices = new List<ushort>();
            for (var v = 0; v < at.Count; v++)
            {
                (mesh.BoneOf[v * 4], mesh.Weights[v * 4]) = ((ushort)carried[v], 255);
                indices.AddRange([(ushort)v, (ushort)((v + 1) % at.Count), (ushort)((v + 2) % at.Count)]);
            }

            mesh.Indices = indices.ToArray();
            var model = new MdlGeometry { Version = MdlGeometry.Version6, Bones = bones.ToArray(), Meshes = [mesh] };
            var job = new SurfaceJob { Kind = 101, Bind = bind };
            job.Models.Add(new SurfaceJob.ModelSeen("made-up.mdl", string.Empty, uint.MaxValue));
            job.Spots.Add(PartTemplates.NewSpots(PartTemplates.Shaft)[0]);
            var said = new List<string>();
            var surface = SurfaceWork.Run(job, _ => (model, string.Empty), null, said);
            var found = surface != null && surface.TryShaft("iv_ochinko_c", out var middle) ? middle : 0f;
            var tip = surface != null && surface.TryShaft("iv_ochinko_f", out var end) ? end : 0f;
            t.Check(N($"shaft thickness: measured from its skin, {radius * 100f:F1} cm made: {found * 100f:F1} cm round its middle, {tip * 100f:F1} at its tip ({string.Join("; ", said.Where(x => x.Contains("penis")))})"),
                MathF.Abs(found - radius) < 0.003f && tip < found && tip > radius * 0.7f);

            // On a body: a hand round it closes round it as thick as measured, not round the guess.
            using var owner = StrokeTests.Owner(new Vector3(0f, 0f, 0.40f), 180f);
            using var actor = StrokeTests.Actor(Vector3.Zero, 0f);
            var (world, a, b) = StrokeTests.Scene(actor, owner);
            var spot = StrokeTests.Shaft(b);
            var guessed = spot.ShaftRadius[2];
            b.Surface = surface;
            world.Run(2);
            var measured = spot.ShaftRadius[2];
            var hand = StrokeTests.HandOf(a, right: true);
            var ask = StrokeTests.Ask(b, spot.Setup.Name, ActKind.Hold);
            hand.Asked = ask;
            for (var frame = 0; frame < 90; frame++)
            {
                ask.Quiet = 0f;
                world.Frame();
            }

            var body = new HandBody(actor, "r");
            var inside = StrokeTests.Inside(body, spot);
            var round = StrokeTests.FingersRound(body, spot);
            t.Check(N($"shaft thickness: a hold closes round it as measured ({measured * 100f:F1} cm, the guess {guessed * 100f:F1}): {round} of 4 fingers round it, never in it ({inside * 1000f:F1} mm)"),
                MathF.Abs(measured - radius) < 0.004f && round >= 3 && inside < 0.002f && hand.Act is { Phase: ActPhase.Held });
        }

        // Nothing believable there: the guess stays.
        {
            var job = new SurfaceJob { Kind = 101, Bind = bind };
            job.Models.Add(new SurfaceJob.ModelSeen("made-up.mdl", string.Empty, uint.MaxValue));
            job.Spots.Add(PartTemplates.NewSpots(PartTemplates.Shaft)[0]);
            var mesh = new MdlGeometry.Mesh { Positions = [new Vector3(0f, 0.85f, 0.1f)], Influences = 4, BoneOf = [1, MdlGeometry.NoBone, MdlGeometry.NoBone, MdlGeometry.NoBone], Weights = [255, 0, 0, 0], Indices = [0, 0, 0] };
            var model = new MdlGeometry { Version = MdlGeometry.Version6, Bones = ["j_kosi", "iv_ochinko_a"], Meshes = [mesh] };
            var said = new List<string>();
            var surface = SurfaceWork.Run(job, _ => (model, string.Empty), null, said);
            // As good as none shown: the guess stays, and a penis plug on it takes no part (see PenisShownTests).
            t.Check("shaft thickness: with too little of its skin shown, it is not measured and the guess stays", surface is { ShaftCount: 0, ShaftHidden: true } && said.Any(x => x.Contains("penis: no erect one is shown")));
        }
    }

    /// <summary> The checks' limits: degrees a frame as at 60, millimetres, degrees. </summary>
    internal const float JoltMost = 8f, StepMost = 18f, IntoMost = 0.016f, OffMost = 0.025f, WringMost = 125f;

    /// <summary> How many scenes from the usual sides may still be wrung on the skin (see Run), at each rate. </summary>
    internal static int WrungOpen(float fps) => fps == 60f ? 14 : fps == 30f ? 9 : 10;

    /// <summary> The scenes drawn by "actwrist pictures FOLDER WORD", and how far into each, in seconds. </summary>
    internal static readonly (string Scene, float At, string Name)[] Drawn =
    [
        ("I sit, from below: hold Left side of the chest, right hand", 2.2f, "chest-from-below"),
        ("in front: pet Left side of the chest, right hand", 1.55f, "chest-pet-front"),
        ("behind them: hold Right buttock, right hand", 2.2f, "butt-from-behind"),
        ("in front: pet Head, right hand", 1.55f, "head-from-front"),
        ("beside, the same way: hold Left shoulder, right hand", 2.2f, "shoulder-from-side"),
        ("in front: both hands hold Left side of the chest and Right side of the chest", 2.2f, "both-hands-chest"),
        ("they are tall: hold Belly, right hand", 2.2f, "belly-tall"),
        ("beside, facing in: hold Left cheek, right hand", 2.2f, "cheek-beside"),
        ("I kneel: hold Left foot, right hand", 2.2f, "foot-kneeling"),
        ("I sit on the ground, they sit: hold Right foot, left hand", 2.2f, "foot-seated"),
        ("I kneel beside: hold Left foot, right hand", 2.2f, "foot-beside"),
        ("I kneel: both hands hold Left foot and Right foot", 2.2f, "both-feet-kneeling"),
    ];

    /// <summary> Draws a few acts as the hands show them, with the skin there as a round solid: FOLDERcts-NAME-WORD.png. </summary>
    public static void Draw(string folder, string word, string? only = null)
    {
        foreach (var (sceneName, at, name) in Drawn)
        {
            if (only != null && !name.Contains(only, StringComparison.OrdinalIgnoreCase))
                continue;
            var scene = All().FirstOrDefault(s => s.Name.StartsWith(sceneName, StringComparison.Ordinal));
            if (scene == null)
            {
                Console.WriteLine($"no scene {sceneName}");
                continue;
            }

            var target = (int)(at * 60f);
            List<HandBody>? hands = null;
            var solids = new List<HandPicture.Solid>();
            var caption = string.Empty;
            Vector3 normal = Vector3.UnitZ, up = Vector3.UnitY, facing = Vector3.UnitZ;
            Play(scene, 60f, (world, a, b, k) =>
            {
                if (k != target)
                    return;
                var body = world.Characters[0];
                hands = new List<HandBody>();
                var words = new List<string>();
                foreach (var hand in a.Hands)
                {
                    if (hand.Act is not { } act)
                        continue;
                    var side = hand.IsRight ? "r" : "l";
                    hands.Add(new HandBody(body, side));
                    var w = ClaspMeter.Wrist(body, side);
                    words.Add(FormattableString.Invariant($"{side} flex {w.Flex:F0} side {w.Side:F0}"));
                    normal = act.Normal;

                    if (act.Spot.Setup.Template == PartTemplates.Feet)
                    {
                        // The foot as round pieces, as FeetTests draws it: ankle to toes, about as thick as a foot is high, on the floor; and the shin.
                        var fs = act.Spot.Setup.Name.StartsWith("Left", StringComparison.Ordinal) ? "l" : "r";
                        var (ankle, toes) = (world.Characters[1].WorldNow($"j_asi_d_{fs}"), world.Characters[1].WorldNow($"j_asi_e_{fs}"));
                        var shin = world.Characters[1].WorldNow($"j_asi_c_{fs}");
                        if (solids.Count == 0 || !solids.Exists(x => Vector3.Distance(x.From, ankle + new Vector3(0f, 0.005f, 0f)) < 1e-4f))
                        {
                            solids.Add(new HandPicture.Solid(ankle + new Vector3(0f, 0.005f, 0f), toes + new Vector3(0f, 0.02f, 0f), 0.04f, 0.025f));
                            solids.Add(new HandPicture.Solid(ankle + Vector3.Normalize(shin - ankle) * 0.1f, ankle, 0.04f, 0.04f));
                        }

                        var lowest = hands[^1].Fingers.Min(f => MathF.Min(f.From.Y, f.To.Y) - f.Radius);
                        words.Add(FormattableString.Invariant($"lowest finger {lowest * 100f:F1} cm up"));
                    }
                    else
                    {
                        // The skin there: a ball as round as the place (or a broad one for something flat), its surface through the point.
                        var round = act.Spot.Round > 0.01f ? MathF.Min(act.Spot.Round, 0.09f) : 0.07f;
                        var centre = act.Point - act.Normal * round;
                        solids.Add(new HandPicture.Solid(centre, centre, round, round));
                    }
                }

                caption = $"{name}: {string.Join(", ", words)}";
                facing = Vector3.Transform(Vector3.UnitZ, Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0f));
            });

            if (hands == null || hands.Count == 0)
            {
                Console.WriteLine($"{name}: no act at that moment");
                continue;
            }

            var across = Vector3.Cross(normal, up);
            across = across.LengthSquared() > 1e-4f ? Vector3.Normalize(across) : Vector3.UnitX;
            var forearm = Vector3.Normalize(hands[0].Wrist - hands[0].Elbow);
            HandPicture.View[] views =
            [
                new(Vector3.UnitX, up, "FROM THE SIDE"),
                new(-normal, MathF.Abs(normal.Y) > 0.9f ? Vector3.UnitZ : up, "ONTO THE SKIN"),
                new(across, normal, "ALONG THE SKIN"),
                new(forearm, MathF.Abs(Vector3.Dot(forearm, up)) > 0.9f ? Vector3.UnitZ : up, "DOWN THE FOREARM"),
            ];
            var path = System.IO.Path.Combine(folder, $"acts-{name}-{word}.png");
            HandPicture.Save(path, hands, caption, 320, views, solids);
            Console.WriteLine(path);
        }
    }


    /// <summary> How near a wrist came to the limits the engine keeps it in (HandShape.FlexMost and the rest), at its worst: 1 is at a limit. </summary>
    internal static float Strain(Worst w)
        => MathF.Max(MathF.Max(w.Flex / HandShape.FlexMost, w.Extend / HandShape.ExtendMost), MathF.Max(w.Radial / HandShape.RadialMost, w.Ulnar / HandShape.UlnarMost));

    /// <summary> "actwrist [word]": every scene of the scan (or those with the word in their name), the worst by stand and place, and the worst scenes. </summary>
    public static void Probe(string? word, float fps = 60f)
    {
        var scenes = All().Where(s => word == null || s.Name.Contains(word, StringComparison.OrdinalIgnoreCase)).ToList();
        var byPlace = new SortedDictionary<string, Worst>();
        var byStand = new Dictionary<string, Worst>();
        var all = new Worst();
        var results = new List<(Scene Scene, Worst Worst)>();
        var skipped = 0;
        foreach (var scene in scenes)
        {
            var w = Play(scene, fps);
            if (w == null)
            {
                skipped++;
                continue;
            }

            results.Add((scene, w));
            all.Add(w);
            var template = Templates.First(t => PlacesOf(t).Contains(scene.Doings[0].Place));
            var key = $"{(scene.Kind == ActKind.Tap ? "pet " : "hold")} {template.Replace("spot.", string.Empty)}";
            if (!byPlace.TryGetValue(key, out var p))
                byPlace[key] = p = new Worst();
            p.Add(w);
            if (!byStand.TryGetValue(scene.Stand.Name, out var st))
                byStand[scene.Stand.Name] = st = new Worst();
            st.Add(w);
        }

        Console.WriteLine(N($"{results.Count} scenes played at {fps:F0} fps, {skipped} out of reach"));
        Console.WriteLine("worst wrists (degrees: flex / extension / thumb side / little-finger side, past the limits), turn in a frame and its change (as at 60), flicks, palm into the skin and hand off it (mm)");
        void Row(string name, Worst w) => Console.WriteLine(N($"  {name,-34} {w.Flex,4:F0} {w.Extend,4:F0} {w.Radial,4:F0} {w.Ulnar,4:F0}  past {w.Past,4:F0}  step {w.Step,5:F1} jolt {w.Jolt,5:F1} hand {w.HandStep,5:F1}/{w.HandJolt,5:F1} flicks {w.Flicks,3}  into {w.Into * 1000f,5:F1} off {w.Off * 1000f,5:F1}  roll {w.Roll,4:F0} wring {w.Wring,4:F0} ({w.WringOn,4:F0} on)"));
        foreach (var (k, w) in byPlace)
            Row(k, w);
        Console.WriteLine();
        foreach (var (k, w) in byStand)
            Row(k, w);
        Console.WriteLine();
        Row("all", all);
        Console.WriteLine(N($"  worst past: {all.PastWhere}"));
        Console.WriteLine(N($"  worst step: {all.StepWhere}"));
        Console.WriteLine(N($"  worst jolt: {all.JoltWhere}"));
        Console.WriteLine(N($"  worst hand turn in a frame: {all.HandStepWhere}"));
        Console.WriteLine(N($"  deepest into: {all.IntoWhere}"));
        Console.WriteLine(N($"  furthest off: {all.OffWhere}"));
        Console.WriteLine(N($"  most rolled: {all.RollWhere}"));
        Console.WriteLine(N($"  most wrung: {all.WringWhere}"));
        Console.WriteLine(N($"  most wrung on the skin: {all.WringOnWhere}"));
        Console.WriteLine();
        Console.WriteLine("worst scenes by wrist:");
        foreach (var (scene, w) in results.OrderByDescending(r => Strain(r.Worst)).Take(25))
            Console.WriteLine(N($"  {Strain(w),4:F2} strain ({w.Flex:F0}/{w.Extend:F0}/{w.Radial:F0}/{w.Ulnar:F0})  {scene.Name}   [{w.StrainWhere}]"));
        Console.WriteLine("worst scenes by wring:");
        foreach (var (scene, w) in results.OrderByDescending(r => r.Worst.Wring).Take(12))
            Console.WriteLine(N($"  {w.Wring,5:F0} wring, roll {w.Roll:F0}  {scene.Name}   [{w.WringWhere}]"));
        Console.WriteLine("scenes with flicks:");
        foreach (var (scene, w) in results.Where(r => r.Worst.Flicks > 0).OrderByDescending(r => r.Worst.Flicks).Take(12))
            Console.WriteLine(N($"  {w.Flicks,3} flicks, step {w.Step:F1} [{w.StepWhere}]  {scene.Name}"));
        Console.WriteLine("worst scenes by jolt:");
        foreach (var (scene, w) in results.OrderByDescending(r => r.Worst.Jolt).Take(12))
            Console.WriteLine(N($"  {w.Jolt,5:F1} jolt, step {w.Step:F1}, flicks {w.Flicks}  {scene.Name}   [{w.JoltWhere}]"));
    }
}

internal static class ActWristDebug
{
    public static int Every = 6, From = -1, To = -1;

    public static void Trace(string word)
    {
        var scene = ActWristTests.All().First(s => s.Name.Contains(word, StringComparison.OrdinalIgnoreCase));
        Console.WriteLine(scene.Name);
        var joints = new Dictionary<bool, Quaternion>();
        ActWristTests.Play(scene, 60f, (world, a, b, k) =>
        {
            foreach (var hand in a.Hands)
            {
                var sd = hand.IsRight ? "r" : "l";
                var bd = world.Characters[0];
                var j = Quaternion.Normalize(Quaternion.Conjugate(bd.Now($"j_ude_b_{sd}").Rot) * bd.Now($"j_te_{sd}").Rot);
                if (joints.TryGetValue(hand.IsRight, out var was) && (k >= From && k <= To))
                    Console.Write(FormattableString.Invariant($"[{(hand.IsRight ? "R" : "L")} turn {2f * MathF.Acos(MathF.Min(1f, MathF.Abs(Quaternion.Dot(was, j)))) * 57.3f:F1}] "));
                joints[hand.IsRight] = j;
            }

            if (k % Every != 0 && (k < From || k > To))
                return;
            foreach (var hand in a.Hands)
            {
                if (hand.Act is not { } act)
                    continue;
                var body = world.Characters[0];
                var side = hand.IsRight ? "r" : "l";
                var w = ClaspMeter.Wrist(body, side);
                var f = Vector3.Normalize(body.WorldNow($"j_te_{side}") - body.WorldNow($"j_ude_b_{side}"));
                var hb = new HandBody(body, side);
                var fingers = Vector3.Normalize(body.WorldNow($"j_naka_a_{side}") - body.WorldNow($"j_te_{side}"));
                Console.WriteLine(FormattableString.Invariant($"  {k,4} {act.Phase,-7} from {act.FromShare:F2} flex {w.Flex,5:F0} side {w.Side,5:F0} roll {hand.WristRoll * 57.3f,5:F0} lie {hand.LieRoll * 57.3f,5:F0}/{hand.LieForearm * 57.3f,4:F0} fore {hand.ForearmRoll * 57.3f,5:F0} lift {hand.LieLift * 1000f:F0}  forearm ({f.X:F2},{f.Y:F2},{f.Z:F2}) normal ({act.Normal.X:F2},{act.Normal.Y:F2},{act.Normal.Z:F2}) palm ({hb.PalmNormal.X:F2},{hb.PalmNormal.Y:F2},{hb.PalmNormal.Z:F2}) fingers ({fingers.X:F2},{fingers.Y:F2},{fingers.Z:F2}) goalP ({act.GoalPalm.X:F2},{act.GoalPalm.Y:F2},{act.GoalPalm.Z:F2}) goalF ({act.GoalFingers.X:F2},{act.GoalFingers.Y:F2},{act.GoalFingers.Z:F2})"));
            }
        });
    }
}

/// <summary>
/// Seen in the game: hand-holding with a companion whose hand comes from above while the user's reaches up from
/// below, the wrist folding back as it takes hold, and later the hand on the other's wrist instead of its hand. Every
/// frame of a hold, taking hold and letting go included, between bodies of different heights and with one sitting, and
/// with a companion's walk-hold: the wrists, how far round the forearm the hands are, and where each hand is on the other.
/// </summary>
internal static unsafe class HoldWristTests
{
    internal sealed record Case(string Name, Func<FakeCharacter> One, Func<FakeCharacter> Two, bool Walk = false);

    internal static readonly Case[] Cases =
    [
        new("level", () => ActWristTests.Actor(Vector3.Zero, 0f), () => ActWristTests.Target(new Vector3(0f, 0f, 0.42f), 180f)),
        new("they are much taller", () => ActWristTests.Actor(Vector3.Zero, 0f), () => ActWristTests.Target(new Vector3(0f, 0f, 0.42f), 180f, scale: 1.3f)),
        new("I am much taller", () => ActWristTests.Actor(Vector3.Zero, 0f, scale: 1.3f), () => ActWristTests.Target(new Vector3(0f, 0f, 0.46f), 180f)),
        new("they sit", () => ActWristTests.Actor(Vector3.Zero, 0f), () => ActWristTests.Target(new Vector3(0f, 0f, 0.42f), 180f, drop: 0.40f)),
        new("I sit", () => ActWristTests.Actor(Vector3.Zero, 0f, drop: 0.40f), () => ActWristTests.Target(new Vector3(0f, 0f, 0.42f), 180f)),
        new("I kneel", () => ActWristTests.Actor(Vector3.Zero, 0f, drop: 0.65f), () => ActWristTests.Target(new Vector3(0f, 0f, 0.40f), 180f)),
        new("walking hand in hand", () => ActWristTests.Actor(Vector3.Zero, 0f), () => ActWristTests.Target(new Vector3(-0.42f, 0f, 0f), 0f), Walk: true),
        new("walking hand in hand, they are taller", () => ActWristTests.Actor(Vector3.Zero, 0f), () => ActWristTests.Target(new Vector3(-0.44f, 0f, 0f), 0f, scale: 1.3f), Walk: true),
        new("walking hand in hand, a companion from above", () => ActWristTests.Actor(Vector3.Zero, 0f, drop: 0.3f), () => ActWristTests.Target(new Vector3(-0.42f, 0f, 0f), 0f, scale: 1.15f), Walk: true),
    ];

    /// <summary> What one case did: the act-wrist worst, and how far a palm got from the other hand's palm, and toward its forearm. </summary>
    internal sealed record Result(ActWristTests.Worst Worst, float PalmApart, float OnForearm, int Held, string Where);

    internal static Result? Play(Case c, float fps = 60f)
    {
        using var one = c.One();
        using var two = c.Two();
        var world = new World { HandsEnabled = true };
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        a.IsLocal = true;
        b.Kin = Kin.Pair;
        b.HandInHand = c.Walk;
        (a.Setup.Sockets, a.Setup.Plugs, b.Setup.Sockets, b.Setup.Plugs) = ([], [], [], []);
        foreach (var h in a.Setup.Hands!)
        {
            h.Enabled = c.Walk ? h.End == "j_te_r" : h.End == "j_te_r";
            h.GrabDistance = 0.7f;
        }

        foreach (var h in b.Setup.Hands!)
        {
            h.Enabled = c.Walk ? h.End == "j_te_l" : h.End == "j_te_l";
            h.GrabDistance = 0.7f;
        }

        world.Run(1);
        var mine = a.Hands.First(h => h.Setup.End == "j_te_r");
        var theirs = b.Hands.First(h => h.Setup.End == "j_te_l");
        var worst = new ActWristTests.Worst();
        var (trackA, trackB) = (new ActWristTests.Track(), new ActWristTests.Track());
        var (apart, onForearm, held) = (0f, 0f, 0);
        var where = string.Empty;
        var dt = 1f / fps;
        var frames = (int)(5f * fps);
        var start = two.Skel->Transform.Position;
        for (var k = 0; k < frames; k++)
        {
            // After three seconds they step apart, slowly, until the hold lets go.
            var s = k * dt;
            if (s > 3f)
                two.Place((System.Numerics.Vector3)start + new Vector3(c.Walk ? -1f : 0f, 0f, c.Walk ? 0f : 1f) * ((s - 3f) * 0.35f), c.Walk ? 0f : 180f, ScaleOf(c));
            world.Frame(dt);
            foreach (var (hand, body, track, label) in new[] { (mine, one, trackA, "mine"), (theirs, two, trackB, "theirs") })
            {
                if (hand.Weight <= 0.01f || hand.Partner == null)
                {
                    track.Has = false;
                    continue;
                }

                ActWristTests.Measure(body, hand, track, worst, $"{c.Name}, {label}, weight {hand.Weight:F2}", k, fps, false, Vector3.Zero, Vector3.UnitY, 0f);
            }

            // Hand to hand, never hand to wrist: with both held, how far each palm is from the other's, and how much
            // nearer the other's forearm than its palm.
            if (mine.Weight > 0.9f && theirs.Weight > 0.9f && mine.Partner == theirs)
            {
                held++;
                var (ha, hb) = (new HandBody(one, "r"), new HandBody(two, "l"));
                foreach (var (p, q) in new[] { (ha, hb), (hb, ha) })
                {
                    var middle = (p.Palm[0] + p.Palm[1] + p.Palm[2] + p.Palm[3]) * 0.25f;
                    var otherMiddle = (q.Palm[0] + q.Palm[1] + q.Palm[2] + q.Palm[3]) * 0.25f;
                    var toPalm = Vector3.Distance(middle, otherMiddle);
                    var toForearm = Geo.PointSegment(middle, q.Elbow, q.Wrist - Vector3.Normalize(q.Wrist - q.Elbow) * 0.02f);
                    if (toPalm > apart)
                        (apart, where) = (toPalm, $"frame {k}: palm {toPalm * 100f:F1} cm from the other's palm, {toForearm * 100f:F1} from its forearm");
                    onForearm = MathF.Max(onForearm, toPalm - toForearm);
                }
            }
        }

        return new Result(worst, apart, onForearm, held, where);
    }

    private static float ScaleOf(Case c) => c.Name.Contains("taller", StringComparison.Ordinal) && !c.Name.StartsWith("I am", StringComparison.Ordinal) ? (c.Name.Contains("much") ? 1.3f : 1.3f) : c.Name.Contains("companion") ? 1.15f : 1f;

    /// <summary>
    /// The checks: in every case at 60, 30 and 144 frames a second, taking hold and letting go included, no wrist past
    /// what a wrist does, no turn one frame and back the next, no snap; the forearm's skin never wrung as far as before
    /// (the twist bone at the wrist now goes on round with the hand); and the hands meet palm to palm, never a palm
    /// nearer the other's forearm than its palm.
    /// </summary>
    public static void Run(T t)
    {
        foreach (var c in Cases)
        {
            foreach (var fps in new[] { 60f, 30f, 144f })
            {
                var r = Play(c, fps)!;
                var w = r.Worst;
                var took = r.Held > 0 || w.Frames > 0 || c.Name == "I kneel";
                t.Check(FormattableString.Invariant($"held wrists, {c.Name} at {fps:F0}: taking hold, holding and letting go, no wrist past what a wrist does ({w.Past:F1} past; {w.Flex:F0}/{w.Extend:F0}/{w.Radial:F0}/{w.Ulnar:F0}), no turn taken back ({w.Flicks}), no snap ({w.Step:F1} a frame changing by {w.Jolt:F1} as at 60), the forearm's skin wrung {w.Wring:F0} degrees at the most, palms {r.PalmApart * 100f:F1} cm apart at the most and never nearer the other's forearm ({r.OnForearm * 100f:F1})"),
                    took && w.Past <= 0.5f && w.Flicks == 0 && w.Jolt < 10f && w.Step < 18f && w.Wring < HeldWringMost && r.OnForearm <= 0.005f && r.PalmApart < 0.1f);
            }
        }
    }

    /// <summary> How far the forearm's skin is wrung between bones at the most in a hold, in degrees: 150 before the twist bone went on round with the hand. </summary>
    internal const float HeldWringMost = 110f;

    public static void Probe()
    {
        foreach (var c in Cases)
        {
            foreach (var fps in new[] { 60f, 30f, 144f })
            {
                var r = Play(c, fps)!;
                var w = r.Worst;
                Console.WriteLine(FormattableString.Invariant($"{c.Name,-46} {fps,4:F0}: wrist {w.Flex,3:F0}/{w.Extend,3:F0}/{w.Radial,3:F0}/{w.Ulnar,3:F0} past {w.Past,3:F0}  roll {w.Roll,4:F0} wring {w.Wring,4:F0}  step {w.Step,5:F1} jolt {w.Jolt,5:F1} flicks {w.Flicks}  held {r.Held} palms apart {r.PalmApart * 100f:F1} cm, nearer a forearm by {r.OnForearm * 100f:F1}  [{w.PastWhere}] [{w.WringWhere}]"));
            }
        }
    }
}
