using System;

namespace Entwine.Deform;

/// <summary> One body's main looping animation, as the game has it this frame. </summary>
internal readonly record struct LoopClock(nint Control, ushort Timeline, float Time, float Start, float End, float Rate)
{
    public static readonly LoopClock None = default;

    /// <summary> How long one time round the loop is, in seconds. </summary>
    public float Period => End - Start;

    /// <summary> A clock that can be taken as it is: there, a loop of a sane length, and a time inside it. </summary>
    public bool Valid => Control != 0 && LoopMath.Sane(this);
}

/// <summary> The maths of two loops: wrapping, how far apart, and where the one that follows is to go. </summary>
internal static class LoopMath
{
    /// <summary> The shortest and the longest loop taken, in seconds: below a quarter of a second it is no loop worth putting in step, and over ten minutes no loop at all. </summary>
    public const float ShortestLoop = 0.25f, LongestLoop = 600f;

    /// <summary> Two loops count as made for each other when they are as long as each other to within this, in seconds (one frame of an animation). </summary>
    public const float SameLength = 1f / 30f;

    /// <summary> How far apart in their loops two bodies may be and still count as in step, in seconds (two frames of an animation). </summary>
    public const float InStep = 1f / 15f;

    /// <summary> The fastest a loop is taken to play, either way: anything faster is no speed of the game's. </summary>
    public const float FastestRate = 4f;

    /// <summary> True for a clock whose numbers can be believed: finite, a loop of a sane length, the time inside it (by a frame), a sane speed. </summary>
    public static bool Sane(in LoopClock c)
        => float.IsFinite(c.Time) && float.IsFinite(c.Start) && float.IsFinite(c.End) && float.IsFinite(c.Rate)
           && c.Start >= 0f && c.Period >= ShortestLoop && c.Period <= LongestLoop
           && c.Time >= c.Start - SameLength && c.Time <= c.End + SameLength && MathF.Abs(c.Rate) <= FastestRate;

    /// <summary> A time this far into a loop of this length, taken round to between 0 and the length. </summary>
    public static float Wrap(float t, float period)
    {
        if (!(period > 0f) || !float.IsFinite(t))
            return 0f;

        var w = t % period;
        if (w < 0f)
            w += period;
        return w >= period ? 0f : w;
    }

    /// <summary> Where a clock is in its loop, from its start: between 0 and its period. </summary>
    public static float Phase(in LoopClock c) => Wrap(c.Time - c.Start, c.Period);

    /// <summary> The time in the animation for a body to be at this time of another's (absolute, in seconds), inside its own loop. </summary>
    public static float TimeFor(in LoopClock c, float absolute) => c.Start + Wrap(absolute - c.Start, c.Period);

    /// <summary> True when two loops are as long as each other, to within a frame. </summary>
    public static bool Matched(in LoopClock a, in LoopClock b) => MathF.Abs(a.Period - b.Period) <= SameLength;

    /// <summary> How far <paramref name="a"/> is ahead of <paramref name="b"/> in the animation, in seconds, the short way round the loop: below 0 for behind. </summary>
    public static float Ahead(in LoopClock a, in LoopClock b)
    {
        if (!Matched(a, b))
            return 0f;

        var period = a.Period;
        var d = (a.Time - b.Time) % period;
        if (d > 0.5f * period)
            d -= period;
        else if (d < -0.5f * period)
            d += period;
        return d;
    }

    /// <summary> True when two loops made for each other are in step, to within <see cref="InStep"/>. </summary>
    public static bool Together(in LoopClock a, in LoopClock b) => Matched(a, b) && MathF.Abs(Ahead(a, b)) <= InStep;

    /// <summary> Both loops start together: where each is to go, <paramref name="late"/> seconds after the moment they started (0 on the frame itself). </summary>
    public static (float A, float B) Restart(in LoopClock a, in LoopClock b, float late)
    {
        late = float.IsFinite(late) ? MathF.Max(late, 0f) : 0f;
        var from = MathF.Max(a.Start, b.Start);
        return (TimeFor(a, from + late * a.Rate), TimeFor(b, from + late * b.Rate));
    }

    /// <summary> One body follows another: where the follower is to go, to be at the leader's very frame of the animation. </summary>
    public static float Follow(in LoopClock leader, in LoopClock follower) => TimeFor(follower, leader.Time);
}

/// <summary> What a press heard from the partner's screen comes to (<see cref="SyncPress.Hear"/>). </summary>
internal enum SyncHeard
{
    /// <summary> Nothing new: no press, or one already heard. </summary>
    Nothing,

    /// <summary> A new press, fresh enough: the partner's body is to follow the user's loop on this screen too. </summary>
    Follow,

    /// <summary> A new press, but older than <see cref="Deform.ToolsWire.PressFresh"/>: nothing moves, the log says so once. </summary>
    TooOld,

    /// <summary> The first word from that screen: its last press only sets where counting starts. </summary>
    Started,
}

/// <summary> The presses of Sync with one partner: the user's own, numbered so the partner's screen knows each once, and the last one heard from the partner's screen. </summary>
internal sealed class SyncPress
{
    private const long Never = long.MinValue;

    /// <summary> The number of the user's last press with this partner; 0 for none yet (see ToolsWire.Next). </summary>
    public byte Number { get; private set; }

    /// <summary> When the user last pressed; none before the first. </summary>
    public long PressedAt { get; private set; } = Never;

    /// <summary> The number of the last press heard from the partner's screen; 0 for none. </summary>
    public byte Heard { get; private set; }

    /// <summary> The user pressed Sync. </summary>
    public void Press(long now)
    {
        Number = ToolsWire.Next(Number);
        PressedAt = now;
    }

    /// <summary> What to tell the partner right now: the last press's number and how many milliseconds ago it was, 0 to 65535. </summary>
    public (byte Number, int MsAgo) Share(long now)
        => Number == 0 ? ((byte)0, 0) : (Number, (int)Math.Clamp((now - PressedAt) / 1000, 0, ushort.MaxValue));

    /// <summary> What the partner's screen says of their last press. </summary>
    public SyncHeard Hear(byte number, int msAgo, bool first)
    {
        if (first)
            Heard = 0;
        if (number == 0 || !ToolsWire.Newer(number, Heard))
            return SyncHeard.Nothing;

        Heard = number;
        if (msAgo >= 0 && msAgo <= ToolsWire.PressFresh)
            return SyncHeard.Follow;
        return first ? SyncHeard.Started : SyncHeard.TooOld;
    }

    /// <summary> Back to nothing pressed and nothing heard. </summary>
    public void Reset()
    {
        Number = Heard = 0;
        PressedAt = Never;
    }
}

/// <summary> What keeping two loops together found this frame. </summary>
internal enum SyncKeep
{
    /// <summary> Nothing to do. </summary>
    Nothing,

    /// <summary> One of the two plays the same loop anew (a redraw, or it started it again): the partner is to be put back where the user is. </summary>
    Again,

    /// <summary> They have come apart by themselves (one plays faster than the other): said once. </summary>
    Apart,

    /// <summary> It is over: a loop changed, or a body has been gone too long. </summary>
    Over,
}

/// <summary> After a sync: keeps the two together. </summary>
internal sealed class SyncLock
{
    /// <summary> How long a body may be without its loop before this lets go, in seconds: a redraw takes under half a second. </summary>
    public const float GoneFor = 3f;

    /// <summary> How long the two have to be apart before that is said, in seconds. </summary>
    public const float ApartFor = 1f;

    public bool On { get; private set; }

    /// <summary> On <see cref="SyncKeep.Again"/>: true when it was the user's own loop that played anew, false for the partner's. </summary>
    public bool FirstAgain { get; private set; }

    /// <summary> Why it let go, in words for the log, on <see cref="SyncKeep.Over"/>. </summary>
    public string Why { get; private set; } = string.Empty;

    private nint controlA, controlB;
    private ushort timelineA, timelineB;
    private float endA, endB, goneFor, apartFor;
    private bool toldApart;

    /// <summary> The two were just put in step: from now on they are kept so. </summary>
    public void Hold(in LoopClock a, in LoopClock b)
    {
        On = true;
        (controlA, timelineA, endA) = (a.Control, a.Timeline, a.End);
        (controlB, timelineB, endB) = (b.Control, b.Timeline, b.End);
        goneFor = apartFor = 0f;
        toldApart = false;
        Why = string.Empty;
    }

    public void Release()
    {
        On = false;
        controlA = controlB = 0;
    }

    /// <summary> One frame, with both clocks as read this frame (<see cref="LoopClock.None"/> for a body without its loop). </summary>
    public SyncKeep Step(in LoopClock a, in LoopClock b, float dt)
    {
        if (!On)
            return SyncKeep.Nothing;

        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) : 0f;
        if (!a.Valid || !b.Valid)
        {
            goneFor += dt;
            if (goneFor <= GoneFor)
                return SyncKeep.Nothing;

            return Over(!a.Valid ? "your loop is gone" : "their loop is gone");
        }

        goneFor = 0f;

        if (a.Timeline != timelineA || MathF.Abs(a.End - endA) > LoopMath.SameLength)
            return Over($"your loop changed ({endA:F2} s to {a.End:F2} s)");
        if (b.Timeline != timelineB || MathF.Abs(b.End - endB) > LoopMath.SameLength)
            return Over($"their loop changed ({endB:F2} s to {b.End:F2} s)");

        var newA = a.Control != controlA;
        var newB = b.Control != controlB;
        if (newA || newB)
        {
            FirstAgain = newA && !newB;
            (controlA, controlB) = (a.Control, b.Control);
            apartFor = 0f;
            toldApart = false;
            return SyncKeep.Again;
        }

        if (LoopMath.Together(a, b))
        {
            apartFor = 0f;
            toldApart = false;
            return SyncKeep.Nothing;
        }

        apartFor += dt;
        if (apartFor < ApartFor || toldApart)
            return SyncKeep.Nothing;

        toldApart = true;
        return SyncKeep.Apart;
    }

    /// <summary> The partner was put back: the lock takes the two clocks as the ones to keep. </summary>
    public void Took(in LoopClock a, in LoopClock b) => (controlA, controlB) = (a.Control, b.Control);

    private SyncKeep Over(string why)
    {
        On = false;
        Why = why;
        return SyncKeep.Over;
    }
}
