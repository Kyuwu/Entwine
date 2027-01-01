using System;
using System.Linq;
using System.Reflection;
using Entwine.Cum;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Pairs;

namespace Entwine.Preview;

/// <summary> Two whole plugins that are paired: what one of them holds, as the other one's plugin has it. </summary>
internal static partial class PairingChecks
{
    /// <summary> Returns how many checks failed. </summary>
    public static int RunHeldIn()
    {
        var (passedBefore, failedBefore) = (passed, failed);
        var (pause, round, fetch, settle, away, hold) = (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor, PairLive.HoldFor);
        (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery) = (TimeSpan.FromMilliseconds(15), TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(60));
        (PairSync.SettleFor, PairSync.AwaySettleFor, PairLive.HoldFor) = (TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(40), TimeSpan.FromSeconds(1));
        try
        {
            HeldInTold();
        }
        finally
        {
            (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor, PairLive.HoldFor) = (pause, round, fetch, settle, away, hold);
        }

        Console.WriteLine($"held, whole plugin twice: {passed - passedBefore} passed, {failed - failedBefore} failed");
        return failed - failedBefore;
    }

    private static void HeldInTold()
    {
        using var two = new Lovers();
        var (aria, mira) = (two.Aria, two.Mira);
        aria.Config.CumEnabled = mira.Config.CumEnabled = aria.StepsCum = mira.StepsCum = true;
        two.Live(300);
        var (hers, here) = (mira.Plugin.Cum, aria.Plugin.Cum);
        var (own, seen) = (CumService.KeyOf(two.MiraHers.Member.Name), CumService.KeyOf(two.AriaMira.Member.Name));
        void Climaxes()
        {
            for (var p = 0; p < Climax.Pulses; p++)
                hers.Held.Add(own, 0, Climax.PulseStrengths[p], 1f, p + 1, 5);
        }

        // She holds it before the two are paired, so it is there for somebody who only comes now.
        hers.Plug(0, true);
        two.Live(200);
        Climaxes();
        Climaxes();
        two.Live(300);
        var paired = aria.Pairing.StartPairing() & mira.Pairing.StartPairing();
        var ready = paired && two.Until(() => two.AriaMira.Member.Source == SetupSource.Pair && two.MiraAria.Member.Source == SetupSource.Pair, 8000);
        var there = two.Until(() => here.Held.Of(seen, 0).Loads > 1.9f, 4000);
        Check($"held: paired just now, and Aria's plugin knows what Mira holds, and of the plug ({ready}, {here.Held.Of(seen, 0)})", ready && there && here.Held.Of(seen, 0) is { Is: HeldIs.Held, Plug: true });
        bool Shows(Member body) => body.Sockets.Any(s => s.Enter.Holds > 1.9f && s.Enter.Stays > 0.3f);
        Check("held: her belly shows it, on her own screen and on Aria's", two.Until(() => Shows(two.MiraHers.Member.Runtime) && Shows(two.AriaMira.Member.Runtime), 3000));
        Check($"held: Mira's plugin has nothing of Aria's, who holds nothing ({mira.Plugin.Cum.Held.Of(CumService.KeyOf(two.MiraAria.Member.Name), 0)})", mira.Plugin.Cum.Held.Of(CumService.KeyOf(two.MiraAria.Member.Name), 0) == default);

        hers.Plug(0, false);
        var drips = two.Until(() => here.Held.Of(seen, 0) is { Is: HeldIs.Drips, Plug: false }, 3000);
        two.Live(1500);
        var (mine, told) = (hers.Held.Of(own, 0).Loads, here.Held.Of(seen, 0).Loads);
        Check($"held: the plug out, it drips on both screens in step ({mine:F2} and {told:F2})", drips && MathF.Abs(mine - told) < 0.05f && mine < 1.65f);

        var said = hers.PushOut();
        var pushes = two.Until(() => here.Held.Of(seen, 0).Is == HeldIs.Pushed, 3000);
        var empty = two.Until(() => here.Held.Of(seen, 0).Loads == 0f, 12000);
        Check($"held: Push out (\"{said}\") is seen there, and that it is empty at the end ({pushes}, {empty})", said == CumService.Pushing && pushes && empty);
        Check("held: empty, her belly is flat there again", two.Until(() => two.AriaMira.Member.Runtime.Sockets.All(s => s.Enter.Holds == 0f && s.Enter.Stays < 0.01f), 4000));

        // Cleaned, and adult content off over here: nothing of it is left.
        hers.Plug(0, true);
        two.Live(200);
        Climaxes();
        var back = two.Until(() => here.Held.Of(seen, 0).Loads > 0.9f, 4000);
        hers.Clean(all: false);
        var clean = two.Until(() => here.Held.Of(seen, 0) is { Loads: 0f, Plug: true }, 3000);
        Check($"held: a clean is told, and that the plug stays ({back}, {clean})", back && clean);
        Climaxes();
        two.Until(() => here.Held.Of(seen, 0).Loads > 0.9f, 4000);

        // On both menus: hers fills by what she holds, and his shows the same at her places; also once the round is over and the menus stay.
        aria.Config.IntimateMenuStays = mira.Config.IntimateMenuStays = true;
        var (his, her) = (aria.Plugin.Intimate.View, mira.Plugin.Intimate.View);
        bool Fills() => her.OwnHolds[0].Loads is > 0.3f and < 1.1f && MathF.Abs(his.TheirHolds[0].Loads - her.OwnHolds[0].Loads) < 0.05f && his.OwnHolds[0] == default && her.TheirHolds[0] == default;
        string Says() => $"{her.OwnHolds[0].Loads:F2} on hers, {his.TheirHolds[0].Loads:F2} on his";
        two.Together();
        var on = two.Until(() => his.Active && her.Active && !her.Solo, 6000);
        two.Live(300);
        Check($"held: in a round it fills her place on both menus ({on}, {Says()}), and Push out has its place where a body can hold something, as on Overview ({her.Cum.Holds}, {his.Cum.Holds})", on && Fills() && her.Cum.Holds && his.Cum.Holds == (here.OwnOpen(0) || here.OwnOpen(1)));
        foreach (var body in new[] { two.AriaMira, two.MiraHers })
            body.Character.Place(new System.Numerics.Vector3(0f, 0f, 1.5f), 180f, 1f);
        var stays = two.Until(() => his.Lingers && her.Lingers, 12000);
        two.Live(300);
        Check($"held: the round over, both menus stay with it, running out ({stays}, {Says()}, {her.OwnHolds[0].Is}), and she can push it out ({her.Cum.MayPushOut})", stays && Fills() && her.OwnHolds[0].Is == HeldIs.Drips && her.Cum.MayPushOut);

        Climaxes();
        two.Until(() => here.Held.Of(seen, 0).Loads > 0.9f, 4000);
        aria.Config.AdultContent = false;
        var gone = two.Until(() => here.Held.Of(seen, 0) == default, 2000);
        two.Live(1500);
        Check("held: with adult content off nothing of it is known here, whatever is said", gone && here.Held.Of(seen, 0) == default);

        // With nothing in and no plug it shows in the opening. Cleaned, that is gone in the same frame: not laid anew by the count from before.
        // These bodies have no skin there to lay it on, so it goes by the opening that is kept for it.
        var holes = (Array)typeof(CumSim).GetField("holes", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(hers.Sim)!;
        bool Kept() => holes.Cast<object>().Any(hole => hole.GetType().GetField("On")!.GetValue(hole) is true && hole.GetType().GetField("Body")!.GetValue(hole) is ulong body && body == own);
        Climaxes();
        var fills = two.Until(Kept, 3000);
        hers.Clean(all: false);
        var (wiped, kept) = (two.Until(() => hers.Held.Of(own, 0).Loads == 0f, 3000), Kept());
        Check($"held: cleaned, nothing shows in the opening any more, not for a frame ({fills}, {wiped}, {kept})", fills && wiped && !kept);
    }
}
