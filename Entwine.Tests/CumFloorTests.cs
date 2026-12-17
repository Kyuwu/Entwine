using System;
using System.Numerics;
using Entwine.Cum;

namespace Entwine.Tests;

/// <summary> The floor under cum: rays per 10 cm square and metre of height, kept with up to three surfaces each, and dropped once too many are kept. </summary>
internal static class CumFloorTests
{
    public static void Run(T t)
    {
        // A storey at 3 m over a floor at 0.25 m (no floor left of x = 0); the ray gives the first surface under where it is cast from.
        var rays = 0;
        var floor = new CumFloor(at =>
        {
            rays++;
            return at.Y >= 3f ? 3f : at.X < 0f ? float.NaN : at.Y >= 0.25f ? 0.25f : float.NaN;
        });

        var first = floor.Under(new Vector3(1.02f, 0.5f, 2.03f));
        var firstRays = rays;
        var same = floor.Under(new Vector3(1.08f, 0.9f, 2.07f));
        t.Check($"cum floor: a second point in the same square and metre of height asks no ray again ({firstRays} rays for the first, {rays} after the second)",
            first == 0.25f && same == 0.25f && rays == firstRays && firstRays == 2);

        floor.Under(new Vector3(1.12f, 0.5f, 2.03f));
        var upstairs = floor.Under(new Vector3(1.02f, 3.4f, 2.03f));
        t.Check($"cum floor: the next square, and a floor a storey up over the same square, are asked for ({rays} rays)", rays == 7 && upstairs == 3f);

        var none = floor.Under(new Vector3(-1f, 0.5f, 0f));
        var noneAgain = floor.Under(new Vector3(-1f, 0.5f, 0f));
        t.Check("cum floor: no floor is NaN, and kept as such", float.IsNaN(none) && float.IsNaN(noneAgain) && rays == 8);

        var bad = new CumFloor(_ => throw new InvalidOperationException("no collision here"));
        t.Check("cum floor: a ray that fails, or a point that is not a number, is no floor",
            float.IsNaN(bad.Under(Vector3.Zero)) && float.IsNaN(floor.Under(new Vector3(float.NaN, 0f, 0f))) && rays == 8);

        for (var k = 0; k < CumFloor.Most + 10; k++)
            floor.Under(new Vector3(k * CumFloor.Cell + 0.05f, 0.5f, 10f));
        t.Check($"cum floor: never more than {CumFloor.Most} squares kept ({floor.Count})", floor.Count <= CumFloor.Most && floor.Count > 0);

        floor.Clear();
        var before = rays;
        floor.Under(new Vector3(1.02f, 0.5f, 2.03f));
        t.Check("cum floor: cleared (a zone change), a square is asked again", floor.Count == 1 && rays > before);

        // A slope under the square: what is kept must not depend on which point asked first.
        var asked = new Vector3(float.NaN);
        float Slope(Vector3 from)
        {
            if (float.IsNaN(asked.X))
                asked = from;
            var y = 0.3f + 0.5f * from.X;
            return y <= from.Y ? y : float.NaN;
        }

        var low = new CumFloor(Slope);
        var lowFirst = low.Under(new Vector3(0.21f, 0.95f, 0.01f));
        var lowAfter = low.Under(new Vector3(0.29f, 0.85f, 0.09f));
        var high = new CumFloor(Slope);
        var highFirst = high.Under(new Vector3(0.29f, 0.85f, 0.09f));
        t.Check($"cum floor: the first ray is cast from the square's middle just above the top of its metre ({asked.X:F2}, {asked.Y:F2}, {asked.Z:F2}), whichever point asked",
            MathF.Abs(asked.X - 0.25f) < 1e-5f && MathF.Abs(asked.Y - (1f + CumFloor.Above)) < 1e-5f && MathF.Abs(asked.Z - 0.05f) < 1e-5f);
        t.Check($"cum floor: so the same square gives the same floor whichever point asked first ({lowFirst:F3}, {lowAfter:F3}, {highFirst:F3})",
            lowFirst == lowAfter && lowFirst == highFirst && MathF.Abs(lowFirst - 0.425f) < 1e-5f);

        // A table at 0.8 m over a floor at 0.3 m, in the same metre: a point under the table gets the floor, one on it the table.
        static float Room(Vector3 from) => from.Y >= 0.8f ? 0.8f : from.Y >= 0.3f ? 0.3f : float.NaN;
        var room = new CumFloor(Room);
        var under = room.Under(new Vector3(0.05f, 0.5f, 0.05f));
        var onTop = room.Under(new Vector3(0.05f, 0.82f, 0.05f));
        var below = room.Under(new Vector3(0.05f, 0.29f, 0.05f));
        var past = room.Under(new Vector3(0.05f, 0.1f, 0.05f));
        t.Check($"cum floor: under a table the floor under it counts ({under}), on the table the table ({onTop}), a point just through the floor still the floor ({below}), none further down ({past})",
            under == 0.3f && onTop == 0.8f && below == 0.3f && float.IsNaN(past));

        // And a drop let fall under that table lands on the floor, not on nothing.
        using var world = new CumTestWorld { Ray = Room };
        world.Add(new CumTestBody(0xF100, new Vector3(5f, 5f, 5f), Vector3.UnitZ));
        var sim = new CumSim(world);
        sim.SetLook(0xF100, CumLook.Usual, own: true);
        world.All[0].Tip = new Vector3(0.05f, 0.6f, 0.05f);
        world.All[0].TipWay = Vector3.UnitX;
        sim.Shoot(0xF100, world.All[0].Tip, Vector3.UnitX, 0.2f, 99);
        for (var f = 0; f < 120; f++)
            sim.Step(1f / 60f, new Vector3(float.NaN));

        var views = new CumPieceView[64];
        var n = Math.Min(sim.Pieces(views), views.Length);
        var (onFloor, lowest) = (0, float.MaxValue);
        for (var k = 0; k < n; k++)
        {
            if (views[k].Kind == CumKind.Tube)
                continue;
            lowest = MathF.Min(lowest, views[k].At.Y);
            onFloor += views[k].Stage == CumPieceStage.Floor && MathF.Abs(views[k].At.Y - 0.3f) < 0.005f ? 1 : 0;
        }

        t.Check($"cum sim: drops let fall under a table land on the floor under it, mid-metre ({onFloor} on it, lowest at {lowest:F3} m)", onFloor >= 1 && lowest > 0.29f);
    }
}
