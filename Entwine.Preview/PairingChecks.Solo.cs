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
        var (frames, rounds, hands, bodies) = (0, 0, 0, 0);
        string Seen() => $"{frames} frames, {rounds} with a round, {hands} with a hand of hers at something, {bodies} with anything of a climax";
        bool Nothing() => frames > 60 && rounds + hands + bodies == 0;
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
            Check($"solo: paired and 1.5 m apart, Aria is in it alone with her hand on herself ({ready}, {on}, {state.Touch.Moves}); on Mira's screen nothing of it shows ({Seen()})",
                ready && on && holds && state.Touch.Moves && Nothing());

            aria.Plugin.Intimate.View.Climax?.Invoke();
            two.Until(() => state.Now.Phase == IntimatePhase.Build, 6000);
            aria.Plugin.Intimate.View.Slower?.Invoke();
            two.Live(2500);
            Check($"solo: a climax held back tells nobody anything ({cum.Count} heard; {Seen()})", state is { Solo: true, Flow.HasClimax: false } && cum.Count == 0 && Nothing());

            aria.Plugin.Intimate.View.Climax?.Invoke();
            var came = two.Until(() => state.Now.Phase == IntimatePhase.Climax, 15000);
            two.Live(4500);
            Check($"solo: one that comes tells Mira's plugin once ({string.Join("; ", cum)}), and of the hand, the pace and the body still nothing ({Seen()})",
                came && cum.Count == 1 && cum[0].Contains("Aria Vale", StringComparison.Ordinal) && Nothing());

            two.Together();
            var joined = two.Until(() => state.Partner != null && theirs.Active && aria.Plugin.Intimate.View.InStep && mira.Plugin.Intimate.View.InStep, 20000);
            Check($"solo: Mira steps up, and it is a round for two on both screens, in step ({joined}, \"{aria.Plugin.Intimate.View.Partner}\")", joined && !state.Solo);

            two.AriaMira.Character.Place(new Vector3(0f, 0f, 1.5f), 180f, 1f);
            two.MiraHers.Character.Place(new Vector3(0f, 0f, 1.5f), 180f, 1f);
            var apart = two.Until(() => state.Solo && !theirs.Active, 15000);
            Check($"solo: she steps back, and Aria is alone again while Mira's round is over ({apart})", apart);
        }
        finally
        {
            FileLog.Heard -= Hear;
        }
    }
}
