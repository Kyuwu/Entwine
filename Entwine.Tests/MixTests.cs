using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> Everything of touch switched on at once: hold hands, hug, kiss with eyes, from behind, side by side, rest a hand. What two do depends
/// only on how they stand, one thing leads into the next without a jump, and nothing is left behind afterwards. </summary>
internal static class MixTests
{
    public static void Run(T t)
    {
        EveryStance(t);
        OneIntoTheNext(t);
        LetGo(t);
        EyesOff(t);
        ThirdOne(t);
        WithAPlug(t);
        KissWithAPlug(t);
        FreeHands(t);
    }

    private static readonly string[] Watched = ["j_te_r", "j_te_l", "j_ude_b_r", "j_ude_b_l", "j_kao", "j_kubi", "j_sebo_b"];

    private static (World World, Member A, Member B) Scene(FakeCharacter one, FakeCharacter two, bool rest = true, bool parts = false)
    {
        var world = new World { HandsEnabled = true, PlainHands = true, Reactions = true };
        var (a, b) = (world.Add(one, "One"), world.Add(two, "Two"));
        a.IsLocal = true;
        foreach (var setup in new[] { a.Setup, b.Setup })
        {
            (setup.Hugs, setup.Kiss, setup.KissEyes, setup.HugBehind, setup.HugSide, setup.Holding) = (true, true, true, true, true, true);
            if (!parts)
                (setup.Plugs, setup.Sockets) = ([], []);
            foreach (var hand in setup.Hands!)
                (hand.Enabled, hand.Touch) = (true, rest);
        }

        Open.Remove(one);
        Open.Remove(two);
        world.BeforeStep = () =>
        {
            // The first frame, before anything has begun: the lids as the animation has them.
            if (!Open.ContainsKey(one))
                (_, _) = (Lid(one), Lid(two));
        };
        return (world, a, b);
    }

    /// <summary> How far the bones the holds move go in one frame at the most, in metres, in the body's own space: so a body that is moved does not count. </summary>
    private sealed class Steps(FakeCharacter body)
    {
        private readonly Vector3[] was = Watched.Select(name => body.Now(name).Pos).ToArray();
        private readonly float[] speed = new float[Watched.Length];
        public float Most, Jolt;
        public string At = string.Empty, JoltAt = string.Empty;

        public void Take(string when)
        {
            for (var k = 0; k < Watched.Length; k++)
            {
                var now = body.Now(Watched[k]).Pos;
                var step = Vector3.Distance(now, was[k]);
                if (step > Most)
                    (Most, At) = (step, $"{Watched[k]} {when}");

                // A jump shows as a jolt: suddenly faster or slower than a frame before. A hand that follows somebody walking is fast, and smooth.
                if (MathF.Abs(step - speed[k]) > Jolt)
                    (Jolt, JoltAt) = (MathF.Abs(step - speed[k]), $"{Watched[k]} {when}");
                (was[k], speed[k]) = (now, step);
            }
        }
    }

    private static bool Finite(FakeCharacter body) => Watched.All(name => body.Now(name).Pos is var p && float.IsFinite(p.X + p.Y + p.Z));

    /// <summary> No hand does two things at once. </summary>
    private static bool OneThingEach(Member member) => member.Hands.All(h => (h.Hugging ? 1 : 0) + (h.Partner != null ? 1 : 0) + (h.Spot != null ? 1 : 0) <= 1);

    /// <summary> How far the upper lid has come down from where the animation has it, in degrees: against the bone the lids hang on, so the head may move. </summary>
    private static float Lid(FakeCharacter body)
    {
        var now = Quaternion.Normalize(Quaternion.Conjugate(body.Now("j_f_mab_l", 1).Rot) * body.Now("j_f_mabup_01_l", 1).Rot);
        if (!Open.TryGetValue(body, out var open))
            Open[body] = open = now;
        return MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(open, now)), 0f, 1f)) * 2f * 57.29578f;
    }

    private static readonly Dictionary<FakeCharacter, Quaternion> Open = new();

    /// <summary> Moves a body from where it is to a place and a facing over some frames, as one that walks and turns does, and counts what happens on the way. </summary>
    private static void Walk(FakeCharacter body, ref (Vector3 At, float Yaw) from, Vector3 to, float yaw, int frames, Action frame)
    {
        for (var k = 1; k <= frames; k++)
        {
            var share = DeformMath.SmoothStep(0f, 1f, k / (float)frames);
            body.Place(Vector3.Lerp(from.At, to, share), from.Yaw + (yaw - from.Yaw) * share, 1f);
            frame();
        }

        from = (to, yaw);
    }

    /// <summary> One walks or runs off out of a hug and a kiss: what is left of them when they are let go of drops nothing, however far it has got. </summary>
    private static void LetGo(T t)
    {
        foreach (var (name, pace, jolts) in new[] { ("walks off", 0.033f, 0.02f), ("runs off", 0.1f, 0.03f) })
        {
            using var one = BenchBody.Make(Vector3.Zero, 0f);
            using var two = BenchBody.Make(new Vector3(0f, 0f, 0.34f), 180f);
            var (world, a, b) = Scene(one, two);
            world.Run(300);
            var began = a.KissWeight > 0.95f && a.HugWeight > 0.95f;
            var bones = new[] { "j_kao", "j_te_r", "j_te_l", "j_ude_b_r", "j_ude_b_l" };
            var bodies = new[] { one, two };
            var was = bodies.Select(body => bones.Select(bone => body.Now(bone).Pos).ToArray()).ToArray();
            var speed = new float[2, bones.Length];
            var (hugDrop, kissDrop, worst, far) = (-1f, -1f, 0f, 0f);
            for (var k = 1; k <= 300; k++)
            {
                var (hugged, kissing) = (a.HugPartner != null, a.KissPartner != null);
                var gone = pace * MathF.Min(k, 120) * MathF.Min(k, 120) / (MathF.Min(k, 120) + 20f);
                two.Place(new Vector3(0f, 0f, 0.34f + gone), 180f, 1f);
                world.Frame();
                var (arms, head) = (0f, 0f);
                for (var body = 0; body < 2; body++)
                {
                    for (var bone = 0; bone < bones.Length; bone++)
                    {
                        var now = bodies[body].Now(bones[bone]).Pos;
                        var step = Vector3.Distance(now, was[body][bone]);
                        var jolt = MathF.Abs(step - speed[body, bone]);
                        (was[body][bone], speed[body, bone]) = (now, step);
                        worst = MathF.Max(worst, jolt);

                        // A limb that comes to rest changes its pace and goes nowhere; one that drops does both.
                        jolt = MathF.Min(jolt, step);
                        if (bone == 0)
                            head = MathF.Max(head, jolt);
                        else
                            arms = MathF.Max(arms, jolt);
                    }
                }

                if (hugged && a.HugPartner == null)
                    (hugDrop, far) = (MathF.Max(arms, head), gone);
                if (kissing && a.KissPartner == null)
                    kissDrop = head;
            }

            var (sameOne, sameTwo) = (one.PoseIsUntouched(out _), two.PoseIsUntouched(out _));
            // What is left at the hug's end is an elbow coming to rest; a drop would be centimetres, and more the further off the other is.
            t.Check($"a hug and a kiss, the other {name}: letting go of the hug drops nothing ({hugDrop * 1000f:F1} mm, with the other {far:F1} m off by then), nor does letting go of the kiss ({kissDrop * 1000f:F1} mm at the head); "
                    + $"on the way nothing jolts ({worst * 1000f:F1} mm a frame at the most), and both end as the animation has them",
                began && hugDrop is >= 0f and < 0.006f && kissDrop is >= 0f and < 0.002f && worst < jolts && sameOne && sameTwo);
        }
    }

    private static void EveryStance(T t)
    {
        foreach (var (big, little) in new[] { (1f, 1f), (1.06f, 0.94f), (0.94f, 1.06f) })
        foreach (var (name, at, yaw, way) in new[]
                 {
                     ("face to face", new Vector3(0f, 0f, 0.34f), 180f, HugWay.Front),
                     ("one behind the other", new Vector3(0f, 0f, 0.30f), 0f, HugWay.Behind),
                     ("side by side", new Vector3(-0.40f, 0f, 0f), 0f, HugWay.Side),
                 })
        {
            using var one = BenchBody.Make(Vector3.Zero, 0f, big);
            using var two = BenchBody.Make(at, yaw, little);
            var (world, a, b) = Scene(one, two);
            world.Run(300);
            var (stepsOne, stepsTwo) = (new Steps(one), new Steps(two));
            var single = true;
            for (var k = 0; k < 90; k++)
            {
                world.Frame();
                stepsOne.Take(string.Empty);
                stepsTwo.Take(string.Empty);
                single &= OneThingEach(a) && OneThingEach(b);
            }

            var kisses = way == HugWay.Front;
            var kiss = kisses
                ? a.KissWeight > 0.95f && a.KissGap is >= 0f and < 0.03f && a.KissEyes > 0.99f && b.KissEyes > 0.99f
                : a.KissPartner == null && b.KissPartner == null && a.KissEyes == 0f && b.KissEyes == 0f && Lid(one) < 0.5f && Lid(two) < 0.5f && a.KissFace == 0f;
            var hands = (a.Hands.Count(h => h.Hugging), b.Hands.Count(h => h.Hugging));
            var wanted = way switch { HugWay.Front => (2, 2), HugWay.Behind => (2, 0), _ => (1, 1) };

            // In a kiss the heads sway a little, as they are meant to; the hands and the back hold still.
            var most = MathF.Max(stepsOne.Most, stepsTwo.Most);
            t.Check($"everything on, {big:F2} and {little:F2}, {name}: they hold each other that way ({a.HugWay}, {a.HugWeight:F2}; {hands.Item1} and {hands.Item2} arms round), "
                    + $"{(kisses ? $"kiss with their eyes shut (mouths {a.KissGap * 100f:F1} cm apart)" : $"do not kiss, eyes open (lids {Lid(one):F1} and {Lid(two):F1} degrees down, kiss {(a.KissPartner == null ? "none" : a.KissWeight.ToString("F2"))})")}, no hand does two things, and nothing shakes ({most * 1000f:F2} mm a frame at the most{(most > 0.001f ? ", " + (stepsOne.Most > stepsTwo.Most ? stepsOne.At : stepsTwo.At) : string.Empty)})",
                ReferenceEquals(a.HugPartner, b) && a.HugWay == way && b.HugWay == (way == HugWay.Behind ? HugWay.Held : way) && a.HugWeight > 0.95f && b.HugWeight > 0.95f
                && hands == wanted && kiss && single && most < (kisses ? 0.004f : 0.002f) && Finite(one) && Finite(two));
        }
    }

    private static void OneIntoTheNext(T t)
    {
        using var one = BenchBody.Make(Vector3.Zero, 0f);
        using var two = BenchBody.Make(new Vector3(0f, 0f, 0.34f), 180f);
        var (world, a, b) = Scene(one, two);
        var (stepsOne, stepsTwo) = (new Steps(one), new Steps(two));
        var seen = new List<string>();
        var single = true;

        void Frame(string what)
        {
            world.Frame();
            stepsOne.Take(what);
            stepsTwo.Take(what);
            single &= OneThingEach(a) && OneThingEach(b);
        }

        void Go(string what, int frames)
        {
            for (var k = 0; k < frames; k++)
                Frame(what);
            seen.Add($"{what}: {(a.HugPartner == null ? "nothing" : a.HugWay.ToString())} {a.HugWeight:F2}, kiss {a.KissWeight:F2}, eyes {a.KissEyes:F2}");
        }

        var where = (At: new Vector3(0f, 0f, 0.34f), Yaw: 180f);
        Go("face to face", 300);
        var first = a.HugWay == HugWay.Front && a.HugWeight > 0.95f && a.KissWeight > 0.95f && a.KissEyes > 0.99f;

        // The one in front turns its back, in a second: the kiss ends, the eyes open, and the one behind takes it in its arms.
        Walk(two, ref where, new Vector3(0f, 0f, 0.30f), 0f, 60, () => Frame("turning round"));
        Go("turned round", 240);
        var second = a.HugWay == HugWay.Behind && b.HugWay == HugWay.Held && a.HugWeight > 0.95f && a.KissPartner == null && a.KissEyes == 0f && b.KissEyes == 0f && Lid(one) < 0.5f && Lid(two) < 0.5f
                     && b.Hands.All(h => !h.Hugging);

        // It steps round to stand beside the other: one arm each.
        Walk(two, ref where, new Vector3(-0.40f, 0f, 0f), 0f, 60, () => Frame("stepping beside"));
        Go("stepped beside", 240);
        var third = a.HugWay == HugWay.Side && a.HugWeight > 0.95f && a.Hands.Count(h => h.Hugging) == 1 && b.Hands.Count(h => h.Hugging) == 1;

        // And comes round to face it again: a hug and a kiss as at first.
        Walk(two, ref where, new Vector3(0f, 0f, 0.34f), 180f, 90, () => Frame("coming round"));
        Go("face to face again", 300);
        var fourth = a.HugWay == HugWay.Front && a.HugWeight > 0.95f && a.KissWeight > 0.95f && a.KissEyes > 0.99f && a.Hands.Count(h => h.Hugging) == 2;

        Walk(two, ref where, new Vector3(0f, 0f, 3f), 180f, 120, () => Frame("walking off"));
        Go("walked off", 180);
        var (sameOne, sameTwo) = (one.PoseIsUntouched(out var left), two.PoseIsUntouched(out var leftTwo));
        var clean = a.HugPartner == null && a.KissPartner == null && a.KissEyes == 0f && sameOne && sameTwo;

        var most = MathF.Max(stepsOne.Most, stepsTwo.Most);
        var (jolt, joltAt) = stepsOne.Jolt > stepsTwo.Jolt ? (stepsOne.Jolt, "One's " + stepsOne.JoltAt) : (stepsTwo.Jolt, "Two's " + stepsTwo.JoltAt);
        t.Check($"everything on, one thing into the next ({string.Join("; ", seen)}): each comes as the two stand for it ({first}, {second}, {third}, {fourth})", first && second && third && fourth);
        t.Check($"everything on, one thing into the next: no hand does two things on the way, and nothing jumps (the fastest anything goes is {most * 100f:F1} cm a frame, {(stepsOne.Most > stepsTwo.Most ? stepsOne.At : stepsTwo.At)}; "
                + $"its speed changes by {jolt * 1000f:F1} mm a frame at the most from one frame to the next, {joltAt})",
            single && most < 0.06f && jolt < 0.02f);
        t.Check($"everything on, one thing into the next: walked off, both are as the animation has them again{(clean ? string.Empty : $" ({left}; {leftTwo})")}", clean);
    }

    private static void EyesOff(T t)
    {
        using var one = BenchBody.Make(Vector3.Zero, 0f);
        using var two = BenchBody.Make(new Vector3(0f, 0f, 0.34f), 180f);
        var (world, a, b) = Scene(one, two);
        a.Setup.KissEyes = false;
        world.Run(300);
        t.Check($"everything on but 'My eyes close' for one: it kisses with its eyes open ({Lid(one):F1} degrees), the other with them shut ({Lid(two):F1} degrees), lips out for both ({a.KissFace:F2}, {b.KissFace:F2})",
            a.KissWeight > 0.95f && Lid(one) < 0.5f && Lid(two) > 15f && a.KissFace > 0.9f && b.KissFace > 0.9f);
    }

    private static void ThirdOne(T t)
    {
        // Two hold each other; a third stands beside the one behind, with everything on too: it waits, and is taken up once the other has gone.
        using var one = BenchBody.Make(Vector3.Zero, 0f);
        using var two = BenchBody.Make(new Vector3(0f, 0f, 0.30f), 0f);
        using var three = BenchBody.Make(new Vector3(0.40f, 0f, 0f), 0f);
        var (world, a, b) = Scene(one, two, rest: false);
        var c = world.Add(three, "Three");
        (c.Setup.Hugs, c.Setup.Kiss, c.Setup.HugBehind, c.Setup.HugSide, c.Setup.Holding) = (true, true, true, true, false);
        (a.Setup.Holding, b.Setup.Holding) = (false, false);
        (c.Setup.Plugs, c.Setup.Sockets) = ([], []);
        foreach (var hand in c.Setup.Hands!)
            hand.Touch = false;

        world.Run(240);
        var waits = ReferenceEquals(a.HugPartner, b) && a.HugWay == HugWay.Behind && c.HugPartner == null && three.PoseIsUntouched(out _);
        two.Place(new Vector3(0f, 0f, 3f), 0f, 1f);
        world.Run(300);
        t.Check($"everything on, three of them: the third is left alone while the two hold each other, and gets an arm round once the other has gone ({(a.HugPartner == null ? "nothing" : a.HugWay.ToString())}, {a.HugWeight:F2})",
            waits && ReferenceEquals(a.HugPartner, c) && a.HugWay == HugWay.Side && a.HugWeight > 0.95f && two.PoseIsUntouched(out _));
    }

    /// <summary> A hug and a kiss with a plug in and the face that goes with it: the eyelids are written by one thing at a time, and do not flutter. </summary>
    private static void KissWithAPlug(T t)
    {
        foreach (var gap in new[] { 0.10f, 0.06f })
        {
            using var one = EnteringTests.PlugBodyWithFace(Vector3.Zero, 0f, arms: true);
            using var two = EnteringTests.RueBody(EnteringTests.At(0.30f), 180f);
            var (world, a, b) = Scene(one, two, parts: true);
            b.Setup.Expression = "bliss";
            for (var k = 1; k <= 90; k++)
            {
                two.Place(EnteringTests.At(0.30f + (gap - 0.30f) * DeformMath.SmoothStep(0f, 1f, k / 90f)), 180f, 1f);
                world.Frame();
            }

            world.Run(300);
            var linked = a.Plugs.Count(Together.IsLinked);
            var (lidOne, lidTwo) = (Lid(one), Lid(two));
            var (flutter, low, high, face) = (0f, float.MaxValue, 0f, b.React.Face);
            var steps = new Steps(two);

            // Still at first, then with the one in front moving on the plug: the face for it comes and goes, the lids stay with the kiss.
            for (var k = 0; k < 480; k++)
            {
                if (k >= 180)
                    two.Place(EnteringTests.At(gap - 0.015f * (1f - MathF.Cos(2f * MathF.PI * 1.5f * (k - 180) / 60f))), 180f, 1f);
                world.Frame();
                if (k < 180)
                    steps.Take(string.Empty);
                var (nowOne, nowTwo) = (Lid(one), Lid(two));
                flutter = MathF.Max(flutter, MathF.Max(MathF.Abs(nowOne - lidOne), MathF.Abs(nowTwo - lidTwo)));
                (low, high) = (MathF.Min(low, MathF.Min(nowOne, nowTwo)), MathF.Max(high, MathF.Max(nowOne, nowTwo)));
                (lidOne, lidTwo) = (nowOne, nowTwo);
            }

            t.Check($"a hug and a kiss with {linked} plug in, {gap * 100f:F0} cm from its base (hug {a.HugWeight:F2}, kiss {a.KissWeight:F2}, eyes {a.KissEyes:F2} and {b.KissEyes:F2}, the face for it {face:F2}, {b.React.Face:F2} moving): "
                    + $"both keep their eyes shut, still and moving (the lids stay between {low:F1} and {high:F1} degrees down and turn {flutter:F2} degrees a frame at the most); standing still nothing shakes ({steps.Most * 1000f:F2} mm a frame), no hand does two things",
                linked == 1 && face > 0.5f && low > 30f * LinkEngine.KissEyesShare && flutter < 1.5f && float.IsFinite(high) && steps.Most < 0.004f && OneThingEach(a) && OneThingEach(b) && Finite(one) && Finite(two));
        }
    }

    private static void WithAPlug(T t)
    {
        // From behind with a plug that has a socket before it: the two go on together, the arms round and the plug in.
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.30f), 0f);
        var world = new World { HandsEnabled = true, PlainHands = true };
        var (a, b) = (world.Add(one, "One"), world.Add(two, "Two"));
        (a.Setup.HugBehind, b.Setup.HugBehind, a.Setup.Hugs, b.Setup.Hugs) = (true, true, true, true);
        world.Run(300);
        var plug = a.Plugs.FirstOrDefault();
        var linked = plug != null && Together.IsLinked(plug);
        var steps = new Steps(one);
        for (var k = 0; k < 60; k++)
        {
            world.Frame();
            steps.Take(string.Empty);
        }

        t.Check($"from behind with a plug: the arms go round ({a.HugWay}, {a.HugWeight:F2}, {a.Hands.Count(h => h.Hugging)} hands) while the plug is {(linked ? "in" : "not in")}, steady ({steps.Most * 1000f:F2} mm a frame)",
            a.HugWay == HugWay.Behind && a.HugWeight > 0.95f && a.Hands.Count(h => h.Hugging) == 2 && linked && steps.Most < 0.002f);
    }

    private static void FreeHands(T t)
    {
        // The one held from behind keeps its hands: with holding on, a third who stands before it can take them.
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.30f), 0f);
        using var three = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.95f), 180f);
        var world = new World { HandsEnabled = true, PlainHands = true };
        var (a, b, c) = (world.Add(one, "One"), world.Add(two, "Two"), world.Add(three, "Three"));
        foreach (var setup in new[] { a.Setup, b.Setup, c.Setup })
        {
            (setup.Plugs, setup.Sockets, setup.Hugs, setup.Holding) = ([], [], false, true);
            foreach (var hand in setup.Hands!)
                (hand.Touch, hand.GrabDistance) = (false, 0.6f);
        }

        (a.Setup.HugBehind, b.Setup.HugBehind) = (true, true);
        world.Run(300);
        var held = b.Hands.Count(h => h.Partner != null && ReferenceEquals(h.Partner.Owner, c));
        t.Check($"from behind: the one held keeps its hands for others ({held} of them hold the third one's), while the arms stay round it ({a.HugWeight:F2}, {a.Hands.Count(h => h.Hugging)} hands)",
            a.HugWay == HugWay.Behind && a.HugWeight > 0.95f && a.Hands.Count(h => h.Hugging) == 2 && held >= 1 && a.Hands.All(h => h.Partner == null));
    }
}
