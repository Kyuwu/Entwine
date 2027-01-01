using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using Entwine.Cum;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> Checks the cum simulation on made-up bodies: shots, ropes, landing, running, filling, leaking and cleaning.
/// Also that the same seed gives the same shapes, and that a frame allocates no memory. </summary>
internal static class CumSimTests
{
    private const ulong Her = 0xA11CE, Him = 0xB0B, Pair = 0xCA7;
    private const float Frame = 1f / 60f;
    private static readonly Vector3 Camera = new(0f, 1.4f, 2.5f);

    public static void Run(T t)
    {
        SameSeed(t);
        Spacing(t);
        Sunk(t);
        OnTheFloor(t);
        ReadAnew(t);
        SlotsOwned(t);
        NoAllocations(t);
        FillAndDrips(t);
        Bead(t);
        PullOutSnaps(t);
        Eyes(t);
        TakenOut(t);
        Follows(t);
        Stays(t);
        TipDrips(t);
        PairFillLook(t);
        FullerReadAnew(t);
        GiverLeaves(t);
        EyesOpenAgain(t);
        ThroughHair(t);
        OthersPenis(t);
        OverABody(t);
        FillSeed(t);
        Sliders(t);
        Freezes(t);
        Breaks(t);
    }

    /// <summary> The sliders on the Cum card: each end is far from the other, and the usual look is as it always was. </summary>
    private static void Sliders(T t)
    {
        CumLook Look(float amount, float thickness, float seeThrough) => new(Vector3.One, amount, thickness, 2, seeThrough);
        var (least, usual, most) = (Look(0f, 0f, 0f), CumLook.Usual, Look(1f, 1f, 1f));
        t.Check($"cum sliders: amount from {least.Much:F2} over {usual.Much:F2} to {most.Much:F2}", usual.Much == CumLook.UsualMuch && most.Much > 10f * least.Much);
        t.Check($"cum sliders: thickness from {least.Thick:F2} over {usual.Thick:F2} to {most.Thick:F2}", usual.Thick == 1f && most.Thick > 5f * least.Thick);
        var rising = true;
        for (var k = 1; k <= 100; k++)
        {
            var (a, b) = (Look((k - 1) / 100f, (k - 1) / 100f, 0f), Look(k / 100f, k / 100f, 0f));
            rising &= b.Much > a.Much && b.Thick > a.Thick;
        }

        t.Check("cum sliders: every step of amount and thickness is more than the one before", rising);
        var solid = CumLook.Solid(0);
        var water = CumLook.Solid(CumLook.SeeThroughSteps);
        var clearer = true;
        for (var step = 1; step <= CumLook.SeeThroughSteps; step++)
            clearer &= CumLook.Solid(step).Clear < CumLook.Solid(step - 1).Clear && CumLook.Solid(step).Milk < CumLook.Solid(step - 1).Milk && CumLook.Solid(step).Clear < CumLook.Solid(step).Milk;
        t.Check($"cum sliders: see-through 0 is solid, 100 nearly water ({water.Clear:F2}, clouds {water.Milk:F2})", solid == (1f, 1f) && water.Clear < 0.1f && clearer);
        t.Check("cum sliders: another see-through step is another look, the same step the same", least.Key != Look(0f, 0f, 1f).Key && Look(0f, 0f, 0.5f).Key == Look(1f, 1f, 0.51f).Key);

        (int Ropes, int Drops, float Reach) Shot(CumLook look)
        {
            using var scene = Make();
            scene.Sim.SetLook(scene.Him.Key, look, own: true);
            var shot = scene.Sim.Shoot(scene.Him.Key, new Vector3(0f, 1f, 3f), Vector3.UnitZ, 1f, 5);
            return (shot.Ropes, shot.Drops, 0f);
        }

        var (few, some, lots) = (Shot(least), Shot(usual), Shot(most));
        t.Check($"cum sliders: more comes out with more amount ({few.Ropes}+{few.Drops}, {some.Ropes}+{some.Drops}, {lots.Ropes}+{lots.Drops} ropes and drops)",
            some.Ropes == 1 && lots.Ropes == 2 && few.Drops < some.Drops && lots.Drops >= 2 * some.Drops);
    }

    /// <summary> Ropes stuck to two people pressed together break as one of them walks off, instead of being drawn out across the room. </summary>
    private static unsafe void Breaks(T t)
    {
        const ulong beside = 0x77;
        var (broke, across, widest, kept, before, ended) = (0, 0, 0f, 0, 0, 0);
        for (var seed = 0; seed < 6; seed++)
        {
            using var scene = Make(still: false);
            var other = scene.World.Add(new CumTestBody(beside, new Vector3(0.05f, 0f, 0f), 0f));
            for (var k = 0; k < 30; k++)
            {
                // Onto their fronts, where now the one and now the other is nearest.
                var from = new Vector3(-0.12f + 0.03f * ((k * 7 + seed) % 10), 0.80f + 0.02f * k, 0.45f);
                scene.Sim.Shoot(scene.Him.Key, from, Vector3.Normalize(new Vector3(0.25f, 0.05f, -1f)), 1f, (uint)(seed * 100 + k));
                scene.Step(6);
            }

            scene.Step(200);
            scene.Look();
            var bodies = new Dictionary<int, HashSet<ulong>>();
            for (var k = 0; k < scene.Count; k++)
            {
                ref var v = ref scene.Views[k];
                if (v.Rope < 0 || !v.Shot)
                    continue;
                before++;
                if (v.Stage == CumPieceStage.Skin)
                    (bodies.TryGetValue(v.Rope, out var on) ? on : bodies[v.Rope] = []).Add(v.Body);
            }

            foreach (var on in bodies.Values)
                across += on.Count > 1 ? 1 : 0;

            for (var k = 1; k <= 90; k++)
            {
                other.Character!.Place(new Vector3(0.05f + 0.02f * k, 0f, 0f), 0f, 1f);
                scene.Step();
            }

            scene.Step(10);
            scene.Look();
            var last = new Dictionary<int, (int Point, Vector3 At)>();
            for (var k = 0; k < scene.Count; k++)
            {
                ref var v = ref scene.Views[k];
                if (v.Rope < 0 || !v.Shot)
                    continue;
                kept++;
                if (last.TryGetValue(v.Rope, out var was) && v.Point == was.Point + 1)
                    widest = MathF.Max(widest, Vector3.Distance(was.At, v.At));
                last[v.Rope] = (v.Point, v.At);
            }

            broke += scene.Sim.Counts.Broke;
            scene.Sim.CleanAll();
            scene.Step(2);
            ended += scene.Sim.Live;
        }

        t.Check($"cum sim: ropes stuck to two people break as one walks off ({across} lay across both, {broke} breaks)", across > 0 && broke > 0);
        t.Check($"cum sim: none is drawn out far (widest {widest * 100f:F0} cm between two points)", widest < CumRopesLimit);
        t.Check($"cum sim: and both halves stay ({kept} points of {before})", kept > before * 0.75f);
        t.Check($"cum sim: cleaned after that, every piece is given back ({ended} left)", ended == 0);
    }

    /// <summary> The furthest two neighbouring points of a rope may be apart: a spacing and the most it stretches, and a little for a frame's way. </summary>
    private const float CumRopesLimit = CumSim.MostSpacing + CumSim.BreakMost + 0.03f;

    /// <summary> Cum's code is compiled ahead of the first shot, and a freeze says whose it was. </summary>
    private static void Freezes(T t)
    {
        t.Check("cum warm-up: its code compiles ahead of the first shot", CumWarmUp.Compile() > 200);

        var said = new List<string>();
        var watch = new Deform.FreezeWatch(said.Add);
        long At(double seconds) => 1 + (long)(seconds * System.Diagnostics.Stopwatch.Frequency);
        watch.Frame(At(1.0), At(1.002));
        watch.Frame(At(1.016), At(1.018));
        t.Check("freeze log: nothing while all is well", said.Count == 0);
        watch.Frame(At(6.016), At(6.018));
        t.Check($"freeze log: a game that stood still says for how long, and that it was not Entwine (\"{(said.Count > 0 ? said[^1] : string.Empty)}\")", said.Count == 1 && said[0].Contains("stood still") && said[0].Contains(" 2 ms"));
        watch.Frame(At(6.034), At(6.114));
        watch.Frame(At(6.130), At(6.210));
        t.Check($"freeze log: a slow step of its own is told, once in a while (\"{(said.Count > 0 ? said[^1] : string.Empty)}\")", said.Count == 2 && said[1].Contains("slow") && said[1].Contains(" 80 ms"));
    }

    private static string Mm(float metres) => (metres * 1000f).ToString("F1", CultureInfo.InvariantCulture);

    // ---- the scene -----------------------------------------------------------------------------------------------------------------------------------------

    internal sealed class Scene : IDisposable
    {
        public required CumTestWorld World;
        public required CumTestBody Her, Him;
        public required CumSim Sim;
        public readonly CumPieceView[] Views = new CumPieceView[4096];
        public int Count;

        public void Dispose() => World.Dispose();

        public void Step(int frames = 1)
        {
            for (var k = 0; k < frames; k++)
            {
                World.Frame();
                Sim.Step(Frame, Camera);
            }
        }

        public void Look() => Count = Math.Min(Sim.Pieces(Views), Views.Length);
    }

    /// <summary> Her standing at the middle facing +z, an opening between her legs; his tip half a metre in front of her at hip height, pointing at her. </summary>
    internal static Scene Make(bool still = true, uint look = 0)
    {
        var world = new CumTestWorld { Still = still };
        var her = world.Add(new CumTestBody(Her, Vector3.Zero, 0f));
        (her.HasOpening, her.Opening, her.OpeningOut) = (true, new Vector3(0f, 0.822f, 0.104f), Vector3.Normalize(new Vector3(0f, -0.6f, 0.8f)));
        var him = world.Add(new CumTestBody(Him, new Vector3(0f, 0.95f, 0.5f), new Vector3(0f, 0.3f, -1f)));
        var sim = new CumSim(world);
        sim.SetLook(Him, look == 0 ? CumLook.Usual : new CumLook(new Vector3(0.9f, 0.85f, 0.7f), 1f, 1f, 5), own: true);
        return new Scene { World = world, Her = her, Him = him, Sim = sim };
    }

    /// <summary> A climax's six pulses out of his tip, as the climax spaces them, stepping on between. </summary>
    internal static void Climax(Scene scene, uint seed)
    {
        var (sim, him) = (scene.Sim, scene.Him);
        var start = sim.Now;
        for (var k = 0; k < Deform.Climax.Pulses; k++)
        {
            while (sim.Now - start < Deform.Climax.PulseAt[k] - Deform.Climax.PulseAt[0])
                scene.Step();
            sim.Shoot(Him, him.Tip, him.TipWay, Deform.Climax.PulseStrengths[k], seed * 31u + (uint)k);
        }
    }

    // ---- checks -------------------------------------------------------------------------------------------------------------------------------------------

    private static void SameSeed(T t)
    {
        using var one = Make();
        using var two = Make();
        using var other = Make();
        var (frames, same, differs) = (0, true, false);
        for (var k = 0; k < Deform.Climax.Pulses; k++)
        {
            var at = Deform.Climax.PulseAt[k] - Deform.Climax.PulseAt[0];
            while (one.Sim.Now < at)
            {
                one.Step();
                two.Step();
                other.Step();
                same &= SamePoses(one.Sim, two.Sim);
                differs |= !SamePoses(one.Sim, other.Sim);
                frames++;
            }

            one.Sim.Shoot(Him, one.Him.Tip, one.Him.TipWay, Deform.Climax.PulseStrengths[k], 7u * 31u + (uint)k);
            two.Sim.Shoot(Him, two.Him.Tip, two.Him.TipWay, Deform.Climax.PulseStrengths[k], 7u * 31u + (uint)k);
            other.Sim.Shoot(Him, other.Him.Tip, other.Him.TipWay, Deform.Climax.PulseStrengths[k], 8u * 31u + (uint)k);
        }

        for (var f = 0; f < 300; f++)
        {
            one.Step();
            two.Step();
            other.Step();
            same &= SamePoses(one.Sim, two.Sim);
            differs |= !SamePoses(one.Sim, other.Sim);
            frames++;
        }

        t.Check($"cum sim: the same seeds make the very same poses on two screens, every frame of a climax and after ({frames} frames, {one.Sim.Live} pieces)", same && one.Sim.Live > 20);
        t.Check("cum sim: other seeds make other shapes", differs);
    }

    private static bool SamePoses(CumSim a, CumSim b)
    {
        for (var l = 0; l < CumSlots.Looks; l++)
        {
            if (a.Wanted(l) != b.Wanted(l))
                return false;

            for (var s = 0; s < a.Wanted(l); s++)
            {
                if (!MemoryMarshal.AsBytes(a.Pose(l, s).Bones.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(b.Pose(l, s).Bones.AsSpan())))
                    return false;
            }
        }

        return true;
    }

    /// <summary> The worst gap between two neighbouring points of a shot's rope, as a share off its spacing. </summary>
    private static float WorstSpacing(Scene scene, out int pairs)
    {
        var (worst, n) = (0f, 0);
        for (var k = 0; k + 1 < scene.Count; k++)
        {
            ref var a = ref scene.Views[k];
            ref var b = ref scene.Views[k + 1];
            if (!a.Shot || a.Rope != b.Rope || b.Point != a.Point + 1 || a.Stage == CumPieceStage.Waiting || b.Stage == CumPieceStage.Waiting)
                continue;

            var off = MathF.Abs(Vector3.Distance(a.At, b.At) / a.Spacing - 1f);
            worst = MathF.Max(worst, off);
            n++;
        }

        pairs = n;
        return worst;
    }

    /// <summary> Where his tip is for the spacing and skin checks: at her belly, her chest (the breasts' edges, ropes hanging off them), from a side. </summary>
    private static readonly (Vector3 Tip, Vector3 Way)[] Aims =
    [
        (new Vector3(0f, 0.95f, 0.5f), new Vector3(0f, 0.3f, -1f)),
        (new Vector3(0f, 1.15f, 0.45f), new Vector3(0f, 0.25f, -1f)),
        (new Vector3(0.2f, 1.2f, 0.4f), new Vector3(-0.5f, 0.2f, -1f)),
        (new Vector3(0f, 1.0f, 0.3f), new Vector3(0f, 0.6f, -1f)),
        (new Vector3(-0.1f, 1.3f, 0.35f), new Vector3(0.1f, 0.1f, -1f)),
    ];

    private static void Spacing(T t)
    {
        var (worst, pairs) = (0f, 0);
        var (inside, deepest, landed, pieces) = (0, 0f, 0, 0);
        var (rings, ringsInside, ringDeepest) = (0, 0, 0f);
        for (var a = 0; a < Aims.Length; a++)
        {
            using var scene = Make();
            (scene.Him.Tip, scene.Him.TipWay) = (Aims[a].Tip, Vector3.Normalize(Aims[a].Way));
            var start = scene.Sim.Now;
            Climax(scene, 11u + (uint)a);
            while (scene.Sim.Now - start < 6.0)
            {
                scene.Step();
                scene.Look();
                worst = MathF.Max(worst, WorstSpacing(scene, out var n));
                pairs += n;
            }

            // Nothing inside her: landed pieces and the rings drawn between them.
            for (var k = 0; k < scene.Count; k++)
            {
                ref var v = ref scene.Views[k];
                if (v.Stage is CumPieceStage.Waiting)
                    continue;

                pieces++;
                landed += v.Stage == CumPieceStage.Skin ? 1 : 0;
                var outside = scene.Her.Outside(v.At);
                deepest = MathF.Min(deepest, outside);
                inside += outside < -0.002f ? 1 : 0;
            }

            for (var l = 0; l < CumSlots.Looks; l++)
            {
                for (var s = 0; s < scene.Sim.Wanted(l); s++)
                {
                    var bones = scene.Sim.Pose(l, s).Bones;
                    for (var bone = CumStandInPose.Rings; bone < CumStandInPose.Pieces; bone++)
                    {
                        if (bones[bone].Size == Vector3.Zero)
                            continue;

                        var outside = scene.Her.Outside(bones[bone].At);
                        rings++;
                        ringDeepest = MathF.Min(ringDeepest, outside);
                        ringsInside += outside < -0.003f ? 1 : 0;
                    }
                }
            }
        }

        t.Check($"cum sim: a rope's points keep their spacing within 5%, flying, landing and lying, shot at her belly, chest and side ({worst * 100f:F1}% off at worst, {pairs} gaps seen)",
            worst <= 0.05f && pairs > 2000);
        t.Check($"cum sim: no piece ends inside her skin ({inside} of {pieces} more than 2 mm in, {landed} on her skin, deepest {Mm(deepest)} mm)", inside == 0 && landed > 150);
        t.Check($"cum sim: no rope ring drawn inside her skin ({ringsInside} of {rings} more than 3 mm in, deepest {Mm(ringDeepest)} mm)", ringsInside == 0 && rings > 100);
    }

    /// <summary> Replays seeds that once left splats inside the skin where her breasts meet chest and belly.
    /// No landed piece may be more than about 1 mm under the skin. </summary>
    private static void Sunk(T t)
    {
        var (splats, ropes, worstSplat, worstRope, seenSplats, seenRopes) = (0, 0, 0f, 0f, 0, 0);
        var (worstSeed, worstAim) = (0u, 0);
        foreach (var seed in new uint[] { 200, 700, 900, 1500, 300, 1100 })
        {
            for (var a = 0; a < Aims.Length; a++)
            {
                using var scene = Make();
                (scene.Him.Tip, scene.Him.TipWay) = (Aims[a].Tip, Vector3.Normalize(Aims[a].Way));
                var (start, pulse) = (scene.Sim.Now, 0);
                while (scene.Sim.Now - start < 8.0)
                {
                    if (pulse < Deform.Climax.Pulses && scene.Sim.Now - start >= Deform.Climax.PulseAt[pulse] - Deform.Climax.PulseAt[0])
                    {
                        scene.Sim.Shoot(Him, scene.Him.Tip, scene.Him.TipWay, Deform.Climax.PulseStrengths[pulse], seed * 31u + (uint)pulse);
                        pulse++;
                    }

                    scene.Step();
                    scene.Look();
                    for (var k = 0; k < scene.Count; k++)
                    {
                        ref var v = ref scene.Views[k];
                        if (v.Stage != CumPieceStage.Skin || v.Body != Her)
                            continue;

                        var outside = scene.Her.Outside(v.At);
                        if (v.Shot)
                        {
                            seenRopes++;
                            ropes += outside < -0.0012f ? 1 : 0;
                            worstRope = MathF.Min(worstRope, outside);
                        }
                        else if (v.Kind == CumKind.Splat)
                        {
                            seenSplats++;
                            splats += outside < -0.0012f ? 1 : 0;
                            if (outside < worstSplat)
                                (worstSplat, worstSeed, worstAim) = (outside, seed, a);
                        }
                    }
                }
            }
        }

        t.Check($"cum sim: over six seeds and five aims no landed splat is more than 1.2 mm inside her ({splats} of {seenSplats} seen, deepest {Mm(worstSplat)} mm, seed {worstSeed} aim {worstAim})",
            splats == 0 && seenSplats > 1000);
        t.Check($"cum sim: nor a rope point lying on her ({ropes} of {seenRopes} seen, deepest {Mm(worstRope)} mm)", ropes == 0 && seenRopes > 1000);
    }

    private static void OnTheFloor(T t)
    {
        using var scene = Make();
        scene.Her.Takes = false;
        scene.World.Floor = 0.02f;
        Climax(scene, 23);
        scene.Step(240);
        scene.Look();
        var (floor, off, flying) = (0, 0, 0);
        var (low, high) = (float.MaxValue, float.MinValue);
        for (var k = 0; k < scene.Count; k++)
        {
            ref var v = ref scene.Views[k];
            if (v.Stage == CumPieceStage.Flying && v.Kind != CumKind.Tube)
                flying++;
            if (v.Stage != CumPieceStage.Floor)
                continue;

            floor++;
            var above = v.At.Y - scene.World.Floor;
            (low, high) = (MathF.Min(low, above), MathF.Max(high, above));
            off += above < 0f || above > 0.7f * v.Radius + 0.001f ? 1 : 0;
        }

        t.Check($"cum sim: with no one to land on, it all lies on the floor at its height ({floor} pieces, {off} off it, {Mm(low)} to {Mm(high)} mm over it, {flying} drops still flying)",
            floor > 30 && off == 0 && flying == 0);
        var worst = WorstSpacing(scene, out var pairs);
        t.Check($"cum sim: ropes lying on the floor keep their spacing ({worst * 100f:F1}% off at worst, {pairs} gaps)", worst <= 0.05f && pairs > 10);
    }

    private static void ReadAnew(T t)
    {
        using var scene = Make();
        Climax(scene, 31);
        scene.Step(180);
        scene.Look();
        var before = new Dictionary<(int, int), Vector3>();
        for (var k = 0; k < scene.Count; k++)
        {
            if (scene.Views[k].Stage == CumPieceStage.Skin && scene.Views[k].Body == Her)
                before[(scene.Views[k].Rope, scene.Views[k].Point)] = scene.Views[k].At;
        }

        scene.Her.ReadSkinAnew(0.0135f, 0.37f);
        scene.Step();
        scene.Look();
        var (kept, moved) = (0, 0f);
        for (var k = 0; k < scene.Count; k++)
        {
            ref var v = ref scene.Views[k];
            if (v.Stage != CumPieceStage.Skin || v.Body != Her || !before.TryGetValue((v.Rope, v.Point), out var was))
                continue;

            kept++;
            moved = MathF.Max(moved, Vector3.Distance(was, v.At));
        }

        t.Check($"cum sim: her skin read anew, the cum on it finds its place on the new one ({kept} of {before.Count} kept, moved {Mm(moved)} mm at most; {scene.Sim.Counts.Moved} moved, {scene.Sim.Counts.Lost} lost)",
            before.Count > 30 && kept >= before.Count * 0.95f && moved < 0.015f);

        scene.Step(60);
        scene.Look();
        var (inside, onHer) = (0, 0);
        for (var k = 0; k < scene.Count; k++)
        {
            if (scene.Views[k].Stage != CumPieceStage.Skin)
                continue;
            onHer++;
            inside += scene.Her.Outside(scene.Views[k].At) < -0.002f ? 1 : 0;
        }

        t.Check($"cum sim: and a second later it still lies on her, none of it inside ({onHer} on her, {inside} inside)", onHer >= kept * 0.95f && inside == 0);
    }

    private static void SlotsOwned(T t)
    {
        using var scene = Make();
        scene.Sim.SetLook(Pair, new CumLook(new Vector3(0.4f, 0.8f, 1f), 1f, 0.8f, 5));
        var (shared, checks, fullyOwned) = (0, 0, true);
        var taken = new HashSet<(int, int, int)>();
        var ropesSeen = new HashSet<int>();
        for (var round = 0; round < 8; round++)
        {
            Climax(scene, (uint)(100 + round));
            for (var k = 0; k < Deform.Climax.Pulses; k++)
                scene.Sim.Shoot(Pair, scene.Him.Tip + new Vector3(0.05f, 0f, 0f), scene.Him.TipWay, 1f, (uint)(900 + round * 8 + k));
            scene.Step(30);

            scene.Look();
            taken.Clear();
            ropesSeen.Clear();
            var slots = 0;
            for (var k = 0; k < scene.Count; k++)
            {
                ref var v = ref scene.Views[k];
                if (v.Kind == CumKind.Tube && !ropesSeen.Add(v.Rope))
                    continue;

                slots++;
                shared += taken.Add((v.Look, v.Stand, v.Bone)) ? 0 : 1;
                if (v.Bone1 >= 0)
                {
                    slots++;
                    shared += taken.Add((v.Look, v.Stand1, v.Bone1)) ? 0 : 1;
                }

                fullyOwned &= scene.Sim.Slots.Taken(v.Look, v.Kind, v.Stand, v.Kind == CumKind.Tube ? (v.Bone - CumStandInPose.Rings) / CumStandInPose.RingsPerTube : v.Bone - (v.Kind == CumKind.Drop ? 0 : CumStandInPose.Splats));
            }

            var used = 0;
            for (var l = 0; l < CumSlots.Looks; l++)
            {
                for (var s = 0; s < CumSlots.StandIns; s++)
                    used += scene.Sim.Slots.Used(l, s);
            }

            fullyOwned &= used == slots;
            checks++;
        }

        t.Check($"cum sim: no two pieces ever share a slot, and every taken slot has its piece ({shared} shared over {checks} looks, {scene.Sim.Counts.Evicted} old pieces gave theirs to new ones)",
            shared == 0 && fullyOwned && scene.Sim.Counts.Evicted > 0);
        t.Check($"cum sim: two looks, each on its own stand-ins (yours {scene.Sim.Wanted(0)}, the pair's {scene.Sim.Wanted(1)})", scene.Sim.Wanted(0) > 0 && scene.Sim.Wanted(1) > 0 && scene.Sim.LookOn(1));
    }

    private static void NoAllocations(T t)
    {
        using var scene = Make();

        // Once through everything first, so nothing is made for the first time while counting.
        Through(scene, 50);
        scene.Sim.PushOut(Her);
        scene.Step(600);

        var before = GC.GetAllocatedBytesForCurrentThread();
        Through(scene, 60);
        var after = GC.GetAllocatedBytesForCurrentThread();
        t.Check($"cum sim: 600 frames of a climax, a fill, a pull-out and drips allocate nothing ({after - before} bytes, {scene.Sim.Live} pieces at the end)", after == before);
    }

    /// <summary> 600 frames: a climax outside, then six pulses inside her, held in, pulled out and dripping. </summary>
    private static void Through(Scene scene, uint seed)
    {
        var (sim, him, her) = (scene.Sim, scene.Him, scene.Her);
        var tip = him.Tip;
        var pulse = 0;
        for (var f = 0; f < 600; f++)
        {
            if (f % 36 == 0 && pulse < Deform.Climax.Pulses)
            {
                sim.Shoot(Him, him.Tip, him.TipWay, Deform.Climax.PulseStrengths[pulse], seed + (uint)pulse);
                pulse++;
            }

            if (f == 250)
                her.Depth = 0.05f;
            if (f is >= 260 and < 320 && f % 10 == 0)
                sim.Fill(Her, 0, 1f, Him);
            if (f == 400)
            {
                her.Depth = 0f;
                him.Tip = her.ToWorld(her.Opening);
            }

            if (f > 400)
                him.Tip += her.DirectionToWorld(her.OpeningOut) * (0.1f * Frame);
            scene.Step();
        }

        him.Tip = tip;
    }

    private static void FillAndDrips(T t)
    {
        using var scene = Make();
        var (sim, her, him) = (scene.Sim, scene.Her, scene.Him);
        her.Depth = 0.05f;
        him.Tip = her.ToWorld(her.Opening);
        var expected = 0f;
        for (var k = 0; k < Deform.Climax.Pulses; k++)
        {
            sim.Fill(Her, 0, Deform.Climax.PulseStrengths[k], Him);
            expected = MathF.Min(1f, expected + CumSim.FillEach * Deform.Climax.PulseStrengths[k] * CumLook.Usual.Much);
            scene.Step(36);
        }

        t.Check($"cum sim: six pulses inside fill her by their strengths ({sim.FillOf(Her, 0) * 100f:F1}%, {expected * 100f:F1}% expected)", MathF.Abs(sim.FillOf(Her, 0) - expected) < 1e-4f);
        scene.Step(600);
        t.Check($"cum sim: held in after, a little leaks out now and then and runs down her ({sim.Counts.Leaks} leaks in 10 s)", sim.Counts.Leaks is >= 2 and <= 6);

        // Pulled out at 8 cm a second.
        her.Depth = 0f;
        var way = her.DirectionToWorld(her.OpeningOut);
        for (var f = 0; f < 60 * 100; f++)
        {
            if (f < 180)
                him.Tip += way * (0.08f * Frame);
            scene.Step();
        }

        var left = expected - CumSim.GushTakes;
        var drips = (int)MathF.Ceiling(left / CumSim.DripTakes - 1e-3f);
        var c = sim.Counts;
        t.Check($"cum sim: pulled out, a rope strings out and snaps {Mm(c.LastSnap)} mm off after {c.LastSnapAfter:F2} s, and {c.Gushes} drops gush out",
            c.Snaps == 1 && c.LastSnap is >= CumSim.PullLeast and <= CumSim.PullMost && c.Gushes is >= 3 and <= 6);
        t.Check($"cum sim: then it drips until empty ({c.Drips} drips, {drips} expected, {sim.FillOf(Her, 0) * 100f:F0}% left), the drops pooling on the floor ({c.Pools} pools, {c.Merged} joined them)",
            c.Drips == drips && sim.FillOf(Her, 0) == 0f && c.Pools >= 1 && c.Merged >= 1);

        // Filled again and pushed out.
        her.Depth = 0.05f;
        for (var k = 0; k < 4; k++)
            sim.Fill(Her, 0, 1f, Him);
        scene.Step(10);
        her.Depth = 0f;
        scene.Step(10);
        var pooled = c.Pools + c.Merged;
        var pushed = sim.PushOut(Her);
        scene.Step(60 * 6);
        t.Check($"cum sim: push out lets it all out as a stream that pools ({sim.FillOf(Her, 0) * 100f:F0}% left, {sim.Counts.Pools + sim.Counts.Merged - pooled} more in pools)",
            pushed && sim.FillOf(Her, 0) == 0f && sim.Counts.PushOuts == 1 && sim.Counts.Pools + sim.Counts.Merged - pooled >= 5);

        // Someone joins the scene ahead of her (her place in the list changes) and she pushes out before the next step: it comes out of her.
        using var late = Make();
        late.Her.Depth = 0.05f;
        for (var k = 0; k < 4; k++)
            late.Sim.Fill(Her, 0, 1f, Him);
        late.Step(10);
        late.Her.Depth = 0f;
        late.Step(10);
        late.World.All.Insert(0, new CumTestBody(Pair, new Vector3(1f, 0f, 0f), 0f));
        var pushedLate = late.Sim.PushOut(Her);
        late.Step(5);
        late.Look();
        var fromHer = 0;
        var opening = late.Her.ToWorld(late.Her.Opening);
        for (var k = 0; k < late.Count; k++)
            fromHer += late.Views[k].Kind == CumKind.Tube && late.Views[k].Stage != CumPieceStage.Waiting && Vector3.Distance(late.Views[k].At, opening) < 0.05f ? 1 : 0;

        t.Check($"cum sim: a push out asked for as someone joins ahead of her in the scene still comes out of her ({(pushedLate ? "pushed" : "refused")}, {fromHer} stream points by her opening)",
            pushedLate && fromHer > 0);
    }

    /// <summary> An opening that is full by the count keeps one bead in it while nothing is in and no plug shuts it. </summary>
    private static void Bead(T t)
    {
        using var scene = Make();
        var (sim, her) = (scene.Sim, scene.Her);
        Vector3 Middle() => her.ToWorld(her.Opening);
        var way = Vector3.Normalize(her.DirectionToWorld(her.OpeningOut));
        (int Count, Vector3 At, Vector3 Normal, float Radius, float High, bool Shown) Beads()
        {
            scene.Look();
            var (count, at, normal, radius, high, shown) = (0, Vector3.Zero, Vector3.Zero, 0f, 0f, true);
            for (var k = 0; k < scene.Count; k++)
            {
                if (!scene.Views[k].Bead)
                    continue;

                (count, at, normal, radius, high) = (count + 1, scene.Views[k].At, scene.Views[k].Normal, scene.Views[k].Radius, scene.Views[k].High);
                shown &= scene.Views[k] is { Kind: CumKind.Splat, Stage: CumPieceStage.Skin, Body: Her, Shown: true };
            }

            return (count, at, normal, radius, high, shown);
        }

        // How far it is from the line through the opening's middle, and how far its top stands over the edge (under it: below zero).
        float Beside(Vector3 at) => ((at - Middle()) - way * Vector3.Dot(at - Middle(), way)).Length();
        float Over(Vector3 at, float high) => Vector3.Dot(at - Middle(), way) + high;

        void Full(int frames, float loads, float half = 0.008f)
        {
            for (var f = 0; f < frames; f++)
            {
                sim.Brim(Her, 0, loads, Him, half);
                scene.Step();
            }
        }

        scene.Step(30);
        t.Check("cum bead: an opening that holds nothing shows none", Beads().Count == 0 && sim.Live == 0);

        Full(120, 2f);
        var first = Beads();
        Full(60 * 30, 2f);
        var later = Beads();
        t.Check($"cum bead: full with 2 loads and nothing in, an opening 16 mm across shows one fill ({first.Count}) as wide as it is ({Mm(2f * first.Radius)} mm), "
                + $"in its middle ({Mm(Beside(first.At))} mm beside it), facing out, {Mm(first.High)} mm high with its top {Mm(Over(first.At, first.High))} mm over the opening's middle; "
                + $"half a minute on it is the same one, where it was ({later.Count}, {Mm(Vector3.Distance(later.At, first.At))} mm off, {sim.Counts.Beads} laid, {sim.Live} pieces in all)",
            first is { Count: 1, Shown: true } && MathF.Abs(first.Radius - 0.008f) < 0.0005f && Beside(first.At) < 0.0005f && Vector3.Dot(first.Normal, way) > 0.999f
            && first.High is > 0.004f and <= CumSim.BeadTopMost + CumSim.BeadSunkMost && Over(first.At, first.High) is > 0.002f and <= CumSim.BeadTopMost
            && later is { Count: 1, Shown: true } && Vector3.Distance(later.At, first.At) < 0.0005f && sim.Counts.Beads == 1 && sim.Live == 1);

        // The opening wider and narrower: the fill goes with it, within its bounds.
        Full(120, 2f, 0.013f);
        var wider = Beads();
        Full(120, 2f, 0.05f);
        var widest = Beads();
        Full(120, 2f, 0.001f);
        var narrow = Beads();
        t.Check($"cum bead: it is as wide as the opening is open: {Mm(2f * wider.Radius)} mm in one 26 mm across, at the most {Mm(2f * widest.Radius)} mm, in one nearly shut {Mm(2f * narrow.Radius)} mm; its top never more than {Mm(CumSim.BeadTopMost)} mm over the opening's middle ({Mm(Over(widest.At, widest.High))})",
            wider.Count == 1 && MathF.Abs(wider.Radius - 0.013f) < 0.0008f && MathF.Abs(widest.Radius - CumSim.BeadMost) < 0.0008f && MathF.Abs(narrow.Radius - CumSim.BeadLeast) < 0.0005f
            && Over(widest.At, widest.High) <= CumSim.BeadTopMost + 1e-5f && Over(narrow.At, narrow.High) > 0.0015f && sim.Counts.Beads == 1);

        Full(120, 2f);
        var back = Beads();
        Full(60 * 4, 0.3f);
        var less = Beads();
        t.Check($"cum bead: with less in it, it stands lower in the opening: its top {Mm(Over(less.At, less.High))} mm over the opening's middle at 0.3 loads, {Mm(Over(back.At, back.High))} mm at 2",
            less.Count == 1 && less.High < back.High && Over(less.At, less.High) is > 0.0015f && Over(less.At, less.High) < Over(back.At, back.High) - 0.0008f && Beside(less.At) < 0.0005f);

        // The opening moves (the body's skin with a pose): it is in the middle again at once.
        var rest = her.Opening;
        her.Opening = rest + new Vector3(0.004f, -0.003f, 0.002f);
        Full(2, 2f);
        var moved = Beads();
        var movedBeside = Beside(moved.At);
        her.Opening = rest;
        Full(60, 2f);
        t.Check($"cum bead: it goes with the opening as that moves 5 mm ({Mm(movedBeside)} mm beside its new middle two frames on, {moved.Count} of it, {Mm(Beside(Beads().At))} mm once it is back)",
            moved is { Count: 1, Shown: true } && movedBeside < 0.0005f && sim.Counts.Beads == 1 && Beside(Beads().At) < 0.0005f);

        // Something goes in, and out again.
        her.Depth = 0.05f;
        Full(30, 2f);
        var entered = Beads().Count;
        Full(60 * 3, 2f);
        her.Depth = 0f;
        Full(12, 2f);
        var soon = Beads().Count;
        Full(120, 2f);
        var again = Beads();
        t.Check($"cum bead: it is gone as something goes in ({entered} half a second on), not back the moment that is out ({soon}), and back soon after ({again.Count}, {sim.Counts.Beads} laid)",
            entered == 0 && soon == 0 && again is { Count: 1, Shown: true } && sim.Counts.Beads == 2);

        // No longer full: a plug shuts it, or it ran out. It shrinks where it is, also as the body moves meanwhile.
        var (leastLeft, mostBeside) = (1, 0f);
        for (var f = 0; f < (int)((CumSim.ShrinkFor + CumSim.BeadGoes) * 60f) - 6; f++)
        {
            her.Opening = rest + new Vector3(0.004f, -0.003f, 0.002f) * MathF.Sin(f * 0.05f);
            scene.Step();
            var going = Beads();
            (leastLeft, mostBeside) = (Math.Min(leastLeft, going.Count), MathF.Max(mostBeside, Beside(going.At)));
        }

        her.Opening = rest;
        scene.Step(36);
        t.Check($"cum bead: once it is no longer full it shrinks in the middle of the opening ({leastLeft} of it, at the most {Mm(mostBeside)} mm beside), and then nothing is left ({Beads().Count} shown, {sim.Live} pieces)",
            leastLeft == 1 && mostBeside < 0.0005f && Beads().Count == 0 && sim.Live == 0);

        // Filled by a climax seen here, then counted full: it is there with the drips, and stays after they end.
        her.Depth = 0.05f;
        scene.Him.Tip = Middle();
        for (var k = 0; k < Deform.Climax.Pulses; k++)
        {
            sim.Fill(Her, 0, Deform.Climax.PulseStrengths[k], Him);
            Full(36, 1f);
        }

        her.Depth = 0f;
        scene.Him.Tip = Middle() + way * 0.4f;
        Full(60 * 20, 1f);
        var dripping = (Beads().Count, sim.Counts.Drips);
        Full(60 * 120, 1f);
        t.Check($"cum bead: after a climax seen here it shows while it drips ({dripping.Count} fill, {dripping.Drips} drips in 20 s), and still two minutes on, when the drips are over ({Beads().Count})",
            dripping is { Count: 1, Drips: >= 1 } && Beads().Count == 1);

        // What he left may not be inside any more: its fill goes at once too, and is not left on the skin.
        var beforeRule = Beads().Count;
        sim.KeepTo(Her, Him, PairCum.Body);
        var afterRule = Beads().Count;
        Full(120, 1f);
        var beforeOff = Beads().Count;
        her.HasOpening = false;
        scene.Step(2);
        t.Check($"cum bead: it goes at once with what may not be inside ({beforeRule}, then {afterRule}), and with an opening that is switched off ({beforeOff}, then {Beads().Count})",
            beforeRule == 1 && afterRule == 0 && beforeOff == 1 && Beads().Count == 0);

        // Many full openings near: two places are left for a climax to fill.
        using var crowd = Make();
        for (var k = 0; k < CumSim.MostHoles; k++)
            crowd.Sim.Brim(0x5000ul + (ulong)k, k % 2, 2f, 0);
        crowd.Her.Depth = 0.05f;
        crowd.Sim.Fill(Her, 0, 1f, Him);
        crowd.Sim.Fill(Her, 1, 1f, Him);
        t.Check($"cum bead: with many full openings near, a climax still fills ({crowd.Sim.FillOf(Her, 0) * 100f:F0} % and {crowd.Sim.FillOf(Her, 1) * 100f:F0} %)",
            crowd.Sim.FillOf(Her, 0) > 0f && crowd.Sim.FillOf(Her, 1) > 0f);
    }

    private static void PullOutSnaps(T t)
    {
        var (least, most, all) = (float.MaxValue, 0f, true);
        for (var k = 0; k < 8; k++)
        {
            using var scene = Make();
            var (sim, her, him) = (scene.Sim, scene.Her, scene.Him);
            var key = Her;
            her.Depth = 0.05f;
            him.Tip = her.ToWorld(her.Opening);
            for (var p = 0; p < 3 + k; p++)
                sim.Fill(key, 0, 1f, Him, 100 + 8 * k + p);
            scene.Step(10 + 7 * k);
            her.Depth = 0f;
            var way = her.DirectionToWorld(her.OpeningOut);
            for (var f = 0; f < 240; f++)
            {
                him.Tip += way * ((0.05f + 0.02f * k) * Frame);
                scene.Step();
            }

            all &= sim.Counts.Snaps == 1;
            (least, most) = (MathF.Min(least, sim.Counts.LastSnap), MathF.Max(most, sim.Counts.LastSnap));
        }

        t.Check($"cum sim: the pull-out rope always snaps between 6 and 14 cm ({Mm(least)} to {Mm(most)} mm over eight pull-outs)",
            all && least >= CumSim.PullLeast && most <= CumSim.PullMost && most - least > 0.03f);

        using var back = Make();
        back.Her.Depth = 0.05f;
        back.Him.Tip = back.Her.ToWorld(back.Her.Opening);
        back.Sim.Fill(Her, 0, 1f, Him);
        back.Sim.Fill(Her, 0, 1f, Him);
        back.Step(10);
        back.Her.Depth = 0f;
        back.Step(15);
        var strung = back.Sim.Live;
        back.Her.Depth = 0.04f;
        back.Step(200);
        t.Check($"cum sim: back in before it snapped, the rope is gone and nothing snaps ({back.Sim.Counts.Snaps} snaps)", back.Sim.Counts.Snaps == 0 && strung > 0);
    }

    private static void Eyes(T t)
    {
        using var scene = Make();
        var eye = scene.World.All[0].ToWorld(CumTestWorld.EyeModel(scene.Her, 0));
        scene.Him.Tip = eye + new Vector3(0f, -0.01f, 0.12f);
        scene.Him.TipWay = -Vector3.UnitZ;
        for (var k = 0; k < 3; k++)
        {
            scene.Sim.Shoot(Him, scene.Him.Tip, scene.Him.TipWay, 0.6f, 5u + (uint)k);
            scene.Step(20);
        }

        scene.Step(60);
        var (left, right) = (0f, 0f);
        foreach (var e in scene.Sim.TakeEyes())
        {
            if (e.Body != Her)
                continue;
            if (e.Side == 0)
                left = MathF.Max(left, e.Shut);
            else
                right = MathF.Max(right, e.Shut);
        }

        t.Check($"cum sim: a shot onto her left eye shuts it (left {left:F2}, right {right:F2})", left >= 0.99f && right < 0.99f);

        var cleaned = scene.Sim.Clean(Her);
        var opened = 0;
        foreach (var e in scene.Sim.TakeEyes())
            opened += e.Body == Her && e.Shut == 0f ? 1 : 0;
        scene.Step();
        scene.Look();
        var onHer = 0;
        for (var k = 0; k < scene.Count; k++)
            onHer += scene.Views[k].Body == Her ? 1 : 0;
        t.Check($"cum sim: cleaned, nothing is left on her and both eyes open ({cleaned} pieces cleaned, {opened} eyes opened, {onHer} left)", cleaned > 0 && opened == 2 && onHer == 0);
    }

    /// <summary> A body whose look becomes one that takes no part: nothing stays on it, and nothing more comes from it. </summary>
    private static void TakenOut(T t)
    {
        using var scene = Make();
        Climax(scene, 43);
        scene.Step(40);
        scene.Look();
        int Of(Func<CumPieceView, bool> which)
        {
            var count = 0;
            for (var k = 0; k < scene.Count; k++)
                count += which(scene.Views[k]) ? 1 : 0;
            return count;
        }

        var (onHer, before) = (Of(v => v.Stage == CumPieceStage.Skin && v.Body == Her), scene.Sim.Live);
        scene.Sim.TakeOut(Her);
        scene.Sim.TakeOut(Him);
        scene.Step();
        scene.Look();
        var (skin, flying) = (Of(v => v.Stage == CumPieceStage.Skin), Of(v => v.Stage == CumPieceStage.Flying));
        scene.Step(240);
        scene.Look();
        var late = Of(v => v.Stage is CumPieceStage.Skin or CumPieceStage.Flying);
        t.Check($"cum sim: both take no part any more in the middle of it: {onHer} on her and {before} in all before, {skin} on skin and {flying} in the air a frame later, {late} after four more seconds",
            onHer > 0 && skin == 0 && flying == 0 && late == 0);
    }

    private static unsafe void Follows(T t)
    {
        using var scene = Make(still: false);
        Climax(scene, 41);
        scene.Step(180);
        scene.Look();
        var before = new Dictionary<(int, int), Vector3>();
        for (var k = 0; k < scene.Count; k++)
        {
            if (scene.Views[k].Stage == CumPieceStage.Skin)
                before[(scene.Views[k].Rope, scene.Views[k].Point)] = scene.Views[k].At;
        }

        var walk = new Vector3(0.5f, 0f, 0.2f);
        scene.Her.Character!.Place(walk, 0f, 1f);
        scene.Step();
        scene.Look();
        var (followed, off) = (0, 0f);
        for (var k = 0; k < scene.Count; k++)
        {
            ref var v = ref scene.Views[k];
            if (v.Stage != CumPieceStage.Skin || !before.TryGetValue((v.Rope, v.Point), out var was))
                continue;

            followed++;
            off = MathF.Max(off, Vector3.Distance(v.At, was + walk));
        }

        t.Check($"cum sim: cum on her goes with her as she walks off ({followed} of {before.Count} pieces, {Mm(off)} mm off at most)", before.Count > 30 && followed == before.Count && off < 0.002f);

        // Turned round, it stays on the same spots of her.
        scene.Her.Character.Place(walk, 90f, 1f);
        scene.Step();
        scene.Look();
        var inside = 0;
        for (var k = 0; k < scene.Count; k++)
        {
            if (scene.Views[k].Stage != CumPieceStage.Skin)
                continue;
            var outside = scene.Her.Outside(scene.Views[k].At);
            inside += outside < -0.002f || outside > 0.01f ? 1 : 0;
        }

        t.Check($"cum sim: and as she turns, still on her skin, none of it inside or off ({inside} off)", inside == 0);
    }

    private static void Stays(T t)
    {
        using var scene = Make();
        scene.Sim.SetLook(Him, new CumLook(CumLook.UsualColour, 0.6f, 0.5f, 0), own: true);
        Climax(scene, 51);
        scene.Step(60 * 20);
        scene.Look();
        var landed = 0;
        for (var k = 0; k < scene.Count; k++)
            landed += scene.Views[k].Stage is CumPieceStage.Skin or CumPieceStage.Floor ? 1 : 0;

        for (var k = 0; k < 15 * 10; k++)
            scene.Sim.Step(0.1f, Camera);
        scene.Look();
        var (left, pools) = (0, 0);
        for (var k = 0; k < scene.Count; k++)
        {
            ref var v = ref scene.Views[k];
            if (v.Stage is CumPieceStage.Skin or CumPieceStage.Floor)
                (left, pools) = (left + (v.Pool ? 0 : 1), pools + (v.Pool ? 1 : 0));
        }

        for (var k = 0; k < 45 * 10; k++)
            scene.Sim.Step(0.1f, Camera);
        t.Check($"cum sim: set to stay 30 s, landed cum is gone after that ({landed} after 20 s, {left} after 35 s, and {pools} pools the tip still drips into; {scene.Sim.Live} once it stopped)",
            landed > 30 && left == 0 && scene.Sim.Live == 0);

        using var pair = Make();
        pair.Sim.SetLook(Pair, new CumLook(new Vector3(0.5f, 0.6f, 1f), 1f, 0.5f, CumLook.StaysMost), stranger: true);
        for (var k = 0; k < 3; k++)
            pair.Sim.Shoot(Pair, pair.Him.Tip, pair.Him.TipWay, 1f, (uint)(70 + k));
        pair.Step(120);
        pair.Look();
        var first = pair.Count;
        // Half a minute more than that: a drop that fell off and landed later stays its own five minutes.
        for (var k = 0; k < 330 * 10; k++)
            pair.Sim.Step(0.1f, Camera);
        pair.Look();
        t.Check($"cum sim: a pair who is not the partner: theirs goes after 5 minutes, though they set it to stay ({first} pieces, {pair.Count} after 5 min)", first > 10 && pair.Count == 0);
    }

    private static void TipDrips(T t)
    {
        using var scene = Make();
        scene.Her.Takes = false;
        scene.Sim.Shoot(Him, scene.Him.Tip, scene.Him.TipWay, 0.35f, 3);
        scene.Step(60 * 30);
        var c = scene.Sim.Counts;
        t.Check($"cum sim: a weak last pulse starts the tip dripping: beads snap off and pool on the floor under it ({c.Dripped} drips, {c.Pools} pools, {c.Merged} joined)",
            c.Dripped >= 3 && c.Pools >= 1 && c.Merged >= 1);

        // Hanging by her, the drip is not looked at against her skin every step: a creeping point only now and then.
        using var near = Make();
        near.Sim.Shoot(Him, near.Him.Tip, near.Him.TipWay, 0.35f, 3);
        const int frames = 60 * 20;
        near.Step(frames);
        var every = frames * 2 * 5;
        t.Check($"cum sim: a tip drip hanging 20 s is kept out of the skin cheaply ({near.Sim.Counts.KeptOut} looks at its points, {every} if every step looked)",
            near.Sim.Counts.KeptOut > 0 && near.Sim.Counts.KeptOut < every / 4);
    }

    /// <summary> Her filled by <paramref name="giver"/> (a tip at her opening), held in a while, then pulled out at 8 cm a second along her opening's way. </summary>
    private static void FillAndPull(Scene scene, CumTestBody giver, int pulses, int held, Action? everyFrame = null, int seed = 0, int frames = 240)
    {
        var her = scene.Her;
        her.Depth = 0.05f;
        giver.Tip = her.ToWorld(her.Opening);
        giver.TipWay = -her.DirectionToWorld(her.OpeningOut);
        for (var k = 0; k < pulses; k++)
            scene.Sim.Fill(Her, 0, 1f, giver.Key, seed == 0 ? 0 : seed + k);
        scene.Step(held);
        her.Depth = 0f;
        var way = her.DirectionToWorld(her.OpeningOut);
        for (var f = 0; f < frames; f++)
        {
            if (f < 180)
                giver.Tip += way * (0.08f * Frame);
            scene.Step();
            everyFrame?.Invoke();
        }
    }

    private static void PairFillLook(T t)
    {
        using var scene = Make();
        var blue = new CumLook(new Vector3(0.3f, 0.5f, 1f), 0.8f, 0.6f, 3);
        scene.Sim.SetLook(Pair, blue);
        var pair = scene.World.Add(new CumTestBody(Pair, Vector3.Zero, -Vector3.UnitZ));
        var (seen, wrong) = (0, 0);
        FillAndPull(scene, pair, 5, 60, () =>
        {
            scene.Look();
            for (var k = 0; k < scene.Count; k++)
            {
                var look = scene.Views[k].Look;
                seen++;
                wrong += scene.Sim.LookOn(look) && scene.Sim.LookAt(look).Key == blue.Key ? 0 : 1;
            }
        }, frames: 60 * 20);

        t.Check($"cum sim: a pair's fill comes out in their colour: pull-out rope, gush and drips ({seen} pieces seen over 20 s, {wrong} not in it; {scene.Sim.Counts.Drips} drips)",
            seen > 200 && wrong == 0 && scene.Sim.Counts.Snaps == 1 && scene.Sim.Counts.Drips >= 2);
    }

    private static void FullerReadAnew(T t)
    {
        using var scene = Make();
        Climax(scene, 31);
        scene.Step(180);
        scene.Look();
        var before = 0;
        for (var k = 0; k < scene.Count; k++)
            before += scene.Views[k].Stage == CumPieceStage.Skin && scene.Views[k].Body == Her ? 1 : 0;

        scene.Her.ReadSkinAnew(0.0135f, 0.37f, 0.01f);
        var (inside, deepest, onHer) = (0, 0f, 0);
        for (var f = 0; f < 60; f++)
        {
            scene.Step();
            scene.Look();
            for (var k = 0; k < scene.Count; k++)
            {
                if (scene.Views[k].Stage != CumPieceStage.Skin || scene.Views[k].Body != Her)
                    continue;

                var outside = scene.Her.Outside(scene.Views[k].At);
                deepest = MathF.Min(deepest, outside);
                inside += outside < -0.002f ? 1 : 0;
                onHer += f == 59 ? 1 : 0;
            }
        }

        t.Check($"cum sim: her skin read anew a centimetre fuller, the cum on it lies on the new skin, none of it inside ({onHer} of {before} on her, {inside} times inside over a second, deepest {Mm(deepest)} mm)",
            before > 30 && onHer >= before * 0.9f && inside == 0);
    }

    private static void GiverLeaves(T t)
    {
        using var scene = Make();
        Exception? thrown = null;
        var leftAt = -1;
        var frame = 0;
        var lastTip = Vector3.Zero;
        var snappedAt = -1.0;
        var hanging = 0;
        try
        {
            FillAndPull(scene, scene.Him, 5, 30, () =>
            {
                // A third of a second into pulling out, he leaves the scene (his body is no longer in the list).
                if (++frame == 20)
                {
                    lastTip = scene.Him.Tip;
                    scene.World.All.Remove(scene.Him);
                    leftAt = scene.Sim.Live;
                }

                if (snappedAt < 0 && scene.Sim.Counts.Snaps > 0)
                    snappedAt = scene.Sim.Now;

                // A second after the snap: nothing held where his tip was last seen.
                if (snappedAt >= 0 && scene.Sim.Now - snappedAt > 1.0)
                {
                    scene.Look();
                    for (var k = 0; k < scene.Count; k++)
                    {
                        if (scene.Views[k].Stage == CumPieceStage.Held && Vector3.Distance(scene.Views[k].At, lastTip) < 0.01f)
                            hanging++;
                    }
                }
            }, frames: 60 * 5);
        }
        catch (Exception e)
        {
            thrown = e;
        }

        t.Check($"cum sim: the giver leaving the scene mid pull-out is no trouble: the rope still snaps and the rest runs on ({(thrown == null ? "nothing thrown" : thrown.GetType().Name)}, {leftAt} pieces when he left, {scene.Sim.Counts.Snaps} snaps)",
            thrown == null && leftAt > 0 && scene.Sim.Counts.Snaps == 1);
        t.Check($"cum sim: and from a second after the snap no drip hangs in the air where his tip was ({hanging} held points seen there)", snappedAt >= 0 && hanging == 0);

        // A tip dripping when its shooter leaves: the bead falls and the drip ends.
        using var drip = Make();
        drip.Sim.Shoot(Him, drip.Him.Tip, drip.Him.TipWay, 0.3f, 77);
        drip.Step(60);
        var before = DripsHeld(drip);
        drip.World.All.Remove(drip.Him);
        drip.Step(60);
        t.Check($"cum sim: a tip dripping when he leaves lets go of its drip ({before} held before, {DripsHeld(drip)} a second after)", before > 0 && DripsHeld(drip) == 0);
    }

    private static int DripsHeld(Scene scene)
    {
        scene.Look();
        var held = 0;
        for (var k = 0; k < scene.Count; k++)
        {
            if (scene.Views[k].Stage == CumPieceStage.Held)
                held++;
        }

        return held;
    }

    private static void EyesOpenAgain(T t)
    {
        using var scene = Make();
        scene.Sim.SetLook(Him, new CumLook(CumLook.UsualColour, 0.6f, 0.5f, 0), own: true);
        var eye = scene.Her.ToWorld(CumTestWorld.EyeModel(scene.Her, 0));
        scene.Him.Tip = eye + new Vector3(0f, -0.01f, 0.12f);
        scene.Him.TipWay = -Vector3.UnitZ;
        for (var k = 0; k < 3; k++)
        {
            scene.Sim.Shoot(Him, scene.Him.Tip, scene.Him.TipWay, 0.6f, 5u + (uint)k);
            scene.Step(20);
        }

        scene.Step(60);
        var shut = 0f;
        foreach (var e in scene.Sim.TakeEyes())
            shut = e.Body == Her && e.Side == 0 ? MathF.Max(shut, e.Shut) : shut;

        var (opened, events) = (false, 0);
        for (var s = 0; s < 40 * 10; s++)
        {
            scene.Sim.Step(0.1f, Camera);
            foreach (var e in scene.Sim.TakeEyes())
            {
                events++;
                opened |= e.Body == Her && e.Side == 0 && e.Shut == 0f;
            }
        }

        t.Check($"cum sim: set to stay 30 s, cum on her eye shuts it ({shut:F2}) and once it is gone the eye opens again by itself ({(opened ? "opened" : "still shut")}, {events} eye events, {scene.Sim.Live} pieces left)",
            shut >= 0.99f && opened && scene.Sim.Live == 0);

        // Many bodies cleaned at once: each eye is told once, none lost.
        using var many = new CumTestWorld();
        var sim = new CumSim(many);
        for (var b = 0; b < 12; b++)
            many.Add(new CumTestBody(0x100u + (ulong)b, new Vector3(b * 2f, 0f, 0f), 0f));
        sim.Step(Frame, Camera);
        sim.CleanAll();
        var told = new HashSet<(ulong, int)>();
        var twice = 0;
        foreach (var e in sim.TakeEyes())
            twice += told.Add((e.Body, e.Side)) && e.Shut == 0f ? 0 : 1;
        t.Check($"cum sim: everything cleaned with twelve bodies here, every eye is told it is open once ({told.Count} of 24, {twice} told twice or not open)", told.Count == 24 && twice == 0);
    }

    private static void ThroughHair(T t)
    {
        // Hair standing well off the scalp, and lying 2 mm over it.
        foreach (var off in new[] { 0.02f, 0.002f })
        {
            using var scene = Make();
            scene.Her.GrowHair(off: off);
            var head = scene.Her.ToWorld(scene.Her.HeadModel);
            var (inside, deepest, frames) = (0, 0f, 0);
            for (var a = 0; a < 3; a++)
            {
                // At her hairline from in front and a little above, a little off to each side; every frame looked at, flying pieces too.
                scene.Him.Tip = head + new Vector3(-0.04f + 0.04f * a, 0.12f, 0.4f);
                scene.Him.TipWay = Vector3.Normalize(head + new Vector3(0f, 0.07f, 0.07f) - scene.Him.Tip);
                for (var k = 0; k < Deform.Climax.Pulses; k++)
                {
                    scene.Sim.Shoot(Him, scene.Him.Tip, scene.Him.TipWay, Deform.Climax.PulseStrengths[k], 61u * 7u + (uint)(a * 8 + k));
                    for (var f = 0; f < 30; f++, frames++)
                    {
                        scene.Step();
                        scene.Look();
                        for (var p = 0; p < scene.Count; p++)
                        {
                            if (scene.Views[p].Stage == CumPieceStage.Waiting)
                                continue;

                            var outside = scene.Her.Outside(scene.Views[p].At);
                            deepest = MathF.Min(deepest, outside);
                            inside += outside < -0.003f ? 1 : 0;
                        }
                    }
                }
            }

            scene.Look();
            var onHead = 0;
            for (var k = 0; k < scene.Count; k++)
                onHead += scene.Views[k].Stage == CumPieceStage.Skin && Vector3.Distance(scene.Views[k].At, head) < 0.13f ? 1 : 0;

            t.Check($"cum sim: shot at her hairline with the hair {Mm(off)} mm over her scalp, it goes through the hair onto her scalp and face and never into her head ({onHead} on her head, {inside} times a piece was inside over {frames} frames, deepest {Mm(deepest)} mm)",
                onHead > 20 && inside == 0);
        }
    }

    private static void OthersPenis(T t)
    {
        // A band of her lower belly marked as a penis: his cum lands on it; her own (shot from the same place) goes through it.
        var counts = new (int OnMarked, int Landed)[2];
        for (var own = 0; own < 2; own++)
        {
            using var scene = Make();
            var her = scene.Her;
            for (var v = 0; v < her.Skin!.Count; v++)
            {
                var rest = her.Skin.RestAt[v];
                if (her.NoCum[v] == 0 && rest.Z > 0.03f && rest.Y is > 0.88f and < 1.0f)
                    her.NoCum[v] = CumTestBody.PenisMark;
            }

            ulong shooter = Him;
            if (own == 1)
            {
                (her.HasTip, her.Tip, her.TipWay) = (true, scene.Him.Tip, scene.Him.TipWay);
                scene.Sim.SetLook(Her, CumLook.Usual, own: true);
                shooter = Her;
            }

            var start = scene.Sim.Now;
            for (var k = 0; k < Deform.Climax.Pulses; k++)
            {
                while (scene.Sim.Now - start < Deform.Climax.PulseAt[k] - Deform.Climax.PulseAt[0])
                    scene.Step();
                scene.Sim.Shoot(shooter, scene.Him.Tip, scene.Him.TipWay, Deform.Climax.PulseStrengths[k], 1300u + (uint)k);
            }

            scene.Step(60);
            scene.Look();
            for (var k = 0; k < scene.Count; k++)
            {
                if (scene.Views[k].Stage != CumPieceStage.Skin || scene.Views[k].Body != Her)
                    continue;

                // Splats well inside the band (a splat at its edge may lie half over it).
                counts[own].Landed++;
                var model = her.ToModel(scene.Views[k].At);
                if (scene.Views[k].Kind == CumKind.Splat && model.Y is > 0.895f and < 0.985f && MathF.Abs(model.X) < 0.07f && model.Z > 0.05f)
                    counts[own].OnMarked++;
            }
        }

        t.Check($"cum sim: his drops land on her penis ({counts[0].OnMarked} of {counts[0].Landed} landed pieces are splats on it)", counts[0].OnMarked > 5);
        t.Check($"cum sim: her own drops go through her own penis ({counts[1].OnMarked} of {counts[1].Landed} landed pieces are splats on it)", counts[1].OnMarked == 0 && counts[1].Landed > 10);
    }

    private static void OverABody(T t)
    {
        // Her opening put in the air just over the top of another's head; pulled out sideways, the rope sags over that head and it drips onto it.
        using var scene = Make();
        var other = scene.World.Add(new CumTestBody(Pair, new Vector3(1f, 0f, 0f), 0f));
        var top = other.ToWorld(other.HeadModel) + new Vector3(0f, other.Pieces[5].Round, 0f);
        scene.Her.Opening = scene.Her.ToModel(top + new Vector3(0f, 0.012f, 0f));
        scene.Her.OpeningOut = Vector3.Normalize(new Vector3(1f, -0.15f, 0f));
        var (deepest, inside, ropePoints) = (0f, 0, 0);
        FillAndPull(scene, scene.Him, 6, 30, () =>
        {
            scene.Look();
            for (var k = 0; k < scene.Count; k++)
            {
                ref var v = ref scene.Views[k];
                if (v.Stage == CumPieceStage.Waiting)
                    continue;

                var outside = other.Outside(v.At);
                deepest = MathF.Min(deepest, outside);
                inside += outside < -0.002f ? 1 : 0;
                ropePoints += v.Kind == CumKind.Tube && outside < 0.01f ? 1 : 0;
            }
        }, frames: 60 * 40);

        scene.Look();
        var onIt = 0;
        for (var k = 0; k < scene.Count; k++)
            onIt += scene.Views[k].Body == Pair ? 1 : 0;
        t.Check($"cum sim: drips and a pull-out rope over another's head lie on it, never through it ({onIt} pieces on it, {ropePoints} rope points against it, {inside} inside, deepest {Mm(deepest)} mm; {scene.Sim.Counts.Dripped} drips)",
            onIt >= 3 && ropePoints > 20 && inside == 0);
    }

    private static void FillSeed(T t)
    {
        // The same pulses' seeds on two screens, held in for different times (so the leaks come differently): the same pull-out.
        var results = new (float Snap, int Gushes, int Leaks)[3];
        for (var k = 0; k < 3; k++)
        {
            using var scene = Make();
            FillAndPull(scene, scene.Him, 4, k == 1 ? 60 * 9 : 60 * 4, seed: k == 2 ? 9000 : 4000, frames: 200);
            results[k] = (scene.Sim.Counts.LastSnap, scene.Sim.Counts.Gushes, scene.Sim.Counts.Leaks);
        }

        t.Check($"cum sim: a fill's seed makes the same pull-out on two screens, however the leaks came ({Mm(results[0].Snap)} and {Mm(results[1].Snap)} mm, {results[0].Gushes} and {results[1].Gushes} gushed, after {results[0].Leaks} and {results[1].Leaks} leaks)",
            results[0].Snap == results[1].Snap && results[0].Gushes == results[1].Gushes && results[0].Leaks != results[1].Leaks && results[0].Snap > 0f);
        t.Check($"cum sim: and another seed another one ({Mm(results[2].Snap)} mm, {results[2].Gushes} gushed)",
            results[2].Snap != results[0].Snap || results[2].Gushes != results[0].Gushes);

        // No seed heard: three fills and pull-outs in a row on her are not all the same.
        using var own = Make();
        var snaps = new (float Snap, int Gushes)[3];
        for (var k = 0; k < 3; k++)
        {
            var (gushed, snapped) = (own.Sim.Counts.Gushes, own.Sim.Counts.Snaps);
            FillAndPull(own, own.Him, 4, 60, frames: 200);
            snaps[k] = (own.Sim.Counts.Snaps > snapped ? own.Sim.Counts.LastSnap : 0f, own.Sim.Counts.Gushes - gushed);
            own.Sim.Clean(Her);
        }

        var differ = snaps[0] != snaps[1] || snaps[1] != snaps[2];
        t.Check($"cum sim: with no seed, pull-outs in a row differ ({Mm(snaps[0].Snap)}, {Mm(snaps[1].Snap)} and {Mm(snaps[2].Snap)} mm; {snaps[0].Gushes}, {snaps[1].Gushes} and {snaps[2].Gushes} gushed)",
            differ && snaps[0].Snap > 0f && snaps[1].Snap > 0f && snaps[2].Snap > 0f);
    }
}
