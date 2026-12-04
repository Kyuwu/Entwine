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
        foreach (var hugging in new[] { false, true })
        {
            foreach (var walk in new[] { 60, 90, 120 })
                WalksRoundClose(t, hugging, walk);
        }

        WalkRoundScan(t);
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
    /// front, close, turning, so her shoulder passes within 2 cm of his, for one, one and a half or two seconds, and
    /// then stands. Watched until the hand's way back has finished: back on her shoulder as far as the arm gets (within
    /// 3 cm, and short by as much more as her shoulder is beyond 95 % of his reach: the arm stops short of locking
    /// straight), or, with her walked on out of reach, let go: hanging as the animation has it, or round the third
    /// with the hug.
    /// His elbow and wrist never move more than 6 cm in a frame, nor kick by more than 4 (before: the return ended with
    /// the arm locking straight, the elbow popping 7 cm in a frame and kicking 6, from the third review).
    /// </summary>
    private static void WalksRoundClose(T t, bool hugging, int walk)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0.43f, 0f, -0.04f), 299.4f, 0.94f);
        using var three = FakeCharacter.WithSockets(hugging ? new Vector3(0.099f, 0f, 0.424f) : new Vector3(0f, 0f, 3f), 221.8f, 1.05f);
        var (world, a, _) = Scene(one, two, three, hugging);
        world.Run(240);
        var hugged = !hugging || (a.HugPartner?.Label == "Third" && a.HugWeight > 0.99f);
        var placed = a.Hands[Left].Spot?.Setup.Name == "Right shoulder" && a.Hands[Left].Weight > 0.99f;
        var (still, frames, closest) = WalkRound(world, a, one, two, new Vector3(0.43f, 0f, -0.04f), walk, 1f, -2f, out var his);
        var (name, most, at) = his.Max();
        var (kickName, kick, kickAt) = his.MaxKick();
        var hand = a.Hands[Left];
        var resting = hand.Spot?.Setup.Name == "Right shoulder" && hand.Weight > 0.99f;
        var off = Vector3.Distance(hand.ShownGripWorld, hand.MeetWorld);
        var away = Vector3.Distance(hand.ShoulderWorld, hand.MeetWorld) / hand.ReachWorld;
        var end = resting ? $"back on her shoulder ({off * 100f:F1} cm off it, {away * 100f:F0} % of his reach away)"
            : hand.Hugging ? "let go, round the third with the hug"
            : hand.Weight <= 0f ? "let go, hanging"
            : $"neither (weight {hand.Weight:F2})";
        t.Check($"shoulder fold: his left hand on her shoulder as she walks round close in front for {walk} frames ({(hugging ? "hugging a third" : "no hug")}), her shoulder {closest * 100f:F1} cm from his at the closest: the arm does not thrash ({name} {most * 100f:F1} cm a frame at most, at {at}; kick {kickName} {kick * 100f:F1} at {kickAt}) and its way back has finished after {frames} frames, {end}",
            hugged && placed && closest < (hugging ? 0.03f : 0.09f) && most < 0.06f && kick < 0.04f && still
            && (resting ? off < 0.03f + MathF.Max(0f, away - 0.95f) * hand.ReachWorld : hand.Hugging || hand.Weight <= 0f)
            && (walk > 60 || resting));
    }

    /// <summary>
    /// The same walk round from a little nearer or further, slower or faster, turning or not, with and without his
    /// other arm round a third, on past him until she is out of reach and he has let go: no frame moves his elbow or
    /// wrist more than 6 cm, nor kicks it by more than 4 (before: 7 of these 60 over 6 cm, 29 kicking over 4 cm).
    /// </summary>
    private static void WalkRoundScan(T t)
    {
        var bad = new List<string>();
        var runs = 0;
        var (worst, worstKick) = (0f, 0f);
        foreach (var hugging in new[] { false, true })
        foreach (var shift in new[] { -0.06f, -0.03f, 0f, 0.03f, 0.06f })
        foreach (var speed in new[] { 0.6f, 1f, 1.5f })
        foreach (var turn in new[] { 0f, -2f })
        {
            var start = new Vector3(0.43f, 0f, -0.04f) + new Vector3(0.67f, 0f, 0.74f) * shift;
            using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
            using var two = FakeCharacter.WithSockets(start, 299.4f, 0.94f);
            using var three = FakeCharacter.WithSockets(hugging ? new Vector3(0.099f, 0f, 0.424f) : new Vector3(0f, 0f, 3f), 221.8f, 1.05f);
            var (world, a, _) = Scene(one, two, three, hugging);
            world.Run(240);
            var (still, frames, _) = WalkRound(world, a, one, two, start, (int)(150 / speed), speed, turn, out var his);
            runs++;
            var (name, most, at) = his.Max();
            var (kickName, kick, kickAt) = his.MaxKick();
            (worst, worstKick) = (MathF.Max(worst, most), MathF.Max(worstKick, kick));
            if (most >= 0.06f || kick >= 0.04f || !still)
                bad.Add($"{(hugging ? "hugging" : "no hug")}, {shift * 100f:F0} cm nearer, {speed:F1} times as fast, turning {turn:F0}: {name} {most * 100f:F1} cm @{at}, kick {kickName} {kick * 100f:F1} @{kickAt}{(still ? "" : $", not still after {frames} frames")}");
        }

        t.Check($"shoulder fold: she walks round in front of him close and on out of reach, many ways: his placed arm never thrashes nor kicks on the way and back ({bad.Count} of {runs} bad; worst {worst * 100f:F1} cm a frame, kick {worstKick * 100f:F1}){(bad.Count > 0 ? ": " + bad[0] : string.Empty)}",
            runs == 60 && bad.Count == 0);
    }

    /// <summary>
    /// She walks round in front of him close (see <see cref="WalksRoundClose"/>), from <paramref name="start"/>, for
    /// <paramref name="walk"/> frames at <paramref name="speed"/> times the first review's pace, turning
    /// <paramref name="turn"/> degrees a frame, then stands; and on until his left hand is still: resting on her
    /// shoulder with nothing left to go over, or let go, for half a second, at most eight seconds. Returns whether it
    /// came to that, the frames it took and how close her shoulder came to his.
    /// </summary>
    private static (bool Still, int Frames, float Closest) WalkRound(World world, Member a, FakeCharacter one, FakeCharacter two, Vector3 start, int walk, float speed, float turn, out Jumps his)
    {
        his = new Jumps(one, ("j_ude_b_l", 0), ("j_te_l", 0));
        his.Sample();
        var hand = a.Hands[Left];
        var pos = start;
        var yaw = 299.4f;
        var closest = 1f;
        var settled = 0;
        var k = 0;
        for (; k < walk + 480 && settled < 30; k++)
        {
            if (k < walk)
            {
                pos += new Vector3(-0.0098f, 0f, 0.0089f) * speed;
                yaw += turn * speed;
            }

            two.Place(pos, yaw, 0.94f);
            world.Frame();
            his.Sample();
            if (hand.Spot != null)
                closest = MathF.Min(closest, Vector3.Distance(hand.Spot.WorldPos, hand.ShoulderWorld));
            var resting = hand.Spot != null && hand.Weight >= 0.999f && hand.TouchCatchUp <= 0f && !hand.FoldHeld;
            var inHug = hand.Hugging && hand.FollowsHug && a.HugWeight >= 0.999f && hand.HugCatchUp <= 0f;
            settled = k >= walk && (resting || inHug || hand.Weight <= 0f) ? settled + 1 : 0;
        }

        return (settled >= 30, k, closest);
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
