using System;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> How a body bends for its limbs on things: as anybody would, or to be looked at: hips back and high, legs straight, back hollow, head up. </summary>
public enum BendPose
{
    Neutral,
    Teasing,
}

/// <summary> How far a body may go for a hand: its hips along the ground, down in its knees and up on its toes, in metres; how far it bows from its hips and hollows its back, in radians. </summary>
internal readonly record struct ReachRoom(float Level, float Down, float Up, float Bow, float Arch)
{
    public bool Any => Level > 0f || Down > 0f || Up > 0f || Bow > 0f;
}

/// <summary> A foot on a thing that stays there whatever the hands ask: its hip joint as the body stands, where its ankle is, how long its leg is, in metres, and whether its sole
/// lies flat; none with no length. </summary>
internal readonly record struct ReachFoot(Vector3 Hip, Vector3 Ankle, float Leg, bool Flat)
{
    /// <summary> How short a leg folds and how long it gets at the most, as shares of its length; how far forward its shin leans over a flat sole, and how far a bowed body and
    /// its thigh close on each other, in degrees. </summary>
    private const float FoldMost = 0.36f, LongMost = 0.985f, ShinMost = 28f, ThighMost = 130f;

    /// <summary> True when the leg still gets its foot there with the hip joint gone to a point and the body bowed so far over it: long and short enough, the ankle able to bend for it,
    /// and the belly off the thigh. Where the foot asks more than that already as the body stands, no more than it does then. </summary>
    public bool Holds(Vector3 hip, Vector3 front, Vector3 up, float bow)
    {
        if (!(Leg > 0f))
            return true;

        const float Rad = DeformMath.RadiansPerDegree;
        var ((far, shin, thigh), (was, wasShin, wasThigh)) = (Bends(hip, front, up), Bends(Hip, front, up));
        return far >= MathF.Min(FoldMost, was - 0.02f) && far <= MathF.Max(LongMost, was + 0.005f) && (!Flat || shin <= MathF.Max(ShinMost * Rad, wasShin + 0.05f))
               && thigh + bow <= MathF.Max(ThighMost * Rad, wasThigh + 0.05f);
    }

    /// <summary> How long the leg is then, as a share of all of it, and how far its shin leans forward from upright and its thigh from straight down, with thigh and shin as long as
    /// each other and the knee to the front. </summary>
    private (float Far, float Shin, float Thigh) Bends(Vector3 hip, Vector3 front, Vector3 up)
    {
        var from = hip - Ankle;
        var far = from.Length() / Leg;
        var (leans, half) = (MathF.Atan2(Vector3.Dot(from, front), Vector3.Dot(from, up)), MathF.Acos(Math.Clamp(far, -1f, 1f)));
        return (far, leans + half, half - leans);
    }
}

/// <summary> A body as it stands with nothing asked of it, for its hands to reach from: its spine, the middle of its hips, its front and its up, its room to go, how it bends, and the feet it has on things. </summary>
internal readonly record struct ReachBody(LeanSpine Spine, Vector3 Hips, Vector3 Front, Vector3 Up, ReachRoom Room, BendPose Pose = BendPose.Neutral, ReachFoot One = default, ReachFoot Two = default)
{
    /// <summary> Where the head sits on the neck as the body stands: what keeps off a wall. None told: a third of the upper body over the shoulder. </summary>
    public Vector3 Head { get; init; }

    /// <summary> The way across that a bow turns about: what is over the hips goes to the front. </summary>
    public Vector3 Side => Vector3.Cross(Up, Front);
}

/// <summary> One hand's part: its shoulder as the body stands, how far its arm gets, the point and the way the surface faces there, how far the back leans for it at the most, in degrees,
/// and what stands behind the point, for the head to keep off. </summary>
internal readonly record struct ReachHand(Vector3 Shoulder, float Arm, Vector3 Point, Vector3 Facing, float LeanMost, WallBehind Wall = default);

/// <summary> What a body does for its limbs on things: its hips along the ground and up (below zero: down in its knees), in metres; bowed from the hips, and its back hollowed, in radians. </summary>
internal readonly record struct ReachAim(Vector3 Level, float Rise, float Bow, float Arch)
{
    /// <summary> The whole move of the hips. </summary>
    public Vector3 Shift(in ReachBody body) => Level + body.Up * Rise;

    /// <summary> Where a point is then that goes with the hips, or with the upper back (<paramref name="upper"/>), which is hollowed first. </summary>
    public Vector3 Carry(in ReachBody body, Vector3 point, bool upper)
    {
        var side = body.Side;
        if (upper && Arch != 0f)
            point = body.Spine.Carried(point, side, -Arch);
        if (Bow != 0f)
            point = body.Hips + Vector3.Transform(point - body.Hips, Quaternion.CreateFromAxisAngle(side, Bow));
        return point + Shift(body);
    }

    /// <summary> The spine as it is then. </summary>
    public LeanSpine Carry(in ReachBody body)
    {
        var spine = body.Spine;
        spine.A = Carry(body, spine.A, upper: false);
        (spine.B, spine.C) = (Carry(body, spine.B, upper: true), Carry(body, spine.C, upper: true));
        return spine;
    }
}

/// <summary> How a body goes after hands it does not get to a point with ease. It goes down one way, from standing as it does to all it can, and only as far along as gets the
/// hand there: for a low spot ahead it bows from the hips and then bends its knees, for one beside it the knees come first, for a high one its toes, for a wall its hips go along. The
/// back leans the rest. Pure arithmetic: no game, no window. </summary>
internal static class ReachSolve
{
    /// <summary> How far a body bows from its hips and hollows its back at the most, in degrees; and how much further one that teases bows, as a share: it keeps its legs and
    /// its back straight for it. </summary>
    public const float BowMost = 68f, ArchMost = 32f, TeaseMore = 0.32f;

    /// <summary> How far the back leans before the rest of the body helps, in degrees: for a spot below the shoulder, for one above, and of a body that teases. </summary>
    private const float ComfortLow = 16f, ComfortHigh = 22f, ComfortTease = 6f;

    /// <summary> How far back the hips go for each metre down, and for a bow, as a share of the upper body's length: what keeps a body on its feet. </summary>
    private const float DownBack = 0.35f, BowBack = 0.16f;

    /// <summary> How far the hips stay from a wall they go toward, in metres on a body of usual size. Toward a table or the floor (facing up by these cosines) the hips do not go at
    /// all: it is in the way. </summary>
    public const float WallGap = 0.15f, FlatFrom = 0.5f, FlatTo = 0.8f;

    /// <summary> How much further ahead a spot down by the feet counts than it is, as a share of the upper body. </summary>
    private const float UnderAhead = 0.4f;

    /// <summary> How far a bow and the back's lean come to together at the most, in degrees: a little past level. Over something flat the shoulders stay this share of the upper body above
    /// it, so no chest goes through a counter. </summary>
    private const float FoldMost = 95f, ChestOver = 0.25f;

    /// <summary> How far before a wall the joint of the head stays, for the face that goes before it, and how much further off the bow alone keeps it, so the back has something left to
    /// lean: as shares of how high the head is over the hips. </summary>
    private const float FaceGap = 0.18f, BowGap = 0.16f;

    /// <summary> How far behind the chest a hand may be with the body bowed for the other one, as a sine: an arm goes no further back. </summary>
    private const float BehindMost = 0.57f;

    /// <summary> With a body that teases, how much further off a hand may stay than it would without, in metres: at the very edge of its reach the pose goes softly. </summary>
    private const float TeaseSlack = 0.01f;

    /// <summary> In how many steps the teasing pose is tried from none to all of it, how often the step where it ends is halved, and how much further along its way a hand may take the body from
    /// one step to the next for the pose to go on evenly. </summary>
    private const int TeaseSteps = 8, TeaseHalves = 5;
    private const float TeaseEven = 0.2f;

    /// <summary> How much lower than without the hips may be with the teasing pose, in metres. </summary>
    private const float TeaseLower = 0.04f;

    /// <summary> A hand this near its point is as good as there, as a share of the upper body: the arm has that much to spare, and the body does not go all the way down for the last of it. </summary>
    private const float NearEnough = 0.02f;

    /// <summary> Teasing, before any reach asks for it: how far it bows and hollows its back, in degrees; how far its hips are back, and up on its toes, as shares of the upper body's length. </summary>
    private const float TeaseBow = 42f, TeaseArch = 32f, TeaseBack = 0.16f, TeaseToes = 0.07f;

    /// <summary> Short of a point by more than this, in metres, a body begins, and has done, giving up on it: it stands rather than lunge after what it cannot have. </summary>
    public const float WaitFrom = 0.02f, WaitTo = 0.08f;

    /// <summary> An upper body of usual size, from the hips to a shoulder, in metres: what the lengths above go by. </summary>
    private const float UsualTorso = 0.55f;

    /// <summary> What the body does for one or two hands at once: each as far along its own way as it has to with what the other asks. A body that teases does as much of that as leaves every
    /// hand about where it would be without. With no hands: how it stands for a foot put on something. </summary>
    public static ReachAim Solve(in ReachBody body, ReadOnlySpan<ReachHand> hands)
    {
        var teases = -1f;
        return Solve(body, hands, ref teases, 0f);
    }

    /// <summary> The same from one step to the next. <paramref name="teases"/>: how much of the teasing pose it does, 0 to 1, below 0 for not known yet: that stays as long as it does for the
    /// hands and goes up by <paramref name="more"/> at the most, so the body never goes from one of two poses that would do to the other as a breath decides between them. </summary>
    public static ReachAim Solve(in ReachBody body, ReadOnlySpan<ReachHand> hands, ref float teases, float more)
    {
        var tease = body.Pose == BendPose.Teasing && body.Room.Arch > 0f;
        if (hands.Length == 0)
        {
            teases = tease ? 1f : -1f;
            return Keeping(body, Stance(body, default, 0f, tease ? 1f : 0f));
        }

        Span<Way> ways = stackalloc Way[2];
        Span<float> far = stackalloc float[2];
        Span<float> last = stackalloc float[2];
        Span<float> missed = stackalloc float[2];
        var count = Math.Min(hands.Length, 2);
        for (var i = 0; i < count; i++)
            ways[i] = Way.Of(body, hands[i]);

        var plain = Goes(body, hands, ways, far, count, 0f);
        var aim = plain;
        if (tease)
        {
            for (var i = 0; i < count; i++)
                missed[i] = Missing(body, hands[i], plain, ways[i].Lean(far[i], 0f)) + TeaseSlack;

            // On from the share it had while that does, and a little more where that does too.
            var most = teases >= 0f ? MathF.Min(teases, 1f) : 1f;
            var had = teases >= 0f ? Goes(body, hands, ways, last, count, most) : plain;
            if (teases >= 0f && Fit(body, hands, ways, last, count, had, plain, most, missed, TeaseSlack))
            {
                (aim, teases) = (had, most);
                if (MathF.Min(teases + more, 1f) is var next && next > teases)
                {
                    var with = Goes(body, hands, ways, far, count, next);
                    if (Even(far, last) && Fit(body, hands, ways, far, count, with, plain, next, missed))
                        (aim, teases) = (with, next);
                }
            }
            else
            {
                // Not known yet, or it no longer does: up from none as far as it goes on evenly, no further than it was. There at once, as the body goes from the one to the other softly.
                Goes(body, hands, ways, last, count, 0f);
                var (low, high) = (0f, 0f);
                for (var i = 0; i < TeaseSteps + TeaseHalves && low < most; i++)
                {
                    var share = high > 0f ? 0.5f * (low + high) : MathF.Min(low + 1f / TeaseSteps, most);
                    var with = Goes(body, hands, ways, far, count, share);
                    if (Even(far, last) && Fit(body, hands, ways, far, count, with, plain, share, missed))
                    {
                        (low, aim) = (share, with);
                        far.CopyTo(last);
                    }
                    else
                    {
                        high = share;
                    }
                }

                teases = low;
            }
        }
        else
        {
            teases = -1f;
        }

        return float.IsFinite(aim.Level.X + aim.Level.Y + aim.Level.Z + aim.Rise + aim.Bow + aim.Arch) ? aim : default;
    }

    /// <summary> True when neither hand takes the body much further along its way than before: past that it would be another pose. </summary>
    private static bool Even(ReadOnlySpan<float> far, ReadOnlySpan<float> last) => MathF.Max(MathF.Abs(far[0] - last[0]), MathF.Abs(far[1] - last[1])) <= TeaseEven;

    /// <summary> Where the body goes for its hands with so much of the teasing pose, and how far along its way each takes it: one hand at a time, each going on from what the other
    /// asks; twice over, so neither undoes the other. </summary>
    private static ReachAim Goes(in ReachBody body, ReadOnlySpan<ReachHand> hands, ReadOnlySpan<Way> ways, Span<float> far, int count, float tease)
    {
        far.Clear();
        for (var turn = 0; turn < (count > 1 ? 2 : 1); turn++)
        {
            for (var i = 0; i < count; i++)
                far[i] = First(body, hands[i], ways, far, i, count, tease);
        }

        return Merged(body, ways, far, count, tease);
    }

    /// <summary> True when a pose with so much teasing does for every hand: each misses its point by no more than <paramref name="most"/> (and <paramref name="spare"/>), none lies behind the
    /// chest, and the hips are about as high as without: one that teases has them up, not down on its heels. </summary>
    private static bool Fit(in ReachBody body, ReadOnlySpan<ReachHand> hands, ReadOnlySpan<Way> ways, ReadOnlySpan<float> far, int count, in ReachAim aim, in ReachAim plain, float tease,
        ReadOnlySpan<float> most, float spare = 0f)
    {
        if (aim.Rise < plain.Rise - (TeaseLower + 0.5f * spare / TeaseSlack * TeaseLower))
            return false;

        for (var i = 0; i < count; i++)
        {
            if (Missing(body, hands[i], aim, ways[i].Lean(far[i], tease)) > most[i] + spare || Behind(body, hands[i], aim))
                return false;
        }

        return true;
    }

    /// <summary> True when a hand's point lies further behind the chest than an arm goes back, once the body has bowed so. </summary>
    private static bool Behind(in ReachBody body, in ReachHand hand, in ReachAim aim)
        => Behind(body.Side, aim.Carry(body, body.Spine.A, upper: false), aim.Carry(body, hand.Shoulder, upper: true), hand.Point);

    /// <summary> The same for an upper body from a pivot low in the back to a shoulder, turned about a way across. </summary>
    public static bool Behind(Vector3 side, Vector3 pivot, Vector3 shoulder, Vector3 point)
    {
        var (trunk, to) = (shoulder - pivot, point - shoulder);
        var front = Vector3.Cross(side, trunk);
        var size = front.Length() * to.Length();
        return size > 1e-8f && -Vector3.Dot(to, front) > BehindMost * size;
    }

    /// <summary> How far a back may lean for a hand on top of such a bow, the hips moved so, in degrees: no more than <paramref name="most"/>, and the two together no deeper than leaves
    /// the chest off what the hand is on and the face off a wall. </summary>
    public static float LeanLeft(in ReachBody body, in ReachHand hand, float bow, Vector3 shift, float most)
    {
        var torso = MathF.Max(Vector3.Distance(hand.Shoulder, body.Hips), 1e-3f);
        var upright = WallShare(hand.Facing, body.Up);
        var left = OverFlat(Vector3.Dot(hand.Point - shift - body.Hips, body.Up), torso) - bow;
        if (upright > 0f || hand.Wall.Any)
        {
            // It leans the way the point lies from where the back hinges.
            var way = hand.Point - body.Spine.A - shift;
            way -= body.Up * Vector3.Dot(way, body.Up);
            way = way.LengthSquared() > 1e-8f ? Vector3.Normalize(way) : body.Front;
            var head = HeadOf(body, hand, torso);
            if (upright > 0f)
                left += (LeanBefore(body, head, hand.Point - shift, WallWay(hand.Facing, body.Up), way, bow) - left) * upright;
            if (hand.Wall.Any)
                left = MathF.Min(left, LeanBefore(body, head, hand.Wall.At - shift, WallWay(hand.Wall.Out, body.Up), way, bow));
        }

        return MathF.Min(most, MathF.Max(left, 0f) / DeformMath.RadiansPerDegree);
    }

    /// <summary> The wall a head keeps off for a hand there, the body bowed and moved so: the one the hand is on, or what stands behind something flat; none before anything else. </summary>
    public static HeadLimit HeadOff(in ReachBody body, in ReachHand hand, in ReachAim aim)
    {
        var (at, wall) = hand.Wall.Any ? (hand.Wall.At, WallWay(hand.Wall.Out, body.Up)) : WallShare(hand.Facing, body.Up) >= 0.5f ? (hand.Point, WallWay(hand.Facing, body.Up)) : default;
        if (wall == Vector3.Zero)
            return default;

        var head = HeadOf(body, hand, MathF.Max(Vector3.Distance(hand.Shoulder, body.Hips), 1e-3f));
        return new HeadLimit(aim.Carry(body, head, upper: true), at, wall, FaceGap * Vector3.Dot(head - body.Hips, body.Up));
    }

    /// <summary> How far a body folds over something flat so high over its hips, in radians, bow and lean together. </summary>
    private static float OverFlat(float above, float torso)
        => MathF.Min(MathF.Acos(Math.Clamp(above / torso + ChestOver, -1f, 1f)), FoldMost * DeformMath.RadiansPerDegree);

    /// <summary> How much of a wall a surface is, 0 to 1: one that faces up is a table or a floor. </summary>
    private static float WallShare(Vector3 facing, Vector3 up) => 1f - DeformMath.SmoothStep(FlatFrom, FlatTo, Vector3.Dot(facing, up));

    /// <summary> Where the head sits on the neck, as far as told. </summary>
    private static Vector3 HeadOf(in ReachBody body, in ReachHand hand, float torso) => body.Head != Vector3.Zero ? body.Head : hand.Shoulder + body.Up * (0.35f * torso);

    /// <summary> How far a body bowed so may still lean its back that way along the ground, in radians, before its face is at a wall (a point of it, and the way it faces): the head goes
    /// forward with both, with the lean from where the back hinges. As far as it likes along a wall or away from it. </summary>
    private static float LeanBefore(in ReachBody body, Vector3 head, Vector3 at, Vector3 wall, Vector3 way, float bow)
    {
        var into = -Vector3.Dot(way, wall);
        if (into < 0.05f)
            return MathF.PI;

        var (tall, low) = (Vector3.Dot(head - body.Hips, body.Up), Vector3.Dot(body.Spine.A - body.Hips, body.Up));
        var bowed = MathF.Sin(bow);
        var left = Vector3.Dot(head - at, wall) - FaceGap * tall + Vector3.Dot(body.Front, wall) * tall * bowed;
        var sine = bowed + left / (into * MathF.Max(tall - low, 1e-3f));
        return sine >= 1f ? MathF.PI : MathF.Asin(MathF.Max(sine, -1f)) - bow;
    }

    /// <summary> How far a body bows before a wall, in radians, with its head that much off it that its back can still lean; <paramref name="toward"/>: how far its hips go to the wall. </summary>
    private static float BowBefore(in ReachBody body, Vector3 head, Vector3 at, Vector3 wall, float torso, float toward)
    {
        var into = -Vector3.Dot(body.Front, wall);
        if (into < 0.05f)
            return MathF.PI * 0.5f;

        var tall = Vector3.Dot(head - body.Hips, body.Up);
        var sine = (Vector3.Dot(head - at, wall) - toward - (FaceGap + BowGap) * tall) / (into * MathF.Max(tall - BowBack * torso, 1e-3f));
        return sine >= 1f ? MathF.PI * 0.5f : MathF.Asin(MathF.Max(sine, 0f));
    }

    /// <summary> Which way a surface faces along the ground; zero for a floor or a table. </summary>
    private static Vector3 WallWay(Vector3 facing, Vector3 up)
    {
        var wall = facing - up * Vector3.Dot(facing, up);
        return wall.LengthSquared() > 1e-6f ? Vector3.Normalize(wall) : Vector3.Zero;
    }

    /// <summary> How far a hand still stays short of its point, in metres, once the body has done that and the back leans all it may; endless for a point that is none. </summary>
    public static float Short(in ReachBody body, in ReachHand hand, in ReachAim aim)
    {
        var left = Missing(body, hand, aim, hand.LeanMost);
        return float.IsFinite(left + hand.Point.X + hand.Point.Y + hand.Point.Z) ? left : float.MaxValue;
    }

    /// <summary> How far along its way one hand takes the body, 0 to 1: as little as gets it there, or as far as brings it nearest where nothing does. </summary>
    private static float First(in ReachBody body, in ReachHand hand, ReadOnlySpan<Way> ways, Span<float> far, int which, int count, float tease)
    {
        const int Steps = 10;
        Span<float> left = stackalloc float[Steps + 1];
        var nearest = 0;
        for (var k = 0; k <= Steps; k++)
        {
            left[k] = Left(body, hand, ways, far, which, count, tease, k / (float)Steps);
            if (!(left[k] > 0f))
                return k == 0 ? 0f : Edge(body, hand, ways, far, which, count, tease, (k - 1) / (float)Steps, k / (float)Steps);

            // A step nearer than both beside it: it may get there between them, as going on down takes the hand off again.
            if (k > 1 && left[k - 1] < left[k - 2] && left[k - 1] <= left[k])
            {
                var at = Least(body, hand, ways, far, which, count, tease, (k - 2) / (float)Steps, k / (float)Steps);
                var still = Left(body, hand, ways, far, which, count, tease, at);
                if (!(still > 0f))
                    return Edge(body, hand, ways, far, which, count, tease, (k - 2) / (float)Steps, at);
                if (still < NearEnough * ways[which].Torso)
                    return at;
            }

            if (left[k] < left[nearest] - 1e-5f)
                nearest = k;
        }

        // Past all reach: between the steps beside the nearest one, so the last bit out does not drop the body all the way down.
        return Least(body, hand, ways, far, which, count, tease, Math.Max(nearest - 1, 0) / (float)Steps, Math.Min(nearest + 1, Steps) / (float)Steps);
    }

    /// <summary> Where between a share that falls short and one that gets there the hand begins to get there. </summary>
    private static float Edge(in ReachBody body, in ReachHand hand, ReadOnlySpan<Way> ways, Span<float> far, int which, int count, float tease, float low, float high)
    {
        for (var i = 0; i < 10; i++)
        {
            var middle = 0.5f * (low + high);
            if (Left(body, hand, ways, far, which, count, tease, middle) > 0f)
                low = middle;
            else
                high = middle;
        }

        return high;
    }

    /// <summary> Where between two shares the hand comes nearest to its point. </summary>
    private static float Least(in ReachBody body, in ReachHand hand, ReadOnlySpan<Way> ways, Span<float> far, int which, int count, float tease, float from, float to)
    {
        for (var i = 0; i < 12; i++)
        {
            var third = (to - from) / 3f;
            if (Left(body, hand, ways, far, which, count, tease, from + third) <= Left(body, hand, ways, far, which, count, tease, to - third))
                to -= third;
            else
                from += third;
        }

        return 0.5f * (from + to);
    }

    private static float Left(in ReachBody body, in ReachHand hand, ReadOnlySpan<Way> ways, Span<float> far, int which, int count, float tease, float at)
    {
        var was = far[which];
        far[which] = at;
        var left = Missing(body, hand, Merged(body, ways, far, count, tease), ways[which].Lean(at, tease));
        far[which] = was;
        return left;
    }

    /// <summary> What two hands ask, as one: the deeper bow, the lower knees or the higher toes, and between the ways their hips would go; as far as the feet on things allow. </summary>
    private static ReachAim Merged(in ReachBody body, ReadOnlySpan<Way> ways, ReadOnlySpan<float> far, int count, float tease)
        => Keeping(body, Asked(body, ways, far, count, tease));

    /// <summary> As much of a posture as leaves every foot on a thing where it is: the hips go less far first, then the body bows less. </summary>
    private static ReachAim Keeping(in ReachBody body, in ReachAim asked)
    {
        if ((!(body.One.Leg > 0f) && !(body.Two.Leg > 0f)) || Keeps(body, asked))
            return asked;

        var still = asked with { Level = Vector3.Zero, Rise = 0f };
        var (from, to) = Keeps(body, still) ? (still, asked) : (default(ReachAim), still);
        var (low, high) = (0f, 1f);
        for (var i = 0; i < 9; i++)
        {
            var middle = 0.5f * (low + high);
            if (Keeps(body, Between(from, to, middle)))
                low = middle;
            else
                high = middle;
        }

        return Between(from, to, low);
    }

    private static bool Keeps(in ReachBody body, in ReachAim aim)
        => body.One.Holds(aim.Carry(body, body.One.Hip, upper: false), body.Front, body.Up, aim.Bow) && body.Two.Holds(aim.Carry(body, body.Two.Hip, upper: false), body.Front, body.Up, aim.Bow);

    private static ReachAim Between(in ReachAim from, in ReachAim to, float share)
        => new(Vector3.Lerp(from.Level, to.Level, share), from.Rise + (to.Rise - from.Rise) * share, from.Bow + (to.Bow - from.Bow) * share, from.Arch + (to.Arch - from.Arch) * share);

    private static ReachAim Asked(in ReachBody body, ReadOnlySpan<Way> ways, ReadOnlySpan<float> far, int count, float tease)
    {
        var one = Stance(body, ways[0], far[0], tease);
        if (count < 2)
            return one;

        var two = Stance(body, ways[1], far[1], tease);
        var rise = one.Rise >= 0f == two.Rise >= 0f ? MathF.Abs(one.Rise) > MathF.Abs(two.Rise) ? one.Rise : two.Rise : one.Rise + two.Rise;
        var (a, b) = (one.Level.Length(), two.Level.Length());
        var level = a + b > 1e-6f ? (one.Level * a + two.Level * b) / (a + b) : Vector3.Zero;

        // The deeper bow of the two, but no head through the wall the other hand is on.
        var most = body.Room.Bow * (1f + TeaseMore * tease);
        var bow = MathF.Min(MathF.Max(one.Bow, two.Bow), MathF.Min(ways[0].BowMost(most, tease), ways[1].BowMost(most, tease)));
        return new ReachAim(level, rise, bow, MathF.Min(MathF.Min(one.Arch, two.Arch), 0.8f * bow));
    }

    /// <summary> How the body stands that far along a hand's way. </summary>
    private static ReachAim Stance(in ReachBody body, in Way way, float at, float tease)
    {
        const float Rad = DeformMath.RadiansPerDegree;
        var torso = way.Torso > 0f ? way.Torso : Vector3.Distance(body.Spine.A, body.Hips) + UsualTorso * 0.7f;
        var room = body.Room;

        // Bowed for what is low and ahead; one that teases is bowed to begin with, and goes on so with its legs straight.
        var from = MathF.Min(TeaseBow * Rad * tease, room.Bow);
        var most = room.Bow * (1f + TeaseMore * tease);
        var bow = from + MathF.Max(most - from, 0f) * way.Bows * Part(at, 0f, 0.8f);
        bow = MathF.Min(bow, way.BowMost(most, tease));
        var arch = MathF.Min(MathF.Min(TeaseArch * Rad * tease, room.Arch) * (1f - 0.7f * Part(at, 0.7f, 1f)), 0.8f * bow);

        // The knees after the bow, sooner the lower the spot is, and at once for what is beside; the toes for what is high.
        var knees = MathF.Max(0.35f * way.Bows * (1f - 0.8f * way.Deep) * (1f - way.Upright), 0.65f * tease);
        var down = room.Down * way.Crouch * Part(at, knees, 1f);
        var up = MathF.Max(room.Up * way.High * Part(at, 0f, 0.6f), MathF.Min(TeaseToes * torso, room.Up) * tease * (1f - Part(at, knees, 1f) * way.Crouch));

        // The hips go back to keep the body on its feet, and stay where they are for what is only just within reach.
        var back = DownBack * down + (BowBack * MathF.Sin(bow) + TeaseBack * tease * MathF.Min(room.Level * 20f, 1f)) * torso * (1f - 0.9f * Part(at, 0.55f, 1f));
        var level = way.Toward * (room.Level * Part(at, 0f, 0.8f) * (1f - 0.7f * tease)) - body.Front * back;
        return new ReachAim(level, up - down, bow, arch);
    }

    /// <summary> How far of the way from one place to another something has come, 0 to 1. </summary>
    private static float Part(float at, float from, float to) => Math.Clamp((at - from) / (to - from), 0f, 1f);

    /// <summary> How far a hand still stays short of its point with the back leaning up to so many degrees for it; zero when it gets there. </summary>
    private static float Missing(in ReachBody body, in ReachHand hand, in ReachAim aim, float leanMost)
    {
        var (pivot, shoulder) = (aim.Carry(body, body.Spine.A, upper: false), aim.Carry(body, hand.Shoulder, upper: true));
        if (LeanSpine.Hinged(pivot, shoulder, hand.Arm, hand.Point, out var lean, LeanLeft(body, hand, aim.Bow, aim.Shift(body), leanMost)))
            return 0f;

        var angle = lean.Length();
        var at = angle > 1e-6f ? pivot + Vector3.Transform(shoulder - pivot, Quaternion.CreateFromAxisAngle(lean / angle, angle)) : shoulder;
        return MathF.Max(Vector3.Distance(hand.Point, at) - hand.Arm, 0f);
    }

    /// <summary> Which parts of the body help one hand, each 0 to 1, by where its point is; worked out once from how the body stands. </summary>
    private readonly record struct Way(float Torso, float Bows, float Crouch, float Deep, float High, Vector3 Toward, float Upright, float WallRoom, float WallTease, float FlatRoom, float Comfort, float LeanMost)
    {
        /// <summary> How far the body may bow for it, in radians, with <paramref name="most"/> where nothing is in the way: the head off a wall, the chest off a table. Before a wall one that
        /// teases has its hips back, so it bows further. </summary>
        public float BowMost(float most, float tease)
            => MathF.Min(MathF.Min(FlatRoom, most) + (MathF.Min(WallRoom + (WallTease - WallRoom) * tease, most) - MathF.Min(FlatRoom, most)) * Upright, most);

        /// <summary> How far the back may lean that far along the way, in degrees: at ease until the rest of the body has done most of what it can. </summary>
        public float Lean(float at, float tease)
        {
            var ease = Comfort + (MathF.Min(ComfortTease, Comfort) - Comfort) * tease;
            return ease + (LeanMost - ease) * Part(at, 0.6f + 0.1f * tease, 1f);
        }

        public static Way Of(in ReachBody body, in ReachHand hand)
        {
            var torso = MathF.Max(Vector3.Distance(hand.Shoulder, body.Hips), 1e-3f);
            var (over, off) = (hand.Point - body.Hips, hand.Point - hand.Shoulder);
            var (above, high, ahead, beside) = (Vector3.Dot(over, body.Up), Vector3.Dot(off, body.Up), Vector3.Dot(over, body.Front), Vector3.Dot(off, body.Side));

            // Bowed for what is ahead, crouched for what is beside; right at the feet it goes over from the one to the other within a hand's width, not within a breath. The floor between
            // the feet counts as ahead: the hips go back for it.
            var deep = 1f - DeformMath.SmoothStep(-1.9f * torso, -1f * torso, above);
            ahead += UnderAhead * torso * deep;
            var forward = ahead > 0f ? DeformMath.SmoothStep(0.25f, 0.65f, ahead / MathF.Max(MathF.Sqrt(ahead * ahead + beside * beside), 0.6f * torso)) : 0f;
            var bows = DeformMath.SmoothStep(0f, 0.35f * torso, -high) * forward;

            // Down in the knees for what is well below the hips, or beside and not far above them: for a table that would only take the hand further off.
            var crouch = 1f - DeformMath.SmoothStep(-0.75f * torso, (0.6f * (1f - forward) - 0.25f) * torso, above);

            // A surface that stands upright lets the hips go along to it, up to a little before it, and no head through it.
            var (upright, wall) = (WallShare(hand.Facing, body.Up), WallWay(hand.Facing, body.Up));
            var toward = off - body.Up * high;
            toward = toward.LengthSquared() > 1e-6f ? Vector3.Normalize(toward) * (upright * DeformMath.SmoothStep(0f, 0.3f * torso, toward.Length())) : Vector3.Zero;
            var into = -Vector3.Dot(toward, wall) * body.Room.Level;
            var gap = MathF.Max(-Vector3.Dot(over, wall) - WallGap, 0f);
            if (into > gap)
                toward += wall * ((into - gap) / MathF.Max(body.Room.Level, 1e-4f));

            var head = HeadOf(body, hand, torso);
            var goes = MathF.Max(-Vector3.Dot(toward, wall), 0f) * body.Room.Level;
            var (wallRoom, wallTease) = (BowBefore(body, head, hand.Point, wall, torso, goes), BowBefore(body, head, hand.Point, wall, torso, 0.3f * goes + TeaseBack * torso * Vector3.Dot(body.Front, wall)));
            var flatRoom = OverFlat(above, torso);
            if (hand.Wall.Any)
                flatRoom = MathF.Min(flatRoom, BowBefore(body, head, hand.Wall.At, WallWay(hand.Wall.Out, body.Up), torso, 0f));

            var comfort = MathF.Min(ComfortLow + (ComfortHigh - ComfortLow) * DeformMath.SmoothStep(0f, 0.3f * torso, high), hand.LeanMost);
            return new Way(torso, bows, crouch, deep, DeformMath.SmoothStep(0f, 0.35f * torso, high), toward, upright, wallRoom, wallTease, flatRoom, comfort, hand.LeanMost);
        }
    }
}
