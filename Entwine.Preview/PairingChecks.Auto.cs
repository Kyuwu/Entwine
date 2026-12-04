using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Entwine.Pairing;

namespace Entwine.Preview;

/// <summary>
/// Auto-pairing with the people a sync plugin syncs the user with, and the count of who is online, checked with
/// whole plugins put together: each with its own settings, made-up sync plugins and players, one mailbox in memory.
/// </summary>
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

        // Lightless on Aria's computer syncs her with Mira and with Nym; on Mira's, with Aria. Nym's syncs her with
        // nobody here: Aria is not in her list.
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

        // Whether a plain pair request ever shows while auto-pairing goes on: it must not, on any side. An auto-pair
        // request may show only to Aria and Mira, about each other, and only when due. Mira (whose name comes after
        // Aria's) must never be asked before Aria accepted: until then there is no attempt to answer.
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

        // Off, as it starts: no sync plugin is asked, nobody is paired.
        LiveAll(all, 300, Watch);
        Check("auto-pair: off, no sync plugin is asked and nobody is paired", all.All(game => game.SyncAsked == 0) && NoLinks() && !requestShown && NobodyAsked());

        // Only Aria has it on: never a pair, and nobody is asked, on either side.
        aria.Pairing.SetAutoPair(true);
        LiveAll(all, 900, Watch);
        Check("auto-pair: one side off never pairs", NoLinks() && aria.Pairing.Session == null && mira.Pairing.Session == null);
        Check("auto-pair: the sync plugins are asked on the side that has it on, and say who they are",
            aria.SyncAsked > 0 && mira.SyncAsked == 0 && aria.Pairing.SyncPluginsFound.SequenceEqual(["Lightless"]) && aria.Pairing.AutoNearby == 2);
        Check("auto-pair: one side off, nobody is asked on either side", !requestShown && NobodyAsked() && !autoAskedElsewhere);

        // Nym switches it on as well, but her sync plugin does not sync her with Aria.
        nym.Pairing.SetAutoPair(true);
        LiveAll(all, 900, Watch);
        Check("auto-pair: somebody not in this side's list never pairs, both switches on or not",
            NoLinks() && nym.Pairing.AutoNearby == 0 && !requestShown && !autoAskedElsewhere && NobodyAsked());

        // Mira switches it on: Aria, whose name comes first, is asked; nothing starts until she clicks Accept.
        mira.Pairing.SetAutoPair(true);
        Check("auto-pair: both on, the side whose name comes first is asked, naming the sync plugin", UntilAll(all, AriaAsked, 8000, Watch));
        LiveAll(all, 1200, Watch);
        Check("auto-pair: without her click nothing starts, nothing is paired, the other side is not asked yet, and the question waits",
            NoLinks() && AriaAsked() && aria.Pairing.Session == null && mira.Pairing.Session == null && MiraNotAsked() && !autoAskedElsewhere);

        // Aria accepts: her attempt reaches Mira as an auto-pair request, and nothing is paired until Mira clicks too.
        Check("auto-pair: Aria accepts, and only then is Mira asked", aria.Pairing.Accept(mira.Identity) && UntilAll(all, () => MiraAsked(), 8000, Watch));
        LiveAll(all, 1200, Watch);
        Check("auto-pair: without Mira's click nothing is paired, and her request waits",
            NoLinks() && MiraAsked() && AriaWaits() && mira.Pairing.Session == null && AriaNotAsked() && !autoAskedElsewhere);
        Check("auto-pair: Mira accepts, and the two are paired", mira.Pairing.Accept(aria.Identity)
            && UntilAll(all, () => AutoLink(aria, mira) != null && AutoLink(mira, aria) != null, 8000, Watch));
        var toMira = AutoLink(aria, mira)!;
        var toAria = AutoLink(mira, aria)!;
        Check("auto-pair: one auto-pair on each side, with the same secret",
            toMira.Secret == toAria.Secret && aria.Config.Links!.Count == 1 && mira.Config.Links!.Count == 1 && toMira.Share && toAria.Share && toMira.Name == "Mira Sol");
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

        // Mira pauses it: Aria's side lets go of her setup; the pair stays, and is not made again or asked about.
        mira.Pairing.SetShare(toAria, false);
        Check("auto-pair: paused, the other side lets go of the setup", UntilAll(all, () => aria.Deformer.Links.Count == 0));
        LiveAll(all, 1200, Watch);
        Check("auto-pair: paused, it stays one paused pair, is not made again, and nobody is asked",
            mira.Config.Links!.Single() is { Share: false, Auto: true } paused && paused.Secret == toAria.Secret && aria.Config.Links!.Single().Secret == toMira.Secret
            && NobodyAsked() && aria.Pairing.Session == null);
        mira.Pairing.SetShare(toAria, true);
        Check("auto-pair: un-paused, the setup is back", UntilAll(all, () => aria.Deformer.HoldsLink(MiraAt, miraCode)));

        // Mira removes it: gone, Aria's side lets go, and it does not come straight back.
        mira.Pairing.Remove(toAria);
        Check("auto-pair: removed, gone from the list and kept away", mira.Config.Links!.Count == 0 && mira.Config.AutoPairSkip!.Contains(aria.Identity));
        Check("auto-pair: removed, the other side lets go of the setup", UntilAll(all, () => aria.Deformer.Links.Count == 0));
        LiveAll(all, 1500, Watch);
        Check("auto-pair: removed, it does not come back while auto-pair stays on, and nobody is asked",
            mira.Config.Links!.Count == 0 && aria.Config.Links!.Single().Secret == toMira.Secret && mira.Pairing.Session == null && aria.Pairing.Session == null
            && NobodyAsked());

        // Off and on again: Aria's pair came apart, so she is asked again first; Mira only once Aria accepts.
        mira.Pairing.SetAutoPair(false);
        Check("auto-pair: switched off, what was kept away is forgotten", mira.Config.AutoPairSkip!.Count == 0);
        mira.Pairing.SetAutoPair(true);
        Check("auto-pair: off and on again, Aria is asked again, her pair that came apart not made anew by itself",
            UntilAll(all, AriaAsked, 8000, Watch) && MiraNotAsked() && aria.Pairing.Session == null && aria.Config.Links!.Single().Secret == toMira.Secret);
        Check("auto-pair: she accepts, and Mira is asked again", aria.Pairing.Accept(mira.Identity) && UntilAll(all, () => MiraAsked(), 8000, Watch));

        // Mira lets it run out: Aria is kept away, Aria's attempt ends, and nothing comes back, not as a plain request either.
        mira.Pairing.Ignore(aria.Identity);
        LiveAll(all, 1500, Watch);
        Check("auto-pair: a request left to run out keeps that player away, ends the attempt, with nothing paired and nobody asked again",
            mira.Config.AutoPairSkip!.Contains(aria.Identity) && NobodyAsked() && !requestShown && mira.Config.Links!.Count == 0 && aria.Pairing.Session == null
            && aria.Config.Links!.Single().Secret == toMira.Secret);

        // Off and on: asked again on both sides in turn, and this time Mira says no. Aria's attempt ends, and Aria is kept away.
        mira.Pairing.SetAutoPair(false);
        mira.Pairing.SetAutoPair(true);
        Check("auto-pair: off and on after letting it run out, both are asked again in turn",
            UntilAll(all, AriaAsked, 8000, Watch) && aria.Pairing.Accept(mira.Identity) && UntilAll(all, () => MiraAsked(), 8000, Watch));
        var declinedAttempt = aria.Pairing.Session;
        mira.Pairing.Decline(aria.Identity);
        var ended = UntilAll(all, () => declinedAttempt is { Stage: PairingStage.Failed } || aria.Pairing.Session == null, 4000, Watch);
        LiveAll(all, 1500, Watch);
        Check("auto-pair: a no ends the other side's attempt and keeps that player away, with nobody asked again",
            ended && mira.Config.AutoPairSkip!.Contains(aria.Identity) && NobodyAsked() && !requestShown && mira.Config.Links!.Count == 0 && aria.Pairing.Session == null
            && aria.Config.Links!.Single().Secret == toMira.Secret);

        // Off and on once more: both accept, and the new pair replaces what Aria still held.
        mira.Pairing.SetAutoPair(false);
        mira.Pairing.SetAutoPair(true);
        Check("auto-pair: off and on again, both accept, they auto-pair anew, the old pair replaced",
            UntilAll(all, AriaAsked, 8000, Watch) && aria.Pairing.Accept(mira.Identity)
            && UntilAll(all, () => MiraAsked(), 8000, Watch) && mira.Pairing.Accept(aria.Identity)
            && UntilAll(all, () => AutoLink(mira, aria) is { } back && AutoLink(aria, mira) is { } there && back.Secret == there.Secret && there.Secret != toMira.Secret, 8000, Watch)
            && aria.Config.Links!.Count == 1 && mira.Config.Links!.Count == 1);
        toMira = AutoLink(aria, mira)!;
        toAria = AutoLink(mira, aria)!;
        Check("auto-pair: and the setups flow again", UntilAll(all, () => aria.Deformer.HoldsLink(MiraAt, miraCode) && mira.Deformer.HoldsLink(AriaAt, ariaCode)));

        // Aria switches it off: her auto-pairs go at once, Mira's side lets go, and nobody is auto-paired or asked again.
        aria.Pairing.SetAutoPair(false);
        aria.PairingTick();
        Check("auto-pair: switched off, its auto-pairs are removed at once", aria.Config.Links!.Count == 0 && aria.Deformer.Links.Count == 0);
        Check("auto-pair: switched off, the other side stops getting the setup", UntilAll(all, () => mira.Deformer.Links.Count == 0, 8000));
        LiveAll(all, 1500, Watch);
        Check("auto-pair: switched off, nobody is auto-paired or asked again",
            aria.Config.Links!.Count == 0 && mira.Config.Links!.Single().Secret == toAria.Secret && aria.Pairing.Session == null && mira.Pairing.Session == null && !requestShown
            && NobodyAsked());

        // Mira's sync plugin breaks: on her side nobody is synced, so nobody is paired or asked, though Aria is on again.
        mira.SyncPlugins[Lightless] = () => throw new InvalidOperationException("Lightless broke");
        aria.Pairing.SetAutoPair(true);
        LiveAll(all, 1500, Watch);
        Check("auto-pair: a sync plugin that throws syncs nobody, and nobody is paired or asked",
            aria.Config.Links!.Count == 0 && mira.Pairing.SyncPluginsFound.Count == 0 && mira.Pairing.AutoNearby == 0 && !requestShown && NobodyAsked());

        // ...or is not there at all.
        mira.SyncPlugins.Clear();
        LiveAll(all, 800, Watch);
        Check("auto-pair: no sync plugin at all, nobody is paired or asked", aria.Config.Links!.Count == 0 && mira.Pairing.SyncPluginsFound.Count == 0 && NobodyAsked());

        // Another sync plugin of hers does sync her with Aria, and Mira's pair came apart when Aria switched off: Aria
        // is asked. She lets it run out, then (off and on) says no: each time she is kept away, and Mira never asked.
        mira.SyncPlugins[Snowcloak] = () => new List<nint> { ariaSeen.Address };
        Check("auto-pair: through another sync plugin on the other side, Aria is asked; nothing is made anew by itself",
            UntilAll(all, AriaAsked, 8000, Watch) && MiraNotAsked() && AutoLink(aria, mira) == null && mira.Config.Links!.Single().Secret == toAria.Secret);
        aria.Pairing.Ignore(mira.Identity);
        LiveAll(all, 1200, Watch);
        Check("auto-pair: the side that asks lets it run out: that player is kept away, nothing starts and the other side is never asked",
            aria.Config.AutoPairSkip!.Contains(mira.Identity) && NobodyAsked() && aria.Pairing.Session == null && !MarkUp(aria, mira.Identity) && aria.Config.Links!.Count == 0);
        aria.Pairing.SetAutoPair(false);
        aria.Pairing.SetAutoPair(true);
        Check("auto-pair: off and on, the side that asks is asked again", UntilAll(all, AriaAsked, 8000, Watch));
        aria.Pairing.Decline(mira.Identity);
        LiveAll(all, 1200, Watch);
        Check("auto-pair: the side that asks says no: that player is kept away, nothing starts and the other side is never asked",
            aria.Config.AutoPairSkip!.Contains(mira.Identity) && NobodyAsked() && aria.Pairing.Session == null && !MarkUp(aria, mira.Identity) && aria.Config.Links!.Count == 0);

        // Off and on: both accept, and they pair through it, Mira's old auto-pair replaced.
        aria.Pairing.SetAutoPair(false);
        aria.Pairing.SetAutoPair(true);
        Check("auto-pair: off and on, both accept, and Mira's request names the other sync plugin",
            UntilAll(all, AriaAsked, 8000, Watch) && aria.Pairing.Accept(mira.Identity) && UntilAll(all, () => MiraAsked("Snowcloak"), 8000, Watch));
        Check("auto-pair: accepted, they pair through it, replacing the old one",
            mira.Pairing.Accept(aria.Identity)
            && UntilAll(all, () => AutoLink(aria, mira) is { } a && AutoLink(mira, aria) is { } b && a.Secret == b.Secret, 8000, Watch)
            && mira.Config.Links!.Count == 1 && mira.Config.Links[0].Secret != toAria.Secret && mira.Pairing.SyncPluginsFound.SequenceEqual(["Snowcloak"]));
        Check("auto-pair: Mira was never asked before Aria had accepted", !miraAskedEarly);

        // A pair made by asking stays as it is, also when both have auto-pair on and sync each other.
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

        // Switching auto-pair off leaves pairs made by asking alone.
        aria.Pairing.SetAutoPair(false);
        Check("auto-pair: switched off, pairs made by asking stay", aria.Config.Links!.Count == 1 && aria.Config.Links[0].Identity == kio.Identity);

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

            // Each has a pair in sight, so the mailbox answers them.
            var theirs = Deform.CharacterSetup.CreateDefault("Kio Aster");
            theirs.Sanitize();
            one.Player("Kio Aster", 30);
            one.Paired("Kio Aster", FakeGame.HomeWorld, FakeGame.HomeWorldName, theirs);
            two.Player("Nym Tavi", 31);
            two.Paired("Nym Tavi", FakeGame.HomeWorld, FakeGame.HomeWorldName, theirs);
            one.Config.PairingEnabled = two.Config.PairingEnabled = true;

            // A mailbox from before the count: there is simply no number, and it is never asked.
            LiveAll(games, 600);
            Check("online: an older mailbox shows no number and is never asked", one.Pairing.Online == null && two.Pairing.Online == null && box.CheckIns == 0);

            // One that counts: 35 others, and these two.
            box.Online = 35;
            Check("online: a mailbox that counts: both show the number, themselves included",
                UntilAll(games, () => one.Pairing.Online == 37 && two.Pairing.Online == 37));

            // One switches pairing off: it checks out and shows nothing; the other's number follows.
            two.Config.PairingEnabled = false;
            two.PairingTick();
            Check("online: switched off, it shows nothing, checks out, and the other's number follows",
                two.Pairing.Online == null && UntilAll(games, () => box.CheckedIn.Count == 1 && one.Pairing.Online == 36));

            // The mailbox goes silent: the number is gone with it.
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
