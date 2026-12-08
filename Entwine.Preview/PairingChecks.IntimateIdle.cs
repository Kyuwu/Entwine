using System;
using System.Diagnostics;
using Entwine.Pairing;
using Entwine.Pairs;
using Entwine.Windows;

namespace Entwine.Preview;

// Two paired plugins with pets and holds off, intimate mode allowed and shared as it comes: nothing is asked of the
// mailbox's live boxes until the plug is in, the two get in step as soon as it is, and the asking stops again a few
// seconds after the mode has ended.
internal static partial class PairingChecks
{
    /// <summary> Returns how many checks failed. </summary>
    public static int RunIntimateIdle()
    {
        var (passedBefore, failedBefore) = (passed, failed);
        var (pause, round, fetch, settle, away, hold) = (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor, PairLive.HoldFor);
        PairingSession.Pause = TimeSpan.FromMilliseconds(15);

        // A question about the live boxes is held a second here, not twenty: one asked just before the mode ended is
        // over by the time the asking is counted.
        PairLive.HoldFor = TimeSpan.FromSeconds(1);
        PairService.RoundEvery = TimeSpan.FromMilliseconds(20);
        PairSync.FetchEvery = TimeSpan.FromMilliseconds(60);
        PairSync.SettleFor = TimeSpan.FromMilliseconds(20);
        PairSync.AwaySettleFor = TimeSpan.FromMilliseconds(40);
        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        try
        {
            IntimateIdle();
        }
        finally
        {
            (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor, PairLive.HoldFor) = (pause, round, fetch, settle, away, hold);
            Theme.Snap(Palette.Entwine);
            Theme.Snap(true);
        }

        Console.WriteLine($"intimate mode, the mailbox while nothing goes on: {passed - passedBefore} passed, {failed - failedBefore} failed");
        return failed - failedBefore;
    }

    private static void IntimateIdle()
    {
        using var two = new Lovers();
        var (aria, mira) = (two.Aria, two.Mira);
        var (a, m) = (aria.Plugin.Intimate.View, mira.Plugin.Intimate.View);
        foreach (var game in new[] { aria, mira })
            game.Config.ActsEnabled = false;

        two.Live(300);
        var paired = aria.Pairing.StartPairing() & mira.Pairing.StartPairing();
        var ready = paired && two.Until(() => two.AriaMira.Member.Source == SetupSource.Pair && two.MiraAria.Member.Source == SetupSource.Pair, 8000) && aria.Pairing.LiveCarried;
        two.Live(1500);

        // Apart: allowed and shared, but nothing could begin. Not one live box is asked for.
        var reads = aria.Mailbox.LiveReads;
        two.Live(3000);
        var idle = aria.Mailbox.LiveReads - reads;
        Check($"intimate, pets and holds off, apart: in 3 s no live box is asked for ({idle} reads), though the mode is allowed and shared",
            ready && idle == 0 && !a.Active && !m.Active && aria.Config is { AdultContent: true, IntimateMode: true, IntimateShare: true, ActsEnabled: false });

        // Together: the live boxes are asked for from the moment the plug is in, and the two are in step.
        two.Together();
        var watch = Stopwatch.StartNew();
        var inStep = two.Until(() => a.Active && m.Active && a.InStep && m.InStep, 8000);
        Check($"intimate, pets and holds off, together: both on and in step {watch.ElapsedMilliseconds} ms after stepping up ({aria.Mailbox.LiveReads - reads} live reads so far)",
            inStep && aria.Mailbox.LiveReads > reads);

        // Apart again: the mode ends, its last word goes out, and a few seconds later the asking stops.
        two.AriaMira.Character.Place(new(0f, 0f, 1.5f), 180f, 1f);
        two.MiraHers.Character.Place(new(0f, 0f, 1.5f), 180f, 1f);
        var ended = two.Until(() => !a.Active && !m.Active, 12000);

        // The plugins' own frames say when that is: their clock is the frames they draw, which on a busy computer
        // run behind the clock on the wall. Then a question still held (a second here) is over, and the counting begins.
        var (hers, theirs) = (aria.Plugin.Intimate, mira.Plugin.Intimate);
        var frames = 0;
        var quiet = two.Until(() => ++frames > 0 && !hers.Engaged && !theirs.Engaged, 30000);
        two.Live(1500);
        reads = aria.Mailbox.LiveReads;
        two.Live(3000);
        idle = aria.Mailbox.LiveReads - reads;
        Check($"intimate, pets and holds off, apart again: the mode ended on both, {Entwine.Intimate.IntimateService.EngagedFor:F0} s of their frames later ({frames} frames) neither listens for it, and no live box is asked for any more ({idle} reads in 3 s)",
            ended && quiet && frames >= (int)(Entwine.Intimate.IntimateService.EngagedFor * 60f) - 30 && idle == 0);
    }
}
