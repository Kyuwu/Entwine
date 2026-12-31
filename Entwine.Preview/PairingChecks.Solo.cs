using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Pairs;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> Two whole plugins that are paired, one of the two in a round alone: what the other one's screen gets of it. </summary>
internal static partial class PairingChecks
{
    /// <summary> Returns how many checks failed. </summary>
    public static int RunSolo()
    {
        var (passedBefore, failedBefore) = (passed, failed);
        var (pause, round, fetch, settle, away, hold) = (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor, PairLive.HoldFor);
        (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery) = (TimeSpan.FromMilliseconds(15), TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(60));
        (PairSync.SettleFor, PairSync.AwaySettleFor, PairLive.HoldFor) = (TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(40), TimeSpan.FromSeconds(1));
        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        try
        {
            SoloBesideAPair();
        }
        finally
        {
            (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor, PairLive.HoldFor) = (pause, round, fetch, settle, away, hold);
            Theme.Snap(Palette.Entwine);
            Theme.Snap(true);
        }

        Console.WriteLine($"solo, whole plugin twice: {passed - passedBefore} passed, {failed - failedBefore} failed");
        return failed - failedBefore;
    }

    private static void SoloBesideAPair()
    {
        using var two = new Lovers();
        var (aria, mira) = (two.Aria, two.Mira);
        var (state, theirs) = (aria.Plugin.Intimate.State, mira.Plugin.Intimate.State);
        var cum = new List<string>();
        void Hear(string line)
        {
            if (line.StartsWith("cum: heard", StringComparison.Ordinal))
                cum.Add(line);
        }

        // What Mira's screen shows of Aria, frame by frame: a round, a hand that holds or pets, anything of a climax.
        var (frames, rounds, hands, bodies, peak) = (0, 0, 0, 0, 0f);
        string Seen() => $"{frames} frames, {rounds} with a round of Mira's own, {hands} with a hand of hers at something, {bodies} with her body in a round, climax up to {peak:F2}";
        var holds = false;
        two.BeforeFrame = game =>
        {
            if (game == aria)
            {
                if (holds)
                    aria.Deformer.HoldOn(two.AriaHers.Member, true, 77010, Vector2.Zero, Vector3.Zero);
                return;
            }

            frames++;
            rounds += theirs.Active ? 1 : 0;
            hands += two.MiraAria.Member.Runtime.Hands.Exists(hand => hand.Act != null) ? 1 : 0;
            bodies += two.MiraAria.Member.Runtime.Climax.Equals(default(ClimaxBody)) ? 0 : 1;
            peak = MathF.Max(peak, two.MiraAria.Member.Runtime.Climax.Level);
        };
        FileLog.Heard += Hear;
        try
        {
            aria.Config.CumEnabled = mira.Config.CumEnabled = aria.StepsCum = mira.StepsCum = true;
            two.Live(300);
            var paired = aria.Pairing.StartPairing() & mira.Pairing.StartPairing();
            var ready = paired && two.Until(() => two.AriaMira.Member.Source == SetupSource.Pair && two.MiraAria.Member.Source == SetupSource.Pair, 8000) && aria.Pairing.LiveCarried;
            two.Live(1000);

            aria.Command("intimate");
            var on = two.Until(() => state.Solo, 1000);
            var place = two.AriaHers.Member.Runtime.Spots.Find(spot => spot.IsShaft)?.Setup.Name ?? "Penis";
            holds = on && aria.Deformer.AskAct(two.AriaHers.Member, true, two.AriaHers.Member, place, ActKind.Hold, 77010, Vector2.Zero, 0f, Vector2.Zero, Vector3.Zero);
            two.Live(2500);
            Check($"solo: paired and 1.5 m apart, Aria is in it alone with her hand on herself ({ready}, {on}, {state.Touch.Moves}); Mira's screen shows her hand and her body in it, and Mira is in no round herself "
                  + $"({Seen()}, {mira.Deformer.RoundsWatched} watched)", ready && on && holds && state.Touch.Moves && rounds == 0 && hands > 60 && bodies > 60 && mira.Deformer.RoundsWatched == 1);

            aria.Plugin.Intimate.View.Faster?.Invoke();
            two.Live(2000);
            var (tempo, there) = (two.AriaHers.Member.Runtime.Tempo, two.MiraAria.Member.Runtime.Tempo);
            Check($"solo: faster, and her hand goes as fast on Mira's screen as on her own ({tempo:F2} here, {there:F2} there)", tempo > 1.03f && MathF.Abs(tempo - there) < 0.06f);

            aria.Plugin.Intimate.View.Climax?.Invoke();
            two.Until(() => state.Now.Phase == IntimatePhase.Build, 6000);
            two.Live(1800);
            aria.Plugin.Intimate.View.Slower?.Invoke();
            var built = peak;
            two.Live(2500);
            var ebbed = two.MiraAria.Member.Runtime.Climax.Level;
            Check($"solo: a climax held back is seen to build up on Mira's screen and to ebb again (up to {built:F2}, {ebbed:F2} after), and no cum is told ({cum.Count} heard; {Seen()})",
                state is { Solo: true, Flow.HasClimax: false } && cum.Count == 0 && built > 0.1f && ebbed < 0.05f && rounds == 0);
            peak = 0f;

            aria.Plugin.Intimate.View.Climax?.Invoke();
            var came = two.Until(() => state.Now.Phase == IntimatePhase.Climax, 15000);
            two.Live(4500);
            Check($"solo: one that comes tells Mira's plugin of the cum once ({string.Join("; ", cum)}), and her body shows the climax on Mira's screen ({Seen()})",
                came && cum.Count == 1 && cum[0].Contains("Aria Vale", StringComparison.Ordinal) && peak > 0.5f && rounds == 0);

            two.Together();
            var joined = two.Until(() => state.Partner != null && theirs.Active && aria.Plugin.Intimate.View.InStep && mira.Plugin.Intimate.View.InStep, 20000);
            Check($"solo: Mira steps up, and it is a round for two on both screens, in step ({joined}, \"{aria.Plugin.Intimate.View.Partner}\")", joined && !state.Solo);

            two.AriaMira.Character.Place(new Vector3(0f, 0f, 1.5f), 180f, 1f);
            two.MiraHers.Character.Place(new Vector3(0f, 0f, 1.5f), 180f, 1f);
            var apart = two.Until(() => state.Solo && !theirs.Active, 15000);
            Check($"solo: she steps back, and Aria is alone again while Mira's round is over ({apart})", apart);
            var again = two.Until(() => mira.Deformer.RoundsWatched == 1 && two.MiraAria.Member.Runtime.Climax.Rate > 0f, 6000);
            Check($"solo: alone again after a round together, Mira's screen shows her in it once more ({mira.Deformer.RoundsWatched} watched)", again);
            aria.Command("intimate off");
            var over = two.Until(() => mira.Deformer.RoundsWatched == 0, 4000);
            Check($"solo: and it is over there when Aria ends it ({mira.Deformer.RoundsWatched} watched)", over);

            // The pause sign on the menu of a round: there with a pair only, and one press ends the round on both screens.
            aria.Command("intimate");
            two.Until(() => state.Solo, 1000);
            two.Live(300);
            var alone = aria.Plugin.Intimate.View.MayPause;
            two.Together();
            var pal = two.Until(() => state.Partner != null && theirs.Active && aria.Plugin.Intimate.View.MayPause, 20000);
            aria.Plugin.Intimate.View.PausePair!();
            var here = !state.Active;
            var left = two.Until(() => !state.Active && !theirs.Active && !aria.Plugin.Intimate.View.MayPause, 15000);
            var link = (aria.Config.Links ?? []).Find(one => one.Name == "Mira Sol");
            Check($"solo: the menu of a round with a pair has a pause ({pal}; alone {alone}): a press ends it here at once and there soon after ({here}, {left}), and the pair is paused (\"{aria.Plugin.Toasts.All.LastOrDefault()?.Title}\")",
                pal && !alone && here && left && link != null && aria.Config.IsPaused(link) && aria.Plugin.Toasts.All.LastOrDefault()?.Title == "Mira is paused");
        }
        finally
        {
            FileLog.Heard -= Hear;
        }
    }
}
