using System;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Dalamud.Game.ClientState.Conditions;
using Entwine.Cum;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Pairs;

namespace Entwine.Preview;

internal static partial class PairingChecks
{
    /// <summary> The same two plugins: a no for Aria also reaches what she left in Mira before a zone or a fight, and what she left in somebody else.
    /// What the rule does to the place of a pull-out is not saved as Aria's own pick. </summary>
    private static void CumRulesPast()
    {
        const string AriaName = "Aria Vale", MiraName = "Mira Sol", LinaName = "Lina Faye";
        using var two = new Lovers();
        var (aria, mira) = (two.Aria, two.Mira);
        var (a, m) = (aria.Plugin.Intimate.View, mira.Plugin.Intimate.View);
        var views = new CumPieceView[4096];
        foreach (var game in new[] { aria, mira })
            (game.Config.AdultContent, game.Config.IntimateMode, game.Config.CumEnabled, game.StepsCum) = (true, true, true, true);
        (aria.Config.IntimatePullOut, aria.Config.IntimateAim) = (true, (int)FinishAim.Face);

        two.Live(300);
        var paired = aria.Pairing.StartPairing() & mira.Pairing.StartPairing();
        var ready = paired && two.Until(() => two.AriaMira.Member.Source == SetupSource.Pair && two.MiraAria.Member.Source == SetupSource.Pair, 8000);
        void MiraPicks(PairCum upTo) => mira.Pairing.Pick(mira.Identity, aria.Identity, rule => rule.Cum = upTo);

        // ---- the place Aria picked last ----
        MiraPicks(PairCum.Inside);
        var heard = two.Until(() => two.AriaMira.Member.Runtime.CumFromUser == PairCum.Inside, 6000);
        two.Live(300);
        two.Together();
        two.Until(() => a.Active && m.Active && a.InStep && m.InStep, 8000);
        two.Live(300);
        var shows = (FinishAim)a.Aim;
        a.PickFinish?.Invoke(false);
        two.Live(100);
        Check($"cum rules, two plugins: Aria has pull out, on the face from last time; with none on Mira's face it is the {shows} here, and with Inside pressed the {(FinishAim)aria.Config.IntimateAim} is still kept for the next one",
            ready && heard && shows == FinishAim.Chest && !aria.Config.IntimatePullOut && aria.Config.IntimateAim == (int)FinishAim.Face);

        // ---- what Mira holds of hers ----
        var (hers, there) = (mira.Plugin.Cum, aria.Plugin.Cum);
        var own = CumService.KeyOf(MiraName);
        float Holds() => hers.Held.Of(own, 0).Loads;
        float Told() => there.Held.Of(own, 0).Loads;
        bool Filled()
        {
            MiraPicks(PairCum.Anywhere);
            two.Until(() => two.AriaMira.Member.Runtime.CumFromUser == PairCum.Anywhere, 6000);
            two.Together();
            two.Until(() => a.Active && m.Active, 8000);
            two.Live(200);
            hers.Plug(0, true);
            aria.Plugin.Cum.Shoot();
            return two.Until(() => Holds() > 0.8f && Told() > 0.8f, 9000);
        }

        var filled = Filled();
        mira.Conditions.Add(ConditionFlag.InCombat);
        two.Live(300);
        MiraPicks(PairCum.Inside);
        two.Live(100);
        var (rests, fight) = (!hers.On, Holds());
        MiraPicks(PairCum.Body);
        two.Live(60);
        var gone = Holds();
        var told = two.Until(() => Told() == 0f, 4000);
        mira.Conditions.Clear();
        two.Live(300);
        Check($"cum rules, two plugins: in a fight Mira still holds it ({fight:F2}), with Inside for Aria too; with On my body it is gone in the middle of the fight ({gone:F2}), after it as well ({Holds():F2}), and Aria is told so ({Told():F2})",
            filled && rests && fight > 0.8f && gone == 0f && Holds() == 0f && told);

        // ---- paused in the middle of a fight ----
        filled = Filled();
        mira.Conditions.Add(ConditionFlag.InCombat);
        two.Live(300);
        fight = Holds();
        mira.Pairing.Pause(mira.Identity, aria.Identity, null);
        two.Live(60);
        gone = Holds();
        mira.Conditions.Clear();
        two.Live(200);
        var afterwards = Holds();
        mira.Pairing.Resume(mira.Identity, aria.Identity);
        var resumed = two.Until(() => two.AriaMira.Member.Source == SetupSource.Pair && two.MiraAria.Member.Source == SetupSource.Pair, 8000);
        Check($"cum rules, two plugins: Aria paused in a fight, what she left is off the count at once ({fight:F2}, {gone:F2}, {afterwards:F2}), and resumed they are a pair again", filled && fight > 0.8f && gone == 0f && afterwards == 0f && resumed);
        two.Live(500);

        // ---- what she left in somebody else ----
        two.AriaMira.Character.Place(new Vector3(0f, 0f, 1.2f), 180f, 1f);
        two.MiraHers.Character.Place(new Vector3(0f, 0f, 1.2f), 180f, 1f);
        var lina = mira.Add(LinaName, Entwine.Tests.FakeCharacter.WithSockets(new Vector3(0f, 0.95f, 1.12f), 180f), SetupSource.None);
        try
        {
            mira.Seat(lina, 31, 1031);
            mira.Deformer.ReceiveFromLink(31, ShareCode.EncodeForPairs(CharacterSetup.CreateOpen(LinaName), adult: true), out _, Trust.Pair);
            mira.AssignFromLinks();
            two.Live(300);
            (int Body, int Head) Over(string whose, Body under)
            {
                // Lina hangs over whoever it is about, and what this one left in her is pushed out over them.
                var (sim, her) = (mira.Plugin.Cum.Sim, CumService.KeyOf(LinaName));
                mira.Plugin.Cum.Clean(all: true);
                var at = under.Character.World(Vector3.Zero);
                lina.Character.Place(at + new Vector3(0f, 0.95f, at.Z > 0.5f ? -0.08f : 0.08f), 180f, 1f);
                two.Live(100);
                var most = (Body: 0, Head: 0);
                for (var k = 0; k < 6; k++)
                    sim.Fill(her, 0, 1f, CumService.KeyOf(whose), 5 + k);
                two.Live(60);
                sim.PushOut(her, 0);
                two.Until(() =>
                {
                    var now = CumOn(mira, under.Name, views);
                    most = (Math.Max(most.Body, now.Body), Math.Max(most.Head, now.Head));
                    return false;
                }, 3000);
                return most;
            }

            MiraPicks(PairCum.Anywhere);
            two.Live(60);
            var all = Over(AriaName, two.MiraHers);
            MiraPicks(PairCum.Nowhere);
            two.Live(60);
            var none = Over(AriaName, two.MiraHers);
            var mine = Over(MiraName, two.MiraHers);
            Check($"cum rules, two plugins: what Aria left in Lina runs out over Mira and onto her with Anywhere ({all.Body + all.Head} pieces), not at all with Nowhere for Aria ({none.Body + none.Head}); her own still does ({mine.Body + mine.Head})",
                all.Body + all.Head > 5 && none is { Body: 0, Head: 0 } && mine.Body + mine.Head > 5);

            var before = Over(MiraName, two.MiraAria);
            aria.Pairing.Pick(aria.Identity, mira.Identity, rule => rule.Cum = PairCum.Nowhere);
            var knows = two.Until(() => two.MiraAria.Member.Runtime.CumFromUser == PairCum.Nowhere, 6000);
            var after = Over(MiraName, two.MiraAria);
            Check($"cum rules, two plugins: the other way round, what Mira left in Lina runs out onto Aria as it comes ({before.Body + before.Head}), and not with Nowhere picked by Aria ({after.Body + after.Head})",
                knows && before.Body + before.Head > 5 && after is { Body: 0, Head: 0 });
        }
        finally
        {
            lock (mira.Deformer.Gate)
                mira.Deformer.Remove(lina.Member);
            mira.Bodies.Remove(lina);
            lina.Character.Dispose();
        }

        // ---- another zone ----
        mira.Plugin.Cum.Clean(all: true);
        aria.Pairing.Pick(aria.Identity, mira.Identity, rule => rule.Cum = PairCum.Anywhere);
        filled = Filled();
        typeof(CumService).GetMethod("OnZone", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(hers, [0u]);
        lock (mira.Deformer.Gate)
            mira.Deformer.Remove(two.MiraAria.Member);
        mira.Bodies.Remove(two.MiraAria);
        two.Live(200);
        var kept = Holds();
        MiraPicks(PairCum.Nowhere);
        two.Live(60);
        gone = Holds();
        var back = mira.Add(AriaName, two.MiraAria.Character, SetupSource.None);
        mira.Seat(back, AriaAt, 1000 + AriaAt);
        var again = two.Until(() => back.Member is { Source: SetupSource.Pair, Runtime.CumOnUser: PairCum.Nowhere }, 8000);
        told = two.Until(() => Told() == 0f, 4000);
        Check($"cum rules, two plugins: in another zone, without Aria there, Mira holds what she left ({kept:F2}); with Nowhere for her none of it ({gone:F2}), also as she is back ({Holds():F2}), and Aria is told so ({Told():F2})",
            filled && kept > 0.8f && gone == 0f && again && Holds() == 0f && told);

        Check($"cum rules, two plugins: nothing went wrong in either ({aria.Plugin.Cum.Fault}{mira.Plugin.Cum.Fault}{aria.Deformer.Fault}{mira.Deformer.Fault})",
            aria.Plugin.Cum.Fault.Length == 0 && mira.Plugin.Cum.Fault.Length == 0 && aria.Deformer.Fault == null && mira.Deformer.Fault == null);
    }
}
