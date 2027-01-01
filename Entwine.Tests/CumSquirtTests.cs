using System;
using System.Numerics;
using Entwine.Cum;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> Checks squirt on made-up bodies: the stream and its spray, weak spurts, how far and how much, the drips after, cleaning,
/// its own look, and what goes to pairs. </summary>
internal static class CumSquirtTests
{
    private const ulong Her = 0xA11CE, Him = 0xB0B;

    public static void Run(T t)
    {
        Stream(t);
        SameSeed(t);
        OnTheFloor(t);
        Sliders(t);
        Spurt(t);
        Drips(t);
        OwnLook(t);
        Wire(t);
        Shared(t);
    }

    /// <summary> Where a squirt leaves her and which way: out of the opening and toward her front. </summary>
    private static (Vector3 At, Vector3 Way) From(CumSimTests.Scene scene)
    {
        scene.World.Frame();
        scene.World.OpeningOf(0, 0, out var opening);
        return (opening.At + opening.Out * 0.004f, Vector3.Normalize(opening.Out * CumSim.SquirtOut + Vector3.UnitZ * CumSim.SquirtFront));
    }

    /// <summary> A scene where nothing is in the way: all of it reaches the floor. </summary>
    private static CumSimTests.Scene Open()
    {
        var scene = CumSimTests.Make();
        (scene.Her.Takes, scene.Him.Takes) = (false, false);
        return scene;
    }

    private static (int Flying, int Floor, float Farthest, float Nearest) Count(CumSimTests.Scene scene)
    {
        scene.Look();
        var (flying, floor, far, near) = (0, 0, float.MinValue, float.MaxValue);
        for (var k = 0; k < scene.Count; k++)
        {
            ref var v = ref scene.Views[k];
            if (v.Stage is CumPieceStage.Flying or CumPieceStage.Waiting)
                flying++;
            if (v.Stage != CumPieceStage.Floor)
                continue;

            floor++;
            (far, near) = (MathF.Max(far, v.At.Z), MathF.Min(near, v.At.Z));
        }

        return (flying, floor, far, near);
    }

    private static void Stream(T t)
    {
        using var scene = Open();
        var (at, way) = From(scene);
        var shot = scene.Sim.Squirt(Her, at, way, 1f, 7);
        t.Check($"squirt: a strong pulse is a stream and spray of drops, no rope ({shot.Drops} drops, {shot.Ropes} ropes, {scene.Sim.Counts.Ropes} ropes in all)",
            shot.Drops >= 14 && shot.Ropes == 0 && scene.Sim.Counts.Ropes == 0 && scene.Sim.Counts.Squirts == 1);

        // A quarter of a second on, the stream is a line of drops in the air: most lie close to one path.
        scene.Step(15);
        scene.Look();
        var (inAir, onLine) = (0, 0);
        for (var k = 0; k < scene.Count; k++)
        {
            ref var v = ref scene.Views[k];
            if (v.Stage != CumPieceStage.Flying)
                continue;

            inAir++;
            onLine += MathF.Abs(v.At.X - at.X) < 0.03f ? 1 : 0;
        }

        t.Check($"squirt: in the air the stream holds together, the spray goes wide ({onLine} of {inAir} drops within 3 cm of its line)", onLine >= 10 && inAir - onLine >= 4);
    }

    private static void SameSeed(T t)
    {
        Vector3 Sum(uint seed)
        {
            using var scene = Open();
            var (at, way) = From(scene);
            scene.Sim.Squirt(Her, at, way, 0.9f, seed);
            scene.Step(20);
            scene.Look();
            var sum = Vector3.Zero;
            for (var k = 0; k < scene.Count; k++)
                sum += scene.Views[k].At;
            return sum;
        }

        var (a, b, c) = (Sum(41), Sum(41), Sum(42));
        t.Check("squirt: the same seed gives the same drops, another seed others", a == b && a != c);
    }

    private static void OnTheFloor(T t)
    {
        using var scene = Open();
        var (at, way) = From(scene);
        for (var k = 0; k < Climax.Pulses; k++)
        {
            scene.Sim.Squirt(Her, at, way, Climax.PulseStrengths[k], 100u + (uint)k);
            scene.Step(36);
        }

        // Until the last drip has fallen: one in the air is not a drop that never lands.
        scene.Step((int)(CumSim.WetFor * 60f) + 120);
        var (flying, floor, far, near) = Count(scene);
        var counts = scene.Sim.Counts;
        t.Check($"squirt: six pulses land in front of her and run together into puddles ({floor} on the floor from {near:F2} to {far:F2} m ahead, {counts.Pools} puddles, {counts.Merged} drops joined one, {flying} still flying)",
            flying == 0 && floor > 0 && near > 0.05f && far < 2.5f && counts.Pools is >= 1 and <= 10 && counts.Merged >= 60);
    }

    private static void Sliders(T t)
    {
        (int Drops, float Far) With(float amount, float far)
        {
            using var scene = Open();
            scene.Sim.SetSquirt(Her, CumLook.Squirt(CumLook.SquirtColour, amount, 1, 0.9f), far);
            var (at, way) = From(scene);
            var shot = scene.Sim.Squirt(Her, at, way, 1f, 9);
            scene.Step(180);
            return (shot.Drops, Count(scene).Farthest);
        }

        var (little, usual, lot) = (With(0f, 0.5f), With(0.6f, 0.5f), With(1f, 0.5f));
        t.Check($"squirt: Amount goes from {little.Drops} over {usual.Drops} to {lot.Drops} drops a pulse", little.Drops < usual.Drops && usual.Drops < lot.Drops && lot.Drops >= 2 * little.Drops);
        var (close, mid, far) = (With(0.6f, 0f), usual, With(0.6f, 1f));
        t.Check($"squirt: Reach goes from {close.Far:F2} over {mid.Far:F2} to {far.Far:F2} m ahead", close.Far < mid.Far && mid.Far < far.Far && far.Far > 2f * close.Far && far.Far < 3.5f);
    }

    private static void Spurt(T t)
    {
        using var scene = Open();
        var (at, way) = From(scene);
        var shot = scene.Sim.Squirt(Her, at, way, 0.24f, 5);
        scene.Step((int)(CumSim.WetFor * 60f) + 120);
        var (flying, floor, far, _) = Count(scene);
        t.Check($"squirt: a weak spurt is a few drops that fall close by ({shot.Drops} drops, {floor} places on the floor, at most {far:F2} m ahead)",
            shot.Drops is >= 2 and <= 4 && flying == 0 && floor >= 1 && far < 0.6f);
    }

    private static void Drips(T t)
    {
        using var scene = CumSimTests.Make();
        scene.Him.Takes = false;
        var (at, way) = From(scene);
        scene.Sim.Squirt(Her, at, way, 1f, 3);
        scene.Step(20);
        var soon = scene.Sim.Counts.Dribbles;
        scene.Step((int)(CumSim.WetFor * 60f));
        var after = scene.Sim.Counts.Dribbles;

        // What dripped lies under her as one puddle, apart from what the pulse threw ahead.
        scene.Look();
        var (under, widest) = (0, 0f);
        for (var k = 0; k < scene.Count; k++)
        {
            ref var v = ref scene.Views[k];
            if (v.Stage != CumPieceStage.Floor || MathF.Abs(v.At.X) > 0.12f || MathF.Abs(v.At.Z - 0.1f) > 0.15f)
                continue;

            under++;
            widest = MathF.Max(widest, v.Radius);
        }

        t.Check($"squirt: what drips makes a puddle under her ({under} on the floor there, the widest {widest * 100f:F1} cm across the radius)", under is >= 1 and <= 2 && widest >= 0.035f);
        scene.Step(300);
        var late = scene.Sim.Counts.Dribbles;
        t.Check($"squirt: she drips for a while after, then no more ({soon} at once, {after} within {CumSim.WetFor:F0} s, {late - after} later)", soon == 0 && after >= 4 && late == after);

        scene.Sim.Squirt(Her, at, way, 1f, 4);
        scene.Step(90);
        var before = scene.Sim.Counts.Dribbles;
        scene.Sim.Clean(Her);
        scene.Step(300);
        t.Check($"squirt: cleaned, she drips no more ({scene.Sim.Counts.Dribbles - before} drips after it)", scene.Sim.Counts.Dribbles == before);
    }

    private static void OwnLook(T t)
    {
        using var scene = Open();
        var wet = CumLook.Squirt(new Vector3(0.6f, 0.8f, 1f), 0.6f, 0, 1f);
        scene.Sim.SetSquirt(Her, wet, 0.5f);
        scene.Sim.SetLook(Her, new CumLook(new Vector3(1f, 0.6f, 0.6f), 0.6f, 0.5f, 2));
        var (at, way) = From(scene);
        scene.Sim.Squirt(Her, at, way, 1f, 11);
        scene.Sim.Shoot(Him, scene.Him.Tip, scene.Him.TipWay, 1f, 12);
        scene.Step(4);
        scene.Look();
        var (hers, his, other) = (0, 0, 0);
        for (var k = 0; k < scene.Count; k++)
        {
            var key = scene.Sim.LookAt(scene.Views[k].Look).Key;
            if (key == wet.Key)
                hers++;
            else if (key == CumLook.Usual.Key)
                his++;
            else
                other++;
        }

        t.Check($"squirt: it has its own look, apart from cum ({hers} pieces in hers, {his} in his cum's, {other} in another)", hers >= 14 && his >= 2 && other == 0);
        t.Check("squirt: its look is thin whatever else is set, and stays as long as it says", wet.Thick < 0.5f && wet.Seconds == CumLook.StaysFor[0] && CumLook.UsualSquirt.Key != CumLook.Usual.Key);

        // The same colour and see-through as cum is still another look: water has files of its own, with no milky clouds in them.
        var (asCum, asWater) = (new CumLook(Vector3.One, 0.6f, 0.5f, 2, 0.9f), CumLook.Squirt(Vector3.One, 0.6f, 2, 0.9f));
        var (cum, water) = (CumLook.Solid(asCum.SeeThroughStep), CumLook.Solid(asWater.SeeThroughStep));
        var fainter = true;
        for (var step = CumLook.WaterStep + 1; step <= CumLook.WaterStep + CumLook.SeeThroughSteps; step++)
            fainter &= CumLook.Solid(step).Clear < CumLook.Solid(step - 1).Clear;
        t.Check($"squirt: it is clear all over, with none of cum's milky clouds (water {water.Clear:F2} and {water.Milk:F2} solid, cum at the same setting {cum.Clear:F2} and {cum.Milk:F2})",
            asWater.Key != asCum.Key && water.Clear == water.Milk && water.Milk < 0.5f * cum.Milk && water.Clear <= cum.Clear && fainter);
        t.Check($"squirt: its texture has a file of its own ({CumFiles.NormalName(asWater.SeeThroughStep)}, cum's {CumFiles.NormalName(asCum.SeeThroughStep)})",
            CumFiles.NormalName(asWater.SeeThroughStep) != CumFiles.NormalName(asCum.SeeThroughStep));
    }

    private static void Wire(T t)
    {
        Span<byte> record = stackalloc byte[CumWire.Bytes];
        CumWire.Write(record, new CumNews(9, 120, 77, CumWhat.Squirt, 2));
        var read = CumWire.TryRead(record, out var news);
        t.Check("squirt: a press of Cum from the pussy goes to pairs as its own news", read && news is { What: CumWhat.Squirt, Seed: 77, Serial: 9, Cleans: 2 });
        record[10] = (byte)CumWhat.ComesSquirting + 1;
        t.Check("squirt: news of a kind from a later plugin is left unread", !CumWire.TryRead(record, out _));
    }

    private static void Shared(T t)
    {
        var share = new CumShare { From = 1, Squirt = new SquirtShare { Far = 0.8f, Amount = 0.3f, Stays = 4 } };
        var kept = ShareCode.Trimmed(new CharacterSetup(), true, true, share).Cum;
        t.Check("squirt: it stays in the setup made for pairs", kept is { From: 1, Squirt.Far: 0.8f } && !ReferenceEquals(kept.Squirt, share.Squirt));

        var wild = new CumShare { From = 7, Squirt = new SquirtShare { Colour = "blue", Amount = float.NaN, Far = 9f, SeeThrough = -1f, Stays = 99 } };
        wild.Sanitize();
        t.Check("squirt: a pair's values out of range are brought back in", wild is { From: 1, Squirt: { Colour: "#ebf2fa", Amount: 0.6f, Far: 1f, SeeThrough: 0f, Stays: CumShare.StaysMost } });
        t.Check("squirt: a setup from before squirt says nothing of it", new CumShare() is { From: 0, Squirt: null, NoShots: false });

        var ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(new CharacterSetup(), cum: new CumShare { NoShots = true }), out var off, out _);
        t.Check("comes out: a penis that is off stays in the setup made for pairs, and comes through the code", ok && off.Cum is { NoShots: true, Squirt: null });
        t.Check("comes out: a setup with it on is as small as before", !System.Text.Json.JsonSerializer.Serialize(new CumShare()).Contains("NoShots", StringComparison.Ordinal));
    }
}
