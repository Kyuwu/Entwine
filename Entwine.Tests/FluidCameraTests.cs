using System;
using System.Numerics;
using Entwine.Fluid;

namespace Entwine.Tests;

/// <summary> The liquid drawer's camera: everything worked out from one world-to-screen matrix, and the choice of the game's matrix that matches the screen. </summary>
internal static class FluidCameraTests
{
    private static readonly Vector3 Eye = new(12.5f, 3.2f, -40f);
    private static readonly Vector3 LooksAt = new(10f, 1.4f, -44f);

    private static Matrix4x4 Reversed(float fov = 0.9f, float aspect = 16f / 9f, float near = 0.1f)
    {
        var f = 1f / MathF.Tan(fov / 2f);
        return new Matrix4x4(f / aspect, 0, 0, 0, 0, f, 0, 0, 0, 0, 0, -1, 0, 0, near, 0);
    }

    private static bool Near(Vector3 a, Vector3 b, float within = 1e-3f) => Vector3.Distance(a, b) < within;

    public static void Run(T t)
    {
        var view = Matrix4x4.CreateLookAt(Eye, LooksAt, Vector3.UnitY);
        var reversed = view * Reversed();
        var forward = Vector3.Normalize(LooksAt - Eye);

        t.Check("liquid camera: from a reversed, endless camera the eye, the way it looks and its depth come out",
            FluidCamera.From(reversed, out var camera) && Near(camera.Eye, Eye) && Near(camera.Forward, forward) && camera.Reversed && camera.DepthSane);
        t.Check("liquid camera: right and up are the screen's right and up",
            FluidCamera.Screen(reversed, Eye + forward * 4f + camera.Right, out var right) && right.X > 0.1f && MathF.Abs(right.Y) < 1e-3f
            && FluidCamera.Screen(reversed, Eye + forward * 4f + camera.Up, out var up) && up.Y > 0.1f && MathF.Abs(up.X) < 1e-3f);
        t.Check($"liquid camera: how far a pixel is a pixel matches the field of view ({camera.Focal:F4})", MathF.Abs(camera.Focal - 1f / MathF.Tan(0.45f)) < 1e-3f);

        var standard = view * Matrix4x4.CreatePerspectiveFieldOfView(0.9f, 16f / 9f, 0.1f, 500f);
        t.Check("liquid camera: a standard depth is told apart from a reversed one",
            FluidCamera.From(standard, out var flat) && Near(flat.Eye, Eye) && !flat.Reversed && flat.DepthSane);

        // The game may keep a view with an empty last column: as it is, the matrix cannot be undone; made a pure move and turn, it is the right one.
        var stored = view;
        (stored.M14, stored.M24, stored.M34, stored.M44) = (0f, 0f, 0f, 0f);
        t.Check("liquid camera: a view kept with an empty last column gives a matrix that cannot be undone", !FluidCamera.From(stored * Reversed(), out _));
        t.Check("liquid camera: made a pure move and turn, it is the camera again", FluidCamera.From(FluidCamera.Affine(stored) * Reversed(), out var fixedUp) && Near(fixedUp.Eye, Eye));

        // What is right on screen is known; of the game's own matrices the one that agrees with it is taken, for its depth.
        Span<Vector3> points = stackalloc Vector3[6];
        var count = FluidCamera.TestPoints(camera, [Eye + forward * 3f, Eye - forward * 3f], points);
        t.Check($"liquid camera: points to compare by lie in front of the camera only ({count})", count == 4);

        var origin = new Vector3(8f, 0f, -40f);
        var fromOrigin = Matrix4x4.CreateLookAt(Eye - origin, LooksAt - origin, Vector3.UnitY);
        var shifted = Matrix4x4.CreateLookAt(Eye + new Vector3(0.3f, 0f, 0f), LooksAt, Vector3.UnitY);
        Matrix4x4[] candidates = [shifted * Reversed(), fromOrigin * Reversed(), Matrix4x4.CreateTranslation(-origin) * fromOrigin * Reversed()];
        t.Check("liquid camera: a view relative to the camera's origin is found when the origin is taken off first",
            FluidCamera.Choose(candidates, reversed, points[..count], out var chosen) == 2 && Near(chosen.Eye, Eye));
        t.Check("liquid camera: when none of the game's own agree, what is right on screen is used",
            FluidCamera.Choose(candidates[..2], reversed, points[..count], out var known) == 2 && Near(known.Eye, Eye) && known.Reversed);
        t.Check("liquid camera: a candidate whose depth makes no sense is passed over",
            FluidCamera.Choose([view * new Matrix4x4(Reversed().M11, 0, 0, 0, 0, Reversed().M22, 0, 0, 0, 0, 0, -1, 0, 0, 0, 0)], reversed, points[..count], out _) == 1);
        t.Check("liquid camera: with no camera at all there is none", FluidCamera.Choose(candidates, default, points[..count], out _) == -1);

        // The one that matched before is kept while it leads or lags by a little (a camera turning between two frames), and dropped when it is far off.
        var lagging = Matrix4x4.CreateLookAt(Eye, LooksAt + new Vector3(0.08f, 0f, 0f), Vector3.UnitY) * Reversed();
        Matrix4x4[] turning = [lagging, shifted * Reversed()];
        t.Check("liquid camera: what matched before is kept while it is a frame behind",
            FluidCamera.Choose(turning, reversed, points[..count], out _, kept: 0) == 0 && FluidCamera.Choose(turning, reversed, points[..count], out _) == 2);
        var wrong = Matrix4x4.CreateLookAt(Eye, Eye - forward, Vector3.UnitY) * Reversed();
        t.Check("liquid camera: what matched before is dropped once it is far off", FluidCamera.Choose([wrong], reversed, points[..count], out _, kept: 0) == 1);

        var nudged = Matrix4x4.CreateLookAt(Eye, LooksAt + new Vector3(0.0005f, 0f, 0f), Vector3.UnitY) * Reversed();
        var off = Matrix4x4.CreateLookAt(Eye, LooksAt + new Vector3(0.05f, 0f, 0f), Vector3.UnitY) * Reversed();
        t.Check("liquid camera: a hair's difference is the same on screen, a few pixels are not",
            FluidCamera.SameOnScreen(nudged, reversed, points[..count]) && !FluidCamera.SameOnScreen(off, reversed, points[..count]));
    }
}
