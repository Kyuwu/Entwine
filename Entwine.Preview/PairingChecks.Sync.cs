using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Pairs;

namespace Entwine.Preview;

// Sync between two whole plugins, Aria's and Mira's, paired through the mailbox in memory, with adult content,
// intimate mode and pets and holds all off: while nobody presses, nothing is asked of the live boxes and the words
// say "with Entwine 1.0 or newer"; a press knocks (PairSync.Knock) and reaches the other screen
// (PairService.SyncTick, PairLive's press record), where the presser's body follows the other's loop. Each plugin has
// its own made-up animation clocks for the two bodies as it draws them.
internal static partial class PairingChecks
{
    /// <summary> Only the checks of Sync between two whole plugins. Returns how many checks failed. </summary>
    public static int RunSyncPair()
    {
        var (passedBefore, failedBefore) = (passed, failed);
        var (pause, round, fetch, settle, away) = (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor);
        PairingSession.Pause = TimeSpan.FromMilliseconds(15);
        PairService.RoundEvery = TimeSpan.FromMilliseconds(20);
        PairSync.FetchEvery = TimeSpan.FromMilliseconds(60);
        PairSync.SettleFor = TimeSpan.FromMilliseconds(20);
        PairSync.AwaySettleFor = TimeSpan.FromMilliseconds(40);
        try
        {
            SyncPairScenario();
            SyncAfterRestartScenario();
        }
        finally
        {
            (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor) = (pause, round, fetch, settle, away);
        }

        Console.WriteLine($"sync, whole plugin twice: {passed - passedBefore} passed, {failed - failedBefore} failed");
        return failed - failedBefore;
    }

    private static unsafe void SyncPairScenario()
    {
        using var two = new Lovers();
        var (aria, mira) = (two.Aria, two.Mira);
        foreach (var game in new[] { aria, mira })
        {
            game.Config.AdultContent = false;
            game.Config.IntimateMode = false;
            game.Config.ActsEnabled = false;
        }

        var rig = new SyncRig(two);
        var (loopsA, loopsM) = (rig.LoopsA, rig.LoopsM);
        bool Until(Func<bool> done, int milliseconds) => rig.Until(done, milliseconds);

        var lines = new List<string>();
        void Hear(string line)
        {
            if (line.StartsWith("pairing: ", StringComparison.Ordinal) || line.StartsWith("animation sync: ", StringComparison.Ordinal))
            {
                lock (lines)
                    lines.Add(line);
            }
        }

        FileLog.Heard += Hear;
        try
        {
            Until(() => false, 300);
            var paired = aria.Pairing.StartPairing() & mira.Pairing.StartPairing();
            Check("sync, two plugins: with adult content, intimate mode and pets and holds off, the two pair and each carries live boxes",
                paired && Until(() => aria.Config.Links is { Count: > 0 } && mira.Config.Links is { Count: > 0 } && aria.Pairing.LiveCarried && mira.Pairing.LiveCarried, 8000));

            var tools = (Aria: aria.Plugin.Tools, Mira: mira.Plugin.Tools);
            string TipOf(Entwine.Intimate.PartnerTools of, string name) => of.ViewOf(of.Who(name)).SyncTip;
            Until(() => false, 1000);
            var (livePuts, liveReads) = (aria.Mailbox.LivePuts, aria.Mailbox.LiveReads);
            Until(() => false, 2000);
            var maybe = TipOf(tools.Aria, "Mira Sol").EndsWith(Entwine.Intimate.PartnerTools.ReachMaybe, StringComparison.Ordinal)
                        && TipOf(tools.Mira, "Aria Vale").EndsWith(Entwine.Intimate.PartnerTools.ReachMaybe, StringComparison.Ordinal);
            Check($"sync, two plugins: before anybody pressed, 2 s close together: {aria.Mailbox.LivePuts - livePuts} live box writes and {aria.Mailbox.LiveReads - liveReads} reads, and each Sync button says \"{Entwine.Intimate.PartnerTools.ReachMaybe}\"",
                maybe && aria.Mailbox.LivePuts == livePuts && aria.Mailbox.LiveReads == liveReads && loopsA.Bodies.Values.Sum(l => l.Writes) + loopsM.Bodies.Values.Sum(l => l.Writes) == 0);

            // Aria presses Sync on Mira's card.
            var secret = aria.Config.Links is { Count: > 0 } made ? made[0].SecretBytes() ?? [] : [];
            var address = PairCrypto.LiveAddress(secret, aria.Identity);
            tools.Aria.ViewOf(tools.Aria.Who("Mira Sol")).Sync?.Invoke();
            var watch = Stopwatch.StartNew();
            var here = Until(() => loopsA.Bodies[FakeGame.AddressAt(MiraAt)].Writes > 0, 1000);
            var hereAt = watch.ElapsedMilliseconds;
            List<byte>? kinds = null;
            var there = Until(() =>
            {
                if (aria.Mailbox.Peek(MailKind.Live, address) is { } blob && PairCrypto.TryOpenLive(secret, aria.Identity, address, blob, out var plain) && plain[16] > 0)
                    kinds ??= Enumerable.Range(0, plain[16]).Select(i => plain[17 + i * 30 + 4]).ToList();
                return loopsM.Bodies[FakeGame.AddressAt(AriaAt)].Writes > 0;
            }, 3000);
            var thereAt = watch.ElapsedMilliseconds;
            Until(() => false, 200);
            var miraSees = tools.Mira.ViewOf(tools.Mira.Who("Aria Vale"));
            Check($"sync, two plugins: Sync on Aria's screen moves Mira's body there in {hereAt} ms; {thereAt} ms after the press Mira's screen moves Aria's body to Mira's loop, and says \"{miraSees.ToolNote}\"",
                here && there && loopsA.Apart(FakeGame.AddressAt(0), FakeGame.AddressAt(MiraAt)) < 1e-3f && loopsM.Apart(FakeGame.AddressAt(0), FakeGame.AddressAt(AriaAt)) < 1e-3f
                && miraSees.ToolNote == "Aria synced the animations." && miraSees.LastBy == Entwine.Windows.IntimateBy.Them);
            Check($"sync, two plugins: the press went in a press record (kinds {string.Join(",", kinds ?? [])}), not intimate mode's, and neither plugin wrote its own user's clock",
                kinds != null && kinds.Contains(ToolsWire.PressKind) && !kinds.Contains(IntimateWire.Kind)
                && loopsA.Bodies[FakeGame.AddressAt(0)].Writes == 0 && loopsM.Bodies[FakeGame.AddressAt(0)].Writes == 0);
            lock (lines)
            {
                Check($"sync, two plugins: Mira's log says the press came from Aria's screen: \"{lines.FirstOrDefault(l => l.StartsWith("pairing: Aria Vale pressed Sync", StringComparison.Ordinal))}\"",
                    lines.Any(l => l.StartsWith("pairing: Aria Vale pressed Sync", StringComparison.Ordinal))
                    && lines.Any(l => l.StartsWith("animation sync: Aria Vale follows your loop (pressed on their screen", StringComparison.Ordinal)));
                Check($"sync, two plugins: Aria's screen knocked once, and its log says the press went into Mira's box ({lines.Count(l => l.StartsWith("pairing: knocked for Mira Sol", StringComparison.Ordinal))} knocks)",
                    lines.Count(l => l.StartsWith("pairing: knocked for Mira Sol", StringComparison.Ordinal)) == 1
                    && lines.Any(l => l.StartsWith("pairing: your press of Sync went into Mira Sol's box", StringComparison.Ordinal)));
            }

            // The press is over: about 4 s later Aria's screen stops telling, and 30 s after the knock Mira's stops
            // reading (here 3 s), and neither asks the mailbox anything more for Sync.
            var quiet = PairService.ToolsQuiet;
            PairService.ToolsQuiet = TimeSpan.FromSeconds(3);
            try
            {
                Until(() => false, 5000);
                var (putsAfter, readsAfter) = (aria.Mailbox.LivePuts, aria.Mailbox.LiveReads);
                Until(() => false, 2000);
                Check($"sync, two plugins: once the press is over, 2 s with nothing pressed: {aria.Mailbox.LivePuts - putsAfter} live box writes and {aria.Mailbox.LiveReads - readsAfter} reads",
                    aria.Mailbox.LivePuts == putsAfter && aria.Mailbox.LiveReads == readsAfter);
            }
            finally
            {
                PairService.ToolsQuiet = quiet;
            }
        }
        finally
        {
            FileLog.Heard -= Hear;
        }
    }
    /// <summary>
    /// The two plugins of a Sync scenario as they live on: each screen's made-up animation clocks for the two bodies as
    /// it draws them, and sixty frames a second by the clock on the wall (pairing on the main thread, then the render
    /// hook's part with the bodies drawn, Sync and Line up, then the main thread's part of Sync).
    /// </summary>
    private sealed class SyncRig
    {
        private static readonly FieldInfo SceneField = typeof(Deformer).GetField("scene", BindingFlags.NonPublic | BindingFlags.Instance)!;

        private readonly Lovers two;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private long frames;
        private (FakeGame Game, SyncChecks.Loops Loops, List<SceneMember> Scene, Body Own, Body Other)[] screens = [];

        public SyncChecks.Loops LoopsA { get; } = new();

        public SyncChecks.Loops LoopsM { get; private set; } = new();

        public SyncRig(Lovers two)
        {
            this.two = two;
            Seat(two.AriaHers, 0, LoopsA, 1.0f);
            Seat(two.AriaMira, MiraAt, LoopsA, 2.2f);
            two.Aria.Plugin.Tools.LoopGame = LoopsA;
            SeatMira();
        }

        /// <summary> Mira's screen as her plugin has it now, with clocks of its own: again after her plugin started anew. </summary>
        public void SeatMira()
        {
            LoopsM = new SyncChecks.Loops();
            Seat(two.MiraHers, 0, LoopsM, 3.1f);
            Seat(two.MiraAria, AriaAt, LoopsM, 0.4f);
            two.Mira.Plugin.Tools.LoopGame = LoopsM;
            screens =
            [
                (two.Aria, LoopsA, (List<SceneMember>)SceneField.GetValue(two.Aria.Deformer)!, two.AriaHers, two.AriaMira),
                (two.Mira, LoopsM, (List<SceneMember>)SceneField.GetValue(two.Mira.Deformer)!, two.MiraHers, two.MiraAria),
            ];
        }

        private static void Seat(Body body, int index, SyncChecks.Loops loops, float time)
        {
            body.Member.Address = FakeGame.AddressAt(index);
            body.Member.Looping = true;
            loops.Add(body.Member.Address, time);
        }

        public unsafe bool Until(Func<bool> done, int milliseconds)
        {
            var end = clock.ElapsedMilliseconds + milliseconds;
            while (clock.ElapsedMilliseconds < end)
            {
                var due = clock.ElapsedMilliseconds * 60 / 1000;
                if (frames >= due)
                {
                    Thread.Sleep(2);
                    continue;
                }

                frames = Math.Max(frames + 1, due - 3);
                foreach (var (game, loops, scene, own, other) in screens)
                {
                    if (frames % 12 == 0)
                        game.PairingTick();
                    else
                        game.Pairing.Tick();

                    loops.Step(1f / 60f);
                    lock (game.Deformer.Gate)
                    {
                        foreach (var body in new[] { own, other })
                        {
                            body.Character.ResetPose();
                            body.Editor.Begin(body.Character.Skel);
                            body.Member.Runtime.Editor = body.Editor;
                        }

                        game.Plugin.Tools.Frame(scene, own.Member, string.Empty, true, 1f / 60f);
                        foreach (var body in new[] { own, other })
                        {
                            body.Editor.End();
                            body.Member.Runtime.Editor = null;
                        }
                    }

                    game.Plugin.Tools.Tick();
                }

                if (done())
                    return true;
            }

            return done();
        }
    }

    /// <summary>
    /// Mira's plugin starts anew a few seconds after Aria's first press of Sync, once that knock is too old to count for
    /// a plugin that just started, and Aria presses again well within the time a knock is usually good for: the second
    /// press knocks again and reaches Mira's screen, as the chat line says it is on its way.
    /// </summary>
    private static void SyncAfterRestartScenario()
    {
        using var two = new Lovers();
        foreach (var game in new[] { two.Aria, two.Mira })
        {
            game.Config.AdultContent = false;
            game.Config.IntimateMode = false;
            game.Config.ActsEnabled = false;
        }

        var rig = new SyncRig(two);
        var lines = new List<string>();
        void Hear(string line)
        {
            if (line.StartsWith("pairing: ", StringComparison.Ordinal))
            {
                lock (lines)
                    lines.Add(line);
            }
        }

        int Knocks()
        {
            lock (lines)
                return lines.Count(l => l.StartsWith("pairing: knocked for Mira Sol", StringComparison.Ordinal));
        }

        var fresh = PairSync.KnockFresh;
        PairSync.KnockFresh = TimeSpan.FromSeconds(2);
        FileLog.Heard += Hear;
        try
        {
            rig.Until(() => false, 300);
            var paired = two.Aria.Pairing.StartPairing() & two.Mira.Pairing.StartPairing();
            var ready = paired && rig.Until(() => two.Aria.Config.Links is { Count: > 0 } && two.Mira.Config.Links is { Count: > 0 } && two.Aria.Pairing.LiveCarried && two.Mira.Pairing.LiveCarried, 8000);
            rig.Until(() => false, 3000);
            var tools = two.Aria.Plugin.Tools;
            tools.ViewOf(tools.Who("Mira Sol")).Sync?.Invoke();
            var first = ready && rig.Until(() => rig.LoopsM.Bodies[FakeGame.AddressAt(AriaAt)].Writes > 0, 3000);

            // Mira's plugin starts anew once the knock is older than a plugin that just started takes as one.
            rig.Until(() => false, 2500);
            two.RestartMira();
            rig.SeatMira();
            var back = rig.Until(() => two.Mira.Config.Links is { Count: > 0 } && two.Mira.Pairing.LiveCarried, 8000);
            rig.Until(() => false, 1500);

            var knocksBefore = Knocks();
            var said = tools.Command("sync Mira");
            var watch = Stopwatch.StartNew();
            var there = rig.Until(() => rig.LoopsM.Bodies[FakeGame.AddressAt(AriaAt)].Writes > 0, 4000);
            var thereAt = watch.ElapsedMilliseconds;
            rig.Until(() => false, 200);
            var miraSees = two.Mira.Plugin.Tools.ViewOf(two.Mira.Plugin.Tools.Who("Aria Vale"));
            Check($"sync, two plugins: Mira's plugin starts anew after Aria's first press ({first}, back {back}); Aria presses again: \"{said}\"; "
                  + $"it knocks again ({Knocks() - knocksBefore}) and reaches Mira's screen {(there ? $"{thereAt} ms" : "never")} later (\"{miraSees.ToolNote}\")",
                first && back && there && Knocks() - knocksBefore == 1 && said.EndsWith("On its way to their screen.", StringComparison.Ordinal)
                && miraSees.ToolNote == "Aria synced the animations." && rig.LoopsM.Apart(FakeGame.AddressAt(0), FakeGame.AddressAt(AriaAt)) < 1e-3f);
        }
        finally
        {
            FileLog.Heard -= Hear;
            PairSync.KnockFresh = fresh;
        }
    }
}
