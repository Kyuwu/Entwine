using System;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> How one holds another: face to face, from behind (and the one held so), or beside each other with one arm round. </summary>
public enum HugWay
{
    Front,
    Behind,
    Held,
    Side,
}

/// <summary> The ways of holding somebody besides the hug face to face: from behind, and side by side. </summary>
internal sealed unsafe partial class LinkEngine
{
    /// <summary> How close two chests have to be, along the ground, to stand beside each other for an arm round: nearer than hands that hold. </summary>
    public const float HugSideDistance = 0.45f;

    /// <summary> How far the skin of the back is behind the chest's bone, in metres on a body of usual size: the guess. And how far out to the side
    /// the shoulder is, which is what two beside each other meet with. </summary>
    private const float HugBackDepth = 0.09f, HugFlankDepth = 0.2f;

    /// <summary> Of the way two have to lean to meet, how much the one behind takes; and how far two beside each other lean together at most, in degrees. </summary>
    private const float HugBehindShare = 0.7f, HugSideLean = 6f;

    /// <summary> How far the one held from behind leans back at the most, in degrees: into somebody, not over backwards into the air between them. How far its neck is under the chest of a
    /// taller one, in metres on a body of usual size, for it not to lean back at all: its head would go into that chest. And how far its back is taken to stand out at the most. </summary>
    private const float HugHeldLean = 6f, HugHeldUnder = 0.05f, HugHeldDeep = 0.15f;

    /// <summary> How upright two stand for a hold from behind or beside each other to begin, and to stay (a cosine of the trunk against the up way); and how far one may be bowed for a hand
    /// on something as it begins, in degrees: round a bent body the arms would go through it. </summary>
    private const float HugUpright = 0.85f, HugUprightStay = 0.75f, HugBowedMost = 10f;

    /// <summary> How much further than an arm gets its place on the other may be for such a hold to begin, and to stay, as a share of its reach: the lean brings it nearer. </summary>
    private const float HugArmGets = 1.35f, HugArmStays = 1.55f;

    /// <summary> How much taller one behind another has to be for its arms to go over the shoulders by themselves, in metres on a body of usual size. </summary>
    private const float HugTaller = 0.04f;

    /// <summary> How far a face goes before the joint of its head, in metres on a body of usual size, and how far beside a neck it passes it. </summary>
    private const float HugFace = 0.1f, HugFaceBeside = 0.11f;

    /// <summary> How far the way of a hand round somebody bows out on its way there, in metres on a body of usual size: round a waist from behind and from before, over a shoulder, and behind one who stands beside, low and high. </summary>
    private const float HugUpFirst = 0.4f, HugRoundWaist = 0.13f, HugRoundFront = 0.1f, HugOverShoulder = 0.12f, HugRoundBack = 0.27f, HugRoundBackHigh = 0.31f;

    /// <summary> How far a head tilts over to the one beside it, in degrees; and how much of a hug's head turn the one behind and the one held take. </summary>
    private const float HugSideTilt = 8f, HugBehindTurn = -0.35f, HugHeldTurn = 0.5f;

    private static bool BehindOn(Member member) => member.Setup.HugBehind && !TouchOff(member.Setup);

    private static bool SideOn(Member member) => member.Setup.HugSide && !TouchOff(member.Setup);

    /// <summary> This character holds somebody in one way or another. Not while an animation of the tab has its arms. </summary>
    private static bool HoldsOn(Member member) => !member.Laid && (HugsOn(member) || BehindOn(member) || SideOn(member));

    /// <summary> Both have this way of holding on. </summary>
    private static bool WayOn(Member a, Member b, HugWay way) => way switch
    {
        HugWay.Front => HugsOn(a) && HugsOn(b),
        HugWay.Side => SideOn(a) && SideOn(b),
        _ => BehindOn(a) && BehindOn(b),
    };

    /// <summary> The same hold as the other of the two has it. </summary>
    private static HugWay Mirror(HugWay way) => way switch { HugWay.Behind => HugWay.Held, HugWay.Held => HugWay.Behind, _ => way };

    /// <summary> For the log: how two stand for a way of holding, and what the one does to the other. </summary>
    private static string StandsAs(HugWay way) => way switch { HugWay.Front => "face to face", HugWay.Side => "side by side", _ => "one behind the other" };

    private static string HoldsAs(HugWay way) => way switch
    {
        HugWay.Behind => "holds from behind:",
        HugWay.Held => "is held from behind by",
        HugWay.Side => "puts an arm round",
        _ => "hugs",
    };

    /// <summary> True when the other's chest is at this body's right. </summary>
    private static bool AtRight(Vector3 chest, Vector3 front, Vector3 other) => Vector3.Dot(other - chest, new Vector3(front.Z, 0f, -front.X)) < 0f;

    /// <summary> Which way two who do not hold each other yet stand for, of the ways both have on: the first that fits. </summary>
    private static bool WayFor(Member a, Member b, Vector3 chestA, Vector3 frontA, Vector3 chestB, Vector3 frontB, out HugWay way, out float distance)
    {
        foreach (var each in Ways)
        {
            way = each;
            if (WayOn(a, b, each) && PlacedFor(each, chestA, frontA, chestB, frontB, false, out distance, out _)
                && StandsFor(a, b, each, AtRight(chestA, frontA, chestB), AtRight(chestB, frontB, chestA), distance, staying: false))
                return true;
        }

        (way, distance) = (HugWay.Front, 0f);
        return false;
    }

    private static readonly HugWay[] Ways = [HugWay.Front, HugWay.Behind, HugWay.Held, HugWay.Side];

    /// <summary> True for two who stand upright enough for a way of holding, with arms long enough for it. Face to face neither is asked: that goes by the distance alone, as ever. </summary>
    private static bool StandsFor(Member a, Member b, HugWay way, bool rightA, bool rightB, float distance, bool staying)
        => way == HugWay.Front
           || (UpFor(a, staying) && UpFor(b, staying) && ArmsGet(a, b, way, rightA, distance, staying) && ArmsGet(b, a, Mirror(way), rightB, distance, staying));

    private static bool UpFor(Member member, bool staying)
        => member.Editor is { } editor && Vector3.Dot(BodyFrame.Of(editor).Up, UnitOr(editor.DirectionToModel(Vector3.UnitY), Vector3.UnitY)) >= (staying ? HugUprightStay : HugUpright)
           && (staying || MathF.Abs(member.StanceBow) <= HugBowedMost * DeformMath.RadiansPerDegree);

    /// <summary> True when every hand one uses for a way of holding gets about to its place on the other. </summary>
    private static bool ArmsGet(Member member, Member other, HugWay way, bool nearRight, float distance, bool staying)
    {
        if (other.Editor is not { } theirs)
            return false;

        var high = way != HugWay.Held && HugsHigh(member, other, way);
        foreach (var hand in member.Hands)
        {
            if (hand.Standard && hand.Found && hand.Setup.Enabled && UsesFor(hand, way, nearRight) && HugSpot(hand, theirs, way, high, nearRight, distance, out var spot, out _, out _)
                && Vector3.Distance(hand.ShoulderWorld, spot) > hand.ReachWorld * (staying ? HugArmStays : HugArmGets))
                return false;
        }

        return true;
    }

    /// <summary> Whether two stand placed for a way of holding, the first of them as the way says. </summary>
    private static bool PlacedFor(HugWay way, Vector3 chestA, Vector3 frontA, Vector3 chestB, Vector3 frontB, bool hugging, out float distance, out bool apart) => way switch
    {
        HugWay.Front => PlacedForHug(chestA, frontA, chestB, frontB, hugging, out distance, out apart),
        HugWay.Behind => PlacedBehind(chestA, frontA, chestB, frontB, hugging, out distance, out apart),
        HugWay.Held => PlacedBehind(chestB, frontB, chestA, frontA, hugging, out distance, out apart),
        _ => PlacedBeside(chestA, frontA, chestB, frontB, hugging, out distance, out apart),
    };

    /// <summary> Two who look the same way, flat; false when one of them looks straight up or down, or they do not. </summary>
    private static bool SameWay(Vector3 frontA, Vector3 frontB, bool hugging, out Vector3 flatA, out Vector3 flatB)
    {
        flatA = new Vector3(frontA.X, 0f, frontA.Z);
        flatB = new Vector3(frontB.X, 0f, frontB.Z);
        if (flatA.LengthSquared() < 1e-6f || flatB.LengthSquared() < 1e-6f)
            return false;

        flatA = Vector3.Normalize(flatA);
        flatB = Vector3.Normalize(flatB);
        return Vector3.Dot(flatA, flatB) >= (hugging ? 0.17f : 0.5f);
    }

    /// <summary> One stands close behind the other, both looking the same way, the one in front before the middle of the one behind. </summary>
    private static bool PlacedBehind(Vector3 behind, Vector3 frontBehind, Vector3 ahead, Vector3 frontAhead, bool hugging, out float distance, out bool apart)
    {
        var flat = new Vector3(ahead.X - behind.X, 0f, ahead.Z - behind.Z);
        distance = flat.Length();
        apart = distance >= HugDistance * (hugging ? StayFactor : 1f) || MathF.Abs(ahead.Y - behind.Y) >= HugDistance * StayFactor;
        if (apart || !SameWay(frontBehind, frontAhead, hugging, out var flatA, out var flatB))
            return false;

        var before = hugging ? -0.02f : 0.08f;
        var aside = hugging ? 0.35f : 0.22f;
        return Vector3.Dot(flat, flatA) >= before && Vector3.Dot(flat, flatB) >= before
            && MathF.Abs(Vector3.Dot(flat, new Vector3(flatA.Z, 0f, -flatA.X))) <= aside && MathF.Abs(Vector3.Dot(flat, new Vector3(flatB.Z, 0f, -flatB.X))) <= aside;
    }

    /// <summary> Two stand close beside each other, both looking the same way, neither before the other. </summary>
    private static bool PlacedBeside(Vector3 chestA, Vector3 frontA, Vector3 chestB, Vector3 frontB, bool hugging, out float distance, out bool apart)
    {
        var flat = new Vector3(chestB.X - chestA.X, 0f, chestB.Z - chestA.Z);
        distance = flat.Length();
        apart = distance >= HugSideDistance * (hugging ? StayFactor : 1f) || MathF.Abs(chestB.Y - chestA.Y) >= HugDistance * StayFactor;
        if (apart || !SameWay(frontA, frontB, hugging, out var flatA, out var flatB))
            return false;

        var before = hugging ? 0.25f : 0.15f;
        var aside = hugging ? 0.15f : 0.22f;
        return MathF.Abs(Vector3.Dot(flat, flatA)) <= before && MathF.Abs(Vector3.Dot(flat, flatB)) <= before
            && MathF.Abs(Vector3.Dot(flat, new Vector3(flatA.Z, 0f, -flatA.X))) >= aside && MathF.Abs(Vector3.Dot(flat, new Vector3(flatB.Z, 0f, -flatB.X))) >= aside;
    }

    /// <summary> How well two who hold each other still stand for it, 0 to 1 (see <see cref="Member.HugHold"/>). </summary>
    private static float HoldOf(HugWay way, Vector3 chestA, Vector3 frontA, Vector3 chestB, Vector3 frontB)
    {
        if (way == HugWay.Front)
            return HugHoldOf(chestA, frontA, chestB, frontB);
        if (way == HugWay.Held)
            return HoldOf(HugWay.Behind, chestB, frontB, chestA, frontA);

        var flatA = new Vector3(frontA.X, 0f, frontA.Z);
        var flatB = new Vector3(frontB.X, 0f, frontB.Z);
        if (flatA.LengthSquared() < 1e-6f || flatB.LengthSquared() < 1e-6f)
            return 0f;

        flatA = Vector3.Normalize(flatA);
        flatB = Vector3.Normalize(flatB);
        var facing = DeformMath.SmoothStep(-0.26f, 0.5f, Vector3.Dot(flatA, flatB));
        var flat = new Vector3(chestB.X - chestA.X, 0f, chestB.Z - chestA.Z);
        var (aheadA, aheadB) = (Vector3.Dot(flat, flatA), Vector3.Dot(flat, flatB));
        var aside = MathF.Max(MathF.Abs(Vector3.Dot(flat, new Vector3(flatA.Z, 0f, -flatA.X))), MathF.Abs(Vector3.Dot(flat, new Vector3(flatB.Z, 0f, -flatB.X))));
        return way == HugWay.Behind
            ? facing * DeformMath.SmoothStep(-0.17f, -0.02f, MathF.Min(aheadA, aheadB)) * (1f - DeformMath.SmoothStep(0.35f, 0.50f, aside))
            : facing * (1f - DeformMath.SmoothStep(0.25f, 0.40f, MathF.Max(MathF.Abs(aheadA), MathF.Abs(aheadB))));
    }

    /// <summary> Whether a hand goes round somebody in the way its character holds, or is about to: both arms face to face and from behind,
    /// the arm on the other's side beside each other, and neither of the one who is held from behind. </summary>
    private static bool HugUses(HandState hand)
    {
        var member = hand.Owner;
        var now = member.HugPartner != null && (member.HugWanted == null || ReferenceEquals(member.HugWanted, member.HugPartner));
        var (way, right) = now ? (member.HugWay, member.HugNearRight) : (member.HugWayWanted, member.HugRightWanted);
        return UsesFor(hand, way, right);
    }

    private static bool UsesFor(HandState hand, HugWay way, bool nearRight) => way switch
    {
        HugWay.Held => false,
        HugWay.Side => hand.IsRight == nearRight,
        _ => true,
    };

    /// <summary> True for one whom the other holds from behind. </summary>
    private static bool HeldBy(Member member, Member other)
        => ReferenceEquals(member.HugPartner, other) && member.HugWay == HugWay.Held;

    /// <summary> True for one whom the other is about to hold from behind: no new touch begins, one that lies there stays until the hold has begun. </summary>
    private static bool SoonHeldBy(Member member, Member other)
        => member.HugPartner == null && member.HugPending && member.HugWayWanted == HugWay.Held && other.HugPending && other.HugWayWanted == HugWay.Behind;

    /// <summary> Where on the other a hand of a hold goes, by the guess from the other's bones: the place, the way its skin faces there, and which way
    /// the elbow goes, in the hand's own model space. False when the other has no spine to tell. </summary>
    private static bool HugSpot(HandState hand, PoseEditor theirs, out Vector3 spot, out Vector3 outward, out Vector3 elbow)
        => HugSpot(hand, theirs, hand.Owner.HugWay, hand.Owner.HugHigh, hand.Owner.HugNearRight, hand.Owner.HugApart, out spot, out outward, out elbow);

    /// <summary> The same for a way of holding, the arms over the shoulders or not, the other at the right or not, and the two that far apart. </summary>
    private static bool HugSpot(HandState hand, PoseEditor theirs, HugWay way, bool high, bool nearRight, float apart, out Vector3 spot, out Vector3 outward, out Vector3 elbow)
    {
        spot = outward = default;
        elbow = new Vector3(hand.IsRight ? -1f : 1f, -0.35f, -0.1f);
        var bone = high ? theirs.Find("j_sebo_c") : theirs.Find("j_sebo_a");
        if (high && !bone.Valid)
            bone = theirs.Find("j_sebo_b");
        if (!bone.Valid || !theirs.TryGet(bone, out var at))
            return false;

        var theirLeft = theirs.DirectionToWorld(Vector3.UnitX);
        var back = theirs.DirectionToWorld(-Vector3.UnitZ);
        var up = theirs.DirectionToWorld(Vector3.UnitY);
        var scale = theirs.WorldPerModel;
        var middle = theirs.ToWorld(at.Pos);
        switch (way)
        {
            case HugWay.Behind when high:
            {
                // Over the shoulders, the elbows up on them: the hands come down before the chest, near its middle, the right one under the left. From further off they lie on the
                // shoulders themselves: no arm goes over those and down again from there.
                var side = hand.IsRight ? -theirLeft : theirLeft;
                var off = HugOffShoulders(apart, scale);
                spot = Vector3.Lerp(middle + side * (0.03f * scale) - back * (0.09f * scale) + up * ((hand.IsRight ? -0.05f : -0.005f) * scale), middle + side * (0.1f * scale) + up * (0.07f * scale), off);
                outward = Vector3.Normalize(Vector3.Lerp(-back * 0.95f + side * 0.2f, up * 0.9f + side * 0.2f + back * 0.2f, off));
                elbow = Vector3.Lerp(new Vector3(hand.IsRight ? -0.3f : 0.3f, 1f, 0.1f), new Vector3(hand.IsRight ? -0.8f : 0.8f, 0.1f, 0.1f), off);
                return true;
            }
            case HugWay.Behind:
            {
                // Round the waist to the front: each hand on its own side of the other's middle, the tips meeting on the belly; from further off only as far round as the arm gets, on the flank.
                var side = hand.IsRight ? -theirLeft : theirLeft;
                var off = DeformMath.SmoothStep(0.36f, 0.52f, apart / MathF.Max(scale, 1e-3f));
                spot = middle + side * ((0.095f + 0.045f * off) * scale) - back * (0.09f * (1f - off) * scale);
                outward = Vector3.Normalize(-back * (0.9f - 0.75f * off) + side * (0.35f + 0.65f * off));
                elbow = new Vector3(hand.IsRight ? -1f : 1f, -0.45f, 0.1f);
                return true;
            }
            case HugWay.Side when high:
            {
                // Behind the other's back to its far shoulder, the hand round the outside of it.
                var far = nearRight ? -theirLeft : theirLeft;
                var joint = theirs.Find(nearRight ? "j_ude_a_r" : "j_ude_a_l");
                spot = joint.Valid && theirs.TryGet(joint, out var shoulder)
                    ? theirs.ToWorld(shoulder.Pos) + far * (0.045f * scale) + back * (0.01f * scale)
                    : middle + far * (0.21f * scale) + up * (0.06f * scale);
                outward = Vector3.Normalize(far * 0.85f + back * 0.3f + up * 0.3f);
                elbow = new Vector3(0f, 0.5f, -1f);
                return true;
            }
            case HugWay.Side:
            {
                // Behind the other's back to its far side: on the back there, as a hand of a hug face to face lies.
                var far = nearRight ? -theirLeft : theirLeft;
                spot = middle + far * (0.11f * scale) + back * (0.07f * scale);
                outward = Vector3.Normalize(back * 0.85f + far * 0.5f);
                elbow = new Vector3(0f, -0.1f, -1f);
                return true;
            }
            default:
            {
                var side = hand.IsRight ? theirLeft : -theirLeft;
                spot = middle + side * (0.11f * scale) + back * (0.07f * scale);
                outward = Vector3.Normalize(back * 0.85f + side * 0.5f);
                return true;
            }
        }
    }

    /// <summary> How much of the way from the chest to the shoulders the hands of arms over somebody's shoulders lie, by how far behind them the one who holds stands. </summary>
    private static float HugOffShoulders(float apart, float scale) => DeformMath.SmoothStep(0.26f, 0.36f, apart / MathF.Max(scale, 1e-3f));

    /// <summary> Where on its way round somebody a hand is that far along, in the world: round the waist or over the shoulder of the one before, and behind the back of one who stands
    /// beside. A straight line would go through them. </summary>
    private static Vector3 HugRound(HandState hand, PoseEditor theirs, Vector3 from, Vector3 to, float along)
    {
        var member = hand.Owner;
        var straight = Vector3.Lerp(from, to, along);
        if (member.HugWay == HugWay.Side)
        {
            // Back first, as the hand hangs right beside their hip, and then across behind them.
            var back = theirs.DirectionToWorld(-Vector3.UnitZ) * ((member.HugHigh ? HugRoundBackHigh : HugRoundBack) * theirs.WorldPerModel);
            return straight + (2f * back - (to - from)) * (along * (1f - along));
        }

        if (member is { HugWay: HugWay.Behind, HugHigh: true })
        {
            // Up behind them first, and then over the shoulder.
            var up = theirs.DirectionToWorld(Vector3.UnitY);
            var rise = MathF.Max(Vector3.Dot(to - from, up), 0f) + HugOverShoulder * theirs.WorldPerModel;
            return straight + (2f * rise * up - (to - from)) * (HugUpFirst * along * (1f - along));
        }

        // Out to the hand's own side of them. It comes in and goes out softly, or an elbow would jerk as the arm sets off.
        var bow = MathF.Sin(MathF.PI * Math.Clamp(along, 0f, 1f));
        var aside = theirs.DirectionToWorld(hand.IsRight == (member.HugWay == HugWay.Behind) ? -Vector3.UnitX : Vector3.UnitX);
        return straight + aside * ((member.HugWay == HugWay.Behind ? HugRoundWaist : member.HugHigh ? 0f : HugRoundFront) * bow * bow * theirs.WorldPerModel);
    }

    /// <summary> How far out the shoulder on the other's side is from the chest's bone, with the thickness of the arm: what two beside each other meet with. </summary>
    private static float FlankDepth(PoseEditor editor, Vector3 chest, Vector3 facing, bool nearRight)
        => editor.Find(nearRight ? "j_ude_a_r" : "j_ude_a_l") is { Valid: true } bone && editor.TryGet(bone, out var at) && Vector3.Dot(editor.ToWorld(at.Pos) - chest, facing) is > 0.02f and var far
            ? far + 0.04f * editor.WorldPerModel : HugFlankDepth * editor.WorldPerModel;

    /// <summary> How far the face of the one behind stays off the back or the neck before it with both leaning so, in metres; endless where it is over the other's neck or passes beside it. </summary>
    private static float FaceRoom(in HugBody behind, in HugBody held, Vector3 toward, Vector3 back, float inBehind, float inHeld, float over)
    {
        var scale = behind.Scale;
        var axis = Vector3.Normalize(Vector3.Cross(behind.Up, toward));
        var face = behind.Pivot + Vector3.Transform(behind.Head - behind.Pivot, Quaternion.CreateFromAxisAngle(toward, over * behind.Aside) * Quaternion.CreateFromAxisAngle(axis, inBehind))
                   + toward * (HugFace * scale);
        var theirAxis = Vector3.Normalize(Vector3.Cross(held.Up, back));
        var neck = held.Pivot + Vector3.Transform(held.Neck - held.Pivot, Quaternion.CreateFromAxisAngle(theirAxis, inHeld));
        var trunk = neck - held.Pivot;
        var high = Vector3.Dot(trunk, held.Up);
        var share = high > 1e-3f ? Vector3.Dot(face - held.Pivot, held.Up) / high : 2f;
        if (share > 1f)
            return float.MaxValue;

        var beside = Vector3.Cross(held.Up, toward);
        var at = held.Pivot + trunk * MathF.Max(share, 0f);
        return MathF.Abs(Vector3.Dot(face - at, beside)) > (HugFaceBeside + (0.5f - 0.5f * share) * 0.12f) * scale ? float.MaxValue : Vector3.Dot(at - face, toward) - held.Depth;
    }
}
