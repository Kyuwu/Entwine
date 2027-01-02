using System;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Pairs;
using Entwine.Pops;

namespace Entwine.Preview;

/// <summary> Two whole plugins that are paired: each has moodles of its own come at the moments of their one round. </summary>
internal static partial class PairingChecks
{
    internal static void RunMoments(Action<string, bool> check)
    {
        var (pause, round, fetch, settle, away, hold) = (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor, PairLive.HoldFor);
        (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery) = (TimeSpan.FromMilliseconds(15), TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(60));
        (PairSync.SettleFor, PairSync.AwaySettleFor, PairLive.HoldFor) = (TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(40), TimeSpan.FromSeconds(1));
        try
        {
            MomentsOfTwo(check);
        }
        finally
        {
            (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor, PairLive.HoldFor) = (pause, round, fetch, settle, away, hold);
        }
    }

    private static void MomentsOfTwo(Action<string, bool> check)
    {
        using var two = new Lovers();
        var (aria, mira, clock) = (two.Aria, two.Mira, Stopwatch.StartNew());
        aria.Config.CumEnabled = mira.Config.CumEnabled = aria.StepsCum = mira.StepsCum = true;
        two.Live(500);
        var paired = aria.Pairing.StartPairing() & mira.Pairing.StartPairing();
        var ready = paired && two.Until(() => two.AriaMira.Member.Source == SetupSource.Pair && two.MiraAria.Member.Source == SetupSource.Pair, 8000);
        var (his, hers) = (Shots.MoodlesForEach(aria), Shots.MoodlesForEach(mira));

        // Mira picked only two of them.
        mira.Config.MomentPops = mira.Config.MomentPops!.Where(pick => pick.Key is nameof(Moment.Climax) or nameof(Moment.Full)).ToDictionary();
        two.BeforeFrame = game =>
        {
            var still = aria.Plugin.Intimate.State.Now.Phase is IntimatePhase.Climax or IntimatePhase.After;
            var at = new Vector3(0f, 0.05f, 0.12f + (still ? -0.02f : 0.03f * MathF.Sin(2f * MathF.PI * 0.8f * (float)clock.Elapsed.TotalSeconds)));
            (ReferenceEquals(game, aria) ? two.AriaMira : two.MiraHers).Character.Place(at, 180f, 1f);
            game.Plugin.Pops.Tick(1f / 60f);
        };
        var goes = two.Until(() => his.Contains("+Thrusting") && aria.Plugin.Intimate.State.InStep(aria.Plugin.Intimate.Clock()), 9000);
        check($"with a pair: on his screen it is in and thrusting, and she has none of it, as she picked none ({ready}; {string.Join(" ", his)}; {string.Join(" ", hers)})", ready && goes && Shots.Came(his) == "Vagina Thrusting" && hers.Count == 0);
        aria.Plugin.Intimate.View.Climax?.Invoke();
        var rests = two.Until(() => his.Contains("+Resting"), 25000);
        two.Live(1500);
        check($"with a pair: his press of Climax is one on both screens, each with what they picked ({string.Join(" ", his)}; {string.Join(" ", hers)})",
            rests && Shots.Came(his) == "Vagina Thrusting Close Climax Resting" && hers is ["+Climax", "+Full", "-Climax"]);
    }
}
