using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using static Entwine.Tests.SceneKit;

namespace Entwine.Tests;

/// <summary>
/// A hand the user put on a place while the place's owner is not drawn for a moment, as while the game redraws her
/// (common with sync plugins). The hand stays where it last went, as strong as it was, and goes back onto the place
/// once she is drawn again; if she does not come back, it comes away at the pace of letting go. It never drops to
/// the animation in one frame (before: 57 cm in one frame). From the second review.
/// </summary>
internal static class PlacedRedrawTests
{
    public static void Run(T t)
    {
        OwnerRedrawn(t, hugging: false);
        OwnerRedrawn(t, hugging: true);
        OwnerRedrawnElsewhere(t);
        OwnerGoneForGood(t);
    }

    /// <summary> His left hand on the third's right shoulder, she beside him; with <paramref name="hugging"/> he hugs Emi meanwhile. </summary>
    private static (World World, Member A, Member C) Scene(FakeCharacter one, FakeCharacter two, FakeCharacter three, bool hugging)
    {
        var (world, a, b) = FieldScene(one, two);
        if (!hugging)
            a.Setup.Hugs = b.Setup.Hugs = false;
        var c = world.Add(three, "Third");
        c.Setup.Hugs = false;
        PartTemplates.Set(c.Setup, PartTemplates.Shoulders, true);
        foreach (var hand in a.Setup.Hands!)
            hand.Touch = false;
        (a.Setup.Hands[Left].PinTo, a.Setup.Hands[Left].PinSpot) = ("Third", "Right shoulder");
        return (world, a, c);
    }

    /// <summary> She is not drawn for a fifth of a second: his arm stays put (nothing of his moves more than 4 cm in a frame) and the hand is still on her shoulder after, with no note. </summary>
    private static void OwnerRedrawn(T t, bool hugging)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, hugging ? 0.40f : 3f), 180f, 0.94f);
        using var three = FakeCharacter.WithSockets(new Vector3(0.42f, 0f, 0.05f), 270f, 1f);
        var (world, a, _) = Scene(one, two, three, hugging);
        world.Run(300);
        var placed = a.Hands[Left].Spot?.Setup.Name == "Right shoulder" && a.Hands[Left].Weight > 0.99f;
        var hugged = !hugging || a.HugWeight > 0.99f;
        var his = new Jumps(one, UpperBody);
        his.Sample();
        var from = world.Notes.Count;
        var lowest = 1f;
        for (var k = 0; k < 240; k++)
        {
            if (k == 20)
                world.Away.Add(three);
            if (k == 32)
                world.Away.Remove(three);
            world.Frame();
            his.Sample();
            lowest = MathF.Min(lowest, a.Hands[Left].Weight);
        }

        var (name, most, at) = his.Max();
        var notes = world.Notes.Skip(from).Where(n => !n.Contains(" found", StringComparison.Ordinal)).ToList();
        t.Check($"placed redraw: {(hugging ? "hugging Emi, " : string.Empty)}his left hand on the third's shoulder, she is not drawn for 0.2 s: his arm stays put ({name} {most * 100f:F1} cm a frame at most, at {at}; the hand at least {lowest:F2} strong), still on her shoulder after, nothing in the log ({string.Join(" | ", notes)})",
            placed && hugged && most < 0.04f && lowest > 0.99f && notes.Count == 0 && a.Hands[Left].Spot?.Setup.Name == "Right shoulder" && a.Hands[Left].Weight > 0.99f && (!hugging || a.HugWeight > 0.99f));
    }

    /// <summary> Drawn again after a fifth of a second 25 cm further along: the hand goes over to her shoulder at an arm's pace, without a jump or a kick. </summary>
    private static void OwnerRedrawnElsewhere(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 3f), 180f, 0.94f);
        using var three = FakeCharacter.WithSockets(new Vector3(0.42f, 0f, 0.05f), 270f, 1f);
        var (world, a, _) = Scene(one, two, three, hugging: false);
        world.Run(300);
        var his = new Jumps(one, Arms);
        his.Sample();
        for (var k = 0; k < 240; k++)
        {
            if (k == 20)
            {
                world.Away.Add(three);
                three.Place(new Vector3(0.40f, 0f, 0.30f), 250f, 1f);
            }

            if (k == 32)
                world.Away.Remove(three);
            world.Frame();
            his.Sample();
        }

        var (name, most, at) = his.Max();
        var (kickName, kick, kickAt) = his.MaxKick();
        var hand = a.Hands[Left];
        var on = hand.Spot != null ? Vector3.Distance(hand.ShownGripWorld, hand.MeetWorld) : 1f;
        t.Check($"placed redraw: drawn again 25 cm further along, the hand goes over to her shoulder at an arm's pace ({name} {most * 100f:F1} cm a frame at most, at {at}; kick {kickName} {kick * 100f:F1} at {kickAt}; {on * 100f:F1} cm off the place after)",
            most < 0.04f && kick < 0.02f && hand.Spot?.Setup.Name == "Right shoulder" && hand.Weight > 0.99f && on < 0.03f);
    }

    /// <summary>
    /// She is not drawn and does not come back: the hand waits as long as a hug does (a second), then comes away from
    /// where it waited at the pace of letting go, never in one frame, and the log says why.
    /// </summary>
    private static void OwnerGoneForGood(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 3f), 180f, 0.94f);
        using var three = FakeCharacter.WithSockets(new Vector3(0.42f, 0f, 0.05f), 270f, 1f);
        var (world, a, _) = Scene(one, two, three, hugging: false);
        world.Run(300);
        var his = new Jumps(one, Arms);
        his.Sample();
        var from = world.Notes.Count;
        world.Away.Add(three);
        var keptFor = 0;
        for (var k = 0; k < 240; k++)
        {
            world.Frame();
            his.Sample();
            if (a.Hands[Left].Weight > 0.99f)
                keptFor = k + 1;
        }

        var (name, most, at) = his.Max();
        var note = world.Notes.Skip(from).FirstOrDefault(n => n.Contains("comes away", StringComparison.Ordinal)) ?? "no note";
        t.Check($"placed redraw: she goes for good, the hand waits {keptFor / 60f:F2} s, then comes away without a jump ({name} {most * 100f:F1} cm a frame at most, at {at}), the log says why ({note}), his arm back as the animation has it",
            keptFor >= 55 && keptFor <= 65 && most < 0.04f && note.EndsWith("(Third is not drawn)", StringComparison.Ordinal) && a.Hands[Left].Weight == 0f && one.PoseIsUntouched(out _));
    }
}
