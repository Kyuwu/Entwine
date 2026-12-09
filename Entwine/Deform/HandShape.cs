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

    /// <summary> A hand's grip, joint by joint from the knuckle, in degrees from straight: what a hand on a body closes a share of. </summary>
    public static readonly float[] FullGrip = [35f, 50f, 30f];

    /// <summary> The grip of a hand holding a hand, joint by joint from the knuckle, in degrees from straight: all four fingers alike, round the back of the other hand. </summary>
    public static readonly float[] HoldGripDegrees = [45f, 60f, 35f];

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
    /// What an arm can still do for its hand's roll besides the wrist: how far the upper arm has rolled along with the
    /// hand already, in radians, counted the way the hand's roll is; and how far it can at the most, either way.
    /// </summary>
    public readonly record struct RollHelp(float Taken, float Most);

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
    /// <param name="fits">
    /// False where the answer would roll a wrist further than a wrist goes: further than <see cref="RollKeep"/> for hands
    /// that hold (<see cref="RollTake"/> for hands not held yet, whose rolls are not known and go the short way), past
    /// what its upper arm can still take of it (<paramref name="helpA"/>, <paramref name="helpB"/>). No arrangement
    /// suits both hands then: the hold is not for taking, or keeping, rather than a wrist wrung.
    /// </param>
    /// <param name="withA">
    /// How much of the turning the second hand is to do, 0 to 1: a half where both arms are as calm as each other. An
    /// arm its animation throws about, under an emote, does most of it, so the arrangement stays where the calm
    /// hand lies easily and is not turned over by every swing of the other.
    /// </param>
    /// <param name="tighter"> How much short of as far as a wrist goes both have to stay for the answer to fit, in degrees. </param>
    public static Vector3 ContactNormal(Vector3 forearmA, Vector3 palmA, Vector3 forearmB, Vector3 palmB, Vector3 fromAToB, Vector3 previous, Vector3 from, float rollA, float rollB, out int way, out bool fits,
        RollHelp helpA = default, RollHelp helpB = default, float withA = 0.5f, float tighter = 0f)
    {
        var (countsA, countsB) = (2f * Math.Clamp(withA, 0f, 1f), 2f * (1f - Math.Clamp(withA, 0f, 1f)));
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
            var cost = countsA * turnA * turnA + countsB * turnB * turnB;

            // Each hand's roll from its own palm at this direction, counted on from where the hands are going round one
            // way or the other: rolled past half a turn on the way there, the hands count against it, and the way with
            // less of that is the way. Hands not held yet go the short way. (Whether the wrists turn that far at all
            // is for the answer's "fits" to say, below: it does not change which direction is best.)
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

            // A palm facing along its own forearm needs the hand bent right back or forward at the wrist, which a
            // hand only does so far and which looks broken past that; rolling the forearm round does not. So
            // bending counts for more than turning.
            var bendA = WristBend(forearmA, c);
            var bendB = WristBend(forearmB, c);
            cost += MathF.Min(BendCost * (countsA * bendA * bendA + countsB * bendB * bendB), BendMost);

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

        // Whether the wrists can turn that far.
        var most = ((counted ? RollKeep : RollTake) - tighter) * Degree;
        fits = MathF.Min(MathF.Max(Past(forwardA[best], most, helpA), Past(forwardB[best], most, helpB)), MathF.Max(Past(backA[best], most, helpA), Past(backB[best], most, helpB))) <= 0f;
        return e1 * MathF.Cos(angle) + e2 * MathF.Sin(angle);
    }

    /// <summary> Past half a turn a palm rolled from its own is counted against an arrangement, and past this rules a direction out, in degrees: so two hands that turn over go the way that brings them back. </summary>
    public const float RollFree = 180f, RollMost = 185f;

    /// <summary>
    /// How far a held wrist rolls round its forearm from its own palm at the most, in degrees, with the upper arm's
    /// share taken off (see <see cref="RollHelp"/>): a hold that would need more is let go of; and how far for a hold
    /// to begin. About what a forearm turns, with a margin: 85 to 90 degrees either way from a hand hanging palm in.
    /// </summary>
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

    /// <summary>
    /// How far a hand on skin lets its wrist bend back or forward before the palm tilts off the skin instead, in degrees:
    /// a comfortable share of <see cref="ExtendMost"/> and <see cref="FlexMost"/>, so the wrist never has to sit at its limit.
    /// </summary>
    public const float SkinExtend = 36f, SkinFlex = 40f;

    /// <summary>
    /// The same for a pet, which strokes with the fingers as much as the palm: the wrist bends less and the palm tilts
    /// further (<see cref="SkinPetTiltMost"/>), the fingers along the skin rather than the wrist bent back.
    /// </summary>
    public const float SkinPetExtend = 24f, SkinPetFlex = 32f, SkinPetTiltMost = 40f;

    /// <summary> How far a palm on skin tilts off it at the most, in degrees, so the wrist bends less: past that, the wrist's own limits take the rest. </summary>
    public const float SkinTiltMost = 16f;

    /// <summary> How much of what a wrist bends sideways a hand on skin uses to point its fingers the way they are asked, rather than on from the forearm. </summary>
    public const float SkinSideShare = 0.6f;

    /// <summary>
    /// How a hand lies on skin with a natural wrist: the fingers on along the skin the way the forearm points, so the hand
    /// goes on from the forearm instead of turning back; turned toward <paramref name="fingersWanted"/> no further than
    /// <see cref="SkinSideShare"/> of what the wrist bends sideways; the palm flat on the skin where the wrist bends that far
    /// comfortably (<see cref="SkinExtend"/>, <see cref="SkinFlex"/>), otherwise tilted off it, by up to
    /// <see cref="SkinTiltMost"/>: the fingers' end first where the forearm comes into the skin, the heel of the hand
    /// first where it comes from beyond it. Everything changes smoothly with the forearm.
    /// </summary>
    /// <param name="forearm"> Elbow to wrist, unit length. </param>
    /// <param name="normal"> Out of the skin, unit length. </param>
    /// <param name="palmNow"> Which way the palm faces as the forearm carries the hand, unit length: where the forearm points straight into the skin, the hand bends straight back from there. </param>
    /// <param name="fingersWanted"> Where the fingers are asked to point along the skin, as round a limb; zero for on from the forearm. </param>
    /// <param name="fingersKept"> Where the fingers pointed last frame, or zero: where the forearm says little, that counts. </param>
    /// <param name="radialSign"> As for <see cref="HeldTurn"/>. </param>
    /// <param name="rollBefore"> How far round its length the forearm has already been turned for this, in radians: counts toward <see cref="SkinRollMost"/>. </param>
    /// <param name="rollWas"> The whole roll last frame (see the result's Roll), or not a number: half a turn round is either way, and this says which. </param>
    /// <param name="wantedEitherWay"> <paramref name="fingersWanted"/> or the other way will do (round a limb from either side). </param>
    /// <param name="pet"> A pet: the wrist bends less and the palm tilts further (<see cref="SkinPetExtend"/>). </param>
    /// <param name="turnOver"> Asked for far enough round the other way, the hand goes round that way. Without, it stays turned back as far as it goes, however far round it is asked for: for a hand that stays on a place while the arm does whatever an emote has it do, which would otherwise wind it round and round. </param>
    /// <returns>
    /// The palm's direction and the fingers' (unit, at a right angle); the tilt off the skin in radians: above zero the
    /// fingers' end is nearer the skin, below zero the heel; how far the hand was turned back round the forearm from facing
    /// the skin, in radians (its edge then nearer); and the whole roll round the forearm from where it carried the hand,
    /// <paramref name="rollBefore"/> included.
    /// </returns>
    public static (Vector3 Palm, Vector3 Fingers, float Tilt, float Edge, float Roll) OnSkin(Vector3 forearm, Vector3 normal, Vector3 palmNow, Vector3 fingersWanted, Vector3 fingersKept, float radialSign,
        float rollBefore = 0f, float rollWas = float.NaN, bool turnOver = true, bool wantedEitherWay = false, Vector3 fingersBase = default, Vector3 fingersNow = default, bool pet = false)
    {
        // On from the forearm, laid along the skin.
        var flat = Flat(forearm, normal);
        var length = flat.Length();
        var fingers = length > 1e-6f ? flat / length : Vector3.Zero;

        // Given a way to start from instead (a hand left on a place, whose arm an emote may swing round anywhere: the
        // way from the forearm would swing round with it), from there, turned toward on from the forearm only as far
        // as the wrist bends sideways.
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

        // A forearm almost straight into the skin (or out of it) says little about that: the hand then bends straight
        // back (or forward) from where the forearm carries it, without turning round it, and what it had last frame counts.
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

        // Toward where they are asked to point, as far as a wrist bends sideways comfortably; nearly the other way, not at all.
        // A forearm that comes down onto the skin steeply leaves the way along it to the forearm's roll: there they point
        // as asked (round a limb, a foot), however far that is from on along the forearm.
        var palm = -normal;
        var wanted = Flat(fingersWanted, normal);
        if (wanted.LengthSquared() > 0.01f)
        {
            var free = 1f - DeformMath.SmoothStep(0.35f, 0.75f, length);
            if (free > 0f)
            {
                // Round a limb either way will do: the way the hand gets to by bending straight back, without turning round.
                var across = Vector3.Normalize(wanted);
                var back = Flat(Vector3.Dot(forearm, normal) < 0f ? -palmNow : palmNow, normal);
                if (wantedEitherWay && Vector3.Dot(across, back) < 0f)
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

        // How far the wrist would bend to lay the palm flat: above zero toward the palm, below back. Past what is
        // comfortable the palm tilts off the skin instead, as far as it may.
        var flex = MathF.Atan2(Vector3.Dot(forearm, normal), Vector3.Dot(forearm, fingers)) / Degree;
        var (extend, forward, tiltMost) = pet ? (SkinPetExtend, SkinPetFlex, SkinPetTiltMost) : (SkinExtend, SkinFlex, SkinTiltMost);
        var tilt = SoftOver(-flex - extend, tiltMost, 8f) - SoftOver(flex - forward, tiltMost, 8f);
        if (tilt != 0f)
        {
            var (sin, cos) = MathF.SinCos(tilt * Degree);
            (palm, fingers) = (Vector3.Normalize(-normal * cos - fingers * sin), Vector3.Normalize(fingers * cos - normal * sin));
        }

        // How far round its forearm that turns the hand from where the forearm carries it, the forearm's own share
        // counted in. A forearm and a shoulder turn a palm only so far: past that the hand turns back round the forearm,
        // and the skin is met by the hand's edge rather than the wrist wrung. Where the palm faces along the forearm
        // (bent right back) roll means little, and counts as little.
        // The turn's own part about the forearm (as the wrist's skin is wrung by it), whatever the palm does besides: a
        // palm bent right back to face along the forearm is turned round it by where the fingers point.
        var sure = fingersNow != Vector3.Zero ? 1f : DeformMath.SmoothStep(0.15f, 0.4f, MathF.Sqrt(MathF.Min(Flat(palmNow, forearm).LengthSquared(), Flat(palm, forearm).LengthSquared())));
        var edge = 0f;
        var roll = rollBefore;
        if (sure > 0f)
        {
            // The shorter way round, but near half a turn the way it went last frame, so a palm asked for about as far
            // round as it goes either way does not go round the other way and back from frame to frame; asked for
            // further round than that the other way, it goes that way (as the forearm carries it, never in a frame).
            roll = rollBefore + (fingersNow != Vector3.Zero
                ? TwistAngle(TurnTo(palmNow, fingersNow, palm, fingers), forearm)
                : Signed(Vector3.Normalize(Flat(palmNow, forearm)), Vector3.Normalize(Flat(palm, forearm)), forearm));
            if (float.IsFinite(rollWas))
            {
                var counted = rollWas + Wrap(roll - rollWas);
                if (!turnOver || MathF.Abs(counted) <= MathF.PI + SkinRollKeep * Degree)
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

    /// <summary>
    /// How far a hand on skin is turned round its forearm at the most, from where the forearm carries it as the animation
    /// had it, in degrees: about what a forearm turns and a shoulder adds. The forearm takes a share of it itself.
    /// </summary>
    public const float SkinRollMost = 115f;

    /// <summary> How far past half a turn, in degrees, a hand on skin's roll goes on the way it went before it goes round the other way. </summary>
    public const float SkinRollKeep = 30f;


    /// <summary>
    /// A wrist on skin on its way to how it should be turned: as a critically damped spring, so it sets off and stops
    /// gently whatever the turn asked for does, never faster than <see cref="WristFastest"/>, and with no more than
    /// <paramref name="most"/> degrees left to go. <paramref name="spin"/> is its turning speed, kept from frame to frame:
    /// an axis as long as the speed in radians a second, in the same space as the turns.
    /// </summary>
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
            // Never changing pace or way faster than a wrist does: so it never turns one way and straight back.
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

        // Never more than that left to go.
        var gone = Follow(now, to, 0f, most);
        return gone;
    }

    /// <summary> How quickly a wrist on skin follows (see <see cref="Spring"/>), in seconds: most of the way within about four times this. </summary>
    public const float SkinWristSettle = 0.035f;

    /// <summary> How fast a wrist on skin changes its turning speed at the most, in degrees a second each second. </summary>
    public const float SkinWristQuickest = 5000f;

    /// <summary>
    /// How far <paramref name="excess"/> is past zero, in degrees, given smoothly: nothing well below zero, coming in
    /// gently over <paramref name="soft"/> either side of it, and never more than <paramref name="most"/>, reached gently too.
    /// </summary>
    private static float SoftOver(float excess, float most, float soft)
    {
        if (excess <= -soft)
            return 0f;
        var over = excess < soft ? (excess + soft) * (excess + soft) / (4f * soft) : excess;

        // As far as it is over, until near the most; then gently up to it.
        var knee = MathF.Max(most - soft, 0f);
        return over <= knee ? over : knee + soft * (1f - MathF.Exp(-(over - knee) / MathF.Max(soft, 1e-3f)));
    }

    /// <summary> <paramref name="value"/> kept between <paramref name="low"/> and <paramref name="high"/> (below zero and above), meeting either gently over the last <paramref name="soft"/>. </summary>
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
    /// <summary>
    /// How much of a turn goes around an axis, in radians, the way round nearest <paramref name="near"/> (last frame's):
    /// counted on through half a turn rather than starting again from the other side; and never further than
    /// <see cref="TwistMost"/> either way, nor than half a turn from what it was.
    /// </summary>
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

    /// <summary> An angle on its way from what it was last frame to what it should be now, in radians, as gently as an arm bone rolls. </summary>
    /// <param name="most"> The most that may be left to go afterwards, in degrees. </param>
    /// <summary> A turn this close to half a circle, in degrees, could go either way round, so it is not begun. </summary>
    private const float Undecided = 160f;

    public static float FollowAngle(float from, float to, float deltaSeconds, float most)
        => FollowAngle(from, to, deltaSeconds, most, ArmSettle, ArmFastest);

    /// <summary> As <see cref="FollowAngle(float, float, float, float)"/>, in <paramref name="settle"/> seconds and at <paramref name="fastest"/> degrees a second at the most. </summary>
    public static float FollowAngle(float from, float to, float deltaSeconds, float most, float settle, float fastest)
    {
        var gap = to - from;
        var left = Left(MathF.Abs(gap) / Degree, deltaSeconds, settle, fastest, most);
        return left < 0.01f || !float.IsFinite(left) ? to : to - MathF.Sign(gap) * left * Degree;
    }

    /// <summary> How a hand on skin's share of its roll that the forearm takes follows what it should be: in seconds, and degrees a second at the most. Unhurried: it is what a body settles into. </summary>
    public const float SkinShareSettle = 0.12f, SkinShareFastest = 140f;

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
