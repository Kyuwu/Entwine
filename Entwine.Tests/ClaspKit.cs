using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// One hand of a made-up body as solid shapes, in the world: the palm as a slab round a four-cornered core (wrist to
/// knuckles, as thick as the engine takes a hand to be), every finger and the thumb as round pieces of a pad's
/// thickness, from each joint to the next and on to the tip the way the engine takes it to be. The forearm and the
/// upper arm come along for pictures; the hand alone is what counts for overlap.
/// </summary>
internal sealed class HandBody
{
    /// <summary> A round piece: every point within <see cref="Radius"/> of the line from <see cref="From"/> to <see cref="To"/>. </summary>
    internal readonly record struct Piece(Vector3 From, Vector3 To, float Radius, string Name, float RadiusTo = -1f);

    /// <summary> The palm's core, wrist side first then knuckles: index side at the wrist, little side at the wrist, little knuckle, index knuckle. </summary>
    public readonly Vector3[] Palm = new Vector3[4];

    /// <summary> How far the palm's skin is from its core: half a hand's thickness. </summary>
    public float PalmRadius;

    /// <summary> Fingers and thumb, round pieces. </summary>
    public readonly List<Piece> Fingers = new();

    /// <summary> Forearm and upper arm, for pictures. </summary>
    public readonly List<Piece> Arm = new();

    /// <summary> Wrist to the middle finger's base, in world metres. </summary>
    public float PalmLength;

    public Vector3 Wrist, Elbow, Shoulder;

    public static readonly string[] Stems = ["oya", "hito", "naka", "kusu", "ko"];

    public HandBody(FakeCharacter body, string side)
    {
        Vector3 W(string name) => body.WorldNow(name);
        Wrist = W($"j_te_{side}");
        Elbow = W($"j_ude_b_{side}");
        Shoulder = W($"j_ude_a_{side}");
        var middle = W($"j_naka_a_{side}");
        var index = W($"j_hito_a_{side}");
        var little = W($"j_ko_a_{side}");
        PalmLength = Vector3.Distance(Wrist, middle);
        PalmRadius = HandShape.HalfThickness * PalmLength;
        var pad = HandGrip.PadShare * PalmLength;

        var fingers = Vector3.Normalize(middle - Wrist);
        var palm = side == "r" ? Vector3.Cross(index - little, fingers) : Vector3.Cross(fingers, index - little);
        PalmNormal = Vector3.Normalize(palm - fingers * Vector3.Dot(palm, fingers));

        var half = (index - little) * 0.5f;
        Palm[0] = Wrist + half * 0.6f;
        Palm[1] = Wrist - half * 0.6f;
        Palm[2] = little;
        Palm[3] = index;

        for (var finger = 0; finger < 5; finger++)
        {
            var names = new List<string>();
            foreach (var k in new[] { $"j_{Stems[finger]}_a_{side}", $"j_{Stems[finger]}_b_{side}", $"iv_{Stems[finger]}_c_{side}" })
            {
                if (Has(body, k))
                    names.Add(k);
            }

            var points = new List<Vector3>();
            foreach (var n in names)
                points.Add(W(n));

            // Past the last joint, as the engine takes the tip to be (LinkEngine.FingerPoints).
            if (names.Count >= 2)
            {
                var last = body.Now(names[^1]);
                var before = body.Now(names[^2]);
                var part = last.Pos - before.Pos;
                var bend = Quaternion.Normalize(last.Rot * Quaternion.Conjugate(before.Rot));
                var along = Vector3.Normalize(Vector3.Transform(part, bend));
                var tip = last.Pos + along * (part.Length() * (names.Count == 2 ? 1f : 0.8f));
                points.Add(body.World(tip));
            }

            for (var k = 0; k + 1 < points.Count; k++)
                Fingers.Add(new Piece(points[k], points[k + 1], pad, $"{Stems[finger]}{k}"));
        }

        // Forearm thicker toward the elbow; upper arm thicker still.
        Arm.Add(new Piece(Elbow, Wrist, 0.24f * PalmLength, "forearm", 0.16f * PalmLength));
        Arm.Add(new Piece(Shoulder, Elbow, 0.32f * PalmLength, "upper arm", 0.26f * PalmLength));
    }

    /// <summary> Which way the palm faces, read off the finger bones as the engine reads it. </summary>
    public readonly Vector3 PalmNormal;

    private static bool Has(FakeCharacter body, string name)
    {
        foreach (var p in body.Partials)
        {
            if (p.IndexOf(name) >= 0)
                return true;
        }

        return false;
    }

    /// <summary> How far a point is outside the hand (palm and fingers); below zero, inside. </summary>
    public float HandDistance(Vector3 p)
    {
        var d = Geo.PointQuad(p, Palm) - PalmRadius;
        foreach (var f in Fingers)
            d = MathF.Min(d, Geo.PointSegment(p, f.From, f.To) - f.Radius);
        return d;
    }

    /// <summary> As <see cref="HandDistance"/>, the forearm and upper arm included. </summary>
    public float Distance(Vector3 p)
    {
        var d = HandDistance(p);
        foreach (var a in Arm)
            d = MathF.Min(d, Geo.PointCone(p, a.From, a.To, a.Radius, a.RadiusTo));
        return d;
    }

    /// <summary> Every point of the hand's shapes lies within this of here, and the radius. </summary>
    public (Vector3 Centre, float Radius) Bounds(bool arm)
    {
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        void Add(Vector3 v, float r) { min = Vector3.Min(min, v - new Vector3(r)); max = Vector3.Max(max, v + new Vector3(r)); }
        foreach (var c in Palm) Add(c, PalmRadius);
        foreach (var f in Fingers) { Add(f.From, f.Radius); Add(f.To, f.Radius); }
        if (arm)
        {
            foreach (var a in Arm) { Add(a.From, MathF.Max(a.Radius, a.RadiusTo)); Add(a.To, MathF.Max(a.Radius, a.RadiusTo)); }
        }

        return ((min + max) * 0.5f, Vector3.Distance(min, max) * 0.5f);
    }
}

/// <summary> Distances between points, lines and triangles. </summary>
internal static class Geo
{
    public static float PointSegment(Vector3 p, Vector3 a, Vector3 b) => Vector3.Distance(p, ClosestOnSegment(p, a, b));

    public static Vector3 ClosestOnSegment(Vector3 p, Vector3 a, Vector3 b)
    {
        var ab = b - a;
        var len = ab.LengthSquared();
        if (len < 1e-14f)
            return a;
        var t = Math.Clamp(Vector3.Dot(p - a, ab) / len, 0f, 1f);
        return a + ab * t;
    }

    /// <summary> Round cone from <paramref name="a"/> (radius <paramref name="ra"/>) to <paramref name="b"/> (radius <paramref name="rb"/>, or the same when below zero); close enough for pictures. </summary>
    public static float PointCone(Vector3 p, Vector3 a, Vector3 b, float ra, float rb)
    {
        if (rb < 0f)
            rb = ra;
        var ab = b - a;
        var len = ab.LengthSquared();
        var t = len < 1e-14f ? 0f : Math.Clamp(Vector3.Dot(p - a, ab) / len, 0f, 1f);
        return Vector3.Distance(p, a + ab * t) - (ra + (rb - ra) * t);
    }

    /// <summary> The least distance between two segments. </summary>
    public static float SegmentSegment(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2)
    {
        var d1 = q1 - p1;
        var d2 = q2 - p2;
        var r = p1 - p2;
        var a = Vector3.Dot(d1, d1);
        var e = Vector3.Dot(d2, d2);
        var f = Vector3.Dot(d2, r);
        float s, t;
        if (a <= 1e-14f && e <= 1e-14f)
            return Vector3.Distance(p1, p2);
        if (a <= 1e-14f)
        {
            s = 0f;
            t = Math.Clamp(f / e, 0f, 1f);
        }
        else
        {
            var c = Vector3.Dot(d1, r);
            if (e <= 1e-14f)
            {
                t = 0f;
                s = Math.Clamp(-c / a, 0f, 1f);
            }
            else
            {
                var b = Vector3.Dot(d1, d2);
                var denom = a * e - b * b;
                s = denom > 1e-14f ? Math.Clamp((b * f - c * e) / denom, 0f, 1f) : 0f;
                t = (b * s + f) / e;
                if (t < 0f)
                {
                    t = 0f;
                    s = Math.Clamp(-c / a, 0f, 1f);
                }
                else if (t > 1f)
                {
                    t = 1f;
                    s = Math.Clamp((b - c) / a, 0f, 1f);
                }
            }
        }

        return Vector3.Distance(p1 + d1 * s, p2 + d2 * t);
    }

    /// <summary> The closest point of a triangle to a point (Ericson, Real-Time Collision Detection 5.1.5). </summary>
    public static Vector3 ClosestOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        var ab = b - a;
        var ac = c - a;
        var ap = p - a;
        var d1 = Vector3.Dot(ab, ap);
        var d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0f && d2 <= 0f) return a;
        var bp = p - b;
        var d3 = Vector3.Dot(ab, bp);
        var d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0f && d4 <= d3) return b;
        var vc = d1 * d4 - d3 * d2;
        if (vc <= 0f && d1 >= 0f && d3 <= 0f) return a + ab * (d1 / (d1 - d3));
        var cp = p - c;
        var d5 = Vector3.Dot(ab, cp);
        var d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0f && d5 <= d6) return c;
        var vb = d5 * d2 - d1 * d6;
        if (vb <= 0f && d2 >= 0f && d6 <= 0f) return a + ac * (d2 / (d2 - d6));
        var va = d3 * d6 - d5 * d4;
        if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f) return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
        var denom = 1f / (va + vb + vc);
        return a + ab * (vb * denom) + ac * (vc * denom);
    }

    public static float PointTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c) => Vector3.Distance(p, ClosestOnTriangle(p, a, b, c));

    /// <summary> A four-cornered core as two triangles. </summary>
    public static float PointQuad(Vector3 p, Vector3[] q) => MathF.Min(PointTriangle(p, q[0], q[1], q[2]), PointTriangle(p, q[0], q[2], q[3]));

    /// <summary> Whether a segment passes through a triangle. </summary>
    private static bool Crosses(Vector3 p, Vector3 q, Vector3 a, Vector3 b, Vector3 c)
    {
        var n = Vector3.Cross(b - a, c - a);
        var dp = Vector3.Dot(p - a, n);
        var dq = Vector3.Dot(q - a, n);
        if (dp * dq > 0f || MathF.Abs(dp - dq) < 1e-20f)
            return false;
        var x = p + (q - p) * (dp / (dp - dq));
        return PointTriangle(x, a, b, c) < 1e-7f;
    }

    public static float SegmentTriangle(Vector3 p, Vector3 q, Vector3 a, Vector3 b, Vector3 c)
    {
        if (Crosses(p, q, a, b, c))
            return 0f;
        var d = MathF.Min(PointTriangle(p, a, b, c), PointTriangle(q, a, b, c));
        d = MathF.Min(d, SegmentSegment(p, q, a, b));
        d = MathF.Min(d, SegmentSegment(p, q, b, c));
        return MathF.Min(d, SegmentSegment(p, q, c, a));
    }

    public static float SegmentQuad(Vector3 p, Vector3 q, Vector3[] quad)
        => MathF.Min(SegmentTriangle(p, q, quad[0], quad[1], quad[2]), SegmentTriangle(p, q, quad[0], quad[2], quad[3]));

    public static float QuadQuad(Vector3[] a, Vector3[] b)
    {
        var d = float.MaxValue;
        for (var i = 0; i < 4; i++)
        {
            d = MathF.Min(d, SegmentQuad(a[i], a[(i + 1) % 4], b));
            d = MathF.Min(d, SegmentQuad(b[i], b[(i + 1) % 4], a));
        }

        // The diagonals as well, so two cores that cross through each other's middles count as meeting.
        d = MathF.Min(d, SegmentQuad(a[0], a[2], b));
        return MathF.Min(d, SegmentQuad(b[0], b[2], a));
    }
}

/// <summary> How two held hands sit, measured on the bones: wrists against forearms, and how far the hands pass into each other. </summary>
internal static class ClaspMeter
{
    private const float Degrees = 180f / MathF.PI;

    /// <summary>
    /// A wrist against its forearm, in degrees: <c>Flex</c> above zero bends the hand toward the palm (flexion), below
    /// zero back (extension); <c>Side</c> above zero toward the thumb (radial), below toward the little finger (ulnar).
    /// Read off the bones as they are now, or as the animation has them.
    /// </summary>
    public static (float Flex, float Side) Wrist(FakeCharacter body, string side, bool animated = false)
    {
        Vector3 P(string name) => animated ? body.Rest(name).Pos : body.Now(name).Pos;
        var wrist = P($"j_te_{side}");
        var f = Vector3.Normalize(wrist - P($"j_ude_b_{side}"));
        var d = Vector3.Normalize(P($"j_naka_a_{side}") - wrist);
        var across = P($"j_hito_a_{side}") - P($"j_ko_a_{side}");
        var r = Vector3.Normalize(across - d * Vector3.Dot(across, d));
        var n = side == "r" ? Vector3.Cross(r, d) : Vector3.Cross(d, r);
        var flex = MathF.Atan2(-Vector3.Dot(f, n), Vector3.Dot(f, d)) * Degrees;
        var dev = MathF.Asin(Math.Clamp(-Vector3.Dot(f, r), -1f, 1f)) * Degrees;
        return (flex, dev);
    }

    /// <summary> How far two hands pass into each other at the deepest, in metres (0 where they do not), and the two parts there. </summary>
    public static (float Depth, string Where) Overlap(HandBody a, HandBody b, List<string>? all = null)
    {
        var (depth, where) = (0f, string.Empty);
        void Keep(float d, string w)
        {
            if (all != null && d > 0.001f)
                all.Add($"{w} {d * 1000f:F1}");
            if (d > depth)
                (depth, where) = (d, w);
        }

        Keep(a.PalmRadius + b.PalmRadius - Geo.QuadQuad(a.Palm, b.Palm), "palm/palm");
        foreach (var f in a.Fingers)
            Keep(f.Radius + b.PalmRadius - Geo.SegmentQuad(f.From, f.To, b.Palm), $"{f.Name}/palm");
        foreach (var f in b.Fingers)
            Keep(f.Radius + a.PalmRadius - Geo.SegmentQuad(f.From, f.To, a.Palm), $"palm/{f.Name}");
        foreach (var f in a.Fingers)
        {
            foreach (var g in b.Fingers)
                Keep(f.Radius + g.Radius - Geo.SegmentSegment(f.From, f.To, g.From, g.To), $"{f.Name}/{g.Name}");
        }

        return (depth, where);
    }

    /// <summary> The least distance between the two hands' skins, in metres: below zero where they pass into each other. </summary>
    public static float Gap(HandBody a, HandBody b)
    {
        var gap = Geo.QuadQuad(a.Palm, b.Palm) - a.PalmRadius - b.PalmRadius;
        foreach (var f in a.Fingers)
            gap = MathF.Min(gap, Geo.SegmentQuad(f.From, f.To, b.Palm) - f.Radius - b.PalmRadius);
        foreach (var f in b.Fingers)
            gap = MathF.Min(gap, Geo.SegmentQuad(f.From, f.To, a.Palm) - f.Radius - a.PalmRadius);
        return gap;
    }
}
