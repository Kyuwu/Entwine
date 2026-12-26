using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using static Entwine.Tests.SceneKit;

namespace Entwine.Tests;

/// <summary> Who may kiss, and from where: never a body that is kept out of it, big ones from where their chests touch, two who sit over their knees, nobody who lies, no mouth that has
/// something in it; and one who sits down or leaves takes nobody along. </summary>
internal static class KissPlaceTests
{
    public static void Run(T t)
    {
        NeverKeptOut(t);
        BecomesKeptOut(t);
        BigOnes(t);
        TwoSit(t);
        NotLying(t);
        MouthBusy(t);
        SitsDown(t);
        RunsOffBowed(t);
        LipsGoSoftly(t);
        SaysWhy(t);
        TurnedRound(t);
    }

    private static (World World, Member One, Member Two) Pair(FakeCharacter one, FakeCharacter two, bool hugs = false)
    {
        var (world, a, b) = FieldScene(one, two);
        foreach (var setup in new[] { a.Setup, b.Setup })
        {
            (setup.Kiss, setup.Hugs, setup.Holding) = (true, hugs, false);
            foreach (var hand in setup.Hands!)
                hand.Touch = false;
        }

        return (world, a, b);
    }

    private static float Bow(Member member) => member.Lean.X / DeformMath.RadiansPerDegree;

    /// <summary> A body that takes part in hands and hugs only does not kiss: not one like it, not a usual one, not in a hug, however near and whatever is switched on. </summary>
    private static void NeverKeptOut(T t)
    {
        foreach (var (first, second) in new[] { (true, true), (true, false), (false, true) })
        foreach (var hugs in new[] { false, true })
        {
            using var one = FakeCharacter.Soft(Vector3.Zero, 0f, first ? 0.6f : 1f);
            using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.3f), 180f, second ? 0.6f : 1f);
            var (world, a, b) = Pair(one, two, hugs);
            (a.NoAdult, b.NoAdult) = (first, second);
            var (most, shown) = (0f, 0f);
            for (var k = 0; k < 400; k++)
            {
                two.Place(new Vector3(0f, 0f, 0.42f - 0.2f * k / 400f), 180f, second ? 0.6f : 1f);
                world.Frame();
                most = MathF.Max(most, MathF.Max(a.KissWeight, b.KissWeight));
                shown = MathF.Max(shown, MathF.Max(a.KissFace + a.KissEyes, b.KissFace + b.KissEyes) + MathF.Abs(a.KissUp) + MathF.Abs(b.KissUp));
            }

            t.Check($"kiss, {(first && second ? "two bodies that are" : first ? "the first body is" : "the second body is")} kept out of it, everything switched on{(hugs ? ", in a hug" : string.Empty)}: there is never a kiss ({most:F2}, faces and legs {shown:F2})"
                    + (hugs && first == second ? $", and they hug as always ({a.HugWeight:F2})" : string.Empty),
                most == 0f && shown == 0f && a.KissPartner == null && b.KissPartner == null && a.KissWanted == null && (!hugs || first != second || a.HugWeight > 0.9f) && !LinkEngine.Kisses(first ? a : b));
        }
    }

    /// <summary> Somebody turns into such a body in the middle of a kiss: that ends in the same step, for both. </summary>
    private static void BecomesKeptOut(T t)
    {
        using var one = FakeCharacter.Soft(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.3f), 180f, 0.9f);
        var (world, a, b) = Pair(one, two);
        world.Run(240);
        var kissed = a.KissWeight;
        b.NoAdult = true;
        world.Frame();
        var (left, faces) = (MathF.Max(a.KissWeight, b.KissWeight), MathF.Max(a.KissFace + a.KissEyes, b.KissFace + b.KissEyes));
        world.Run(120);
        t.Check($"kiss, one of the two turns into a body that is kept out of it: they kissed ({kissed:F2}), and in the same step nothing is left of it ({left:F2}, faces {faces:F2}); both stand as the animation has them after",
            kissed > 0.97f && left == 0f && faces == 0f && a.KissPartner == null && b.KissPartner == null && a.Lean == Vector3.Zero && b.Lean == Vector3.Zero);
    }

    /// <summary> Two big ones cannot come as near as two of usual size: they kiss from where their chests touch. </summary>
    private static void BigOnes(T t)
    {
        foreach (var (size, apart) in new[] { (1.3f, 0.42f), (1.6f, 0.5f), (2f, 0.62f) })
        {
            using var one = FakeCharacter.Soft(Vector3.Zero, 0f, size);
            using var two = FakeCharacter.Soft(new Vector3(0f, 0f, apart), 180f, size);
            var (world, a, b) = Pair(one, two);
            world.Run(260);
            t.Check($"kiss, two of {size:F1} times the usual size stand {apart * 100f:F0} cm apart: they kiss ({a.KissWeight:F2}, {LinkEngine.MissWords(a.KissMissed)})", a.KissWeight > 0.97f && a.KissGap < 0.02f * size);
        }

        using var three = FakeCharacter.Soft(Vector3.Zero, 0f);
        using var four = FakeCharacter.Soft(new Vector3(0f, 0f, 0.47f), 180f);
        var (usual, c, _) = Pair(three, four);
        usual.Run(200);
        t.Check($"kiss, two of usual size stand 47 cm apart: no kiss ({c.KissWeight:F2}), they are to come nearer first ({LinkEngine.MissWords(c.KissMissed)})", c.KissWeight == 0f && c.KissMissed == KissMiss.Apart);
    }

    /// <summary> Two who sit across from each other have their knees between them, and kiss over those. </summary>
    private static void TwoSit(T t)
    {
        using var one = FeetTests.Body(Vector3.Zero, 0f, seated: true);
        using var two = FeetTests.Body(new Vector3(0f, 0f, 0.5f), 180f, seated: true);
        var (world, a, b) = Pair(one, two);
        world.Run(260);
        t.Check($"kiss, two sit across from each other, 50 cm apart: they lean over their knees and kiss ({a.KissWeight:F2}, bowed {Bow(a):F0} and {Bow(b):F0} degrees, legs moved {MathF.Max(MathF.Abs(a.KissUp), MathF.Abs(b.KissUp)) * 1000f:F1} mm)",
            a.KissWeight > 0.97f && a.KissGap < 0.02f && a.KissUp == 0f && b.KissUp == 0f);
    }

    /// <summary> Somebody lies on the ground with the other right above, or both lie: nobody bends for that, and the log says why. </summary>
    private static unsafe void NotLying(T t)
    {
        foreach (var both in new[] { false, true })
        {
            using var one = FakeCharacter.Soft(Vector3.Zero, 0f);
            using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.3f), 180f);
            var (world, a, b) = Pair(one, two);
            for (var k = 0; k < 200; k++)
            {
                // On its back, its chest at the other's feet; with both lying, face to face with the one below.
                var down = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2f);
                (two.Skel->Transform.Position, two.Skel->Transform.Rotation) = (new Vector3(0f, both ? 0.1f : 1f, 1.3f), down);
                if (both)
                    (one.Skel->Transform.Position, one.Skel->Transform.Rotation) = (new Vector3(0f, 0.4f, 1.3f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2f));
                world.Frame();
            }

            t.Check($"kiss, {(both ? "both lie, one over the other" : "one lies before the other")}: there is none ({a.KissWeight:F2}), and nobody bends ({Bow(a):F1} and {Bow(b):F1} degrees; {LinkEngine.MissWords(a.KissMissed)})",
                a.KissWeight == 0f && b.KissWeight == 0f && MathF.Abs(Bow(a)) < 0.01f && MathF.Abs(Bow(b)) < 0.01f);
        }
    }

    /// <summary> A hand is held on a mouth: no kiss begins, and one that is on ends, for as long as it is there; then the kiss comes. </summary>
    private static void MouthBusy(T t)
    {
        foreach (var first in new[] { true, false })
        {
            using var actor = StrokeTests.Actor(default, 0f);
            using var other = EnteringTests.GameFaceBody(new Vector3(0f, 0f, 0.33f), 180f);
            var world = new World { HandsEnabled = true, Reactions = true };
            world.Engine.AllowActs = world.Engine.AllowAdult = true;
            var (a, b) = (world.Add(actor, "Actor"), world.Add(other, "Body"));
            (a.IsLocal, b.Kin) = (true, Kin.Pair);
            foreach (var setup in new[] { a.Setup, b.Setup })
            {
                (setup.Kiss, setup.Hugs, setup.Holding, setup.Plugs) = (true, false, false, []);
                foreach (var hand in setup.Hands!)
                    hand.Touch = false;
            }

            PartTemplates.SetAllow(b.Setup, PartTemplates.Lips, Allow.Grab, true);
            world.Run(first ? 2 : 240);
            var before = a.KissWeight;
            var hold = StrokeTests.Ask(b, "Lips", ActKind.Hold);
            StrokeTests.HandOf(a, true).Asked = hold;
            var most = 0f;
            for (var k = 0; k < 300; k++)
            {
                hold.Quiet = 0f;
                world.Frame();
                if (k >= 150)
                    most = MathF.Max(most, a.KissWeight);
            }

            var held = StrokeTests.HandOf(a, true).Act is { Kind: ActKind.Hold, Phase: ActPhase.Held };
            StrokeTests.HandOf(a, true).Asked = null;
            world.Run(320);
            t.Check($"kiss, a hand is held on the other's lips {(first ? "first" : "in the middle of it")}: before {before:F2}, the hand {(held ? "stays there" : "does not stay")} and there is no kiss meanwhile ({most:F2}, {(first ? "none begins" : "it ends")}); let go of, they kiss ({a.KissWeight:F2})",
                (first ? before == 0f : before > 0.97f) && held && most == 0f && a.KissWeight > 0.97f);
        }
    }

    /// <summary> Everything of a body but its feet goes down, as it sits or lies down where it stands. </summary>
    private static void Lower(FakeCharacter body, float by)
    {
        foreach (var partial in body.Partials)
        {
            foreach (var bone in partial.Bones)
            {
                if (bone.Name != "n_root")
                    bone.Pos.Y -= by;
            }
        }
    }

    /// <summary> One of two who kiss sits down on the ground where it stands: the other does not dive after its mouth, and comes up again. </summary>
    private static void SitsDown(T t)
    {
        foreach (var pace in new[] { 1f / 60f, 1f / 30f })
        {
            using var one = FakeCharacter.Soft(Vector3.Zero, 0f);
            using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.32f), 180f);
            var (world, a, b) = Pair(one, two);
            world.Run(240);
            var (kissed, bow, deepest, late) = (a.KissWeight, Bow(a), Bow(a), 0f);
            for (var clock = 0f; clock < 3f; clock += pace)
            {
                if (clock < 1f)
                    Lower(two, 0.6f * pace);
                world.Frame(pace);
                deepest = MathF.Max(deepest, Bow(a));
                if (clock > 2f)
                    late = MathF.Max(late, Bow(a));
            }

            t.Check($"kiss, the other sits down on the ground out of it ({1f / pace:F0} frames a second): the one who stands was bowed {bow:F0} degrees, goes to {deepest:F0} at the most and is up again a second later ({late:F1})",
                kissed > 0.97f && deepest < bow + 20f && late < 1f && a.KissPartner == null && b.KissPartner == null);
        }
    }

    /// <summary> A tall one bowed deep for a small one runs off: it does not run on bent over. </summary>
    private static void RunsOffBowed(T t)
    {
        using var one = FakeCharacter.Soft(Vector3.Zero, 0f, 1.12f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.36f), 180f, 0.92f);
        var (world, a, _) = Pair(one, two);
        world.Run(320);
        var (kissed, bow, half) = (a.KissWeight, Bow(a), 0f);
        for (var k = 1; k <= 60; k++)
        {
            one.Place(new Vector3(0f, 0f, -6f * k / 60f), 0f, 1.12f);
            world.Frame();
            if (k == 36)
                half = Bow(a);
        }

        t.Check($"kiss, the tall one runs off, bowed {bow:F0} degrees ({kissed:F2}): after 0.6 seconds its back is {half:F0} degrees from up, after a second {Bow(a):F1}", kissed > 0.97f && bow > 20f && half < 0.3f * bow && Bow(a) < 2f);
    }

    /// <summary> However a kiss ends, the lips go back softly: no mouth jumps from pursed to plain in a frame. </summary>
    private static void LipsGoSoftly(T t)
    {
        foreach (var gone in new[] { false, true })
        {
            using var one = FakeCharacter.Soft(Vector3.Zero, 0f);
            using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.32f), 180f);
            var (world, a, b) = Pair(one, two);
            world.Run(240);
            var (full, was, step) = (MathF.Min(a.KissFace, b.KissFace), (a.KissFace, b.KissFace), 0f);
            for (var k = 1; k <= 120; k++)
            {
                if (gone && k == 1)
                {
                    world.Characters.RemoveAt(1);
                    world.Members.RemoveAt(1);
                    world.Editors.RemoveAt(1);
                }
                else if (!gone)
                    two.Place(new Vector3(0f, 0f, 0.32f + 0.1f * k), 180f, 1f);
                world.Frame();
                step = MathF.Max(step, MathF.Max(was.Item1 - a.KissFace, gone ? 0f : was.Item2 - b.KissFace));
                was = (a.KissFace, b.KissFace);
            }

            t.Check($"kiss, the other {(gone ? "is gone from the scene" : "runs off")}: the lips were out ({full:F2}) and go back {step:F2} of the way in a frame at the most, all of it in the end ({a.KissFace:F2})", full > 0.95f && step < 0.2f && a.KissFace == 0f);
        }
    }

    /// <summary> The body turned right round inside its character, as some animations do it: where the game has the character face is behind it then. </summary>
    private static FakeCharacter Round(FakeCharacter body)
    {
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI);
        foreach (var bone in body.Partials.SelectMany(p => p.Bones).Where(b => b.Name != "n_root"))
            (bone.Pos, bone.Rot) = (Vector3.Transform(bone.Pos, turn), Quaternion.Normalize(turn * bone.Rot));
        body.ResetPose();
        return body;
    }

    /// <summary> Two kiss and hug by how their bodies stand, whatever way an animation has turned those on the place of their characters. </summary>
    private static void TurnedRound(T t)
    {
        (float Kiss, float Lips, float Hug, HugWay Way, KissMiss Miss) Of(bool first, bool second, bool back, bool hugs)
        {
            using var one = FakeCharacter.Soft(Vector3.Zero, first ? 180f : 0f);
            using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.3f), (second ? 0f : 180f) + (back ? 180f : 0f));
            if (first)
                Round(one);
            if (second)
                Round(two);
            var (world, a, b) = Pair(one, two, hugs);
            world.Run(400);
            return (a.KissWeight, a.KissGap, a.HugWeight, a.HugWay, a.KissMissed);
        }

        foreach (var hugs in new[] { false, true })
        {
            var plain = Of(false, false, false, hugs);
            foreach (var (first, second, who) in new[] { (true, false, "one body is"), (false, true, "the other body is"), (true, true, "both bodies are") })
            {
                var now = Of(first, second, false, hugs);
                t.Check($"kiss{(hugs ? " in a hug" : string.Empty)}, {who} turned right round by an animation, face to face: they kiss as ever ({now.Kiss:F2}, lips {now.Lips * 100f:F1} cm, else {plain.Lips * 100f:F1}; hug {now.Hug:F2} {now.Way}, else {plain.Hug:F2} {plain.Way})",
                    plain.Kiss > 0.95f && now.Kiss > 0.95f && MathF.Abs(now.Lips - plain.Lips) < 0.003f && MathF.Abs(now.Hug - plain.Hug) < 0.05f && now.Way == plain.Way);
            }

            var away = Of(false, true, true, false);
            t.Check($"kiss, an animation has turned one away though the characters face each other: no kiss ({away.Kiss:F2}, {away.Miss})", away.Kiss == 0f && away.Miss == KissMiss.Turned);
        }
    }

    /// <summary> Once two stand for a kiss that does not come, the log says why, once. </summary>
    private static void SaysWhy(T t)
    {
        foreach (var (what, size, apart, yaw, miss) in new[]
                 {
                     ("too far", 1f, 0.6f, 180f, KissMiss.Apart), ("turned aside", 1f, 0.3f, 80f, KissMiss.Turned), ("a head and a half smaller", 0.5f, 0.34f, 180f, KissMiss.High),
                 })
        {
            using var one = FakeCharacter.Soft(Vector3.Zero, 0f);
            using var two = FakeCharacter.Soft(new Vector3(0f, 0f, apart), yaw, size);
            var (world, a, _) = Pair(one, two);
            world.Run(400);
            var told = world.Notes.Count(n => n.Contains("do not kiss"));
            t.Check($"kiss, the other stands {what}: none comes ({a.KissWeight:F2}), and the log says so once ({told}: {world.Notes.LastOrDefault(n => n.Contains("do not kiss")) ?? "nothing"})", a.KissWeight == 0f && a.KissMissed == miss && told == 1);
        }
    }
}
