using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> A made-up room for the pointer: boxes standing about, and the ray that meets the nearest of them as the game's does. </summary>
internal sealed class Room
{
    private readonly List<(Matrix4x4 Box, Vector3 Half)> boxes = [];

    /// <summary> How many rays were asked. </summary>
    public int Rays { get; private set; }

    /// <summary> Puts a box in: its middle, its sides, and how far it is turned round, in degrees. </summary>
    public Room Add(Vector3 middle, Vector3 size, float yaw = 0f)
    {
        boxes.Add((Matrix4x4.CreateRotationY(yaw * DeformMath.RadiansPerDegree) * Matrix4x4.CreateTranslation(middle), size * 0.5f));
        return this;
    }

    public WorldProbe.Met? Ray(Vector3 from, Vector3 way, float reach)
    {
        Rays++;
        WorldProbe.Met? nearest = null;
        var least = reach;
        foreach (var (box, half) in boxes)
        {
            if (WorldProbe.Box(from, way, least, box, half) is { } met)
                (nearest, least) = (met with { Material = 0x7005 }, Vector3.Dot(met.Point - from, way));
        }

        return nearest;
    }

    /// <summary> How far a point is from the nearest box, in metres; below nothing it is that deep inside one. </summary>
    public float Clear(Vector3 point)
    {
        var nearest = float.PositiveInfinity;
        foreach (var (box, half) in boxes)
        {
            Matrix4x4.Invert(box, out var back);
            var off = Vector3.Abs(Vector3.Transform(point, back)) - half;
            nearest = MathF.Min(nearest, Vector3.Max(off, Vector3.Zero).Length() + MathF.Min(MathF.Max(off.X, MathF.Max(off.Y, off.Z)), 0f));
        }

        return nearest;
    }
}
