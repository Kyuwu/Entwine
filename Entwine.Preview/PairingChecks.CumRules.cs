using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Cum;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Pairs;
using Entwine.Windows;

namespace Entwine.Preview;

internal static partial class PairingChecks
{
    /// <summary> How far a pair's cum may go, with two whole plugins: Aria's plug is in Mira, and Mira picks for Aria. </summary>
    public static int RunCumRules(string? output, string fonts)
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
            // Parts that know nothing of each other, to run side by side: ENTWINE_ONLY says which, and any other word is all of it.
            var only = Environment.GetEnvironmentVariable("ENTWINE_ONLY") ?? string.Empty;
            var all = only is not ("rules" or "past" or "comes-both" or "comes-nopenis" or "comes-novagina");
            if (all || only == "rules")
            {
                CumByName();
                CumRulesScenario(output, fonts);
            }

            if (all || only == "past")
                CumRulesPast();
            if (all || only == "comes-both")
                CumComesOut(true, true);
            if (all || only == "comes-nopenis")
                CumComesOut(false, true);
            if (all || only == "comes-novagina")
                CumComesOut(true, false);
        }
        finally
        {
            (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor) = (pause, round, fetch, settle, away);
        }

        Console.WriteLine($"cum by the rules, whole plugin twice: {passed - passedBefore} passed, {failed - failedBefore} failed");
        return failed - failedBefore;
    }

    /// <summary> One whom only a sync plugin tells of has no identity here: what was picked is found by the name. </summary>
    private static void CumByName()
    {
        static PairRule Own(string who, PairCum cum, PairClose close = PairClose.All) => new() { Identity = who, Own = true, Cum = cum, Close = close };
        var config = new Configuration
        {
            PairRules = [new PairRule { Cum = PairCum.Inside }, Own("Mira Sol@33", PairCum.Body), Own("Mira Sol@44", PairCum.Nowhere), Own("Lina Faye@33", PairCum.Anywhere), Own("Kio Aster@33", PairCum.Anywhere, PairClose.Friends)],
        };
        Check("cum rules, by name: the least of two of that name, everyone else's without any, nowhere with somebody kept at a distance, and anywhere with nothing picked",
            PairRules.CumNamed(config, "Mira Sol") == PairCum.Nowhere && PairRules.CumNamed(config, "Lina Faye") == PairCum.Anywhere && PairRules.CumNamed(config, "Mira") == PairCum.Inside
            && PairRules.CumNamed(config, "Nym Tavi") == PairCum.Inside && PairRules.CumNamed(config, "Kio Aster") == PairCum.Nowhere && PairRules.CumNamed(new Configuration(), "Mira Sol") == PairCum.Anywhere);
    }

    /// <summary> What of one's cum lies on another on this screen: on the head, and anywhere else. </summary>
    private static (int Body, int Head) CumOn(FakeGame game, string whose, CumPieceView[] views)
    {
        var (cum, key) = (game.Plugin.Cum, CumService.KeyOf(whose));
        var n = Math.Min(cum.Sim.Pieces(views), views.Length);
        var (body, head) = (0, 0);
        var up = HeadOf(game, whose).Y - 0.03f;
        for (var k = 0; k < n; k++)
        {
            if (views[k].Stage == CumPieceStage.Skin && views[k].Body == key)
                (body, head) = views[k].At.Y > up ? (body, head + 1) : (body + 1, head);
        }

        return (body, head);
    }

    /// <summary> The middle of a standing body's head on this screen. </summary>
    private static Vector3 HeadOf(FakeGame game, string name)
    {
        var body = game.Bodies.First(body => body.Name == name).Character;
        return body.World(body.Rest("j_kao").Pos + new Vector3(0f, 0.06f, 0f));
    }

    private static void CumRulesScenario(string? output, string fonts)
    {
        const string AriaName = "Aria Vale", MiraName = "Mira Sol";
        using var two = new Lovers();
        var (aria, mira) = (two.Aria, two.Mira);
        var (a, m) = (aria.Plugin.Intimate.View, mira.Plugin.Intimate.View);
        var views = new CumPieceView[4096];
        foreach (var game in new[] { aria, mira })
            (game.Config.AdultContent, game.Config.IntimateMode, game.Config.CumEnabled, game.StepsCum) = (true, true, true, true);

        two.Live(300);
        var paired = aria.Pairing.StartPairing() & mira.Pairing.StartPairing();
        var ready = paired && two.Until(() => two.AriaMira.Member.Source == SetupSource.Pair && two.MiraAria.Member.Source == SetupSource.Pair, 8000);
        two.Live(300);
        two.Together();
        var began = two.Until(() => a.Active && m.Active && a.InStep && m.InStep, 8000);
        two.Live(300);

        float In(FakeGame game) => game.Plugin.Cum.Sim.FillOf(CumService.KeyOf(MiraName), 0);
        void MiraPicks(PairCum upTo) => mira.Pairing.Pick(mira.Identity, aria.Identity, rule => rule.Cum = upTo);
        void AriaPicks(PairCum upTo) => aria.Pairing.Pick(aria.Identity, mira.Identity, rule => rule.Cum = upTo);
        bool Heard(PairCum upTo) => two.Until(() => two.AriaMira.Member.Runtime.CumFromUser == upTo, 6000);

        // ---- as it comes ----
        var free = !a.FinishSettled && !m.FinishSettled && aria.Pairing.CumOf(mira.Identity) == PairCum.Anywhere && two.AriaMira.Member.Runtime is { CumOnUser: PairCum.Anywhere, CumFromUser: PairCum.Anywhere };
        var said = aria.Plugin.Cum.Shoot();
        two.Until(() => In(aria) > 0.3f && In(mira) > 0.3f, 6000);
        Check($"cum rules, two plugins: as it comes Aria's Cum button while in fills Mira on both screens ({In(aria):F2}, {In(mira):F2})", ready && began && free && said == CumService.Cumming && In(aria) > 0.3f && In(mira) > 0.3f);
        two.Until(() => !aria.Plugin.Intimate.View.Cum.Coming, 6000);

        // ---- on the body only, picked by Mira ----
        MiraPicks(PairCum.Body);
        two.Live(40);
        var atOnce = In(mira);
        var heard = Heard(PairCum.Body);
        two.Live(40);
        Check($"cum rules, two plugins: Mira picks On my body: what fills her is gone at once on her screen ({atOnce:F2}), and on Aria's as her new setup gets there ({In(aria):F2})", atOnce == 0f && heard && In(aria) == 0f);

        two.Until(() => a.FinishSettled && m.FinishSettled, 3000);
        Check($"cum rules, two plugins: both menus have the finish settled as a pull-out and say why (\"{a.PullOutHeld}\", \"{m.PullOutHeld}\"); it is in all the same",
            a is { FinishSettled: true, PullOut: true, PullOutHeld: "Mira doesn't want it inside." } && m is { FinishSettled: true, PullOut: true, PullOutHeld: "You picked: not inside you." }
            && !aria.Plugin.Intimate.State.KeepsOut(aria.Plugin.Intimate.Clock()));
        Picture("intimate-pair-cum-settled");

        var refused = aria.Plugin.Cum.Shoot();
        two.Live(100);
        Check($"cum rules, two plugins: Aria's Cum button while in says so and does nothing (\"{refused}\", \"{a.Cum.WhyNot}\")", refused == CumService.NotInsideWords && a.Cum is { MayCum: false, WhyNot: CumService.NotInsideWords, Shows: true });

        // An Entwine from before presses all the same: Mira's own screen keeps it out of her.
        mira.Plugin.Cum.Hear(AriaAt, 1000 + AriaAt, AriaName, new CumNews(200, 0, 9, CumWhat.Shot, 0), 0, true, false);
        two.Live(4500);
        Check($"cum rules, two plugins: a press while in by one whose Entwine does not know of it fills nothing on Mira's screen ({In(mira):F2})", In(mira) == 0f);

        a.PickFinish?.Invoke(false);
        a.Climax?.Invoke();
        var came = two.Until(() => aria.Plugin.Intimate.State.Now.Phase == IntimatePhase.Climax && mira.Plugin.Intimate.State.Now.Phase == IntimatePhase.Climax, 20000);
        two.Live(300);
        var kept = aria.Plugin.Intimate.State.KeepsOut(aria.Plugin.Intimate.Clock()) && mira.Plugin.Intimate.State.KeepsOut(mira.Plugin.Intimate.Clock());
        two.Until(() => aria.Plugin.Intimate.State.Now.Phase == IntimatePhase.After && mira.Plugin.Intimate.State.Now.Phase == IntimatePhase.After, 10000);
        two.Live(500);
        var (hers, his) = (CumOn(mira, MiraName, views), CumOn(aria, MiraName, views));
        Check($"cum rules, two plugins: Inside pressed before the climax changes nothing: it comes out on both screens and lands on her, nothing in her ({In(aria):F2}, {In(mira):F2}; {his.Body} pieces on her there, {hers.Body} here)",
            came && kept && In(aria) == 0f && In(mira) == 0f && hers.Body > 0 && his.Body > 0);

        // ---- nowhere ----
        MiraPicks(PairCum.Nowhere);
        two.Live(40);
        hers = CumOn(mira, MiraName, views);
        heard = Heard(PairCum.Nowhere);
        two.Live(40);
        his = CumOn(aria, MiraName, views);
        Check($"cum rules, two plugins: Mira picks Nowhere: all of Aria's on her is gone at once ({hers.Body} here), and there as it gets there ({his.Body})", hers is { Body: 0, Head: 0 } && heard && his is { Body: 0, Head: 0 });

        // Aria's own on herself is hers, whatever anybody picked.
        void Pair(FakeGame game, string from, string onto, bool head, uint seed)
        {
            // Aria's comes out of her own tip, in an arc; Mira's, who has none, from right in front of the body it is for.
            var (cum, key) = (game.Plugin.Cum, CumService.KeyOf(from));
            var body = game.Bodies.First(body => body.Name == onto).Character;
            var ahead = Vector3.Normalize(body.World(Vector3.UnitZ) - body.World(Vector3.Zero));
            var at = HeadOf(game, onto) - Vector3.UnitY * (head ? 0f : 0.33f) + ahead * 0.08f;
            if (!cum.World.TipOf(cum.World.IndexOf(key), out var tip, out _))
                tip = at + ahead * 0.4f;
            for (var k = 0u; k < 6; k++)
                cum.Sim.Shoot(key, tip, CumSim.AimAt(tip, at, cum.Sim.ShotSpeed(key, 0.9f), at - tip), 0.9f, seed + k);
        }

        // A step apart, Mira a good deal lower, so that Aria's gets as high as her face.
        two.AriaMira.Character.Place(new Vector3(0f, -0.55f, 0.8f), 180f, 1f);
        two.MiraHers.Character.Place(new Vector3(0f, -0.55f, 0.8f), 180f, 1f);
        two.Live(300);
        Pair(mira, AriaName, MiraName, false, 40);
        Pair(mira, MiraName, MiraName, false, 60);
        Pair(mira, MiraName, AriaName, false, 80);
        two.Live(900);
        var (own, onAria) = (CumOn(mira, MiraName, views), CumOn(mira, AriaName, views));
        mira.Plugin.Cum.Clean(all: true);
        two.Live(60);
        Pair(mira, AriaName, MiraName, false, 40);
        Pair(mira, AriaName, MiraName, true, 50);
        two.Live(900);
        var none = CumOn(mira, MiraName, views);
        Check($"cum rules, two plugins: with Nowhere for Aria, a step apart, Mira's own still lands on her ({own.Body}) and hers on Aria ({onAria.Body}); of Aria's nothing does ({none.Body}, {none.Head})", own.Body > 0 && onAria.Body > 0 && none is { Body: 0, Head: 0 });

        // ---- the face ----
        MiraPicks(PairCum.Inside);
        two.Live(60);
        Pair(mira, AriaName, MiraName, false, 40);
        Pair(mira, AriaName, MiraName, true, 50);
        two.Live(900);
        var bare = CumOn(mira, MiraName, views);
        MiraPicks(PairCum.Anywhere);
        two.Live(60);
        Pair(mira, AriaName, MiraName, true, 50);
        two.Live(900);
        var all = CumOn(mira, MiraName, views);
        Check($"cum rules, two plugins: with Inside too Aria's lands on Mira's body and not on her face ({bare.Body}, {bare.Head}); with Anywhere there too ({all.Head})", bare.Body > 0 && bare.Head == 0 && all.Head > 0);

        // ---- the other way round, and somebody gone ----
        AriaPicks(PairCum.Nowhere);
        var told = two.Until(() => two.MiraAria.Member.Runtime.CumFromUser == PairCum.Nowhere, 6000);
        mira.Plugin.Cum.Clean(all: true);
        two.Live(60);
        Pair(mira, MiraName, AriaName, false, 80);
        Pair(mira, AriaName, MiraName, false, 40);
        two.Live(900);
        var (toAria, toMira) = (CumOn(mira, AriaName, views), CumOn(mira, MiraName, views));
        Check($"cum rules, two plugins: Aria picks Nowhere for Mira: on Mira's screen nothing of hers lands on Aria ({toAria.Body}), and Aria's on Mira as before ({toMira.Body})", told && toAria is { Body: 0, Head: 0 } && toMira.Body > 0);

        var seen = two.MiraAria.Member;
        lock (mira.Deformer.Gate)
            seen.Present = false;
        var present = two.Until(() => mira.Plugin.Cum.World.IndexOf(CumService.KeyOf(AriaName)) < 0, 2000);
        var left = CumOn(mira, MiraName, views);
        MiraPicks(PairCum.Nowhere);
        two.Live(60);
        var after = CumOn(mira, MiraName, views);
        Check($"cum rules, two plugins: Aria out of sight, what she left on Mira ({left.Body}) goes as Mira picks Nowhere ({after.Body})", present && left.Body > 0 && after is { Body: 0, Head: 0 });
        lock (mira.Deformer.Gate)
            seen.Present = true;

        // ---- everyone else's bar, and a companion ----
        mira.Pairing.PickLikeRest(mira.Config.Links!.First(link => link.Identity == aria.Identity));
        mira.Pairing.Pick(string.Empty, string.Empty, rule => rule.Cum = PairCum.Body);
        two.Live(60);
        var likeRest = seen.Runtime.CumOnUser == PairCum.Body;
        var lina = mira.Add("Lina Faye", Entwine.Tests.FakeCharacter.WithPlug(new Vector3(2f, 0f, 0f), 0f), SetupSource.None);
        try
        {
            mira.Seat(lina, 31, 1031);
            var code = ShareCode.EncodeForPairs(CharacterSetup.CreateOpen("Lina Faye"));
            mira.Deformer.ReceiveFromLink(31, code, out _, Trust.Pair, PairClose.All, aria.Identity);
            mira.AssignFromLinks();
            MiraPicks(PairCum.Inside);
            two.Live(60);
            Check($"cum rules, two plugins: without a choice of their own a pair goes by everyone else's ({likeRest}); a companion of Aria's goes by what Mira picked for Aria ({lina.Member.Runtime.CumOnUser}), and its own body is as it was",
                likeRest && lina.Member.Runtime is { CumOnUser: PairCum.Inside, CumFromUser: PairCum.Anywhere } && seen.Runtime.CumOnUser == PairCum.Inside);

            // Handed over by a sync plugin, with no word of who: by the name.
            mira.Deformer.ReceiveFromLink(31, code, out _);
            mira.AssignFromLinks();
            two.Live(60);
            Check($"cum rules, two plugins: one whom only another plugin tells of goes by the name, here everyone else's ({lina.Member.Runtime.CumOnUser})", lina.Member.Runtime.CumOnUser == PairCum.Body);
        }
        finally
        {
            lock (mira.Deformer.Gate)
                mira.Deformer.Remove(lina.Member);
            mira.Bodies.Remove(lina);
            lina.Character.Dispose();
        }

        // ---- a pause ----
        MiraPicks(PairCum.Anywhere);
        two.Together();
        two.Until(() => m.Active && m.InStep, 8000);
        two.Live(300);
        aria.Plugin.Cum.Shoot();
        two.Until(() => In(mira) > 0.2f, 8000);
        var filled = In(mira);
        mira.Pairing.Pause(mira.Identity, aria.Identity, null);
        two.Live(100);
        Check($"cum rules, two plugins: Aria paused, nothing of hers is left in Mira either ({filled:F2} to {In(mira):F2})", filled > 0.2f && In(mira) == 0f && CumOn(mira, MiraName, views) is { Body: 0, Head: 0 });
        Check($"cum rules, two plugins: nothing went wrong in either ({aria.Plugin.Cum.Fault}{mira.Plugin.Cum.Fault}{aria.Deformer.Fault}{mira.Deformer.Fault})",
            aria.Plugin.Cum.Fault.Length == 0 && mira.Plugin.Cum.Fault.Length == 0 && aria.Deformer.Fault == null && mira.Deformer.Fault == null);

        void Picture(string name)
        {
            if (output == null)
                return;

            var screen = new Screen(744, 476, fonts);
            foreach (var moments in new[] { false, true })
            {
                var menus = new[]
                {
                    new IntimateWindow(a, () => true) { WindowName = "Entwine intimate###cum-aria" },
                    new IntimateWindow(m, () => true) { WindowName = "Entwine intimate###cum-mira" },
                };
                (a.Moments, m.Moments) = (moments, moments);
                Theme.PushIconFont = () =>
                {
                    ImGui.PushFont(screen.IconFont);
                    return IconFontPop.Instance;
                };
                Theme.Snap(Palette.Intimate);
                for (var frame = 0; frame < 30; frame++)
                {
                    screen.Frame(() =>
                    {
                        var list = ImGui.GetBackgroundDrawList();
                        list.AddText(new Vector2(26, 16), 0xFFFFFFFF, "Aria's screen: Mira wants none inside");
                        list.AddText(new Vector2(394, 16), 0xFFFFFFFF, "Mira's screen: she picked it");
                        for (var i = 0; i < menus.Length; i++)
                        {
                            if (!menus[i].DrawConditions())
                                continue;

                            menus[i].PreDraw();
                            ImGui.SetNextWindowPos(new Vector2(24 + i * 368, 44));
                            ImGui.Begin(menus[i].WindowName, menus[i].Flags | ImGuiWindowFlags.NoCollapse);
                            menus[i].Draw();
                            ImGui.End();
                            menus[i].PostDraw();
                        }
                    });
                }

                var file = Path.Combine(output, $"{name}{(moments ? "-moments" : string.Empty)}.png");
                screen.Save(file);
                Console.WriteLine(file);
                Theme.Snap(Palette.Entwine);
            }

            (a.Moments, m.Moments) = (aria.Config.IntimateNewMenu, mira.Config.IntimateNewMenu);
        }
    }
}
