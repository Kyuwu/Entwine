using System;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> The directions a part of a body faces, as unit vectors in the character's own model space. </summary>
internal readonly record struct GazeFrame(Vector3 Forward, Vector3 Up, Vector3 Left)
{
    /// <summary> The body as a whole: the game's characters face +Z, with +Y up and +X to their left. </summary>
    public static readonly GazeFrame Model = new(Vector3.UnitZ, Vector3.UnitY, Vector3.UnitX);
}

/// <summary> What a character that looks at something has to go by this frame, all in its own model space, from its pose as the animation left it. </summary>
/// <param name="Laid"> The body is in an animation laid on it: then the look is only ever a turn away from how that holds the head (<see cref="Gaze.LaidMost"/>), whatever the chest does. </param>
/// <param name="Shoulders"> The way the bone the neck hangs on faces; where that is not known, nothing, and the chest's is taken. </param>
internal readonly record struct GazeInput(GazeFrame Chest, Vector3 HeadForward, Vector3 HeadUp, Vector3 Head, Vector3 Eyes, Vector3 Target, bool Laid = false, Vector3 Shoulders = default);

/// <summary> The turns that make a character look at its target, as rotations in model space, each about its own bone. </summary>
/// <param name="Eyes"> The eyes' own turn on top of where the face points, as far as the look is on. </param>
/// <param name="EyeYaw"> Where the eyes look in the head once the look is fully on, as angles from the face's own front in radians (yaw to its left, pitch up). </param>
/// <param name="Share"> How much of that the eyes have, 0 to 1: at 1 they are there whatever else turned them. </param>
internal readonly record struct GazeTurn(Quaternion Body, Quaternion Neck, Quaternion Head, Quaternion Eyes, float EyeYaw = 0f, float EyePitch = 0f, float Share = 0f)
{
    public static readonly GazeTurn None = new(Quaternion.Identity, Quaternion.Identity, Quaternion.Identity, Quaternion.Identity);

    public bool IsNone => Body.IsIdentity && Neck.IsIdentity && Head.IsIdentity && Eyes.IsIdentity && !(Share > 0f);
}

/// <summary> How far a character's look has gone, kept between frames so it turns smoothly. </summary>
internal sealed class GazeState
{
    /// <summary> How much of the look is on, 0 to 1, eased. </summary>
    public float Weight, WeightVelocity;

    /// <summary> Where it looks, as angles from the chest's own front in radians (yaw to its left, pitch up), eased and within what a neck does. </summary>
    public float Yaw, Pitch, YawVelocity, PitchVelocity;

    /// <summary> For the log: where the target is, by the same angles, before any limit; and how far off the face it is as the animation has the head. </summary>
    public float TargetYaw, TargetPitch, TargetOff;

    /// <summary> In an animation laid on the body: which way it looks, in its own model space and eased, and how fast that still turns, in radians a second. </summary>
    public Vector3 Look;
    public float LookVelocity;

    /// <summary> Where the eyes look in the head, as the last frame that had somebody to look at left it (<see cref="GazeTurn.EyeYaw"/>); and how much of it they have this frame, until the
    /// engine has written them. </summary>
    public float EyeYaw, EyePitch, EyesShare;

    /// <summary> In an animation laid on the body: how far off the face the target is on the whole, the middle of where it has been over the last nod or so (<see cref="Offs"/>). A
    /// head that nods with every stroke has somebody at the edge of what it can look at nearer and further each time, and the look is not to come and go with that. </summary>
    public float OffSlow;
    public bool OffKnown;

    /// <summary> How far off the face the target has been at the least and at the most over the last <see cref="Gaze.LaidOffFor"/> seconds. One that goes behind the head takes the
    /// middle of that half way there at once; one that comes before the face, as far the other way. </summary>
    public readonly GazeWindow Offs = new(Gaze.LaidOffFor);

    /// <summary> And how near they are on the whole, in the body's own units, coming after how near they are slowly and how fast that changes: two faces a hand apart come nearer and
    /// go further with every stroke too. </summary>
    public float NearSlow, NearSlowVelocity;

    /// <summary> How much how near that is lets it look, at the least over the last <see cref="Gaze.LaidDipsFor"/> seconds: strokes that bring two faces nearer once in each would
    /// have the look come and go with every one, and by the least of them it stays as it is. And as little at once where they come right up against each other. </summary>
    public readonly GazeWindow Nears = new(Gaze.LaidDipsFor);

    /// <summary> The last frame it looked was in an animation laid on the body: where the head goes on from when that changes. </summary>
    public bool WasLaid;

    /// <summary> Come into an animation with the look on, or out of one: the turns the look had the frame before, and how much of them is left, 1 to 0. The head and the upper
    /// body go over from them softly, never in one frame. </summary>
    public Quaternion Carry = Quaternion.Identity, CarryBody = Quaternion.Identity;
    public float CarryLeft;

    /// <summary> For the log: looking was said to have begun; and that the eyes were said as the game had them. </summary>
    public bool Told, ToldEyes;

    /// <summary> Where the eyes of whom it looks at were last seen, in the world, and whose they are, and for how long they have not been seen since, in seconds: while the game draws
    /// that one anew the look stays on where they were, and does not glance up at where somebody standing there would have them. </summary>
    public Vector3 SeenEyes;
    public object? SeenWho;
    public float SeenAway;

    /// <summary> How long ago something was last in its mouth, in seconds: a stroke that takes the tip out of it for a moment does not have the look come on in between. </summary>
    public float MouthAgo = float.MaxValue;

    /// <summary> How far the eyes end where the look has them from straight ahead in the head, as in an animation laid on the body, 0 to 1 and eased, and how fast that changes; the
    /// rest of the way they go on top of what a face has them do, as in a pose of the body's own. Into an animation and out of one they go over from the one to the other softly. </summary>
    public float EyesWhole, EyesWholeVelocity;

    public void Reset()
    {
        Weight = WeightVelocity = Yaw = Pitch = YawVelocity = PitchVelocity = TargetYaw = TargetPitch = TargetOff = LookVelocity = EyeYaw = EyePitch = EyesShare = OffSlow = 0f;
        NearSlow = NearSlowVelocity = CarryLeft = EyesWhole = EyesWholeVelocity = SeenAway = 0f;
        MouthAgo = float.MaxValue;
        Offs.Reset(0f);
        Nears.Reset(0f);
        (Carry, CarryBody) = (Quaternion.Identity, Quaternion.Identity);
        (Look, SeenEyes, SeenWho, Root, ShownWas) = (Vector3.Zero, Vector3.Zero, null, Quaternion.Identity, Vector3.Zero);
        Told = ToldEyes = OffKnown = WasLaid = RootKnown = ShownKnown = false;
    }

    /// <summary> How the body's model space was turned in the world the last frame it looked, and whether that is known: what is kept in it is kept against the world. </summary>
    public Quaternion Root = Quaternion.Identity;
    public bool RootKnown;

    /// <summary> In an animation: which way the animation had the face the frame before, and whether that is known, for how fast it whips the head round (<see cref="Gaze.LaidWhipFrom"/>). </summary>
    public Vector3 ShownWas;
    public bool ShownKnown;

    /// <summary> The body's model space is turned so in the world now: its character may have turned, or the body inside it (see <see cref="PoseEditor.FaceAsBody"/>). The look keeps where it
    /// was in the world, and what it brought along into an animation with it; taken along, the head would swing off whom it looks at and come back half a second later. </summary>
    public void Turned(Quaternion root)
    {
        if (RootKnown)
            Stay(Quaternion.Normalize(Quaternion.Conjugate(root) * Root));
        (Root, RootKnown) = (root, float.IsFinite(root.X + root.Y + root.Z + root.W));
    }

    /// <summary> The model space this is kept in turns by <paramref name="stays"/>, the other way round: the look keeps where it was in the world, and what it brought along with it. </summary>
    public void Stay(Quaternion stays)
    {
        if (stays.IsIdentity || !float.IsFinite(stays.X + stays.Y + stays.Z + stays.W))
            return;

        (Look, ShownWas) = (Vector3.Transform(Look, stays), Vector3.Transform(ShownWas, stays));
        var back = Quaternion.Conjugate(stays);
        (Carry, CarryBody) = (Quaternion.Normalize(stays * Carry * back), Quaternion.Normalize(stays * CarryBody * back));
    }
}

/// <summary> The least and the most of something over the last few seconds, kept by the tenth of a second. What strokes bring nearer and take further again once in each has the same
/// least and most over the last of them, where it would come and go with every one. Nothing is made anew as it goes. </summary>
internal sealed class GazeWindow
{
    private const float Slot = 0.1f;
    private readonly float[] low, high;
    private int count, next;
    private float nowLow, nowHigh, since;

    public GazeWindow(float seconds)
    {
        var slots = Math.Max((int)MathF.Round(seconds / Slot), 1);
        (low, high) = (new float[slots], new float[slots]);
    }

    /// <summary> The least and the most over the time it keeps, this frame's with them. </summary>
    public float Low { get; private set; }
    public float High { get; private set; }

    /// <summary> Begins anew, from this value alone. </summary>
    public void Reset(float value)
    {
        value = float.IsFinite(value) ? value : 0f;
        (count, next, since, nowLow, nowHigh, Low, High) = (0, 0, 0f, value, value, value, value);
    }

    /// <summary> This frame's value, <paramref name="dt"/> seconds after the last. </summary>
    public void Add(float value, float dt)
    {
        if (!float.IsFinite(value))
            return;

        (nowLow, nowHigh) = (MathF.Min(nowLow, value), MathF.Max(nowHigh, value));
        var (least, most) = (nowLow, nowHigh);
        for (var i = 0; i < count; i++)
            (least, most) = (MathF.Min(least, low[i]), MathF.Max(most, high[i]));
        (Low, High) = (least, most);

        since += float.IsFinite(dt) ? MathF.Max(dt, 0f) : 0f;
        if (since < Slot)
            return;

        (low[next], high[next]) = (nowLow, nowHigh);
        next = (next + 1) % low.Length;
        count = Math.Min(count + 1, low.Length);
        (nowLow, nowHigh, since) = (value, value, 0f);
    }
}

/// <summary> Looking at somebody: the head turns toward them, the eyes go the rest of the way, and when they stand far to one side the upper body comes round a little as well. </summary>
internal static class Gaze
{
    private const float Degrees = MathF.PI / 180f;

    /// <summary> As far as the face turns to either side of the chest's front, and up and down from level, in radians. </summary>
    public const float YawMost = 68f * Degrees, PitchUpMost = 32f * Degrees, PitchDownMost = 28f * Degrees;

    /// <summary> Somebody further round than this is looked at less and less, and from <see cref="BehindTo"/> on not at all: they stand behind. </summary>
    public const float BehindFrom = 105f * Degrees, BehindTo = 140f * Degrees;

    /// <summary> Beyond this to one side the upper body comes round as well, by this share of the rest and no further than <see cref="BodyMost"/>. </summary>
    public const float BodyFrom = 35f * Degrees, BodyShare = 0.4f, BodyMost = 12f * Degrees;

    /// <summary> How much of the head's turn the neck does. </summary>
    public const float NeckShare = 0.4f;

    /// <summary> As far as the eyes turn in the head, in radians: to either side, up, and down. </summary>
    public const float EyeYawMost = 20f * Degrees, EyePitchMost = 12f * Degrees, EyeDownMost = 18f * Degrees;

    /// <summary> In an animation laid on the body the face turns no further than this from where the animation has it, in radians: the head is the animation's, and the look only a turn
    /// on top. Against the chest (<see cref="YawMost"/>) a curled back had the head wrenched by up to 108 degrees on real animations. </summary>
    public const float LaidMost = 30f * Degrees;

    /// <summary> And of the way to somebody the face goes this share: the eyes lead, as they do in a head that is busy with something else. </summary>
    public const float LaidShare = 0.65f;

    /// <summary> In one, eyes nearer than this to the eyes that look are looked at less and less, and from <see cref="LaidNearNone"/> on not at all, in the body's own measure: face to face
    /// the way to them swings by tens of degrees with every stroke, and a head that followed that would shake. </summary>
    public const float LaidNearFull = 0.30f, LaidNearNone = 0.14f;

    /// <summary> How far the face turns from where the animation has it for somebody this far off it, in radians. </summary>
    public static float LaidTurn(float off) => MathF.Min(MathF.Max(off, 0f) * LaidShare, LaidMost);

    /// <summary> In one, somebody further off the face than this is looked at less and less, and from <see cref="LaidOffTo"/> on not at all: head and eyes together would not get there. </summary>
    public const float LaidOffFrom = 60f * Degrees, LaidOffTo = 90f * Degrees;

    /// <summary> And how far off the face somebody is, for that, goes by the middle of where they have been over this long, in seconds (<see cref="GazeState.Offs"/>): a nod or two. A
    /// nod with every stroke has the same middle each time, where the look would come and go with every one. When the pose itself changes, as from one animation to the next,
    /// the middle goes half way to where they are at once: somebody behind the head by now is not looked at after, and somebody before the face is looked at at once. </summary>
    public const float LaidOffFor = 1.5f;

    /// <summary> But never further below the most of that time than a head nods to either side of where it is on the whole, in radians: somebody who goes behind the head is not looked
    /// at half way while the middle comes after them. </summary>
    public const float LaidOffSwing = 36f * Degrees;

    /// <summary> An animation that whips the head round faster than the first, as going into it or from one into the next, has nobody looked at meanwhile, all of it from the second, in
    /// radians a second. The look comes on once the head is the animation's own again, from where they are by then; it does not go after them through all of that. No nod is as fast. </summary>
    public const float LaidWhipFrom = 300f * Degrees, LaidWhipTo = 500f * Degrees;

    /// <summary> How near somebody is, for that, is taken over about this long, in seconds: a few strokes. </summary>
    public const float LaidNearTime = 2.2f;

    /// <summary> But never further from how near they are this frame than a stroke brings two faces, in the body's own units. </summary>
    public const float LaidNearNod = 0.05f;

    /// <summary> The face never goes further round against the shoulders than this for a look, in radians, where the animation has the head turned far already: a neck goes no
    /// further. What the animation itself has is left as it is. </summary>
    public const float LaidRound = 90f * Degrees;

    /// <summary> In one, the face turns for the look less and less as the way the look goes is further off it this frame than the first, and not at all at the second, in radians.
    /// A body that turns right round, as from one animation into the next, has the one it looks at pass behind its face for a moment, and a turn toward them would go over to
    /// the other side in one frame there: by then none of it is left. Over all of that way, so the look lets go as softly as a head that turns so fast can. </summary>
    public const float LaidBehindFrom = 90f * Degrees, LaidBehindTo = 180f * Degrees;

    /// <summary> How much of the turn for the look is left with the way it goes this far off the face this frame, in radians (<see cref="LaidBehindFrom"/>). </summary>
    public static float LaidBefore(float off) => 1f - DeformMath.SmoothStep(LaidBehindFrom, LaidBehindTo, off);

    /// <summary> In one, the look goes by the least that how near the other one is has let it over this long, in seconds (<see cref="GazeState.Nears"/>): so it is let as little at once
    /// where two faces come right up against each other, and only this much later more again. Strokes slower than this would still show. </summary>
    public const float LaidDipsFor = 2.8f;

    /// <summary> How long the head takes to go over from the look it had to the one it has, into an animation and out of one, in seconds. </summary>
    public const float CarryTime = 0.4f;

    /// <summary> How long the look takes to come on or go, to follow a target that moves, in seconds; and the fastest the head ever turns, in radians a second. </summary>
    public const float WeightTime = 0.45f, FollowTime = 0.3f, Fastest = 200f * Degrees;

    /// <summary> In an animation, the fastest the eyes turn in the head for a look while it is on, in radians a second: quick, as eyes are, but never from one side to the other in a
    /// frame, as where whom they look at comes out from behind the face on its other side. </summary>
    public const float EyesFastest = 400f * Degrees;

    /// <summary> The upper body's directions, from a spine bone's rotation in model space. </summary>
    public static GazeFrame ChestFrame(Quaternion spine)
        => new(Vector3.Transform(Vector3.UnitY, spine), Vector3.Transform(Vector3.UnitX, spine), Vector3.Transform(Vector3.UnitZ, spine));

    /// <summary> The way the face points, from the head bone's rotation in model space. </summary>
    public static Vector3 HeadForward(Quaternion head) => Vector3.Transform(Vector3.UnitX, head);

    /// <summary> The way the top of the head points, from the head bone's rotation in model space. </summary>
    public static Vector3 HeadUp(Quaternion head) => Vector3.Transform(-Vector3.UnitY, head);

    /// <summary> A direction as angles against a frame: yaw to its left and pitch up, in radians. </summary>
    public static (float Yaw, float Pitch) Angles(in GazeFrame frame, Vector3 direction)
    {
        var length = direction.Length();
        if (!(length > 1e-6f) || !float.IsFinite(length))
            return (0f, 0f);

        direction /= length;
        var forward = Vector3.Dot(direction, frame.Forward);
        var left = Vector3.Dot(direction, frame.Left);
        var up = Math.Clamp(Vector3.Dot(direction, frame.Up), -1f, 1f);
        return (MathF.Abs(forward) < 1e-6f && MathF.Abs(left) < 1e-6f ? 0f : MathF.Atan2(left, forward), MathF.Asin(up));
    }

    /// <summary> The direction with these angles against a frame. </summary>
    public static Vector3 Direction(in GazeFrame frame, float yaw, float pitch)
    {
        var flat = MathF.Cos(pitch);
        return Vector3.Normalize(frame.Forward * (flat * MathF.Cos(yaw)) + frame.Left * (flat * MathF.Sin(yaw)) + frame.Up * MathF.Sin(pitch));
    }

    /// <summary> How much somebody at this yaw is looked at: all the way in front and to the sides, not at all behind, and smoothly between. </summary>
    public static float Attention(float yaw) => 1f - DeformMath.SmoothStep(BehindFrom, BehindTo, MathF.Abs(yaw));

    /// <summary> Where the face can point for a target at these angles: no further than a neck turns. </summary>
    public static (float Yaw, float Pitch) Within(float yaw, float pitch)
        => (Math.Clamp(yaw, -YawMost, YawMost), Math.Clamp(pitch, -PitchDownMost, PitchUpMost));

    /// <summary> How far the upper body comes round for a face turned this far to one side, in radians, with its sign. </summary>
    public static float BodyYaw(float yaw)
        => MathF.Sign(yaw) * MathF.Min(MathF.Max(MathF.Abs(yaw) - BodyFrom, 0f) * BodyShare, BodyMost);

    /// <summary> The angle between two directions, in radians. </summary>
    public static float Between(Vector3 one, Vector3 other)
    {
        var (a, b) = (one.Length(), other.Length());
        return a > 1e-6f && b > 1e-6f && float.IsFinite(a) && float.IsFinite(b) ? MathF.Acos(Math.Clamp(Vector3.Dot(one, other) / (a * b), -1f, 1f)) : 0f;
    }

    /// <summary> How much somebody this far off the face is looked at by a body in an animation laid on it. </summary>
    public static float LaidAttention(float off) => 1f - DeformMath.SmoothStep(LaidOffFrom, LaidOffTo, MathF.Abs(off));

    /// <summary> Where the eyes look in a head that faces <paramref name="forward"/> with its top toward <paramref name="up"/>, for something that way: as angles in the head's own frame, within what
    /// eyes do. False where the head has no frame. </summary>
    public static bool EyeAngles(Vector3 up, Vector3 forward, Vector3 toTarget, out GazeFrame head, out float yaw, out float pitch)
    {
        (head, yaw, pitch) = (default, 0f, 0f);
        var left = Vector3.Cross(up, forward);
        if (!(left.LengthSquared() > 1e-6f) || !IsFinite(left) || !IsFinite(forward) || !(forward.LengthSquared() > 1e-6f))
            return false;

        forward = Vector3.Normalize(forward);
        left = Vector3.Normalize(left);
        head = new GazeFrame(forward, Vector3.Normalize(Vector3.Cross(forward, left)), left);
        (yaw, pitch) = Angles(head, toTarget);
        (yaw, pitch) = (Math.Clamp(yaw, -EyeYawMost, EyeYawMost), Math.Clamp(pitch, -EyeDownMost, EyePitchMost));
        return true;
    }

    /// <summary> The turn that takes eyes from straight ahead in a head to these angles in it (<see cref="GazeTurn.EyeYaw"/>), in the space the head's directions are given in. </summary>
    public static Quaternion EyesTurn(Vector3 up, Vector3 forward, float yaw, float pitch)
    {
        var left = Vector3.Cross(up, forward);
        if (!(left.LengthSquared() > 1e-6f) || !IsFinite(left) || !(forward.LengthSquared() > 1e-6f) || !float.IsFinite(yaw + pitch))
            return Quaternion.Identity;

        forward = Vector3.Normalize(forward);
        left = Vector3.Normalize(left);
        return DeformMath.FromTo(forward, Direction(new GazeFrame(forward, Vector3.Normalize(Vector3.Cross(forward, left)), left), yaw, pitch));
    }

    /// <summary> One frame of looking in an animation laid on the body: the face turns from where the animation has it toward the target, no further than <see cref="LaidMost"/>, and the eyes
    /// go the rest of the way. Nothing here goes by the chest: in a curled back the face can point anywhere against it. </summary>
    private static GazeTurn StepLaid(GazeState state, in GazeInput input, bool wanted, float most, float dt)
    {
        var headOk = IsFinite(input.HeadForward) && input.HeadForward.LengthSquared() > 0.25f;
        var shown = headOk ? Vector3.Normalize(input.HeadForward) : Vector3.UnitZ;
        var toTarget = input.Target - input.Eyes;
        var valid = wanted && headOk && toTarget.LengthSquared() > 1e-4f && IsFinite(toTarget);

        // Out of a pose of its own into an animation: what it looked by there says nothing here, and the look begins from where they are. But the head goes on from where
        // that look had it, and over to this one softly.
        if (!state.WasLaid)
        {
            (state.Carry, state.CarryBody, state.CarryLeft) = (Quaternion.Identity, Quaternion.Identity, 0f);
            if (headOk && state.Weight > 1e-4f && float.IsFinite(state.Yaw + state.Pitch))
            {
                var (shownYaw, shownPitch) = Angles(input.Chest, shown);
                var bodyYaw = BodyYaw(state.Yaw) * state.Weight;
                var turned = MathF.Abs(bodyYaw) > 1e-5f ? Quaternion.CreateFromAxisAngle(input.Chest.Up, bodyYaw) : Quaternion.Identity;
                var facedThen = Direction(input.Chest, shownYaw + (state.Yaw - shownYaw) * state.Weight, shownPitch + (state.Pitch - shownPitch) * state.Weight);
                var carry = DeformMath.FromTo(Vector3.Normalize(Vector3.Transform(shown, turned)), facedThen);
                if (float.IsFinite(carry.X + carry.Y + carry.Z + carry.W + turned.W))
                    (state.Carry, state.CarryBody, state.CarryLeft) = (carry, turned, 1f);
            }

            (state.Look, state.LookVelocity, state.OffKnown, state.WasLaid, state.ShownKnown) = (Vector3.Zero, 0f, false, true, false);
        }

        var aim = valid ? Vector3.Normalize(toTarget) : state.Look;
        var attention = 0f;
        if (valid)
        {
            (state.TargetYaw, state.TargetPitch) = Angles(input.Chest, toTarget);
            state.TargetOff = Between(shown, aim);
            var near = toTarget.Length();
            var fresh = !state.OffKnown || !float.IsFinite(state.NearSlow + state.NearSlowVelocity);
            if (fresh)
            {
                (state.NearSlow, state.NearSlowVelocity, state.OffKnown) = (near, 0f, true);
                state.Offs.Reset(state.TargetOff);
            }
            else
            {
                if (dt > 0f)
                    state.NearSlow = Math.Clamp(DeformMath.Ease(state.NearSlow, near, ref state.NearSlowVelocity, dt, LaidNearTime), near - LaidNearNod, near + LaidNearNod);
                state.Offs.Add(state.TargetOff, dt);
            }

            // How far off the face they are by the middle of the last nod or so, never far below the furthest of it; and how near they are by the least of it over the last few
            // strokes. What a hug, a kiss or an emote of its own asks goes on top, and comes and goes as softly as ever.
            state.OffSlow = MathF.Max(0.5f * (state.Offs.Low + state.Offs.High), state.Offs.High - LaidOffSwing);
            var lets = DeformMath.SmoothStep(LaidNearNone, LaidNearFull, state.NearSlow);
            if (fresh)
                state.Nears.Reset(lets);
            else
                state.Nears.Add(lets, dt);
            attention = LaidAttention(state.OffSlow) * state.Nears.Low * Math.Clamp(most, 0f, 1f);
        }
        else
        {
            state.OffKnown = false;
        }

        // While the animation whips the head round nobody is looked at, and as far as the look is not on yet the way to them goes along with them at once: once the head is still
        // again the look comes on from there, and does not go after them through all of it. A look that is on goes as softly as ever, or the head would jump with it.
        var whip = headOk && state.ShownKnown && dt > 0f ? DeformMath.SmoothStep(LaidWhipFrom, LaidWhipTo, Between(state.ShownWas, shown) / dt) : 0f;
        attention *= 1f - whip;
        (state.ShownWas, state.ShownKnown) = (shown, headOk);

        var known = IsFinite(state.Look) && state.Look.LengthSquared() > 0.25f;
        if (!known || (state.Weight <= 1e-4f && state.WeightVelocity == 0f))
        {
            (state.Look, state.LookVelocity) = (valid ? aim : Vector3.Zero, 0f);
        }
        else if (valid && dt > 0f)
        {
            var left = Between(state.Look, aim);
            var quick = whip * (1f - Math.Clamp(state.Weight, 0f, 1f));
            var (follows, fastestLook) = (FollowTime * (1f - quick), Fastest / MathF.Max(1f - quick, 0.05f));
            var next = MathF.Max(DeformMath.Ease(left, 0f, ref state.LookVelocity, dt, follows), 0f);
            if (left - next > fastestLook * dt)
            {
                next = left - fastestLook * dt;
                state.LookVelocity = MathF.Sign(state.LookVelocity) * MathF.Min(MathF.Abs(state.LookVelocity), fastestLook);
            }

            var round = Vector3.Cross(state.Look, aim);
            state.Look = left > 1e-5f && round.LengthSquared() > 1e-12f
                ? Vector3.Normalize(Vector3.Transform(state.Look, Quaternion.CreateFromAxisAngle(Vector3.Normalize(round), left - next)))
                : aim;
        }

        known = IsFinite(state.Look) && state.Look.LengthSquared() > 0.25f;
        var off = known ? Between(shown, state.Look) : 0f;
        var before = state.Weight;
        var eased = Math.Clamp(DeformMath.Ease(before, attention, ref state.WeightVelocity, dt, WeightTime), 0f, 1f);
        var fastest = Fastest / MathF.Max(LaidTurn(off), 0.02f);
        if (MathF.Abs(eased - before) > fastest * dt)
        {
            eased = before + MathF.Sign(eased - before) * fastest * dt;
            state.WeightVelocity = MathF.Sign(state.WeightVelocity) * MathF.Min(MathF.Abs(state.WeightVelocity), fastest);
        }

        // What it brought along of the look before is not cut off with the look itself: it goes over to nothing as softly.
        var carries = state.CarryLeft > 0f && headOk;
        state.Weight = carries ? MathF.Max(eased, 2e-4f) : eased;
        if (state.Weight <= 1e-4f)
        {
            if (attention <= 0f)
                state.Weight = state.WeightVelocity = 0f;
            return GazeTurn.None;
        }

        if (!headOk || (!known && !carries))
            return GazeTurn.None;

        // Somebody that this frame is behind the face, as for a moment where the body turns right round into the next animation, is turned toward the less the further behind:
        // the way round to them would go over to the other side there in one frame.
        var by = known ? LaidTurn(off) * state.Weight * LaidBefore(off) : 0f;
        var about = known ? Vector3.Cross(shown, state.Look) : Vector3.Zero;
        var rest = by > 1e-5f && about.LengthSquared() > 1e-12f ? Quaternion.CreateFromAxisAngle(Vector3.Normalize(about), by) : Quaternion.Identity;

        // Never further round against the shoulders than a neck goes: an animation that has the head over the shoulder already gets less of it, and the eyes the more.
        var shoulders = IsFinite(input.Shoulders) && input.Shoulders.LengthSquared() > 0.25f ? input.Shoulders : input.Chest.Forward;
        if (!rest.IsIdentity && IsFinite(shoulders) && shoulders.LengthSquared() > 0.25f)
            rest = WithinRound(rest, shown, Vector3.Normalize(shoulders));

        var body = Quaternion.Identity;
        if (carries)
        {
            var left = DeformMath.SmoothStep(0f, 1f, state.CarryLeft);
            (body, rest) = (Quaternion.Normalize(Quaternion.Slerp(Quaternion.Identity, state.CarryBody, left)), Quaternion.Normalize(Quaternion.Slerp(rest, state.Carry, left)));
            state.CarryLeft = dt > 0f ? MathF.Max(state.CarryLeft - dt / CarryTime, 0f) : state.CarryLeft;
        }

        var faced = Vector3.Normalize(Vector3.Transform(Vector3.Transform(shown, body), rest));
        var neck = Quaternion.Normalize(Quaternion.Slerp(Quaternion.Identity, rest, NeckShare));
        var head = Quaternion.Normalize(rest * Quaternion.Conjugate(neck));

        // The eyes go round with the head: from where they are then. Somebody behind the face is no way for them to go: as far to one side as eyes go, and as far to the other in the
        // next frame where that one passes behind. They keep where they looked, as with nobody to look at.
        var up = Vector3.Transform(Vector3.Transform(input.HeadUp, body), rest);
        var eyesAt = IsFinite(input.Head) && IsFinite(input.Eyes) ? input.Head + Vector3.Transform(input.Eyes - input.Head, rest) : input.Eyes;
        if (valid && Between(faced, input.Target - eyesAt) < LaidBehindFrom && EyeAngles(up, faced, input.Target - eyesAt, out _, out var eyeYaw, out var eyePitch))
        {
            var swing = EyesFastest * dt;
            (state.EyeYaw, state.EyePitch) = dt > 0f && state.Weight > 0.05f && float.IsFinite(state.EyeYaw + state.EyePitch)
                ? (state.EyeYaw + Math.Clamp(eyeYaw - state.EyeYaw, -swing, swing), state.EyePitch + Math.Clamp(eyePitch - state.EyePitch, -swing, swing))
                : (eyeYaw, eyePitch);
        }

        return new GazeTurn(body, neck, head, EyesTurn(up, faced, state.EyeYaw * state.Weight, state.EyePitch * state.Weight), state.EyeYaw, state.EyePitch, state.Weight);
    }

    /// <summary> A turn of the face from <paramref name="shown"/>, held back as far as it would take the face further round against <paramref name="ahead"/>, the way the shoulders face, than
    /// <see cref="LaidRound"/>, or than the animation has it where that is further already. Only that much goes, toward <paramref name="ahead"/>: what the turn does to the side stays. It
    /// goes by the pose of this frame and by nothing kept, so a head that the animation nods past there and back is held back as smoothly as it nods: never all of the look at once,
    /// as when the whole turn was let go of for a degree of it. </summary>
    internal static Quaternion WithinRound(Quaternion rest, Vector3 shown, Vector3 ahead)
    {
        var turned = Vector3.Transform(shown, rest);
        if (!IsFinite(turned) || !(turned.LengthSquared() > 0.25f))
            return Quaternion.Identity;

        turned = Vector3.Normalize(turned);
        var (most, round) = (MathF.Max(LaidRound, Between(ahead, shown)), Between(ahead, turned));
        if (!(round > most))
            return rest;

        // Turned back toward the shoulders' front by what is too far: about the line square to both.
        var back = Vector3.Cross(turned, ahead);
        if (!(back.LengthSquared() > 1e-10f) || !IsFinite(back))
            return Quaternion.Identity;

        var held = Vector3.Normalize(Vector3.Transform(turned, Quaternion.CreateFromAxisAngle(Vector3.Normalize(back), round - most)));
        var made = DeformMath.FromToExact(shown, held);
        return float.IsFinite(made.X + made.Y + made.Z + made.W) ? made : Quaternion.Identity;
    }

    /// <summary> One frame of looking. </summary>
    public static GazeTurn Step(GazeState state, in GazeInput input, bool wanted, float most, float dt)
    {
        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.1f) : 0f;
        if (input.Laid)
            return StepLaid(state, input, wanted, most, dt);

        var headOk = IsFinite(input.HeadForward) && input.HeadForward.LengthSquared() > 0.25f;
        var shown = headOk ? Vector3.Normalize(input.HeadForward) : Vector3.UnitZ;
        var (shownYaw, shownPitch) = Angles(input.Chest, shown);

        // Out of an animation with the look still on: the head goes on from where it faced there, and not from straight ahead of the chest. The upper body, which that
        // look never turned, comes round softly.
        state.ShownKnown = false;
        if (state.WasLaid)
        {
            (state.WasLaid, state.CarryLeft) = (false, 0f);
            if (headOk && state.Weight > 1e-4f)
            {
                var facedThen = shown;
                if (IsFinite(state.Look) && state.Look.LengthSquared() > 0.25f && Vector3.Cross(shown, state.Look) is var round && round.LengthSquared() > 1e-12f)
                    facedThen = Vector3.Transform(shown, Quaternion.CreateFromAxisAngle(Vector3.Normalize(round), LaidTurn(Between(shown, state.Look)) * state.Weight));

                // So that as much of it as is on gives that face again.
                var (thenYaw, thenPitch) = Angles(input.Chest, facedThen);
                var across = MathF.IEEERemainder(thenYaw - shownYaw, MathF.Tau);
                (state.Yaw, state.Pitch) = (shownYaw + across / state.Weight, shownPitch + (thenPitch - shownPitch) / state.Weight);
                if (!float.IsFinite(state.Yaw + state.Pitch))
                    (state.Yaw, state.Pitch) = (shownYaw, shownPitch);
                (state.YawVelocity, state.PitchVelocity, state.CarryLeft) = (0f, 0f, 1f);
            }
        }

        var eyesAt = input.Eyes;
        if (headOk && state.Weight > 1e-4f && IsFinite(input.Head) && IsFinite(input.Eyes))
        {
            var facedBefore = Direction(input.Chest, shownYaw + (state.Yaw - shownYaw) * state.Weight, shownPitch + (state.Pitch - shownPitch) * state.Weight);
            eyesAt = input.Head + Vector3.Transform(input.Eyes - input.Head, DeformMath.FromTo(shown, facedBefore));
        }

        var toTarget = input.Target - eyesAt;
        var valid = wanted && headOk && toTarget.LengthSquared() > 1e-4f && IsFinite(toTarget);

        var (targetYaw, targetPitch) = valid ? Angles(input.Chest, toTarget) : (state.Yaw, state.Pitch);
        if (valid)
            (state.TargetYaw, state.TargetPitch) = (targetYaw, targetPitch);

        var (wantYaw, wantPitch) = Within(targetYaw, targetPitch);
        var attention = valid ? Attention(targetYaw) * Math.Clamp(most, 0f, 1f) : 0f;

        if (state.Weight <= 1e-4f && state.WeightVelocity == 0f)
        {
            (state.Yaw, state.Pitch, state.YawVelocity, state.PitchVelocity) = (wantYaw, wantPitch, 0f, 0f);
        }
        else if (valid)
        {
            state.Yaw = Toward(state.Yaw, wantYaw, ref state.YawVelocity, dt);
            state.Pitch = Toward(state.Pitch, wantPitch, ref state.PitchVelocity, dt);
        }

        var before = state.Weight;
        var eased = Math.Clamp(DeformMath.Ease(before, attention, ref state.WeightVelocity, dt, WeightTime), 0f, 1f);
        var span = MathF.Max(MathF.Sqrt((state.Yaw - shownYaw) * (state.Yaw - shownYaw) + (state.Pitch - shownPitch) * (state.Pitch - shownPitch)), 0.02f);
        var fastest = Fastest / span;
        if (MathF.Abs(eased - before) > fastest * dt)
        {
            eased = before + MathF.Sign(eased - before) * fastest * dt;
            state.WeightVelocity = MathF.Sign(state.WeightVelocity) * MathF.Min(MathF.Abs(state.WeightVelocity), fastest);
        }

        state.Weight = eased;
        if (state.Weight <= 1e-4f)
        {
            if (attention <= 0f)
                state.Weight = state.WeightVelocity = 0f;
            return GazeTurn.None;
        }

        if (!headOk)
            return GazeTurn.None;

        var yaw = shownYaw + (state.Yaw - shownYaw) * state.Weight;
        var pitch = shownPitch + (state.Pitch - shownPitch) * state.Weight;
        var wantedForward = Direction(input.Chest, yaw, pitch);

        var bodyYaw = BodyYaw(state.Yaw) * state.Weight;
        if (state.CarryLeft > 0f)
        {
            bodyYaw *= 1f - DeformMath.SmoothStep(0f, 1f, state.CarryLeft);
            state.CarryLeft = dt > 0f ? MathF.Max(state.CarryLeft - dt / CarryTime, 0f) : state.CarryLeft;
        }

        var body = MathF.Abs(bodyYaw) > 1e-5f ? Quaternion.CreateFromAxisAngle(input.Chest.Up, bodyYaw) : Quaternion.Identity;
        var carried = Vector3.Normalize(Vector3.Transform(shown, body));

        var rest = DeformMath.FromTo(carried, wantedForward);
        var neck = Quaternion.Normalize(Quaternion.Slerp(Quaternion.Identity, rest, NeckShare));
        var head = Quaternion.Normalize(rest * Quaternion.Conjugate(neck));

        // With nobody to look at any more the eyes keep where they looked while the look goes: they do not jump back before the head does.
        var up = Vector3.Transform(Vector3.Transform(input.HeadUp, body), rest);
        if (valid && EyeAngles(up, wantedForward, toTarget, out _, out var eyeYaw, out var eyePitch))
            (state.EyeYaw, state.EyePitch) = (eyeYaw, eyePitch);

        return new GazeTurn(body, neck, head, EyesTurn(up, wantedForward, state.EyeYaw * state.Weight, state.EyePitch * state.Weight), state.EyeYaw, state.EyePitch, state.Weight);
    }

    /// <summary> An angle eased toward another, never faster than a head turns. </summary>
    private static float Toward(float now, float target, ref float velocity, float dt)
    {
        if (dt <= 0f)
            return now;

        var next = DeformMath.Ease(now, target, ref velocity, dt, FollowTime);
        var most = Fastest * dt;
        if (MathF.Abs(next - now) > most)
        {
            next = now + MathF.Sign(next - now) * most;
            velocity = MathF.Sign(velocity) * MathF.Min(MathF.Abs(velocity), Fastest);
        }

        return next;
    }

    private static bool IsFinite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
