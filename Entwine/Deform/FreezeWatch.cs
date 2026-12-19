using System;
using System.Diagnostics;

namespace Entwine.Deform;

/// <summary> Says in the log when the game stood still, and how much of that was Entwine or the clean-up of memory that all plugins share:
/// so a freeze is not blamed on the wrong one. </summary>
internal sealed class FreezeWatch(Action<string> log)
{
    /// <summary> A frame that comes this long after the last counts as a freeze; and so long a step of Entwine's own is slow. In seconds. </summary>
    public const double FreezeFrom = 0.25, SlowFrom = 0.04;

    /// <summary> Slow steps are told at most this often, in seconds. Freezes are always told. </summary>
    public const double TellEvery = 10.0;

    private long lastBegan, lastEnded, toldAt = long.MinValue;
    private TimeSpan cleaned = GC.GetTotalPauseDuration();

    /// <summary> One frame: when Entwine's step in it began and ended, in <see cref="Stopwatch"/> ticks. </summary>
    public void Frame(long began, long ended)
    {
        var own = Seconds(began, ended);
        var cleaning = GC.GetTotalPauseDuration();
        if (lastBegan != 0 && Seconds(lastBegan, began) is >= FreezeFrom and var stood)
            log($"the game stood still for {stood:F2} s; Entwine's step took {Seconds(lastBegan, lastEnded) * 1000.0:F0} ms of it, cleaning up memory (all plugins) {(cleaning - cleaned).TotalMilliseconds:F0} ms");

        if (own >= SlowFrom && (toldAt == long.MinValue || Seconds(toldAt, ended) >= TellEvery))
        {
            toldAt = ended;
            log($"slow: Entwine's step took {own * 1000.0:F0} ms in one frame");
        }

        (lastBegan, lastEnded, cleaned) = (began, ended, cleaning);
    }

    private static double Seconds(long from, long to) => (to - from) / (double)Stopwatch.Frequency;
}
