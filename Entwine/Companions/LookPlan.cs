using System;

namespace Entwine.Companions;

/// <summary> What became of putting a look on a companion through one of the plugins that make looks. </summary>
internal enum LookOutcome
{
    /// <summary> It is on, or there was nothing to put on. </summary>
    Done,

    /// <summary> The plugin holds the companion's look locked just now. Worth trying again, and a redraw opens it. </summary>
    Locked,

    /// <summary> The plugin does not know the companion yet. Worth trying again in a moment. </summary>
    NotReady,

    /// <summary> It cannot be put on, and trying again changes nothing: the design is gone, say. </summary>
    Failed,

    /// <summary> The plugin is not there or does not answer. Nothing is put on, and nothing is wrong with the companion. </summary>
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
    /// <summary>
    /// Whether a companion keeps the temporary copy of a profile of the user's picking that it has: only when
    /// Customize+ still has the copy on it, and the profile the user picked is still word for word what the copy was
    /// made from. One the user changed since, or picked anew, is copied anew, so a change shows at the next redraw; as
    /// is any on a fresh look, and the profile active on the user's own character, which may be another one by now.
    /// </summary>
    public static bool Keeps(bool fresh, CompanionProfile kind, Guid picked, (Guid Profile, string Text) copiedFrom, string? textNow, bool stillOn)
        => !fresh && kind == CompanionProfile.Chosen && stillOn && copiedFrom.Profile == picked && textNow != null
           && string.Equals(copiedFrom.Text, textNow, StringComparison.Ordinal);
}

/// <summary> What the answers of the plugins that make looks mean. Their numbers are theirs; these are the words. </summary>
internal static class LookCodes
{
    /// <summary>
    /// Glamourer's answers (Glamourer.Api, GlamourerApiEc): 0 success, 1 nothing done, 2 actor not found, 3 actor not
    /// human, 4 design not found, 5 item invalid, 6 invalid key, 7 invalid state, 8 could not parse. Six is the one
    /// that matters: the companion's look is locked under a key that is not Entwine's. Glamourer does that itself for
    /// the moment between asking for a redraw and the new body (its own key, 1337), and other plugins can.
    /// </summary>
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
        _ => new LookResult(LookOutcome.Failed, $"Customize+ did not take the profile (it answered {code})."),
    };

    /// <summary>
    /// Penumbra's answers to assigning a collection (PenumbraApiEc): 0 success, 1 nothing changed, 2 collection
    /// missing, 14 and 15 assignment not allowed, 16 invalid identifier, 17 system disposed.
    /// </summary>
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

/// <summary>
/// Putting one look on a companion until it is on, or it is clear that it cannot be: when to try, when to try again,
/// when to draw the companion anew, and when to give up and say why. A look goes on a moment after the body
/// appeared. A refusal that may pass (the look is locked, the plugin does not see the companion yet) is tried again
/// a few times over a few seconds; a look still locked after that gets one redraw, which is what opens Glamourer's
/// own lock, and a few more tries; then it has failed, with the reason for the companion's row, until somebody asks
/// again. A refusal that cannot pass fails at once. Whenever the companion's body is made anew, by whoever, the
/// look goes on again, unless that keeps happening, which would be this very thing going round in circles.
/// Plain arithmetic on times in milliseconds, so the offline checks run it.
/// </summary>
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

    /// <summary>
    /// The look is being put on from scratch, and has not been taken yet. Once it has, every later try (after a
    /// redraw) only puts the same look on again, which changes nothing where it is still on, and so asks for no
    /// redraw of its own.
    /// </summary>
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

    /// <summary>
    /// The companion's body was made anew. A redraw this plan asked for is followed by its next try; any other puts
    /// the look on again, unless redraws come in a storm. False when it is a storm and nothing more is done.
    /// </summary>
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

        // Somebody else's redraw, or one that this look itself caused in the plugin that makes it.
        if (now - stormSince > StormMs)
        {
            stormSince = now;
            stormCount = 0;
        }

        if (++stormCount > StormRedraws)
            return false;

        // One that failed for good stays failed: a new body does not bring a design back.
        if (phase == Phase.Failed && !redrawUsed)
            return true;

        phase = Phase.Due;
        dueAt = now + SettleMs;
        tries = 0;
        return true;
    }

    /// <summary> What to do now. After <see cref="LookStep.Apply"/>, call <see cref="Report"/>; after <see cref="LookStep.Redraw"/>, <see cref="RedrawBegun"/>. </summary>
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

        // Locked, or not seen yet: again in a moment; then one redraw; then that was it.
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
