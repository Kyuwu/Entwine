using System;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> Something upright behind a flat thing, as the wall a bench stands against: a point of it and the way it faces along the ground; none with no facing. </summary>
public readonly record struct WallBehind(Vector3 At, Vector3 Out)
{
    public bool Any => Out != Vector3.Zero;
}

/// <summary> A spot on a thing in the world (furniture, a wall, the ground): the point, the way the surface faces there, turned toward whoever looks, and how far along the ray it is. </summary>
public readonly record struct WorldSpot(Vector3 Point, Vector3 Normal, float Distance, ulong Material, bool ByCorners)
{
    /// <summary> What stands behind it, where that was looked for: a body bowing over the spot keeps its head off it. </summary>
    public WallBehind Wall { get; init; }

    /// <summary> How far something flat goes on from the spot toward the body before it ends, in metres, where that was looked for: an arm does not go through that much of it. </summary>
    public float Edge { get; init; }

    /// <summary> How far the surface tips from lying flat, in degrees: 0 a floor, 90 a wall, more than that the underside of something. </summary>
    public float Tilt => MathF.Acos(Math.Clamp(Normal.Y, -1f, 1f)) / DeformMath.RadiansPerDegree;

    /// <summary> The surface in one word, by how it tips. </summary>
    public string Kind => Tilt < WorldProbe.FloorTo ? "floor" : Tilt < WorldProbe.SlopeTo ? "slope" : Tilt < WorldProbe.WallTo ? "wall" : "underside";
}

/// <summary> Finds the spot a ray meets on a thing, or says why there is none. No game types: the ray is handed in, so checks can hand in planes. </summary>
public static class WorldProbe
{
    /// <summary> What a ray met, as the game gives it: the point, the facing it names, the corners of the flat piece met, and what it is made of. </summary>
    public readonly record struct Met(Vector3 Point, Vector3 Normal, Vector3 A, Vector3 B, Vector3 C, ulong Material);

    /// <summary> A ray from a point along a way of length one, no further than a reach; null when it meets nothing. </summary>
    public delegate Met? Ray(Vector3 from, Vector3 way, float reach);

    /// <summary> How far a ray looks, and how near its start a spot may be, in metres. </summary>
    public const float Reach = 60f, Nearest = 0.05f;

    /// <summary> A surface seen flatter than this (the cosine between the ray and the facing) is an edge: no spot. About 4 degrees. </summary>
    public const float EdgeOn = 0.07f;

    /// <summary> Up to these tilts, in degrees, a surface is a floor, a slope, a wall. </summary>
    public const float FloorTo = 20f, SlopeTo = 65f, WallTo = 115f;

    /// <summary> The spot the ray meets; null when found, else why not in a few words.
    /// The facing is the one the ray's answer names, or worked out from the corners when it names none, and always turned toward the ray's start. </summary>
    public static string? Find(Ray ray, Vector3 from, Vector3 way, out WorldSpot spot, float reach = Reach)
    {
        spot = default;
        var length = way.Length();
        if (!(length > 1e-4f) || !float.IsFinite(length) || !Finite(from))
            return "no ray";

        way /= length;
        if (ray(from, way, reach) is not { } met || !Finite(met.Point))
            return "nothing there";

        var along = Vector3.Dot(met.Point - from, way);
        if (along < Nearest || along > reach + 0.01f)
            return "nothing there";

        var normal = met.Normal;
        var byCorners = !(Finite(normal) && normal.LengthSquared() > 0.25f);
        if (byCorners)
            normal = Vector3.Cross(met.B - met.A, met.C - met.A);

        var size = normal.Length();
        if (!float.IsFinite(size) || size < 1e-9f)
            return "no facing";

        normal /= size;
        var facing = Vector3.Dot(normal, way);
        if (MathF.Abs(facing) < EdgeOn)
            return "edge on";

        spot = new WorldSpot(met.Point, facing > 0f ? -normal : normal, along, met.Material, byCorners);
        return null;
    }

    /// <summary> Two ways of length one lying in a surface: one as near the wanted way as the surface lets it be, the other across it. </summary>
    public static void Lay(Vector3 normal, Vector3 wanted, out Vector3 along, out Vector3 across)
    {
        along = wanted - normal * Vector3.Dot(wanted, normal);
        if (!(along.LengthSquared() > 1e-6f))
        {
            var other = MathF.Abs(normal.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
            along = other - normal * Vector3.Dot(other, normal);
        }

        along = Vector3.Normalize(along);
        across = Vector3.Cross(normal, along);
    }

    /// <summary> The second of two limbs: how far out its short ray starts, how far from the wanted point the spot may be, and how near its facing must be (a cosine, about 32 degrees). </summary>
    public const float NearAbove = 0.25f, NearMost = 0.12f, NearFacing = 0.85f;

    /// <summary> With Auto: up to this share of a leg above the soles a spot is for a foot, from this share up for a hand. </summary>
    public const float FootUpTo = 0.22f, HandFrom = 0.9f;

    /// <summary> True where a point is on the right limb's side of the line between where the two limbs come from (shoulders or hips). </summary>
    public static bool RightOf(Vector3 point, Vector3 right, Vector3 left)
    {
        var side = right - left;
        side.Y = 0f;
        return Vector3.Dot(point - (right + left) * 0.5f, side) >= 0f;
    }

    /// <summary> With both limbs: where the second goes for a spot the first is put on, mirrored across the body's middle;
    /// where that would bring the two nearer than the limbs are wide, as wide apart instead, the second to its own side. </summary>
    public static void Twin(Vector3 point, Vector3 normal, Vector3 right, Vector3 left, bool pointRight, out Vector3 twin, out Vector3 twinNormal)
    {
        var side = right - left;
        side.Y = 0f;
        var width = side.Length();
        side = width > 1e-4f ? side / width : Vector3.UnitX;
        var off = Vector3.Dot(point - (right + left) * 0.5f, side);
        var sign = pointRight ? 1f : -1f;
        if (2f * sign * off >= width)
        {
            (twin, twinNormal) = (point - 2f * off * side, normal - 2f * Vector3.Dot(normal, side) * side);
            return;
        }

        (twin, twinNormal) = (point - sign * width * side, normal);
    }

    /// <summary> The spot a short ray finds near a point, going in against a facing: for the second of two limbs. Null when found, else why not. </summary>
    public static string? FindNear(Ray ray, Vector3 near, Vector3 normal, out WorldSpot spot)
    {
        var why = Find(ray, near + normal * NearAbove, -normal, out spot, 2f * NearAbove);
        if (why != null)
            return why;
        if (Vector3.Distance(spot.Point, near) <= NearMost && Vector3.Dot(spot.Normal, normal) >= NearFacing)
            return null;

        spot = default;
        return "nothing there";
    }

    /// <summary> Whether a ray passes within a distance of a piece of line in front of its start, and how far along the ray it comes nearest. The way is of length one. </summary>
    public static bool Passes(Vector3 from, Vector3 way, Vector3 a, Vector3 b, float radius, out float along)
    {
        along = float.PositiveInfinity;
        var piece = b - a;
        var w = from - a;
        var (vv, uv, wu, wv) = (Vector3.Dot(piece, piece), Vector3.Dot(way, piece), Vector3.Dot(w, way), Vector3.Dot(w, piece));
        var flat = vv - uv * uv;
        var s = flat > 1e-9f ? Math.Clamp((wv - wu * uv) / flat, 0f, 1f) : 0f;
        var t = MathF.Max(s * uv - wu, 0f);
        s = vv > 1e-12f ? Math.Clamp(Vector3.Dot(w + way * t, piece) / vv, 0f, 1f) : 0f;
        t = MathF.Max(s * uv - wu, 0f);
        if (!(Vector3.Distance(from + way * t, a + piece * s) <= radius))
            return false;

        along = t;
        return true;
    }

    /// <summary> With Auto, which limb a spot on a thing is for by its height above the soles: 1 a foot, -1 a hand, 0 whichever gets there (a hand first). </summary>
    public static int FootOrHand(float above, float leg)
        => !(leg > 0.1f) || !float.IsFinite(above) ? 0 : above <= FootUpTo * leg ? 1 : above >= HandFrom * leg ? -1 : 0;

    /// <summary> Where a ray from outside first meets a box, with the facing of the side it comes in by; null when it misses, starts inside, or meets it
    /// beyond reach. The box is a matrix whose first three rows are its sides' ways and whose last row is its middle, and half its size along each side. </summary>
    public static Met? Box(Vector3 from, Vector3 way, float reach, Matrix4x4 box, Vector3 half)
    {
        var middle = box.Translation;
        var (enter, leave, side) = (float.NegativeInfinity, float.PositiveInfinity, Vector3.Zero);
        for (var i = 0; i < 3; i++)
        {
            var axis = i == 0 ? new Vector3(box.M11, box.M12, box.M13) : i == 1 ? new Vector3(box.M21, box.M22, box.M23) : new Vector3(box.M31, box.M32, box.M33);
            var length = axis.Length();
            var size = (i == 0 ? half.X : i == 1 ? half.Y : half.Z) * length;
            if (!(length > 1e-6f) || !(size >= 0f) || !float.IsFinite(size))
                return null;

            axis /= length;
            var (off, speed) = (Vector3.Dot(from - middle, axis), Vector3.Dot(way, axis));
            if (MathF.Abs(speed) < 1e-7f)
            {
                // Running alongside two of its sides: the ray meets the box only from between them.
                if (MathF.Abs(off) > size)
                    return null;

                continue;
            }

            var sign = speed > 0f ? 1f : -1f;
            var near = (-sign * size - off) / speed;
            leave = MathF.Min(leave, (sign * size - off) / speed);
            if (near > enter)
                (enter, side) = (near, -sign * axis);
        }

        if (!(enter <= leave) || enter < 0f || enter > reach || side == Vector3.Zero)
            return null;

        return new Met(from + way * enter, side, default, default, default, 0);
    }

    /// <summary> What a hit is made of, in bits: what the pointer meets, and what only stops a body, as placed furniture does. </summary>
    public const ulong CursorBit = 0x4000, BodyBit = 0x2000;

    /// <summary> How many unseen walls a ray looks through, and how far past one it goes on, in metres. </summary>
    private const int UnseenMost = 4;
    private const float UnseenPast = 0.01f;

    /// <summary> A wall that stops a body at a zone's edge and is not drawn: not met by the pointer, and marked as one in its low bits. </summary>
    public static bool Unseen(ulong material) => (material & CursorBit) == 0 && ((material & 0x1F) == 0x11 || (material & 0x410) == 0x410);

    /// <summary> What a ray first meets that can be seen: an unseen wall is looked through, a few of them at the most. </summary>
    public static Met? Seen(Ray ray, Vector3 from, Vector3 way, float reach)
    {
        var gone = 0f;
        for (var i = 0; i <= UnseenMost && gone < reach; i++)
        {
            var hit = ray(from + way * gone, way, reach - gone);
            if (hit is not { } met || !Unseen(met.Material))
                return hit;

            var on = Vector3.Dot(met.Point - from, way) + UnseenPast;
            if (!(on > gone))
                return null;

            gone = on;
        }

        return null;
    }

    /// <summary> Whether a point is inside a box (see <see cref="Box"/>). </summary>
    public static bool BoxHolds(Matrix4x4 box, Vector3 half, Vector3 point)
    {
        var off = point - box.Translation;
        for (var i = 0; i < 3; i++)
        {
            var axis = i == 0 ? new Vector3(box.M11, box.M12, box.M13) : i == 1 ? new Vector3(box.M21, box.M22, box.M23) : new Vector3(box.M31, box.M32, box.M33);
            var length = axis.Length();
            if (!(length > 1e-6f) || MathF.Abs(Vector3.Dot(off, axis / length)) > (i == 0 ? half.X : i == 1 ? half.Y : half.Z) * length)
                return false;
        }

        return true;
    }

    /// <summary> How high a box's lowest corner is in the world. </summary>
    public static float BoxLowest(Matrix4x4 box, Vector3 half)
        => box.Translation.Y - MathF.Abs(box.M12) * half.X - MathF.Abs(box.M22) * half.Y - MathF.Abs(box.M32) * half.Z;

    /// <summary> Of the game's own surface and a furnishing's box, the one a limb touches: the nearer, but the game's where it is no more than
    /// <paramref name="behind"/> metres behind the box, as that is the real side of the furnishing. </summary>
    public static Met? Touched(Met? game, Met? box, Vector3 from, Vector3 way, float behind)
    {
        if (box is not { } b)
            return game;
        if (game is not { } g)
            return b;

        return Vector3.Dot(b.Point - from, way) < Vector3.Dot(g.Point - from, way) - behind ? b : g;
    }

    /// <summary> A box is near the shape in it only where there is little room between them: up to this long on every side, or this thin on one, in metres. </summary>
    public const float BoxSmall = 0.6f, BoxThin = 0.12f;

    /// <summary> A small box this tall, in metres, and this many times taller than it is wide goes round a lamp or a plant: mostly air. </summary>
    private const float BoxTall = 0.3f, BoxSlender = 2f;

    /// <summary> Whether a box is near the shape in it: a small thing, or a flat one such as a rug or a board. Round a big hollow piece or a lamp it is mostly air. </summary>
    public static bool BoxClose(Matrix4x4 box, Vector3 half)
    {
        var (a, b, c) = (new Vector3(box.M11, box.M12, box.M13), new Vector3(box.M21, box.M22, box.M23), new Vector3(box.M31, box.M32, box.M33));
        var (x, y, z) = (2f * half.X * a.Length(), 2f * half.Y * b.Length(), 2f * half.Z * c.Length());
        if (MathF.Min(x, MathF.Min(y, z)) <= BoxThin)
            return true;

        // How tall it stands, by the side that is most upright, and how wide it is across that.
        var (upX, upY, upZ) = (MathF.Abs(a.Y) / a.Length(), MathF.Abs(b.Y) / b.Length(), MathF.Abs(c.Y) / c.Length());
        var (tall, wide) = upX > upY && upX > upZ ? (x, MathF.Max(y, z)) : upZ > upY ? (z, MathF.Max(x, y)) : (y, MathF.Max(x, z));
        return MathF.Max(tall, wide) <= BoxSmall && !(tall > BoxTall && tall > BoxSlender * wide);
    }

    /// <summary> Whether a box the game gives is one to trust: every number finite, no half longer than 30 m, and bigger than a point. </summary>
    public static bool BoxFits(Matrix4x4 box, Vector3 half)
        => float.IsFinite(box.M11 + box.M12 + box.M13 + box.M21 + box.M22 + box.M23 + box.M31 + box.M32 + box.M33)
           && Finite(box.Translation) && Finite(half) && half.X >= 0f && half.Y >= 0f && half.Z >= 0f
           && MathF.Max(half.X, MathF.Max(half.Y, half.Z)) is > 0.01f and <= 30f;

    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
