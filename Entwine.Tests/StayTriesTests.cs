using System;
using Entwine.Intimate;

namespace Entwine.Tests;

/// <summary> Stay in place lets go of whoever keeps trying to move (StayTries): a key held, or pressed again and again; never for one press by accident. </summary>
internal static class StayTriesTests
{
    private const float Fps = 60f;

    /// <summary> Plays keys by the clock: true once it said the user kept trying, and after how many seconds. </summary>
    private static (bool Out, float After) Play(Func<float, bool> down, float seconds, float fps = Fps)
    {
        var tries = default(StayTries);
        for (var frame = 0; frame < seconds * fps; frame++)
        {
            if (tries.Step(down(frame / fps), 1f / fps))
                return (true, (frame + 1) / fps);
        }

        return (false, seconds);
    }

    public static void Run(T t)
    {
        var tap = Play(time => time is >= 1f and < 1.2f, 10f);
        t.Check("stay in place: one press of a key to move, by accident, does not let go", !tap.Out);

        var lean = Play(time => time is >= 1f and < 2.2f, 10f);
        t.Check($"stay in place: a key leant on for 1.2 s does not let go (it takes {StayTries.HeldFor:F1} s)", !lean.Out);

        foreach (var fps in new[] { 30f, 60f, 144f, 240f })
        {
            var held = Play(time => time >= 1f, 10f, fps);
            t.Check($"stay in place at {fps:F0} fps: a key kept held lets go after {StayTries.HeldFor:F1} s ({held.After - 1f:F2} s)", held.Out && MathF.Abs(held.After - 1f - StayTries.HeldFor) < 0.05f);
        }

        var taps = Play(time => time >= 1f && (time - 1f) % 0.5f < 0.15f, 10f);
        t.Check($"stay in place: {StayTries.Presses} presses within {StayTries.PressesWithin:F0} s let go ({taps.After - 1f:F2} s after the first)", taps.Out && taps.After - 1f < StayTries.PressesWithin);

        var slow = Play(time => time % 1.5f < 0.15f, 30f);
        t.Check($"stay in place: a press every 1.5 s never lets go: that is not {StayTries.Presses} within {StayTries.PressesWithin:F0} s", !slow.Out);

        var again = default(StayTries);
        var first = false;
        for (var frame = 0; frame < 3 * Fps && !first; frame++)
            first = again.Step(true, 1f / Fps);
        var second = again.Step(false, 1f / Fps) || again.Step(true, 1f / Fps);
        t.Check("stay in place: after it let go it starts over, and a stopped clock or a broken one counts for nothing", first && !second && !default(StayTries).Step(true, 0f) && !default(StayTries).Step(true, float.NaN));
    }
}
