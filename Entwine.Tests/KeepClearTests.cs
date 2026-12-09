using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Three in a small ring: hands that have not taken hold can sit inside each other, or inside a pair that has. Hands
/// that hold nothing keep clear of other bodies' hands (LinkEngine.KeepClear): two hands the
/// animation has in the same place go apart until there is a few centimetres of air between them, smoothly, and come
/// back as the other goes away; hands that are not near anybody are not touched at all.
/// </summary>
internal static class KeepClearTests
{
    /// <summary> What two hands hanging in the same place did. Metres. </summary>
    internal sealed class Seen
    {
        /// <summary> The least air between the two hands' skins over the first frame, after a second, and at the end (below zero: inside each other). </summary>
        public float GapFirst, GapAfter, GapEnd;

        /// <summary> The furthest either wrist moved in one frame beyond what its animation moved it. </summary>
        public float Step;

        /// <summary> How far each wrist ended from where the animation has it. </summary>
        public float MovedA, MovedB;
        public bool UntouchedA, UntouchedB, Finite = true;
        public int Takes;
    }

    /// <summary>
    /// Two bodies face to face, hands in front by the belly, the second stood so that its left hand is in the same place
    /// as the first one's right. Their hands do not hold (grab distance nothing). <paramref name="away"/>: from this many
    /// seconds on the second body steps back out of the way.
    /// </summary>
    internal static Seen Play(float fps, float seconds, bool holdingA = true, bool handsOn = true, float back = 0f, float away = float.MaxValue)
    {
        using var one = FakeCharacter.WithSockets(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.45f), 180f);
        var world = new World { HandsEnabled = handsOn };
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        a.Setup.Hugs = b.Setup.Hugs = false;
        a.Setup.Holding = holdingA;
        foreach (var hand in a.Setup.Hands!.Concat(b.Setup.Hands!))
        {
            hand.Touch = false;
            hand.GrabDistance = 0f;
        }

        var arms = new[] { new ArmMover(one, "r"), new ArmMover(one, "l"), new ArmMover(two, "r"), new ArmMover(two, "l") };
        void Pose(float s)
        {
            for (var k = 0; k < arms.Length; k++)
                arms[k].Pose(20f + 2f * MathF.Sin(s * 1.3f + k), -12f + 1.5f * MathF.Sin(s * 0.9f + k), 55f + 3f * MathF.Sin(s * 1.1f + k), 0f, 0f);
        }

        // Where the second body has to stand for its left hand to be where the first one's right hand is.
        Pose(0f);
        one.ResetPose();
        two.ResetPose();
        Vector3 Middle(FakeCharacter body, string side) => body.World((body.Rest($"j_te_{side}").Pos + body.Rest($"j_naka_a_{side}").Pos) * 0.5f);
        var at = new Vector3(0f, 0f, 0.45f) + Middle(one, "r") - Middle(two, "l") + new Vector3(0.01f, 0f, back);
        two.Place(at, 180f, 1f);

        var seen = new Seen();
        var frames = (int)(seconds * fps);
        var (lastA, lastB) = (Vector3.Zero, Vector3.Zero);
        var (restA, restB) = (Vector3.Zero, Vector3.Zero);
        for (var k = 0; k < frames; k++)
        {
            var s = k / fps;
            Pose(s);
            var gone = DeformMath.SmoothStep(away, away + 1f, s);
            two.Place(at + new Vector3(0f, 0f, 0.6f * gone), 180f, 1f);
            world.Frame(1f / fps);

            var (nowA, nowB) = (one.WorldNow("j_te_r"), two.WorldNow("j_te_l"));
            var (animA, animB) = (one.World(one.Rest("j_te_r").Pos), two.World(two.Rest("j_te_l").Pos));
            seen.Finite &= float.IsFinite(nowA.X + nowA.Y + nowA.Z + nowB.X + nowB.Y + nowB.Z);
            if (k > 0)
                seen.Step = MathF.Max(seen.Step, MathF.Max(Vector3.Distance(nowA - animA, lastA - restA), Vector3.Distance(nowB - animB, lastB - restB)));
            (lastA, lastB, restA, restB) = (nowA, nowB, animA, animB);

            var gap = CircleTests.Gap(new HandBody(one, "r"), new HandBody(two, "l"));
            if (k == 0)
                seen.GapFirst = gap;
            if (k == (int)fps)
                seen.GapAfter = gap;
            seen.GapEnd = gap;
            (seen.MovedA, seen.MovedB) = (Vector3.Distance(nowA, animA), Vector3.Distance(nowB, animB));
        }

        seen.UntouchedA = one.PoseIsUntouched(out _);
        seen.UntouchedB = two.PoseIsUntouched(out _);
        seen.Takes = world.Notes.Count(n => n.Contains(" takes ", StringComparison.Ordinal));
        return seen;
    }

    private static string N(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    public static void Run(T t)
    {
        foreach (var fps in new[] { 30f, 60f, 144f })
        {
            var seen = Play(fps, 4f);
            t.Check(N($"keep clear at {fps:F0}: two free hands in the same place go apart ({seen.GapFirst * 100f:F1} cm of air between them at first, {seen.GapAfter * 100f:F1} after a second, {seen.GapEnd * 100f:F1} at the end; at least 3)"),
                seen.Finite && seen.Takes == 0 && seen.GapFirst < 0.015f && seen.GapAfter >= 0.03f && seen.GapEnd >= 0.03f);

            // No faster than a hand drifts: 2 cm a frame at 60 frames a second at the very most, less at higher rates.
            var most = 0.02f * 60f / MathF.Max(fps, 60f);
            t.Check(N($"keep clear at {fps:F0}: smoothly ({seen.Step * 1000f:F1} mm in a frame at most beyond the animation's own, {most * 1000f:F1} allowed)"), seen.Step <= most);
            t.Check(N($"keep clear at {fps:F0}: each goes its share of the way ({seen.MovedA * 100f:F1} and {seen.MovedB * 100f:F1} cm from the animation)"),
                seen.MovedA > 0.01f && seen.MovedB > 0.01f && MathF.Abs(seen.MovedA - seen.MovedB) < 0.03f);
        }

        var back = Play(60f, 6f, away: 2f);
        t.Check(N($"keep clear: as the other steps away the hand goes back to where the animation has it ({back.MovedA * 1000f:F2} mm from it, the pose untouched again; {back.Step * 1000f:F1} mm in a frame at most)"),
            back.UntouchedA && back.UntouchedB && back.MovedA < 1e-4f && back.Step <= 0.02f);

        var far = Play(60f, 2f, back: 0.6f);
        t.Check(N($"keep clear: hands well apart are not touched ({far.GapEnd * 100f:F1} cm of air)"), far.UntouchedA && far.UntouchedB && far.GapEnd > 0.045f);

        var off = Play(60f, 2f, handsOn: false);
        t.Check("keep clear: with hands switched off nothing moves", off.UntouchedA && off.UntouchedB);

        var one = Play(60f, 3f, holdingA: false);
        t.Check("keep clear: with holding hands switched off for one of the two, nothing of hands goes on between them: neither moves", one.UntouchedA && one.UntouchedB);

        // Two face to face and a third at the side (CircleTests.Triangles), the scenes with every hand free and those
        // where two turn to the middle: hands that do not hold each other, closer than 3 cm, all told (all 56 scenes:
        // groupchecks overlap). What is left is mostly two hands that hold each other at under half strength, which
        // counts as not holding here, and hands of two pairs that hold beside each other.
        var tri = CircleTests.Triangles().Where(r => r.Name.EndsWith("all free", StringComparison.Ordinal) || r.Name.EndsWith("turns to the middle", StringComparison.Ordinal)).Select(r => CircleTests.Play(r)).ToList();
        var all = tri.Sum(o => o.OverlapSeconds);
        var worst = tri.MaxBy(o => o.OverlapSeconds)!;
        var free = tri.Sum(o => o.OverlapWhy.GetValueOrDefault("both free"));
        t.Check(N($"keep clear: the triangle, {tri.Count} scenes: hands that do not hold each other are closer than 3 cm for {all:F0} pair-seconds in all (at most 50), {worst.OverlapSeconds:F1} in the worst (at most 15: {worst.Name}); {free:F0} of them both free"),
            all <= 50f && worst.OverlapSeconds <= 15f);

        // Two holds beside each other (LinkEngine.ClearHolds). Three as in the triangle with their hands in front,
        // 50 cm apart: with the pairs chosen together they close the ring, and two of the three holds would lie in the
        // same place, four hands in a clump (86 pair-seconds closer than 3 cm in the 40 s, 41 of them inside each
        // other). Each hold goes aside to its own side of the ring.
        var ring = CircleTests.Play(CircleTests.Triangles().First(r => r.Name == "tri d=0.50 front grab=wide all free"));
        t.Check(N($"keep clear: two holds beside each other do not sit in each other: a ring of three with hands in front (closed {ring.RingClosedShare * 100f:F0} % of the second half, {ring.Swaps} swaps) has hands of different holds closer than 3 cm for {ring.OverlapSeconds:F1} pair-seconds of {ring.Seconds:F0} s (at most 12), inside each other {ring.IntoSeconds:F1} (at most 4)"),
            ring.RingClosedShare > 0.5f && ring.Swaps == 0 && ring.OverlapSeconds <= 12f && ring.IntoSeconds <= 4f);

        NeverJumps(t);
        OutOfBodies(t);
        HoldsOutOfBodies(t);
        TakenFromWhereItWas(t);
    }

    // ---- small rings ----

    /// <summary> What a small ring did, all hands free to hold (grab distance 20 cm). Metres. </summary>
    internal sealed class RingSeen
    {
        /// <summary> One-frame moves of a wrist beyond what its animation moved it, more than 2 cm; and the furthest. </summary>
        public int Jumps;
        public float Jump;
        public string JumpAt = "";

        /// <summary> How much deeper a point of a hand that holds nothing, or whose hold shows nothing, went into another body's trunk than its animation had it, at the most. </summary>
        public float Deeper;
        public string DeeperAt = "";

        /// <summary> The furthest the first body's wrists moved in one frame beyond their animation, from <see cref="RingPlay"/>'s "from" on. </summary>
        public float StepFirst;

        /// <summary> The same as <see cref="Deeper"/> for a hand that holds another (more than half), and for how many hand-seconds one was more than 2 cm deeper. </summary>
        public float HeldDeeper, HeldDeepSeconds;
        public string HeldDeeperAt = "";
    }

    private static readonly string[] HandPoints = ["j_te", "j_naka_a", "iv_naka_c", "iv_hito_c", "j_ko_b"];

    private static float FromBar(Vector3 p, Vector3 a, Vector3 b)
    {
        var ab = b - a;
        var share = Math.Clamp(Vector3.Dot(p - a, ab) / MathF.Max(ab.LengthSquared(), 1e-12f), 0f, 1f);
        return Vector3.Distance(p, a + ab * share);
    }

    /// <summary>
    /// <paramref name="n"/> facing in round a ring <paramref name="radius"/> from its middle, swaying and stepping a
    /// little, hands in front by the belly or hanging. <paramref name="at"/>: called each frame before it is drawn, with
    /// the members and the time, to change setups.
    /// </summary>
    internal static RingSeen RingPlay(int n, float radius, bool front, float fps, float seconds, Action<IReadOnlyList<Member>, float>? at = null, float from = 0f, float grab = 0.2f)
    {
        string[] names = ["Aria", "Brio", "Lina", "Tali", "Fifth", "Sixth"];
        var world = new World { HandsEnabled = true };
        var bodies = new List<FakeCharacter>();
        var members = new List<Member>();
        var arms = new List<(int Body, string Side, ArmMover Arm)>();
        try
        {
            for (var k = 0; k < n; k++)
            {
                var body = FakeCharacter.WithSockets(new Vector3(0f, 0f, 5f + k), 0f);
                bodies.Add(body);
                var member = world.Add(body, names[k]);
                foreach (var hand in member.Setup.Hands!)
                    hand.GrabDistance = grab;
                members.Add(member);
                arms.Add((k, "r", new ArmMover(body, "r")));
                arms.Add((k, "l", new ArmMover(body, "l")));
            }

            var seen = new RingSeen();
            var last = new Dictionary<(int, string), Vector3>();
            var frames = (int)(seconds * fps);
            for (var f = 0; f < frames; f++)
            {
                var s = f / fps;
                for (var k = 0; k < n; k++)
                {
                    var angle = 360f * k / n + 2f * MathF.Sin(s * (0.37f + 0.11f * k) + k);
                    var r = radius + 0.03f * MathF.Sin(s * (0.9f + 0.23f * k) + 2f * k);
                    var rad = angle * MathF.PI / 180f;
                    bodies[k].Place(new Vector3(MathF.Sin(rad), 0f, MathF.Cos(rad)) * r, angle + 180f + 6f * MathF.Sin(s * (1.3f + 0.17f * k) + 0.7f * k), 1f);
                }

                foreach (var (k, side, arm) in arms)
                {
                    var phase = side == "r" ? 0f : MathF.PI;
                    var (raise, outward, bend) = front ? (20f, -12f, 55f) : (0f, 0f, 0f);
                    arm.Pose(raise + 3f * MathF.Sin(s * 1.3f + k + phase), outward + 2f + 2f * MathF.Sin(s * 0.9f + k), bend + 6f + 4f * MathF.Sin(s * 1.1f + 1f + k), 5f * MathF.Sin(s * 0.7f + k), 3f * MathF.Sin(s * 1.9f + k));
                }

                at?.Invoke(members, s);
                world.Frame(1f / fps);

                for (var k = 0; k < n; k++)
                {
                    foreach (var side in new[] { "r", "l" })
                    {
                        // How far the wrist is off its animation, and how much that changed in the frame.
                        var off = bodies[k].Now($"j_te_{side}").Pos - bodies[k].Rest($"j_te_{side}").Pos;
                        if (last.TryGetValue((k, side), out var was))
                        {
                            var jump = Vector3.Distance(off, was);
                            if (jump > 0.02f)
                                seen.Jumps++;
                            if (jump > seen.Jump)
                                (seen.Jump, seen.JumpAt) = (jump, N($"{names[k]} {side} at {s:F2} s"));
                            if (k == 0 && s >= from)
                                seen.StepFirst = MathF.Max(seen.StepFirst, jump);
                        }

                        last[(k, side)] = off;

                        // Point by point, how much deeper in another body's trunk than the animation has it: a free
                        // hand, or one whose hold shows nothing, and apart from those a hand that holds another.
                        var hand = members[k].Hands.FirstOrDefault(h => h.Setup.End == $"j_te_{side}");
                        if (hand == null || hand.Act != null || hand.Spot != null)
                            continue;
                        var held = hand.Partner != null && hand.Weight > 0.5f;
                        if (!held && hand.Weight > 0.05f)
                            continue;
                        var deepest = 0f;
                        for (var o = 0; o < n; o++)
                        {
                            if (o == k)
                                continue;
                            var other = bodies[o];
                            var (hips, neck) = (other.WorldNow("j_kosi"), other.WorldNow("j_kubi"));
                            var (hipsWas, neckWas) = (other.World(other.Rest("j_kosi").Pos), other.World(other.Rest("j_kubi").Pos));
                            foreach (var point in HandPoints)
                            {
                                var shown = ArmScan.TorsoRadius - FromBar(bodies[k].WorldNow($"{point}_{side}"), hips, neck);
                                var animated = ArmScan.TorsoRadius - FromBar(bodies[k].World(bodies[k].Rest($"{point}_{side}").Pos), hipsWas, neckWas);
                                if (!(shown > 0f))
                                    continue;
                                var deeper = shown - MathF.Max(animated, 0f);
                                deepest = MathF.Max(deepest, deeper);
                                var what = N($"{names[k]} {side} {point} in {names[o]} at {s:F2} s: {shown * 1000f:F0} mm in, {animated * 1000f:F0} as animated");
                                if (!held && deeper > seen.Deeper)
                                    (seen.Deeper, seen.DeeperAt) = (deeper, what);
                                if (held && deeper > seen.HeldDeeper)
                                    (seen.HeldDeeper, seen.HeldDeeperAt) = (deeper, what);
                            }
                        }

                        if (held && deepest > 0.02f)
                            seen.HeldDeepSeconds += 1f / fps;
                    }
                }
            }

            return seen;
        }
        finally
        {
            foreach (var body in bodies)
                body.Dispose();
        }
    }

    /// <summary>
    /// A hand kept clear while in a hold that shows nothing is not drawn where the animation has it and then all at
    /// once where keeping clear has taken it (up to 9 cm in one frame, as the hold lets go or comes back). A hand moves
    /// no more than 2 cm in a frame at 144 frames a second (2.9 m/s) beyond what its animation moves it.
    /// </summary>
    private static void NeverJumps(T t)
    {
        foreach (var (n, radius) in new[] { (3, 0.34f), (4, 0.42f) })
        {
            var seen = RingPlay(n, radius, front: true, fps: 144f, seconds: 30f);
            t.Check(N($"keep clear: a ring of {n} {radius * 100f:F0} cm across, hands in front: no hand jumps ({seen.Jumps} times more than 2 cm in a frame at 144 frames a second; {seen.Jump * 1000f:F1} mm at most, {seen.JumpAt})"),
                seen.Jumps == 0);
        }
    }

    /// <summary>
    /// Keeping clear by hands alone can push a free hand 5.5 cm further into a neighbour's chest than its animation has
    /// it, 1 cm from the spine line, in a ring of three 30 cm across. No point of such a hand goes more than 1.5 cm
    /// deeper into another body's trunk (a bar 12 cm round from hips to neck) than its animation has it: half a
    /// centimetre to get out of another hand, and what the bodies' own sway brings while it is aside.
    /// </summary>
    private static void OutOfBodies(T t)
    {
        foreach (var radius in new[] { 0.26f, 0.30f, 0.34f })
        {
            var seen = RingPlay(3, radius, front: true, fps: 60f, seconds: 20f);
            t.Check(N($"keep clear: a ring of three {radius * 100f:F0} cm across, hands in front: no hand kept clear goes into another body ({seen.Deeper * 1000f:F1} mm deeper than its animation at most, 15 allowed; {seen.DeeperAt})"),
                seen.Deeper <= 0.015f);
        }
    }

    /// <summary>
    /// Two holds beside each other go aside (LinkEngine.ClearHolds), minding bodies. In rings of five and six with the
    /// hands in front every pair holds straight across, and a hold going 5 cm aside toward the one standing between the
    /// two, blind to bodies, puts held hands 58 mm deeper in her chest than the animation has them, for 32 hand-seconds
    /// more than 2 cm deeper in a ring of five 40 cm across (15 mm and none without going aside). No held hand goes
    /// more than 2.5 cm deeper into another body's trunk than its animation has it, and hardly ever more than 2.
    /// </summary>
    private static void HoldsOutOfBodies(T t)
    {
        foreach (var (n, radius) in new[] { (5, 0.40f), (6, 0.45f) })
        {
            foreach (var grab in new[] { 0.2f, 0.3f })
            {
                var seen = RingPlay(n, radius, front: true, fps: 60f, seconds: 30f, grab: grab);
                t.Check(N($"keep clear: a ring of {n} {radius * 100f:F0} cm across, hands in front, grab {grab:F1}: holds kept apart do not go into bodies ({seen.HeldDeeper * 1000f:F1} mm deeper than the animation at most, 25 allowed; {seen.HeldDeepSeconds:F1} hand-seconds more than 20 mm, 1 allowed; {seen.HeldDeeperAt})"),
                    seen.HeldDeeper <= 0.025f && seen.HeldDeepSeconds <= 1f);
            }
        }
    }

    /// <summary>
    /// A hand kept clear and then taken by a touch or a place it is put on does not jump back by what keeping clear has
    /// moved it in one frame (that would be 22.6 mm at 30, 60 and 144 frames a second alike). It goes on from where it
    /// was: at 144 frames a second no further in a frame than the touch or the place itself takes it.
    /// </summary>
    private static void TakenFromWhereItWas(T t)
    {
        foreach (var what in new[] { "touch", "pin" })
        {
            var seen = RingPlay(3, 0.30f, front: true, fps: 144f, seconds: 12f, (members, s) =>
            {
                if (s < 0.01f)
                {
                    PartTemplates.Set(members[1].Setup, PartTemplates.Shoulders, true);
                    PartTemplates.Set(members[1].Setup, PartTemplates.Waist, true);
                    foreach (var hand in members[0].Setup.Hands!)
                        hand.TouchDistance = 0.7f;
                }

                if (s < 8f)
                    return;
                foreach (var hand in members[0].Setup.Hands!)
                {
                    if (what == "pin" && hand.PinTo.Length == 0)
                        (hand.PinTo, hand.PinSpot) = ("Brio", hand.End == "j_te_r" ? "Left shoulder" : "Right shoulder");
                    if (what == "touch")
                        hand.Touch = true;
                }
            }, from: 8f);

            // Jumping back would be 22.7 mm for a touch, 27.6 for a placed hand (it reaches 15 by itself at this rate).
            var most = what == "touch" ? 0.006f : 0.018f;
            t.Check(N($"keep clear: a hand kept clear and then given a {what} goes there from where it was ({seen.StepFirst * 1000f:F1} mm in a frame at most at 144 frames a second, {most * 1000f:F0} allowed)"),
                seen.StepFirst <= most);
        }
    }
}
