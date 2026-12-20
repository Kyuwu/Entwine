using System;

namespace Entwine.Intimate;

/// <summary> Whether someone kept in place keeps trying to move: a key held for a while, or pressed again and again. One press by accident is neither.
/// Pure arithmetic: no game, no window. </summary>
internal struct StayTries
{
    /// <summary> A key to move held this long counts as wanting out, in seconds; so do <see cref="Presses"/> presses within <see cref="PressesWithin"/> seconds. </summary>
    public const float HeldFor = 1.5f, PressesWithin = 3f;
    public const int Presses = 4;

    private float held, since;
    private int presses;
    private bool was;

    /// <summary> One frame, with a key to move down or not. True once the user kept trying: then it starts over. </summary>
    public bool Step(bool trying, float dt)
    {
        dt = dt > 0f && float.IsFinite(dt) ? MathF.Min(dt, 0.25f) : 0f;
        if (presses > 0)
        {
            since += dt;
            if (since > PressesWithin)
                (presses, since) = (0, 0f);
        }

        if (trying && !was)
        {
            if (presses == 0)
                since = 0f;
            presses++;
        }

        held = trying ? held + dt : 0f;
        was = trying;
        if (held < HeldFor && presses < Presses)
            return false;

        this = default;
        return true;
    }
}
