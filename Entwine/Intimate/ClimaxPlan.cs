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
internal readonly record struct PlanSees(bool Active, bool HasClimax, int Step, int TopStep, bool MayFaster, bool MayClimax);

/// <summary> A longer build-up, and a climax that comes by itself. </summary>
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

    /// <summary> The climax under way, or rising, was started by the timer rather than by a press. </summary>
    public bool ByTimer { get; private set; }

    /// <summary> How long it has gone at a pace since intimate mode began or the last climax, in seconds: what the timer counts. </summary>
    public float GoingFor => goingFor;

    /// <summary> A rising build-up is called off: by "Slower", or by the partner holding back. </summary>
    public void Cancel()
    {
        if (!rising)
            return;
        rising = false;
        goingFor = 0f;
    }

    /// <summary> "Climax" was asked for, by its button, its key or the timer. </summary>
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
    public PlanPress Tick(in PlanSees sees, float dt, float buildUp, float timerMinutes)
    {
        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) : 0f;
        if (!sees.Active || sees.HasClimax)
        {
            rising = false;
            goingFor = 0f;
            return PlanPress.None;
        }

        if (rising)
        {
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

    /// <summary> What both menus say while a longer build-up rises, with this many seconds until Climax is pressed. </summary>
    public static string RisingWords(float left)
        => $"Building up: climax in {MathF.Ceiling(MathF.Max(left, 0f) + Climax.Lead + Climax.BuildFor):0} s. Slower holds back.";

    /// <summary> What the menu says of the plan, in a few words; empty while there is nothing to say. </summary>
    public string Words(float timerMinutes)
    {
        if (rising)
            return RisingWords(RisingLeft);
        if (!(timerMinutes > 0f) || !float.IsFinite(timerMinutes))
            return string.Empty;

        var left = MathF.Max(0f, Math.Min(timerMinutes, TimerMost) * 60f - goingFor);
        var seconds = (int)MathF.Ceiling(left);
        return $"Climax by itself in {seconds / 60}:{seconds % 60:00}.";
    }
}
