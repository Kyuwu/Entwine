using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using static Entwine.Tests.SceneKit;

namespace Entwine.Tests;

/// <summary>
/// A hand the user put on a place, while that place comes as close to the hand's own shoulder as an arm folds, or
/// passes right through it: two characters can stand inside each other, and a placed hand outranks a hug, so it
/// happens. The way from the shoulder to the place may then turn right round from one frame to the next; the arm
/// must not follow it round (before: up to 50 cm in one frame at full strength). From the second review.
/// </summary>
internal static unsafe class ShoulderFoldTests
{
    public static void Run(T t)
    {
        WalksRoundClose(t, hugging: false);
        WalksRoundClose(t, hugging: true);
        foreach (var hugging in new[] { false, true })
        {
            foreach (var beside in new[] { 0f, 0.05f })
                ThroughTheShoulder(t, hugging, beside);
        }

        StandsBeside(t);
    }

    /// <summary> Emi with her shoulders offered, a third with hugs on in front of him when <paramref name="hugging"/>. </summary>
    private static (World World, Member A, Member B) Scene(FakeCharacter one, FakeCharacter two, FakeCharacter three, bool hugging)
    {
        var (world, a, b) = FieldScene(one, two);
        var c = world.Add(three, "Third");
        c.Setup.Hugs = hugging;
        b.Setup.Hugs = false;
        if (!hugging)
            a.Setup.Hugs = false;
        foreach (var hand in a.Setup.Hands!)
            hand.Touch = false;
        (a.Setup.Hands[Left].PinTo, a.Setup.Hands[Left].PinSpot) = ("Emi", "Right shoulder");
        return (world, a, b);
    }

    /// <summary>
    /// As in the review's fuzz: his left hand on her right shoulder; she walks from his left side round toward his
    /// front, close, turning, so her shoulder passes within 2 cm of his. His elbow and wrist never move more than 6 cm
    /// in a frame, and the hand is back on her shoulder once she is past.
    /// </summary>
    private static void WalksRoundClose(T t, bool hugging)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0.43f, 0f, -0.04f), 299.4f, 0.94f);
        using var three = FakeCharacter.WithSockets(hugging ? new Vector3(0.099f, 0f, 0.424f) : new Vector3(0f, 0f, 3f), 221.8f, 1.05f);
        var (world, a, _) = Scene(one, two, three, hugging);
        world.Run(240);
        var hugged = !hugging || (a.HugPartner?.Label == "Third" && a.HugWeight > 0.99f);
        var placed = a.Hands[Left].Spot?.Setup.Name == "Right shoulder" && a.Hands[Left].Weight > 0.99f;
        var his = new Jumps(one, ("j_ude_b_l", 0), ("j_te_l", 0));
        his.Sample();
        var pos = new Vector3(0.43f, 0f, -0.04f);
        var yaw = 299.4f;
        var closest = 1f;
        for (var k = 0; k < 150; k++)
        {
            if (k < 60)
            {
                pos += new Vector3(-0.0098f, 0f, 0.0089f);
                yaw -= 2f;
            }

            two.Place(pos, yaw, 0.94f);
            world.Frame();
            his.Sample();
            var spot = a.Hands[Left].Spot;
            if (spot != null)
                closest = MathF.Min(closest, Vector3.Distance(spot.WorldPos, a.Hands[Left].ShoulderWorld));
        }

        var (name, most, at) = his.Max();
        var hand = a.Hands[Left];
        t.Check($"shoulder fold: his left hand on her shoulder as she walks round close in front ({(hugging ? "hugging a third" : "no hug")}), her shoulder {closest * 100f:F1} cm from his at the closest: the arm does not thrash ({name} {most * 100f:F1} cm a frame at most, at {at}) and is back on her shoulder after",
            hugged && placed && closest < (hugging ? 0.03f : 0.09f) && most < 0.06f && hand.Spot?.Setup.Name == "Right shoulder" && hand.Weight > 0.99f && Vector3.Distance(hand.ShownGripWorld, hand.MeetWorld) < 0.03f);
    }

    /// <summary>
    /// The place passes right through his shoulder (or 5 cm beside it), at walking pace, from in front and to his left
    /// on into him, with and without his upper body leaning into a hug: the arm never moves more than 6 cm in a frame,
    /// nor kicks by more than 4.
    /// </summary>
    private static void ThroughTheShoulder(T t, bool hugging, float beside)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0.50f, 0f, 0.30f), 240f, 0.94f);
        using var three = FakeCharacter.WithSockets(hugging ? new Vector3(-0.05f, 0f, 0.40f) : new Vector3(0f, 0f, 3f), 185f, 1f);
        var (world, a, b) = Scene(one, two, three, hugging);
        world.Run(240);
        var spot = b.Spots.First(s => s.Setup.Name == "Right shoulder");

        // Where her place sits from her root, so she can be walked to put it on any point; and the line it goes along.
        var offset = spot.WorldPos - (Vector3)two.Skel->Transform.Position;
        var shoulder = a.Hands[Left].ShoulderWorld;
        var start = new Vector3(0.30f, 0f, 0.25f);
        var way = Vector3.Normalize(start);
        var across = new Vector3(way.Z, 0f, -way.X) * beside;
        Vector3 Root(float along)
        {
            var at = shoulder + start + across - way * along;
            return new Vector3(at.X - offset.X, 0f, at.Z - offset.Z);
        }

        two.Place(Root(0f), 240f, 0.94f);
        world.Run(240);
        var placed = a.Hands[Left].Spot == spot && a.Hands[Left].Weight > 0.99f;
        var hugged = !hugging || (a.HugPartner?.Label == "Third" && a.HugWeight > 0.99f);
        var his = new Jumps(one, ("j_ude_b_l", 0), ("j_te_l", 0));
        his.Sample();
        var closest = 1f;
        for (var k = 0; k < 150; k++)
        {
            // From 39 cm out, through (or by) the shoulder, on to 39 cm past it, at 0.8 m/s.
            two.Place(Root(MathF.Min(k / 60f * 0.8f, 0.78f)), 240f, 0.94f);
            world.Frame();
            his.Sample();
            var flat = spot.WorldPos - a.Hands[Left].ShoulderWorld;
            flat.Y = 0f;
            closest = MathF.Min(closest, flat.Length());
        }

        var (name, most, frame) = his.Max();
        var (kickName, kick, kickAt) = his.MaxKick();
        t.Check($"shoulder fold: her shoulder passes {(beside > 0f ? "just beside" : "right through")} his own ({closest * 100f:F1} cm at the closest seen from above, {(hugging ? "hugging a third" : "no hug")}): his arm does not thrash ({name} {most * 100f:F1} cm a frame at most, at {frame}; kick {kickName} {kick * 100f:F1} at {kickAt})",
            placed && hugged && closest < 0.03f + beside && most < 0.06f && kick < 0.04f);
    }

    /// <summary>
    /// Hugging a third with one arm, his other hand on Emi's shoulder; Emi stands still, swaying a little, at many
    /// places round his side, close or a little further, turned three ways. The placed arm never thrashes.
    /// </summary>
    private static void StandsBeside(T t)
    {
        var bad = new List<string>();
        var runs = 0;
        foreach (var hugging in new[] { true, false })
        foreach (var angle in new[] { 90f, 70f, 50f, 30f })
        foreach (var r in new[] { 0.30f, 0.38f, 0.46f })
        foreach (var turn in new[] { 180f, 240f, 270f })
        {
            var rad = angle * MathF.PI / 180f;
            var at = new Vector3(MathF.Sin(rad) * r, 0f, MathF.Cos(rad) * r);
            var facing = MathF.Atan2(-at.X, -at.Z) * 180f / MathF.PI;
            using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
            using var two = FakeCharacter.WithSockets(at, facing + turn - 180f, 0.94f);
            using var three = FakeCharacter.WithSockets(new Vector3(-0.05f, 0f, 0.40f), 185f, 1.0f);
            var (world, a, _) = Scene(one, two, three, hugging);
            var sway = new IdleSway(two);
            world.Run(200);
            var his = new Jumps(one, ("j_ude_b_l", 0), ("j_te_l", 0));
            his.Sample();
            for (var k = 0; k < 180; k++)
            {
                sway.Set(new Vector3(0.02f * MathF.Sin(2f * MathF.PI * k / 110f), 0f, 0.03f * MathF.Sin(2f * MathF.PI * k / 60f / 1.83f)));
                world.Frame();
                his.Sample();
            }

            runs++;
            var (name, most, frame) = his.Max();
            if (most > 0.06f)
                bad.Add($"{(hugging ? "hugging" : "no hug")}, Emi at {angle:F0} deg, {r * 100f:F0} cm, turned {turn - 180f:F0}: {name} {most * 100f:F1} cm @{frame}");
        }

        t.Check($"shoulder fold: his hand on the shoulder of somebody standing still close beside him, hugging a third or not: the placed arm never thrashes ({bad.Count} of {runs} stances over 6 cm in a frame{(bad.Count > 0 ? ": " + bad[0] : string.Empty)})",
            runs == 72 && bad.Count == 0);
    }
}
