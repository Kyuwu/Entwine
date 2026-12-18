using System;
using System.Numerics;

namespace Entwine.Intimate;

/// <summary> What a frame of <see cref="PaceHold"/> came to. </summary>
internal enum PaceHoldChange
{
    None,

    /// <summary> The pace let go of the two: their speeds ease back to the game's own. </summary>
    LetGo,

    /// <summary> Back in, still and looping: the pace is on the two again. </summary>
    Again,
}

/// <summary> Decides whether the intimate pace controls both animations this frame.
/// Lets go when the plug is out, someone moves away or a looping emote ends; takes hold again when all is back. </summary>
internal sealed class PaceHold
{
    /// <summary> How long the plug may be out of its socket before the pace lets go, in seconds: a few frames, so a plug going over to the other socket is not out. </summary>
    public const float OutAfter = 0.1f;

    /// <summary> After Line up let go because one of the two moved away: how long the pace stays off at least, in seconds. </summary>
    public const float MovedFor = 1f;

    /// <summary> True while the pace is on the two. </summary>
    public bool Held { get; private set; }

    /// <summary> Why it let go last, in a word or two for the log. </summary>
    public string Why { get; private set; } = string.Empty;

    /// <summary> How long it has held, or been let go, on end, in seconds. </summary>
    public float For { get; private set; }

    private float outFor, movedFor;
    private bool on, ownLooped, partnerLooped;

    /// <summary> Line up let go because one of the two moved away. </summary>
    public void Moved()
    {
        if (on)
            movedFor = MovedFor;
    }

    public void Reset()
    {
        Held = on = ownLooped = partnerLooped = false;
        outFor = movedFor = For = 0f;
        Why = string.Empty;
    }

    /// <summary> One frame: whether intimate mode is on, whether the plug is still in a socket of the other (at any depth), and the two as the game has them. </summary>
    public PaceHoldChange Step(bool active, bool joined, in PaceTarget own, in PaceTarget partner, float dt)
    {
        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) : 0f;
        if (!active)
        {
            Reset();
            return PaceHoldChange.None;
        }

        var first = !on;
        var was = Held;
        on = true;
        ownLooped |= own.LoopsNow;
        partnerLooped |= partner.LoopsNow;
        outFor = joined ? 0f : outFor + dt;
        movedFor = MathF.Max(0f, movedFor - dt);

        var why = outFor > OutAfter ? "out"
            : own.Moving || partner.Moving ? "walking"
            : movedFor > 0f ? "moved away"
            : Stopped(ownLooped, own) || Stopped(partnerLooped, partner) ? "the emote is over"
            : string.Empty;

        Held = why.Length == 0;
        if (first ? Held : Held == was)
        {
            For += dt;
            return PaceHoldChange.None;
        }

        For = 0f;
        if (Held)
            return PaceHoldChange.Again;

        Why = why;
        return PaceHoldChange.LetGo;
    }

    /// <summary> A loop it played is over, while it is drawn: one that is drawn anew for a moment has not stopped. </summary>
    private static bool Stopped(bool looped, in PaceTarget target) => looped && !target.LoopsNow && target.Character != 0;

    /// <summary> One of the two as the speed writer is to have it this frame: while the pace is let go it plays at the game's own speed. </summary>
    public PaceTarget Apply(in PaceTarget target) => Held ? target : target with { Loops = false };
}

/// <summary> Whether a character walks or runs, from where the game has it frame by frame. One step, as when it sits down or is drawn anew, is not walking; nor is a jump of many metres. </summary>
internal sealed class MoveWatch
{
    /// <summary> Faster than this over the ground, in metres a second, it moves: the game walks at 2.4 and runs at 6. </summary>
    public const float Fast = 0.8f;

    /// <summary> Faster than this it did not walk there (a teleport, a zone line). </summary>
    public const float Jump = 40f;

    /// <summary> How long one look at its speed takes, in seconds; how many fast ones in a row count as moving; and how long it has to be slow to count as standing again, in seconds. </summary>
    public const float Window = 0.08f, StopAfter = 0.3f;

    public const int FastWindows = 2;

    private Vector3 from;
    private bool known;
    private float into, slowFor;
    private int fast;

    /// <summary> True while it walks or runs. </summary>
    public bool Moving { get; private set; }

    /// <summary> One frame, with where the game has it (NaN while it is not there). </summary>
    public bool Step(Vector3 place, float dt)
    {
        if (!float.IsFinite(place.X + place.Y + place.Z))
        {
            Reset();
            return false;
        }

        if (!known)
        {
            (from, known, into) = (place, true, 0f);
            return Moving;
        }

        if (!(dt > 0f) || !float.IsFinite(dt))
            return Moving;

        into += MathF.Min(dt, 0.25f);
        if (into < Window)
            return Moving;

        var step = place - from;
        step.Y = 0f;
        var speed = step.Length() / into;
        var took = into;
        (from, into) = (place, 0f);

        if (speed > Fast && speed <= Jump)
        {
            fast++;
            slowFor = 0f;
        }
        else
        {
            fast = 0;
            slowFor += took;
        }

        if (!Moving && fast >= FastWindows)
            Moving = true;
        else if (Moving && slowFor >= StopAfter)
            Moving = false;
        return Moving;
    }

    public void Reset()
    {
        known = Moving = false;
        into = slowFor = 0f;
        fast = 0;
    }
}
