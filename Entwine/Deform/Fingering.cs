using System;
using System.Numerics;

namespace Entwine.Deform;

internal sealed partial class ActRun
{
    /// <summary> How far from rubbing in front (0) to two fingers all the way in (1) a hand held between the legs is, eased. </summary>
    public float FingerIn, FingerInVelocity;

    /// <summary> How long its fingers have played there, in seconds: what their own small moves go by; and how fast the two curl in it just now, as metres a second at their tips. </summary>
    public float FingerClock, FingerCurls;

    /// <summary> How steep its arm comes down to there, in degrees against the line from the clitoris to the vagina, eased; below zero until it is known. </summary>
    public float FingerSteep = -1f, FingerSteepVelocity;

    /// <summary> How far the hand is turned on the body so its fingers point the way its arm comes, in radians, eased; not a number until it is known. </summary>
    public float FingerSlant = float.NaN, FingerSlantVelocity;

    /// <summary> Its fingers played there on the last step. </summary>
    public bool Fingering;

    /// <summary> How far the two fingertips are from where they are meant to be, how far in they are and how fast they move over the body, in metres and metres a second. </summary>
    public float FingerMiss, FingerDepth, FingerSpeed;

    /// <summary> How far above the clitoris the hold is asked for, in metres up the body: below zero is lower down. </summary>
    public float FingerHeld;

    /// <summary> Where the two fingertips were last, in the other body's model space, and whether that is known. </summary>
    public Vector3 FingerTipModel;
    public bool FingerTipSet;

    /// <summary> How far the hand is moved on so its fingertips get where they are meant to be, in the other body's model space. </summary>
    public Vector3 FingerFix;

    /// <summary> For the log: it was said that the fingers play, that they are in, and for how long they have not got there. </summary>
    public bool FingerSaid, FingerInSaid, FingerShortSaid;
    public float FingerShortFor;
}

internal sealed partial class HandState
{
    /// <summary> How far the middle and ring finger are curled past the others, 0 to 1 of <see cref="HandShape.TwoIn"/>: as shown, as asked, and the step it was asked in. </summary>
    public float TwoIn, TwoInAsked;
    public long TwoInStep = -10;
}

internal sealed partial class Member
{
    /// <summary> The hand whose fingers play at this body's vagina, and the step it last did: one hand at a time. </summary>
    public HandState? FingeredBy;
    public long FingeredStep = -10;
}

internal sealed partial class EnterState
{
    /// <summary> Fingers in it: how far, in metres; that as a share of how far they go; how much it counts, 0 to 1; half as wide as they are together, in metres; how fast they go in and out; where their hand is, in the socket's own body's model space; and the step that was said in. </summary>
    public float FingerDepth, FingerFull, FingerStrength, FingerHalf, FingerMotion;
    public Vector3 FingerBaseModel;
    public long FingerStep = -10;

    /// <summary> Fingers are what is in it this frame, and no plug is. </summary>
    public bool Fingers;
}

/// <summary> Where a hand whose fingers play between the legs goes this frame, in the world: the palm's middle, the way the palm faces, the way the fingers point, and where the two fingertips are meant to be. </summary>
internal readonly record struct FingerPlay(Vector3 Grip, Vector3 PalmFaces, Vector3 Fingers, Vector3 Tip, float Most, float Closed);

internal sealed partial class LinkEngine
{
    private const string ClitBone = "iv_kuritto";

    /// <summary> How far in front of the vagina the clitoris is taken to be on a body without a bone for it, in metres at usual size. </summary>
    private const float ClitAhead = 0.033f;

    /// <summary> From how far above the clitoris the hold is asked for, the fingertips rub it; this far further down, both fingers are all the way in. In metres up the body. </summary>
    private const float FingerRubFrom = 0.005f, FingerInSpan = 0.045f;

    /// <summary> How much of the middle finger's length goes in at the most. </summary>
    private const float FingerInMost = 0.7f;

    /// <summary> How steep the hand lies against the line from the clitoris to the vagina, in degrees: as steep as its arm comes, a little steeper while it rubs, and within these while rubbing and with the fingers in. </summary>
    private const float FingerLieRubMore = 10f, FingerLieRubLeast = 35f, FingerLieRubMost = 75f, FingerLieInLeast = 25f, FingerLieInMost = 65f;

    /// <summary> How steep the arm has to come down to there for the hand to lie on top with its fingers down, in degrees: from in front and below it cannot, nor from behind. A hand that plays keeps on a little past either. </summary>
    private const float FingerArmLeast = 30f, FingerArmMost = 115f, FingerArmKeeps = 6f;

    /// <summary> How far the hand turns on the body at the most for its fingers to point the way its arm comes, in degrees: a wrist does not bend far sideways. </summary>
    private const float FingerSlantMost = 50f;

    /// <summary> Which way the ends of the two fingers point when they are in, in degrees from that line on round toward the way in. </summary>
    private const float FingerEnds = 95f;

    /// <summary> How much more or less than <see cref="HandShape.TwoIn"/> the two fingers curl so their ends point that way, at the most. </summary>
    private const float TwoInLeast = 0.6f, TwoInMost = 1.3f;

    /// <summary> How far the four fingers close on the body there, as a share of <see cref="HandShape.BodyGrip"/>: while rubbing, and with two fingers in, when they close as far as the hand lies steep, within these. </summary>
    private const float FingerGripRub = 0.3f, FingerGripInLeast = 0.25f, FingerGripInMost = 0.8f;

    /// <summary> The fingers' own moves once they are in (see <see cref="FingerFlow"/>): how much more and less the two curl, as a share; how much of their depth the hand
    /// draws back by with it; how far it rocks, in degrees; and how much further off the skin the rubbing tips lift as they press less, as a share of a pad. </summary>
    private const float FingerCurlBy = 0.1f, InPulse = 0.08f, FingerRock = 1.5f, RubLift = 0.25f;

    /// <summary> How fast the two fingers curl in and straighten, in shares a second. </summary>
    private const float TwoInRate = 6f;

    /// <summary> How near where they are meant to be the fingertips have to get for the body to feel them, and how far beside the way in they may be and still count as in, in metres; fingers that are in, that many times as far. </summary>
    private const float FingerReach = 0.02f, FingerAside = 0.02f, FingerAsideKeeps = 2f;

    /// <summary> How far the hand is moved on at the most to bring its fingertips where they are meant to be, in metres, and how quickly, a second. </summary>
    private const float FingerFixMost = 0.03f, FingerFixRate = 5f;

    /// <summary> A plug this near the vagina has it for itself, in metres from its tip to the entrance. </summary>
    private const float FingerPlugGap = 0.06f;

    /// <summary> How thick two fingers count as against a plug of usual size, and how much of what a plug in it would be felt as. </summary>
    private const float FingerGirth = 0.6f, FingerFelt = 0.9f;

    /// <summary> True when a body shows a penis, as far as that is known: its penis part is on and found, and its models were not measured to show none. </summary>
    internal static bool PenisShown(Member member)
        => PenisOf(member, out _) is { } plug && !(plug.Setup.Template == PartTemplates.Plug && member.Surface is { ShaftHidden: true });

    /// <summary> The vagina a hand held between the legs plays at with two fingers, or null: on a body for adults that shows no penis, with no plug in or at it, for one hand at a time. </summary>
    private SocketState? FingersFor(HandState hand, ActRun act)
    {
        var target = act.Target;
        if (act.Kind != ActKind.Hold || act.Phase != ActPhase.Held || act.Spot.Setup.Template != PartTemplates.Crotch || !hand.HasPalm || hand.Foot
            || !AdultBetween(hand.Owner, target) || target.Editor == null || PenisShown(target))
            return null;

        SocketState? socket = null;
        foreach (var candidate in target.Sockets)
        {
            if (candidate.Setup.Template == PartTemplates.Vagina && candidate.Setup.Enabled && candidate.Found)
            {
                socket = candidate;
                break;
            }
        }

        if (socket == null || (socket.Enter.Plug != null && (socket.Enter.Depth > 0f || socket.Enter.Gap < FingerPlugGap)))
            return null;

        return target.FingeredBy is { } other && !ReferenceEquals(other, hand) && target.FingeredStep >= stepCount - 1 ? null : socket;
    }

    /// <summary> How far the two fingers are curled in once the fingers are posed this frame. </summary>
    private float TwoInNext(HandState hand, float dt)
    {
        var from = hand.FingerStep < stepCount - 1 ? 0f : hand.TwoIn;
        var want = hand.TwoInStep == stepCount ? Math.Clamp(hand.TwoInAsked, 0f, TwoInMost) : 0f;
        var pace = TwoInRate * MathF.Max(dt, 0f);
        return from + Math.Clamp(want - from, -pace, pace);
    }

    /// <summary> Where the clitoris and the vagina of a body are, and which way is in and which is back along the line between them, in the world. </summary>
    private static bool FingerFrame(SocketState socket, PoseEditor theirs, out Vector3 clit, out Vector3 open, out Vector3 into, out Vector3 back)
    {
        open = socket.WorldPos;
        var frame = BodyFrame.Of(theirs);
        into = socket.HasIntoBody ? socket.WorldIntoBody : theirs.DirectionToWorld(frame.Up);
        into = into.LengthSquared() > 1e-8f ? Vector3.Normalize(into) : Vector3.UnitY;
        var front = theirs.DirectionToWorld(frame.Front);

        var bone = theirs.Find(ClitBone);
        clit = bone.Valid && theirs.TryGet(bone, out var found) ? theirs.ToWorld(found.Pos) : open + front * (ClitAhead * theirs.WorldPerModel);

        back = open - clit;
        back -= into * Vector3.Dot(back, into);
        if (back.LengthSquared() < 1e-8f)
            back = -(front - into * Vector3.Dot(front, into));
        if (back.LengthSquared() < 1e-8f)
            return false;

        back = Vector3.Normalize(back);
        return float.IsFinite(clit.X + clit.Y + clit.Z + open.X + open.Y + open.Z);
    }

    /// <summary> Where a finger's tip is from where its first joint is, bent as it will be posed, in its own body's model space. </summary>
    private static Vector3 FingerBent(in FingerRest one, float grip, float two)
    {
        var extra = one.Joints >= 3 ? HandShape.TwoIn : HandShape.TwoInShort;
        var shape = HandShape.BodyGrip;
        var (angle, tip) = (0f, Vector3.Zero);
        for (var k = 0; k < one.Joints; k++)
        {
            angle += (shape[Math.Min(k, shape.Length - 1)] * grip * one.Takes + extra[Math.Min(k, extra.Length - 1)] * two) * DeformMath.RadiansPerDegree;
            tip += Vector3.Transform(one.Parts[k], Quaternion.CreateFromAxisAngle(one.Hinge, angle));
        }

        return tip;
    }

    /// <summary> Where a hand held between the legs goes for its fingers to play there: the fingertips on the clitoris where the hold is asked for high up, sliding back to the vagina and in as it is asked for lower down. </summary>
    private bool PlaceFingers(HandState hand, ActRun act, SocketState socket, Vector3 asked, PoseEditor editor, PoseEditor theirs, float dt, out FingerPlay play)
    {
        play = default;
        if (!RestOf(hand, editor, out var rest) || !editor.TryGet(hand.End, out var wrist) || !FingerFrame(socket, theirs, out var clit, out var open, out var into, out var back))
            return false;

        ref readonly var middle = ref rest[HandState.Middle];
        ref readonly var ring = ref rest[HandState.Ring];
        if (middle.Joints == 0)
            return false;

        var metres = editor.WorldPerModel;
        var length = 0f;
        for (var k = 0; k < middle.Joints; k++)
            length += middle.Parts[k].Length() * metres;
        var most = length * FingerInMost;
        if (!(most > 1e-4f))
            return false;

        var comes = clit - hand.ShoulderWorld;
        var arm = MathF.Atan2(-Vector3.Dot(comes, into), Vector3.Dot(comes, back)) / DeformMath.RadiansPerDegree;
        if (arm < -90f)
            arm += 360f;
        var keeps = act.Fingering ? FingerArmKeeps : 0f;
        if (!(arm >= FingerArmLeast - keeps && arm <= FingerArmMost + keeps))
        {
            (act.Fingering, act.FingerSteep, act.FingerSteepVelocity, act.FingerFix) = (false, -1f, 0f, Vector3.Zero);
            (act.FingerSlant, act.FingerSlantVelocity) = (float.NaN, 0f);
            return false;
        }

        act.Fingering = true;
        (act.Target.FingeredBy, act.Target.FingeredStep) = (hand, stepCount);
        act.FingerHeld = Vector3.Dot(asked - clit, into);
        var wantIn = Math.Clamp((FingerRubFrom - act.FingerHeld) / FingerInSpan, 0f, 1f);
        act.FingerIn = Math.Clamp(DeformMath.Ease(act.FingerIn, wantIn, ref act.FingerInVelocity, dt, 0.06f), 0f, 1f);
        act.FingerClock += MathF.Max(dt, 0f);
        var u = act.FingerIn;
        act.FingerSteep = act.FingerSteep < 0f || !float.IsFinite(act.FingerSteep) ? Math.Clamp(arm, 0f, 180f) : DeformMath.Ease(act.FingerSteep, Math.Clamp(arm, 0f, 180f), ref act.FingerSteepVelocity, dt, 0.3f);
        var steepRub = Math.Clamp(act.FingerSteep + FingerLieRubMore, FingerLieRubLeast, FingerLieRubMost);
        var steepIn = Math.Clamp(act.FingerSteep, FingerLieInLeast, FingerLieInMost);
        var move = FingerFlow.At(act.FingerClock, act.Serial, StrokeFlow.SlowerBy(act.Feel));
        var deep = Math.Clamp((u - 0.5f) / 0.5f, 0f, 1f);
        var deepOn = DeformMath.SmoothStep(0f, 0.3f, deep);

        var two = DeformMath.SmoothStep(0.3f, 0.8f, u);
        var (closes, curls) = (0f, 0f);
        var extra = middle.Joints >= 3 ? HandShape.TwoIn : HandShape.TwoInShort;
        for (var k = 0; k < middle.Joints; k++)
        {
            closes += HandShape.BodyGrip[Math.Min(k, HandShape.BodyGrip.Length - 1)] * middle.Takes;
            curls += extra[Math.Min(k, extra.Length - 1)];
        }

        var gripIn = closes > 1f ? Math.Clamp(steepIn / closes, FingerGripInLeast, FingerGripInMost) : FingerGripInLeast;
        var more = curls > 1f ? Math.Clamp((steepIn + FingerEnds - closes * gripIn) / curls, TwoInLeast, TwoInMost) : 1f;
        var curling = 1f + FingerCurlBy * (2f * move.Curl - 1f) * deepOn;
        (hand.TwoInAsked, hand.TwoInStep) = (two * more * curling, stepCount);
        act.FingerCurls = move.CurlSpeed * FingerCurlBy * most * deepOn;
        var twoShown = TwoInNext(hand, dt);
        var gripAsked = FingerGripRub + (gripIn - FingerGripRub) * two;
        var grip = hand.FingerStep >= stepCount - 1 && hand.FingerProfile is { } was ? hand.FingerGrip * was[1] / HandShape.BodyGrip[1] : gripAsked;

        var pad = HandGrip.PadShare * hand.PalmLength;
        var side = Vector3.Cross(back, into);
        var rub = 1f - DeformMath.SmoothStep(0.15f, 0.4f, u);
        var slide = DeformMath.SmoothStep(0.25f, 0.55f, u);
        var depth = most * deep * (1f - InPulse * move.Draw * deepOn);
        var tip = Vector3.Lerp(clit - into * (pad * (1f + RubLift * (1f - move.Press) * rub)), open - into * (0.5f * pad), slide) + into * depth
                  + (back * move.Rub.X + side * move.Rub.Y) * rub;

        var steep = (steepRub + (steepIn - steepRub) * DeformMath.SmoothStep(0.3f, 0.9f, u) + FingerRock * move.Rock * deepOn) * DeformMath.RadiansPerDegree;
        var (sin, cos) = MathF.SinCos(steep);
        var fingers = back * cos - into * sin;
        var palm = back * sin + into * cos;
        var across = Vector3.Cross(palm, fingers);

        var slantMost = FingerSlantMost * DeformMath.RadiansPerDegree;
        var slant = Math.Clamp(MathF.Atan2(Vector3.Dot(comes, across), MathF.Max(Vector3.Dot(comes, fingers), 1e-4f)), -slantMost, slantMost);
        act.FingerSlant = float.IsFinite(act.FingerSlant) ? DeformMath.Ease(act.FingerSlant, slant, ref act.FingerSlantVelocity, dt, 0.3f) : slant;
        var (slantSin, slantCos) = MathF.SinCos(float.IsFinite(act.FingerSlant) ? act.FingerSlant : 0f);
        fingers = fingers * slantCos + across * slantSin;
        across = Vector3.Cross(palm, fingers);

        var handTurn = Quaternion.Normalize(wrist.Rot * Quaternion.Conjugate(hand.RestEnd.Rot));
        var palmNow = Vector3.Normalize(Vector3.Transform(hand.PalmModel, handTurn));
        var fingersNow = Vector3.Transform(hand.FingersModel, handTurn);
        fingersNow -= palmNow * Vector3.Dot(fingersNow, palmNow);
        if (fingersNow.LengthSquared() < 1e-8f)
            return false;

        fingersNow = Vector3.Normalize(fingersNow);
        var acrossNow = Vector3.Cross(palmNow, fingersNow);
        var gripNow = wrist.Pos + Vector3.Transform(hand.GripInHand, wrist.Rot);

        // The hand is put by the two fingers as they lie without their own curling, so that curling moves their tips inside and not the hand.
        var steady = twoShown / curling;
        var reach = middle.Base + FingerBent(middle, grip, steady) - gripNow;
        var curled = FingerBent(middle, grip, twoShown) - FingerBent(middle, grip, steady);
        if (ring.Joints > 0)
        {
            reach = 0.5f * (reach + ring.Base + FingerBent(ring, grip, steady) - gripNow);
            curled = 0.5f * (curled + FingerBent(ring, grip, twoShown) - FingerBent(ring, grip, steady));
        }

        Vector3 OnBody(Vector3 inHand) => (fingers * Vector3.Dot(inHand, fingersNow) + palm * Vector3.Dot(inHand, palmNow) + across * Vector3.Dot(inHand, acrossNow)) * metres;
        var at = tip - OnBody(reach) + theirs.DirectionToWorld(act.FingerFix) * theirs.WorldPerModel;
        if (!float.IsFinite(at.X + at.Y + at.Z))
            return false;

        play = new FingerPlay(at, palm, fingers, tip + OnBody(curled), most, gripAsked);
        return true;
    }

    /// <summary> Poses the fingers of a hand that plays between the legs: all four lightly on the body, the middle and ring finger curled in as far as asked. </summary>
    private void PoseFingerPlay(HandState hand, float closed, float dt)
    {
        if (hand.Owner.Editor is { } editor && RestOf(hand, editor, out var rest))
            PoseFingers(hand, editor, rest, closed, HandShape.BodyGrip, hand.Weight, dt);
    }

    /// <summary> Where the middle and ring finger's tips are as they are shown, halfway between the two, in the world, and half as wide as the two are together. </summary>
    private static bool FingerTips(HandState hand, PoseEditor editor, out Vector3 tip, out float half)
    {
        (tip, half) = (Vector3.Zero, 0f);
        if (!RestOf(hand, editor, out var rest))
            return false;

        var (count, first) = (0, Vector3.Zero);
        for (var finger = HandState.Middle; finger <= HandState.Ring; finger++)
        {
            ref readonly var one = ref rest[finger];
            if (one.Joints == 0 || !editor.TryGet(hand.Fingers[finger * 3 + one.Joints - 1], out var last))
                continue;

            var part = Vector3.Transform(one.Parts[one.Joints - 1], Quaternion.Conjugate(one.Straight[one.Joints - 1]));
            var end = editor.ToWorld(last.Pos + Vector3.Transform(part, last.Rot));
            if (count == 0)
                first = end;
            tip += end;
            count++;
        }

        if (count == 0)
            return false;

        tip /= count;
        var thick = HandGrip.PadShare * hand.PalmLength;
        half = count == 2 ? Vector3.Distance(first, tip) + thick : thick;
        return float.IsFinite(tip.X + tip.Y + tip.Z + half);
    }

    /// <summary> Once the hand is shown: where its fingertips got to, what the body feels of them, and how far they are in for the vagina to open by. </summary>
    private void FingersDone(HandState hand, ActRun act, SocketState socket, in FingerPlay play, float dt)
    {
        var target = act.Target;
        if (hand.Owner.Editor is not { } editor || target.Editor is not { } theirs || !FingerTips(hand, editor, out var tip, out var half)
            || !FingerFrame(socket, theirs, out _, out var open, out var into, out _))
            return;

        // Only made where a note is said: that is once each, not every frame.
        string Who() => $"{hand.Owner.Label} \"{hand.Setup.Name}\"";
        string Where() => $"{target.Label} \"{socket.Setup.Name}\"";
        if (!act.FingerSaid)
        {
            act.FingerSaid = true;
            Note?.Invoke($"{Who()} plays at {Where()} with two fingers: it rubs in front where it is held high up, and the fingers go in as it is held lower down (held {act.FingerHeld * 100f:F1} cm above the clitoris now; all the way in from {(FingerInSpan - FingerRubFrom) * 100f:F1} cm below it)");
        }

        var miss = tip - play.Tip;
        act.FingerMiss = miss.Length();
        var settled = act.FromShare <= 0f && hand.Weight >= 1f;
        if (settled && dt > 0f && hand.Shortfall < 0.01f)
        {
            var fix = act.FingerFix - theirs.DirectionToModel(miss) * (MathF.Min(1f, FingerFixRate * dt) / MathF.Max(theirs.WorldPerModel, 1e-4f));
            var mostFix = FingerFixMost / MathF.Max(theirs.WorldPerModel, 1e-4f);
            if (fix.Length() > mostFix)
                fix *= mostFix / fix.Length();
            act.FingerFix = float.IsFinite(fix.X + fix.Y + fix.Z) ? fix : Vector3.Zero;
        }

        var tipModel = theirs.ToModel(tip);
        var speed = act.FingerTipSet && dt > 0f ? Vector3.Distance(tipModel, act.FingerTipModel) * theirs.WorldPerModel / dt : 0f;
        (act.FingerTipModel, act.FingerTipSet) = (tipModel, true);
        if (dt > 0f && float.IsFinite(speed))
            act.FingerSpeed += (speed - act.FingerSpeed) * (1f - MathF.Exp(-dt / 0.2f));

        var depth = Vector3.Dot(tip - open, into);
        var beside = (tip - open - into * depth).Length();
        // Fingers that are in stay in while they curl along the wall: they are out once they are well beside the way in, or back out of it.
        var inside = depth > 0f && beside < (act.FingerInSaid ? FingerAside * FingerAsideKeeps : FingerAside);
        var was = act.FingerDepth;
        act.FingerDepth = inside ? depth : 0f;

        var reaches = settled && act.FingerMiss < FingerReach;
        act.FingerShortFor = reaches || !settled ? 0f : act.FingerShortFor + dt;
        if (reaches)
        {
            act.FingerShortSaid = false;
            var level = (0.45f + 0.55f * DeformMath.SmoothStep(0.01f, 0.12f, act.FingerSpeed)) * hand.Weight;
            target.Sensitive = MathF.Max(target.Sensitive, FingerFelt * level);
            target.GrabbedLevel = MathF.Max(target.GrabbedLevel, 0.35f * hand.Weight);
        }
        else if (act.FingerShortFor > 1f && !act.FingerShortSaid)
        {
            act.FingerShortSaid = true;
            Note?.Invoke($"{Who()} does not get its fingers to {Where()}: {act.FingerMiss * 100f:F1} cm short, so the body does not feel them");
        }

        if (!inside || !reaches)
        {
            if (act.FingerInSaid && was > 0f && !inside)
            {
                act.FingerInSaid = false;
                Note?.Invoke($"{Who()}: the fingers are out of {Where()} again");
            }

            return;
        }

        var e = socket.Enter;
        var moved = e.FingerStep >= stepCount - 1 && dt > 0f ? MathF.Abs(depth - e.FingerDepth) / dt + act.FingerCurls : 0f;
        e.FingerMotion = e.FingerStep >= stepCount - 1 ? e.FingerMotion + (moved - e.FingerMotion) * (1f - MathF.Exp(-dt / 0.25f)) : 0f;
        (e.FingerDepth, e.FingerFull, e.FingerStrength, e.FingerHalf) = (depth, Math.Clamp(depth / play.Most, 0f, 1f), Math.Clamp(hand.Weight, 0f, 1f), half);
        (e.FingerBaseModel, e.FingerStep) = (theirs.ToModel(hand.ShownGripWorld), stepCount);
        if (!act.FingerInSaid)
        {
            act.FingerInSaid = true;
            Note?.Invoke($"{Who()}: two fingers go into {Where()}, {2f * half * 100f:F1} cm across together, held {-act.FingerHeld * 100f:F1} cm below the clitoris; it opens for them as for a thin plug");
        }
    }

    /// <summary> Fingers count as what is in a socket this frame: they were said to be in on the last step, and no plug is in it. </summary>
    private bool FingersIn(SocketState socket, bool ready)
    {
        var e = socket.Enter;
        return ready && e.FingerStep >= stepCount - 1 && e.FingerDepth > 0f && e.FingerStrength > 0f && !(e.Plug != null && e.Depth > 0f)
               && socket.Setup.Template == PartTemplates.Vagina;
    }
}
