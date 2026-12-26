using System;
using System.Numerics;

namespace Entwine.Anims;

/// <summary> Those for two. </summary>
internal static partial class OwnAnims
{
    public static readonly Made[] All =
    [
        new("Slow dance", 2.4f, t =>
        {
            var s = Wave(t, 2.4f);
            var a = Stand(V(0.07f * s, 0f, -0.17f), 0f);
            var b = Stand(V(0.07f * s, 0f, 0.17f), 180f);
            (a.Tilt, b.Tilt) = (7f * s, -7f * s);
            a.HandL = b.Hips + V(0.17f, 0.12f, 0.08f);
            a.HandR = b.Hips + V(-0.17f, 0.12f, 0.08f);
            b.HandL = a.Hips + V(-0.13f, 0.50f, -0.08f);
            b.HandR = a.Hips + V(0.13f, 0.50f, -0.08f);
            (a.FootL.Y, b.FootR.Y) = (0.06f + 0.04f * MathF.Max(s, 0f), 0.06f + 0.04f * MathF.Max(s, 0f));
            (a.FootR.Y, b.FootL.Y) = (0.06f + 0.04f * MathF.Max(-s, 0f), 0.06f + 0.04f * MathF.Max(-s, 0f));
            (a.Nod, b.Nod, b.Look) = (8f, 14f, 24f);
            return (a, b);
        }),
        new("Long hug", 5.6f, t =>
        {
            var s = Wave(t, 5.6f);
            var a = Stand(V(0f, 0f, -0.14f), 0f);
            var b = Stand(V(0f, 0f, 0.14f), 180f);
            (a.Lean, b.Lean, a.Tilt, b.Tilt) = (6f + s, 5f + s, 4f * s, -4f * s);
            a.HandL = b.Hips + V(0.05f, 0.34f, 0.14f);
            a.HandR = b.Hips + V(-0.08f, 0.24f, 0.14f);
            b.HandL = a.Hips + V(-0.06f, 0.44f, -0.14f);
            b.HandR = a.Hips + V(0.09f, 0.34f, -0.14f);
            (a.Look, b.Look, a.Nod, b.Nod) = (-22f, -22f, 14f, 14f);
            return (a, b);
        }),
        new("Lap pillow", 3.2f, t =>
        {
            var s = Wave(t, 3.2f);
            var a = Sit(V(-0.28f, 0f, 0f), 0f, 0.02f, 0.72f);
            a.Nod = 30f;
            a.HandL = V(-0.04f + 0.07f * s, 0.40f, 0.26f);
            a.HandR = V(-0.50f, 0.05f, -0.26f);
            a.KneeL = a.KneeR = Vector3.UnitY;
            var b = new FigurePose { Hips = V(0.56f, 0.10f, 0.30f), Yaw = 90f, Lean = -76f, Nod = 16f, HandL = V(0.40f, 0.26f, 0.20f), HandR = V(0.38f, 0.26f, 0.32f),
                FootL = V(1.08f, 0.06f, 0.18f), FootR = V(1.30f, 0.06f, 0.36f), KneeL = Vector3.UnitY, KneeR = Vector3.UnitY };
            return (a, b);
        }),
        new("Piggyback", 1.1f, t =>
        {
            var s = Wave(t, 1.1f);
            var a = Stand(V(0f, 0f, 0.02f), 60f);
            var q = Turn(60f, 0f, 0f);
            Vector3 O(float x, float y, float z) => Vector3.Transform(V(x, y, z), q);
            a.Hips.Y = 0.90f + 0.015f * MathF.Abs(s);
            a.Lean = 20f;
            a.FootL = O(0.09f, 0.06f + 0.10f * MathF.Max(s, 0f), 0.20f * s);
            a.FootR = O(-0.09f, 0.06f + 0.10f * MathF.Max(-s, 0f), -0.20f * s);
            var b = new FigurePose { Hips = a.Hips + O(0f, 0.12f, -0.21f), Yaw = 60f, Lean = 24f, Nod = -12f, Look = 14f };
            b.HandL = a.Hips + O(0.07f, 0.36f, 0.32f);
            b.HandR = a.Hips + O(-0.07f, 0.36f, 0.32f);
            b.FootL = a.Hips + O(0.23f, -0.22f, 0.26f);
            b.FootR = a.Hips + O(-0.23f, -0.22f, 0.26f);
            a.HandL = a.Hips + O(0.23f, 0.02f, 0.10f);
            a.HandR = a.Hips + O(-0.23f, 0.02f, 0.10f);
            return (a, b);
        }),
        new("Couch cuddle", 3.4f, t =>
        {
            var s = Wave(t, 3.4f);
            var a = Sit(V(-0.20f, 0f, 0f), 0f, 0.40f, 0.46f);
            var b = Sit(V(0.18f, 0f, 0f), 0f, 0.40f, 0.46f);
            (a.Lean, b.Lean, b.Tilt, a.Tilt) = (-10f, -6f + 3f * s, -15f + 3f * s, 3f);
            b.Nod = 14f;
            b.Look = 12f;
            a.HandL = V(0.36f, 0.86f, -0.02f);
            b.HandR = V(-0.12f, 0.74f + 0.01f * s, 0.17f);
            b.FootL = V(0.50f, 0.42f, 0.28f);
            b.FootR = V(0.30f, 0.42f, 0.36f);
            return (a, b);
        }),
        new("Princess carry", 2.6f, t =>
        {
            var s = Wave(t, 2.6f);
            var a = Stand(V(0f, 0f, 0f), 0f);
            a.Lean = -6f;
            var b = new FigurePose { Hips = V(0.06f, 1.02f + 0.01f * s, 0.32f), Yaw = 90f, Lean = -52f, Tilt = 6f, Nod = 24f };
            b.HandL = V(-0.02f, 1.42f, -0.06f);
            b.HandR = V(0.02f, 1.18f, 0.36f);
            b.FootL = V(0.66f, 0.86f + 0.08f * s, 0.30f);
            b.FootR = V(0.64f, 0.82f - 0.08f * s, 0.42f);
            b.KneeL = b.KneeR = Vector3.UnitY;
            a.HandR = V(-0.20f, 1.20f, 0.40f);
            a.HandL = V(0.36f, 1.04f, 0.40f);
            a.Nod = 14f;
            return (a, b);
        }),
        new("Hand in hand", 1.2f, t =>
        {
            var s = Wave(t, 1.2f);
            var a = Stand(V(-0.24f, 0f, 0f), 25f);
            var b = Stand(V(0.24f, 0f, 0f), 25f);
            foreach (var side in new[] { 1f, -1f })
            {
                var step = V(0.42f, 0f, 0.90f) * (0.22f * s * side);
                var up = 0.06f + 0.09f * MathF.Max(s * side, 0f);
                if (side > 0f)
                    (a.FootL, b.FootL) = (a.FootL + step with { Y = up - 0.06f }, b.FootL + step with { Y = up - 0.06f });
                else
                    (a.FootR, b.FootR) = (a.FootR + step with { Y = up - 0.06f }, b.FootR + step with { Y = up - 0.06f });
            }

            a.HandL = b.HandR = V(0.02f, 0.80f, 0.06f + 0.06f * s);
            (a.Look, b.Look) = (18f, -18f);
            return (a, b);
        }),
        new("Head pats", 0.9f, t =>
        {
            var s = Wave(t, 0.9f);
            var a = Stand(V(-0.30f, 0f, 0f), 90f);
            var b = Sit(V(0.22f, 0f, 0f), -90f, 0.02f, 0.30f);
            b.KneeL = V(0f, 1f, 0.6f);
            b.KneeR = V(0f, 1f, -0.6f);
            b.Nod = -8f + 5f * s;
            a.Lean = 24f;
            a.Nod = 18f;
            a.HandR = V(0.20f, 0.84f + 0.02f * s, 0.05f * s);
            return (a, b);
        }),
        new("Back to back", 3.6f, t =>
        {
            var s = Wave(t, 3.6f);
            var a = Sit(V(-0.15f, 0f, 0f), -90f, 0.02f, 0.46f);
            var b = Sit(V(0.15f, 0f, 0f), 90f, 0.02f, 0.70f);
            (a.Lean, b.Lean) = (-4f + 3f * s, -4f - 3f * s);
            (a.Nod, b.Nod) = (-10f, 12f);
            a.KneeL = a.KneeR = b.KneeL = b.KneeR = Vector3.UnitY;
            return (a, b);
        }),
        new("Waltz", 4f, t =>
        {
            var turn = 30f + t / 4f * 360f;
            var q = Turn(turn, 0f, 0f);
            Vector3 O(float x, float y, float z) => Vector3.Transform(V(x, y, z), q);
            var s = Wave(t, 4f / 3f);
            var a = Stand(O(0f, 0f, -0.20f), turn);
            var b = Stand(O(0f, 0f, 0.20f), turn + 180f);
            a.HandR = O(-0.13f, 1.14f, 0.30f);
            b.HandL = O(-0.16f, 1.34f, -0.20f);
            a.HandL = b.HandR = O(0.52f, 1.30f, 0f);
            a.FootL += O(0f, 0f, 0.12f * s);
            b.FootR += O(0f, 0f, 0.12f * s);
            (b.Lean, b.Nod, b.Look) = (-8f, -6f, -20f);
            return (a, b);
        }),
        new("Good morning", 3.8f, t =>
        {
            var s = Wave(t, 3.8f);
            var a = new FigurePose { Hips = V(0.10f, 0.11f, -0.16f), Yaw = 90f, Lean = -88f, Nod = 8f, HandL = V(-0.42f, 0.16f, 0.18f), HandR = V(-0.02f, 0.10f, -0.34f), FootL = V(0.94f, 0.07f, -0.08f), FootR = V(0.92f, 0.07f, -0.30f), KneeL = Vector3.UnitY, KneeR = Vector3.UnitY };
            var b = new FigurePose { Hips = V(0.14f, 0.14f + 0.006f * s, 0.20f), Yaw = 90f, Lean = -88f, Tilt = 18f, Nod = 12f, Look = 30f, HandR = V(-0.20f, 0.28f + 0.01f * s, -0.12f), HandL = V(0.10f, 0.10f, 0.42f), FootL = V(0.94f, 0.07f, 0.34f), FootR = V(0.80f, 0.20f, 0.02f), KneeR = V(0f, 1f, -0.4f), KneeL = Vector3.UnitY };
            return (a, b);
        }),
        new("Forehead kiss", 3f, t =>
        {
            var s = Wave(t, 3f);
            var a = Stand(V(0f, 0.04f, -0.17f), 0f);
            var b = Stand(V(0f, -0.03f, 0.15f), 180f);
            (a.Lean, a.Nod) = (5f + 1.5f * s, 16f);
            (b.Lean, b.Nod) = (3f, -4f);
            a.HandL = V(0.10f, 1.42f, 0.10f);
            a.HandR = V(-0.10f, 1.42f, 0.10f);
            b.HandL = a.Hips + V(-0.15f, 0.18f, 0.10f);
            b.HandR = a.Hips + V(0.15f, 0.18f, 0.10f);
            return (a, b);
        }),
    ];
}
