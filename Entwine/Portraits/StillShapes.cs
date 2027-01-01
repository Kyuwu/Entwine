using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Anims;

namespace Entwine.Portraits;

/// <summary> The shapes that are nobody's: a figure of eight-sided bones for who cannot be shown as themselves, and the boxes a bench or a bed is made of.
/// Each piece is as large as one metre and is put in place by a bone of its own. </summary>
internal static class StillShapes
{
    /// <summary> How thick each bone is, in the order of <see cref="PreviewClip.Lines"/>, as in the figures of bones alone. </summary>
    private static readonly float[] Thick =
    [
        0.036f, 0.041f, 0.036f, 0.022f, 0.079f,
        0.022f, 0.031f, 0.026f, 0.022f, 0.022f, 0.031f, 0.026f, 0.022f,
        0.024f, 0.043f, 0.035f, 0.024f, 0.024f, 0.043f, 0.035f, 0.024f,
    ];

    /// <summary> As many boxes as a bench has: its board and four legs. </summary>
    public const int Boxes = 5;

    /// <summary> A bone along Y from its root to its tip, widest at a fifth of its length. </summary>
    public static BodyShape Bones()
    {
        var (corners, order) = (new List<BodyCorner>(), new List<int>());
        for (var bone = 0; bone < PreviewClip.Lines.Length; bone++)
        {
            var (first, waist) = (corners.Count, bone == 4 ? 0.45f : 0.2f);
            foreach (var at in new Vector3[] { new(0f, 0f, 0f), new(0f, 1f, 0f), new(1f, waist, 0f), new(0f, waist, 1f), new(-1f, waist, 0f), new(0f, waist, -1f) })
                corners.Add(new BodyCorner { At = at, Facing = Vector3.UnitY, Bone0 = (ushort)bone, Share0 = 255 });
            for (var side = 0; side < 4; side++)
            {
                var (a, b) = (first + 2 + side, first + 2 + (side + 1) % 4);
                order.AddRange([first, a, b, first + 1, a, b]);
            }
        }

        return Whole(corners, order, PreviewClip.Lines.Length);
    }

    public static BodyShape Box()
    {
        var (corners, order) = (new List<BodyCorner>(), new List<int>());
        for (var box = 0; box < Boxes; box++)
        {
            var first = corners.Count;
            for (var i = 0; i < 8; i++)
                corners.Add(new BodyCorner { At = new Vector3(i & 1, i >> 1 & 1, i >> 2), Facing = Vector3.UnitY, Bone0 = (ushort)box, Share0 = 255 });
            foreach (var i in new[] { 0, 1, 3, 0, 3, 2, 4, 5, 7, 4, 7, 6, 0, 1, 5, 0, 5, 4, 2, 3, 7, 2, 7, 6, 0, 2, 6, 0, 6, 4, 1, 3, 7, 1, 7, 5 })
                order.Add(first + i);
        }

        return Whole(corners, order, Boxes);
    }

    private static BodyShape Whole(List<BodyCorner> corners, List<int> order, int bones) => new()
    {
        Corners = [.. corners], Order = [.. order], Parts = [new BodyPart(0, order.Count, 0, 0, string.Empty)], Bones = new string[bones], OnHead = new bool[bones],
    };

    /// <summary> Puts the bones between the joints of a figure. </summary>
    public static void Stand(ReadOnlySpan<Vector3> joints, float size, Span<Vector4> rows)
    {
        for (var bone = 0; bone < PreviewClip.Lines.Length; bone++)
        {
            var (from, to) = PreviewClip.Lines[bone];
            var (root, along) = (joints[(int)from], joints[(int)to] - joints[(int)from]);
            var length = along.Length();
            var way = length > 0.004f ? along / length : Vector3.UnitY;
            var side = Vector3.Normalize(Vector3.Cross(way, MathF.Abs(way.X) < 0.9f ? Vector3.UnitX : Vector3.UnitZ));
            var wide = length > 0.004f ? Thick[bone] * size : 0f;
            Put(rows.Slice(3 * bone, 3), side * wide, along, Vector3.Cross(side, way) * wide, root);
        }
    }

    /// <summary> Puts the boxes where somebody sits or lies; those that are not needed are nothing. </summary>
    public static void Seat(BodyScene scene, Span<Vector4> rows)
    {
        rows[..(3 * Boxes)].Clear();
        if (scene.Seat is { } seat)
        {
            const float leg = 0.045f, inside = 0.02f;
            Put(rows, 0, seat.From, seat.To);
            for (var i = 0; i < 4; i++)
            {
                var at = new Vector3((i & 1) == 0 ? seat.From.X + inside : seat.To.X - inside - leg, scene.Floor, (i & 2) == 0 ? seat.From.Z + inside : seat.To.Z - inside - leg);
                Put(rows, 1 + i, at, new Vector3(at.X + leg, seat.From.Y, at.Z + leg));
            }
        }
        else if (scene.View.Bed is { } bed)
        {
            Put(rows, 0, bed.From, bed.To);
            Put(rows, 1, bed.Pillow.From, bed.Pillow.To);
            Put(rows, 2, bed.Board.From, bed.Board.To);
        }
    }

    private static void Put(Span<Vector4> rows, int box, Vector3 from, Vector3 to)
    {
        var size = to - from;
        Put(rows.Slice(3 * box, 3), new Vector3(size.X, 0f, 0f), new Vector3(0f, size.Y, 0f), new Vector3(0f, 0f, size.Z), from);
    }

    private static void Put(Span<Vector4> rows, Vector3 x, Vector3 y, Vector3 z, Vector3 at)
    {
        rows[0] = new Vector4(x.X, y.X, z.X, at.X);
        rows[1] = new Vector4(x.Y, y.Y, z.Y, at.Y);
        rows[2] = new Vector4(x.Z, y.Z, z.Z, at.Z);
    }
}
