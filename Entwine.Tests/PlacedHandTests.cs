using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using static Entwine.Tests.SceneKit;

namespace Entwine.Tests;

/// <summary> Hands the user put on a place: what the window is told while one moves from place to place, two players' hands on one place, and why the log says a hand came away. </summary>
internal static class PlacedHandTests
{
    public static void Run(T t)
    {
        MovedToAnotherPlace(t);
        WhereItWasLetGo(t);
        NeverReachWithTouchOff(t);
        SamePlace(t, brioFirst: true);
        SamePlace(t, brioFirst: false);
        WhyItCameAway(t);
    }

    /// <summary> A hand put on a place lies where it was let go on it, not on the place's middle; one put on the middle lies as before. </summary>
    private static void WhereItWasLetGo(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f, 0.94f);
        var (world, a, b) = FieldScene(one, two);
        a.Setup.Hugs = b.Setup.Hugs = false;
        foreach (var hand in a.Setup.Hands!)
            hand.Touch = false;
        var right = a.Setup.Hands[Right];
        (right.PinTo, right.PinSpot) = ("Brio Two", "Left shoulder");
        world.Run(120);
        var place = b.Spots.First(s => s.Setup.Name == "Left shoulder");
        var middle = a.Hands[Right].ShownGripWorld;
        var offMiddle = Vector3.Distance(middle, place.WorldPos);

        var on = new Vector2(0.03f, -0.04f);
        (right.PinAcross, right.PinAlong) = (on.X, on.Y);
        world.Run(90);
        var map = new SkinMap();
        world.Engine.BuildRest(a, b, map);
        var there = map.At(map.IndexOf(place), on);
        var grip = a.Hands[Right].ShownGripWorld;
        var (off, moved) = (there is { } point ? Vector3.Distance(grip, point.At) : 1f, Vector3.Distance(grip, middle));
        t.Check($"placed hand: let go 5 cm from the middle of her shoulder, it lies there ({off * 100f:F1} cm from that point, as a hand on the middle is {offMiddle * 100f:F1} cm from the middle), {moved * 100f:F1} cm from where it lay on the middle; still told as placed",
            there != null && off < offMiddle + 0.012f && moved > 0.03f && a.Hands[Right] is { Use: HandUse.Placed, Spot: var spot } && ReferenceEquals(spot, place));

        (right.PinAcross, right.PinAlong) = (0f, 0f);
        world.Run(90);
        t.Check($"placed hand: put back on the middle, it lies as it did ({Vector3.Distance(a.Hands[Right].ShownGripWorld, middle) * 1000f:F1} mm from there)", Vector3.Distance(a.Hands[Right].ShownGripWorld, middle) < 0.003f);

        var setup = CharacterSetup.CreateOpen("x");
        (setup.Hands![0].PinTo, setup.Hands[0].PinSpot, setup.Hands[0].PinAcross, setup.Hands[0].PinAlong) = ("Brio Two", "Left shoulder", 0.03f, -0.04f);
        (setup.Hands[1].PinAcross, setup.Hands[1].PinAlong) = (9f, float.NaN);
        setup.Sanitize();
        var told = ShareCode.TryDecode(ShareCode.EncodeForPairs(setup), out var back, out _) ? back.Hands!.Find(hand => hand.PinTo == "Brio Two") : null;
        t.Check("placed hand: where on the place goes to pairs with the hand; a hand that is placed nowhere keeps none of it, whatever its numbers",
            told is { PinSpot: "Left shoulder", PinAcross: 0.03f, PinAlong: -0.04f } && setup.Hands[1] is { PinAcross: 0f, PinAlong: 0f });
        var companion = CharacterSetup.CreateOpen("c");
        var theirs = companion.Hands!.Find(hand => hand.Template == PartTemplates.RightHand)!;
        (theirs.PinTo, theirs.PinSpot, theirs.PinAcross, theirs.PinAlong) = ("Aria Vale", "Head", 0.025f, -0.01f);
        var pins = Companions.PlacedPins.Of(companion, adult: false);
        var shown = CharacterSetup.CreateOpen("c");
        Companions.PlacedPins.Apply(shown, pins);
        var (first, second) = (pins.Split('\n')[0], pins.Split('\n').ElementAtOrDefault(1) ?? string.Empty);
        t.Check($"placed hand: a companion's hand tells pairs where on the place too, on a line of its own that an older Entwine skips (\"{first.Replace('\t', ' ')}\", \"{second.Replace('\t', ' ')}\")",
            first == "R0\tAria Vale\tHead" && second.StartsWith('r') && shown.Hands!.Find(hand => hand.Template == PartTemplates.RightHand) is { PinTo: "Aria Vale", PinSpot: "Head", PinAcross: 0.025f, PinAlong: -0.01f });

        var old = new HandSetup { PinTo = "Brio Two", PinSpot = "Left shoulder" };
        t.Check("placed hand: one placed before, or by an older Entwine, is on the middle of its place", old is { PinAcross: 0f, PinAlong: 0f });
    }

    /// <summary> His right hand rests on her shoulder where he put it, reaching out on its own switched off; he drags it to her waist. </summary>
    private static void MovedToAnotherPlace(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f, 0.94f);
        var (world, a, b) = FieldScene(one, two);
        a.Setup.Hugs = b.Setup.Hugs = false;
        foreach (var hand in a.Setup.Hands!)
            hand.Touch = false;
        var right = a.Setup.Hands[Right];
        (right.PinTo, right.PinSpot) = ("Brio Two", "Left shoulder");
        world.Run(120);
        var on = a.Hands[Right].Spot?.Setup.Name;
        (right.PinTo, right.PinSpot) = ("Brio Two", "Left side of the waist");
        var story = new List<string>();
        var reach = 0;
        var last = HandUse.None;
        for (var k = 0; k < 120; k++)
        {
            world.Frame();
            var hand = a.Hands[Right];
            if (hand.Use == HandUse.Reach)
                reach++;
            if (hand.Use != last)
                story.Add($"{k}:{hand.Use} ({hand.Spot?.Setup.Name ?? "-"})");
            last = hand.Use;
        }

        t.Check($"placed hand: dragged from her shoulder to her waist, reaching out off, it is told as placed all the way ({reach} frames as reaching out: {string.Join(" ", story)})",
            on == "Left shoulder" && reach == 0 && a.Hands[Right].Spot?.Setup.Name == "Left side of the waist" && a.Hands[Right].Use == HandUse.Placed);
    }

    /// <summary> Reaching out switched off on both hands, the user puts hands on places, lifts them and moves them while the two hug, step apart and come back. </summary>
    private static void NeverReachWithTouchOff(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f, 0.94f);
        var (world, a, _) = FieldScene(one, two);
        foreach (var hand in a.Setup.Hands!)
            hand.Touch = false;
        var right = a.Setup.Hands[Right];
        var left = a.Setup.Hands[Left];
        var sway = new IdleSway(two);
        var reach = new List<string>();
        for (var k = 0; k < 16 * 60; k++)
        {
            var s = k / 60f;
            switch (k)
            {
                case 60: (right.PinTo, right.PinSpot) = ("Brio Two", "Left shoulder"); break;
                case 180: (left.PinTo, left.PinSpot) = ("Brio Two", "Right side of the waist"); break;
                case 300: (right.PinTo, right.PinSpot) = ("Brio Two", "Head"); break;
                case 420: (left.PinTo, left.PinSpot) = ("Brio Two", "Left side of the waist"); break;
                case 540: (right.PinTo, right.PinSpot) = (string.Empty, string.Empty); break;
                case 660: (right.PinTo, right.PinSpot) = ("Brio Two", "Right shoulder"); break;
                case 780: (left.PinTo, left.PinSpot) = (string.Empty, string.Empty); break;
            }

            var z = s < 9f ? 0.40f : s < 11f ? 0.40f + 0.5f * MathF.Min(1f, (s - 9f) / 0.6f) : 0.90f - 0.5f * MathF.Min(1f, (s - 11f) / 0.6f);
            two.Place(new Vector3(0f, 0f, z), 180f, 0.94f);
            sway.Set(new Vector3(0f, 0f, 0.03f * MathF.Sin(2f * MathF.PI * s / 1.83f)));
            world.Frame();
            foreach (var hand in a.Hands)
            {
                if (hand.Use == HandUse.Reach)
                    reach.Add($"{s:F2} s {hand.Setup.Name}");
            }
        }

        t.Check($"placed hand: with reaching out off, no hand is ever told as reaching out, through putting, moving and lifting hands in and out of a hug ({reach.Count} hand-frames{(reach.Count > 0 ? ", first " + reach[0] : string.Empty)})",
            reach.Count == 0);
    }

    /// <summary> Two other players have each put a hand on the same place on him, his head. </summary>
    private static void SamePlace(T t, bool brioFirst)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0.12f, 0f, 0.32f), 180f, 1f);
        using var three = FakeCharacter.WithSockets(new Vector3(-0.12f, 0f, 0.32f), 180f, 1f);
        var world = new World { HandsEnabled = true, PlainHands = true };
        var a = world.Add(one, "Aria Vale");
        Member b, c;
        if (brioFirst)
        {
            b = world.Add(two, "Brio Two");
            c = world.Add(three, "Third");
        }
        else
        {
            c = world.Add(three, "Third");
            b = world.Add(two, "Brio Two");
        }

        PartTemplates.Set(a.Setup, PartTemplates.Head, true);
        var brioHand = b.Setup.Hands![Right];
        var thirdHand = c.Setup.Hands![Left];
        (brioHand.PinTo, brioHand.PinSpot) = ("Aria Vale", "Head");
        world.Run(120);
        var firstOn = b.Hands[Right].Spot?.Setup.Name;
        (thirdHand.PinTo, thirdHand.PinSpot) = ("Aria Vale", "Head");
        world.Run(60);
        var owners = new Owners();
        var hands = new[] { b.Hands[Right], c.Hands[Left] };
        var from = world.Notes.Count;
        for (var k = 0; k < 360; k++)
        {
            var back = k < 20 ? k / 20f : k < 50 ? 1f : k < 70 ? 1f - (k - 50) / 20f : 0f;
            two.Place(new Vector3(0.12f, 0f, 0.32f + 0.45f * back), 180f, 1f);
            world.Frame();
            owners.Sample(hands);
        }

        var notes = world.Notes.Skip(from).Where(n => n.Contains("Head", StringComparison.Ordinal)).ToList();
        var thirdTook = notes.Count(n => n.StartsWith("Third \"Left hand\" touches", StringComparison.Ordinal));
        var thirdLost = notes.Count(n => n.StartsWith("Third \"Left hand\" stops touching", StringComparison.Ordinal) || n.StartsWith("Third \"Left hand\" comes away", StringComparison.Ordinal));
        var brioBack = notes.Count(n => n.StartsWith("Brio Two \"Right hand\" touches", StringComparison.Ordinal));
        t.Check($"placed hand: two players' hands on one place, the first steps away and back ({(brioFirst ? "Brio Two" : "the third")} first in the scene): the place keeps the hand that took it (third took it {thirdTook}, lost it {thirdLost}, Brio Two's back on it {brioBack}; {string.Join(" | ", notes)})",
            firstOn == "Head" && thirdTook == 1 && thirdLost == 0 && brioBack == 0 && c.Hands[Left].Spot?.Setup.Name == "Head" && owners.Fights().Count == 0);
    }

    /// <summary> The log says why a placed hand came away: only "out of reach" when that is why. </summary>
    private static void WhyItCameAway(T t)
    {
        string Note(Action<World, Member, Member, FakeCharacter, FakeCharacter> change, string place = "Left shoulder", bool adultPlace = false)
        {
            using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
            using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f, 0.94f);
            var (world, a, b) = FieldScene(one, two);
            a.Setup.Hugs = b.Setup.Hugs = false;
            foreach (var hand in a.Setup.Hands!)
                hand.Touch = false;
            if (adultPlace)
                PartTemplates.Set(b.Setup, PartTemplates.Chest, true);
            var right = a.Setup.Hands[Right];
            (right.PinTo, right.PinSpot, right.PinAdult) = ("Brio Two", place, adultPlace);
            world.Run(120);
            if (a.Hands[Right].Spot?.Setup.Name != place)
                return "never on the place";

            var from = world.Notes.Count;
            change(world, a, b, one, two);
            world.Run(120);
            return world.Notes.Skip(from).FirstOrDefault(n => n.Contains("comes away", StringComparison.Ordinal)) ?? "no note";
        }

        var adult = Note((w, _, _, _, _) => w.Engine.AllowAdult = false, "Left side of the chest", adultPlace: true);
        var off = Note((_, _, b, _, _) => PartTemplates.Set(b.Setup, PartTemplates.Shoulders, false));
        var gone = Note((w, _, _, _, two) => w.Away.Add(two));
        var linking = Note((w, _, b, _, _) => { b.Kin = Kin.Other; w.Engine.LinkWith = LinkWith.PairsOnly; });
        var far = Note((_, _, _, _, two) => two.Place(new Vector3(0f, 0f, 1.4f), 180f, 0.94f));
        var self = Note((w, _, _, one, _) => w.Away.Add(one));
        t.Check($"placed hand: the log says why it came away: adult content off ({adult})", adult.EndsWith("(adult content off)", StringComparison.Ordinal));
        t.Check($"placed hand: the place switched off ({off})", off.EndsWith("(Brio Two switched the place off)", StringComparison.Ordinal));
        t.Check($"placed hand: the other not drawn ({gone})", gone.EndsWith("(Brio Two is not drawn)", StringComparison.Ordinal));
        t.Check($"placed hand: not one to link with ({linking})", linking.EndsWith("(not linking with Brio Two)", StringComparison.Ordinal));
        t.Check($"placed hand: and out of reach only when it is ({far})", far.EndsWith("(out of reach)", StringComparison.Ordinal));

        t.Check($"placed hand: the user's own character not drawn for two seconds ({self})", self.EndsWith("(Aria Vale is not drawn)", StringComparison.Ordinal));
        RedrawnSelf(t);
    }

    /// <summary> His own character is not drawn for half a second, his hand on her shoulder. </summary>
    private static void RedrawnSelf(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f, 0.94f);
        var (world, a, b) = FieldScene(one, two);
        a.Setup.Hugs = b.Setup.Hugs = false;
        foreach (var hand in a.Setup.Hands!)
            hand.Touch = false;
        (a.Setup.Hands[Right].PinTo, a.Setup.Hands[Right].PinSpot) = ("Brio Two", "Left shoulder");
        world.Run(120);
        var on = a.Hands[Right].Spot?.Setup.Name;
        var from = world.Notes.Count;
        world.Away.Add(one);
        world.Run(30);
        world.Away.Remove(one);
        world.Run(60);
        var notes = world.Notes.Skip(from).Where(n => !n.Contains(" found", StringComparison.Ordinal)).ToList();
        t.Check($"placed hand: his own character not drawn for half a second: the hand waits for him and is back on her shoulder, nothing in the log ({string.Join(" | ", notes)})",
            on == "Left shoulder" && notes.Count == 0 && a.Hands[Right].Spot?.Setup.Name == "Left shoulder" && a.Hands[Right].Weight > 0.99f);
    }
}
