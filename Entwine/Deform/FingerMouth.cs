using System;
using System.Numerics;

namespace Entwine.Deform;

internal sealed partial class ActRun
{
    /// <summary> Its fingers play at a mouth, not between the legs. </summary>
    public bool FingerMouth;

    /// <summary> How far to the side of the mouth's middle its fingers are, in metres, eased: they go with the hold, and the mouth with them. </summary>
    public float FingerAside, FingerAsideVelocity;

    /// <summary> How far down into the mouth its fingers point, in radians from straight in, eased; not a number until it is known. </summary>
    public float FingerTilt = float.NaN, FingerTiltVelocity;
}

internal sealed partial class LinkEngine
{
    /// <summary> From how far below the mouth the hold is asked for, the fingertips rest on the lower lip; from there up to the mouth the two fingers go in. In metres up a face of usual size. </summary>
    private const float LipRestBelow = 0.03f;

    /// <summary> How much of the index finger's length goes into a mouth at the most. </summary>
    private const float MouthInMost = 0.55f;

    /// <summary> How far to either side of the mouth's middle the fingers go with the hold, in metres on a body of usual size. </summary>
    private const float MouthAsideMost = 0.008f;

    /// <summary> How far the fingers point down into a mouth and up into it at the most, in degrees from straight in, as the arm comes; and how far to either side. </summary>
    private const float MouthDownMost = 40f, MouthUpMost = 35f, MouthSlantMost = 35f;

    /// <summary> How far off straight in an arm may come for its fingers to go into a mouth, in degrees: from beside the head or behind it they cannot. </summary>
    private const float MouthArmMost = 80f;

    /// <summary> A hand at a mouth: how far its four fingers close, as a share of <see cref="HandShape.BodyGrip"/>; how far the two bend, at rest and hooked, as shares of
    /// <see cref="HandShape.TwoInMouth"/>; and how far the other two fold away, on the lip and with the two in. </summary>
    private const float MouthGrip = 0.1f, MouthTwoRest = 0.5f, MouthTwoHooked = 1.3f, MouthTuckOnLip = 0.55f, MouthTuckIn = 1f;

    /// <summary> The fingers' own moves in a mouth: how much of their depth they draw back by and come in again, and how much they hook with it, as a share. </summary>
    private const float MouthPulse = 0.22f, MouthHookBy = 0.35f;

    /// <summary> How far below the line of the mouth the lower lip is, and how far in front of the tongue's tip the lips are on a face without lip bones, in metres at usual size. </summary>
    private const float LowerLipBelow = 0.006f, LipsAhead = 0.012f;

    /// <summary> Where a mouth's lips part and which way is in, which way is up the face and which to its side, in the world. </summary>
    private static bool MouthWay(SocketState socket, PoseEditor theirs, out Vector3 lips, out Vector3 into, out Vector3 up, out Vector3 side)
    {
        (lips, up, side) = (default, default, default);
        var face = BodyFrame.OfFace(theirs, BodyFrame.Of(theirs));
        var front = theirs.DirectionToWorld(face.Front);
        into = socket.HasIntoBody ? socket.WorldIntoBody : -front;
        if (!(into.LengthSquared() > 1e-8f))
            return false;

        into = Vector3.Normalize(into);
        up = theirs.DirectionToWorld(face.Up);
        up -= into * Vector3.Dot(up, into);
        if (!(up.LengthSquared() > 1e-8f))
            return false;

        up = Vector3.Normalize(up);
        side = Vector3.Cross(up, into);

        // The socket is at the tip of the tongue, just behind the lips: the lips are as far in front of it as the face's lip bones say.
        var ahead = LipsAt(theirs, face, out var plane) ? Math.Clamp(plane - Vector3.Dot(theirs.ToModel(socket.WorldPos), face.Front), 0.002f, 0.03f) : LipsAhead;
        var outward = MathF.Max(-Vector3.Dot(into, Vector3.Normalize(front)), 0.5f);
        lips = socket.WorldPos - into * (ahead * theirs.WorldPerModel / outward);
        return float.IsFinite(lips.X + lips.Y + lips.Z + up.X + up.Y + up.Z);
    }

    /// <summary> Where a hand held on the lips goes for two fingers to play there: the index and middle fingertip on the lower lip where the hold is asked for on the chin,
    /// over the lip and into the mouth as it is asked for higher, up to the mouth itself; a little to the side as the hold is. </summary>
    private bool PlaceMouthFingers(HandState hand, ActRun act, SocketState socket, Vector3 asked, PoseEditor editor, PoseEditor theirs, float dt, out FingerPlay play)
    {
        play = default;
        if (!RestOf(hand, editor, out var rest) || !editor.TryGet(hand.End, out var wrist) || !MouthWay(socket, theirs, out var lips, out var into, out var up, out var side))
            return false;

        ref readonly var index = ref rest[HandState.Index];
        ref readonly var middle = ref rest[HandState.Middle];
        if (index.Joints == 0 || middle.Joints == 0)
            return false;

        var metres = editor.WorldPerModel;
        var length = 0f;
        for (var k = 0; k < index.Joints; k++)
            length += index.Parts[k].Length() * metres;
        var most = length * MouthInMost;
        if (!(most > 1e-4f))
            return false;

        // One's own hand comes up to one's own mouth from in front and below, from its own side: the shoulder says nothing of that.
        var own = ReferenceEquals(act.Target, hand.Owner);
        var arm = own ? into * 0.6f + up * 0.6f + side * (hand.IsRight ? -0.5f : 0.5f) : lips - hand.ShoulderWorld;
        if (!(arm.LengthSquared() > 1e-8f))
            return false;

        // Which way the hand can lie is the forearm's to say, as it was last shown: bent as an arm is this close to a face, that is not the line from the shoulder.
        var comes = hand.ShownStep == stepCount - 1 && hand.ShownForearmModel != Vector3.Zero ? editor.DirectionToWorld(hand.ShownForearmModel) : arm;
        var off = MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(arm), into), -1f, 1f)) / DeformMath.RadiansPerDegree;
        if (!(off <= MouthArmMost + (act.Fingering ? FingerArmKeeps : 0f)))
        {
            (act.Fingering, act.FingerFix, act.FingerTilt, act.FingerTiltVelocity) = (false, Vector3.Zero, float.NaN, 0f);
            (act.FingerSlant, act.FingerSlantVelocity) = (float.NaN, 0f);
            return false;
        }

        (act.Fingering, act.FingerMouth) = (true, true);
        (socket.Enter.FingeredBy, socket.Enter.FingeredStep) = (hand, stepCount);
        var size = theirs.WorldPerModel;
        act.FingerHeld = Vector3.Dot(asked - lips, up);
        var wantIn = Math.Clamp(1f + act.FingerHeld / (LipRestBelow * size), 0f, 1f);
        act.FingerIn = Math.Clamp(DeformMath.Ease(act.FingerIn, wantIn, ref act.FingerInVelocity, dt, 0.06f), 0f, 1f);
        act.FingerClock += MathF.Max(dt, 0f);
        var u = act.FingerIn;
        var move = FingerFlow.At(act.FingerClock, act.Serial, StrokeFlow.SlowerBy(act.Feel));
        var deep = Math.Clamp((u - 0.2f) / 0.8f, 0f, 1f);
        var deepOn = DeformMath.SmoothStep(0f, 0.3f, deep);
        var onLip = 1f - DeformMath.SmoothStep(0.1f, 0.35f, u);

        var wantAside = Math.Clamp(Vector3.Dot(asked - lips, side), -MouthAsideMost * size, MouthAsideMost * size) * DeformMath.SmoothStep(0.2f, 0.6f, u);
        act.FingerAside = DeformMath.Ease(act.FingerAside, wantAside, ref act.FingerAsideVelocity, dt, 0.1f);
        if (!float.IsFinite(act.FingerAside))
            (act.FingerAside, act.FingerAsideVelocity) = (0f, 0f);

        // The two are all but straight; they hook a little as they draw back, and the other two fold away so they stay off the chin.
        var hooked = MouthTwoRest * (1f + MouthHookBy * (2f * move.Curl - 1f) * deepOn);
        (hand.TwoInAsked, hand.TwoInStep, hand.TwoFrontAsked) = (Math.Clamp(hooked, 0f, MouthTwoHooked), stepCount, true);
        hand.TuckedAsked = MouthTuckOnLip + (MouthTuckIn - MouthTuckOnLip) * DeformMath.SmoothStep(0.1f, 0.5f, u);
        act.FingerCurls = move.CurlSpeed * MouthPulse * most * deepOn;
        var twoShown = hand.TwoFront ? TwoInNext(hand, dt) : 0f;
        var grip = hand.FingerStep >= stepCount - 1 && hand.FingerProfile is { } was ? hand.FingerGrip * was[1] / HandShape.BodyGrip[1] : MouthGrip;

        // The fingers point in as the arm comes, as far as a mouth lets them: down into it from above, a little up from below; the palm faces the chin.
        var down = MathF.Atan2(-Vector3.Dot(comes, up), MathF.Max(Vector3.Dot(comes, into), 1e-4f));
        var tiltWant = Math.Clamp(down, -MouthUpMost * DeformMath.RadiansPerDegree, MouthDownMost * DeformMath.RadiansPerDegree);
        act.FingerTilt = float.IsFinite(act.FingerTilt) ? DeformMath.Ease(act.FingerTilt, tiltWant, ref act.FingerTiltVelocity, dt, 0.3f) : tiltWant;
        var (sin, cos) = MathF.SinCos((float.IsFinite(act.FingerTilt) ? act.FingerTilt : tiltWant) + FingerRock * move.Rock * deepOn * DeformMath.RadiansPerDegree);
        var fingers = into * cos - up * sin;
        var palm = -up * cos - into * sin;
        var across = Vector3.Cross(palm, fingers);

        var slantMost = MouthSlantMost * DeformMath.RadiansPerDegree;
        var slant = Math.Clamp(MathF.Atan2(Vector3.Dot(comes, across), MathF.Max(Vector3.Dot(comes, fingers), 1e-4f)), -slantMost, slantMost);
        act.FingerSlant = float.IsFinite(act.FingerSlant) ? DeformMath.Ease(act.FingerSlant, slant, ref act.FingerSlantVelocity, dt, 0.3f) : slant;
        var (slantSin, slantCos) = MathF.SinCos(float.IsFinite(act.FingerSlant) ? act.FingerSlant : 0f);
        fingers = fingers * slantCos + across * slantSin;
        across = Vector3.Cross(palm, fingers);

        // However they slant, they pass between the lips at the mouth's middle: so far in along their own line, not along the way in.
        var pad = HandGrip.PadShare * hand.PalmLength;
        var rest0 = lips - up * (LowerLipBelow * size) - fingers * (0.6f * pad) + (side * (1.6f * move.Rub.X) + up * (0.4f * move.Rub.Y)) * onLip;
        var depth = most * deep * (1f - MouthPulse * move.Draw * deepOn);
        var inside = lips + fingers * depth + side * act.FingerAside;
        var tip = Vector3.Lerp(rest0, inside, DeformMath.SmoothStep(0.1f, 0.3f, u));

        var handTurn = Quaternion.Normalize(wrist.Rot * Quaternion.Conjugate(hand.RestEnd.Rot));
        var palmNow = Vector3.Normalize(Vector3.Transform(hand.PalmModel, handTurn));
        var fingersNow = Vector3.Transform(hand.FingersModel, handTurn);
        fingersNow -= palmNow * Vector3.Dot(fingersNow, palmNow);
        if (fingersNow.LengthSquared() < 1e-8f)
            return false;

        fingersNow = Vector3.Normalize(fingersNow);
        var acrossNow = Vector3.Cross(palmNow, fingersNow);
        var gripNow = wrist.Pos + Vector3.Transform(hand.GripInHand, wrist.Rot);

        // The hand goes where its two fingertips, bent as they will be shown, come to lie on that spot.
        var reach = 0.5f * (index.Base + FingerBent(index, grip, twoShown, front: true) + middle.Base + FingerBent(middle, grip, twoShown, front: true)) - gripNow;
        Vector3 OnBody(Vector3 inHand) => (fingers * Vector3.Dot(inHand, fingersNow) + palm * Vector3.Dot(inHand, palmNow) + across * Vector3.Dot(inHand, acrossNow)) * metres;
        var at = tip - OnBody(reach) + theirs.DirectionToWorld(act.FingerFix) * theirs.WorldPerModel;
        if (!float.IsFinite(at.X + at.Y + at.Z))
            return false;

        play = new FingerPlay(at, palm, fingers, tip, most, MouthGrip);
        return true;
    }
}
