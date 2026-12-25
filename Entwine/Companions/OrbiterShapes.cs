using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Cum;

namespace Entwine.Companions;

/// <summary> Builds the models that circle the user, solid by solid: each solid is closed, on one bone, and painted face by face.
/// Edges sharper than a solid's crease stay sharp, the rest is rounded. </summary>
internal sealed class OrbiterShapes
{
    /// <summary> Paints there is room for: every one has its own patch in the textures, 8 across and 4 down. </summary>
    public const int Across = 8, Down = 4, MostPaints = Across * Down;

    /// <summary> Bones a model can use: one mesh carries 64. </summary>
    public const int MostBones = CumModelWriter.BonesPerMesh;

    private readonly CumModelWriter.Maker maker = new(0);
    private readonly List<(Vector3 A, Vector3 B, Vector3 C, int Paint)> faces = new();

    /// <summary> The middle of a paint's patch: every corner of a face painted with it points there. </summary>
    public static Vector2 Patch(int paint) => new((paint % Across + 0.5f) / Across, (paint / Across + 0.5f) / Down);

    public CumModelWriter.Mesh Done()
    {
        if (maker.Vertices.Count > ushort.MaxValue)
            throw new InvalidOperationException($"{maker.Vertices.Count} vertices, more than a mesh can hold");
        return maker.Done();
    }

    /// <summary> A solid of closed loops, one after the other, each with as many points, between a point at either end. </summary>
    public void Loops(int bone, Vector3 first, IReadOnlyList<Vector3[]> loops, Vector3 last, Func<int, int> paint, float crease = 40f)
    {
        var count = loops[0].Length;
        for (var k = 0; k < count; k++)
        {
            var next = (k + 1) % count;
            Face(first, loops[0][next], loops[0][k], paint(0));
            for (var row = 0; row + 1 < loops.Count; row++)
                Quad(loops[row][k], loops[row][next], loops[row + 1][next], loops[row + 1][k], paint(row + 1));
            Face(loops[^1][k], loops[^1][next], last, paint(loops.Count));
        }

        Solid(bone, crease);
    }

    /// <summary> A shape turned on a lathe: from the top to the bottom, how wide it is at each height. Its first and last points lie on the middle line. </summary>
    public void Lathe(int bone, (float Wide, float High)[] profile, Func<int, int> paint, int sides = 32, float crease = 40f, Vector3 at = default, Quaternion? turned = null)
    {
        var turn = turned ?? Quaternion.Identity;
        Vector3 Placed(Vector3 p) => at + Vector3.Transform(p, turn);
        var loops = new List<Vector3[]>();
        for (var i = 1; i + 1 < profile.Length; i++)
        {
            var loop = new Vector3[sides];
            for (var k = 0; k < sides; k++)
            {
                var (sin, cos) = MathF.SinCos(MathF.Tau * k / sides);
                loop[k] = Placed(new Vector3(profile[i].Wide * sin, profile[i].High, profile[i].Wide * cos));
            }

            loops.Add(loop);
        }

        Loops(bone, Placed(new Vector3(0f, profile[0].High, 0f)), loops, Placed(new Vector3(0f, profile[^1].High, 0f)), paint, crease);
    }

    /// <summary> A small ball, or an egg: eighty faces. </summary>
    public void Ball(int bone, int paint, Vector3 at, Vector3 radius)
    {
        var (points, triangles) = CumModelWriter.Icosphere();
        for (var i = 0; i < triangles.Length; i += 3)
            Face(at + points[triangles[i]] * radius, at + points[triangles[i + 1]] * radius, at + points[triangles[i + 2]] * radius, paint);
        Solid(bone, 80f);
    }

    /// <summary> A large smooth ball in bands, from the top down. </summary>
    public void Globe(int bone, float radius, Func<int, int> paint, int bands = 14, int sides = 28, Vector3 at = default)
    {
        var profile = new (float, float)[bands + 1];
        for (var i = 0; i <= bands; i++)
            profile[i] = (radius * MathF.Sin(MathF.PI * i / bands), radius * MathF.Cos(MathF.PI * i / bands));
        Lathe(bone, profile, paint, sides, 60f, at);
    }

    /// <summary> A flat round bar from point to point, with how wide (x) and how deep (z) it is at each as a radius, closed at both ends. It runs up along y. </summary>
    public void Bar(int bone, int paint, (Vector3 At, float Wide, float Deep)[] points, int sides = 12)
    {
        var loops = new List<Vector3[]>();
        foreach (var (at, wide, deep) in points)
        {
            var loop = new Vector3[sides];
            for (var k = 0; k < sides; k++)
            {
                var (s, c) = MathF.SinCos(MathF.Tau * k / sides);
                loop[k] = at + new Vector3(wide * s, 0f, deep * c);
            }

            loops.Add(loop);
        }

        Loops(bone, points[0].At, loops, points[^1].At + new Vector3(0f, MathF.Min(points[^1].Wide, points[^1].Deep) * 0.8f, 0f), _ => paint, 50f);
    }

    /// <summary> A ring lying flat: how far out its middle is, and how wide and how high it is from there. </summary>
    public void Ring(int bone, int paint, float outTo, float wide, float high, Quaternion turned, int sides = 40, int round = 8)
    {
        Vector3 At(int side, int step)
        {
            var (s, c) = MathF.SinCos(MathF.Tau * side / sides);
            var (up, sideways) = MathF.SinCos(MathF.Tau * step / round);
            var far = outTo + wide * sideways;
            return Vector3.Transform(new Vector3(far * s, high * up, far * c), turned);
        }

        for (var side = 0; side < sides; side++)
        {
            for (var step = 0; step < round; step++)
                Quad(At(side, step), At(side + 1, step), At(side + 1, step + 1), At(side, step + 1), paint);
        }

        Solid(bone, 70f);
    }

    /// <summary> A flat outline blown up like a cushion, facing forward (+z). The outline goes round the middle once. </summary>
    public void Cushion(int bone, int paint, Vector2[] outline, float deep, Vector3 at = default, float scale = 1f, int rows = 5)
    {
        var loops = new List<Vector3[]>();
        for (var row = 1; row < rows * 2; row++)
        {
            // From the front, over the rim, to the back.
            var (wide, forward) = MathF.SinCos(MathF.PI * row / (rows * 2f));
            var loop = new Vector3[outline.Length];
            for (var k = 0; k < outline.Length; k++)
                loop[k] = at + new Vector3(outline[k].X * wide, outline[k].Y * wide, deep * forward) * scale;
            loops.Add(loop);
        }

        Loops(bone, at + new Vector3(0f, 0f, deep * scale), loops, at - new Vector3(0f, 0f, deep * scale), _ => paint, 60f);
    }

    private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int paint)
    {
        Face(a, b, c, paint);
        Face(a, c, d, paint);
    }

    private void Face(Vector3 a, Vector3 b, Vector3 c, int paint)
    {
        if (paint is < 0 or >= MostPaints)
            throw new ArgumentOutOfRangeException(nameof(paint));
        if (Weld(a) != Weld(b) && Weld(b) != Weld(c) && Weld(c) != Weld(a))
            faces.Add((a, b, c, paint));
    }

    private static (int, int, int) Weld(Vector3 at) => ((int)MathF.Round(at.X * 1e5f), (int)MathF.Round(at.Y * 1e5f), (int)MathF.Round(at.Z * 1e5f));

    /// <summary> The faces gathered so far become one solid: all of them face out, and their normals are rounded over every edge flatter than the crease. </summary>
    private void Solid(int bone, float crease)
    {
        if (bone is < 0 or >= MostBones)
            throw new ArgumentOutOfRangeException(nameof(bone));

        var volume = 0f;
        foreach (var (a, b, c, _) in faces)
            volume += Vector3.Dot(a, Vector3.Cross(b, c));
        var side = volume < 0f ? -1f : 1f;

        var flat = new Vector3[faces.Count];
        var round = new Dictionary<(int, int, int), List<int>>();
        for (var f = 0; f < faces.Count; f++)
        {
            var (a, b, c, _) = faces[f];
            flat[f] = Vector3.Cross(b - a, c - a) * side;
            foreach (var corner in (ReadOnlySpan<Vector3>)[a, b, c])
            {
                if (!round.TryGetValue(Weld(corner), out var list))
                    round[Weld(corner)] = list = new List<int>();
                list.Add(f);
            }
        }

        var least = MathF.Cos(crease * MathF.PI / 180f);
        var made = new Dictionary<((int, int, int), (int, int, int), int), int>();
        for (var f = 0; f < faces.Count; f++)
        {
            var (a, b, c, paint) = faces[f];
            var own = Vector3.Normalize(flat[f]);
            int Corner(Vector3 at)
            {
                var normal = Vector3.Zero;
                foreach (var other in round[Weld(at)])
                {
                    if (Vector3.Dot(own, Vector3.Normalize(flat[other])) >= least)
                        normal += flat[other];
                }

                normal = Vector3.Normalize(normal);
                var key = (Weld(at), Weld(normal * 0.01f), paint);
                if (!made.TryGetValue(key, out var index))
                    made[key] = index = maker.Add(at, normal, Patch(paint), bone, Vector3.UnitX);
                return index;
            }

            maker.Triangle(Corner(a), Corner(b), Corner(c));
        }

        faces.Clear();
    }
}
