using System;

namespace Entwine.Companions;

/// <summary> What became of putting a look on a companion through one of the plugins that make looks. </summary>
internal enum LookOutcome
{
    /// <summary> It is on, or there was nothing to put on. </summary>
    Done,

    /// <summary> The plugin holds the companion's look locked just now. </summary>
    Locked,

    /// <summary> The plugin does not know the companion yet. </summary>
    NotReady,

    /// <summary> It cannot be put on, and trying again changes nothing: the design is gone, say. </summary>
    Failed,

    /// <summary> The plugin is not there or does not answer. </summary>
    Away,
}

/// <summary> An outcome, and for one that is not fine, why, in words for the companion's row. </summary>
internal readonly record struct LookResult(LookOutcome Outcome, string Problem)
{
    public static readonly LookResult Fine = new(LookOutcome.Done, string.Empty);

    public static readonly LookResult NoPlugin = new(LookOutcome.Away, string.Empty);
}

/// <summary> A companion's temporary copy of a Customize+ profile, after the companion was drawn anew. </summary>
internal static class CustomizeCopy
{
    /// <summary> Whether a companion keeps the temporary copy of a profile of the user's picking that it has. </summary>
    public static bool Keeps(bool fresh, CompanionProfile kind, Guid picked, (Guid Profile, string Text) copiedFrom, string? textNow, bool stillOn)
        => !fresh && kind == CompanionProfile.Chosen && stillOn && copiedFrom.Profile == picked && textNow != null
           && string.Equals(copiedFrom.Text, textNow, StringComparison.Ordinal);
}

/// <summary> What the answers of the plugins that make looks mean. </summary>
internal static class LookCodes
{
    /// <summary> Glamourer's answers (Glamourer.Api, GlamourerApiEc): 0 success. </summary>
    public static LookResult Glamourer(int code) => code switch
    {
        0 or 1 => LookResult.Fine,
        2 => new LookResult(LookOutcome.NotReady, "Glamourer does not see it yet."),
        3 => new LookResult(LookOutcome.Failed, "Glamourer says its body is not a person's."),
        4 => new LookResult(LookOutcome.Failed, "That design is gone from Glamourer. Pick another."),
        5 => new LookResult(LookOutcome.Failed, "Glamourer says something in that look cannot be worn."),
        6 => new LookResult(LookOutcome.Locked, "Glamourer holds its look locked."),
        7 or 8 => new LookResult(LookOutcome.Failed, "Glamourer could not read that look."),
        _ => new LookResult(LookOutcome.Failed, $"Glamourer did not take the look (it answered {code})."),
    };

    /// <summary> Customize+'s answers (ErrorCode): 0 success, 1 invalid character, 2 corrupted profile, 3 profile not found, 4 invalid argument, 255 unknown. </summary>
    public static LookResult Customize(int code) => code switch
    {
        0 => LookResult.Fine,
        1 => new LookResult(LookOutcome.NotReady, "Customize+ does not see it yet."),
        2 => new LookResult(LookOutcome.Failed, "Customize+ could not read that profile."),
        3 => new LookResult(LookOutcome.Failed, "That profile is gone from Customize+. Pick another."),
        255 => new LookResult(LookOutcome.Failed, "Customize+ had an error (255). Its name may be the reason: try another."),
        _ => new LookResult(LookOutcome.Failed, $"Customize+ did not take the profile (it answered {code})."),
    };

    /// <summary> Penumbra's answers to assigning a collection (PenumbraApiEc). </summary>
    public static LookResult Penumbra(int code) => code switch
    {
        0 or 1 => LookResult.Fine,
        2 => new LookResult(LookOutcome.Failed, "That collection is gone from Penumbra. Pick another."),
        16 => new LookResult(LookOutcome.NotReady, "Penumbra does not see it yet."),
        17 => LookResult.NoPlugin,
        _ => new LookResult(LookOutcome.Failed, $"Penumbra did not take the collection (it answered {code})."),
    };
}

/// <summary> What to do next about a companion's look. </summary>
internal enum LookStep
{
    /// <summary> Nothing just now. </summary>
    Wait,

    /// <summary> Put the look on, and report what the plugin answered. </summary>
    Apply,

    /// <summary> Draw the companion again, then say so with <see cref="LookPlan.Redrawn"/>: a new body opens a look that stayed locked. </summary>
    Redraw,
}

/// <summary> Putting one look on a companion until it is on, or it is clear that it cannot be. </summary>
internal sealed class LookPlan
{
    /// <summary> How long after a body appeared its look goes on, in milliseconds: the plugins need the body to be there. </summary>
    public const long SettleMs = 250;

    /// <summary> How often a refusal that may pass is tried again before the redraw, and how long between tries. </summary>
    public const int Retries = 4;

    public const long RetryMs = 500;

    /// <summary> And how often after the redraw, before giving up. </summary>
    public const int RetriesAfterRedraw = 3;

    /// <summary> A body made anew more often than this within <see cref="StormMs"/> gets no look put on again by itself. </summary>
    public const int StormRedraws = 4;

    public const long StormMs = 6000;

    private enum Phase
    {
        Idle,
        Due,
        NeedsRedraw,
        Redrawing,
        Done,
        Failed,
    }

    private Phase phase = Phase.Idle;
    private long dueAt;
    private int tries;
    private bool redrawUsed;
    private int stormCount;
    private long stormSince;

    /// <summary> Why the look is not on, in words for the companion's row; empty while it is on or still being tried. </summary>
    public string Problem { get; private set; } = string.Empty;

    /// <summary> It was given up on, until somebody asks again. </summary>
    public bool Failed => phase == Phase.Failed;

    /// <summary> It is on. </summary>
    public bool Done => phase == Phase.Done;

    /// <summary> It is being worked on: about to be tried, tried again, or waiting for a redraw. </summary>
    public bool Busy => phase is Phase.Due or Phase.NeedsRedraw or Phase.Redrawing;

    /// <summary> How many refusals there were since the look was last asked for, for the log. </summary>
    public int Refusals { get; private set; }

    /// <summary> The look is being put on from scratch, and has not been taken yet. </summary>
    public bool Fresh { get; private set; }

    /// <summary> A look is wanted from scratch: the companion was summoned, its look was changed, or the user pressed "Try again". </summary>
    public void Begin(long now, long settle = SettleMs)
    {
        phase = Phase.Due;
        dueAt = now + settle;
        tries = 0;
        redrawUsed = false;
        Refusals = 0;
        stormCount = 0;
        Fresh = true;
        Problem = string.Empty;
    }

    /// <summary> There is no look to put on. </summary>
    public void Nothing()
    {
        phase = Phase.Idle;
        Fresh = false;
        Problem = string.Empty;
    }

    /// <summary> The companion's body was made anew. </summary>
    public bool Redrawn(long now)
    {
        if (phase == Phase.Idle)
            return true;

        if (phase is Phase.Redrawing or Phase.NeedsRedraw)
        {
            phase = Phase.Due;
            dueAt = now + SettleMs;
            return true;
        }

        if (now - stormSince > StormMs)
        {
            stormSince = now;
            stormCount = 0;
        }

        if (++stormCount > StormRedraws)
            return false;

        if (phase == Phase.Failed && !redrawUsed)
            return true;

        phase = Phase.Due;
        dueAt = now + SettleMs;
        tries = 0;
        return true;
    }

    /// <summary> What to do now. </summary>
    public LookStep Next(long now) => phase switch
    {
        Phase.Due when now >= dueAt => LookStep.Apply,
        Phase.NeedsRedraw => LookStep.Redraw,
        _ => LookStep.Wait,
    };

    /// <summary> The redraw this plan asked for has begun; <see cref="Redrawn"/> follows when the body is back. </summary>
    public void RedrawBegun()
    {
        if (phase == Phase.NeedsRedraw)
            phase = Phase.Redrawing;
    }

    /// <summary> What the plugin answered to the try. </summary>
    public void Report(LookResult result, long now)
    {
        switch (result.Outcome)
        {
            case LookOutcome.Done:
            case LookOutcome.Away:
                phase = Phase.Done;
                Fresh = false;
                Problem = string.Empty;
                return;

            case LookOutcome.Failed:
                phase = Phase.Failed;
                Problem = result.Problem;
                return;
        }

        Refusals++;
        tries++;
        if (tries <= (redrawUsed ? RetriesAfterRedraw : Retries))
        {
            phase = Phase.Due;
            dueAt = now + RetryMs;
            return;
        }

        if (!redrawUsed)
        {
            redrawUsed = true;
            tries = 0;
            phase = Phase.NeedsRedraw;
            return;
        }

        phase = Phase.Failed;
        Problem = result.Problem;
    }
}
