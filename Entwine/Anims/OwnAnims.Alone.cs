using System;
using System.Numerics;

namespace Entwine.Anims;

/// <summary> And those for one. </summary>
internal static partial class OwnAnims
{
    public static readonly Alone[] Singles =
    [
        new("Shuffle", AnimFolder.Dances, 1.2f, t =>
        {
            var s = Wave(t, 1.2f);
            var p = Stand(V(0.06f * s, 0f, 0f), 0f, 0.12f);
            (p.Hips.Y, p.Tilt, p.Lean, p.Look) = (0.91f + 0.02f * MathF.Abs(s), 9f * s, 6f, -12f * s);
            (p.FootL.Y, p.FootR.Y) = (0.06f + 0.10f * MathF.Max(-s, 0f), 0.06f + 0.10f * MathF.Max(s, 0f));
            p.HandL = p.Hips + V(0.28f, 0.26f + 0.16f * s, 0.24f);
            p.HandR = p.Hips + V(-0.28f, 0.26f - 0.16f * s, 0.24f);
            return p;
        }),
        new("Twirl", AnimFolder.Dances, 1.8f, t =>
        {
            var turn = 360f * t / 1.8f;
            var q = Turn(turn, 0f, 0f);
            Vector3 O(float x, float y, float z) => Vector3.Transform(V(x, y, z), q);
            var p = Stand(default, turn, 0.05f);
            (p.FootR, p.KneeR) = (O(-0.04f, 0.42f, 0.02f), O(-1f, 0.1f, 0.6f));
            (p.HandL, p.HandR) = (O(0.10f, 1.94f, 0.08f), O(-0.10f, 1.94f, 0.08f));
            (p.ElbowL, p.ElbowR, p.Nod) = (O(1f, 0f, 0f), O(-1f, 0f, 0f), -8f);
            return p;
        }),
        new("Clap along", AnimFolder.Dances, 0.9f, t =>
        {
            var s = Wave(t, 0.9f);
            var p = Stand(default, 0f, 0.15f);
            (p.Hips.Y, p.Tilt, p.Nod) = (0.90f + 0.03f * s, 4f * Wave(t, 0.9f, 0.25f), 4f + 6f * s);
            var wide = 0.03f + 0.15f * (0.5f + 0.5f * s);
            (p.HandL, p.HandR) = (p.Hips + V(wide, 0.36f, 0.34f), p.Hips + V(-wide, 0.36f, 0.34f));
            return p;
        }),
        new("Hands in the air", AnimFolder.Dances, 1.6f, t =>
        {
            var s = Wave(t, 1.6f);
            var p = Stand(V(-0.04f * s, 0f, 0f), 0f, 0.14f);
            (p.Tilt, p.Hips.Y, p.Nod) = (7f * s, 0.93f, -10f);
            (p.HandL, p.HandR) = (V(0.30f + 0.18f * s, 1.92f, 0.06f), V(-0.30f + 0.18f * s, 1.92f, 0.06f));
            return p;
        }),
        new("Robot", AnimFolder.Dances, 2.4f, t =>
        {
            var s = Math.Clamp(3f * Wave(t, 2.4f), -1f, 1f);
            var p = Stand(default, 14f * s, 0.12f);
            p.Look = 20f * s;
            (p.HandL, p.HandR) = (p.Hips + V(0.34f, 0.34f + 0.26f * s, 0.20f), p.Hips + V(-0.34f, 0.34f - 0.26f * s, 0.20f));
            (p.ElbowL, p.ElbowR) = (V(1f, 0f, -0.2f), V(-1f, 0f, -0.2f));
            return p;
        }),
        new("Slow sway", AnimFolder.Dances, 5f, t =>
        {
            var s = Wave(t, 5f);
            var p = Stand(V(0.02f * s, 0f, 0f), 0f, 0.09f);
            (p.Tilt, p.Nod) = (4f * s, 10f);
            (p.HandL, p.HandR) = (p.Hips + V(-0.12f, 0.42f, 0.14f), p.Hips + V(0.12f, 0.36f, 0.16f));
            return p;
        }),
        new("Arabesque", AnimFolder.Dances, 4.5f, t =>
        {
            var s = Wave(t, 4.5f);
            var p = new FigurePose { Hips = V(0f, 0.95f, 0f), Yaw = 90f, Lean = 34f + 2f * s, Nod = -30f, FootL = V(0f, 0.06f, 0f), FootR = V(-0.86f, 1.02f + 0.02f * s, -0.04f) };
            (p.HandL, p.HandR) = (V(0.86f, 1.42f + 0.02f * s, 0.12f), V(0.02f, 1.36f, -0.60f));
            return p;
        }),
        new("High kicks", AnimFolder.Dances, 1.3f, t =>
        {
            var s = Wave(t, 1.3f);
            var (left, right) = (MathF.Max(s, 0f), MathF.Max(-s, 0f));
            var p = Stand(default, 0f, 0.10f);
            (p.Lean, p.Hips.Y) = (-8f, 0.94f);
            p.FootL = V(0.12f, 0.06f + 0.86f * left, 0.74f * left);
            p.FootR = V(-0.12f, 0.06f + 0.86f * right, 0.74f * right);
            (p.HandL, p.HandR) = (p.Hips + V(0.22f, 0.02f, 0.02f), p.Hips + V(-0.22f, 0.02f, 0.02f));
            (p.ElbowL, p.ElbowR) = (V(1f, 0f, -0.4f), V(-1f, 0f, -0.4f));
            return p;
        }),
        new("Sit and read", AnimFolder.Solo, 4f, t =>
        {
            var s = Wave(t, 4f);
            var p = Sit(default, 0f, 0.02f, 0.40f);
            (p.KneeL, p.KneeR, p.Lean, p.Nod) = (Vector3.UnitY, Vector3.UnitY, -8f, 24f + 2f * s);
            (p.HandL, p.HandR) = (V(0.10f, 0.56f, 0.34f), V(-0.10f, 0.56f, 0.34f));
            return p;
        }),
        new("Nothing to do", AnimFolder.Solo, 4.5f, t =>
        {
            var p = OnBack(default);
            (p.HandL, p.HandR) = (V(-0.62f, 0.10f, -0.20f), V(-0.62f, 0.10f, 0.20f));
            p.FootR = V(0.56f, 0.44f + 0.01f * Wave(t, 4.5f), 0.02f);
            return p;
        }),
        new("Arms crossed", AnimFolder.Solo, 4f, t =>
        {
            var s = Wave(t, 4f);
            var p = Stand(default, 0f, 0.12f);
            (p.Tilt, p.Look) = (2f + s, 6f * s);
            (p.HandL, p.HandR) = (p.Hips + V(-0.14f, 0.28f, 0.15f), p.Hips + V(0.14f, 0.24f, 0.17f));
            return p;
        }),
        new("Quiet mind", AnimFolder.Solo, 5f, t =>
        {
            var p = Sit(default, 0f, 0.04f, 0.16f);
            (p.FootL, p.FootR) = (V(-0.16f, 0.07f, 0.26f), V(0.16f, 0.07f, 0.24f));
            (p.KneeL, p.KneeR, p.Nod) = (V(1f, 0.25f, 0.4f), V(-1f, 0.25f, 0.4f), 6f + Wave(t, 5f));
            (p.HandL, p.HandR) = (V(0.38f, 0.20f, 0.26f), V(-0.38f, 0.20f, 0.26f));
            return p;
        }),
        new("Big stretch", AnimFolder.Solo, 3.4f, t =>
        {
            var s = 0.5f + 0.5f * Wave(t, 3.4f);
            var p = Stand(default, 0f, 0.10f);
            (p.Tilt, p.Nod) = (14f * s, -12f);
            (p.HandL, p.HandR) = (V(0.10f + 0.36f * s, 1.98f - 0.05f * s, 0f), V(-0.02f + 0.36f * s, 1.98f - 0.02f * s, 0f));
            return p;
        }),
        new("Push-ups", AnimFolder.Solo, 1.4f, t =>
        {
            var up = 0.5f + 0.5f * Wave(t, 1.4f);
            var p = new FigurePose { Hips = V(-0.10f, 0.24f + 0.16f * up, 0f), Yaw = 90f, Lean = 84f - 14f * up, Nod = -20f, FootL = V(-0.94f, 0.10f, -0.08f), FootR = V(-0.94f, 0.10f, 0.08f) };
            (p.HandL, p.HandR, p.ElbowL, p.ElbowR) = (V(0.36f, 0.04f, -0.24f), V(0.36f, 0.04f, 0.24f), V(-0.6f, 0.4f, -1f), V(-0.6f, 0.4f, 1f));
            return p;
        }),
        new("Say cheese", AnimFolder.Solo, 3f, t =>
        {
            var s = Wave(t, 3f);
            var p = Stand(default, 0f, 0.08f);
            (p.Tilt, p.Hips, p.Look, p.Nod) = (-8f + s, p.Hips + V(0.05f, 0f, 0f), -8f, 4f);
            (p.HandL, p.ElbowL) = (p.Hips + V(0.20f, 0.02f, 0.02f), V(1f, 0f, -0.3f));
            (p.HandR, p.ElbowR) = (p.Hips + V(-0.26f, 0.74f + 0.01f * s, 0.18f), V(-1f, -0.8f, 0f));
            return p;
        }),
        new("Waiting for you", AnimFolder.Solo, 3.6f, t =>
        {
            var s = Wave(t, 3.6f);
            var p = Sit(default, 0f, 0.44f, 0.44f);
            (p.Lean, p.Nod, p.Look) = (16f, 10f, 14f * s);
            (p.HandL, p.HandR) = (V(0.05f, 0.86f, 0.42f), V(-0.12f, 0.60f, 0.40f));
            return p;
        }, AnimPlace.Chair),
        new("Star jumps", AnimFolder.Solo, 0.9f, t =>
        {
            var up = 0.5f + 0.5f * Wave(t, 0.9f);
            var p = Stand(V(0f, 0.14f * up, 0f), 0f, 0.07f + 0.24f * up);
            (p.HandL, p.HandR) = (p.Hips + V(0.30f + 0.26f * up, -0.06f + 0.92f * up, 0.02f), p.Hips + V(-0.30f - 0.26f * up, -0.06f + 0.92f * up, 0.02f));
            return p;
        }),
        new("Middle finger", AnimFolder.Solo, 4.9f, MiddleFinger, Adult: true),
    ];
}
