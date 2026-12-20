using System;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> The spine a body leans over with: where its bones are before anything leaned, lowest first, and how a lean is spread over them. Pure arithmetic: no game, no window. </summary>
internal struct LeanSpine
{
    /// <summary> The bones a lean bends, lowest first. A body leans with as many of them as it has; without the first it does not lean. </summary>
    public static readonly string[] Bones = ["j_sebo_a", "j_sebo_b", "j_sebo_c"];

    /// <summary> How much of a lean the neck takes back, so that the head stays up; and how far behind the back it comes, in seconds. </summary>
    public const float NeckBack = 0.4f, NeckLag = 0.12f;

    /// <summary> How long leaning over for a pet takes: a shallow lean, and that much longer for one of <see cref="DeepFrom"/> degrees or more, in seconds. </summary>
    public const float Time = 0.32f, TimeMore = 0.18f, DeepFrom = 40f;

    /// <summary> How long leaning over for a hold takes, and coming back up, in seconds: as quick as it always was. </summary>
    public const float QuickTime = 0.215f;

    /// <summary> How soon a back goes over to bending lower down or higher up, in seconds. </summary>
    public const float LowTime = 0.25f;

    public Vector3 A, B, C;
    public int Count;

    /// <summary> How much of the bend is taken from the upper back and given to the lowest bone: 0 the whole back bends, 1 it hinges low down. A reach to the side needs more of it, as bending the upper back hardly brings a shoulder there. </summary>
    public float Low;

    public void Add(Vector3 at)
    {
        if (Count == 0)
            A = at;
        else if (Count == 1)
            B = at;
        else
            C = at;
        Count++;
    }

    public readonly Vector3 At(int bone) => bone switch { 0 => A, 1 => B, _ => C };

    /// <summary> How much of a lean each bone takes: a little more in the upper back than low down. </summary>
    public readonly float Share(int bone)
    {
        var whole = Count switch
        {
            >= 3 => bone == 0 ? 0.3f : 0.35f,
            2 => bone == 0 ? 0.45f : 0.55f,
            _ => 1f,
        };
        return whole + ((bone == 0 ? 1f : 0f) - whole) * Math.Clamp(Low, 0f, 1f);
    }

    /// <summary> How long a lean this deep takes, in seconds; the angle in radians. </summary>
    public static float TimeFor(float angle) => Time + TimeMore * Math.Clamp(angle / (DeepFrom * DeformMath.RadiansPerDegree), 0f, 1f);

    /// <summary> Where a point the upper back carries is once the body leans this far about an axis. </summary>
    public readonly Vector3 Carried(Vector3 point, Vector3 axis, float angle)
    {
        for (var bone = Count - 1; bone >= 0; bone--)
        {
            var pivot = At(bone);
            point = pivot + Vector3.Transform(point - pivot, Quaternion.CreateFromAxisAngle(axis, angle * Share(bone)));
        }

        return point;
    }

    /// <summary> How much further a back that bends all along has to lean than one that hinges low down, to bring a shoulder as far. </summary>
    public readonly float More(Vector3 shoulder)
    {
        if (Count <= 1)
            return 1f;

        var (whole, spread) = (Vector3.Distance(shoulder, A), 0f);
        for (var bone = 0; bone < Count; bone++)
            spread += Share(bone) * Vector3.Distance(shoulder, At(bone));
        return spread > 1e-4f && float.IsFinite(whole / spread) ? Math.Clamp(whole / spread * (1f + 0.15f * (1f - Math.Clamp(Low, 0f, 1f))), 1f, 1.8f) : 1f;
    }

    /// <summary> How the body has to lean for a shoulder to come within <paramref name="reach"/> of a point, bending as much of the whole back as gets it there: the lean, and how low the bend has to be for it (see <see cref="Low"/>). With all of it low down it leans as a back with one hinge, so nothing such a back reaches is out of reach. </summary>
    public readonly bool Solve(Vector3 shoulder, float reach, Vector3 point, out Vector3 lean, out float low, float mostDegrees)
    {
        var spine = this;
        for (var step = 0; step <= 4; step++)
        {
            spine.Low = low = Count > 1 ? step * 0.25f : 1f;
            if (spine.For(shoulder, reach, point, out lean, mostDegrees))
                return true;
            if (Count <= 1)
                break;
        }

        spine.Low = low = 1f;
        spine.For(shoulder, reach, point, out lean, mostDegrees);
        return false;
    }

    /// <summary> The same with the bend as low as <see cref="Low"/> says. False when it does not get there within what it may. </summary>
    public readonly bool For(Vector3 shoulder, float reach, Vector3 point, out Vector3 lean, float mostDegrees)
    {
        lean = Vector3.Zero;
        if (Vector3.Distance(shoulder, point) <= reach)
            return true;

        var axis = Vector3.Cross(shoulder - A, point - A);
        if (Count == 0 || axis.LengthSquared() < 1e-10f || !(reach > 0f) || !float.IsFinite(axis.X + axis.Y + axis.Z))
            return false;

        axis = Vector3.Normalize(axis);
        if (Count <= 1 || Low >= 1f)
            return Hinged(A, shoulder, reach, point, out lean, mostDegrees);

        var most = mostDegrees * DeformMath.RadiansPerDegree * More(shoulder);
        var spine = this;
        float Short(float angle) => Vector3.Distance(spine.Carried(shoulder, axis, angle), point) - reach;

        // Nearer step by step: the first angle that gets there, or else the one that gets nearest.
        const int steps = 16;
        var (best, least, before) = (0f, Short(0f), 0f);
        for (var k = 1; k <= steps; k++)
        {
            var angle = most * k / steps;
            var gap = Short(angle);
            if (gap <= 0f)
            {
                var (low, high) = (before, angle);
                for (var i = 0; i < 12; i++)
                {
                    var middle = 0.5f * (low + high);
                    if (Short(middle) > 0f)
                        low = middle;
                    else
                        high = middle;
                }

                lean = axis * high;
                return float.IsFinite(lean.X + lean.Y + lean.Z);
            }

            if (gap < least)
                (best, least) = (angle, gap);
            before = angle;
        }

        lean = axis * best;
        return false;
    }

    /// <summary> How an upper body that hinges at one point would have to lean for a shoulder to come within <paramref name="reach"/> of a point. </summary>
    public static bool Hinged(Vector3 pivot, Vector3 shoulder, float reach, Vector3 point, out Vector3 lean, float mostDegrees)
    {
        lean = Vector3.Zero;
        var most = mostDegrees * DeformMath.RadiansPerDegree;
        var arm = shoulder - pivot;
        var to = point - pivot;
        var (armLength, toLength) = (arm.Length(), to.Length());
        if (Vector3.Distance(shoulder, point) <= reach)
            return true;
        if (armLength < 1e-4f || toLength < 1e-4f || !(reach > 0f))
            return false;

        var between = MathF.Acos(Math.Clamp(Vector3.Dot(arm, to) / (armLength * toLength), -1f, 1f));
        var cosine = (armLength * armLength + toLength * toLength - reach * reach) / (2f * armLength * toLength);
        var needed = cosine >= 1f ? float.MaxValue : between - MathF.Acos(Math.Clamp(cosine, -1f, 1f));
        var axis = Vector3.Cross(arm, to);
        if (axis.LengthSquared() < 1e-10f)
            return false;

        lean = Vector3.Normalize(axis) * Math.Clamp(needed, 0f, MathF.Min(most, between));
        return needed <= most;
    }
}
