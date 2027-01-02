using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Pairs;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The pictures the preview takes: every tab and page, in the states people will actually see. </summary>
internal static partial class Shots
{
    private sealed class FontPop : IDisposable
    {
        public static readonly FontPop Instance = new();

        public void Dispose() => ImGui.PopFont();
    }

    private static string output = string.Empty;
    private static string fonts = string.Empty;

    /// <summary> Set before a picture is taken: the mouse wheel is turned by this much at this place first. </summary>
    private static (Vector2 At, float Amount)? wheelNext;

    /// <summary> Set before a picture is taken: the mouse rests here last, to show what it shows under it. </summary>
    private static Vector2? hoverNext;

    /// <summary> How often the pairing did not get where a picture needed it in time, so that picture shows the wrong moment. </summary>
    private static int waitedInVain;

    /// <summary> Takes every picture. </summary>
    public static int Run(string outputFolder, string dalamud, string fontFolder)
    {
        output = outputFolder;
        fonts = fontFolder;
        waitedInVain = 0;

        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "hold")
        {
            HoldSeated();
            return 0;
        }

        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "toasts")
        {
            ToastShots();
            return 0;
        }

        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "moments")
            return IntimateMoments() > 0 ? 1 : 0;

        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "titlebars")
            return TitleBarsAndToasts() > 0 ? 1 : 0;

        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "companions")
        {
            Companions();
            return 0;
        }

        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "entering")
        {
            Entering();
            return 0;
        }

        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "mainmenu")
            return MainMenuShots() > 0 ? 1 : 0;

        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "changelog")
            return WhatsNew();

        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "overview")
            return OverviewShots() > 0 ? 1 : 0;

        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "heldin")
            return HeldInside() > 0 ? 1 : 0;

        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "pairsget")
            return PairingChecks.RunPairsGet(ShootPairsGet) > 0 ? 1 : 0;

        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "closeness")
            return PlacesChecks() > 0 ? 1 : 0;

        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "touchcard")
            return TouchCardShots() > 0 ? 1 : 0;

        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "tools")
            return Tools() > 0 ? 1 : 0;

        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "compact")
            return IntimateCompact() > 0 ? 1 : 0;

        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "solo")
            return SoloMenu() > 0 ? 1 : 0;

        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "pages")
            return PagesStay() > 0 ? 1 : 0;

        // The Pairs page alone.
        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "pairs")
        {
            Pairs();
            return settingsPagesFailed > 0 ? 1 : 0;
        }

        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "keys")
            return Keys() > 0 ? 1 : 0;

        // Moodles and effects that come by themselves: their page, and whole rounds and an animation.
        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "momentpops")
            return MomentPopsAlone() > 0 ? 1 : 0;

        // Anyone near on it alone.
        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "everyone")
            return EveryoneAlone() > 0 ? 1 : 0;

        // The Pairs page as a whole, in every state; ENTWINE_STATE narrows it further.
        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "pairspage")
            return PairsPage() > 0 ? 1 : 0;

        // The page about the user and one pair, and the rest of what pauses somebody.
        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "pairpage")
            return PairPage() > 0 ? 1 : 0;

        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "guide")
            return Guide() > 0 ? 1 : 0;

        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "search")
            return SearchChecks(outputFolder) > 0 ? 1 : 0;

        // Body and Intimate: their tiles, the page behind each, and the tooltips.
        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "topics")
            return TopicShots() > 0 ? 1 : 0;
        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "keys")
            return Keys() > 0 ? 1 : 0;
        // How far the mouse goes for a piece to come off, on a scene saved on this computer: pulls0 is the first; pulls0s slowly, pulls0k with a hand that stayed there, pulls0r rubbing, pulls0l long slow strokes.
        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") is { } pulls && pulls.StartsWith("pulls", StringComparison.Ordinal))
            return PairingChecks.RunPulls(fonts, int.TryParse(pulls.AsSpan(5).TrimEnd("skrlf"), out var scene) ? scene : 0, pulls[^1]) > 0 ? 1 : 0;

        // The Sounds page: its three parts, the voice profiles and Hear it.
        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "sounds")
            return SoundsPageShots() > 0 ? 1 : 0;

        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "dialogs")
            return DialogShots() > 0 ? 1 : 0;
        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "clothes")
            return ClothesShots() > 0 ? 1 : 0;
        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "still")
            return StillShots() > 0 ? 1 : 0;
        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "who")
            return WhoShots() > 0 ? 1 : 0;
        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "body")
            return BodyShots() > 0 ? 1 : 0;
        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "mouthface")
            return MouthFaceRows() > 0 ? 1 : 0;

        // The Intimate tab's cards alone, the Cum card among them: the rest of the "look" part is heavy.
        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "intimatecards")
            return IntimateSettings() > 0 ? 1 : 0;

        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "cum")
            return CumShots() > 0 ? 1 : 0;

        // The intimate menu's Into and Finish rows alone.
        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "sockets")
            return Sockets() > 0 ? 1 : 0;

        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "together")
            return Together() > 0 ? 1 : 0;

        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "touch")
        {
            PlacedCard();
            OthersPage();
            LongNames();
            return 0;
        }

        var game = Populated();
        var main = new MainWindow(game.Plugin);
        Shoot("main-scene", main, new Vector2(470, 660));

        wheelNext = (new Vector2(250, 330), -1.2f);
        Shoot("main-scene-scrolled", main, new Vector2(470, 460));

        hoverNext = new Vector2(20 + 470 - 30, 20 + 92);
        Shoot("main-overview-try-alone-tip", main, new Vector2(470, 660));

        main.Show(MainWindow.Tab.Body);
        Shoot("main-mine", main, new Vector2(470, 760));

        wheelNext = (new Vector2(250, 400), -0.35f);
        Shoot("main-mine-scrolled", main, new Vector2(470, 560));

        var mineParts = (PartsEditor)typeof(MainWindow).GetField("parts", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(main)!;
        var adjusting = typeof(PartsEditor).GetField("adjusting", BindingFlags.NonPublic | BindingFlags.Instance)!;

        // The parts are on My parts.
        PlayRoles.Choose(game.Config.SetupFor("Aria Vale"), PlayRole.Give);
        mineParts.Pages.Open = Topic.Parts;
        var rightHand = game.Config.SetupFor("Aria Vale").Hands!.First(hand => hand.Name == "Right hand");
        adjusting.SetValue(mineParts, rightHand);
        Shoot("main-mine-adjust", main, new Vector2(470, 980));

        rightHand.Offset = new Vector3(0.012f, 0f, -0.008f);
        Shoot("main-mine-adjust-moved", main, new Vector2(470, 980));
        rightHand.Offset = Vector3.Zero;

        adjusting.SetValue(mineParts, null);
        mineParts.Pages.Open = Topic.Home;

        main.Show(MainWindow.Tab.Overview);
        Shoot("main-scene-large", main, new Vector2(470, 660) * 1.5f, 1.5f);

        var settings = new SettingsWindow(game.Plugin);
        foreach (var page in Enum.GetValues<SettingsWindow.Page>())
        {
            SetPage(settings, page, "Brio Two");
            Shoot($"settings-{page.ToString().ToLowerInvariant()}", settings, new Vector2(800, page == SettingsWindow.Page.Menu ? 700 : 580));
        }

        var keysFailed = Keys();

        SetPage(settings, SettingsWindow.Page.Tools, "Brio Two");
        game.Config.DeveloperTools = true;
        Shoot("settings-help-developer", settings, new Vector2(800, 900));
        foreach (var fold in new[] { "showTestMotion", "showPairTest", "showMeasure", "showDiagnostics" })
            typeof(SettingsWindow).GetField(fold, BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(settings, fold != "showTestMotion");
        Shoot("settings-tools-open", settings, new Vector2(800, 1240));
        game.Config.DeveloperTools = false;
        game.Config.DebugSetups = true;
        Shoot("settings-help-byhand-left-on", settings, new Vector2(800, 580));
        game.Config.DebugSetups = false;
        SetPage(settings, SettingsWindow.Page.General, "Brio Two");
        typeof(SettingsWindow).GetField("showTabs", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(settings, false);
        Shoot("settings-general-folded", settings, new Vector2(800, 900));
        var cumFailed = CumShots();

        var brio = Editing(game.Plugin, "Brio Two");
        var otherParts = (PartsEditor)typeof(MainWindow).GetField("parts", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(brio)!;

        var frontSocket = game.Config.SetupFor("Brio Two").Sockets!.First();
        frontSocket.Offset = new Vector3(0f, -0.015f, 0.01f);
        otherParts.Pages.Open = Topic.Parts;
        adjusting.SetValue(otherParts, frontSocket);
        Shoot("main-others-adjust", brio, new Vector2(470, 1100));
        adjusting.SetValue(otherParts, null);
        otherParts.Pages.Open = Topic.Home;
        frontSocket.Offset = Vector3.Zero;

        // Every setting is in Settings, Help and fixes now, as the Advanced part editor under Developer tools.
        settings.ShowSetupTools("Brio Two");
        game.Config.DeveloperTools = true;
        var showAdvanced = typeof(SettingsWindow).GetField("showAdvanced", BindingFlags.NonPublic | BindingFlags.Instance)!;
        showAdvanced.SetValue(settings, true);
        Shoot("main-others-every", settings, new Vector2(800, 1600));
        showAdvanced.SetValue(settings, false);
        game.Config.DeveloperTools = false;
        Shoot("settings-large", settings, new Vector2(800, 760) * 1.5f, 1.5f);
        brio.Show(MainWindow.Tab.Touch);
        Shoot("main-others-touch", brio, new Vector2(470, 1040));
        brio.Show(MainWindow.Tab.Intimate);
        Shoot("main-others-intimate", brio, new Vector2(470, 1040));
        brio.Show(MainWindow.Tab.Body);

        game.Plugin.Picker.Start(game.Bodies[0].Member, PickKind.Chain,
            "click where it starts, shift-click where it ends, then Done.", _ => { });
        main.Show(MainWindow.Tab.Body);
        Shoot("main-picking", main, new Vector2(470, 660));
        game.Plugin.Picker.Cancel();

        Pairs();
        var guideFailed = Guide();
        Spots();
        Touch();
        Hug();
        HugPlace();
        HoldSeated();
        PlacedCard();
        OthersPage();
        LongNames();
        var touchFailed = TouchCardShots();
        Toys();
        ToastShots();
        var barsFailed = TitleBarsAndToasts();
        Companions();
        Entering();
        var lookFailed = Intimate() + IntimateScene() + MouthFaceRows() + BodyShots() + TopicShots() + SoundsPageShots() + WhoShots() + StillShots() + ClothesShots() + DialogShots() + PlacesChecks();
        var toolsFailed = PairingChecks.RunPairsGet(ShootPairsGet, two: false) + Tools() + IntimateCompact() + IntimateMoments() + SoloMenu() + Together() + MainMenuShots() + OverviewShots() + HeldInside() + PagesStay() + PairPage() + PairsPage() + SearchChecks(outputFolder);
        var unread = WhatsNew();

        var fresh = new FakeGame();
        fresh.LogIn("Aria Vale");
        var first = new MainWindow(fresh.Plugin);
        Shoot("main-empty", first, new Vector2(470, 520));

        var alone = new FakeGame();
        alone.LogIn("Aria Vale");
        alone.Config.Enabled = true;
        alone.Add("Aria Vale", FakeCharacter.WithPlug(Vector3.Zero, 0f), SetupSource.Mine);
        alone.Play(30);
        Shoot("main-scene-alone", new MainWindow(alone.Plugin), new Vector2(470, 520));

        var everyday = Populated();
        everyday.Config.AdultContent = false;
        everyday.Play(30);
        var everydayMain = new MainWindow(everyday.Plugin);
        Shoot("main-scene-everyday", everydayMain, new Vector2(470, 560));
        everydayMain.Show(MainWindow.Tab.Body);
        Shoot("main-mine-everyday", everydayMain, new Vector2(470, 760));

        var off = Populated();
        off.Config.Enabled = false;
        off.Play(60);
        Theme.Snap(false);
        Shoot("main-off", new MainWindow(off.Plugin), new Vector2(470, 620));
        Shoot("settings-off", new SettingsWindow(off.Plugin), new Vector2(800, 580));
        Theme.Snap(true);

        var news = Populated();
        var changed = CharacterSetup.CreateDefault("Mira Sol");
        changed.Sanitize();
        changed.Sockets![0].Enabled = false;
        news.Received(news.Bodies.First(body => body.Name == "Mira Sol"), 12, changed, secondsAgo: 0);
        news.Play(60);
        Shoot("main-feedback-updated", new MainWindow(news.Plugin), new Vector2(470, 660));

        if (keysFailed > 0 || settingsPagesFailed > 0 || lookFailed > 0 || guideFailed > 0 || touchFailed > 0 || barsFailed > 0 || toolsFailed > 0 || cumFailed > 0)
            return 1;

        if (waitedInVain == 0)
            return unread;

        Console.WriteLine($"  {waitedInVain} time(s) the pairing did not get there in time: the pictures after those waits may show the wrong moment.");
        return 1;
    }

    /// <summary> Entwine's own pairing, from switched on to paired, with the real service behind the window. </summary>
    private static void Pairs()
    {
        var game = Populated();
        var config = game.Config;
        config.PairingEnabled = true;

        var theirs = CharacterSetup.CreateDefault("Mira Sol");
        theirs.Sanitize();
        game.Player("Mira Sol", 12, 42, "Phoenix");
        game.Target = game.Player("Brio Two", 14);
        game.Paired("Mira Sol", 42, "Phoenix", theirs);
        game.Paired("Nym Tavi", FakeGame.HomeWorld, FakeGame.HomeWorldName);
        game.Paired("Kio Aster", 56, "Lich", mine: PairCrypto.Identity("Tessa Rill", FakeGame.HomeWorld));

        game.Mailbox.Online = 36;
        game.PairingTick(700);

        var settings = new SettingsWindow(game.Plugin);
        var size = new Vector2(800, 640);
        SetPage(settings, SettingsWindow.Page.Pairs, "Brio Two");

        Shoot("settings-pairs-just-synced", settings, size);
        System.Threading.Thread.Sleep((int)SyncFeedback.ShowFor + 200);
        Shoot("settings-pairs-on", settings, size);
        PairsPageChecks(game, settings);

        var mine = new MainWindow(game.Plugin);
        mine.Show(MainWindow.Tab.Body);
        Shoot("main-mine-paired", mine, new Vector2(470, 760));

        var settle = (PairSync.SettleFor, PairSync.SettleAtMost);
        PairSync.SettleFor = PairSync.SettleAtMost = TimeSpan.FromSeconds(60);
        var leftHand = config.SetupFor("Aria Vale").Hands!.First(hand => hand.Name == "Left hand");
        leftHand.Enabled = false;
        game.Play(30);
        game.PairingTick(150);
        Shoot("main-feedback-sending", mine, new Vector2(470, 760));

        (PairSync.SettleFor, PairSync.SettleAtMost) = settle;
        game.PairingTick(900);
        Shoot("main-feedback-sent", mine, new Vector2(470, 760));
        leftHand.Enabled = true;
        game.Play(30);
        game.PairingTick(900);
        System.Threading.Thread.Sleep((int)SyncFeedback.ShowFor + 200);

        PairingSession.Pause = TimeSpan.FromMilliseconds(20);
        game.Pairing.StartPairing();
        WaitFor(() => game.Pairing.Session?.Stage == PairingStage.WaitingForThem);
        Shoot("settings-pairs-waiting", settings, size);
        game.Pairing.CancelPairing();
        System.Threading.Thread.Sleep(200);

        PairingSession.Patience = TimeSpan.FromMilliseconds(150);
        game.Pairing.StartPairing();
        WaitFor(() => game.Pairing.Session?.Stage == PairingStage.Failed);
        Shoot("settings-pairs-failed", settings, size);
        game.Pairing.CancelPairing();
        PairingSession.Patience = TimeSpan.FromMinutes(3);
        System.Threading.Thread.Sleep(200);

        game.Pairing.StartPairing();
        var brio = game.Target!.Value;
        var other = new PairingSession(game.Mailbox, System.Security.Cryptography.RandomNumberGenerator.GetBytes(32), brio.Identity, game.Identity, "Aria Vale", FakeGame.HomeWorldName);
        using var stop = new System.Threading.CancellationTokenSource();
        var run = other.RunAsync(stop.Token);
        WaitFor(() => game.Pairing.Session?.Stage == PairingStage.Compare && other.Stage == PairingStage.Compare);
        Console.WriteLine($"  words here: {string.Join(" ", game.Pairing.Session?.Words ?? [])}; words there: {string.Join(" ", other.Words)}");

        other.Confirm();
        game.PairingTick();
        System.Threading.Thread.Sleep(4000);
        stop.Cancel();
        run.Wait(2000);
        game.PairingTick(300);
        Shoot("settings-pairs-paired", settings, size);
        // What others can see, all of it at once.
        View(settings, "See");
        Shoot("settings-pairs-shared", settings, new Vector2(size.X, 1000));
        settings.ShowPairList();

        var tali = game.Player("Tali Moon", 26, 42, "Phoenix");
        var zara = game.Player("Zara Vale", 28);
        game.SyncPlugins["LightlessSync.GetHandledAddresses"] = () => new System.Collections.Generic.List<nint> { tali.Address, zara.Address };
        game.Paired("Tali Moon", 42, "Phoenix", theirs).Auto = true;
        game.Paired("Zara Vale", FakeGame.HomeWorld, FakeGame.HomeWorldName).Auto = true;
        var askEvery = SyncPlugins.AskEvery;
        SyncPlugins.AskEvery = TimeSpan.Zero;
        game.Pairing.SetAutoPair(true);
        game.PairingTick(700);
        System.Threading.Thread.Sleep((int)SyncFeedback.ShowFor + 200);
        game.PairingTick();
        Shoot("settings-pairs-auto", settings, size);
        View(settings, "How");
        Shoot("settings-pairs-auto-how", settings, size);

        config.AutoPairSkip = [PairCrypto.Identity("Juno Westlake", FakeGame.HomeWorld), PairCrypto.Identity("Lena Fair", 42)];
        game.Pairing.SetStage(PairStage.ByHand);
        game.PairingTick(300);
        Shoot("settings-pairs-auto-resting", settings, size);
        SettingsCheck($"Pairs: on By asking the synced pairs stay on the list and rest, and behind the cog is how many are kept away ({SettingsWindow.KeptAwaySeen}; {string.Join(", ", SettingsWindow.PairPillsSeen)})",
            SettingsWindow.StageSeen == PairStage.ByHand && SettingsWindow.PairPillsSeen.Count(pill => pill == "Resting") == 2 && SettingsWindow.KeptAwaySeen == 2);
        config.AutoPairSkip = [];
        settings.ShowPairList();
        EveryoneShots(game, settings);
        game.Pairing.SetStage(PairStage.AutoAsk);
        game.PairingTick(700);
        System.Threading.Thread.Sleep((int)SyncFeedback.ShowFor + 200);
        game.PairingTick();

        var (autoLook, autoIdle) = (AutoPairs.LookEvery, AutoPairs.LookIdleEvery);
        AutoPairs.LookEvery = AutoPairs.LookIdleEvery = TimeSpan.FromMilliseconds(30);
        var juno = game.Player("Juno Westlake", 30);
        game.SyncPlugins["LightlessSync.GetHandledAddresses"] = () => new System.Collections.Generic.List<nint> { tali.Address, zara.Address, juno.Address };
        var junoMark = PairCrypto.AutoMark(juno.Identity, game.Identity).Mine;
        game.Mailbox.PutAsync(MailKind.Meet, junoMark, AutoPairs.On, PairCrypto.WriteToken(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32), junoMark), default).Wait();
        WaitFor(() =>
        {
            game.PairingTick();
            return game.Pairing.Requests.Exists(request => request.Auto && request.Identity == juno.Identity);
        });
        game.Pairing.Accept(juno.Identity);
        WaitFor(() =>
        {
            game.PairingTick();
            return game.Pairing.Session is { Auto: true, Stage: PairingStage.WaitingForThem };
        });
        Shoot("settings-pairs-auto-asking", settings, size);
        game.Pairing.CancelPairing();
        game.Players.Remove(juno);
        game.SyncPlugins["LightlessSync.GetHandledAddresses"] = () => new System.Collections.Generic.List<nint> { tali.Address, zara.Address };
        (AutoPairs.LookEvery, AutoPairs.LookIdleEvery) = (autoLook, autoIdle);
        game.PairingTick(100);

        game.SyncPlugins.Clear();
        game.PairingTick(100);
        View(settings, "How");
        Shoot("settings-pairs-auto-nosync", settings, size);
        SyncPlugins.AskEvery = askEvery;

        var top = new MainWindow(game.Plugin);
        top.Show(MainWindow.Tab.Overview);
        Shoot("main-online", top, new Vector2(470, 660));
        Shoot("main-online-narrow", top, new Vector2(430, 500));

        View(settings, "See");
        Shoot("settings-pairs-mailbox", settings, new Vector2(800, 1000));

        config.PairingEnabled = false;
        game.PairingTick(100);
        settings.ShowPairList();
        Shoot("settings-pairs-off-kept", settings, size);

        PairingSession.Pause = TimeSpan.FromSeconds(1.5);
    }

    /// <summary> What is drawn on the body while a part's spot is being moved, seen through a made-up camera: the bodies as stick figures, and on them the real overlay. </summary>
    private static void Spots()
    {
        var game = Populated();
        var hand = game.Config.SetupFor("Aria Vale").Hands!.First(h => h.Name == "Right hand");
        hand.Offset = new Vector3(0.02f, -0.03f, 0.015f);
        var socket = game.Config.SetupFor("Brio Two").Sockets!.First();
        socket.Offset = new Vector3(0f, -0.02f, 0.025f);
        game.Play(120);

        BodyShot("body-spot-hand", game, hand, new Vector3(-0.30f, 0.86f, 0.04f), new Vector3(0.45f, -0.35f, -1f), 1700f,
            "Right hand while it holds: X 2.0, Y -3.0, Z 1.5 cm");

        BodyShot("body-spot-socket", game, socket, new Vector3(0f, 0.83f, 0.12f), new Vector3(-1f, -0.2f, -0.35f), 2400f,
            "Socket: Y -2.0, Z 2.5 cm");

        game.Config.HandsEnabled = false;
        game.Play(120);
        BodyShot("body-spot-hand-free", game, hand, new Vector3(-0.24f, 0.80f, 0.04f), new Vector3(0.45f, -0.35f, -1f), 1700f,
            "Right hand, free: X 2.0, Y -3.0, Z 1.5 cm");
    }

    private static void BodyShot(string name, FakeGame game, object part, Vector3 lookAt, Vector3 direction, float pixelsPerMetre, string caption, (Vector3 From, Vector3 To)? drag = null)
    {
        var size = new Vector2(640, 520);
        var screen = new Screen((int)size.X, (int)size.Y, fonts);

        var forward = Vector3.Normalize(direction);
        var right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        var up = Vector3.Cross(right, forward);
        Vector2 Project(Vector3 point)
        {
            var from = point - lookAt;
            return size * 0.5f + new Vector2(Vector3.Dot(from, right), -Vector3.Dot(from, up)) * pixelsPerMetre;
        }

        ((System.Collections.IList)typeof(Overlay).GetField("spotParts", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(game.Plugin.Overlay)!).Clear();

        game.Camera = point => Project(point);
        for (var frame = 0; frame < (drag == null ? 2 : 6); frame++)
        {
            if (drag is { } d)
            {
                if (frame == 0)
                    screen.MoveMouse(Project(d.From));
                else if (frame == 2)
                    screen.Press(Project(d.From));
                else if (frame == 4)
                    screen.MoveMouse(Project(d.To));
            }

            screen.Frame(() =>
            {
                game.Stepped();
                var list = ImGui.GetBackgroundDrawList();
                foreach (var body in game.Bodies)
                {
                    if (!body.Member.Present)
                        continue;

                    for (var p = 0; p < body.Character.Partials.Length; p++)
                    {
                        var bones = body.Character.Partials[p].Bones;
                        foreach (var bone in bones)
                        {
                            if (bone.Parent < 0)
                                continue;

                            var from = Project(body.Character.WorldNow(bones[bone.Parent].Name, p));
                            var to = Project(body.Character.WorldNow(bone.Name, p));
                            list.AddLine(from, to, 0xFFB8B0A8, 2f);
                            list.AddCircleFilled(to, 2.5f, 0xFFD8D0C8);
                        }
                    }
                }

                game.Plugin.Overlay.ShowSpotOf(part);
                game.Plugin.Overlay.Draw();
                list.AddText(new Vector2(14, 12), 0xFFFFFFFF, caption);
            });
        }

        game.Camera = null;
        var file = Path.Combine(output, name + ".png");
        screen.Save(file);
        Console.WriteLine(file);
    }

    private static void WaitFor(Func<bool> until, int milliseconds = 4000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(milliseconds);
        while (!until() && DateTime.UtcNow < deadline)
            System.Threading.Thread.Sleep(10);

        if (until())
            return;

        waitedInVain++;
        Console.WriteLine("  (waited in vain for the pairing to get there)");
    }

    private static void SetPage(SettingsWindow settings, SettingsWindow.Page page, string character)
    {
        typeof(SettingsWindow).GetField("page", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(settings, page);
    }

    /// <summary> The main window on a tab, with another character picked at the top. </summary>
    private static MainWindow Editing(Plugin plugin, string character, MainWindow.Tab tab = MainWindow.Tab.Body)
    {
        var main = new MainWindow(plugin);
        main.Show(tab);
        typeof(MainWindow).GetProperty("editing", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(main, character);
        return main;
    }

    /// <summary> The guide, step by step, beside the windows it points into: the real windows and the real outlines, on a scene where the user is paired with somebody nearby. </summary>
    private static int Guide()
    {
        var passed = 0;
        var failed = 0;
        void Check(string name, bool ok)
        {
            if (ok)
            {
                passed++;
                return;
            }

            failed++;
            Console.WriteLine($"FAIL  guide: {name}");
        }

        var game = Populated();
        var config = game.Config;
        config.PairingEnabled = true;
        var theirs = CharacterSetup.CreateDefault("Mira Sol");
        theirs.Sanitize();
        game.Player("Mira Sol", 12, 42, "Phoenix");
        game.Paired("Mira Sol", 42, "Phoenix", theirs);
        game.PairingTick(700);

        var main = new MainWindow(game.Plugin);
        var settings = new SettingsWindow(game.Plugin);
        var guide = new GuideWindow(game.Plugin, main.Show, page => SetPage(settings, page, "Brio Two"));
        guide.Start();

        // What each picture of a step lit up: how many of its outlines were on screen, and every name noted while it was drawn.
        var lit = new int[guide.StepCount];
        var seen = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        void Shot(GuideWindow which, int index, Action shoot)
        {
            ClearGuideMarks();
            shoot();
            lit[index] = Math.Max(lit[index], which.MarksShown);
            seen.UnionWith(GuideMarkNames());
        }

        var mainAt = (main as Window, new Vector2(20, 20), (Vector2?)new Vector2(470, 700));
        var settingsLeft = (settings as Window, new Vector2(20, 20), (Vector2?)new Vector2(800, 640));
        var gate = guide.GateStep;
        var all = guide.StepCount;
        var menuStep = Enumerable.Range(0, all).First(i => guide.StepTitle(i) == "The intimate menu");
        var syncStep = Enumerable.Range(0, all).FirstOrDefault(i => guide.StepTitle(i) == "Sync and Adjust", -1);
        var animStep = Enumerable.Range(0, all).FirstOrDefault(i => guide.StepTitle(i) == "Animations", -1);
        var farStep = Enumerable.Range(0, all).FirstOrDefault(i => guide.StepTitle(i) == "How you pair", -1);
        for (var i = 0; i < all; i++)
        {
            guide.Show(i);
            var index = i;
            if (i == gate || i == farStep)
            {
                Shot(guide, i, () => ShootTogether($"guide-{index + 1}", new Vector2(1300, 700), settingsLeft, (guide, new Vector2(840, 150), null)));
            }
            else if (i == menuStep)
            {
                // The menu as it shows during a round, beside the Intimate tab: Climax, Into (the body has both) and End.
                var view = Moment(_ => { });
                view.ShowSockets = true;
                (view.SocketNames[0], view.SocketNames[1]) = ("Vagina", "Anus");
                (view.SocketIn, view.MayPickSocket, view.SocketReach[0], view.SocketReach[1]) = (0, true, true, true);
                var menu = new IntimateWindow(view, () => true) { WindowName = "Entwine intimate###guide-menu" };
                System.Threading.Thread.Sleep(260);
                Shot(guide, i, () => Compose($"guide-{index + 1}", new Vector2(1330, 740), 1f, null,
                    new Placed(main, new Vector2(20, 20), new Vector2(470, 700), Palette.Entwine),
                    new Placed(menu, new Vector2(510, 20), Look: Palette.Intimate),
                    new Placed(guide, new Vector2(880, 150), Look: Palette.Entwine)));
            }
            else if (i == syncStep)
            {
                // Sync and Line up show on a card while one of the two plays a looping emote.
                var mira = game.Plugin.Deformer.Find("Mira Sol")!;
                mira.Looping = true;
                Shot(guide, i, () => ShootTogether($"guide-{index + 1}", new Vector2(960, 740), mainAt, (guide, new Vector2(510, 150), null)));
                mira.Looping = false;
            }
            else if (i == animStep)
            {
                // The tab with animations in it: this game has no mods to look through.
                Shot(guide, i, () => ShootTogether($"guide-{index + 1}", new Vector2(960, 740), (Settle(AnimTab(new ManyAnims().Stage()), AnimSize), new Vector2(20, 20), new Vector2(470, 700)), (guide, new Vector2(510, 150), null)));
            }
            else
            {
                Shot(guide, i, () => ShootTogether($"guide-{index + 1}", new Vector2(960, 740), mainAt, (guide, new Vector2(510, 150), null)));
            }
        }

        // Companions with one made: its details, with Edit body.
        var companionStep = Enumerable.Range(0, all).FirstOrDefault(i => guide.StepTitle(i) == "Companions", -1);
        var made = CompanionGame(("Lina Faye", Following));
        var madeMain = CompanionsTab(made);
        var madeGuide = new GuideWindow(made.Plugin, madeMain.Show, _ => { });
        madeGuide.Start();
        madeGuide.Show(companionStep);
        Shot(madeGuide, companionStep, () => ShootTogether($"guide-{companionStep + 1}-one-made", new Vector2(960, 740), (madeMain, new Vector2(20, 20), new Vector2(470, 700)), (madeGuide, new Vector2(510, 150), null)));

        // A new player, not paired yet: Overview has the card to pair from.
        var fresh = new FakeGame();
        fresh.LogIn("Aria Vale");
        var freshMain = new MainWindow(fresh.Plugin);
        var freshSettings = new SettingsWindow(fresh.Plugin);
        var freshGuide = new GuideWindow(fresh.Plugin, freshMain.Show, page => SetPage(freshSettings, page, "Brio Two"));
        freshGuide.Start();
        var pairStep = Enumerable.Range(0, freshGuide.StepCount).FirstOrDefault(i => freshGuide.StepTitle(i) == "Pair with a friend", -1);
        freshGuide.Show(pairStep);
        Shot(freshGuide, pairStep, () => ShootTogether($"guide-{pairStep + 1}-fresh", new Vector2(960, 740), (freshMain, new Vector2(20, 20), new Vector2(470, 700)), (freshGuide, new Vector2(510, 150), null)));
        var freshPair = OverviewCard(fresh);
        Check($"for a new player the pairing step points at the Pair with a friend card on Overview ({freshGuide.MarksShown} of its outlines on screen; the card {(freshPair ? "drawn" : "not drawn")})", freshPair && freshGuide.MarksShown > 0);

        var missing = Enumerable.Range(0, all).Where(i => guide.StepMarks(i).Count > 0 && lit[i] == 0).Select(i => $"{i + 1}. {guide.StepTitle(i)}").ToArray();
        Check($"every step that points at something has its outline on screen in its picture ({(missing.Length == 0 ? "all" : "not: " + string.Join(", ", missing))})", missing.Length == 0);
        var never = Enumerable.Range(0, all).SelectMany(i => guide.StepMarks(i)).Distinct().Where(mark => !seen.Contains(mark)).ToArray();
        Check($"every outline the guide names is drawn by a real control somewhere ({(never.Length == 0 ? "all" : "never drawn: " + string.Join(", ", never))})", never.Length == 0);

        string[] core = ["Welcome to Entwine", "Switch it on", "Pair with a friend", "Hold hands and hug"];
        string[] more = ["Pet and hold", "A hold that stays", "Hands and feet on things", "Sync and Adjust", "How you pair", "Companions", "Animations", "A floating friend", "Make it yours"];
        string[] adult = ["Adult content", "What do you do?", "The intimate menu", "Voices"];
        string Titles(int from, int to) => string.Join(", ", Enumerable.Range(from, Math.Max(0, to - from)).Select(i => guide.StepTitle(i)));
        Check($"the path everyone takes is four steps: welcome, switch on, pair from Overview, hold hands and hug ({Titles(0, guide.CoreEnd + 1)})",
            guide.CoreEnd == core.Length - 1 && Enumerable.Range(0, core.Length).All(i => guide.StepTitle(i) == core[i]));
        Check($"then More: petting, placing a hand, hands and feet on things, Sync and Adjust, companions, animations, the floating friend and Body ({Titles(guide.MoreStep, gate)})",
            guide.MoreStep == core.Length && gate - guide.MoreStep == more.Length && Enumerable.Range(0, more.Length).All(i => guide.StepTitle(guide.MoreStep + i) == more[i]));
        Check($"with adult content on, three steps for adults close it: the switch, What I do on Body, the intimate menu ({Titles(gate, all)})",
            all - gate == adult.Length && Enumerable.Range(0, adult.Length).All(i => guide.StepTitle(gate + i) == adult[i]));

        Check("the welcome says how long it takes: about five minutes", guide.StepText(0).Contains("About five minutes", StringComparison.Ordinal));
        Check("the pairing step pairs on Overview with the button there, after a click on the friend, not from Settings", guide.StepText(2).StartsWith("Click your friend in the game. Overview then has a button to ask them to pair.", StringComparison.Ordinal) && !guide.StepText(2).Contains("Settings", StringComparison.Ordinal));
        Check("holding hands says you both show up on Overview by yourselves once paired and close",
            guide.StepText(3).Contains("Once paired, stand close: you both show up on Overview by yourselves.", StringComparison.Ordinal));
        Check("the step on companions says how to edit one, on both tabs", guide.StepText(companionStep).Contains("The figure with a pen beside it, here and on Overview", StringComparison.Ordinal));
        Check("the step on holding hands says where the kiss is switched on", guide.StepText(3).Contains("With Kiss on you kiss", StringComparison.Ordinal) && guide.StepText(3).Contains("The switches for all three are here", StringComparison.Ordinal));
        var yours = Enumerable.Range(0, all).First(i => guide.StepTitle(i) == "Make it yours");
        Check("the step on making it yours says a tab that is off is a page of the settings, and names the search",
            guide.StepText(yours).Contains("one you switch off is a page of the settings", StringComparison.Ordinal) && guide.StepNote(yours).Contains("magnifier at the top of the main window", StringComparison.Ordinal));
        Check("the step on the menu names Stay and points at it", guide.StepText(menuStep).Contains("Stay keeps you in place", StringComparison.Ordinal) && guide.StepMarks(menuStep).Contains("menu-stay"));
        Check("the step on the menu names Climax, Pull out, the row of places and the cross", new[] { "Climax", "Pull out", "who is where", "The cross ends the round" }.All(word => guide.StepText(menuStep).Contains(word, StringComparison.Ordinal)));
        Check("the step on what you do names the four choices of What I do", new[] { "Just touch", "Giver", "Receiver", "Both" }.All(word => guide.StepText(gate + 1).Contains(word, StringComparison.Ordinal)));
        var joke = Enumerable.Range(0, all).Where(i => (guide.StepText(i) + " " + guide.StepNote(i)).Contains("tell anyone", StringComparison.OrdinalIgnoreCase)).ToArray();
        Check("no step jokes about the switch for adults", joke.Length == 0);

        string[] adultWords = ["penis", "vagina", "anus", "intimate", "climax", "nsfw", "adult", "crotch", "sex"];
        var early = Enumerable.Range(0, gate).Where(i => adultWords.Any(word => (guide.StepTitle(i) + " " + guide.StepText(i) + " " + guide.StepNote(i)).Contains(word, StringComparison.OrdinalIgnoreCase))).ToArray();
        Check($"no step of the path everyone takes or of More says anything adult ({(early.Length == 0 ? "none" : string.Join(", ", early.Select(i => i + 1)))})", early.Length == 0);
        Check("the step with the switch says where it is", guide.StepText(gate).Contains("Settings, General", StringComparison.Ordinal));

        // The buttons: Skip beside Show me, More beside Done at the end of the path everyone takes.
        guide.Show(guide.CoreEnd);
        ShootTogether("guide-core-end", new Vector2(960, 740), mainAt, (guide, new Vector2(510, 150), null));
        Check($"at the end of the path everyone takes, More sits beside Done ({guide.FooterShown})", guide.FooterShown.EndsWith("More, Done", StringComparison.Ordinal));
        guide.Show(guide.MoreStep);
        ShootTogether("guide-skip-and-show-me", new Vector2(480, 460), (guide, new Vector2(20, 20), null));
        Check($"when what a step is about is not on screen, Skip stays beside Show me ({guide.FooterShown})", guide.FooterShown == "Show me, Skip, Next");
        guide.Show(guide.MoreStep);
        ShootTogether("guide-skip", new Vector2(960, 740), mainAt, (guide, new Vector2(510, 150), null));
        Check($"with it on screen, Skip and Next ({guide.FooterShown})", guide.FooterShown == "Skip, Next");

        guide.Show(gate + 2);
        config.AdultContent = false;
        ShootTogether("guide-gate-off", new Vector2(1300, 700), settingsLeft, (guide, new Vector2(840, 150), null));
        Check($"a guide that was on a step for adults when the switch went off is back at the switch (step {guide.StepShown + 1})", guide.StepShown == gate);
        Check($"...which stays while it is on show, and says how to go on ({guide.StepCount} steps): \"{guide.StepText(gate)}\"",
            guide.StepCount == gate + 1 && guide.StepText(gate).Contains("Switch it on to go on", StringComparison.Ordinal));
        guide.Show(all - 1);
        Check("with it off, no step past the switch can be reached", guide.StepShown == gate);
        guide.Show(gate - 1);
        Check($"with adult content off, the guide ends after More once the switch is left ({guide.StepCount} steps)", guide.StepCount == gate);
        ShootTogether("guide-end-without-adult", new Vector2(960, 740), mainAt, (guide, new Vector2(510, 150), null));
        Check($"...and its last step says Done ({guide.FooterShown})", guide.FooterShown.EndsWith("Done", StringComparison.Ordinal) && !guide.FooterShown.Contains("Next", StringComparison.Ordinal));
        config.AdultContent = true;

        freshGuide.Show(0);
        ShootTogether("guide-1-alone", new Vector2(480, 420), (freshGuide, new Vector2(20, 20), null));

        var pet = Array.FindIndex(Enumerable.Range(0, freshGuide.StepCount).ToArray(), i => freshGuide.StepTitle(i) == "Pet and hold");
        Check($"the guide has a step on petting, with the key it uses and no switch that is gone (\"{(pet >= 0 ? freshGuide.StepText(pet) : string.Empty)}\")",
            pet >= 0 && freshGuide.StepText(pet).StartsWith("Hold Alt and click someone to pet them. Keep the button down to hold, drag to move your hand.", StringComparison.Ordinal)
            && freshGuide.StepText(pet).Contains("Keep mouse on, on the Touch tab, does it without a key.", StringComparison.Ordinal) && !freshGuide.StepText(pet).Contains("Switch on", StringComparison.Ordinal) && !freshGuide.StepText(pet).Contains("fist", StringComparison.Ordinal));
        fresh.Config.ActKey = 0;
        fresh.Config.ActBothKey = 0;
        Check("without keys, the step on petting points at Keep mouse on", pet >= 0 && freshGuide.StepText(pet).StartsWith("Press Keep mouse on, on the Touch tab, and click someone", StringComparison.Ordinal));
        fresh.Config.ActBothKey = 2;
        Check("with only the both-hands key, the step on petting names that key", pet >= 0 && freshGuide.StepText(pet).StartsWith("Hold Ctrl and click someone", StringComparison.Ordinal) && !freshGuide.StepText(pet).Contains("uses both hands", StringComparison.Ordinal));

        var place = Array.FindIndex(Enumerable.Range(0, freshGuide.StepCount).ToArray(), i => freshGuide.StepText(i).Contains("Holds stay", StringComparison.Ordinal));
        Check($"the step on a hold that stays names its switch by its words, Holds stay, and says a foot stays too (\"{(place >= 0 ? freshGuide.StepText(place) : string.Empty)}\")",
            place >= 0 && freshGuide.StepText(place).StartsWith("Switch on Holds stay on the Touch tab", StringComparison.Ordinal) && freshGuide.StepText(place).Contains("your foot", StringComparison.Ordinal)
            && !freshGuide.StepText(place).Contains("pointing-hand", StringComparison.Ordinal));

        GuideMarks.Active = false;
        Console.WriteLine($"the guide, every step: {passed} passed, {failed} failed");
        return failed;
    }

    /// <summary> Whether the Overview tab of this game draws the card to pair from. </summary>
    private static bool OverviewCard(FakeGame game)
    {
        var seen = new MainWindow.OverviewSeen();
        MainWindow.OverviewSeenNow = seen;
        var main = new MainWindow(game.Plugin);
        main.Show(MainWindow.Tab.Overview);
        Shoot("guide-fresh-overview", main, new Vector2(470, 700));
        MainWindow.OverviewSeenNow = null;
        return seen.PairCard;
    }

    private static System.Collections.IDictionary GuideMarkTable()
        => (System.Collections.IDictionary)typeof(GuideMarks).GetField("Marks", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;

    /// <summary> Forgets every place noted so far, so a picture shows only what it drew itself; the guide stays open. </summary>
    private static void ClearGuideMarks() => GuideMarkTable().Clear();

    /// <summary> The names noted since the marks were last forgotten. </summary>
    private static string[] GuideMarkNames() => GuideMarkTable().Keys.Cast<string>().ToArray();

    /// <summary> The Toys page, as if Intiface Central were running with two toys, and the settings without adult content. </summary>
    private static void Toys()
    {
        var game = Populated();
        game.Config.ToysEnabled = true;
        var toys = game.Plugin.Toys;
        toys.Link.Pretend(Entwine.Toys.ToyState.Connected,
        [
            new Entwine.Toys.ToyDevice(0, "Lovense Lush", [0], ["Vibrate"]),
            new Entwine.Toys.ToyDevice(1, "We-Vibe Sync", [0, 1], ["Vibrate", "Vibrate"]),
        ]);
        toys.SettingFor("We-Vibe Sync").Source = Entwine.Toys.ToySource.Touched;

        var settings = new SettingsWindow(game.Plugin);
        SetPage(settings, SettingsWindow.Page.Toys, "Brio Two");
        Shoot("settings-toys", settings, new Vector2(800, 1100));

        game.Config.AdultContent = false;
        SetPage(settings, SettingsWindow.Page.General, "Brio Two");
        Shoot("settings-general-everyday", settings, new Vector2(800, 640));
    }

    /// <summary> Two characters face to face in a hug: the scene, the Touch card with hugs on, and the two bodies from the side. </summary>
    private static void Hug()
    {
        var game = new FakeGame();
        game.LogIn("Aria Vale");
        game.Config.Enabled = true;
        game.Config.HandsEnabled = true;
        var mine = game.Config.SetupFor("Aria Vale");
        mine.Hugs = true;
        game.Add("Aria Vale", FakeCharacter.WithPlug(Vector3.Zero, 0f), SetupSource.Mine);

        var theirs = CharacterSetup.CreateDefault("Mira Sol");
        theirs.Hugs = true;
        theirs.Sanitize();
        var pair = game.Add("Mira Sol", FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f), SetupSource.Pair, theirs);
        game.Received(pair, 12, theirs);
        game.Play(240);

        var main = new MainWindow(game.Plugin);
        Shoot("main-hug-scene", main, new Vector2(470, 440));
        main.Show(MainWindow.Tab.Touch);
        Shoot("main-hug-mine", main, new Vector2(470, 980));

        BodyShot("body-hug-side", game, new object(), new Vector3(0f, 1.1f, 0.2f), new Vector3(-1f, -0.1f, 0f), 520f, "Aria and Mira in a hug, from the side");
        BodyShot("body-hug-above", game, new object(), new Vector3(0f, 1.1f, 0.2f), new Vector3(0.05f, -1f, 0.1f), 700f, "The same from above");
        BodyShot("body-hug-heads", game, new object(), new Vector3(0f, 1.42f, 0.2f), new Vector3(0f, -0.15f, 1f), 1400f,
            "The two heads in the hug, seen from behind Aria: the faces pass beside each other");
    }

    /// <summary> Holding hands with somebody sitting down: Aria stands, Mira sits on the edge of a seat in front of her. </summary>
    private static void HoldSeated()
    {
        foreach (var (name, seated, at, yaw) in new[]
                 {
                     ("seated", true, new Vector3(0f, 0f, 0.35f), 180f),
                     ("standing", false, new Vector3(-0.60f, 0f, 0f), 0f),
                 })
        {
            var game = new FakeGame();
            game.LogIn("Aria Vale");
            game.Config.Enabled = true;
            game.Config.HandsEnabled = true;
            var mine = game.Config.SetupFor("Aria Vale");
            mine.Hands!.First(h => h.Name == "Right hand").GrabDistance = 0.6f;
            mine.Hands!.First(h => h.Name == "Left hand").Enabled = false;
            game.Add("Aria Vale", FakeCharacter.WithSockets(Vector3.Zero, 0f, 0.95f), SetupSource.Mine);

            var theirs = CharacterSetup.CreateDefault("Mira Sol");
            theirs.Hands!.First(h => h.Name == "Right hand").Enabled = false;
            theirs.Sanitize();
            var body = seated ? FakeCharacter.Seated(at, yaw) : FakeCharacter.WithSockets(at, yaw);
            var pair = game.Add("Mira Sol", body, SetupSource.Pair, theirs);
            game.Received(pair, 12, theirs);
            game.Play(180);

            var a = game.Bodies[0].Character;
            var b = game.Bodies[1].Character;
            var middle = (a.WorldNow("j_te_r") + a.WorldNow("j_naka_a_r") + b.WorldNow("j_te_l") + b.WorldNow("j_naka_a_l")) * 0.25f;
            var who = seated ? "Aria standing holds seated Mira's left hand" : "Aria and Mira standing side by side";
            HoldShot($"body-hold-{name}-side", game, middle, seated ? new Vector3(1f, -0.15f, 0.1f) : new Vector3(0.1f, -0.15f, 1f), 2600f, $"{who}, from the side");
            HoldShot($"body-hold-{name}-above", game, middle, new Vector3(0.05f, -1f, 0.1f), 2600f, $"{who}, from above");
            HoldShot($"body-hold-{name}-whole", game, middle + new Vector3(0f, 0.25f, 0f), seated ? new Vector3(1f, -0.1f, 0.05f) : new Vector3(0.05f, -0.1f, 1f), 420f, $"{who}");
        }
    }

    /// <summary> The bodies as stick figures, with the two held hands drawn out. </summary>
    private static void HoldShot(string name, FakeGame game, Vector3 lookAt, Vector3 direction, float pixelsPerMetre, string caption)
    {
        var size = new Vector2(640, 520);
        var screen = new Screen((int)size.X, (int)size.Y, fonts);
        var forward = Vector3.Normalize(direction);
        var right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        var up = Vector3.Cross(right, forward);
        Vector2 Project(Vector3 point)
        {
            var from = point - lookAt;
            return size * 0.5f + new Vector2(Vector3.Dot(from, right), -Vector3.Dot(from, up)) * pixelsPerMetre;
        }

        static bool InHand(string bone, string side)
            => bone.EndsWith($"_{side}") && (bone.StartsWith("j_te") || bone.StartsWith("j_naka") || bone.StartsWith("iv_naka") || bone.StartsWith("j_hito")
                                              || bone.StartsWith("iv_hito") || bone.StartsWith("j_kusu") || bone.StartsWith("j_ko") || bone.StartsWith("j_oya"));

        screen.Frame(() =>
        {
            var list = ImGui.GetBackgroundDrawList();
            for (var i = 0; i < game.Bodies.Count; i++)
            {
                var character = game.Bodies[i].Character;
                var side = i == 0 ? "r" : "l";
                var colour = i == 0 ? 0xFF5050E8u : 0xFFE89040u;
                var index = i == 0 ? 0xFF2020A0u : 0xFFA05010u;

                var palm = new[] { character.WorldNow($"j_te_{side}"), character.WorldNow($"j_hito_a_{side}"), character.WorldNow($"j_ko_a_{side}") };
                list.AddTriangleFilled(Project(palm[0]), Project(palm[1]), Project(palm[2]), (colour & 0x00FFFFFFu) | 0x60000000u);

                for (var p = 0; p < character.Partials.Length; p++)
                {
                    var bones = character.Partials[p].Bones;
                    foreach (var bone in bones)
                    {
                        if (bone.Parent < 0)
                            continue;

                        var from = Project(character.WorldNow(bones[bone.Parent].Name, p));
                        var to = Project(character.WorldNow(bone.Name, p));
                        if (InHand(bone.Name, side))
                        {
                            list.AddLine(from, to, bone.Name.Contains("hito") ? index : colour, 3f);
                            list.AddCircleFilled(to, 3f, bone.Name.Contains("hito") ? index : colour);
                        }
                        else
                        {
                            list.AddLine(from, to, 0xFF8A847E, 1.5f);
                        }
                    }
                }
            }

            list.AddText(new Vector2(14, 12), 0xFFFFFFFF, caption);
            list.AddText(new Vector2(14, 30), 0xFFB0B0B0, "red: Aria's right hand, blue: Mira's left; darker: the index fingers; filled: the palms");
        });

        var file = Path.Combine(output, name + ".png");
        screen.Save(file);
        Console.WriteLine(file);
    }

    /// <summary> A busy scene: both have hugs on, the pair offers six places, the user's hands reach out and are put on her waist and hip. </summary>
    private static void HugPlace()
    {
        var game = new FakeGame();
        game.LogIn("Aria Vale");
        game.Config.Enabled = true;
        game.Config.HandsEnabled = true;
        var mine = game.Config.SetupFor("Aria Vale");
        mine.Hugs = true;
        foreach (var hand in mine.Hands!)
        {
            hand.Touch = true;
            hand.TouchDistance = 0.2f;
        }

        var right = mine.Hands!.First(h => h.Name == "Right hand");
        var left = mine.Hands!.First(h => h.Name == "Left hand");
        right.GrabDistance = 0.6f;
        left.GrabDistance = 0.2f;
        (left.PinTo, left.PinSpot) = ("Mira Sol", "Right side of the waist");
        (right.PinTo, right.PinSpot) = ("Mira Sol", "Left hip");
        game.Add("Aria Vale", FakeCharacter.WithPlug(Vector3.Zero, 0f), SetupSource.Mine);

        var theirs = CharacterSetup.CreateDefault("Mira Sol");
        theirs.Hugs = true;
        foreach (var id in new[] { PartTemplates.Thighs, PartTemplates.Cheeks, PartTemplates.Head, PartTemplates.Shoulders, PartTemplates.Waist, PartTemplates.Hips })
            PartTemplates.Set(theirs, id, true);
        theirs.Sanitize();
        var pair = game.Add("Mira Sol", FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f), SetupSource.Pair, theirs);
        game.Received(pair, 12, theirs);
        game.Play(240);

        var main = new MainWindow(game.Plugin);
        main.Show(MainWindow.Tab.Touch);
        Shoot("main-hug-place-done", main, new Vector2(470, 660));
        ShowTouch(main, Topic.TouchHold);
        Shoot("main-touch-row-adjust", main, new Vector2(470, 660));
    }

    /// <summary> The scene of the Touch card's own pictures: the user facing a pair with long names, who offers six places, and standing close. </summary>
    private static FakeGame PlacedScene(bool hugs, Action<CharacterSetup>? mine = null, Action<CharacterSetup>? juno = null, bool lina = false, bool junoHere = true, int frames = 240)
    {
        var game = new FakeGame();
        game.LogIn("Aria Vale");
        game.Config.Enabled = true;
        game.Config.HandsEnabled = true;
        game.Config.AdultContent = false;
        var setup = game.Config.SetupFor("Aria Vale");
        setup.Hugs = hugs;
        foreach (var hand in setup.Hands!)
            hand.Touch = false;
        mine?.Invoke(setup);
        game.Add("Aria Vale", FakeCharacter.WithPlug(Vector3.Zero, 0f), SetupSource.Mine);

        var theirs = CharacterSetup.CreateDefault(Juno);
        theirs.Hugs = hugs;
        foreach (var id in new[] { PartTemplates.Thighs, PartTemplates.Cheeks, PartTemplates.Head, PartTemplates.Shoulders, PartTemplates.Waist, PartTemplates.Hips })
            PartTemplates.Set(theirs, id, true);
        juno?.Invoke(theirs);
        theirs.Sanitize();
        var pair = game.Add(Juno, junoHere ? FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f, 0.94f) : null, SetupSource.Pair, theirs);
        game.Received(pair, 12, theirs);

        if (lina)
        {
            var linaSetup = CharacterSetup.CreateDefault(Lina);
            foreach (var template in PartTemplates.Spots)
                PartTemplates.Set(linaSetup, template.Id, false);
            linaSetup.Sanitize();
            var body = game.Add(Lina, FakeCharacter.WithSockets(new Vector3(0.75f, 0f, 0.55f), 235f), SetupSource.Pair, linaSetup);
            game.Received(body, 14, linaSetup);
        }

        game.Play(frames);
        return game;
    }

    private const string Juno = "Juno Westlake", Lina = "Lina Faye";

    /// <summary> The Touch card's placed row and the list under it, at the narrowest main window and with long names. </summary>
    private static void PlacedCard()
    {
        var narrow = new Vector2(430, 1000);
        var wide = new Vector2(470, 1000);

        var one = PlacedScene(hugs: false, mine: m => (m.Hands![0].PinTo, m.Hands[0].PinSpot) = (Juno, "Left shoulder"));
        var main = new MainWindow(one.Plugin);
        main.Show(MainWindow.Tab.Touch);
        Shoot("touch-430-one-placed", main, narrow);
        Shoot("touch-470-one-placed", main, wide);
        hoverNext = new Vector2(250, 283);
        Shoot("touch-430-one-placed-hover", main, narrow);

        var both = PlacedScene(hugs: true, mine: m =>
        {
            (m.Hands![0].PinTo, m.Hands[0].PinSpot) = (Juno, "Left shoulder");
            (m.Hands[1].PinTo, m.Hands[1].PinSpot) = (Juno, "Right shoulder");
        });
        main = new MainWindow(both.Plugin);
        main.Show(MainWindow.Tab.Touch);
        Shoot("touch-430-both-placed-hug", main, narrow);
        Shoot("touch-470-both-placed-hug", main, wide);
        hoverNext = new Vector2(265, 295);
        Shoot("touch-430-both-placed-hover", main, narrow);
        main.Show(MainWindow.Tab.Overview);
        Shoot("scene-430-both-placed-hug", main, new Vector2(430, 520));

        var waiting = PlacedScene(hugs: false, mine: m =>
        {
            (m.Hands![0].PinTo, m.Hands[0].PinSpot) = (Juno, "Left side of the waist");
            (m.Hands[1].PinTo, m.Hands[1].PinSpot) = (Juno, "Right shoulder");
            m.Hands[1].Enabled = false;
        }, juno: t => PartTemplates.Set(t, PartTemplates.Waist, false));
        main = new MainWindow(waiting.Plugin);
        main.Show(MainWindow.Tab.Touch);
        Shoot("touch-430-waiting-done", main, narrow);

        var linking = PlacedScene(hugs: false, mine: m => (m.Hands![0].PinTo, m.Hands[0].PinSpot) = (Juno, "Left shoulder"));
        linking.Bodies[0].Member.Runtime.IsLocal = true;
        linking.Bodies[1].Member.Runtime.Kin = Kin.Other;
        linking.Config.LinkWith = LinkWith.PairsOnly;
        var engine = (LinkEngine)typeof(Deformer).GetField("engine", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(linking.Deformer)!;
        engine.LinkWith = LinkWith.PairsOnly;
        linking.Play(120);
        main = new MainWindow(linking.Plugin);
        main.Show(MainWindow.Tab.Touch);
        Shoot("touch-430-waiting-not-linking", main, narrow);
        engine.LinkWith = LinkWith.Everyone;

        var taken = PlacedScene(hugs: false, mine: m => (m.Hands![0].PinTo, m.Hands[0].PinSpot) = (Juno, "Left shoulder"), lina: true, frames: 1);
        var linaSetup = taken.Bodies.First(b => b.Name == Lina).Member.Runtime.Setup;
        (linaSetup.Hands![1].PinTo, linaSetup.Hands[1].PinSpot) = (Juno, "Left shoulder");
        taken.Bodies.First(b => b.Name == Lina).Character.Place(new Vector3(0.30f, 0f, 0.62f), 215f, 1f);
        taken.Bodies.First(b => b.Name == "Aria Vale").Character.Place(new Vector3(-0.15f, 0f, -0.25f), 0f, 1f);
        taken.Play(240);
        main = new MainWindow(taken.Plugin);
        main.Show(MainWindow.Tab.Touch);
        Shoot("touch-430-waiting-taken", main, narrow);

        var away = PlacedScene(hugs: false, mine: m => (m.Hands![0].PinTo, m.Hands[0].PinSpot) = (Juno, "Left shoulder"), junoHere: false);
        main = new MainWindow(away.Plugin);
        main.Show(MainWindow.Tab.Touch);
        Shoot("touch-430-waiting-away", main, narrow);
    }

    /// <summary> The Other characters page: for a player who sends their own setup there is nothing to edit until the user sets it aside. </summary>
    private static void OthersPage()
    {
        var game = PlacedScene(hugs: true, lina: true);
        game.Config.DebugSetups = true;
        var lina = Editing(game.Plugin, Lina);
        Shoot("main-others-theirs", lina, new Vector2(470, 520));

        game.Config.SetPrefersOwn(Lina, true);
        game.Assign();
        Shoot("main-others-set-aside", lina, new Vector2(470, 1120));

        lina.Show(MainWindow.Tab.Touch);
        ShowTouch(lina, Topic.TouchHugs);
        Shoot("main-others-set-aside-hug", lina, new Vector2(470, 660));
        game.Config.SetPrefersOwn(Lina, false);
        game.Assign();
    }

    private const string Long = "Wilhelmina Featherton";

    /// <summary> The user beside <see cref="Long"/>, a pair who offers six places, and any others given, who offer none; the user's hands reach out to nothing on their own. </summary>
    private static FakeGame LongScene(Action<CharacterSetup>? mine, bool hugs, Action<CharacterSetup>? hers = null, bool adult = false, params (string Name, Vector3 At, float Yaw)[] bare)
    {
        var game = new FakeGame();
        game.LogIn("Aria Vale");
        game.Config.Enabled = true;
        game.Config.HandsEnabled = true;
        game.Config.AdultContent = adult;
        var setup = game.Config.SetupFor("Aria Vale");
        setup.Hugs = hugs;
        foreach (var hand in setup.Hands!)
            hand.Touch = false;
        mine?.Invoke(setup);
        game.Add("Aria Vale", FakeCharacter.WithPlug(Vector3.Zero, 0f), SetupSource.Mine);

        var theirs = CharacterSetup.CreateDefault(Long);
        theirs.Hugs = hugs;
        foreach (var id in new[] { PartTemplates.Thighs, PartTemplates.Cheeks, PartTemplates.Head, PartTemplates.Shoulders, PartTemplates.Waist, PartTemplates.Hips })
            PartTemplates.Set(theirs, id, true);
        hers?.Invoke(theirs);
        theirs.Sanitize();
        var pair = game.Add(Long, FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f), SetupSource.Pair, theirs);
        game.Received(pair, 12, theirs);

        var index = 14;
        foreach (var (name, at, yaw) in bare)
        {
            var none = CharacterSetup.CreateDefault(name);
            foreach (var template in PartTemplates.Spots)
                PartTemplates.Set(none, template.Id, false);
            none.Sanitize();
            var body = game.Add(name, FakeCharacter.WithSockets(at, yaw), SetupSource.Pair, none);
            game.Received(body, index++, none);
        }

        game.Play(240);
        return game;
    }

    /// <summary> The same window at the narrowest main window, and with text half as large again. </summary>
    private static void Narrow(string name, Window window, float height = 1000f)
    {
        Shoot($"{name}-430", window, new Vector2(430, height));
        Shoot($"{name}-big", window, new Vector2(430, height) * 1.5f, 1.5f);
    }

    /// <summary> Long names everywhere they could be cut or hidden: one hand resting while the other waits. </summary>
    private static void LongNames()
    {
        var mixed = LongScene(m =>
        {
            (m.Hands![0].PinTo, m.Hands[0].PinSpot) = (Long, "Left shoulder");
            (m.Hands[1].PinTo, m.Hands[1].PinSpot) = (Long, "Right side of the waist");
        }, hugs: false, hers: t => PartTemplates.Set(t, PartTemplates.Waist, false));
        var main = new MainWindow(mixed.Plugin);
        main.Show(MainWindow.Tab.Touch);
        Narrow("long-mixed", main);
        hoverNext = new Vector2(260, 283);
        Shoot("long-mixed-hover-430", main, new Vector2(430, 1000));

        var both = LongScene(m =>
        {
            (m.Hands![0].PinTo, m.Hands[0].PinSpot) = (Long, "Left side of the waist");
            (m.Hands[1].PinTo, m.Hands[1].PinSpot) = (Long, "Right side of the waist");
        }, hugs: true);
        main = new MainWindow(both.Plugin);
        main.Show(MainWindow.Tab.Touch);
        Narrow("long-both", main);
        hoverNext = new Vector2(300, 325);
        Shoot("long-both-hover-430", main, new Vector2(430, 1000));

        var accept = LongScene(null, hugs: true);
        accept.Config.DebugSetups = true;
        accept.Assign();
        accept.Play(30);
        var settings = Editing(accept.Plugin, Long);
        accept.Assign();
        accept.Play(30);
        Shoot("long-accept-on-470", settings, new Vector2(470, 560));

        accept.Config.AdultContent = true;
        accept.Config.SetPrefersOwn(Long, true);
        accept.Assign();
        accept.Play(30);
        Shoot("long-others-adult-470", settings, new Vector2(470, 1300));
        Shoot("long-others-adult-big", settings, new Vector2(470, 1300) * 1.5f, 1.5f);
        settings.Show(MainWindow.Tab.Intimate);
        Shoot("long-others-adult-intimate-470", settings, new Vector2(470, 1300));
        accept.Config.SetPrefersOwn(Long, false);
        accept.Assign();
    }

    /// <summary> A hand resting on a pair's waist: the scene, the Touch card, and the two bodies seen from the front. </summary>
    private static void Touch()
    {
        var game = new FakeGame();
        game.LogIn("Aria Vale");
        game.Config.Enabled = true;
        game.Config.HandsEnabled = true;

        var mine = game.Config.SetupFor("Aria Vale");
        foreach (var hand in mine.Hands!)
            hand.Touch = true;
        PartTemplates.Set(mine, PartTemplates.Shoulders, true);
        PartTemplates.Set(mine, PartTemplates.Head, true);
        game.Add("Aria Vale", FakeCharacter.WithPlug(Vector3.Zero, 0f), SetupSource.Mine);

        var theirs = CharacterSetup.CreateDefault("Mira Sol");
        foreach (var hand in theirs.Hands!)
            hand.Enabled = false;
        PartTemplates.Set(theirs, PartTemplates.Waist, true);
        PartTemplates.Set(theirs, PartTemplates.Back, true);
        theirs.Sanitize();
        var pair = game.Add("Mira Sol", FakeCharacter.WithSockets(new Vector3(-0.50f, 0, 0), 0f), SetupSource.Pair, theirs);
        game.Received(pair, 12, theirs);
        game.Play(240);

        var main = new MainWindow(game.Plugin);
        Shoot("main-touch-scene", main, new Vector2(470, 520));
        main.Show(MainWindow.Tab.Touch);
        Shoot("main-touch-mine", main, new Vector2(470, 900));

        PartTemplates.SetOffered(mine, PartTemplates.Waist, true);
        Shoot("main-touch-acts", main, new Vector2(470, 1060));

        var touchParts = (PartsEditor)typeof(MainWindow).GetField("parts", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(main)!;
        typeof(PartsEditor).GetField("adjustingPlace", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(touchParts, PartTemplates.Shoulders);
        mine.Spots!.First(s => s.Name == "Right shoulder").Offset = new Vector3(0f, 0.01f, -0.015f);
        mine.Spots!.First(s => s.Name == "Left shoulder").Offset = new Vector3(0f, 0.01f, -0.015f);
        game.Play(10);
        Shoot("main-touch-adjust", main, new Vector2(470, 1060));
        BodyShot("body-spot-shoulder", game, mine.Spots!.First(s => s.Name == "Right shoulder"), new Vector3(-0.15f, 1.32f, 0f), new Vector3(-0.35f, -0.4f, -1f), 1500f,
            "Right shoulder: Y 1.0, Z -1.5 cm");
        typeof(PartsEditor).GetField("adjustingPlace", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(touchParts, null);

        BodyShot("body-touch-waist", game, new object(), new Vector3(-0.25f, 1.0f, 0f), new Vector3(0f, -0.15f, -1f), 520f,
            "Aria's right hand on Mira's waist, from the front");
        BodyShot("body-touch-waist-above", game, new object(), new Vector3(-0.25f, 1.0f, 0f), new Vector3(0.05f, -1f, -0.25f), 600f,
            "The same from above");

        mine.Hands![1].PinTo = "Mira Sol";
        mine.Hands![1].PinSpot = "Back, left side";
        game.Play(30);
        BodyShot("body-place-hands", game, new object(), new Vector3(-0.25f, 1.0f, 0f), new Vector3(0f, -0.15f, -1f), 520f,
            "A hand that stays: Aria's on Mira's back");
        Shoot("main-place-hands", main, new Vector2(470, 1020));
    }

    /// <summary> Entwine's toasts, drawn as Lightless draws its notifications: a pair request with its buttons, under it a pair made. </summary>
    private static void ToastShots()
    {
        var toasts = new ToastWindow();
        var request = toasts.Show(new Toast
        {
            Title = "Pair request",
            Message = "Lina Faye from Raiden wants to pair with you in Entwine.",
            Kind = ToastKind.Request,
            Duration = TimeSpan.FromMinutes(3),
            Actions =
            [
                new ToastAction { Label = "Accept", Icon = Dalamud.Interface.FontAwesomeIcon.Check, Primary = true, OnClick = () => { } },
                new ToastAction { Label = "Decline", Icon = Dalamud.Interface.FontAwesomeIcon.Times, OnClick = () => { } },
            ],
        });
        var paired = toasts.Show(new Toast { Title = "Paired", Message = "You and Juno Westlake are paired in Entwine.", Kind = ToastKind.Success, Duration = TimeSpan.FromSeconds(8) });
        var asked = toasts.Show(new Toast { Title = "Pair request sent", Message = "Asked Mira Sol to pair. You are paired the moment they accept.", Kind = ToastKind.Info, Duration = TimeSpan.FromSeconds(6) });

        foreach (var toast in new[] { request, paired, asked })
        {
            toast.Shown = 1f;
            toast.CreatedAt = DateTime.UtcNow - TimeSpan.FromTicks(toast.Duration.Ticks / 3);
        }

        ShootTogether("toasts", new Vector2(420, 360), (toasts, new Vector2(30, 20), null));

        var autoToasts = new ToastWindow();
        foreach (var asks in new[] { true, false })
        {
            var auto = autoToasts.Show(PairPrompts.ToAutoPair($"auto_pair_request_{asks}", "Juno Westlake", "Lightless", asks, () => { }, () => { }));
            auto.Shown = 1f;
            auto.CreatedAt = DateTime.UtcNow - TimeSpan.FromSeconds(20);
        }

        ShootTogether("toasts-auto", new Vector2(420, 330), (autoToasts, new Vector2(30, 20), null));

        var settings = new SettingsWindow(Populated().Plugin);
        SetPage(settings, SettingsWindow.Page.General, "Brio Two");
        typeof(SettingsWindow).GetField("showNotes", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(settings, true);
        Shoot("settings-notifications", settings, new Vector2(800, 900));
        Shoot("settings-notifications-narrow", settings, new Vector2(660, 900));
    }

    /// <summary> Several windows on one screen, each at its place, drawn in this order: the last one lies on top. </summary>
    private static void ShootTogether(string name, Vector2 screenSize, params (Window Window, Vector2 At, Vector2? Size)[] windows)
    {
        var screen = new Screen((int)screenSize.X, (int)screenSize.Y, fonts);
        Theme.PushIconFont = () =>
        {
            ImGui.PushFont(screen.IconFont);
            return FontPop.Instance;
        };

        void Frames(int count)
        {
            for (var frame = 0; frame < count; frame++)
            {
                screen.Frame(() =>
                {
                    foreach (var (window, at, size) in windows)
                    {
                        window.PreDraw();
                        ImGui.SetNextWindowPos(at);
                        if (size is { } fixedSize)
                            ImGui.SetNextWindowSize(fixedSize);
                        ImGui.Begin(window.WindowName, window.Flags | ImGuiWindowFlags.NoCollapse);
                        window.Draw();
                        ImGui.End();
                        window.PostDraw();
                    }
                });
            }
        }

        Frames(8);

        System.Threading.Thread.Sleep(260);
        Frames(2);

        var file = Path.Combine(output, name + ".png");
        screen.Save(file);
        Console.WriteLine(file);
    }

    /// <summary> ENTWINE_ZOOM=1.5 draws every picture that much larger, for pictures to show around. For looking, not for the checks. </summary>
    internal static readonly float Zoom = float.TryParse(Environment.GetEnvironmentVariable("ENTWINE_ZOOM"), System.Globalization.NumberStyles.Float,
        System.Globalization.CultureInfo.InvariantCulture, out var zoom) && zoom > 0f ? zoom : 1f;

    /// <summary> Draws a window for a few frames, so everything in it has settled, and saves the last one. </summary>
    private static void Shoot(string name, Window window, Vector2 size, float scale = 1f, params Vector2[] clicks)
    {
        var margin = new Vector2(20, 20);
        (size, scale) = (size * Zoom, scale * Zoom);
        var screen = new Screen((int)(size.X + margin.X * 2), (int)(size.Y + margin.Y * 2), fonts, scale);
        Theme.PushIconFont = () =>
        {
            ImGui.PushFont(screen.IconFont);
            return FontPop.Instance;
        };

        void Frames(int count)
        {
            for (var frame = 0; frame < count; frame++)
            {
                screen.Frame(() =>
                {
                    window.PreDraw();
                    ImGui.SetNextWindowPos(margin);
                    ImGui.SetNextWindowSize(size);
                    ImGui.Begin(window.WindowName, window.Flags | ImGuiWindowFlags.NoCollapse);
                    window.Draw();
                    ImGui.End();
                    window.PostDraw();
                });
            }
        }

        Frames(6);
        foreach (var click in clicks)
        {
            screen.Press(margin + (click - margin) * Zoom);
            Frames(2);
            screen.Release();
            Frames(4);
        }

        if (wheelNext is { } wheel)
        {
            wheelNext = null;
            screen.Wheel(margin + (wheel.At - margin) * Zoom, wheel.Amount);
            Frames(4);
            screen.MoveMouse(new Vector2(-10_000f, -10_000f));
            Frames(4);
        }

        if (hoverNext is { } hover)
        {
            hoverNext = null;
            screen.MoveMouse(margin + (hover - margin) * Zoom);
            Frames(4);
        }

        var file = Path.Combine(output, name + ".png");
        screen.Save(file);
        Console.WriteLine(file);
    }

    /// <summary> A scene with something of everything: the user, a pair holding their hand, a character set up by hand, and one who is away. </summary>
    private static FakeGame Populated(FakeCharacter? own = null)
    {
        var game = new FakeGame();
        game.LogIn("Aria Vale");
        game.Config.Enabled = true;
        game.Config.HandsEnabled = true;

        game.Add("Aria Vale", own ?? FakeCharacter.WithPlug(Vector3.Zero, 0f), SetupSource.Mine);

        var theirs = CharacterSetup.CreateDefault("Mira Sol");
        theirs.Sanitize();
        var pair = game.Add("Mira Sol", FakeCharacter.WithSockets(new Vector3(-0.60f, 0, 0), 0f), SetupSource.Pair, theirs);
        game.Received(pair, 12, theirs);

        game.Add("Brio Two", FakeCharacter.WithSockets(new Vector3(0, 0, 0.21f), 180f), SetupSource.Debug);
        game.Add("Nym Tavi", null, SetupSource.None);

        // This scene shows hands that hold: Aria and Brio stand face to face, so with hugs on, as new setups now have them, they would hug instead.
        game.Config.SetupFor("Aria Vale").Hugs = false;
        game.Config.SetupFor("Brio Two").Hugs = false;

        game.SyncPluginAsked(12);
        game.Play(240);
        return game;
    }
}
