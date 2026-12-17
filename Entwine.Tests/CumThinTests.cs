using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Reflection;
using Entwine.Cum;

namespace Entwine.Tests;

/// <summary>
/// Cum on thin parts, skin on both faces a few millimetres apart (a lip, an ear, thin cloth): splats and ropes lie on the face they land on, not lifted off
/// it by the far face behind, and splats still run down it; a lip with a wall behind it the same. Another part pressed against skin still stops what runs
/// down to it. The tongue takes cum but lifts nothing. A leak goes on past skin cum does not stay on; by a mouth, one moved inside it as it is laid is dropped.
/// </summary>
internal static class CumThinTests
{
    private const ulong Her = 0xA11CE, Him = 0xB0B;

    public static void Run(T t)
    {
        Sheets(t);
        Lip(t);
        Crease(t);
        Tongue(t);
        MouthLiftedIn(t);
        PastExcluded(t);
    }

    private static string Mm(float metres) => (metres * 1000f).ToString("F1", CultureInfo.InvariantCulture);

    private readonly record struct OnSheet(int Splats, float Highest, float Lowest, int Ran, float RanMost, int Rope, float RopeHighest, float RopeLowest);

    /// <summary> Six pulses at a sheet hung in front of her (its front face at <paramref name="at"/>), and how high over that face the pieces on it lie. </summary>
    private static OnSheet Shoot(Vector3 at, Vector3 way, float thick, uint seed, Vector3? wall = null, float wallThick = 0f, string bone = "j_kosi", string wallBone = "j_kosi")
    {
        using var scene = CumSimTests.Make();
        scene.Her.AddSheet(bone, at, way, Vector3.UnitY, 0.3f, 0.4f, thick);
        if (wall is { } w)
            scene.Her.AddSheet(wallBone, w, way, Vector3.UnitY, 0.3f, 0.4f, wallThick);
        way = Vector3.Normalize(way);
        var up = Vector3.Normalize(Vector3.UnitY - way * way.Y);
        var side = Vector3.Cross(up, way);

        var (splats, highest, lowest, rope, ropeHighest, ropeLowest) = (0, float.MinValue, float.MaxValue, 0, float.MinValue, float.MaxValue);
        var first = new Dictionary<int, float>();
        var ran = new Dictionary<int, float>();
        var (start, pulse) = (scene.Sim.Now, 0);
        while (scene.Sim.Now - start < 7.0)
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

                // Only what lies over the sheet's front, away from its edges.
                var d = scene.Her.ToModel(v.At) - at;
                var height = Vector3.Dot(d, way);
                if (MathF.Abs(Vector3.Dot(d, side)) > 0.13f || MathF.Abs(Vector3.Dot(d, up)) > 0.18f || height < -thick * 0.5f || height > 0.012f)
                    continue;

                if (v.Shot)
                {
                    rope++;
                    (ropeHighest, ropeLowest) = (MathF.Max(ropeHighest, height), MathF.Min(ropeLowest, height));
                }
                else if (v.Kind == CumKind.Splat)
                {
                    splats++;
                    (highest, lowest) = (MathF.Max(highest, height), MathF.Min(lowest, height));
                    var y = Vector3.Dot(d, up);
                    if (!first.TryGetValue(v.Point, out var from))
                        first[v.Point] = from = y;
                    ran[v.Point] = MathF.Max(ran.GetValueOrDefault(v.Point), from - y);
                }
            }
        }

        var (count, most) = (0, 0f);
        foreach (var down in ran.Values)
        {
            count += down > 0.005f ? 1 : 0;
            most = MathF.Max(most, down);
        }

        return new OnSheet(splats, highest, lowest, count, most, rope, ropeHighest, ropeLowest);
    }

    /// <summary>
    /// A sheet 1, 2 and 3 mm thick and a slab 5 cm thick (its back far out of reach) with the same front: what lands on the sheet lies as high over its front
    /// as on the slab, within a millimetre, never in it, and runs down it as far.
    /// </summary>
    private static void Sheets(T t)
    {
        var at = new Vector3(0f, 1.05f, 0.3f);
        foreach (var seed in new uint[] { 7, 300 })
        {
            var slab = Shoot(at, Vector3.UnitZ, 0.05f, seed);
            foreach (var thick in new[] { 0.001f, 0.002f, 0.003f })
            {
                var sheet = Shoot(at, Vector3.UnitZ, thick, seed);
                t.Check($"cum thin: on a sheet {Mm(thick)} mm thick (seed {seed}) splats lie {Mm(sheet.Lowest)} to {Mm(sheet.Highest)} mm over its front, on a slab "
                        + $"{Mm(slab.Lowest)} to {Mm(slab.Highest)} mm ({sheet.Splats} and {slab.Splats} seen)",
                    sheet.Splats > 100 && slab.Splats > 100 && sheet.Highest <= slab.Highest + 0.001f && sheet.Lowest > -0.0005f);
                t.Check($"cum thin: and run down it ({sheet.Ran} ran 5 mm or more, {Mm(sheet.RanMost)} mm at most; on the slab {slab.Ran}, {Mm(slab.RanMost)} mm)",
                    sheet.Ran > 0 && sheet.Ran * 2 >= slab.Ran && sheet.RanMost >= slab.RanMost * 0.5f);
                t.Check($"cum thin: rope points on it lie {Mm(sheet.RopeLowest)} to {Mm(sheet.RopeHighest)} mm over its front, on the slab {Mm(slab.RopeLowest)} to "
                        + $"{Mm(slab.RopeHighest)} mm ({sheet.Rope} and {slab.Rope} seen)",
                    sheet.Rope == 0 || (sheet.RopeHighest <= MathF.Max(slab.RopeHighest, 0f) + 0.001f && sheet.RopeLowest > -0.0005f));
            }
        }
    }

    /// <summary>
    /// A lip 2.5 mm thick facing forward and a little down, the inside of the mouth behind it (a wall 3 mm thick 3 mm behind it, or one half a millimetre
    /// thick right behind it), carried by another face bone as in the game's faces: what lands on the lip lies on its front within a millimetre of a solid
    /// lip, and runs down it.
    /// </summary>
    private static void Lip(T t)
    {
        var at = new Vector3(0f, 1.05f, 0.3f);
        var way = Vector3.Normalize(new Vector3(0f, -0.3f, 1f));
        foreach (var seed in new uint[] { 7, 300 })
        {
            var solid = Shoot(at, way, 0.05f, seed, bone: "j_f_face");
            foreach (var (behind, wall) in new[] { (0.0055f, 0.003f), (0.003f, 0.0005f) })
            {
                var lip = Shoot(at, way, 0.0025f, seed, at - way * behind, wall, "j_f_face", "j_f_ago");
                t.Check($"cum thin: on a lip with the mouth {Mm(behind)} mm behind its front (seed {seed}) splats lie {Mm(lip.Lowest)} to {Mm(lip.Highest)} mm over "
                        + $"its front, on a solid one {Mm(solid.Lowest)} to {Mm(solid.Highest)} mm ({lip.Splats} and {solid.Splats} seen)",
                    lip.Splats > 100 && lip.Highest <= solid.Highest + 0.001f && lip.Lowest > -0.0005f);
                t.Check($"cum thin: and run down it ({lip.Ran} ran 5 mm or more, {Mm(lip.RanMost)} mm at most; on the solid one {solid.Ran}, {Mm(solid.RanMost)} mm)",
                    lip.Ran > 0 && lip.Ran * 2 >= solid.Ran);
            }
        }
    }

    /// <summary>
    /// A slab with a block carried by another bone pressed 3 mm into its front (as one breast against the other, or the inner thighs), the line where they
    /// meet below where splats land: what runs down the slab stops at that line, none past it and none inside the block.
    /// </summary>
    private static void Crease(T t)
    {
        var at = new Vector3(0f, 1.05f, 0.3f);
        foreach (var line in new[] { 0.96f, 0.99f })
        foreach (var seed in new uint[] { 7, 300 })
        {
            using var scene = CumSimTests.Make();
            scene.Her.AddSheet("j_kosi", at, Vector3.UnitZ, Vector3.UnitY, 0.3f, 0.4f, 0.05f);
            scene.Her.AddSheet("j_sebo_a", new Vector3(0f, line - 0.1f, at.Z - 0.003f), -Vector3.UnitZ, Vector3.UnitY, 0.3f, 0.2f, 0.05f);
            var first = new Dictionary<int, float>();
            var (near, ranPast, landedPast, inside, deepest, lowest) = (0, 0, 0, 0, 0f, float.MaxValue);
            var (start, pulse) = (scene.Sim.Now, 0);
            while (scene.Sim.Now - start < 7.0)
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
                    if (v.Stage != CumPieceStage.Skin || v.Body != Her || v.Shot || v.Kind != CumKind.Splat)
                        continue;

                    var outside = scene.Her.Outside(v.At);
                    inside += outside < -0.0012f ? 1 : 0;
                    deepest = MathF.Min(deepest, outside);

                    // On the slab's front, away from its sides.
                    var m = scene.Her.ToModel(v.At);
                    if (MathF.Abs(m.X) > 0.13f || MathF.Abs(m.Z - at.Z) > 0.012f || m.Y < line - 0.15f || m.Y > at.Y + 0.18f)
                        continue;

                    if (!first.TryGetValue(v.Point, out var from))
                        first[v.Point] = from = m.Y;
                    near += m.Y < line + 0.03f ? 1 : 0;
                    lowest = MathF.Min(lowest, m.Y - line);
                    if (m.Y < line - 0.004f)
                    {
                        ranPast += from >= line ? 1 : 0;
                        landedPast += from < line ? 1 : 0;
                    }
                }
            }

            t.Check($"cum crease: a part pressed 3 mm into the front at {line.ToString("F2", CultureInfo.InvariantCulture)} m (seed {seed}): {near} splat-frames within 3 cm over the line, "
                    + $"{ranPast} ran past it and {landedPast} landed past it (lowest {Mm(lowest)} mm from it), {inside} more than 1.2 mm inside (deepest {Mm(deepest)} mm)",
                near > 50 && ranPast == 0 && landedPast == 0 && inside == 0);
        }
    }

    /// <summary>
    /// A tongue out over the chin (a flap 3 mm thick carried by the tongue's bone): a drop falling on it lands on it, and it lifts nothing beside it (a
    /// place on a lip under its upper face is left where it is, where any other skin there would lift it).
    /// </summary>
    private static void Tongue(T t)
    {
        using var scene = CumSimTests.Make();
        var chin = scene.Her.ChinModel;
        var middle = new Vector3(0f, chin.Y + 0.004f, chin.Z + 0.05f);
        scene.Her.AddSheet("j_f_bero_01", middle, Vector3.UnitY, Vector3.UnitZ, 0.04f, 0.05f, 0.003f);
        scene.Step();
        scene.World.PoseSkin(0);
        var skin = scene.Her.Skin!;

        var over = scene.Her.ToWorld(middle + Vector3.UnitY * 0.03f);
        var hit = scene.World.Hit(0, over, over - Vector3.UnitY * 0.06f, 0.003f, Him, out _);
        var onTongue = hit >= 0 && skin.Bones[skin.MainBone(hit)].StartsWith("j_f_bero", StringComparison.Ordinal) && !scene.World.Excluded(0, hit, Him);

        var place = scene.Her.ToWorld(middle - Vector3.UnitY * 0.002f);
        var lifted = scene.World.Under(0, place, Vector3.UnitZ, 0.006f, -1, Him);
        var counted = skin.Under(place, Vector3.UnitZ, 0.006f, -1, scene.Her.NoCum, CumTestBody.HairMark);
        t.Check($"cum tongue: a drop falling on a tongue out lands on it ({onTongue}); a place 2 mm under its upper face is lifted {Mm(lifted)} mm, "
                + $"{Mm(counted)} mm were it other skin",
            onTongue && lifted == 0f && counted > 0.0015f);
    }

    /// <summary> A leak whose nearest skin point is skin cum does not stay on: laid on the nearest skin it does stay on, not dropped. </summary>
    private static void PastExcluded(T t)
    {
        using var scene = CumSimTests.Make();
        scene.Step();
        scene.World.PoseSkin(0);
        var skin = scene.Her.Skin!;
        var (best, front) = (-1, float.MinValue);
        for (var v = 0; v < skin.Count; v++)
        {
            if (skin.PointAt(v, out var at, out _) && MathF.Abs(at.X) < 0.01f && MathF.Abs(at.Y - 1.0f) < 0.02f && at.Z > front)
                (best, front) = (v, at.Z);
        }

        skin.PointAt(best, out var p, out var n);
        var marked = 0;
        for (var v = 0; v < skin.Count; v++)
        {
            if (skin.PointAt(v, out var q, out _) && Vector3.Distance(q, p) < 0.006f)
            {
                scene.Her.NoCum[v] |= CumTestBody.HairMark;
                marked++;
            }
        }

        var splatOn = typeof(CumSim).GetMethod("SplatOn", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var kept = (bool)splatOn.Invoke(scene.Sim, [0, Him, 0, 30f, p + n * 0.0002f, n, 0.004f, 0, default(CumOpening)])!;
        scene.Look();
        var (on, onMarked, from) = (0, 0, float.MaxValue);
        for (var k = 0; k < scene.Count; k++)
        {
            ref var v = ref scene.Views[k];
            if (v.Stage != CumPieceStage.Skin || v.Body != Her || v.Kind != CumKind.Splat)
                continue;

            on++;
            from = MathF.Min(from, Vector3.Distance(v.At, p));
        }

        var nearest = scene.World.Nearest(0, p + n * 0.0002f, 0.03f, n);
        onMarked += nearest >= 0 && (scene.Her.NoCum[nearest] & CumTestBody.HairMark) != 0 ? 1 : 0;
        t.Check($"cum leak: its nearest skin point left out ({onMarked == 1}, {marked} points marked), it is laid on skin beside ({kept}, {on} on her, "
                + $"{Mm(from)} mm from the place)",
            onMarked == 1 && kept && on == 1 && from < 0.02f);
    }

    /// <summary>
    /// A splat by a mouth whose skin point is just outside it, but which is lifted into it as it is laid (a mouth turned so its inside is the way the skin
    /// faces): dropped, where by another opening it is kept; dropped before it takes a slot, so with every slot taken no splat ends for it.
    /// </summary>
    private static void MouthLiftedIn(T t)
    {
        using var scene = CumSimTests.Make();
        scene.Step();
        scene.World.PoseSkin(0);
        var skin = scene.Her.Skin!;
        var (best, front) = (-1, float.MinValue);
        for (var v = 0; v < skin.Count; v++)
        {
            if (skin.PointAt(v, out var at, out _) && MathF.Abs(at.X) < 0.01f && MathF.Abs(at.Y - 1.0f) < 0.02f && at.Z > front)
                (best, front) = (v, at.Z);
        }

        skin.PointAt(best, out var p, out var n);
        var mouthAt = p - n * 0.0035f;
        var opening = new CumOpening(mouthAt, -n, mouthAt - Vector3.UnitY * 0.02f, 0f, mouthAt + Vector3.UnitX * 0.025f);
        var splatOn = typeof(CumSim).GetMethod("SplatOn", BindingFlags.NonPublic | BindingFlags.Instance)!;
        bool Splat(int socket)
            => (bool)splatOn.Invoke(scene.Sim, [0, Him, 0, 30f, p + n * 0.0002f, n, 0.004f, socket, opening])!;
        int OnHer()
        {
            scene.Look();
            var count = 0;
            for (var k = 0; k < scene.Count; k++)
                count += scene.Views[k].Stage == CumPieceStage.Skin && scene.Views[k].Body == Her && scene.Views[k].Kind == CumKind.Splat ? 1 : 0;
            return count;
        }

        var outside = !CumSim.InMouth(opening, p);
        var before = OnHer();
        var byMouth = Splat(CumSim.Mouth);
        var afterMouth = OnHer();
        var byOther = Splat(0);
        var afterOther = OnHer();
        t.Check($"cum mouth: a splat whose skin point is outside the mouth ({outside}) but lifted into it is dropped (kept {byMouth}, {afterMouth - before} more on her), "
                + $"by another opening kept ({byOther}, {afterOther - afterMouth} more)",
            outside && !byMouth && afterMouth == before && byOther && afterOther == afterMouth + 1);

        // Every splat slot of the look taken: a leak the mouth drops ends none of the splats already there.
        for (var k = 0; k < CumSlots.StandIns * CumSlots.SplatsEach; k++)
            Splat(0);
        var (full, evicted) = (OnHer(), scene.Sim.Counts.Evicted);
        var dropped = !Splat(CumSim.Mouth);
        var (afterFull, evictedAfter) = (OnHer(), scene.Sim.Counts.Evicted);
        t.Check($"cum mouth: with every splat slot taken ({full} on her), a leak the mouth drops ({dropped}) ends none of them ({afterFull} on her, "
                + $"{evictedAfter - evicted} ended for it)",
            full == CumSlots.StandIns * CumSlots.SplatsEach && dropped && afterFull == full && evictedAfter == evicted);
    }
}
