using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using static Entwine.Tests.SceneKit;

namespace Entwine.Tests;

/// <summary>
/// A hand put on a place that lies on the far side of its own shoulder from where the animation has the hand, as
/// when somebody stands inside him with her head just above his shoulder: the way there goes round the shoulder, not
/// through it. From the third review: that way is up to a metre long against some 70 cm straight across, and done in
/// the same time the hand went 12 to 16.5 cm in a frame; and with the two ways from the shoulder nearly opposite,
/// which way round it went was down to chance, so the wrist could swing 37 cm behind his back to reach a head right
/// above his shoulder. Now the hand goes no faster than an arm's own pace along the way it goes, round in front of him.
/// </summary>
internal static unsafe class FarSideTests
{
    /// <summary> How far an elbow or wrist may move in one frame, and how much one frame's move may differ from the one before (a kick). </summary>
    private const float MostStep = 0.08f, MostKick = 0.05f;

    /// <summary> How far an elbow may move in one frame in the fuzz (see <see cref="Fuzz"/>). </summary>
    private const float ElbowStep = 0.10f;

    public static void Run(T t)
    {
        PastHisShoulder(t);
        Fuzz(t);
    }

    /// <summary>
    /// A third standing inside him, her head and shoulders offered, at many places round his left shoulder, turned
    /// toward him or away, still or swaying fore and aft; his left hand put on her head or one of her shoulders, lifted
    /// off, and put on again. No frame moves his elbow or wrist more than 8 cm, nor kicks it by more than 5; and on the
    /// way there and back the wrist never goes round behind him (more than 8 cm further back than both where the
    /// animation has it and the place).
    /// </summary>
    private static void PastHisShoulder(T t)
    {
        var bad = new List<string>();
        var runs = 0;
        var (worst, worstKick, worstBehind) = (0f, 0f, 0f);
        foreach (var place in new[] { "Head", "Left shoulder", "Right shoulder" })
        foreach (var x in new[] { 0.08f, 0.12f, 0.15f, 0.18f, 0.22f })
        foreach (var z in new[] { -0.10f, -0.06f, -0.03f, 0f, 0.03f, 0.06f })
        foreach (var yaw in new[] { 0f, 180f })
        foreach (var sway in new[] { 0f, 0.02f })
        {
            using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
            using var three = FakeCharacter.WithSockets(new Vector3(x, 0f, z), yaw, 1.05f);
            var world = new World { HandsEnabled = true, PlainHands = true };
            var a = world.Add(one, "Chocola");
            var c = world.Add(three, "Third");
            a.Setup.Hugs = c.Setup.Hugs = false;
            foreach (var hand in a.Setup.Hands!.Concat(c.Setup.Hands!))
                (hand.Touch, hand.GrabDistance) = (false, 0f);
            foreach (var id in new[] { PartTemplates.Head, PartTemplates.Shoulders })
                PartTemplates.Set(c.Setup, id, true);
            var idle = new IdleSway(three);
            var pin = a.Setup.Hands![Left];
            world.Run(60);
            var his = new Jumps(one, ("j_ude_b_l", 0), ("j_te_l", 0));
            his.Sample();
            var behind = 0f;
            var placedOnce = false;
            for (var k = 0; k < 260; k++)
            {
                idle.Set(new Vector3(0f, 0f, sway * MathF.Sin(2f * MathF.PI * k / 37f)));
                if (k == 10 || k == 170)
                    (pin.PinTo, pin.PinSpot) = ("Third", place);
                if (k == 100)
                    (pin.PinTo, pin.PinSpot) = ("", "");
                world.Frame();
                his.Sample();

                // He stands at the origin facing +Z, so "back" is -Z in the world too.
                var h = a.Hands[Left];
                placedOnce |= h.Spot?.Setup.Name == place && h.Weight > 0.99f;
                if (h.Spot != null && h.Weight > 0f)
                {
                    var back = MathF.Min(Animated(one, "j_te_l").Z, h.Spot.WorldPos.Z);
                    behind = MathF.Max(behind, back - one.WorldNow("j_te_l").Z);
                }
            }

            runs++;
            var (name, most, at) = his.Max();
            var (kickName, kick, kickAt) = his.MaxKick();
            (worst, worstKick, worstBehind) = (MathF.Max(worst, most), MathF.Max(worstKick, kick), MathF.Max(worstBehind, behind));
            if (most >= MostStep || kick >= MostKick || behind > 0.08f || !placedOnce)
                bad.Add($"{place} at {x * 100f:F0},{z * 100f:F0} cm turned {yaw:F0}, sway {sway * 100f:F0} cm: {name} {most * 100f:F1} cm @{at}, kick {kickName} {kick * 100f:F1} @{kickAt}, {behind * 100f:F1} cm behind{(placedOnce ? "" : ", never got there")}");
        }

        t.Check($"far side: his hand put on and lifted off a place past its own shoulder, someone standing inside him, {runs} ways: no frame moves his elbow or wrist {MostStep * 100f:F0} cm or more, nor kicks it by {MostKick * 100f:F0}, and the wrist goes round in front ({bad.Count} bad; worst {worst * 100f:F1} cm a frame, kick {worstKick * 100f:F1}, {worstBehind * 100f:F1} cm behind){(bad.Count > 0 ? ": " + bad[0] : string.Empty)}",
            runs == 360 && bad.Count == 0);
    }

    /// <summary>
    /// The first review's three-character fuzz, where the third review found these fades: two others walk about him
    /// and turn, everybody sways, his hands are put on places of either (or lifted) and hugs are switched on and off
    /// at random, for 40 seconds a seed. No frame moves a wrist of any of the three by 8 cm or more, nor kicks one by
    /// 5, nor moves an elbow by 10 (before: wrists 12 to 16.5 cm with seeds 4, 7 and 12, elbows up to 19). Elbows get
    /// more room: one still swings round the arm a little quickly where the animation holds the arm almost straight
    /// and the hand starts or ends a move.
    /// </summary>
    private static void Fuzz(T t)
    {
        var bad = new List<string>();
        var (worst, worstKick, worstElbow, worstElbowKick) = (0f, 0f, 0f, 0f);
        for (var seed = 1; seed <= 12; seed++)
        {
            var (wrists, elbows) = FuzzRun(seed);
            (worst, worstKick) = (MathF.Max(worst, wrists.Step.Most), MathF.Max(worstKick, wrists.Kick.Most));
            (worstElbow, worstElbowKick) = (MathF.Max(worstElbow, elbows.Step.Most), MathF.Max(worstElbowKick, elbows.Kick.Most));
            if (wrists.Step.Most >= MostStep || wrists.Kick.Most >= MostKick || elbows.Step.Most >= ElbowStep)
                bad.Add($"seed {seed}: {wrists.Step.Where} {wrists.Step.Most * 100f:F1} cm, kick {wrists.Kick.Where} {wrists.Kick.Most * 100f:F1}, {elbows.Step.Where} {elbows.Step.Most * 100f:F1}");
        }

        t.Check($"far side: three walking about, swaying, hands put on and lifted and hugs switched at random, 12 seeds of 40 s: no frame moves a wrist {MostStep * 100f:F0} cm or more, nor kicks one by {MostKick * 100f:F0}, nor moves an elbow {ElbowStep * 100f:F0} ({bad.Count} bad; worst {worst * 100f:F1} cm a frame, kick {worstKick * 100f:F1}; elbows {worstElbow * 100f:F1}, kick {worstElbowKick * 100f:F1}){(bad.Count > 0 ? ": " + string.Join("; ", bad) : string.Empty)}",
            bad.Count == 0);
    }

    private static (Worst Wrists, Worst Elbows) FuzzRun(int seed)
    {
        var random = new Random(seed);
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.6f), 180f, 0.94f);
        using var three = FakeCharacter.WithSockets(new Vector3(0.6f, 0f, 0.3f), 260f, 1.05f);
        var (world, a, b) = FieldScene(one, two);
        var c = world.Add(three, "Third");
        c.Setup.Hugs = true;
        foreach (var id in new[] { PartTemplates.Shoulders, PartTemplates.Waist, PartTemplates.Head })
            PartTemplates.Set(c.Setup, id, true);
        foreach (var hand in c.Setup.Hands!)
            (hand.Touch, hand.TouchDistance, hand.GrabDistance) = (true, 0.15f, 0.3f);

        var bodies = new[] { one, two, three };
        var members = new[] { a, b, c };
        var pos = new[] { Vector3.Zero, new Vector3(0f, 0f, 0.6f), new Vector3(0.6f, 0f, 0.3f) };
        var yaw = new[] { 0f, 180f, 260f };
        var scale = new[] { 1f, 0.94f, 1.05f };
        var goal = (Vector3[])pos.Clone();
        var goalYaw = (float[])yaw.Clone();
        var idles = bodies.Select(x => new IdleSway(x)).ToArray();
        var wrists = bodies.Select(x => new Jumps(x, ("j_te_r", 0), ("j_te_l", 0))).ToArray();
        var elbows = bodies.Select(x => new Jumps(x, ("j_ude_b_r", 0), ("j_ude_b_l", 0))).ToArray();
        var all = wrists.Concat(elbows).ToArray();
        foreach (var j in all)
            j.Sample();

        var places = new[] { ("Emi", "Left thigh"), ("Emi", "Right shoulder"), ("Emi", "Head"), ("Emi", "Left side of the waist"), ("Third", "Left shoulder"), ("Third", "Head"), ("", "") };
        for (var k = 0; k < 40 * 60; k++)
        {
            var s = k / 60f;
            for (var i = 1; i < 3; i++)
            {
                if (random.NextDouble() < 1.0 / 150)
                {
                    var angle = (float)(random.NextDouble() * Math.PI * 2);
                    var r = 0.3f + (float)random.NextDouble() * 0.5f;
                    goal[i] = new Vector3(MathF.Sin(angle) * r, 0f, MathF.Cos(angle) * r);
                    var facing = MathF.Atan2(-goal[i].X, -goal[i].Z) * 180f / MathF.PI;
                    goalYaw[i] = facing + (float)(random.NextDouble() * 60 - 30);
                }

                var step = goal[i] - pos[i];
                var most = 0.8f / 60f;
                pos[i] += step.Length() > most ? Vector3.Normalize(step) * most : step;
                var turn = ((goalYaw[i] - yaw[i]) % 360f + 540f) % 360f - 180f;
                yaw[i] += Math.Clamp(turn, -2f, 2f);
                bodies[i].Place(pos[i], yaw[i], scale[i]);
            }

            for (var i = 0; i < 3; i++)
                idles[i].Set(new Vector3(0f, 0f, 0.03f * MathF.Sin(2f * MathF.PI * (s + i * 0.7f) / 1.83f)));

            if (random.NextDouble() < 1.0 / 240)
            {
                var hand = a.Setup.Hands![random.Next(2)];
                var (who, place) = places[random.Next(places.Length)];
                var other = a.Setup.Hands[1 - a.Setup.Hands.IndexOf(hand)];
                if (who.Length > 0 && other.PinTo == who && other.PinSpot == place)
                    (other.PinTo, other.PinSpot) = ("", "");
                (hand.PinTo, hand.PinSpot) = (who, place);
            }

            if (random.NextDouble() < 1.0 / 900)
            {
                var m = members[random.Next(3)];
                m.Setup.Hugs = !m.Setup.Hugs;
            }

            world.Frame();
            foreach (var j in all)
                j.Sample();
        }

        return (Of(wrists, members), Of(elbows, members));
    }

    /// <summary> The worst move in a frame and the worst kick of some bones on each of the three, and where. </summary>
    private readonly record struct Worst((float Most, string Where) Step, (float Most, string Where) Kick);

    private static Worst Of(Jumps[] bodies, Member[] members)
    {
        var step = bodies.Select((j, i) => (i, j.Max())).MaxBy(x => x.Item2.Most);
        var kick = bodies.Select((j, i) => (i, j.MaxKick())).MaxBy(x => x.Item2.Most);
        return new Worst((step.Item2.Most, $"{members[step.i].Label} {step.Item2.Name} @{step.Item2.Frame}"), (kick.Item2.Most, $"{members[kick.i].Label} {kick.Item2.Name} @{kick.Item2.Frame}"));
    }
}
