using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> What a companion's host tells the engine about it, besides looking at the user (<see cref="Member.GazeAtLocal"/>). </summary>
internal sealed partial class Member
{
    /// <summary> Set by the host, from the game's main thread: its head leans into a hand that pets it (see <see cref="PetLean"/>). </summary>
    public volatile bool LeansIntoPets;

    /// <summary> Set by the host, from the game's main thread: it walks hand in hand with the user's own character. </summary>
    public volatile bool HandInHand;

    /// <summary> Set by the host with <see cref="HandInHand"/>: which side of the user it walks on, 1 their right, -1 their left, 0 not said. </summary>
    public volatile int HandInHandSide;

    /// <summary> How far its head leans into a petting hand. </summary>
    public readonly PetLeanState PetLean = new();
}

/// <summary> How far a head leans into a petting hand, kept between frames so it comes and goes smoothly. </summary>
internal sealed class PetLeanState
{
    /// <summary> How much of the lean is on, 0 to 1, eased, and how fast that changes. </summary>
    public float Weight, Velocity;

    /// <summary> How long it still leans after the hand last touched, in seconds. </summary>
    public float Linger;

    /// <summary> Toward where the hand is, from the head, in the body's own model space; zero until a hand touched. </summary>
    public Vector3 Toward;

    /// <summary> For the log: leaning was said to have begun. </summary>
    public bool Told;

    public void Reset()
    {
        Weight = Velocity = Linger = 0f;
        Toward = Vector3.Zero;
        Told = false;
    }
}

/// <summary> Leaning into a petting hand: the crown of the head tips toward the hand. </summary>
internal static class PetLean
{
    private const float Degrees = MathF.PI / 180f;

    /// <summary> As far as the head tips, in radians. </summary>
    public const float Most = 16f * Degrees;

    /// <summary> How much of it the neck does. </summary>
    public const float NeckShare = 0.4f;

    /// <summary> How long the lean takes to come on and to go, in seconds; and how long it stays after the hand last touched. </summary>
    public const float In = 0.22f, Out = 0.5f, Linger = 0.6f;

    /// <summary> The turn that tips the head's crown toward a hand, in model space, about the head. </summary>
    public static Quaternion Tilt(Vector3 headUp, Vector3 toward, float weight)
    {
        if (!(weight > 0f) || headUp.LengthSquared() < 1e-6f || toward.LengthSquared() < 1e-6f)
            return Quaternion.Identity;

        var up = Vector3.Normalize(headUp);
        var to = Vector3.Normalize(toward);
        var axis = Vector3.Cross(up, to);
        var sine = axis.Length();
        if (sine < 1e-3f || !float.IsFinite(sine))
            return Quaternion.Identity;

        var between = MathF.Atan2(sine, Vector3.Dot(up, to));
        var angle = MathF.Min(between, Most) * Math.Clamp(weight, 0f, 1f);
        return Quaternion.CreateFromAxisAngle(axis / sine, angle);
    }
}

internal sealed partial class LinkEngine
{
    /// <summary> Leans the heads of those whose host says so into a hand that pets them: from the moment the palm comes down until a moment after it lifts, eased in and out. </summary>
    private bool Leans(List<Member> members, bool enabled, float dt)
    {
        var on = false;
        foreach (var member in members)
        {
            var state = member.PetLean;
            if (!member.LeansIntoPets && state.Weight <= 0f)
            {
                state.Linger = 0f;
                continue;
            }

            var editor = member.Editor;
            var head = editor?.Find("j_kao") ?? BoneRef.None;
            if (editor == null || !member.Ready || !head.Valid || !editor.TryGet(head, out var headAt) || !headAt.IsFinite)
            {
                state.Reset();
                continue;
            }

            var petted = false;
            var point = Vector3.Zero;
            foreach (var other in members)
            {
                foreach (var hand in other.Hands)
                {
                    if (hand.Act is { Kind: ActKind.Tap } act && ReferenceEquals(act.Target, member) && act.Phase is ActPhase.Down or ActPhase.Stroke)
                        (petted, point) = (true, act.Point);
                }
            }

            if (petted && float.IsFinite(point.X + point.Y + point.Z))
            {
                state.Linger = PetLean.Linger;
                var toward = editor.ToModel(point) - headAt.Pos;
                if (toward.LengthSquared() > 1e-8f)
                    state.Toward = Vector3.Normalize(toward);
            }
            else
            {
                state.Linger = MathF.Max(0f, state.Linger - dt);
            }

            var wanted = enabled && member.LeansIntoPets && state.Linger > 0f && state.Toward != Vector3.Zero && !member.Emoting && MathF.Max(member.HugWeight, member.KissWeight) < 0.5f;
            state.Weight = Math.Clamp(DeformMath.Ease(state.Weight, wanted ? 1f : 0f, ref state.Velocity, dt, wanted ? PetLean.In : PetLean.Out), 0f, 1f);
            if (!wanted && state.Weight < 1e-3f)
            {
                if (state.Told)
                    Note?.Invoke($"{member.Label} leans back as before");
                state.Reset();
                continue;
            }

            on = true;
            if (wanted && !state.Told && state.Weight > 0.05f)
            {
                state.Told = true;
                Note?.Invoke($"{member.Label} leans its head into the hand that pets it");
            }

            var tilt = PetLean.Tilt(Gaze.HeadUp(headAt.Rot), state.Toward, state.Weight);
            if (tilt.IsIdentity)
                continue;

            var neckTurn = Quaternion.Normalize(Quaternion.Slerp(Quaternion.Identity, tilt, PetLean.NeckShare));
            var headTurn = Quaternion.Normalize(tilt * Quaternion.Conjugate(neckTurn));
            var neck = editor.Find("j_kubi");
            if (neck.Valid && editor.TryGet(neck, out var neckAt))
            {
                editor.MoveSubtree(neck, neckAt.Pos, neckAt.Pos, neckTurn, includeSelf: true, exclude: BoneRef.None);
                if (editor.TryGet(head, out var carried))
                    editor.MoveSubtree(head, carried.Pos, carried.Pos, headTurn, includeSelf: true, exclude: BoneRef.None);
            }
            else
            {
                editor.MoveSubtree(head, headAt.Pos, headAt.Pos, tilt, includeSelf: true, exclude: BoneRef.None);
            }
        }

        return on;
    }

    /// <summary> A hand of a companion that walks hand in hand with the user's own character, and one of the user's. </summary>
    internal static bool WalkHolds(HandState a, HandState b)
        => (a.Owner.HandInHand && b.Owner.IsLocal) || (b.Owner.HandInHand && a.Owner.IsLocal);

    /// <summary> How high a hand hangs, in world metres: its arm's reach below its shoulder, all but a little (<see cref="HangShare"/>). </summary>
    internal static float HangOf(HandState hand) => hand.ShoulderWorld.Y - hand.ReachWorld * HangShare;

    /// <summary> How much of its reach below its shoulder a hand hangs, an arm hanging almost straight. </summary>
    public const float HangShare = 0.9f;

    /// <summary> Two hands hanging no further apart in height than this, in metres, are held as two of a height. </summary>
    public const float HandsLevelWithin = 0.06f;

    /// <summary> How much further apart two walk hand in hand, in metres, whose hands hang <paramref name="handsApart"/> apart in height (any sign). </summary>
    internal static float MoreBeside(float handsApart, float lowerReach)
    {
        if (!float.IsFinite(handsApart + lowerReach) || !(lowerReach > 0.05f))
            return 0f;

        var arm = lowerReach * RaisedArm;
        var rise = MathF.Min(MathF.Abs(handsApart) - HandsLevelWithin, arm);
        if (rise <= 0f)
            return 0f;

        return MathF.Min(MathF.Sqrt(MathF.Max(0f, 2f * arm * rise - rise * rise)) * MoreShare, MoreMost);
    }

    /// <summary> How much of its reach an arm reaching up to a higher hand takes, nearly straight. </summary>
    public const float RaisedArm = 0.9f, MoreShare = 0.8f, MoreMost = 0.45f;

    /// <summary> A body as walking hand in hand goes by: how wide it is at the shoulders. </summary>
    internal static bool HandInHandBody(Member body, out float shoulders, out float hang, out float reach)
    {
        (shoulders, hang, reach) = (0f, 0f, 0f);
        HandState? one = null;
        foreach (var hand in body.Hands)
        {
            if (!hand.Standard || !hand.Found)
                continue;
            if (one == null)
            {
                one = hand;
                continue;
            }

            shoulders = Vector3.Distance(one.ShoulderWorld, hand.ShoulderWorld);
            hang = (HangOf(one) + HangOf(hand)) * 0.5f;
            reach = (one.ReachWorld + hand.ReachWorld) * 0.5f;
            return float.IsFinite(shoulders + hang + reach) && shoulders > 0f && reach > 0f;
        }

        return false;
    }
}
