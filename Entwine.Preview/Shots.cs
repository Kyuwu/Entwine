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

    /// <summary> Takes every picture. Returns 1 when one of them may show the wrong moment, 0 when all went as planned. </summary>
    public static int Run(string outputFolder, string dalamud, string fontFolder)
    {
        output = outputFolder;
        fonts = fontFolder;
        waitedInVain = 0;

        // ENTWINE_ONLY=hold takes only the pictures of held hands between a standing body and a seated one.
        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "hold")
        {
            HoldSeated();
            return 0;
        }

        // ENTWINE_ONLY=touch takes only the pictures of the Touch card's placed hands and of the Other characters page.
        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "toasts")
        {
            ToastShots();
            return 0;
        }

        // ENTWINE_ONLY=titlebars takes only the pictures of the title bars, the guide alone and the toasts, with their checks.
        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "titlebars")
            return TitleBarsAndToasts() > 0 ? 1 : 0;

        // ENTWINE_ONLY=companions takes only the pictures of the Companions card.
        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "companions")
        {
            Companions();
            return 0;
        }

        // ENTWINE_ONLY=entering takes only the pictures of a socket's opening, bulge and jiggle, and of reacting.
        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "entering")
        {
            Entering();
            return 0;
        }

        // ENTWINE_ONLY=changelog takes only the pictures of "What's new".
        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "changelog")
            return WhatsNew();

        // ENTWINE_ONLY=touchcard takes only the pictures of the Touch card's rows, in both looks and at both sizes.
        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "touchcard")
            return TouchCardShots() > 0 ? 1 : 0;

        // ENTWINE_ONLY=tools takes only the pictures of Sync and Line up in the intimate menu and on the Touch card, with their checks.
        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "tools")
            return Tools() > 0 ? 1 : 0;

        // ENTWINE_ONLY=together takes only Sync and Line up through the windows of the whole plugin, with their pictures.
        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "together")
            return Together() > 0 ? 1 : 0;

        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "touch")
        {
            PlacedCard();
            OthersPage();
            LongNames();
            return 0;
        }

        // The main window.
        var game = Populated();
        var main = new MainWindow(game.Plugin);
        Shoot("main-scene", main, new Vector2(470, 660));

        // Scrolled down: the first character is half out of sight, and nothing of it shows above the part that scrolls.
        wheelNext = (new Vector2(250, 330), -1.2f);
        Shoot("main-scene-scrolled", main, new Vector2(470, 460));

        // The menu behind "Add character".
        Shoot("main-add-menu", main, new Vector2(470, 660), 1f, new Vector2(92, 193));

        main.Show(MainWindow.Tab.Mine);
        Shoot("main-mine", main, new Vector2(470, 760));

        wheelNext = (new Vector2(250, 400), -0.35f);
        Shoot("main-mine-scrolled", main, new Vector2(470, 560));

        var mineParts = (PartsEditor)typeof(MainWindow).GetField("parts", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(main)!;
        var adjusting = typeof(PartsEditor).GetField("adjusting", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var rightHand = game.Config.SetupFor("Aria Vale").Hands!.First(hand => hand.Name == "Right hand");
        adjusting.SetValue(mineParts, rightHand);
        Shoot("main-mine-adjust", main, new Vector2(470, 980));

        // The same with the spot where the hand takes hold moved a little.
        rightHand.Offset = new Vector3(0.012f, 0f, -0.008f);
        Shoot("main-mine-adjust-moved", main, new Vector2(470, 980));
        rightHand.Offset = Vector3.Zero;

        adjusting.SetValue(mineParts, null);

        // The same window at the size people with a large screen set.
        main.Show(MainWindow.Tab.Scene);
        Shoot("main-scene-large", main, new Vector2(470, 660) * 1.5f, 1.5f);

        // The settings window, on the same scene.
        var settings = new SettingsWindow(game.Plugin);
        foreach (var page in Enum.GetValues<SettingsWindow.Page>())
        {
            SetPage(settings, page, "Brio Two");
            Shoot($"settings-{page.ToString().ToLowerInvariant()}", settings, new Vector2(800, page == SettingsWindow.Page.Others ? 760 : 580));
        }

        // Every key on the Keys page, and every other setting in one place only.
        var keysFailed = Keys();

        // Every tool folded open, and every setting of a character.
        SetPage(settings, SettingsWindow.Page.Tools, "Brio Two");
        foreach (var fold in new[] { "showTestMotion", "showPairTest", "showMeasure", "showDiagnostics" })
            typeof(SettingsWindow).GetField(fold, BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(settings, fold != "showTestMotion");
        Shoot("settings-tools-open", settings, new Vector2(800, 1040));

        SetPage(settings, SettingsWindow.Page.Others, "Brio Two");
        var otherParts = typeof(SettingsWindow).GetField("parts", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(settings)!;

        // A socket's own settings, with its spot moved.
        var frontSocket = game.Config.SetupFor("Brio Two").Sockets!.First();
        frontSocket.Offset = new Vector3(0f, -0.015f, 0.01f);
        adjusting.SetValue(otherParts, frontSocket);
        Shoot("settings-others-adjust", settings, new Vector2(800, 900));
        adjusting.SetValue(otherParts, null);
        frontSocket.Offset = Vector3.Zero;

        typeof(PartsEditor).GetField("showEverySetting", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(otherParts, true);
        Shoot("settings-others-every", settings, new Vector2(800, 1040));
        Shoot("settings-large", settings, new Vector2(800, 760) * 1.5f, 1.5f);

        // Every part unfolded, from the last one up so the ones above stay where they are.
        Shoot("settings-others-every-open", settings, new Vector2(800, 2880), 1f,
            new Vector2(400, 953), new Vector2(400, 919), new Vector2(400, 885), new Vector2(400, 851), new Vector2(400, 817),
            // ...and then the bones that react inside the two sockets, again the lower one first.
            new Vector2(330, 1790), new Vector2(330, 1487));
        typeof(PartsEditor).GetField("showEverySetting", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(otherParts, false);

        // Picking a bone on the body: the banner that explains what to click.
        game.Plugin.Picker.Start(game.Bodies[0].Member, PickKind.Chain,
            "click the first bone of the chain. The bones below it join by themselves; shift-click another bone to end the chain there.", _ => { });
        main.Show(MainWindow.Tab.Mine);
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
        var lookFailed = Intimate() + IntimateScene() + MouthFaceRows();
        var toolsFailed = Tools() + Together();
        var unread = WhatsNew();

        // The main window as somebody sees it the first time, and switched off.
        var fresh = new FakeGame();
        fresh.LogIn("Aria Vale");
        var first = new MainWindow(fresh.Plugin);
        Shoot("main-empty", first, new Vector2(470, 520));

        // Adult content off: only hands, and the everyday places to touch.
        var everyday = Populated();
        everyday.Config.AdultContent = false;
        everyday.Play(30);
        var everydayMain = new MainWindow(everyday.Plugin);
        Shoot("main-scene-everyday", everydayMain, new Vector2(470, 560));
        everydayMain.Show(MainWindow.Tab.Mine);
        Shoot("main-mine-everyday", everydayMain, new Vector2(470, 760));

        // Switched off: the windows are gray, and the one thing in colour is the main switch.
        var off = Populated();
        off.Config.Enabled = false;
        off.Play(60);
        Theme.Snap(false);
        Shoot("main-off", new MainWindow(off.Plugin), new Vector2(470, 620));
        Shoot("settings-off", new SettingsWindow(off.Plugin), new Vector2(800, 580));
        Theme.Snap(true);

        // A pair changed something on their side: for a moment the top of the window and their card say so.
        var news = Populated();
        var changed = CharacterSetup.CreateDefault("Mira Sol");
        changed.Sanitize();
        changed.Sockets![0].Enabled = false;
        news.Received(news.Bodies.First(body => body.Name == "Mira Sol"), 12, changed, secondsAgo: 0);
        news.Play(60);
        Shoot("main-feedback-updated", new MainWindow(news.Plugin), new Vector2(470, 660));

        if (keysFailed > 0 || lookFailed > 0 || guideFailed > 0 || touchFailed > 0 || barsFailed > 0 || toolsFailed > 0)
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

        // The mailbox counts who is online: 36 others and this plugin.
        game.Mailbox.Online = 36;
        game.PairingTick(700);

        var settings = new SettingsWindow(game.Plugin);
        var size = new Vector2(800, 640);
        SetPage(settings, SettingsWindow.Page.Pairs, "Brio Two");

        // Right after something went to a pair or came from one, their row says so for a moment.
        Shoot("settings-pairs-just-synced", settings, size);
        System.Threading.Thread.Sleep((int)SyncFeedback.ShowFor + 200);
        Shoot("settings-pairs-on", settings, size);

        var mine = new MainWindow(game.Plugin);
        mine.Show(MainWindow.Tab.Mine);
        Shoot("main-mine-paired", mine, new Vector2(470, 760));

        // A part switched off: for as long as the change is on its way, the top of the window says so...
        var settle = (PairSync.SettleFor, PairSync.SettleAtMost);
        PairSync.SettleFor = PairSync.SettleAtMost = TimeSpan.FromSeconds(60);
        var leftHand = config.SetupFor("Aria Vale").Hands!.First(hand => hand.Name == "Left hand");
        leftHand.Enabled = false;
        game.Play(30);
        game.PairingTick(150);
        Shoot("main-feedback-sending", mine, new Vector2(470, 760));

        // ...and once it is there, that.
        (PairSync.SettleFor, PairSync.SettleAtMost) = settle;
        game.PairingTick(900);
        Shoot("main-feedback-sent", mine, new Vector2(470, 760));
        leftHand.Enabled = true;
        game.Play(30);
        game.PairingTick(900);
        System.Threading.Thread.Sleep((int)SyncFeedback.ShowFor + 200);

        // Pressed Pair; the other has not yet.
        PairingSession.Pause = TimeSpan.FromMilliseconds(20);
        game.Pairing.StartPairing();
        WaitFor(() => game.Pairing.Session?.Stage == PairingStage.WaitingForThem);
        Shoot("settings-pairs-waiting", settings, size);
        game.Pairing.CancelPairing();
        System.Threading.Thread.Sleep(200);

        // Nobody answered.
        PairingSession.Patience = TimeSpan.FromMilliseconds(150);
        game.Pairing.StartPairing();
        WaitFor(() => game.Pairing.Session?.Stage == PairingStage.Failed);
        Shoot("settings-pairs-failed", settings, size);
        game.Pairing.CancelPairing();
        PairingSession.Patience = TimeSpan.FromMinutes(3);
        System.Threading.Thread.Sleep(200);

        // Both pressed: the other side is a bare attempt against the same mailbox, as an older plugin's would be.
        game.Pairing.StartPairing();
        var brio = game.Target!.Value;
        var other = new PairingSession(game.Mailbox, System.Security.Cryptography.RandomNumberGenerator.GetBytes(32), brio.Identity, game.Identity, "Aria Vale", FakeGame.HomeWorldName);
        using var stop = new System.Threading.CancellationTokenSource();
        var run = other.RunAsync(stop.Token);
        WaitFor(() => game.Pairing.Session?.Stage == PairingStage.Compare && other.Stage == PairingStage.Compare);
        Console.WriteLine($"  words here: {string.Join(" ", game.Pairing.Session?.Words ?? [])}; words there: {string.Join(" ", other.Words)}");

        // Pressing Pair was the yes: the next look around makes the pair by itself, with the words to check after.
        // A plain pause of four seconds, not a wait for the pair: the pair is only made by a look around, and none
        // runs during a wait. The pictures from here on are timed from this moment, so the four seconds stay.
        other.Confirm();
        game.PairingTick();
        System.Threading.Thread.Sleep(4000);
        stop.Cancel();
        run.Wait(2000);
        game.PairingTick(300);
        Shoot("settings-pairs-paired", settings, size);

        // Auto-pair on, with Lightless syncing the user with two players near her who were auto-paired, one paused.
        var tali = game.Player("Tali Moon", 26, 42, "Phoenix");
        var zara = game.Player("Zara Vale", 28);
        game.SyncPlugins["LightlessSync.GetHandledAddresses"] = () => new System.Collections.Generic.List<nint> { tali.Address, zara.Address };
        game.Paired("Tali Moon", 42, "Phoenix", theirs).Auto = true;
        var paused = game.Paired("Zara Vale", FakeGame.HomeWorld, FakeGame.HomeWorldName);
        (paused.Auto, paused.Share) = (true, false);
        var askEvery = SyncPlugins.AskEvery;
        SyncPlugins.AskEvery = TimeSpan.Zero;
        game.Pairing.SetAutoPair(true);
        game.PairingTick(700);
        System.Threading.Thread.Sleep((int)SyncFeedback.ShowFor + 200);
        game.PairingTick();
        Shoot("settings-pairs-auto", settings, new Vector2(800, 760));
        typeof(SettingsWindow).GetField("showAutoPairs", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(settings, true);
        Shoot("settings-pairs-auto-open", settings, new Vector2(800, 900));
        typeof(SettingsWindow).GetField("showAutoPairs", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(settings, false);

        // Another synced player near her has auto-pair on too. Aria's name comes first, so she is asked first; once she
        // accepts, she waits for them to click Accept too: an auto-pair is never started or answered without a click.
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
        Shoot("settings-pairs-auto-asking", settings, new Vector2(800, 760));
        game.Pairing.CancelPairing();
        game.Players.Remove(juno);
        game.SyncPlugins["LightlessSync.GetHandledAddresses"] = () => new System.Collections.Generic.List<nint> { tali.Address, zara.Address };
        (AutoPairs.LookEvery, AutoPairs.LookIdleEvery) = (autoLook, autoIdle);
        game.PairingTick(100);

        // No sync plugin there: the line under the switch says so.
        game.SyncPlugins.Clear();
        game.PairingTick(100);
        Shoot("settings-pairs-auto-nosync", settings, new Vector2(800, 760));
        SyncPlugins.AskEvery = askEvery;

        // The main window, with the count of who is online at the right of the title, at its usual and its narrowest.
        var top = new MainWindow(game.Plugin);
        top.Show(MainWindow.Tab.Scene);
        Shoot("main-online", top, new Vector2(470, 660));
        Shoot("main-online-narrow", top, new Vector2(430, 500));

        // The mailbox, folded open.
        typeof(SettingsWindow).GetField("showMailbox", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(settings, true);
        Shoot("settings-pairs-mailbox", settings, new Vector2(800, 1120));

        // Switched off again, with the pairs still on the list.
        config.PairingEnabled = false;
        game.PairingTick(100);
        typeof(SettingsWindow).GetField("showMailbox", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(settings, false);
        Shoot("settings-pairs-off-kept", settings, size);

        PairingSession.Pause = TimeSpan.FromSeconds(1.5);
    }

    /// <summary>
    /// What is drawn on the body while a part's spot is being moved, seen through a made-up camera: the bodies as
    /// stick figures, and on them the real overlay.
    /// </summary>
    private static void Spots()
    {
        var game = Populated();
        var hand = game.Config.SetupFor("Aria Vale").Hands!.First(h => h.Name == "Right hand");
        hand.Offset = new Vector3(0.02f, -0.03f, 0.015f);
        var socket = game.Config.SetupFor("Brio Two").Sockets!.First();
        socket.Offset = new Vector3(0f, -0.02f, 0.025f);
        game.Play(120);

        // From in front and a little above, looking back at the two hands that hold each other.
        BodyShot("body-spot-hand", game, hand, new Vector3(-0.30f, 0.86f, 0.04f), new Vector3(0.45f, -0.35f, -1f), 1700f,
            "Right hand while it holds: X 2.0, Y -3.0, Z 1.5 cm");

        // From the side: the plug of one body, the socket of the one facing it.
        BodyShot("body-spot-socket", game, socket, new Vector3(0f, 0.83f, 0.12f), new Vector3(-1f, -0.2f, -0.35f), 2400f,
            "Socket: Y -2.0, Z 2.5 cm");

        // The same hand with hand-holding off: free, where the animation has it.
        game.Config.HandsEnabled = false;
        game.Play(120);
        BodyShot("body-spot-hand-free", game, hand, new Vector3(-0.24f, 0.80f, 0.04f), new Vector3(0.45f, -0.35f, -1f), 1700f,
            "Right hand, free: X 2.0, Y -3.0, Z 1.5 cm");
    }

    /// <param name="drag"> A hand dragged with the mouse while the picture is taken: from one place in the world toward another, the button still held. </param>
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

        // In the game the list of parts to mark starts afresh every frame; here no frames go by, so it is emptied by hand.
        ((System.Collections.IList)typeof(Overlay).GetField("spotParts", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(game.Plugin.Overlay)!).Clear();

        game.Camera = point => Project(point);
        for (var frame = 0; frame < (drag == null ? 2 : 6); frame++)
        {
            // Over the handle, then the button down on it, then on the way to where it goes. It is never let go,
            // which would put the hand there.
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
                if (game.Plugin.Placer.Active)
                    game.Plugin.Placer.MarkShown();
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

        // The pictures are still taken, but the run no longer counts as a success.
        waitedInVain++;
        Console.WriteLine("  (waited in vain for the pairing to get there)");
    }

    private static void SetPage(SettingsWindow settings, SettingsWindow.Page page, string character)
    {
        typeof(SettingsWindow).GetField("page", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(settings, page);
        typeof(SettingsWindow).GetField("othersName", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(settings, character);
    }

    /// <summary>
    /// The guide, step by step, beside the windows it points into: the real windows and the real outlines, on a
    /// scene where the user is paired with somebody nearby. And one step on a fresh start, with nothing done yet.
    /// Returns how many of its checks failed.
    /// </summary>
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

        var mainAt = (main as Window, new Vector2(20, 20), (Vector2?)new Vector2(470, 700));
        var settingsLeft = (settings as Window, new Vector2(20, 20), (Vector2?)new Vector2(800, 640));
        for (var i = 0; i < guide.StepCount; i++)
        {
            guide.Show(i);
            var inSettings = i is 3 or 7;
            if (inSettings)
                ShootTogether($"guide-{i + 1}", new Vector2(1300, 700), settingsLeft, (guide, new Vector2(840, 150), null));
            else
                ShootTogether($"guide-{i + 1}", new Vector2(960, 740), mainAt, (guide, new Vector2(510, 150), null));
        }

        // The last step speaks of intimate mode only with adult content on; most see it the first time with it off.
        var last = guide.StepCount - 1;
        Check("with adult content on, the last step of the guide tells of intimate mode", guide.StepText(last).Contains("intimate mode", StringComparison.Ordinal));
        config.IntimateMode = false;
        Check("with intimate mode switched off, the last step of the guide leaves it out", !guide.StepText(last).Contains("intimate", StringComparison.OrdinalIgnoreCase));
        config.IntimateMode = true;
        config.AdultContent = false;
        Check("without adult content, the last step of the guide says nothing of intimate mode", !guide.StepText(last).Contains("intimate", StringComparison.OrdinalIgnoreCase));
        guide.Show(last);
        ShootTogether("guide-8-off", new Vector2(1300, 700), settingsLeft, (guide, new Vector2(840, 150), null));
        config.AdultContent = true;

        // The very first time: nothing switched on yet, so the steps have nothing to tick.
        var fresh = new FakeGame();
        fresh.LogIn("Aria Vale");
        var freshSettings = new SettingsWindow(fresh.Plugin);
        var freshGuide = new GuideWindow(fresh.Plugin, _ => { }, page => SetPage(freshSettings, page, "Brio Two"));
        freshGuide.Start();
        freshGuide.Show(3);
        ShootTogether("guide-4-fresh", new Vector2(1300, 700), (freshSettings, new Vector2(20, 20), new Vector2(800, 640)), (freshGuide, new Vector2(840, 150), null));
        freshGuide.Show(0);
        ShootTogether("guide-1-alone", new Vector2(480, 420), (freshGuide, new Vector2(20, 20), null));

        // Petting without a key is the Keep on button's; the step says so instead of a key there is none of.
        var pet = Array.FindIndex(Enumerable.Range(0, freshGuide.StepCount).ToArray(), i => freshGuide.StepText(i).StartsWith("Switch on Pet and hold", StringComparison.Ordinal));
        Check("the guide has a step on petting", pet >= 0);
        fresh.Config.ActKey = 0;
        fresh.Config.ActBothKey = 0;
        Check("without keys, the step on petting points at the fist button", pet >= 0 && freshGuide.StepText(pet).Contains("press the fist button", StringComparison.Ordinal));
        fresh.Config.ActBothKey = 2;
        Check("with only the both-hands key, the step on petting names that key", pet >= 0 && freshGuide.StepText(pet).Contains("hold Ctrl", StringComparison.Ordinal) && !freshGuide.StepText(pet).Contains("uses both hands", StringComparison.Ordinal));

        // Placing a hand: its button has no word on it, so the step names it by its sign, as the step on petting does.
        var place = Array.FindIndex(Enumerable.Range(0, freshGuide.StepCount).ToArray(), i => freshGuide.StepText(i).Contains("pink handle", StringComparison.Ordinal));
        Check($"the step on placing a hand names its button by its sign (\"{(place >= 0 ? freshGuide.StepText(place) : string.Empty)}\")",
            place >= 0 && freshGuide.StepText(place).StartsWith("Press the pointing-hand button on the Placed hand row", StringComparison.Ordinal)
            && !freshGuide.StepText(place).Contains("Press Place", StringComparison.Ordinal));

        GuideMarks.Active = false;
        Console.WriteLine($"the guide, every step: {passed} passed, {failed} failed");
        return failed;
    }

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

        // Without adult content there is no Toys page at all.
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

    /// <summary>
    /// Holding hands with somebody sitting down: Aria stands, Mira sits on the edge of a seat in front of her, her
    /// shoulders 40 cm lower, and Aria's right hand, which reaches 60 cm, holds Mira's left. Then the same between two
    /// standing bodies side by side. Each from the side and from above, close up on the two hands.
    /// </summary>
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

    /// <summary>
    /// The bodies as stick figures, with the two held hands drawn out: Aria's right hand red, Mira's left hand blue,
    /// each index finger darker and each palm as a filled triangle from the wrist to the index and little fingers.
    /// </summary>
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

                // The palm, behind the bones.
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

    /// <summary>
    /// A busy scene: both have hugs on, the pair offers six places, the user's hands reach out and are put on her
    /// waist and hip, one hand takes hold from 60 cm, and the user places hands while the two hug.
    /// What is drawn over the game, and the Touch card at that moment.
    /// </summary>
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
        game.Plugin.Placer.Toggle();
        BodyShot("body-hug-place", game, new object(), new Vector3(0f, 1.1f, 0.2f), new Vector3(-1f, -0.2f, 0.35f), 520f,
            "Placing hands while the two hug: everything drawn over the game");

        // Dragging the left hand toward her head: the places that hand can reach show in full.
        var leftState = game.Bodies[0].Member.Runtime.Hands.First(h => h.Setup.Name == "Left hand");
        var head = game.Bodies[1].Member.Runtime.Spots.First(s => s.Setup.Name == "Head");
        BodyShot("body-hug-place-drag", game, new object(), new Vector3(0f, 1.1f, 0.2f), new Vector3(-1f, -0.2f, 0.35f), 520f,
            "Dragging the left hand toward her head", (leftState.ShownGripWorld, head.WorldPos + new Vector3(0f, 0.04f, 0f)));
        Shoot("main-hug-place", main, new Vector2(470, 1020));
        game.Plugin.Placer.Toggle();
        Shoot("main-hug-place-done", main, new Vector2(470, 1020));

        // The sliders of the holding row open: how close each hand takes hold, right where the order is.
        var parts = typeof(MainWindow).GetField("parts", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(main)!;
        var touchAdjust = typeof(PartsEditor).GetField("touchAdjust", BindingFlags.NonPublic | BindingFlags.Instance);
        if (touchAdjust != null)
        {
            touchAdjust.SetValue(parts, Enum.Parse(Nullable.GetUnderlyingType(touchAdjust.FieldType)!, "Holding"));
            Shoot("main-touch-row-adjust", main, new Vector2(470, 1020));
            touchAdjust.SetValue(parts, null);
        }
    }

    /// <summary>
    /// The scene of the Touch card's own pictures: the user facing a pair with long names, who offers six places, and
    /// standing close; reaching out off, so every hand that rests somewhere was put there. Optionally another pair
    /// beside them who offers no place at all.
    /// </summary>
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
            // Plays Entwine and pairs, but switched on no place on their own body.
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

    /// <summary>
    /// The Touch card's placed row and the list under it, at the narrowest main window and with long names: one
    /// hand placed, both placed in a hug, placing with somebody who allows no places, and each reason a hand waits.
    /// </summary>
    private static void PlacedCard()
    {
        var narrow = new Vector2(430, 1000);
        var wide = new Vector2(470, 1000);

        // One hand on her left shoulder: the place by its own name, side and all.
        var one = PlacedScene(hugs: false, mine: m => (m.Hands![0].PinTo, m.Hands[0].PinSpot) = (Juno, "Left shoulder"));
        var main = new MainWindow(one.Plugin);
        main.Show(MainWindow.Tab.Touch);
        Shoot("touch-430-one-placed", main, narrow);
        Shoot("touch-470-one-placed", main, wide);
        hoverNext = new Vector2(250, 283);
        Shoot("touch-430-one-placed-hover", main, narrow);

        // Both hands on her shoulders while the two hug: a count and the first hand's place; the hug only leans in.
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
        both.Plugin.Placer.Toggle();
        Shoot("touch-430-both-placed-placing", main, narrow);
        both.Plugin.Placer.Toggle();
        main.Show(MainWindow.Tab.Scene);
        Shoot("scene-430-both-placed-hug", main, new Vector2(430, 520));

        // Placing, nothing put anywhere yet, and Lina Faye beside them offers no place: one line says so.
        var placing = PlacedScene(hugs: false, lina: true);
        main = new MainWindow(placing.Plugin);
        main.Show(MainWindow.Tab.Touch);
        placing.Plugin.Placer.Toggle();
        Shoot("touch-430-placing-nobody", main, narrow);
        BodyShot("body-placing-no-places", placing, new object(), new Vector3(0.3f, 1.0f, 0.3f), new Vector3(0.1f, -0.25f, 1f), 360f,
            "Placing hands: Lina Faye allows no places, so there are no rings on them");
        placing.Plugin.Placer.Toggle();

        // Placing with both hands put somewhere: the list, shortened where it has to be, and why a hand waits.
        var waiting = PlacedScene(hugs: false, mine: m =>
        {
            (m.Hands![0].PinTo, m.Hands[0].PinSpot) = (Juno, "Left side of the waist");
            (m.Hands[1].PinTo, m.Hands[1].PinSpot) = (Juno, "Right shoulder");
            m.Hands[1].Enabled = false;
        }, juno: t => PartTemplates.Set(t, PartTemplates.Waist, false));
        main = new MainWindow(waiting.Plugin);
        main.Show(MainWindow.Tab.Touch);
        Shoot("touch-430-waiting-done", main, narrow);
        waiting.Plugin.Placer.Toggle();
        Shoot("touch-430-waiting-placing", main, narrow);
        waiting.Plugin.Placer.Toggle();

        // Not linking with her: "Who can link with me" is set to pairs only and she is not one.
        var linking = PlacedScene(hugs: false, mine: m => (m.Hands![0].PinTo, m.Hands[0].PinSpot) = (Juno, "Left shoulder"));
        linking.Bodies[0].Member.Runtime.IsLocal = true;
        linking.Bodies[1].Member.Runtime.Kin = Kin.Other;
        linking.Config.LinkWith = LinkWith.PairsOnly;
        var engine = (LinkEngine)typeof(Deformer).GetField("engine", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(linking.Deformer)!;
        engine.LinkWith = LinkWith.PairsOnly;
        linking.Play(120);
        main = new MainWindow(linking.Plugin);
        main.Show(MainWindow.Tab.Touch);
        linking.Plugin.Placer.Toggle();
        Shoot("touch-430-waiting-not-linking", main, narrow);
        linking.Plugin.Placer.Toggle();
        engine.LinkWith = LinkWith.Everyone;

        // Another hand has the place: Lina Faye's own hand rests on the pair's left shoulder, where the user put a hand too.
        var taken = PlacedScene(hugs: false, mine: m => (m.Hands![0].PinTo, m.Hands[0].PinSpot) = (Juno, "Left shoulder"), lina: true, frames: 1);
        var linaSetup = taken.Bodies.First(b => b.Name == Lina).Member.Runtime.Setup;
        (linaSetup.Hands![1].PinTo, linaSetup.Hands[1].PinSpot) = (Juno, "Left shoulder");
        taken.Bodies.First(b => b.Name == Lina).Character.Place(new Vector3(0.30f, 0f, 0.62f), 215f, 1f);
        taken.Bodies.First(b => b.Name == "Aria Vale").Character.Place(new Vector3(-0.15f, 0f, -0.25f), 0f, 1f);
        taken.Play(240);
        main = new MainWindow(taken.Plugin);
        main.Show(MainWindow.Tab.Touch);
        taken.Plugin.Placer.Toggle();
        Shoot("touch-430-waiting-taken", main, narrow);
        taken.Plugin.Placer.Toggle();

        // She is not here.
        var away = PlacedScene(hugs: false, mine: m => (m.Hands![0].PinTo, m.Hands[0].PinSpot) = (Juno, "Left shoulder"), junoHere: false);
        main = new MainWindow(away.Plugin);
        main.Show(MainWindow.Tab.Touch);
        Shoot("touch-430-waiting-away", main, narrow);
    }

    /// <summary>
    /// The Other characters page: for a player who sends their own setup there is nothing to edit until the user sets
    /// it aside; then, as for a character set up by hand, the cards say whose they are and use the name.
    /// </summary>
    private static void OthersPage()
    {
        var game = PlacedScene(hugs: true, lina: true);
        game.Config.DebugSetups = true;
        var settings = new SettingsWindow(game.Plugin);
        SetPage(settings, SettingsWindow.Page.Others, Lina);
        Shoot("settings-others-theirs", settings, new Vector2(800, 520));

        game.Config.SetPrefersOwn(Lina, true);
        game.Assign();
        Shoot("settings-others-set-aside", settings, new Vector2(800, 1120));

        // The rarely used setting of the hug row open: the arms by name.
        var parts = typeof(SettingsWindow).GetField("parts", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(settings)!;
        var touchAdjust = typeof(PartsEditor).GetField("touchAdjust", BindingFlags.NonPublic | BindingFlags.Instance)!;
        touchAdjust.SetValue(parts, Enum.Parse(Nullable.GetUnderlyingType(touchAdjust.FieldType)!, "Hug"));
        Shoot("settings-others-set-aside-hug", settings, new Vector2(660, 1120));
        touchAdjust.SetValue(parts, null);
        game.Config.SetPrefersOwn(Lina, false);
        game.Assign();
    }

    private const string Long = "Wilhelmina Featherton";

    /// <summary>
    /// The user beside <see cref="Long"/>, a pair who offers six places, and any others given, who offer none; the
    /// user's hands reach out to nothing on their own.
    /// </summary>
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

    /// <summary>
    /// Long names everywhere they could be cut or hidden: one hand resting while the other waits, two hands on places
    /// with long names, who allows no places while placing, the Other characters page with "Use the setups my pairs
    /// send" off, and another character's parts card at the narrowest settings window.
    /// </summary>
    private static void LongNames()
    {
        // One hand on her shoulder, the other put on her waist, which she has switched off: the row says one waits,
        // and under the mouse both hands, with why.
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
        mixed.Plugin.Placer.Toggle();
        Narrow("long-mixed-placing", main);
        mixed.Plugin.Placer.Toggle();

        // Both hands on the sides of her waist in a hug: where "2 hands: left side of the waist" does not fit, the
        // places go on a line of their own under the row instead of a count alone.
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

        // Placing, with two and with three characters here who allow no places, with long names.
        var nobody = LongScene(null, hugs: false, bare: [("Kyokushin Abernathy", new Vector3(0.75f, 0f, 0.55f), 235f), ("Seraphinette Valoria", new Vector3(-0.75f, 0f, 0.55f), 135f)]);
        main = new MainWindow(nobody.Plugin);
        main.Show(MainWindow.Tab.Touch);
        nobody.Plugin.Placer.Toggle();
        Narrow("long-nobody2", main);
        nobody.Plugin.Placer.Toggle();

        var three = LongScene(null, hugs: false, bare: [("Lina Faye", new Vector3(0.75f, 0f, 0.55f), 235f), ("Mira Sol", new Vector3(-0.75f, 0f, 0.55f), 135f), ("Kyokushin Abernathy", new Vector3(1.2f, 0f, 0.1f), 270f)]);
        main = new MainWindow(three.Plugin);
        main.Show(MainWindow.Tab.Touch);
        three.Plugin.Placer.Toggle();
        Narrow("long-nobody3", main);
        three.Plugin.Placer.Toggle();

        // Three long names: too long for a list, the line keeps its meaning and the names are under the mouse.
        var longer = LongScene(null, hugs: false, bare: [("Kyokushin Abernathy", new Vector3(0.75f, 0f, 0.55f), 235f), ("Seraphinette Valoria", new Vector3(-0.75f, 0f, 0.55f), 135f), ("Bartholomew Quillfeather", new Vector3(1.2f, 0f, 0.1f), 270f)]);
        main = new MainWindow(longer.Plugin);
        main.Show(MainWindow.Tab.Touch);
        longer.Plugin.Placer.Toggle();
        Narrow("long-nobody3long", main);
        hoverNext = new Vector2(180, 328);
        Shoot("long-nobody3long-hover-430", main, new Vector2(430, 1000));
        longer.Plugin.Placer.Toggle();

        // The Other characters page with "Use the setups my pairs send" off: what she sent is not in use, the setup
        // made here is, so its cards are shown, with the line that they change only what the user sees.
        var accept = LongScene(null, hugs: true);
        accept.Config.DebugSetups = true;
        accept.Config.AcceptFromPairs = false;
        accept.Assign();
        accept.Play(30);
        var settings = new SettingsWindow(accept.Plugin);
        SetPage(settings, SettingsWindow.Page.Others, Long);
        Shoot("long-accept-off-660", settings, new Vector2(660, 1200));
        Shoot("long-accept-off-big", settings, new Vector2(660, 1200) * 1.5f, 1.5f);

        // And with it on again: her choice is in use, nothing to edit.
        accept.Config.AcceptFromPairs = true;
        accept.Assign();
        accept.Play(30);
        Shoot("long-accept-on-660", settings, new Vector2(660, 560));

        // Her setup set aside, adult content on: the parts card's title with three buttons beside it, at the
        // narrowest settings window and with text half as large again.
        accept.Config.AdultContent = true;
        accept.Config.SetPrefersOwn(Long, true);
        accept.Assign();
        accept.Play(30);
        Shoot("long-others-adult-660", settings, new Vector2(660, 1300));
        hoverNext = new Vector2(350, 351);
        Shoot("long-others-adult-hover-660", settings, new Vector2(660, 1300));
        Shoot("long-others-adult-big", settings, new Vector2(660, 1300) * 1.5f, 1.5f);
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

        // Her pair offers her waist and her back, and keeps her own hands to herself.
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

        // With petting and holding on: one chip a place, and what the body's owner decides.
        game.Config.ActsEnabled = true;
        PartTemplates.SetOffered(mine, PartTemplates.Waist, true);
        Shoot("main-touch-acts", main, new Vector2(470, 1060));
        game.Config.ActsEnabled = false;

        // Moving a place: the panel under the chips, and the place marked on the body.
        var touchParts = (PartsEditor)typeof(MainWindow).GetField("parts", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(main)!;
        typeof(PartsEditor).GetField("adjustingPlace", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(touchParts, PartTemplates.Shoulders);
        mine.Spots!.First(s => s.Name == "Right shoulder").Offset = new Vector3(0f, 0.01f, -0.015f);
        mine.Spots!.First(s => s.Name == "Left shoulder").Offset = new Vector3(0f, 0.01f, -0.015f);
        game.Play(10);
        Shoot("main-touch-adjust", main, new Vector2(470, 1060));
        BodyShot("body-spot-shoulder", game, mine.Spots!.First(s => s.Name == "Right shoulder"), new Vector3(-0.15f, 1.32f, 0f), new Vector3(-0.35f, -0.4f, -1f), 1500f,
            "Right shoulder: Y 1.0, Z -1.5 cm");
        typeof(PartsEditor).GetField("adjustingPlace", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(touchParts, null);

        // From in front, both bodies in view from the knees up; nothing marked, only the bodies.
        BodyShot("body-touch-waist", game, new object(), new Vector3(-0.25f, 1.0f, 0f), new Vector3(0f, -0.15f, -1f), 520f,
            "Aria's right hand on Mira's waist, from the front");
        BodyShot("body-touch-waist-above", game, new object(), new Vector3(-0.25f, 1.0f, 0f), new Vector3(0.05f, -1f, -0.25f), 600f,
            "The same from above");

        // Placing a hand by dragging: the handles on her hands and the rings on Mira's places, and the card.
        mine.Hands![1].PinTo = "Mira Sol";
        mine.Hands![1].PinSpot = "Back, left side";
        game.Play(30);
        game.Plugin.Placer.Toggle();
        BodyShot("body-place-hands", game, new object(), new Vector3(-0.25f, 1.0f, 0f), new Vector3(0f, -0.15f, -1f), 520f,
            "Placing hands: pink handles on Aria's hands, blue rings on Mira's places");
        Shoot("main-place-hands", main, new Vector2(470, 1020));
        game.Plugin.Placer.Toggle();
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

        // As if they have been up a little while: fully in, part of their time gone.
        foreach (var toast in new[] { request, paired, asked })
        {
            toast.Shown = 1f;
            toast.CreatedAt = DateTime.UtcNow - TimeSpan.FromTicks(toast.Duration.Ticks / 3);
        }

        ShootTogether("toasts", new Vector2(420, 360), (toasts, new Vector2(30, 20), null));

        // An auto-pair request, as PairPrompts shows it for a player the user's sync plugin syncs them with.
        var autoToasts = new ToastWindow();
        var auto = autoToasts.Show(new Toast
        {
            Id = "auto_pair_request_Juno Westlake@73",
            Title = "Auto-pair",
            Message = PairPrompts.AutoText("Juno Westlake", "Lightless"),
            Kind = ToastKind.Request,
            Duration = TimeSpan.FromMinutes(3),
            Actions =
            [
                new ToastAction { Label = "Accept", Icon = Dalamud.Interface.FontAwesomeIcon.Check, Primary = true, OnClick = () => { } },
                new ToastAction { Label = "Decline", Icon = Dalamud.Interface.FontAwesomeIcon.Times, OnClick = () => { } },
            ],
        });
        auto.Shown = 1f;
        auto.CreatedAt = DateTime.UtcNow - TimeSpan.FromSeconds(20);
        ShootTogether("toasts-auto", new Vector2(420, 200), (autoToasts, new Vector2(30, 20), null));
    }

    /// <summary> Several windows on one screen, each at its place, drawn in this order: the last one lies on top. A size of null lets a window size itself. </summary>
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

        // A step fades in over a fifth of a second.
        System.Threading.Thread.Sleep(260);
        Frames(2);

        var file = Path.Combine(output, name + ".png");
        screen.Save(file);
        Console.WriteLine(file);
    }

    /// <summary> Draws a window for a few frames, so everything in it has settled, and saves the last one. </summary>
    /// <param name="clicks"> Places to click with the mouse, one after another, before the picture is taken: to unfold things and open menus. </param>
    private static void Shoot(string name, Window window, Vector2 size, float scale = 1f, params Vector2[] clicks)
    {
        var margin = new Vector2(20, 20);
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
            screen.Press(click);
            Frames(2);
            screen.Release();
            Frames(4);
        }

        if (wheelNext is { } wheel)
        {
            wheelNext = null;
            screen.Wheel(wheel.At, wheel.Amount);
            Frames(4);
            screen.MoveMouse(new Vector2(-10_000f, -10_000f));
            Frames(4);
        }

        if (hoverNext is { } hover)
        {
            hoverNext = null;
            screen.MoveMouse(hover);
            Frames(4);
        }

        var file = Path.Combine(output, name + ".png");
        screen.Save(file);
        Console.WriteLine(file);
    }

    /// <summary> A scene with something of everything: the user, a pair holding their hand, a character set up by hand, and one who is away. </summary>
    private static FakeGame Populated()
    {
        var game = new FakeGame();
        game.LogIn("Aria Vale");
        game.Config.Enabled = true;
        game.Config.HandsEnabled = true;
        game.Config.ShareWithPairs = true;

        game.Add("Aria Vale", FakeCharacter.WithPlug(Vector3.Zero, 0f), SetupSource.Mine);

        var theirs = CharacterSetup.CreateDefault("Mira Sol");
        theirs.Sanitize();
        var pair = game.Add("Mira Sol", FakeCharacter.WithSockets(new Vector3(-0.60f, 0, 0), 0f), SetupSource.Pair, theirs);
        game.Received(pair, 12, theirs);

        game.Add("Brio Two", FakeCharacter.WithSockets(new Vector3(0, 0, 0.21f), 180f), SetupSource.Debug);
        game.Add("Nym Tavi", null, SetupSource.None);

        game.SyncPluginAsked(12);
        game.Play(240);
        return game;
    }
}
