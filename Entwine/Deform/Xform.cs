using System;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> A bone transform: position, rotation, scale. </summary>
internal struct Xform
{
    public Vector3 Pos;
    public Quaternion Rot;
    public Vector3 Scale;

    public Xform(Vector3 pos, Quaternion rot, Vector3 scale)
    {
        Pos = pos;
        Rot = rot;
        Scale = scale;
    }

    public readonly bool IsFinite
        => float.IsFinite(Pos.X) && float.IsFinite(Pos.Y) && float.IsFinite(Pos.Z)
           && float.IsFinite(Rot.X) && float.IsFinite(Rot.Y) && float.IsFinite(Rot.Z) && float.IsFinite(Rot.W)
           && float.IsFinite(Scale.X) && float.IsFinite(Scale.Y) && float.IsFinite(Scale.Z);

    /// <summary> Mixes two transforms. </summary>
    public static Xform Blend(in Xform a, in Xform b, float weight)
    {
        if (weight <= 0f)
            return a;
        if (weight >= 1f)
            return b;

        return new Xform(
            Vector3.Lerp(a.Pos, b.Pos, weight),
            Quaternion.Normalize(Quaternion.Slerp(a.Rot, b.Rot, weight)),
            Vector3.Lerp(a.Scale, b.Scale, weight));
    }
}

internal static class DeformMath
{
    /// <summary> Radians in one degree: degrees times this are radians, radians divided by it are degrees. </summary>
    public const float RadiansPerDegree = MathF.PI / 180f;

    /// <summary> The smallest rotation that turns unit vector <paramref name="from"/> into unit vector <paramref name="to"/>. </summary>
    public static Quaternion FromTo(Vector3 from, Vector3 to)
    {
        var dot = Vector3.Dot(from, to);
        if (dot > 0.999999f)
            return Quaternion.Identity;

        if (dot < -0.999999f)
        {
            var helper = MathF.Abs(from.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY;
            var axis = Vector3.Normalize(Vector3.Cross(from, helper));
            return Quaternion.CreateFromAxisAngle(axis, MathF.PI);
        }

        var cross = Vector3.Cross(from, to);
        return Quaternion.Normalize(new Quaternion(cross.X, cross.Y, cross.Z, 1f + dot));
    }

    /// <summary> As <see cref="FromTo"/>, but a turn of less than 0.08 degrees is made as well instead of left out. For a turn that
    /// grows from nothing while something moves by it every frame: left out, it starts with a step (half a millimetre at a knee). </summary>
    public static Quaternion FromToExact(Vector3 from, Vector3 to)
    {
        var dot = Vector3.Dot(from, to);
        if (dot < -0.999999f)
            return FromTo(from, to);

        var cross = Vector3.Cross(from, to);
        return Quaternion.Normalize(new Quaternion(cross.X, cross.Y, cross.Z, 1f + dot));
    }

    /// <summary> Unit vector <paramref name="from"/> turned toward unit vector <paramref name="to"/> by at most <paramref name="degrees"/>. </summary>
    public static Vector3 TurnToward(Vector3 from, Vector3 to, float degrees)
    {
        if (AngleDegrees(from, to) <= degrees)
            return to;

        var axis = Vector3.Cross(from, to);
        if (axis.LengthSquared() < 1e-12f)
        {
            var helper = MathF.Abs(from.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY;
            axis = Vector3.Cross(from, helper);
        }

        var turn = Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), degrees * RadiansPerDegree);
        return Vector3.Normalize(Vector3.Transform(from, turn));
    }

    /// <summary> A spring that pulls <paramref name="position"/> toward <paramref name="target"/>. </summary>
    public static void Spring(ref Vector3 position, ref Vector3 velocity, Vector3 target, float frequency, float damping, float deltaSeconds)
    {
        var steps = Math.Clamp((int)MathF.Ceiling(deltaSeconds * 240f), 1, 32);
        var dt = deltaSeconds / steps;
        for (var k = 0; k < steps; k++)
        {
            var acceleration = (target - position) * (frequency * frequency) - velocity * (2f * damping * frequency);
            velocity += acceleration * dt;
            position += velocity * dt;
        }
    }

    /// <summary> 0 below <paramref name="edge0"/>, 1 above <paramref name="edge1"/>, a smooth S-curve between. </summary>
    public static float SmoothStep(float edge0, float edge1, float x)
    {
        if (edge1 <= edge0)
            return x < edge0 ? 0f : 1f;

        var t = Math.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    /// <summary> Moves <paramref name="current"/> toward <paramref name="target"/> with a soft start and a soft landing and no overshoot. </summary>
    public static float Ease(float current, float target, ref float velocity, float deltaSeconds, float time)
    {
        if (time <= 1e-4f)
        {
            velocity = 0f;
            return target;
        }

        if (deltaSeconds <= 0f)
            return current;

        var omega = 4.74f / time;
        var x = omega * deltaSeconds;
        var decay = 1f / (1f + x + 0.48f * x * x + 0.235f * x * x * x);
        var change = current - target;
        var temp = (velocity + omega * change) * deltaSeconds;
        velocity = (velocity - omega * temp) * decay;
        var next = target + (change + temp) * decay;

        if ((target > current) == (next > target) || MathF.Abs(next - target) < 0.0005f)
        {
            velocity = 0f;
            return target;
        }

        return next;
    }

    public static float AngleDegrees(Vector3 u, Vector3 v)
    {
        var lu = u.Length();
        var lv = v.Length();
        if (lu < 1e-6f || lv < 1e-6f)
            return 0f;

        return MathF.Acos(Math.Clamp(Vector3.Dot(u, v) / (lu * lv), -1f, 1f)) * (180f / MathF.PI);
    }

    /// <summary> Index (0 = X, 1 = Y, 2 = Z) of the largest component by size. </summary>
    public static int DominantAxis(Vector3 v)
    {
        var x = MathF.Abs(v.X);
        var y = MathF.Abs(v.Y);
        var z = MathF.Abs(v.Z);
        return x >= y && x >= z ? 0 : y >= z ? 1 : 2;
    }
}
