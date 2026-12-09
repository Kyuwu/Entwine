using System;
using System.Linq;
using Entwine.Pairing;
using Entwine.Pairs;

namespace Entwine.Preview;

// How much two paired plugins ask of the mailbox while nobody presses anything: both close together, adult content,
// intimate mode and (unless asked) pets and holds off. Counted with the real timings, once the two have paired.
internal static partial class PairingChecks
{
    /// <summary> "traffic [seconds] [acts]": prints the mailbox's writes and reads per minute for both plugins together. </summary>
    public static int RunTrafficProbe(string[] args)
    {
        var seconds = args.Length > 1 && int.TryParse(args[1], out var given) ? given : 60;
        var acts = args.Contains("acts");
        var real = (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor);
        PairingSession.Pause = TimeSpan.FromMilliseconds(15);
        PairService.RoundEvery = TimeSpan.FromMilliseconds(20);
        PairSync.FetchEvery = TimeSpan.FromMilliseconds(60);
        PairSync.SettleFor = TimeSpan.FromMilliseconds(20);
        PairSync.AwaySettleFor = TimeSpan.FromMilliseconds(40);
        try
        {
            using var two = new Lovers();
            var (aria, mira) = (two.Aria, two.Mira);
            foreach (var game in new[] { aria, mira })
            {
                game.Config.AdultContent = false;
                game.Config.IntimateMode = false;
                game.Config.ActsEnabled = acts;
                for (var i = 0; i < game.Players.Count; i++)
                    game.Players[i] = game.Players[i] with { Distance = 2f };
            }

            two.Live(300);
            var paired = aria.Pairing.StartPairing() & mira.Pairing.StartPairing();
            var ready = paired && two.Until(() => aria.Config.Links is { Count: > 0 } && mira.Config.Links is { Count: > 0 } && aria.Pairing.LiveCarried && mira.Pairing.LiveCarried, 8000);
            (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor) = real;

            var box = aria.Mailbox;
            var (puts, reads, livePuts, liveReads) = (box.Puts, box.Reads, box.LivePuts, box.LiveReads);
            two.Live(seconds * 1000);
            var perMinute = 60.0 / seconds;
            Console.WriteLine(FormattableString.Invariant(
                $"traffic ({(ready ? "paired" : "NOT PAIRED")}, pets and holds {(acts ? "on" : "off")}, {seconds} s, both plugins together, per minute): live box writes {(box.LivePuts - livePuts) * perMinute:F1}, live box reads {(box.LiveReads - liveReads) * perMinute:F1}, other writes {(box.Puts - puts - (box.LivePuts - livePuts)) * perMinute:F1}, other reads {(box.Reads - reads - (box.LiveReads - liveReads)) * perMinute:F1}"));
            return ready ? 0 : 1;
        }
        finally
        {
            (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor) = real;
        }
    }
}
