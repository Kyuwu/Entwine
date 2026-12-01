using System;
using System.Numerics;

namespace Entwine.Deform;

/// <summary>
/// How two hands sit against each other when they hold. Pure maths, no game types.
/// </summary>
internal static class HandShape
{
    /// <summary> Half the thickness of a hand, as a share of the distance from the wrist to the middle finger's base. </summary>
    public const float HalfThickness = 0.14f;

    /// <summary> How far each finger joint closes at full grip, base joint first, in degrees. </summary>
    public static readonly float[] FingerCurl = [35f, 50f, 30f];

    /// <summary> Held hands lie across each other: their fingers are at least this many degrees apart... </summary>
    public const float CrossAtLeast = 60f;

    /// <summary> ...and at most this many, so the fingers can close around the other hand's edge. </summary>
    public const float CrossAtMost = 130f;

    /// <summary> The most a wrist bends sideways to get there, in degrees. </summary>
    public const float WristSideways = 30f;

    private const int Directions = 24;
    private const float SwapPenalty = 4f * 180f * 180f;
    private const float KeepBonus = 20000f;
    private const float Radians = MathF.PI / 180f;

    /// <summary>
    /// The direction from the first hand's palm to the second hand's palm when the two are held: the first palm
    /// faces along it, the second palm faces back along it.
    /// </summary>
    /// <remarks>
    /// A hand turns most easily around its own forearm, so the direction is looked for at a right angle to the
    /// forearms, and the one that asks the least turning of both wrists wins. Two people side by side end up with
    /// one palm facing forward and one back, one hand in front of the other; two people reaching toward each other
    /// end up as in a handshake. Directions that would have the hands swap sides, and so the arms pass through
    /// each other, count heavily against.
    /// </remarks>
    /// <param name="forearmA"> Unit direction of the first forearm, elbow to wrist. </param>
    /// <param name="palmA"> Unit direction the first palm faces before any turning. </param>
    /// <param name="forearmB"> As above for the second hand. </param>
    /// <param name="palmB"> As above for the second hand. </param>
    /// <param name="fromAToB"> From the first hand to the second as the animation has them. </param>
    /// <param name="previous"> Last frame's answer, or zero. A direction close to it is preferred, so the hold does not flip between two equally good arrangements. </param>
    public static Vector3 ContactNormal(Vector3 forearmA, Vector3 palmA, Vector3 forearmB, Vector3 palmB, Vector3 fromAToB, Vector3 previous)
    {
        // The line the hands turn around: along both forearms when they point the same way, along either when
        // they point at each other.
        var around = forearmA + forearmB;
        if (around.LengthSquared() < 0.36f)
            around = forearmA - forearmB;
        if (around.LengthSquared() < 1e-8f)
            around = Vector3.UnitY;
        around = Vector3.Normalize(around);

        var helper = MathF.Abs(around.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        var e1 = Vector3.Normalize(Vector3.Cross(around, helper));
        var e2 = Vector3.Cross(around, e1);

        // Which side each hand is on only means something while the hands are clearly apart.
        var gap = fromAToB.Length();
        var apart = gap > 1e-5f ? fromAToB / gap : Vector3.Zero;
        var sideMatters = Math.Clamp(gap / 0.05f, 0f, 1f);
        var hasPrevious = previous.LengthSquared() > 0.25f;

        const float step = 2f * MathF.PI / Directions;
        Span<float> costs = stackalloc float[Directions];
        var best = 0;
        for (var k = 0; k < Directions; k++)
        {
            var c = e1 * MathF.Cos(k * step) + e2 * MathF.Sin(k * step);
            var turnA = DeformMath.AngleDegrees(palmA, c);
            var turnB = DeformMath.AngleDegrees(palmB, -c);
            var cost = turnA * turnA + turnB * turnB;

            // The second hand belongs on the side the first palm faces.
            var wrongSide = MathF.Max(0f, -Vector3.Dot(c, apart));
            cost += SwapPenalty * sideMatters * wrongSide * wrongSide;

            // Turning the hands over to the opposite arrangement is a big move. It only happens when the
            // arrangement they have has become much the worse one, not because the other has edged ahead.
            if (hasPrevious)
                cost -= KeepBonus * DeformMath.SmoothStep(-0.5f, 0.5f, Vector3.Dot(c, previous));

            costs[k] = cost;
            if (cost < costs[best])
                best = k;
        }

        // The best direction usually lies between two of the ones tried. Fitting a curve through the best and its
        // neighbours finds it, and lets the answer change smoothly as the arms move.
        var before = costs[(best + Directions - 1) % Directions];
        var after = costs[(best + 1) % Directions];
        var bend = before - 2f * costs[best] + after;
        var shift = bend > 1e-3f ? Math.Clamp(0.5f * (before - after) / bend, -0.5f, 0.5f) : 0f;
        var angle = (best + shift) * step;
        return e1 * MathF.Cos(angle) + e2 * MathF.Sin(angle);
    }

    /// <summary>
    /// The turn that brings a palm from where it faces to where it should face, done the way a wrist does it: first
    /// around the forearm as far as that gets, then whatever small tilt is left.
    /// </summary>
    /// <param name="twist"> The part of the turn that goes around the forearm, in radians. </param>
    public static Quaternion FaceTurn(Vector3 palmNow, Vector3 palmWanted, Vector3 forearm, out float twist)
    {
        twist = 0f;
        var flatNow = palmNow - forearm * Vector3.Dot(palmNow, forearm);
        var flatWanted = palmWanted - forearm * Vector3.Dot(palmWanted, forearm);
        if (flatNow.LengthSquared() < 0.09f || flatWanted.LengthSquared() < 0.09f)
            return DeformMath.FromTo(palmNow, palmWanted);

        flatNow = Vector3.Normalize(flatNow);
        flatWanted = Vector3.Normalize(flatWanted);
        twist = MathF.Atan2(Vector3.Dot(Vector3.Cross(flatNow, flatWanted), forearm), Vector3.Dot(flatNow, flatWanted));
        var around = Quaternion.CreateFromAxisAngle(forearm, twist);
        var tilt = DeformMath.FromTo(Vector3.Normalize(Vector3.Transform(palmNow, around)), palmWanted);
        return Quaternion.Normalize(tilt * around);
    }

    /// <summary>
    /// Which way each hand's fingers should point, seen flat on the palms. Hands held palm to palm with their
    /// fingers side by side cannot close: each hand's fingers have to lie across the other hand, so they can
    /// wrap around its edge. The fingers start out along the forearms and are spread, or brought together, until
    /// they cross by a comfortable angle.
    /// </summary>
    /// <param name="contact"> From the first palm to the second, unit length. </param>
    /// <param name="forearmA"> Unit direction of the first forearm, elbow to wrist. </param>
    /// <param name="forearmB"> As above for the second hand. </param>
    /// <param name="previousA"> Last frame's answer for the first hand, or zero. Decides which way to cross while the forearms give no clear answer. </param>
    /// <param name="previousB"> As above for the second hand. </param>
    /// <returns> False when a forearm points straight at the other palm, where the fingers could point anywhere. </returns>
    public static bool Crossing(Vector3 contact, Vector3 forearmA, Vector3 forearmB, Vector3 previousA, Vector3 previousB, out Vector3 fingersA, out Vector3 fingersB)
    {
        fingersA = fingersB = Vector3.Zero;
        var a = forearmA - contact * Vector3.Dot(forearmA, contact);
        var b = forearmB - contact * Vector3.Dot(forearmB, contact);
        if (a.LengthSquared() < 0.01f || b.LengthSquared() < 0.01f)
            return false;

        a = Vector3.Normalize(a);
        b = Vector3.Normalize(b);
        var angle = Signed(a, b, contact);
        var size = MathF.Abs(angle);

        // Forearms that run side by side, or straight at each other, do not say which way round the hands
        // should cross. Keep last frame's way then; clearly angled forearms decide for themselves.
        var side = 1f;
        var hasPrevious = previousA.LengthSquared() > 0.25f && previousB.LengthSquared() > 0.25f;
        if (hasPrevious)
            side = Signed(previousA, previousB, contact) < 0f ? -1f : 1f;
        var clear = hasPrevious ? size > 20f * Radians && size < 160f * Radians : size > 3f * Radians && size < 177f * Radians;
        if (clear)
            side = angle < 0f ? -1f : 1f;

        var wanted = side * Math.Clamp(size, CrossAtLeast * Radians, CrossAtMost * Radians);
        var change = wanted - angle;
        if (change > MathF.PI)
            change -= 2f * MathF.PI;
        else if (change < -MathF.PI)
            change += 2f * MathF.PI;

        // Each hand does half of it.
        fingersA = Vector3.Transform(a, Quaternion.CreateFromAxisAngle(contact, -0.5f * change));
        fingersB = Vector3.Transform(b, Quaternion.CreateFromAxisAngle(contact, 0.5f * change));
        return true;
    }

    /// <summary>
    /// How far a hand has to turn about its palm's direction for its fingers to point the wanted way, in radians,
    /// and never more than a wrist bends sideways.
    /// </summary>
    public static float SidewaysTurn(Vector3 fingersNow, Vector3 fingersWanted, Vector3 palm)
    {
        var now = fingersNow - palm * Vector3.Dot(fingersNow, palm);
        var wanted = fingersWanted - palm * Vector3.Dot(fingersWanted, palm);
        if (now.LengthSquared() < 0.01f || wanted.LengthSquared() < 0.01f)
            return 0f;

        var angle = Signed(Vector3.Normalize(now), Vector3.Normalize(wanted), palm);
        return Math.Clamp(angle, -WristSideways * Radians, WristSideways * Radians);
    }

    /// <summary> The angle from one unit vector to another, counted around an axis both are at a right angle to. </summary>
    public static float Signed(Vector3 from, Vector3 to, Vector3 axis)
        => MathF.Atan2(Vector3.Dot(Vector3.Cross(from, to), axis), Vector3.Dot(from, to));
}
