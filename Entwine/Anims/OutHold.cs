using System;

namespace Entwine.Anims;

/// <summary>
/// An animation that stands still at the moment where the one who gives is just out (<see cref="OutMoment"/>), until a place is picked: it says which moment is shown, and once it lets go it takes its time to come
/// to the animation's pace. Standing still the two sway a little, or they would be statues. Pure arithmetic.
/// </summary>
internal sealed class OutHold
{
    /// <summary> How far on and back the moment sways, in the animation's own seconds, how long that takes, and how long until it does so fully, in seconds. </summary>
    private const double Sways = 0.07, SwayFor = 3.6, SwayComes = 1.5;

    /// <summary> How long it takes until the animation goes at its own pace again, in seconds. </summary>
    internal const float LetsFor = 1.8f;

    private double at;
    private float held, lets;
    private bool holds, goes;

    /// <summary> It stands still, or is on its way back to the animation's pace. </summary>
    public bool On => holds || goes;
    public bool Holds => holds;

    public void Begin(double moment) => (at, held, lets, holds, goes) = (Math.Max(moment, 0.0), 0f, 0f, true, false);

    public void LetGo()
    {
        if (holds)
            (holds, goes, lets) = (false, true, 0f);
    }

    public void Reset() => (held, lets, holds, goes) = (0f, 0f, false, false);

    /// <summary> How far the animation will have fallen behind one that goes at this pace from now on, in its own seconds. </summary>
    public double Lags(float pace)
    {
        if (!On)
            return 0.0;

        // What is left under one minus the soft step the speed takes.
        var u = goes ? Math.Clamp(lets / LetsFor, 0f, 1f) : 0.0;
        return pace * LetsFor * (0.5 - u + u * u * u - 0.5 * u * u * u * u);
    }

    /// <summary> One frame: the moment to show. </summary>
    public double Step(double clock, float pace, float dt)
    {
        if (holds)
        {
            held += dt;
            var come = Math.Min(held / SwayComes, 1.0);
            // Only ever on from it: before the beginning of an animation is the way into it.
            return at + Sways * come * (0.5 - 0.5 * Math.Cos(2.0 * Math.PI * held / SwayFor));
        }

        lets += dt;
        var u = Math.Clamp(lets / LetsFor, 0f, 1f);
        goes = u < 1f;
        return clock + dt * pace * (u * u * (3f - 2f * u));
    }
}
