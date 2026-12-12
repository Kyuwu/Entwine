using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Entwine.Deform;

/// <summary> Something fingers close onto: how far a point is above its skin, below zero inside. </summary>
internal interface IGripSurface
{
    float Distance(Vector3 point);

    /// <summary> Whether a point is at most <paramref name="distance"/> above the skin: as <see cref="Distance"/>, but it may stop looking as soon as it knows. </summary>
    bool Within(Vector3 point, float distance);

    /// <summary> Leaves out what lies further than <paramref name="reach"/> from a point, for a finger that cannot get further from there. </summary>
    void Keep(Vector3 centre, float reach);
}

/// <summary>
/// What a holding hand has under it, as far as its fingers need to know: a ball (a breast, a buttock, a shoulder),
/// a limb (an arm, a thigh, the waist seen from its side) or something flat. Any space will do, as long as the
/// fingers are given in the same one.
/// </summary>
internal struct GripSurface : IGripSurface
{
    /// <summary> The point on the skin under the middle of the palm, and the way the skin faces there (unit length). </summary>
    public Vector3 Point, Normal;

    /// <summary> The radius of the ball, or of the limb. 0 for something flat. </summary>
    public float Round;

    /// <summary> For a limb: the way it runs, unit length, at a right angle to <see cref="Normal"/>. Zero for a ball or something flat. </summary>
    public Vector3 Axis;

    /// <summary>
    /// For a ball: how far it stands out from the body it is part of. Everything further in than this under the palm
    /// is body as well, so fingers do not go round a ball that is half sunk in a chest. 0 or less: a ball on its own.
    /// </summary>
    public float Floor;

    /// <summary>
    /// For something that stands on the ground, as a foot: a point of the ground and the way up from it (unit length).
    /// Nothing goes below the ground, whatever the shape above. Zero up: no ground.
    /// </summary>
    public Vector3 Ground, Up;

    /// <summary>
    /// Where a measured place's outer skin is (see <see cref="SkinProfile"/>), the one before it while a new one comes in,
    /// and that of the place beside it on the same body (the other breast): the skin is wherever the shape above or these
    /// say it is furthest out. None by default.
    /// </summary>
    public SkinView Skin, SkinWas, Twin;

    /// <summary> How much the measured outer skin counts here, 0 to 1, the one before it included. </summary>
    public readonly float SkinShare => Skin.Profile == null ? 0f : Math.Clamp(Skin.Share + (SkinWas.Profile != null ? SkinWas.Share : 0f), 0f, 1f);

    /// <summary> How far a point is above the skin; below zero, inside the body. </summary>
    public readonly float Distance(Vector3 point)
    {
        var shape = ShapeDistance(point);
        var distance = Up != Vector3.Zero ? MathF.Min(shape, Vector3.Dot(point - Ground, Up)) : shape;
        return Skin.Profile == null ? distance : OnSkin(distance, point);
    }

    /// <summary> As far out as the measured outer skin says, where it says further out than <paramref name="distance"/>. </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private readonly float OnSkin(float distance, Vector3 point)
    {
        distance = Skin.Union(distance, point);
        if (SkinWas.Profile != null)
            distance = SkinWas.Union(distance, point);
        return Twin.Profile != null ? Twin.Union(distance, point) : distance;
    }

    private readonly float ShapeDistance(Vector3 point)
    {
        var above = Vector3.Dot(point - Point, Normal);
        if (!(Round > 1e-5f))
            return above;

        var from = point - (Point - Normal * Round);
        if (Axis != Vector3.Zero)
            return (from - Axis * Vector3.Dot(from, Axis)).Length() - Round;

        var ball = from.Length() - Round;
        return Floor > 0f ? MathF.Min(ball, above + Floor) : ball;
    }

    public readonly bool Within(Vector3 point, float distance) => Distance(point) <= distance;

    public void Keep(Vector3 centre, float reach)
    {
    }
}

/// <summary>
/// Another hand, as the fingers of the hand that holds it find it: its palm a slab as thick as a hand round a core
/// from the wrist to the knuckles, and its thumb and fingers, round pieces from joint to joint. Any space will do, as
/// for <see cref="GripSurface"/>.
/// </summary>
internal struct HandSurface : IGripSurface
{
    /// <summary> The palm's core: two corners at the wrist, then the little finger's and the index finger's knuckles. </summary>
    public Vector3 WristA, WristB, KnuckleA, KnuckleB;

    /// <summary> How far the palm's skin is from its core: half the hand's thickness. </summary>
    public float PalmRound;

    /// <summary> Round pieces of thumb and fingers, each from one end to the next: <see cref="Pieces"/> of them, and how thick they are about their middle line. </summary>
    public PieceEnds Ends;
    public int Pieces;
    public float PieceRound;

    /// <summary> The palm's core laid out from a wrist and its knuckles, narrower at the wrist (<see cref="WristShare"/>). </summary>
    public static HandSurface Of(Vector3 wrist, Vector3 index, Vector3 little, float palmRound, float pieceRound)
    {
        var half = (index - little) * 0.5f;
        var surface = new HandSurface { WristA = wrist + half * WristShare, WristB = wrist - half * WristShare, KnuckleA = little, KnuckleB = index, PalmRound = palmRound, PieceRound = pieceRound };
        surface.PalmMiddle = (surface.WristA + surface.WristB + surface.KnuckleA + surface.KnuckleB) * 0.25f;
        var normal = Vector3.Cross(surface.KnuckleB - surface.WristB, surface.KnuckleA - surface.WristA);
        surface.PalmNormal = normal.LengthSquared() > 1e-14f ? Vector3.Normalize(normal) : Vector3.Zero;
        float Off(Vector3 corner) => MathF.Abs(Vector3.Dot(corner - surface.PalmMiddle, surface.PalmNormal));
        surface.PalmWarp = MathF.Max(MathF.Max(Off(surface.WristA), Off(surface.WristB)), MathF.Max(Off(surface.KnuckleA), Off(surface.KnuckleB)));
        surface.PalmReach = MathF.Max(MathF.Max(Vector3.Distance(surface.PalmMiddle, surface.WristA), Vector3.Distance(surface.PalmMiddle, surface.WristB)),
                                      MathF.Max(Vector3.Distance(surface.PalmMiddle, surface.KnuckleA), Vector3.Distance(surface.PalmMiddle, surface.KnuckleB))) + palmRound;
        return surface;
    }

    /// <summary> Every point of the palm lies within <see cref="PalmReach"/> of here, and within <see cref="PalmWarp"/> of the plane through here at a right angle to <see cref="PalmNormal"/>: what is further off is not looked at closely. </summary>
    public Vector3 PalmMiddle, PalmNormal;
    public float PalmReach, PalmWarp;

    /// <summary> How wide a palm is at the wrist, as a share of how wide it is at the knuckles. </summary>
    public const float WristShare = 0.6f;

    /// <summary> Adds a round piece from one point to another, while there is room. </summary>
    public void Add(Vector3 from, Vector3 to)
    {
        if (Pieces >= PieceEnds.Length / 2)
            return;
        Ends[2 * Pieces] = from;
        Ends[2 * Pieces + 1] = to;
        Pieces++;
    }

    /// <summary> The palm lies further off than anything looked for: only the pieces count. </summary>
    public bool PalmOut;

    public void Keep(Vector3 centre, float reach)
    {
        PalmOut = PalmDistance(centre) > reach;
        var kept = 0;
        for (var i = 0; i < Pieces; i++)
        {
            var (a, b) = (Ends[2 * i], Ends[2 * i + 1]);
            if (Segment(centre, a, b) - PieceRound > reach)
                continue;
            (Ends[2 * kept], Ends[2 * kept + 1]) = (a, b);
            kept++;
        }

        Pieces = kept;
    }

    public readonly bool Within(Vector3 point, float distance)
    {
        var reach = PalmReach + distance;
        if (!PalmOut && Vector3.DistanceSquared(point, PalmMiddle) <= reach * reach
            && MathF.Abs(Vector3.Dot(point - PalmMiddle, PalmNormal)) - PalmWarp - PalmRound <= distance && PalmDistance(point) <= distance)
            return true;

        for (var i = 0; i < Pieces; i++)
        {
            var (a, b) = (Ends[2 * i], Ends[2 * i + 1]);
            var near = 0.5f * Vector3.Distance(a, b) + PieceRound + distance;
            if (Vector3.DistanceSquared(point, (a + b) * 0.5f) <= near * near && Segment(point, a, b) - PieceRound <= distance)
                return true;
        }

        return false;
    }

    private readonly float PalmDistance(Vector3 point)
        => MathF.Min(Vector3.Distance(point, ClosestOnTriangle(point, WristA, WristB, KnuckleA)),
                     Vector3.Distance(point, ClosestOnTriangle(point, WristA, KnuckleA, KnuckleB))) - PalmRound;

    public readonly float Distance(Vector3 point)
    {
        var d = PalmDistance(point);
        for (var i = 0; i < Pieces; i++)
            d = MathF.Min(d, Segment(point, Ends[2 * i], Ends[2 * i + 1]) - PieceRound);
        return d;
    }

    private static float Segment(Vector3 p, Vector3 a, Vector3 b)
    {
        var ab = b - a;
        var length = ab.LengthSquared();
        var t = length < 1e-14f ? 0f : Math.Clamp(Vector3.Dot(p - a, ab) / length, 0f, 1f);
        return Vector3.Distance(p, a + ab * t);
    }

    /// <summary> The point of a triangle closest to a point (as in Ericson, Real-Time Collision Detection, 5.1.5). </summary>
    private static Vector3 ClosestOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        var ab = b - a;
        var ac = c - a;
        var ap = p - a;
        var d1 = Vector3.Dot(ab, ap);
        var d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0f && d2 <= 0f)
            return a;

        var bp = p - b;
        var d3 = Vector3.Dot(ab, bp);
        var d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0f && d4 <= d3)
            return b;

        var vc = d1 * d4 - d3 * d2;
        if (vc <= 0f && d1 >= 0f && d3 <= 0f)
            return a + ab * (d1 / (d1 - d3));

        var cp = p - c;
        var d5 = Vector3.Dot(ab, cp);
        var d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0f && d5 <= d6)
            return c;

        var vb = d5 * d2 - d1 * d6;
        if (vb <= 0f && d2 >= 0f && d6 <= 0f)
            return a + ac * (d2 / (d2 - d6));

        var va = d3 * d6 - d5 * d4;
        if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f)
            return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));

        var denominator = 1f / (va + vb + vc);
        return a + ab * (vb * denominator) + ac * (vc * denominator);
    }
}

/// <summary>
/// How the fingers of a holding hand close: each joint as far as it takes for the finger to lie on what is under
/// it, and no further than a finger bends. Pure maths, no game types.
/// </summary>
internal static class HandGrip
{
    /// <summary> As many joints as a finger has at the most. </summary>
    public const int Joints = 3;

    /// <summary> How many points along each piece of a finger are kept out of the skin, its far end the last. </summary>
    private const int Samples = 3;

    /// <summary> One number per joint of five fingers (thumb first), then how far the thumb turns away from the fingers. </summary>
    public const int Slots = 5 * Joints + 1;

    /// <summary> Where in such a list the thumb's turn away from the fingers is. </summary>
    public const int ThumbApartSlot = 5 * Joints;

    /// <summary>
    /// How far each joint of a finger bends, in degrees, base joint first: back from straight at the least, closed at
    /// the most. A knuckle goes a little past straight; the two joints after it do not.
    /// </summary>
    public static float Least(int joint) => joint == 0 ? -20f : 0f;

    /// <inheritdoc cref="Least"/>
    public static float Most(int joint) => joint switch { 0 => 80f, 1 => 100f, _ => 70f };

    /// <summary> The same for the thumb, counted from where the animation has it: its own pose at rest is not straight. </summary>
    public static float ThumbLeast(int joint) => joint == 0 ? -15f : -5f;

    /// <inheritdoc cref="ThumbLeast"/>
    public static float ThumbMost(int joint) => joint == 0 ? 45f : 65f;

    /// <summary> How far apart from the fingers a holding thumb lies, seen flat on the palm, in degrees; and the most it is turned to get there. </summary>
    public const float ThumbApart = 55f, ThumbTurnMost = 40f;

    /// <summary> How far each finger spreads from the middle finger in a hold, in degrees: index, middle, ring, little. </summary>
    public static float Spread(int finger) => finger switch { 1 => 6f, 3 => 5f, 4 => 11f, _ => 0f };

    /// <summary> How far above the skin a finger's bone lies when its pad is on it, as a share of the hand's length (wrist to the middle finger's base). </summary>
    public const float PadShare = 0.07f;

    private const float Degree = DeformMath.RadiansPerDegree;

    /// <summary>
    /// The line a joint of a finger turns about to close toward the palm: at a right angle to the way its part of the
    /// finger points and to the way the palm faces. <paramref name="hinge"/> is the same for the joint before it
    /// (zero for the first): a finger closes one way round all along, also where a part of it has come round so far
    /// that it points at the palm or past it, and the two alone would say the other way round, or nothing.
    /// </summary>
    public static Vector3 Hinge(Vector3 direction, Vector3 palm, Vector3 hinge)
    {
        var axis = Vector3.Cross(direction, palm);
        if (axis.LengthSquared() < 0.01f * direction.LengthSquared() * palm.LengthSquared())
            return hinge;

        axis = Vector3.Normalize(axis);
        return hinge != Vector3.Zero && Vector3.Dot(axis, hinge) < 0f ? -axis : axis;
    }

    /// <summary>
    /// Works out how far each joint of one finger closes so that the finger lies on the surface: every part of it
    /// goes down until its far end is a pad's thickness above the skin, within what the joint can do. The rest of
    /// the finger past that part is taken as straight as it can be meanwhile, so a part never goes down so far that
    /// what comes after it would have to bend backward to stay out of the skin. A joint that cannot get its part
    /// down to the skin closes as far as it goes, as a hand closes round something thin.
    /// </summary>
    /// <param name="points"> Where the finger's joints are now, base joint first, and its tip last: one more than it has joints. </param>
    /// <param name="palm"> The way the palm faces, unit length: joints close toward it. </param>
    /// <param name="fingers"> The way the hand's fingers point when they are straight, unit length: what the base joint's bend is counted from. Zero: counted from where it is. </param>
    /// <param name="pad"> How far above the skin the bone lies when the finger's pad is on it. </param>
    /// <param name="thumb"> The thumb: its limits are counted from where it is, and the rest of it is taken as it is. </param>
    /// <param name="angles"> How far each joint closes from where it is now, in radians; below zero opens it. One per joint. </param>
    /// <param name="thumbOpen"> For a thumb: how much further than <see cref="ThumbLeast"/> its first joint may open, in degrees, to get out of what is under it. </param>
    /// <param name="reach"> For a finger: the share of <see cref="Most"/> it closes to where nothing comes under it. </param>
    /// <param name="thumbReach"> The same for a thumb, of <see cref="ThumbMost"/>: 0 closes it no further than the animation has it. </param>
    /// <param name="hints"> How far each joint was closed a moment ago, in radians, to look from; empty to look from as far open as it goes. </param>
    /// <param name="along"> Keep points all along each piece out of the skin, not only its far end: for something with edges or thin parts, which a piece could otherwise cut through. </param>
    /// <param name="fingerOpen"> For a finger: how much further than <see cref="Least"/> it may open, in degrees, at its base joint (and a third of that at the others), pressed back by what is under it. </param>
    public static void Wrap<TSurface>(ReadOnlySpan<Vector3> points, Vector3 palm, Vector3 fingers, in TSurface surface, float pad, bool thumb, Span<float> angles,
        float thumbOpen = 0f, float reach = 1f, ReadOnlySpan<float> hints = default, bool along = false, float thumbReach = 1f, float fingerOpen = 0f)
        where TSurface : struct, IGripSurface
    {
        var joints = Math.Min(points.Length - 1, Math.Min(angles.Length, Joints));

        // Only what the finger can get to from its base counts.
        var body = surface;
        var whole = 0f;
        for (var k = 0; k < joints; k++)
            whole += (points[k + 1] - points[k]).Length();
        body.Keep(points[0], whole + pad + 1e-4f);
        Span<Vector3> at = stackalloc Vector3[Joints + 1];
        Span<float> lengths = stackalloc float[Joints];
        var samples = along ? Samples : 1;
        Span<Vector3> rest = stackalloc Vector3[Samples * Joints];
        for (var k = 0; k <= joints; k++)
            at[k] = points[k];
        for (var k = 0; k < joints; k++)
            lengths[k] = (points[k + 1] - points[k]).Length();

        var hinge = Vector3.Zero;
        for (var k = 0; k < joints; k++)
        {
            angles[k] = 0f;
            var part = at[k + 1] - at[k];
            var length = part.Length();
            if (length < 1e-6f)
                continue;

            var direction = part / length;
            var axis = Hinge(direction, palm, hinge);
            if (axis == Vector3.Zero)
                continue;

            hinge = axis;

            // How far the joint is bent already, so that what is added stays within what it can do.
            var bent = 0f;
            if (!thumb)
            {
                var before = k == 0 ? fingers : at[k] - at[k - 1];
                before -= axis * Vector3.Dot(before, axis);
                var flat = direction - axis * Vector3.Dot(direction, axis);
                if (before.LengthSquared() > 1e-10f && flat.LengthSquared() > 1e-10f)
                    bent = HandShape.Signed(Vector3.Normalize(before), Vector3.Normalize(flat), axis);
            }

            var low = (thumb ? ThumbLeast(k) - (k == 0 ? thumbOpen : 0f) : Least(k) - (k == 0 ? fingerOpen : fingerOpen / 3f)) * Degree - bent;
            var high = (thumb ? ThumbMost(k) * thumbReach : Most(k) * reach) * Degree - bent;
            if (high < low)
                (low, high) = (high, low);

            // The part's own end, and everything after it: for a finger straight on from the part, for a thumb as it is.
            // With along, points along each piece as well: a piece whose two ends lie on either side of an edge, or of
            // something thin, would otherwise cut through it.
            var count = 0;
            var gone = 0f;
            for (var j = k; j < joints; j++)
            {
                for (var q = 1; q <= samples; q++)
                {
                    var share = q / (float)samples;
                    rest[count++] = thumb ? Vector3.Lerp(at[j], at[j + 1], share) - at[k] : direction * (gone + share * lengths[j]);
                }

                gone += lengths[j];
            }

            var joint = at[k];
            var ends = rest[..count];

            // From as far open as it goes, closing until something of it comes down onto the skin. Given where the
            // joint was a moment ago, from there instead: opening first if that is in the skin now.
            var start = k < hints.Length && float.IsFinite(hints[k]) ? Math.Clamp(hints[k], low, high) : low;
            var hinted = k < hints.Length && float.IsFinite(hints[k]);
            const float step = 3f * Degree, fine = 0.5f * Degree;
            float found;
            if (Touches(ends, joint, axis, start, body, pad))
            {
                // A finger that was on the skin a moment ago is mostly still about there.
                if (hinted && start - fine > low && !Touches(ends, joint, axis, start - fine, body, pad))
                {
                    found = start - fine;
                }
                else
                {
                    var (open, closed) = (start, start);
                    while (open > low && Touches(ends, joint, axis, open, body, pad))
                        (closed, open) = (open, MathF.Max(open - step, low));
                    found = open <= low && Touches(ends, joint, axis, low, body, pad) ? low : Settle(ends, joint, axis, open, closed, body, pad, along ? 9 : 16);
                }
            }
            else if (hinted && start + fine < high && Touches(ends, joint, axis, start + fine, body, pad))
            {
                found = start;
            }
            else
            {
                found = high;
                var last = start;
                for (var angle = MathF.Min(start + step, high); last < high; angle = MathF.Min(angle + step, high))
                {
                    if (Touches(ends, joint, axis, angle, body, pad))
                    {
                        found = Settle(ends, joint, axis, last, angle, body, pad, along ? 9 : 16);
                        break;
                    }

                    last = angle;
                }
            }

            angles[k] = found;
            Bend(at[..(joints + 1)], k, axis, found);
        }
    }

    /// <summary> Between an angle that keeps a finger out of the skin and one that does not, where it comes down onto it: on the side that is still above the skin, on it, never in it. </summary>
    private static float Settle<TSurface>(ReadOnlySpan<Vector3> ends, Vector3 joint, Vector3 axis, float open, float closed, in TSurface body, float pad, int halvings)
        where TSurface : struct, IGripSurface
    {
        for (var i = 0; i < halvings; i++)
        {
            var middle = 0.5f * (open + closed);
            if (Touches(ends, joint, axis, middle, body, pad))
                closed = middle;
            else
                open = middle;
        }

        return open;
    }

    /// <summary> Whether any of a few points comes down to a pad above the skin once they are turned about a joint. </summary>
    private static bool Touches<TSurface>(ReadOnlySpan<Vector3> ends, Vector3 joint, Vector3 axis, float angle, in TSurface body, float pad)
        where TSurface : struct, IGripSurface
    {
        var turn = Quaternion.CreateFromAxisAngle(axis, angle);
        foreach (var end in ends)
        {
            if (body.Within(joint + Vector3.Transform(end, turn), pad))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Closes one joint of a finger by an angle, in radians: everything past the joint turns round it, about
    /// <paramref name="axis"/> (see <see cref="Hinge"/>). <paramref name="points"/> as for <see cref="Wrap"/>; they
    /// are changed in place.
    /// </summary>
    public static void Bend(Span<Vector3> points, int joint, Vector3 axis, float angle)
    {
        if (joint + 1 >= points.Length || axis == Vector3.Zero || angle == 0f)
            return;

        var turn = Quaternion.CreateFromAxisAngle(axis, angle);
        for (var k = joint + 1; k < points.Length; k++)
            points[k] = points[joint] + Vector3.Transform(points[k] - points[joint], turn);
    }

    /// <summary>
    /// How far, in radians about the way the palm faces, a finger turns to spread from the middle finger by
    /// <paramref name="degrees"/>: away from it, whichever side of it the finger is on.
    /// </summary>
    /// <param name="direction"> The way the finger points, unit length. </param>
    /// <param name="aside"> From the middle finger's base to this finger's base. </param>
    public static float SpreadTurn(Vector3 direction, Vector3 palm, Vector3 aside, float degrees)
    {
        // Turning about the palm's direction moves the finger toward this.
        var toward = Vector3.Cross(palm, direction);
        var side = Vector3.Dot(toward, aside);
        return MathF.Abs(side) < 1e-7f ? 0f : MathF.Sign(side) * degrees * Degree;
    }

    /// <summary>
    /// How far, in radians about the way the palm faces, the thumb turns to lie apart from the fingers as a holding
    /// thumb does: until it is <see cref="ThumbApart"/> from them seen flat on the palm, and no more than
    /// <see cref="ThumbTurnMost"/>. Zero for a thumb that is that far apart already.
    /// </summary>
    public static float ThumbTurn(Vector3 thumb, Vector3 fingers, Vector3 palm)
    {
        var flatThumb = thumb - palm * Vector3.Dot(thumb, palm);
        var flatFingers = fingers - palm * Vector3.Dot(fingers, palm);
        if (flatThumb.LengthSquared() < 1e-8f || flatFingers.LengthSquared() < 1e-8f)
            return 0f;

        // Counted about the palm's direction, from the fingers to the thumb: the thumb goes on the way it is off already.
        var apart = HandShape.Signed(Vector3.Normalize(flatFingers), Vector3.Normalize(flatThumb), palm);
        var more = ThumbApart * Degree - MathF.Abs(apart);
        if (more <= 0f)
            return 0f;

        return (apart < 0f ? -1f : 1f) * MathF.Min(more, ThumbTurnMost * Degree);
    }
}

/// <summary> Room for the ends of a hand's round pieces: two for each of its thumb's and fingers' pieces. </summary>
[InlineArray(Length)]
internal struct PieceEnds
{
    public const int Length = 32;
    private Vector3 first;
}
