using System;
using System.Numerics;

namespace Entwine.Cum;

/// <summary>
/// The pose of "Test cum stand-in" (Tools, Diagnostics), round a spot on the floor in front of the user: an 8 by 8 wall of
/// drops, a ring of 8 splats on the floor 3 m across (pieces far apart, for the culling box), and one rope in an S over two tubes.
/// </summary>
internal static class CumTestPattern
{
    public const float WallStep = 0.06f, WallLow = 0.9f, RingRadius = 1.5f;
    public const int RopePoints = 15;

    /// <summary> The four pieces read back to check the pose came through: two drops, a splat and a rope ring. </summary>
    public static ReadOnlySpan<int> Checked => [CumStandInPose.Drops, CumStandInPose.Drops + 63, CumStandInPose.Splats + 3, CumStandInPose.Rings + 5];

    /// <summary> The game's facing (radians) as the way the character looks along the floor. </summary>
    public static Vector3 Forward(float facing) => new(MathF.Sin(facing), 0f, MathF.Cos(facing));

    public static void Fill(CumStandInPose pose, Vector3 floor, float facing, int look)
    {
        Array.Clear(pose.Bones);
        pose.Look = look;
        var forward = Forward(facing);
        var right = new Vector3(forward.Z, 0f, -forward.X);
        var up = Vector3.UnitY;

        for (var i = 0; i < 64; i++)
        {
            ref var drop = ref pose.Bones[CumStandInPose.Drops + i];
            drop.At = floor + right * ((i % 8 - 3.5f) * WallStep) + up * (WallLow + i / 8 * WallStep);
            drop.Turn = Quaternion.Identity;
            drop.Size = new Vector3(1.5f);
        }

        for (var i = 0; i < 8; i++)
        {
            var (sin, cos) = MathF.SinCos(i * MathF.Tau / 8f);
            ref var splat = ref pose.Bones[CumStandInPose.Splats + i];
            splat.At = floor + (right * cos + forward * sin) * RingRadius;
            splat.Turn = Quaternion.CreateFromAxisAngle(up, i * 0.7f);
            splat.Size = new Vector3(3f, 1f, 3f);
        }

        // One rope of 15 points: tube 0 takes points 0-7, tube 1 points 7-14, so the two meet.
        for (var tube = 0; tube < 2; tube++)
        {
            for (var k = 0; k < CumStandInPose.RingsPerTube; k++)
            {
                var point = tube * (CumStandInPose.RingsPerTube - 1) + k;
                var at = Rope(floor, forward, right, point);
                var next = Rope(floor, forward, right, Math.Min(point + 1, RopePoints - 1));
                var before = Rope(floor, forward, right, Math.Max(point - 1, 0));
                ref var ring = ref pose.Bones[CumStandInPose.Rings + tube * CumStandInPose.RingsPerTube + k];
                ring.At = at;
                ring.Turn = Along(next - before);
                ring.Size = new Vector3(2f, 2f, 1f);
            }
        }

        pose.Used = 64 + 8 + 2 * CumStandInPose.RingsPerTube;
    }

    private static Vector3 Rope(Vector3 floor, Vector3 forward, Vector3 right, int point)
    {
        var u = point / (float)(RopePoints - 1);
        return floor - forward * 0.3f + Vector3.UnitY * (0.3f + 0.9f * u) + right * (0.15f * MathF.Sin(MathF.Tau * u));
    }

    /// <summary> The shortest turn that takes z to <paramref name="direction"/>. </summary>
    public static Quaternion Along(Vector3 direction)
    {
        if (direction.LengthSquared() < 1e-12f)
            return Quaternion.Identity;

        direction = Vector3.Normalize(direction);
        var dot = direction.Z;
        if (dot < -0.9999f)
            return Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI);
        return Quaternion.Normalize(new Quaternion(Vector3.Cross(Vector3.UnitZ, direction), 1f + dot));
    }
}
