using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Entwine.Pairing;

namespace Entwine.Preview;

/// <summary> Auto-pairing with the people a sync plugin syncs the user with, and the count of who is online, checked with whole plugins put together. </summary>
internal static partial class PairingChecks
{
    private const int NymAt = 16;
    private const int KioAt = 18;
    private const int AriaAtNym = 22;
    private const int AriaAtKio = 24;
    private const string Lightless = "LightlessSync.GetHandledAddresses";
    private const string Snowcloak = "Snowcloak.GetHandledAddresses";

    /// <summary> Lets every plugin live until something is true; <paramref name="watch"/> runs after every round. </summary>
    private static bool UntilAll(FakeGame[] games, Func<bool> done, int milliseconds = 6000, Action? watch = null)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(milliseconds);
        while (DateTime.UtcNow < deadline)
        {
            foreach (var game in games)
                game.PairingTick();
            watch?.Invoke();
            if (done())
                return true;

            Thread.Sleep(15);
        }

        return done();
    }

    private static void LiveAll(FakeGame[] games, int milliseconds, Action? watch = null) => UntilAll(games, () => false, milliseconds, watch);

    /// <summary> The auto-pair one side holds with the other, or null. </summary>
    private static PairLink? AutoLink(FakeGame from, FakeGame to)
        => (from.Config.Links ?? []).FirstOrDefault(link => link.Identity == to.Identity && link.Auto);

    private static void AutoScenario()
    {
        var aria = new FakeGame();
        aria.LogIn("Aria Vale");
        var box = aria.Mailbox;
        var mira = new FakeGame { Mailbox = box };
        mira.LogIn("Mira Sol");
        var nym = new FakeGame { Mailbox = box };
        nym.LogIn("Nym Tavi");
        var all = new[] { aria, mira, nym };

        var miraSeen = aria.Player("Mira Sol", MiraAt);
        var nymSeen = aria.Player("Nym Tavi", NymAt);
        var ariaSeen = mira.Player("Aria Vale", AriaAt);
        nym.Player("Aria Vale", AriaAtNym);

        aria.SyncPlugins[Lightless] = () => new List<nint> { miraSeen.Address, nymSeen.Address };
        mira.SyncPlugins[Lightless] = () => new List<nint> { ariaSeen.Address };
        nym.SyncPlugins[Lightless] = () => new List<nint>();

        foreach (var game in all)
        {
            game.Config.PairingEnabled = true;
            game.Config.AcceptPairRequests = true;
            game.Config.SetupFor(game.LocalName);
        }

        foreach (var hand in mira.Config.SetupFor("Mira Sol").Hands ?? [])
            hand.Enabled = false;
        var ariaCode = aria.Deformer.LocalCodeForLinks();
        var miraCode = mira.Deformer.LocalCodeForLinks();

        var requestShown = false;
        var autoAskedElsewhere = false;
        var miraAskedEarly = false;
        void Watch()
        {
            requestShown |= all.Any(game => game.Pairing.Requests.Any(request => !request.Auto));
            autoAskedElsewhere |= all.Any(game => game != mira && game != aria && game.Pairing.Requests.Any(request => request.Auto))
                                  || aria.Pairing.Requests.Any(request => request.Auto && request.Identity != mira.Identity)
                                  || mira.Pairing.Requests.Any(request => request.Auto && request.Identity != aria.Identity);
            miraAskedEarly |= mira.Pairing.Requests.Any(request => request.Auto) && aria.Pairing.Session is not { Auto: true, Accepted: true } && mira.Pairing.Session == null
                              && aria.Pairing.Requests.Any(request => request.Auto);
        }

        bool NoLinks() => all.All(game => (game.Config.Links ?? []).Count == 0);
        bool AriaAsked() => aria.Pairing.Requests is [{ Auto: true } asked] && asked.Identity == mira.Identity && asked.Name == "Mira Sol" && asked.Via == "Lightless";
        bool AriaNotAsked() => !aria.Pairing.Requests.Any(request => request.Auto);
        bool MiraAsked(string via = "Lightless") => mira.Pairing.Requests is [{ Auto: true } asked] && asked.Identity == aria.Identity && asked.Name == "Aria Vale" && asked.Via == via;
        bool MiraNotAsked() => !mira.Pairing.Requests.Any(request => request.Auto);
        bool NobodyAsked() => AriaNotAsked() && MiraNotAsked();
        bool AriaWaits() => aria.Pairing.Session is { Auto: true, Accepted: true, Stage: PairingStage.WaitingForThem };

        LiveAll(all, 300, Watch);
        Check("auto-pair: off, no sync plugin is asked and nobody is paired", all.All(game => game.SyncAsked == 0) && NoLinks() && !requestShown && NobodyAsked());

        aria.Pairing.SetAutoPair(true);
        LiveAll(all, 900, Watch);
        Check("auto-pair: one side off never pairs", NoLinks() && aria.Pairing.Session == null && mira.Pairing.Session == null);
        Check("auto-pair: the sync plugins are asked on the side that has it on, and say who they are",
            aria.SyncAsked > 0 && mira.SyncAsked == 0 && aria.Pairing.SyncPluginsFound.SequenceEqual(["Lightless"]) && aria.Pairing.AutoNearby == 2);
        Check("auto-pair: one side off, nobody is asked on either side", !requestShown && NobodyAsked() && !autoAskedElsewhere);

        nym.Pairing.SetAutoPair(true);
        LiveAll(all, 900, Watch);
        Check("auto-pair: somebody not in this side's list never pairs, both switches on or not",
            NoLinks() && nym.Pairing.AutoNearby == 0 && !requestShown && !autoAskedElsewhere && NobodyAsked());

        mira.Pairing.SetAutoPair(true);
        Check("auto-pair: both on, the side whose name comes first is asked, naming the sync plugin", UntilAll(all, AriaAsked, 8000, Watch));
        LiveAll(all, 1200, Watch);
        Check("auto-pair: without her click nothing starts, nothing is paired, the other side is not asked yet, and the question waits",
            NoLinks() && AriaAsked() && aria.Pairing.Session == null && mira.Pairing.Session == null && MiraNotAsked() && !autoAskedElsewhere);

        Check("auto-pair: Aria accepts, and only then is Mira asked", aria.Pairing.Accept(mira.Identity) && UntilAll(all, () => MiraAsked(), 8000, Watch));
        LiveAll(all, 1200, Watch);
        Check("auto-pair: without Mira's click nothing is paired, and her request waits",
            NoLinks() && MiraAsked() && AriaWaits() && mira.Pairing.Session == null && AriaNotAsked() && !autoAskedElsewhere);
        Check("auto-pair: Mira accepts, and the two are paired", mira.Pairing.Accept(aria.Identity)
            && UntilAll(all, () => AutoLink(aria, mira) != null && AutoLink(mira, aria) != null, 8000, Watch));
        var toMira = AutoLink(aria, mira)!;
        var toAria = AutoLink(mira, aria)!;
        Check("auto-pair: one auto-pair on each side, with the same secret",
            toMira.Secret == toAria.Secret && aria.Config.Links!.Count == 1 && mira.Config.Links!.Count == 1 && toMira.Name == "Mira Sol");
        Check("auto-pair: no plain request shown; both clicked, so both get the word",
            !requestShown && !autoAskedElsewhere && NobodyAsked() && aria.Pairing.JustPaired == "Mira Sol" && mira.Pairing.JustPaired == "Aria Vale"
            && aria.Pairing.JustAutoPaired == "Mira Sol" && mira.Pairing.JustAutoPaired == "Aria Vale");
        LiveAll(all, 1500, Watch);
        Check("auto-pair: paired exactly once: nothing is made again or asked about while they stay",
            aria.Config.Links!.Single().Secret == toMira.Secret && mira.Config.Links!.Single().Secret == toAria.Secret && aria.Pairing.Session == null && mira.Pairing.Session == null
            && NobodyAsked());
        Check("auto-pair: paired, neither side keeps a mark up for the other",
            UntilAll(all, () => !MarkUp(aria, mira.Identity) && !MarkUp(mira, aria.Identity), 4000, Watch));
        Check("auto-pair: their setups go to each other as any pair's do",
            UntilAll(all, () => aria.Deformer.HoldsLink(MiraAt, miraCode) && mira.Deformer.HoldsLink(AriaAt, ariaCode)));
        Check("auto-pair: Nym, whose sync plugin does not sync her with Aria, is still not paired",
            (nym.Config.Links ?? []).Count == 0 && aria.Config.Links!.All(link => link.Identity != nym.Identity));

        mira.Pairing.Remove(toAria);
        Check("auto-pair: removed, gone from the list and kept away", mira.Config.Links!.Count == 0 && mira.Config.AutoPairSkip!.Contains(aria.Identity));
        Check("auto-pair: removed, the other side lets go of the setup", UntilAll(all, () => aria.Deformer.Links.Count == 0));
        LiveAll(all, 1500, Watch);
        Check("auto-pair: removed, it does not come back while auto-pair stays on, and nobody is asked",
            mira.Config.Links!.Count == 0 && aria.Config.Links!.Single().Secret == toMira.Secret && mira.Pairing.Session == null && aria.Pairing.Session == null
            && NobodyAsked());

        mira.Pairing.SetAutoPair(false);
        mira.Pairing.SetAutoPair(true);
        LiveAll(all, 900, Watch);
        Check("auto-pair: off and on again, who was kept away still is, and nobody is asked", mira.Config.AutoPairSkip!.Contains(aria.Identity) && NobodyAsked());
        mira.Pairing.LetBack();
        Check("auto-pair: let back, nobody is kept away", mira.Config.AutoPairSkip!.Count == 0);
        Check("auto-pair: let back, Aria is asked again, her pair that came apart not made anew by itself",
            UntilAll(all, AriaAsked, 8000, Watch) && MiraNotAsked() && aria.Pairing.Session == null && aria.Config.Links!.Single().Secret == toMira.Secret);
        Check("auto-pair: she accepts, and Mira is asked again", aria.Pairing.Accept(mira.Identity) && UntilAll(all, () => MiraAsked(), 8000, Watch));

        mira.Pairing.Ignore(aria.Identity);
        LiveAll(all, 1500, Watch);
        Check("auto-pair: a request left to run out keeps that player away, ends the attempt, with nothing paired and nobody asked again",
            mira.Config.AutoPairSkip!.Contains(aria.Identity) && NobodyAsked() && !requestShown && mira.Config.Links!.Count == 0 && aria.Pairing.Session == null
            && aria.Config.Links!.Single().Secret == toMira.Secret);

        mira.Pairing.LetBack();
        Check("auto-pair: let back after letting it run out, both are asked again in turn",
            UntilAll(all, AriaAsked, 8000, Watch) && aria.Pairing.Accept(mira.Identity) && UntilAll(all, () => MiraAsked(), 8000, Watch));
        var declinedAttempt = aria.Pairing.Session;
        mira.Pairing.Decline(aria.Identity);
        var ended = UntilAll(all, () => declinedAttempt is { Stage: PairingStage.Failed } || aria.Pairing.Session == null, 4000, Watch);
        LiveAll(all, 1500, Watch);
        Check("auto-pair: a no ends the other side's attempt and keeps that player away, with nobody asked again",
            ended && mira.Config.AutoPairSkip!.Contains(aria.Identity) && NobodyAsked() && !requestShown && mira.Config.Links!.Count == 0 && aria.Pairing.Session == null
            && aria.Config.Links!.Single().Secret == toMira.Secret);

        mira.Pairing.LetBack();
        Check("auto-pair: let back after a no, both accept, they auto-pair anew, the old pair replaced",
            UntilAll(all, AriaAsked, 8000, Watch) && aria.Pairing.Accept(mira.Identity)
            && UntilAll(all, () => MiraAsked(), 8000, Watch) && mira.Pairing.Accept(aria.Identity)
            && UntilAll(all, () => AutoLink(mira, aria) is { } back && AutoLink(aria, mira) is { } there && back.Secret == there.Secret && there.Secret != toMira.Secret, 8000, Watch)
            && aria.Config.Links!.Count == 1 && mira.Config.Links!.Count == 1);
        toMira = AutoLink(aria, mira)!;
        toAria = AutoLink(mira, aria)!;
        Check("auto-pair: and the setups flow again", UntilAll(all, () => aria.Deformer.HoldsLink(MiraAt, miraCode) && mira.Deformer.HoldsLink(AriaAt, ariaCode)));

        aria.Pairing.SetAutoPair(false);
        aria.PairingTick();
        Check("auto-pair: switched off, its auto-pairs rest at once: still on the list, but no pairs to anything",
            aria.Config.Links!.Single().Secret == toMira.Secret && aria.Config.Rests(aria.Config.Links![0]) && aria.Deformer.Links.Count == 0
            && !aria.Pairing.IsPaired(mira.Identity) && !aria.Pairing.IsHere(aria.Config.Links[0]));
        Check("auto-pair: switched off, the other side stops getting the setup", UntilAll(all, () => mira.Deformer.Links.Count == 0, 8000));
        LiveAll(all, 1500, Watch);
        Check("auto-pair: switched off, nobody is auto-paired or asked again",
            aria.Config.Links!.Single().Secret == toMira.Secret && mira.Config.Links!.Single().Secret == toAria.Secret && aria.Pairing.Session == null && mira.Pairing.Session == null && !requestShown
            && NobodyAsked());

        aria.Pairing.SetAutoPair(true);
        Check("auto-pair: on again, the pair that rested goes on by itself on both sides, the same one, with nobody asked",
            UntilAll(all, () => aria.Deformer.HoldsLink(MiraAt, miraCode) && mira.Deformer.HoldsLink(AriaAt, ariaCode), 8000, Watch)
            && aria.Config.Links!.Single().Secret == toMira.Secret && mira.Config.Links!.Single().Secret == toAria.Secret && NobodyAsked() && !requestShown
            && aria.Pairing.Session == null && mira.Pairing.Session == null);
        for (var times = 0; times < 5; times++)
        {
            aria.Pairing.SetAutoPair(false);
            aria.PairingTick();
            aria.Pairing.SetAutoPair(true);
            aria.PairingTick();
        }

        LiveAll(all, 1200, Watch);
        Check("auto-pair: off and on five times in a row, the setups are there on both sides in the end",
            aria.Deformer.HoldsLink(MiraAt, miraCode) && mira.Deformer.HoldsLink(AriaAt, ariaCode) && NobodyAsked() && aria.Config.Links!.Single().Secret == toMira.Secret);

        aria.Pairing.SetAutoPair(false);
        aria.Pairing.Remove(aria.Config.Links!.Single());
        Check("auto-pair: a pair removed while it rests is kept away too", aria.Config.Links!.Count == 0 && aria.Config.AutoPairSkip!.Contains(mira.Identity));
        aria.Pairing.LetBack();
        Check("auto-pair: the other side hears that it was removed", UntilAll(all, () => mira.Deformer.Links.Count == 0, 8000, Watch));

        mira.SyncPlugins[Lightless] = () => throw new InvalidOperationException("Lightless broke");
        aria.Pairing.SetAutoPair(true);
        LiveAll(all, 1500, Watch);
        Check("auto-pair: a sync plugin that throws syncs nobody, and nobody is paired or asked",
            aria.Config.Links!.Count == 0 && mira.Pairing.SyncPluginsFound.Count == 0 && mira.Pairing.AutoNearby == 0 && !requestShown && NobodyAsked());

        mira.SyncPlugins.Clear();
        LiveAll(all, 800, Watch);
        Check("auto-pair: no sync plugin at all, nobody is paired or asked", aria.Config.Links!.Count == 0 && mira.Pairing.SyncPluginsFound.Count == 0 && NobodyAsked());

        mira.SyncPlugins[Snowcloak] = () => new List<nint> { ariaSeen.Address };
        Check("auto-pair: through another sync plugin on the other side, Aria is asked; nothing is made anew by itself",
            UntilAll(all, AriaAsked, 8000, Watch) && MiraNotAsked() && AutoLink(aria, mira) == null && mira.Config.Links!.Single().Secret == toAria.Secret);
        aria.Pairing.Ignore(mira.Identity);
        LiveAll(all, 1200, Watch);
        Check("auto-pair: the side that asks lets it run out: that player is kept away, nothing starts and the other side is never asked",
            aria.Config.AutoPairSkip!.Contains(mira.Identity) && NobodyAsked() && aria.Pairing.Session == null && !MarkUp(aria, mira.Identity) && aria.Config.Links!.Count == 0);
        aria.Pairing.LetBack();
        Check("auto-pair: let back, the side that asks is asked again", UntilAll(all, AriaAsked, 8000, Watch));
        aria.Pairing.Decline(mira.Identity);
        LiveAll(all, 1200, Watch);
        Check("auto-pair: the side that asks says no: that player is kept away, nothing starts and the other side is never asked",
            aria.Config.AutoPairSkip!.Contains(mira.Identity) && NobodyAsked() && aria.Pairing.Session == null && !MarkUp(aria, mira.Identity) && aria.Config.Links!.Count == 0);

        aria.Pairing.LetBack();
        Check("auto-pair: let back, both accept, and Mira's request names the other sync plugin",
            UntilAll(all, AriaAsked, 8000, Watch) && aria.Pairing.Accept(mira.Identity) && UntilAll(all, () => MiraAsked("Snowcloak"), 8000, Watch));
        Check("auto-pair: accepted, they pair through it, replacing the old one",
            mira.Pairing.Accept(aria.Identity)
            && UntilAll(all, () => AutoLink(aria, mira) is { } a && AutoLink(mira, aria) is { } b && a.Secret == b.Secret, 8000, Watch)
            && mira.Config.Links!.Count == 1 && mira.Config.Links[0].Secret != toAria.Secret && mira.Pairing.SyncPluginsFound.SequenceEqual(["Snowcloak"]));
        Check("auto-pair: Mira was never asked before Aria had accepted", !miraAskedEarly);

        var kio = new FakeGame { Mailbox = box };
        kio.LogIn("Kio Aster");
        var kioSeen = aria.Player("Kio Aster", KioAt);
        var ariaAtKio = kio.Player("Aria Vale", AriaAtKio);
        kio.Config.PairingEnabled = true;
        kio.Config.SetupFor("Kio Aster");
        aria.Target = kioSeen;
        kio.Target = ariaAtKio;
        LiveAll([aria, kio], 200);
        Check("auto-pair: a pair made by asking is made as before", Pair(aria, kio));
        var asked = aria.Config.Links!.Single(link => link.Identity == kio.Identity);
        aria.SyncPlugins[Lightless] = () => new List<nint> { miraSeen.Address, nymSeen.Address, kioSeen.Address };
        kio.SyncPlugins[Lightless] = () => new List<nint> { ariaAtKio.Address };
        kio.Pairing.SetAutoPair(true);
        var four = new[] { aria, mira, nym, kio };
        LiveAll(four, 1500, Watch);
        Check("auto-pair: a pair that already exists stays as it is, with no auto-pair beside it, no question and no mark",
            aria.Config.Links!.Count(link => link.Identity == kio.Identity) == 1 && aria.Config.Links!.Single(link => link.Identity == kio.Identity) is { Auto: false } same
            && same.Secret == asked.Secret && kio.Config.Links!.Single() is { Auto: false } && kio.Pairing.Session == null
            && !kio.Pairing.Requests.Any() && !aria.Pairing.Requests.Any(request => request.Identity == kio.Identity) && !autoAskedElsewhere && !requestShown
            && !MarkUp(aria, kio.Identity) && !MarkUp(kio, aria.Identity));

        aria.Pairing.SetAutoPair(false);
        Check("auto-pair: switched off, pairs made by asking go on and only the auto-pair rests",
            aria.Config.Links!.Count == 2 && aria.Pairing.IsPaired(kio.Identity) && !aria.Pairing.IsPaired(mira.Identity));

        aria.Pairing.SetStage(PairStage.Off);
        Check("stages: Off switches pairing off and leaves auto-pairing as it was", aria.Config is { Stage: PairStage.Off, PairingEnabled: false, AutoPair: false });
        aria.Pairing.SetStage(PairStage.AutoAsk);
        Check("stages: Auto-ask switches both on", aria.Config is { Stage: PairStage.AutoAsk, PairingEnabled: true, AutoPair: true });
        aria.Pairing.SetStage(PairStage.Off);
        Check("stages: from Auto-ask to Off, no pair rests: pairing switched on again elsewhere is Auto-ask as before",
            aria.Config is { Stage: PairStage.Off, AutoPair: true } && !aria.Config.Links!.Exists(aria.Config.Rests));
        aria.Config.PairingEnabled = true;
        Check("stages: and it is", aria.Config.Stage == PairStage.AutoAsk);
        aria.Pairing.SetStage(PairStage.ByHand);
        Check("stages: By hand keeps pairing on and lets the auto-pair rest, and no pair is lost on the way",
            aria.Config is { Stage: PairStage.ByHand, PairingEnabled: true, AutoPair: false } && aria.Config.Links!.Count == 2 && aria.Config.Links!.Count(aria.Config.Rests) == 1);

        foreach (var game in four)
            game.Pairing.Dispose();
    }

    private static void OnlineScenario()
    {
        var every = PairService.OnlineEvery;
        PairService.OnlineEvery = TimeSpan.FromMilliseconds(50);
        try
        {
            var one = new FakeGame();
            one.LogIn("Aria Vale");
            var box = one.Mailbox;
            var two = new FakeGame { Mailbox = box };
            two.LogIn("Mira Sol");
            var games = new[] { one, two };

            var theirs = Deform.CharacterSetup.CreateDefault("Kio Aster");
            theirs.Sanitize();
            one.Player("Kio Aster", 30);
            one.Paired("Kio Aster", FakeGame.HomeWorld, FakeGame.HomeWorldName, theirs);
            two.Player("Nym Tavi", 31);
            two.Paired("Nym Tavi", FakeGame.HomeWorld, FakeGame.HomeWorldName, theirs);
            one.Config.PairingEnabled = two.Config.PairingEnabled = true;

            LiveAll(games, 600);
            Check("online: an older mailbox shows no number and is never asked", one.Pairing.Online == null && two.Pairing.Online == null && box.CheckIns == 0);

            box.Online = 35;
            Check("online: a mailbox that counts: both show the number, themselves included",
                UntilAll(games, () => one.Pairing.Online == 37 && two.Pairing.Online == 37));

            two.Config.PairingEnabled = false;
            two.PairingTick();
            Check("online: switched off, it shows nothing, checks out, and the other's number follows",
                two.Pairing.Online == null && UntilAll(games, () => box.CheckedIn.Count == 1 && one.Pairing.Online == 36));

            box.Reachable = false;
            Check("online: a mailbox out of reach shows no number", UntilAll(games, () => one.Pairing.Online == null, 8000));
            box.Reachable = true;

            foreach (var game in games)
                game.Pairing.Dispose();
        }
        finally
        {
            PairService.OnlineEvery = every;
        }
    }
}
