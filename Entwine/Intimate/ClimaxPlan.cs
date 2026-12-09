using System;
using Entwine.Deform;

namespace Entwine.Intimate;

/// <summary> What the plan wants pressed this frame. </summary>
internal enum PlanPress
{
    None,
    Faster,
    Climax,
}

/// <summary> What the plan needs to know of the flow this frame. </summary>
/// <param name="Active"> Intimate mode is on. </param>
/// <param name="HasClimax"> A climax is on: pressed, building, had, or resting after it until "Again". </param>
/// <param name="Step"> The pace picked. </param>
/// <param name="TopStep"> The fastest pace there may be now (lower with a partner whose Entwine has only five). </param>
/// <param name="MayFaster"> "Faster" does something now. </param>
/// <param name="MayClimax"> "Climax" does something now. </param>
internal readonly record struct PlanSees(bool Active, bool HasClimax, int Step, int TopStep, bool MayFaster, bool MayClimax);

/// <summary>
/// A longer build-up, and a climax that comes by itself. Neither is anything new between the two screens: a longer
/// build-up is the pace stepped up evenly to the fastest there may be, then "Climax" pressed as always, with its own
/// short build-up at the end; the timer presses "Climax" after so long at a pace. Both screens see presses they
/// already know, so a partner's Entwine needs nothing new for it. Knows nothing of the game or of drawing, so the
/// offline checks run it.
/// </summary>
internal sealed class ClimaxPlan
{
    /// <summary> The shortest build-up, which is the climax's own (<see cref="Climax.BuildFor"/>); and the longest, in seconds. </summary>
    public const float BuildLeast = Climax.BuildFor, BuildMost = 60f;

    /// <summary> The longest the timer may be set to, in minutes. </summary>
    public const float TimerMost = 30f;

    private bool rising;
    private float risingFor, ramp;
    private int from, top, highest;
    private float goingFor;

    /// <summary> The pace is being stepped up toward a climax. </summary>
    public bool Rising => rising;

    /// <summary> While <see cref="Rising"/>: how long until "Climax" is pressed, in seconds. </summary>
    public float RisingLeft => rising ? MathF.Max(0f, ramp - risingFor) : 0f;

    /// <summary> The climax under way, or rising, was started by the timer rather than by a press. For the log. </summary>
    public bool ByTimer { get; private set; }

    /// <summary> How long it has gone at a pace since intimate mode began or the last climax, in seconds: what the timer counts. </summary>
    public float GoingFor => goingFor;

    /// <summary> A rising build-up is called off: by "Slower", or by the partner holding back. The timer then starts over; otherwise nothing changes. </summary>
    public void Cancel()
    {
        if (!rising)
            return;
        rising = false;
        goingFor = 0f;
    }

    /// <summary>
    /// "Climax" was asked for, by its button, its key or the timer. True when the plan takes it: the pace goes up first.
    /// False when it is to be pressed at once: no longer build-up is set, or one is already rising, which a second ask
    /// cuts short.
    /// </summary>
    /// <param name="buildUp"> The build-up asked for, in seconds, from the press to the climax itself. </param>
    public bool Ask(in PlanSees sees, float buildUp)
    {
        ByTimer = false;
        if (rising)
        {
            rising = false;
            return false;
        }

        var length = float.IsFinite(buildUp) ? Math.Clamp(buildUp, BuildLeast, BuildMost) : BuildLeast;
        if (!sees.Active || sees.HasClimax || !sees.MayClimax || length - BuildLeast < 0.5f)
            return false;

        rising = true;
        risingFor = 0f;
        ramp = length - BuildLeast;
        (from, top, highest) = (sees.Step, Math.Max(sees.TopStep, sees.Step), sees.Step);
        return true;
    }

    /// <summary> One frame: what to press now, if anything. </summary>
    /// <param name="buildUp"> As for <see cref="Ask"/>, for a climax the timer starts. </param>
    /// <param name="timerMinutes"> After how long at a pace a climax comes by itself; 0 for never. </param>
    public PlanPress Tick(in PlanSees sees, float dt, float buildUp, float timerMinutes)
    {
        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) : 0f;
        if (!sees.Active || sees.HasClimax)
        {
            // Off, or a climax is on (whoever pressed it): nothing rises, and the timer waits for the next.
            rising = false;
            goingFor = 0f;
            return PlanPress.None;
        }

        if (rising)
        {
            // The partner went slower meanwhile: they held back, and so does the plan.
            if (sees.Step < highest)
            {
                Cancel();
                return PlanPress.None;
            }

            highest = sees.Step;
            risingFor += dt;
            if (risingFor >= ramp)
            {
                if (!sees.MayClimax)
                    return PlanPress.None;
                rising = false;
                return PlanPress.Climax;
            }

            // The steps evenly over the ramp, the last some time before "Climax": with three to go over 14 s, at 3.5,
            // 7 and 10.5 s.
            var steps = top - from;
            if (steps <= 0)
                return PlanPress.None;

            var due = Math.Min(top, from + (int)MathF.Floor(risingFor / (ramp / (steps + 1))));
            return sees.Step < due && sees.MayFaster ? PlanPress.Faster : PlanPress.None;
        }

        if (!(timerMinutes > 0f) || !float.IsFinite(timerMinutes))
        {
            goingFor = 0f;
            return PlanPress.None;
        }

        goingFor += dt;
        if (goingFor < Math.Min(timerMinutes, TimerMost) * 60f || !sees.MayClimax)
            return PlanPress.None;

        goingFor = 0f;
        var rises = Ask(sees, buildUp);
        ByTimer = true;
        return rises ? PlanPress.None : PlanPress.Climax;
    }

    /// <summary> What the menu says of the plan, in a few words; empty while there is nothing to say. </summary>
    public string Words(float timerMinutes)
    {
        if (rising)
            return $"Building up: climax in {MathF.Ceiling(RisingLeft + Climax.Lead + Climax.BuildFor):0} s. Slower holds back.";
        if (!(timerMinutes > 0f) || !float.IsFinite(timerMinutes))
            return string.Empty;

        var left = MathF.Max(0f, Math.Min(timerMinutes, TimerMost) * 60f - goingFor);
        var seconds = (int)MathF.Ceiling(left);
        return $"Climax by itself in {seconds / 60}:{seconds % 60:00}.";
    }
}
