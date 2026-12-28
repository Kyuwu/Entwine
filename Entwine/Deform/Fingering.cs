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

    /// <summary> Two fingers are locked in; the hold's height with its play taken out, on a body of usual size; how long it has asked to change. </summary>
    public bool FingerLocked;
    public float FingerKept = float.NaN, FingerSince;

    /// <summary> How long the fingers have played at their place without a break, in seconds: what the hand's going with the body itself comes in by.
    /// A hand still on its way there from elsewhere does not count. </summary>
    public float FingerRides;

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

    /// <summary> The index and middle finger are the two, as into a mouth, and not the middle and ring finger: as shown and as asked. </summary>
    public bool TwoFront, TwoFrontAsked;

    /// <summary> How far the ring and little finger are folded into the palm beside those two, 0 to 1 of <see cref="HandShape.Tucked"/>: as shown and as asked. </summary>
    public float Tucked, TuckedAsked;
}

internal sealed partial class EnterState
{
    /// <summary> Fingers in it: how far, in metres; that as a share of how far they go; how much it counts, 0 to 1; half as wide as they are together, in metres; how fast they go in and out; where their hand is, in the socket's own body's model space; and the step that was said in. </summary>
    public float FingerDepth, FingerFull, FingerStrength, FingerHalf, FingerMotion;
    public Vector3 FingerBaseModel;
    public long FingerStep = -10;

    /// <summary> Fingers are what is in it this frame, and no plug is. </summary>
    public bool Fingers;

    /// <summary> The hand whose fingers play at it, and the step it last did: one hand at a time. </summary>
    public HandState? FingeredBy;
    public long FingeredStep = -10;

    /// <summary> Fingers at a mouth: where their knuckles and their tips are, in the mouth's own body's model space; half as thick as one of them is, in metres; and how much they rest on the lips, 0 to 1. </summary>
    public Vector3 FingerKnuckleModel, FingerEndModel;
    public float FingerThick, FingerOnLips;

    /// <summary> The mouth face went round fingers on the last step, not round a plug. </summary>
    public bool MouthFingers;
}

/// <summary> Where a hand whose fingers play between the legs goes this frame, in the world: the palm's middle, the way the palm faces, the way the fingers point, where the two fingertips are meant to be;
/// how far the hand goes with the opening itself (Ride, 0 to 1), and how much further in the deep end of the stroke is than now (Deeper). </summary>
internal readonly record struct FingerPlay(Vector3 Grip, Vector3 PalmFaces, Vector3 Fingers, Vector3 Tip, float Most, float Closed, float Ride = 0f, Vector3 Deeper = default);

internal sealed partial class LinkEngine
{
    private const string ClitBone = "iv_kuritto";

    /// <summary> How far in front of the vagina the clitoris is taken to be on a body without a bone for it, in metres at usual size. </summary>
    private const float ClitAhead = 0.033f;

    /// <summary> From how far above the clitoris the hold is asked for, the fingertips rub it; this far further down, both fingers are all the way in. In metres up the body. </summary>
    private const float FingerRubFrom = 0.005f, FingerInSpan = 0.045f;

    /// <summary> How much of the middle finger's length goes in at the most. </summary>
    private const float FingerInMost = 0.7f;

    /// <summary> Fingers go in once the hold is this far below the clitoris for this long, and out once it is this far above it for this long:
    /// metres on a body of usual size, seconds. </summary>
    internal const float FingerLockAt = -0.005f, FingerFreeAt = 0.015f, FingerLockAfter = 0.15f, FingerFreeAfter = 0.2f;

    /// <summary> How far a hold may tremble before the fingers follow, in metres; how far in locked fingers are at the least; how far below the lock line they are all the way in. </summary>
    internal const float FingerSlack = 0.004f, FingerLockedLeast = 0.8f, FingerDeepSpan = 0.035f;

    /// <summary> How far fingers that are not locked slide toward the opening at the most; how long going in and out takes, in seconds; how far in a tip counts as in, in metres. </summary>
    private const float FingerOutMost = 0.45f, FingerLockTime = 0.22f, FingerInFrom = 0.004f;

    /// <summary> How far a body bends for its own hand between its own legs, in degrees, at the most; how much wider the arm's band is kept while the fingers are locked in. </summary>
    private const float FingerLeanMost = 16f, FingerArmKeepsIn = 15f;

    /// <summary> How long a hand whose fingers begin to play takes to go with the body itself, in seconds: from then on it is on the clitoris or in the opening wherever the
    /// hips go, and the lag of a plain hold is gone. Without it fingers that rub fall behind a body that moves: centimetres off the clitoris, and not felt. </summary>
    private const float FingerRideIn = 0.25f;

    /// <summary> Whether two fingers are locked in, by how high the hold is asked for: in once it is low for a moment, out only once it is well above. </summary>
    internal static bool FingerLatch(bool locked, ref float kept, ref float since, float height, float dt) => FingerLatch(locked, ref kept, ref since, height, dt, FingerLockAt, FingerFreeAt);

    /// <summary> The same between any two heights: in at the first or below it, out at the second or above it. </summary>
    internal static bool FingerLatch(bool locked, ref float kept, ref float since, float height, float dt, float lockAt, float freeAt)
    {
        if (!float.IsFinite(height))
            return locked;

        // The height with a little play in it: a hold that trembles does not move the fingers.
        kept = float.IsFinite(kept) ? Math.Clamp(kept, height - FingerSlack, height + FingerSlack) : height;
        var turns = locked ? kept >= freeAt : kept <= lockAt;
        since = turns && float.IsFinite(since) ? since + (dt > 0f ? dt : 0f) : 0f;
        if (since < (locked ? FingerFreeAfter : FingerLockAfter))
            return locked;

        since = 0f;
        return !locked;
    }

    /// <summary> How steep the hand lies against the line from the clitoris to the vagina, in degrees: as steep as its arm comes, a little steeper while it rubs, and within these while rubbing and with the fingers in. </summary>
    private const float FingerLieRubMore = 10f, FingerLieRubLeast = 35f, FingerLieRubMost = 75f, FingerLieInLeast = 25f, FingerLieInMost = 65f;

    /// <summary> How steep the arm has to come down to there for the hand to lie on top with its fingers down, in degrees: from in front and below it cannot, nor from behind. A hand that plays keeps on a little past either. </summary>
    private const float FingerArmLeast = 30f, FingerArmMost = 115f, FingerArmKeeps = 6f;

    /// <summary> How far the hand turns on the body at the most for its fingers to point the way its arm comes, in degrees: a wrist does not bend far sideways. </summary>
    private const float FingerSlantMost = 50f;

    /// <summary> Once the hand is there: how far past the way its fingers were shown to point it is asked to turn toward the way its arm comes, in degrees; how far it
    /// lies turned at the most then, where the wrist gives no less; and how soon it is asked to lie so, in seconds. </summary>
    private const float FingerSlantLeads = 2f, FingerSlantWidest = 90f, FingerSlantSettles = 0.2f;

    /// <summary> Which way the ends of the two fingers point when they are in, in degrees from that line on round toward the way in. </summary>
    private const float FingerEnds = 95f;

    /// <summary> How much more or less than <see cref="HandShape.TwoIn"/> the two fingers curl so their ends point that way, at the most. </summary>
    private const float TwoInLeast = 0.6f, TwoInMost = 1.3f;

    /// <summary> How far the four fingers close on the body there, as a share of <see cref="HandShape.BodyGrip"/>: while rubbing, and with two fingers in, when they close as far as the hand lies steep, within these. </summary>
    private const float FingerGripRub = 0.3f, FingerGripInLeast = 0.25f, FingerGripInMost = 0.8f;

    /// <summary> The fingers' own moves once they are in (see <see cref="FingerFlow"/>): how much more and less the two curl, as a share; how much of their depth the hand
    /// draws back by with it; how far it rocks, in degrees; and how much further off the skin the rubbing tips lift as they press less, as a share of a pad. </summary>
    private const float FingerCurlBy = 0.1f, InPulse = 0.3f, FingerRock = 1.5f, RubLift = 0.25f;

    /// <summary> How fast the two fingers curl in and straighten, in shares a second. </summary>
    private const float TwoInRate = 6f;

    /// <summary> How near where they are meant to be the fingertips have to get for the body to feel them, and how far beside the way in they may be and still count as in, in metres; fingers that are in, that many times as far. </summary>
    private const float FingerReach = 0.02f, FingerAside = 0.02f, FingerAsideKeeps = 2f;

    /// <summary> How far out of the lips the line goes that a mouth takes fingers in it to lie on, in metres; and how long a hand takes to go by a new slant of its fingers, in seconds. </summary>
    private const float MouthLineOut = 0.04f, FingerDipTime = 0.2f;

    /// <summary> How far the hand is moved on at the most to bring its fingertips where they are meant to be, in metres, and how quickly, a second. </summary>
    private const float FingerFixMost = 0.03f, FingerFixRate = 5f;

    /// <summary> A plug this near the vagina has it for itself, in metres from its tip to the entrance. </summary>
    private const float FingerPlugGap = 0.06f;

    /// <summary> How thick two fingers count as against a plug of usual size, and how much of what a plug in it would be felt as: in a vagina, and in a mouth. </summary>
    private const float FingerGirth = 0.6f, FingerFelt = 0.9f, MouthFingerFelt = 0.4f;

    /// <summary> True when a body shows a penis, as far as that is known: its penis part is on and found, and its models were not measured to show none. </summary>
    internal static bool PenisShown(Member member)
        => PenisOf(member, out _) is { } plug && !(plug.Setup.Template == PartTemplates.Plug && member.Surface is { ShaftHidden: true });

    /// <summary> True when fingers could play in a body's own opening now: one that is on and found, with no plug in it or coming. </summary>
    private static bool FingersCanPlay(Member body)
    {
        foreach (var socket in body.Sockets)
        {
            if (socket.Setup.Template == PartTemplates.Vagina && socket.Setup.Enabled && socket.Found)
                return !(socket.Enter.Plug != null && (socket.Enter.Depth > 0f || socket.Enter.Gap < FingerPlugGap));
        }

        return false;
    }

    /// <summary> The opening a held hand plays at with two fingers, or null: the vagina of a body that shows no penis for a hand between the legs, the mouth for a hand
    /// on the lips; between adults, with no plug in or at it, for one hand at a time. </summary>
    private SocketState? FingersFor(HandState hand, ActRun act)
    {
        var target = act.Target;
        if (act.Kind != ActKind.Hold || act.Phase != ActPhase.Held || !hand.HasPalm || hand.Foot || !AdultBetween(hand.Owner, target) || target.Editor == null)
            return null;

        var wanted = act.Spot.Setup.Template switch
        {
            PartTemplates.Crotch when !PenisShown(target) => PartTemplates.Vagina,
            PartTemplates.Lips when target.KissPartner == null => PartTemplates.Mouth,
            _ => null,
        };
        if (wanted == null)
            return null;

        SocketState? socket = null;
        foreach (var candidate in target.Sockets)
        {
            if (candidate.Setup.Template == wanted && candidate.Setup.Enabled && candidate.Found)
            {
                socket = candidate;
                break;
            }
        }

        if (socket == null || (socket.Enter.Plug != null && (socket.Enter.Depth > 0f || socket.Enter.Gap < FingerPlugGap)))
            return null;

        return socket.Enter.FingeredBy is { } other && !ReferenceEquals(other, hand) && socket.Enter.FingeredStep >= stepCount - 1 ? null : socket;
    }

    /// <summary> How far the two fingers are curled in once the fingers are posed this frame. </summary>
    private float TwoInNext(HandState hand, float dt)
    {
        var from = hand.FingerStep < stepCount - 1 ? 0f : hand.TwoIn;
        var want = hand.TwoInStep == stepCount && hand.TwoFront == hand.TwoFrontAsked ? Math.Clamp(hand.TwoInAsked, 0f, TwoInMost) : 0f;
        var pace = TwoInRate * MathF.Max(dt, 0f);
        return from + Math.Clamp(want - from, -pace, pace);
    }

    /// <summary> How far the ring and little finger are folded away once the fingers are posed this frame. </summary>
    private float TuckedNext(HandState hand, float dt)
    {
        var from = hand.FingerStep < stepCount - 1 ? 0f : hand.Tucked;
        var want = hand.TwoInStep == stepCount && hand.TwoFront && hand.TwoFrontAsked ? Math.Clamp(hand.TuckedAsked, 0f, 1f) : 0f;
        var pace = TwoInRate * MathF.Max(dt, 0f);
        return from + Math.Clamp(want - from, -pace, pace);
    }

    /// <summary> Which two fingers go in changes only once the other two have let go: never from one pair to the other in one frame. </summary>
    private void TwoFrontNext(HandState hand)
    {
        var asked = hand.TwoInStep == stepCount && hand.TwoFrontAsked;
        if (asked != hand.TwoFront && (hand.FingerStep < stepCount - 1 || (hand.TwoIn <= 0.02f && hand.Tucked <= 0.02f)))
            hand.TwoFront = asked;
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
    private static Vector3 FingerBent(in FingerRest one, float grip, float two, bool front = false)
    {
        var extra = HandShape.TwoShape(front, one.Joints);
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
        if (socket.Setup.Template == PartTemplates.Mouth)
            return PlaceMouthFingers(hand, act, socket, asked, editor, theirs, dt, out play);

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
        var keeps = act.Fingering ? (act.FingerLocked ? FingerArmKeepsIn : FingerArmKeeps) : 0f;
        if (!(arm >= FingerArmLeast - keeps && arm <= FingerArmMost + keeps))
        {
            (act.Fingering, act.FingerSteep, act.FingerSteepVelocity, act.FingerFix) = (false, -1f, 0f, Vector3.Zero);
            (act.FingerSlant, act.FingerSlantVelocity) = (float.NaN, 0f);
            return false;
        }

        var fresh = !act.Fingering || act.FingerMouth;
        (act.Fingering, act.FingerMouth) = (true, false);
        (socket.Enter.FingeredBy, socket.Enter.FingeredStep) = (hand, stepCount);

        // The height goes by the body's own size: the same hold means the same on a small body and a tall one.
        var size = MathF.Max(theirs.WorldPerModel, 1e-4f);
        act.FingerHeld = Vector3.Dot(asked - clit, into);

        // A hold that begins below the clitoris begins with the fingers in; one at it or above it rubs. Pairs see a hold's place only, so this is what each screen sees too.
        // Fingers from before (the lips, or play that stopped a moment) go in anew from outside.
        if (fresh)
        {
            (act.FingerLocked, act.FingerKept, act.FingerSince) = (act.FingerHeld / size < FingerLockAt, float.NaN, 0f);
            (act.FingerIn, act.FingerInVelocity, act.FingerRides) = (0f, 0f, 0f);
        }

        act.FingerLocked = FingerLatch(act.FingerLocked, ref act.FingerKept, ref act.FingerSince, act.FingerHeld / size, dt);
        var height = float.IsFinite(act.FingerKept) ? act.FingerKept : 0f;
        var wantIn = act.FingerLocked
            ? FingerLockedLeast + (1f - FingerLockedLeast) * Math.Clamp((FingerLockAt - height) / FingerDeepSpan, 0f, 1f)
            : Math.Clamp((FingerRubFrom - height) / FingerInSpan, 0f, FingerOutMost);
        var time = act.FingerLocked || act.FingerIn > 0.5f ? FingerLockTime : 0.06f;
        act.FingerIn = Math.Clamp(DeformMath.Ease(act.FingerIn, wantIn, ref act.FingerInVelocity, dt, time), 0f, 1f);
        act.FingerClock += MathF.Max(dt, 0f) * TempoOf(hand, act);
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
        (hand.TwoInAsked, hand.TwoInStep, hand.TwoFrontAsked, hand.TuckedAsked) = (two * more * curling, stepCount, false, 0f);
        act.FingerCurls = move.CurlSpeed * FingerCurlBy * most * deepOn;
        var twoShown = TwoInNext(hand, dt);
        var gripAsked = FingerGripRub + (gripIn - FingerGripRub) * two;
        var grip = hand.FingerStep >= stepCount - 1 && hand.FingerProfile is { } was ? hand.FingerGrip * was[1] / HandShape.BodyGrip[1] : gripAsked;

        var pad = HandGrip.PadShare * hand.PalmLength;
        var side = Vector3.Cross(back, into);
        var rub = 1f - DeformMath.SmoothStep(0.15f, 0.4f, u);
        var slide = DeformMath.SmoothStep(0.25f, 0.55f, u);
        var full = most * deep;
        var depth = full * (1f - InPulse * move.Draw * deepOn);
        var tip = Vector3.Lerp(clit - into * (pad * (1f + RubLift * (1f - move.Press) * rub)), open - into * (0.5f * pad), slide) + into * depth
                  + (back * move.Rub.X + side * move.Rub.Y) * rub;

        var steep = (steepRub + (steepIn - steepRub) * DeformMath.SmoothStep(0.3f, 0.9f, u) + FingerRock * move.Rock * deepOn) * DeformMath.RadiansPerDegree;
        var (sin, cos) = MathF.SinCos(steep);
        var fingers = back * cos - into * sin;
        var palm = back * sin + into * cos;
        var across = Vector3.Cross(palm, fingers);

        var slantMost = FingerSlantMost * DeformMath.RadiansPerDegree;
        var slant = Math.Clamp(MathF.Atan2(Vector3.Dot(comes, across), MathF.Max(Vector3.Dot(comes, fingers), 1e-4f)), -slantMost, slantMost);

        // No further that way than the wrist lets the hand turn. A hand's fingers go on from its forearm, and a wrist bends little to a side: with the elbow out, as it
        // is for a hand between its own legs, the forearm comes from the side, the fingers do not point the way they are asked, and their tips end centimetres from
        // where they are meant to be: on a real body the rub was not felt at all. So once the hand is there it is asked to lie as its fingers were shown to point on
        // the last step and a little further toward the way its arm comes: as near that as the wrist gives, with the fingertips where they belong.
        var lies = !fresh && act.FromShare <= 0f && hand.ShownStep == stepCount - 1 && hand.ShownFingersModel != Vector3.Zero && float.IsFinite(act.FingerSlant)
            ? editor.DirectionToWorld(hand.ShownFingersModel)
            : Vector3.Zero;
        if (lies != Vector3.Zero && Vector3.Dot(lies, fingers) > -0.5f)
        {
            var shown = MathF.Atan2(Vector3.Dot(lies, across), Vector3.Dot(lies, fingers));
            var (leads, widest) = (FingerSlantLeads * DeformMath.RadiansPerDegree, FingerSlantWidest * DeformMath.RadiansPerDegree);
            slant = Math.Clamp(shown + Math.Clamp(slant - shown, -leads, leads), -widest, widest);
        }

        act.FingerSlant = float.IsFinite(act.FingerSlant) ? DeformMath.Ease(act.FingerSlant, slant, ref act.FingerSlantVelocity, dt, lies != Vector3.Zero ? FingerSlantSettles : 0.3f) : slant;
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

        // Fingers that rub go with the body as fingers that are in do: with the clitoris itself, once they have played there for a moment. Left to the hold's own
        // lag, they were one to two centimetres off a real body that moves, and over three at the most: past where it feels them. The moment counts from when the
        // hand is at its place (see where the ride is taken), so a hold that comes over from elsewhere is not pulled the last of its way in a frame or two.
        var rides = DeformMath.SmoothStep(0f, FingerRideIn, act.FingerRides);
        play = new FingerPlay(at, palm, fingers, tip + OnBody(curled), most, gripAsked, rides, into * (full - depth));
        return true;
    }

    /// <summary> Poses the fingers of a hand that plays between the legs: all four lightly on the body, the middle and ring finger curled in as far as asked. </summary>
    private void PoseFingerPlay(HandState hand, float closed, float dt)
    {
        if (hand.Owner.Editor is { } editor && RestOf(hand, editor, out var rest))
            PoseFingers(hand, editor, rest, closed, HandShape.BodyGrip, hand.Weight, dt);
    }

    /// <summary> Where the middle and ring finger's tips are as they are shown, halfway between the two, in the world, and half as wide as the two are together. </summary>
    private static bool FingerTips(HandState hand, PoseEditor editor, bool front, out Vector3 tip, out float half, out Vector3 knuckle)
    {
        (tip, half, knuckle) = (Vector3.Zero, 0f, Vector3.Zero);
        if (!RestOf(hand, editor, out var rest))
            return false;

        var (count, first) = (0, Vector3.Zero);
        var from = front ? HandState.Index : HandState.Middle;
        for (var finger = from; finger <= from + 1; finger++)
        {
            ref readonly var one = ref rest[finger];
            if (one.Joints == 0 || !editor.TryGet(hand.Fingers[finger * 3 + one.Joints - 1], out var last))
                continue;

            var part = Vector3.Transform(one.Parts[one.Joints - 1], Quaternion.Conjugate(one.Straight[one.Joints - 1]));
            var end = editor.ToWorld(last.Pos + Vector3.Transform(part, last.Rot));
            if (count == 0)
                first = end;
            tip += end;
            knuckle += editor.TryGet(hand.Fingers[finger * 3], out var root) ? editor.ToWorld(root.Pos) : end;
            count++;
        }

        if (count == 0)
            return false;

        (tip, knuckle) = (tip / count, knuckle / count);
        var thick = HandGrip.PadShare * hand.PalmLength;
        half = count == 2 ? Vector3.Distance(first, tip) + thick : thick;
        return float.IsFinite(tip.X + tip.Y + tip.Z + half);
    }

    /// <summary> Where an opening fingers play at is, and which way is in, in the world: the vagina's own, or a mouth's between its lips. </summary>
    private bool FingerOpening(SocketState socket, PoseEditor theirs, out Vector3 open, out Vector3 into)
        => socket.Setup.Template == PartTemplates.Mouth ? MouthWay(socket, theirs, out open, out into, out _, out _) : FingerFrame(socket, theirs, out _, out open, out into, out _);

    /// <summary> Once the hand is shown: where its fingertips got to, what the body feels of them, and how far they are in for the opening to open by. </summary>
    private void FingersDone(HandState hand, ActRun act, SocketState socket, in FingerPlay play, float dt)
    {
        var target = act.Target;
        var mouth = socket.Setup.Template == PartTemplates.Mouth;
        if (hand.Owner.Editor is not { } editor || target.Editor is not { } theirs || !FingerTips(hand, editor, mouth, out var tip, out var half, out var knuckle)
            || !FingerOpening(socket, theirs, out var open, out var into))
            return;

        // Only made where a note is said: that is once each, not every frame.
        string Who() => $"{hand.Owner.Label} \"{hand.Setup.Name}\"";
        string Where() => $"{target.Label} \"{socket.Setup.Name}\"";
        if (!act.FingerSaid)
        {
            act.FingerSaid = true;
            Note?.Invoke(mouth
                ? $"{Who()} puts two fingers to {Where()}: they {(act.FingerLocked ? "go in and stay there" : "rest on the lower lip")}; in once it is held {MouthLockBelow * 100f:F1} cm below the mouth or higher, out onto the lip below {MouthFreeBelow * 100f:F1} cm (held {-act.FingerHeld * 100f:F1} cm below the mouth now)"
                : $"{Who()} plays at {Where()} with two fingers: {(act.FingerLocked ? "they lock in" : "it rubs in front, held high up")}; the fingers go in once it is held {-FingerLockAt * 100f:F1} cm below the clitoris and stay in until it is held {FingerFreeAt * 100f:F1} cm above it (held {act.FingerHeld * 100f:F1} cm above the clitoris now)");
        }

        var miss = tip - play.Tip;
        act.FingerMiss = miss.Length();
        var settled = act.FromShare <= 0f && hand.Weight >= 1f;
        var size = MathF.Max(theirs.WorldPerModel, 1e-4f);

        // The fix is learnt only while the hand itself is where it was sent: a short arm's miss is not the fingers'.
        if (settled && dt > 0f && hand.Gap < FingerReach * size)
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
        if (mouth)
        {
            // A mouth is wide inside: fingers are in it where they pass between the lips, however they slant behind them.
            if (depth > 0f && FingersPass(hand, editor, open, into, out var passes))
            {
                beside = Vector3.Distance(passes, open);
                if (Vector3.Distance(passes, tip) > 1e-3f)
                    knuckle = passes + Vector3.Normalize(passes - tip) * MouthLineOut;
            }

            if (MouthWay(socket, theirs, out _, out _, out var up, out var side) && FingersPass(hand, editor, tip - into * play.Most, into, out var there))
            {
                var dip = Vector2.Clamp(new Vector2(Vector3.Dot(tip - there, side), Vector3.Dot(tip - there, up)), new Vector2(-FingerDipMost), new Vector2(FingerDipMost));
                if (!act.FingerDipSet || !(dt > 0f))
                    (act.FingerDip, act.FingerDipVelocity, act.FingerDipSet) = (dip, Vector2.Zero, true);
                else
                    act.FingerDip = new Vector2(SpringTo(act.FingerDip.X, dip.X, ref act.FingerDipVelocity.X, dt, FingerDipTime), SpringTo(act.FingerDip.Y, dip.Y, ref act.FingerDipVelocity.Y, dt, FingerDipTime));
            }
        }

        // Only fingers that were put in are in: tips that pass the opening while they rub are not. In from a little way in, out only at the opening itself.
        var aside = act.FingerInSaid ? FingerAside * FingerAsideKeeps : FingerAside;
        // In a mouth they stay in as long as they are held there, though a body that moves draws them back a little.
        var inside = mouth
            ? act.FingerLocked && depth > (act.FingerInSaid ? -MouthInKeeps : FingerInFrom) * size && beside < aside
            : (act.FingerLocked || act.FingerInSaid) && depth > (act.FingerInSaid ? 0f : FingerInFrom * size) && beside < aside;
        var was = act.FingerDepth;
        if (mouth && inside)
            depth = MathF.Max(depth, MouthInFull);
        act.FingerDepth = inside ? depth : 0f;

        var reaches = settled && act.FingerMiss < (mouth && act.FingerInSaid ? 2f * FingerReach : FingerReach);
        act.FingerShortFor = reaches || !settled ? 0f : act.FingerShortFor + dt;
        if (reaches)
        {
            act.FingerShortSaid = false;
            var level = (0.45f + 0.55f * DeformMath.SmoothStep(0.01f, 0.12f, act.FingerSpeed)) * hand.Weight;
            target.Sensitive = MathF.Max(target.Sensitive, (mouth ? MouthFingerFelt : FingerFelt) * level);
            target.GrabbedLevel = MathF.Max(target.GrabbedLevel, (mouth ? 0.2f : 0.35f) * hand.Weight);
        }
        else if (act.FingerShortFor > 1f && !act.FingerShortSaid)
        {
            act.FingerShortSaid = true;
            Note?.Invoke($"{Who()} does not get its fingers to {Where()}: {act.FingerMiss * 100f:F1} cm short, so the body does not feel them "
                         + $"(the hand is {hand.Gap * 100f:F1} cm from where it was sent: {(hand.Gap > 0.01f * size ? "the arm is short" : "the arm gets there, the fingers do not")})");
        }

        var e = socket.Enter;
        if (mouth && reaches)
        {
            // A mouth answers fingers that only rest on its lips too: it parts a little under them.
            var kept = e.FingerStep >= stepCount - 1;
            (e.FingerKnuckleModel, e.FingerEndModel, e.FingerThick) = (theirs.ToModel(knuckle), tipModel, HandGrip.PadShare * hand.PalmLength);
            (e.FingerOnLips, e.FingerHalf, e.FingerStrength) = (1f, half, Math.Clamp(hand.Weight, 0f, 1f));
            (e.FingerBaseModel, e.FingerStep) = (theirs.ToModel(hand.ShownGripWorld), stepCount);
            if (!inside)
                (e.FingerDepth, e.FingerFull, e.FingerMotion) = (0f, 0f, kept ? e.FingerMotion * MathF.Exp(-dt / 0.25f) : 0f);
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

        var moved = e.FingerStep >= stepCount - 1 && e.FingerDepth > 0f && dt > 0f ? MathF.Abs(depth - e.FingerDepth) / dt + act.FingerCurls : 0f;
        e.FingerMotion = e.FingerStep >= stepCount - 1 ? e.FingerMotion + (moved - e.FingerMotion) * (1f - MathF.Exp(-dt / 0.25f)) : 0f;
        (e.FingerDepth, e.FingerFull, e.FingerStrength, e.FingerHalf) = (depth, Math.Clamp(depth / play.Most, 0f, 1f), Math.Clamp(hand.Weight, 0f, 1f), half);
        (e.FingerBaseModel, e.FingerStep) = (theirs.ToModel(hand.ShownGripWorld), stepCount);
        if (!act.FingerInSaid)
        {
            act.FingerInSaid = true;
            Note?.Invoke(mouth
                ? $"{Who()}: two fingers go into {Where()}, {2f * half * 100f:F1} cm across together; the mouth opens a little for them and holds still"
                : $"{Who()}: two fingers go into {Where()}, {2f * half * 100f:F1} cm across together, {(act.FingerHeld <= 0f ? $"held {-act.FingerHeld * 100f:F1} cm below" : $"held {act.FingerHeld * 100f:F1} cm above")} the clitoris; it opens for them as for a thin plug");
        }
    }

    /// <summary> Fingers count as what is in a socket this frame: they were said to be in on the last step, and no plug is in it. </summary>
    private bool FingersIn(SocketState socket, bool ready)
    {
        var e = socket.Enter;
        return ready && e.FingerStep >= stepCount - 1 && e.FingerDepth > 0f && e.FingerStrength > 0f && !(e.Plug != null && e.Depth > 0f)
               && socket.Setup.Template is PartTemplates.Vagina or PartTemplates.Mouth;
    }
}
