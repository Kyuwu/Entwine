using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Seen in the game (0.19.0.0, three in a small ring): hands that had not taken hold sat inside each other, or inside a
/// pair that had. Hands that hold nothing keep clear of other bodies' hands (LinkEngine.KeepClear): two hands the
/// animation has in the same place go apart until there is a few centimetres of air between them, smoothly, and come
/// back as the other goes away; hands that are not near anybody are not touched at all.
/// </summary>
internal static class KeepClearTests
{
    /// <summary> What two hands hanging in the same place did. Metres. </summary>
    internal sealed class Seen
    {
        /// <summary> The least air between the two hands' skins over the first frame, after a second, and at the end (below zero: inside each other). </summary>
        public float GapFirst, GapAfter, GapEnd;

        /// <summary> The furthest either wrist moved in one frame beyond what its animation moved it. </summary>
        public float Step;

        /// <summary> How far each wrist ended from where the animation has it. </summary>
        public float MovedA, MovedB;
        public bool UntouchedA, UntouchedB, Finite = true;
        public int Takes;
    }

    /// <summary>
    /// Two bodies face to face, hands in front by the belly, the second stood so that its left hand is in the same place
    /// as the first one's right. Their hands do not hold (grab distance nothing). <paramref name="away"/>: from this many
    /// seconds on the second body steps back out of the way.
    /// </summary>
    internal static Seen Play(float fps, float seconds, bool holdingA = true, bool handsOn = true, float back = 0f, float away = float.MaxValue)
    {
        using var one = FakeCharacter.WithSockets(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.45f), 180f);
        var world = new World { HandsEnabled = handsOn };
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        a.Setup.Hugs = b.Setup.Hugs = false;
        a.Setup.Holding = holdingA;
        foreach (var hand in a.Setup.Hands!.Concat(b.Setup.Hands!))
        {
            hand.Touch = false;
            hand.GrabDistance = 0f;
        }

        var arms = new[] { new ArmMover(one, "r"), new ArmMover(one, "l"), new ArmMover(two, "r"), new ArmMover(two, "l") };
        void Pose(float s)
        {
            for (var k = 0; k < arms.Length; k++)
                arms[k].Pose(20f + 2f * MathF.Sin(s * 1.3f + k), -12f + 1.5f * MathF.Sin(s * 0.9f + k), 55f + 3f * MathF.Sin(s * 1.1f + k), 0f, 0f);
        }

        // Where the second body has to stand for its left hand to be where the first one's right hand is.
        Pose(0f);
        one.ResetPose();
        two.ResetPose();
        Vector3 Middle(FakeCharacter body, string side) => body.World((body.Rest($"j_te_{side}").Pos + body.Rest($"j_naka_a_{side}").Pos) * 0.5f);
        var at = new Vector3(0f, 0f, 0.45f) + Middle(one, "r") - Middle(two, "l") + new Vector3(0.01f, 0f, back);
        two.Place(at, 180f, 1f);

        var seen = new Seen();
        var frames = (int)(seconds * fps);
        var (lastA, lastB) = (Vector3.Zero, Vector3.Zero);
        var (restA, restB) = (Vector3.Zero, Vector3.Zero);
        for (var k = 0; k < frames; k++)
        {
            var s = k / fps;
            Pose(s);
            var gone = DeformMath.SmoothStep(away, away + 1f, s);
            two.Place(at + new Vector3(0f, 0f, 0.6f * gone), 180f, 1f);
            world.Frame(1f / fps);

            var (nowA, nowB) = (one.WorldNow("j_te_r"), two.WorldNow("j_te_l"));
            var (animA, animB) = (one.World(one.Rest("j_te_r").Pos), two.World(two.Rest("j_te_l").Pos));
            seen.Finite &= float.IsFinite(nowA.X + nowA.Y + nowA.Z + nowB.X + nowB.Y + nowB.Z);
            if (k > 0)
                seen.Step = MathF.Max(seen.Step, MathF.Max(Vector3.Distance(nowA - animA, lastA - restA), Vector3.Distance(nowB - animB, lastB - restB)));
            (lastA, lastB, restA, restB) = (nowA, nowB, animA, animB);

            var gap = CircleTests.Gap(new HandBody(one, "r"), new HandBody(two, "l"));
            if (k == 0)
                seen.GapFirst = gap;
            if (k == (int)fps)
                seen.GapAfter = gap;
            seen.GapEnd = gap;
            (seen.MovedA, seen.MovedB) = (Vector3.Distance(nowA, animA), Vector3.Distance(nowB, animB));
        }

        seen.UntouchedA = one.PoseIsUntouched(out _);
        seen.UntouchedB = two.PoseIsUntouched(out _);
        seen.Takes = world.Notes.Count(n => n.Contains(" takes ", StringComparison.Ordinal));
        return seen;
    }

    private static string N(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    public static void Run(T t)
    {
        foreach (var fps in new[] { 30f, 60f, 144f })
        {
            var seen = Play(fps, 4f);
            t.Check(N($"keep clear at {fps:F0}: two free hands in the same place go apart ({seen.GapFirst * 100f:F1} cm of air between them at first, {seen.GapAfter * 100f:F1} after a second, {seen.GapEnd * 100f:F1} at the end; at least 3)"),
                seen.Finite && seen.Takes == 0 && seen.GapFirst < 0.015f && seen.GapAfter >= 0.03f && seen.GapEnd >= 0.03f);

            // No faster than a hand drifts: 2 cm a frame at 60 frames a second at the very most, less at higher rates.
            var most = 0.02f * 60f / MathF.Max(fps, 60f);
            t.Check(N($"keep clear at {fps:F0}: smoothly ({seen.Step * 1000f:F1} mm in a frame at most beyond the animation's own, {most * 1000f:F1} allowed)"), seen.Step <= most);
            t.Check(N($"keep clear at {fps:F0}: each goes its share of the way ({seen.MovedA * 100f:F1} and {seen.MovedB * 100f:F1} cm from the animation)"),
                seen.MovedA > 0.01f && seen.MovedB > 0.01f && MathF.Abs(seen.MovedA - seen.MovedB) < 0.03f);
        }

        var back = Play(60f, 6f, away: 2f);
        t.Check(N($"keep clear: as the other steps away the hand goes back to where the animation has it ({back.MovedA * 1000f:F2} mm from it, the pose untouched again; {back.Step * 1000f:F1} mm in a frame at most)"),
            back.UntouchedA && back.UntouchedB && back.MovedA < 1e-4f && back.Step <= 0.02f);

        var far = Play(60f, 2f, back: 0.6f);
        t.Check(N($"keep clear: hands well apart are not touched ({far.GapEnd * 100f:F1} cm of air)"), far.UntouchedA && far.UntouchedB && far.GapEnd > 0.045f);

        var off = Play(60f, 2f, handsOn: false);
        t.Check("keep clear: with hands switched off nothing moves", off.UntouchedA && off.UntouchedB);

        var one = Play(60f, 3f, holdingA: false);
        t.Check("keep clear: with holding hands switched off for one of the two, nothing of hands goes on between them: neither moves", one.UntouchedA && one.UntouchedB);

        // The clip's stance (CircleTests.Triangles), the scenes with every hand free and those where two turn to the
        // middle: hands that do not hold each other, closer than 3 cm, all told. Over all 56 scenes (groupchecks
        // overlap) it was 239 pair-seconds before, 26 in the worst; the plan aimed at 120 and 5, and 77 and 10 were
        // reached. What is left is mostly two hands that hold each other at under half strength, which counts as not
        // holding here, and hands of two pairs that hold beside each other.
        var tri = CircleTests.Triangles().Where(r => r.Name.EndsWith("all free", StringComparison.Ordinal) || r.Name.EndsWith("turns to the middle", StringComparison.Ordinal)).Select(r => CircleTests.Play(r)).ToList();
        var all = tri.Sum(o => o.OverlapSeconds);
        var worst = tri.MaxBy(o => o.OverlapSeconds)!;
        var free = tri.Sum(o => o.OverlapWhy.GetValueOrDefault("both free"));
        t.Check(N($"keep clear: the clip's triangle, {tri.Count} scenes: hands that do not hold each other are closer than 3 cm for {all:F0} pair-seconds in all (at most 50), {worst.OverlapSeconds:F1} in the worst (at most 15: {worst.Name}); {free:F0} of them both free"),
            all <= 50f && worst.OverlapSeconds <= 15f);

        // Two holds beside each other (LinkEngine.ClearHolds). Three in the clip's stance with their hands in front,
        // 50 cm apart: with the pairs chosen together they close the ring, and two of the three holds then lay in the
        // same place, four hands in a clump: 86 pair-seconds closer than 3 cm in the 40 s, 41 of them inside each
        // other. Each hold now goes aside to its own side of the ring.
        var ring = CircleTests.Play(CircleTests.Triangles().First(r => r.Name == "tri d=0.50 front grab=wide all free"));
        t.Check(N($"keep clear: two holds beside each other do not sit in each other: a ring of three with hands in front (closed {ring.RingClosedShare * 100f:F0} % of the second half, {ring.Swaps} swaps) has hands of different holds closer than 3 cm for {ring.OverlapSeconds:F1} pair-seconds of {ring.Seconds:F0} s (at most 12), inside each other {ring.IntoSeconds:F1} (at most 4)"),
            ring.RingClosedShare > 0.5f && ring.Swaps == 0 && ring.OverlapSeconds <= 12f && ring.IntoSeconds <= 4f);
    }
}
