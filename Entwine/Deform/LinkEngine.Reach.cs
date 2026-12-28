using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

internal sealed partial class Member
{
    /// <summary> Scratch for this step, also asked between steps by the mouse: how the body stands for its hands to reach from with nothing done for them yet, its feet on things
    /// gone after, and how far it may go (nowhere in a hug, a kiss or sitting). </summary>
    public ReachBody ReachStands;

    /// <summary> What its hands on things ask of the hips, in its own model space: along the ground and down, and in radians how far it bows from them and hollows its back; as wanted
    /// and as eased, and how fast that changes. And, scratch for this step, how far up on its toes in metres. </summary>
    public Vector3 ReachWanted, ReachPull, ReachPullVelocity;
    public float ReachDownWanted, ReachSink, ReachSinkVelocity, ReachRise;
    public float ReachBowWanted, ReachBow, ReachBowVelocity, ReachArchWanted, ReachArch, ReachArchVelocity;

    /// <summary> How much of it goes after a place a pair told, 0 to 1: less the further that stays out of its reach here, where the bodies are not quite as on their own screen. </summary>
    public float ReachGives = 1f;

    /// <summary> How far its own shoes lift it over the ground it stands on, in metres, set by the host every frame. </summary>
    public float Lift;

    /// <summary> How much of the teasing pose it does for its hands on things, 0 to 1; below 0 with none there. </summary>
    public float ReachTeases = -1f;

    /// <summary> Scratch for this step: where the hips and toes are going for its hands, all of it, for the back to lean from where they will be; and whether they go anywhere. </summary>
    public ReachAim ReachComing;
    public Vector3 ReachComingShift;
    public bool ReachGoes;

    /// <summary> Scratch for this step: how far the hips go for its feet on things alone, in the world: where its hands reach from. </summary>
    public Vector3 ReachBase;

    /// <summary> Where the head sits on the neck with nothing done for its hands, in the world; zero before it was read. Also asked between steps: a face keeps off a wall. </summary>
    public Vector3 HeadPlain;

    /// <summary> How long the body takes to go after its hands on things just now, in seconds: its back leans in the same time, so the two come together. </summary>
    public float ReachTime = LinkEngine.BendTimeLeast;

    /// <summary> Somebody else right beside it, whom its legs go round while its feet are on things; null with nobody near. Found anew every step. </summary>
    public Member? Beside;

    /// <summary> Where the body stood and how large it was when last read: how far a back leans for a low spot is asked between steps too. </summary>
    public Vector3 LastRoot;
    public float LastSize;

    /// <summary> Where the game itself had it then, and how it was turned: what walking off goes by. </summary>
    public Vector3 LastGameRoot;
    public Quaternion LastGameTurn = Quaternion.Identity;
}

internal sealed partial class HandState
{
    /// <summary> Where this arm's root is with nothing done for its body's hands yet (see <see cref="Member.ReachStands"/>), in the world. </summary>
    public Vector3 ShoulderStands;
}

/// <summary> The body going after a hand on a thing: where the back alone does not get it there with ease, the knees, the toes and the hips help (see
/// ReachSolve). The toes are the kiss's (LiftForKisses), the hips and knees those of a foot on a thing (FollowFeet). </summary>
internal sealed partial class LinkEngine
{
    /// <summary> How far the hips go along the ground for a hand at the most, as a share of a leg: both feet stay, and more would fall over. </summary>
    private const float ReachLevel = 0.18f;

    /// <summary> How far a heel comes up at the most for a hand high up on a thing, in degrees: right up on the toes. </summary>
    private const float ReachHeelMost = 48f;

    /// <summary> How much further a back leans for a hand on a thing, which carries weight there, and how far at the most, in degrees. </summary>
    private const float LeanThingMore = 18f, LeanThingMost = 75f;

    /// <summary> How long a body takes to go after a hand, in seconds: a little, and that much longer for all it can. </summary>
    private const float BendTime = 0.25f, BendTimeMore = 0.65f;

    /// <summary> How far short of a place a pair told a body begins, and has done, giving up on it, in metres. </summary>
    private const float ToldWaitFrom = 0.1f, ToldWaitTo = 0.4f;

    /// <summary> How long a body takes to go all the way into the teasing pose once its hands leave it the room, in seconds. </summary>
    private const float TeaseTime = 0.6f;

    /// <summary> The least of that, and the most where a hug, a kiss or hips that join take the body over, in seconds. </summary>
    internal const float BendTimeLeast = BendTime, BendTimeTaken = 0.45f;

    /// <summary> Works out what each body does for its hands on things, from the pose as the animation has it, so what it does then does not feed back into it. </summary>
    private void HelpReach(List<Member> members, bool enabled, float dt)
    {
        foreach (var member in members)
        {
            member.Beside = null;
            if (enabled && member.Ready && member.Feet.Exists(static f => f.Act is { World: not null }))
                member.Beside = NearestTo(member, members);
            (member.ReachStands, member.ReachRise, member.ReachGoes, member.ReachBase) = (default, 0f, false, Vector3.Zero);
            (member.ReachWanted, member.ReachDownWanted, member.ReachBowWanted, member.ReachArchWanted) = (Vector3.Zero, 0f, 0f, 0f);
            if (member.Editor is { } drawn)
                (member.LastRoot, member.LastSize, member.LastGameRoot, member.LastGameTurn) = (drawn.RootPosition, drawn.WorldPerModel, drawn.GameRootPosition, drawn.GameRootRotation);
            var teases = member.ReachTeases;
            (member.ReachTeases, member.ReachGives) = (-1f, 1f);
            if (enabled && member.Ready && member.Editor is { } editor)
                WantReach(member, editor, teases, MathF.Max(dt, 0f) / TeaseTime);

            if (member.ReachWanted == Vector3.Zero && member.ReachDownWanted == 0f && member.ReachBowWanted == 0f && member.ReachArchWanted == 0f
                && member.ReachPull == Vector3.Zero && member.ReachSink == 0f && member.ReachBow == 0f && member.ReachArch == 0f)
                continue;

            // Eased here and by the hips once more, so a body goes after a hand as calmly as the hand itself goes out: the more there is to do the longer.
            var much = MathF.Max(MathF.Abs(member.ReachBowWanted - member.ReachBow) / (ReachSolve.BowMost * DeformMath.RadiansPerDegree), MathF.Abs(member.ReachDownWanted - member.ReachSink) * (member.Editor?.WorldPerModel ?? 1f) / 0.3f);
            var time = member.ReachTime = MathF.Min(BendTime + BendTimeMore * Math.Clamp(much, 0f, 1f), InArms(member) || HipsJoined(member) > 0f ? BendTimeTaken : BendTimeLeast + BendTimeMore);
            StanceSolve.Ease(ref member.ReachPull, ref member.ReachPullVelocity, member.ReachWanted, dt, time);
            member.ReachSink = StanceSolve.Toward(member.ReachSink, member.ReachDownWanted, ref member.ReachSinkVelocity, dt, time);
            member.ReachBow = StanceSolve.Toward(member.ReachBow, member.ReachBowWanted, ref member.ReachBowVelocity, dt, time);
            member.ReachArch = StanceSolve.Toward(member.ReachArch, member.ReachArchWanted, ref member.ReachArchVelocity, dt, time);
            if (!float.IsFinite(member.ReachPull.X + member.ReachPull.Y + member.ReachPull.Z + member.ReachSink + member.ReachBow + member.ReachArch))
                member.ResetReach();
        }
    }

    /// <summary> Another body this near counts as beside one, from middle to middle, in metres. </summary>
    private const float BesideWithin = 1.2f;

    private static Member? NearestTo(Member member, List<Member> members)
    {
        var (nearest, least, middle) = ((Member?)null, BesideWithin, ThingPick.MiddleOf(member));
        foreach (var other in members)
        {
            if (!ReferenceEquals(other, member) && other.Ready && Vector3.Distance(ThingPick.MiddleOf(other), middle) is var far && far < least)
                (nearest, least) = (other, far);
        }

        return nearest;
    }

    /// <summary> What one body's limbs on things ask of it now. A body the user's mouse moves is always asked how far it may go; another only with a limb on a thing.
    /// <paramref name="teases"/>: how much of the teasing pose it did a step ago, and how much more it may now. </summary>
    private void WantReach(Member member, PoseEditor editor, float teases, float more)
    {
        var (right, left) = (OutOnThing(member, right: true, out var rightShare), OutOnThing(member, right: false, out var leftShare));
        var pose = AllowAdult && member.Setup.Adult && member.TakesPart ? member.Setup.Bend : BendPose.Neutral;
        if (!member.Played && right == null && left == null && pose == BendPose.Neutral)
            return;

        var spine = default(LeanSpine);
        for (var i = 0; i < LeanSpine.Bones.Length; i++)
        {
            if (LeanBone(editor, member, i) is { Valid: true } bone && editor.TryGet(bone, out var at))
                spine.Add(editor.ToWorld(at.Pos));
            else if (i == 0)
                return;
        }

        member.HeadPlain = editor.Find("j_kao") is { Valid: true } head && editor.TryGet(head, out var headAt) ? editor.ToWorld(headAt.Pos) : Vector3.Zero;
        if (!ReadStance(member, editor))
            return;

        var up = UnitOr(editor.DirectionToModel(Vector3.UnitY), Vector3.UnitY);
        var may = StanceMay(member, editor, up);
        if (!(may > 0f))
            return;

        // With a foot on a thing the hips have gone after that already: the hands reach from there, with what room is left, and no toes to stand up on.
        var feet = default(StanceAim);
        var placed = member.StanceLegs[0].Placed || member.StanceLegs[1].Placed;
        if (placed)
        {
            feet = FeetAim(member, member.StanceLegs, up, Vector3.Zero, 0f, editor.WorldPerModel);
            var goes = 1f - DeformMath.SmoothStep(StanceSolve.WaitFrom, StanceSolve.WaitTo, feet.Short * editor.WorldPerModel);
            feet = new StanceAim(feet.Aside * goes, feet.Sink * goes, feet.Short);
        }

        member.ReachBase = editor.DirectionToWorld(feet.Shift(up) * may) * editor.WorldPerModel;
        var room = RoomFor(member.StanceLegs, feet.Aside.Length() * may, feet.Sink * may, placed ? 0f : RiseMost(member, ReachHeelMost), may, editor.WorldPerModel);
        var body = member.ReachStands = new ReachBody(spine.Moved(member.ReachBase), editor.ToWorld(0.5f * (member.StanceLegs[0].Hip + member.StanceLegs[1].Hip)) + member.ReachBase,
            UnitOr(editor.DirectionToWorld(Vector3.UnitZ) with { Y = 0f }, Vector3.UnitZ), Vector3.UnitY, room, pose, FootThatStays(member, editor, 0), FootThatStays(member, editor, 1))
        {
            Head = member.HeadPlain != Vector3.Zero ? member.HeadPlain + member.ReachBase : Vector3.Zero,
        };
        foreach (var hand in member.Hands)
            hand.ShoulderStands = hand.ShoulderWorld + member.ReachBase;

        // Hands on their way back count for as much as they are still out; a body that teases stands so for a foot put on something as well.
        Span<ReachHand> hands = stackalloc ReachHand[2];
        var (count, share) = (0, 0f);
        if (right != null)
            (hands[count++], share) = (HandFor(right, right.Act!.Point, right.Act.Normal, StretchFor(right, right.Act.Point), right.Act.World!.Wall), rightShare);
        if (left != null)
            (hands[count++], share) = (HandFor(left, left.Act!.Point, left.Act.Normal, StretchFor(left, left.Act.Point), left.Act.World!.Wall), MathF.Max(share, leftShare));
        if (count == 0)
        {
            share = placed && pose == BendPose.Teasing ? MathF.Max(PutShare(member.Feet[0]), PutShare(member.Feet[1])) : 0f;
            if (!(share > 0f))
                return;
        }

        var aim = ReachSolve.Solve(body, hands[..count], ref teases, more);
        member.ReachTeases = teases;

        // It gives up only on what a hand there is let go of for: at the very edge the body still goes all the way.
        var (short_, at_) = (0f, 0);
        ReadOnlySpan<float> whole = right != null ? [right.ReachWorld, left?.ReachWorld ?? 0f] : [left?.ReachWorld ?? 0f, 0f];
        foreach (ref readonly var hand in hands[..count])
            short_ = MathF.Max(short_, ReachSolve.Short(body, hand with { Arm = whole[at_++] * ActStay }, aim));

        // With the hand on its way back the body goes back with it. For a place a pair told it gives up later and softly: on their screen the hand is there.
        var told = right?.Act?.World is { Told: true } || left?.Act?.World is { Told: true };
        var gives = 1f - (told ? DeformMath.SmoothStep(ToldWaitFrom, ToldWaitTo, short_) : DeformMath.SmoothStep(ReachSolve.WaitFrom, ReachSolve.WaitTo, short_));
        share *= gives;
        if (told)
            member.ReachGives = gives;
        var metres = MathF.Max(editor.WorldPerModel, 1e-4f);
        member.ReachWanted = editor.DirectionToModel((aim.Level with { Y = 0f }) * share) / metres;
        (member.ReachRise, member.ReachDownWanted) = (MathF.Max(aim.Rise * share, 0f), aim.Rise * share < 0f ? -aim.Rise * share / metres + feet.Sink * may : 0f);
        (member.ReachBowWanted, member.ReachArchWanted) = (aim.Bow * share, aim.Arch * share);
    }

    /// <summary> How far a body may go for its hands, its hips gone so far along and down for its feet on things already, in its own model space; <paramref name="rise"/>: how far up its toes
    /// take it, in metres, none with a foot on a thing. </summary>
    private static ReachRoom RoomFor(ReadOnlySpan<StanceLeg> legs, float along, float down, float rise, float may, float metres)
    {
        var leg = MathF.Min(legs[0].Length, legs[1].Length) * metres * may;
        return new ReachRoom(MathF.Min(ReachLevel * leg, MathF.Max(StanceSolve.AsideMost * leg - along * metres, 0f)), MathF.Max(StanceSolve.DownMost * leg - down * metres, 0f), rise * may,
            ReachSolve.BowMost * DeformMath.RadiansPerDegree * may, ReachSolve.ArchMost * DeformMath.RadiansPerDegree * may);
    }

    /// <summary> A foot on a thing as the hands have to leave it. </summary>
    private static ReachFoot FootThatStays(Member member, PoseEditor editor, int which)
        => member.StanceLegs[which] is { Placed: true, Length: > 1e-4f } leg ? new ReachFoot(editor.ToWorld(leg.Hip) + member.ReachBase, editor.ToWorld(leg.Ankle), leg.Length * editor.WorldPerModel, member.Feet[which].Thing.Facing.Y > 0.7f) : default;

    /// <summary> How much a foot on a thing counts, 0 to 1: all of it while it is there, less on its way there and back. </summary>
    private static float PutShare(HandState foot) => foot.Act is { World: not null } ? Math.Clamp(foot.Thing.Share, 0f, 1f) : 0f;

    /// <summary> One of the body's own two hands that is out on a thing, on its way there or back, and how much of it still counts for the body. </summary>
    private static HandState? OutOnThing(Member member, bool right, out float share)
    {
        foreach (var hand in member.Hands)
        {
            if (hand.Standard && hand.IsRight == right && hand.Act is { World: not null } && LeansFor(hand, member, out _, out share, out _))
                return hand;
        }

        share = 0f;
        return null;
    }

    /// <summary> How much of its arm a hand uses before the body comes to help, as a share of its reach: less for a spot high up, where one goes up on the toes well before
    /// the arm is straight. </summary>
    private static float StretchFor(HandState hand, Vector3 point)
        => LeanReach - (LeanReach - HighStretch) * DeformMath.SmoothStep(0.25f, 0.7f, (point.Y - hand.ShoulderStands.Y) / MathF.Max(hand.ReachWorld, 1e-3f));

    private const float HighStretch = 0.82f;

    private static ReachHand HandFor(HandState hand, Vector3 point, Vector3 facing, float margin, WallBehind wall)
        => new(hand.ShoulderStands, hand.ReachWorld * margin, point, facing, LeanMostFor(hand, point, thing: true), wall);

    /// <summary> True when a hand gets to a point on a thing with its whole body going after it; asked from where the body stands without that, so the answer is the same
    /// before it goes and once it is there. Also between steps, for the mouse. A body that teases gets as far as any: it does less of that where it has to. </summary>
    private static bool BodyReaches(HandState hand, Vector3 point, Vector3 facing, float margin, WallBehind wall)
    {
        var owner = hand.Owner;
        if (!hand.Standard || !owner.ReachStands.Room.Any || !MayLean(owner, thing: true) || ArmWay(hand, point, keep: margin > 1f, thing: true) != null)
            return false;

        var body = owner.ReachStands with { Pose = BendPose.Neutral };
        Span<ReachHand> hands = stackalloc ReachHand[1];
        hands[0] = HandFor(hand, point, facing, margin, wall);
        return ReachSolve.Short(body, hands[0], ReachSolve.Solve(body, hands)) <= 0f;
    }

    /// <summary> True when two hands of one body get to their points on things at once: the body goes for both, and the back bows once for both, as the step has it. Asked from
    /// where the body stands without any of that; of one that sits or kneels only the back goes. The margins are shares of each arm's reach. </summary>
    private static bool BothReach(HandState hand, (Vector3 Point, Vector3 Normal, WallBehind Wall) at, float margin, HandState other, (Vector3 Point, Vector3 Normal, WallBehind Wall) with, float otherMargin)
    {
        var owner = hand.Owner;
        var body = owner.ReachStands with { Pose = BendPose.Neutral };
        var stands = body.Spine.Count > 0;
        if (!stands)
        {
            if (!PlainBody(hand, out body))
                return true;
        }

        var (mine, theirs) = (HandFor(hand, at.Point, at.Normal, StretchFor(hand, at.Point), at.Wall), HandFor(other, with.Point, with.Normal, StretchFor(other, with.Point), with.Wall));
        if (!stands)
            (mine, theirs) = (mine with { Shoulder = hand.ShoulderPlain }, theirs with { Shoulder = other.ShoulderPlain });
        ReadOnlySpan<float> arms = hand.IsRight ? [hand.ReachWorld, other.ReachWorld] : [other.ReachWorld, hand.ReachWorld];
        ReadOnlySpan<ReachHand> hands = hand.IsRight ? [mine, theirs] : [theirs, mine];
        var aim = ReachSolve.Solve(body, hands);

        // One hinge low down, as reach is judged for one hand too: a back that bends all along gets as far.
        var spine = new LeanSpine { Low = 1f };
        spine.Add(aim.Carry(body, body.Spine.A, upper: false));
        Span<LeanSpine.Bow> bows = stackalloc LeanSpine.Bow[2];
        var (bow, most) = (Vector3.Zero, 0f);
        for (var i = 0; i < 2; i++)
        {
            var (shoulder, arm) = (aim.Carry(body, hands[i].Shoulder, upper: true), arms[i]);
            var leans = ReachSolve.LeanLeft(body, hands[i], aim.Bow, aim.Shift(body), hands[i].LeanMost);
            LeanSpine.Hinged(spine.A, shoulder, arm * LeanReach, hands[i].Point, out var lean, leans);
            var turn = lean.Length();
            var gets = turn > 1e-6f ? Vector3.Distance(spine.Carried(shoulder, lean / turn, turn), hands[i].Point) : Vector3.Distance(shoulder, hands[i].Point);
            bows[i] = new LeanSpine.Bow(shoulder, hands[i].Point, MathF.Max(gets, arm * ThingLies));
            bow += lean;
            most = MathF.Max(most, leans * DeformMath.RadiansPerDegree);
        }

        bow *= spine.ShareFor(bow, bows);
        var deep = MathF.Min(bow.Length(), most);
        var axis = deep > 1e-6f ? Vector3.Normalize(bow) : Vector3.UnitY;
        foreach (ref readonly var each in hands)
            deep = spine.Clear(axis, deep, ReachSolve.HeadOff(body, each, aim));

        // Bowed deep for the one, the other's place may come to lie behind the chest, where no arm goes.
        foreach (ref readonly var each in bows)
        {
            if (ReachSolve.Behind(body.Side, spine.A, spine.Carried(each.Shoulder, axis, deep), each.Point))
                return false;
        }

        var (right, left) = (Left(bows[0], hand.IsRight ? hand.ReachWorld : other.ReachWorld), Left(bows[1], hand.IsRight ? other.ReachWorld : hand.ReachWorld));
        return hand.IsRight ? right <= margin && left <= otherMargin : left <= margin && right <= otherMargin;

        // How much of its arm's reach a hand then needs, two millimetres and a hair left out.
        float Left(in LeanSpine.Bow each, float arm) => (Vector3.Distance(spine.Carried(each.Shoulder, axis, deep), each.Point) - 0.004f) / arm;
    }

    /// <summary> Where the hips and the toes of a body are going for its hands on things, once the hips are written this step: all of it, not only what is still to come. </summary>
    private static void NoteComing(Member member, PoseEditor editor, Vector3 up)
    {
        member.ReachGoes = false;
        if (!(member.StanceMay > 0f) || !(member.ReachStands.Spine.Count > 0) || (OutOnThing(member, true, out _) ?? OutOnThing(member, false, out _)) == null)
            return;

        var (aside, sink) = HipsFor(member, member.StanceLegs, up, member.ReachWanted, member.ReachDownWanted, editor.WorldPerModel);
        var goal = aside - up * sink;
        var shift = editor.DirectionToWorld(goal) * editor.WorldPerModel - member.ReachBase + Vector3.UnitY * (member.KissPartner == null ? member.KissLiftWanted : 0f);
        if (!float.IsFinite(shift.X + shift.Y + shift.Z))
            return;

        (member.ReachComing, member.ReachComingShift, member.ReachGoes) = (new ReachAim(Vector3.Zero, 0f, member.ReachBowWanted, member.ReachArchWanted), shift, true);
    }

    /// <summary> How far the back leans at the most for a hand on a thing, in degrees: less the deeper the hips bow already, so no chest goes through what the hand is on. </summary>
    private static float LeanLeftFor(Member member, HandState hand, ActRun act, Vector3 point, float most)
        => member.ReachGoes ? ReachSolve.LeanLeft(member.ReachStands, HandFor(hand, point, act.Normal, 1f, act.World?.Wall ?? default), member.ReachComing.Bow, member.ReachComingShift, most)
            : MathF.Min(LeanAlone(hand, point, act.Normal, act.World?.Wall ?? default), most);

    /// <summary> The wall the head keeps off while the back leans for a hand on a thing, where the head will be once the hips are where they are going; none for any other hand. </summary>
    private static HeadLimit HeadOffFor(Member member, HandState hand, ActRun? act, Vector3 point)
    {
        if (act?.World is not { } place)
            return default;
        if (!member.ReachGoes)
            return PlainBody(hand, out var body) ? ReachSolve.HeadOff(body, new ReachHand(hand.ShoulderPlain, hand.ReachWorld, point, act.Normal, 0f, place.Wall), default) : default;

        var limit = ReachSolve.HeadOff(member.ReachStands, new ReachHand(hand.ShoulderStands, hand.ReachWorld, point, act.Normal, 0f, place.Wall), member.ReachComing);
        return limit with { Head = limit.Head + member.ReachComingShift };
    }

    /// <summary> How far the back alone leans for a hand on a thing, in degrees, of a body that does not go after its hands, as one that sits: its face keeps off a wall as well. </summary>
    private static float LeanAlone(HandState hand, Vector3 point, Vector3 facing, WallBehind wall)
    {
        var most = LeanMostFor(hand, point, thing: true);
        return PlainBody(hand, out var body) ? ReachSolve.LeanLeft(body, new ReachHand(hand.ShoulderPlain, hand.ReachWorld, point, facing, most, wall), 0f, Vector3.Zero, most) : most;
    }

    /// <summary> A body that leans its back and no more, from where it is now. </summary>
    private static bool PlainBody(HandState hand, out ReachBody body)
    {
        var owner = hand.Owner;
        body = default;
        if (!owner.HasLeanPivot || !OwnFrame(hand, out _, out var front, out _))
            return false;

        body = new ReachBody(owner.LeanSpine, owner.LeanPivot, UnitOr(front with { Y = 0f }, Vector3.UnitZ), Vector3.UnitY, default) { Head = owner.HeadPlain };
        return true;
    }

    /// <summary> True when a hand on a thing is past its reach once the body stands as the animation has it: with a hug, a kiss or hips that join the bow goes, and the hand lets go
    /// as the body comes up, not after it has hung there on a stretched arm. </summary>
    private static bool LosesThing(HandState hand, ActRun act)
    {
        var owner = hand.Owner;
        if (hand.Foot || act.World is not { Told: false } || !owner.Stands || owner.StanceMay > 0f)
            return false;

        var (shoulder, pivot, reach) = (owner.Unmoved(hand.ShoulderPlain), owner.Unmoved(owner.LeanPivot), hand.ReachWorld * ActStay);
        return Vector3.Distance(shoulder, act.Point) > reach
               && (InArms(owner) || !owner.HasLeanPivot || !LeanFor(pivot, shoulder, reach, act.Point, out _, LeanMostFor(hand, act.Point, thing: true)));
    }

    /// <summary> The spine a back leans with for a hand, and that hand's shoulder: for one on a thing as they will be once the hips and toes are where they are going, or the back
    /// would bow too deep and come up again. </summary>
    private static (LeanSpine Spine, Vector3 Shoulder) LeansFrom(Member member, HandState hand, bool thing)
    {
        var spine = member.LeanSpine;
        if (!thing || !member.ReachGoes)
            return (spine, hand.ShoulderPlain);

        ref readonly var stands = ref member.ReachStands;
        return (member.ReachComing.Carry(stands).Moved(member.ReachComingShift) with { Low = spine.Low }, member.ReachComing.Carry(stands, hand.ShoulderStands, upper: true) + member.ReachComingShift);
    }
}
