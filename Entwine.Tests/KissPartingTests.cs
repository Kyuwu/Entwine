using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using static Entwine.Tests.SceneKit;

namespace Entwine.Tests;

/// <summary> A kiss cut short, or one that never should be: the other is not drawn for a moment, hops, runs off, turns round, goes straight through, looks away, or a third steps up. Nobody's
/// head jumps, and nobody bows deeper after a kiss than in it or bends over backwards. </summary>
internal static class KissPartingTests
{
    public static void Run(T t)
    {
        foreach (var small in new[] { 1f, 0.88f })
        {
            foreach (var away in new[] { 1, 6, 40, 90 })
                NotDrawn(t, small, away);
            foreach (var pace in new[] { 1f / 60f, 1f / 30f })
            {
                Leaves(t, small, pace, "hops", k => new Vector3(0f, MathF.Max(0.95f * MathF.Sin(MathF.PI * k / 0.62f), 0f) * (k < 0.62f ? 1f : 0f), 0f), _ => 0f, back: true);
                Leaves(t, small, pace, "runs off", k => new Vector3(0f, 0f, 6f * k), _ => 0f);
                Leaves(t, small, pace, "is gone in a step", k => new Vector3(0f, 0f, k > 0f ? 0.88f : 0f), _ => 0f);
                Leaves(t, small, pace, "turns round and runs off", k => new Vector3(0f, 0f, 6f * k), k => 180f * Math.Clamp(k / 0.18f, 0f, 1f));
                Leaves(t, small, pace, "runs straight through", k => new Vector3(0f, 0f, -6f * k), _ => 0f);
            }
        }

        LooksAside(t);
        ThirdOne(t);
        SwitchedOffWhileGone(t);
        ShufflesAfterStrain(t);
    }

    private static (World World, Member One, Member Two) Kissing(FakeCharacter one, FakeCharacter two)
    {
        var (world, a, b) = FieldScene(one, two);
        foreach (var setup in new[] { a.Setup, b.Setup })
        {
            (setup.Kiss, setup.Hugs, setup.Holding) = (true, false, false);
            foreach (var hand in setup.Hands!)
                hand.Touch = false;
        }

        world.Run(240);
        return (world, a, b);
    }

    /// <summary> How far a back is bowed toward where its body looks, in degrees; below zero over backwards. </summary>
    private static float Bow(Member member) => member.Lean.X / DeformMath.RadiansPerDegree;

    /// <summary> The other is not drawn for a few frames, as when a sync plugin dresses it anew, or for good. </summary>
    private static void NotDrawn(T t, float small, int away)
    {
        foreach (var firstGone in new[] { false, true })
        {
            using var one = FakeCharacter.Soft(Vector3.Zero, 0f);
            using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.32f), 180f, small);
            var (world, a, b) = Kissing(one, two);
            var (stays, goes, body, gone) = firstGone ? (b, a, two, one) : (a, b, one, two);
            var (full, bow, eyes) = (stays.KissWeight, Bow(stays), stays.KissEyes);
            var jumps = new Jumps(body, UpperBody);
            jumps.Sample();
            var (least, blinked) = (1f, 0f);
            for (var k = 0; k < 420; k++)
            {
                if (k == 10)
                    world.Away.Add(gone);
                if (k == 10 + away)
                    world.Away.Remove(gone);
                world.Frame();
                jumps.Sample();
                if (k < 10 + away + 60)
                    (least, blinked) = (MathF.Min(least, stays.KissWeight), MathF.Max(blinked, 1f - stays.KissEyes));
            }

            var (name, most, at) = jumps.Max();
            var waits = away / 60f < LinkEngine.HugAwayGrace;
            t.Check($"kiss, the {(firstGone ? "first" : "second")} of two (size {small:F2}) is not drawn for {away} frames: {(waits ? "the other waits in the kiss" : "the kiss is let go of, and comes again")} (weight {least:F2} at the least, "
                    + $"eyes {blinked:F2} open), nothing of it jumps ({name} {most * 1000f:F1} mm in a frame at {at}, bowed {bow:F0} degrees before and {Bow(stays):F0} at the end)",
                full > 0.97f && eyes > 0.9f && most < 0.016f && stays.KissWeight > 0.97f && goes.KissWeight > 0.97f && (waits ? least > 0.97f && blinked < 0.1f : least < 0.9f) && MathF.Abs(Bow(stays) - bow) < 3f);
        }
    }

    /// <summary> The other leaves in one of the ways players do. </summary>
    private static void Leaves(T t, float small, float pace, string how, Func<float, Vector3> goes, Func<float, float> turns, bool back = false)
    {
        foreach (var smallGoes in new[] { true, false })
        {
            using var one = FakeCharacter.Soft(Vector3.Zero, 0f, smallGoes ? 1f : small);
            using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.32f), 180f, smallGoes ? small : 1f);
            var (world, a, b) = Kissing(one, two);
            var kissed = a.KissWeight > 0.97f;
            var (mostA, mostB, leastA, leastB) = (Bow(a), Bow(b), MathF.Min(Bow(a), 0f), MathF.Min(Bow(b), 0f));
            var (deeper, backwards, who) = (0f, 0f, string.Empty);
            for (var clock = 0f; clock < 2.5f; clock += pace)
            {
                two.Place(new Vector3(0f, 0f, 0.32f) + goes(clock), 180f + turns(clock), smallGoes ? small : 1f);
                world.Frame(pace);
                if (back && clock > 0.62f)
                    break;
                foreach (var (bow, most, least, name) in new[] { (Bow(a), mostA, leastA, "the one who stays"), (Bow(b), mostB, leastB, "the one who leaves") })
                {
                    if (bow - most > MathF.Max(deeper, backwards))
                        who = name;
                    if (least - bow > MathF.Max(deeper, backwards))
                        who = name;
                    (deeper, backwards) = (MathF.Max(deeper, bow - most), MathF.Max(backwards, least - bow));
                }
            }

            t.Check($"kiss, the other {how} ({(smallGoes ? "the small one" : "the tall one")} goes, size {small:F2}, {1f / pace:F0} frames a second): nobody bows deeper after it than in it ({deeper:F1} degrees at the most) "
                    + $"or bends over backwards ({backwards:F1} degrees{(who.Length > 0 ? $", {who}" : string.Empty)})",
                kissed && deeper < 2.5f && backwards < 2.5f);
        }
    }

    /// <summary> Turns a head with all that is on it to a side, in the animation's own pose. </summary>
    private static void TurnHead(FakeCharacter body, float degrees)
    {
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, degrees * DeformMath.RadiansPerDegree);
        var pivot = body.Rest("j_kao").Pos;
        foreach (var partial in body.Partials)
        {
            var on = new bool[partial.Bones.Count];
            for (var i = 0; i < on.Length; i++)
            {
                var bone = partial.Bones[i];
                on[i] = bone.Name == "j_kao" || (bone.Parent >= 0 && on[bone.Parent]);
                if (on[i])
                    (bone.Pos, bone.Rot) = (pivot + Vector3.Transform(bone.Pos - pivot, turn), Quaternion.Normalize(turn * bone.Rot));
            }
        }
    }

    /// <summary> One stands placed for a kiss with its head turned right away: nobody bows for that; and it kisses as it looks back. </summary>
    private static void LooksAside(T t)
    {
        using var one = FakeCharacter.Soft(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.32f), 180f, 0.9f);
        TurnHead(two, 80f);
        var (world, a, b) = Kissing(one, two);
        var (bowed, weight) = (MathF.Max(MathF.Abs(Bow(a)), MathF.Abs(Bow(b))), a.KissWeight);
        TurnHead(two, -80f);
        world.Run(300);
        var kissed = a.KissWeight;
        TurnHead(two, 80f);
        world.Run(300);
        var after = MathF.Max(MathF.Abs(Bow(a)), MathF.Abs(Bow(b)));
        t.Check($"kiss, one looks 80 degrees aside: no kiss ({weight:F2}) and no back bows for it ({bowed:F1} degrees); it looks back and they kiss ({kissed:F2}); it looks away again and both stand up ({after:F1} degrees)",
            weight < 0.01f && bowed < 0.5f && kissed > 0.97f && a.KissWeight < 0.01f && after < 0.5f);
    }

    /// <summary> A third with kisses on steps up to one of two who kiss: those go on as they were, and the third waits. </summary>
    private static void ThirdOne(T t)
    {
        using var one = FakeCharacter.Soft(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.32f), 180f);
        using var three = FakeCharacter.Soft(new Vector3(2f, 0f, 0f), 270f, 0.72f);
        var (world, a, b) = FieldScene(one, two);
        var c = world.Add(three, "Lys Marr");
        foreach (var setup in new[] { a.Setup, b.Setup, c.Setup })
        {
            (setup.Kiss, setup.Hugs, setup.Holding) = (true, false, false);
            foreach (var hand in setup.Hands!)
                hand.Touch = false;
        }

        world.Run(240);
        var bent = a.KissHeadBent;
        // Right beside the second and turned to the first, as near to it as the second is.
        three.Place(new Vector3(0.12f, 0f, 0.26f), 205f, 0.72f);
        var off = 0f;
        for (var k = 0; k < 180; k++)
        {
            world.Frame();
            off = MathF.Max(off, MathF.Max(MathF.Abs(a.KissHeadBent.Neck - bent.Neck), MathF.Abs(a.KissHeadBent.Head - bent.Head)) / DeformMath.RadiansPerDegree);
        }

        t.Check($"kiss, a third steps up to one of the two: they kiss on ({a.KissWeight:F2}), the third does not ({c.KissWeight:F2}), and the neck and head of the one bend {off:F2} degrees differently for it at the most",
            ReferenceEquals(a.KissPartner, b) && a.KissWeight > 0.97f && c.KissPartner == null && c.KissWeight == 0f && off < 0.5f);
    }

    /// <summary> Everything is switched off while the other is not drawn: the kiss is gone for good, and does not come back in one frame with the switch. </summary>
    private static void SwitchedOffWhileGone(T t)
    {
        using var one = FakeCharacter.Soft(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.32f), 180f, 0.9f);
        var (world, a, _) = Kissing(one, two);
        world.Away.Add(two);
        world.Run(5);
        world.Enabled = false;
        world.Run(240);
        var (left, lean) = (a.KissWeight, a.Lean.Length());
        world.Away.Remove(two);
        world.Enabled = true;
        var jumps = new Jumps(one, UpperBody);
        world.Frame();
        jumps.Sample();
        for (var k = 0; k < 240; k++)
        {
            world.Frame();
            jumps.Sample();
        }

        var (name, most, _) = jumps.Max();
        t.Check($"kiss, switched off while the other is not drawn: it goes all the way ({left:F2}, leaning {lean * 57.3f:F1} degrees), and comes back softly with the switch ({name} {most * 1000f:F1} mm in a frame, {a.KissWeight:F2})",
            left == 0f && lean == 0f && most < 0.016f && a.KissWeight > 0.97f);
    }

    /// <summary> After a kiss that was let go of because the bodies no longer got there, a small step back in a later one only makes it dip: it is not waited for the long time again. </summary>
    private static void ShufflesAfterStrain(T t)
    {
        using var one = FakeCharacter.Soft(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.32f), 180f);
        var (world, a, _) = Kissing(one, two);
        two.Place(new Vector3(0f, 0f, 0.24f), 180f, 1f);
        world.Run(120);
        a.KissStrained = world.Members[1].KissStrained = true;
        var least = 1f;
        for (var k = 1; k <= 240; k++)
        {
            two.Place(new Vector3(0f, 0f, 0.24f + 0.09f * Math.Clamp(k / 3f, 0f, 1f)), 180f, 1f);
            world.Frame();
            least = MathF.Min(least, a.KissWeight);
        }

        t.Check($"kiss, a small quick step back after an earlier strained one: the kiss dips to {least:F2} and is back at {a.KissWeight:F2}, not gone", least is > 0.35f and < 0.99f && a.KissWeight > 0.97f && !a.KissStrained);
    }
}
