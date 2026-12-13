using System;

namespace Entwine.Deform;

/// <summary> One pulse reaching the tip. </summary>
internal readonly record struct PulseCue(int Pulse, float Strength, float AfterPress);

/// <summary> Tells, frame by frame, which pulses reached the tip since the frame before. </summary>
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

    private bool following;
    private int next;

    /// <summary> Forgets the climax it was following: as when intimate mode is cut. </summary>
    public void Reset()
    {
        following = false;
        next = 0;
    }

    /// <summary> Once a frame with where the flow is (IntimateState.Times). </summary>
    public int Step(in IntimateTimes times, Span<PulseCue> due)
    {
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
                Reset();
                return 0;
        }

        if (!float.IsFinite(into))
            return 0;

        if (!following)
        {
            following = true;
            next = 0;
            while (next < IntoClimax.Length && IntoClimax[next] <= into)
                next++;
            return 0;
        }

        if (into < 0f)
        {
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
