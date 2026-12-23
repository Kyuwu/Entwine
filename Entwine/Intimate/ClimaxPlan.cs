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

/// <summary> What the plan needs to know of the flow this frame. Solo: a round alone, where a ring fills. Drive: how much a second counts for it, 0 while nothing goes on.
/// Had: the climax that is on has been had. </summary>
internal readonly record struct PlanSees(bool Active, bool HasClimax, int Step, int TopStep, bool MayFaster, bool MayClimax, bool Solo = false, float Drive = 0f, bool Had = false);

/// <summary> A longer build-up, and a climax that comes by itself. </summary>
internal sealed class ClimaxPlan
{
    /// <summary> The shortest build-up, which is the climax's own (<see cref="Climax.BuildFor"/>); and the longest, in seconds. </summary>
    public const float BuildLeast = Climax.BuildFor, BuildMost = 60f;

    /// <summary> The longest the timer may be set to, in minutes. </summary>
    public const float TimerMost = 30f;

    /// <summary> How long the ring of a round alone takes to fill at the usual pace, and to empty while nothing goes on, in seconds; and what is left of it after holding back. </summary>
    public const float RingFills = 150f, RingEmpties = 40f, RingHeldBack = 2f / 3f;

    /// <summary> How full the ring of a round alone is, 0 to 1. Full it waits for the user, or presses Climax where that comes by itself. </summary>
    public float Ring { get; private set; }

    private bool ringTop;

    private bool rising;

    /// <summary> Whether the round was one alone in the last frame; null while none is on. </summary>
    private bool? soloLast;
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
        Ring *= RingHeldBack;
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
        StepRing(sees, dt, timerMinutes);
        // Somebody came in, or went: nobody is taken along in what was begun before.
        if (sees.Active && soloLast is { } was && was != sees.Solo)
            (rising, goingFor) = (false, 0f);
        soloLast = sees.Active ? sees.Solo : null;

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

        // Alone it comes by itself once the ring is full; with somebody after as long as the timer says.
        goingFor += dt;
        if ((sees.Solo ? Ring < 1f : goingFor < Math.Min(timerMinutes, TimerMost) * 60f) || !sees.MayClimax)
            return PlanPress.None;

        goingFor = 0f;
        var rises = Ask(sees, buildUp);
        ByTimer = true;
        return rises ? PlanPress.None : PlanPress.Climax;
    }

    /// <summary> How much a second counts for the ring: a hand that strokes or fingers that play at the pace's speed, a looping emote a little less, a hand at rest a third. </summary>
    public static float RingDrive(in SoloTouch touch, bool loops, float pace)
        => touch.Moves ? pace : loops ? 0.7f * pace : touch.Does == SoloHand.Rests ? pace / 3f : 0f;

    /// <summary> The ring: it fills while something goes on and empties while nothing does. Held back it keeps two thirds; after a climax it begins anew. </summary>
    private void StepRing(in PlanSees sees, float dt, float timerMinutes)
    {
        if (!sees.Active || !sees.Solo || sees.Had)
        {
            (Ring, ringTop) = (0f, false);
            return;
        }

        if (sees.HasClimax)
        {
            ringTop = true;
            return;
        }

        // The climax that was coming was held back.
        if (ringTop)
            Ring *= RingHeldBack;
        ringTop = false;

        var fills = timerMinutes > 0f && float.IsFinite(timerMinutes) ? Math.Min(timerMinutes, TimerMost) * 60f : RingFills;
        var goes = float.IsFinite(sees.Drive) && sees.Drive > 0f ? MathF.Min(sees.Drive, 2f) / fills : rising ? 0f : -1f / RingEmpties;
        Ring = Math.Clamp(Ring + goes * dt, 0f, 1f);
    }

    /// <summary> What both menus say while a longer build-up rises, with this many seconds until Climax is pressed. </summary>
    public static string RisingWords(float left)
        => $"Building up: climax in {MathF.Ceiling(MathF.Max(left, 0f) + Climax.Lead + Climax.BuildFor):0} s. Slower holds back.";

    /// <summary> What the menu says of the plan, in a few words; empty while there is nothing to say. </summary>
    public string Words(float timerMinutes, bool solo = false)
    {
        if (rising)
            return RisingWords(RisingLeft);
        if (solo || !(timerMinutes > 0f) || !float.IsFinite(timerMinutes))
            return string.Empty;

        var left = MathF.Max(0f, Math.Min(timerMinutes, TimerMost) * 60f - goingFor);
        var seconds = (int)MathF.Ceiling(left);
        return $"Climax by itself in {seconds / 60}:{seconds % 60:00}.";
    }
}
