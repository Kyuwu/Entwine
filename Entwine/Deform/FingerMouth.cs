using System;
using System.Numerics;

namespace Entwine.Deform;

internal sealed partial class ActRun
{
    /// <summary> Its fingers play at a mouth, not between the legs. </summary>
    public bool FingerMouth;

    /// <summary> How far to the side of the mouth's middle its fingers are, in metres, eased: they go with the hold, and the mouth with them. </summary>
    public float FingerAside, FingerAsideVelocity;

    /// <summary> How far to the side and up from where they pass the lips the tips of its fingers are once they are in, in metres, eased: they come at a slant and are a little bent, so tips that are
    /// in the middle of a mouth say nothing of where the fingers go through the face. </summary>
    public Vector2 FingerDip, FingerDipVelocity;
    public bool FingerDipSet;

    /// <summary> How far down into the mouth its fingers point, in radians from straight in, eased; not a number until it is known. </summary>
    public float FingerTilt = float.NaN, FingerTiltVelocity;
}

internal sealed partial class EnterState
{
    /// <summary> The mouth is held a little open and still, for fingers, rather than going round a plug: from when fingers come until it has closed again or a plug comes. </summary>
    public bool MouthStill;

    /// <summary> How far the jaw was turned and moved this step, in its body's model space, and the step that was in: the tongue, by which a mouth is found, hangs on it. </summary>
    public Quaternion JawTurn = Quaternion.Identity;
    public Vector3 JawFell;
    public long JawStep = -10;
}

internal sealed partial class LinkEngine
{
    /// <summary> From how far below the mouth the hold is asked for, the fingertips rest on the lower lip; from there up to the mouth the two fingers go in. In metres up a face of usual size. </summary>
    private const float LipRestBelow = 0.03f;

    /// <summary> How much of the index finger's length goes into a mouth at the most. </summary>
    private const float MouthInMost = 0.45f;

    /// <summary> Fingers go into a mouth once the hold is no further below it than the first for a moment, and out again once it is further than the second: metres on a body of usual size. In between they stay as they are. </summary>
    /// Well within the 35 mm a hold on the lips can be asked for below their middle: on a head that is bowed those are less of its height, and the fingers have to come out on that as well.
    internal const float MouthLockBelow = 0.017f, MouthFreeBelow = 0.022f;

    /// <summary> How long fingers take into a mouth and out of it, in seconds; and how far back out of the lips fingers that are in may come, as a body moves under them, and still be in, in metres. </summary>
    private const float MouthInTime = 0.25f, MouthInKeeps = 0.01f;

    /// <summary> How far a jaw opens for fingers at the least and the most, in degrees, and how much of their thickness it makes room for. </summary>
    private const float StillJawLeast = 5f, StillJawMost = 11f, StillJawRoom = 0.95f;

    /// <summary> How far a lip goes up or down for fingers at the most, in metres on a face of usual size: the jaw makes the room, the lips only rest on them. </summary>
    private const float StillLipMost = 0.0025f;

    /// <summary> How far to either side of the mouth's middle the fingers go with the hold, in metres on a body of usual size. </summary>
    private const float MouthAsideMost = 0.008f;

    /// <summary> How far the fingers point down into a mouth and up into it at the most, in degrees from straight in, as the arm comes; and how far to either side. </summary>
    private const float MouthDownMost = 40f, MouthUpMost = 35f, MouthSlantMost = 35f;

    /// <summary> How far off straight in an arm may come for its fingers to go into a mouth, in degrees: from beside the head or behind it they cannot. </summary>
    private const float MouthArmMost = 80f;

    /// <summary> A hand at a mouth: how far its four fingers close, as a share of <see cref="HandShape.BodyGrip"/>; how far the two bend, as a share of
    /// <see cref="HandShape.TwoInMouth"/>; and how far the other two fold away, on the lip and with the two in. </summary>
    private const float MouthGrip = 0.1f, MouthTwoRest = 0.5f, MouthTuckOnLip = 0.55f, MouthTuckIn = 1f;

    /// <summary> How far below the line of the mouth the lower lip is, and how far in front of the tongue's tip the lips are on a face without lip bones, in metres at usual size. </summary>
    private const float LowerLipBelow = 0.006f, LipsAhead = 0.012f;

    /// <summary> Where a point that hangs on a jaw is with the jaw shut as the animation has it, in the world, and the same for a way: what fingers go by, or they would go after the mouth as it opens for them,
    /// come out of it by that, and it would shut and open for ever. As they are for a jaw that was not turned this step. </summary>
    private (Vector3 At, Vector3 Way) JawShut(SocketState socket, PoseEditor theirs, Vector3 at, Vector3 way)
    {
        var e = socket.Enter;
        if (e.JawStep != stepCount || !socket.Bone.Valid)
            return (at, way);

        var jaw = theirs.Find("j_f_ago");
        if (!jaw.Valid || jaw.Partial != socket.Bone.Partial || !theirs.IsDescendant(jaw.Partial, socket.Bone.Index, jaw.Index) || !theirs.TryGet(jaw, out var now))
            return (at, way);

        var back = Quaternion.Conjugate(e.JawTurn);
        var shut = theirs.ToWorld(Vector3.Transform(theirs.ToModel(at) - now.Pos, back) + now.Pos + e.JawFell);
        var plain = theirs.DirectionToWorld(Vector3.Transform(theirs.DirectionToModel(way), back));
        return float.IsFinite(shut.X + shut.Y + shut.Z + plain.X + plain.Y + plain.Z) ? (shut, plain) : (at, way);
    }

    /// <summary> How far to either side of the middle of a mouth the lip bones are that say where its lips meet, in metres on a face of usual size. </summary>
    private const float LipsMiddle = 0.008f;

    /// <summary> How far to the side or up the tips of fingers in a mouth are taken to be from where the fingers pass the lips at the most, in metres. </summary>
    private const float FingerDipMost = 0.03f;

    /// <summary> Where the lips of a face meet, just under the upper one, as far forward as the lips are: by its own lip bones as the animation has them, gone with the head and with nothing this plugin
    /// does to the mouth. In its body's model space; false for a face without lip bones. </summary>
    private static bool LipsMeet(PoseEditor theirs, in BodyFrame face, out Vector3 at)
    {
        at = default;
        var head = theirs.Find("j_kao");
        if (!head.Valid || !theirs.TryGet(head, out var now) || !theirs.TryGetUnwritten(head, out var was))
            return false;

        var turn = Quaternion.Normalize(now.Rot * Quaternion.Conjugate(was.Rot));
        var middle = LipsMiddle * FaceScale(theirs);
        var (upper, lower, front, aside, count) = (float.MaxValue, float.MinValue, float.MinValue, 0f, 0);
        foreach (var up in (ReadOnlySpan<bool>)[true, false])
        {
            foreach (var name in up ? UpperLips : LowerLips)
            {
                var bone = theirs.Find(name);
                if (!bone.Valid || !theirs.TryGetUnwritten(bone, out var lip))
                    continue;

                var off = Vector3.Transform(lip.Pos - was.Pos, turn);
                var (side, height) = (Vector3.Dot(off, face.Side), Vector3.Dot(off, face.Up));
                (front, aside, count) = (MathF.Max(front, Vector3.Dot(off, face.Front)), aside + side, count + 1);
                if (MathF.Abs(side) > middle)
                    continue;
                if (up)
                    upper = MathF.Min(upper, height);
                else
                    lower = MathF.Max(lower, height);
            }
        }

        if (count == 0 || upper == float.MaxValue || lower == float.MinValue)
            return false;

        var scale = FaceScale(theirs);
        var inside = Math.Clamp(0.5f * (upper - lower), LipInsideLeast * scale, LipInsideMost * scale);
        at = now.Pos + face.Side * (aside / count) + face.Up * (upper - inside) + face.Front * front;
        return float.IsFinite(at.X + at.Y + at.Z);
    }

    /// <summary> Where the two fingers at a mouth pass a plane facing <paramref name="way"/> through <paramref name="on"/>, halfway between them, in the world: along their joints, as bent as they are shown. </summary>
    private static bool FingersPass(HandState hand, PoseEditor editor, Vector3 on, Vector3 way, out Vector3 at)
    {
        at = Vector3.Zero;
        if (!RestOf(hand, editor, out var rest))
            return false;

        var count = 0;
        Span<Vector3> points = stackalloc Vector3[4];
        for (var finger = HandState.Index; finger <= HandState.Middle; finger++)
        {
            ref readonly var one = ref rest[finger];
            var joints = Math.Min(one.Joints, 3);
            var known = joints > 0;
            for (var k = 0; k < joints && known; k++)
            {
                known = editor.TryGet(hand.Fingers[finger * 3 + k], out var bone);
                points[k] = editor.ToWorld(bone.Pos);
                if (known && k == joints - 1)
                    points[joints] = editor.ToWorld(bone.Pos + Vector3.Transform(Vector3.Transform(one.Parts[k], Quaternion.Conjugate(one.Straight[k])), bone.Rot));
            }

            for (var k = joints; k > 0 && known; k--)
            {
                var (to, from) = (Vector3.Dot(points[k] - on, way), Vector3.Dot(points[k - 1] - on, way));
                if (to < 0f || (from > 0f && k > 1) || to - from < 1e-5f)
                    continue;

                // Before its first joint a finger goes on as that part of it lies.
                at += points[k] + (points[k - 1] - points[k]) * Math.Clamp(to / (to - from), 0f, 2f);
                count++;
                break;
            }
        }

        at /= MathF.Max(count, 1);
        return count > 0 && float.IsFinite(at.X + at.Y + at.Z);
    }

    /// <summary> Where a mouth's lips part and which way is in, which way is up the face and which to its side, in the world: with the jaw shut, however far it opens. </summary>
    private bool MouthWay(SocketState socket, PoseEditor theirs, out Vector3 lips, out Vector3 into, out Vector3 up, out Vector3 side)
    {
        (lips, up, side) = (default, default, default);
        var face = BodyFrame.OfFace(theirs, BodyFrame.Of(theirs));
        var front = theirs.DirectionToWorld(face.Front);
        if (LipsMeet(theirs, face, out var meet))
        {
            into = -front;
            if (!(into.LengthSquared() > 1e-8f))
                return false;

            (lips, into, up) = (theirs.ToWorld(meet), Vector3.Normalize(into), Vector3.Normalize(theirs.DirectionToWorld(face.Up)));
            side = Vector3.Cross(up, into);
            return float.IsFinite(lips.X + lips.Y + lips.Z + up.X + up.Y + up.Z);
        }

        // A face without lip bones: by its tongue.
        (var spot, into) = JawShut(socket, theirs, socket.WorldPos - theirs.DirectionToWorld(socket.Enter.MouthAim) * theirs.WorldPerModel, socket.HasIntoBody ? socket.WorldIntoBody : -front);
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
        var ahead = LipsAt(theirs, face, out var plane) ? Math.Clamp(plane - Vector3.Dot(theirs.ToModel(spot), face.Front), 0.002f, 0.03f) : LipsAhead;
        var outward = MathF.Max(-Vector3.Dot(into, Vector3.Normalize(front)), 0.5f);
        lips = spot - into * (ahead * theirs.WorldPerModel / outward);
        return float.IsFinite(lips.X + lips.Y + lips.Z + up.X + up.Y + up.Z);
    }

    /// <summary> Where a hand held on the lips goes for two fingers to play there: the index and middle fingertip on the lower lip where the hold is asked for on the chin,
    /// and in the mouth where it is asked for at the mouth; a little to the side as the hold is. They lie still in either place: a mouth has little room, and every move of theirs moves all of it. </summary>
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

        var fresh = !act.Fingering || !act.FingerMouth;
        (act.Fingering, act.FingerMouth) = (true, true);
        (socket.Enter.FingeredBy, socket.Enter.FingeredStep) = (hand, stepCount);
        var size = MathF.Max(theirs.WorldPerModel, 1e-4f);

        // The lips' own place hangs on the jaw as the mouth does: that is taken with it shut. How far from it the hold is asked for is in the directions the place has, which stand upright with the
        // character however the head is: so many centimetres down are as many down the face, also on one that is bowed or lies.
        var (heldAt, aside) = (Vector3.Dot(asked - lips, up), Vector3.Dot(asked - lips, side));
        if (act.Spot is { } place && socket.Bone.Valid && theirs.TryGet(socket.Bone, out var tongue) && theirs.ToWorld(tongue.Pos) is var hangs)
        {
            var (shut, from) = (JawShut(socket, theirs, hangs, into).At - lips, asked - place.WorldPos);
            var (upright, across0) = (Vector3.Transform(Vector3.UnitY, place.FrameRot), Vector3.Transform(-Vector3.UnitX, place.FrameRot));
            (heldAt, aside) = (Vector3.Dot(shut, up) + Vector3.Dot(from, upright), Vector3.Dot(shut, side) + Vector3.Dot(from, across0));
        }

        act.FingerHeld = heldAt;
        if (fresh)
        {
            (act.FingerLocked, act.FingerKept, act.FingerSince) = (act.FingerHeld / size >= -MouthLockBelow, float.NaN, 0f);
            (act.FingerIn, act.FingerInVelocity, act.FingerDipSet) = (0f, 0f, false);
        }

        act.FingerLocked = FingerLatch(act.FingerLocked, ref act.FingerKept, ref act.FingerSince, -act.FingerHeld / size, dt, MouthLockBelow, MouthFreeBelow);
        act.FingerIn = Math.Clamp(DeformMath.Ease(act.FingerIn, act.FingerLocked ? 1f : 0f, ref act.FingerInVelocity, dt, MouthInTime), 0f, 1f);
        var u = act.FingerIn;
        var deep = Math.Clamp((u - 0.2f) / 0.8f, 0f, 1f);

        var wantAside = Math.Clamp(aside, -MouthAsideMost * size, MouthAsideMost * size) * DeformMath.SmoothStep(0.2f, 0.6f, u);
        act.FingerAside = DeformMath.Ease(act.FingerAside, wantAside, ref act.FingerAsideVelocity, dt, 0.1f);
        if (!float.IsFinite(act.FingerAside))
            (act.FingerAside, act.FingerAsideVelocity) = (0f, 0f);

        // The two are all but straight, and the other two fold away so they stay off the chin.
        (hand.TwoInAsked, hand.TwoInStep, hand.TwoFrontAsked) = (MouthTwoRest, stepCount, true);
        hand.TuckedAsked = MouthTuckOnLip + (MouthTuckIn - MouthTuckOnLip) * DeformMath.SmoothStep(0.1f, 0.5f, u);
        act.FingerCurls = 0f;
        var twoShown = hand.TwoFront ? TwoInNext(hand, dt) : 0f;
        var grip = hand.FingerStep >= stepCount - 1 && hand.FingerProfile is { } was ? hand.FingerGrip * was[1] / HandShape.BodyGrip[1] : MouthGrip;

        // The fingers point in as the arm comes, as far as a mouth lets them: down into it from above, a little up from below; the palm faces the chin.
        var down = MathF.Atan2(-Vector3.Dot(comes, up), MathF.Max(Vector3.Dot(comes, into), 1e-4f));
        var tiltWant = Math.Clamp(down, -MouthUpMost * DeformMath.RadiansPerDegree, MouthDownMost * DeformMath.RadiansPerDegree);
        act.FingerTilt = float.IsFinite(act.FingerTilt) ? DeformMath.Ease(act.FingerTilt, tiltWant, ref act.FingerTiltVelocity, dt, 0.3f) : tiltWant;
        var (sin, cos) = MathF.SinCos(float.IsFinite(act.FingerTilt) ? act.FingerTilt : tiltWant);
        var fingers = into * cos - up * sin;
        var palm = -up * cos - into * sin;
        var across = Vector3.Cross(palm, fingers);

        var slantMost = MouthSlantMost * DeformMath.RadiansPerDegree;
        var slant = Math.Clamp(MathF.Atan2(Vector3.Dot(comes, across), MathF.Max(Vector3.Dot(comes, fingers), 1e-4f)), -slantMost, slantMost);
        act.FingerSlant = float.IsFinite(act.FingerSlant) ? DeformMath.Ease(act.FingerSlant, slant, ref act.FingerSlantVelocity, dt, 0.3f) : slant;
        var (slantSin, slantCos) = MathF.SinCos(float.IsFinite(act.FingerSlant) ? act.FingerSlant : 0f);
        fingers = fingers * slantCos + across * slantSin;
        across = Vector3.Cross(palm, fingers);

        // However they slant and bend, they pass between the lips at the mouth's middle: their tips go as far off that as they were last shown to be from where the fingers passed.
        var pad = HandGrip.PadShare * hand.PalmLength;
        // They lie under the upper lip, in the room the jaw makes by coming down, so that lip stays where it is.
        var rest0 = lips - up * (LowerLipBelow * size) - fingers * (0.6f * pad);
        var dip = act.FingerDipSet ? act.FingerDip : Vector2.Zero;
        var inside = lips - up * pad + into * (most * deep) + side * act.FingerAside + (side * dip.X + up * dip.Y) * deep;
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
