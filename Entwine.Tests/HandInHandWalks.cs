using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Entwine.Companions;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Walking hand in hand with a companion, as the plugin steers it (Steering.FollowBeside to HandInHand.Spot): circles,
/// stop-and-go, weaving, sprint starts, companions and users of other sizes, snap turns, slow turns on the spot, U-turns,
/// stairs, a companion stuck and catching up, the user strafing, emotes mid-hold, odd and jittery frame times, and
/// three bodies (a third walking alongside, a second companion following, walking past a stranger, two hand-in-hand
/// companions). Every frame of every arm is measured (see <see cref="ArmScan"/>), the frame a hold ends on too, and
/// the palms of a firm hold. The scenes of the 0.19 reviews of walking hand in hand. Run with
/// "walks [word] [grab=..] [fps=..] [trace]".
/// </summary>
internal static class HandInHandWalks
{
    private const float Deg = MathF.PI / 180f;

    private static string N(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    internal sealed class Body
    {
        public FakeCharacter C = null!;
        public Member M = null!;
        public ArmMover R = null!, L = null!;
        public float Scale = 1f;
        public string Label = string.Empty;
        public Steering Steer = new();
        public bool? Side;

        /// <summary> How far beside the user the host walks it, once read from the two bodies, settling as the host's does (see HandInHand.BesideSettled). </summary>
        public float? Beside;

        /// <summary> The walk cycle's phase, run on frame by frame so a change of pace does not jump the arms. </summary>
        public float Cycle;

        public float Phase(float speed, float dt, float rate = 1f)
        {
            Cycle += (speed > 3f ? 9f : 6.5f) * rate * dt;
            return Cycle;
        }
    }

    internal sealed class Rig : IDisposable
    {
        public readonly World W = new() { HandsEnabled = true };
        public readonly List<Body> Bodies = new();
        public float Dt, UserScale = 1f;
        public Vector3 User;
        public float Facing, UserSpeed;
        public readonly Heading Head = new();

        public void Dispose()
        {
            foreach (var b in Bodies)
                b.C.Dispose();
        }
    }

    internal sealed class Spec
    {
        public string Name = string.Empty;
        public float Seconds = 25f;
        public float UserScale = 1f;
        public readonly List<(float Scale, bool HandInHand, Vector3 Start, float Yaw)> Others = new();
        public Action<Rig, float> Move = (_, _) => { };
        public int? Jitter;

        /// <summary> Walks where the companion has to keep beside the user: it should hold most of the time. </summary>
        public bool Steady;

        /// <summary>
        /// Steering walks (the second review of the 0.19 fix): how often the two may let go at most (each time both hands
        /// note it), how often a firm hold of the user's may sag below 0.6 and come back, and the share of the time the two
        /// hold firmly at the least.
        /// </summary>
        public int LetGosMost = int.MaxValue, SagsMost = int.MaxValue;
        public float HeldShare;

        /// <summary> Sharp turns (street corners): the two may let go once at each, as with the snap turns, and the hold may ease off once at each. </summary>
        public int Turns;
    }

    // ---- arms ----

    private static (float, float, float, float, float) IdleArm(float s, float seed)
        => (3f * MathF.Sin(s * 1.3f + seed), 2f + 2f * MathF.Sin(s * 0.9f + seed), 6f + 4f * MathF.Sin(s * 1.1f + 1f + seed), 5f * MathF.Sin(s * 0.7f + seed), 3f * MathF.Sin(s * 1.9f + seed));

    private static (float, float, float, float, float) WalkArm(float phase)
    {
        var swing = MathF.Sin(phase);
        return (28f * swing, 4f, 12f + 10f * swing, 12f * swing, 0f);
    }

    private static (float, float, float, float, float) RunArm(float phase)
    {
        var swing = MathF.Sin(phase);
        return (38f * swing, 8f, 70f + 15f * swing, 10f * swing, 0f);
    }

    private static (float, float, float, float, float) Mix((float, float, float, float, float) a, (float, float, float, float, float) b, float t)
        => (a.Item1 + (b.Item1 - a.Item1) * t, a.Item2 + (b.Item2 - a.Item2) * t, a.Item3 + (b.Item3 - a.Item3) * t, a.Item4 + (b.Item4 - a.Item4) * t, a.Item5 + (b.Item5 - a.Item5) * t);

    private static void Gait(Body body, float s, float speed, float cycle, float seed, string? skip = null)
    {
        var walk = Math.Clamp(speed / Steering.WalkSpeed, 0f, 1f);
        var run = Math.Clamp((speed - Steering.WalkSpeed) / (Steering.RunSpeed - Steering.WalkSpeed), 0f, 1f);
        foreach (var side in new[] { "r", "l" })
        {
            if (side == skip)
                continue;
            var phase = cycle + (side == "r" ? 0f : MathF.PI);
            var p = Mix(Mix(IdleArm(s, seed + (side == "r" ? 0f : 2f)), WalkArm(phase), walk), RunArm(phase), run);
            (side == "r" ? body.R : body.L).Pose(p.Item1, p.Item2, p.Item3, p.Item4, p.Item5);
        }
    }

    private static Vector3 Forward(float heading) => new(MathF.Sin(heading), 0f, MathF.Cos(heading));

    private static Vector3 RightOf(float heading) => new(-MathF.Cos(heading), 0f, MathF.Sin(heading));

    // ---- the user and a companion walking hand in hand ----

    private static (float Shoulders, float Hang, float Reach)? unit;

    /// <summary> How far beside the user the host walks a companion hand in hand, for made-up bodies of these sizes as the engine reads them (see HandInHand.BesideFor). </summary>
    public static float BesideOf(float userScale, float scale)
    {
        if (unit == null)
        {
            using var c = FakeCharacter.WithSockets(Vector3.Zero, 0f, 1f);
            var w = new World { HandsEnabled = true };
            var m = w.Add(c, "unit");
            w.Frame(1f / 60f);
            unit = LinkEngine.HandInHandBody(m, out var shoulders, out var hang, out var reach) ? (shoulders, hang, reach) : (0.36f, 0.8f, 0.5f);
        }

        var (sh, hg, re) = unit.Value;
        var apart = hg * scale - hg * userScale;
        return HandInHand.BesideFor(sh * userScale, sh * scale, apart, (apart > 0f ? userScale : scale) * re);
    }

    /// <summary> The same from the two bodies as the engine last read them, as the host has it; until both are read, <paramref name="fallback"/>. </summary>
    public static float BesideOf(Member user, Member companion, float fallback)
        => LinkEngine.HandInHandBody(user, out _, out _, out _) && LinkEngine.HandInHandBody(companion, out _, out _, out _) ? HandInHand.BesideFor(user, companion) : fallback;

    /// <summary> The user's course: (until, speed, facing turn degrees a second). Eased speed; turning while standing leaves the heading. </summary>
    private static void UserStep(Rig rig, float s, (float Until, float Speed, float Turn)[] legs)
    {
        var (speed, turn) = (0f, 0f);
        foreach (var leg in legs)
        {
            if (s < leg.Until)
            {
                (speed, turn) = (leg.Speed, leg.Turn);
                break;
            }
        }

        UserGo(rig, s, speed, turn);
    }

    private static void UserGo(Rig rig, float s, float speed, float turn)
    {
        rig.UserSpeed += Math.Clamp(speed - rig.UserSpeed, -12f * rig.Dt, 9f * rig.Dt);
        rig.Facing += turn * Deg * rig.Dt;
        rig.User += Forward(rig.Facing) * (rig.UserSpeed * rig.Dt);
        var user = rig.Bodies[0];
        user.C.Place(rig.User, rig.Facing / Deg, rig.UserScale);
        rig.Head.Update(rig.User, rig.Facing, rig.Dt);
        Gait(user, s, rig.UserSpeed, user.Phase(rig.UserSpeed, rig.Dt), 0f);
    }

    /// <summary> A companion steered as the plugin steers one walking hand in hand (FollowBeside to HandInHand.Spot). </summary>
    private static void Companion(Rig rig, Body body, float s, bool startRight, float seed, string? skipArm = null, Vector3 shift = default)
    {
        var beside = BesideOf(rig.UserScale, body.Scale);
        if (LinkEngine.HandInHandBody(rig.Bodies[0].M, out _, out _, out _) && LinkEngine.HandInHandBody(body.M, out _, out _, out _))
            body.Beside = beside = HandInHand.BesideSettled(body.Beside ?? beside, HandInHand.BesideFor(rig.Bodies[0].M, body.M), rig.Dt, body.Beside == null);
        body.Side = HandInHand.Side(true, true, body.Side ?? startRight, HandInHand.OnRight(rig.User, rig.Head.Angle, body.Steer.Position));
        body.M.HandInHandSide = body.M.HandInHand ? (body.Side ?? startRight) ? 1 : -1 : 0;
        body.Steer.FollowBeside(HandInHand.Spot(rig.User, rig.Head.Angle, body.Side ?? startRight, beside), rig.User, rig.Head.Angle, rig.Dt, rig.Head.Speed);
        body.C.Place(body.Steer.Position + shift, body.Steer.Facing / Deg, body.Scale);
        Gait(body, s, body.Steer.Speed, body.Phase(body.Steer.Speed, rig.Dt, 1.07f) + 1.5f, seed, skipArm);
    }

    /// <summary> The user turning toward a way to face (degrees, the game's) at no more than this many degrees a second. </summary>
    private static float TurnToward(Rig rig, float yaw, float rate)
    {
        var turn = TwistMeter.Wrapped(yaw - rig.Facing / Deg);
        return rig.Dt > 0f ? Math.Clamp(turn, -rate * rig.Dt, rate * rig.Dt) / rig.Dt : 0f;
    }

    /// <summary> A walk by legs of (from, speed, way to face, degrees a second to turn there at most); the user of this size, the companion of that, moved off its spot by <paramref name="shift"/>. </summary>
    private static Spec Course(string name, (float From, float Speed, float Yaw, float Rate)[] legs, bool right, float userScale, float scale, float seconds, Func<Rig, float, Vector3>? shift = null, Func<float, float>? strafe = null)
    {
        var beside = BesideOf(userScale, scale);
        var spec = new Spec { Name = name, Seconds = seconds, UserScale = userScale };
        spec.Others.Add((scale, true, HandInHand.Spot(Vector3.Zero, 0f, right, beside), 0f));
        spec.Move = (rig, s) =>
        {
            var leg = legs.Last(l => l.From <= s);
            UserGo(rig, s, leg.Speed, TurnToward(rig, leg.Yaw, leg.Rate));
            if (strafe != null)
            {
                rig.User += RightOf(rig.Facing) * (strafe(s) * rig.Dt);
                rig.Bodies[0].C.Place(rig.User, rig.Facing / Deg, rig.UserScale);
            }

            Companion(rig, rig.Bodies[1], s, right, 1.7f, shift: shift?.Invoke(rig, s) ?? default);
        };
        return spec;
    }

    private static Spec Walk(string name, (float Until, float Speed, float Turn)[] legs, bool right, float scale, float seconds)
    {
        var beside = BesideOf(1f, scale);
        var spec = new Spec { Name = name, Seconds = seconds };
        spec.Others.Add((scale, true, HandInHand.Spot(Vector3.Zero, 0f, right, beside), 0f));
        spec.Move = (rig, s) =>
        {
            UserStep(rig, s, legs);
            Companion(rig, rig.Bodies[1], s, right, 1.7f);
        };
        return spec;
    }

    /// <summary> A walk steered by <paramref name="user"/> (at a time: speed, metres a second, and turn, degrees a second), the companion steered as the host steers it. </summary>
    private static Spec Steered(string name, Func<float, (float Speed, float Turn)> user, bool right, float scale, float seconds = 25f)
    {
        var spec = new Spec { Name = name, Seconds = seconds };
        spec.Others.Add((scale, true, HandInHand.Spot(Vector3.Zero, 0f, right, BesideOf(1f, scale)), 0f));
        spec.Move = (rig, s) =>
        {
            var (speed, turn) = user(s);
            UserGo(rig, s, speed, turn);
            Companion(rig, rig.Bodies[1], s, right, 1.7f);
        };
        return spec;
    }

    /// <summary> Walking on from 1 s, turning <paramref name="degrees"/> at <paramref name="rate"/> degrees a second every 2.5 s, the other way each time. </summary>
    private static (float Speed, float Turn) Zigzag(float s, float degrees, float rate)
    {
        var speed = s < 1f ? 0f : Steering.WalkSpeed;
        var length = degrees / rate;
        for (var i = 0; i < 9; i++)
        {
            var at = 2.5f + i * 2.5f;
            if (s >= at && s < at + length)
                return (speed, i % 2 == 0 ? rate : -rate);
        }

        return (speed, 0f);
    }

    /// <summary> Walking on from 1 s, turning a corner of 90 degrees at 480 degrees a second at 4, 9, 14 and 19 s, all the same way. </summary>
    private static (float Speed, float Turn) Corners(float s)
    {
        var speed = s < 1f ? 0f : Steering.WalkSpeed;
        foreach (var at in new[] { 4f, 9f, 14f, 19f })
        {
            if (s >= at && s < at + 90f / 480f)
                return (speed, 480f);
        }

        return (speed, 0f);
    }

    public static List<Spec> Specs()
    {
        var specs = new List<Spec>();

        // Circles: B outside (the user turns away from B) and inside, two radii, three sizes.
        foreach (var scale in new[] { 1f, 1.33f, 0.75f })
        {
            foreach (var radius in new[] { 2.0f, 4.0f })
            {
                foreach (var outside in new[] { true, false })
                {
                    var rate = Steering.WalkSpeed / radius / Deg * (outside ? 1f : -1f); // B on the right; turning left (+) puts B outside
                    var circle = Walk(N($"circle r{radius:F1}, B right {(outside ? "outside" : "inside")}, x{scale:F2}"), [(1.5f, 0f, 0f), (25f, Steering.WalkSpeed, rate)], true, scale, 25f);

                    // Round a tight circle a bigger companion out on the outside cannot keep up beside the user: it
                    // walks a step behind and close in, where the user's arm could only hold its hand folded up at the
                    // shoulder, so the hold stays loose (0.19 did not hold there at all).
                    circle.Steady = !(outside && radius < 3f && scale > 1.2f);
                    specs.Add(circle);
                }
            }
        }

        // Stop and go: tapping the key.
        foreach (var scale in new[] { 1f, 1.33f })
        {
            foreach (var right in new[] { true, false })
            {
                var legs = new List<(float, float, float)> { (1.5f, 0f, 0f) };
                for (var t = 1.5f; t < 25f; t += 1.8f)
                {
                    legs.Add((t + 0.9f, Steering.WalkSpeed, 0f));
                    legs.Add((t + 1.8f, 0f, 0f));
                }

                var stops = Walk(N($"stop-go, B {(right ? "right" : "left")}, x{scale:F2}"), legs.ToArray(), right, scale, 25f);
                stops.Steady = true;
                specs.Add(stops);
            }
        }

        // Weaving: facing swings +-23 degrees while walking.
        foreach (var scale in new[] { 1f, 1.33f })
        {
            var spec = Walk(N($"weave, B right, x{scale:F2}"), [], true, scale, 25f);
            spec.Steady = true;
            spec.Move = (rig, s) =>
            {
                UserGo(rig, s, s < 1.5f ? 0f : Steering.WalkSpeed, s < 1.5f ? 0f : 60f * MathF.Sin(2f * MathF.PI * s / 2.4f));
                Companion(rig, rig.Bodies[1], s, true, 1.7f);
            };
            specs.Add(spec);
        }

        // Steering as players steer (the second review of the 0.19 fix): a direction change of 10, 20 or 45 degrees every
        // 2.5 s at the game's quick turning pace (360 or 720 degrees a second, a key or the stick), and smooth mouse
        // steering peaking near 150 degrees a second, with a companion of the same size and of the user's 1.33 one. The
        // two walk on beside each other through all of it: the hold stays on, firm, without easing off and back.
        foreach (var scale in new[] { 1f, 1.33f })
        {
            foreach (var degrees in new[] { 10f, 20f, 45f })
            {
                foreach (var rate in new[] { 360f, 720f })
                {
                    var right = degrees != 20f;
                    var zigzag = Steered(N($"steer zigzag {degrees:F0} at {rate:F0}, B {(right ? "right" : "left")}, x{scale:F2}"), s => Zigzag(s, degrees, rate), right, scale);
                    zigzag.Steady = true;

                    // Steering a little never loosens the hold at all; a flick of 45 degrees may ease it off for a
                    // moment as the companion catches up (0.19 eased off 6 times in 25 s there, its fix let go 2 to 3
                    // times and eased off 7).
                    (zigzag.LetGosMost, zigzag.SagsMost, zigzag.HeldShare) = (0, degrees < 30f ? 0 : 3, 0.9f);
                    specs.Add(zigzag);
                }
            }

            foreach (var right in new[] { true, false })
            {
                var mouse = Steered(N($"steer mouse, B {(right ? "right" : "left")}, x{scale:F2}"), s => (s < 1f ? 0f : Steering.WalkSpeed, s < 1f ? 0f : 150f * MathF.Sin(s * 1.3f) * MathF.Sin(s * 0.37f)), right, scale);
                mouse.Steady = true;

                // Mouse steering: the same size holds all along but for one let-go at most as the companion falls
                // behind on a bend; the user's 1.33 companion, walking further out, falls behind and gets ahead on the
                // bends and eases off there, but holds firmly at least 70 percent of the time (the fix under review: a
                // third of it, coming and going every 5 to 8 s; 0.19: 1.3 to 1.9 s of 25).
                (mouse.LetGosMost, mouse.SagsMost, mouse.HeldShare) = scale > 1.2f ? (4, 4, 0.7f) : (2, 2, 0.9f);
                specs.Add(mouse);
            }

            // Street corners, 90 degrees every 5 s all one way: the companion outside on one side, inside on the other.
            foreach (var right in new[] { true, false })
            {
                var corners = Steered(N($"steer corners 90 at 480, B {(right ? "right" : "left")}, x{scale:F2}"), s => Corners(s), right, scale);
                corners.Turns = 4;
                specs.Add(corners);
            }
        }

        // Sprint starts and stops.
        foreach (var scale in new[] { 1f, 1.33f })
        {
            var sprints = Walk(N($"sprints, B left, x{scale:F2}"), [(1.5f, 0f, 0f), (4f, Steering.RunSpeed, 0f), (5.5f, 0f, 0f), (7.5f, Steering.WalkSpeed, 0f), (10f, Steering.RunSpeed, 0f), (11f, 0f, 0f), (13f, Steering.RunSpeed, 30f), (16f, Steering.RunSpeed, 0f), (18f, 0f, 0f)], false, scale, 18f);
            sprints.Steady = true;
            specs.Add(sprints);
        }

        // Small companions on a course with a turn, a stop, a run and a turn round on the spot.
        (float, float, float)[] course = [(2f, 0f, 0f), (8f, Steering.WalkSpeed, 0f), (10f, Steering.WalkSpeed, 45f), (13f, Steering.WalkSpeed, 0f), (14.5f, 0f, 0f), (18f, Steering.RunSpeed, 0f), (19f, Steering.RunSpeed, -60f), (21f, 0f, 0f), (21.6f, 0f, 120f), (24f, Steering.WalkSpeed, 0f), (28f, 0f, 0f)];
        foreach (var scale in new[] { 0.7f, 0.85f, 1.2f })
        {
            specs.Add(Walk(N($"course, B right, x{scale:F2}"), course, true, scale, 28f));
            specs.Add(Walk(N($"course, B left, x{scale:F2}"), course, false, scale, 28f));
        }

        // The user and the companion of all sizes on a course: walk, a turn while walking, a stop, a turn right round on
        // the spot, walk back, a turn the other way, a run, a turn round.
        (float, float, float, float)[] longCourse =
        [
            (0f, 0f, 0f, 360f), (1f, 2.4f, 0f, 360f), (5f, 2.4f, 90f, 360f), (9f, 0f, 90f, 360f), (10.5f, 0f, 270f, 360f), (12f, 2.4f, 270f, 360f), (16f, 0f, 270f, 360f),
            (18.5f, 2.4f, 180f, 360f), (22.5f, 2.4f, 270f, 360f), (25f, 0f, 270f, 360f), (27f, 6f, 270f, 360f), (30f, 0f, 270f, 360f), (31.5f, 2.4f, 90f, 360f), (35f, 0f, 90f, 360f),
        ];
        foreach (var right in new[] { false, true })
        {
            var side = right ? "right" : "left";
            foreach (var (a, b) in new[] { (1f, 0.75f), (1f, 0.9f), (1f, 1.15f), (1f, 1.5f), (0.85f, 1f), (1.15f, 0.85f), (0.8f, 1.33f) })
            {
                // Five sharp turns (90 and 180 degrees at 360 a second): the hold may ease off at each.
                var walk = Course(N($"long course, B {side}, A x{a:F2} B x{b:F2}"), longCourse, right, a, b, 37f);
                walk.Turns = 5;
                specs.Add(walk);
            }
        }

        // Snap turns: 180 degrees in a tenth of a second while walking, a 90, a run with a 180, and two on the spot.
        (float, float, float, float)[] snaps =
        [
            (0f, 0f, 0f, 360f), (1f, 2.4f, 0f, 360f), (4f, 2.4f, 180f, 1800f), (7f, 2.4f, 90f, 1800f), (10f, 6f, 90f, 360f), (12f, 6f, 270f, 1800f), (14f, 0f, 270f, 360f),
            (15f, 0f, 90f, 1800f), (16.5f, 0f, 270f, 1800f), (18f, 0f, 270f, 360f),
        ];
        (float, float, float, float)[] straight = [(0f, 0f, 0f, 360f), (1f, 2.4f, 0f, 360f), (16f, 0f, 0f, 360f)];
        foreach (var right in new[] { false, true })
        {
            var side = right ? "right" : "left";
            foreach (var b in new[] { 1f, 1.33f })
            {
                var snapping = Course(N($"snap turns, B {side}, B x{b:F2}"), snaps, right, 1f, b, 19f);
                snapping.Turns = 5;
                specs.Add(snapping);

                // Up and down a flight of stairs: the companion a step above, then below.
                specs.Add(Course(N($"stairs up and down, B {side}, B x{b:F2}"), straight, right, 1f, b, 16f,
                    (rig, s) => new Vector3(0f, 0.35f * DeformMath.SmoothStep(3f, 6f, s) - 0.7f * DeformMath.SmoothStep(8f, 11f, s), 0f)));

                // The companion caught on something, then catching up.
                specs.Add(Course(N($"companion stuck then catching up, B {side}, B x{b:F2}"), straight, right, 1f, b, 16f,
                    (rig, s) => -Forward(rig.Facing) * (0.9f * (DeformMath.SmoothStep(4f, 4.6f, s) - DeformMath.SmoothStep(6f, 7f, s)) + 0.4f * (DeformMath.SmoothStep(10f, 10.2f, s) - DeformMath.SmoothStep(10.6f, 11.4f, s)))));

                // The user strafing toward the companion and away from it while walking on.
                var strafing = Course(N($"user strafing to and from, B {side}, B x{b:F2}"), straight, right, 1f, b, 16f, strafe: s => 1.2f * MathF.Sin(s * 1.7f) * DeformMath.SmoothStep(2f, 3f, s));
                specs.Add(strafing);
            }
        }

        // U-turns while walking: the spot crosses over to the other side of the user's body.
        foreach (var scale in new[] { 1f, 1.33f })
            specs.Add(Walk(N($"u-turns, B right, x{scale:F2}"), [(1.5f, 0f, 0f), (5f, Steering.WalkSpeed, 0f), (6f, Steering.WalkSpeed, 180f), (10f, Steering.WalkSpeed, 0f), (11f, Steering.WalkSpeed, -180f), (15f, Steering.WalkSpeed, 0f), (16f, 0f, 0f)], true, scale, 18f));

        // Slow turns on the spot while holding, toward and away from B, all the way round and back.
        foreach (var rate in new[] { 30f, -30f, 60f, -60f })
        {
            foreach (var scale in new[] { 1f, 1.33f })
            {
                var round = 360f / MathF.Abs(rate);
                specs.Add(Walk(N($"turn on the spot {rate:F0} deg/s, B right, x{scale:F2}"), [(1.5f, 0f, 0f), (4f, Steering.WalkSpeed, 0f), (5.5f, 0f, 0f), (5.5f + round, 0f, rate), (7.5f + round, 0f, 0f), (7.5f + 2f * round, 0f, -rate), (12f + 2f * round, 0f, 0f)], true, scale, 12f + 2f * round));
            }
        }

        // An emote by the user mid-walk with the held arm (a wave), and by the companion while both stand.
        foreach (var scale in new[] { 1f, 1.33f })
        {
            foreach (var right in new[] { true, false })
            {
                var near = right ? "r" : "l";
                var spec = Walk(N($"user waves mid-walk, B {(right ? "right" : "left")}, x{scale:F2}"), [], right, scale, 16f);
                spec.Move = (rig, s) =>
                {
                    var walking = (s > 1.5f && s < 5f) || (s > 8.2f && s < 13f);
                    UserGo(rig, s, walking ? Steering.WalkSpeed : 0f, s > 10f && s < 11.5f ? (right ? 40f : -40f) : 0f);
                    var user = rig.Bodies[0];
                    var emote = s >= 5.6f && s < 7.8f;
                    user.M.Emoting = emote;
                    user.M.EmoteName = emote ? "Wave" : null;
                    if (emote)
                    {
                        var u = (s - 5.6f) / 2.2f;
                        var up = DeformMath.SmoothStep(0f, 0.2f, u) * (1f - DeformMath.SmoothStep(0.8f, 1f, u));
                        (right ? user.R : user.L).Pose(120f * up, 25f * up, 70f * up, 20f * MathF.Sin(s * 12f) * up, 0f);
                    }

                    Companion(rig, rig.Bodies[1], s, right, 1.7f);
                };
                specs.Add(spec);

                var other = Walk(N($"companion emotes standing, B {(right ? "right" : "left")}, x{scale:F2}"), [], right, scale, 14f);
                other.Move = (rig, s) =>
                {
                    UserGo(rig, s, s > 1.5f && s < 4f ? Steering.WalkSpeed : s > 9f && s < 13f ? Steering.WalkSpeed : 0f, 0f);
                    var b = rig.Bodies[1];
                    var emote = s >= 5.5f && s < 7.5f;
                    b.M.Emoting = emote;
                    b.M.EmoteName = emote ? "Cheer" : null;
                    var nearB = right ? "l" : "r";
                    Companion(rig, b, s, right, 1.7f, emote ? nearB : null);
                    if (emote)
                    {
                        var u = (s - 5.5f) / 2f;
                        var up = DeformMath.SmoothStep(0f, 0.2f, u) * (1f - DeformMath.SmoothStep(0.8f, 1f, u));
                        (nearB == "r" ? b.R : b.L).Pose(150f * up, 20f * up, 40f * up, 0f, 0f);
                    }
                };
                specs.Add(other);
            }
        }

        // Odd frame times: the course at 20 and 240 frames a second, and jittery frames.
        foreach (var right in new[] { true, false })
        {
            var spec = Walk(N($"course jitter, B {(right ? "right" : "left")}, x1.33"), course, right, 1.33f, 28f);
            spec.Jitter = right ? 7 : 11;
            specs.Add(spec);
            var circle = Walk(N($"circle r2.0 jitter, B right outside, x1.00{(right ? string.Empty : " (b)")}"), [(1.5f, 0f, 0f), (25f, Steering.WalkSpeed, Steering.WalkSpeed / 2f / Deg)], true, 1f, 25f);
            circle.Jitter = right ? 3 : 5;
            specs.Add(circle);
        }

        // From a pose to walking hand in hand: B stood at the user's left facing the other way (left in left held, as
        // in the 14:01 log), then walks hand in hand on the user's right.
        foreach (var scale in new[] { 1f, 1.33f })
        {
            var spec = new Spec { Name = N($"transition: from left-in-left pose to hand in hand on the right, x{scale:F2}"), Seconds = 16f };
            var start = RightOf(0f) * -0.55f;
            spec.Others.Add((scale, false, start, 180f));
            spec.Move = (rig, s) =>
            {
                var b = rig.Bodies[1];
                if (s < 3f)
                {
                    UserGo(rig, s, 0f, 0f);
                    b.C.Place(start + new Vector3(0.01f * MathF.Sin(s * 1.9f), 0f, 0f), 180f + 3f * MathF.Sin(s * 0.8f), scale);
                    b.Steer.Place(start, MathF.PI);
                    Gait(b, s, 0f, 0f, 1.7f);
                    return;
                }

                b.M.HandInHand = true;
                UserGo(rig, s, s > 6f && s < 13f ? Steering.WalkSpeed : 0f, 0f);
                Companion(rig, b, s, true, 1.7f);
            };
            specs.Add(spec);
        }

        // From "stands in you" (both bodies on one spot, both pairs of hands held) to walking hand in hand.
        foreach (var scale in new[] { 1f, 1.33f })
        {
            var spec = new Spec { Name = N($"transition: from standing in the user to hand in hand, x{scale:F2}"), Seconds = 14f };
            spec.Others.Add((scale, false, Vector3.Zero, 0f));
            spec.Move = (rig, s) =>
            {
                var b = rig.Bodies[1];
                if (s < 3f)
                {
                    UserGo(rig, s, 0f, 0f);
                    b.C.Place(new Vector3(0.005f * MathF.Sin(s * 1.9f), 0f, 0f), 0f, scale);
                    b.Steer.Place(Vector3.Zero, 0f);
                    Gait(b, s, 0f, 0f, 1.7f);
                    return;
                }

                b.M.HandInHand = true;
                UserGo(rig, s, s > 6f && s < 12f ? Steering.WalkSpeed : 0f, 0f);
                Companion(rig, b, s, true, 1.7f);
            };
            specs.Add(spec);
        }

        // The user turns on the spot to face the hand-in-hand companion and stays so (the companion keeps its spot by heading).
        foreach (var scale in new[] { 1f, 1.33f })
        {
            var spec = Walk(N($"user faces the companion and stays, B right, x{scale:F2}"), [(1.5f, 0f, 0f), (4f, Steering.WalkSpeed, 0f), (5.5f, 0f, 0f), (6.5f, 0f, -90f), (16f, 0f, 0f)], true, scale, 16f);
            specs.Add(spec);
        }

        // A third, face to face with the user, while the companion holds the user's other hand standing.
        foreach (var scale in new[] { 1f, 1.33f })
        {
            var spec = Walk(N($"three: a third face to face with the user, B right x{scale:F2}"), [(1.5f, 0f, 0f), (4f, Steering.WalkSpeed, 0f), (14f, 0f, 0f)], true, scale, 14f);
            spec.Others.Add((1f, false, new Vector3(0f, 0f, 30f), 180f));
            var inner = spec.Move;
            spec.Move = (rig, s) =>
            {
                inner(rig, s);
                var c = rig.Bodies[2];
                var at = s < 6f ? rig.User + Forward(rig.Facing) * (0.5f + 3f * MathF.Max(0f, 6f - s)) : rig.User + Forward(rig.Facing) * 0.5f;
                c.C.Place(at + new Vector3(0.01f * MathF.Sin(s * 1.9f), 0f, 0f), rig.Facing / Deg + 180f + 3f * MathF.Sin(s * 0.8f), 1f);
                Gait(c, s, 0f, 0f, 2.9f);
            };
            specs.Add(spec);
        }

        // ---- three bodies ----

        // A third (a pair, not local) walking along on the user's other side.
        foreach (var right in new[] { true, false })
        {
            var spec = Walk(N($"three: third walks on the other side, B {(right ? "right" : "left")}"), course, right, 1f, 28f);
            spec.Others.Add((1f, false, RightOf(0f) * (right ? -0.62f : 0.62f), 0f));
            var inner = spec.Move;
            spec.Move = (rig, s) =>
            {
                inner(rig, s);
                var c = rig.Bodies[2];
                var at = rig.User + RightOf(rig.Facing) * (right ? -0.62f : 0.62f) + new Vector3(0.015f * MathF.Sin(s * 1.9f), 0f, 0.012f * MathF.Sin(s * 1.1f));
                c.C.Place(at, rig.Facing / Deg + 3f * MathF.Sin(s * 0.8f), 1f);
                Gait(c, s, rig.UserSpeed, c.Phase(rig.UserSpeed, rig.Dt, 0.95f) + 0.7f, 2.9f);
            };
            specs.Add(spec);
        }

        // A second companion (not hand in hand) following a step behind, on B's side: the 14:29 log.
        foreach (var scale in new[] { 1f, 1.45f })
        {
            var spec = Walk(N($"three: second companion follows behind B, B right x{scale:F2}"), course, true, scale, 28f);
            spec.Others.Add((1f, false, new Vector3(-0.5f, 0f, -0.9f), 0f));
            var inner = spec.Move;
            var follow = new Steering();
            var placed = false;
            spec.Move = (rig, s) =>
            {
                inner(rig, s);
                var c = rig.Bodies[2];
                if (s <= 0f || !placed)
                {
                    follow = new Steering();
                    follow.Place(new Vector3(-0.5f, 0f, -0.9f), 0f);
                    placed = true;
                }

                var spot = rig.User + RightOf(rig.Head.Angle) * 0.5f - Forward(rig.Head.Angle) * 0.9f;
                follow.FollowBeside(spot, rig.User, rig.Head.Angle, rig.Dt, rig.Head.Speed);
                c.C.Place(follow.Position, follow.Facing / Deg, 1f);
                Gait(c, s, follow.Speed, c.Phase(follow.Speed, rig.Dt, 1.03f) + 2.2f, 2.9f);
            };
            specs.Add(spec);
        }

        // Walking past a stranger standing near the path, on the user's free side and on B's side.
        foreach (var strangerRight in new[] { false, true })
        {
            foreach (var facesPath in new[] { true, false })
            {
                var x = strangerRight ? -1.25f : 0.55f; // B walks on the user's right (-X); past B on that side
                var yaw = facesPath ? (strangerRight ? 90f : -90f) : 180f;
                var spec = Walk(N($"three: walk past a stranger on the {(strangerRight ? "companion's" : "free")} side, {(facesPath ? "facing the path" : "facing us")}"), [(1.5f, 0f, 0f), (8f, Steering.WalkSpeed, 0f), (9f, 0f, 0f)], true, 1f, 10f);
                var at = new Vector3(x, 0f, 7f);
                spec.Others.Add((1f, false, at, yaw));
                var inner = spec.Move;
                spec.Move = (rig, s) =>
                {
                    inner(rig, s);
                    var c = rig.Bodies[2];
                    c.C.Place(at + new Vector3(0.015f * MathF.Sin(s * 1.9f), 0f, 0f), yaw + 3f * MathF.Sin(s * 0.8f), 1f);
                    Gait(c, s, 0f, 0f, 2.9f);
                };
                specs.Add(spec);
            }
        }

        // Two companions walking hand in hand, one on each side.
        foreach (var scale in new[] { 1f, 1.33f })
        {
            var spec = Walk(N($"three: two hand-in-hand companions, x{scale:F2}"), course, true, scale, 28f);
            var besideC = BesideOf(1f, scale);
            spec.Others.Add((scale, true, HandInHand.Spot(Vector3.Zero, 0f, false, besideC), 0f));
            spec.Move = (rig, s) =>
            {
                UserStep(rig, s, course);
                Companion(rig, rig.Bodies[1], s, true, 1.7f);
                Companion(rig, rig.Bodies[2], s, false, 2.9f);
            };
            specs.Add(spec);
        }

        return specs;
    }

    // ---- running and measuring ----

    internal sealed class Result
    {
        public string Name = string.Empty;
        public float Fps, Grab, Seconds;
        public readonly Dictionary<string, float> Firm = new();
        public readonly float[] Kind01 = new float[4];
        public float OddNotFacing01, BothAtOnce01, Held01;
        public int Takes, LetGos, TooFar, NewPairs, Switches, SameSideNew;
        public ArmScan.Worst Arms = new();
        public float GapMax, GapP95, GapMean;
        public int ShortHolds;

        /// <summary> Frames of any arm held over half with its elbow bent past 110 / 130 degrees and 30 more than the animation's; the most. </summary>
        public int Bent110, Bent130;

        /// <summary> Both A-B hands held over 0.9: the most a palm is from the other's palm, and how much nearer the other's forearm (as HoldWristTests in 0.19); frames with palms past 10 cm. </summary>
        public float PalmApart, OnForearm;
        public int PalmApartAt;
        public int PalmFar;
        public float MostBent;
        public string MostBentAt = string.Empty;

        /// <summary> A held hand's hold dipping below half and coming back without letting go, as a hold pumping with every step would. </summary>
        public int Dips;

        /// <summary> A firm hold (0.9 and more) of the user's sagging below 0.6 and coming back to firm without letting go, as on a quick turn or a strained moment. </summary>
        public int Sags;
        public readonly List<string> Log = new();
    }

    /// <summary> Frames to print each arm for: from, to (frame numbers). </summary>
    public static (int From, int To) Frames = (-1, -1);

    /// <summary> A picture of the first two bodies at these frames, into this folder. </summary>
    public static int[] Shots = [];
    public static string ShotFolder = ".";

    public static Result Play(Spec spec, float fps, float grab, bool trace = false)
    {
        using var rig = new Rig { UserScale = spec.UserScale };
        var bodies = new List<(FakeCharacter C, float Scale, bool HandInHand)> { (FakeCharacter.WithSockets(Vector3.Zero, 0f, spec.UserScale), spec.UserScale, false) };
        foreach (var o in spec.Others)
            bodies.Add((FakeCharacter.WithSockets(o.Start, o.Yaw, o.Scale), o.Scale, o.HandInHand));

        for (var i = 0; i < bodies.Count; i++)
        {
            var label = i == 0 ? "A" : i == 1 ? "B" : "C";
            var member = rig.W.Add(bodies[i].C, label);
            member.IsLocal = i == 0;
            if (i > 0)
                member.Kin = Kin.Pair;
            member.HandInHand = bodies[i].HandInHand;
            member.Setup.Hugs = false;
            foreach (var hand in member.Setup.Hands!)
            {
                hand.Touch = false;
                hand.GrabDistance = grab;
            }

            var body = new Body { C = bodies[i].C, M = member, Scale = bodies[i].Scale, Label = label, R = new ArmMover(bodies[i].C, "r"), L = new ArmMover(bodies[i].C, "l") };
            if (i > 0)
                body.Steer.Place(spec.Others[i - 1].Start, spec.Others[i - 1].Yaw * Deg);
            rig.Bodies.Add(body);
        }

        var meters = new List<(ArmMeter Meter, Member Member)>();
        foreach (var b in rig.Bodies)
        {
            foreach (var side in new[] { "r", "l" })
                meters.Add((new ArmMeter(b.C, side, b.Label + side), b.M));
        }

        var last = new float[meters.Count];
        var result = new Result { Name = spec.Name, Fps = fps, Grab = grab, Seconds = spec.Seconds };
        var wasPaired = new HashSet<(int, int)>();
        var prevPartner = new Dictionary<HandState, HandState?>();
        var gaps = new List<float>();
        var firmSince = new Dictionary<(int, int), float>();
        var s = 0f;
        var k = 0;
        var noted = 0;
        var dice = new Random(spec.Jitter ?? 1);
        var hands = rig.Bodies.SelectMany((b, bi) => b.M.Hands.Select(h => (H: h, Bi: bi))).ToList();
        var dipping = new Dictionary<HandState, (bool Low, float Last)>();
        var sagging = new Dictionary<HandState, (bool Firm, bool Low)>();
        while (s < spec.Seconds)
        {
            var dt = spec.Jitter == null || k == 0 ? 1f / fps : 1f / (24f + 120f * (float)dice.NextDouble());
            rig.Dt = dt;
            spec.Move(rig, s);
            rig.W.Frame(dt);
            for (var m = 0; m < meters.Count; m++)
            {
                var (meter, member) = meters[m];
                var state = member.Hands.FirstOrDefault(h => h.Setup.End == $"j_te_{meter.Side}");
                meter.Sample(state, last[m]);
                last[m] = state?.Weight ?? 0f;
            }

            if (Shots.Contains(k))
            {
                var held = string.Join(", ", rig.Bodies.SelectMany(b => b.M.Hands).Where(h => h.Partner != null && h.Weight > 0.02f)
                    .Select(h => N($"{h.Owner.Label} {(h.IsRight ? "R" : "L")}-{h.Partner!.Owner.Label}{(h.Partner!.IsRight ? "R" : "L")} {h.Weight:F2}")));
                var file = System.IO.Path.Combine(ShotFolder, N($"review-{new string(spec.Name.Select(ch => char.IsLetterOrDigit(ch) ? ch : '-').ToArray())}-g{grab:F1}-f{k}.png"));
                ArmPictures.Save(file, rig.Bodies[0].C, rig.Bodies[1].C, N($"{spec.Name} grab {grab:F1} frame {k} ({s:F2} s): {held}"));
                Console.WriteLine("picture " + file);
            }

            if (k >= Frames.From && k <= Frames.To)
            {
                var line = new System.Text.StringBuilder(N($"   f{k,5} s{s,6:F2}"));
                foreach (var (meter, member) in meters)
                {
                    var f = meter.Frames[^1];
                    if (f.Weight <= 0f)
                        continue;
                    var st = member.Hands.FirstOrDefault(h => h.Setup.End == $"j_te_{meter.Side}");
                    line.Append(N($" | {meter.Label} w{f.Weight:F2} flex {f.Flex,4:F0}/{f.FlexAnim,3:F0} hinge {f.Hinge,5:F0} behind {f.Behind,4:F0}/{f.BehindAnim,3:F0} across {f.Across,4:F0} elev {f.Elevation,4:F0} roll {f.UpperRoll,4:F0} wristb {f.WristBehind * 100f:F1}/{f.WristBehindAnim * 100f:F1} in {f.WristInward:F2}/{f.WristInwardAnim:F2} elbow up {f.ElbowUp:F2} fr {f.ElbowFront:F2} strain {(st?.Strain ?? 0f) * 100f:F1} -> {st?.Partner?.Owner.Label}{(st?.Partner == null ? "" : st.Partner.IsRight ? "R" : "L")}"));
                }
                Console.WriteLine(line.ToString());
            }

            // Pairs between any two bodies.
            hands = rig.Bodies.SelectMany((b, bi) => b.M.Hands.Select(h => (H: h, Bi: bi))).ToList();
            var firmNow = 0;
            for (var i = 0; i < hands.Count; i++)
            {
                for (var j = i + 1; j < hands.Count; j++)
                {
                    var (a, ai) = hands[i];
                    var (b, bj) = hands[j];
                    if (ai == bj)
                        continue;
                    var name = N($"{a.Owner.Label}.{(a.IsRight ? "R" : "L")}-{b.Owner.Label}.{(b.IsRight ? "R" : "L")}");
                    var agreed = ReferenceEquals(a.Partner, b) && ReferenceEquals(b.Partner, a);
                    var key = (i, j);
                    if (agreed && MathF.Min(a.Weight, b.Weight) > 0.5f)
                    {
                        result.Firm[name] = (result.Firm.TryGetValue(name, out var f) ? f : 0f) + dt;
                        if (!firmSince.ContainsKey(key))
                            firmSince[key] = s;
                        if (ai == 0 && bj == 1)
                        {
                            firmNow++;
                            result.Held01 += dt;
                            var kind = PairScan.Kind(a, b, rig.Bodies[0].M, rig.Bodies[1].M);
                            result.Kind01[kind] += dt;
                            if (kind != 0 && FrontDot(rig.Bodies[0].C, rig.Bodies[1].C) > -0.5f)
                                result.OddNotFacing01 += dt;
                            gaps.Add(Vector3.Distance(rig.Bodies[0].C.WorldNow(a.IsRight ? "j_te_r" : "j_te_l"), rig.Bodies[1].C.WorldNow(b.IsRight ? "j_te_r" : "j_te_l")));
                            if (MathF.Min(a.Weight, b.Weight) > 0.9f && ReferenceEquals(a.Wanted, b) && ReferenceEquals(b.Wanted, a))
                            {
                                var (ha, hb) = (new HandBody(rig.Bodies[0].C, a.IsRight ? "r" : "l"), new HandBody(rig.Bodies[1].C, b.IsRight ? "r" : "l"));
                                var far = false;
                                foreach (var (p, q) in new[] { (ha, hb), (hb, ha) })
                                {
                                    var middle = (p.Palm[0] + p.Palm[1] + p.Palm[2] + p.Palm[3]) * 0.25f;
                                    var otherMiddle = (q.Palm[0] + q.Palm[1] + q.Palm[2] + q.Palm[3]) * 0.25f;
                                    var toPalm = Vector3.Distance(middle, otherMiddle);
                                    var toForearm = Geo.PointSegment(middle, q.Elbow, q.Wrist - Vector3.Normalize(q.Wrist - q.Elbow) * 0.02f);
                                    if (toPalm > result.PalmApart)
                                        (result.PalmApart, result.PalmApartAt) = (toPalm, k);
                                    result.OnForearm = MathF.Max(result.OnForearm, toPalm - toForearm);
                                    far |= toPalm > 0.1f;
                                }

                                result.PalmFar += far ? 1 : 0;
                            }
                        }
                    }
                    else if (firmSince.Remove(key, out var since) && s - since < 1f)
                    {
                        result.ShortHolds++;
                    }

                    var paired = ReferenceEquals(a.Partner, b) || ReferenceEquals(b.Partner, a);
                    var was = wasPaired.Contains(key);
                    if (paired && !was)
                    {
                        result.NewPairs++;
                        var pa = prevPartner.TryGetValue(a, out var x) ? x : null;
                        var pb = prevPartner.TryGetValue(b, out var y) ? y : null;
                        var switched = (pa != null && !ReferenceEquals(pa, b)) || (pb != null && !ReferenceEquals(pb, a));
                        result.Switches += switched ? 1 : 0;
                        result.SameSideNew += a.IsRight == b.IsRight ? 1 : 0;
                        if (trace || result.Log.Count < 40)
                            result.Log.Add(N($"{s,6:F2} new pair {name}{(switched ? " [switch]" : string.Empty)} gap {Vector3.Distance(a.GripWorld, b.GripWorld):F2}"));
                    }

                    if (paired)
                        wasPaired.Add(key);
                    else
                        wasPaired.Remove(key);
                }
            }

            if (firmNow >= 2)
                result.BothAtOnce01 += dt;

            foreach (var (h, bi) in hands)
            {
                if (bi != 0 || h.Partner == null || !ReferenceEquals(h.Partner.Partner, h))
                {
                    dipping.Remove(h);
                    sagging.Remove(h);
                    continue;
                }

                var (firmBefore, sagLow) = sagging.TryGetValue(h, out var sag) ? sag : (false, false);
                if (h.Weight >= 0.9f)
                {
                    if (firmBefore && sagLow)
                    {
                        result.Sags++;
                        if (trace || result.Log.Count < 40)
                            result.Log.Add(N($"{s,6:F2} sag of {h.Owner.Label} {(h.IsRight ? "R" : "L")}"));
                    }

                    (firmBefore, sagLow) = (true, false);
                }
                else if (firmBefore && h.Weight < 0.6f)
                {
                    sagLow = true;
                }

                sagging[h] = (firmBefore, sagLow);

                var (low, lastWeight) = dipping.TryGetValue(h, out var seen) ? seen : (false, 0f);
                if (h.Weight < 0.5f && !low && lastWeight >= 0.5f)
                    low = true;
                else if (h.Weight >= 0.5f && low)
                {
                    result.Dips++;
                    low = false;
                    if (trace || result.Log.Count < 40)
                        result.Log.Add(N($"{s,6:F2} dip of {h.Owner.Label} {(h.IsRight ? "R" : "L")}"));
                }

                dipping[h] = (low, h.Weight);
            }

            foreach (var (h, _) in hands)
                prevPartner[h] = h.Partner;

            for (; noted < rig.W.Notes.Count; noted++)
            {
                var note = rig.W.Notes[noted];
                if (note.Contains(" takes ", StringComparison.Ordinal))
                    result.Takes++;
                else if (note.Contains(" lets go of ", StringComparison.Ordinal))
                    result.LetGos++;
                if (note.Contains("turn too far", StringComparison.Ordinal))
                    result.TooFar++;
                if (trace)
                    result.Log.Add(N($"{s,6:F2} note: {note}"));
            }

            s += dt;
            k++;
        }

        foreach (var (meter, _) in meters)
        {
            for (var f = 0; f < meter.Frames.Count; f++)
            {
                var fr = meter.Frames[f];
                if (fr.Weight < 0.5f || fr.Flex < fr.FlexAnim + 30f)
                    continue;
                if (fr.Flex > 110f)
                    result.Bent110++;
                if (fr.Flex > 130f)
                    result.Bent130++;
                if (fr.Flex > result.MostBent)
                    (result.MostBent, result.MostBentAt) = (fr.Flex, N($"{meter.Label} frame {f} anim {fr.FlexAnim:F0} elbow up {fr.ElbowUp:F2} front {fr.ElbowFront:F2}"));
            }
        }

        foreach (var (meter, _) in meters)
            ArmScan.Judge(result.Arms, meter, spec.Jitter != null ? k / spec.Seconds : fps);
        if (gaps.Count > 0)
        {
            gaps.Sort();
            result.GapMax = gaps[^1];
            result.GapP95 = gaps[(int)(gaps.Count * 0.95f)];
            result.GapMean = gaps.Average();
        }

        return result;
    }

    private static float FrontDot(FakeCharacter a, FakeCharacter b)
    {
        static Vector3 Front(FakeCharacter c)
        {
            var r = c.WorldNow("j_ude_a_r");
            var l = c.WorldNow("j_ude_a_l");
            var side = Vector3.Normalize(r - l);
            return Vector3.Normalize(Vector3.Cross(Vector3.UnitY, side)) * -1f;
        }

        return Vector3.Dot(Front(a), Front(b));
    }

    public static string Line(Result r)
    {
        var minutes = r.Seconds / 60f;
        var firm = string.Join(" ", r.Firm.OrderByDescending(p => p.Value).Select(p => N($"{p.Key}:{p.Value:F1}")));
        var w = r.Arms;
        return N($"{r.Name} | {r.Fps:F0} fps grab {r.Grab:F2} | A-B held {r.Held01:F1}/{r.Seconds:F0}s kinds {r.Kind01[0]:F1}/{r.Kind01[1]:F1}/{r.Kind01[2]:F1}/{r.Kind01[3]:F1} odd(not facing) {r.OddNotFacing01:F1} both {r.BothAtOnce01:F1} | takes/min {r.Takes / minutes:F1} letgos/min {r.LetGos / minutes:F1} toofar {r.TooFar} | new pairs {r.NewPairs} switch {r.Switches} same-side {r.SameSideNew} short(<1s) {r.ShortHolds} | firm {firm}\n")
               + N($"      dips {r.Dips} sags {r.Sags} | every frame: elbow {w.ElbowStepAll:F1} wrist {w.WristStepAll:F1} mm ({w.StepAllAt}), jolt {w.WristJolt:F1} mm ({w.JoltAt}), end pop {w.EndPop:F1} mm ({w.EndPopAt}) | roll most {w.UpperRoll:F0} (>{ArmScan.RollMost:F0}: {w.RollFrames}) sideways {w.SidewaysFrames}\n")
               + N($"      arms: wrong {w.WrongFrames} (bent {w.WrongBent}) folded {w.Folded} hinge {w.Hinge:F0} | behind {w.Behind:F0} (>50: {w.BehindFrames}, >{ArmScan.BehindNear:F0}: {w.BehindNearFrames}) wristback {w.WristBack * 100f:F1}cm ({w.BackFrames} fr) across {w.AcrossFrames} | step elbow {w.ElbowStep:F1}mm hinge {w.HingeStep:F1} flex {w.FlexStep:F1} | letgo hinge {w.LetGoHinge:F0} wrong {w.LetGoWrong} step {w.LetGoStep:F1} | elbow in torso {w.ElbowInBody} | gap A-B wrists mean {r.GapMean * 100f:F1} p95 {r.GapP95 * 100f:F1} max {r.GapMax * 100f:F1} cm | bent>110 {r.Bent110} >130 {r.Bent130} most {r.MostBent:F0} ({r.MostBentAt}) | palms apart {r.PalmApart * 100f:F1} cm ({r.PalmFar} fr past 10) onforearm {r.OnForearm * 100f:F1} at frame {r.PalmApartAt}\n")
               + N($"      worst: hinge at {w.HingeAt}; step at {w.StepAt}; hinge step at {w.HingeStepAt}; behind at {w.BehindAt}; back at {w.BackAt}");
    }

    public static void Probe(string? only, float[] rates, float[] grabs, bool trace)
    {
        var failed = new List<string>();
        var runs = 0;
        foreach (var spec in Specs())
        {
            if (only != null && !spec.Name.Contains(only, StringComparison.OrdinalIgnoreCase))
                continue;
            foreach (var grab in grabs)
            {
                foreach (var fps in spec.Jitter != null ? [60f] : rates)
                {
                    var r = Play(spec, fps, grab, trace);
                    runs++;
                    Console.WriteLine(Line(r));
                    foreach (var line in r.Log.Take(trace ? 100000 : 12))
                        Console.WriteLine("        " + line);
                    foreach (var (what, ok) in Checks(spec, r))
                    {
                        if (!ok)
                            failed.Add(N($"{spec.Name}, grab {grab:F1}, {fps:F0} fps: {what}"));
                    }
                }
            }
        }

        Console.WriteLine();
        Console.WriteLine(N($"---- {runs} runs, {failed.Count} checks not met ----"));
        foreach (var line in failed)
            Console.WriteLine("  " + line);
    }

    // ---- the checks ----

    /// <summary> Seconds of firm holds by anything but the two hands nearest each other while the two do not face each other, and of both pairs at once, at most: a moment for a hand-over. </summary>
    public const float OddMost = 0.5f;

    /// <summary>
    /// Hands taking hold, a minute, at most (each hand of a pair notes its own); with snap turns, where the two let go as
    /// one snaps round and take hold again once beside each other, one more pair for each turn. Holds shorter than a
    /// second; the user's holds dipping below half and back without letting go.
    /// </summary>
    public const float TakesMost = 20f, SnapTakesMost = 32f;
    public const int ShortMost = 2, DipsMost = 2;

    /// <summary> Share of the time the two hold firmly at least, walking where the companion keeps beside the user. </summary>
    public const float HeldLeast = 0.6f;

    /// <summary> The upper arm behind the line of the shoulders, in degrees, at most; frames past <see cref="ArmScan.BehindMost"/> (beyond the animation) and frames with the wrist behind the back, at most. </summary>
    public const float BehindMost = LinkEngine.WalkUpperBackMost + LinkEngine.WalkUpperBackOver + 1f;
    public const int BehindFramesMost = 30, BackFramesMost = 30;

    /// <summary>
    /// How far the elbow and the wrist move in a frame beyond the animation, at most, millimetres as at 60 frames a second,
    /// every frame a hold has a share in and the one it ends on (a held wrist goes with the other's swinging arm, so it
    /// may go quicker); how much the wrist's step changes from one frame to the next (a jump changes it as much as it
    /// jumps); how far the arm jumps onto its animation as a hold ends; how far round the elbow's hinge turns in a frame,
    /// degrees. Steps are not judged where the frames themselves come at random lengths. On these walks 0.19 itself goes
    /// to 88 mm (elbow, snap turns left out; 638 at 144 frames a second), 47 mm (jolt) and 131 degrees (hinge) a frame,
    /// and to 27 mm onto the animation as a hold ends; the 0.19 review measured 52-315 mm there with the held hand's
    /// speed capped. A body turning under a held hand, or the other body turning or parting from it, moves that hand
    /// against its body as fast as the bodies go: steps count only beyond that (see ArmScan.TurnRoom). A walking hold
    /// far from the animation is let go of only once what is left moves the hand a few millimetres (0.19.1's fix: up to
    /// 32 mm with a user of 0.8 and a companion of 1.33). The hinge was held to 22 degrees; it is 23 since pairs are
    /// chosen together: on the long course with a companion of 0.75 that takes one hold two frames later, and the elbow
    /// of that hold, a quarter of the way in, goes round 22.3 degrees in the frame its upper arm comes to as far back
    /// as it goes (14.0 before, 18.7 with the pairing alone; every other long course within 16.3).
    /// </summary>
    public const float ElbowStepMost = 80f, WristStepMost = 110f, JoltMost = 50f, EndPopMost = 30f, HingeStepMost = 23f;

    /// <summary>
    /// A firm hold's palms apart at their middles, at most, metres; frames past 10 cm; how much nearer the other's
    /// forearm than its palm a palm may get (the 0.19 review: 14-21 cm apart, 21-62 frames past 10 cm and 2.4-16 cm
    /// nearer the forearm with the held hand's speed capped; 0.19 itself up to 2 cm on these walks).
    /// </summary>
    public const float PalmApartMost = 0.10f, OnForearmMost = 0.02f;
    public const int PalmFarMost = 9;

    /// <summary> Frames with an elbow held bent past 130 degrees and 30 more than the animation, at most (as at 60 frames a second). </summary>
    public const int Bent130Most = 30;

    /// <summary> What one run of one scene is held to; each with its name and whether it is met. </summary>
    public static IEnumerable<(string What, bool Ok)> Checks(Spec spec, Result r)
    {
        var w = r.Arms;

        // Frames are counted as at 60 frames a second, so a limit means as long a time at any frame rate.
        var at60 = 60f / r.Fps;
        var minutes = r.Seconds / 60f;
        if (!spec.Name.StartsWith("transition", StringComparison.Ordinal))
            yield return (N($"only the near pair, no switching ({r.OddNotFacing01:F1} s others, {r.BothAtOnce01:F1} s both, {r.Switches} switches)"), r.OddNotFacing01 <= OddMost && r.BothAtOnce01 <= OddMost && r.Switches == 0);
        var takesMost = spec.Name.StartsWith("transition", StringComparison.Ordinal) ? float.PositiveInfinity
            : spec.Name.StartsWith("snap", StringComparison.Ordinal) ? SnapTakesMost
            : MathF.Max(TakesMost, (spec.Turns + 1) * 2 / minutes);
        yield return (N($"holds do not churn or pump ({r.Takes / minutes:F1} takes a minute, {r.ShortHolds} holds under 1 s, {r.Dips} dips below half)"), r.Takes / minutes <= takesMost && r.ShortHolds <= ShortMost && r.Dips <= Math.Max(DipsMost, spec.Turns));
        if (spec.Steady)
            yield return (N($"walking hand in hand holds ({r.Held01:F1} of {r.Seconds:F0} s)"), r.Held01 >= HeldLeast * r.Seconds);
        if (spec.LetGosMost < int.MaxValue)
            yield return (N($"steering keeps hold ({r.LetGos} let-go notes, {spec.LetGosMost} allowed; {r.Sags} sags of a firm hold, {spec.SagsMost} allowed; held firmly {r.Held01:F1} of {r.Seconds:F0} s, {spec.HeldShare * r.Seconds:F1} needed)"),
                r.LetGos <= spec.LetGosMost && r.Sags <= spec.SagsMost && r.Held01 >= spec.HeldShare * r.Seconds);
        yield return (N($"elbows bend the right way and no further than an elbow does ({w.WrongFrames} wrong, {w.Folded} folded, hinge {w.Hinge:F0}, flex {w.Flex:F0}; {r.Bent130} frames past 130)"), w.WrongFrames == 0 && w.Folded == 0 && r.Bent130 * at60 <= Bent130Most);
        // From a pose held standing (not walking) the shoulder may go as far as any hold's (LinkEngine.UpperBackMost).
        var transition = spec.Name.StartsWith("transition", StringComparison.Ordinal);
        yield return (N($"shoulder: upper arm {w.Behind:F0} degrees behind at most, {w.BehindFrames} frames past {ArmScan.BehindMost:F0}, {w.BehindNearFrames} past {ArmScan.BehindNear:F0}; rolled {w.UpperRoll:F0} at most, {w.RollFrames} frames past {ArmScan.RollMost:F0}; {w.BackFrames} frames with the wrist behind the back"),
            (transition ? w.Behind <= LinkEngine.UpperBackMost + LinkEngine.UpperBackOver + 1f : w.Behind <= BehindMost && w.BehindFrames * at60 <= BehindFramesMost)
            && w.RollFrames == 0 && w.BackFrames * at60 <= BackFramesMost);
        // How much a wrist's step changes from one frame to the next is judged as at 60 frames a second or fewer: at
        // more, a body changing pace at once in these made-up walks is a kink as sharp as a jump.
        var even = spec.Jitter == null;
        var joltMost = r.Fps <= 61f ? JoltMost : float.PositiveInfinity;
        yield return (N($"no jumps, letting go too (elbow {w.ElbowStepAll:F1}, wrist {w.WristStepAll:F1} mm a frame at {w.StepAllAt}; wrist jolt {w.WristJolt:F1} mm at {w.JoltAt}; {w.EndPop:F1} mm onto the animation as a hold ends; hinge {w.HingeStep:F1} degrees)"),
            (!even || (w.ElbowStepAll <= ElbowStepMost && w.WristStepAll <= WristStepMost && w.WristJolt <= joltMost && w.HingeStep <= HingeStepMost)) && w.EndPop <= EndPopMost);
        yield return (N($"held hands touch ({r.PalmApart * 100f:F1} cm palm to palm at most, {r.PalmFar} frames past 10, {r.OnForearm * 100f:F1} cm nearer the other's forearm)"),
            r.PalmFar * at60 <= PalmFarMost && r.OnForearm <= OnForearmMost);
    }
}
