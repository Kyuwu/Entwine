using System;
using System.Collections.Generic;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;

namespace Entwine.Cum;

/// <summary>
/// The height of the floor under a point: rays down into the game's collision per 10 cm square and metre of height, the first cast from the middle of the
/// square just above the top of that metre, and on from just under each surface it meets (up to three of them: a table top, then the floor under
/// it), so what is kept depends only on the square and never on which point asked first. A point gets the highest surface not above it: one under a table
/// gets the floor under the table. NaN where none is found. Clear it on a zone change.
/// </summary>
internal sealed class CumFloor
{
    /// <summary> The square a ray stands for and the height band it is kept per, in metres. </summary>
    public const float Cell = 0.1f, Band = 1f;

    /// <summary> The first ray starts this far above the top of its metre; each reaches this far down, in metres. </summary>
    public const float Above = 0.3f, Reach = 4f;

    /// <summary> A floor found up to this far above the point asking still counts (it is about to land on it). </summary>
    public const float Slack = 0.05f;

    /// <summary> Each next ray of a square and metre starts this far below the surface the one before met. </summary>
    public const float Below = 0.01f;

    /// <summary> At most this many squares are kept; past it they are all dropped and asked anew. </summary>
    public const int Most = 8192;

    private readonly Dictionary<(int X, int Z, int Y), (float A, float B, float C)> cells = new(Most);
    private readonly Func<Vector3, float> ray;

    /// <summary> <paramref name="ray"/> gives the height of the first surface under the point it is cast from (NaN for none); the game's collision when null. </summary>
    public CumFloor(Func<Vector3, float>? ray = null) => this.ray = ray ?? GameRay;

    /// <summary> How many squares are kept. </summary>
    public int Count => cells.Count;

    public void Clear() => cells.Clear();

    /// <summary> The floor height under <paramref name="at"/>; NaN for none. </summary>
    public float Under(Vector3 at)
    {
        if (!float.IsFinite(at.X) || !float.IsFinite(at.Y) || !float.IsFinite(at.Z))
            return float.NaN;

        var key = ((int)MathF.Floor(at.X / Cell), (int)MathF.Floor(at.Z / Cell), (int)MathF.Floor(at.Y / Band));
        if (!cells.TryGetValue(key, out var found))
        {
            if (cells.Count >= Most)
                cells.Clear();
            found = CastAll(key);
            cells[key] = found;
        }

        // Highest first; NaN ends them.
        var top = at.Y + Slack;
        return found.A <= top ? found.A : found.B <= top ? found.B : found.C <= top ? found.C : float.NaN;
    }

    /// <summary> Where the first ray of a square and metre is cast from: the square's middle, just above the metre's top. </summary>
    public static Vector3 CastFrom((int X, int Z, int Y) key) => new((key.X + 0.5f) * Cell, (key.Y + 1) * Band + Above, (key.Z + 0.5f) * Cell);

    private (float A, float B, float C) CastAll((int X, int Z, int Y) key)
    {
        var start = CastFrom(key);
        var a = Cast(start);
        var b = float.IsFinite(a) ? Cast(start with { Y = a - Below }) : float.NaN;
        var c = float.IsFinite(b) ? Cast(start with { Y = b - Below }) : float.NaN;
        return (a, b, c);
    }

    /// <summary> The first surface under a point, below it (a ray that hits above where it was cast from is none); NaN for none. </summary>
    private float Cast(Vector3 from)
    {
        float found;
        try
        {
            found = ray(from);
        }
        catch (Exception)
        {
            found = float.NaN;
        }

        return float.IsFinite(found) && found <= from.Y ? found : float.NaN;
    }

    private static float GameRay(Vector3 at)
        => BGCollisionModule.RaycastMaterialFilter(at, -Vector3.UnitY, out var hit, Reach) ? hit.Point.Y : float.NaN;
}
