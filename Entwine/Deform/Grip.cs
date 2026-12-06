using System;
using System.Numerics;

namespace Entwine.Deform;

/// <summary>
/// What a holding hand has under it, as far as its fingers need to know: a ball (a breast, a buttock, a shoulder),
/// a limb (an arm, a thigh, the waist seen from its side) or something flat. Any space will do, as long as the
/// fingers are given in the same one.
/// </summary>
internal struct GripSurface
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

    /// <summary> How far a point is above the skin; below zero, inside the body. </summary>
    public readonly float Distance(Vector3 point)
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
}

/// <summary>
/// How the fingers of a holding hand close: each joint as far as it takes for the finger to lie on what is under
/// it, and no further than a finger bends. Pure maths, no game types.
/// </summary>
internal static class HandGrip
{
    /// <summary> As many joints as a finger has at the most. </summary>
    public const int Joints = 3;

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
    public static void Wrap(ReadOnlySpan<Vector3> points, Vector3 palm, Vector3 fingers, in GripSurface surface, float pad, bool thumb, Span<float> angles)
    {
        var joints = Math.Min(points.Length - 1, Math.Min(angles.Length, Joints));
        var body = surface;
        Span<Vector3> at = stackalloc Vector3[Joints + 1];
        Span<float> lengths = stackalloc float[Joints];
        Span<Vector3> rest = stackalloc Vector3[Joints];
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

            var low = (thumb ? ThumbLeast(k) : Least(k)) * Degree - bent;
            var high = (thumb ? ThumbMost(k) : Most(k)) * Degree - bent;
            if (high < low)
                (low, high) = (high, low);

            // The part's own end, and everything after it: for a finger straight on from the part, for a thumb as it is.
            var count = 0;
            var along = 0f;
            for (var j = k; j < joints; j++)
            {
                along += lengths[j];
                rest[count++] = thumb ? at[j + 1] - at[k] : direction * along;
            }

            var joint = at[k];
            var ends = rest[..count];

            // From as far open as it goes, closing until something of it comes down onto the skin.
            var found = high;
            var last = low;
            if (Above(ends, joint, axis, low, body, pad) <= 0f)
            {
                found = low;
            }
            else
            {
                const float step = 3f * Degree;
                for (var angle = MathF.Min(low + step, high); ; angle = MathF.Min(angle + step, high))
                {
                    if (Above(ends, joint, axis, angle, body, pad) <= 0f)
                    {
                        var (open, closed) = (last, angle);
                        for (var i = 0; i < 16; i++)
                        {
                            var middle = 0.5f * (open + closed);
                            if (Above(ends, joint, axis, middle, body, pad) <= 0f)
                                closed = middle;
                            else
                                open = middle;
                        }

                        // The side that is still above the skin: on it, never in it.
                        found = open;
                        break;
                    }

                    last = angle;
                    if (angle >= high)
                        break;
                }
            }

            angles[k] = found;
            Bend(at[..(joints + 1)], k, axis, found);
        }
    }

    /// <summary> How far above the skin, less a pad, the nearest of a few points is once they are turned about a joint. </summary>
    private static float Above(ReadOnlySpan<Vector3> ends, Vector3 joint, Vector3 axis, float angle, in GripSurface body, float pad)
    {
        var turn = Quaternion.CreateFromAxisAngle(axis, angle);
        var least = float.MaxValue;
        foreach (var end in ends)
            least = MathF.Min(least, body.Distance(joint + Vector3.Transform(end, turn)) - pad);
        return least;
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
