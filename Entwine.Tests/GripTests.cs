using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// A holding hand: the fingers closing round what is under them, on made-up surfaces first and then in the engine,
/// on a body with a chest.
/// </summary>
internal static class GripTests
{
    private const float Degree = MathF.PI / 180f;
    private const float Pad = 0.006f;
    private static int serial;

    public static void Run(T t)
    {
        RoundABall(t);
        RoundALimb(t);
        OnSomethingFlat(t);
        WithinWhatAFingerCanDo(t);
        SpreadAndThumb(t);
        AHoldOnAChest(t);
        OtherActsKeepTheirFingers(t);
    }

    /// <summary> A straight finger of three parts starting at a point, the way given; its tip last. </summary>
    private static Vector3[] Finger(Vector3 from, Vector3 way, float first = 0.04f, float second = 0.025f, float third = 0.02f)
        => [from, from + way * first, from + way * (first + second), from + way * (first + second + third)];

    private static Vector3[] Closed(Vector3[] finger, Vector3 palm, float[] angles)
    {
        var points = (Vector3[])finger.Clone();
        var hinge = Vector3.Zero;
        for (var k = 0; k < angles.Length; k++)
        {
            hinge = HandGrip.Hinge(points[k + 1] - points[k], palm, hinge);
            HandGrip.Bend(points, k, hinge, angles[k]);
        }

        return points;
    }

    private static void RoundABall(T t)
    {
        // The palm lies on top of a ball; a finger starts at the palm's far edge, level with the palm, pointing on.
        var (normal, way) = (Vector3.UnitY, Vector3.UnitZ);
        var palm = -normal;
        foreach (var radius in new[] { 0.05f, 0.09f, 0.13f })
        {
            var surface = new GripSurface { Point = new Vector3(0.3f, 1f, 0.2f), Normal = normal, Round = radius };
            var finger = Finger(surface.Point + way * 0.045f + normal * Pad, way);
            var angles = new float[3];
            HandGrip.Wrap(finger, palm, way, surface, Pad, thumb: false, angles);
            var closed = Closed(finger, palm, angles);
            var (least, worst) = (float.MaxValue, 0f);
            for (var k = 1; k < closed.Length; k++)
            {
                var above = surface.Distance(closed[k]);
                least = MathF.Min(least, above);
                worst = MathF.Max(worst, MathF.Abs(above - Pad));
            }

            t.Check($"grip: round a ball of {radius * 100f:F0} cm every part of a finger ends with its pad on the skin (off by {worst * 1000f:F2} mm at the most) and none of it inside ({least * 1000f:F2} mm above)",
                worst < 0.0005f && least > 0f);
            t.Check($"grip: round a ball of {radius * 100f:F0} cm the finger closes ({angles[0] / Degree:F0}, {angles[1] / Degree:F0} and {angles[2] / Degree:F0} degrees), more the smaller the ball",
                angles.All(a => a > 2f * Degree) && angles.Sum() > 0.6f * (0.085f / radius));
        }

        // A ball that is half sunk in the body it is part of: past its edge the fingers lie on the body, not round the ball.
        var sunk = new GripSurface { Point = Vector3.Zero, Normal = normal, Round = 0.05f, Floor = 0.02f };
        var over = Finger(way * 0.045f + normal * Pad, way);
        var got = new float[3];
        HandGrip.Wrap(over, palm, way, sunk, Pad, thumb: false, got);
        var lies = Closed(over, palm, got);
        t.Check($"grip: on a ball that stands only 2 cm out of the body, the fingertip ends on the body round it ({(Vector3.Dot(lies[3], normal) + 0.02f) * 1000f:F1} mm above it), not under it",
            MathF.Abs(Vector3.Dot(lies[3], normal) + 0.02f - Pad) < 0.0005f);
    }

    private static void RoundALimb(T t)
    {
        // An arm of 4 cm, running left to right; the fingers go across it.
        var (normal, way) = (Vector3.UnitY, Vector3.UnitZ);
        var palm = -normal;
        var surface = new GripSurface { Point = Vector3.Zero, Normal = normal, Round = 0.04f, Axis = Vector3.UnitX };
        var finger = Finger(way * 0.02f + normal * Pad + Vector3.UnitX * 0.03f, way);
        var angles = new float[3];
        HandGrip.Wrap(finger, palm, way, surface, Pad, thumb: false, angles);
        var closed = Closed(finger, palm, angles);
        var worst = 0f;
        for (var k = 1; k < closed.Length; k++)
            worst = MathF.Max(worst, MathF.Abs(surface.Distance(closed[k]) - Pad));

        t.Check($"grip: round a limb the finger goes round it, each part on the skin (off by {worst * 1000f:F2} mm at the most), its tip {-closed[3].Y * 100f:F1} cm down the far side",
            worst < 0.0005f && closed[3].Y < -0.02f);

        // Something too thin to lie on: the finger closes as far as a finger goes and no further.
        var thin = new GripSurface { Point = Vector3.Zero, Normal = normal, Round = 0.006f, Axis = Vector3.UnitX };
        HandGrip.Wrap(finger, palm, way, thin, Pad, thumb: false, angles);
        t.Check($"grip: round something too thin to lie on, every joint closes as far as it goes ({angles[0] / Degree:F0}, {angles[1] / Degree:F0}, {angles[2] / Degree:F0} degrees) and stops there",
            angles[1] > 60f * Degree && angles[1] <= HandGrip.Most(1) * Degree + 1e-4f && angles[2] <= HandGrip.Most(2) * Degree + 1e-4f && angles.All(float.IsFinite));
    }

    private static void OnSomethingFlat(T t)
    {
        var (normal, way) = (Vector3.UnitY, Vector3.UnitZ);
        var palm = -normal;
        var surface = new GripSurface { Point = Vector3.Zero, Normal = normal };
        var angles = new float[3];

        // Lying on it already: nothing to do.
        var finger = Finger(way * 0.04f + normal * Pad, way);
        HandGrip.Wrap(finger, palm, way, surface, Pad, thumb: false, angles);
        t.Check($"grip: a finger that lies on something flat already stays as it is ({angles.Max(MathF.Abs) / Degree:F2} degrees)", angles.Max(MathF.Abs) < 0.5f * Degree);

        // Lifted off it by the animation: it comes down onto it, firm and flat.
        var lifted = Vector3.Normalize(way + normal * 0.35f);
        finger = Finger(way * 0.04f + normal * Pad, lifted);
        HandGrip.Wrap(finger, palm, way, surface, Pad, thumb: false, angles);
        var closed = Closed(finger, palm, angles);
        t.Check($"grip: a finger the animation holds up comes down flat onto it (tip {closed[3].Y * 1000f:F1} mm above, a pad is {Pad * 1000f:F0})",
            MathF.Abs(closed[3].Y - Pad) < 0.0005f && MathF.Abs(closed[1].Y - Pad) < 0.0005f);

        // Pressed into it by the animation: the knuckle goes back a little, as far as a knuckle does, and the rest lies flat from there.
        var sunk = Vector3.Normalize(way - normal * 0.2f);
        finger = Finger(way * 0.04f + normal * Pad, sunk);
        HandGrip.Wrap(finger, palm, way, surface, Pad, thumb: false, angles);
        closed = Closed(finger, palm, angles);
        t.Check($"grip: a finger the animation has curled into it opens until it lies on it (tip {closed[3].Y * 1000f:F1} mm above)", closed.Skip(1).All(p => p.Y > Pad - 0.0005f));
    }

    private static void WithinWhatAFingerCanDo(T t)
    {
        // Whatever is under it, and however the finger is bent to begin with, no joint ends outside what it can do.
        var random = new Random(7);
        var (normal, way) = (Vector3.UnitY, Vector3.UnitZ);
        var palm = -normal;
        var worst = 0f;
        var broken = 0;
        for (var run = 0; run < 400; run++)
        {
            var surface = new GripSurface
            {
                Point = Vector3.Zero, Normal = normal, Round = run % 4 == 0 ? 0f : 0.01f + (float)random.NextDouble() * 0.2f,
                Axis = run % 4 == 1 ? Vector3.UnitX : Vector3.Zero, Floor = run % 4 == 2 ? 0.03f : 0f,
            };
            var bent = new[] { ((float)random.NextDouble() * 60f - 10f) * Degree, (float)random.NextDouble() * 60f * Degree, (float)random.NextDouble() * 40f * Degree };
            var finger = Closed(Finger(way * 0.04f + normal * (Pad + (float)random.NextDouble() * 0.02f), way), palm, bent);
            var angles = new float[3];
            HandGrip.Wrap(finger, palm, way, surface, Pad, thumb: false, angles);
            for (var k = 0; k < 3; k++)
            {
                var all = (bent[k] + angles[k]) / Degree;
                if (!float.IsFinite(all))
                    broken++;
                worst = MathF.Max(worst, MathF.Max(HandGrip.Least(k) - all, all - HandGrip.Most(k)));
            }
        }

        t.Check($"grip: over 400 made-up surfaces and fingers, no joint ever ends outside what a finger can do (worst {worst:F2} degrees past) and no number breaks", worst < 0.5f && broken == 0);
    }

    private static void SpreadAndThumb(T t)
    {
        var palm = -Vector3.UnitY;
        var way = Vector3.UnitZ;

        // Fingers either side of the middle one turn away from it.
        var index = HandGrip.SpreadTurn(way, palm, Vector3.UnitX * 0.02f, HandGrip.Spread(1));
        var little = HandGrip.SpreadTurn(way, palm, -Vector3.UnitX * 0.035f, HandGrip.Spread(4));
        var turnedIndex = Vector3.Transform(way, Quaternion.CreateFromAxisAngle(palm, index));
        var turnedLittle = Vector3.Transform(way, Quaternion.CreateFromAxisAngle(palm, little));
        t.Check($"grip: the fingers spread away from the middle one, the little finger the most (index {MathF.Abs(index) / Degree:F0}, little {MathF.Abs(little) / Degree:F0} degrees)",
            turnedIndex.X > 0.05f && turnedLittle.X < -0.1f && HandGrip.Spread(2) == 0f && MathF.Abs(little) > MathF.Abs(index));

        // A thumb that lies along the fingers turns away from them; one that is apart already stays.
        var along = Vector3.Normalize(new Vector3(0.2f, 0f, 1f));
        var turn = HandGrip.ThumbTurn(along, way, palm);
        var after = Vector3.Transform(along, Quaternion.CreateFromAxisAngle(palm, turn));
        var apart = MathF.Acos(Math.Clamp(Vector3.Dot(after, way), -1f, 1f)) / Degree;
        t.Check($"grip: a thumb lying along the fingers turns away from them, to {apart:F0} degrees apart, and one that is apart stays",
            apart > 45f && apart <= HandGrip.ThumbApart + 0.5f && after.X > along.X && HandGrip.ThumbTurn(Vector3.UnitX, way, palm) == 0f);
    }

    // ---- in the engine ----

    private static (World World, Member A, Member B) Facing(FakeCharacter one, FakeCharacter two)
    {
        var world = new World { HandsEnabled = true, PlainHands = true };
        world.Engine.AllowActs = true;
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        a.IsLocal = true;
        b.Kin = Kin.Pair;
        b.Setup.SlapMost = 1f;
        foreach (var hand in b.Setup.Hands!)
            hand.Enabled = false;
        return (world, a, b);
    }

    private static ActAsk Ask(Member target, string place, ActKind kind)
        => new() { Serial = ++serial + 5000, Kind = kind, Target = target, Spot = target.Spots.First(s => s.Setup.Name == place), Strength = 0.6f };

    private static readonly string[] FingerBones = ["j_hito_a_r", "j_hito_b_r", "iv_hito_c_r", "j_naka_a_r", "j_naka_b_r", "iv_naka_c_r", "j_kusu_a_r", "j_kusu_b_r", "j_ko_a_r", "j_ko_b_r"];

    /// <summary> How far above a held place's skin a point in the world is: the ball the place is the cap of, and the body it stands out of. </summary>
    private static float Above(HandState hand, Vector3 point)
    {
        var act = hand.Act!;
        var spot = act.Spot;
        var above = Vector3.Dot(point - act.Point, act.Normal);
        if (spot.Round <= 0f)
            return above;

        var ball = Vector3.Distance(point, act.Point - act.Normal * spot.Round) - spot.Round;
        return spot.Rise > 0f ? MathF.Min(ball, above + spot.Rise) : ball;
    }

    /// <summary> Holds a place for two seconds and says how the right hand's fingers lie on it. </summary>
    private static (float Least, float Furthest, float Bent, HandState Hand) Hold(World world, Member a, Member b, FakeCharacter one, string place, int frames = 120)
    {
        var hand = a.Hands[0];
        var ask = Ask(b, place, ActKind.Hold);
        hand.Asked = ask;
        for (var frame = 0; frame < frames; frame++)
        {
            ask.Quiet = 0f;
            world.Frame();
        }

        var (least, furthest) = (float.MaxValue, 0f);
        if (hand.Act == null)
            return (least, furthest, 0f, hand);

        foreach (var bone in FingerBones)
        {
            // The bones past each finger's knuckle: those are what closes onto the skin.
            if (bone.Contains("_a_", StringComparison.Ordinal))
                continue;

            var above = Above(hand, one.WorldNow(bone));
            least = MathF.Min(least, above);
            furthest = MathF.Max(furthest, above);
        }

        // How far the index finger's knuckle is closed: its first part against the back of the hand, with the rest pose's own bend taken off.
        Vector3 Part(string from, string to, bool rest) => rest
            ? Vector3.Normalize(one.Rest(to).Pos - one.Rest(from).Pos)
            : Vector3.Normalize(one.WorldNow(to) - one.WorldNow(from));
        var now = MathF.Acos(Math.Clamp(Vector3.Dot(Part("j_te_r", "j_hito_a_r", false), Part("j_hito_a_r", "j_hito_b_r", false)), -1f, 1f));
        var atRest = MathF.Acos(Math.Clamp(Vector3.Dot(Part("j_te_r", "j_hito_a_r", true), Part("j_hito_a_r", "j_hito_b_r", true)), -1f, 1f));
        return (least, furthest, (now - atRest) / Degree, hand);
    }

    private static void AHoldOnAChest(T t)
    {
        // As every body gets it: the chest where the guess has it, round as a chest is taken to be.
        using (var one = FakeCharacter.WithPlug(Vector3.Zero, 0f))
        using (var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f))
        {
            var (world, a, b) = Facing(one, two);
            PartTemplates.SetAllow(b.Setup, PartTemplates.Chest, Allow.Grab, true);
            world.Run(1);
            var (least, furthest, bent, hand) = Hold(world, a, b, one, "Left side of the chest");
            t.Check($"hold: on a chest nobody measured the fingers close round it all the same (index knuckle {bent:F0} degrees more than at rest), none of them in it ({least * 1000f:F1} mm above at the least) and none left standing off it ({furthest * 100f:F1} cm at the most)",
                hand.Act is { Phase: ActPhase.Held, WrapSet: true } && bent > 5f && least > -0.002f && furthest < 0.03f);
        }

        // Measured: larger, and further out. The palm lies on it and the fingers go round it.
        using (var one = FakeCharacter.WithPlug(Vector3.Zero, 0f))
        using (var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.50f), 180f))
        {
            var (world, a, b) = Facing(one, two);
            PartTemplates.SetAllow(b.Setup, PartTemplates.Chest, Allow.Grab, true);
            world.Run(1);
            var place = b.Spots.First(s => s.Setup.Name == "Left side of the chest");
            var surface = new BodySurface();
            surface.Set(place.Setup, new PlaceMeasure(0.11f, Vector3.Zero, 0.085f, 0.055f, string.Empty, 0f, 500, 0));
            b.Surface = surface;
            world.Run(120);
            var (least, furthest, bent, hand) = Hold(world, a, b, one, "Left side of the chest");
            var gap = hand.Act == null ? 1f : Vector3.Distance(hand.ShownGripWorld, hand.Act.Point + hand.Act.Normal * (HandShape.HalfThickness * hand.PalmLength));
            t.Check($"hold: on a measured chest the palm is on the skin where it was measured to be ({gap * 100f:F1} cm off), 11 cm out from the bone",
                hand.Act is { Phase: ActPhase.Held } && gap < 0.03f && MathF.Abs(Vector3.Dot(place.WorldPos - place.AnchorWorld, place.WorldOut) - 0.11f) < 0.002f);
            t.Check($"hold: the fingers go round it (index knuckle {bent:F0} degrees more than at rest), none of them in it ({least * 1000f:F1} mm above at the least) and none left standing off it ({furthest * 100f:F1} cm at the most)",
                bent > 5f && least > -0.002f && furthest < 0.03f);

            // Held still, the fingers are still: nothing in the working-out makes them twitch.
            var before = FingerBones.Select(bone => one.WorldNow(bone)).ToArray();
            var moved = 0f;
            var ask = hand.Asked!;
            for (var frame = 0; frame < 60; frame++)
            {
                ask.Quiet = 0f;
                world.Frame();
                for (var k = 0; k < FingerBones.Length; k++)
                {
                    var now = one.WorldNow(FingerBones[k]);
                    moved = MathF.Max(moved, Vector3.Distance(now, before[k]));
                    before[k] = now;
                }
            }

            t.Check($"hold: held still, the fingers keep still ({moved * 1000f:F2} mm in a frame at the most)", moved < 0.0005f);

            // The thumb: on the skin as well, never in it, and apart from the fingers as a holding thumb is.
            var palm = Vector3.Normalize(-hand.Act!.Normal);
            Vector3 Flat(Vector3 v) => v - palm * Vector3.Dot(v, palm);
            var wrist = one.WorldNow("j_te_r");
            var thumbWay = Flat(one.WorldNow("j_oya_b_r") - wrist);
            var fingerWay = Flat(one.WorldNow("j_naka_b_r") - wrist);
            var apart = MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(thumbWay), Vector3.Normalize(fingerWay)), -1f, 1f)) / Degree;
            var thumbAbove = Above(hand, one.WorldNow("j_oya_b_r"));
            t.Check($"hold: the thumb lies on the skin too ({thumbAbove * 1000f:F1} mm above it), {apart:F0} degrees apart from the fingers seen on the palm",
                thumbAbove > -0.002f && thumbAbove < 0.03f && apart > 30f);
        }

        // A limb: the fingers go across it and round it, none of them in it.
        using (var one = FakeCharacter.WithPlug(Vector3.Zero, 0f))
        using (var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f))
        {
            var (world, a, b) = Facing(one, two);
            PartTemplates.SetAllow(b.Setup, PartTemplates.UpperArms, Allow.Grab, true);
            world.Run(1);
            var hand = a.Hands[0];
            var ask = Ask(b, "Left upper arm", ActKind.Hold);
            hand.Asked = ask;
            for (var frame = 0; frame < 120; frame++)
            {
                ask.Quiet = 0f;
                world.Frame();
            }

            var act = hand.Act;
            var (least, closed) = (float.MaxValue, 0f);
            if (act is { Phase: ActPhase.Held })
            {
                // The limb as the hand takes it: a round bar along the arm, as thick as the place stands out from its line.
                var spot = act.Spot;
                var axis = Vector3.Normalize(spot.LineWorld - act.Normal * Vector3.Dot(spot.LineWorld, act.Normal));
                var radius = Math.Clamp(Vector3.Dot(spot.WorldPos - spot.AnchorWorld, spot.WorldOut), 0.02f, 0.2f);
                var middle = act.Point - act.Normal * radius;
                foreach (var bone in FingerBones)
                {
                    if (bone.Contains("_a_", StringComparison.Ordinal))
                        continue;

                    var from = one.WorldNow(bone) - middle;
                    least = MathF.Min(least, (from - axis * Vector3.Dot(from, axis)).Length() - radius);
                }

                Vector3 Part(string from, string to) => Vector3.Normalize(one.WorldNow(to) - one.WorldNow(from));
                var rest = Vector3.Normalize(one.Rest("j_hito_b_r").Pos - one.Rest("j_hito_a_r").Pos);
                var restBefore = Vector3.Normalize(one.Rest("j_hito_a_r").Pos - one.Rest("j_te_r").Pos);
                closed = (MathF.Acos(Math.Clamp(Vector3.Dot(Part("j_te_r", "j_hito_a_r"), Part("j_hito_a_r", "j_hito_b_r")), -1f, 1f))
                    - MathF.Acos(Math.Clamp(Vector3.Dot(restBefore, rest), -1f, 1f))) / Degree;
            }

            t.Check($"hold: round an upper arm the fingers close (index knuckle {closed:F0} degrees more than at rest) and none of them is in it ({least * 1000f:F1} mm above at the least)",
                act is { Phase: ActPhase.Held, WrapSet: true } && closed > 10f && least > -0.002f);
        }
    }

    private static void OtherActsKeepTheirFingers(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.45f), 180f);
        var (world, a, b) = Facing(one, two);
        PartTemplates.SetAllow(b.Setup, PartTemplates.Chest, Allow.Slap, true);
        world.Run(1);
        var hand = a.Hands[0];
        var worked = false;
        var kinds = 0;
        foreach (var kind in new[] { ActKind.Tap, ActKind.Slap })
        {
            hand.Asked = Ask(b, "Left side of the chest", kind);
            for (var frame = 0; frame < 300 && (hand.Act != null || hand.Asked != null); frame++)
            {
                world.Frame();
                if (hand.Act != null)
                {
                    kinds |= 1 << (int)kind;
                    worked |= hand.Act.WrapSet;
                }
            }
        }

        t.Check("hold: a pet and a slap never have their fingers worked out as a holding hand's are: they keep the look they had", !worked && kinds != 0 && hand.Act == null);
    }
}
