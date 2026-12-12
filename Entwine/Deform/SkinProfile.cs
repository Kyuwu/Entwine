using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

/// <summary>
/// The outer skin round a round place as its models have it at rest: how far below the measured top the outermost skin
/// lies, in 16 directions round the top and in rings of a centimetre out to 12 cm. Where a breast is flatter than the
/// one ball its measure keeps (toward the other breast, down the front), this says how far out the skin really is.
/// Made once on the measuring thread and never changed, so any thread may read it. Lengths in metres on the body at
/// its usual size; directions in the body's own space.
/// </summary>
internal sealed class SkinProfile
{
    public const int Directions = 16, Rings = 12;

    /// <summary> How wide a ring is, and how far out the table goes. </summary>
    public const float Step = 0.01f, Reach = Rings * Step;

    // Per cell (direction times Rings plus ring): how far below the top the skin is (not a number where none is known),
    // how much of it the place's swelling bone carries, and how much its skin faces the place's way out.
    private readonly float[] drop;
    private readonly byte[] carried;
    private readonly float[] facing;

    /// <summary> The way the place faces, and two ways at right angles to it, in the body's model space: what the table's directions are counted in. </summary>
    public readonly Vector3 Out, One, Two;

    /// <summary> How far the outermost skin at the top stands out past the measured top. </summary>
    public readonly float TopLift;

    /// <summary> How much of the top the swelling bone carries, 0 to 1. </summary>
    public readonly float Carry;

    /// <summary> How far the outer skin stands outside the measure's ball at the most, within that ball's radius: for the log. </summary>
    public readonly float Above;

    private SkinProfile(float[] drop, byte[] carried, float[] facing, Vector3 outward, Vector3 one, Vector3 two, float carry, float above)
    {
        (this.drop, this.carried, this.facing) = (drop, carried, facing);
        (Out, One, Two, Carry, Above) = (outward, one, two, carry, above);
        TopLift = float.IsFinite(drop[0]) ? -drop[0] : 0f;
    }

    private static int Cell(int direction, int ring) => direction * Rings + ring;

    /// <summary> Which of the 16 directions a step beside the top goes, given its two parts along <see cref="One"/> and <see cref="Two"/>. </summary>
    private static int DirectionOf(float x, float y)
        => (int)((MathF.Atan2(y, x) + MathF.PI) / (MathF.Tau / Directions)) & (Directions - 1);

    /// <summary> The cell a raw value goes in for a point this far beside the top, or -1 past the table. Ring 0 is one cell for every direction. </summary>
    internal static int CellOf(float x, float y)
    {
        var beside = MathF.Sqrt(x * x + y * y);
        var ring = (int)MathF.Floor(beside / Step);
        if (ring < 0 || ring >= Rings)
            return -1;
        return ring == 0 ? 0 : Cell(DirectionOf(x, y), ring);
    }

    /// <summary>
    /// What the table says at a point beside the top (its parts along <see cref="One"/> and <see cref="Two"/>, in metres
    /// at the body's usual size): how far below the top the skin is, how much the swelling bone carries it, and how much
    /// it faces out. False past the table or where too little is known round the point.
    /// </summary>
    public bool Sample(float x, float y, out float below, out float share, out float faces)
    {
        below = share = 0f;
        faces = 1f;
        var beside = MathF.Sqrt(x * x + y * y);
        if (!(beside <= Reach))
            return false;

        // Between ring middles, and between direction middles round the top; within half a ring of the top, the top itself.
        var u = beside / Step - 0.5f;
        int r0, r1;
        float t;
        if (u <= 0f)
        {
            (r0, r1, t) = (0, 0, 0f);
        }
        else
        {
            r0 = Math.Min((int)u, Rings - 1);
            r1 = Math.Min(r0 + 1, Rings - 1);
            t = r0 == Rings - 1 ? 0f : u - r0;
        }

        var v = (Angle(y, x) + MathF.PI) / (MathF.Tau / Directions) - 0.5f;
        var floor = MathF.Floor(v);
        var s = v - floor;
        var d0 = (int)floor & (Directions - 1);
        var d1 = (d0 + 1) & (Directions - 1);

        var (c00, c10) = (r0 == 0 ? 0 : Cell(d0, r0), r0 == 0 ? 0 : Cell(d1, r0));
        var (c01, c11) = (r1 == 0 ? 0 : Cell(d0, r1), r1 == 0 ? 0 : Cell(d1, r1));
        float sum = 0f, weights = 0f, carry = 0f, face = 0f;
        var w = (1f - s) * (1f - t);
        if (w > 0f && float.IsFinite(drop[c00]))
            (sum, carry, face, weights) = (sum + drop[c00] * w, carry + carried[c00] * w, face + facing[c00] * w, weights + w);
        w = s * (1f - t);
        if (w > 0f && float.IsFinite(drop[c10]))
            (sum, carry, face, weights) = (sum + drop[c10] * w, carry + carried[c10] * w, face + facing[c10] * w, weights + w);
        w = (1f - s) * t;
        if (w > 0f && float.IsFinite(drop[c01]))
            (sum, carry, face, weights) = (sum + drop[c01] * w, carry + carried[c01] * w, face + facing[c01] * w, weights + w);
        w = s * t;
        if (w > 0f && float.IsFinite(drop[c11]))
            (sum, carry, face, weights) = (sum + drop[c11] * w, carry + carried[c11] * w, face + facing[c11] * w, weights + w);
        if (weights < 0.5f)
            return false;

        below = sum / weights;
        share = carry / (weights * 255f);
        faces = face / weights;
        return true;
    }

    /// <summary> The angle of a point round the top, as MathF.Atan2 has it to within a hundred-thousandth of a radian, in a fraction of its time: asked thousands of times a frame. </summary>
    private static float Angle(float y, float x)
    {
        var (ax, ay) = (MathF.Abs(x), MathF.Abs(y));
        var (low, high) = ax < ay ? (ax, ay) : (ay, ax);
        if (!(high > 0f))
            return 0f;

        var a = low / high;
        var sq = a * a;
        var r = ((-0.0464964749f * sq + 0.15931422f) * sq - 0.327622764f) * sq * a + a;
        if (ay > ax)
            r = MathF.PI / 2f - r;
        if (x < 0f)
            r = MathF.PI - r;
        return y < 0f ? -r : r;
    }

    /// <summary> How far below the top the skin is at a point beside it; not a number where the table does not say. </summary>
    public float DropAt(float x, float y) => Sample(x, y, out var below, out _, out _) ? below : float.NaN;

    /// <summary>
    /// Works the table out from the skin a round place's measure spoke for (see SurfaceMeasure): its vertices, how far each
    /// stands out from the place's anchor along <paramref name="outward"/>, the place's middle beside that line
    /// (<paramref name="aside"/>) and how far out its top is (<paramref name="top"/>). <paramref name="round"/>: the measure's
    /// ball, for the log; <paramref name="carry"/>: how much of the top the swelling bone carries.
    /// </summary>
    public static SkinProfile Build(SurfaceCloud cloud, List<int> picked, List<float> depths, Vector3 anchor, Vector3 outward, Vector3 aside, float top, float round, float carry)
    {
        var (one, two) = SurfaceMeasure.Across(outward);
        const int cells = Directions * Rings;

        // In each cell the outermost skin, as the second highest vertex there (the highest where there is only one), so a
        // stray vertex does not speak for it: how far below the top, how far beside it, and how much the swelling bone carries.
        var highest = new float[cells];
        var second = new float[cells];
        var highestAt = new float[cells];
        var secondAt = new float[cells];
        var highestCarry = new byte[cells];
        var secondCarry = new byte[cells];
        Array.Fill(highest, float.MaxValue);
        Array.Fill(second, float.MaxValue);
        for (var k = 0; k < picked.Count; k++)
        {
            var flat = cloud.At[picked[k]] - anchor - outward * depths[k] - aside;
            var (x, y) = (Vector3.Dot(flat, one), Vector3.Dot(flat, two));
            var cell = CellOf(x, y);
            if (cell < 0)
                continue;

            var below = top - depths[k];
            var beside = MathF.Sqrt(x * x + y * y);
            var share = cloud.SwellShare[picked[k]];
            if (below < highest[cell])
            {
                (second[cell], secondAt[cell], secondCarry[cell]) = (highest[cell], highestAt[cell], highestCarry[cell]);
                (highest[cell], highestAt[cell], highestCarry[cell]) = (below, beside, share);
            }
            else if (below < second[cell])
            {
                (second[cell], secondAt[cell], secondCarry[cell]) = (below, beside, share);
            }
        }

        var kept = new float[cells];
        var keptAt = new float[cells];
        var carried = new byte[cells];
        for (var c = 0; c < cells; c++)
        {
            var (value, at, share) = second[c] < float.MaxValue ? (second[c], secondAt[c], secondCarry[c]) : (highest[c], highestAt[c], highestCarry[c]);
            (kept[c], keptAt[c], carried[c]) = value < float.MaxValue ? (value, at, share) : (float.NaN, 0f, (byte)0);
        }

        // The outermost skin of a ring lies at its inner edge where the skin falls away: each direction's skin at the
        // middle of each ring, on from the vertex kept there as the skin falls away toward it from further in. Only
        // from further in, so a cliff past it (the underside of a breast) does not pull it down; nothing is made up
        // where nothing was kept.
        var drop = new float[cells];
        for (var d = 0; d < Directions; d++)
        {
            for (var r = 0; r < Rings; r++)
            {
                var cell = r == 0 ? 0 : Cell(d, r);
                drop[Cell(d, r)] = kept[cell];
                if (r == 0 || !float.IsFinite(kept[cell]))
                    continue;

                var inner = -1;
                for (var o = r - 1; o >= 0 && inner < 0; o--)
                {
                    var c = o == 0 ? 0 : Cell(d, o);
                    if (float.IsFinite(kept[c]))
                        inner = c;
                }

                if (inner < 0 || keptAt[cell] - keptAt[inner] < 1e-3f)
                    continue;

                var slope = MathF.Max(0f, (kept[cell] - kept[inner]) / (keptAt[cell] - keptAt[inner]));
                drop[Cell(d, r)] = kept[cell] + slope * ((r + 0.5f) * Step - keptAt[cell]);
            }
        }

        for (var d = 1; d < Directions; d++)
            drop[Cell(d, 0)] = drop[0];

        // A cell nothing was kept in, between two of the same ring that have skin: what they say. Never more than twice
        // over, and never from one side alone, so skin past the body's middle is not made up.
        for (var pass = 0; pass < 2; pass++)
        {
            var before = (float[])drop.Clone();
            for (var r = 1; r < Rings; r++)
            {
                for (var d = 0; d < Directions; d++)
                {
                    var cell = Cell(d, r);
                    if (float.IsFinite(before[cell]))
                        continue;
                    var (left, right) = (Cell((d + Directions - 1) & (Directions - 1), r), Cell((d + 1) & (Directions - 1), r));
                    if (float.IsFinite(before[left]) && float.IsFinite(before[right]))
                    {
                        drop[cell] = 0.5f * (before[left] + before[right]);
                        carried[cell] = (byte)((carried[left] + carried[right]) / 2);
                    }
                }
            }
        }

        for (var d = 1; d < Directions; d++)
            carried[Cell(d, 0)] = carried[0];

        // How much the skin faces the way out in each cell: from how steeply it falls away out from the top and round it.
        var facing = new float[cells];
        for (var d = 0; d < Directions; d++)
        {
            for (var r = 0; r < Rings; r++)
            {
                var cell = Cell(d, r);
                if (!float.IsFinite(drop[cell]))
                {
                    facing[cell] = 1f;
                    continue;
                }

                float Value(int dd, int rr) => rr < 0 || rr >= Rings ? float.NaN : drop[Cell(dd & (Directions - 1), rr)];
                float Slope(float lower, float upper, float here, float apart)
                    => float.IsFinite(lower) && float.IsFinite(upper) ? (upper - lower) / (2f * apart)
                     : float.IsFinite(upper) ? (upper - here) / apart
                     : float.IsFinite(lower) ? (here - lower) / apart : 0f;

                var away = Slope(Value(d, r - 1), Value(d, r + 1), drop[cell], Step);
                var around = r == 0 ? 0f : Slope(Value(d - 1, r), Value(d + 1, r), drop[cell], (r + 0.5f) * Step * MathF.Tau / Directions);
                facing[cell] = 1f / MathF.Sqrt(1f + away * away + around * around);
            }
        }

        // For the log: how far the skin stands outside the ball the measure keeps, where that ball is.
        var above = 0f;
        for (var d = 0; d < Directions && round > 0f; d++)
        {
            for (var r = 0; r < Rings; r++)
            {
                var beside = r == 0 ? 0f : (r + 0.5f) * Step;
                if (beside > round || !float.IsFinite(drop[Cell(d, r)]))
                    continue;
                var ball = round - MathF.Sqrt(round * round - beside * beside);
                above = MathF.Max(above, ball - drop[Cell(d, r)]);
            }
        }

        return new SkinProfile(drop, carried, facing, outward, one, two, Math.Clamp(carry, 0f, 1f), above);
    }
}

/// <summary>
/// A place's measured outer skin as seen from some space, such as the model space of the body whose hand is on it:
/// where its top is there and its directions, how a length there compares with one of the table, and how giving has
/// moved and turned the skin. Plain numbers, made once a frame for whoever asks.
/// </summary>
internal struct SkinView
{
    public SkinProfile? Profile;

    /// <summary> The table's top, and its way out and two ways across, in the space it is seen from. </summary>
    public Vector3 Top, Out, One, Two;

    /// <summary> A length in the space it is seen from, times this, is one of the table (the body's model space). </summary>
    public float ToTable;

    /// <summary>
    /// Giving, in the table's own frame (along its way out and its two ways across, from its top, in its lengths): how far
    /// the bone that carries the skin moved, how it turned and about where, and what that and a larger bone come to at the top.
    /// </summary>
    public Vector3 GiveOff, GivePivot, GiveAtTop;
    public Quaternion GiveTurn;
    public bool Given;

    /// <summary> How much larger the bone that swells the place made it (0 for not), and where that bone is, in the table's frame. </summary>
    public float Swell;
    public Vector3 SwellPivot;

    /// <summary> How far behind the top the place still counts: past this it is the body behind it, which is not the table's to say. </summary>
    public float Floor;

    /// <summary> How much it counts, 0 to 1. </summary>
    public float Share;

    /// <summary> The skin round where a hand is, worked out once this frame (see <see cref="SkinPatch"/>), or null. </summary>
    public SkinPatch? Patch;

    public readonly bool Has => Share > 0f && Profile != null;

    /// <summary> A point of the space it is seen from in the table's frame: out from its top, then the two ways across, in its lengths. </summary>
    public readonly Vector3 Local(Vector3 point)
    {
        var d = point - Top;
        return new Vector3(Vector3.Dot(d, Out), Vector3.Dot(d, One), Vector3.Dot(d, Two)) * ToTable;
    }

    /// <summary> A way in the table's frame as a way in the space it is seen from. </summary>
    public readonly Vector3 Way(Vector3 local) => Out * local.X + One * local.Y + Two * local.Z;

    /// <summary> How far giving moved a point of the skin as it was at rest (table frame), all of it moving with the bone. </summary>
    private readonly Vector3 Moved(Vector3 rest)
    {
        var arm = rest - GivePivot;
        return GiveOff + Vector3.Transform(arm, GiveTurn) - arm + (rest - SwellPivot) * Swell;
    }

    /// <summary>
    /// The outer skin under a point of the table's frame (<paramref name="local"/>): where it is now, as giving moved it,
    /// how much it faces out, how much of it the bone carries, and where beside the top it was at rest (in the table's
    /// lengths at the body's usual size). False past the table.
    /// </summary>
    public readonly bool Under(Vector3 local, out Vector3 skin, out float faces, out float carried, out float x, out float y)
    {
        var profile = Profile!;
        x = local.Y - profile.Carry * GiveAtTop.Y;
        y = local.Z - profile.Carry * GiveAtTop.Z;
        skin = Vector3.Zero;
        faces = 1f;
        carried = 0f;
        for (var pass = 0; ; pass++)
        {
            if (!profile.Sample(x, y, out var below, out carried, out faces))
                return false;

            var rest = new Vector3(-below, x, y);
            var moved = Given ? Moved(rest) * carried : Vector3.Zero;
            if (!Given || pass >= UnderPasses)
            {
                skin = rest + moved;
                return true;
            }

            // Where the skin that is beside the point now was at rest: found step by step, half way and a bit at a time,
            // as how much the bone carries changes quickly at the edge of what it carries.
            var (nx, ny) = (local.Y - moved.Y, local.Z - moved.Z);
            if (MathF.Abs(nx - x) + MathF.Abs(ny - y) < 2e-4f)
            {
                skin = rest + moved;
                return true;
            }

            x += (nx - x) * 0.6f;
            y += (ny - y) * 0.6f;
        }
    }

    /// <summary> How many times at the most <see cref="Under"/> looks again for where giving moved the skin from. </summary>
    private const int UnderPasses = 6;

    /// <summary> Which way the skin faces at a point beside the top (at rest, table lengths), turned by giving as far as the bone carries it; in the space it is seen from. Zero where the table does not say. </summary>
    public readonly Vector3 Facing(float x, float y, float carried)
    {
        const float step = 0.005f;
        var profile = Profile!;
        var (right, left, up, down) = (profile.DropAt(x + step, y), profile.DropAt(x - step, y), profile.DropAt(x, y + step), profile.DropAt(x, y - step));
        if (!float.IsFinite(right + left + up + down))
            return Vector3.Zero;

        var normal = Vector3.Normalize(new Vector3(1f, (right - left) / (2f * step), (up - down) / (2f * step)));
        if (Given && carried > 0f)
            normal = Vector3.Transform(normal, Quaternion.Slerp(Quaternion.Identity, GiveTurn, carried));
        return Way(normal);
    }

    /// <summary>
    /// How far a point (in the space it is seen from) is above the outer skin, along the skin's own way out there, in that
    /// space's lengths; below zero, under it. Not a number past the table or behind <see cref="Floor"/>.
    /// </summary>
    /// <param name="deep"> Points further in than <see cref="Floor"/> count as well, under skin that is not: for fingers going round the part, never for an arm passing by it. </param>
    public readonly float Above(Vector3 point, bool deep = false)
    {
        var local = Local(point);
        if (Patch != null && Patch.At(local.Y, local.Z, out var height, out var facing))
            return (deep ? height < -Floor : local.X < -Floor) ? float.NaN : (local.X - height) * facing / ToTable;

        if ((!deep && local.X < -Floor) || !Under(local, out var skin, out var faces, out _, out _, out _) || (deep && skin.X < -Floor))
            return float.NaN;
        return (local.X - skin.X) * faces / ToTable;
    }

    /// <summary> As <see cref="Above"/>, but only as far as it counts: where it says the point is less far out than <paramref name="other"/> says, that much of the way there. </summary>
    public readonly float Union(float other, Vector3 point)
    {
        if (!Has || other <= 0f)
            return other;
        var above = Above(point, deep: true);
        return float.IsFinite(above) && above < other ? other - (other - above) * Share : other;
    }
}

/// <summary>
/// A place's outer skin round where a hand is, as giving has moved it this frame: its height and how much it faces out
/// on a grid across the table's top, so the many points a hand's fingers are tried at are read off it instead of worked
/// out each. Made again every frame for whichever hand asks first; lengths in the table's own.
/// </summary>
internal sealed class SkinPatch
{
    /// <summary> How many grid points across, how far apart, and how far round the hand's point it goes. </summary>
    public const int Size = 11;
    public const float Spacing = 0.02f;

    private readonly float[] height = new float[Size * Size];
    private readonly float[] facing = new float[Size * Size];
    private float x0, y0;

    /// <summary> Which frame of its place it was made for (see SpotState.ProfileFrame). </summary>
    public long Frame = -1;

    /// <summary> Whether it was made round a point close enough to this one (table frame, beside the top) to cover a hand there. </summary>
    public bool Covers(float x, float y)
    {
        var half = (Size - 1) * Spacing * 0.5f;
        return MathF.Abs(x - (x0 + half)) < Spacing && MathF.Abs(y - (y0 + half)) < Spacing;
    }

    /// <summary> Works the grid out round a point beside the top, from what the view says of the skin. </summary>
    public void Make(in SkinView view, float x, float y, long frame)
    {
        var half = (Size - 1) * Spacing * 0.5f;
        (x0, y0, Frame) = (x - half, y - half, frame);
        for (var j = 0; j < Size; j++)
        {
            for (var i = 0; i < Size; i++)
            {
                var k = j * Size + i;
                if (view.Under(new Vector3(0f, x0 + i * Spacing, y0 + j * Spacing), out var skin, out var faces, out _, out _, out _))
                    (height[k], facing[k]) = (skin.X, faces);
                else
                    (height[k], facing[k]) = (float.NaN, 1f);
            }
        }
    }

    /// <summary> The skin's height and how much it faces out at a point beside the top; false off the grid or where it does not say. </summary>
    public bool At(float x, float y, out float h, out float f)
    {
        (h, f) = (0f, 1f);
        var (u, v) = ((x - x0) / Spacing, (y - y0) / Spacing);
        if (!(u >= 0f && v >= 0f && u < Size - 1 && v < Size - 1))
            return false;

        var (i, j) = ((int)u, (int)v);
        var (s, t) = (u - i, v - j);
        var k = j * Size + i;
        var (a, b, c, d) = (height[k], height[k + 1], height[k + Size], height[k + Size + 1]);
        if (!float.IsFinite(a + b + c + d))
            return false;

        h = (a * (1f - s) + b * s) * (1f - t) + (c * (1f - s) + d * s) * t;
        f = (facing[k] * (1f - s) + facing[k + 1] * s) * (1f - t) + (facing[k + Size] * (1f - s) + facing[k + Size + 1] * s) * t;
        return true;
    }
}
