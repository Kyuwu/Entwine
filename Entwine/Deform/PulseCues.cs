using System;

namespace Entwine.Deform;

// When each pulse of a climax reaches the tip of the plug: the moment for a sound or an effect. Nothing uses these
// yet; a sound and an effect of the user's own can be hung on them later. No game, no bones: only the clock.

/// <summary> One pulse reaching the tip. </summary>
/// <param name="Pulse"> Which pulse of the climax, from 1. </param>
/// <param name="Strength"> How strong it is, 0 to 1: the first is the strongest. </param>
/// <param name="AfterPress"> When it is due, in seconds after the press of "Climax". </param>
internal readonly record struct PulseCue(int Pulse, float Strength, float AfterPress);

/// <summary>
/// Tells, frame by frame, which pulses reached the tip since the frame before. Each pulse is told once per climax;
/// after a hitch several come at once; a climax first seen part-way only tells the pulses still to come; and none
/// come once the climax is called off or intimate mode ends.
/// </summary>
internal sealed class PulseCues
{
    /// <summary> When each pulse is at the tip, in seconds into the climax. </summary>
    public static readonly float[] IntoClimax = Build(0f);

    /// <summary> The same in seconds after the press of "Climax": the lead and the build-up come first. </summary>
    public static readonly float[] AfterPress = Build(Climax.Lead + Climax.BuildFor);

    private static float[] Build(float from)
    {
        var at = new float[Climax.Pulses];
        for (var k = 0; k < at.Length; k++)
            at[k] = from + Climax.PulseAt[k] + Climax.TipAt;
        return at;
    }

    // Whether a climax is being followed, and the next of its pulses to tell.
    private bool following;
    private int next;

    /// <summary> Forgets the climax it was following: as when intimate mode is cut. </summary>
    public void Reset()
    {
        following = false;
        next = 0;
    }

    /// <summary>
    /// Once a frame with where the flow is (IntimateState.Times). Writes the pulses that reached the tip since the
    /// last call into <paramref name="due"/>, earliest first, and returns how many. What does not fit comes with
    /// the next call.
    /// </summary>
    public int Step(in IntimateTimes times, Span<PulseCue> due)
    {
        // How far into the climax itself this moment is, in seconds: below 0 through the lead and the build-up.
        float into;
        switch (times.Phase)
        {
            case IntimatePhase.Flow when times.Leading:
            case IntimatePhase.Build:
                into = times.StageTime - times.StageLength;
                break;
            case IntimatePhase.Climax:
                into = times.StageTime;
                break;
            case IntimatePhase.After:
                into = Climax.ClimaxFor + MathF.Max(times.StageTime, 0f);
                break;
            default:
                // No climax: none on the way, called off, or intimate mode is off.
                Reset();
                return 0;
        }

        if (!float.IsFinite(into))
            return 0;

        if (!following)
        {
            // A climax first seen here. Seen from before it began, every pulse is still to come; seen part-way,
            // what is already past is past.
            following = true;
            next = 0;
            while (next < IntoClimax.Length && IntoClimax[next] <= into)
                next++;
            return 0;
        }

        if (into < 0f)
        {
            // Still to come, or a new one on its way: all of its pulses are ahead.
            next = 0;
            return 0;
        }

        var count = 0;
        while (next < IntoClimax.Length && IntoClimax[next] <= into && count < due.Length)
        {
            due[count++] = new PulseCue(next + 1, Climax.PulseStrengths[next], AfterPress[next]);
            next++;
        }

        return count;
    }
}
