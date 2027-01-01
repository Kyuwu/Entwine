using System;
using System.Diagnostics;

namespace Entwine.Sound;

/// <summary> Counts how often the sound card had nothing left to play: it is handed the sound in pieces, and where all of them are asked for in one go it had played every one.
/// That is a small hole, heard as a crackle. By the pieces alone, with no clock running beside the card's own. </summary>
internal sealed class SoundQueue(int ahead, int pieces)
{
    /// <summary> Pieces asked for within this long of each other, in milliseconds, are asked for in one go. </summary>
    public const double AtOnce = 3.0;

    private readonly object gate = new();
    private double last = double.NaN, before, worst;
    private int row, dry;
    private bool filled;

    /// <summary> The sound card asks for its next piece now, in <see cref="Stopwatch"/> ticks: on its own thread. </summary>
    public void Reads(long ticks)
    {
        var now = ticks * 1000.0 / Stopwatch.Frequency;
        lock (gate)
        {
            if (row > 0 && now - last <= AtOnce)
                row++;
            else
                (row, before) = (1, double.IsNaN(last) ? 0.0 : now - last);
            last = now;
            if (row < pieces)
                return;

            // The first ones only fill the queue. After that it was empty for what the wait was longer than all it had.
            if (filled)
                (dry, worst) = (dry + 1, Math.Max(worst, before - ahead));
            (filled, row) = (true, 0);
        }
    }

    /// <summary> How often it ran dry since the last time this was asked, and for how long at the worst, in milliseconds, as far as that can be told. </summary>
    public (int Times, double Worst) Take()
    {
        lock (gate)
        {
            var told = (dry, worst);
            (dry, worst) = (0, 0.0);
            return told;
        }
    }
}
