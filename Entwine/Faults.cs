using System;
using System.Collections.Generic;

namespace Entwine;

/// <summary> Keeps a failure that may come back every frame, or every round with the mailbox, from filling the logs. </summary>
internal sealed class Faults
{
    /// <summary> How long the same failure is not said again, in milliseconds. </summary>
    public const long RepeatAfter = 60_000;

    private sealed class Known
    {
        public long SaidAt;
        public int Since;
    }

    private readonly Func<long> ticks;
    private readonly Dictionary<string, Known> known = new(StringComparer.Ordinal);

    public Faults(Func<long>? ticks = null) => this.ticks = ticks ?? (() => Environment.TickCount64);

    /// <summary> True when this failure is to be said now: the first time it comes, and then once a minute at most. </summary>
    public bool Due(string what, out int more)
    {
        var now = ticks();
        lock (known)
        {
            more = 0;
            if (!known.TryGetValue(what, out var state))
            {
                known[what] = new Known { SaidAt = now };
                return true;
            }

            if (now - state.SaidAt < RepeatAfter)
            {
                state.Since++;
                return false;
            }

            (more, state.Since, state.SaidAt) = (state.Since, 0, now);
            return true;
        }
    }

    /// <summary> The words for the log: the message, and how often it came since it was last said. </summary>
    public static string Words(string message, int more)
        => more > 0 ? $"{message} ({more} more {(more == 1 ? "time" : "times")} since this was last said)" : message;
}
