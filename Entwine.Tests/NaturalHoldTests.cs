using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Holding hands only where it looks like holding hands, as asked for after a clip from the game: two face to face
/// held right in right and left in left with their arms crossed, and once one had turned round her hand was held
/// behind her own back. The first body stands at the origin facing +Z, its right hand at -X. Hands take hold from
/// further off than usual here, so every pair of hands is on offer and only the rules decide.
/// </summary>
internal static unsafe class NaturalHoldTests
{
    private const int Right = 0;
    private const int Left = 1;

    public static void Run(T t)
    {
        StraightAcross(t);
        NoSecondHoldAcrossTheFirst(t);
        TurnedRound(t);
        NotBehindTheBack(t);
        SteppedBehind(t);
        LedByTheHand(t);
    }

    private static (World World, Member A, Member B) Scene(FakeCharacter one, FakeCharacter two, float grab = 0.6f)
    {
        var world = new World { HandsEnabled = true, PlainHands = true };
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        foreach (var member in new[] { a, b })
        {
            // Only holding hands: no hug between two face to face, no hand reaching out to a place.
            member.Setup.Hugs = false;
            foreach (var hand in member.Setup.Hands!)
            {
                hand.Touch = false;
                hand.GrabDistance = grab;
            }
        }

        return (world, a, b);
    }

    private static bool Holds(HandState hand, HandState other) => ReferenceEquals(hand.Partner, other) && ReferenceEquals(other.Partner, hand) && hand.Weight > 0.5f;

    private static string Says(Member member)
        => string.Join(", ", member.Hands.Take(2).Select(h => $"{h.Setup.Name}: {(h.Partner == null ? "free" : h.Partner.Setup.Name)} {h.Weight:F2}"));

    /// <summary>
    /// Face to face, the second a step to the first one's right, so that the two right hands are the closest pair
    /// of all. Each hand still takes the one straight across from it, and both pairs hold, arms uncrossed.
    /// </summary>
    private static void StraightAcross(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.30f, 0f, 0.30f), 180f);
        var (world, a, b) = Scene(one, two);
        world.Run(180);
        t.Check($"natural hold: face to face, each hand takes the one straight across, not the nearest one ({Says(a)})",
            Holds(a.Hands[Right], b.Hands[Left]) && Holds(a.Hands[Left], b.Hands[Right]));
    }

    /// <summary>
    /// The clip: right hand in right hand between two face to face, she a step over to his right, where right in right
    /// does not cross (straight across it would: see Paired). The two left hands, the only ones free, do not take hold
    /// across that.
    /// </summary>
    private static void NoSecondHoldAcrossTheFirst(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.25f, 0f, 0.30f), 180f);
        var (world, a, b) = Scene(one, two);
        a.Setup.Hands![Left].Enabled = false;
        b.Setup.Hands![Left].Enabled = false;
        world.Run(180);
        var first = Holds(a.Hands[Right], b.Hands[Right]);

        a.Setup.Hands[Left].Enabled = true;
        b.Setup.Hands[Left].Enabled = true;
        var crossed = 0;
        for (var frame = 0; frame < 240; frame++)
        {
            world.Frame();
            if (a.Hands[Left].Partner != null || b.Hands[Left].Partner != null)
                crossed++;
        }

        t.Check($"natural hold: right in right face to face ({(first ? "held" : "not held")}), the left hands do not take hold across it ({crossed} frames; {Says(a)})",
            first && crossed == 0 && Holds(a.Hands[Right], b.Hands[Right]) && a.Hands[Left].Weight == 0f && b.Hands[Left].Weight == 0f);
    }

    /// <summary>
    /// Both hands held face to face, then the second turns her back. The holds do not stay on behind her back with
    /// the arms crossed: they let go, and each hand takes the one on its own side instead.
    /// </summary>
    private static void TurnedRound(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.30f), 180f);
        var (world, a, b) = Scene(one, two);
        world.Run(180);
        var before = Holds(a.Hands[Right], b.Hands[Left]) && Holds(a.Hands[Left], b.Hands[Right]);

        for (var frame = 1; frame <= 60; frame++)
        {
            two.Place(new Vector3(0f, 0f, 0.30f), 180f - 3f * frame, 1f);
            world.Frame();
        }

        // A second later the old holds are gone, and stay gone.
        world.Run(60);
        var stale = 0;
        for (var frame = 0; frame < 240; frame++)
        {
            world.Frame();
            if (ReferenceEquals(a.Hands[Right].Partner, b.Hands[Left]) || ReferenceEquals(a.Hands[Left].Partner, b.Hands[Right]))
                stale++;
        }

        t.Check($"natural hold: both hands held face to face ({(before ? "held" : "not held")}), she turns her back: the crossed holds let go ({stale} frames still on)",
            before && stale == 0);
        t.Check($"natural hold: and each hand takes the one on its own side instead ({Says(a)})",
            Holds(a.Hands[Right], b.Hands[Right]) && Holds(a.Hands[Left], b.Hands[Left]));
    }

    /// <summary>
    /// The clip's second half: the other stands behind her, and the only hand of his in reach of her left hand would
    /// take it to the middle of her back. No hold forms, and her arm hangs as the animation has it.
    /// </summary>
    private static void NotBehindTheBack(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0.10f, 0f, -0.35f), 0f);
        var (world, a, b) = Scene(one, two);
        a.Setup.Hands![Right].Enabled = false;
        b.Setup.Hands![Left].Enabled = false;
        var held = 0;
        for (var frame = 0; frame < 240; frame++)
        {
            world.Frame();
            if (a.Hands[Left].Partner != null || a.Hands[Left].Weight > 0f)
                held++;
        }

        t.Check($"natural hold: a hand is not taken behind its own back by somebody standing behind ({held} frames held; {Says(a)})",
            held == 0 && one.PoseIsUntouched(out _));
    }

    /// <summary>
    /// Holding hands side by side, then the other walks round behind her: the hold lets go rather than follow behind
    /// her back. His other hand, now right behind hers on her own side, may take it instead.
    /// </summary>
    private static void SteppedBehind(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0.60f, 0f, 0f), 0f);
        var (world, a, b) = Scene(one, two);
        world.Run(180);
        var before = Holds(a.Hands[Left], b.Hands[Right]);

        var from = new Vector3(0.60f, 0f, 0f);
        var to = new Vector3(0.10f, 0f, -0.35f);
        for (var frame = 1; frame <= 90; frame++)
        {
            two.Place(Vector3.Lerp(from, to, frame / 90f), 0f, 1f);
            world.Frame();
        }

        var stale = 0;
        for (var frame = 0; frame < 180; frame++)
        {
            world.Frame();
            if (frame >= 60 && (ReferenceEquals(a.Hands[Left].Partner, b.Hands[Right]) || ReferenceEquals(b.Hands[Right].Partner, a.Hands[Left])))
                stale++;
        }

        t.Check($"natural hold: side by side ({(before ? "held" : "not held")}), he steps behind her: the hand that held hers lets go, it is not held behind her back ({stale} frames still on; {Says(a)})",
            before && stale == 0);
    }

    /// <summary> Somebody a step behind and off to her right holds her right hand out at her own side: being led by the hand is as before. </summary>
    private static void LedByTheHand(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.45f, 0f, -0.35f), 0f);
        var (world, a, b) = Scene(one, two, 0.4f);
        world.Run(180);
        t.Check($"natural hold: led by the hand, the one behind off to her side, still holds ({Says(a)})", Holds(a.Hands[Right], b.Hands[Left]));
    }
}
