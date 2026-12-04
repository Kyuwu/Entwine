using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Hands put on places (pins) next to a free hand that may hold them. Seen in the game (0.8.0.0): the user's
/// character had both hands put on the other's thighs, the other's left hand was free, and the right hand went
/// from the thigh to holding hands and back every two seconds or so, both hands leaving the thighs each time.
/// </summary>
internal static class PinTests
{
    private const int Right = 0;
    private const int Left = 1;

    public static void Run(T t)
    {
        foreach (var scene in Scenes)
        {
            var result = Play(scene, seconds: 12f, print: false);
            t.Check($"pins: {scene.Name}: a put-on hand is not traded with holding hands ({result.Switches} changes of owner in 12 s, {result.Takes} takes, {result.Stops} stops)",
                result.Switches <= scene.MostSwitches);
        }

        HugKeepsPins(t);
        HugFirst(t);
        WalkingAwayAndBack(t);
        TakenOnlyWithinReach(t);
    }

    /// <summary> A put-on hand stays where it was put through a hug; the hug goes on with the hands that are free. </summary>
    private static void HugKeepsPins(T t)
    {
        var s = Build(0.33f, hugsTwo: true);
        using var one = s.One;
        using var two = s.Two;
        s.World.Run(240);
        var (c, e) = (s.Chocola, s.Emi);
        t.Check($"pins: in a hug, the put-on hands stay on the thighs ({c.Hands[Right].Spot?.Setup.Name ?? "nothing"} {c.Hands[Right].Weight:F2}, {c.Hands[Left].Spot?.Setup.Name ?? "nothing"} {c.Hands[Left].Weight:F2})",
            c.Hands[Right].Spot?.Setup.Name == "Left thigh" && c.Hands[Left].Spot?.Setup.Name == "Right thigh" && c.Hands[Right].Weight > 0.9f && c.Hands[Left].Weight > 0.9f);
        t.Check($"pins: and the hug still comes in, the other's arms round ({c.HugWeight:F2}, {e.HugWeight:F2})",
            c.HugWeight > 0.9f && e.HugWeight > 0.9f && e.Hands.All(h => h.Hugging && h.Weight > 0.9f) && !s.World.Notes.Any(n => n.Contains("stops touching")));
    }

    /// <summary>
    /// A placed hand comes before a hug, also when the arm is round the other already: it comes out of the hug at the
    /// hug's own pace and goes to the place, while the other arm hugs on. Lifted again, it comes off the place and
    /// back round in the hug, easing in, without a jump either way.
    /// </summary>
    private static void HugFirst(T t)
    {
        var s = Build(0.33f, hugsTwo: true);
        using var one = s.One;
        using var two = s.Two;
        var right = s.Chocola.Setup.Hands![Right];
        var left = s.Chocola.Setup.Hands[Left];
        (right.PinTo, right.PinSpot, left.PinTo, left.PinSpot) = ("", "", "", "");
        s.World.Run(180);
        var hand = s.Chocola.Hands[Right];
        var hugging = hand.Hugging && hand.Weight > 0.9f;

        right.PinTo = "Emi";
        right.PinSpot = "Left thigh";
        var worst = 0f;
        var wrist = one.WorldNow("j_te_r");
        for (var k = 0; k < 90; k++)
        {
            s.World.Frame();
            var now = one.WorldNow("j_te_r");
            if (hand.Hugging || hand.Weight < 0.1f)
                worst = MathF.Max(worst, Vector3.Distance(now, wrist));
            wrist = now;
        }

        t.Check($"pins: a hand round the other in a hug goes to the place it is put on ({hugging}, {hand.Spot?.Setup.Name ?? "nothing"} {hand.Weight:F2}), the other arm hugs on ({s.Chocola.Hands[Left].Hugging})",
            hugging && hand.Spot?.Setup.Name == "Left thigh" && hand.Weight > 0.9f && s.Chocola.Hands[Left].Hugging && s.Chocola.Hands[Left].Weight > 0.9f);
        t.Check($"pins: and it leaves the hug without a jump ({worst * 100f:F1} cm a frame at most)", worst < 0.04f);

        right.PinTo = right.PinSpot = string.Empty;
        worst = 0f;
        for (var k = 0; k < 150; k++)
        {
            s.World.Frame();
            var now = one.WorldNow("j_te_r");
            worst = MathF.Max(worst, Vector3.Distance(now, wrist));
            wrist = now;
        }

        t.Check($"pins: lifted again, it goes back round in the hug ({hand.Hugging} {hand.Weight:F2}), easing in ({worst * 100f:F1} cm a frame at most)",
            hand.Hugging && hand.Weight > 0.99f && hand.Spot == null && worst < 0.04f);
    }

    /// <summary>
    /// The other walks a step back, so her thighs are well out of reach, then comes back. The hands come off once
    /// the thighs have stayed out of reach a moment, are free only once they are off, and go back when she does.
    /// </summary>
    private static void WalkingAwayAndBack(T t)
    {
        var s = Build(0.34f, hugsTwo: false);
        using var one = s.One;
        using var two = s.Two;
        var world = s.World;
        world.Run(60);
        var right = s.Chocola.Hands[Right];

        var from = world.Notes.Count;
        var frames = 0;
        var offAt = -1;
        var takenAt = -1;
        var takenWhileOn = false;
        for (; frames < 240; frames++)
        {
            two.Place(new Vector3(0f, 0f, 0.34f + 0.26f * MathF.Min(1f, frames / 30f)), 180f, 1.25f);
            world.Frame();
            if (offAt < 0 && right.Spot == null)
                offAt = frames;
            // Taken from either side: the other's hand takes this one as soon as the pairing says so.
            var other = s.Emi.Hands[Left];
            if (takenAt < 0 && (right.Partner != null || ReferenceEquals(other.Partner, right)))
            {
                takenAt = frames;
                takenWhileOn = right.Spot != null;
            }
        }

        var away = Ratio(right, s.Emi, "Left thigh");
        t.Check($"pins: stepping back so the thigh is out of reach ({away:F2} of the arm's reach), the hand comes off it after a moment ({offAt / 60f:F2} s)",
            away > LinkEngineStay && offAt >= (int)(LinkEngine.TakeAfter * 60f) && offAt < 120);
        t.Check($"pins: and only once it is off does it hold the hand next to it ({takenAt / 60f:F2} s, still on the thigh: {takenWhileOn})",
            takenAt > offAt && !takenWhileOn && takenAt - offAt >= (int)(LinkEngine.TakeAfter * 60f) - 1);

        // Back where she was: the hand goes back on the thigh, and lets go of the hand it held.
        for (frames = 0; frames < 180; frames++)
        {
            two.Place(new Vector3(0f, 0f, 0.60f - 0.26f * MathF.Min(1f, frames / 30f)), 180f, 1.25f);
            world.Frame();
        }

        t.Check($"pins: back within reach, the hand goes back on the thigh ({right.Spot?.Setup.Name ?? "nothing"}, {right.Weight:F2})",
            right.Spot?.Setup.Name == "Left thigh" && right.Partner == null && right.Weight > 0.5f && s.Emi.Hands[Left].Partner == null);
        t.Check("pins: each change said once", world.Notes.Skip(from).Count(n => n.Contains("Chocola \"Right hand\" stops touching")) == 1);
    }

    /// <summary> Between "within reach" and "well out of reach": a hand that rests there stays, a hand that is not there is not taken. </summary>
    private static void TakenOnlyWithinReach(T t)
    {
        var s = Build(0.34f, hugsTwo: false);
        using var one = s.One;
        using var two = s.Two;
        s.World.Run(60);
        var right = s.Chocola.Hands[Right];

        // Half a step back: past the arm's reach, short of well out of it.
        two.Place(new Vector3(0f, 0f, 0.44f), 180f, 1.25f);
        s.World.Run(120);
        var ratio = Ratio(right, s.Emi, "Left thigh");
        t.Check($"pins: a little out of reach ({ratio:F2}), the hand stays the thigh's, and holds no hand", ratio is > 1.05f and < LinkEngineStay && right.Spot?.Setup.Name == "Left thigh" && right.Partner == null);

        // The same distance for a hand that was not there yet: it is not taken, and stays free to hold.
        var fresh = Build(0.44f, hugsTwo: false);
        using var three = fresh.One;
        using var four = fresh.Two;
        fresh.World.Run(120);
        t.Check("pins: at that distance a hand that was not on the thigh yet is not put there, and holds the hand next to it",
            fresh.Chocola.Hands[Right].Spot == null && fresh.Chocola.Hands[Right].Partner != null);
    }

    // How far past its reach an arm keeps a put-on hand: the stay factor of the engine.
    private const float LinkEngineStay = 1.25f;

    /// <summary> Prints what happens frame by frame, for reading the mechanism. Run with "pins". </summary>
    public static void Probe()
    {
        foreach (var scene in Scenes)
            Play(scene, seconds: 12f, print: true);
    }

    /// <summary> Tries a range of distances and sways and prints a line of notes for each. Run with "pinscan". </summary>
    public static void Scan()
    {
        for (var d = 0.355f; d <= 0.421f; d += 0.005f)
        for (var a = 0.03f; a <= 0.071f; a += 0.005f)
        {
            var notes = new List<string>();
            var result = Play(new Scene($"d {d:F2} sway {a:F2}", d, 1.25f, a, 1.83f, false, 0), 8f, false, notes);
            Console.WriteLine($"d {d:F2} sway {a:F2}: {result.Switches} switches | " + string.Join(" | ", notes));
        }
    }

    internal sealed record Scene(string Name, float Distance, float Scale, float Sway, float Period, bool HugsTwo, int MostSwitches);

    // The other one stands facing the user's character, a little taller, so that her thighs are within reach of a
    // hanging arm only just: the arm is nearly straight. "Sway" is how far her body moves to and fro with her idle
    // animation, in metres, and "Period" how long one sway takes.
    internal static readonly Scene[] Scenes =
    [
        new("still, thighs well in reach", 0.26f, 1.25f, 0f, 1.8f, false, 0),
        new("still, thighs at the edge of reach", 0.355f, 1.25f, 0f, 1.8f, false, 0),
        new("idle sway of 5 cm about the edge of reach, as in the game", 0.39f, 1.25f, 0.05f, 1.83f, false, 0),
        new("the same sway, hugs on for both", 0.39f, 1.25f, 0.05f, 1.83f, true, 2),
    ];

    internal readonly record struct Result(int Switches, int Takes, int Stops);

    internal sealed record Setup(World World, Member Chocola, Member Emi, FakeCharacter One, FakeCharacter Two);

    /// <summary> The two characters, facing each other, with the settings the user had during the test. </summary>
    internal static Setup Build(float distance, bool hugsTwo, float scale = 1.25f)
    {
        var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, distance), 180f, scale);
        var world = new World { HandsEnabled = true };

        // The user's character, with the user's settings during the test.
        var chocola = world.Add(one, "Chocola");
        chocola.IsLocal = true;
        chocola.Setup.Hugs = true;
        chocola.Setup.Plugs = [];
        var right = chocola.Setup.Hands![Right];
        var left = chocola.Setup.Hands[Left];
        right.GrabDistance = 0.6f;
        left.GrabDistance = 0.2f;
        foreach (var hand in chocola.Setup.Hands)
        {
            hand.Touch = true;
            hand.TouchDistance = 0.2f;
        }

        right.PinTo = "Emi";
        right.PinSpot = "Left thigh";
        left.PinTo = "Emi";
        left.PinSpot = "Right thigh";

        // The friend: her setup as her player sent it, places on her thighs, her own hands free and as they come.
        var emi = world.Add(two, "Emi");
        emi.Kin = Kin.Pair;
        emi.Setup.Hugs = hugsTwo;
        PartTemplates.Set(emi.Setup, PartTemplates.Thighs, true);
        PartTemplates.Set(chocola.Setup, PartTemplates.Thighs, true);
        PartTemplates.Set(chocola.Setup, PartTemplates.Waist, true);
        return new Setup(world, chocola, emi, one, two);
    }

    internal static Result Play(Scene scene, float seconds, bool print, List<string>? brief = null)
    {
        var s = Build(scene.Distance, scene.HugsTwo, scene.Scale);
        using var one = s.One;
        using var two = s.Two;
        var (world, chocola, emi) = (s.World, s.Chocola, s.Emi);
        var frames = (int)(seconds * 60f);
        var notesBefore = 0;
        var owners = new Dictionary<HandState, string>();
        var switches = 0;
        for (var k = 0; k < frames; k++)
        {
            // Starting at her closest, so the hands are on her thighs first, as in the game.
            var sway = -scene.Sway * MathF.Cos(2f * MathF.PI * k / 60f / scene.Period);
            two.Place(new Vector3(0f, 0f, scene.Distance + sway), 180f, scene.Scale);
            world.Frame();

            // Who has each of the three hands that matter: nobody, a place, a hand, or a hug.
            foreach (var hand in new[] { chocola.Hands[Right], chocola.Hands[Left], emi.Hands[Left] })
            {
                var owner = hand.Spot != null ? $"place {hand.Spot.Setup.Name}" : hand.Partner != null ? $"hand {hand.Partner.Owner.Label} {hand.Partner.Setup.Name}" : hand.Hugging && hand.Weight > 0f ? "hug" : "free";
                if (owners.TryGetValue(hand, out var was) && was != owner && k > 30)
                    switches++;
                owners[hand] = owner;
            }

            if (brief != null)
            {
                for (var n = notesBefore; n < world.Notes.Count; n++)
                {
                    var note = world.Notes[n];
                    if (note.Contains(" found"))
                        continue;
                    brief.Add($"{k / 60f:F2} " + note.Replace("Chocola", "C").Replace("Emi", "E").Replace("\"Right hand\"", "R").Replace("\"Left hand\"", "L").Replace("touches", "on").Replace("stops touching", "off").Replace("lets go of", "drops").Replace(" thigh\"", "\""));
                }
            }

            if (print)
            {
                for (var n = notesBefore; n < world.Notes.Count; n++)
                {
                    var r = chocola.Hands[Right];
                    var l = chocola.Hands[Left];
                    Console.WriteLine($"  {k / 60f,6:F3} s  {world.Notes[n]}   [reach used: right {Ratio(r, emi, "Left thigh"):F3}, left {Ratio(l, emi, "Right thigh"):F3}; weights R {r.Weight:F2} L {l.Weight:F2} Emi-L {emi.Hands[Left].Weight:F2}]");
                }
            }

            notesBefore = world.Notes.Count;
        }

        var takes = world.Notes.Count(n => n.Contains(" takes "));
        var stops = world.Notes.Count(n => n.Contains("stops touching"));
        if (print)
        {
            var r = chocola.Hands[Right];
            Console.WriteLine($"{scene.Name}: {switches} changes of owner after the first half second, {takes} takes, {stops} stops; right hand reach used {Ratio(r, emi, "Left thigh"):F3} at the end");
            Console.WriteLine();
        }

        return new Result(switches, takes, stops);
    }

    /// <summary> How far the place is from the hand's shoulder, as a share of how far the arm reaches. </summary>
    private static float Ratio(HandState hand, Member other, string spot)
    {
        var place = other.Spots.FirstOrDefault(s => s.Setup.Name == spot);
        return place == null || hand.ReachWorld <= 0f ? float.NaN : Vector3.Distance(hand.ShoulderWorld, place.WorldPos) / hand.ReachWorld;
    }
}
