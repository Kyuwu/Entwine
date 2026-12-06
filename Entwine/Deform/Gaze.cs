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
/// <param name="Chest"> The upper body the head sits on: what the head's turn is counted from, and limited against. </param>
/// <param name="HeadForward"> The way the face points. </param>
/// <param name="HeadUp"> The way the top of the head points. </param>
/// <param name="Head"> Where the head bone is: what the head turns about. </param>
/// <param name="Eyes"> Where the eyes are. </param>
/// <param name="Target"> What to look at. </param>
internal readonly record struct GazeInput(GazeFrame Chest, Vector3 HeadForward, Vector3 HeadUp, Vector3 Head, Vector3 Eyes, Vector3 Target);

/// <summary>
/// The turns that make a character look at its target, as rotations in model space, each about its own bone: first
/// the upper body about the chest bone, then the neck, then the head (each on top of the ones before, so the three
/// together turn the face by all of them), and the eyes about themselves on top of that.
/// </summary>
internal readonly record struct GazeTurn(Quaternion Body, Quaternion Neck, Quaternion Head, Quaternion Eyes)
{
    public static readonly GazeTurn None = new(Quaternion.Identity, Quaternion.Identity, Quaternion.Identity, Quaternion.Identity);

    public bool IsNone => Body.IsIdentity && Neck.IsIdentity && Head.IsIdentity && Eyes.IsIdentity;
}

/// <summary> How far a character's look has gone, kept between frames so it turns smoothly. </summary>
internal sealed class GazeState
{
    /// <summary> How much of the look is on, 0 to 1, eased. </summary>
    public float Weight, WeightVelocity;

    /// <summary> Where it looks, as angles from the chest's own front in radians (yaw to its left, pitch up), eased and within what a neck does. </summary>
    public float Yaw, Pitch, YawVelocity, PitchVelocity;

    /// <summary> For the log: where the target is, by the same angles, before any limit. </summary>
    public float TargetYaw, TargetPitch;

    /// <summary> For the log: looking was said to have begun. </summary>
    public bool Told;

    public void Reset()
    {
        Weight = WeightVelocity = Yaw = Pitch = YawVelocity = PitchVelocity = TargetYaw = TargetPitch = 0f;
        Told = false;
    }
}

/// <summary>
/// Looking at somebody: the head turns toward them, the eyes go the rest of the way, and when they stand far to one
/// side the upper body comes round a little as well. All of it is worked out from the pose as the animation left it
/// this frame, as angles against the chest, so it holds in any pose, seated and lying too; it is limited to what a
/// neck and a pair of eyes can do, lets go of somebody who stands behind, and comes on, follows and goes back
/// smoothly. Plain arithmetic, so the offline checks run it as it is.
///
/// The game's own bones, read from its skeleton files (the same for every race): a spine bone has its own +X along
/// the spine (up), +Y to the front and +Z to the body's left; the head bone (j_kao) has its own +X to the front, -Y
/// up and +Z to the left.
/// </summary>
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

    /// <summary> As far as the eyes turn in the head, in radians. </summary>
    public const float EyeYawMost = 20f * Degrees, EyePitchMost = 12f * Degrees;

    /// <summary> How long the look takes to come on or go, to follow a target that moves, in seconds; and the fastest the head ever turns, in radians a second. </summary>
    public const float WeightTime = 0.45f, FollowTime = 0.3f, Fastest = 200f * Degrees;

    /// <summary> The upper body's directions, from a spine bone's rotation in model space. </summary>
    public static GazeFrame ChestFrame(Quaternion spine)
        => new(Vector3.Transform(Vector3.UnitY, spine), Vector3.Transform(Vector3.UnitX, spine), Vector3.Transform(Vector3.UnitZ, spine));

    /// <summary> The way the face points, from the head bone's rotation in model space. </summary>
    public static Vector3 HeadForward(Quaternion head) => Vector3.Transform(Vector3.UnitX, head);

    /// <summary> The way the top of the head points, from the head bone's rotation in model space. </summary>
    public static Vector3 HeadUp(Quaternion head) => Vector3.Transform(-Vector3.UnitY, head);

    /// <summary> A direction as angles against a frame: yaw to its left and pitch up, in radians. Zero for no direction. </summary>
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

    /// <summary>
    /// One frame of looking. <paramref name="wanted"/> is whether the character is to look at its target at all; how
    /// much it does also goes by where the target is (see <see cref="Attention"/>), and by <paramref name="most"/>,
    /// which whoever calls uses to take the look away for a while (in a hug, which turns the head itself).
    /// </summary>
    public static GazeTurn Step(GazeState state, in GazeInput input, bool wanted, float most, float dt)
    {
        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.1f) : 0f;
        var headOk = IsFinite(input.HeadForward) && input.HeadForward.LengthSquared() > 0.25f;
        var shown = headOk ? Vector3.Normalize(input.HeadForward) : Vector3.UnitZ;
        var (shownYaw, shownPitch) = Angles(input.Chest, shown);

        // The eyes go round with the head: the target is looked at from where they are once the head has turned,
        // as far as it had the frame before, so that the look ends on the target and not a little beside it.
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
            // Not looking yet: it starts out toward where the target is, and only how much it looks comes on.
            (state.Yaw, state.Pitch, state.YawVelocity, state.PitchVelocity) = (wantYaw, wantPitch, 0f, 0f);
        }
        else if (valid)
        {
            state.Yaw = Toward(state.Yaw, wantYaw, ref state.YawVelocity, dt);
            state.Pitch = Toward(state.Pitch, wantPitch, ref state.PitchVelocity, dt);
        }

        // How much it looks comes on and goes eased, and never so fast that the head would turn faster than a head does.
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

        // Where the face points as the animation has it, and where it is to point: part of the way from the one to
        // the other, by how much the look is on. So with the look off the head is the animation's own.
        var yaw = shownYaw + (state.Yaw - shownYaw) * state.Weight;
        var pitch = shownPitch + (state.Pitch - shownPitch) * state.Weight;
        var wantedForward = Direction(input.Chest, yaw, pitch);

        // The upper body first, about its own up; the head goes round with it.
        var bodyYaw = BodyYaw(state.Yaw) * state.Weight;
        var body = MathF.Abs(bodyYaw) > 1e-5f ? Quaternion.CreateFromAxisAngle(input.Chest.Up, bodyYaw) : Quaternion.Identity;
        var carried = Vector3.Normalize(Vector3.Transform(shown, body));

        // Then neck and head share what is left.
        var rest = DeformMath.FromTo(carried, wantedForward);
        var neck = Quaternion.Normalize(Quaternion.Slerp(Quaternion.Identity, rest, NeckShare));
        var head = Quaternion.Normalize(rest * Quaternion.Conjugate(neck));

        // The eyes go the rest of the way to the target itself, as far as eyes turn in a head.
        var eyes = Quaternion.Identity;
        if (valid)
        {
            var up = Vector3.Transform(Vector3.Transform(input.HeadUp, body), rest);
            var left = Vector3.Cross(up, wantedForward);
            if (left.LengthSquared() > 1e-6f && IsFinite(left))
            {
                left = Vector3.Normalize(left);
                var headFrame = new GazeFrame(wantedForward, Vector3.Normalize(Vector3.Cross(wantedForward, left)), left);
                var (eyeYaw, eyePitch) = Angles(headFrame, toTarget);
                eyeYaw = Math.Clamp(eyeYaw, -EyeYawMost, EyeYawMost) * state.Weight;
                eyePitch = Math.Clamp(eyePitch, -EyePitchMost, EyePitchMost) * state.Weight;
                eyes = DeformMath.FromTo(wantedForward, Direction(headFrame, eyeYaw, eyePitch));
            }
        }

        return new GazeTurn(body, neck, head, eyes);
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
