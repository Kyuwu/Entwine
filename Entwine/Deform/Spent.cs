using System;
using System.Numerics;

namespace Entwine.Deform;

internal sealed partial class Member
{
    /// <summary> It rests after a climax, held still where the last thrust ended (Anims.AnimLayer.Rests): worn out, and out of breath. Said every frame by whoever holds it. </summary>
    public bool Spent;

    /// <summary> How fast time goes for it meanwhile: 0 while group pose holds everything still, and then its breath is held too. </summary>
    public float SpentTime = 1f;
}

internal sealed partial class ReactState
{
    /// <summary> How worn out it is, 0 to 1, eased. </summary>
    public float Spent, SpentVelocity;

    /// <summary> How far the hips of the one whose plug is in are drawn back this frame while the two rest, in metres, eased (<see cref="LinkEngine.RestThrust"/>). </summary>
    public float RestBack, RestBackVelocity;

    /// <summary> How it breathes meanwhile, and how often it was worn out before: each time it breathes another way. </summary>
    public Breather Breath;
    public uint SpentTimes;

    /// <summary> How far something in the mouth, and a kiss, have the head meanwhile, 0 to 1, eased: neither comes or goes in one frame for what goes by it. </summary>
    public float MouthHeld, KissHeld, MouthHeldVelocity, KissHeldVelocity;
}

internal sealed partial class HandState
{
    /// <summary> How far this hand is kept where the pose has it while its body is worn out, 0 to 1: less and less once something has it, and slowly again after. </summary>
    public float Lies;
}

internal sealed partial class LinkEngine
{
    /// <summary> How long being worn out takes to come over a body as the two come to rest, and to leave it once they go on, in seconds. </summary>
    private const float SpentIn = 1.6f, SpentOut = 3f, GiverSlower = 0.87f;

    /// <summary> With a breath drawn all the way in, in degrees: the chest rises and the upper back with it, the shoulders go up, and the neck takes this share of what that turns the head by. </summary>
    public const float PantChest = 3.4f, PantUpper = 1.6f, PantShoulders = 4.5f;
    private const float PantNeck = 0.7f;

    /// <summary> And how far the upper body drifts meanwhile, slowly, in degrees: to one side, forward, and the head round and to one side. </summary>
    private const float DriftSide = 1.1f, DriftFore = 1.3f, DriftHead = 3.2f, DriftTilt = 2.2f;

    /// <summary> How far the head hangs and the upper back sags, in degrees, on a body that is upright or leans over: one that lies on its back has both on the ground. </summary>
    public const float SpentHead = 9f, SpentBack = 3f;

    /// <summary> With something in the mouth, or in a kiss, there is only this much of all that: the head stays where the other one is. </summary>
    private const float PantMouthFull = 0.25f;

    /// <summary> How long it takes until that counts and no longer does, and until a hand lies where the pose has it again after something had it, in seconds. </summary>
    private const float HeadHeldFor = 0.45f, HandLiesFor = 0.35f;

    /// <summary> A head this near to the lowest of its own knees, feet and hips lies on what the body lies on, and cannot sink; from so high on it hangs free. As shares of a leg's length. </summary>
    private const float HeadLies = 0.2f, HeadFree = 0.42f;

    /// <summary> How much of being worn out a body shows, 0 to 1: by its own "Climax" switch, and none on one that takes no part in adult content. </summary>
    private static float SpentShown(Member member)
        => member.NoAdult ? 0f : Math.Clamp(member.React.Spent, 0f, 1f) * member.React.ClimaxGate * member.React.ClimaxPart;

    /// <summary> How much of the worn-out face it makes, 0 to 1: none while the climax's own is still there. </summary>
    internal static float SpentFace(Member member)
        => member.React.Spent > 0f && member.Setup is { Faces: true, ClimaxFace: true } ? SpentShown(member) * (1f - Math.Clamp(member.React.Peak, 0f, 1f)) : 0f;

    /// <summary> While the two rest after a climax the one whose plug is in goes on a little: the hips draw back by this at the most and come in again, in metres. A small thrust every
    /// couple of seconds, no two quite alike (<see cref="Anims.LastThrust.Rocks"/>), by the round's own time, so both screens and whoever watches see the same. It comes in as the
    /// rest begins and the body gets worn out (<see cref="RestThrustIn"/> seconds), goes softly once the two go on (<see cref="RestThrustOut"/>), and whatever makes what is asked
    /// jump, the hips never go faster for it than a slow thrust does (<see cref="RestThrustFastest"/>, in metres a second).
    /// <para> By the hips and not by the animation's clock: going back on the clock by so little moved the plug by millimetres, and where the two skins press the other body's hips
    /// went along with most of that. This is no part of what the strokes are followed by (<see cref="HipsPush"/>), so nothing goes along with it: what is in slides out by it, and in. </para> </summary>
    public const float RestThrust = 0.022f;

    /// <summary> And never by more than this share of how deep the pose has it: what is only just in stays in, and is not drawn out and let in again with every turn. </summary>
    public const float RestThrustOfDepth = 0.35f;
    private const float RestThrustIn = 0.6f, RestThrustEase = 0.1f, RestThrustOut = 0.5f, RestThrustFastest = 0.08f;

    /// <summary> How far the hips of the one whose plug is in are to be drawn back now, in metres: nothing for one whose plug is not in, or kept out. </summary>
    private static float RestBackWanted(Member member, bool gives)
    {
        if (!gives || !member.Spent || member.NoAdult)
            return 0f;

        // How deep is by where the pose has it, which the hips' drawing back is no part of (SeeStroke), so the two do not chase each other.
        var (inIt, deep) = (0f, 0f);
        foreach (var plug in member.Plugs)
        {
            if (!plug.Found || plug.Target is not { } target || plug.IsTongue)
                continue;

            var share = Math.Clamp(plug.Weight, 0f, 1f) * (1f - Math.Clamp(plug.OutWeight, 0f, 1f));
            if (share > inIt)
                (inIt, deep) = (share, ReferenceEquals(target.Enter.Plug, plug) && target.Enter.PoseSeen ? target.Enter.PoseDepth : plug.Depth);
        }

        var far = MathF.Min(RestThrust, RestThrustOfDepth * MathF.Max(deep, 0f));
        var rested = member.Climax.RestFor;
        // Nothing of it through a one-off emote, as with all a climax does to a body; and no more of it than the body is worn out yet.
        var shows = Math.Clamp(member.Climax.Shown, 0f, 1f) * Math.Clamp(member.React.ClimaxGate, 0f, 1f) * DeformMath.SmoothStep(0f, 1f, member.React.Spent);
        var back = far * inIt * shows * (float)Anims.LastThrust.Rocks(rested) * DeformMath.SmoothStep(0f, RestThrustIn, rested);
        return float.IsFinite(back) ? MathF.Max(back, 0f) : 0f;
    }

    /// <summary> Each frame, before anything of it is written: how worn out it is, and its next breath. </summary>
    private static void SettleSpent(Member member, bool gives, float dt)
    {
        var react = member.React;
        var back = RestBackWanted(member, gives);
        if (back > 0f || react.RestBack > 0f)
        {
            // Time stands still for it only while it rests and group pose holds everything; going on from the rest it comes back in whatever the time was.
            var step = member.Spent ? dt * Math.Clamp(member.SpentTime, 0f, 1f) : dt;
            var next = DeformMath.Ease(react.RestBack, back, ref react.RestBackVelocity, step, member.Spent ? RestThrustEase : RestThrustOut);
            var most = RestThrustFastest * MathF.Max(step, 0f);
            if (MathF.Abs(next - react.RestBack) > most)
                (next, react.RestBackVelocity) = (react.RestBack + MathF.CopySign(most, next - react.RestBack), Math.Clamp(react.RestBackVelocity, -RestThrustFastest, RestThrustFastest));
            react.RestBack = next;
            if (!float.IsFinite(react.RestBack + react.RestBackVelocity) || (back <= 0f && react.RestBack < 1e-5f))
                react.RestBack = react.RestBackVelocity = 0f;
        }

        if (!member.Spent && react.Spent <= 0f)
            return;

        dt *= Math.Clamp(member.SpentTime, 0f, 1f);
        if (!(dt > 0f))
            return;

        var begins = react.Spent <= 0f;
        if (begins)
            (react.Breath, react.SpentVelocity) = (Breather.Begin(2 * react.SpentTimes++ + (gives ? 1u : 0u)), 0f);
        var (mouth, kiss) = (MouthFull(member) ? 1f : 0f, KissHasIt(member) ? 1f : 0f);
        if (begins)
            (react.MouthHeld, react.KissHeld, react.MouthHeldVelocity, react.KissHeldVelocity) = (mouth, kiss, 0f, 0f);
        react.MouthHeld = DeformMath.Ease(react.MouthHeld, mouth, ref react.MouthHeldVelocity, dt, HeadHeldFor);
        react.KissHeld = DeformMath.Ease(react.KissHeld, kiss, ref react.KissHeldVelocity, dt, HeadHeldFor);
        foreach (var hand in member.Hands)
        {
            var lies = member.HugWeight <= 0f && FreeHand(hand) ? 1f : 0f;
            hand.Lies = begins ? lies : lies > hand.Lies ? MathF.Min(hand.Lies + dt / HandLiesFor, 1f) : MathF.Max(hand.Lies - dt / HandLiesFor, lies);
        }

        react.Spent = Math.Clamp(DeformMath.Ease(react.Spent, member.Spent ? 1f : 0f, ref react.SpentVelocity, dt, member.Spent ? SpentIn : SpentOut), 0f, 1f);
        // The one whose plug is in breathes a little slower than the other one: the two are never in step.
        react.Breath.Step(gives ? GiverSlower * dt : dt);
        if (!member.Spent && react.Spent < 1e-3f || !float.IsFinite(react.Spent + react.SpentVelocity + react.Breath.Chest + react.Breath.Head))
            react.Spent = react.SpentVelocity = 0f;
    }

    /// <summary> Worn out: the chest and the shoulders heave, the head hangs and nods along, the upper back sags. All of it above the hips, so what is in stays as deep as it is; and the hands
    /// stay where they lie, on the other one or on the ground, with the arms giving for it. </summary>
    private static bool Pant(Member member, PoseEditor editor, in BodyFrame body)
    {
        var shown = SpentShown(member);
        if (shown <= 1e-4f)
            return false;

        var by = shown * Math.Clamp(member.Setup.ClimaxStrength, 0f, CharacterSetup.MaxClimaxStrength);
        var kissed = Math.Clamp(member.React.KissHeld, 0f, 1f);
        by *= 1f - (1f - PantMouthFull) * MathF.Max(kissed, Math.Clamp(member.React.MouthHeld, 0f, 1f));

        Span<Xform> lay = stackalloc Xform[2];
        Span<bool> stays = stackalloc bool[2];
        for (var i = 0; i < member.Hands.Count && i < 2; i++)
            stays[i] = member.Hands[i] is { Lies: > 0f, Standard: true, Found: true } hand && editor.TryGet(hand.End, out lay[i]);

        // The head hangs the way it is heavy: forward on a body that is upright or leans over, and not at all on one that lies on its back, or has its face down on something.
        var up = UnitOr(editor.DirectionToModel(Vector3.UnitY), Vector3.UnitY);
        var hangs = Math.Clamp(0.75f * MathF.Max(Vector3.Dot(body.Up, up), 0f) - 0.7f * Vector3.Dot(body.Front, up), 0f, 1f) * HeadHangsFree(member, editor, up) * (1f - Math.Clamp(member.Gaze.Weight, 0f, 1f));
        const float rad = DeformMath.RadiansPerDegree;
        ref readonly var breath = ref member.React.Breath;
        var (chest, upper, sags) = (PantChest * breath.Chest * by, PantUpper * breath.Shoulders * by, SpentBack * hangs * by);

        // Nobody holds a back quite still: it drifts, less on one that lies on something.
        var drifts = by * (0.35f + 0.65f * hangs);

        var spine = editor.Find("j_sebo_b").Valid ? "j_sebo_b" : "j_sebo_a";
        var top = editor.Find("j_sebo_c").Valid ? "j_sebo_c" : spine;
        var moved = TurnBone(editor, spine, body.Side, (DriftFore * breath.Sinks * drifts - chest) * rad);
        moved |= TurnBone(editor, spine, body.Front, DriftSide * breath.Leans * drifts * rad);
        moved |= TurnBone(editor, top, body.Side, (sags - upper) * rad);
        moved |= TurnBone(editor, "j_sako_l", body.Front, PantShoulders * breath.Shoulders * (1f + breath.Uneven) * by * rad);
        moved |= TurnBone(editor, "j_sako_r", body.Front, -PantShoulders * breath.Shoulders * (1f - breath.Uneven) * by * rad);

        // As the breath goes out the head sinks a little further, later than the chest does. It hangs to one side and then to the other, but in a kiss it stays where that has it.
        var nods = SpentHead * hangs * by * (1f - kissed) * (1f - 0.4f * breath.Head + 0.18f * breath.Sinks);
        moved |= TurnBone(editor, "j_kubi", body.Side, (nods + PantNeck * (chest + upper) - sags) * rad);
        moved |= TurnBone(editor, "j_kubi", body.Front, (DriftTilt * breath.Turns - 0.6f * DriftSide * breath.Leans) * drifts * (1f - kissed) * rad);
        moved |= TurnBone(editor, "j_kubi", body.Up, DriftHead * (0.7f * breath.Turns + 0.3f * breath.Leans) * drifts * (1f - kissed) * rad);
        for (var i = 0; i < member.Hands.Count && i < 2; i++)
        {
            if (stays[i])
                HandBack(member.Hands[i], editor, lay[i], MathF.Min(shown * 4f, 1f) * DeformMath.SmoothStep(0f, 1f, member.Hands[i].Lies));
        }

        return moved;
    }

    /// <summary> How freely the head hangs, 0 to 1, by how high the neck is over the lowest of the body's own hips, knees and feet: nothing for one that lies on its front, or kneels with its face
    /// down on what it kneels on. All of it where the legs are not known. </summary>
    private static float HeadHangsFree(Member member, PoseEditor editor, Vector3 up)
    {
        if (!BodyFrame.At(editor, "j_kubi", out var neck) || !BodyFrame.At(editor, "j_kosi", out var hips))
            return 1f;

        var (low, length) = (Vector3.Dot(hips, up), 0f);
        foreach (var foot in member.Feet)
        {
            if (!foot.Found || !foot.HasLeg)
                continue;

            low = MathF.Min(low, MathF.Min(Vector3.Dot(foot.RestLower.Pos, up), Vector3.Dot(foot.RestEnd.Pos, up)));
            length = MathF.Max(length, foot.Leg.Thigh + foot.Leg.Piece + foot.Leg.Shin);
        }

        return length > 1e-4f && float.IsFinite(low + length) ? DeformMath.SmoothStep(HeadLies, HeadFree, (Vector3.Dot(neck, up) - low) / length) : 1f;
    }

    /// <summary> Something is in its mouth, or on the way into it. </summary>
    private static bool MouthFull(Member member)
    {
        foreach (var socket in member.Sockets)
        {
            if (socket.Setup.Template == PartTemplates.Mouth && socket.Weight > 0f && socket.Enter is { Plug: not null, Active: true })
                return true;
        }

        return false;
    }
}
