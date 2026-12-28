using System;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> How near a foot's sole got to a point, kept a short while: the point from the hip in the pelvis's own directions (outward, up, front), the other leg's ankle in the same (zero with
/// that leg left out), the leg as the animation had it, and on which read of the leg. </summary>
internal struct FootReach
{
    public Vector3 At, Beside;
    public LegAngles Was;
    public float By;
    public int Read;
    public bool Set;

    /// <summary> Where the leg has its knee, its ankle and its sole there, in the pelvis's own directions from the hip; not numbers for a point the leg was not asked about. </summary>
    public Vector3 Knee, Ankle, Sole;
}

/// <summary> Feet that pet and hold as hands do: the leg that carries a sole to a place, and how the sole lies there. </summary>
internal sealed partial class LinkEngine
{
    /// <summary> How fast a foot goes out to a place, as a share of a hand's pace: a leg is heavier than an arm. </summary>
    private const float FootPace = 0.6f;

    /// <summary> Below this much of an act's weight a leg goes over to how the animation has it. </summary>
    private const float LegBlend = 0.15f;

    /// <summary> How far toes curl onto what the sole is on, in degrees, at their two joints. </summary>
    private const float ToeCurlFirst = 22f, ToeCurlSecond = 28f;

    /// <summary> How far a sole may stay from a place and the place still count as within the foot's reach, in metres. </summary>
    private const float FootSlack = 0.02f;

    /// <summary> True when a foot's sole gets to this end of a stroke. </summary>
    private static bool FootStroke(HandState foot, Vector3 point) => FootShort(foot, point) <= FootSlack;

    /// <summary> A foot still this far from where its pet comes down waits there before coming down, up to this long, in metres and seconds. </summary>
    private const float FootNear = 0.035f, FootWaitMost = 0.8f;

    /// <summary> How far the sole may stay from its place, in model units, before a leg looks for a better way than the one it is in. </summary>
    private const float LegLookAgain = 0.015f;

    /// <summary> How long a leg stays with a way to stand before it takes another, in seconds. </summary>
    private const float LegStaysLeast = 0.6f;

    /// <summary> How much nearer its place another way to stand has to bring a sole for every radian a piece of the leg swings to get there, in model units. </summary>
    private const float LegSwingGains = 0.05f;

    /// <summary> But so much nearer is always worth it, in model units: a sole that hangs that far off a place its leg gets to looks more wrong than the swing there. </summary>
    private const float LegSwingWorth = 0.06f;

    /// <summary> How far a leg on its way may go into the other leg, in model units, before it is turned out of it (no further than it already was). </summary>
    private const float LegInto = 0.002f;

    /// <summary> How long a leg waits before the other one with no way round it, in seconds, before it goes through. </summary>
    private const float LegHeldMost = 1.2f;

    private static Vector3 OffLine(Vector3 value, Vector3 line) => value - line * Vector3.Dot(value, line);

    private static Vector3 UnitOr(Vector3 value, Vector3 otherwise) => value.LengthSquared() > 1e-10f ? Vector3.Normalize(value) : otherwise;

    /// <summary> Reads a foot's leg as the animation has it this frame, into <see cref="HandState.Leg"/>; false when it cannot be bent. </summary>
    private static bool ReadLeg(HandState foot, PoseEditor editor)
    {
        var (hip, knee, ankle) = (foot.RestUpper.Pos, foot.RestLower.Pos, foot.RestEnd.Pos);
        var jointed = foot.Mid.Valid;
        var mid = jointed ? foot.RestMid.Pos : knee;
        var leg = new LegFrame { Hip = hip, Thigh = Vector3.Distance(hip, knee), Piece = Vector3.Distance(knee, mid), Shin = Vector3.Distance(mid, ankle) };
        if (leg.Thigh < 1e-4f || leg.Shin < 1e-4f)
            return false;

        if (leg.Piece < 1e-4f)
            leg.Piece = 0f;
        leg.ThighWas = (knee - hip) / leg.Thigh;
        leg.ShinWas = (ankle - mid) / leg.Shin;
        leg.PieceWas = leg.Piece > 0f ? (mid - knee) / leg.Piece : leg.ShinWas;

        var pelvis = Quaternion.Identity;
        var hips = editor.ParentOf(foot.Upper);
        if (hips.Valid && editor.TryGet(hips, out var hipsNow) && editor.TryGetRestModelTurn(hips, out var hipsRest))
            pelvis = Quaternion.Normalize(hipsNow.Rot * Quaternion.Conjugate(hipsRest));

        // A bow for a hand on a thing turns the pelvis, not what the leg can do from it: bowed deep, a leg that hangs straight down would count as lifted all it goes.
        if (!foot.Owner.BowWritten.IsIdentity)
            pelvis = Quaternion.Normalize(Quaternion.Conjugate(foot.Owner.BowWritten) * pelvis);
        leg.Front = Vector3.Transform(Vector3.UnitZ, pelvis);
        leg.Up = Vector3.Transform(Vector3.UnitY, pelvis);
        leg.Outward = Vector3.Transform(foot.IsRight ? -Vector3.UnitX : Vector3.UnitX, pelvis);

        var bent = DeformMath.AngleDegrees(leg.ThighWas, leg.ShinWas);
        var shaped = UnitOr(OffLine(-leg.ShinWas, leg.ThighWas), Vector3.Zero);
        var cap = UnitOr(OffLine(leg.Front, leg.ThighWas), UnitOr(OffLine(leg.Up, leg.ThighWas), Vector3.UnitZ));
        if (editor.TryGetRestModelTurn(foot.Upper, out var upperRest))
        {
            var hinge = OffLine(Vector3.Transform(Vector3.UnitX, Quaternion.Normalize(foot.RestUpper.Rot * Quaternion.Conjugate(upperRest))), leg.ThighWas);
            cap = UnitOr(Vector3.Cross(leg.ThighWas, hinge), cap);
        }

        var shape = shaped == Vector3.Zero ? 0f : DeformMath.SmoothStep(10f, 25f, bent);
        if (shape > 0f)
            cap = Vector3.Dot(cap, shaped) < 0f ? (shape >= 0.5f ? shaped : cap) : UnitOr(Vector3.Lerp(cap, shaped, shape), shaped);
        leg.AxisWas = Vector3.Normalize(Vector3.Cross(cap, leg.ThighWas));

        var (flex, side, roll) = LegSolve.HipAngles(leg, leg.ThighWas, cap);
        var bend = MathF.Atan2(-Vector3.Dot(leg.ShinWas, cap), Vector3.Dot(leg.ShinWas, leg.ThighWas));
        var first = MathF.Atan2(-Vector3.Dot(leg.PieceWas, cap), Vector3.Dot(leg.PieceWas, leg.ThighWas));
        leg.PieceWasBend = leg.Piece > 0f ? first : 0.5f * bend;

        var (shinBone, shinNow) = jointed ? (foot.Mid, foot.RestMid.Rot) : (foot.Lower, foot.RestLower.Rot);
        (leg.ShinTurnWas, leg.FootTurnWas) = editor.TryGetRestModelTurn(shinBone, out var shinRest) && editor.TryGetRestModelTurn(foot.End, out var footRest)
            ? (Quaternion.Normalize(shinNow * Quaternion.Conjugate(shinRest)), Quaternion.Normalize(foot.RestEnd.Rot * Quaternion.Conjugate(footRest)))
            : (Quaternion.Identity, Quaternion.Identity);
        var (pitch, turn, tilt) = LegSolve.AnkleAngles(Quaternion.Normalize(Quaternion.Conjugate(leg.ShinTurnWas) * leg.FootTurnWas));
        leg.SoleRest = -Vector3.UnitY;
        leg.ToesRest = UnitOr(OffLine(Vector3.Transform(foot.FingersModel, Quaternion.Conjugate(leg.FootTurnWas)), Vector3.UnitY), Vector3.UnitZ);
        leg.InFoot = foot.GripModel - ankle;
        leg.Was = new LegAngles(flex, side, roll, bend, pitch, turn, tilt);
        LegSolve.AsAnimated(ref leg);
        if (!leg.Was.IsFinite || !float.IsFinite(leg.AxisWas.X + leg.AxisWas.Y + leg.AxisWas.Z))
            return false;

        foot.Leg = leg;
        foot.LegReads++;
        return true;
    }

    /// <summary> How near a point a foot's sole got before may stand for this one, in metres; for how many reads of the leg (a few more for some, so they do not all go at once); and how far the animation may have turned the leg since, in radians. </summary>
    private const float ReachSame = 0.01f, ReachTurn = 3f * DeformMath.RadiansPerDegree;

    /// <summary> So far past a straight leg a point is no matter for the leg's joints any more, in metres. </summary>
    private const float ReachBeyond = 0.15f;
    private const int ReachKeepReads = 30;

    /// <summary> How near the middle of a foot's sole gets to a point in the world within what its hip, knee and ankle do and clear of the other leg, in metres; 0 when its leg could not be read.
    /// Between steps, as the legs were last read. <paramref name="beside"/>: the other leg where it will be instead (as LegSolve.SetOther has it); <paramref name="alone"/>: with no other leg. </summary>
    internal static float FootShort(HandState foot, Vector3 point, ReadOnlySpan<Vector3> beside = default, bool alone = false) => FootFinds(foot, point, beside, alone).By;

    /// <summary> The same with how the leg stands there (see <see cref="FootShort"/>). </summary>
    private static FootReach FootFinds(HandState foot, Vector3 point, ReadOnlySpan<Vector3> beside = default, bool alone = false)
    {
        var none = new Vector3(float.NaN);
        if (!foot.HasLeg || !float.IsFinite(point.X + point.Y + point.Z))
            return new FootReach { By = foot.HasLeg ? float.MaxValue : 0f, Knee = none, Ankle = none, Sole = none };

        var editor = foot.Owner.Editor;
        var space = editor?.Space ?? foot.LegSpace;
        var model = space.ToModel(point);
        if (editor != null && !alone && beside.IsEmpty)
            SeeOtherLeg(foot, editor, -1);
        var leg = foot.Leg;
        if (alone)
            leg.HasOther = false;
        else if (!beside.IsEmpty)
            LegSolve.SetOther(ref leg, beside);

        var at = Own(model);
        var near = leg.HasOther ? Own(leg.Other[3]) : Vector3.Zero;
        var same = ReachSame / MathF.Max(space.WorldPerModel, 1e-4f);

        // A point the leg would not get to if it were straight needs no more thought.
        var beyond = (Vector3.Distance(model, leg.Hip) - leg.Thigh - leg.Piece - leg.Shin - leg.InFoot.Length()) * space.WorldPerModel;
        if (beyond > ReachBeyond)
            return new FootReach { By = beyond, Knee = none, Ankle = none, Sole = none };

        Vector3 Own(Vector3 to) => new(Vector3.Dot(to - leg.Hip, leg.Outward), Vector3.Dot(to - leg.Hip, leg.Up), Vector3.Dot(to - leg.Hip, leg.Front));
        for (var i = 0; i < foot.Reached.Length; i++)
        {
            ref readonly var kept = ref foot.Reached[i];
            if (kept.Set && foot.LegReads - kept.Read <= ReachKeepReads + i % 16 && Vector3.DistanceSquared(kept.At, at) < same * same && Vector3.DistanceSquared(kept.Beside, near) < 4f * same * same
                && MathF.Abs(kept.Was.Flex - leg.Was.Flex) < ReachTurn && MathF.Abs(kept.Was.Out - leg.Was.Out) < ReachTurn
                && MathF.Abs(kept.Was.Roll - leg.Was.Roll) < ReachTurn && MathF.Abs(kept.Was.Bend - leg.Was.Bend) < ReachTurn)
                return kept;
        }

        var goal = new LegGoal { SoleAt = model };
        var start = LegSolve.Solve(leg, goal, foot.LegStep >= 0 && foot.Act != null ? foot.LegSolved : leg.Was, 10);
        var found = start.Short * space.WorldPerModel <= FootSlack ? start : LegSolve.Nearest(leg, goal);
        var best = start.Short <= found.Short ? start : found;
        Span<Vector3> stands = stackalloc Vector3[5];
        LegSolve.Points(leg, best.Angles, stands);
        var reached = new FootReach
        {
            At = at, Beside = near, Was = leg.Was, By = best.Short * space.WorldPerModel, Read = foot.LegReads, Set = true, Knee = Own(stands[1]), Ankle = Own(stands[3]), Sole = Own(stands[4]),
        };
        foot.Reached[foot.ReachedNext] = reached;
        foot.ReachedNext = (foot.ReachedNext + 1) % foot.Reached.Length;
        return reached;
    }

    /// <summary> A place a leg found, given in the pelvis's own directions from the hip, in the world. </summary>
    private static Vector3 LegToWorld(HandState foot, Vector3 own)
        => (foot.Owner.Editor?.Space ?? foot.LegSpace).ToWorld(foot.Leg.Hip + foot.Leg.Outward * own.X + foot.Leg.Up * own.Y + foot.Leg.Front * own.Z);

    /// <summary> The nearest to a point in the world that a foot's sole comes, in the world; null for a point the leg would not get near if it were straight. </summary>
    internal static Vector3? FootNearest(HandState foot, Vector3 point)
        => FootFinds(foot, point) is { Sole: var sole } && float.IsFinite(sole.X + sole.Y + sole.Z) ? LegToWorld(foot, sole) : null;

    /// <summary> How near a leg may come to the middle of somebody's trunk and head, and of their legs, on its way round to the far side of them, in metres on a usual body. </summary>
    private const float RoundTrunk = 0.11f, RoundHead = 0.08f, RoundLeg = 0.055f;

    /// <summary> True when a leg does not go to a point on the far side of somebody: a hand never does, a leg goes round them, as with the legs about a waist, where knee and shin stay
    /// out of their body. </summary>
    internal static bool FarSideFor(HandState limb, Member target, SpotState spot, Vector3 point)
        => FarSideOf(spot, limb) && (!limb.Foot || spot.IsShaft || LegThrough(limb, target, point));

    private static bool LegThrough(HandState foot, Member target, Vector3 point)
    {
        var way = FootFinds(foot, point);
        if (!float.IsFinite(way.Knee.X + way.Ankle.X) || !ThingPick.Trunk(target, out var low, out var top, out var tip, out var size))
            return true;

        // The thigh from its middle on, as its root lies against whoever one sits on; the shin but for its end, which is by the sole.
        var (hip, knee, ankle) = (foot.ShoulderPlain, LegToWorld(foot, way.Knee), LegToWorld(foot, way.Ankle));
        Span<Vector3> theirs = stackalloc Vector3[5];
        for (var i = 0; i < 9; i++)
        {
            var at = i < 3 ? Vector3.Lerp(hip, knee, 0.6f + 0.2f * i) : Vector3.Lerp(knee, ankle, 0.14f * (i - 2));
            if (OffPiece(at, low, top) < RoundTrunk * size || OffPiece(at, top, tip) < RoundHead * size)
                return true;

            foreach (var leg in target.Feet)
            {
                if (!leg.HasLeg)
                    continue;

                LegSolve.Points(leg.Leg, leg.Act != null && leg.LegStep >= 0 && leg.LegShown.IsFinite ? leg.LegShown : leg.Leg.Was, theirs);
                var space = leg.Owner.Editor?.Space ?? leg.LegSpace;
                for (var k = 0; k < 3; k++)
                {
                    if (OffPiece(at, space.ToWorld(theirs[k]), space.ToWorld(theirs[k + 1])) < RoundLeg * size)
                        return true;
                }
            }
        }

        return false;
    }

    /// <summary> How far a point is from a piece of a line. </summary>
    internal static float OffPiece(Vector3 point, Vector3 a, Vector3 b)
    {
        var ab = b - a;
        var along = ab.LengthSquared() > 1e-10f ? Math.Clamp(Vector3.Dot(point - a, ab) / ab.LengthSquared(), 0f, 1f) : 0f;
        return Vector3.Distance(point, a + ab * along);
    }

    /// <summary> True when a limb gets to a point of a place on somebody else, as an act there is let in by. </summary>
    internal static bool SkinGets(HandState limb, Member target, SpotState spot, Vector3 point, float margin = 1f, bool both = false)
        => Reaches(limb, point, margin, both) && !(limb.Foot && FarSideFor(limb, target, spot, point));

    /// <summary> How far from where the mouse points on somebody a limb is put at the most for what it does not reach, in metres; and how much of its reach it uses for that, so a breath
    /// does not take the place out of it again: a hand's as a share, a sole's as how near it has to come, in metres. </summary>
    internal const float SkinNearerMost = 0.35f;
    private const float NearerHand = 0.97f, NearerSole = 0.012f;

    /// <summary> The point of somebody's skin nearest to one a limb does not get to where it does: who points too far along a thigh gets the foot as far along it as it goes. False where
    /// there is none near enough. The limb and the skin by turns say what is nearest to the other's. </summary>
    internal static bool SkinNearer(HandState limb, Member target, SkinMap map, ref int node, ref Vector2 on)
    {
        if (map.At(node, on) is not { } wanted)
            return false;

        const int Turns = 6, Others = 5;
        var at = wanted.At;
        for (var i = 0; i < Turns; i++)
        {
            if ((limb.Foot ? FootNearest(limb, at) : null) is not { } near)
            {
                var root = limb.ShoulderPlain;
                var far = Vector3.Distance(root, at);
                near = far > 1e-4f ? root + (at - root) * MathF.Min(limb.ReachWorld * NearerHand * 0.98f / far, 1f) : at;
            }

            if (!map.NearestTo(near, out var n, out var there) || map.At(n, there) is not { } skin || Vector3.Distance(skin.At, wanted.At) > SkinNearerMost)
                break;
            if (Gets(n, skin.At))
            {
                (node, on) = (n, there);
                return true;
            }

            if (Vector3.Distance(skin.At, at) < 0.003f)
                break;
            at = skin.At;
        }

        // The middles of the places round it, the nearest first.
        Span<int> tried = stackalloc int[Others];
        for (var i = 0; i < Others; i++)
        {
            var (best, off) = (-1, SkinNearerMost);
            for (var n = 0; n < map.Count; n++)
            {
                var away = Vector3.Distance(map.Nodes[n].At, wanted.At);
                if (!map.Nodes[n].Spot.IsShaft && away < off && !tried[..i].Contains(n))
                    (best, off) = (n, away);
            }

            if (best < 0)
                return false;
            if (Gets(tried[i] = best, map.Nodes[best].At))
            {
                (node, on) = (best, Vector2.Zero);
                return true;
            }
        }

        return false;

        bool Gets(int n, Vector3 point)
            => limb.Foot ? FootShort(limb, point) <= NearerSole && SkinGets(limb, target, map.Nodes[n].Spot, point)
                : SkinGets(limb, target, map.Nodes[n].Spot, point, NearerHand) && !FarSideOf(map.Nodes[n].Spot, limb);
    }

    /// <summary> Keeps a foot's leg clear of the other leg: where that was shown in this step or the last when it is in an act (a step of -1 for as it is now), else as it is now. </summary>
    private static void SeeOtherLeg(HandState foot, PoseEditor editor, long step)
    {
        if (OtherFoot(foot) is not { HasLeg: true } other)
        {
            foot.Leg.HasOther = false;
            return;
        }

        Span<Vector3> at = stackalloc Vector3[5];
        if (step >= 0 && other.Act != null && other.LegStep >= step - 1 && other.LegShown.IsFinite)
        {
            LegSolve.Points(other.Leg, other.LegShown, at);
        }
        else
        {
            // Between steps the bones cannot be read: the other leg stays as it was read last.
            if (!editor.TryGet(other.Upper, out var hip) || !editor.TryGet(other.Lower, out var knee) || !editor.TryGet(other.End, out var ankle))
                return;
            var mid = other.Mid.Valid && editor.TryGet(other.Mid, out var middle) ? middle.Pos : knee.Pos;
            var turned = Quaternion.Normalize(ankle.Rot * Quaternion.Conjugate(other.RestEnd.Rot));
            (at[0], at[1], at[2], at[3], at[4]) = (hip.Pos, knee.Pos, mid, ankle.Pos, ankle.Pos + Vector3.Transform(other.Leg.InFoot, turned));
        }

        LegSolve.SetOther(ref foot.Leg, at);
    }

    /// <summary> How thick somebody's trunk, head, thighs and shins are to a leg that goes round them, in metres on a usual body, from their middle to their skin. </summary>
    private const float BodyTrunk = 0.11f, BodyHead = 0.09f, BodyThigh = 0.07f, BodyShin = 0.045f;

    /// <summary> Lets a foot's leg go round its own trunk, and whoever it is on or who is beside its body while it is on a thing: knee and shin swing out of them as far as the sole's place
    /// leaves them. </summary>
    private static void SeeBodies(HandState foot, PoseEditor editor)
    {
        foot.Leg.Bodies = 0;
        var perMetre = 1f / MathF.Max(editor.WorldPerModel, 1e-4f);
        Span<(Vector3 A, Vector3 B, float Radius)> pieces = stackalloc (Vector3, Vector3, float)[LegSolve.BodyMost];
        var count = 0;
        if (foot.Act == null)
            return;
        if (ThingPick.Trunk(foot.Owner, out var low, out var top, out _, out var size))
            pieces[count++] = (editor.ToModel(low), editor.ToModel(top), BodyTrunk * size * perMetre);

        if ((foot.Act is { World: null } act ? act.Target : foot.Owner.Beside) is { } them && !ReferenceEquals(them, foot.Owner) && ThingPick.Trunk(them, out low, out top, out var tip, out size))
        {
            pieces[count++] = (editor.ToModel(low), editor.ToModel(top), BodyTrunk * size * perMetre);
            pieces[count++] = (editor.ToModel(top), editor.ToModel(tip), BodyHead * size * perMetre);
            Span<Vector3> at = stackalloc Vector3[5];
            foreach (var leg in them.Feet)
            {
                if (!leg.HasLeg || count > LegSolve.BodyMost - 2)
                    continue;

                LegSolve.Points(leg.Leg, leg.Act != null && leg.LegStep >= 0 && leg.LegShown.IsFinite ? leg.LegShown : leg.Leg.Was, at);
                var space = leg.Owner.Editor?.Space ?? leg.LegSpace;
                var (hip, knee, ankle) = (editor.ToModel(space.ToWorld(at[0])), editor.ToModel(space.ToWorld(at[1])), editor.ToModel(space.ToWorld(at[3])));
                pieces[count++] = (hip, knee, BodyThigh * size * perMetre);
                pieces[count++] = (knee, ankle, BodyShin * size * perMetre);
            }
        }

        LegSolve.SetBodies(ref foot.Leg, pieces[..count]);
    }

    /// <summary> Where a limb gets to that is to go to a point, from how it is now: a sole as its leg bends, a hand as far as its arm. For a place that moves out of its reach for a moment,
    /// asked every frame, so from where the leg is and not from all sides. </summary>
    private static Vector3 GetsNow(HandState limb, PoseEditor editor, Vector3 point)
    {
        if (!limb.Foot)
        {
            var from = point - limb.ShoulderWorld;
            var (far, most) = (from.Length(), limb.ReachWorld * 0.985f);
            return far > most && far > 1e-4f ? limb.ShoulderWorld + from * (most / far) : point;
        }

        if (!limb.HasLeg)
            return point;
        var leg = limb.Leg;
        leg.Bodies = 0;
        var solved = LegSolve.Solve(leg, new LegGoal { SoleAt = editor.ToModel(point) }, limb.LegStep >= 0 && limb.LegSolved.IsFinite ? limb.LegSolved : leg.Was, 8);
        Span<Vector3> at = stackalloc Vector3[5];
        LegSolve.Points(leg, solved.Angles, at);
        var gets = editor.ToWorld(at[4]);
        return float.IsFinite(gets.X + gets.Y + gets.Z) ? gets : point;
    }

    /// <summary> How far a limb that is held somewhere slides along what it is on at the most while its place is out of its reach, in metres; how soon, in seconds; and how far off it may stay
    /// without. A body that moves with an animation carries a place off and back again: a sole slides after it as far as the leg lets it, and does not hang in the air before it. </summary>
    private const float YieldMost = 0.15f, YieldSettle = 0.09f, YieldFrom = 0.008f;

    /// <summary> How long it counts for a foot that its leg gets to its place another way than it stands, or that it does not, before that is asked again, in seconds: it takes all ways a leg can stand. </summary>
    private const float YieldAsks = 0.25f;

    /// <summary> True for a foot whose place is within its leg's reach, though not from how it stands now: it is not to slide then, but to find that other way (see WriteLeg, which looks for one
    /// only as long as the sole is seen to be off its place). </summary>
    private static bool StandsElse(HandState limb, Vector3 at, float off, float dt)
    {
        limb.YieldAsk = MathF.Max(limb.YieldAsk - MathF.Max(dt, 0f), 0f);
        // The last centimetre may be slid: with the sole flat on it a leg at its end stays a little before a wall, and touching it a little lower looks better than hanging there.
        if (!limb.Foot || off <= LegLookAgain)
            return false;

        if (limb.YieldAsk <= 0f || Vector3.DistanceSquared(at, limb.YieldAt) > 4f * ReachSame * ReachSame)
        {
            // Only where that other way is so much nearer that the leg is sure to take it (LegSwingWorth): else it would hang off its place and neither slide nor change.
            var by = FootShort(limb, at);
            (limb.YieldGets, limb.YieldAt, limb.YieldAsk) = (by <= FootSlack && off - by > LegSwingWorth * MathF.Max(limb.Owner.Editor?.WorldPerModel ?? 1f, 1e-3f), at, YieldAsks);
        }

        return limb.YieldGets;
    }

    /// <summary> Where on the skin a limb is held for now: where it was asked to be, or as near that as it gets (see <see cref="YieldMost"/>). </summary>
    private static void YieldOnSkin(HandState limb, ActRun act, PoseEditor editor, SkinMap map, int node, Vector3 shift, float dt)
    {
        var on = act.On;
        for (var i = 0; i < 3 && map.At(node, on) is { } skin; i++)
        {
            var at = skin.At + shift;
            var gets = GetsNow(limb, editor, at);
            var off = Vector3.Distance(gets, at);
            if (off < YieldFrom || (i == 0 && StandsElse(limb, at, off, dt)))
                break;
            on = map.Toward(node, on, gets - shift);
        }

        var wanted = on - act.On;
        if (wanted.Length() is var far && !(far <= YieldMost))
            wanted = float.IsFinite(far) ? wanted * (YieldMost / far) : Vector2.Zero;
        act.Yield += (wanted - act.Yield) * (1f - MathF.Exp(-MathF.Max(dt, 0f) / YieldSettle));
    }

    /// <summary> The same on a thing, along its surface and only where that goes on. </summary>
    private void YieldOnThing(HandState limb, ActRun act, PoseEditor editor, float dt)
    {
        var wanted = Vector3.Zero;
        for (var i = 0; i < 3; i++)
        {
            var at = act.ShownAt + wanted;
            var gets = GetsNow(limb, editor, at) - at;
            if (i == 0 && StandsElse(limb, at, gets.Length(), dt))
                break;
            gets -= act.ShownOut * Vector3.Dot(gets, act.ShownOut);
            if (gets.Length() < YieldFrom)
                break;
            wanted += gets;
        }

        if (wanted.Length() is var far && !(far <= YieldMost))
            wanted = float.IsFinite(far) ? wanted * (YieldMost / far) : Vector3.Zero;
        if (wanted != Vector3.Zero && SurfaceRay is { } ray && WorldProbe.FindNear(ray, act.ShownAt + wanted, act.ShownOut, out _) != null)
            wanted = Vector3.Zero;
        act.YieldWorld += (wanted - act.YieldWorld) * (1f - MathF.Exp(-MathF.Max(dt, 0f) / YieldSettle));
    }

    /// <summary> Where the other leg will be with the hips gone on by so much, in this leg's own space with its hip where it is: its foot stays where it stands or is put, the knee out as it is.
    /// False where that cannot be told. </summary>
    private static bool LegBeside(HandState other, in StanceLeg stands, Vector3 gone, Span<Vector3> at)
    {
        if (!other.HasLeg)
            return false;

        var leg = other.Leg;
        LegSolve.Points(leg, other.Act != null && other.LegStep >= 0 && other.LegShown.IsFinite ? other.LegShown : leg.Was, at);
        var ankle = stands.Ankle - gone;
        if (!LegSolve.Pose(leg.Hip, ankle, at[1] - at[0], leg.Thigh, leg.Piece, leg.Shin, out var thigh, out var piece, out var shin, out _))
            return false;

        at[1] = leg.Hip + thigh * leg.Thigh;
        at[2] = at[1] + piece * leg.Piece;
        at[3] = at[2] + shin * leg.Shin;
        at[4] = stands.Sole - gone;
        return true;
    }

    /// <summary> True for a point past the other foot as this one sees it from its own side: a foot put there crosses the other leg. </summary>
    internal static bool PastOtherFoot(HandState foot, Vector3 point)
        => foot.HasLeg && OtherFoot(foot) is { } other
           && Vector3.Dot(point - other.ShownGripWorld, foot.LegSpace.ToWorld(foot.Leg.Hip + foot.Leg.Outward) - foot.LegSpace.ToWorld(foot.Leg.Hip)) < 0f;

    /// <summary> True when a foot's sole gets near enough a point (see <see cref="FootShort"/>), with <paramref name="margin"/> over 1 giving a foot already there more room. </summary>
    private static bool FootGets(HandState foot, Vector3 point, float margin)
        => FootShort(foot, point) <= FootSlack + MathF.Max(0f, margin - 1f) * foot.ReachWorld * 0.5f;

    /// <summary> Bends a leg so the middle of its sole lands on a target, the sole facing <paramref name="soleTarget"/>, as far as its hip, knee and ankle go and no piece turning faster than a leg does; all in the body's model space. </summary>
    private static float WriteLeg(HandState foot, Vector3 soleAt, Vector3 soleTarget, Vector3 toesTarget, bool facing, float weight, long step, float dt, bool toesAsAsked = false)
    {
        var editor = foot.Owner.Editor!;
        foot.AppliedTurn = Quaternion.Identity;
        if (!foot.HasLeg || !float.IsFinite(soleAt.X + soleAt.Y + soleAt.Z))
            return 0f;

        SeeOtherLeg(foot, editor, step);
        SeeBodies(foot, editor);
        var leg = foot.Leg;
        weight = Math.Clamp(weight, 0f, 1f);
        var faces = facing && foot.HasPalm && soleTarget.LengthSquared() > 1e-8f;
        var goal = new LegGoal { SoleAt = soleAt, Facing = faces ? 1f : 0f };
        var going = foot.LegStep == step - 1;
        if (faces)
        {
            goal.Sole = Vector3.Normalize(soleTarget);
            if (toesTarget.LengthSquared() > 1e-8f)
            {
                var asked = Vector3.Normalize(toesTarget);
                var agrees = Vector3.Dot(asked, foot.ArmStep == step - 1 && foot.LieFingers != Vector3.Zero ? foot.LieFingers : foot.FingersModel);
                if (toesAsAsked)
                    foot.ToeSign = 1;
                else if (foot.ToeSign == 0 || agrees * foot.ToeSign < -0.35f)
                {
                    var (one, other) = (goal, goal);
                    (one.Toes, other.Toes) = (asked, -asked);
                    var from = going ? foot.LegSolved : leg.Was;
                    var (costOne, costOther) = (LegSolve.Solve(leg, one, from, 10).Cost, LegSolve.Solve(leg, other, from, 10).Cost);
                    foot.ToeSign = foot.ToeSign switch
                    {
                        1 => costOther < costOne * 0.8f ? -1 : 1,
                        -1 => costOne < costOther * 0.8f ? 1 : -1,
                        _ => costOne <= costOther ? 1 : -1,
                    };
                }

                goal.Toes = asked * foot.ToeSign;
            }
        }

        var solved = LegSolve.Solve(leg, goal, going ? foot.LegSolved : leg.Was, going ? 6 : 12);
        foot.LegStays = going ? foot.LegStays + MathF.Max(dt, 0f) : LegStaysLeast;
        if (solved.Short > LegLookAgain && foot.LegStays >= LegStaysLeast)
        {
            // Another way to stand has to be a good deal better, and then it stays for a while: just out of reach two ways take turns at being the nearer, and the knee would swing to and fro.
            // And the further the leg has to swing for it the more it has to gain: nobody throws a leg over for a few centimetres.
            var other = LegSolve.Nearest(leg, goal);
            var gains = going ? Math.Clamp(LegSwingGains * LegSolve.Turned(leg, foot.LegShown, other.Angles), 0.01f, LegSwingWorth) : 0.01f;
            if (other.Short < MathF.Min(solved.Short - gains, going ? 0.6f * solved.Short : float.MaxValue))
                (solved, foot.LegStays) = (other, going ? 0f : foot.LegStays);
        }

        var blend = DeformMath.SmoothStep(0f, LegBlend, weight);
        var wanted = LegAngles.Mix(leg.Was, solved.Angles, blend, faces ? weight : 0f);
        var was = going ? foot.LegShown : leg.Was;
        var most = LegSolve.TopSpeed * MathF.Max(dt, 0f);

        // The other leg may be between where this one is and where it goes: round it then. With no way round, or where it goes into the other leg itself, no further into it than it was;
        // but not for good: after a while it goes through rather than hang there.
        if (!going)
            (foot.LegWay, foot.LegHeld) = (default, 0f);
        var deeper = MathF.Max(LegSolve.Into(leg, was), LegInto);
        var next = LegSolve.WayRound(leg, was, wanted, deeper, ref foot.LegWay, search: foot.LegHeld <= 0f || step % 6 == (foot.IsRight ? 0 : 3), out var blocked);
        foot.LegHeld = blocked ? foot.LegHeld + MathF.Max(dt, 0f) : 0f;
        var shown = LegSolve.Toward(leg, was, next, most, fromAnimation: !going);
        if (leg.HasOther && foot.LegHeld < LegHeldMost && LegSolve.Into(leg, shown) > deeper)
            shown = LegSolve.Toward(leg, was, LegSolve.OutOfOther(leg, shown), most, fromAnimation: !going);
        if (!shown.IsFinite)
            return 0f;

        LegSolve.Turns(leg, shown, out var turnThigh, out var turnPiece, out var turnShin, out var footTurn);
        LegSolve.Ways(leg, shown, out var thighWay, out var pieceWay, out var shinWay, out _);
        var (hip, knee, ankle) = (foot.RestUpper.Pos, foot.RestLower.Pos, foot.RestEnd.Pos);
        var jointed = foot.Mid.Valid;
        var mid = jointed ? foot.RestMid.Pos : knee;
        var kneeNow = hip + thighWay * leg.Thigh;
        var midNow = jointed ? kneeNow + pieceWay * leg.Piece : kneeNow;
        var ankleNow = midNow + shinWay * leg.Shin;
        if (!float.IsFinite(ankleNow.X + ankleNow.Y + ankleNow.Z + footTurn.X + footTurn.Y + footTurn.Z + footTurn.W))
            return 0f;

        (foot.LegSolved, foot.LegShown, foot.LegStep) = (solved.Angles, shown, step);
        editor.MoveSubtree(foot.Upper, hip, hip, turnThigh, includeSelf: false, exclude: foot.Lower);
        editor.Set(foot.Upper, new Xform(hip, Quaternion.Normalize(turnThigh * foot.RestUpper.Rot), foot.RestUpper.Scale));

        editor.MoveSubtree(foot.Lower, knee, kneeNow, turnPiece, includeSelf: false, exclude: jointed ? foot.Mid : foot.End);
        editor.Set(foot.Lower, new Xform(kneeNow, Quaternion.Normalize(turnPiece * foot.RestLower.Rot), foot.RestLower.Scale));

        if (jointed)
        {
            editor.MoveSubtree(foot.Mid, mid, midNow, turnShin, includeSelf: false, exclude: foot.End);
            editor.Set(foot.Mid, new Xform(midNow, Quaternion.Normalize(turnShin * foot.RestMid.Rot), foot.RestMid.Scale));
        }

        editor.MoveSubtree(foot.End, ankle, ankleNow, footTurn, includeSelf: false, exclude: BoneRef.None);
        var turned = Quaternion.Normalize(footTurn * foot.RestEnd.Rot);
        editor.Set(foot.End, new Xform(ankleNow, turned, foot.RestEnd.Scale));

        var soleNow = ankleNow + Vector3.Transform(leg.InFoot, footTurn);
        foot.ShownGripWorld = foot.ShownGripBaseWorld = editor.ToWorld(soleNow);
        foot.ShownWristRot = Quaternion.Normalize(editor.RootRotation * turned);
        (foot.LiePalm, foot.LieFingers) = (Vector3.Transform(foot.PalmModel, footTurn), Vector3.Transform(foot.FingersModel, footTurn));
        foot.AppliedTurn = footTurn;
        foot.ArmStep = step;

        CurlToes(foot, editor, foot.LieFingers, foot.LiePalm, weight);
        return Vector3.Distance(soleNow, soleAt);
    }

    /// <summary> Bends a foot's leg toward a sole at a point in the world, facing <paramref name="sole"/> (zero for as the leg carries it), as an act in this step would; for checks. </summary>
    internal float FootTo(HandState foot, Vector3 at, Vector3 sole, Vector3 toes, float dt)
    {
        if (foot.Owner.Editor is not { } editor || !foot.Found)
            return float.MaxValue;
        var model = (Vector3 way) => way == Vector3.Zero ? Vector3.Zero : editor.DirectionToModel(way);
        return WriteLeg(foot, editor.ToModel(at), model(sole), model(toes), sole != Vector3.Zero, 1f, stepCount, dt) * editor.WorldPerModel;
    }

    /// <summary> The way across a shaft a foot's toes point: of the two, the one nearer up and to the front of its own body, as toes go when a sole is held against something. </summary>
    private static Vector3 ToesOnShaft(HandState foot, Vector3 across, PoseEditor editor)
        => foot.HasLeg && Vector3.Dot(across, editor.DirectionToWorld(foot.Leg.Up + foot.Leg.Front)) < 0f ? -across : across;

    /// <summary> Curls a foot's toes toward its sole, as far as <see cref="HandState.ToeCurl"/> says. </summary>
    private static void CurlToes(HandState foot, PoseEditor editor, Vector3 toes, Vector3 sole, float weight)
    {
        var curl = Math.Clamp(foot.ToeCurl, 0f, 1f) * weight;
        var axis = Vector3.Cross(toes, sole);
        if (curl < 1e-3f || foot.ToeCount == 0 || axis.LengthSquared() < 1e-8f)
            return;

        axis = Vector3.Normalize(axis);
        for (var i = 0; i < foot.ToeCount; i++)
        {
            if (!editor.TryGet(foot.Toes[i], out var bone))
                continue;

            var turn = Quaternion.CreateFromAxisAngle(axis, (i % 2 == 0 ? ToeCurlFirst : ToeCurlSecond) * curl * DeformMath.RadiansPerDegree);
            editor.MoveSubtree(foot.Toes[i], bone.Pos, bone.Pos, turn, includeSelf: false, exclude: BoneRef.None);
            editor.Set(foot.Toes[i], new Xform(bone.Pos, Quaternion.Normalize(turn * bone.Rot), bone.Scale));
        }
    }

    /// <summary> How wide a foot is where it lies on something, in metres. </summary>
    internal static float FootWidth(HandState foot) => MathF.Max(foot.PalmLength, 0.05f) * FootWidthShare;

    /// <summary> The other foot of the same body, when it could be read this frame. </summary>
    private static HandState? OtherFoot(HandState foot)
    {
        foreach (var other in foot.Owner.Feet)
        {
            if (!ReferenceEquals(other, foot) && other.Found && other.IsRight != foot.IsRight)
                return other;
        }

        return null;
    }

    /// <summary> How far the soles of two feet on one shaft lean toward their own body from lying straight across from each other. </summary>
    private const float SolesToward = 0.35f;

    /// <summary> Which side of a shaft a sole goes on, in the world, at a right angle to it: the side toward its own hip; with both feet on it, one on either side. </summary>
    internal static Vector3 SoleSide(HandState foot, ActRun act, in ShaftPoint here, Vector3 up)
    {
        var toward = UnitOr(OffLine(foot.ShoulderPlain - here.At, here.Way), up);
        if (act.ShaftMate == null || OtherFoot(foot) is not { } other)
            return toward;

        var between = (foot.ShoulderPlain + other.ShoulderPlain) * 0.5f;
        var middle = UnitOr(OffLine(between - here.At, here.Way), toward);
        var beside = Vector3.Cross(here.Way, middle);
        var mine = Vector3.Dot(foot.ShoulderPlain - other.ShoulderPlain, beside) >= 0f ? beside : -beside;
        return UnitOr(mine + middle * SolesToward, toward);
    }
}
