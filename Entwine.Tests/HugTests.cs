using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Hugs: the first body stands at the origin facing +Z, the second 40 cm in front of it facing back.
/// </summary>
internal static class HugTests
{
    private const int Right = 0;
    private const int Left = 1;

    public static void Run(T t)
    {
        FaceToFace(t);
        TakesTwo(t);
        NotFromBehind(t);
        WalkingAway(t);
        Travels(t);
        NothingMeansNoHugs(t);
        SwitchedOffHands(t);
        FadesOut(t);
        EvenLean(t);
        NoElbowPop(t);
    }

    private static void NothingMeansNoHugs(T t)
    {
        var setup = CharacterSetup.CreateDefault("Someone");
        setup.Hugs = true;
        PartTemplates.Apply(setup, SetupPreset.Nothing);
        var ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(setup), out var sent, out _);
        t.Check("hug: 'Nothing' means no hugs either", !setup.Hugs && ok && !sent.Hugs);
    }

    private static void SwitchedOffHands(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f);
        var (world, a, _) = Scene(one, two);
        foreach (var hand in a.Setup.Hands!)
            hand.Enabled = false;
        var neck = one.WorldNow("j_kubi");
        world.Run(200);
        t.Check("hug: switched-off hands do not go round anybody, though the body still leans in",
            a.HugPartner != null && a.Hands.All(h => !h.Hugging && h.Weight == 0f) && one.WorldNow("j_kubi").Z - neck.Z > 0.01f);
    }

    private static void FadesOut(T t)
    {
        // Two who hug without their hands: when Entwine is switched off the lean fades instead of vanishing.
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f);
        var (world, a, b) = Scene(one, two);
        foreach (var hand in a.Setup.Hands!.Concat(b.Setup.Hands!))
            hand.Enabled = false;
        world.Run(200);
        world.Enabled = false;
        world.Frame();
        t.Check("hug: switching off, the engine keeps going until the hug has faded", world.Engine.HasWeight && a.HugWeight > 0f);
        world.Run(120);
        t.Check("hug: and then stops, with the bodies as the animation has them", !world.Engine.HasWeight && one.PoseIsUntouched(out _) && two.PoseIsUntouched(out _));
    }

    private static void EvenLean(T t)
    {
        // Further apart than usual, so neither lean is cut short by its limit: both lean the same.
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.36f), 180f);
        var (world, _, _) = Scene(one, two);
        var oneBefore = one.WorldNow("j_kubi");
        var twoBefore = two.WorldNow("j_kubi");
        world.Run(240);
        var oneLean = one.WorldNow("j_kubi").Z - oneBefore.Z;
        var twoLean = twoBefore.Z - two.WorldNow("j_kubi").Z;
        t.Check($"hug: both lean in the same, whichever comes first in the scene ({oneLean * 100f:F1} and {twoLean * 100f:F1} cm)",
            oneLean > 0.005f && MathF.Abs(oneLean - twoLean) < 0.1f * MathF.Max(oneLean, twoLean));
    }

    private static void NoElbowPop(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f);
        var (world, a, _) = Scene(one, two);
        // As the hug comes in, the elbow goes along with the hand reaching out and the body leaning in, and does
        // not swing over to its hug side on its own: a jump would be a frame where it moves far more than both.
        var elbow = one.WorldNow("j_ude_b_r");
        var wrist = one.WorldNow("j_te_r");
        var neck = one.WorldNow("j_kubi");
        var worst = 0f;
        for (var k = 0; k < 120; k++)
        {
            world.Frame();
            var (e, w, n) = (one.WorldNow("j_ude_b_r"), one.WorldNow("j_te_r"), one.WorldNow("j_kubi"));
            if (a.HugPartner != null && a.HugWeight < 0.3f)
                worst = MathF.Max(worst, Vector3.Distance(elbow, e) - 1.5f * MathF.Max(Vector3.Distance(wrist, w), Vector3.Distance(neck, n)));
            (elbow, wrist, neck) = (e, w, n);
        }

        t.Check($"hug: the elbow does not jump as the hug begins (at most {worst * 1000f:F1} mm a frame beyond the hand and the lean)", a.HugWeight > 0.9f && worst < 0.003f);
    }

    private static (World World, Member A, Member B) Scene(FakeCharacter one, FakeCharacter two, bool hugsA = true, bool hugsB = true)
    {
        var world = new World { HandsEnabled = true, PlainHands = true };
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        a.Setup.Hugs = hugsA;
        b.Setup.Hugs = hugsB;
        return (world, a, b);
    }

    private static void FaceToFace(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f);
        var (world, a, b) = Scene(one, two);
        var neckBefore = one.WorldNow("j_kubi");

        var frames = 0;
        while (frames < 120 && a.HugPartner == null)
        {
            world.Frame();
            frames++;
        }

        t.Check($"hug: two facing each other close begin to hug after a moment ({frames / 60f:F2} s)",
            ReferenceEquals(a.HugPartner, b) && ReferenceEquals(b.HugPartner, a) && frames >= (int)(LinkEngine.TakeAfter * 60f));

        world.Run(120);
        t.Check($"hug: and hug fully ({a.HugWeight:F2}, {b.HugWeight:F2})", a.HugWeight > 0.99f && b.HugWeight > 0.99f);
        t.Check("hug: and it says so", world.Notes.Any(n => n == "One hugs Two"));

        // One's arms go round Two's back: behind Two's spine, on the outside of Two's body.
        var right = a.Hands[Right];
        var left = a.Hands[Left];
        var spineZ = two.WorldNow("j_sebo_a").Z;
        t.Check($"hug: the hands are round the other's back ({(right.ShownGripWorld.Z - spineZ) * 100f:F1} and {(left.ShownGripWorld.Z - spineZ) * 100f:F1} cm behind the spine)",
            right.ShownGripWorld.Z > spineZ + 0.03f && left.ShownGripWorld.Z > spineZ + 0.03f);
        var elbows = (one.WorldNow("j_ude_b_r").X, one.WorldNow("j_ude_b_l").X);
        t.Check($"hug: with the elbows outside the other body (at {elbows.Item1 * 100f:F0} and {elbows.Item2 * 100f:F0} cm to the side)",
            elbows.Item1 < -0.13f && elbows.Item2 > 0.13f);

        // One pair of arms high, the other low.
        var oneHeight = (right.ShownGripWorld.Y + left.ShownGripWorld.Y) * 0.5f;
        var twoHeight = (b.Hands[Right].ShownGripWorld.Y + b.Hands[Left].ShownGripWorld.Y) * 0.5f;
        t.Check($"hug: one pair of arms goes high and the other low ({oneHeight * 100f:F0} and {twoHeight * 100f:F0} cm up)",
            MathF.Abs(oneHeight - twoHeight) > 0.08f && a.HugHigh != b.HugHigh);

        // The upper body leans in, and each head turns to its own right.
        var neckAfter = one.WorldNow("j_kubi");
        t.Check($"hug: the upper body leans in ({(neckAfter.Z - neckBefore.Z) * 100f:F1} cm forward at the neck)", neckAfter.Z - neckBefore.Z > 0.01f);
        var oneFace = one.WorldNow("j_f_face", 1) - one.WorldNow("j_kao", 1);
        var twoFace = two.WorldNow("j_f_face", 1) - two.WorldNow("j_kao", 1);
        t.Check($"hug: each head turns to its own right, so the faces pass each other ({oneFace.X * 100f:F1} and {twoFace.X * 100f:F1} cm)",
            oneFace.X < -0.01f && twoFace.X > 0.01f);
        t.Check("hug: holding and touching are left alone meanwhile", a.Hands.All(h => h.Partner == null && h.Spot == null));
    }

    private static void TakesTwo(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f);
        var (world, a, _) = Scene(one, two, hugsB: false);
        world.Run(150);
        t.Check("hug: it takes two: with hugs off on one side, nobody hugs", a.HugPartner == null && one.PoseIsUntouched(out _) && two.PoseIsUntouched(out _));
    }

    private static void NotFromBehind(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 0f);
        var (world, a, _) = Scene(one, two);
        world.Run(150);
        t.Check("hug: not with somebody facing away", a.HugPartner == null && one.PoseIsUntouched(out _));
    }

    private static void WalkingAway(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f);
        var (world, a, _) = Scene(one, two);
        world.Run(200);

        var fastest = 0f;
        var before = one.WorldNow("j_te_r");
        for (var k = 0; k < 60; k++)
        {
            two.Place(new Vector3(0f, 0f, 0.40f + 1.2f * k / 60f), 180f, 1f);
            world.Frame();
            var now = one.WorldNow("j_te_r");
            fastest = MathF.Max(fastest, Vector3.Distance(before, now));
            before = now;
        }

        world.Run(90);
        t.Check($"hug: stepping back ends it (the hand moves {fastest * 100f:F1} cm a frame at most)",
            a.HugPartner == null && one.PoseIsUntouched(out _) && fastest < 0.04f && world.Notes.Any(n => n.StartsWith("One lets go of the hug")));
    }

    private static void Travels(T t)
    {
        var setup = CharacterSetup.CreateDefault("Someone");
        setup.Hugs = true;
        setup.HugArms = HugArms.Low;
        var ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(setup, adult: false), out var sent, out _);
        t.Check("hug: whether someone hugs, and where their arms go, go to pairs with the setup", ok && sent.Hugs && sent.HugArms == HugArms.Low);
    }
}
