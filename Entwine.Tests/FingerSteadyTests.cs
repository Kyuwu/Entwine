using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Held fingers that move too much, and a little finger sticking straight up out of a hold, which no little finger can
/// do. Holds that have settled are watched here joint by joint, on the bones: how far each
/// finger joint is closed beyond where the animation has it, how much that moves a second, how often it turns back on
/// itself, whether it ever opens back past the animation, and whether one finger is left open while its neighbours curl.
/// Run: Entwine.Tests.exe fingers [word] [fps=30,60,144] [trace]
/// </summary>
internal static class FingerSteadyTests
{
    private const float Deg = 180f / MathF.PI;

    /// <summary> Finger order as the engine has it: thumb, index, middle, ring, little. </summary>
    private static readonly string[] Stems = ["oya", "hito", "naka", "kusu", "ko"];

    /// <summary> A hold has settled once both hands have held fully for this long, in seconds. </summary>
    public const float SettledAfter = 1f;

    /// <summary> How long a joint has to have been watched at rest, in seconds, before how much it moved a second counts. </summary>
    public const float RestLeast = 2f;

    /// <summary> A settled hold is at rest while, over this many seconds, the other hand has moved against this one less than this (metres) and turned less than this (degrees). </summary>
    public const float StillOver = 1f, StillWithin = 0.004f, StillTurned = 6f;

    /// <summary> A joint has turned back on itself once it has come back this far from where it got to, in degrees. </summary>
    public const float ReversalOver = 0.5f;

    /// <summary> At rest (idle, face to face, seated): a held finger joint moves less than this many degrees a second, and turns back less often than this a second. </summary>
    public const float RestMove = 18f, RestReversals = 0.5f;

    /// <summary>
    /// No finger joint opens back past where the animation has it by more than this, in degrees. The grip is counted
    /// from straight, so it does open a finger the animation curls more; the scenes here hold their fingers straight,
    /// so this is a finger bending back past straight.
    /// </summary>
    public const float BackMost = 3f;

    /// <summary> No finger is left this much less curled than the average of its neighbours, in degrees, over its first two joints. </summary>
    public const float OutMost = 40f;

    /// <summary> One joint of one hand over the frames its hold was settled. </summary>
    internal sealed class Joint
    {
        public string Bone = string.Empty;
        public bool Thumb;
        public float Path, Seconds, Least, Most = float.MinValue, Window;
        public int Reversals;
        private float last = float.NaN, extreme;
        private int way;
        private readonly Queue<(float At, float Path)> recent = new();

        public float PerSecond => Seconds > 0f ? Path / Seconds : 0f;
        public float ReversalsPerSecond => Seconds > 0f ? Reversals / Seconds : 0f;

        public void Break()
        {
            last = float.NaN;
            way = 0;
            recent.Clear();
        }

        public void Add(float degrees, float dt)
        {
            Least = MathF.Min(Least, degrees);
            Most = MathF.Max(Most, degrees);
            if (!float.IsFinite(last))
            {
                (last, extreme, way) = (degrees, degrees, 0);
                return;
            }

            Path += MathF.Abs(degrees - last);
            Seconds += dt;
            recent.Enqueue((Seconds, Path));
            while (recent.Count > 0 && recent.Peek().At < Seconds - 1f)
                recent.Dequeue();
            if (recent.Count > 0)
                Window = MathF.Max(Window, Path - recent.Peek().Path);

            // Turning back: by more than a sliver from the furthest it got the way it was going.
            if (way == 0)
            {
                if (MathF.Abs(degrees - extreme) > ReversalOver)
                    (way, extreme) = (MathF.Sign(degrees - extreme), degrees);
            }
            else if ((degrees - extreme) * way > 0f)
            {
                extreme = degrees;
            }
            else if ((extreme - degrees) * way > ReversalOver)
            {
                Reversals++;
                (way, extreme) = (-way, degrees);
            }

            last = degrees;
        }
    }

    /// <summary> One hand watched through a scene. </summary>
    internal sealed class Hand
    {
        public readonly FakeCharacter Body;
        public readonly string Side, Label;
        public readonly List<Joint> Joints = new();

        /// <summary> The same joints, counted only while the two hands lie still against each other (see <see cref="StillWithin"/>): the hold at rest. </summary>
        public readonly List<Joint> Rest = new();
        private readonly List<(Joint Joint, Joint AtRest, string Bone, string Parent, int Finger)> read = new();
        private readonly Queue<(int Frame, Vector3 At, Quaternion Turn)> seen = new();

        /// <summary> How many of the settled frames the hands lay still against each other. </summary>
        public int Still;

        /// <summary> The most a finger was left less curled than the average of its neighbours, in degrees, and which. </summary>
        public float Out;
        public string OutWho = string.Empty;

        /// <summary> For how many settled frames, and since when without a break (frames). </summary>
        public int Settled, Since = -1;

        public Hand(FakeCharacter body, string side, string label)
        {
            (Body, Side, Label) = (body, side, label);
            for (var finger = 0; finger < 5; finger++)
            {
                var parent = $"j_te_{side}";
                foreach (var bone in new[] { $"j_{Stems[finger]}_a_{side}", $"j_{Stems[finger]}_b_{side}", $"iv_{Stems[finger]}_c_{side}" })
                {
                    if (!Has(body, bone))
                        break;
                    var joint = new Joint { Bone = bone, Thumb = finger == 0 };
                    var rest = new Joint { Bone = bone, Thumb = finger == 0 };
                    Joints.Add(joint);
                    Rest.Add(rest);
                    read.Add((joint, rest, bone, parent, finger));
                    parent = bone;
                }
            }
        }

        private static bool Has(FakeCharacter body, string name) => body.Partials.Any(p => p.IndexOf(name) >= 0);

        private static Quaternion RootTurn(FakeCharacter body)
        {
            var x = body.World(Vector3.UnitX) - body.World(Vector3.Zero);
            var z = body.World(Vector3.UnitZ) - body.World(Vector3.Zero);
            return Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(-x.Z, x.X) is var yaw && float.IsFinite(yaw) && z.LengthSquared() > 0f ? yaw : 0f);
        }

        /// <summary> Which way the palm faces, model space, as shown. </summary>
        private Vector3 Palm()
        {
            var fingers = Vector3.Normalize(Body.Now($"j_naka_a_{Side}").Pos - Body.Now($"j_te_{Side}").Pos);
            var across = Body.Now($"j_hito_a_{Side}").Pos - Body.Now($"j_ko_a_{Side}").Pos;
            var palm = Side == "r" ? Vector3.Cross(across, fingers) : Vector3.Cross(fingers, across);
            return Vector3.Normalize(palm - fingers * Vector3.Dot(palm, fingers));
        }

        /// <summary> The line a finger closes about (toward the palm above zero), model space, as the hand is shown. </summary>
        private Vector3 Hinge(int finger, Vector3 palm)
        {
            var hand = Body.Now($"j_te_{Side}");
            var a = Body.Rest($"j_{Stems[finger]}_a_{Side}");
            var b = Body.Rest($"j_{Stems[finger]}_b_{Side}");
            var carried = Vector3.Transform(b.Pos - a.Pos, Quaternion.Normalize(hand.Rot * Quaternion.Conjugate(Body.Rest($"j_te_{Side}").Rot)));
            var hinge = Vector3.Cross(carried, palm);
            return hinge.LengthSquared() > 1e-12f ? Vector3.Normalize(hinge) : Vector3.Zero;
        }

        /// <summary> How far a joint is closed beyond where the animation has it, in degrees: its bone's turn against its parent's, the animation's taken out. </summary>
        private float Beyond(string bone, string parent, Vector3 hinge)
        {
            var (b, p) = (Body.Now(bone), Body.Now(parent));
            var (br, pr) = (Body.Rest(bone), Body.Rest(parent));
            var carried = Quaternion.Normalize(p.Rot * Quaternion.Conjugate(pr.Rot) * br.Rot);
            var turn = Quaternion.Normalize(b.Rot * Quaternion.Conjugate(carried));
            if (turn.W < 0f)
                turn = Quaternion.Negate(turn);
            var axis = new Vector3(turn.X, turn.Y, turn.Z);
            var angle = 2f * MathF.Atan2(axis.Length(), turn.W) * Deg;
            return Vector3.Dot(axis, hinge) < 0f ? -angle : angle;
        }

        /// <summary> How far a finger is curled over its first two joints as shown, toward the palm, in degrees from the way the hand points. </summary>
        private float Curl(int finger, Vector3 palm)
        {
            var hinge = Hinge(finger, palm);
            if (hinge == Vector3.Zero)
                return 0f;

            var wrist = Body.Now($"j_te_{Side}").Pos;
            var a = Body.Now($"j_{Stems[finger]}_a_{Side}");
            var b = Body.Now($"j_{Stems[finger]}_b_{Side}");
            var third = $"iv_{Stems[finger]}_c_{Side}";

            // Past the second joint: on to the third where the finger has one, otherwise straight on from the part
            // before as the animation has it, turned as the second bone has been since.
            var (ra, rb) = (Body.Rest($"j_{Stems[finger]}_a_{Side}"), Body.Rest($"j_{Stems[finger]}_b_{Side}"));
            var second = Has(Body, third)
                ? Body.Now(third).Pos - b.Pos
                : Vector3.Transform(rb.Pos - ra.Pos, Quaternion.Normalize(b.Rot * Quaternion.Conjugate(rb.Rot)));

            static Vector3 Flat(Vector3 v, Vector3 n) => v - n * Vector3.Dot(v, n);
            var d0 = Flat(Body.Now($"j_naka_a_{Side}").Pos - wrist, hinge);
            var d1 = Flat(b.Pos - a.Pos, hinge);
            var d2 = Flat(second, hinge);
            if (d0.LengthSquared() < 1e-12f || d1.LengthSquared() < 1e-12f || d2.LengthSquared() < 1e-12f)
                return 0f;

            (d0, d1, d2) = (Vector3.Normalize(d0), Vector3.Normalize(d1), Vector3.Normalize(d2));
            return (HandShape.Signed(d0, d1, hinge) + HandShape.Signed(d1, d2, hinge)) * Deg;
        }

        public readonly float[] Curls = new float[5];

        /// <summary> The furthest the other hand moved against this one within one settled spell, from where it was as the spell began: metres and degrees. </summary>
        public float OtherMoved, OtherTurned;
        private Vector3 otherAt;
        private Quaternion otherTurn;
        private bool otherKnown;

        public void Sample(bool settled, int frame, float fps, bool trace, FakeCharacter? other = null, string? otherSide = null)
        {
            if (!settled)
            {
                Since = -1;
                otherKnown = false;
                seen.Clear();
                foreach (var j in Joints)
                    j.Break();
                foreach (var j in Rest)
                    j.Break();
                return;
            }

            if (Since < 0)
                Since = frame;
            if (frame - Since < SettledAfter * fps)
                return;

            Settled++;
            var still = false;
            if (other != null && otherSide != null)
            {
                // The other hand as this hand sees it: its palm's middle and its turn, in this hand bone's own axes.
                var mine = Body.Now($"j_te_{Side}");
                var mineWorld = Body.World(mine.Pos);
                var axes = Quaternion.Normalize(RootTurn(Body) * mine.Rot);
                var theirs = other.Now($"j_te_{otherSide}");
                var middle = (other.WorldNow($"j_te_{otherSide}") + other.WorldNow($"j_naka_a_{otherSide}")) * 0.5f;
                var at = Vector3.Transform(middle - mineWorld, Quaternion.Conjugate(axes));
                var turn = Quaternion.Normalize(Quaternion.Conjugate(axes) * RootTurn(other) * theirs.Rot);
                if (!otherKnown)
                    (otherAt, otherTurn, otherKnown) = (at, turn, true);
                OtherMoved = MathF.Max(OtherMoved, Vector3.Distance(at, otherAt));
                OtherTurned = MathF.Max(OtherTurned, 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(Quaternion.Dot(turn, otherTurn)))) * Deg);

                // At rest: the other hand has not moved against this one over the last StillOver seconds.
                seen.Enqueue((frame, at, turn));
                while (seen.Count > 1 && seen.Peek().Frame < frame - StillOver * fps)
                    seen.Dequeue();
                var (then, thenAt, thenTurn) = seen.Peek();
                still = frame - then >= StillOver * fps - 1f
                        && Vector3.Distance(at, thenAt) < StillWithin
                        && 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(Quaternion.Dot(turn, thenTurn)))) * Deg < StillTurned;
            }

            var palm = Palm();
            var hinges = new Vector3[5];
            for (var f = 0; f < 5; f++)
                hinges[f] = Hinge(f, palm);
            Still += still ? 1 : 0;
            foreach (var (joint, rest, bone, parent, finger) in read)
            {
                var closed = Beyond(bone, parent, hinges[finger]);
                joint.Add(closed, 1f / fps);
                if (still)
                    rest.Add(closed, 1f / fps);
                else
                    rest.Break();
            }

            // One finger left open while its neighbours curl: index against middle, middle against index and ring, ring
            // against middle and little, little against ring.
            for (var f = 1; f < 5; f++)
                Curls[f] = Curl(f, palm);
            for (var f = 1; f < 5; f++)
            {
                var around = f == 1 ? Curls[2] : f == 4 ? Curls[3] : 0.5f * (Curls[f - 1] + Curls[f + 1]);
                if (around - Curls[f] > Out)
                    (Out, OutWho) = (around - Curls[f], string.Create(CultureInfo.InvariantCulture, $"{Label} {Stems[f]} {Curls[f]:F0} against {around:F0} at frame {frame}"));
            }

            if (trace && frame % Math.Max(1, (int)(fps / 10f)) == 0)
                Console.WriteLine($"     {frame,5} {Label,-8} " + string.Join(" ", read.Select(r => string.Create(CultureInfo.InvariantCulture, $"{r.Bone.Replace("j_", string.Empty).Replace("iv_", string.Empty).Replace("_" + Side, string.Empty)} {Beyond(r.Bone, r.Parent, hinges[r.Finger]),5:F1}"))));
        }
    }

    /// <summary> What the held fingers of one kind of scene did at their worst. </summary>
    internal sealed class Outcome
    {
        public string Kind = string.Empty;
        public float Fps;
        public int Scenes, Settled;
        public float Move, Window, Reversals, Back, Out, ThumbMove, ThumbReversals, ThumbBack, OtherMoved, OtherTurned;
        public string MoveWho = string.Empty, ReversalsWho = string.Empty, BackWho = string.Empty, OutWho = string.Empty;

        /// <summary> The same while the hands lay still against each other: the worst joint, thumbs included, and how many frames that was. </summary>
        public float RestMove, RestReversals;
        public string RestMoveWho = string.Empty, RestReversalsWho = string.Empty;
        public int Still;

        public void Add(string scene, Hand hand)
        {
            Settled += hand.Settled;
            (OtherMoved, OtherTurned) = (MathF.Max(OtherMoved, hand.OtherMoved), MathF.Max(OtherTurned, hand.OtherTurned));
            foreach (var j in hand.Joints)
            {
                if (j.Seconds < 0.5f)
                    continue;
                var who = $"{scene}: {hand.Label} {j.Bone}";
                if (j.Thumb)
                {
                    ThumbMove = MathF.Max(ThumbMove, j.PerSecond);
                    ThumbReversals = MathF.Max(ThumbReversals, j.ReversalsPerSecond);
                    ThumbBack = MathF.Max(ThumbBack, -j.Least);
                }

                if (j.PerSecond > Move)
                    (Move, MoveWho) = (j.PerSecond, who);
                Window = MathF.Max(Window, j.Window);
                if (j.ReversalsPerSecond > Reversals)
                    (Reversals, ReversalsWho) = (j.ReversalsPerSecond, who);
                if (!j.Thumb && -j.Least > Back)
                    (Back, BackWho) = (-j.Least, who);
            }

            if (hand.Out > Out)
                (Out, OutWho) = (hand.Out, $"{scene}: {hand.OutWho}");

            Still += hand.Still;
            foreach (var j in hand.Rest)
            {
                // A rate over less than two seconds says little: one finger shifting once.
                if (j.Seconds < RestLeast)
                    continue;
                var who = $"{scene}: {hand.Label} {j.Bone}";
                if (j.PerSecond > RestMove)
                    (RestMove, RestMoveWho) = (j.PerSecond, who);
                if (j.ReversalsPerSecond > RestReversals)
                    (RestReversals, RestReversalsWho) = (j.ReversalsPerSecond, who);
            }
        }

        public override string ToString() => string.Create(CultureInfo.InvariantCulture,
            $"{Kind,-34} {Fps,4:F0} fps {Scenes,3} scenes | at rest {Still,6} fr: {RestMove,5:F1} deg/s, turns back {RestReversals,4:F2}/s | settled {Settled,6} fr: {Move,5:F1} deg/s (most in 1 s {Window,5:F1}), turns back {Reversals,4:F2}/s | back past the animation {Back,4:F1} | left open {Out,4:F0} | thumb {ThumbMove,5:F1} deg/s {ThumbReversals,4:F2}/s back {ThumbBack,4:F1} | other hand moves {OtherMoved * 1000f,4:F0} mm, turns {OtherTurned,3:F0} against it");
    }

    /// <summary> A scene and what it is a case of; <paramref name="Calm"/>: which body's hand counts (0 both, 1 the first, 2 the second). </summary>
    internal sealed record Case(string Kind, TwistTests.Scene Scene, int Calm = 0);

    public static List<Case> Cases()
    {
        var list = new List<Case>();
        var all = TwistTests.Scenes();
        foreach (var scene in all.Where(s => s.Kind == TwistTests.Kind.Hold))
        {
            if (scene.Name.StartsWith("idle, ", StringComparison.Ordinal))
                list.Add(new Case(scene.Yaw == 0f ? "idle side by side" : "idle face to face", scene));
            else if (scene.Name.StartsWith("walking side by side", StringComparison.Ordinal))
                list.Add(new Case("walking side by side", scene));
            else if (EmoteTests.Emotes.Any(e => scene.Name.StartsWith(e.Name + ", ", StringComparison.Ordinal)) && !scene.Name.Contains(", both,", StringComparison.Ordinal))
            {
                // The first body's arm plays the emote; the second body's hand is the calm one.
                list.Add(new Case("partner's emote, the calm hand", scene, 2));
                list.Add(new Case("partner's emote, the emote's hand", scene, 1));
            }
        }

        // Seated, and side by side standing: held, both swaying a little as an idle does, nobody stepping away.
        foreach (var c in HoldSeatedTests.Cases)
        {
            list.Add(new Case(c.Drop > 0f ? "seated" : "idle side by side", new TwistTests.Scene($"still, {c.Name}", c.SideA, c.SideB, c.At, c.Yaw, c.Drop, 10f, (stage, s) =>
            {
                foreach (var side in new[] { "r", "l" })
                {
                    stage.Arm(stage.One, side).Pose(3f * MathF.Sin(s * 1.3f), 2f + 2f * MathF.Sin(s * 0.9f), 6f + 4f * MathF.Sin(s * 1.1f + 1f), 5f * MathF.Sin(s * 0.7f), 3f * MathF.Sin(s * 1.9f));
                    if (c.Drop > 0f)
                        stage.Arm(stage.Two, side).Pose(c.Arms.Raise + 2f * MathF.Sin(s * 1.1f + 2f), c.Arms.Outward + 1.5f * MathF.Sin(s * 0.8f + 1f), c.Arms.Bend + 3f * MathF.Sin(s * 1.4f), c.Arms.Roll + 4f * MathF.Sin(s * 0.6f + 2f), c.Arms.Flex + 2f * MathF.Sin(s * 1.7f));
                    else
                        stage.Arm(stage.Two, side).Pose(3f * MathF.Sin(s * 1.1f + 2f), 2f + 2f * MathF.Sin(s * 0.8f + 1f), 6f + 4f * MathF.Sin(s * 1.4f), 5f * MathF.Sin(s * 0.6f + 2f), 3f * MathF.Sin(s * 1.7f));
                }

                stage.Two.Place(c.At + new Vector3(0.012f * MathF.Sin(s * 1.9f), 0f, 0.010f * MathF.Sin(s * 1.1f)), c.Yaw + 3f * MathF.Sin(s * 0.8f), 1f);
            }) { ScaleA = 0.95f }));
        }

        return list;
    }

    /// <summary> Plays one case and returns the hands watched (those of the bodies that count). </summary>
    public static List<Hand> Play(Case c, float fps, bool trace = false)
    {
        var hands = new List<Hand>();
        TwistTests.Stage? made = null;
        TwistTests.Play(c.Scene, fps, (stage, k, _) =>
        {
            if (made == null)
            {
                made = stage;
                foreach (var (body, who, index) in new[] { (stage.One, "first", 1), (stage.Two, "second", 2) })
                {
                    if (c.Calm != 0 && c.Calm != index)
                        continue;
                    foreach (var side in new[] { "r", "l" })
                        hands.Add(new Hand(body, side, $"{who} {side}"));
                }
            }

            foreach (var hand in hands)
            {
                var member = ReferenceEquals(hand.Body, stage.One) ? stage.A : stage.B;
                var state = member.Hands.FirstOrDefault(h => h.Setup.End == $"j_te_{hand.Side}");
                var settled = state is { Holding: true, Partner: { Holding: true } partner } && state.Weight >= 0.99f && partner.Weight >= 0.99f;
                var with = settled ? state!.Partner! : null;
                hand.Sample(settled, k, fps, trace, with == null ? null : ReferenceEquals(with.Owner, stage.A) ? stage.One : stage.Two, with?.Setup.End[^1..]);
            }
        });
        return hands;
    }

    public static List<Outcome> Measure(float fps, string? word = null, bool trace = false, Action<string, Hand>? each = null)
    {
        var byKind = new Dictionary<string, Outcome>();
        var order = new List<Outcome>();
        foreach (var c in Cases())
        {
            if (word != null && !c.Scene.Name.Contains(word, StringComparison.OrdinalIgnoreCase) && !c.Kind.Contains(word, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!byKind.TryGetValue(c.Kind, out var outcome))
            {
                byKind[c.Kind] = outcome = new Outcome { Kind = c.Kind, Fps = fps };
                order.Add(outcome);
            }

            if (trace)
                Console.WriteLine($"== {c.Kind}: {c.Scene.Name} at {fps:F0}");
            outcome.Scenes++;
            foreach (var hand in Play(c, fps, trace))
            {
                outcome.Add(c.Scene.Name, hand);
                each?.Invoke(c.Scene.Name, hand);
            }
        }

        return order;
    }

    /// <summary> "fingers [word] [fps=..] [trace] [each]" on the command line. </summary>
    public static void Probe(string? word, float[] rates, bool trace, bool each)
    {
        foreach (var fps in rates)
        {
            var outcomes = Measure(fps, word, trace, each ? (scene, hand) =>
            {
                if (hand.Settled == 0)
                    return;
                var worst = hand.Joints.Where(j => j.Seconds > 0.5f).OrderByDescending(j => j.PerSecond).FirstOrDefault();
                var atRest = hand.Rest.Where(j => j.Seconds > 0.5f).OrderByDescending(j => j.PerSecond).FirstOrDefault();
                if (atRest != null)
                    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"   {scene} | {hand.Label}: at rest {hand.Still} fr, worst joint {atRest.Bone} {atRest.PerSecond:F1} deg/s, {hand.Rest.Where(j => j.Seconds > 0.5f).Max(j => j.ReversalsPerSecond):F2} turns back/s"));
                var back = hand.Joints.Where(j => !j.Thumb && j.Seconds > 0.5f).Select(j => -j.Least).DefaultIfEmpty(0f).Max();
                if (worst != null)
                    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"   {scene} | {hand.Label}: settled {hand.Settled} fr, worst joint {worst.Bone} {worst.PerSecond:F1} deg/s, {worst.ReversalsPerSecond:F2} turns back/s, closed {worst.Least:F0}..{worst.Most:F0}; back {back:F1}; left open {hand.Out:F0} ({hand.OutWho}); other hand {hand.OtherMoved * 1000f:F0} mm {hand.OtherTurned:F0} deg"));
            } : null);
            foreach (var o in outcomes)
            {
                Console.WriteLine(o);
                if (word != null)
                    Console.WriteLine($"      moves most: {o.MoveWho}; turns back most: {o.ReversalsWho}; back: {o.BackWho}; left open: {o.OutWho}");
            }
        }
    }

    public static void Run(T t)
    {
        foreach (var fps in new[] { 30f, 60f, 144f })
        {
            foreach (var o in Measure(fps))
            {
                // At rest (the two hands lying still against each other), in every kind of scene: the targets.
                t.Check(string.Create(CultureInfo.InvariantCulture, $"fingers, {o.Kind} at {fps:F0}: at rest, held finger joints keep still ({o.RestMove:F1} degrees a second at most, under {RestMove:F0}; {o.Still} frames; {o.RestMoveWho})"), o.Settled > 0 && o.RestMove < RestMove);
                t.Check(string.Create(CultureInfo.InvariantCulture, $"fingers, {o.Kind} at {fps:F0}: at rest, held finger joints do not twitch ({o.RestReversals:F2} turns back a second at most, under {RestReversals:F1}; {o.RestReversalsWho})"), o.RestReversals < RestReversals);

                // And over every settled frame, the other hand moving under the fingers or not: not to get worse.
                var (move, turns) = Moving(o.Kind);
                t.Check(string.Create(CultureInfo.InvariantCulture, $"fingers, {o.Kind} at {fps:F0}: settled, held finger joints move little ({o.Move:F1} degrees a second at most, under {move:F0}; {o.MoveWho})"), o.Move < move);
                t.Check(string.Create(CultureInfo.InvariantCulture, $"fingers, {o.Kind} at {fps:F0}: settled, held finger joints seldom turn back ({o.Reversals:F2} a second at most, under {turns:F1}; {o.ReversalsWho})"), o.Reversals < turns);
                t.Check(string.Create(CultureInfo.InvariantCulture, $"fingers, {o.Kind} at {fps:F0}: no finger joint opens back past the animation ({o.Back:F1} degrees at most; {o.BackWho})"), o.Back <= BackMost);
                t.Check(string.Create(CultureInfo.InvariantCulture, $"fingers, {o.Kind} at {fps:F0}: no finger is left open while its neighbours curl ({o.Out:F0} degrees less than them at most, {OutMost:F0} allowed; {o.OutWho})"), o.Out <= OutMost);
            }
        }
    }

    /// <summary> Over every settled frame of a kind of scene, the other hand moving under the fingers or not, how much a joint may move a second and turn back a second. </summary>
    private static (float Move, float Turns) Moving(string kind) => kind switch
    {
        "idle side by side" => (15f, 0.5f),
        "idle face to face" => (28f, 1.0f),
        "seated" => (25f, 1.0f),
        "walking side by side" => (25f, 1.0f),
        _ => (90f, 3.5f),
    };
}
