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
        SpotsMove(t);
        AdultOff(t);
        Placed(t);
        AdultPins(t);
        OnePlaceOneHand(t);
    }

    /// <summary> Found in review: hands put on adult places, and a pair's hands while their adult content is off. </summary>
    private static void AdultPins(T t)
    {
        // A pin on an adult place does not go out while adult content is off; the saved one is kept.
        var setup = CharacterSetup.CreateDefault("Someone");
        setup.Hands![Right].PinTo = "Mira";
        setup.Hands[Right].PinSpot = "Left side of the chest";
        setup.Hands[Right].PinAdult = true;
        setup.Hands[Left].PinTo = "Mira";
        setup.Hands[Left].PinSpot = "Head";
        var ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(setup, adult: false), out var sent, out _);
        t.Check("adult pins: with adult content off, a hand put on an adult place goes out without it, an everyday one with it",
            ok && sent.Hands![Right].PinTo.Length == 0 && !sent.Hands[Right].PinAdult && sent.Hands[Left].PinSpot == "Head" && !sent.Adult);
        t.Check("adult pins: and the saved pin stays, for when adult content is on again", setup.Hands[Right].PinTo == "Mira" && setup.Hands[Right].PinAdult);
        ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(setup, adult: true), out sent, out _);
        t.Check("adult pins: with it on, both go, and the setup says adult content is on", ok && sent.Hands![Right].PinSpot == "Left side of the chest" && sent.Adult);

        // On the receiving side: a player with adult content off never rests a hand on an adult place, touch or pin.
        // The other faces the hand, close enough for the hand to reach the side of the chest next to it.
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f);
        var (world, a, b) = Scene(one, two, waist: false);
        PartTemplates.Set(b.Setup, PartTemplates.Chest, true);
        a.Setup.Hands![Right].TouchDistance = 0.7f;
        a.Setup.Adult = false;
        world.Run(150);
        t.Check("adult pins: a pair with adult content off does not touch an adult place on this screen", a.Hands[Right].Spot == null);
        a.Setup.Adult = true;
        world.Run(150);
        t.Check("adult pins: with it on, the same hand does", a.Hands[Right].Spot is { Adult: true });

        // A pin onto an adult place counts only when it was made as one.
        a.Setup.Hands[Right].Touch = false;
        world.Run(120);
        a.Setup.Hands[Right].PinTo = "Two";
        a.Setup.Hands[Right].PinSpot = "Left side of the chest";
        world.Run(60);
        t.Check("adult pins: a pin onto an adult place not marked as one is refused", a.Hands[Right].Spot == null);
        a.Setup.Hands[Right].PinAdult = true;
        world.Run(60);
        t.Check("adult pins: marked as one, it rests there", a.Hands[Right].Spot?.Setup.Name == "Left side of the chest");
        a.Setup.Adult = false;
        world.Run(90);
        t.Check("adult pins: and comes away when its player's adult content goes off", a.Hands[Right].Spot == null);
    }

    /// <summary> Found in review: two hands put on the same place; the second has to stay free. </summary>
    private static void OnePlaceOneHand(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.30f), 180f);
        var (world, a, b) = Scene(one, two, touch: false, waist: false);
        PartTemplates.Set(b.Setup, PartTemplates.Head, true);
        foreach (var hand in a.Setup.Hands!)
        {
            hand.PinTo = "Two";
            hand.PinSpot = "Head";
        }

        world.Run(90);
        var resting = a.Hands.Count(h => h.Pinned && h.Spot != null);
        var free = a.Hands.Count(h => !h.Pinned && h.Spot == null);
        t.Check($"one place, one hand: the place takes one hand and the other stays free ({resting} resting, {free} free)", resting == 1 && free == 1);
    }

    /// <summary> A hand the user put on a place by dragging it there. </summary>
    private static void Placed(T t)
    {
        // A little further off than a hand reaches out by itself, but within the arm's reach.
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.62f, 0, 0), 0f);
        var (world, a, b) = Scene(one, two, touch: false);
        var right = a.Setup.Hands![Right];
        right.PinTo = "Two";
        right.PinSpot = "Left side of the waist";
        world.Run(60);
        t.Check($"placed: a hand put on a place goes there at once, without reaching out by itself ({a.Hands[Right].Spot?.Setup.Name ?? "nothing"}, {a.Hands[Right].Weight:F2})",
            a.Hands[Right].Spot?.Setup.Name == "Left side of the waist" && a.Hands[Right].Pinned && a.Hands[Right].Weight > 0.9f);

        // Holding does not take it away.
        b.Setup.Hands![Left].Enabled = true;
        world.Run(60);
        t.Check("placed: a hand within reach of another hand stays where it was put", a.Hands[Right].Spot != null && a.Hands[Right].Partner == null);

        // Lifted, it is free again, and holds the hand next to it.
        right.PinTo = right.PinSpot = string.Empty;
        world.Run(150);
        t.Check("placed: lifted, it comes away and is free again", a.Hands[Right].Spot == null && ReferenceEquals(a.Hands[Right].Partner, b.Hands[Left]));

        // Only on a place the other allows, and within reach.
        b.Setup.Hands![Left].Enabled = false;
        right.PinTo = "Two";
        right.PinSpot = "Head";
        world.Run(60);
        t.Check("placed: not on a place the other has not switched on", a.Hands[Right].Spot == null);
        right.PinSpot = "Left side of the waist";
        two.Place(new Vector3(-1.3f, 0, 0), 0f, 1f);
        world.Run(60);
        t.Check("placed: nor when they are out of reach", a.Hands[Right].Spot == null);
        two.Place(new Vector3(-0.62f, 0, 0), 0f, 1f);
        world.Run(60);
        t.Check("placed: and back within reach, back on it", a.Hands[Right].Spot?.Setup.Name == "Left side of the waist");

        var ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(a.Setup), out var sent, out _);
        t.Check("placed: where a hand was put goes to pairs with the setup", ok && sent.Hands![Right] is { PinTo: "Two", PinSpot: "Left side of the waist" });
    }

    /// <summary> With adult content off, adult parts do nothing and go nowhere; everything else carries on. </summary>
    private static void AdultOff(T t)
    {
        // A plug in reach of a socket, as in the plug tests.
        using var plugBody = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var socketBody = FakeCharacter.WithSockets(new Vector3(0f, 0.05f, 0.18f), 180f);
        var world = new World();
        var p = world.Add(plugBody, "P");
        world.Add(socketBody, "S");
        world.Engine.AllowAdult = false;
        world.Run(90);
        t.Check("adult off: a plug in reach of a socket does nothing", p.Plugs[0].Target == null && plugBody.PoseIsUntouched(out _) && socketBody.PoseIsUntouched(out _));
        world.Engine.AllowAdult = true;
        world.Run(90);
        t.Check("adult on: and links again", p.Plugs[0].Target != null);

        // An adult place next to an everyday one: only the everyday one is touched.
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.50f, 0, 0), 0f);
        var (touchWorld, a, b) = Scene(one, two, waist: false);
        PartTemplates.Set(b.Setup, PartTemplates.Butt, true);
        touchWorld.Engine.AllowAdult = false;
        touchWorld.Run(150);
        t.Check("adult off: an adult place is not touched", a.Hands[Right].Spot == null);
        PartTemplates.Set(b.Setup, PartTemplates.Waist, true);
        touchWorld.Run(150);
        t.Check("adult off: an everyday place still is", a.Hands[Right].Spot is { Adult: false });

        // Nothing adult is passed on.
        var setup = CharacterSetup.CreateDefault("Someone");
        PartTemplates.Set(setup, PartTemplates.Chest, true);
        PartTemplates.Set(setup, PartTemplates.Head, true);
        var ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(setup, adult: false), out var sent, out _);
        t.Check($"adult off: what goes to pairs holds no plug, socket or adult place ({sent.Plugs?.Count} plugs, {sent.Sockets?.Count} sockets, {sent.Spots?.Count} places)",
            ok && sent.Plugs!.Count == 0 && sent.Sockets!.Count == 0 && sent.Spots!.Count == 1 && sent.Spots[0].Template == PartTemplates.Head && sent.Hands!.Count == 2);
        ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(setup, adult: true), out sent, out _);
        t.Check("adult on: it all goes", ok && sent.Plugs!.Count == 1 && sent.Sockets!.Count == 2 && sent.Spots!.Count == 3);
    }

    /// <summary> A place moved by the user moves along the character's own left, up and front, however it stands. </summary>
    private static void SpotsMove(T t)
    {
        // Turned round: its left is the world's -X.
        using var one = FakeCharacter.WithSockets(Vector3.Zero, 180f);
        var world = new World();
        var a = world.Add(one, "One");
        PartTemplates.Set(a.Setup, PartTemplates.Waist, true);
        world.Run(2);

        var left = a.Spots.First(s => s.Setup.Name == "Left side of the waist");
        var before = left.WorldPos;
        left.Setup.Offset = new Vector3(0.05f, 0.02f, 0f);
        world.Frame();
        var moved = left.WorldPos - before;
        t.Check($"spot sliders: X moves a place to the character's left, Y up ({moved.X * 100f:F1}, {moved.Y * 100f:F1}, {moved.Z * 100f:F1} cm in the world)",
            Vector3.Distance(moved, new Vector3(-0.05f, 0.02f, 0f)) < 0.001f);

        var marker = SpotMarker.Of(left);
        var x = Vector3.Normalize(marker.X - marker.From);
        t.Check("spot sliders: and the marker's X line points that way, from inside the body out to the spot",
            Vector3.Dot(x, -Vector3.UnitX) > 0.99f && marker.Spot == left.WorldPos && Vector3.Distance(marker.From, one.WorldNow("j_sebo_a")) < 0.001f);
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
        // A body with ears and a tail as well, so every place there is has its bones.
        using var one = FakeCharacter.Soft(Vector3.Zero, 0f);
        var world = new World();
        var a = world.Add(one, "One");
        foreach (var template in PartTemplates.Spots)
            PartTemplates.Set(a.Setup, template.Id, true);
        world.Run(2);

        // The one along a plug is checked with a plug (StrokeTests).
        var missing = a.Spots.Where(s => !s.Found && !s.IsShaft).Select(s => s.Setup.Name).ToList();
        t.Check($"spots: every ready-made spot is found on a body with the usual bones ({a.Spots.Count} spots{(missing.Count > 0 ? ", missing " + string.Join(", ", missing) : string.Empty)})",
            a.Spots.Count == 30 && missing.Count == 0);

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
        // Where the palm does not lie flat on the skin (the wrist kept as a wrist goes: HandShape.OnSkin), its middle is that
        // much further out, its lowest part on the skin.
        var onSkin = Vector3.Distance(right.ShownGripWorld, right.MeetWorld + spot.WorldOut * right.LieLift);
        t.Check($"touch: the hand rests there (strength {right.Weight:F2}, {onSkin * 100f:F1} cm from the spot, the palm's middle {right.LieLift * 100f:F1} cm further out where it tilts)", right.Weight > 0.99f && onSkin < 0.02f && right.LieLift < 0.04f);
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
