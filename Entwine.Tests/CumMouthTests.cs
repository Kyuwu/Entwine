using System;
using System.Globalization;
using System.Numerics;
using Entwine.Cum;

namespace Entwine.Tests;

/// <summary> Checks a filled mouth: it fills, leaks, strings on pull-out, drips off the chin, and is swallowed or spat.
/// Also that a fast pull-out still shows its rope, and that pairs hear about a spit. </summary>
internal static class CumMouthTests
{
    private const ulong Her = 0xA11CE, Him = 0xB0B;
    private const float Frame = 1f / 60f;

    public static void Run(T t)
    {
        FillLeakPullSwallow(t);
        Spit(t);
        PushOrder(t);
        FastPull(t);
        Sync(t);
        NoAllocations(t);
        InMouthShape(t);
        OldReaderClean(t);
        PushHeard(t);
        OtherPlug(t);
        SpitTilted(t);
        DroolDrip(t);
        TipInside(t);
    }

    private static string Mm(float metres) => (metres * 1000f).ToString("F1", CultureInfo.InvariantCulture);

    /// <summary> Her as in the cum checks, with a mouth; his tip in it, pointing into her face. </summary>
    internal static CumSimTests.Scene Make()
    {
        var scene = CumSimTests.Make();
        var (her, him) = (scene.Her, scene.Him);
        her.HasMouth = true;
        her.MouthDepth = 0.04f;
        him.Tip = her.ToWorld(her.LipModel + new Vector3(0f, 0.008f, 0.012f));
        him.TipWay = -her.DirectionToWorld(Vector3.UnitZ);
        return scene;
    }

    /// <summary> Six pulses into her mouth, as the climax spaces them. </summary>
    internal static float Fill(CumSimTests.Scene scene, int seed = 0)
    {
        var expected = 0f;
        for (var k = 0; k < Deform.Climax.Pulses; k++)
        {
            scene.Sim.Fill(Her, CumSim.Mouth, Deform.Climax.PulseStrengths[k], Him, seed == 0 ? 0 : seed + k);
            expected = MathF.Min(1f, expected + CumSim.FillEach * Deform.Climax.PulseStrengths[k] * CumLook.Usual.Much);
            scene.Step(36);
        }

        return expected;
    }

    /// <summary> The splats and strands of drool on her: how many pieces, the highest of them up her face against the lower lip, the lowest within 5 cm of the lip, and the deepest in her. </summary>
    private static (int Count, float Highest, float Lowest, float Deepest) Splats(CumSimTests.Scene scene)
    {
        scene.Look();
        var lip = scene.Her.ToWorld(scene.Her.LipModel);
        var (count, highest, lowest, deepest) = (0, float.NegativeInfinity, float.PositiveInfinity, float.PositiveInfinity);
        for (var k = 0; k < scene.Count; k++)
        {
            ref var v = ref scene.Views[k];
            if (v.Stage != CumPieceStage.Skin || v.Body != Her || !(v.Kind == CumKind.Splat || v.Drool))
                continue;

            count++;
            highest = MathF.Max(highest, v.At.Y - lip.Y);
            if (Vector3.Distance(v.At, lip) < 0.05f)
                lowest = MathF.Min(lowest, v.At.Y - lip.Y);
            deepest = MathF.Min(deepest, scene.Her.Outside(v.At));
        }

        return (count, highest, lowest, deepest);
    }

    private static void FillLeakPullSwallow(T t)
    {
        using var scene = Make();
        var (sim, her, him) = (scene.Sim, scene.Her, scene.Him);
        var expected = Fill(scene, 700);
        t.Check($"cum mouth: six pulses in her mouth fill it by their strengths ({sim.FillOf(Her, CumSim.Mouth) * 100f:F1}%, {expected * 100f:F1}% expected), the vagina not at all",
            MathF.Abs(sim.FillOf(Her, CumSim.Mouth) - expected) < 1e-4f && sim.FillOf(Her, 0) == 0f);

        var corner = her.ToWorld(her.CornerModel(1));
        scene.Step(660);
        var (leaks, drips) = (sim.Counts.Leaks, sim.Counts.Drips);
        var held = Splats(scene);
        t.Check($"cum mouth: held in, a little leaks at a corner now and then ({leaks} leaks in 11 s) and drips off the chin ({drips} drips)",
            leaks is >= 2 and <= 7 && drips >= 1);
        t.Check($"cum mouth: what leaks runs down the chin, never up the face past the corner ({held.Count} splats, highest {Mm(held.Highest)} mm against the lower lip, lowest by the mouth {Mm(held.Lowest)} mm, corner at {Mm(corner.Y - her.ToWorld(her.LipModel).Y)} mm)",
            held.Count >= 2 && held.Highest <= corner.Y - her.ToWorld(her.LipModel).Y + 0.004f && held.Lowest < corner.Y - her.ToWorld(her.LipModel).Y - 0.008f && held.Deepest > -0.002f);

        // Pulled out at 8 cm a second: a string from the lower lip to the tip.
        her.MouthDepth = 0f;
        var way = her.DirectionToWorld(Vector3.UnitZ);
        var lip = her.ToWorld(her.LipModel);
        var (strung, fromLip, spilled) = (0, 0, sim.Counts.Gushes);

        // The chin drips from the moment of pulling out, also while the string from the lip still hangs.
        var dripsOut = sim.Counts.Drips;
        for (var f = 0; f < 150; f++)
        {
            him.Tip += way * (0.08f * Frame);
            scene.Step();
            if (sim.Counts.Snaps > 0)
                continue;

            scene.Look();
            var (near, far) = (false, false);
            for (var k = 0; k < scene.Count; k++)
            {
                ref var v = ref scene.Views[k];
                if (v.Kind != CumKind.Tube || v.Stage == CumPieceStage.Waiting)
                    continue;
                near |= Vector3.Distance(v.At, lip) < 0.01f;
                far |= Vector3.Distance(v.At, him.Tip) < 0.012f;
            }

            strung++;
            fromLip += near && far ? 1 : 0;
        }

        var c = sim.Counts;
        t.Check($"cum mouth: pulled out, a string runs from the lower lip to the tip ({fromLip} of {strung} frames before it snapped) and snaps {Mm(c.LastSnap)} mm off after {c.LastSnapAfter:F2} s",
            c.Snaps == 1 && fromLip >= strung - 2 && strung > 20 && c.LastSnap is >= CumSim.PullLeast and <= CumSim.PullMost && c.LastSnapAfter >= CumSim.PullHoldLeast);
        var spill = Splats(scene);
        t.Check($"cum mouth: some spills over the lower lip and runs down the chin ({c.Gushes - spilled} spilled, splats down to {Mm(spill.Lowest)} mm under the lip, none over {Mm(spill.Highest)} mm)",
            c.Gushes - spilled >= 2 && spill.Highest <= corner.Y - lip.Y + 0.004f && spill.Deepest > -0.002f);
        Streaks(t, scene);

        // Then drips off the chin a moment, and is swallowed while closed: drips stop.
        var chin = her.ToWorld(her.ChinModel);
        var swallowing = sim.Now - 2.5 + CumSim.SwallowAfter;
        while (sim.Now < swallowing)
            scene.Step();
        var fillThen = sim.FillOf(Her, CumSim.Mouth);
        var (dripsThen, half) = (0, 0f);
        for (var f = 0; f < 60 * 14; f++)
        {
            scene.Step();
            if (f == 60 * 5)
                half = sim.FillOf(Her, CumSim.Mouth);

            // The drool on her chin may still drip a moment after she began to swallow.
            if (f == (int)(60 * (CumSim.DroolDripsFor + 0.5f)))
                dripsThen = sim.Counts.Drips;
        }

        c = sim.Counts;
        t.Check($"cum mouth: after pulling out it drips off the chin a little ({dripsThen - dripsOut} drips from {Mm(chin.Y - lip.Y)} mm under the lip)", dripsThen - dripsOut >= 1);
        t.Check($"cum mouth: then it is swallowed over about 10 s ({fillThen * 100f:F0}% when it began, {half * 100f:F0}% 5 s in, {sim.FillOf(Her, CumSim.Mouth) * 100f:F0}% after; {c.Swallows} swallowed), and drips stop ({c.Drips - dripsThen} more)",
            fillThen > 0.1f && half > fillThen * 0.3f && half < fillThen * 0.7f && sim.FillOf(Her, CumSim.Mouth) == 0f && c.Swallows == 1 && c.Drips == dripsThen);
    }

    /// <summary> What ran out of her mouth is drool: a smooth strand from each corner of the mouth down the chin, thin, with no row of pieces. </summary>
    private static void Streaks(T t, CumSimTests.Scene scene)
    {
        scene.Look();
        var (her, lip) = (scene.Her, scene.Her.ToWorld(scene.Her.LipModel));
        Span<Vector3> corners = [her.ToWorld(her.CornerModel(0)), her.ToWorld(her.CornerModel(1))];
        Span<int> from = [0, 0];
        var (strands, points, widest, gap, lowest, beads, last, before) = (0, 0, 0f, 0f, 0f, 0, -1, Vector3.Zero);
        for (var k = 0; k < scene.Count; k++)
        {
            ref var v = ref scene.Views[k];
            if (v.Kind == CumKind.Splat && v.Stage == CumPieceStage.Skin && v.Body == Her && Vector3.Distance(v.At, lip) < 0.07f)
                beads++;
            if (!v.Drool)
                continue;

            points++;
            widest = MathF.Max(widest, v.Radius);
            lowest = MathF.Min(lowest, v.At.Y - lip.Y);
            if (v.Rope != last)
            {
                strands++;
                for (var c = 0; c < 2; c++)
                    from[c] += Vector3.Distance(v.At, corners[c]) < 0.008f ? 1 : 0;
            }
            else
            {
                gap = MathF.Max(gap, Vector3.Distance(v.At, before));
            }

            (last, before) = (v.Rope, v.At);
        }

        t.Check($"cum mouth: it is drool, a strand from each corner of the mouth ({strands} strands of {points} points; {from[0]} from one corner and {from[1]} from the other, the longest down to {Mm(lowest)} mm under the lip)",
            strands is >= 2 and <= 4 && from[0] == 1 && from[1] == 1 && lowest < -0.02f);
        t.Check($"cum mouth: a strand is thin and smooth, not a row of pieces (at most {Mm(widest * 2.45f)} mm wide lying, its points at most {Mm(gap)} mm apart, {beads} beads on her face)",
            widest * 2.45f < 0.0055f && gap < 0.0065f && beads <= strands + 2);
    }

    /// <summary> The top of a drip that hangs by her mouth now, and how far it is from the nearest bead on her face; false while none hangs. </summary>
    private static bool Hanging(CumSimTests.Scene scene, out Vector3 top, out float fromBead)
    {
        scene.Look();
        (top, fromBead) = (default, float.MaxValue);
        var found = false;
        for (var k = 0; k < scene.Count && !found; k++)
        {
            ref var v = ref scene.Views[k];
            if (v.Kind == CumKind.Tube && v.Stage == CumPieceStage.Held && !v.Shot && !v.Drool && v.Point == 0)
                (top, found) = (v.At, true);
        }

        for (var k = 0; k < scene.Count && found; k++)
        {
            ref var v = ref scene.Views[k];
            if (v.Kind == CumKind.Splat && v.Stage == CumPieceStage.Skin && v.Body == Her)
                fromBead = MathF.Min(fromBead, Vector3.Distance(v.At, top));
        }

        return found;
    }

    /// <summary> Held in and leaking, the drip hangs from the end of a strand of drool, not from a place of its own. </summary>
    private static void DroolDrip(T t)
    {
        using var scene = Make();
        Fill(scene, 700);
        var (top, fromBead, after) = (Vector3.Zero, float.MaxValue, -1);
        for (var f = 0; f < 60 * 25 && after < 0; f++)
        {
            scene.Step();
            if (f % 6 == 0 && Hanging(scene, out top, out fromBead))
                after = f;
        }

        var lip = scene.Her.ToWorld(scene.Her.LipModel);
        t.Check($"cum mouth: the drip hangs from the end of the drool ({(after < 0 ? "none hung" : $"after {after / 60f:F1} s, {Mm(fromBead)} mm from its bead, {Mm(top.Y - lip.Y)} mm under the lip")})",
            after >= 0 && fromBead < 0.002f && top.Y < lip.Y - 0.01f);
    }

    /// <summary> A tip that still drips from a shot outside stops dripping once it is told to be inside an opening. </summary>
    private static void TipInside(T t)
    {
        using var scene = Make();
        var (sim, him) = (scene.Sim, scene.Him);
        sim.Shoot(Him, him.Tip, him.TipWay, 0.3f, 12);
        scene.Step(30);
        var before = Hanging(scene, out _, out _);
        sim.StopTipDrip(Him);
        scene.Step();
        var after = Hanging(scene, out _, out _);
        t.Check($"cum mouth: a tip that dripped stops once it is in an opening ({(before ? "dripping" : "no drip")} before, {(after ? "still dripping" : "none")} after)", before && !after);
    }

    private static void Spit(T t)
    {
        using var scene = Make();
        var (sim, her, him) = (scene.Sim, scene.Her, scene.Him);
        Fill(scene, 900);
        t.Check("cum mouth: push out is refused while the penis is still in", !sim.PushOut(Her));
        her.MouthDepth = 0f;
        him.Tip += her.DirectionToWorld(Vector3.UnitZ) * 0.5f;
        scene.Step(30);
        var floor = sim.Counts.FloorSplats + sim.Counts.Merged;
        var drops = sim.Counts.Drops;
        var pushed = sim.PushOut(Her, -1, out var socket);
        var lip = her.ToWorld(her.LipModel);
        var ahead = 0f;
        for (var f = 0; f < 90; f++)
        {
            scene.Step();
            scene.Look();
            for (var k = 0; k < scene.Count; k++)
            {
                ref var v = ref scene.Views[k];
                if (v.Shot)
                    ahead = MathF.Max(ahead, Vector3.Dot(v.At - lip, her.DirectionToWorld(Vector3.UnitZ)));
            }
        }

        scene.Step(60 * 3);
        var c = sim.Counts;
        var after = Splats(scene);
        t.Check($"cum mouth: push out on a filled mouth spits it ({(pushed ? "spat" : "refused")}, socket {socket}, {c.Spits} spat, {sim.FillOf(Her, CumSim.Mouth) * 100f:F0}% left)",
            pushed && socket == CumSim.Mouth && c.Spits == 1 && sim.FillOf(Her, CumSim.Mouth) == 0f && c.Drops - drops >= CumSim.SpitDrops);
        t.Check($"cum mouth: the spit goes out ahead of her and falls ({Mm(ahead)} mm ahead at the most, {c.FloorSplats + c.Merged - floor} on the floor), nothing up her face past the corner ({Mm(after.Highest)} mm over the lip at the most)",
            ahead > 0.08f && c.FloorSplats + c.Merged - floor >= 3 && after.Highest <= her.ToWorld(her.CornerModel(1)).Y - lip.Y + 0.004f);
    }

    private static void PushOrder(T t)
    {
        using var scene = Make();
        var (sim, her) = (scene.Sim, scene.Her);
        her.Depth = 0.05f;
        for (var k = 0; k < 4; k++)
        {
            sim.Fill(Her, 0, 1f, Him);
            sim.Fill(Her, CumSim.Mouth, 1f, Him);
        }

        scene.Step(10);
        (her.Depth, her.MouthDepth) = (0f, 0f);
        scene.Step(10);
        var first = sim.PushOut(Her, -1, out var one);
        scene.Step(60 * 3);
        var second = sim.PushOut(Her, -1, out var two);
        t.Check($"cum mouth: push out takes the vagina first and the mouth after ({one}, then {two})", first && second && one == 0 && two == CumSim.Mouth);

        using var named = Make();
        named.Her.Depth = 0.05f;
        for (var k = 0; k < 3; k++)
            named.Sim.Fill(Her, 0, 1f, Him);
        named.Sim.Fill(Her, CumSim.Mouth, 1f, Him);
        named.Sim.Fill(Her, CumSim.Mouth, 1f, Him);
        named.Step(5);
        (named.Her.Depth, named.Her.MouthDepth) = (0f, 0f);
        named.Step(5);
        var spat = named.Sim.PushOut(Her, CumSim.Mouth, out var which);
        t.Check($"cum mouth: a push out of the mouth asked for by name spits, the vagina kept ({which}, vagina {named.Sim.FillOf(Her, 0) * 100f:F0}% full)",
            spat && which == CumSim.Mouth && named.Sim.FillOf(Her, 0) > 0f && named.Sim.FillOf(Her, CumSim.Mouth) == 0f);
    }

    /// <summary> Fills her vagina, then moves the tip away at a speed (m/s) or in one jump.
    /// Returns when the rope snapped, how long it lasted and how far it reached. </summary>
    private static (float Snap, float After, float Lasted, bool Seen, float Farthest) Pull(float speed, float jump = 0f)
    {
        using var scene = CumSimTests.Make();
        var (sim, her, him) = (scene.Sim, scene.Her, scene.Him);
        her.Depth = 0.05f;
        him.Tip = her.ToWorld(her.Opening);
        for (var k = 0; k < 4; k++)
            sim.Fill(Her, 0, 1f, Him, 300 + k);
        scene.Step(20);
        her.Depth = 0f;
        var way = her.DirectionToWorld(her.OpeningOut);
        var opening = her.ToWorld(her.Opening);
        var start = sim.Now;
        var (seen, farthest) = (true, 0f);
        for (var f = 0; f < 150; f++)
        {
            him.Tip += f == 0 && jump > 0f ? way * jump : way * (speed * Frame);
            scene.Step();
            scene.Look();
            var near = false;
            for (var k = 0; k < scene.Count; k++)
            {
                ref var v = ref scene.Views[k];
                if (v.Kind != CumKind.Tube || v.Stage == CumPieceStage.Waiting)
                    continue;

                near |= Vector3.Distance(v.At, opening) < 0.02f;
                if (Vector3.Distance(v.At, him.Tip) > 0.1f)
                    farthest = MathF.Max(farthest, Vector3.Distance(v.At, opening));
            }

            // Something of the rope still at the opening.
            if (sim.Now - start <= CumSim.PullHoldLeast - 0.02)
                seen &= near;
        }

        return (sim.Counts.LastSnap, sim.Counts.LastSnapAfter, sim.Counts.LastPullFor, seen && sim.Counts.Snaps == 1, farthest);
    }

    private static void FastPull(T t)
    {
        var slow = Pull(0.08f);
        var quick = Pull(0.35f);
        var fast = Pull(1.2f);
        var jump = Pull(0f, 0.4f);
        t.Check($"cum pull-out: slowly, it snaps at its own length ({Mm(slow.Snap)} mm after {slow.After:F2} s)",
            slow.Seen && slow.Snap is >= CumSim.PullLeast and <= CumSim.PullMost && slow.After >= CumSim.PullHoldLeast);
        t.Check($"cum pull-out: quicker, it holds on and stretches with the tip ({Mm(quick.Snap)} mm after {quick.After:F2} s)",
            quick.Seen && quick.After >= CumSim.PullHoldLeast && quick.After <= CumSim.PullHoldMost + 0.05f && quick.Snap > CumSim.PullMost && quick.Snap <= CumSim.PullStretch);
        t.Check($"cum pull-out: a tip leaving fast tears it off at {Mm(fast.Snap)} mm after {fast.After:F2} s, and the rest still shows {fast.Lasted:F2} s in all",
            fast.Seen && fast.Snap <= CumSim.PullStretch + 0.025f && fast.Lasted >= CumSim.PullHoldLeast);
        t.Check($"cum pull-out: a tip jumping 40 cm away at once still leaves it showing {jump.Lasted:F2} s (snapped at {Mm(jump.Snap)} mm after {jump.After:F2} s)",
            jump.Seen && jump.Lasted >= CumSim.PullHoldLeast);

        // Moved 2 m in one frame (a teleport): what is left hangs from the opening no longer than it may stretch, not a string across the room.
        var far = Pull(0f, 2f);
        t.Check($"cum pull-out: a tip moved 2 m in one frame leaves no long string (farthest {Mm(far.Farthest)} mm from the opening, {Mm(CumSim.PullStretch)} mm at the most), still showing {far.Lasted:F2} s",
            far.Seen && far.Farthest <= CumSim.PullStretch + 0.01f && far.Lasted >= CumSim.PullHoldLeast);
        t.Check($"cum pull-out: pulled at any speed it never reaches further than it may stretch ({Mm(slow.Farthest)}, {Mm(quick.Farthest)}, {Mm(fast.Farthest)}, {Mm(jump.Farthest)} mm)",
            MathF.Max(MathF.Max(slow.Farthest, quick.Farthest), MathF.Max(fast.Farthest, jump.Farthest)) <= CumSim.PullStretch + 0.01f);
    }

    /// <summary> Checks that a mouth fill and a spit look the same on her screen and on a pair's.
    /// A plugin too old to know the spit record ignores it. </summary>
    private static void Sync(T t)
    {
        using var own = Make();
        using var pair = Make();
        foreach (var scene in new[] { own, pair })
        {
            scene.Her.Depth = 0.05f;
            for (var k = 0; k < 3; k++)
                scene.Sim.Fill(Her, 0, 1f, Him, 41 + k);
            Fill(scene, 500);
            (scene.Her.Depth, scene.Her.MouthDepth) = (0f, 0f);
            scene.Him.Tip += scene.Her.DirectionToWorld(Vector3.UnitZ) * 0.5f;
            scene.Step(30);
        }

        // Her vagina pushed out first: on hers by the button, on the pair's as it heard.
        Span<byte> record = stackalloc byte[CumWire.Bytes];
        own.Sim.PushOut(Her, -1, out var first);
        CumWire.Write(record, new CumNews(2, 20, 0, CumWire.PushOf(first), 0));
        if (CumWire.TryRead(record, out var vagina))
            pair.Sim.PushOut(Her, CumWire.SocketOf(vagina.What));
        own.Step(60 * 3);
        pair.Step(60 * 3);

        own.Sim.PushOut(Her, -1, out var socket);
        CumWire.Write(record, new CumNews(3, 20, 0, CumWire.PushOf(socket), 0));
        var read = CumWire.TryRead(record, out var news);
        var spat = read && pair.Sim.PushOut(Her, CumWire.SocketOf(news.What), out var theirs) && theirs == CumSim.Mouth;
        own.Step(120);
        pair.Step(120);
        own.Look();
        pair.Look();
        var same = own.Count == pair.Count;
        for (var k = 0; k < own.Count && same; k++)
            same = Vector3.Distance(own.Views[k].At, pair.Views[k].At) < 1e-4f;

        t.Check($"cum mouth: a spat mouth goes to pairs as a mouth push out ({vagina.What}, then {news.What}), and their screen spits hers ({(spat ? "spat" : "not spat")}, {pair.Sim.Counts.Spits} spat there)",
            first == 0 && read && news.What == CumWhat.PushMouth && spat && pair.Sim.Counts.Spits == 1 && pair.Sim.FillOf(Her, CumSim.Mouth) == 0f);
        t.Check($"cum mouth: and it comes out the same on both screens ({own.Count} and {pair.Count} pieces)", same && own.Count > 0);

        // How a plugin from before the mouth read a cum record: events past a climax seed are not read at all.
        var oldReads = record[4] == CumWire.Kind && record[5] == CumWire.Version && record[10] <= (byte)CumWhat.ClimaxSeed;
        t.Check($"cum mouth: a plugin from before it skips the record (event {record[10]}), nothing played", !oldReads);
    }

    private static void NoAllocations(T t)
    {
        using var scene = Make();
        Through(scene);
        scene.Sim.PushOut(Her);
        scene.Step(60 * 15);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Through(scene);
        scene.Sim.PushOut(Her);
        scene.Step(120);
        var after = GC.GetAllocatedBytesForCurrentThread();
        t.Check($"cum mouth: filling, leaking, pulling out of and spitting a mouth allocates nothing ({after - before} bytes)", after == before);
    }

    private static void Through(CumSimTests.Scene scene)
    {
        var (her, him) = (scene.Her, scene.Him);
        her.MouthDepth = 0.04f;
        him.Tip = her.ToWorld(her.LipModel + new Vector3(0f, 0.008f, 0.012f));
        for (var k = 0; k < 4; k++)
        {
            scene.Sim.Fill(Her, CumSim.Mouth, 1f, Him);
            scene.Step(30);
        }

        scene.Step(300);
        her.MouthDepth = 0f;
        for (var f = 0; f < 60; f++)
        {
            him.Tip += her.DirectionToWorld(Vector3.UnitZ) * (0.3f * Frame);
            scene.Step();
        }
    }

    // ---- the mouth's inside -------------------------------------------------------------------------------------------------------------------------------

    /// <summary> A mouth from known points, <paramref name="size"/> times one of usual size: the lower lip at 1.4 m facing +z, the chin under it, the right corner. </summary>
    private static CumOpening Known(float size)
    {
        var at = new Vector3(0f, 1.4f, 0.1f);
        return new CumOpening(at, Vector3.UnitZ, at + new Vector3(0f, -0.03f, -0.01f) * size, 0f, at + new Vector3(0.022f, 0.004f, -0.008f) * size);
    }

    private static void InMouthShape(T t)
    {
        var usual = Known(1f);
        var (at, side) = (usual.At, Vector3.UnitX);
        var behind = CumSim.InMouth(usual, at - Vector3.UnitZ * 0.006f);
        var lip = CumSim.InMouth(usual, at + Vector3.UnitZ * 0.002f);
        var chin = CumSim.InMouth(usual, usual.Low);
        var corner = CumSim.InMouth(usual, usual.Leak);
        var cheek = CumSim.InMouth(usual, usual.Leak + side * 0.012f - Vector3.UnitZ * 0.004f);
        t.Check($"cum mouth: inside is 6 mm behind the middle of the lower lip ({behind}); not the lip's front ({lip}), the chin ({chin}), the corner ({corner}) or the cheek beside it ({cheek})",
            behind && !lip && !chin && !corner && !cheek);

        // Sizes go by the face's: 4 cm up behind the lip is inside a big mouth, over a usual one; 4.5 mm behind it is inside a small mouth, in a big one's lip.
        var (big, small) = (Known(2f), Known(0.6f));
        var high = at + new Vector3(0f, 0.04f, -0.012f);
        var shallow = at - Vector3.UnitZ * 0.0045f;
        t.Check($"cum mouth: how deep and how high the inside goes is by the face's size (scale {CumSim.MouthScale(usual):F2}, {CumSim.MouthScale(big):F2}, {CumSim.MouthScale(small):F2}): "
                + $"4 cm up inside a big mouth {CumSim.InMouth(big, high)}, a usual one {CumSim.InMouth(usual, high)}; 4.5 mm back inside a small one {CumSim.InMouth(small, shallow)}, a big one {CumSim.InMouth(big, shallow)}",
            CumSim.InMouth(big, high) && !CumSim.InMouth(usual, high) && CumSim.InMouth(small, shallow) && !CumSim.InMouth(big, shallow)
            && CumSim.MouthScale(usual) is > 0.9f and < 1.05f);

        // A mouth whose corners are not known (its leak at the lip) is taken as one of usual size.
        var cornerless = usual with { Leak = usual.At };
        t.Check($"cum mouth: a mouth without corners is of usual size ({CumSim.MouthScale(cornerless):F2}), and 6 mm behind its lip is inside ({CumSim.InMouth(cornerless, at - Vector3.UnitZ * 0.006f)})",
            CumSim.MouthScale(cornerless) == 1f && CumSim.InMouth(cornerless, at - Vector3.UnitZ * 0.006f));
    }

    // ---- a clean after a spit, read by a plugin from before the mouth --------------------------------------------------------------------------------

    /// <summary> How a plugin from before the mouth read a cum record: events past a climax seed are not read at all. </summary>
    private static bool OldRead(ReadOnlySpan<byte> record, out byte serial, out byte cleans)
    {
        (serial, cleans) = (record[6], record[11]);
        return record[4] == CumWire.Kind && record[5] == CumWire.Version && record[10] <= (byte)CumWhat.ClimaxSeed;
    }

    private static void OldReaderClean(T t)
    {
        // She pushed out of her vagina (serial 2), both read it; then spat (serial 3), which only the new plugin read; then she cleans herself.
        Span<byte> record = stackalloc byte[CumWire.Bytes];
        var spat = new CumNews(3, 0, 0, CumWhat.PushMouth, 4);
        var (oldSerial, oldCleans, newSerial, newCleans) = ((byte)2, (byte)4, (byte)3, (byte)4);

        CumWire.Write(record, spat with { Cleans = 5 });
        var missed = !OldRead(record, out _, out _);

        var cleaned = CumWire.Cleaned(spat, 77) with { Cleans = 5 };
        CumWire.Write(record, cleaned);
        var oldTakes = OldRead(record, out var serial, out var cleans);
        var oldClean = oldTakes && cleans != oldCleans;
        var oldEvent = oldTakes && serial != oldSerial;
        var newTakes = CumWire.TryRead(record, out var news);
        var newClean = newTakes && news.Cleans != newCleans;
        var newEvent = newTakes && news.Serial != newSerial;
        t.Check($"cum mouth: a clean after a spit reaches a plugin from before the mouth (without it: {(missed ? "missed" : "read")}; with it: clean {oldClean}, as climax seed {news.Seed} under serial {serial})",
            missed && oldClean && oldEvent && serial == 3 && record[10] == (byte)CumWhat.ClimaxSeed && news.Seed == 77);
        t.Check($"cum mouth: and a new plugin takes only the clean from it, no new event (clean {newClean}, new event {newEvent})", newClean && !newEvent);

        var pushed = new CumNews(2, 0, 0, CumWhat.PushVagina, 4);
        t.Check("cum mouth: a clean after anything else leaves the news as it was", CumWire.Cleaned(pushed, 77) == pushed);
    }

    // ---- a pair's push out -------------------------------------------------------------------------------------------------------------------------------

    /// <summary> Her with an anus behind the vagina, filled in <paramref name="sockets"/> while he is in, then out of them. </summary>
    private static CumSimTests.Scene Filled(params int[] sockets)
    {
        var scene = Make();
        var her = scene.Her;
        (her.HasAnus, her.Anus, her.AnusOut) = (true, new Vector3(0f, 0.84f, -0.1f), Vector3.Normalize(new Vector3(0f, -0.5f, -0.85f)));
        (her.Depth, her.AnusDepth, her.MouthDepth) = (0.05f, 0.05f, 0.04f);
        foreach (var socket in sockets)
        {
            for (var k = 0; k < 3; k++)
                scene.Sim.Fill(Her, socket, 1f, Him, 60 + k);
        }

        scene.Step(5);
        (her.Depth, her.AnusDepth, her.MouthDepth) = (0f, 0f, 0f);
        scene.Him.Tip += new Vector3(0f, 0f, 0.5f);
        scene.Step(5);
        return scene;
    }

    private static void PushHeard(T t)
    {
        using (var scene = Filled(1))
        {
            var anus = scene.Sim.FillOf(Her, 1);
            var pushed = scene.Sim.PushHeard(Her, CumWhat.PushVagina);
            t.Check($"cum mouth: a pair's push out of the vagina, with only the anus filled here, pushes the anus ({(pushed ? "pushed" : "not")}, anus {anus * 100f:F0}% then {scene.Sim.FillOf(Her, 1) * 100f:F0}%)",
                pushed && anus > 0f && scene.Sim.FillOf(Her, 1) == 0f && scene.Sim.Counts.PushOuts == 1);
        }

        using (var scene = Filled(0))
        {
            var vagina = scene.Sim.FillOf(Her, 0);
            var pushed = scene.Sim.PushHeard(Her, CumWhat.PushMouth);
            t.Check($"cum mouth: a pair's spit with the mouth empty here does nothing ({(pushed ? "pushed" : "not")}, vagina {vagina * 100f:F0}% then {scene.Sim.FillOf(Her, 0) * 100f:F0}%)",
                !pushed && vagina > 0f && scene.Sim.FillOf(Her, 0) == vagina && scene.Sim.Counts.PushOuts == 0);
        }

        using (var scene = Filled(0))
        {
            var pushed = scene.Sim.PushHeard(Her, CumWhat.PushAnus);
            t.Check($"cum mouth: a pair's push out of the anus, with only the vagina filled here, pushes the vagina ({(pushed ? "pushed" : "not")}, vagina {scene.Sim.FillOf(Her, 0) * 100f:F0}% left)",
                pushed && scene.Sim.FillOf(Her, 0) == 0f && scene.Sim.Counts.PushOuts == 1);
        }

        using (var scene = Filled(0, CumSim.Mouth))
        {
            var pushed = scene.Sim.PushHeard(Her, CumWhat.Shot);
            t.Check("cum mouth: news that is no push out pushes nothing", !pushed && scene.Sim.Counts.PushOuts == 0);
        }
    }

    // ---- another plug in a filled mouth -------------------------------------------------------------------------------------------------------------

    /// <summary> Her mouth filled by him; then <paramref name="by"/> is in it as the game tells (his tip gone 40 cm off), and pulls out. </summary>
    private static (int Snaps, int Spilled, float Fill) Other(ulong by)
    {
        using var scene = Make();
        var (sim, her, him) = (scene.Sim, scene.Her, scene.Him);
        Fill(scene, 300);
        her.InBy = by;
        if (by != Him)
            him.Tip += her.DirectionToWorld(Vector3.UnitZ) * 0.4f;
        scene.Step(20);
        var gushes = sim.Counts.Gushes;
        her.MouthDepth = 0f;
        if (by == Him)
            him.Tip += her.DirectionToWorld(Vector3.UnitZ) * 0.02f;
        scene.Step();
        var spilled = sim.Counts.Gushes - gushes;
        for (var f = 0; f < 60 * 3; f++)
        {
            if (by == Him)
                him.Tip += her.DirectionToWorld(Vector3.UnitZ) * (0.08f * Frame);
            scene.Step();
        }

        return (sim.Counts.Snaps, spilled, sim.FillOf(Her, CumSim.Mouth));
    }

    private static void OtherPlug(T t)
    {
        var someone = Other(0xC0C);
        var thing = Other(CumOpening.Other);
        var untold = Other(0);
        var his = Other(Him);
        t.Check($"cum mouth: another's penis pulled out of a mouth he filled strings nothing to his tip, it only spills ({someone.Snaps} ropes, {someone.Spilled} spilled)",
            someone.Snaps == 0 && someone.Spilled >= 2);
        t.Check($"cum mouth: nor does a toy or a finger ({thing.Snaps} ropes, {thing.Spilled} spilled), nor anything with his tip 40 cm off when the game does not say whose it is ({untold.Snaps} ropes, {untold.Spilled} spilled)",
            thing.Snaps == 0 && thing.Spilled >= 2 && untold.Snaps == 0 && untold.Spilled >= 2);
        t.Check($"cum mouth: his own penis pulled out still strings to his tip ({his.Snaps} rope, {his.Spilled} spilled)", his.Snaps == 1 && his.Spilled >= 2);
    }

    // ---- spat with the head tilted back -------------------------------------------------------------------------------------------------------------

    private static void SpitTilted(T t)
    {
        using var scene = Make();
        var (sim, her, him) = (scene.Sim, scene.Her, scene.Him);
        her.HeadTurn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -40f * MathF.PI / 180f);
        var face = her.DirectionToWorld(her.FaceModel);
        var faceUp = her.DirectionToWorld(Vector3.Transform(Vector3.UnitY, her.HeadTurn));
        him.Tip = her.ToWorld(her.LipModel) + faceUp * 0.008f + face * 0.012f;
        him.TipWay = -face;
        Fill(scene, 1100);
        her.MouthDepth = 0f;
        him.Tip += face * 0.5f;
        scene.Step(30);
        sim.TakeEyes();

        var lip = her.ToWorld(her.LipModel);
        var head = her.ToWorld(her.HeadModel);
        var corner = Vector3.Dot(her.ToWorld(her.CornerModel(1)) - lip, faceUp);
        var before = UpTheFace(scene, lip, head, faceUp);
        var pushed = sim.PushOut(Her, CumSim.Mouth, out _);
        var way = CumSim.SpitWay(new CumOpening(lip, face, her.ToWorld(her.ChinModel), 0f, her.ToWorld(her.CornerModel(1))));
        var floor = sim.Counts.FloorSplats + sim.Counts.Merged;
        scene.Step(60 * 4);

        var eyes = 0;
        foreach (var e in sim.TakeEyes())
            eyes += e.Body == Her && e.Shut > 0f ? 1 : 0;
        var after = UpTheFace(scene, lip, head, faceUp);
        t.Check($"cum mouth: spat with the head tilted 40 degrees back it goes forward, not steeply up (way up {way.Y:F2}, face up {face.Y:F2}), and falls ahead ({sim.Counts.FloorSplats + sim.Counts.Merged - floor} on the floor)",
            pushed && way.Y <= CumSim.SpitRise + 1e-4f && MathF.Abs(new Vector2(way.X, way.Z).Length() - MathF.Sqrt(1f - CumSim.SpitRise * CumSim.SpitRise)) < 1e-3f
            && Vector3.Dot(way, face) > 0.5f && sim.Counts.FloorSplats + sim.Counts.Merged - floor >= 3);
        t.Check($"cum mouth: and nothing lands on her face or eyes ({eyes} eye hits; up the face {Mm(before)} mm before the spit, {Mm(after)} mm after, the corner at {Mm(corner)} mm)",
            eyes == 0 && after <= MathF.Max(before, corner + 0.004f));
    }

    /// <summary> How far up her face (from the lower lip) the highest splat on her head lies. </summary>
    private static float UpTheFace(CumSimTests.Scene scene, Vector3 lip, Vector3 head, Vector3 up)
    {
        scene.Look();
        var highest = float.NegativeInfinity;
        for (var k = 0; k < scene.Count; k++)
        {
            ref var v = ref scene.Views[k];
            if (v.Body == Her && v.Stage == CumPieceStage.Skin && Vector3.Distance(v.At, head) < 0.15f)
                highest = MathF.Max(highest, Vector3.Dot(v.At - lip, up));
        }

        return highest;
    }
}
