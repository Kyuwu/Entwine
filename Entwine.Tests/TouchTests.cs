using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Touch: a hand resting on a place another character offers. The first body stands at the origin facing +Z;
/// the second stands to its right, close enough that the first one's right hand can reach the second one's waist.
/// </summary>
internal static class TouchTests
{
    private const int Right = 0;
    private const int Left = 1;

    public static void Run(T t)
    {
        EverySpotIsFound(t);
        RestsOnTheWaist(t);
        OnlyWhenBothSaySo(t);
        HoldingWins(t);
        TheSideThatFaces(t);
        WalkingAwayLetsGo(t);
        WhoMayTouch(t);
        SpotsTravel(t);
    }

    /// <summary> Two characters side by side, the second one's hands off so that nothing is held instead. </summary>
    private static (World World, Member A, Member B) Scene(FakeCharacter one, FakeCharacter two, bool touch = true, bool waist = true)
    {
        var world = new World { HandsEnabled = true, PlainHands = true };
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        foreach (var hand in b.Setup.Hands!)
            hand.Enabled = false;
        a.Setup.Hands![Right].Touch = touch;
        if (waist)
            PartTemplates.Set(b.Setup, PartTemplates.Waist, true);
        return (world, a, b);
    }

    private static void EverySpotIsFound(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        var world = new World();
        var a = world.Add(one, "One");
        foreach (var template in PartTemplates.Spots)
            PartTemplates.Set(a.Setup, template.Id, true);
        world.Run(2);

        var missing = a.Spots.Where(s => !s.Found).Select(s => s.Setup.Name).ToList();
        t.Check($"spots: every ready-made spot is found on a body with the usual bones ({a.Spots.Count} spots{(missing.Count > 0 ? ", missing " + string.Join(", ", missing) : string.Empty)})",
            a.Spots.Count == 15 && missing.Count == 0);

        // Each lies out from the body on its own side: left ones on the left, the head on top, the back behind.
        var centre = one.WorldNow("j_sebo_a");
        bool Side(string name, Func<Vector3, bool> test) => a.Spots.First(s => s.Setup.Name == name) is var spot && test(spot.WorldPos - centre) && test(spot.WorldOut);
        t.Check("spots: each faces out on its own side",
            Side("Left side of the waist", v => v.X > 0f) && Side("Right side of the waist", v => v.X < 0f)
            && Side("Head", v => v.Y > 0f) && Side("Back, left side", v => v.Z < 0f) && Side("Left cheek", v => v.Z > 0f && v.X > 0f));
        t.Check("spots: nothing is touched without a hand that touches", one.PoseIsUntouched(out _));
    }

    private static void RestsOnTheWaist(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.50f, 0, 0), 0f);
        var (world, a, b) = Scene(one, two);
        world.Frame();
        var right = a.Hands[Right];

        var frames = 1;
        while (frames < 120 && right.Spot == null)
        {
            world.Frame();
            frames++;
        }

        t.Check($"touch: after a moment the hand goes to the side of the waist next to it ({frames / 60f:F2} s, {right.Spot?.Setup.Name ?? "nothing"})",
            right.Spot?.Setup.Name == "Left side of the waist" && frames >= (int)(LinkEngine.TakeAfter * 60f));

        world.Run(90);
        var spot = right.Spot!;
        var palm = HandLookTests.Palm(one, "r");
        var onSkin = Vector3.Distance(right.ShownGripWorld, right.MeetWorld);
        t.Check($"touch: the hand rests there (strength {right.Weight:F2}, {onSkin * 100f:F1} cm from the spot)", right.Weight > 0.99f && onSkin < 0.02f);
        t.Check($"touch: palm against the body ({Vector3.Dot(palm, -spot.WorldOut):F2} along the way into it)", Vector3.Dot(palm, -spot.WorldOut) > 0.8f);
        t.Check("touch: and it says so", world.Notes.Any(n => n.Contains("One \"Right hand\" touches Two \"Left side of the waist\"")));
        t.Check("touch: the body touched is left as it is", two.PoseIsUntouched(out _));
    }

    private static void OnlyWhenBothSaySo(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.50f, 0, 0), 0f);

        var (world, a, _) = Scene(one, two, waist: false);
        world.Run(120);
        t.Check("touch: no spot offered, no touch", a.Hands[Right].Spot == null && one.PoseIsUntouched(out _));

        using var three = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var four = FakeCharacter.WithSockets(new Vector3(-0.50f, 0, 0), 0f);
        var (world2, c, _) = Scene(three, four, touch: false);
        world2.Run(120);
        t.Check("touch: a hand that does not reach out to touch does not", c.Hands[Right].Spot == null && three.PoseIsUntouched(out _));

        using var five = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var six = FakeCharacter.WithSockets(new Vector3(-0.50f, 0, 0), 0f);
        var (world3, e, _) = Scene(five, six);
        world3.HandsEnabled = false;
        world3.Run(120);
        t.Check("touch: nor while hands are switched off", e.Hands[Right].Spot == null && five.PoseIsUntouched(out _));
    }

    private static void HoldingWins(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.50f, 0, 0), 0f);
        var (world, a, b) = Scene(one, two);
        b.Setup.Hands![Left].Enabled = true;
        world.Run(150);
        t.Check("touch: a hand within reach of another hand holds it rather than touching",
            ReferenceEquals(a.Hands[Right].Partner, b.Hands[Left]) && a.Hands[Right].Spot == null);
    }

    private static void TheSideThatFaces(T t)
    {
        // Turned round, the other one's right side is the side next to the hand.
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.50f, 0, 0), 180f);
        var (world, a, _) = Scene(one, two);
        world.Run(150);
        t.Check($"touch: never on the far side of a body ({a.Hands[Right].Spot?.Setup.Name ?? "nothing"})", a.Hands[Right].Spot?.Setup.Name == "Right side of the waist");
    }

    private static void WalkingAwayLetsGo(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.50f, 0, 0), 0f);
        var (world, a, _) = Scene(one, two);
        world.Run(150);
        var right = a.Hands[Right];

        var frames = 0;
        while (frames < 90 && right.Weight > 0.02f)
        {
            two.Place(new Vector3(-0.50f - 2.4f * frames / 60f, 0, 0), 0f, 1f);
            world.Frame();
            frames++;
        }

        world.Run(30);
        t.Check($"touch: the hand comes away when the other walks off ({frames / 60f:F2} s)", right.Weight <= 0.02f && right.Spot == null
            && world.Notes.Any(n => n.Contains("stops touching")));
    }

    private static void WhoMayTouch(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.50f, 0, 0), 0f);
        var (world, a, b) = Scene(one, two);
        a.IsLocal = true;
        b.Kin = Kin.Other;
        world.Engine.LinkWith = LinkWith.PairsOnly;
        world.Run(120);
        t.Check("touch: only pairs, and the other is none: no touch", a.Hands[Right].Spot == null);

        b.Kin = Kin.Pair;
        world.Run(120);
        t.Check("touch: and a pair is touched", a.Hands[Right].Spot != null);
    }

    private static void SpotsTravel(T t)
    {
        var setup = CharacterSetup.CreateDefault("Someone");
        PartTemplates.Set(setup, PartTemplates.Shoulders, true);
        PartTemplates.Set(setup, PartTemplates.Head, true);
        PartTemplates.Set(setup, PartTemplates.Head, false);
        setup.Hands![Right].Touch = true;

        var ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(setup), out var arrived, out _);
        t.Check($"touch: the spots that are on go to pairs with the setup, the others not ({arrived.Spots?.Count ?? 0} spots)",
            ok && arrived.Spots is { Count: 2 } spots && spots.All(s => s.Template == PartTemplates.Shoulders && s.Enabled && s.Out == Vector3.UnitY));
        t.Check("touch: and so does a hand's touch", ok && arrived.Hands!.Count(h => h.Touch) == 1);

        // A setup from before spots existed has none, and a hostile one is tamed.
        var hostile = new CharacterSetup { Spots = [new SpotSetup { Depth = 99f, Along = -3f, Out = new Vector3(float.NaN, 0, 0), Offset = new Vector3(5f) }] };
        hostile.Sanitize();
        var spot = hostile.Spots![0];
        t.Check("touch: a spot with absurd values is forced into range", spot.Depth <= 0.4f && spot.Along == 0f && float.IsFinite(spot.Out.X) && spot.Offset.X <= CharacterSetup.SpotLimit);
    }
}
