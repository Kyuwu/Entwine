using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Hands held between a standing body and one sitting down, its shoulder far below the other's. Done badly, one hand
/// lies flat on the other, then stands open like a claw with its fingers pointing up, the other hand turned right up at
/// the wrist. The hands should clasp as they do between two standing bodies: palm to palm,
/// wrists not bent back, lying across each other with each hand's fingers closing round the other.
/// </summary>
internal static class HoldSeatedTests
{
    private const float Degrees = 180f / MathF.PI;

    /// <summary> How a pair of held hands sits, as seen on the bones. "A" is the standing body's hand, "B" the seated one's. </summary>
    internal struct Look
    {
        /// <summary> Degrees between the first palm and the way back from the second: 0 is palm to palm. </summary>
        public float Facing;

        /// <summary> Along the first palm, from it to the second hand's middle, in metres: positive is in front of it. </summary>
        public float InFrontOfA;

        /// <summary> The same seen from the second hand: negative means the first hand lies on the back of the second. </summary>
        public float InFrontOfB;

        /// <summary> Degrees between the two hands' fingers, seen flat on the first palm. </summary>
        public float Cross;

        /// <summary> How much each hand's index finger bends toward its own palm, wrist to tip: positive toward it, negative backward. </summary>
        public float BendA, BendB;

        /// <summary>
        /// How far each hand's index and middle fingertips reach past the middle of the other hand, along the way the
        /// hand's own palm faces, in metres: positive means they wrap round it, negative that they stop short or point away.
        /// </summary>
        public float WrapA, WrapB;

        /// <summary> Degrees between each hand's fingers and its forearm: how far the wrist is bent, any way. </summary>
        public float WristA, WristB;

        public Vector3 PalmA, PalmB, FingersA, FingersB, ForearmA, ForearmB;

        public override readonly string ToString()
            => string.Create(CultureInfo.InvariantCulture,
                $"palms {Facing,5:F1} deg off facing, {InFrontOfA * 100f,4:F1}/{InFrontOfB * 100f,4:F1} cm in front of each other; wrists bent {WristA,3:F0}/{WristB,3:F0} deg; "
                + $"fingers {Cross,3:F0} deg across, bent {BendA:+0.00;-0.00}/{BendB:+0.00;-0.00} toward the palm, tips {WrapA * 100f:+0.0;-0.0}/{WrapB * 100f:+0.0;-0.0} cm past the other hand; "
                + $"palm {Fmt(PalmA)}/{Fmt(PalmB)} fingers {Fmt(FingersA)}/{Fmt(FingersB)} forearm {Fmt(ForearmA)}/{Fmt(ForearmB)}");

        private static string Fmt(Vector3 v) => string.Create(CultureInfo.InvariantCulture, $"({v.X:+0.00;-0.00},{v.Y:+0.00;-0.00},{v.Z:+0.00;-0.00})");
    }

    private static Vector3 Grip(FakeCharacter body, string side)
        => (body.WorldNow($"j_te_{side}") + body.WorldNow($"j_naka_a_{side}")) * 0.5f;

    private static Vector3 Flat(Vector3 v, Vector3 normal) => Vector3.Normalize(v - normal * Vector3.Dot(v, normal));

    /// <summary> How much a finger bends toward the palm from the wrist to its tip: the change of direction along the palm. </summary>
    private static float Bend(FakeCharacter body, string side, string finger, Vector3 palm)
    {
        var wrist = body.WorldNow($"j_te_{side}");
        var a = body.WorldNow($"j_{finger}_a_{side}");
        var b = body.WorldNow($"j_{finger}_b_{side}");
        var c = body.WorldNow($"iv_{finger}_c_{side}");
        return Vector3.Dot(Vector3.Normalize(c - b) - Vector3.Normalize(a - wrist), palm);
    }

    /// <summary>
    /// How far a hand's index or middle fingertip, the further of the two, gets past the other hand's middle along its
    /// own palm. (The further one, not the two together, so a finger may lie flat on the other hand's fingers, where
    /// they wrap round its edge, instead of going through them.)
    /// </summary>
    private static float Wrap(FakeCharacter body, string side, Vector3 palm, FakeCharacter other, string otherSide)
    {
        var middle = Grip(other, otherSide);
        return MathF.Max(Vector3.Dot(body.WorldNow($"iv_hito_c_{side}") - middle, palm), Vector3.Dot(body.WorldNow($"iv_naka_c_{side}") - middle, palm));
    }

    /// <summary> How much a hand's index finger bends toward its own palm, wrist to tip. </summary>
    internal static float IndexBend(FakeCharacter body, string side) => Bend(body, side, "hito", HandLookTests.Palm(body, side));

    public static Look Measure(FakeCharacter one, string sideA, FakeCharacter two, string sideB)
    {
        var palmA = HandLookTests.Palm(one, sideA);
        var palmB = HandLookTests.Palm(two, sideB);
        var gripA = Grip(one, sideA);
        var gripB = Grip(two, sideB);
        var look = new Look
        {
            PalmA = palmA, PalmB = palmB,
            FingersA = HandLookTests.Fingers(one, sideA), FingersB = HandLookTests.Fingers(two, sideB),
            ForearmA = Vector3.Normalize(one.WorldNow($"j_te_{sideA}") - one.WorldNow($"j_ude_b_{sideA}")),
            ForearmB = Vector3.Normalize(two.WorldNow($"j_te_{sideB}") - two.WorldNow($"j_ude_b_{sideB}")),
            Facing = DeformMath.AngleDegrees(palmA, -palmB),
            InFrontOfA = Vector3.Dot(gripB - gripA, palmA),
            InFrontOfB = Vector3.Dot(gripA - gripB, palmB),
            BendA = Bend(one, sideA, "hito", palmA),
            BendB = Bend(two, sideB, "hito", palmB),
            WrapA = Wrap(one, sideA, palmA, two, sideB),
            WrapB = Wrap(two, sideB, palmB, one, sideA),
        };
        look.WristA = DeformMath.AngleDegrees(look.FingersA, look.ForearmA);
        look.WristB = DeformMath.AngleDegrees(look.FingersB, look.ForearmB);
        look.Cross = DeformMath.AngleDegrees(Flat(look.FingersA, palmA), Flat(look.FingersB, palmA));
        return look;
    }

    // ---- the made-up scene ----

    /// <summary> An arm as <see cref="ArmMover.Pose"/> takes it, in degrees: zero is hanging as the body was made. </summary>
    internal readonly record struct ArmPose(float Raise, float Outward, float Bend, float Roll, float Flex);

    private static readonly ArmPose Hanging = new(0f, 5f, 10f, 0f, 0f);
    private static readonly ArmPose OnTheSeat = new(-10f, 10f, 0f, 0f, -25f);
    private static readonly ArmPose OnTheLap = new(10f, 0f, 60f, 30f, 0f);

    /// <summary> A body sitting on the edge of a seat, its shoulders <paramref name="drop"/> lower, both arms posed as the animation has them. </summary>
    public static FakeCharacter Seated(Vector3 position, float yaw, float drop, ArmPose arms)
    {
        var body = FakeCharacter.Seated(position, yaw, drop);
        foreach (var side in new[] { "r", "l" })
            new ArmMover(body, side).Pose(arms.Raise, arms.Outward, arms.Bend, arms.Roll, arms.Flex);

        body.ResetPose();
        return body;
    }

    /// <summary>
    /// One scene: which hand of the standing body holds which of the other's, where the other is, which way it faces,
    /// how low it sits (0: standing), its arms. <paramref name="Settles"/>: false where the seated arm itself swings
    /// round under the hold for a while (where the elbow goes is the arm's business, not the hands'), so the hands
    /// turn over with it before they settle; only how they end up is checked there. <paramref name="Taken"/>: false where
    /// no arm can hold there as an arm does, so the hold is not taken at all.
    /// </summary>
    internal readonly record struct Case(string Name, string SideA, string SideB, Vector3 At, float Yaw, float Drop, ArmPose Arms, bool Settles = true, bool Taken = true);

    private static Vector3 Around(float degrees, float distance) => new Vector3(MathF.Sin(degrees / Degrees), 0f, MathF.Cos(degrees / Degrees)) * distance;

    /// <summary> The standing body is at the origin facing +Z, its right hand at -X. Seated bodies sit 40 cm lower. </summary>
    internal static readonly Case[] Cases =
    [
        new("standing side by side, the wanted look", "r", "l", new Vector3(-0.60f, 0f, 0f), 0f, 0f, new ArmPose(0f, 0f, 0f, 0f, 0f)),
        new("seated beside her, arm hanging", "r", "l", new Vector3(-0.55f, 0f, 0.05f), 0f, 0.40f, Hanging),
        new("seated beside her, hand on the seat", "r", "l", new Vector3(-0.55f, 0f, 0.05f), 0f, 0.40f, OnTheSeat),
        new("seated, the standing one in front of her", "r", "l", new Vector3(0f, 0f, 0.35f), 180f, 0.40f, Hanging),
        // The standing one's hand is in fact behind her left shoulder, a little lower: her arm could only reach it with the
        // upper arm in behind her back, the elbow up behind her shoulder (see ArmsInRange). Not taken.
        new("seated, the standing one at her front left", "r", "l", new Vector3(-0.50f, 0f, 0f), 315f, 0.40f, Hanging, Settles: false, Taken: false),
        new("seated, the standing one a step behind", "r", "l", new Vector3(-0.50f, 0f, -0.25f), 0f, 0.40f, Hanging),
        new("seated, elbow bent, hand on the lap", "r", "l", new Vector3(-0.55f, 0f, 0.05f), 0f, 0.40f, OnTheLap),
        new("seated, left hand in left hand", "l", "l", Around(30f, 0.35f), 0f, 0.40f, OnTheSeat),
    ];

    /// <summary>
    /// For the probe only: here the seated arm keeps circling round under the hold (the elbow's side never settles),
    /// and the hands, following it, never quite face. An open matter of the arm, not of the hold's look.
    /// </summary>
    internal static readonly Case Circling = new("seated close, turned toward her (the arm keeps circling)", "r", "l", Around(300f, 0.35f), 45f, 0.40f, Hanging, Settles: false);

    /// <summary>
    /// Gives every bone a turn of its own without moving it, as the game's bones have: which way a bone's own axes
    /// point says nothing about where it is, so the hold has to come out the same.
    /// </summary>
    public static void TurnBoneAxes(FakeCharacter body, int seed)
    {
        var rng = new Random(seed);
        foreach (var partial in body.Partials)
        {
            foreach (var bone in partial.Bones)
            {
                var axis = Vector3.Normalize(new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f));
                bone.Rot = Quaternion.Normalize(bone.Rot * Quaternion.CreateFromAxisAngle(axis, (float)rng.NextDouble() * MathF.PI));
            }
        }

        body.ResetPose();
    }

    internal sealed class Scene : IDisposable
    {
        public readonly Case Case;
        public readonly World World = new() { HandsEnabled = true };
        public readonly FakeCharacter One, Two;
        public readonly Member A, B;
        private readonly int handA, handB;

        /// <param name="grab"> The standing body's grab distance: the user's own hand reaches 60 cm. </param>
        public Scene(Case c, float grab = 0.6f, bool turnAxes = false)
        {
            Case = c;
            One = FakeCharacter.WithSockets(Vector3.Zero, 0f, 0.95f);
            Two = c.Drop > 0f ? Seated(c.At, c.Yaw, c.Drop, c.Arms) : FakeCharacter.WithSockets(c.At, c.Yaw);
            if (turnAxes)
            {
                TurnBoneAxes(One, 11);
                TurnBoneAxes(Two, 12);
            }

            A = World.Add(One, "Standing");
            B = World.Add(Two, "Seated");

            // Only the two hands this is about.
            handA = c.SideA == "r" ? 0 : 1;
            handB = c.SideB == "r" ? 0 : 1;
            A.Setup.Hands![1 - handA].Enabled = false;
            B.Setup.Hands![1 - handB].Enabled = false;
            A.Setup.Hands[handA].GrabDistance = grab;
        }

        public HandState HandA => A.Hands[handA];
        public HandState HandB => B.Hands[handB];

        /// <summary> The pair's arrangement: from the palm of the hand that keeps it toward the other, as the engine eases it. </summary>
        public Vector3 Contact => HandA.Id < HandB.Id ? HandA.Contact : HandB.Contact;

        public Look Look() => Measure(One, Case.SideA, Two, Case.SideB);

        public void Dispose()
        {
            One.Dispose();
            Two.Dispose();
        }
    }

    // ---- the checks ----

    public static void Run(T t)
    {
        ContactKeepsWristsStraight(t);
        foreach (var c in Cases)
            Clasp(t, c);
        BoneAxesDoNotMatter(t);
        AllRound(t);
        ApprovedSeatedArm(t);
        ArmsInRange(t);
        TurnsAway(t);
        StandingArmsStay(t);
    }

    /// <summary>
    /// Letting go for an arm up behind its shoulder (LinkEngine.UpBehind) is for the arm a hold has put there, not for
    /// an arm the animation raises: every standing hold of the twist scan, emotes too, keeps its hold as before. An
    /// earlier try counted an arm raised out to the side in a wave, its elbow a little behind the line of the
    /// shoulders, and let go of the hold in the middle of the wave (held 2933 frames, then 463).
    /// </summary>
    private static void StandingArmsStay(T t)
    {
        var (scenes, lets, names) = (0, 0, new List<string>());
        foreach (var scene in TwistTests.Scenes().Where(s => s.Kind == TwistTests.Kind.Hold && s.Drop == 0f))
        {
            scenes++;
            World? world = null;
            TwistTests.Play(scene, 60f, (stage, _, _) => world = stage.World);
            var said = world?.Notes.Count(n => n.EndsWith("an arm would go up behind its back", StringComparison.Ordinal)) ?? 0;
            if (said > 0)
                names.Add($"{scene.Name}: {said}");
            lets += said;
        }

        t.Check($"standing holds, {scenes} scenes of the twist scan: none lets go for an arm up behind its shoulder ({lets}{(names.Count > 0 ? ": " + string.Join("; ", names) : string.Empty)})", scenes > 30 && lets == 0);
    }

    /// <summary>
    /// Held at her side, and then she turns away from the other until he is behind her shoulder, stays so, and turns
    /// back. Kept on, the hold would put her elbow up behind her shoulder, up to 129 degrees back from hanging, in
    /// about half of the held arm-frames (343 of 697 turned to 45 degrees). The two let go as her arm goes up, do not
    /// take hold again while she stays turned away, and hold again once she has turned back.
    /// </summary>
    private static void TurnsAway(T t)
    {
        var start = new Case("seated beside her, she turns away", "r", "l", new Vector3(-0.55f, 0f, 0.05f), 0f, 0.40f, Hanging);
        foreach (var away in new[] { -45f, -60f, -90f })
        {
            using var scene = new Scene(start);
            const float fps = 60f;
            int held = 0, raised = 0, lets = 0, takes = 0, heldTurned = 0;
            var wasHeld = false;
            for (var frame = 1; frame <= (int)(24f * fps); frame++)
            {
                var s = frame / fps;
                var yaw = away * (DeformMath.SmoothStep(3f, 7f, s) - DeformMath.SmoothStep(15f, 19f, s));
                scene.Two.Place(start.At, yaw, 1f);
                scene.World.Frame(1f / fps);

                var isHeld = scene.HandB.Weight > 0.5f;
                if (isHeld && !wasHeld)
                    takes++;
                if (wasHeld && !isHeld)
                    lets++;
                wasHeld = isHeld;
                if (!isHeld)
                    continue;

                held++;
                if (s > 9f && s < 15f)
                    heldTurned++;
                var shoulder = scene.Two.Now("j_ude_a_l").Pos;
                var elbow = scene.Two.Now("j_ude_b_l").Pos;
                var upper = Vector3.Normalize(elbow - shoulder);
                if ((MathF.Abs(upper.X) < 0.6f && MathF.Atan2(-upper.Z, -upper.Y) * Degrees > 75f) || (elbow.Y > shoulder.Y && elbow.Z < shoulder.Z - 0.05f))
                    raised++;
            }

            var said = scene.World.Notes.Any(n => n.EndsWith("an arm would go up behind its back", StringComparison.Ordinal));
            t.Check(string.Create(CultureInfo.InvariantCulture,
                    $"seated hold, she turns {-away:F0} degrees away and back: her arm does not go up behind her shoulder ({raised} of {held} held arm-frames, 60 allowed), the two let go and stay apart while she is turned away ({heldTurned} held frames, {lets} lets go, {takes} takes), and hold again at the end ({scene.HandB.Weight:F2}); the log says why ({said})"),
                raised <= 60 && heldTurned == 0 && lets <= 2 && takes <= 3 && scene.HandB.Weight > 0.9f && said);
        }
    }

    /// <summary>
    /// Seated, with the standing one at her front left, her left arm can end up outside what an arm can do: the upper
    /// arm raised backward past level, the elbow above and behind her shoulder (388 of 904 held arm-frames, if held).
    /// Every seated scene of the twist scan and every still one, both bodies'
    /// held arms (more than half held): the upper arm more than 75 degrees back from hanging (and not out to the side), or
    /// the elbow above the shoulder and more than 5 cm behind it, in at most 1 in 20 held arm-frames of a scene. That one
    /// scene is not taken at all.
    /// </summary>
    private static void ArmsInRange(T t)
    {
        var scenes = TwistTests.Scenes().Where(s => s.Kind == TwistTests.Kind.Hold && s.Drop > 0f)
            .Concat(FingerSteadyTests.Cases().Select(c => c.Scene).Where(s => s.Drop > 0f && s.Name.StartsWith("still, ", StringComparison.Ordinal)));
        var (worst, worstName, frontLeft) = (0f, "", 0);
        var lines = new List<string>();
        foreach (var scene in scenes)
        {
            int held = 0, back = 0, up = 0;
            TwistTests.Play(scene, 60f, (stage, _, _) =>
            {
                foreach (var (body, member) in new[] { (stage.One, stage.A), (stage.Two, stage.B) })
                {
                    foreach (var side in new[] { "r", "l" })
                    {
                        var hand = member.Hands.FirstOrDefault(h => h.Setup.End == $"j_te_{side}");
                        if (hand == null || hand.Weight <= 0.5f)
                            continue;

                        held++;
                        var shoulder = body.Now($"j_ude_a_{side}").Pos;
                        var elbow = body.Now($"j_ude_b_{side}").Pos;
                        var upper = Vector3.Normalize(elbow - shoulder);
                        if (MathF.Abs(upper.X) < 0.6f && MathF.Atan2(-upper.Z, -upper.Y) * Degrees > 75f)
                            back++;
                        if (elbow.Y > shoulder.Y && elbow.Z < shoulder.Z - 0.05f)
                            up++;
                    }
                }
            });

            if (scene.Name.Contains("the standing one at her front left", StringComparison.Ordinal))
                frontLeft += held;
            var share = (float)Math.Max(back, up) / Math.Max(held, 1);
            if (share > worst)
                (worst, worstName) = (share, scene.Name);
            if (back + up > 0)
                lines.Add(string.Create(CultureInfo.InvariantCulture, $"{scene.Name}: {back} and {up} of {held}"));
        }

        t.Check(string.Create(CultureInfo.InvariantCulture, $"seated holds: held arms stay within what a shoulder does (upper arm far back, or elbow up behind the shoulder, in {worst * 100f:F1} % of a scene's held arm-frames at most, 5 allowed: {worstName}; {string.Join("; ", lines)})"),
            worst <= 0.05f);
        t.Check($"seated holds: with the standing one at her front left nothing is held ({frontLeft} held arm-frames)", frontLeft == 0);
    }

    /// <summary>
    /// The wanted look seated, left hand in left hand: her arm hangs and the forearm comes up behind her to his hand,
    /// the hand held behind her back; not her upper arm up level with her shoulder and 50 degrees back, the elbow
    /// pointing up, 33 cm from there. Held, her elbow stays within 3 cm of the wanted place and her upper arm hangs.
    /// </summary>
    private static void ApprovedSeatedArm(T t)
    {
        var scene = TwistTests.Scenes().First(s => s.Name == "hold, seated, left hand in left hand; steps away and back");

        // Where the wanted look has her left elbow and wrist from one second in to three, world metres.
        var (elbowThen, wristThen) = (new Vector3(0.462f, 0.670f, 0.298f), new Vector3(0.336f, 0.761f, 0.120f));
        float elbowOff = 0f, wristOff = 0f, highest = float.MinValue;
        TwistTests.Play(scene, 60f, (stage, k, _) =>
        {
            if (k < 60 || k > 180)
                return;
            var shoulder = stage.Two.WorldNow("j_ude_a_l");
            var elbow = stage.Two.WorldNow("j_ude_b_l");
            elbowOff = MathF.Max(elbowOff, Vector3.Distance(elbow, elbowThen));
            wristOff = MathF.Max(wristOff, Vector3.Distance(stage.Two.WorldNow("j_te_l"), wristThen));
            highest = MathF.Max(highest, MathF.Asin(Math.Clamp(Vector3.Normalize(elbow - shoulder).Y, -1f, 1f)) * Degrees);
        });

        t.Check($"seated hold, left hand in left hand: her arm as wanted, hanging, the forearm up behind her (elbow {elbowOff * 100f:F1} cm and wrist {wristOff * 100f:F1} cm from the wanted place at most, 3 and 5 allowed; upper arm {-highest:F0} degrees below level at the least, 45 wanted)",
            elbowOff < 0.03f && wristOff < 0.05f && highest < -45f);
    }

    /// <summary>
    /// The maths on its own: forearms well apart, as when a standing body reaches down to a seated one whose forearm
    /// comes up to meet it. However the palms start out, the direction between them never asks a wrist to bend far back.
    /// </summary>
    private static void ContactKeepsWristsStraight(T t)
    {
        var rng = new Random(31);
        Vector3 Any() => Vector3.Normalize(new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f));

        foreach (var apart in new[] { 100f, 140f })
        {
            var forearmA = -Vector3.UnitY;
            var forearmB = Vector3.Transform(forearmA, Quaternion.CreateFromAxisAngle(Vector3.UnitX, apart / Degrees));
            var worst = 0f;
            for (var k = 0; k < 400; k++)
            {
                // Palms as an arm leaves them: at a right angle to their own forearm.
                var palmA = Flat(Any(), forearmA);
                var palmB = Flat(Any(), forearmB);
                var contact = HandShape.ContactNormal(forearmA, palmA, forearmB, palmB, Vector3.Zero, Vector3.Zero);
                worst = MathF.Max(worst, MathF.Max(HandShape.WristBend(forearmA, contact), HandShape.WristBend(forearmB, contact)));
            }

            t.Check($"seated hold, maths: forearms {apart:F0} degrees apart, the palms never face so far along a forearm that its wrist bends back more than 30 degrees (worst {worst:F1})", worst < 30f);
        }

        t.Near("seated hold, maths: a palm at a right angle to its forearm asks no bend", HandShape.WristBend(-Vector3.UnitY, Vector3.UnitX), 0f, 1e-3f);
        t.Near("seated hold, maths: a palm facing along it asks a right angle", HandShape.WristBend(-Vector3.UnitY, -Vector3.UnitY), 90f, 1e-3f);
    }

    /// <summary> One scene from taking hold to three seconds in: how the hands sit at the end, and that they get there smoothly. </summary>
    private static void Clasp(T t, Case c)
    {
        if (!c.Taken)
        {
            NotTaken(t, c);
            return;
        }

        using var scene = new Scene(c);
        float turnover = 0f, worstStep = 0f, worstTurn = 0f, worstTip = 0f;
        var lastContact = Vector3.Zero;
        var lastWrist = scene.One.Now($"j_te_{c.SideA}");
        var lastTip = scene.One.WorldNow($"iv_hito_c_{c.SideA}");
        var lastOther = scene.Two.Now($"j_te_{c.SideB}");
        for (var frame = 1; frame <= 180; frame++)
        {
            scene.World.Frame();

            // Once fully held, the hands stay the way round they are...
            if (scene.HandA.Weight >= 0.99f)
            {
                if (lastContact != Vector3.Zero)
                    turnover += DeformMath.AngleDegrees(lastContact, scene.Contact);
                lastContact = scene.Contact;
            }

            // ...and from the first second on they are still.
            var wrist = scene.One.Now($"j_te_{c.SideA}");
            var other = scene.Two.Now($"j_te_{c.SideB}");
            var tip = scene.One.WorldNow($"iv_hito_c_{c.SideA}");
            if (frame > 60)
            {
                worstStep = MathF.Max(worstStep, MathF.Max(Vector3.Distance(wrist.Pos, lastWrist.Pos), Vector3.Distance(other.Pos, lastOther.Pos)));
                worstTurn = MathF.Max(worstTurn, MathF.Max(EmoteTestsTurn(lastWrist.Rot, wrist.Rot), EmoteTestsTurn(lastOther.Rot, other.Rot)));
                worstTip = MathF.Max(worstTip, Vector3.Distance(tip, lastTip));
            }

            lastWrist = wrist;
            lastOther = other;
            lastTip = tip;
        }

        var look = scene.Look();
        var name = $"seated hold, {c.Name}";
        t.Check($"{name}: held at full strength", scene.HandA.Weight == 1f && scene.HandB.Weight == 1f);
        t.Check($"{name}: palm to palm ({look.Facing:F2} degrees off)", look.Facing < 1f);
        // And the room the balls of the thumbs take, so neither thumb's base is inside the other hand.
        var thickness = HandShape.HalfThickness * (scene.HandA.PalmLength + scene.HandB.PalmLength) + LinkEngine.Hollow(scene.HandA, scene.HandB);
        t.Check($"{name}: touching, a hand's thickness apart with room for the balls of the thumbs, neither on the back of the other ({look.InFrontOfA * 1000f:F1} and {look.InFrontOfB * 1000f:F1} mm, {thickness * 1000f:F1} wanted)",
            MathF.Abs(look.InFrontOfA - thickness) < 0.001f && MathF.Abs(look.InFrontOfB - thickness) < 0.001f);
        t.Check($"{name}: neither wrist bent far back or forward ({look.WristA:F0} and {look.WristB:F0} degrees between fingers and forearm)", look.WristA < 45f && look.WristB < 45f);
        // A wrist bends sideways only so far (18 degrees toward the thumb, 28 toward the little finger), so
        // forearms that come in nearly straight at each other are laid across a little less.
        t.Check($"{name}: the hands lie across each other ({look.Cross:F0} degrees)", look.Cross > 45f && look.Cross < 140f);
        var (depth, where) = ClaspMeter.Overlap(new HandBody(scene.One, c.SideA), new HandBody(scene.Two, c.SideB));
        var open = ClaspChecks.StillOpen.FirstOrDefault(o => o.Scene == c.Name);
        t.Check($"{name}: the hands do not pass into each other ({depth * 1000f:F1} mm at the deepest, {where}{(open.Scene != null ? $"; still open, no deeper than {open.Depth * 1000f:F0} mm" : string.Empty)})",
            depth < (open.Scene != null ? open.Depth : ClaspChecks.Still));
        t.Check($"{name}: each hand's fingers close toward its own palm ({look.BendA:F2} and {look.BendB:F2})", look.BendA > 0.5f && look.BendB > 0.5f);
        t.Check($"{name}: and round the other hand, the tips past its middle ({look.WrapA * 1000f:F1} and {look.WrapB * 1000f:F1} mm)", look.WrapA > 0.005f && look.WrapB > 0.005f);

        if (c.Settles)
        {
            t.Check($"{name}: once fully held the hands do not turn over ({turnover:F0} degrees of turning in all)", turnover < 45f);
            t.Check($"{name}: and from the first second on the hands keep still (wrists {worstStep * 1000f:F2} mm and {worstTurn:F2} degrees a frame at most, fingertip {worstTip * 1000f:F2} mm)",
                worstStep < 0.002f && worstTurn < 2f && worstTip < 0.003f);
        }
    }

    /// <summary> A scene where no arm can hold as an arm does: neither hand takes the other, both arms stay as the animation has them, and the log says why. </summary>
    private static void NotTaken(T t, Case c)
    {
        using var scene = new Scene(c);
        var most = 0f;
        for (var frame = 1; frame <= 180; frame++)
        {
            scene.World.Frame();
            most = MathF.Max(most, MathF.Max(scene.HandA.Weight, scene.HandB.Weight));
        }

        var said = scene.World.Notes.FirstOrDefault(n => n.Contains("does not take", StringComparison.Ordinal)) ?? "nothing";
        t.Check($"seated hold, {c.Name}: not taken, as her arm would have to go in behind her back ({most:F2} held at most; the log: {said})",
            most == 0f && scene.One.PoseIsUntouched(out _) && scene.Two.PoseIsUntouched(out _) && said.EndsWith("an arm would have to go in behind its back", StringComparison.Ordinal));
    }

    private static float EmoteTestsTurn(Quaternion from, Quaternion to)
        => 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(Quaternion.Dot(from, to)))) * Degrees;

    /// <summary> The game's bones each have axes of their own; the made-up ones mostly do not. Where the hands end up cannot depend on that. </summary>
    private static void BoneAxesDoNotMatter(T t)
    {
        var c = Cases[3];
        using var plain = new Scene(c);
        using var turned = new Scene(c, turnAxes: true);
        plain.World.Run(150);
        turned.World.Run(150);
        var worst = 0f;
        foreach (var (body, other) in new[] { (plain.One, turned.One), (plain.Two, turned.Two) })
        {
            foreach (var bone in body.Partials[0].Bones)
                worst = MathF.Max(worst, Vector3.Distance(body.WorldNow(bone.Name), other.WorldNow(bone.Name)));
        }

        t.Check($"seated hold: bones with axes of their own end up in the same places ({worst * 1000f:F3} mm apart at most)", worst < 0.0005f);
    }

    /// <summary>
    /// The seated body all round the standing one, facing every way, a right or a left hand in its left: no hold ends
    /// with a wrist bent far back or forward. Before the wrists counted, 1 in 6 did, as far as 83 degrees.
    /// </summary>
    private static void AllRound(T t)
    {
        var (count, worst, sum, bent) = Sweep(standing: false, ["r", "l"], [0.35f, 0.5f], [Hanging, OnTheSeat], frames: 150, report: null);
        // (A hold that would wring a wrist, take her upper arm in behind her back, or put her elbow up behind her
        // shoulder, most of those 100 to 115 degrees back from hanging, is not taken or is let go: about 130 of the 206
        // places that could hold do.)
        t.Check($"seated hold, all round: {count} holds; the wrists end up bent {sum / Math.Max(count, 1):F1} degrees on average, {worst:F0} at most, {bent} past 50 (fewer than 1 in 50)",
            count > 125 && worst < 60f && sum / count < 15f && bent * 50 < count);
    }

    /// <summary>
    /// One seated scene of the sweep played at one frame rate: whether the hold was ever taken, whether it was let go of
    /// for an arm up behind the shoulder, held at the end, and in how many held frames the seated arm was up behind.
    /// </summary>
    internal readonly record struct Drop(string Name, bool Took, bool UpLet, bool HeldEnd, int Raised, int Held);

    /// <summary> The seated sweep played at one frame rate for <paramref name="seconds"/>, one entry a scene in a fixed order. </summary>
    internal static List<Drop> Drops(float fps, float seconds, float[] distances, ArmPose[] arms)
    {
        var list = new List<Drop>();
        foreach (var sideA in new[] { "r", "l" })
        foreach (var distance in distances)
        for (var around = 0; around < 360; around += 30)
        for (var yaw = 0; yaw < 360; yaw += 45)
        foreach (var arm in arms)
        {
            var c = new Case($"{sideA}-l at {around} deg {distance:F2} m, facing {yaw}, arms {arm}", sideA, "l", Around(around, distance), yaw, 0.40f, arm);
            using var scene = new Scene(c);
            var (took, raised, held) = (false, 0, 0);
            for (var frame = 0; frame < (int)MathF.Round(seconds * fps); frame++)
            {
                scene.World.Frame(1f / fps);
                took |= scene.HandA.Weight > 0f;
                if (scene.HandB.Weight <= 0.5f)
                    continue;

                held++;
                var shoulder = scene.Two.Now("j_ude_a_l").Pos;
                var elbow = scene.Two.Now("j_ude_b_l").Pos;
                var upper = Vector3.Normalize(elbow - shoulder);
                if ((MathF.Abs(upper.X) < 0.6f && MathF.Atan2(-upper.Z, -upper.Y) * Degrees > 75f) || (elbow.Y > shoulder.Y && elbow.Z < shoulder.Z - 0.05f))
                    raised++;
            }

            var upLet = scene.World.Notes.Any(n => n.EndsWith("an arm would go up behind its back", StringComparison.Ordinal));
            list.Add(new Drop(c.Name, took, upLet, scene.HandA.Weight >= 0.99f, raised, held));
        }

        return list;
    }

    /// <summary> "seatdrops [fps=30,60,144] [seconds=4]": the seated sweep at each frame rate, the takes that were let go of for an arm up behind, and the scenes that end otherwise at another rate. </summary>
    public static void DropsProbe(float[] rates, float seconds)
    {
        var runs = rates.Select(fps => (fps, list: Drops(fps, seconds, [0.35f, 0.5f, 0.65f], [Hanging, OnTheSeat, OnTheLap]))).ToList();
        foreach (var (fps, list) in runs)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{fps,4:F0} fps: {list.Count} scenes, {list.Count(d => d.Took)} taken, {list.Count(d => d.UpLet)} let go for an arm up behind, {list.Count(d => d.HeldEnd)} held at the end; held arm-frames up behind {list.Sum(d => d.Raised)} of {list.Sum(d => d.Held)}"));
            foreach (var d in list.Where(d => d.UpLet).Take(12))
                Console.WriteLine($"      let go: {d.Name} (held at the end {d.HeldEnd}, raised {d.Raised} of {d.Held})");
        }

        var first = runs[0].list;
        for (var i = 0; i < first.Count; i++)
        {
            var ends = runs.Select(r => r.list[i].HeldEnd).ToList();
            if (ends.Any(e => e != ends[0]))
                Console.WriteLine($"   ends otherwise by frame rate: {first[i].Name}: {string.Join(", ", runs.Select(r => string.Create(CultureInfo.InvariantCulture, $"{r.fps:F0} fps {(r.list[i].HeldEnd ? "held" : "free")}{(r.list[i].UpLet ? " (let go)" : "")}")))}");
        }
    }

    /// <summary> Runs the second body at every place round the first and every way it faces, and measures each hold at the end. </summary>
    private static (int Count, float Worst, float Sum, int Bent) Sweep(bool standing, string[] sidesA, float[] distances, ArmPose[] arms, int frames, List<(float Score, string Text)>? report)
    {
        int count = 0, bent = 0;
        float worst = 0f, sum = 0f;
        foreach (var sideA in sidesA)
        foreach (var distance in distances)
        for (var around = 0; around < 360; around += 30)
        for (var yaw = 0; yaw < 360; yaw += 45)
        foreach (var arm in arms)
        {
            var c = new Case($"{sideA}-l at {around} deg {distance:F2} m, facing {yaw}, arms {arm}", sideA, "l", Around(around, distance), yaw, standing ? 0f : 0.40f, arm);
            using var scene = new Scene(c);
            if (standing)
            {
                new ArmMover(scene.Two, "l").Pose(arm.Raise, arm.Outward, arm.Bend, arm.Roll, arm.Flex);
                scene.Two.ResetPose();
            }

            var turnover = 0f;
            var lastContact = Vector3.Zero;
            for (var frame = 0; frame < frames; frame++)
            {
                scene.World.Frame();
                if (scene.HandA.Weight >= 0.99f)
                {
                    if (lastContact != Vector3.Zero)
                        turnover += DeformMath.AngleDegrees(lastContact, scene.Contact);
                    lastContact = scene.Contact;
                }
            }

            if (scene.HandA.Weight < 0.99f)
                continue;

            var look = scene.Look();
            var wrist = MathF.Max(look.WristA, look.WristB);
            count++;
            sum += wrist;
            worst = MathF.Max(worst, wrist);
            bent += wrist > 50f ? 1 : 0;
            if (report != null)
            {
                var score = MathF.Max(0f, wrist - 45f) + MathF.Max(0f, look.Facing - 5f) + MathF.Max(0f, 45f - look.Cross) + MathF.Max(0f, look.Cross - 135f) + MathF.Max(0f, turnover - 45f);
                report.Add((score, $"{c.Name}: turned {turnover:F0} degrees once held; {look}"));
            }
        }

        return (count, worst, sum, bent);
    }

    // ---- probes, for looking into it by hand ----

    /// <summary> Prints each scene's held hands over the first three seconds, and writes the bones of a few frames for drawing when given a folder. </summary>
    public static void Probe(string? folder)
    {
        var cases = Cases.Append(Circling).ToArray();
        for (var i = 0; i < cases.Length; i++)
        {
            using var scene = new Scene(cases[i]);
            Console.WriteLine($"== {i}: {cases[i].Name}");
            var lines = new List<string>();
            for (var frame = 1; frame <= 200; frame++)
            {
                scene.World.Frame();
                if (frame % 15 == 0 && (frame <= 90 || frame % 60 == 0) || frame == 200)
                    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"   {frame / 60f:F2}s held {scene.HandA.Weight:F2}: {scene.Look()}"));

                if (folder != null && frame is 30 or 60 or 120 or 200)
                    lines.AddRange(Bones(scene.One, "A", frame).Concat(Bones(scene.Two, "B", frame)));
            }

            if (folder != null)
                File.WriteAllLines(Path.Combine(folder, $"case{i}.csv"), lines);
        }
    }

    /// <summary> The sweep with every hand and arm pose, seated or standing, listing the worst holds at the end. </summary>
    public static void Scan(bool standing)
    {
        var report = new List<(float Score, string Text)>();
        var (count, worst, sum, bent) = Sweep(standing, ["r", "l"], [0.35f, 0.5f, 0.65f], [Hanging, OnTheSeat, OnTheLap], frames: 180, report);
        Console.WriteLine($"{count} holds: wrists bent {sum / Math.Max(count, 1):F0} degrees on average, {worst:F0} at most, {bent} past 50; {report.Count(r => r.Score > 0f)} look wrong at the end");
        foreach (var (score, text) in report.OrderByDescending(r => r.Score).Take(25))
            Console.WriteLine($"{score,6:F0}  {text}");
    }

    /// <summary> Every bone with its parent, in the world, one line each: who, frame, name, from, to. </summary>
    internal static IEnumerable<string> Bones(FakeCharacter body, string who, int frame)
    {
        for (var p = 0; p < body.Partials.Length; p++)
        {
            var bones = body.Partials[p].Bones;
            foreach (var bone in bones)
            {
                if (bone.Parent < 0)
                    continue;
                var from = body.WorldNow(bones[bone.Parent].Name, p);
                var to = body.WorldNow(bone.Name, p);
                yield return string.Create(CultureInfo.InvariantCulture, $"{who},{frame},{bone.Name},{from.X},{from.Y},{from.Z},{to.X},{to.Y},{to.Z}");
            }
        }
    }
}
