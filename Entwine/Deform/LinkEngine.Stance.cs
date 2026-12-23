using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> What a foot's act on a thing said at the end of a step: where the sole goes and which way the thing faces there, in the world;
/// how far the sole has got there, 0 to 1; whether the act goes on (else the foot is on its way back); and the step that said it. </summary>
internal struct ThingFoot
{
    public Vector3 Sole, Facing;
    public float Share;
    public bool Going, FromAct;
    public long Step;
}

internal sealed partial class HandState
{
    /// <summary> For a foot: what its act on a thing said last; the hips go by it in the next step. </summary>
    public ThingFoot Thing;
}

internal sealed partial class Member
{
    /// <summary> How far the hips are moved for feet on things, in the body's own model space: along the ground and down, eased; and how fast each changes. </summary>
    public Vector3 StanceAside, StanceAsideVelocity;
    public float StanceSink, StanceSinkVelocity;

    /// <summary> How far it bows from its hips and hollows its back for hands on things, in radians, eased; and how fast each changes. </summary>
    public float StanceBow, StanceBowVelocity, StanceArch, StanceArchVelocity;

    /// <summary> Scratch for this step: the move as written, in the world, zero when none, where the hips were before it, and how the bow turned what is on them. What pairs
    /// bodies for a hug or a kiss leaves it out. </summary>
    public Vector3 StanceWorld, StanceHips;
    public Quaternion StanceTurn = Quaternion.Identity;

    /// <summary> Scratch: the bow as written so far this step, in its own model space, and how far it tipped the neck back for that, in radians; none before the hips are. </summary>
    public Quaternion BowWritten = Quaternion.Identity;
    public float BowNeck;

    /// <summary> Scratch for this step: both legs as they stood before the hips moved, whether they could be read, and how far the hips may follow, 0 to 1. </summary>
    public readonly StanceLeg[] StanceLegs = new StanceLeg[2];
    public bool StanceRead;
    public float StanceMay;

    /// <summary> Puts the hips back as the animation has them at once, and forgets what the feet were on. </summary>
    public void ResetStance()
    {
        (StanceAside, StanceAsideVelocity, StanceWorld, StanceTurn) = (Vector3.Zero, Vector3.Zero, Vector3.Zero, Quaternion.Identity);
        (StanceSink, StanceSinkVelocity, StanceMay, StanceRead) = (0f, 0f, 0f, false);
        (StanceBow, StanceBowVelocity, StanceArch, StanceArchVelocity) = (0f, 0f, 0f, 0f);
        ResetReach();
        foreach (var foot in Feet)
            foot.Thing = default;
    }

    /// <summary> Forgets what its hands on things asked of the hips. </summary>
    public void ResetReach()
    {
        (ReachWanted, ReachPull, ReachPullVelocity, ReachGoes, ReachStands) = (Vector3.Zero, Vector3.Zero, Vector3.Zero, false, default);
        (ReachDownWanted, ReachSink, ReachSinkVelocity, ReachRise) = (0f, 0f, 0f, 0f);
        (ReachBowWanted, ReachBow, ReachBowVelocity, ReachArchWanted, ReachArch, ReachArchVelocity) = (0f, 0f, 0f, 0f, 0f, 0f);
    }

    /// <summary> True while its hips do anything for its limbs on things. </summary>
    public bool Stands => StanceAside != Vector3.Zero || StanceSink != 0f || StanceBow != 0f || StanceArch != 0f;

    /// <summary> Where a point its upper body carries would be without what its hips and toes did this step, in the world. </summary>
    public Vector3 Unmoved(Vector3 point)
        => StanceHips + Vector3.Transform(point - StanceWorld - StanceHips, Quaternion.Conjugate(StanceTurn)) - KissShift;

    /// <summary> And the other way round: where such a point is with that done. </summary>
    public Vector3 Moved(Vector3 point)
        => StanceHips + Vector3.Transform(point + KissShift - StanceHips, StanceTurn) + StanceWorld;
}

/// <summary> The hips going after feet on things, so the other foot stays where it stands (see StanceSolve). </summary>
internal sealed partial class LinkEngine
{
    /// <summary> Scratch: how each leg that is put back bends. </summary>
    private readonly KissLeg[] stanceBends = new KissLeg[2];

    /// <summary> The hips go after feet put on things: part of the way along the ground and down until both legs reach, the other foot put back where
    /// the animation has it. Run where the kiss lift runs, before anything is settled or paired, so all that follows sees the bodies where they stand. </summary>
    private void FollowFeet(List<Member> members, bool enabled, float dt)
    {
        var moved = false;
        foreach (var member in members)
        {
            (member.StanceWorld, member.StanceMay, member.StanceHips, member.StanceTurn) = (Vector3.Zero, 0f, Vector3.Zero, Quaternion.Identity);
            if (!member.Ready || member.Editor is not { } editor)
            {
                // Not drawn: nothing shows, and it comes back as the animation has it, its back too. One who kisses is waited for as it is.
                if (member.Stands)
                {
                    member.ResetStance();
                    if (member.KissPartner == null)
                        (member.Lean, member.LeanVelocity, member.LeanNeck, member.LeanHang, member.LeanHangVelocity) = (Vector3.Zero, Vector3.Zero, Vector3.Zero, 0f, 0f);
                }

                member.StanceRead = false;
                continue;
            }

            var up = UnitOr(editor.DirectionToModel(Vector3.UnitY), Vector3.UnitY);
            member.StanceRead = ReadStance(member, editor);
            if (member.StanceRead)
                member.StanceMay = enabled ? StanceMay(member, editor, up) : 0f;

            var (aside, sink) = HipsFor(member, member.StanceLegs, up, member.ReachPull, member.ReachSink, editor.WorldPerModel);
            if (aside == Vector3.Zero && sink == 0f && member.ReachBow == 0f && member.ReachArch == 0f && !member.Stands)
                continue;

            StanceSolve.Ease(ref member.StanceAside, ref member.StanceAsideVelocity, aside, dt);
            member.StanceSink = StanceSolve.Toward(member.StanceSink, sink, ref member.StanceSinkVelocity, dt);
            member.StanceBow = StanceSolve.Toward(member.StanceBow, member.ReachBow, ref member.StanceBowVelocity, dt);
            member.StanceArch = StanceSolve.Toward(member.StanceArch, member.ReachArch, ref member.StanceArchVelocity, dt);
            if (!float.IsFinite(member.StanceAside.X + member.StanceAside.Y + member.StanceAside.Z + member.StanceSink + member.StanceBow + member.StanceArch))
            {
                member.ResetStance();
                continue;
            }

            if (member.StanceRead && WriteStance(member, editor, up))
            {
                Read(member);
                moved = true;
            }
        }

        // As after the kiss lift: the real skin is taken where the bodies now are.
        if (moved)
            touchStamp++;
    }

    /// <summary> Where the hips go, along the ground and down: all of what the hands ask, which eases by itself and has how far the hips may go in it already, and what the feet on
    /// things ask on top as far as the hips may. A sole they cannot bring within reach waits: they stay home rather than crouch after it. </summary>
    private static (Vector3 Aside, float Sink) HipsFor(Member member, ReadOnlySpan<StanceLeg> legs, Vector3 up, Vector3 pull, float down, float metres)
    {
        if (!member.StanceRead || !(member.StanceMay > 0f) || (!legs[0].Placed && !legs[1].Placed && pull == Vector3.Zero && down == 0f))
            return (pull, down);

        var aim = FeetAim(member, legs, up, pull, down, metres);
        var goes = member.StanceMay * (1f - DeformMath.SmoothStep(StanceSolve.WaitFrom, StanceSolve.WaitTo, aim.Short * metres));
        return (Vector3.Lerp(pull, aim.Aside, goes), down + (aim.Sink - down) * goes);
    }

    /// <summary> Where the hips go for the feet on things. With a hand out on one as well they do not go away from it after a foot, or the palm would come off: they stay over where they
    /// stand as far as each foot still gets to its place from there. </summary>
    private static StanceAim FeetAim(Member member, ReadOnlySpan<StanceLeg> legs, Vector3 up, Vector3 pull, float down, float metres)
    {
        const int Halves = 6;
        var aim = StanceSolve.Solve(legs, up, Vector3.UnitZ, pull, down);
        var (hands, count, share) = (Vector3.Zero, 0, 0f);
        foreach (var right in (ReadOnlySpan<bool>)[true, false])
        {
            if (OutOnThing(member, right, out var counts) is { } hand)
                (hands, count, share) = (hands + hand.Act!.Point, count + 1, MathF.Max(share, counts));
        }

        if (count == 0)
            return aim;

        var space = member.Editor?.Space ?? member.Feet[0].LegSpace;
        var away = 0.5f * (legs[0].Hip + legs[1].Hip) - space.ToModel(hands / count);
        away -= up * Vector3.Dot(away, up);
        if (!(away.LengthSquared() > 1e-8f))
            return aim;

        away = Vector3.Normalize(away);
        var back = away * MathF.Max(Vector3.Dot(aim.Aside - pull, away), 0f);
        if (back == Vector3.Zero)
            return aim;

        // As much of it as leaves no foot further off its place than it would be.
        var most = MathF.Max(aim.Short, 0f) + 0.001f / MathF.Max(metres, 1e-4f);
        var (low, high) = (0f, share);
        for (var i = 0; i <= Halves; i++)
        {
            var part = i == 0 ? share : 0.5f * (low + high);
            var stays = StanceSolve.Solve(legs, up, Vector3.UnitZ, pull - back * part, down);
            if (stays.Short > most)
            {
                high = part;
                continue;
            }

            (low, aim) = (part, stays);
            if (i == 0)
                break;
        }

        return aim;
    }

    /// <summary> Both legs as they stand now, before the hips move, into Member.StanceLegs: a foot on a thing wanted there as far as it has got.
    /// False when a leg cannot be read. </summary>
    private bool ReadStance(Member member, PoseEditor editor)
    {
        if (member.Feet.Count != 2)
            return false;

        for (var i = 0; i < 2; i++)
        {
            var foot = member.Feet[i];
            if (!foot.Found || !foot.HasLeg)
                return false;

            var leg = StanceLeg.Standing(foot.RestUpper.Pos, foot.Leg.Thigh + foot.Leg.Piece + foot.Leg.Shin, foot.GripModel, foot.RestEnd.Pos);
            var thing = foot.Thing;

            // What an act said, with the act gone before this step: the foot is on nothing.
            if (thing.FromAct && foot.Act is not { World: not null })
                thing = default;
            if (thing.Step == stepCount - 1 && thing.Share > 0f && float.IsFinite(thing.Sole.X + thing.Sole.Y + thing.Sole.Z) && thing.Facing.LengthSquared() > 1e-6f)
            {
                PutLegOn(ref leg, foot, thing.Sole, thing.Facing, editor.Space, UnitOr(editor.DirectionToModel(Vector3.UnitY), Vector3.UnitY), MathF.Min(thing.Share, 1f));
            }

            member.StanceLegs[i] = leg;
        }

        return true;
    }

    /// <summary> How far the hips may go after limbs on things now, 0 to 1: not in a hug or a kiss, not with the hips joined, not with a foot busy on a body, and only while the
    /// body stands upright on each foot it has not put anywhere. </summary>
    private static float StanceMay(Member member, PoseEditor editor, Vector3 up)
    {
        // Joined at the hips two stay where they are. One who is bowed over a thing already stays bowed as somebody joins it.
        if (InArms(member) || (HipsJoined(member) > 0f && !(member.Stands && HandOnThing(member))))
            return 0f;

        var may = DeformMath.SmoothStep(0.85f, 0.95f, Vector3.Dot(BodyFrame.Of(editor).Up, up));
        var (put, stands) = (0, 0f);
        for (var i = 0; i < 2 && may > 0f; i++)
        {
            var foot = member.Feet[i];
            if (foot.Act is { World: null })
                return 0f;

            // By the animation's own pose: a leg one stands on is down and all but straight; sitting or kneeling it is not.
            var line = foot.RestEnd.Pos - foot.RestUpper.Pos;
            var far = line.Length();
            if (far < 1e-4f)
                return 0f;
            var own = DeformMath.SmoothStep(0.70f, 0.85f, -Vector3.Dot(line, up) / far) * DeformMath.SmoothStep(0.80f, 0.90f, far / member.StanceLegs[i].Length);
            stands = MathF.Max(stands, own);
            if (member.StanceLegs[i].Placed)
                put++;
            else
                may *= own;
        }

        // With both feet put somewhere one of the two has to stand by itself still, or a body on a chair would be moved off it.
        return put == 2 ? may * stands : may;
    }

    /// <summary> True in a hug or a kiss, and with one about to begin: the two meet with their legs and backs as that has it. A hug that cannot show, as its arms are taken, is none. </summary>
    private static bool InArms(Member member)
        => member.HugWeight > 0f || member.KissWeight > 0f || member.KissPartner != null
           || (!member.HugTaken && (member.HugPartner != null || member.HugWanted != null || member.HugPending));

    /// <summary> Moves the body by the hips' eased move, all of it from the belly on, bows it from the hips and hollows its back, and puts back every leg not held on a thing so its
    /// foot is where the animation has it. False, and nothing written, when a standing leg cannot reach its own foot. </summary>
    private bool WriteStance(Member member, PoseEditor editor, Vector3 up)
    {
        var belly = editor.Find("n_hara");
        if (!belly.Valid || !editor.TryGet(belly, out var bellyAt))
            return false;

        // The bow turns about the level way across through the middle of the hips: a hip joint a little before or behind that goes up or down a little with it, and its leg after it.
        var side = UnitOr(Vector3.Cross(up, Vector3.UnitZ), Vector3.UnitX);
        var bow = Quaternion.CreateFromAxisAngle(side, member.StanceBow);
        var hips = 0.5f * (member.StanceLegs[0].Hip + member.StanceLegs[1].Hip);
        Span<Vector3> turned = [Vector3.Transform(member.StanceLegs[0].Hip - hips, bow) + hips - member.StanceLegs[0].Hip, Vector3.Transform(member.StanceLegs[1].Hip - hips, bow) + hips - member.StanceLegs[1].Hip];

        // A leg put back reaches its own foot whatever the easing has: the hips go down at least as far as that asks.
        Span<StanceLeg> back = stackalloc StanceLeg[2];
        Span<Vector3> moved = stackalloc Vector3[2];
        var (count, shortest) = (0, float.MaxValue);
        for (var i = 0; i < 2; i++)
        {
            var leg = member.StanceLegs[i];
            shortest = MathF.Min(shortest, leg.Length);
            if (!Carried(member, i))
                (back[count], moved[count++]) = (StanceLeg.Standing(leg.Hip, leg.Length, leg.SoleWas, leg.AnkleWas), turned[i]);
        }

        // One that no way down brings to its foot asks for none.
        var needs = StanceSolve.SinkFor(back[..count], up, member.StanceAside, 0f, moved[..count]);
        if (needs < float.MaxValue)
            member.StanceSink = MathF.Max(member.StanceSink, MathF.Min(needs, StanceSolve.SinkMost * shortest));
        var shift = member.StanceAside - up * member.StanceSink;
        var turns = MathF.Abs(member.StanceBow) > 1e-5f || MathF.Abs(member.StanceArch) > 1e-5f;
        if (!(shift.LengthSquared() > 1e-12f) && !turns)
            return false;

        Span<bool> put = stackalloc bool[2];
        for (var i = 0; i < 2; i++)
        {
            var foot = member.Feet[i];
            ref var bend = ref stanceBends[i];
            (bend.Toes, bend.Ball, bend.Ankle, bend.Heel) = (BoneRef.None, foot.RestEnd.Pos, foot.RestEnd.Pos, Quaternion.Identity);
        }

        // A standing leg that cannot reach its own foot from there takes the hips only as far as it can: never a frame without them, nor one that jumps.
        Span<Vector3> goes = stackalloc Vector3[2];
        if (!Legs(member, shift, turned, goes, put))
        {
            var (low, high) = (0f, 1f);
            for (var i = 0; i < 8; i++)
            {
                var middle = 0.5f * (low + high);
                if (Legs(member, shift * middle, turned, goes, put))
                    low = middle;
                else
                    high = middle;
            }

            shift *= low;
            if (!Legs(member, shift, turned, goes, put))
                return false;
        }

        editor.MoveSubtree(belly, bellyAt.Pos, bellyAt.Pos + shift, Quaternion.Identity, includeSelf: true, exclude: BoneRef.None);
        if (turns)
            WriteBow(member, editor, belly, hips + shift, side, bow, goes);
        for (var i = 0; i < 2; i++)
        {
            if (put[i])
                PutLeg(member.Feet[i], editor, goes[i], stanceBends[i]);
        }

        HangSkirt(member, editor, side, member.StanceBow, put);
        member.BowWritten = bow;
        (member.StanceHips, member.StanceTurn) = (editor.ToWorld(hips), Quaternion.CreateFromAxisAngle(Vector3.Normalize(editor.DirectionToWorld(side)), member.StanceBow));
        member.StanceWorld = editor.DirectionToWorld(shift) * editor.WorldPerModel;
        return true;
    }

    /// <summary> Works out how each leg that is put back bends with the hips moved by so much and each hip joint by what the bow turns it; false when one cannot reach its own foot. </summary>
    private bool Legs(Member member, Vector3 shift, ReadOnlySpan<Vector3> turned, Span<Vector3> goes, Span<bool> put)
    {
        var all = true;
        for (var i = 0; i < 2; i++)
        {
            (goes[i], put[i]) = (shift + turned[i], false);
            if (!Carried(member, i))
                all &= (put[i] = BendLeg(member.Feet[i], goes[i], ref stanceBends[i])) || member.StanceLegs[i].Placed;
        }

        return all;
    }

    /// <summary> How much of what the body bows the neck and the head take back between them, so the face stays up, and how much further up one that teases looks, in degrees;
    /// how far they turn for it at the most; and how much of it an arm with nothing to do takes back, so it hangs as it did. </summary>
    private const float BowNeck = 0.55f, TeaseNeck = 14f, BowNeckMost = KissSolve.BothBackMost, BowArms = 0.85f;

    /// <summary> Hollows the back, bows the whole body over its hips, and lets the legs, the head and idle arms be as they were: the legs where the bow took their joints. </summary>
    private static void WriteBow(Member member, PoseEditor editor, BoneRef belly, Vector3 hips, Vector3 side, Quaternion bow, ReadOnlySpan<Vector3> goes)
    {
        var spine = default(LeanSpine);
        for (var i = 0; i < LeanSpine.Bones.Length; i++)
        {
            if (LeanBone(editor, member, i) is { Valid: true } bone && editor.TryGet(bone, out var at))
                spine.Add(at.Pos);
            else if (i == 0)
                break;
        }

        for (var (i, place) = (LeanSpine.Bones.Length - 1, spine.Count); i >= 0 && member.StanceArch != 0f; i--)
        {
            if (LeanBone(editor, member, i) is { Valid: true } bone && editor.TryGet(bone, out var at) && --place >= 0)
                editor.MoveSubtree(bone, at.Pos, at.Pos, Quaternion.CreateFromAxisAngle(side, -member.StanceArch * spine.Share(place)), includeSelf: true, exclude: BoneRef.None);
        }

        editor.MoveSubtree(belly, hips, hips, bow, includeSelf: true, exclude: BoneRef.None);
        for (var i = 0; i < 2; i++)
        {
            var hip = member.Feet[i].RestUpper.Pos + goes[i];
            editor.MoveSubtree(member.Feet[i].Upper, hip, hip, Quaternion.Conjugate(bow), includeSelf: true, exclude: BoneRef.None);
        }

        var over = member.StanceBow - member.StanceArch;
        var most = BowNeckMost * DeformMath.RadiansPerDegree;
        var tease = member.StanceArch / (ReachSolve.ArchMost * DeformMath.RadiansPerDegree);
        var up = Math.Clamp(over * BowNeck + TeaseNeck * DeformMath.RadiansPerDegree * tease, -most, most);
        foreach (var name in (ReadOnlySpan<string>)["j_kubi", "j_kao"])
        {
            if (editor.Find(name) is { Valid: true } bone && editor.TryGet(bone, out var at))
                editor.MoveSubtree(bone, at.Pos, at.Pos, Quaternion.CreateFromAxisAngle(side, -0.5f * up), includeSelf: true, exclude: BoneRef.None);
        }

        member.BowNeck = MathF.Max(0.5f * up, 0f);

        HangArms(member, editor, Quaternion.CreateFromAxisAngle(side, -over * BowArms));
    }

    /// <summary> The bones a skirt, a robe or a long coat hangs from, right and left: before and beside each thigh, and behind; and how much of a bow the back of it hangs down again. </summary>
    private static readonly string[] SkirtRight = ["j_sk_f_a_r", "j_sk_s_a_r"], SkirtLeft = ["j_sk_f_a_l", "j_sk_s_a_l"], SkirtBack = ["j_sk_b_a_r", "j_sk_b_a_l"];
    private const float SkirtBackDown = 0.7f;

    /// <summary> Lets a skirt hang as cloth does over a body that bows or goes down in its knees: the game has it hang for an upright one, turned with the pelvis. The front and the
    /// sides go with the thigh of their side, the back falls most of the way. </summary>
    private static void HangSkirt(Member member, PoseEditor editor, Vector3 side, float bow, ReadOnlySpan<bool> put)
    {
        var back = Quaternion.CreateFromAxisAngle(side, -bow);
        for (var i = 0; i < 2; i++)
        {
            var foot = member.Feet[i];
            var thigh = put[i] && editor.TryGet(foot.Upper, out var now) ? Quaternion.Normalize(now.Rot * Quaternion.Conjugate(foot.RestUpper.Rot)) : Quaternion.Identity;
            foreach (var name in foot.IsRight ? SkirtRight : SkirtLeft)
                Hang(name, Quaternion.Normalize(thigh * back));
        }

        foreach (var name in SkirtBack)
            Hang(name, Quaternion.CreateFromAxisAngle(side, -bow * SkirtBackDown));

        void Hang(string name, Quaternion turn)
        {
            if (editor.Find(name) is { Valid: true } bone && editor.TryGet(bone, out var at))
                editor.MoveSubtree(bone, at.Pos, at.Pos, turn, includeSelf: true, exclude: BoneRef.None);
        }
    }

    /// <summary> Lets the arms hang on as they did while the upper body bows: turned back about their shoulders. One bent, as with the hand on a hip, stays on the body as it is;
    /// what a hand is at bends its arm from there anyway. </summary>
    private static void HangArms(Member member, PoseEditor editor, Quaternion back)
    {
        foreach (var hand in member.Hands)
        {
            if (!hand.Standard || !hand.Found || !editor.TryGet(hand.Upper, out var shoulder))
                continue;

            var (upper, lower) = (Vector3.Distance(hand.RestUpper.Pos, hand.RestLower.Pos), Vector3.Distance(hand.RestLower.Pos, hand.RestEnd.Pos));
            var hangs = DeformMath.SmoothStep(0.72f, 0.88f, Vector3.Distance(hand.RestUpper.Pos, hand.RestEnd.Pos) / MathF.Max(upper + lower, 1e-4f));
            if (hangs > 0f)
                editor.MoveSubtree(hand.Upper, shoulder.Pos, shoulder.Pos, Quaternion.Slerp(Quaternion.Identity, back, hangs), includeSelf: true, exclude: BoneRef.None);
        }
    }

    /// <summary> A leg whose foot is held on a thing: it goes with the hips, and its act bends it onto the thing later in this step. </summary>
    private static bool Carried(Member member, int i) => member.StanceLegs[i].Placed && member.Feet[i].Thing.Going;

    /// <summary> Keeps for the next step what a foot's act on a thing says now: where the sole goes, how far it has got, whether it goes on. </summary>
    private void NoteThing(HandState foot)
    {
        if (foot.Act is not { World: not null } act || !foot.Found)
        {
            foot.Thing = default;
            return;
        }

        var going = act.Phase != ActPhase.Return;
        var share = (going ? 1f : foot.Weight) * (1f - act.FromShare);
        var (sole, facing) = (act.ShownSet ? act.ShownAt : act.Point, act.ShownSet ? act.ShownOut : act.Normal);

        // Put on another place while it was on one, the hips go from the one straight to the other, not home first.
        if (going && act.FromShare > 0f && act.ThingWas.Share > 0f)
        {
            var on = 1f - act.FromShare;
            (sole, share) = (Vector3.Lerp(act.ThingWas.Sole, sole, on), act.ThingWas.Share + (1f - act.ThingWas.Share) * on);
            facing = UnitOr(Vector3.Lerp(act.ThingWas.Facing, facing, on), facing);
        }

        foot.Thing = new ThingFoot { Sole = sole, Facing = facing, Share = Math.Clamp(share, 0f, 1f), Going = going, FromAct = true, Step = stepCount };
    }

    /// <summary> How far a foot's sole stays from a point on a thing facing that way, in metres, with the hips going after it as they would: the leg's own
    /// reach from where the hips would then be, clear of the other leg as that then is; the leg from where it is where the hips may not follow. <paramref name="alone"/>: as if there
    /// were no other leg. Between steps, as the body was last read. </summary>
    internal static float ThingShort(HandState foot, Vector3 point, Vector3 facing, (Vector3 Point, Vector3 Normal, WallBehind Wall)? beside = null, bool alone = false)
    {
        Span<StanceLeg> legs = stackalloc StanceLeg[2];
        if (!LegsWith(foot, point, facing, legs, out var i, out var space, out var up, beside))
            return FootShort(foot, point, alone: alone);

        // Both feet up on something with nothing left on the ground to stand on: the hips never rise for it, so the legs would only fold up. Not a place for this foot.
        var (mine, other) = (legs[i], legs[1 - i]);
        if (other.Placed && Vector3.Dot(mine.Sole - mine.SoleWas, up) > StanceSolve.LiftFrom * mine.Length && Vector3.Dot(other.Sole - other.SoleWas, up) > StanceSolve.LiftFrom * other.Length)
            return float.MaxValue;

        // The hips as they would be for it and for what the hands ask, less where they are already: the sole is asked of the leg from there.
        var member = foot.Owner;
        var (aside, sink) = HipsFor(member, legs, up, member.ReachPull, member.ReachSink, space.WorldPerModel);
        var extra = aside - up * sink - (member.StanceAside - up * member.StanceSink);
        Span<Vector3> at = stackalloc Vector3[5];
        return FootShort(foot, space.ToWorld(mine.Sole - extra), !alone && LegBeside(member.Feet[1 - i], other, extra, at) ? at : default, alone);
    }

    /// <summary> Puts one leg's sole on a point facing that way, as much of it as <paramref name="share"/>: the ankle over it as the foot stands there. </summary>
    private static void PutLegOn(ref StanceLeg leg, HandState foot, Vector3 point, Vector3 facing, in ModelSpace space, Vector3 up, float share = 1f)
    {
        var normal = UnitOr(Vector3.Transform(facing, space.Back), up);
        var sole = OnOwnGround(space.ToModel(point + Vector3.Normalize(facing) * SoleOff(foot)), normal, leg.SoleWas, up);
        var toes = StanceSolve.ToesWay(normal, foot.FingersModel, foot.Leg.Outward, Vector3.Dot(sole - leg.SoleWas, foot.Leg.Outward), leg.Length);
        var ankle = StanceSolve.AnkleOn(sole, normal, toes, leg.SoleWas, leg.AnkleWas, foot.PalmModel, foot.FingersModel);
        (leg.Sole, leg.Ankle, leg.Placed) = share < 1f ? (Vector3.Lerp(leg.SoleWas, sole, share), Vector3.Lerp(leg.AnkleWas, ankle, share), true) : (sole, ankle, true);
    }

    /// <summary> Both legs as they last stood, with this foot put on a point facing that way and the other where it is going: on what it is held on, or <paramref name="beside"/>
    /// with both put down at once. False where the hips may not follow a foot, or nothing can be told. </summary>
    private static bool LegsWith(HandState foot, Vector3 point, Vector3 facing, Span<StanceLeg> legs, out int which, out ModelSpace space, out Vector3 up, (Vector3 Point, Vector3 Normal, WallBehind Wall)? beside = null)
    {
        var member = foot.Owner;
        which = member.Feet.IndexOf(foot);
        space = member.Editor?.Space ?? foot.LegSpace;
        up = UnitOr(Vector3.Transform(Vector3.UnitY, space.Back), Vector3.UnitY);
        if (which < 0 || !foot.HasLeg || !member.StanceRead || !(member.StanceMay > 0f) || !float.IsFinite(point.X + point.Y + point.Z) || facing.LengthSquared() < 1e-6f)
            return false;

        member.StanceLegs.CopyTo(legs);
        PutLegOn(ref legs[which], foot, point, facing, space, up);
        var other = member.Feet[1 - which];
        if (beside is { } with)
            PutLegOn(ref legs[1 - which], other, with.Point, with.Normal, space, up);
        else if (other.Act is { World: { } place, Phase: not ActPhase.Return })
            PutLegOn(ref legs[1 - which], other, place.Point, place.Normal, space, up);
        return true;
    }

    /// <summary> A sole wanted on a floor stands as high over it as the animation has it over its own ground (the model's root): the ray's ground
    /// and the game's own foot height differ, and a foot put back where it stood moves nothing. </summary>
    private static Vector3 OnOwnGround(Vector3 sole, Vector3 normal, Vector3 soleWas, Vector3 up)
        => Vector3.Dot(normal, up) > FloorFacing ? sole + up * Vector3.Dot(soleWas, up) : sole;

    /// <summary> A surface facing up more than this (a cosine, about 20 degrees off) is a floor for <see cref="OnOwnGround"/>. </summary>
    private const float FloorFacing = 0.94f;

    /// <summary> True when a foot's sole gets near enough a point on a thing with the hips going after it, as FootGets has it for the leg alone. </summary>
    internal static bool ThingGets(HandState foot, Vector3 point, Vector3 facing, float margin, (Vector3 Point, Vector3 Normal, WallBehind Wall)? beside = null, bool alone = false)
        => ThingShort(foot, point, facing, beside, alone) <= FootSlack + MathF.Max(0f, margin - 1f) * foot.ReachWorld * 0.5f;

    /// <summary> Which way a foot's toes point on a thing, in the world: as its leg carries them, laid onto the thing and turned out as far as the sole
    /// is out to its own side (StanceSolve.ToesWay). </summary>
    internal static Vector3 ThingToes(HandState foot, PoseEditor editor, Vector3 point, Vector3 normal)
    {
        if (!foot.HasLeg || normal.LengthSquared() < 1e-6f)
            return Vector3.Zero;

        var outward = editor.DirectionToWorld(foot.Leg.Outward);
        var length = (foot.Leg.Thigh + foot.Leg.Piece + foot.Leg.Shin) * editor.WorldPerModel;
        return StanceSolve.ToesWay(Vector3.Normalize(normal), editor.DirectionToWorld(foot.FingersModel), outward, Vector3.Dot(point - foot.GripWorld, outward), length);
    }
}

