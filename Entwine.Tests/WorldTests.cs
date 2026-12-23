using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> The spot a ray meets on a thing in the world, by arithmetic alone: made-up planes stand in for the game's collision. </summary>
internal static class WorldTests
{
    private const float Deg = 180f / MathF.PI;

    public static void Run(T t)
    {
        Planes(t);
        Refused(t);
        Laid(t);
        Boxes(t);
        Unseen(t);
    }

    /// <summary> What stops a body counts as a surface, as a bench does; a zone's unseen wall is looked through to what is behind it, a few of them at the most. </summary>
    private static void Unseen(T t)
    {
        // The materials seen in game (a bench, a house's wall and its floor), and the marks of unseen walls.
        var kinds = new ulong[] { 0x2005, 0x7005, 0x17005, 0x7004, 0x17002 }.All(m => !WorldProbe.Unseen(m)) && WorldProbe.Unseen(0x2011) && WorldProbe.Unseen(0x2410) && !WorldProbe.Unseen(0x6011);
        WorldProbe.Ray Row(params (float At, ulong Material)[] walls) => (from, way, reach) =>
        {
            WorldProbe.Met? best = null;
            foreach (var (at, material) in walls)
            {
                if (Plane(new Vector3(0f, 0f, at), -Vector3.UnitZ, material: material)(from, way, reach) is { } met && (best is not { } b || met.Point.Z < b.Point.Z))
                    best = met;
            }

            return best;
        };

        var behind = WorldProbe.Seen(Row((1f, 0x2011), (1.5f, 0x2011), (2f, 0x2005)), Vector3.Zero, Vector3.UnitZ, 10f);
        var plain = WorldProbe.Seen(Row((1f, 0x2005), (2f, 0x7005)), Vector3.Zero, Vector3.UnitZ, 10f);
        var tooFar = WorldProbe.Seen(Row((1f, 0x2011), (2f, 0x2005)), Vector3.Zero, Vector3.UnitZ, 1.8f);
        var asked = 0;
        var endless = WorldProbe.Seen((from, way, reach) =>
        {
            asked++;
            return new WorldProbe.Met(from + way * 0.1f, -way, default, default, default, 0x2011);
        }, Vector3.Zero, Vector3.UnitZ, 1000f);
        t.Check($"world: a bench's material is a surface and an unseen wall's is not ({kinds}); behind two unseen walls the bench is met ({behind?.Point.Z:F2} m), the nearest seen one first ({plain?.Point.Z:F2} m), "
                + $"none past the reach ({tooFar?.Point.Z.ToString("F2") ?? "none"}); unseen walls without end stop after {asked} rays",
            kinds && behind is { } b2 && MathF.Abs(b2.Point.Z - 2f) < 1e-4f && plain is { } p && MathF.Abs(p.Point.Z - 1f) < 1e-4f && tooFar == null && endless == null && asked <= 6);
    }

    /// <summary> Furniture as boxes round its models: a table's top met from above, its side from the front, a box turned, a ray from inside or alongside;
    /// a second limb's short ray finds the same top; the real surface just behind a box wins over it; boxes not to trust are not taken. </summary>
    private static void Boxes(T t)
    {
        // A table 1 m wide, 0.6 m deep and 0.8 m high, its middle 1 m ahead.
        var table = Matrix4x4.CreateTranslation(0f, 0.4f, 1f);
        var half = new Vector3(0.5f, 0.4f, 0.3f);
        WorldProbe.Ray Ray(Matrix4x4 box, Vector3 size) => (from, way, reach) => WorldProbe.Box(from, way, reach, box, size);

        var whyTop = WorldProbe.Find(Ray(table, half), new Vector3(0f, 1.6f, 0f), new Vector3(0f, -0.8f, 1f), out var top);
        var whyFront = WorldProbe.Find(Ray(table, half), new Vector3(0f, 0.4f, -1f), Vector3.UnitZ, out var front);
        t.Check($"world box: a table's top met from above ({whyTop ?? "found"}: {top.Kind}, {top.Point.Y:F3} m high, {top.Point.Z:F2} ahead), its front from before it ({whyFront ?? "found"}: {front.Kind}, at {front.Point.Z:F2}, facing {front.Normal.Z:F2})",
            whyTop == null && top.Kind == "floor" && MathF.Abs(top.Point.Y - 0.8f) < 1e-4f && MathF.Abs(top.Point.Z - 1f) < 1e-3f
            && whyFront == null && front.Kind == "wall" && MathF.Abs(front.Point.Z - 0.7f) < 1e-4f && front.Normal.Z < -0.999f);

        // Turned 45 degrees about the up way: its corner meets a ray along z, by one of the two sides at the corner.
        var turned = Matrix4x4.CreateRotationY(MathF.PI / 4f) * Matrix4x4.CreateTranslation(0f, 0.4f, 2f);
        var cube = new Vector3(0.3f, 0.4f, 0.3f);
        var whyTurned = WorldProbe.Find(Ray(turned, cube), new Vector3(0.1f, 0.4f, 0f), Vector3.UnitZ, out var side);
        var corner = 2f - 0.3f * MathF.Sqrt(2f);
        var expected = corner + 0.1f;
        t.Check($"world box: a box turned 45 degrees is met on a side that faces 45 degrees off ({whyTurned ?? "found"}: at {side.Point.Z:F3}, expected {expected:F3}, facing {side.Normal.X:F2}, {side.Normal.Z:F2})",
            whyTurned == null && MathF.Abs(side.Point.Z - expected) < 1e-3f && MathF.Abs(MathF.Abs(side.Normal.X) - 0.7071f) < 1e-3f && MathF.Abs(side.Normal.Z + 0.7071f) < 1e-3f);

        var inside = WorldProbe.Box(new Vector3(0f, 0.4f, 1f), Vector3.UnitZ, 10f, table, half);
        var alongside = WorldProbe.Box(new Vector3(0f, 1f, -1f), Vector3.UnitZ, 10f, table, half);
        var alongIn = WorldProbe.Box(new Vector3(0f, 0.5f, -1f), Vector3.UnitZ, 10f, table, half);
        var short_ = WorldProbe.Box(new Vector3(0f, 0.4f, -1f), Vector3.UnitZ, 1.5f, table, half);
        var behind = WorldProbe.Box(new Vector3(0f, 0.4f, 3f), Vector3.UnitZ, 10f, table, half);
        t.Check($"world box: none from inside it ({inside?.Point.Z.ToString("F2") ?? "none"}), none for a ray alongside above it ({alongside?.Point.Z.ToString("F2") ?? "none"}) though one alongside within its height meets it ({alongIn?.Point.Z.ToString("F2") ?? "none"}), none short of it or behind the start",
            inside == null && alongside == null && alongIn is { } a && MathF.Abs(a.Point.Z - 0.7f) < 1e-4f && short_ == null && behind == null);

        // The second of two feet: its short ray from above the first one's spot goes back in and meets the same top.
        var whyNear = WorldProbe.FindNear(Ray(table, half), top.Point + new Vector3(0.2f, 0f, 0f), top.Normal, out var near);
        t.Check($"world box: a second limb's short ray finds the same top beside it ({whyNear ?? "found"}: {near.Point.Y:F3} m high, {near.Point.X:F2} aside)",
            whyNear == null && MathF.Abs(near.Point.Y - 0.8f) < 1e-4f && MathF.Abs(near.Point.X - 0.2f) < 1e-3f);

        // A wall's real side 2 mm behind its box wins; a floor 1 m behind the box of a table does not, nor the floor under a rug 3 cm thick, from above or aslant.
        const float Behind = 0.003f;
        var from = Vector3.Zero;
        var box = new WorldProbe.Met(new Vector3(0f, 0f, 1f), -Vector3.UnitZ, default, default, default, 0);
        var real = new WorldProbe.Met(new Vector3(0f, 0f, 1.002f), -Vector3.UnitZ, default, default, default, 0x7005);
        var floor = new WorldProbe.Met(new Vector3(0f, 0f, 2f), Vector3.UnitY, default, default, default, 0x17005);
        var byWall = WorldProbe.Touched(real, box, from, Vector3.UnitZ, Behind);
        var byTable = WorldProbe.Touched(floor, box, from, Vector3.UnitZ, Behind);
        var rugBox = Matrix4x4.CreateTranslation(0f, 0.015f, 1f);
        var byRug = new[] { -Vector3.UnitY, Vector3.Normalize(new Vector3(0f, -MathF.Tan(40f * MathF.PI / 180f), 1f)) }.Select(down =>
        {
            var eye = new Vector3(0f, 0.03f, 1f) - down * 2f;
            return WorldProbe.Touched(Plane(Vector3.Zero, Vector3.UnitY)(eye, down, 10f), WorldProbe.Box(eye, down, 10f, rugBox, new Vector3(0.8f, 0.015f, 0.5f)), eye, down, Behind);
        }).ToList();
        t.Check($"world box: the real side just behind a box is what is touched ({byWall?.Material:X}), a floor far behind a table's box is not ({byTable?.Material:X}); with no box the game's, with no game's the box",
            byWall?.Material == 0x7005 && byTable?.Material == 0 && WorldProbe.Touched(real, null, from, Vector3.UnitZ, Behind)?.Material == 0x7005
            && WorldProbe.Touched(null, box, from, Vector3.UnitZ, Behind)?.Material == 0);
        t.Check($"world box: a rug 3 cm thick is what is touched, not the floor under it, from above ({byRug[0]?.Point.Y * 100f:F1} cm up) and at 40 degrees ({byRug[1]?.Point.Y * 100f:F1} cm)",
            byRug.All(m => m is { Material: 0 } met && MathF.Abs(met.Point.Y - 0.03f) < 1e-3f));

        var lamp = Matrix4x4.CreateRotationY(0.6f) * Matrix4x4.CreateTranslation(0.3f, 2.2f, 1f);
        var lampHalf = new Vector3(0.2f, 0.15f, 0.2f);
        t.Check($"world box: a box holds the points inside it and not one just out ({WorldProbe.BoxHolds(table, half, new Vector3(0.45f, 0.75f, 1.25f))}, {WorldProbe.BoxHolds(table, half, new Vector3(0.55f, 0.4f, 1f))}); "
                + $"its lowest corner, turned or not: a table's on the floor ({WorldProbe.BoxLowest(table, half):F2} m), a lamp's at {WorldProbe.BoxLowest(lamp, lampHalf):F2} m",
            WorldProbe.BoxHolds(table, half, new Vector3(0.45f, 0.75f, 1.25f)) && !WorldProbe.BoxHolds(table, half, new Vector3(0.55f, 0.4f, 1f)) && !WorldProbe.BoxHolds(turned, cube, new Vector3(0.28f, 0.4f, 2.28f))
            && MathF.Abs(WorldProbe.BoxLowest(table, half)) < 1e-4f && MathF.Abs(WorldProbe.BoxLowest(lamp, lampHalf) - 2.05f) < 1e-3f);

        // A vase and a rug, whose boxes are near their shape; a hearth with a spout over it 2 m wide, whose box is mostly air, turned or drawn larger or not.
        var (vase, rug, hearth) = (new Vector3(0.15f, 0.25f, 0.15f), new Vector3(1.5f, 0.02f, 1f), new Vector3(1f, 0.6f, 1f));
        t.Check("world box: near its shape for a small thing and a flat one, not for a big hollow one, turned or larger",
            WorldProbe.BoxClose(table, vase) && WorldProbe.BoxClose(turned, rug) && !WorldProbe.BoxClose(table, hearth) && !WorldProbe.BoxClose(turned, hearth) && !WorldProbe.BoxClose(Matrix4x4.CreateScale(3f), vase));

        var nan = Matrix4x4.Identity;
        nan.M22 = float.NaN;
        t.Check("world box: boxes not to trust are not taken: a number not finite, a side longer than 30 m, one no bigger than a point; a table is",
            !WorldProbe.BoxFits(nan, half) && !WorldProbe.BoxFits(table, new Vector3(31f, 1f, 1f)) && !WorldProbe.BoxFits(table, new Vector3(0.005f, 0.005f, 0.005f))
            && WorldProbe.BoxFits(table, half));
    }

    /// <summary> A ray against one endless plane; the facing is named, or left out so the corners have to say it. </summary>
    private static WorldProbe.Ray Plane(Vector3 on, Vector3 facing, bool named = true, bool turned = false, ulong material = 0x4000)
    {
        facing = Vector3.Normalize(facing);
        WorldProbe.Lay(facing, Vector3.UnitX, out var along, out var across);
        return (from, way, reach) =>
        {
            var down = Vector3.Dot(way, facing);
            if (MathF.Abs(down) < 1e-6f)
                return null;

            var far = Vector3.Dot(on - from, facing) / down;
            if (far < 0f || far > reach)
                return null;

            var point = from + way * far;
            var (b, c) = turned ? (point + across, point + along) : (point + along, point + across);
            return new WorldProbe.Met(point, named ? facing : Vector3.Zero, point, b, c, material);
        };
    }

    private static void Planes(T t)
    {
        var eye = new Vector3(0f, 2f, -3f);
        var why = WorldProbe.Find(Plane(Vector3.Zero, Vector3.UnitY), eye, new Vector3(0f, -2f, 3f), out var floor);
        t.Check($"world: a ray down onto the ground finds it ({why ?? "found"}): {floor.Point.Length() * 1000f:F1} mm from where it should be, {floor.Distance:F2} m off, facing up, a {floor.Kind} (tips {floor.Tilt:F0} degrees)",
            why == null && floor.Point.Length() < 1e-3f && MathF.Abs(floor.Distance - MathF.Sqrt(13f)) < 1e-3f && floor.Normal.Y > 0.999f && floor.Kind == "floor" && !floor.ByCorners);

        why = WorldProbe.Find(Plane(new Vector3(0f, 0f, 2f), Vector3.UnitZ), eye, Vector3.UnitZ * 4f, out var wall);
        t.Check($"world: a wall whose facing is named the other way round is turned toward whoever looks ({why ?? "found"}): facing {wall.Normal.Z:F2} along the ray, a {wall.Kind}, {wall.Distance:F2} m off whatever the ray's length",
            why == null && wall.Normal.Z < -0.999f && wall.Kind == "wall" && MathF.Abs(wall.Distance - 5f) < 1e-3f);

        var both = true;
        foreach (var turned in new[] { false, true })
        {
            why = WorldProbe.Find(Plane(new Vector3(0f, 0f, 2f), -Vector3.UnitZ, named: false, turned), eye, Vector3.UnitZ, out var plain);
            both &= why == null && plain.ByCorners && plain.Normal.Z < -0.999f;
        }

        t.Check("world: where no facing is named, the corners of the piece say it, whichever way round they are listed", both);

        var tilt = 30f / Deg;
        why = WorldProbe.Find(Plane(Vector3.Zero, new Vector3(0f, MathF.Cos(tilt), -MathF.Sin(tilt))), eye, new Vector3(0f, -1f, 1f), out var slope);
        var whyUnder = WorldProbe.Find(Plane(new Vector3(0f, 1f, 0f), Vector3.UnitY), new Vector3(0f, 0.2f, 0f), Vector3.UnitY, out var under);
        t.Check($"world: a bank tipped 30 degrees is a {slope.Kind} (tips {slope.Tilt:F0}), and a table seen from below an {under.Kind} (tips {under.Tilt:F0})",
            why == null && whyUnder == null && slope.Kind == "slope" && MathF.Abs(slope.Tilt - 30f) < 0.1f && under.Kind == "underside" && under.Normal.Y < -0.999f);
    }

    private static void Refused(T t)
    {
        var eye = new Vector3(0f, 1f, 0f);
        var graze = 3f / Deg;
        var edge = WorldProbe.Find(Plane(Vector3.Zero, Vector3.UnitY), eye, new Vector3(0f, -MathF.Sin(graze), MathF.Cos(graze)), out _, reach: 100f);
        var shallow = 8f / Deg;
        var seen = WorldProbe.Find(Plane(Vector3.Zero, Vector3.UnitY), eye, new Vector3(0f, -MathF.Sin(shallow), MathF.Cos(shallow)), out _, reach: 100f);
        var none = WorldProbe.Find(Plane(Vector3.Zero, Vector3.UnitY), eye, Vector3.UnitY, out _);
        var far = WorldProbe.Find(Plane(new Vector3(0f, 0f, 80f), Vector3.UnitZ), eye, Vector3.UnitZ, out _);
        var near = WorldProbe.Find(Plane(new Vector3(0f, 0f, 0.02f), Vector3.UnitZ), eye, Vector3.UnitZ, out _);
        var noRay = WorldProbe.Find(Plane(Vector3.Zero, Vector3.UnitY), eye, Vector3.Zero, out _);
        var notANumber = WorldProbe.Find(Plane(Vector3.Zero, Vector3.UnitY), eye, new Vector3(float.NaN, -1f, 0f), out _);
        var flatPiece = WorldProbe.Find((from, way, _) => new WorldProbe.Met(from + way, Vector3.Zero, Vector3.Zero, Vector3.UnitX, Vector3.UnitX * 2f, 0), eye, Vector3.UnitZ, out _);
        var wild = WorldProbe.Find((_, _, _) => new WorldProbe.Met(new Vector3(float.NaN), Vector3.UnitY, default, default, default, 0), eye, Vector3.UnitZ, out _);
        t.Check($"world: no spot where there is none: a surface seen 3 degrees flat ({edge}), yet 8 degrees is fine ({seen ?? "found"}); looking away ({none}), past the reach ({far}), right at the eye ({near}), "
                + $"no ray ({noRay}, {notANumber}), a piece with no facing at all ({flatPiece}), an answer that is no number ({wild})",
            edge == "edge on" && seen == null && none == "nothing there" && far == "nothing there" && near == "nothing there" && noRay == "no ray" && notANumber == "no ray"
            && flatPiece == "no facing" && wild == "nothing there");
    }

    private static void Laid(T t)
    {
        var (worst, count) = (0f, 0);
        foreach (var facing in new[] { Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitX, new Vector3(0.3f, 0.8f, -0.5f), new Vector3(-0.7f, -0.1f, 0.7f) })
        {
            var normal = Vector3.Normalize(facing);
            foreach (var wanted in new[] { Vector3.UnitY, Vector3.UnitZ, normal, -normal, new Vector3(0.6f, 0.2f, 0.4f) })
            {
                WorldProbe.Lay(normal, wanted, out var along, out var across);
                worst = MathF.Max(worst, MathF.Abs(Vector3.Dot(along, normal)));
                worst = MathF.Max(worst, MathF.Abs(Vector3.Dot(across, normal)));
                worst = MathF.Max(worst, MathF.Abs(Vector3.Dot(across, along)));
                worst = MathF.Max(worst, MathF.Abs(along.Length() - 1f));
                worst = MathF.Max(worst, MathF.Abs(across.Length() - 1f));
                if (!float.IsFinite(along.X + across.X))
                    worst = 1f;
                count++;
            }
        }

        WorldProbe.Lay(Vector3.UnitY, new Vector3(0.2f, -0.9f, 1f), out var onFloor, out _);
        t.Check($"world: a print laid in a surface lies in it, square and of length one, for {count} surfaces and wishes, also a wish straight into the surface (off by {worst:E1} at the most); on the ground it points where it was wished ({onFloor.Z:F2} forward)",
            worst < 1e-5f && onFloor.Z > 0.97f && onFloor.Y == 0f);
    }
}
