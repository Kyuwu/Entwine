using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Found in the field (0.8.0.0, two players with hugs on, face to face): hugs that end and begin again while the
/// two stand still, and hands that take hold in the very frame a hug ends or a moment before it begins. The first
/// body stands at the origin facing +Z with the user's hand settings: right hand grabs at 0.6 m, left at 0.2 m,
/// both reach out to touch at 0.2 m. The second is a little smaller, as the friend's character is.
/// </summary>
internal static class HugHandOverTests
{
    private const int Right = 0;
    private const int Left = 1;

    /// <summary> Print the frame-by-frame story of each case instead of only checking it. </summary>
    public static bool Verbose;

    public static void Run(T t)
    {
        SwayWhenClose(t);
        WalkUp(t);
        HugsSwitchedOff(t);
        TurnsAway(t);
        SetupArrivesAgain(t);
        AwayForAMoment(t);
        PlacedDuringHug(t);
    }

    private static (World World, Member A, Member B) Scene(FakeCharacter one, FakeCharacter two, float otherGrab = 0.2f)
    {
        var world = new World { HandsEnabled = true, PlainHands = true };
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        a.Setup.Hugs = b.Setup.Hugs = true;
        a.Setup.Hands![Right].GrabDistance = 0.6f;
        a.Setup.Hands[Left].GrabDistance = 0.2f;
        foreach (var hand in a.Setup.Hands)
        {
            hand.Touch = true;
            hand.TouchDistance = 0.2f;
        }

        foreach (var hand in b.Setup.Hands!)
            hand.GrabDistance = otherGrab;
        return (world, a, b);
    }

    /// <summary> Moves every bone but the root, as an idle animation sways the body; the character itself stays put. </summary>
    private sealed class Sway
    {
        private readonly List<(FakeBone Bone, Vector3 Pos)> rest = new();

        public Sway(FakeCharacter body)
        {
            foreach (var partial in body.Partials)
            {
                foreach (var bone in partial.Bones)
                {
                    if (bone.Name != "n_root")
                        rest.Add((bone, bone.Pos));
                }
            }
        }

        public void Set(Vector3 model)
        {
            foreach (var (bone, pos) in rest)
                bone.Pos = pos + model;
        }
    }

    private static int Count(World world, string prefix, int from = 0) => world.Notes.Skip(from).Count(n => n.StartsWith(prefix, StringComparison.Ordinal));

    private static void Story(string title, World world, int from = 0)
    {
        if (!Verbose)
            return;

        Console.WriteLine($"-- {title}");
        foreach (var note in world.Notes.Skip(from))
        {
            if (note.Contains(" hug") || note.Contains(" takes ") || note.Contains(" lets go of ") || note.Contains("touch"))
                Console.WriteLine($"   {note}");
        }
    }

    /// <summary>
    /// (1) Two who walked right into each other, the friend a little to one side, and an idle animation that sways
    /// the friend's body 4 cm to and fro every 3.8 seconds. Nobody moves.
    /// </summary>
    private static void SwayWhenClose(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0.10f, 0f, 0.06f), 180f, 0.94f);
        var (world, a, _) = Scene(one, two);
        var sway = new Sway(two);
        var frames = 60 * 16;
        var ends = new List<float>();
        var starts = new List<float>();
        var holdsAt = new List<float>();
        for (var k = 0; k < frames; k++)
        {
            var seconds = k / 60f;
            sway.Set(new Vector3(0f, 0f, 0.04f * MathF.Sin(2f * MathF.PI * seconds / 3.8f)));
            var before = world.Notes.Count;
            world.Frame();
            foreach (var note in world.Notes.Skip(before))
            {
                if (note.StartsWith("One lets go of the hug with Two", StringComparison.Ordinal))
                    ends.Add(seconds);
                else if (note == "One hugs Two")
                    starts.Add(seconds);
                else if (note.StartsWith("One \"", StringComparison.Ordinal) && note.Contains(" takes ") && starts.Count > 0)
                    holdsAt.Add(seconds);
            }
        }

        if (Verbose)
            Console.WriteLine($"-- sway when close: hugs at {string.Join(", ", starts.Select(s => s.ToString("F2")))} s; ends at {string.Join(", ", ends.Select(s => s.ToString("F2")))} s; holds at {string.Join(", ", holdsAt.Select(s => s.ToString("F2")))} s");
        t.Check($"hug hand-over: a 4 cm idle sway does not end a hug between two standing close ({starts.Count} starts, {ends.Count} ends in 16 s)",
            starts.Count == 1 && ends.Count == 0 && a.HugWeight > 0.9f);
        t.Check($"hug hand-over: and once the hug has begun, no hold forms in between, only to be dropped when the hug comes back ({holdsAt.Count} holds)", holdsAt.Count == 0);
    }

    /// <summary>
    /// (2) Walking up to each other: the right hand reaches 0.6 m, so the hands come within reach before the chests
    /// are close enough to hug. Once a hug is on its way, nothing new takes hold, and a hold made before lets go
    /// before the arms go round. (Two about to hug no longer take hold at all on the way: HugSteadyTests.)
    /// </summary>
    private static void WalkUp(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 1.1f), 180f, 0.94f);
        var (world, a, b) = Scene(one, two);
        var hugAt = -1;
        var holdAfterDue = 0;
        var overlap = 0;
        var dueAt = -1;
        for (var k = 0; k < 240; k++)
        {
            var z = MathF.Max(0.40f, 1.1f - 0.4f * k / 60f);
            two.Place(new Vector3(0f, 0f, z), 180f, 0.94f);
            if (dueAt < 0 && Vector3.Distance(one.WorldNow("j_sebo_b"), two.WorldNow("j_sebo_b")) < LinkEngine.HugDistance)
                dueAt = k;
            var before = world.Notes.Count;
            world.Frame();
            foreach (var note in world.Notes.Skip(before))
            {
                if (note == "One hugs Two" && hugAt < 0)
                    hugAt = k;
                if (note.Contains(" takes ") && dueAt >= 0)
                    holdAfterDue++;
            }

            if (a.HugWeight > 0f && a.Hands.Any(h => h.Partner != null && h.Weight > 0.02f))
                overlap++;
        }

        Story("walk up", world);
        t.Check($"hug hand-over: walking up to a hug, nothing takes hold once the hug is on its way ({holdAfterDue} holds after frame {dueAt}, hug at frame {hugAt})",
            hugAt > 0 && holdAfterDue == 0);
        t.Check($"hug hand-over: a hold made before lets go before the arms go round ({overlap} frames of both)", overlap == 0 && a.HugWeight > 0.9f && b.HugWeight > 0.9f);
    }

    /// <summary> (2) The user switches hugs off mid-hug, the hands all within grab distance of the other's. </summary>
    private static void HugsSwitchedOff(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f, 0.94f);
        var (world, a, _) = Scene(one, two, otherGrab: 0.6f);
        world.Run(240);
        var hugged = a.HugWeight > 0.99f;
        var from = world.Notes.Count;
        a.Setup.Hugs = false;
        var endAt = -1;
        var takes = new List<int>();
        var worst = 0f;
        var wrist = one.WorldNow("j_te_r");
        for (var k = 0; k < 180; k++)
        {
            var before = world.Notes.Count;
            world.Frame();
            foreach (var note in world.Notes.Skip(before))
            {
                if (note.StartsWith("One lets go of the hug with Two", StringComparison.Ordinal))
                    endAt = k;
                if (note.Contains(" takes "))
                    takes.Add(k);
            }

            var now = one.WorldNow("j_te_r");
            worst = MathF.Max(worst, Vector3.Distance(now, wrist));
            wrist = now;
        }

        Story("hugs switched off", world, from);
        var gap = takes.Count > 0 && endAt >= 0 ? takes.Min() - endAt : -1;
        t.Check($"hug hand-over: switching hugs off, no hand takes hold in the frame the hug ends ({takes.Count} holds, the first {gap} frames after the hug ended)",
            hugged && endAt >= 0 && takes.Count > 0 && gap >= (int)(LinkEngine.TakeAfter * 60f));
        t.Check($"hug hand-over: and the right wrist never jumps ({worst * 100f:F1} cm a frame at most)", worst < 0.04f);
    }

    /// <summary> (2) The hug ends because the friend turns away; her hand is within reach of a place on the user. </summary>
    private static void TurnsAway(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f, 0.94f);
        var (world, a, b) = Scene(one, two, otherGrab: 0.6f);
        world.Run(240);
        var from = world.Notes.Count;
        var endAt = -1;
        var linkAt = -1;
        for (var k = 0; k < 240; k++)
        {
            // Turns half round over a second and a half, and stays so.
            two.Place(new Vector3(0f, 0f, 0.40f), 180f - MathF.Min(1f, k / 90f) * 100f, 0.94f);
            var before = world.Notes.Count;
            world.Frame();
            foreach (var note in world.Notes.Skip(before))
            {
                if (note.StartsWith("One lets go of the hug with Two", StringComparison.Ordinal))
                    endAt = k;
                if ((note.Contains(" takes ") || note.Contains(" touches ")) && linkAt < 0 && endAt >= 0)
                    linkAt = k;
            }
        }

        Story("turns away", world, from);
        t.Check($"hug hand-over: turning away ends the hug, and no hand takes hold in that same frame (ended at frame {endAt}, first new link at {linkAt})",
            endAt >= 0 && (linkAt < 0 || linkAt - endAt >= (int)(LinkEngine.TakeAfter * 60f)) && b.HugPartner == null);
    }

    /// <summary> (1) A pair's setup arrives again, as a fresh copy, every second and a half during a hug. </summary>
    private static void SetupArrivesAgain(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f, 0.94f);
        var (world, a, b) = Scene(one, two);
        world.Run(240);
        var from = world.Notes.Count;
        for (var round = 0; round < 8; round++)
        {
            var sent = b.Setup;
            if (round == 3)
            {
                sent = Fresh(b.Setup);
                PartTemplates.Set(sent, PartTemplates.Chest, true);
            }
            else if (round == 5)
            {
                sent = Fresh(b.Setup);
                sent.Hands!.Reverse();
            }

            ShareCode.TryDecode(ShareCode.EncodeForPairs(sent), out var copy, out _);
            b.Setup = copy;

            // The user's own setup is handed over afresh too, as the window does on every change.
            a.Setup = Fresh(a.Setup);
            world.Run(90);
        }

        Story("setup arrives again", world, from);
        t.Check($"hug hand-over: a pair's setup arriving again, as a fresh copy, does not end the hug ({Count(world, "One lets go of the hug", from)} ends)",
            Count(world, "One lets go of the hug", from) == 0 && a.HugWeight > 0.99f && b.HugWeight > 0.99f);
    }

    private static CharacterSetup Fresh(CharacterSetup setup)
    {
        ShareCode.TryDecode(ShareCode.Encode(setup), out var copy, out _);
        return copy;
    }

    /// <summary> (1) The user's character is redrawn mid-hug: for a fifth of a second it has no skeleton. </summary>
    private static void AwayForAMoment(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f, 0.94f);
        var (world, a, b) = Scene(one, two, otherGrab: 0.6f);
        world.Run(240);
        var from = world.Notes.Count;
        world.Away.Add(one);
        world.Run(12);
        world.Away.Remove(one);
        var holds = 0;
        for (var k = 0; k < 120; k++)
        {
            world.Frame();
            holds += a.Hands.Count(h => h.Partner != null);
        }

        Story("away for a moment", world, from);
        t.Check($"hug hand-over: a fifth of a second without a skeleton does not end the hug ({Count(world, "One lets go of the hug", from)} ends, {Count(world, "One hugs", from)} new starts)",
            Count(world, "One lets go of the hug", from) == 0 && a.HugWeight > 0.9f && b.HugWeight > 0.9f);
        t.Check($"hug hand-over: and no hand takes hold meanwhile ({holds} hand-frames holding)", holds == 0);
    }

    /// <summary> Candidate order: a hand the user puts on a place outranks the hug. </summary>
    private static void PlacedDuringHug(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f, 0.94f);
        var (world, a, b) = Scene(one, two);
        PartTemplates.Set(b.Setup, PartTemplates.Shoulders, true);
        world.Run(240);
        var hugged = a.HugWeight > 0.99f && a.Hands[Right].Hugging;
        a.Setup.Hands![Right].PinTo = "Two";
        a.Setup.Hands[Right].PinSpot = "Left shoulder";
        var worst = 0f;
        var wrist = one.WorldNow("j_te_r");
        for (var k = 0; k < 120; k++)
        {
            world.Frame();
            // Coming out of the hug and the frames around the change; how fast it then reaches the place is the
            // touch's own business.
            var now = one.WorldNow("j_te_r");
            if (a.Hands[Right].Hugging || a.Hands[Right].Weight < 0.1f)
                worst = MathF.Max(worst, Vector3.Distance(now, wrist));
            wrist = now;
        }

        Story("placed during hug", world);
        t.Check($"hug hand-over: a hand placed during a hug goes onto the place ({a.Hands[Right].Spot?.Setup.Name ?? "nothing"}, {a.Hands[Right].Weight:F2}), the other arm stays round",
            hugged && a.Hands[Right].Spot?.Setup.Name == "Left shoulder" && a.Hands[Right].Weight > 0.9f && a.Hands[Left].Hugging && a.HugPartner == b);
        t.Check($"hug hand-over: and it leaves the hug without a jump ({worst * 100f:F1} cm a frame at most)", worst < 0.04f);
    }
}
