using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// How held hands look: palm against palm instead of inside each other, lying across each other, fingers closed.
/// The made-up hands have the game's layout: index finger in front, little finger behind, thumb on the palm side.
/// </summary>
internal static unsafe class HandLookTests
{
    private const int Right = 0;
    private const int Left = 1;
    private const float Degrees = 180f / MathF.PI;

    public static void Run(T t)
    {
        ContactMaths(t);
        HeldTurnMaths(t);
        CrossingMaths(t);
        PalmReading(t);
        SideBySide(t);
        FacingEachOther(t);
        SmoothAndSteady(t);
        KeptPose(t);
        HeldHandIsNotTaken(t);
        OtherSettings(t);
    }

    // ---- reading a made-up body ----

    private static Vector3 Direction(FakeCharacter body, Vector3 model) => Vector3.Normalize(body.World(model) - body.World(Vector3.Zero));

    private static Vector3 Grip(FakeCharacter body, string side)
        => (body.WorldNow($"j_te_{side}") + body.WorldNow($"j_naka_a_{side}")) * 0.5f;

    private static Vector3 RestGrip(FakeCharacter body, string side)
        => body.World((body.Rest($"j_te_{side}").Pos + body.Rest($"j_naka_a_{side}").Pos) * 0.5f);

    /// <summary> Which way the palm faces right now, in the world, read off the finger bones. </summary>
    internal static Vector3 Palm(FakeCharacter body, string side)
    {
        var fingers = Vector3.Normalize(body.Now($"j_naka_a_{side}").Pos - body.Now($"j_te_{side}").Pos);
        var across = body.Now($"j_hito_a_{side}").Pos - body.Now($"j_ko_a_{side}").Pos;
        var palm = side == "r" ? Vector3.Cross(across, fingers) : Vector3.Cross(fingers, across);
        return Direction(body, Vector3.Normalize(palm));
    }

    internal static Vector3 Fingers(FakeCharacter body, string side)
        => Direction(body, body.Now($"j_naka_a_{side}").Pos - body.Now($"j_te_{side}").Pos);

    private static Vector3 Forearm(FakeCharacter body, string side)
        => Direction(body, body.Now($"j_te_{side}").Pos - body.Now($"j_ude_b_{side}").Pos);

    private static float Turned(Quaternion q) => 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(q.W))) * Degrees;

    private static float Between(Vector3 u, Vector3 v) => DeformMath.AngleDegrees(u, v);

    private static Vector3 Flat(Vector3 v, Vector3 normal) => Vector3.Normalize(v - normal * Vector3.Dot(v, normal));

    /// <summary> A direction between two bones as the hand itself sees it: the hand's own turn taken out. Made-up bones rest unturned. </summary>
    private static Vector3 InHand(FakeCharacter body, string side, string from, string to)
        => Vector3.Normalize(Vector3.Transform(body.Now(to).Pos - body.Now(from).Pos, Quaternion.Conjugate(body.Now($"j_te_{side}").Rot)));

    private static Vector3 RestDirection(FakeCharacter body, string from, string to)
        => Vector3.Normalize(body.Rest(to).Pos - body.Rest(from).Pos);

    // ---- the maths on its own ----

    private static void ContactMaths(T t)
    {
        var down = -Vector3.UnitY;

        // Side by side: both forearms hang down, each palm faces its own body, the second hand 12 cm along -X.
        var c = HandShape.ContactNormal(down, Vector3.UnitX, down, -Vector3.UnitX, new Vector3(-0.12f, 0, 0), Vector3.Zero);
        t.Check($"contact: side by side, one palm faces forward and one back ({c})", MathF.Abs(c.Z) > 0.99f && MathF.Abs(c.Y) < 0.01f);
        t.Near("contact: unit length", c.Length(), 1f, 1e-5f);

        var back = HandShape.ContactNormal(down, Vector3.UnitX, down, -Vector3.UnitX, new Vector3(-0.12f, 0, 0), -Vector3.UnitZ);
        var front = HandShape.ContactNormal(down, Vector3.UnitX, down, -Vector3.UnitX, new Vector3(-0.12f, 0, 0), Vector3.UnitZ);
        t.Check("contact: of two equally good ways it keeps the one it had", back.Z < -0.99f && front.Z > 0.99f);

        // Reaching toward each other with the palms down: a handshake, palms upright.
        var shake = HandShape.ContactNormal(Vector3.UnitZ, down, -Vector3.UnitZ, down, new Vector3(0, 0, 0.12f), Vector3.Zero);
        t.Check($"contact: reaching toward each other gives a handshake ({shake})", MathF.Abs(shake.X) > 0.99f);

        // Palms that already face each other stay as they are.
        var already = HandShape.ContactNormal(down, Vector3.UnitX, down, -Vector3.UnitX, new Vector3(0.12f, 0, 0), Vector3.Zero);
        t.Check($"contact: palms already facing each other are left alone ({already})", already.X > 0.99f);

        // Backs of the hands toward each other: the hands do not go round to the other side of each other.
        var rng = new Random(5);
        var worstSwap = 1f;
        for (var k = 0; k < 500; k++)
        {
            var palmA = Vector3.Normalize(new Vector3((float)rng.NextDouble() - 0.5f, 0.2f * ((float)rng.NextDouble() - 0.5f), (float)rng.NextDouble() - 0.5f));
            var palmB = Vector3.Normalize(new Vector3((float)rng.NextDouble() - 0.5f, 0.2f * ((float)rng.NextDouble() - 0.5f), (float)rng.NextDouble() - 0.5f));
            var apart = Vector3.Normalize(new Vector3((float)rng.NextDouble() - 0.5f, 0, (float)rng.NextDouble() - 0.5f));
            var got = HandShape.ContactNormal(down, palmA, down, palmB, apart * 0.12f, Vector3.Zero);
            worstSwap = MathF.Min(worstSwap, Vector3.Dot(got, apart));
        }

        t.Check($"contact: the hands never swap sides (furthest the wrong way {worstSwap:F2})", worstSwap > -0.35f);

        // A palm turning slowly turns the answer slowly.
        var worstJump = 0f;
        var last = Vector3.Zero;
        for (var half = 10; half <= 170; half++)
        {
            var angle = half * 0.5f / Degrees;
            var palmA = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
            var got = HandShape.ContactNormal(down, palmA, down, -Vector3.UnitX, new Vector3(-0.12f, 0, 0), Vector3.Zero);
            if (last != Vector3.Zero)
                worstJump = MathF.Max(worstJump, Between(last, got));
            last = got;
        }

        t.Check($"contact: half a degree of palm turns it by at most {worstJump:F2} degrees", worstJump < 1.5f);

        // Right at a tie, with a little noise in the pose, it does not flip back and forth.
        var kept = HandShape.ContactNormal(down, Vector3.UnitX, down, -Vector3.UnitX, new Vector3(-0.12f, 0, 0), Vector3.Zero);
        var flips = 0;
        for (var k = 0; k < 300; k++)
        {
            var noise = 2f * MathF.Sin(k * 1.7f) / Degrees;
            var palmA = new Vector3(MathF.Cos(noise), 0, MathF.Sin(noise));
            var got = HandShape.ContactNormal(down, palmA, down, -Vector3.UnitX, new Vector3(-0.12f, 0, 0), kept);
            if (Vector3.Dot(got, kept) < 0f)
                flips++;
            kept = got;
        }

        t.Check($"contact: a noisy tie never flips ({flips} flips in 300 frames)", flips == 0);
    }

    /// <summary> The turn the plugin gives a held hand: its palm where it should face, its fingers bent sideways no further than a wrist goes. </summary>
    private static void HeldTurnMaths(T t)
    {
        // Fingers pointing down a palm that faces forward, asked to point a little to one side.
        var palm = Vector3.UnitZ;
        var down = -Vector3.UnitY;
        Vector3 At(float degrees) => Vector3.Transform(down, Quaternion.CreateFromAxisAngle(palm, degrees / Degrees));
        float Bent(float wanted) => HandShape.Signed(down, Vector3.Transform(down, HandShape.HeldTurn(palm, down, palm, At(wanted), Vector3.Zero)), palm) * Degrees;

        t.Near("held turn: a wrist bends 10 degrees sideways when asked", Bent(10f), 10f, 0.01f);
        t.Near("held turn: and no further than a wrist goes", Bent(50f), HandShape.WristSideways, 0.01f);
        t.Near("held turn: either way", Bent(-50f), -HandShape.WristSideways, 0.01f);

        var rng = new Random(23);
        Vector3 Any() => Vector3.Normalize(new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f));

        float worstPalm = 0f, worstBend = 0f;
        for (var k = 0; k < 1000; k++)
        {
            var palmNow = Any();
            var fingersNow = Flat(Any(), palmNow);
            var palmWanted = Any();
            var turn = HandShape.HeldTurn(palmNow, fingersNow, palmWanted, Flat(Any(), palmWanted), Vector3.Zero);
            worstPalm = MathF.Max(worstPalm, Vector3.Distance(Vector3.Transform(palmNow, turn), palmWanted));

            // Where the fingers point by themselves is where they point now, laid flat on the wanted palm. A hand
            // turned far over keeps little of that, and the hold goes by other signs then.
            var natural = fingersNow - palmWanted * Vector3.Dot(fingersNow, palmWanted);
            if (natural.Length() >= 0.45f)
                worstBend = MathF.Max(worstBend, Between(Vector3.Transform(fingersNow, turn), Vector3.Normalize(natural)));
        }

        t.Check($"held turn: the palm ends up facing where it should (worst {worstPalm:E1})", worstPalm < 2e-3f);
        t.Check($"held turn: the fingers bend no further sideways than a wrist goes (worst {worstBend:F2} degrees)", worstBend < HandShape.WristSideways + 0.05f);
    }

    private static void CrossingMaths(T t)
    {
        var contact = Vector3.UnitZ;
        var down = -Vector3.UnitY;
        Vector3 At(float degrees) => Vector3.Transform(down, Quaternion.CreateFromAxisAngle(contact, degrees / Degrees));

        t.Check("crossing: forearms side by side", HandShape.Crossing(contact, down, down, Vector3.Zero, Vector3.Zero, out var a, out var b));
        t.Near("crossing: side by side, the fingers end up 60 degrees apart", MathF.Abs(HandShape.Signed(a, b, contact)) * Degrees, 60f, 0.01f);
        t.Near("crossing: each hand does half", Between(a, down), 30f, 0.01f);
        t.Near("crossing: both of them", Between(b, down), 30f, 0.01f);

        // Whichever way round they crossed, they stay that way while the forearms give no clear answer.
        HandShape.Crossing(contact, At(-2f), At(2f), b, a, out var a2, out var b2);
        t.Check("crossing: keeps the way round it had", MathF.Sign(HandShape.Signed(a2, b2, contact)) == MathF.Sign(HandShape.Signed(b, a, contact)));
        HandShape.Crossing(contact, At(2f), At(-2f), a, b, out a2, out b2);
        t.Check("crossing: either way", MathF.Sign(HandShape.Signed(a2, b2, contact)) == MathF.Sign(HandShape.Signed(a, b, contact)));

        // Clearly angled forearms decide for themselves, whatever was there before.
        HandShape.Crossing(contact, At(20f), At(-20f), a, b, out a2, out b2);
        t.Near("crossing: forearms at 40 degrees are opened to 60, on their own side", HandShape.Signed(a2, b2, contact) * Degrees, -60f, 0.01f);

        HandShape.Crossing(contact, At(-45f), At(45f), Vector3.Zero, Vector3.Zero, out a2, out b2);
        t.Check("crossing: forearms at 90 degrees are left as they are", Between(a2, At(-45f)) < 0.01f && Between(b2, At(45f)) < 0.01f);

        HandShape.Crossing(contact, down, -down, Vector3.Zero, Vector3.Zero, out a2, out b2);
        t.Near("crossing: forearms straight at each other are brought to 130", Between(a2, b2), 130f, 0.01f);
        t.Near("crossing: by 25 degrees each", Between(a2, down), 25f, 0.01f);

        t.Check("crossing: a forearm pointing straight into the palm gives no answer", !HandShape.Crossing(contact, contact, down, Vector3.Zero, Vector3.Zero, out _, out _));
        t.Check("crossing: the answers lie flat on the palms", MathF.Abs(Vector3.Dot(a, contact)) < 1e-5f && MathF.Abs(Vector3.Dot(b, contact)) < 1e-5f);
    }

    // ---- on made-up bodies ----

    private static void PalmReading(T t)
    {
        using var one = FakeCharacter.WithSockets(Vector3.Zero, 0f);
        var world = new World { HandsEnabled = true };
        var a = world.Add(one, "One");
        world.Frame();

        var right = a.Hands[Right];
        var left = a.Hands[Left];
        t.Check("palm: found on both hands", right.HasPalm && left.HasPalm);
        t.Check($"palm: the right palm faces the body ({right.PalmModel})", right.PalmModel.X > 0.99f);
        t.Check($"palm: the left palm faces the body ({left.PalmModel})", left.PalmModel.X < -0.99f);
        t.Check("palm: the thumb is on the palm's side", Vector3.Dot(right.PalmModel, one.Rest("j_oya_b_r").Pos - one.Rest("j_te_r").Pos) > 0.02f
                                                        && Vector3.Dot(left.PalmModel, one.Rest("j_oya_b_l").Pos - one.Rest("j_te_l").Pos) > 0.02f);
        t.Check("palm: finger joints counted (thumb 2, index 3, middle 3, ring 2, little 2)",
            right.FingerJoints.SequenceEqual(new[] { 2, 3, 3, 2, 2 }) && left.FingerJoints.SequenceEqual(new[] { 2, 3, 3, 2, 2 }));
        t.Check("palm: the wrist's twist bone is found", right.Twist.Valid && left.Twist.Valid);
        t.Check("palm: the log says how the palm was told from the back",
            world.Notes.Any(n => n.Contains("hand \"Right hand\" found") && n.Contains("faces the body +") && n.Contains("thumb side +") && n.Contains("wrist twist bone found")));
    }

    private static void SideBySide(T t)
    {
        using var one = FakeCharacter.WithSockets(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.60f, 0, 0), 0f);
        var world = new World { HandsEnabled = true };
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        world.Run(180);

        var right = a.Hands[Right];
        var left = b.Hands[Left];
        t.Check("look: the near hands hold at full strength", ReferenceEquals(right.Partner, left) && right.Weight == 1f && left.Weight == 1f);

        var palmA = Palm(one, "r");
        var palmB = Palm(two, "l");
        t.Check($"look: the palms face each other ({Between(palmA, -palmB):F2} degrees off)", Between(palmA, -palmB) < 0.5f);
        t.Check($"look: one faces forward and one back ({palmA})", MathF.Abs(palmA.Z) > 0.9f);

        // Touching, not inside each other: the middles of the two palms are two half hand-thicknesses apart, and the
        // room the balls of the thumbs take (the base of a thumb stands out past the palm, and would otherwise be
        // inside the other hand), straight along the way the palms face.
        var apart = Grip(two, "l") - Grip(one, "r");
        var thickness = HandShape.HalfThickness * (right.PalmLength + left.PalmLength) + LinkEngine.Hollow(right, left);
        t.Near($"look: the palms are a hand's thickness apart, with room for the balls of the thumbs ({thickness * 1000f:F1} mm)", Vector3.Dot(apart, palmA), thickness, 0.001f);
        t.Check($"look: and not shifted sideways ({(apart - palmA * Vector3.Dot(apart, palmA)).Length() * 1000f:F2} mm)", (apart - palmA * Vector3.Dot(apart, palmA)).Length() < 0.001f);
        t.NearV("look: around the meeting point", (Grip(one, "r") + Grip(two, "l")) * 0.5f, right.MeetWorld, 0.001f);
        t.Check("look: each hand stays on its own side of the other", Vector3.Dot(palmA, Vector3.Normalize(RestGrip(two, "l") - RestGrip(one, "r"))) > -0.35f);
        t.Check($"look: neither arm is left short ({right.Shortfall * 1000f:F2} mm)", right.Shortfall < 0.0005f && left.Shortfall < 0.0005f);

        // Arms hanging almost straight, hands far enough apart that they have to stretch: still together.
        {
            using var near = FakeCharacter.WithSockets(Vector3.Zero, 0f);
            using var far = FakeCharacter.WithSockets(new Vector3(-0.65f, 0, 0), 0f);
            var stretch = new World { HandsEnabled = true };
            var n = stretch.Add(near, "Near");
            var f = stretch.Add(far, "Far");
            stretch.Run(180);
            var wanted = Palm(near, "r") * (HandShape.HalfThickness * (n.Hands[Right].PalmLength + f.Hands[Left].PalmLength) + LinkEngine.Hollow(n.Hands[Right], f.Hands[Left]));
            var off = (Grip(far, "l") - Grip(near, "r") - wanted).Length();
            t.Check($"look: hands 16.5 cm apart on almost straight arms still come together ({off * 1000f:F2} mm off, arms short by {n.Hands[Right].Shortfall * 1000f:F2} and {f.Hands[Left].Shortfall * 1000f:F2} mm)",
                n.Hands[Right].Weight == 1f && off < 0.001f);
        }

        // Lying across each other, so the fingers have somewhere to close.
        var fingersA = Flat(Fingers(one, "r"), palmA);
        var fingersB = Flat(Fingers(two, "l"), palmA);
        var crossed = Between(fingersA, fingersB);
        t.Check($"look: the hands lie across each other ({crossed:F0} degrees)", crossed > 45f && crossed < 135f);
        t.Check("look: each hand's fingers point toward the other body", Fingers(one, "r").X < -0.2f && Fingers(two, "l").X > 0.2f);

        foreach (var (body, side, hand, name) in new[] { (one, "r", right, "first"), (two, "l", left, "second") })
        {
            float RestDistance(string x, string y) => Vector3.Distance(body.Rest(x).Pos, body.Rest(y).Pos);
            float NowDistance(string x, string y) => Vector3.Distance(body.Now(x).Pos, body.Now(y).Pos);

            // Nothing stretches: every bone keeps its distance to the one it hangs on.
            var worst = 0f;
            foreach (var (x, y) in new[]
                     {
                         ("j_ude_a", "j_ude_b"), ("j_ude_b", "j_te"), ("j_ude_b", "n_hte"), ("j_ude_a", "n_hkata"),
                         ("j_te", "j_naka_a"), ("j_naka_a", "j_naka_b"), ("j_naka_b", "iv_naka_c"),
                         ("j_te", "j_hito_a"), ("j_hito_a", "j_hito_b"), ("j_hito_b", "iv_hito_c"),
                         ("j_te", "j_kusu_a"), ("j_kusu_a", "j_kusu_b"), ("j_te", "j_ko_a"), ("j_ko_a", "j_ko_b"),
                         ("j_te", "j_oya_a"), ("j_oya_a", "j_oya_b"), ("j_hito_a", "j_ko_a"), ("j_naka_a", "j_oya_a"),
                     })
                worst = MathF.Max(worst, MathF.Abs(NowDistance($"{x}_{side}", $"{y}_{side}") - RestDistance($"{x}_{side}", $"{y}_{side}")));
            t.Check($"look, {name}: no bone of arm, hand or fingers changes length (worst {worst:E1})", worst < 2e-5f);
            t.NearV($"look, {name}: the shoulder stays", body.Now($"j_ude_a_{side}").Pos, body.Rest($"j_ude_a_{side}").Pos, 0f);

            // The wrist turned, mostly around the forearm, and bent sideways no further than a wrist does.
            var forearmTurn = body.Now($"j_ude_b_{side}").Rot;
            var wristTurn = Quaternion.Conjugate(forearmTurn) * body.Now($"j_te_{side}").Rot;
            t.Check($"look, {name}: the wrist turned to get there ({Turned(wristTurn):F0} degrees)", Turned(wristTurn) > 45f && Turned(wristTurn) < 135f);
            var offLine = Between(Fingers(body, side), Forearm(body, side));
            t.Check($"look, {name}: the hand stays roughly in line with the forearm ({offLine:F0} degrees off)", offLine < 50f);

            // The twist bone near the wrist goes part of the way round with the hand.
            var twistTurn = Quaternion.Conjugate(forearmTurn) * body.Now($"n_hte_{side}").Rot;
            t.Check($"look, {name}: the wrist's twist bone goes about half the way round ({Turned(twistTurn):F0} of {Turned(wristTurn):F0} degrees)",
                Turned(twistTurn) > 0.3f * Turned(wristTurn) && Turned(twistTurn) < 0.7f * Turned(wristTurn));

            // Fingers close in one grip, each as far as it goes before it comes onto the other hand: toward the palm,
            // one of them at least on the other hand.
            var bend = HoldSeatedTests.IndexBend(body, side);
            t.Check($"look, {name}: the index finger closes toward the palm ({bend:F2})", bend > 0.5f);
            var resting = ClaspChecks.FingersOn(body, side, name == "first" ? two : one, name == "first" ? "l" : "r");
            t.Check($"look, {name}: a finger rests on the other hand ({resting} of four with their pads on it)", resting >= 1);

            // The thumb stays out of the other hand's way, on the outside: no more closed than the animation has it.
            var thumb = InHand(body, side, $"j_oya_a_{side}", $"j_oya_b_{side}");
            var thumbRest = RestDirection(body, $"j_oya_a_{side}", $"j_oya_b_{side}");
            var palmInHand = Vector3.Normalize(hand.PalmModel);
            t.Check($"look, {name}: the thumb is no more closed than the animation has it ({Vector3.Dot(thumb - thumbRest, palmInHand):+0.00;-0.00} toward the palm)", Vector3.Dot(thumb - thumbRest, palmInHand) < 0.02f);
        }

        var (depth, where) = ClaspMeter.Overlap(new HandBody(one, "r"), new HandBody(two, "l"));
        t.Check($"look: the hands do not pass into each other ({depth * 1000f:F1} mm at the deepest, {where})", depth < ClaspChecks.Still);

        t.NearV("look: the first body's other arm is untouched", one.Now("j_te_l").Pos, one.Rest("j_te_l").Pos, 0f);
        t.NearV("look: and its fingers", one.Now("j_hito_b_l").Pos, one.Rest("j_hito_b_l").Pos, 0f);

        world.Enabled = false;
        var steps = 0;
        while (world.Engine.HasWeight && steps++ < 600)
            world.Frame();
        world.Frame();
        t.Check($"look: off lets go in {steps} frames and leaves both bodies untouched", steps > 5 && steps < 60 && one.PoseIsUntouched(out var d1) && two.PoseIsUntouched(out var d2));
    }

    private static void FacingEachOther(T t)
    {
        // Face to face, close: each one's right hand hangs 12 cm from the other's left.
        using var one = FakeCharacter.WithSockets(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0, 0, 0.19f), 180f);
        var world = new World { HandsEnabled = true };
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        t.Near("facing: the hands start 12 cm apart", Vector3.Distance(RestGrip(one, "r"), RestGrip(two, "l")), 0.12f, 1e-4f);
        world.Run(180);

        t.Check("facing: both pairs of hands hold", ReferenceEquals(a.Hands[Right].Partner, b.Hands[Left]) && ReferenceEquals(a.Hands[Left].Partner, b.Hands[Right])
                                                    && a.Hands[Right].Weight == 1f && a.Hands[Left].Weight == 1f);

        foreach (var (mine, theirs, name) in new[] { ("r", "l", "first pair"), ("l", "r", "second pair") })
        {
            var hand = a.Hands[mine == "r" ? Right : Left];
            var other = b.Hands[theirs == "r" ? Right : Left];
            var palmA = Palm(one, mine);
            var palmB = Palm(two, theirs);
            t.Check($"facing, {name}: the palms face each other ({Between(palmA, -palmB):F2} degrees off)", Between(palmA, -palmB) < 0.5f);
            t.Check($"facing, {name}: each toward the other body ({palmA})", palmA.Z > 0.9f);

            var apart = Grip(two, theirs) - Grip(one, mine);
            var hollow = LinkEngine.Hollow(hand, other);
            t.Near($"facing, {name}: a hand's thickness apart, with room for the balls of the thumbs", Vector3.Dot(apart, palmA), HandShape.HalfThickness * (hand.PalmLength + other.PalmLength) + hollow, 0.001f);
            t.Check($"facing, {name}: not shifted sideways ({(apart - palmA * Vector3.Dot(apart, palmA)).Length() * 1000f:F2} mm)", (apart - palmA * Vector3.Dot(apart, palmA)).Length() < 0.001f);
            var placeA = Vector3.Distance(Grip(one, mine), hand.MeetWorld - palmA * (HandShape.HalfThickness * hand.PalmLength + 0.5f * hollow));
            var placeB = Vector3.Distance(Grip(two, theirs), hand.MeetWorld + palmA * (HandShape.HalfThickness * other.PalmLength + 0.5f * hollow));
            t.Check($"facing, {name}: each hand is where it was sent ({placeA * 1000f:F2} and {placeB * 1000f:F2} mm off, arms short by {hand.Shortfall * 1000f:F2} and {other.Shortfall * 1000f:F2} mm)",
                placeA < 0.0005f && placeB < 0.0005f && hand.Shortfall < 0.0005f && other.Shortfall < 0.0005f);

            // Hanging straight down at each other, only the wrists can lay the hands across, and a wrist bends only so
            // far sideways (18 degrees toward the thumb, 28 toward the little finger).
            var crossed = Between(Flat(Fingers(one, mine), palmA), Flat(Fingers(two, theirs), palmA));
            t.Check($"facing, {name}: the hands lie across each other ({crossed:F0} degrees)", crossed > 30f && crossed < 135f);
            t.Check($"facing, {name}: every bone is a valid number", one.Now($"j_te_{mine}").IsFinite && one.Now($"iv_hito_c_{mine}").IsFinite && two.Now($"j_te_{theirs}").IsFinite);
        }
    }

    private static void SmoothAndSteady(T t)
    {
        using var one = FakeCharacter.WithSockets(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.60f, 0, 0), 0f);
        var world = new World { HandsEnabled = true };
        world.Add(one, "One");
        world.Add(two, "Two");

        float worstStep = 0f, worstKick = 0f, worstTurn = 0f, worstFinger = 0f;
        var last = one.Now("j_te_r");
        var lastTip = one.Now("iv_hito_c_r").Pos;
        var lastStep = Vector3.Zero;

        void Watch()
        {
            var now = one.Now("j_te_r");
            var step = now.Pos - last.Pos;
            worstStep = MathF.Max(worstStep, step.Length());
            worstKick = MathF.Max(worstKick, (step - lastStep).Length());
            worstTurn = MathF.Max(worstTurn, Turned(Quaternion.Conjugate(last.Rot) * now.Rot));
            var tip = one.Now("iv_hito_c_r").Pos;
            worstFinger = MathF.Max(worstFinger, Vector3.Distance(tip, lastTip));
            last = now; lastStep = step; lastTip = tip;
        }

        // Taking hold.
        for (var k = 0; k < 120; k++)
        {
            world.Frame();
            Watch();
        }

        // The hand's turn trails the hold a little, so at first the wrist has slightly more of the way to go.
        t.Check($"steady: takes hold smoothly (wrist {worstStep * 1000f:F2} mm and {worstTurn:F1} degrees per frame at most, change of pace {worstKick * 1000f:F2} mm, fingertip {worstFinger * 1000f:F2} mm)",
            worstStep < 0.008f && worstKick < 0.004f && worstTurn < 10f && worstFinger < 0.012f);

        // Holding while the other body sways and turns a little, as an idle animation does.
        worstStep = worstKick = worstTurn = worstFinger = 0f;
        var takesBefore = world.Notes.Count(n => n.Contains(" takes "));
        for (var k = 0; k < 900; k++)
        {
            two.Place(new Vector3(-0.60f + 0.015f * MathF.Sin(k * 0.13f), 0.004f * MathF.Sin(k * 0.09f), 0.012f * MathF.Sin(k * 0.07f)), 4f * MathF.Sin(k * 0.05f), 1f);
            world.Frame();
            Watch();
        }

        t.Check($"steady: holding a swaying body, the hand follows gently (wrist {worstStep * 1000f:F2} mm and {worstTurn:F2} degrees per frame at most, fingertip {worstFinger * 1000f:F2} mm)",
            worstStep < 0.004f && worstTurn < 1.5f && worstFinger < 0.006f);
        t.Check("steady: and never lets go", world.Notes.Count(n => n.Contains(" takes ")) == takesBefore && world.Notes.All(n => !n.Contains("lets go")));
        t.Check($"steady: the palms still face each other ({Between(Palm(one, "r"), -Palm(two, "l")):F2} degrees off)", Between(Palm(one, "r"), -Palm(two, "l")) < 1f);

        // The swaying dies down, where it had got to.
        for (var k = 0; k < 90; k++)
        {
            var left = 1f - (k + 1) / 90f;
            var at = 900 + k;
            two.Place(new Vector3(-0.60f + left * 0.015f * MathF.Sin(at * 0.13f), left * 0.004f * MathF.Sin(at * 0.09f), left * 0.012f * MathF.Sin(at * 0.07f)), left * 4f * MathF.Sin(at * 0.05f), 1f);
            world.Frame();
            Watch();
        }

        // The other body walks away: lets go without a jump.
        worstStep = worstKick = worstTurn = worstFinger = 0f;
        for (var k = 0; k < 300; k++)
        {
            two.Place(new Vector3(-0.60f - 0.001f * k, 0, 0), 0f, 1f);
            world.Frame();
            Watch();
        }

        t.Check($"steady: lets go smoothly (wrist {worstStep * 1000f:F2} mm and {worstTurn:F1} degrees per frame at most, change of pace {worstKick * 1000f:F2} mm)",
            worstStep < 0.008f && worstKick < 0.003f && worstTurn < 9f);
        world.Frame();
        t.Check("steady: and the arm is back where the animation has it", one.PoseIsUntouched(out _));
    }

    private static void KeptPose(T t)
    {
        // Posing tools keep the pose from frame to frame instead of building it anew.
        using var one = FakeCharacter.WithSockets(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.60f, 0, 0), 0f);
        var world = new World { Regenerate = false, HandsEnabled = true };
        world.Add(one, "One");
        world.Add(two, "Two");
        // The fingers' grip settles within a few seconds: a finger with more room than it took closes on after a wait.
        world.Run(420);
        var wrist = one.Now("j_te_r");
        var tip = one.Now("iv_hito_c_r");
        var twist = one.Now("n_hte_r");
        world.Run(600);
        t.NearV("kept pose, turned hands: 600 more frames do not move the wrist", one.Now("j_te_r").Pos, wrist.Pos, 2e-6f);
        t.Check("kept pose, turned hands: nor turn the hand", MathF.Abs(Quaternion.Dot(one.Now("j_te_r").Rot, wrist.Rot)) > 0.999999f);
        t.NearV("kept pose, turned hands: nor move a fingertip", one.Now("iv_hito_c_r").Pos, tip.Pos, 5e-6f);
        t.Check("kept pose, turned hands: nor turn it, nor the twist bone", MathF.Abs(Quaternion.Dot(one.Now("iv_hito_c_r").Rot, tip.Rot)) > 0.999999f
                                                                           && MathF.Abs(Quaternion.Dot(one.Now("n_hte_r").Rot, twist.Rot)) > 0.999999f);

        world.Enabled = false;
        var steps = 0;
        while (world.Engine.HasWeight && steps++ < 600)
            world.Frame();
        world.Frame();
        t.Check("kept pose, turned hands: off puts both bodies back exactly", one.PoseIsUntouched(out var d1) && two.PoseIsUntouched(out var d2));
        if (d1.Length > 0) Console.WriteLine($"      {d1}");
    }

    private static void HeldHandIsNotTaken(T t)
    {
        // With five characters, hands could keep changing partners. A hand that is held stays held, even when a
        // third hand comes closer than the one holding it.
        using var one = FakeCharacter.WithSockets(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.60f, 0, 0), 0f);
        using var third = FakeCharacter.WithSockets(Vector3.Zero, 180f);
        var world = new World { HandsEnabled = true };
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        world.Run(120);
        t.Check("held: the first two hold", ReferenceEquals(a.Hands[Right].Partner, b.Hands[Left]) && a.Hands[Right].Weight == 1f);

        // The third one's right hand comes to 4 cm from the first one's right hand: much closer than the 11.5 cm
        // between the hands that hold.
        third.Place(RestGrip(one, "r") + new Vector3(0, 0, 0.04f) - RestGrip(third, "r"), 180f, 1f);
        var c = world.Add(third, "Third");
        c.Setup.Hands![Left].Enabled = false; // it would reach the second body's free hand, which is not what this is about
        t.Near("held: a third hand comes to 4 cm", Vector3.Distance(RestGrip(one, "r"), RestGrip(third, "r")), 0.04f, 1e-4f);
        world.Run(240);
        t.Check("held: the held hand stays with its partner", ReferenceEquals(a.Hands[Right].Partner, b.Hands[Left]) && ReferenceEquals(b.Hands[Left].Partner, a.Hands[Right]) && a.Hands[Right].Weight == 1f);
        t.Check("held: the third hand holds nobody", c.Hands.All(h => h.Partner == null && h.Weight == 0f));
        t.Check($"held: nobody changed partners ({world.Notes.Count(n => n.Contains(" takes "))} takes, {world.Notes.Count(n => n.Contains("lets go"))} lets go)",
            world.Notes.Count(n => n.Contains(" takes ")) == 2 && world.Notes.All(n => !n.Contains("lets go")));
        // (Untouched altogether before hands that hold nothing kept clear of other bodies' hands: now its hand goes aside, and nothing else of it moves.)
        var air = CircleTests.Gap(new HandBody(one, "r"), new HandBody(third, "r"));
        var others = new[] { "j_ude_a_l", "j_ude_b_l", "j_te_l", "j_kao", "j_sebo_a" }.All(n => Vector3.Distance(third.Now(n).Pos, third.Rest(n).Pos) < 1e-6f);
        t.Check($"held: the third hand keeps clear of the held one ({air * 100f:F1} cm of air between them), and nothing else of the third body moves", air >= 0.03f && others);

        // The partner leaves: now the hand is free, and takes the one that is there.
        two.Place(new Vector3(-1.20f, 0, 0), 0f, 1f);
        world.Run(180);
        t.Check("held: once its partner has gone, the hand takes the third", ReferenceEquals(a.Hands[Right].Partner, c.Hands[Right]) && a.Hands[Right].Weight == 1f);
        t.Check("held: and the one who left is untouched", two.PoseIsUntouched(out _));
    }

    private static void OtherSettings(T t)
    {
        // One hand set not to turn its palm: then neither does, and the hands simply meet as before.
        {
            using var one = FakeCharacter.WithSockets(Vector3.Zero, 0f);
            using var two = FakeCharacter.WithSockets(new Vector3(-0.60f, 0, 0), 0f);
            var world = new World { HandsEnabled = true };
            var a = world.Add(one, "One");
            world.Add(two, "Two");
            a.Setup.Hands![Right].FacePalms = false;
            a.Setup.Hands[Right].FingerCurl = 0f;
            world.Run(150);
            t.Near("settings: with palm turning off on one hand, the hands meet at one point", Vector3.Distance(Grip(one, "r"), Grip(two, "l")), 0f, 0.001f);
            var wrist = Quaternion.Conjugate(one.Now("j_ude_b_r").Rot) * one.Now("j_te_r").Rot;
            t.Check("settings: and the wrist keeps its angle", Turned(wrist) < 0.05f);
            t.Check("settings: fingers set not to close stay as they are", Between(InHand(one, "r", "j_hito_a_r", "j_hito_b_r"), RestDirection(one, "j_hito_a_r", "j_hito_b_r")) < 0.05f);
            var other = Between(InHand(two, "l", "j_hito_a_l", "j_hito_b_l"), RestDirection(two, "j_hito_a_l", "j_hito_b_l"));
            t.Check($"settings: the other hand's fingers still close ({other:F1} degrees)", other > 12f && other < 50f);
        }

        // How far fingers close: held palm to palm they close onto the other hand at the usual setting (0.6) and
        // above, never into it; below it, that share of the way.
        {
            float Closed(float curl)
            {
                using var one = FakeCharacter.WithSockets(Vector3.Zero, 0f);
                using var two = FakeCharacter.WithSockets(new Vector3(-0.60f, 0, 0), 0f);
                var world = new World { HandsEnabled = true };
                var a = world.Add(one, "One");
                world.Add(two, "Two");
                a.Setup.Hands![Right].FingerCurl = curl;
                world.Run(150);
                return Between(InHand(one, "r", "j_naka_a_r", "j_naka_b_r"), RestDirection(one, "j_naka_a_r", "j_naka_b_r"));
            }

            var (some, usual, full) = (Closed(0.3f), Closed(0.6f), Closed(1f));
            t.Check($"settings: fully closed closes onto the other hand as the usual setting does, no further ({full:F1} and {usual:F1} degrees at the middle finger's first joint)", MathF.Abs(full - usual) < 1f && usual > 20f);
            // Half the setting is half the grip's shape, as long as the other hand leaves the room for it.
            t.Check($"settings: half the usual setting closes about half the grip, no further than the usual setting ({some:F1} degrees)",
                MathF.Abs(some - 0.5f * HandShape.HoldGripDegrees[0]) < 4f && some <= usual + 0.5f);
        }

        // A limb that is not one of the game's own hands has no palm to turn: it holds the plain way.
        {
            using var one = FakeCharacter.WithSockets(Vector3.Zero, 0f);
            using var two = FakeCharacter.WithSockets(new Vector3(-0.60f, 0, 0), 0f);
            var world = new World { HandsEnabled = true };
            var a = world.Add(one, "One");
            var b = world.Add(two, "Two");
            a.Setup.Hands![Right].End = "j_naka_a_r";
            a.Setup.Hands[Right].Grip = string.Empty;
            world.Run(150);
            t.Check("settings: another limb set up as a hand is found without a palm", a.Hands[Right].Found && !a.Hands[Right].HasPalm);
            t.Check("settings: and still holds", ReferenceEquals(a.Hands[Right].Partner, b.Hands[Left]) && a.Hands[Right].Weight > 0.9f
                                                 && one.Now("j_naka_a_r").IsFinite && two.Now("j_te_l").IsFinite);
            t.Near("settings: at one point", Vector3.Distance(one.WorldNow("j_naka_a_r"), Grip(two, "l")), 0f, 0.001f);
            t.Check("settings: its partner does not turn its palm either", Turned(Quaternion.Conjugate(two.Now("j_ude_b_l").Rot) * two.Now("j_te_l").Rot) < 0.05f);
        }

        // Values from a file or a pasted code are forced into range.
        var setup = CharacterSetup.CreateDefault("x");
        setup.Hands![0].FingerCurl = 7f;
        setup.Hands[1].FingerCurl = float.NaN;
        setup.Sanitize();
        t.Check("settings: finger closing is kept between 0 and 1", setup.Hands[0].FingerCurl == 1f && setup.Hands[1].FingerCurl == 0.6f);
    }
}
