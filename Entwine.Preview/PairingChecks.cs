using System;
using System.Linq;
using System.Threading;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary>
/// Pairing checked with the whole plugin put together, twice: two players' plugins, each with its own settings
/// and scene, sharing one mailbox in memory. The offline tests cover the parts underneath; this covers the part
/// that runs in the game and decides whose setup ends up on which character.
/// </summary>
internal static partial class PairingChecks
{
    private const int MiraAt = 12;
    private const int AriaAt = 20;

    private static int passed;
    private static int failed;

    private static void Check(string name, bool ok)
    {
        if (ok)
        {
            passed++;
        }
        else
        {
            failed++;
            Console.WriteLine($"FAIL  {name}");
        }
    }

    /// <summary> Lets both plugins live for a while, a second of game time at a go, until something is true. </summary>
    private static bool Until(FakeGame a, FakeGame b, Func<bool> done, int milliseconds = 5000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(milliseconds);
        while (DateTime.UtcNow < deadline)
        {
            a.PairingTick();
            b.PairingTick();
            if (done())
                return true;

            Thread.Sleep(15);
        }

        return done();
    }

    private static void Live(FakeGame a, FakeGame b, int milliseconds) => Until(a, b, () => false, milliseconds);

    private static bool Pair(FakeGame a, FakeGame b)
    {
        // Pressing Pair is the yes: once the keys have crossed, each side makes the pair by itself.
        var started = a.Pairing.StartPairing() & b.Pairing.StartPairing();
        return started
               && Until(a, b, () => a.Pairing.JustPaired.Length > 0 && b.Pairing.JustPaired.Length > 0)
               && a.Pairing.JustPairedWords.Length == 3 && a.Pairing.JustPairedWords.SequenceEqual(b.Pairing.JustPairedWords);
    }

    /// <summary> The names of the parts <see cref="Run"/> is made of, in the order they run. </summary>
    public static readonly string[] Parts = ["pairs", "auto", "spoof", "online", "acts", "stroke", "paircompanions", "wine", "settings", "around"];

    /// <summary> Printed before each part when only some are run, for the process that started this one (see Program). </summary>
    public const string PartBegins = "part ";

    public static int Passed => passed;

    public static int Failed => failed;

    /// <param name="only"> The parts to run, of <see cref="Parts"/>; null for all of them, with the summary line after. </param>
    public static int Run(string[]? only = null)
    {
        bool Wanted(string part)
        {
            if (only == null)
                return true;
            if (!only.Contains(part))
                return false;

            Console.WriteLine(PartBegins + part);
            return true;
        }

        var (pause, round, fetch, settle, away) = (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor);
        PairingSession.Pause = TimeSpan.FromMilliseconds(15);
        PairService.RoundEvery = TimeSpan.FromMilliseconds(20);
        PairSync.FetchEvery = TimeSpan.FromMilliseconds(60);
        PairSync.SettleFor = TimeSpan.FromMilliseconds(20);
        PairSync.AwaySettleFor = TimeSpan.FromMilliseconds(40);
        var (look, idle, ask, retry, mark) = (AutoPairs.LookEvery, AutoPairs.LookIdleEvery, SyncPlugins.AskEvery, PairService.AutoRetryAfter, AutoPairs.MarkEvery);
        AutoPairs.LookEvery = TimeSpan.FromMilliseconds(30);
        AutoPairs.LookIdleEvery = TimeSpan.FromMilliseconds(60);
        SyncPlugins.AskEvery = TimeSpan.FromMilliseconds(30);
        PairService.AutoRetryAfter = TimeSpan.FromMilliseconds(400);
        try
        {
            if (Wanted("pairs"))
                Scenario();
            if (Wanted("auto"))
                AutoScenario();
            if (Wanted("spoof"))
                SpoofScenario();
            if (Wanted("online"))
                OnlineScenario();
            if (Wanted("acts"))
                ActScenario();
            if (Wanted("stroke"))
                StrokeScenario();
            if (Wanted("paircompanions"))
                PairCompanionScenario();
            if (Wanted("wine"))
                WineScenario();
        }
        finally
        {
            (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor) = (pause, round, fetch, settle, away);
            (AutoPairs.LookEvery, AutoPairs.LookIdleEvery, SyncPlugins.AskEvery, PairService.AutoRetryAfter, AutoPairs.MarkEvery) = (look, idle, ask, retry, mark);
        }

        if (Wanted("settings"))
            SettingsChecks();
        if (Wanted("around"))
            AroundScenario();

        if (only == null)
            Console.WriteLine($"pairing, whole plugin twice: {passed} passed, {failed} failed");
        return failed;
    }

    private static void SettingsChecks()
    {
        // Not pairing, but the whole plugin's settings: adult content is off for a new user, and stays on for one
        // whose settings are from before the switch.
        var fresh = new Configuration();
        fresh.Prepare();
        var older = new Configuration { Version = 3 };
        older.Prepare();
        Check("settings: adult content starts off for a new user", !fresh.AdultContent);
        Check("settings: and is on for settings from before the switch, so nothing in use stops", older.AdultContent && older.Version == Configuration.CurrentVersion);
        var byHand = new Configuration { Version = 4, DebugSetups = true };
        byHand.Prepare();
        Check("settings: setting up other characters by hand starts off, and goes off once for older settings", !fresh.DebugSetups && !byHand.DebugSetups);

        // Every place others may touch is on from the start, for everything a hand may do.
        var open = new Configuration();
        open.Prepare();
        var mine = open.SetupFor("Somebody New");
        Check("settings: a new character starts with every place switched on, for resting, taking hold and petting",
            Entwine.Deform.PartTemplates.Spots.All(place => (Entwine.Deform.PartTemplates.IsOn(mine, place.Id) || !place.Rests)
                && Entwine.Deform.PartTemplates.Allows(mine, place.Id, Entwine.Deform.Allow.Grab) && Entwine.Deform.PartTemplates.Allows(mine, place.Id, Entwine.Deform.Allow.Pet)));
        Check("settings: with adult content off, none of the adult places goes to pairs",
            ShareCode.TryDecode(ShareCode.EncodeForPairs(mine, adult: false), out var shown, out _) && shown.Spots!.Count > 0 && shown.Spots.TrueForAll(spot => !Entwine.Deform.PartTemplates.IsAdult(spot.Template)));

        var untouched = Entwine.Deform.CharacterSetup.CreateDefault("Never Touched");
        var chosen = Entwine.Deform.CharacterSetup.CreateDefault("Chose Herself");
        Entwine.Deform.PartTemplates.Set(chosen, Entwine.Deform.PartTemplates.Head, true);
        var before = new Configuration { Version = 5, Setups = [untouched, chosen] };
        before.Prepare();
        Check("settings: an older setup without any place gets them all once, and one with places of its own choosing is left alone",
            Entwine.Deform.PartTemplates.IsOn(untouched, Entwine.Deform.PartTemplates.Waist) && Entwine.Deform.PartTemplates.IsOn(chosen, Entwine.Deform.PartTemplates.Head)
            && !Entwine.Deform.PartTemplates.IsOn(chosen, Entwine.Deform.PartTemplates.Waist));

        // The one switch for all hands is gone: the Touch card's rows decide. Whoever had it off keeps hands that hold nobody's.
        var handsOff = Entwine.Deform.CharacterSetup.CreateDefault("Had It Off");
        var wasOff = new Configuration { Version = 6, HandsEnabled = false, Setups = [handsOff] };
        wasOff.Prepare();
        var handsOn = Entwine.Deform.CharacterSetup.CreateDefault("Had It On");
        var wasOn = new Configuration { Version = 6, HandsEnabled = true, Setups = [handsOn] };
        wasOn.Prepare();
        Check("settings: the old Hands switch is always on now; whoever had it off keeps holding hands switched off on the Touch card, whoever had it on keeps it on",
            wasOff.HandsEnabled && !handsOff.Holding && wasOn.HandsEnabled && handsOn.Holding && open.HandsEnabled && mine.Holding);

        // Slapping was taken out. A settings file from before, read as Dalamud reads it, still loads: its hardest slap is
        // left unread, a place for pats and slaps is one for pets, and a toy that followed slaps follows pets.
        const string slapped = """
            {"Version":10,"ActsEnabled":true,"Setups":[{"Name":"Old Friend","SlapMost":0.9,"Give":0.8,"Spots":[{"Name":"Left shoulder","Template":"spot.shoulders","Bone":"j_sako_l","Enabled":true,"Grab":true,"Slap":true}]}],"ToySettings":[{"Name":"Old Toy","Source":7}]}
            """;
        var loaded = Newtonsoft.Json.JsonConvert.DeserializeObject<Configuration>(slapped)!;
        loaded.Prepare();
        var friend = loaded.SavedSetup("Old Friend");
        Check("settings: settings from before slapping was taken out still load: the place for pats and slaps is one for pets, the toy that followed slaps follows pets",
            friend?.Spots is [{ Pet: true, Grab: true, Enabled: true }] && MathF.Abs(friend.Give - 0.8f) < 1e-5f && loaded.ActsEnabled
            && loaded.ToySettings is [{ Source: Entwine.Toys.ToySource.Petted }] && loaded.Version == Configuration.CurrentVersion);

        CompanionScenario();
    }

    private static void Scenario()
    {
        // Two players. Aria's plugin sees Mira at one place in the object table, Mira's sees Aria at another.
        var aria = new FakeGame();
        aria.LogIn("Aria Vale");
        var mira = new FakeGame { Mailbox = aria.Mailbox };
        mira.LogIn("Mira Sol");
        var box = aria.Mailbox;

        var miraSeen = aria.Player("Mira Sol", MiraAt);
        var ariaSeen = mira.Player("Aria Vale", AriaAt);
        aria.Target = miraSeen;
        mira.Target = ariaSeen;

        // Mira switches her hands off, so the two setups can be told apart.
        foreach (var hand in mira.Config.SetupFor("Mira Sol").Hands ?? [])
            hand.Enabled = false;
        aria.Config.SetupFor("Aria Vale");
        var ariaCode = aria.Deformer.LocalCodeForLinks();
        var miraCode = mira.Deformer.LocalCodeForLinks();
        Check("the two players have different setups to tell apart", ariaCode.Length > 0 && miraCode.Length > 0 && ariaCode != miraCode);

        // Switched off, which is how it starts: not a word to the mailbox, whatever happens in the game.
        Live(aria, mira, 150);
        Check("off: nothing at all goes to the mailbox", box.Puts == 0 && box.Reads == 0 && !aria.Pairing.Running && aria.Pairing.State == MailboxState.Off);
        Check("off: Pair cannot be pressed", aria.Pairing.Candidate(out var whyOff) == null && whyOff.Length > 0 && !aria.Pairing.StartPairing());

        // Switched on, with no pairs. While pair requests are not taken either, there is still nobody to talk about:
        // not a word. Taking requests, which is how a new user starts, means looking into the meeting places of the
        // players nearby, so the mailbox is read then, and still nothing is written.
        aria.Config.AcceptPairRequests = mira.Config.AcceptPairRequests = false;
        aria.Config.PairingEnabled = true;
        mira.Config.PairingEnabled = true;
        Live(aria, mira, 150);
        Check("on, no pairs yet, pair requests not taken: still nothing goes to the mailbox", aria.Pairing.Running && box.Puts == 0 && box.Reads == 0);
        aria.Config.AcceptPairRequests = mira.Config.AcceptPairRequests = true;
        Live(aria, mira, 150);
        Check("on, no pairs yet, pair requests taken: the meeting places of the players nearby are looked into, and nothing is written", box.Puts == 0 && box.Reads > 0);
        Check("on: the one targeted can be paired with", aria.Pairing.Candidate(out _) is { Name: "Mira Sol" });

        // Things that cannot be paired with.
        aria.Target = null;
        Check("no target: Pair says to target somebody", aria.Pairing.Candidate(out var whyNobody) == null && whyNobody.Contains("Target"));
        aria.Target = new Seen(0, 1, "Aria Vale", FakeGame.HomeWorld, FakeGame.HomeWorldName);
        Check("own character targeted: Pair says so", aria.Pairing.Candidate(out var whySelf) == null && whySelf.Contains("you"));
        aria.Target = miraSeen;

        // They pair.
        Check("both press Pair, see the same words and say so", Pair(aria, mira));
        var toMira = aria.Config.Links!.Single();
        var toAria = mira.Config.Links!.Single();
        Check("each has the other on the list, with the same secret", toMira.Name == "Mira Sol" && toAria.Name == "Aria Vale" && toMira.Secret == toAria.Secret
                                                                      && toMira.Mine == aria.Identity && toAria.Mine == mira.Identity && toMira.Share && toAria.Share);
        Check("the attempt is over on both sides", aria.Pairing.Session == null && mira.Pairing.Session == null && aria.Pairing.JustPaired == "Mira Sol");

        // Their setups reach each other, and land on the right character.
        Check("each plugin gets the other's setup, on the other's character",
            Until(aria, mira, () => aria.Deformer.HoldsLink(MiraAt, miraCode) && mira.Deformer.HoldsLink(AriaAt, ariaCode)));
        Check("and on nobody else", aria.Deformer.Links.Count == 1 && mira.Deformer.Links.Count == 1);
        Check("the window says linked", aria.Pairing.IsHere(toMira) && aria.Pairing.StatusOf(toMira) is { Published: true, Received.Length: > 0 });
        Check("what a sync plugin would hand over is left alone", aria.Deformer.Pairs.Count == 0);

        // Seen in the game: Pair was still offered for somebody already paired, and pressing it paired the two again.
        Check("paired and working: Pair is not offered again",
            aria.Pairing.Candidate(out var whyPaired) == null && whyPaired.Contains("paired already") && !aria.Pairing.StartPairing() && aria.Pairing.Session == null
            && aria.Pairing.PairedTarget() is { Name: "Mira Sol" });

        // Mira changes her setup: Aria's plugin follows.
        foreach (var hand in mira.Config.SetupFor("Mira Sol").Hands ?? [])
            hand.Enabled = true;
        var miraCode2 = mira.Deformer.LocalCodeForLinks();
        Check("a change of setup arrives", miraCode2 != miraCode && Until(aria, mira, () => aria.Deformer.HoldsLink(MiraAt, miraCode2)));

        // The windows get a word about it. On the side that changed something: that it is on its way, then that
        // it went. On the other side: that it came, and when.
        var beforeChange = Environment.TickCount64;
        var settleWas = PairSync.SettleFor;
        PairSync.SettleFor = TimeSpan.FromMilliseconds(400);
        var curls = (mira.Config.SetupFor("Mira Sol").Hands ?? []).Select(hand => hand.FingerCurl).ToArray();
        foreach (var hand in mira.Config.SetupFor("Mira Sol").Hands ?? [])
            hand.FingerCurl = 0.42f;
        var miraCode3 = mira.Deformer.LocalCodeForLinks();
        mira.PairingTick();
        Check("feedback: a change shows as on its way",
            miraCode3 != miraCode2 && SyncFeedback.Now(mira.Plugin) is { Text: "sending" } && SyncFeedback.Out(mira.Plugin, Environment.TickCount64) is { Sending: 1, Stuck: false });
        PairSync.SettleFor = settleWas;
        Check("feedback: and then as sent",
            Until(aria, mira, () => SyncFeedback.Now(mira.Plugin) is { Text: "sent" }) && SyncFeedback.Out(mira.Plugin, Environment.TickCount64) is { Sending: 0 } sent && sent.SentAt >= beforeChange && sent.SentTip.Contains("Aria Vale"));
        Check("feedback: the pair's row says when it went", mira.Pairing.StatusOf(toAria).PublishedAt >= beforeChange);
        Check("feedback: where it arrives, it is marked as news",
            Until(aria, mira, () => aria.Deformer.HoldsLink(MiraAt, miraCode3)) && aria.Deformer.Links.All.Single().ChangedAt >= beforeChange && aria.Pairing.StatusOf(toMira).ReceivedAt >= beforeChange);
        var hands = mira.Config.SetupFor("Mira Sol").Hands ?? [];
        for (var i = 0; i < hands.Count; i++)
            hands[i].FingerCurl = curls[i];
        Check("feedback: changed back, it arrives as it was", mira.Deformer.LocalCodeForLinks() == miraCode2 && Until(aria, mira, () => aria.Deformer.HoldsLink(MiraAt, miraCode2)));

        // Quiet: nothing is written while nothing changes.
        var puts = box.Puts;
        Live(aria, mira, 250);
        Check($"nothing changes: nothing is written ({box.Puts - puts} writes)", box.Puts == puts);

        // Aria stops using what pairs send: her plugin stops looking, and nothing of Mira's stays in use.
        aria.Config.AcceptFromPairs = false;
        Live(aria, mira, 100);
        var reads = box.Reads;
        Live(aria, mira, 250);
        var mirasReads = box.Reads - reads;
        aria.Config.AcceptFromPairs = true;
        Check("not using pairs' setups: this side stops looking into boxes", mirasReads > 0 && Until(aria, mira, () => aria.Deformer.HoldsLink(MiraAt, miraCode2)));

        // Mira stops sharing with Aria: Aria's plugin lets go of Mira's setup, Mira keeps Aria's.
        mira.Pairing.SetShare(toAria, false);
        Check("share switched off: the other side lets go of the setup", Until(aria, mira, () => aria.Deformer.Links.Count == 0) && mira.Deformer.HoldsLink(AriaAt, ariaCode));
        mira.Pairing.SetShare(toAria, true);
        Check("share switched on again: it is back", Until(aria, mira, () => aria.Deformer.HoldsLink(MiraAt, miraCode2)));

        // Mira walks off: her setup goes from Aria's scene at once, and comes back with her.
        aria.Players.Clear();
        aria.PairingTick();
        Check("the pair leaves: their setup goes", aria.Deformer.Links.Count == 0 && !aria.Pairing.IsHere(toMira));
        aria.Players.Add(miraSeen);
        Check("the pair comes back: so does their setup", Until(aria, mira, () => aria.Deformer.HoldsLink(MiraAt, miraCode2)));

        // Somebody else takes Mira's place in the object table: they get nothing.
        aria.Players.Clear();
        aria.Player("Some Stranger", MiraAt);
        aria.PairingTick();
        Check("a stranger in the same place gets nothing", aria.Deformer.Links.Count == 0);
        aria.Players.Clear();
        aria.Players.Add(miraSeen);
        Until(aria, mira, () => aria.Deformer.HoldsLink(MiraAt, miraCode2));

        // Aria logs in on another character: the pair is not that character's.
        aria.LogIn("Tessa Rill");
        aria.PairingTick();
        puts = box.Puts;
        Live(aria, mira, 200);
        Check("on another character the pair rests", aria.Deformer.Links.Count == 0 && !aria.Pairing.IsHere(toMira) && box.Puts == puts);
        aria.LogIn("Aria Vale");
        Check("back on the first character it carries on", Until(aria, mira, () => aria.Deformer.HoldsLink(MiraAt, miraCode2) && mira.Deformer.HoldsLink(AriaAt, ariaCode)));

        // Mira removes Aria: both sides let go.
        mira.Pairing.Remove(toAria);
        Check("removed: gone from the list and from the scene", mira.Config.Links!.Count == 0 && Until(aria, mira, () => mira.Deformer.Links.Count == 0));
        Check("removed: the other side lets go as well", Until(aria, mira, () => aria.Deformer.Links.Count == 0));
        Check("removed: the other side still has them on its list, with nothing coming", aria.Config.Links!.Count == 1 && aria.Pairing.StatusOf(toMira).Received == string.Empty);

        // They pair again; the old pair is replaced, not doubled.
        Check("pairing again works", Pair(aria, mira));
        Check("pairing again replaces the old entry", aria.Config.Links!.Count == 1 && mira.Config.Links!.Count == 1 && aria.Config.Links[0].Secret != toMira.Secret);
        toMira = aria.Config.Links[0];
        Check("and the setups flow again", Until(aria, mira, () => aria.Deformer.HoldsLink(MiraAt, miraCode2) && mira.Deformer.HoldsLink(AriaAt, ariaCode)));

        // Aria switches pairing off altogether: her side is clean at once, and Mira's plugin lets go of Aria's setup.
        aria.Config.PairingEnabled = false;
        aria.PairingTick();
        Check("switched off: this side is clean at once", !aria.Pairing.Running && aria.Deformer.Links.Count == 0 && aria.Pairing.State == MailboxState.Off);
        Check("switched off: the pair stops using the setup", Until(aria, mira, () => mira.Deformer.Links.Count == 0, 8000));
        Thread.Sleep(150);
        (puts, reads) = (box.Puts, box.Reads);
        for (var i = 0; i < 10; i++)
        {
            aria.PairingTick();
            Thread.Sleep(15);
        }

        Check("switched off: after the last word, nothing more goes out", box.Puts == puts);
        Check("switched off: the pair stays on the list for later", aria.Config.Links!.Count == 1);

        // On again: everything picks up where it was.
        aria.Config.PairingEnabled = true;
        Check("switched on again: the setups flow again", Until(aria, mira, () => aria.Deformer.HoldsLink(MiraAt, miraCode2) && mira.Deformer.HoldsLink(AriaAt, ariaCode)));

        // A setup that cannot be read is refused once, without a fuss, and what was there goes.
        var secret = toMira.SecretBytes()!;
        var address = PairCrypto.BoxAddress(secret, mira.Identity);
        var junk = new BoxContent(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 60_000, mira.Identity, "ENT1:this-is-not-a-setup");
        mira.Config.PairingEnabled = false;
        mira.PairingTick();
        Thread.Sleep(300);
        box.Plant(MailKind.Box, address, PairCrypto.Seal(secret, mira.Identity, address, junk));
        Check("a setup that cannot be read is not used", Until(aria, mira, () => aria.Pairing.StatusOf(toMira).Received == "ENT1:this-is-not-a-setup") && aria.Deformer.Links.Count == 0);

        aria.Pairing.Dispose();
        mira.Pairing.Dispose();
        Check("unloading leaves nothing running", !aria.Pairing.Running && !mira.Pairing.Running);

        // The other way a setup travels: a sync plugin asks for it. That it asked again is no news; that it got
        // something new is.
        var solo = new FakeGame();
        solo.LogIn("Aria Vale");
        solo.Config.SetupFor("Aria Vale");
        solo.Config.ShareWithPairs = false;
        Check("sync plugin: nothing to give is no change going out",
            solo.Deformer.LocalCodeForPairs().Length == 0 && solo.Deformer.LocalPickedUpAt == 0 && solo.Deformer.LastAskedForLocal != 0 && SyncFeedback.Now(solo.Plugin) == null);
        solo.Config.ShareWithPairs = true;
        var given = solo.Deformer.LocalCodeForPairs();
        var pickedUp = solo.Deformer.LocalPickedUpAt;
        Check("sync plugin: the first pick-up shows as sent", given.Length > 0 && pickedUp != 0 && SyncFeedback.Now(solo.Plugin) is { Text: "sent" });
        Thread.Sleep(40);
        Check("sync plugin: asking again for the same is no news", solo.Deformer.LocalCodeForPairs() == given && solo.Deformer.LocalPickedUpAt == pickedUp);
        solo.Config.SetupFor("Aria Vale").Hands![0].FingerCurl = 0.33f;
        Check("sync plugin: a changed setup picked up is", solo.Deformer.LocalCodeForPairs() != given && solo.Deformer.LocalPickedUpAt > pickedUp);

        // And a setup that comes in from a pair shows with their name, for as long as a word stays.
        Thread.Sleep(40);
        lock (solo.Deformer.Gate)
        {
            var arrived = Environment.TickCount64;
            solo.Deformer.Pairs.Set(MiraAt, miraCode2, arrived, out _);
            solo.Deformer.Pairs.Settle(index => index == MiraAt ? (1012UL, "Mira Sol") : null, arrived);
        }

        Check("feedback: a setup that came in shows with the name", SyncFeedback.Now(solo.Plugin) is { Text: "Mira Sol updated", Short: "updated", Strength: 1f });
        solo.Config.AcceptFromPairs = false;
        Check("feedback: but not while pairs' setups are not used", SyncFeedback.Now(solo.Plugin) is { Text: "sent" });
        solo.Config.AcceptFromPairs = true;

        const long at = 1_000_000;
        Check("feedback: a word is fully there, then fades, then is gone",
            SyncFeedback.Strength(at, at) == 1f && SyncFeedback.Strength(at, at + SyncFeedback.ShowFor - SyncFeedback.FadeFor) == 1f
            && SyncFeedback.Strength(at, at + SyncFeedback.ShowFor - SyncFeedback.FadeFor / 2) is > 0.4f and < 0.6f
            && SyncFeedback.Strength(at, at + SyncFeedback.ShowFor) == 0f && SyncFeedback.Strength(0, at) == 0f && SyncFeedback.Strength(at + 5, at) == 0f);
    }
}
