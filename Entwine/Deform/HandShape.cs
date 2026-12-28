using System;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> How two hands sit against each other when they hold. </summary>
internal static class HandShape
{
    /// <summary> Half the thickness of a hand, as a share of the distance from the wrist to the middle finger's base. </summary>
    public const float HalfThickness = 0.14f;

    /// <summary> A hand's grip, joint by joint from the knuckle, in degrees from straight: what a hand on a body closes a share of. </summary>
    public static readonly float[] FullGrip = [35f, 50f, 30f];

    /// <summary> The grip of a hand holding a body, joint by joint from the knuckle, in degrees from straight. </summary>
    public static readonly float[] BodyGrip = [45f, 15f, 10f];

    /// <summary> The grip of a hand holding a hand, joint by joint from the knuckle, in degrees from straight: all four fingers alike, round the back of the other hand. </summary>
    public static readonly float[] HoldGripDegrees = [45f, 60f, 35f];

    /// <summary> The grip of a hand round a shaft, joint by joint from the knuckle, in degrees from straight: all four fingers close the same share of it, as far as the shaft lets them. </summary>
    public static readonly float[] ShaftGrip = [70f, 90f, 60f];

    /// <summary> How much of that each finger bends at each joint, from the knuckle: index, middle, ring, little. A hand round a shaft has its index and middle finger
    /// bent most in the second joint and its ring and little finger most in the knuckle; each still closes until it is on the shaft. </summary>
    public static readonly float[][] ShaftBend = [[1f, 1f, 1f], [0.9f, 1.08f, 1f], [1.18f, 0.86f, 0.95f], [1.2f, 0.85f, 0.9f]];

    /// <summary> The thumb closing over a shaft: swung across it, its first part stands up beside the shaft, between this many degrees from flat on the palm:
    /// no further than a thumb stands off a palm... </summary>
    public const float ThumbStandLeast = 25f, ThumbStandMost = 65f;

    /// <summary> ...and its other parts lean over the shaft toward the fingers, up to this many degrees or as far as the shaft lets them; a third part this much more. </summary>
    public const float ThumbLeanMost = 130f, ThumbTipMore = 1.35f;

    /// <summary> How much of a shape's bend a finger takes at a joint: 1, but for the four fingers round a shaft (<see cref="ShaftBend"/>). </summary>
    public static float BendOf(ReadOnlySpan<float> shape, int finger, int joint)
        => finger >= 1 && finger <= 4 && shape == ShaftGrip ? ShaftBend[finger - 1][Math.Min(joint, 2)] : 1f;

    /// <summary> How far past the other fingers the middle and ring finger curl to go in, joint by joint from the knuckle, in degrees: for a finger of three joints, and for one of two. </summary>
    public static readonly float[] TwoIn = [48f, 44f, 12f];
    public static readonly float[] TwoInShort = [55f, 50f];

    /// <summary> How far the index and middle finger bend to lie in a mouth, joint by joint from the knuckle, in degrees: all but straight. For three joints, and for two. </summary>
    public static readonly float[] TwoInMouth = [12f, 17f, 10f];
    public static readonly float[] TwoInMouthShort = [14f, 20f];

    /// <summary> How far the ring and little finger fold into the palm while the other two are at a mouth, joint by joint from the knuckle, in degrees. </summary>
    public static readonly float[] Tucked = [62f, 80f, 45f];

    /// <summary> The bend of the two fingers that go in: the index and middle finger's for a mouth (<paramref name="front"/>), else the middle and ring finger's. </summary>
    public static float[] TwoShape(bool front, int joints) => front ? (joints >= 3 ? TwoInMouth : TwoInMouthShort) : joints >= 3 ? TwoIn : TwoInShort;

    /// <summary> How much of the sideways spread its fingers have in the skeleton's own pose at rest a posed hand keeps, 0 to 1. </summary>
    public const float SpreadKept = 0.35f;

    /// <summary> Held hands lie across each other: their fingers are at least this many degrees apart... </summary>
    public const float CrossAtLeast = 60f;

    /// <summary> ...and at most this many, so the fingers can close around the other hand's edge. </summary>
    public const float CrossAtMost = 130f;

    /// <summary> The most a wrist bends sideways to get there, in degrees, where which side is not known. </summary>
    public const float WristSideways = 30f;

    /// <summary> How far a held wrist bends at the most, in degrees: toward the palm (flexion), back (extension), toward the thumb (radial) and toward the little finger (ulnar). </summary>
    public const float FlexMost = 50f, ExtendMost = 45f, RadialMost = 18f, UlnarMost = 28f;

    /// <summary> A held wrist follows where it should be with this much delay, in seconds... </summary>
    public const float WristSettle = 0.05f;

    /// <summary> ...and never turns faster than this, in degrees per second, whatever the arms do. </summary>
    public const float WristFastest = 540f;

    /// <summary> The same two for the elbow swinging round the arm's line, and for an arm bone rolling about its own length. </summary>
    public const float ArmSettle = 0.06f;
    public const float ArmFastest = 360f;

    private const int Directions = 24;
    private const float SwapPenalty = 4f * 180f * 180f;
    private const float KeepBonus = 20000f;

    /// <summary> How much more a degree of bending the wrist back or forward counts than a degree of turning the palm. </summary>
    private const float BendCost = 3f;

    /// <summary> The most bending the wrists can count for: less than the bonus for keeping an arrangement, so a hold that has settled is never turned over by it. </summary>
    private const float BendMost = 0.75f * KeepBonus;

    /// <summary> How far a hand has to bend back or forward at the wrist for its palm to face along <paramref name="palm"/>, in degrees. </summary>
    public static float WristBend(Vector3 forearm, Vector3 palm)
        => MathF.Asin(Math.Clamp(MathF.Abs(Vector3.Dot(forearm, palm)), 0f, 1f)) / Degree;

    /// <summary> One degree, in radians: 20 degrees is <c>20f * Degree</c>, and an angle in radians over this is in degrees. </summary>
    private const float Degree = DeformMath.RadiansPerDegree;

    /// <summary> The direction from the first hand's palm to the second hand's palm when the two are held: the first palm faces along it, the second palm faces back along it. </summary>
    public static Vector3 ContactNormal(Vector3 forearmA, Vector3 palmA, Vector3 forearmB, Vector3 palmB, Vector3 fromAToB, Vector3 previous)
        => ContactNormal(forearmA, palmA, forearmB, palmB, fromAToB, previous, Vector3.Zero, float.NaN, float.NaN, out _, out _);

    /// <summary> What an arm can still do for its hand's roll besides the wrist. </summary>
    public readonly record struct RollHelp(float Taken, float Most);

    /// <summary> As above, for hands that are already rolled round their forearms. </summary>
    public static Vector3 ContactNormal(Vector3 forearmA, Vector3 palmA, Vector3 forearmB, Vector3 palmB, Vector3 fromAToB, Vector3 previous, Vector3 from, float rollA, float rollB, out int way, out bool fits,
        RollHelp helpA = default, RollHelp helpB = default, float withA = 0.5f, float tighter = 0f)
    {
        var (countsA, countsB) = (2f * Math.Clamp(withA, 0f, 1f), 2f * (1f - Math.Clamp(withA, 0f, 1f)));
        var around = Around(forearmA, forearmB);
        var helper = MathF.Abs(around.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        var e1 = Vector3.Normalize(Vector3.Cross(around, helper));
        var e2 = Vector3.Cross(around, e1);

        var gap = fromAToB.Length();
        var apart = gap > 1e-5f ? fromAToB / gap : Vector3.Zero;
        var sideMatters = Math.Clamp(gap / 0.05f, 0f, 1f);
        var hasPrevious = previous.LengthSquared() > 0.25f;

        const float step = 2f * MathF.PI / Directions;
        Span<float> costs = stackalloc float[Directions];

        Span<float> forwardA = stackalloc float[Directions], backA = stackalloc float[Directions];
        Span<float> forwardB = stackalloc float[Directions], backB = stackalloc float[Directions];
        Span<int> ways = stackalloc int[Directions];
        var flatFrom = Flat(from, around);
        var counted = from.LengthSquared() > 0.25f && flatFrom.LengthSquared() > 0.01f && (float.IsFinite(rollA) || float.IsFinite(rollB));
        if (counted)
        {
            var at = MathF.Atan2(Vector3.Dot(flatFrom, e2), Vector3.Dot(flatFrom, e1));
            if (at < 0f)
                at += 2f * MathF.PI;
            CountRolls(forearmA, palmA, from, rollA, at, e1, e2, forwardA, backA);
            CountRolls(forearmB, palmB, -from, rollB, at, e1, e2, forwardB, backB, -1f);
        }

        var best = 0;
        for (var k = 0; k < Directions; k++)
        {
            var c = e1 * MathF.Cos(k * step) + e2 * MathF.Sin(k * step);
            var turnA = DeformMath.AngleDegrees(palmA, c);
            var turnB = DeformMath.AngleDegrees(palmB, -c);
            var cost = countsA * turnA * turnA + countsB * turnB * turnB;

            if (counted)
            {
                var forward = RollCost(forwardA[k]) + RollCost(forwardB[k]);
                var back = RollCost(backA[k]) + RollCost(backB[k]);
                cost += MathF.Min(forward, back);
                ways[k] = forward < back ? 1 : back < forward ? -1 : 0;
            }
            else
            {
                forwardA[k] = backA[k] = Roll(forearmA, palmA, c);
                forwardB[k] = backB[k] = Roll(forearmB, palmB, -c);
            }

            var bendA = WristBend(forearmA, c);
            var bendB = WristBend(forearmB, c);
            cost += MathF.Min(BendCost * (countsA * bendA * bendA + countsB * bendB * bendB), BendMost);

            var wrongSide = MathF.Max(0f, -Vector3.Dot(c, apart));
            cost += SwapPenalty * sideMatters * wrongSide * wrongSide;

            if (hasPrevious)
                cost -= KeepBonus * DeformMath.SmoothStep(-0.5f, 0.5f, Vector3.Dot(c, previous));

            costs[k] = cost;
            if (cost < costs[best])
                best = k;
        }

        var before = costs[(best + Directions - 1) % Directions];
        var after = costs[(best + 1) % Directions];
        var bend = before - 2f * costs[best] + after;
        var shift = bend > 1e-3f ? Math.Clamp(0.5f * (before - after) / bend, -0.5f, 0.5f) : 0f;
        var angle = (best + shift) * step;
        way = counted ? ways[best] : 0;

        var most = ((counted ? RollKeep : RollTake) - tighter) * Degree;
        fits = MathF.Min(MathF.Max(Past(forwardA[best], most, helpA), Past(forwardB[best], most, helpB)), MathF.Max(Past(backA[best], most, helpA), Past(backB[best], most, helpB))) <= 0f;
        return e1 * MathF.Cos(angle) + e2 * MathF.Sin(angle);
    }

    /// <summary> Past half a turn a palm rolled from its own is counted against an arrangement, and past this rules a direction out, in degrees. </summary>
    public const float RollFree = 180f, RollMost = 185f;

    /// <summary> How far a held wrist rolls round its forearm from its own palm at the most, in degrees, with the upper arm's share taken off (see <see cref="RollHelp"/>). </summary>
    public const float RollKeep = 185f, RollTake = 125f;

    /// <summary> What a hand rolled all of <see cref="RollMost"/> from its own palm counts for: more than anything else does. </summary>
    private const float RollWall = 4f * SwapPenalty;

    private static float RollCost(float roll)
    {
        var over = float.IsFinite(roll) ? MathF.Abs(roll) / Degree - RollFree : 0f;
        return over > 0f ? RollWall * over * over / ((RollMost - RollFree) * (RollMost - RollFree)) : 0f;
    }

    /// <summary> How far past what its wrist turns, with what its upper arm can still add, a hand's roll is, in radians; nothing where the roll is not known. </summary>
    private static float Past(float roll, float most, in RollHelp help)
        => float.IsFinite(roll) ? MathF.Abs(roll) - most - MathF.Max(0f, help.Most - help.Taken * MathF.Sign(roll)) : 0f;

    /// <summary> One hand's roll from its own palm at each direction round the circle. </summary>
    private static void CountRolls(Vector3 forearm, Vector3 natural, Vector3 from, float roll, float at, Vector3 e1, Vector3 e2, Span<float> forward, Span<float> back, float palm = 1f)
    {
        const float step = 2f * MathF.PI / Directions;
        if (!float.IsFinite(roll))
        {
            forward.Fill(float.NaN);
            back.Fill(float.NaN);
            return;
        }

        var here = Roll(forearm, natural, from);
        var start = float.IsFinite(here) ? roll + Wrap(here - Wrap(roll)) : roll;
        var first = (int)MathF.Ceiling(at / step);
        for (var pass = 0; pass < 2; pass++)
        {
            var count = start;
            var last = float.IsFinite(here) ? here : Wrap(roll);
            for (var i = 0; i < Directions; i++)
            {
                var k = pass == 0 ? (first + i) % Directions : ((first - 1 - i) % Directions + Directions) % Directions;
                var r = Roll(forearm, natural, palm * (e1 * MathF.Cos(k * step) + e2 * MathF.Sin(k * step)));
                if (float.IsFinite(r))
                {
                    count += Wrap(r - last);
                    last = r;
                }

                (pass == 0 ? forward : back)[k] = count;
            }
        }
    }

    /// <summary> How far round its forearm a palm facing <paramref name="facing"/> is from one facing <paramref name="natural"/>, in radians from minus half a turn to half a turn. </summary>
    public static float Roll(Vector3 forearm, Vector3 natural, Vector3 facing)
    {
        var a = Flat(natural, forearm);
        var b = Flat(facing, forearm);
        return a.LengthSquared() < 0.01f || b.LengthSquared() < 0.01f ? float.NaN : Signed(Vector3.Normalize(a), Vector3.Normalize(b), forearm);
    }

    /// <summary> The line two held hands turn around: along both forearms when they point the same way, along either when they point at each other. </summary>
    public static Vector3 Around(Vector3 forearmA, Vector3 forearmB)
    {
        var around = forearmA + forearmB;
        if (around.LengthSquared() < 0.36f)
            around = forearmA - forearmB;
        if (around.LengthSquared() < 1e-8f)
            around = Vector3.UnitY;
        return Vector3.Normalize(around);
    }

    /// <summary> The direction between two held palms on its way from what it was to what it should be. </summary>
    public static Vector3 RollToward(Vector3 from, Vector3 to, Vector3 around, float share, int way = 0)
    {
        var flatFrom = Flat(from, around);
        var flatTo = Flat(to, around);

        if (flatFrom.LengthSquared() < 0.09f || flatTo.LengthSquared() < 0.09f)
            return DeformMath.TurnToward(from, to, DeformMath.AngleDegrees(from, to) * share);

        var swing = Signed(Vector3.Normalize(flatFrom), Vector3.Normalize(flatTo), around);
        if (way * swing < 0f && MathF.Abs(swing) > 0.5f * MathF.PI)
            swing += way * 2f * MathF.PI;
        var rise = MathF.Asin(Math.Clamp(Vector3.Dot(from, around), -1f, 1f));
        var wantedRise = MathF.Asin(Math.Clamp(Vector3.Dot(to, around), -1f, 1f));
        var height = rise + (wantedRise - rise) * share;
        var onCircle = Vector3.Transform(Vector3.Normalize(flatFrom), Quaternion.CreateFromAxisAngle(around, swing * share));
        return Vector3.Normalize(onCircle * MathF.Cos(height) + around * MathF.Sin(height));
    }

    /// <summary> Which way each hand's fingers should point, seen flat on the palms. </summary>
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

        var side = 1f;
        var hasPrevious = previousA.LengthSquared() > 0.25f && previousB.LengthSquared() > 0.25f;
        if (hasPrevious)
            side = Signed(previousA, previousB, contact) < 0f ? -1f : 1f;
        var clear = hasPrevious ? size > 20f * Degree && size < 160f * Degree : size > 3f * Degree && size < 177f * Degree;
        if (clear)
            side = angle < 0f ? -1f : 1f;

        var wanted = side * Math.Clamp(size, CrossAtLeast * Degree, CrossAtMost * Degree);
        var change = Wrap(wanted - angle);

        fingersA = Vector3.Transform(a, Quaternion.CreateFromAxisAngle(contact, -0.5f * change));
        fingersB = Vector3.Transform(b, Quaternion.CreateFromAxisAngle(contact, 0.5f * change));
        return true;
    }

    /// <summary> The turn that brings a hand from the way the arm leaves it to the way it is held. </summary>
    public static Quaternion HeldTurn(Vector3 palmNow, Vector3 fingersNow, Vector3 palmWanted, Vector3 fingersWanted, Vector3 fingersKept, float radialSign = 0f)
    {
        var natural = Flat(fingersNow, palmWanted);
        var wanted = Flat(fingersWanted, palmWanted);
        var kept = Flat(fingersKept, palmWanted);

        var lost = 1f - DeformMath.SmoothStep(0.15f, 0.45f, natural.Length());
        if (lost > 0f)
        {
            var fallback = kept.LengthSquared() > 1e-4f ? kept : wanted;
            if (fallback.LengthSquared() > 1e-4f)
                natural += Vector3.Normalize(fallback) * (0.5f * lost);
        }

        if (natural.LengthSquared() < 1e-8f)
            natural = Flat(MathF.Abs(palmWanted.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX, palmWanted);
        natural = Vector3.Normalize(natural);

        var fingers = natural;
        if (wanted.LengthSquared() > 0.01f)
        {
            var angle = Signed(natural, Vector3.Normalize(wanted), palmWanted);
            var (low, high) = radialSign > 0f ? (-UlnarMost, RadialMost) : radialSign < 0f ? (-RadialMost, UlnarMost) : (-WristSideways, WristSideways);
            var bend = Math.Clamp(angle, low * Degree, high * Degree)
                       * (1f - DeformMath.SmoothStep(140f * Degree, 178f * Degree, MathF.Abs(angle)));
            fingers = Vector3.Transform(natural, Quaternion.CreateFromAxisAngle(palmWanted, bend));
        }

        return Quaternion.Normalize(Attitude(palmWanted, fingers) * Quaternion.Conjugate(Attitude(palmNow, fingersNow)));
    }

    /// <summary> A direction with the part along <paramref name="normal"/> taken out. </summary>
    private static Vector3 Flat(Vector3 direction, Vector3 normal) => direction - normal * Vector3.Dot(direction, normal);

    /// <summary> How far a hand on skin lets its wrist bend back or forward before the palm tilts off the skin instead, in degrees.
    /// Back it goes far, as a hand pressed on something does: a palm tilted heel up would push its straight fingers into the skin. </summary>
    public const float SkinExtend = 70f, SkinFlex = 40f;

    /// <summary> The same for a pet, which strokes with the fingers as much as the palm. </summary>
    public const float SkinPetExtend = 70f, SkinPetFlex = 32f, SkinPetTiltMost = 40f;

    /// <summary> How far back the wrist of a hand lying on skin may bend at the most, in degrees: more than a hand in the air (ExtendMost). </summary>
    public const float LieExtendMost = 85f;

    /// <summary> How far a palm on skin tilts off it at the most, in degrees, so the wrist bends less: past that, the wrist's own limits take the rest. </summary>
    public const float SkinTiltMost = 16f;

    /// <summary> What counts for a hand that may lie either way along what it was asked for: that its fingers go on the way the forearm goes, how the forearm carries the hand, and that it lies
    /// one way already. </summary>
    private const float SkinWayOn = 3f, SkinWayCarried = 0.35f, SkinWayKeeps = 1f, BodyWayKeeps = 0.7f;

    /// <summary> How much of what a wrist bends sideways a hand on skin uses to point its fingers the way they are asked, rather than on from the forearm. </summary>
    public const float SkinSideShare = 0.6f;

    /// <summary> Which of the two ways a hand goes that may lie either way along what it was asked for: 1 for as asked, -1 for the other. It keeps the way it has, <paramref name="was"/> (0 for none),
    /// unless the other is a good deal better: how the forearm carries the hand goes with the elbow, and that goes with how the hand lies, so the two would answer each other for ever.
    /// <para> On a thing it is the way its arm goes on, as a wrist bends back the least then: up a wall where the arm rises to it, down it where that comes down; how the hand is carried counts only where
    /// the arm goes straight at it. By <paramref name="toward"/>, from the elbow to the place: the wrist is on the other side of that with the hand the other way. On a body it is by how the hand is
    /// carried alone. </para> </summary>
    public static float SkinWay(Vector3 toward, Vector3 forearm, Vector3 normal, Vector3 palmNow, Vector3 wanted, float was, bool onThing)
    {
        var across = Flat(wanted, normal);
        if (!(across.LengthSquared() > 1e-8f))
            return 1f;

        across = Vector3.Normalize(across);
        var back = Flat(Vector3.Dot(forearm, normal) < 0f ? -palmNow : palmNow, normal);
        var carried = back.LengthSquared() > 1e-8f ? Vector3.Dot(across, Vector3.Normalize(back)) : 0f;
        var way = onThing ? SkinWayOn * Vector3.Dot(across, Flat(toward, normal)) + SkinWayCarried * carried + SkinWayKeeps * was : carried + BodyWayKeeps * was;
        return way < 0f ? -1f : 1f;
    }

    /// <summary> How a hand lies on skin with a natural wrist: the fingers on along the skin the way the forearm points, so the hand goes on from the forearm instead of turning back. </summary>
    public static (Vector3 Palm, Vector3 Fingers, float Tilt, float Edge, float Roll) OnSkin(Vector3 forearm, Vector3 normal, Vector3 palmNow, Vector3 fingersWanted, Vector3 fingersKept, float radialSign,
        float rollBefore = 0f, float rollWas = float.NaN, bool turnOver = true, bool wantedEitherWay = false, Vector3 fingersBase = default, Vector3 fingersNow = default, bool pet = false, float way = 0f)
    {
        var flat = Flat(forearm, normal);
        var length = flat.Length();
        var fingers = length > 1e-6f ? flat / length : Vector3.Zero;

        var based = Flat(fingersBase, normal);
        if (based.LengthSquared() > 1e-4f)
        {
            based = Vector3.Normalize(based);
            if (length > 1e-3f)
            {
                var toward = Signed(based, fingers, -normal);
                var (low, high) = radialSign > 0f ? (-UlnarMost, RadialMost) : radialSign < 0f ? (-RadialMost, UlnarMost) : (-WristSideways, WristSideways);
                var bend = SoftClamp(toward, low * Degree, high * Degree, 6f * Degree) * (1f - DeformMath.SmoothStep(140f * Degree, 178f * Degree, MathF.Abs(toward)))
                           * DeformMath.SmoothStep(0.1f, 0.3f, length);
                fingers = Vector3.Normalize(Vector3.Transform(based, Quaternion.CreateFromAxisAngle(-normal, bend)));
            }
            else
            {
                fingers = based;
            }

            length = 1f;
        }

        var lost = 1f - DeformMath.SmoothStep(0.04f, 0.2f, length);
        if (lost > 0f)
        {
            var kept = Flat(fingersKept, normal);
            var fallback = kept.LengthSquared() > 1e-4f ? kept : Flat(Vector3.Dot(forearm, normal) < 0f ? -palmNow : palmNow, normal);
            var mixed = fingers * (1f - lost) + (fallback.LengthSquared() > 1e-8f ? Vector3.Normalize(fallback) : Vector3.Zero) * lost;
            if (mixed.LengthSquared() > 1e-8f)
                fingers = Vector3.Normalize(mixed);
        }

        if (fingers == Vector3.Zero)
        {
            var any = Flat(MathF.Abs(normal.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX, normal);
            fingers = Vector3.Normalize(any);
        }

        var palm = -normal;
        var wanted = Flat(fingersWanted, normal);
        if (wanted.LengthSquared() > 0.01f)
        {
            var free = 1f - DeformMath.SmoothStep(0.35f, 0.75f, length);
            if (free > 0f)
            {
                var across = Vector3.Normalize(wanted);
                var back = Flat(Vector3.Dot(forearm, normal) < 0f ? -palmNow : palmNow, normal);
                if (wantedEitherWay && (way != 0f ? way < 0f : Vector3.Dot(across, back) < 0f))
                    across = -across;
                var freed = fingers * (1f - free) + across * free;
                if (freed.LengthSquared() > 1e-6f)
                    fingers = Vector3.Normalize(freed);
            }

            var angle = Signed(fingers, Vector3.Normalize(wanted), palm);
            var (low, high) = radialSign > 0f ? (-UlnarMost, RadialMost) : radialSign < 0f ? (-RadialMost, UlnarMost) : (-WristSideways, WristSideways);
            var bend = SoftClamp(angle, low * SkinSideShare * Degree, high * SkinSideShare * Degree, 6f * Degree)
                       * (1f - DeformMath.SmoothStep(140f * Degree, 178f * Degree, MathF.Abs(angle)));
            fingers = Vector3.Normalize(Vector3.Transform(fingers, Quaternion.CreateFromAxisAngle(palm, bend)));
        }

        var flex = MathF.Atan2(Vector3.Dot(forearm, normal), Vector3.Dot(forearm, fingers)) / Degree;
        var (extend, forward, tiltMost) = pet ? (SkinPetExtend, SkinPetFlex, SkinPetTiltMost) : (SkinExtend, SkinFlex, SkinTiltMost);
        var tilt = SoftOver(-flex - extend, tiltMost, 8f) - SoftOver(flex - forward, tiltMost, 8f);
        if (tilt != 0f)
        {
            var (sin, cos) = MathF.SinCos(tilt * Degree);
            (palm, fingers) = (Vector3.Normalize(-normal * cos - fingers * sin), Vector3.Normalize(fingers * cos - normal * sin));
        }

        var sure = fingersNow != Vector3.Zero ? 1f : DeformMath.SmoothStep(0.15f, 0.4f, MathF.Sqrt(MathF.Min(Flat(palmNow, forearm).LengthSquared(), Flat(palm, forearm).LengthSquared())));
        var edge = 0f;
        var roll = rollBefore;
        if (sure > 0f)
        {
            roll = rollBefore + (fingersNow != Vector3.Zero
                ? TwistAngle(TurnTo(palmNow, fingersNow, palm, fingers), forearm)
                : Signed(Vector3.Normalize(Flat(palmNow, forearm)), Vector3.Normalize(Flat(palm, forearm)), forearm));
            if (float.IsFinite(rollWas))
            {
                var counted = rollWas + Wrap(roll - rollWas);
                if (MathF.Abs(counted) <= (turnOver ? MathF.PI + SkinRollKeep * Degree : way != 0f ? SkinRollWound * Degree : float.MaxValue))
                    roll = counted;
            }

            var most = SkinRollMost * Degree;
            edge = (roll - SoftClamp(roll, -most, most, 25f * Degree)) * sure;
            if (MathF.Abs(edge) > 1e-5f)
            {
                var back = Quaternion.CreateFromAxisAngle(forearm, -edge);
                (palm, fingers) = (Vector3.Normalize(Vector3.Transform(palm, back)), Vector3.Normalize(Vector3.Transform(fingers, back)));
            }
        }

        return (palm, fingers, tilt * Degree, edge, roll);
    }

    /// <summary> How far a hand on skin is turned round its forearm at the most, from where the forearm carries it as the animation had it, in degrees. </summary>
    public const float SkinRollMost = 115f;

    /// <summary> How far past half a turn, in degrees, a hand on skin's roll goes on the way it went before it goes round the other way. </summary>
    public const float SkinRollKeep = 30f;

    /// <summary> And a hand that lies on a thing already, which nothing should turn round, only past so much, in degrees: from there the same way is a good deal nearer the other way round. </summary>
    private const float SkinRollWound = 270f;

    /// <summary> A wrist on skin on its way to how it should be turned: as a critically damped spring. </summary>
    public static Quaternion Spring(Quaternion from, Quaternion to, ref Vector3 spin, float deltaSeconds, float most)
    {
        if (Quaternion.Dot(from, to) < 0f)
            to = Quaternion.Negate(to);
        if (!(deltaSeconds > 0f))
            return Follow(from, to, 0f, most);

        var pace = 1f / SkinWristSettle;
        var fastest = WristFastest * Degree;
        var now = from;
        var left = deltaSeconds;
        while (left > 1e-6f)
        {
            var dt = MathF.Min(left, 1f / 240f);
            left -= dt;
            var error = Quaternion.Normalize(to * Quaternion.Conjugate(now));
            if (error.W < 0f)
                error = Quaternion.Negate(error);
            var size = 2f * MathF.Acos(MathF.Min(1f, error.W));
            var sin = MathF.Sqrt(MathF.Max(0f, 1f - error.W * error.W));
            var away = sin > 1e-6f ? new Vector3(error.X, error.Y, error.Z) * (size / sin) : Vector3.Zero;
            var change = (away * (pace * pace) - spin * (2f * pace)) * dt;
            var quickest = SkinWristQuickest * Degree * dt;
            if (change.LengthSquared() > quickest * quickest)
                change *= quickest / change.Length();
            spin += change;
            var speed = spin.Length();
            if (speed > fastest)
                spin *= fastest / speed;
            speed = MathF.Min(speed, fastest);
            if (speed * dt > 1e-7f)
                now = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(spin / speed, speed * dt) * now);
        }

        if (!float.IsFinite(now.X + now.Y + now.Z + now.W + spin.X + spin.Y + spin.Z))
        {
            spin = Vector3.Zero;
            return to;
        }

        var gone = Follow(now, to, 0f, most);
        return gone;
    }

    /// <summary> How quickly a wrist on skin follows (see <see cref="Spring"/>), in seconds: most of the way within about four times this. </summary>
    public const float SkinWristSettle = 0.035f;

    /// <summary> How fast a wrist on skin changes its turning speed at the most, in degrees a second each second. </summary>
    public const float SkinWristQuickest = 5000f;

    /// <summary> How far <paramref name="excess"/> is past zero, in degrees, given smoothly. </summary>
    private static float SoftOver(float excess, float most, float soft)
    {
        if (excess <= -soft)
            return 0f;
        var over = excess < soft ? (excess + soft) * (excess + soft) / (4f * soft) : excess;

        var knee = MathF.Max(most - soft, 0f);
        return over <= knee ? over : knee + soft * (1f - MathF.Exp(-(over - knee) / MathF.Max(soft, 1e-3f)));
    }

    /// <summary> <paramref name="value"/> kept between <paramref name="low"/> and <paramref name="high"/> (below zero and above). </summary>
    private static float SoftClamp(float value, float low, float high, float soft)
    {
        if (value >= 0f)
            return high <= 0f ? 0f : value < high - soft ? value : high - soft * MathF.Exp(-(value - (high - soft)) / soft);
        return low >= 0f ? 0f : value > low + soft ? value : low + soft * MathF.Exp((value - (low + soft)) / soft);
    }

    /// <summary> How far a wrist may bend each way, in degrees: toward the palm, back, toward the thumb, toward the little finger. </summary>
    public readonly record struct WristLimits(float Flex, float Extend, float Radial, float Ulnar)
    {
        public static readonly WristLimits Held = new(FlexMost, ExtendMost, RadialMost, UlnarMost);

        /// <summary> These, or further where the animation itself bends the wrist further: what it does by itself stays. </summary>
        public WristLimits Allowing(float flex, float side)
            => new(MathF.Max(Flex, flex), MathF.Max(Extend, -flex), MathF.Max(Radial, side), MathF.Max(Ulnar, -side));
    }

    /// <summary> How a hand is bent against its forearm, in degrees: toward the palm above zero (flexion) or back below it (extension). </summary>
    public static (float Flex, float Side) WristAngles(Quaternion turn, Vector3 along, Vector3 fingers, Vector3 palm, Vector3 radial)
    {
        var fd = Vector3.Dot(along, Vector3.Transform(fingers, turn));
        var fn = Vector3.Dot(along, Vector3.Transform(palm, turn));
        var fr = Vector3.Dot(along, Vector3.Transform(radial, turn));
        return (MathF.Atan2(-fn, fd) / Degree, MathF.Asin(Math.Clamp(-fr, -1f, 1f)) / Degree);
    }

    /// <summary> A hand's turn against its forearm (see <see cref="WristAngles"/>) brought within <paramref name="limits"/> by the least turn of the hand that does it. </summary>
    public static Quaternion KeepWrist(Quaternion turn, Vector3 along, Vector3 fingers, Vector3 palm, Vector3 radial, in WristLimits limits)
    {
        var (flex, side) = WristAngles(turn, along, fingers, palm, radial);
        var keptFlex = Math.Clamp(flex, -limits.Extend, limits.Flex);
        var keptSide = Math.Clamp(side, -limits.Ulnar, limits.Radial);
        if (!float.IsFinite(flex + side) || (keptFlex == flex && keptSide == side))
            return turn;

        var (sinFlex, cosFlex) = MathF.SinCos(keptFlex * Degree);
        var (sinSide, cosSide) = MathF.SinCos(keptSide * Degree);
        var seen = Vector3.Transform(fingers, turn) * (cosSide * cosFlex) - Vector3.Transform(palm, turn) * (cosSide * sinFlex) - Vector3.Transform(radial, turn) * sinSide;
        return Quaternion.Normalize(DeformMath.FromTo(Vector3.Normalize(seen), along) * turn);
    }

    /// <summary> The turn that brings a forearm from one direction to another the way an elbow does it: about the elbow's hinge, then what little is left. </summary>
    public static Quaternion BendTurn(Vector3 from, Vector3 to, Vector3 hinge)
    {
        var flatFrom = Flat(from, hinge);
        var flatTo = Flat(to, hinge);
        if (flatFrom.LengthSquared() < 0.04f || flatTo.LengthSquared() < 0.04f)
            return DeformMath.FromTo(from, to);

        var bend = Quaternion.CreateFromAxisAngle(hinge, Signed(Vector3.Normalize(flatFrom), Vector3.Normalize(flatTo), hinge));
        return Quaternion.Normalize(DeformMath.FromTo(Vector3.Normalize(Vector3.Transform(from, bend)), to) * bend);
    }

    /// <summary> The turn that brings a hand whose palm and fingers point one way to point another, exactly. </summary>
    public static Quaternion TurnTo(Vector3 palmNow, Vector3 fingersNow, Vector3 palm, Vector3 fingers)
        => Quaternion.Normalize(Attitude(palm, fingers) * Quaternion.Conjugate(Attitude(palmNow, fingersNow)));

    /// <summary> The turn that puts the X axis along a palm's direction and the Y axis along its fingers. </summary>
    private static Quaternion Attitude(Vector3 palm, Vector3 fingers)
    {
        palm = Vector3.Normalize(palm);
        fingers = Vector3.Normalize(Flat(fingers, palm));
        var third = Vector3.Cross(palm, fingers);
        return Quaternion.CreateFromRotationMatrix(new Matrix4x4(
            palm.X, palm.Y, palm.Z, 0f,
            fingers.X, fingers.Y, fingers.Z, 0f,
            third.X, third.Y, third.Z, 0f,
            0f, 0f, 0f, 1f));
    }

    /// <summary> A wrist on its way from how it was turned last frame to how it should be turned now. </summary>
    public static Quaternion Follow(Quaternion from, Quaternion to, float deltaSeconds, float most)
    {
        var dot = Quaternion.Dot(from, to);
        if (dot < 0f)
        {
            to = Quaternion.Negate(to);
            dot = -dot;
        }

        var angle = 2f * MathF.Acos(MathF.Min(1f, dot)) / Degree;
        if (angle < 0.01f)
            return to;

        var dt = MathF.Max(deltaSeconds, 0f);
        var step = MathF.Min(angle * (1f - MathF.Exp(-dt / WristSettle)), WristFastest * dt);
        step = MathF.Max(step, angle - MathF.Max(most, 0f));
        return step >= angle ? to : Quaternion.Normalize(Quaternion.Slerp(from, to, step / angle));
    }

    /// <summary> An arm bone that has to point along <paramref name="direction"/>, rolled about that direction part of the way from how it lay last frame to how it would lie by itself. </summary>
    public static Quaternion FollowRoll(Quaternion before, Vector3 beforeDirection, Quaternion natural, Vector3 direction, float deltaSeconds, float most)
    {
        var carried = Quaternion.Normalize(DeformMath.FromTo(beforeDirection, direction) * before);
        var rest = Quaternion.Normalize(natural * Quaternion.Conjugate(carried));
        var roll = TwistAngle(rest, direction);

        var size = MathF.Abs(roll) / Degree;
        var left = size > Undecided ? MathF.Min(size, MathF.Max(most, 0f)) : Left(size, deltaSeconds, ArmSettle, ArmFastest, most);
        if (left < 0.01f || !float.IsFinite(left))
            return natural;

        return Quaternion.Normalize(Quaternion.CreateFromAxisAngle(direction, -MathF.Sign(roll) * left * Degree) * natural);
    }

    /// <summary> The side the elbow goes to, swung round the arm's line part of the way from where it was last frame to where the pose has it. </summary>
    public static Vector3 FollowSide(Vector3 before, Vector3 natural, float clear, Vector3 axis, float deltaSeconds, float most)
    {
        var was = Flat(before, axis);
        if (was.LengthSquared() < 0.01f || deltaSeconds <= 0f)
            return natural;

        was = Vector3.Normalize(was);
        var swing = Signed(was, natural, axis);
        var pull = DeformMath.SmoothStep(0.03f, 0.3f, clear);

        var size = MathF.Abs(swing) / Degree;
        var left = size > Undecided ? MathF.Min(size, MathF.Max(most, 0f)) : Left(size, deltaSeconds, ArmSettle, ArmFastest, most, pull);
        if (left < 0.01f || !float.IsFinite(left))
            return natural;

        return Vector3.Normalize(Vector3.Transform(natural, Quaternion.CreateFromAxisAngle(axis, -MathF.Sign(swing) * left * Degree)));
    }

    /// <summary> A share of a turn, taken along the way the turn itself goes: the long way round, for a turn handed over as one. </summary>
    public static Quaternion Part(Quaternion turn, float share)
    {
        var w = Math.Clamp(turn.W, -1f, 1f);
        var size = MathF.Sqrt(MathF.Max(0f, 1f - w * w));
        if (size < 1e-5f)
            return Quaternion.Identity;

        var axis = new Vector3(turn.X, turn.Y, turn.Z) / size;
        return Quaternion.CreateFromAxisAngle(axis, 2f * MathF.Acos(w) * share);
    }

    /// <summary> Which way round a held wrist goes from where the animation has it to where the hold has it. </summary>
    public static Quaternion WayRound(Quaternion off, Quaternion before, bool continued, float weight, float roll = float.NaN, Vector3 along = default)
    {
        if (continued && weight > WayAny && weight < 1f - WayAny)
            return Quaternion.Dot(off, before) < 0f ? Quaternion.Negate(off) : off;
        if (!continued || weight <= WayAny || !float.IsFinite(roll) || along == Vector3.Zero)
            return off.W < 0f ? Quaternion.Negate(off) : off;

        var other = Quaternion.Negate(off);
        return MathF.Abs(RollOf(off, along) - roll) <= MathF.Abs(RollOf(other, along) - roll) ? off : other;
    }

    /// <summary> How far a turn goes around an axis, in radians: from minus a whole turn to a whole turn. </summary>
    public static float RollOf(Quaternion turn, Vector3 axis, bool wrap = false)
    {
        var roll = 2f * MathF.Atan2(Vector3.Dot(new Vector3(turn.X, turn.Y, turn.Z), axis), turn.W);
        return wrap ? Wrap(roll) : roll;
    }

    /// <summary> So little of a hold, or of letting go, that either way round is the same hand: a two-hundredth, under 2 degrees of a whole turn. </summary>
    public const float WayAny = 0.005f;

    /// <summary> How much of a turn goes around an axis, in radians, for the forearm's skin to follow. </summary>
    public static float TwistNear(Quaternion turn, Vector3 axis, float near)
    {
        var twist = TwistAngle(turn, axis);
        var counted = near + Wrap(twist - near);
        return Math.Clamp(counted, -TwistMost * Degree, TwistMost * Degree);
    }

    /// <summary> How far the forearm's skin is turned round at the wrist at the most, either way, in degrees. </summary>
    public const float TwistMost = 200f;

    public static float TwistAbout(Quaternion turn, Vector3 axis)
    {
        var twist = TwistAngle(turn, axis);
        return twist * (1f - DeformMath.SmoothStep(90f * Degree, 180f * Degree, MathF.Abs(twist)));
    }

    /// <summary> Further off than this, in degrees, either way round is about as good: an arm bone or an elbow then stays as far behind as it may be. </summary>
    private const float Undecided = 160f;

    /// <summary> An angle on its way from what it was last frame to what it should be now, in radians, as gently as an arm bone rolls. </summary>
    public static float FollowAngle(float from, float to, float deltaSeconds, float most)
        => FollowAngle(from, to, deltaSeconds, most, ArmSettle, ArmFastest);

    /// <summary> As <see cref="FollowAngle(float, float, float, float)"/>, in <paramref name="settle"/> seconds and at <paramref name="fastest"/> degrees a second at the most. </summary>
    public static float FollowAngle(float from, float to, float deltaSeconds, float most, float settle, float fastest)
    {
        var gap = to - from;
        var left = Left(MathF.Abs(gap) / Degree, deltaSeconds, settle, fastest, most);
        return left < 0.01f || !float.IsFinite(left) ? to : to - MathF.Sign(gap) * left * Degree;
    }

    /// <summary> How a hand on skin's share of its roll that the forearm takes follows what it should be: in seconds, and degrees a second at the most. </summary>
    public const float SkinShareSettle = 0.12f, SkinShareFastest = 140f;

    /// <summary> How much of a gap of <paramref name="size"/> degrees is left after one more frame of following. </summary>
    private static float Left(float size, float deltaSeconds, float settle, float fastest, float most, float pull = 1f)
    {
        var step = deltaSeconds > 0f ? MathF.Min(size * (1f - MathF.Exp(-deltaSeconds / settle)) * pull, fastest * deltaSeconds) : 0f;
        return MathF.Min(size - step, MathF.Max(most, 0f));
    }

    /// <summary> How far a turn goes around an axis, in radians, from minus half a circle to half a circle. </summary>
    private static float TwistAngle(Quaternion turn, Vector3 axis)
        => Wrap(2f * MathF.Atan2(Vector3.Dot(new Vector3(turn.X, turn.Y, turn.Z), axis), turn.W));

    /// <summary> An angle in radians brought into the range from minus half a circle to half a circle. </summary>
    private static float Wrap(float radians)
    {
        if (radians > MathF.PI)
            return radians - 2f * MathF.PI;
        if (radians < -MathF.PI)
            return radians + 2f * MathF.PI;
        return radians;
    }

    /// <summary> The angle from one unit vector to another, counted around an axis both are at a right angle to. </summary>
    public static float Signed(Vector3 from, Vector3 to, Vector3 axis)
        => MathF.Atan2(Vector3.Dot(Vector3.Cross(from, to), axis), Vector3.Dot(from, to));
}
