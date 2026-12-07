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

    /// <summary>
    /// How far a finger joint closes at full grip, in degrees: 0 is the base joint. A hand's own finger setting is
    /// the share of this it uses.
    /// </summary>
    public static float FullGripDegrees(int joint) => FullGrip[joint];

    private static readonly float[] FullGrip = [35f, 50f, 30f];

    /// <summary> Held hands lie across each other: their fingers are at least this many degrees apart... </summary>
    public const float CrossAtLeast = 60f;

    /// <summary> ...and at most this many, so the fingers can close around the other hand's edge. </summary>
    public const float CrossAtMost = 130f;

    /// <summary> The most a wrist bends sideways to get there, in degrees, where which side is not known. </summary>
    public const float WristSideways = 30f;

    /// <summary>
    /// How far a held wrist bends at the most, in degrees: toward the palm (flexion), back (extension), toward the thumb
    /// (radial) and toward the little finger (ulnar). A wrist goes to about 80, 70, 20 and 30 by itself (the usual
    /// ranges of motion) and looks strained well before the first two; these keep a margin, past which the rest of the
    /// turn is left to the forearm and the arm. An animation that bends a wrist further keeps its own bend.
    /// </summary>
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

    /// <summary>
    /// How far a hand has to bend back or forward at the wrist for its palm to face along <paramref name="palm"/>, in
    /// degrees: none for a palm at a right angle to the forearm, as a hand lies by itself.
    /// </summary>
    public static float WristBend(Vector3 forearm, Vector3 palm)
        => MathF.Asin(Math.Clamp(MathF.Abs(Vector3.Dot(forearm, palm)), 0f, 1f)) / Degree;

    /// <summary> One degree, in radians: 20 degrees is <c>20f * Degree</c>, and an angle in radians over this is in degrees. </summary>
    private const float Degree = DeformMath.RadiansPerDegree;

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
    /// Forearms well apart, as when a standing body holds the hand of one sitting down, leave room on that circle
    /// for directions close to a forearm: a palm facing there needs its hand bent right back at the wrist, which
    /// also leaves the fingers side by side with nothing to close round. Bending the wrist so counts extra.
    /// </remarks>
    /// <param name="forearmA"> Unit direction of the first forearm, elbow to wrist. </param>
    /// <param name="palmA"> Unit direction the first palm faces before any turning. </param>
    /// <param name="forearmB"> As above for the second hand. </param>
    /// <param name="palmB"> As above for the second hand. </param>
    /// <param name="fromAToB"> From the first hand toward the second: which side of each other they belong on. </param>
    /// <param name="previous"> The arrangement the hands are in, or zero. A direction close to it is preferred, so the hold does not flip between two equally good arrangements. </param>
    public static Vector3 ContactNormal(Vector3 forearmA, Vector3 palmA, Vector3 forearmB, Vector3 palmB, Vector3 fromAToB, Vector3 previous)
        => ContactNormal(forearmA, palmA, forearmB, palmB, fromAToB, previous, Vector3.Zero, float.NaN, float.NaN, out _, out _);

    /// <summary>
    /// As above, for hands that are already rolled round their forearms: by <paramref name="rollA"/> and
    /// <paramref name="rollB"/> from their own palms (see <see cref="Roll"/>) in the arrangement <paramref name="from"/>.
    /// </summary>
    /// <remarks>
    /// A wrist and forearm only go so far round, whichever way. Each direction is reached from where the hands are
    /// going round one way or the other, which rolls them on or back: counted so, a hand rolled further than half a
    /// turn from its own palm counts more and more steeply, and one that would have to go further than
    /// <see cref="RollMost"/> rules a direction out. So two hands that turn over go the way that brings them back,
    /// and an arrangement creeping on round with the arms does not take the hands with it. Up to half a turn nothing
    /// changes: there the turning counts as above.
    /// </remarks>
    /// <param name="from"> The arrangement the hands are in now, unit length, or zero. </param>
    /// <param name="rollA"> How far round the first hand is from its own palm at <paramref name="from"/>, in radians, counted on through half a turn; NaN where that is not known. </param>
    /// <param name="rollB"> As above for the second hand, whose palm faces back along the direction. </param>
    /// <param name="way"> Which way round <see cref="Around"/> to go to the answer: 1 or -1, as <see cref="RollToward"/> takes it, or 0 for the short way. </param>
    /// <param name="fits"> False where the answer too would roll a hand further than <see cref="RollMost"/>: no arrangement suits both hands. </param>
    public static Vector3 ContactNormal(Vector3 forearmA, Vector3 palmA, Vector3 forearmB, Vector3 palmB, Vector3 fromAToB, Vector3 previous, Vector3 from, float rollA, float rollB, out int way, out bool fits)
    {
        var around = Around(forearmA, forearmB);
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

        // Each hand's roll at every direction, reached from where it is going round one way and going round the other.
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
            var cost = turnA * turnA + turnB * turnB;

            // Rolled past half a turn on the way there, the hands count against it; the way with less of that is the way.
            if (counted)
            {
                var forward = RollCost(forwardA[k]) + RollCost(forwardB[k]);
                var back = RollCost(backA[k]) + RollCost(backB[k]);
                cost += MathF.Min(forward, back);
                ways[k] = forward < back ? 1 : back < forward ? -1 : 0;
            }

            // A palm facing along its own forearm needs the hand bent right back or forward at the wrist, which a
            // hand only does so far and which looks broken past that; rolling the forearm round does not. So
            // bending counts for more than turning.
            var bendA = WristBend(forearmA, c);
            var bendB = WristBend(forearmB, c);
            cost += MathF.Min(BendCost * (bendA * bendA + bendB * bendB), BendMost);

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
        way = counted ? ways[best] : 0;
        fits = !counted || MathF.Min(Farther(forwardA[best], forwardB[best]), Farther(backA[best], backB[best])) <= RollMost * Degree;
        return e1 * MathF.Cos(angle) + e2 * MathF.Sin(angle);
    }

    /// <summary> Past half a turn a palm rolled from its own is counted, and past this rules an arrangement out, in degrees. </summary>
    public const float RollFree = 180f, RollMost = 185f;

    /// <summary> What a hand rolled all of <see cref="RollMost"/> from its own palm counts for: more than anything else does. </summary>
    private const float RollWall = 4f * SwapPenalty;

    private static float RollCost(float roll)
    {
        var over = float.IsFinite(roll) ? MathF.Abs(roll) / Degree - RollFree : 0f;
        return over > 0f ? RollWall * over * over / ((RollMost - RollFree) * (RollMost - RollFree)) : 0f;
    }

    private static float Farther(float a, float b) => MathF.Max(float.IsFinite(a) ? MathF.Abs(a) : 0f, float.IsFinite(b) ? MathF.Abs(b) : 0f);

    /// <summary>
    /// One hand's roll from its own palm at each direction round the circle (see <see cref="ContactNormal(Vector3, Vector3, Vector3, Vector3, Vector3, Vector3, Vector3, float, float, out int, out bool)"/>),
    /// counted on from <paramref name="roll"/> at <paramref name="from"/>, which lies <paramref name="at"/> radians round:
    /// once going round one way, once the other. NaN all round where the roll is not known.
    /// </summary>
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

    /// <summary>
    /// How far round its forearm a palm facing <paramref name="facing"/> is from one facing <paramref name="natural"/>,
    /// in radians from minus half a turn to half a turn: the roll the wrist needs. NaN where either lies along the forearm.
    /// </summary>
    public static float Roll(Vector3 forearm, Vector3 natural, Vector3 facing)
    {
        var a = Flat(natural, forearm);
        var b = Flat(facing, forearm);
        return a.LengthSquared() < 0.01f || b.LengthSquared() < 0.01f ? float.NaN : Signed(Vector3.Normalize(a), Vector3.Normalize(b), forearm);
    }

    /// <summary>
    /// The line two held hands turn around: along both forearms when they point the same way, along either when
    /// they point at each other. Unit length.
    /// </summary>
    public static Vector3 Around(Vector3 forearmA, Vector3 forearmB)
    {
        var around = forearmA + forearmB;
        if (around.LengthSquared() < 0.36f)
            around = forearmA - forearmB;
        if (around.LengthSquared() < 1e-8f)
            around = Vector3.UnitY;
        return Vector3.Normalize(around);
    }

    /// <summary>
    /// The direction between two held palms on its way from what it was to what it should be. It goes round the
    /// line the hands turn around, the way hands turn over: rolling about the forearms. The straight way from one
    /// arrangement to its opposite could lead anywhere, through a palm facing along its own forearm for one.
    /// </summary>
    /// <param name="from"> Last frame's direction, unit length. </param>
    /// <param name="to"> The direction wanted, unit length. </param>
    /// <param name="around"> The line the hands turn around, unit length. </param>
    /// <param name="share"> How much of the way to go, 0 to 1. </param>
    /// <param name="way"> 1 or -1 to go round that way (see <see cref="ContactNormal(Vector3, Vector3, Vector3, Vector3, Vector3, Vector3, Vector3, float, float, out int, out bool)"/>), however far that is; 0 for the short way. </param>
    public static Vector3 RollToward(Vector3 from, Vector3 to, Vector3 around, float share, int way = 0)
    {
        var flatFrom = Flat(from, around);
        var flatTo = Flat(to, around);

        // Directions that lie along the line have no place on the circle around it: those go the straight way.
        if (flatFrom.LengthSquared() < 0.09f || flatTo.LengthSquared() < 0.09f)
            return DeformMath.TurnToward(from, to, DeformMath.AngleDegrees(from, to) * share);

        // Round the line by a share of the angle between them, and toward the wanted height above the circle.
        var swing = Signed(Vector3.Normalize(flatFrom), Vector3.Normalize(flatTo), around);
        if (way * swing < 0f && MathF.Abs(swing) > 0.5f * MathF.PI)
            swing += way * 2f * MathF.PI;
        var rise = MathF.Asin(Math.Clamp(Vector3.Dot(from, around), -1f, 1f));
        var wantedRise = MathF.Asin(Math.Clamp(Vector3.Dot(to, around), -1f, 1f));
        var height = rise + (wantedRise - rise) * share;
        var onCircle = Vector3.Transform(Vector3.Normalize(flatFrom), Quaternion.CreateFromAxisAngle(around, swing * share));
        return Vector3.Normalize(onCircle * MathF.Cos(height) + around * MathF.Sin(height));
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
        var clear = hasPrevious ? size > 20f * Degree && size < 160f * Degree : size > 3f * Degree && size < 177f * Degree;
        if (clear)
            side = angle < 0f ? -1f : 1f;

        var wanted = side * Math.Clamp(size, CrossAtLeast * Degree, CrossAtMost * Degree);
        var change = Wrap(wanted - angle);

        // Each hand does half of it.
        fingersA = Vector3.Transform(a, Quaternion.CreateFromAxisAngle(contact, -0.5f * change));
        fingersB = Vector3.Transform(b, Quaternion.CreateFromAxisAngle(contact, 0.5f * change));
        return true;
    }

    /// <summary>
    /// The turn that brings a hand from the way the arm leaves it to the way it is held: its palm facing
    /// <paramref name="palmWanted"/>, its fingers pointing as near to where they point already as that allows,
    /// then bent sideways toward <paramref name="fingersWanted"/> as far as a wrist goes.
    /// </summary>
    /// <remarks>
    /// There is exactly one such turn for every arrangement, and it changes smoothly as the arms move. The one
    /// place the fingers have no direction of their own is a forearm that points straight into the other palm:
    /// there they keep the direction they had, <paramref name="fingersKept"/>.
    /// </remarks>
    /// <param name="palmNow"> Unit direction the palm faces as the arm leaves it. </param>
    /// <param name="fingersNow"> Unit direction the fingers point as the arm leaves it, at a right angle to the palm's. </param>
    /// <param name="palmWanted"> Unit direction the palm should face. </param>
    /// <param name="fingersWanted"> Where the fingers should point to lie across the other hand, or zero. </param>
    /// <param name="fingersKept"> Where the fingers pointed last frame, or zero. </param>
    /// <param name="radialSign">
    /// Which way round the palm's direction a turn takes the fingers toward the thumb: 1, or -1 for a hand whose positive
    /// turns go toward the little finger; then the bend goes no further than <see cref="RadialMost"/> that way and
    /// <see cref="UlnarMost"/> the other. 0: <see cref="WristSideways"/> either way.
    /// </param>
    public static Quaternion HeldTurn(Vector3 palmNow, Vector3 fingersNow, Vector3 palmWanted, Vector3 fingersWanted, Vector3 fingersKept, float radialSign = 0f)
    {
        // Where the fingers point by themselves: where they point now, laid flat against the wanted palm.
        var natural = Flat(fingersNow, palmWanted);
        var wanted = Flat(fingersWanted, palmWanted);
        var kept = Flat(fingersKept, palmWanted);

        // Little is left of that when the hand has to bend far over at the wrist. What it had then counts for more.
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
            // Fingers wanted the opposite way could be reached round either side, so that asks for no bend at all.
            var angle = Signed(natural, Vector3.Normalize(wanted), palmWanted);
            var (low, high) = radialSign > 0f ? (-UlnarMost, RadialMost) : radialSign < 0f ? (-RadialMost, UlnarMost) : (-WristSideways, WristSideways);
            var bend = Math.Clamp(angle, low * Degree, high * Degree)
                       * (1f - DeformMath.SmoothStep(140f * Degree, 178f * Degree, MathF.Abs(angle)));
            fingers = Vector3.Transform(natural, Quaternion.CreateFromAxisAngle(palmWanted, bend));
        }

        return Quaternion.Normalize(Attitude(palmWanted, fingers) * Quaternion.Conjugate(Attitude(palmNow, fingersNow)));
    }

    /// <summary> A direction with the part along <paramref name="normal"/> taken out. Not unit length. </summary>
    private static Vector3 Flat(Vector3 direction, Vector3 normal) => direction - normal * Vector3.Dot(direction, normal);

    /// <summary> How far a wrist may bend each way, in degrees: toward the palm, back, toward the thumb, toward the little finger. </summary>
    public readonly record struct WristLimits(float Flex, float Extend, float Radial, float Ulnar)
    {
        public static readonly WristLimits Held = new(FlexMost, ExtendMost, RadialMost, UlnarMost);

        /// <summary> These, or further where the animation itself bends the wrist further: what it does by itself stays. </summary>
        public WristLimits Allowing(float flex, float side)
            => new(MathF.Max(Flex, flex), MathF.Max(Extend, -flex), MathF.Max(Radial, side), MathF.Max(Ulnar, -side));
    }

    /// <summary>
    /// How a hand is bent against its forearm, in degrees: toward the palm above zero (flexion) or back below it
    /// (extension), and toward the thumb above zero (radial) or the little finger below it (ulnar). The hand is turned
    /// by <paramref name="turn"/> from its own axes into the forearm's.
    /// </summary>
    /// <param name="along"> The forearm's direction, elbow to wrist, in the forearm bone's axes; unit length. </param>
    /// <param name="fingers"> Wrist to the middle finger's base, in the hand bone's axes; unit length. </param>
    /// <param name="palm"> The way the palm faces, in the hand bone's axes, at a right angle to the fingers; unit length. </param>
    /// <param name="radial"> Toward the thumb's side, in the hand bone's axes, at a right angle to both; unit length. </param>
    public static (float Flex, float Side) WristAngles(Quaternion turn, Vector3 along, Vector3 fingers, Vector3 palm, Vector3 radial)
    {
        var fd = Vector3.Dot(along, Vector3.Transform(fingers, turn));
        var fn = Vector3.Dot(along, Vector3.Transform(palm, turn));
        var fr = Vector3.Dot(along, Vector3.Transform(radial, turn));
        return (MathF.Atan2(-fn, fd) / Degree, MathF.Asin(Math.Clamp(-fr, -1f, 1f)) / Degree);
    }

    /// <summary>
    /// A hand's turn against its forearm (see <see cref="WristAngles"/>) brought within <paramref name="limits"/> by the
    /// least turn of the hand that does it: about a line at a right angle to the forearm, so how far round the forearm
    /// the hand is stays as it was. Changes smoothly with the turn asked for, so a hand that meets a limit stops there
    /// instead of snapping.
    /// </summary>
    public static Quaternion KeepWrist(Quaternion turn, Vector3 along, Vector3 fingers, Vector3 palm, Vector3 radial, in WristLimits limits)
    {
        var (flex, side) = WristAngles(turn, along, fingers, palm, radial);
        var keptFlex = Math.Clamp(flex, -limits.Extend, limits.Flex);
        var keptSide = Math.Clamp(side, -limits.Ulnar, limits.Radial);
        if (!float.IsFinite(flex + side) || (keptFlex == flex && keptSide == side))
            return turn;

        // Where the forearm would have to point, seen from the hand as it is, for the bend kept; the hand turns so it does.
        var (sinFlex, cosFlex) = MathF.SinCos(keptFlex * Degree);
        var (sinSide, cosSide) = MathF.SinCos(keptSide * Degree);
        var seen = Vector3.Transform(fingers, turn) * (cosSide * cosFlex) - Vector3.Transform(palm, turn) * (cosSide * sinFlex) - Vector3.Transform(radial, turn) * sinSide;
        return Quaternion.Normalize(DeformMath.FromTo(Vector3.Normalize(seen), along) * turn);
    }

    /// <summary>
    /// The turn that brings a forearm from one direction to another the way an elbow does it: about the elbow's
    /// hinge, then what little is left. The shortest turn would do the same for an elbow that bends a little, but
    /// for one folded almost shut it has no settled axis, and the roll it gives the forearm spins.
    /// </summary>
    /// <param name="from"> The forearm's direction before, unit length. </param>
    /// <param name="to"> Where it should point, unit length. </param>
    /// <param name="hinge"> The elbow's hinge, unit length: at a right angle to the plane the arm bends in. </param>
    public static Quaternion BendTurn(Vector3 from, Vector3 to, Vector3 hinge)
    {
        var flatFrom = Flat(from, hinge);
        var flatTo = Flat(to, hinge);
        if (flatFrom.LengthSquared() < 0.04f || flatTo.LengthSquared() < 0.04f)
            return DeformMath.FromTo(from, to);

        var bend = Quaternion.CreateFromAxisAngle(hinge, Signed(Vector3.Normalize(flatFrom), Vector3.Normalize(flatTo), hinge));
        return Quaternion.Normalize(DeformMath.FromTo(Vector3.Normalize(Vector3.Transform(from, bend)), to) * bend);
    }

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

    /// <summary>
    /// A wrist on its way from how it was turned last frame to how it should be turned now. It gets most of the
    /// way within a few frames and never turns faster than a wrist does, so whatever the arms do under a hold, the
    /// hand cannot snap from one attitude to another.
    /// </summary>
    /// <param name="most"> The most that may be left to go afterwards, in degrees. Without time passing, this is all that moves it. </param>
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

    /// <summary>
    /// An arm bone that has to point along <paramref name="direction"/>, rolled about that direction part of the way
    /// from how it lay last frame to how it would lie by itself. Where the bone points is never touched, only the
    /// roll, which is the part that has no good answer when an arm is bent far from the pose it came from.
    /// </summary>
    /// <param name="before"> The bone's turn last frame. </param>
    /// <param name="beforeDirection"> Where it pointed then. </param>
    /// <param name="natural"> The bone's turn as worked out from this frame's pose alone. It points along <paramref name="direction"/>. </param>
    /// <param name="most"> The most roll that may be left over afterwards, in degrees. </param>
    public static Quaternion FollowRoll(Quaternion before, Vector3 beforeDirection, Quaternion natural, Vector3 direction, float deltaSeconds, float most)
    {
        // Last frame's bone, carried to the new direction the short way. What is then left between it and the
        // natural one is a turn about the direction itself.
        var carried = Quaternion.Normalize(DeformMath.FromTo(beforeDirection, direction) * before);
        var rest = Quaternion.Normalize(natural * Quaternion.Conjugate(carried));
        var roll = TwistAngle(rest, direction);

        // About half a circle either way is no direction at all: the bone stays as it was rather than pick one
        // way this frame and the other the next.
        var size = MathF.Abs(roll) / Degree;
        var left = size > Undecided ? MathF.Min(size, MathF.Max(most, 0f)) : Left(size, deltaSeconds, ArmSettle, ArmFastest, most);
        if (left < 0.01f || !float.IsFinite(left))
            return natural;

        return Quaternion.Normalize(Quaternion.CreateFromAxisAngle(direction, -MathF.Sign(roll) * left * Degree) * natural);
    }

    /// <summary>
    /// The side the elbow goes to, swung round the arm's line part of the way from where it was last frame to
    /// where the pose has it. A pose that says little about the side pulls little.
    /// </summary>
    /// <param name="before"> The side last frame, unit length. </param>
    /// <param name="natural"> The side by this frame's pose, unit length, at a right angle to <paramref name="axis"/>. </param>
    /// <param name="clear"> How much the pose's side is worth, 0 to 1. </param>
    /// <param name="axis"> Unit direction from the shoulder to where the wrist goes. </param>
    /// <param name="most"> The most the two may differ afterwards, in degrees. </param>
    public static Vector3 FollowSide(Vector3 before, Vector3 natural, float clear, Vector3 axis, float deltaSeconds, float most)
    {
        var was = Flat(before, axis);
        if (was.LengthSquared() < 0.01f || deltaSeconds <= 0f)
            return natural;

        was = Vector3.Normalize(was);
        var swing = Signed(was, natural, axis);
        var pull = DeformMath.SmoothStep(0.03f, 0.3f, clear);

        // As with the roll: the other side of the arm is no direction to go round in.
        var size = MathF.Abs(swing) / Degree;
        var left = size > Undecided ? MathF.Min(size, MathF.Max(most, 0f)) : Left(size, deltaSeconds, ArmSettle, ArmFastest, most, pull);
        if (left < 0.01f || !float.IsFinite(left))
            return natural;

        return Vector3.Normalize(Vector3.Transform(natural, Quaternion.CreateFromAxisAngle(axis, -MathF.Sign(swing) * left * Degree)));
    }

    /// <summary>
    /// A share of a turn, taken along the way the turn itself goes: the long way round, for a turn handed over as
    /// one. The usual shortest-way blend changes sides the moment a turn passes half a circle.
    /// </summary>
    public static Quaternion Part(Quaternion turn, float share)
    {
        var w = Math.Clamp(turn.W, -1f, 1f);
        var size = MathF.Sqrt(MathF.Max(0f, 1f - w * w));
        if (size < 1e-5f)
            return Quaternion.Identity;

        var axis = new Vector3(turn.X, turn.Y, turn.Z) / size;
        return Quaternion.CreateFromAxisAngle(axis, 2f * MathF.Acos(w) * share);
    }

    /// <summary>
    /// Which way round a held wrist goes from where the animation has it to where the hold has it: the turn
    /// <paramref name="off"/> written the short way, under half a turn, or the long way, past it (see <see cref="Part"/>).
    /// </summary>
    /// <remarks>
    /// A hold that is only part of the way there takes that share of one or the other, and the two are that share of a
    /// whole turn apart: changing from one to the other is a hand that flicks, and then goes on round to its new place
    /// the long way. So the way is the one it went last frame, however far round the hold turns meanwhile. Only where
    /// both come to the same hand, to within <see cref="WayAny"/> of a whole turn, does it start over: all but let go
    /// of, the short way; held all the way, the way that agrees with how far round the hand has gone
    /// (<paramref name="roll"/>), so a hand rolled a little past half a turn goes back the way it came when let go of.
    /// </remarks>
    /// <param name="before"> The turn as it was gone last frame. </param>
    /// <param name="continued"> Last frame's wrist is there to go on from. </param>
    /// <param name="weight"> How far the hold has taken hold, 0 to 1. </param>
    /// <param name="roll"> How far round its forearm the hand has gone, counted on through half a turn (radians), where known: starting over, the way that agrees with it. </param>
    /// <param name="along"> The forearm's direction as the hand bone sees it, unit length, for <paramref name="roll"/>. </param>
    public static Quaternion WayRound(Quaternion off, Quaternion before, bool continued, float weight, float roll = float.NaN, Vector3 along = default)
    {
        if (continued && weight > WayAny && weight < 1f - WayAny)
            return Quaternion.Dot(off, before) < 0f ? Quaternion.Negate(off) : off;
        if (!continued || weight <= WayAny || !float.IsFinite(roll) || along == Vector3.Zero)
            return off.W < 0f ? Quaternion.Negate(off) : off;

        var other = Quaternion.Negate(off);
        return MathF.Abs(RollOf(off, along) - roll) <= MathF.Abs(RollOf(other, along) - roll) ? off : other;
    }

    /// <summary>
    /// How far a turn goes around an axis, in radians: from minus a whole turn to a whole turn, as the turn is
    /// written (one past half a turn is the long way round), or from minus half a turn to half a turn with <paramref name="wrap"/>.
    /// </summary>
    public static float RollOf(Quaternion turn, Vector3 axis, bool wrap = false)
    {
        var roll = 2f * MathF.Atan2(Vector3.Dot(new Vector3(turn.X, turn.Y, turn.Z), axis), turn.W);
        return wrap ? Wrap(roll) : roll;
    }

    /// <summary> So little of a hold, or of letting go, that either way round is the same hand: a two-hundredth, under 2 degrees of a whole turn. </summary>
    public const float WayAny = 0.005f;

    /// <summary>
    /// How much of a turn goes around an axis, in radians, for the forearm's skin to follow. A hand turned right
    /// round could have got there either way, so the answer fades to nothing toward half a circle instead of
    /// jumping from one side to the other.
    /// </summary>
    public static float TwistAbout(Quaternion turn, Vector3 axis)
    {
        var twist = TwistAngle(turn, axis);
        return twist * (1f - DeformMath.SmoothStep(90f * Degree, 180f * Degree, MathF.Abs(twist)));
    }

    /// <summary> An angle on its way from what it was last frame to what it should be now, in radians, as gently as an arm bone rolls. </summary>
    /// <param name="most"> The most that may be left to go afterwards, in degrees. </param>
    /// <summary> A turn this close to half a circle, in degrees, could go either way round, so it is not begun. </summary>
    private const float Undecided = 160f;

    public static float FollowAngle(float from, float to, float deltaSeconds, float most)
    {
        var gap = to - from;
        var left = Left(MathF.Abs(gap) / Degree, deltaSeconds, ArmSettle, ArmFastest, most);
        return left < 0.01f || !float.IsFinite(left) ? to : to - MathF.Sign(gap) * left * Degree;
    }

    /// <summary>
    /// How much of a gap of <paramref name="size"/> degrees is left after one more frame of following: most of it
    /// goes within a few times <paramref name="settle"/>, never faster than <paramref name="fastest"/> degrees a
    /// second, and never more than <paramref name="most"/> degrees stays. A pose that says little pulls less.
    /// </summary>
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
