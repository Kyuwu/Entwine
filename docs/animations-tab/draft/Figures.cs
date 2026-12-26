using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Entwine.Preview;

/// <summary> How one figure stands at one moment: its hips, the way its trunk goes, and where its hands and feet are, all in metres round the middle of the pair. </summary>
internal struct FigurePose
{
    public Vector3 Hips;
    /// <summary> Degrees: which way it faces (0 is +Z), how far it leans forward (90 is face down, -90 on its back) and to its left. </summary>
    public float Yaw, Lean, Tilt;
    /// <summary> Degrees the head goes on forward and to its left from the trunk. </summary>
    public float Nod, Look;
    public Vector3 HandL, HandR, FootL, FootR;
    /// <summary> Which way the elbows and knees point; zero for the usual way. </summary>
    public Vector3 ElbowL, ElbowR, KneeL, KneeR;
}

/// <summary> Pairs of figures of solid eight-sided bones for the drafts' previews, as the website's. Made-up everyday poses that loop once a second or two. </summary>
internal static class Figures
{
    public delegate (FigurePose A, FigurePose B) Pair(float t);

    /// <summary> One preview: its name, the pair at a moment (seconds), how high its middle is, how wide a view it wants in metres, and from where it is seen. </summary>
    public sealed record Preview(string Name, Pair At, float Middle = 0.85f, float Wide = 2.0f, float Round = 0.55f, float High = 0.14f);

    private const float Thigh = 0.44f, Shin = 0.44f, Upper = 0.28f, Lower = 0.26f;

    private static float Wave(float t, float seconds, float shift = 0f) => MathF.Sin(MathF.Tau * (t / seconds + shift));

    private static Quaternion Turn(float yaw, float lean, float tilt)
        => Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw * MathF.PI / 180f) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, lean * MathF.PI / 180f) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -tilt * MathF.PI / 180f);

    private static Vector3 V(float x, float y, float z) => new(x, y, z);

    /// <summary> Somebody standing at a place, arms down: what the others start from. </summary>
    public static FigurePose Stand(Vector3 at, float yaw, float apart = 0.10f)
    {
        var q = Turn(yaw, 0f, 0f);
        return new FigurePose
        {
            Hips = at + V(0f, 0.955f, 0f), Yaw = yaw,
            HandL = at + Vector3.Transform(V(0.27f, 0.82f, 0.05f), q), HandR = at + Vector3.Transform(V(-0.27f, 0.82f, 0.05f), q),
            FootL = at + Vector3.Transform(V(apart, 0.06f, 0f), q), FootR = at + Vector3.Transform(V(-apart, 0.06f, 0f), q),
        };
    }

    /// <summary> Somebody sitting on the floor or a seat of this height, legs forward. </summary>
    public static FigurePose Sit(Vector3 at, float yaw, float height, float reach = 0.62f)
    {
        var q = Turn(yaw, 0f, 0f);
        return new FigurePose
        {
            Hips = at + V(0f, height + 0.09f, 0f), Yaw = yaw,
            HandL = at + Vector3.Transform(V(0.17f, height + 0.17f, 0.30f), q), HandR = at + Vector3.Transform(V(-0.17f, height + 0.17f, 0.30f), q),
            FootL = at + Vector3.Transform(V(0.11f, 0.06f, reach), q), FootR = at + Vector3.Transform(V(-0.11f, 0.06f, reach), q),
        };
    }

    public static readonly Preview[] All =
    [
        new("Slow dance", t =>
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
        }, 0.90f, 2.15f, 1.05f),
        new("Long hug", t =>
        {
            var s = Wave(t, 3f);
            var a = Stand(V(0f, 0f, -0.14f), 0f);
            var b = Stand(V(0f, 0f, 0.14f), 180f);
            (a.Lean, b.Lean, a.Tilt, b.Tilt) = (6f + s, 5f + s, 4f * s, -4f * s);
            a.HandL = b.Hips + V(0.05f, 0.34f, 0.14f);
            a.HandR = b.Hips + V(-0.08f, 0.24f, 0.14f);
            b.HandL = a.Hips + V(-0.06f, 0.44f, -0.14f);
            b.HandR = a.Hips + V(0.09f, 0.34f, -0.14f);
            (a.Look, b.Look, a.Nod, b.Nod) = (-22f, -22f, 14f, 14f);
            return (a, b);
        }, 0.90f, 2.15f, 1.25f),
        new("Lap pillow", t =>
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
        }, 0.34f, 2.2f, -0.12f, 0.24f),
        new("Piggyback", t =>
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
        }, 1.0f, 2.4f, 0.15f),
        new("Couch cuddle", t =>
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
        }, 0.66f, 1.95f, 0.45f),
        new("Princess carry", t =>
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
        }, 0.92f, 2.1f, 0.35f),
        new("Hand in hand", t =>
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
        }, 0.88f, 2.2f, 0.62f),
        new("Head pats", t =>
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
        }, 0.72f, 2.0f, 0.12f),
        new("Back to back", t =>
        {
            var s = Wave(t, 3.6f);
            var a = Sit(V(-0.13f, 0f, 0f), -90f, 0.02f, 0.46f);
            var b = Sit(V(0.13f, 0f, 0f), 90f, 0.02f, 0.70f);
            (a.Lean, b.Lean) = (-4f + 3f * s, -4f - 3f * s);
            (a.Nod, b.Nod) = (-10f, 12f);
            a.KneeL = a.KneeR = b.KneeL = b.KneeR = Vector3.UnitY;
            return (a, b);
        }, 0.42f, 2.2f, 0.15f, 0.20f),
        new("Waltz", t =>
        {
            var turn = 30f + t / 4f * 360f;
            var q = Turn(turn, 0f, 0f);
            Vector3 O(float x, float y, float z) => Vector3.Transform(V(x, y, z), q);
            var s = Wave(t, 1.33f);
            var a = Stand(O(0f, 0f, -0.20f), turn);
            var b = Stand(O(0f, 0f, 0.20f), turn + 180f);
            a.HandR = O(-0.13f, 1.14f, 0.30f);
            b.HandL = O(-0.16f, 1.34f, -0.20f);
            a.HandL = b.HandR = O(0.52f, 1.30f, 0f);
            a.FootL += O(0f, 0f, 0.12f * s);
            b.FootR += O(0f, 0f, 0.12f * s);
            (b.Lean, b.Nod, b.Look) = (-8f, -6f, -20f);
            return (a, b);
        }, 0.90f, 2.2f, 0f),
        new("Good morning", t =>
        {
            var s = Wave(t, 3.8f);
            var a = new FigurePose { Hips = V(0.10f, 0.11f, -0.16f), Yaw = 90f, Lean = -88f, Nod = 8f, HandL = V(-0.42f, 0.16f, 0.18f), HandR = V(-0.02f, 0.10f, -0.34f), FootL = V(0.94f, 0.07f, -0.08f), FootR = V(0.92f, 0.07f, -0.30f), KneeL = Vector3.UnitY, KneeR = Vector3.UnitY };
            var b = new FigurePose { Hips = V(0.14f, 0.14f + 0.006f * s, 0.20f), Yaw = 90f, Lean = -88f, Tilt = 18f, Nod = 12f, Look = 30f, HandR = V(-0.20f, 0.28f + 0.01f * s, -0.12f), HandL = V(0.10f, 0.10f, 0.42f), FootL = V(0.94f, 0.07f, 0.34f), FootR = V(0.80f, 0.20f, 0.02f), KneeR = V(0f, 1f, -0.4f), KneeL = Vector3.UnitY };
            return (a, b);
        }, 0.16f, 2.2f, 0.12f, 0.72f),
        new("Forehead kiss", t =>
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
        }, 0.92f, 2.2f, 1.3f),
    ];

    // ---- drawing ----

    private readonly record struct Side(float Depth, Vector2 A, Vector2 B, Vector2 C, uint Colour, float Ball);

    private static readonly List<Side> Sides = new();
    private static readonly List<(Vector2 A, Vector2 B, Vector2 C, Vector2 D)> Shadows = new();
    private static readonly Vector3 Sun = Vector3.Normalize(new Vector3(0.55f, 1.35f, 0.8f));

    private struct Eye
    {
        public Vector3 At, Forward, Right, Up;
        public Vector2 Middle;
        public float Focal;

        public readonly float Depth(Vector3 p) => Vector3.Dot(p - At, Forward);

        public readonly Vector2 Show(Vector3 p)
        {
            var from = p - At;
            return Middle + new Vector2(Vector3.Dot(from, Right), -Vector3.Dot(from, Up)) * (Focal / MathF.Max(Vector3.Dot(from, Forward), 0.1f));
        }
    }

    private static uint Colour(Vector3 rgb, float alpha) => ImGui.GetColorU32(new Vector4(Vector3.Clamp(rgb, Vector3.Zero, Vector3.One), alpha));

    /// <summary> Draws a pair into a box. The first figure is the user's colour, the second their partner's. <paramref name="turn"/> adds to where it is seen from, in radians. </summary>
    public static void Draw(ImDrawListPtr list, Vector2 min, Vector2 max, Preview preview, float t, Vector4 mine, Vector4 theirs, float alpha = 1f, float turn = 0f)
    {
        var size = max - min;
        var (sinY, cosY) = MathF.SinCos(preview.Round + turn);
        var (sinP, cosP) = MathF.SinCos(preview.High);
        var back = new Vector3(sinY * cosP, sinP, cosY * cosP);
        const float far = 5.2f;
        var eye = new Eye { At = new Vector3(0f, preview.Middle, 0f) + back * far, Forward = -back, Middle = (min + max) * 0.5f, Focal = MathF.Min(size.X, size.Y) * far / preview.Wide };
        eye.Right = Vector3.Normalize(Vector3.Cross(eye.Forward, Vector3.UnitY));
        eye.Up = Vector3.Cross(eye.Right, eye.Forward);

        Sides.Clear();
        Shadows.Clear();
        var (a, b) = preview.At(t);
        Body(eye, a, new Vector3(mine.X, mine.Y, mine.Z), alpha);
        Body(eye, b, new Vector3(theirs.X, theirs.Y, theirs.Z), alpha);

        list.PushClipRect(min, max, true);
        var shade = Colour(Vector3.Zero, 0.22f * alpha);
        foreach (var (p, q, r, s) in Shadows)
        {
            list.AddTriangleFilled(p, q, r, shade);
            list.AddTriangleFilled(p, r, s, shade);
        }

        Sides.Sort(static (x, y) => y.Depth.CompareTo(x.Depth));
        foreach (var side in Sides)
        {
            if (side.Ball > 0f)
                list.AddCircleFilled(side.A, side.Ball, side.Colour, 14);
            else
                list.AddTriangleFilled(side.A, side.B, side.C, side.Colour);
        }

        list.PopClipRect();
    }

    private static void Body(in Eye eye, in FigurePose pose, Vector3 colour, float alpha)
    {
        var q = Turn(pose.Yaw, pose.Lean, pose.Tilt);
        var hips = pose.Hips;
        Vector3 On(float x, float y, float z) => hips + Vector3.Transform(V(x, y, z), q);
        var waist = On(0f, 0.16f, 0.012f);
        var chest = On(0f, 0.35f, 0f);
        var neck = On(0f, 0.50f, 0f);
        var headTurn = q * Quaternion.CreateFromAxisAngle(Vector3.UnitY, pose.Look * MathF.PI / 180f) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, pose.Nod * MathF.PI / 180f);
        var skull = neck + Vector3.Transform(V(0f, 0.09f, 0.012f), headTurn);
        var top = skull + Vector3.Transform(V(0f, 0.20f, 0.01f), headTurn);

        Bone(eye, hips, waist, colour, alpha, 0.030f);
        Bone(eye, waist, chest, colour, alpha, 0.034f);
        Bone(eye, chest, neck, colour, alpha, 0.030f);
        Bone(eye, neck, skull, colour, alpha, 0.018f);
        Bone(eye, skull, top, colour, alpha, 0.066f, 0.45f);

        var forward = Vector3.Transform(Vector3.UnitZ, q);
        var left = Vector3.Transform(Vector3.UnitX, q);
        foreach (var side in new[] { 1f, -1f })
        {
            var shoulder = On(0.165f * side, 0.455f, 0f);
            Bone(eye, neck, shoulder, colour, alpha, 0.018f);
            var hand = side > 0f ? pose.HandL : pose.HandR;
            var hint = side > 0f ? pose.ElbowL : pose.ElbowR;
            var elbow = Bend(shoulder, ref hand, Upper, Lower, hint != Vector3.Zero ? hint : left * (side * 0.7f) - forward * 0.6f - Vector3.UnitY * 0.5f);
            Bone(eye, shoulder, elbow, colour, alpha, 0.026f);
            Bone(eye, elbow, hand, colour, alpha, 0.022f);
            Bone(eye, hand, hand + Vector3.Normalize(hand - elbow) * 0.11f, colour, alpha, 0.018f);

            var hip = On(0.09f * side, -0.02f, 0f);
            Bone(eye, hips, hip, colour, alpha, 0.020f);
            var foot = side > 0f ? pose.FootL : pose.FootR;
            var knees = side > 0f ? pose.KneeL : pose.KneeR;
            var knee = Bend(hip, ref foot, Thigh, Shin, knees != Vector3.Zero ? knees : forward + left * (side * 0.12f));
            Bone(eye, hip, knee, colour, alpha, 0.036f);
            Bone(eye, knee, foot, colour, alpha, 0.029f);
            var toe = Vector3.Transform(Vector3.UnitZ, Turn(pose.Yaw, 0f, 0f));
            if (MathF.Abs(pose.Lean) > 60f)
                toe = Vector3.Normalize(Vector3.UnitY + (foot - knee) * 0.6f);
            Bone(eye, foot, foot + toe * 0.15f - Vector3.UnitY * (MathF.Abs(pose.Lean) > 60f ? 0f : 0.03f), colour, alpha, 0.020f);
        }
    }

    /// <summary> Where the joint between two bones goes, bent towards a side; an end out of reach comes nearer. </summary>
    private static Vector3 Bend(Vector3 from, ref Vector3 to, float first, float second, Vector3 towards)
    {
        var way = to - from;
        var far = MathF.Max(way.Length(), 1e-4f);
        var line = way / far;
        var most = (first + second) * 0.995f;
        if (far > most)
            (far, to) = (most, from + line * most);
        far = MathF.Max(far, MathF.Abs(first - second) + 0.02f);
        var along = (first * first - second * second + far * far) / (2f * far);
        var off = MathF.Sqrt(MathF.Max(first * first - along * along, 0f));
        var out1 = towards - line * Vector3.Dot(towards, line);
        out1 = out1.LengthSquared() > 1e-6f ? Vector3.Normalize(out1) : Vector3.Normalize(Vector3.Cross(line, Vector3.UnitX + Vector3.UnitY * 0.01f));
        return from + line * along + out1 * off;
    }

    private static Vector3 Shadow(Vector3 p) => new(p.X - Sun.X * p.Y / Sun.Y * 0.5f, 0f, p.Z - Sun.Z * p.Y / Sun.Y * 0.5f);

    private static void Bone(in Eye eye, Vector3 root, Vector3 tip, Vector3 colour, float alpha, float wide, float at0 = 0.2f)
    {
        wide *= 1.2f;
        var line = tip - root;
        var length = line.Length();
        if (length < 0.004f)
            return;

        var way = line / length;
        var one = Vector3.Normalize(Vector3.Cross(way, MathF.Abs(way.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
        var two = Vector3.Cross(way, one);
        var waist = root + line * at0;
        ReadOnlySpan<Vector3> round = [waist + one * wide, waist + two * wide, waist - one * wide, waist - two * wide];
        var own = Vector3.Lerp(colour, Vector3.One, 0.10f);
        var (r, t) = (eye.Show(root), eye.Show(tip));
        for (var k = 0; k < 4; k++)
        {
            var next = (k + 1) % 4;
            Flat(eye, round[k], round[next], tip, t, own, alpha, way);
            Flat(eye, round[next], round[k], root, r, own, alpha, way);
        }

        foreach (var (at, on) in new[] { (root, r), (tip, t) })
        {
            var depth = eye.Depth(at);
            Sides.Add(new Side(depth - wide * 0.4f, on, default, default, Colour(own * 0.86f, alpha), MathF.Min(wide, 0.036f) * 0.46f * eye.Focal / depth));
        }

        var aside = Vector3.Cross(Shadow(tip) - Shadow(root), Vector3.UnitY);
        aside = aside.LengthSquared() > 1e-8f ? Vector3.Normalize(aside) * wide : Vector3.Zero;
        Shadows.Add((eye.Show(Shadow(root)), eye.Show(Shadow(waist) + aside), eye.Show(Shadow(tip)), eye.Show(Shadow(waist) - aside)));
    }

    private static void Flat(in Eye eye, Vector3 a, Vector3 b, Vector3 c, Vector2 sc, Vector3 colour, float alpha, Vector3 way)
    {
        var middle = (a + b + c) / 3f;
        var facing = Vector3.Normalize(Vector3.Cross(b - a, c - a));
        var half = (a + b) * 0.5f - c;
        if (Vector3.Dot(facing, half - way * Vector3.Dot(half, way)) < 0f)
            facing = -facing;
        if (Vector3.Dot(facing, eye.At - middle) <= 0f)
            return;

        var light = 0.50f + 0.16f * facing.Y + 0.50f * MathF.Max(Vector3.Dot(facing, Sun), 0f);
        Sides.Add(new Side(eye.Depth(middle), eye.Show(a), eye.Show(b), sc, Colour(colour * light, alpha), 0f));
    }
}
