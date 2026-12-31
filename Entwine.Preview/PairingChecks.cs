using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> Pairing checked with the whole plugin put together, twice: two players' plugins, each with its own settings and scene, sharing one mailbox in memory. </summary>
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
        var started = a.Pairing.StartPairing() & b.Pairing.StartPairing();
        return started
               && Until(a, b, () => a.Pairing.JustPaired.Length > 0 && b.Pairing.JustPaired.Length > 0)
               && a.Pairing.JustPairedWords.Length == 3 && a.Pairing.JustPairedWords.SequenceEqual(b.Pairing.JustPairedWords);
    }

    /// <summary> The names of the parts <see cref="Run"/> is made of, in the order they run. </summary>
    public static readonly string[] Parts = ["pairs", "auto", "everyone", "rules", "spoof", "online", "acts", "stroke", "paircompanions", "wine", "settings", "around"];

    /// <summary> Printed before each part when only some are run, for the process that started this one (see Program). </summary>
    public const string PartBegins = "part ";

    public static int Passed => passed;

    public static int Failed => failed;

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
            if (Wanted("everyone"))
                EveryoneScenario();
            if (Wanted("rules"))
                RulesScenario();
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
        var fresh = new Configuration();
        fresh.Prepare();
        var older = new Configuration { Version = 3 };
        older.Prepare();
        Check("settings: adult content starts off for a new user", !fresh.AdultContent);
        Check("settings: and is on for settings from before the switch, so nothing in use stops", older.AdultContent && older.Version == Configuration.CurrentVersion);
        var byHand = new Configuration { Version = 4, DebugSetups = true };
        byHand.Prepare();
        Check("settings: setting up other characters by hand starts off, and goes off once for older settings", !fresh.DebugSetups && !byHand.DebugSetups);

        var open = new Configuration();
        open.Prepare();
        var mine = open.SetupFor("Somebody New");
        Check("settings: a new character starts with every place switched on, for resting, taking hold and petting",
            Entwine.Deform.PartTemplates.Spots.All(place => (Entwine.Deform.PartTemplates.IsOn(mine, place.Id) || !place.Rests)
                && Entwine.Deform.PartTemplates.Allows(mine, place.Id, Entwine.Deform.Allow.Grab) && Entwine.Deform.PartTemplates.Allows(mine, place.Id, Entwine.Deform.Allow.Pet)));
        Check("settings: with adult content off, none of the adult places goes to pairs",
            ShareCode.TryDecode(ShareCode.EncodeForPairs(mine, adult: false), out var shown, out _) && shown.Spots!.Count > 0 && shown.Spots.TrueForAll(spot => !Entwine.Deform.PartTemplates.IsAdult(spot.Template)));

        var older14 = new Configuration();
        older14.Prepare();
        var (legs, noLegs) = (older14.SetupFor("Has Thighs"), older14.SetupFor("Has None"));
        foreach (var setup in new[] { legs, noLegs })
            setup.Spots = setup.Spots!.FindAll(spot => spot.Template != Entwine.Deform.PartTemplates.LowerLegs);
        Entwine.Deform.PartTemplates.SetOffered(noLegs, Entwine.Deform.PartTemplates.Thighs, false);
        Entwine.Deform.PartTemplates.SetOffered(noLegs, Entwine.Deform.PartTemplates.Feet, false);
        var lines = new Configuration { Version = 15, ShowGuides = true, GuideRoom = false };
        lines.Prepare();
        var linesOn = new Configuration { Version = Configuration.CurrentVersion, ShowGuides = true };
        linesOn.Prepare();
        Check("settings: the fit lines, on from before they came off, go off once and stay on when chosen after",
            lines is { ShowGuides: false, GuidePath: true, GuideRoom: false } && linesOn.ShowGuides);
        older14.Version = 13;
        older14.Prepare();
        Check("settings: settings from before the lower legs get them where the thighs or the feet were on, for everything, and not where neither was",
            older14.Version == Configuration.CurrentVersion && Entwine.Deform.PartTemplates.IsOn(legs, Entwine.Deform.PartTemplates.LowerLegs)
            && Entwine.Deform.PartTemplates.Allows(legs, Entwine.Deform.PartTemplates.LowerLegs, Entwine.Deform.Allow.Grab) && Entwine.Deform.PartTemplates.Allows(legs, Entwine.Deform.PartTemplates.LowerLegs, Entwine.Deform.Allow.Pet)
            && !Entwine.Deform.PartTemplates.IsOffered(noLegs, Entwine.Deform.PartTemplates.LowerLegs));

        var untouched = Entwine.Deform.CharacterSetup.CreateDefault("Never Touched");
        var chosen = Entwine.Deform.CharacterSetup.CreateDefault("Chose Herself");
        Entwine.Deform.PartTemplates.Set(chosen, Entwine.Deform.PartTemplates.Head, true);
        var before = new Configuration { Version = 5, Setups = [untouched, chosen] };
        before.Prepare();
        Check("settings: an older setup without any place gets them all once, and one with places of its own choosing is left alone",
            Entwine.Deform.PartTemplates.IsOn(untouched, Entwine.Deform.PartTemplates.Waist) && Entwine.Deform.PartTemplates.IsOn(chosen, Entwine.Deform.PartTemplates.Head)
            && !Entwine.Deform.PartTemplates.IsOn(chosen, Entwine.Deform.PartTemplates.Waist));

        var handsOff = Entwine.Deform.CharacterSetup.CreateDefault("Had It Off");
        var wasOff = new Configuration { Version = 6, HandsEnabled = false, Setups = [handsOff] };
        wasOff.Prepare();
        var handsOn = Entwine.Deform.CharacterSetup.CreateDefault("Had It On");
        var wasOn = new Configuration { Version = 6, HandsEnabled = true, Setups = [handsOn] };
        wasOn.Prepare();
        Check("settings: the old Hands switch is always on now; whoever had it off keeps holding hands switched off on the Touch card, whoever had it on keeps it on",
            wasOff.HandsEnabled && !handsOff.Holding && wasOn.HandsEnabled && handsOn.Holding && open.HandsEnabled && mine.Holding);

        const string slapped = """
            {"Version":10,"ActsEnabled":true,"Setups":[{"Name":"Old Friend","SlapMost":0.9,"Give":0.8,"Spots":[{"Name":"Left shoulder","Template":"spot.shoulders","Bone":"j_sako_l","Enabled":true,"Grab":true,"Slap":true}]}],"ToySettings":[{"Name":"Old Toy","Source":7}]}
            """;
        var loaded = Newtonsoft.Json.JsonConvert.DeserializeObject<Configuration>(slapped)!;
        loaded.Prepare();
        var friend = loaded.SavedSetup("Old Friend");
        Check("settings: settings from before slapping was taken out still load: the place for pats and slaps is one for pets, the toy that followed slaps follows pets",
            friend?.Spots is [{ Pet: true, Grab: true, Enabled: true }] && MathF.Abs(friend.Give - 0.8f) < 1e-5f
            && loaded.ToySettings is [{ Source: Entwine.Toys.ToySource.Petted }] && loaded.Version == Configuration.CurrentVersion);

        RoleSettingsChecks(open, mine);
        CompanionScenario();
    }

    /// <summary> Roles in the whole plugin's settings: what a new setup starts with, and settings from before roles after the update. </summary>
    private static void RoleSettingsChecks(Configuration open, CharacterSetup mine)
    {
        Check("roles: a new character has no role yet, hugs on, and both oral parts on",
            mine.Role == PlayRole.Unset && !mine.RoleGuessed && mine.Hugs && PartTemplates.MouthTakes(mine) && PartTemplates.TongueGives(mine)
            && PartTemplates.IsOn(mine, PartTemplates.Plug) && PartTemplates.IsOn(mine, PartTemplates.Vagina));
        var nova = open.SetupFor("Nova Starling");
        Check("roles: a new companion's setup has both oral parts on", PartTemplates.MouthTakes(nova) && PartTemplates.TongueGives(nova) && nova.Hugs && !nova.RoleGuessed);
        PartTemplates.SetMouthTakes(mine, false);
        Check("roles: a setup that is there already is left as it is, the mouth switched off too",
            ReferenceEquals(open.SetupFor("Somebody New"), mine) && !PartTemplates.MouthTakes(mine));
        PartTemplates.SetMouthTakes(mine, true);

        var withCompanion = new Configuration { Companions = [new Entwine.Companions.CompanionConfig { Name = "Lumi Vale" }] };
        var lumi = withCompanion.SetupFor("Lumi Vale");
        Check("roles: a companion's setup made in the scene, by Edit or after Forget has both oral parts on too",
            PartTemplates.MouthTakes(lumi) && PartTemplates.TongueGives(lumi));
        PartTemplates.SetMouthTakes(lumi, false);
        PartTemplates.SetTongueGives(lumi, false);
        PartTemplates.Set(lumi, PartTemplates.Vagina, false);
        PartsEditor.ResetToDefaults(withCompanion, lumi);
        Check("roles: Defaults on a companion puts both oral parts back on with the rest",
            PartTemplates.IsOn(lumi, PartTemplates.Mouth) && PartTemplates.IsOn(lumi, PartTemplates.Tongue) && PartTemplates.IsOn(lumi, PartTemplates.Vagina) && lumi.Name == "Lumi Vale");
        var stranger = withCompanion.SetupFor("Not A Companion");
        PartTemplates.SetMouthTakes(stranger, false);
        PartsEditor.ResetToDefaults(withCompanion, stranger);
        Check("roles: Defaults on anyone else puts the oral parts back on too", PartTemplates.MouthTakes(stranger) && PartTemplates.TongueGives(stranger));

        var giver = CharacterSetup.CreateDefault("Old Giver");
        giver.Sockets!.ForEach(socket => (socket.Enabled, socket.Wanted) = (false, null));
        var everything = CharacterSetup.CreateDefault("Old Everything");
        var oldNova = CharacterSetup.CreateDefault("Old Nova");
        var hugless = CharacterSetup.CreateDefault("Old Hugless");
        hugless.Hugs = false;
        var older = new Configuration
        {
            Version = 14,
            Setups = [giver, everything, oldNova, hugless],
            Companions = [new Entwine.Companions.CompanionConfig { Name = "Old Nova" }],
        };
        var text = Newtonsoft.Json.JsonConvert.SerializeObject(older);
        older = Newtonsoft.Json.JsonConvert.DeserializeObject<Configuration>(text)!;
        older.Prepare();
        var (g, e, n, h) = (older.SavedSetup("Old Giver")!, older.SavedSetup("Old Everything")!, older.SavedSetup("Old Nova")!, older.SavedSetup("Old Hugless")!);
        Check("roles: after the update a setup with only a penis on is Giver, asked about once, every part in use as before",
            older.Version == Configuration.CurrentVersion && g.Role == PlayRole.Give && g.RoleGuessed
            && PartTemplates.IsOn(g, PartTemplates.Plug) && !PartTemplates.IsOn(g, PartTemplates.Vagina) && !PartTemplates.IsOn(g, PartTemplates.Anus));
        Check("roles: and the usual setup is Both, nothing changed", e.Role == PlayRole.Both && e.RoleGuessed && PartTemplates.IsOn(e, PartTemplates.Plug) && PartTemplates.IsOn(e, PartTemplates.Vagina) && PartTemplates.IsOn(e, PartTemplates.Anus));
        Check("roles: a saved companion stays as saved, with no oral part added and no question (only new setups start with both on)",
            n.Role == PlayRole.Both && !n.RoleGuessed && !PartTemplates.MouthTakes(n) && !PartTemplates.TongueGives(n) && PartTemplates.IsOn(n, PartTemplates.Plug) && PartTemplates.IsOn(n, PartTemplates.Vagina));
        Check("roles: a saved setup keeps its hugs as they were", !h.Hugs && e.Hugs == CharacterSetup.CreateDefault("x").Hugs);

        PartTemplates.SetRole(g, PlayRole.Receive);
        older.Prepare();
        var again = Newtonsoft.Json.JsonConvert.DeserializeObject<Configuration>(Newtonsoft.Json.JsonConvert.SerializeObject(older))!;
        again.Prepare();
        var g2 = again.SavedSetup("Old Giver")!;
        Check("roles: the step runs once, and a picked role and what it leaves out are saved",
            g2.Role == PlayRole.Receive && !g2.RoleGuessed && !PartTemplates.IsOn(g2, PartTemplates.Plug) && PartTemplates.IsWanted(g2, PartTemplates.Plug) && PartTemplates.IsOn(g2, PartTemplates.Vagina) == false);

        var oldSaved = Newtonsoft.Json.JsonConvert.DeserializeObject<OlderSetups>(Newtonsoft.Json.JsonConvert.SerializeObject(again))!;
        Check("roles: an older Entwine reading these settings back sees the parts in use as they are",
            oldSaved.Setups!.First(s => s.Name == "Old Giver").Plugs!.All(p => !p.Enabled) && oldSaved.Setups!.First(s => s.Name == "Old Everything").Plugs!.All(p => p.Enabled));
    }

    /// <summary> Settings as an Entwine from before roles reads them: no role, no wish on a part. </summary>
    private sealed class OlderSetups
    {
        public List<OlderSetup>? Setups { get; set; }
    }

    private sealed class OlderSetup
    {
        public string Name { get; set; } = string.Empty;
        public List<OlderPart>? Plugs { get; set; }
        public List<OlderPart>? Sockets { get; set; }
    }

    private sealed class OlderPart
    {
        public bool Enabled { get; set; } = true;
    }

    private static void Scenario()
    {
        var aria = new FakeGame();
        aria.LogIn("Aria Vale");
        var mira = new FakeGame { Mailbox = aria.Mailbox };
        mira.LogIn("Mira Sol");
        var box = aria.Mailbox;

        var miraSeen = aria.Player("Mira Sol", MiraAt);
        var ariaSeen = mira.Player("Aria Vale", AriaAt);
        aria.Target = miraSeen;
        mira.Target = ariaSeen;

        foreach (var hand in mira.Config.SetupFor("Mira Sol").Hands ?? [])
            hand.Enabled = false;
        aria.Config.SetupFor("Aria Vale");
        var ariaCode = aria.Deformer.LocalCodeForLinks();
        var miraCode = mira.Deformer.LocalCodeForLinks();
        Check("the two players have different setups to tell apart", ariaCode.Length > 0 && miraCode.Length > 0 && ariaCode != miraCode);

        Live(aria, mira, 150);
        Check("off: nothing at all goes to the mailbox", box.Puts == 0 && box.Reads == 0 && !aria.Pairing.Running && aria.Pairing.State == MailboxState.Off);
        Check("off: Pair cannot be pressed", aria.Pairing.Candidate(out var whyOff) == null && whyOff.Length > 0 && !aria.Pairing.StartPairing());

        aria.Config.AcceptPairRequests = mira.Config.AcceptPairRequests = false;
        aria.Config.PairingEnabled = true;
        mira.Config.PairingEnabled = true;
        Live(aria, mira, 150);
        Check("on, no pairs yet, pair requests not taken: still nothing goes to the mailbox", aria.Pairing.Running && box.Puts == 0 && box.Reads == 0);
        aria.Config.AcceptPairRequests = mira.Config.AcceptPairRequests = true;
        Live(aria, mira, 150);
        Check("on, no pairs yet, pair requests taken: the meeting places of the players nearby are looked into, and nothing is written", box.Puts == 0 && box.Reads > 0);
        Check("on: the one targeted can be paired with", aria.Pairing.Candidate(out _) is { Name: "Mira Sol" });

        aria.Target = null;
        Check("no target: it says to click somebody first", aria.Pairing.Candidate(out var whyNobody) == null && whyNobody.StartsWith("Click the player", StringComparison.Ordinal));
        aria.Target = new Seen(0, 1, "Aria Vale", FakeGame.HomeWorld, FakeGame.HomeWorldName);
        Check("own character targeted: Pair says so", aria.Pairing.Candidate(out var whySelf) == null && whySelf.Contains("you"));
        aria.Target = miraSeen;

        Check("both press Pair, see the same words and say so", Pair(aria, mira));
        var toMira = aria.Config.Links!.Single();
        var toAria = mira.Config.Links!.Single();
        Check("each has the other on the list, with the same secret", toMira.Name == "Mira Sol" && toAria.Name == "Aria Vale" && toMira.Secret == toAria.Secret
                                                                      && toMira.Mine == aria.Identity && toAria.Mine == mira.Identity);
        Check("the attempt is over on both sides", aria.Pairing.Session == null && mira.Pairing.Session == null && aria.Pairing.JustPaired == "Mira Sol");

        Check("each plugin gets the other's setup, on the other's character",
            Until(aria, mira, () => aria.Deformer.HoldsLink(MiraAt, miraCode) && mira.Deformer.HoldsLink(AriaAt, ariaCode)));
        Check("and on nobody else", aria.Deformer.Links.Count == 1 && mira.Deformer.Links.Count == 1);
        Check("the window says linked", aria.Pairing.IsHere(toMira) && aria.Pairing.StatusOf(toMira) is { Published: true, Received.Length: > 0 });
        Check($"the server info bar counts the pair near and names them ({ServerBar.Words(true, false, false, aria.Pairing.NamesHere.Count).TextValue})",
            aria.Pairing.NamesHere is ["Mira Sol"] && mira.Pairing.NamesHere is ["Aria Vale"] && ServerBar.Words(true, false, false, 1).TextValue == "\uE0BA Entwine 1"
            && ServerBar.Tip(true, false, string.Empty, aria.Pairing.NamesHere).Contains("Pairs near you: Mira Sol.", StringComparison.Ordinal)
            && ServerBar.Words(true, false, false, null).TextValue.EndsWith(" Entwine", StringComparison.Ordinal));
        Check("what a sync plugin would hand over is left alone", aria.Deformer.Pairs.Count == 0);

        Check("paired and working: Pair is not offered again",
            aria.Pairing.Candidate(out var whyPaired) == null && whyPaired.Contains("paired already") && !aria.Pairing.StartPairing() && aria.Pairing.Session == null);

        foreach (var hand in mira.Config.SetupFor("Mira Sol").Hands ?? [])
            hand.Enabled = true;
        var miraCode2 = mira.Deformer.LocalCodeForLinks();
        Check("a change of setup arrives", miraCode2 != miraCode && Until(aria, mira, () => aria.Deformer.HoldsLink(MiraAt, miraCode2)));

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

        var puts = box.Puts;
        Live(aria, mira, 250);
        Check($"nothing changes: nothing is written ({box.Puts - puts} writes)", box.Puts == puts);

        aria.Players.Clear();
        aria.PairingTick();
        Check("the pair leaves: their setup goes", aria.Deformer.Links.Count == 0 && !aria.Pairing.IsHere(toMira));
        Check("the pair leaves: the server info bar counts none", aria.Pairing.NamesHere.Count == 0);
        aria.Players.Add(miraSeen);
        Check("the pair comes back: so does their setup", Until(aria, mira, () => aria.Deformer.HoldsLink(MiraAt, miraCode2)));

        aria.Players.Clear();
        aria.Player("Some Stranger", MiraAt);
        aria.PairingTick();
        Check("a stranger in the same place gets nothing", aria.Deformer.Links.Count == 0);
        Check("a stranger in the same place is not counted", aria.Pairing.NamesHere.Count == 0);
        aria.Players.Clear();
        aria.Players.Add(miraSeen);
        Until(aria, mira, () => aria.Deformer.HoldsLink(MiraAt, miraCode2));

        aria.LogIn("Tessa Rill");
        aria.PairingTick();
        puts = box.Puts;
        Live(aria, mira, 200);
        Check("on another character the pair rests", aria.Deformer.Links.Count == 0 && !aria.Pairing.IsHere(toMira) && box.Puts == puts);
        aria.LogIn("Aria Vale");
        Check("back on the first character it carries on", Until(aria, mira, () => aria.Deformer.HoldsLink(MiraAt, miraCode2) && mira.Deformer.HoldsLink(AriaAt, ariaCode)));

        mira.Pairing.Remove(toAria);
        Check("removed: gone from the list and from the scene", mira.Config.Links!.Count == 0 && Until(aria, mira, () => mira.Deformer.Links.Count == 0));
        Check("removed: the other side lets go as well", Until(aria, mira, () => aria.Deformer.Links.Count == 0));
        Check("removed: the other side still has them on its list, with nothing coming", aria.Config.Links!.Count == 1 && aria.Pairing.StatusOf(toMira).Received == string.Empty);

        Check("pairing again works", Pair(aria, mira));
        Check("pairing again replaces the old entry", aria.Config.Links!.Count == 1 && mira.Config.Links!.Count == 1 && aria.Config.Links[0].Secret != toMira.Secret);
        toMira = aria.Config.Links[0];
        Check("and the setups flow again", Until(aria, mira, () => aria.Deformer.HoldsLink(MiraAt, miraCode2) && mira.Deformer.HoldsLink(AriaAt, ariaCode)));

        aria.Config.PairingEnabled = false;
        aria.PairingTick();
        Check("switched off: this side is clean at once", !aria.Pairing.Running && aria.Deformer.Links.Count == 0 && aria.Pairing.State == MailboxState.Off);
        Check("switched off: the pair stops using the setup", Until(aria, mira, () => mira.Deformer.Links.Count == 0, 8000));
        Thread.Sleep(150);
        puts = box.Puts;
        var reads = box.Reads;
        for (var i = 0; i < 10; i++)
        {
            aria.PairingTick();
            Thread.Sleep(15);
        }

        Check("switched off: after the last word, nothing more goes out", box.Puts == puts);
        Check("switched off: the pair stays on the list for later", aria.Config.Links!.Count == 1);

        aria.Config.PairingEnabled = true;
        Check("switched on again: the setups flow again", Until(aria, mira, () => aria.Deformer.HoldsLink(MiraAt, miraCode2) && mira.Deformer.HoldsLink(AriaAt, ariaCode)));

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

        var solo = new FakeGame();
        solo.LogIn("Aria Vale");
        solo.Config.SetupFor("Aria Vale");
        Check("sync plugin: before one asks, nothing has gone out",
            solo.Deformer.LocalPickedUpAt == 0 && solo.Deformer.LastAskedForLocal == 0 && SyncFeedback.Now(solo.Plugin) == null);
        var given = solo.Deformer.LocalCodeForPairs();
        var pickedUp = solo.Deformer.LocalPickedUpAt;
        Check("sync plugin: the first pick-up shows as sent", given.Length > 0 && pickedUp != 0 && SyncFeedback.Now(solo.Plugin) is { Text: "sent" });
        Thread.Sleep(40);
        Check("sync plugin: asking again for the same is no news", solo.Deformer.LocalCodeForPairs() == given && solo.Deformer.LocalPickedUpAt == pickedUp);
        solo.Config.SetupFor("Aria Vale").Hands![0].FingerCurl = 0.33f;
        Check("sync plugin: a changed setup picked up is", solo.Deformer.LocalCodeForPairs() != given && solo.Deformer.LocalPickedUpAt > pickedUp);

        Thread.Sleep(40);
        lock (solo.Deformer.Gate)
        {
            var arrived = Environment.TickCount64;
            solo.Deformer.Pairs.Set(MiraAt, miraCode2, arrived, out _);
            solo.Deformer.Pairs.Settle(index => index == MiraAt ? (1012UL, "Mira Sol") : null, arrived);
        }

        Check("feedback: a setup that came in shows with the name", SyncFeedback.Now(solo.Plugin) is { Text: "Mira Sol updated", Short: "updated", Strength: 1f });

        const long at = 1_000_000;
        Check("feedback: a word is fully there, then fades, then is gone",
            SyncFeedback.Strength(at, at) == 1f && SyncFeedback.Strength(at, at + SyncFeedback.ShowFor - SyncFeedback.FadeFor) == 1f
            && SyncFeedback.Strength(at, at + SyncFeedback.ShowFor - SyncFeedback.FadeFor / 2) is > 0.4f and < 0.6f
            && SyncFeedback.Strength(at, at + SyncFeedback.ShowFor) == 0f && SyncFeedback.Strength(0, at) == 0f && SyncFeedback.Strength(at + 5, at) == 0f);
    }
}
