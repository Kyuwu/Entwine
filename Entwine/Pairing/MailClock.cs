using System;

namespace Entwine.Pairing;

/// <summary> The time that goes into boxes for pairs: this computer's own, or the mailbox's when the two are too far apart. A computer whose clock is minutes off would else be believed by nobody.
/// It goes on by itself from there, so a clock that is set right meanwhile makes no jump. </summary>
internal sealed class MailClock(Func<long>? ticks = null, Func<long>? own = null)
{
    /// <summary> So far the computer's own clock may be off, in milliseconds: two who both are still believe each other (<see cref="PairLive.ClockSlack"/>). </summary>
    public const long Near = 20_000;

    /// <summary> Further off than a day the mailbox is not followed: it could else pass off old boxes as new ones. </summary>
    public const long Far = 86_400_000;

    private readonly object gate = new();
    private readonly Func<long> ticks = ticks ?? (() => Environment.TickCount64);
    private readonly Func<long> own = own ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    private (long Time, long Tick)? from;
    private long off;

    /// <summary> The time now, in milliseconds since 1970. </summary>
    public long Now
    {
        get
        {
            lock (gate)
                return NowLocked();
        }
    }

    /// <summary> How far this computer's own clock is ahead of the time gone by, in milliseconds; below zero it is behind, and 0 is near enough. </summary>
    public long Off
    {
        get
        {
            lock (gate)
                return off;
        }
    }

    /// <summary> An answer of the mailbox's came: this was its time then, null when it said none. </summary>
    public void Heard(DateTimeOffset? said)
    {
        lock (gate)
        {
            var mine = own();
            var theirs = said?.ToUnixTimeMilliseconds() ?? mine;
            if (Math.Abs(theirs - mine) > Far)
                theirs = mine;
            if (from != null && Math.Abs(theirs - NowLocked()) <= Near)
                return;

            var near = Math.Abs(theirs - mine) <= Near;
            (from, off) = ((near ? mine : theirs, ticks()), near ? 0 : mine - theirs);
        }
    }

    private long NowLocked() => from is { } since ? since.Time + (ticks() - since.Tick) : own();
}
