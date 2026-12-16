using System;
using System.Numerics;

namespace Entwine.Fluid;

/// <summary> The camera as the liquid drawer needs it, all of it worked out from one world-to-screen matrix (row vectors, as System.Numerics has them). </summary>
internal readonly record struct FluidCameraView(
    Matrix4x4 ViewProj, Matrix4x4 Inverse, Vector3 Eye, Vector3 Forward, Vector3 Right, Vector3 Up, float Focal, bool Reversed, bool DepthSane);

/// <summary> Works out the camera from a world-to-screen matrix, and picks, of the game's matrices, the one that puts things where they show on screen. </summary>
internal static class FluidCamera
{
    /// <summary> How far apart two matrices may put the same point on screen and still count as the same, in screen units (2 is the width of the screen). </summary>
    public const float SameWithin = 0.004f;

    /// <summary> A view matrix as the game may keep it, with its fourth column made (0, 0, 0, 1): a view only moves and turns. </summary>
    public static Matrix4x4 Affine(Matrix4x4 view)
    {
        (view.M14, view.M24, view.M34, view.M44) = (0f, 0f, 0f, 1f);
        return view;
    }

    /// <summary> Where a matrix puts a point: x and y on the screen from -1 to 1 (y up), z its depth; false behind the camera. </summary>
    public static bool Screen(in Matrix4x4 m, Vector3 point, out Vector3 at)
    {
        var c = Vector4.Transform(new Vector4(point, 1f), m);
        at = default;
        if (!(c.W > 1e-6f))
            return false;

        at = new Vector3(c.X, c.Y, c.Z) / c.W;
        return float.IsFinite(at.X) && float.IsFinite(at.Y) && float.IsFinite(at.Z);
    }

    /// <summary> The point every line of sight starts from: where x, y and w of the clip position are all zero. </summary>
    public static bool Centre(in Matrix4x4 m, out Vector3 eye)
    {
        var r1 = new Vector3(m.M11, m.M21, m.M31);
        var r2 = new Vector3(m.M12, m.M22, m.M32);
        var r3 = new Vector3(m.M14, m.M24, m.M34);
        var (b1, b2, b3) = (-m.M41, -m.M42, -m.M44);
        var c23 = Vector3.Cross(r2, r3);
        var det = Vector3.Dot(r1, c23);
        eye = default;
        if (MathF.Abs(det) < 1e-12f)
            return false;

        eye = (b1 * c23 + b2 * Vector3.Cross(r3, r1) + b3 * Vector3.Cross(r1, r2)) / det;
        return float.IsFinite(eye.X) && float.IsFinite(eye.Y) && float.IsFinite(eye.Z);
    }

    /// <summary> The point a matrix shows at a spot on the screen and a depth there. </summary>
    private static bool Back(in Matrix4x4 inverse, float x, float y, float z, out Vector3 point)
    {
        var w = Vector4.Transform(new Vector4(x, y, z, 1f), inverse);
        point = default;
        if (MathF.Abs(w.W) < 1e-12f)
            return false;

        point = new Vector3(w.X, w.Y, w.Z) / w.W;
        return float.IsFinite(point.X) && float.IsFinite(point.Y) && float.IsFinite(point.Z);
    }

    /// <summary> The whole camera from one matrix: where it is, which way it looks, which ways are right and up on the screen, how far in front a pixel is a pixel. </summary>
    public static bool From(in Matrix4x4 viewProj, out FluidCameraView view)
    {
        view = default;
        if (!Matrix4x4.Invert(viewProj, out var inverse) || !Centre(viewProj, out var eye))
            return false;

        // The middle of the screen, a little way in: in front of the camera whichever way the depth goes.
        if (!Back(inverse, 0f, 0f, 0.5f, out var ahead) || !Back(inverse, 0.25f, 0f, 0.5f, out var aside) || !Back(inverse, 0f, 0.25f, 0.5f, out var above))
            return false;

        var forward = ahead - eye;
        var right = aside - ahead;
        var up = above - ahead;
        if (forward.LengthSquared() < 1e-12f || right.LengthSquared() < 1e-12f || up.LengthSquared() < 1e-12f)
            return false;

        (forward, right, up) = (Vector3.Normalize(forward), Vector3.Normalize(right), Vector3.Normalize(up));
        if (!Screen(viewProj, eye + forward, out var one) || !Screen(viewProj, eye + forward + up, out var oneUp))
            return false;

        // Depth: reversed when nearer things are deeper; sane when what is in front stays between 0 and 1 and changes with distance.
        var sane = Screen(viewProj, eye + forward * 1f, out var near) & Screen(viewProj, eye + forward * 60f, out var far);
        var reversed = sane && near.Z > far.Z;
        sane = sane && MathF.Abs(near.Z - far.Z) > 1e-5f && near.Z is > -1e-4f and < 1.0001f && far.Z is > -1e-4f and < 1.0001f;

        var focal = oneUp.Y - one.Y;
        if (!(focal > 1e-4f) || !float.IsFinite(focal))
            return false;

        view = new FluidCameraView(viewProj, inverse, eye, forward, right, up, focal, reversed, sane);
        return true;
    }

    /// <summary> How far apart a matrix that matched before may put points and still be kept: it may lead or lag the other by a frame while the camera turns, but a wrong one is far further off. </summary>
    public const float KeptWithin = 0.25f;

    /// <summary> True when two matrices put every point at the same spot on the screen, within <paramref name="within"/> (2 is the width of the screen). </summary>
    public static bool SameOnScreen(in Matrix4x4 a, in Matrix4x4 b, ReadOnlySpan<Vector3> points, float within = SameWithin)
    {
        var any = false;
        foreach (var point in points)
        {
            var inA = Screen(a, point, out var pa);
            var inB = Screen(b, point, out var pb);
            if (inA != inB)
                return false;
            if (!inA)
                continue;

            any = true;
            if (MathF.Abs(pa.X - pb.X) > within || MathF.Abs(pa.Y - pb.Y) > within)
                return false;
        }

        return any;
    }

    /// <summary>
    /// Of the candidates, the first that puts the points where the known matrix does (what is seen to be right on screen) and has a depth that makes sense;
    /// else the known one itself. -1 when not even that gives a camera.
    /// </summary>
    public static int Choose(ReadOnlySpan<Matrix4x4> candidates, in Matrix4x4 known, ReadOnlySpan<Vector3> points, out FluidCameraView view, int kept = -1)
    {
        // The one that matched before stays while it is near enough: choosing afresh each frame would switch between two that lead and lag each
        // other while the camera moves, and drops would flicker between their depths.
        if (kept >= 0 && kept < candidates.Length && SameOnScreen(candidates[kept], known, points, KeptWithin) && From(candidates[kept], out view) && view.DepthSane)
            return kept;

        for (var i = 0; i < candidates.Length; i++)
        {
            if (SameOnScreen(candidates[i], known, points) && From(candidates[i], out view) && view.DepthSane)
                return i;
        }

        return From(known, out view) ? candidates.Length : -1;
    }

    /// <summary> Points to compare matrices by: in front of the camera, near and far, to the sides, and where the liquid is. </summary>
    public static int TestPoints(in FluidCameraView camera, ReadOnlySpan<Vector3> extra, Span<Vector3> into)
    {
        var (e, f, r, u) = (camera.Eye, camera.Forward, camera.Right, camera.Up);
        var count = 0;
        into[count++] = e + f * 2f;
        into[count++] = e + f * 5f + r * 1.2f + u * 0.6f;
        into[count++] = e + f * 14f - r * 4f - u * 1.5f;
        foreach (var point in extra)
        {
            if (count >= into.Length)
                break;
            if (Vector3.Dot(point - e, f) > 0.05f)
                into[count++] = point;
        }

        return count;
    }
}
