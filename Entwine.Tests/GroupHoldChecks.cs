using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Entwine.Tests;

/// <summary>
/// gh-plan: the checks the plan for groups and wrists aims at, built on the scouts' probes (CircleTests, FacingProbe).
/// Each check names the stage of the plan that should make it pass; until then it is expected to fail.
/// Run: Entwine.Tests.exe groupchecks [all] [slow]. "slow" adds 40 random rings and the triangle in another order of
/// its members (about a minute more).
/// </summary>
internal static class GroupHoldChecks
{
    /// <summary> "groupchecks overlap": in the clip's triangle, how long hands that do not hold each other are closer than 3 cm, by what they are doing, and the worst scenes. </summary>
    public static void Overlap(string? word = null)
    {
        // The scenes are found by their names, which have numbers in them: written the same on every computer.
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

        if (word != null)
        {
            // One scene spelled out: which hands, doing what, and who holds whom.
            foreach (var ring in CircleTests.Triangles().Where(r => r.Name.Contains(word, StringComparison.OrdinalIgnoreCase)))
            {
                var o = CircleTests.Play(ring, trace: true);
                Console.WriteLine(FormattableString.Invariant($"{o.Name}: closer than 3 cm {o.OverlapSeconds:F1} pair-s, inside {o.IntoSeconds:F1}"));
                foreach (var (k, v) in o.OverlapBy.OrderByDescending(kv => kv.Value))
                    Console.WriteLine(FormattableString.Invariant($"   {k}: {v:F1} s"));
                foreach (var (k, v) in o.OverlapWhy.OrderByDescending(kv => kv.Value))
                    Console.WriteLine(FormattableString.Invariant($"   while {k}: {v:F1} s"));
                foreach (var (k, v) in o.OverlapFreeWhy.OrderByDescending(kv => kv.Value))
                    Console.WriteLine(FormattableString.Invariant($"      both free, {k}: {v:F1} s"));
                foreach (var (k, v) in o.HeldBy.OrderByDescending(kv => kv.Value))
                    Console.WriteLine(FormattableString.Invariant($"   held {k}: {v:F1} s"));
                foreach (var line in o.Story.Take(int.TryParse(Environment.GetEnvironmentVariable("CIRCLE_STORY"), out var lines) ? lines : 60))
                    Console.WriteLine("   " + line);
            }

            return;
        }

        var tri = CircleTests.Triangles().Select(r => CircleTests.Play(r)).ToList();
        var why = new System.Collections.Generic.Dictionary<string, float>();
        var free = new System.Collections.Generic.Dictionary<string, float>();
        foreach (var o in tri)
        {
            foreach (var (k, v) in o.OverlapWhy)
                why[k] = why.GetValueOrDefault(k) + v;
            foreach (var (k, v) in o.OverlapFreeWhy)
                free[k] = free.GetValueOrDefault(k) + v;
        }

        Console.WriteLine(FormattableString.Invariant($"{tri.Count} scenes, {tri.Sum(o => o.Seconds):F0} s: closer than 3 cm {tri.Sum(o => o.OverlapSeconds):F1} pair-s, inside each other {tri.Sum(o => o.IntoSeconds):F1} pair-s"));
        foreach (var (k, v) in why.OrderByDescending(kv => kv.Value))
            Console.WriteLine(FormattableString.Invariant($"   while {k}: {v:F1} s"));
        foreach (var (k, v) in free.OrderByDescending(kv => kv.Value).Take(6))
            Console.WriteLine(FormattableString.Invariant($"      both free, {k}: {v:F1} s"));
        foreach (var o in tri.OrderByDescending(o => o.OverlapSeconds).Take(8))
            Console.WriteLine(FormattableString.Invariant($"   {o.OverlapSeconds,5:F1} s (inside {o.IntoSeconds,4:F1})  {o.Name}"));
    }

    public static void Run(T t, bool slow)
    {
        // The scenes are found by their names, which have numbers in them: written the same on every computer.
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

        // Face to face (FacingProbe): mirror pairs only, no same-side hold across, the turned-round handover. Stage 1.
        FacingProbe.Run(t);

        // Stage 2a (a rest after wrists is the pair's), 2b (a hold at nothing gives way), 2c (the log says why not) and
        // stage 5 on small scenes of their own (PairRuleTests; these are in the whole suite too).
        PairRuleTests.Run(t);

        // The clip's stance: Chocola and Emi face to face, Dui at the side (CircleTests.Triangles), 56 scenes.
        var tri = CircleTests.Triangles().Select(r => CircleTests.Play(r)).ToList();
        var same = tri.Sum(o => o.CrossedPairSeconds);
        t.Check($"groups: the clip's triangle, {tri.Count} scenes: no same-side hold ({same:F1} pair-s in all; stage 1)", same < 1f);

        var late = tri.First(o => o.Name == "tri d=0.40 hang grab=field Emi L late");
        t.Check($"groups: Emi's left hand free late, Chocola's long right does not take Dui's right meanwhile ({late.CrossedPairSeconds:F1} s same-side; stage 0/1)", late.CrossedPairSeconds < 1f);

        var swapSum = tri.Sum(o => o.PerMinute(o.Swaps));
        var worstSwaps = tri.Max(o => o.PerMinute(o.Swaps));
        var worstName = tri.MaxBy(o => o.PerMinute(o.Swaps))!.Name;
        // 3 a minute is two hands in a scene of 40 s: one change of hands. Stage 1 brought the sum to 16.5; stage 5 aims at 10.
        t.Check($"groups: the clip's triangle, hands seldom change partners ({swapSum:F1} swaps a minute summed over the scenes, worst {worstSwaps:F1} in {worstName}; stage 1 and 5)",
            swapSum <= 10f && worstSwaps <= 3f);

        // Pairs chosen together. Stage 5: with every hand well in reach the ring of three closes, whichever hand came
        // free late, and with nobody changing hands on the way.
        var lateRing = tri.First(o => o.Name == "tri d=0.40 hang grab=wide Emi L late");
        t.Check($"groups: Emi's left hand free late, everybody well in reach: the ring of three closes all the same ({lateRing.RingClosedShare * 100f:F0} % of the second half, {lateRing.UnnaturalPairSeconds:F1} pair-s of other holds; stage 5)",
            lateRing.RingClosedShare > 0.8f && lateRing.UnnaturalPairSeconds < 1f);

        var frontRing = tri.First(o => o.Name == "tri d=0.50 front grab=wide all free");
        t.Check($"groups: hands in front, 50 cm apart, all free: a ring of three, not two holding both hands ({frontRing.RingClosedShare * 100f:F0} % of the second half, {frontRing.UnnaturalPairSeconds:F1} pair-s of other holds, {frontRing.Swaps} swaps; stage 5)",
            frontRing.RingClosedShare > 0.5f && frontRing.UnnaturalPairSeconds < 1f && frontRing.Swaps == 0);

        var closed = tri.Count(o => o.RingClosedShare > 0.5f);
        var notOwnTri = tri.Sum(o => o.UnnaturalPairSeconds);
        t.Check($"groups: the clip's triangle, {tri.Count} scenes: the ring is closed most of the second half in {closed} of them (6 before), {notOwnTri:F0} pair-s of holds not the ring's own (739 before; stage 5)",
            closed >= 9 && notOwnTri < 650f);

        // Hands that do not hold stay out of each other. Stage 4 (keep clear); the pairing rule alone makes this worse.
        var turning = tri.Where(o => o.Name.Contains(" front ", StringComparison.Ordinal) && o.Name.EndsWith("turns to the middle", StringComparison.Ordinal)).ToList();
        var overlap = turning.Max(o => o.OverlapSeconds);
        var overlapAll = tri.Sum(o => o.OverlapSeconds);
        t.Check($"groups: hands that do not hold do not sit inside each other ({overlap:F1} s at most closer than 3 cm turning to the middle, {overlapAll:F0} s over all {tri.Count} scenes; stage 4)",
            overlap < 5f && overlapAll < 120f);

        // Holds that show nothing do not keep a hand from one it could hold. Stage 2. They do stay on, so they come
        // back by themselves: what is counted is the time one keeps a hand from another well within its reach.
        var zombie = tri.Sum(o => o.ZombieSeconds) / tri.Sum(o => o.Seconds) * 60f;
        var keepsOff = tri.Sum(o => o.BlockingSeconds) / tri.Sum(o => o.Seconds) * 60f;
        t.Check($"groups: no hold at nothing keeps a hand from another well within reach ({keepsOff:F2} pair-s a minute in the clip's triangle, 0.17 before; holds at nothing in all {zombie:F2}; stage 2)", keepsOff < 0.13f);

        // Wrists in a still ring of four: no held wrist past 120 degrees from the animation. Stage 3b.
        var still = CircleTests.Play(CircleTests.Scenes().First(r => r.Name == "4 still r=0.40 grab=default"));
        t.Check($"groups: wrists in a still ring of four stay within 120 degrees of the animation ({still.MostFar:F0} at most; stage 3b)", still.MostFar <= 120f);

        // A hand let go of under a short emote does not spin round the long way. Stage 3a.
        var spin = CircleTests.Play(CircleTests.Random(1, 34)[0]);
        t.Check($"groups: random ring 34, letting go under an emote does not spin the hand ({spin.MostTravel:F0} degrees within a second at most, {spin.MostFar:F0} from the animation, {spin.Winds} winds; stage 3a)",
            spin.MostTravel < 180f && spin.Winds == 0);

        if (!slow)
            return;

        // Random rings as people stand them (CircleTests.Random), three with hands in front.
        var rings = CircleTests.Random(40).Select(r => (Ring: r, Outcome: CircleTests.Play(r))).ToList();
        var three = rings.Where(x => x.Ring.Count == 3 && x.Ring.Front).Select(x => x.Outcome).ToList();
        var minutes = three.Sum(o => o.Seconds) / 60f;
        var notOwn = three.Sum(o => o.UnnaturalPairSeconds) / MathF.Max(minutes, 1e-3f);
        var sameAll = rings.Sum(x => x.Outcome.CrossedPairSeconds);
        t.Check($"groups: 40 random rings, no same-side hold ({sameAll:F1} pair-s; stage 1)", sameAll < 2f);
        t.Check($"groups: 40 random rings, three with hands in front ({three.Count}): few holds not the ring's own ({notOwn:F1} pair-s a minute; 23.2 after stage 1; stage 5)", notOwn < 12f);

        var allMinutes = rings.Sum(x => x.Outcome.Seconds) / 60f;
        var keepsOffRings = rings.Sum(x => x.Outcome.BlockingSeconds) / allMinutes;
        var swapsRings = rings.Sum(x => x.Outcome.Swaps) / allMinutes;
        var closedRings = rings.Average(x => x.Outcome.RingClosedShare) * 100f;
        t.Check($"groups: 40 random rings: ring closed {closedRings:F0} % of the second halves, {swapsRings:F1} swaps a minute, {keepsOffRings:F2} pair-s a minute of a hold at nothing keeping a hand from another (stage 2 and 5)",
            swapsRings < 3f && keepsOffRings < 1f);

        // The same triangle as another client has it, its members in another order: the same pairs. Stage 5.
        var differ = CircleTests.Triangles().Select((r, k) => (Ring: r, First: tri[k])).Where(x => !CircleTests.Play(x.Ring, order: [2, 0, 1]).SamePairs(x.First)).Select(x => x.Ring.Name).ToList();
        t.Check($"groups: the clip's triangle with the members in another order: the same pairs in all {tri.Count} scenes{(differ.Count > 0 ? $" ({differ.Count} differ, first {differ[0]})" : string.Empty)} (stage 5)", differ.Count == 0);
    }
}
