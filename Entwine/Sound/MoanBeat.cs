using System;

namespace Entwine.Sound;

/// <summary> When a moan is due: one at a time, with a pause between them that is shorter the harder it goes. </summary>
internal sealed class MoanBeat
{
    /// <summary> The pause after a moan has ended, in seconds: at the hardest, and at the softest. </summary>
    public const float LeastPause = 1.2f, MostPause = 4.5f;

    /// <summary> How long after intimate mode begins the first one may come, in seconds. </summary>
    public const float FirstAfter = 1.5f;

    /// <summary> How loud the softest moan is, as a share of the loudest. </summary>
    public const float Softest = 0.6f;

    private float wait = FirstAfter;
    private uint turn;

    public void Reset() => wait = FirstAfter;

    /// <summary> Once a frame with how hard this frame's stroke landed (0 for none) and whether a climax pulses: how loud a moan to play now, or 0. </summary>
    public float Step(float hard, bool climax, float dt)
    {
        wait = MathF.Max(0f, wait - MathF.Max(dt, 0f));
        if (wait > 0f || (hard <= 0f && !climax))
            return 0f;

        return climax ? 1f : Softest + (1f - Softest) * Math.Clamp(hard, 0f, 1f);
    }

    /// <summary> A moan of this length began at this strength: the next waits until it is over, and a pause longer. </summary>
    public void Played(float seconds, float strength)
    {
        var share = Math.Clamp((strength - Softest) / (1f - Softest), 0f, 1f);
        var vary = 0.8f + 0.4f * ((turn++ * 2654435761u >> 16 & 0xFF) / 255f);
        wait = MathF.Max(seconds, 0f) + (MostPause + (LeastPause - MostPause) * share) * vary;
    }
}
