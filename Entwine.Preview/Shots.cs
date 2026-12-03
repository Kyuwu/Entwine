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
internal static class Shots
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

    /// <summary> How often the pairing did not get where a picture needed it in time, so that picture shows the wrong moment. </summary>
    private static int waitedInVain;

    /// <summary> Takes every picture. Returns 1 when one of them may show the wrong moment, 0 when all went as planned. </summary>
    public static int Run(string outputFolder, string dalamud, string fontFolder)
    {
        output = outputFolder;
        fonts = fontFolder;
        waitedInVain = 0;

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
        Guide();
        Spots();
        Touch();
        Hug();
        Toys();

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

        var off = Populated();
        off.Config.Enabled = false;
        off.Play(60);
        Shoot("main-off", new MainWindow(off.Plugin), new Vector2(470, 620));

        // A pair changed something on their side: for a moment the top of the window and their card say so.
        var news = Populated();
        var changed = CharacterSetup.CreateDefault("Mira Sol");
        changed.Sanitize();
        changed.Sockets![0].Enabled = false;
        news.Received(news.Bodies.First(body => body.Name == "Mira Sol"), 12, changed, secondsAgo: 0);
        news.Play(60);
        Shoot("main-feedback-updated", new MainWindow(news.Plugin), new Vector2(470, 660));

        if (waitedInVain == 0)
            return 0;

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
        other.Confirm();
        game.PairingTick();
        WaitFor(() => game.Pairing.JustPaired.Length > 0);
        stop.Cancel();
        run.Wait(2000);
        game.PairingTick(300);
        Shoot("settings-pairs-paired", settings, size);

        // The mailbox, folded open.
        typeof(SettingsWindow).GetField("showMailbox", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(settings, true);
        Shoot("settings-pairs-mailbox", settings, new Vector2(800, 860));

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

    private static void BodyShot(string name, FakeGame game, object part, Vector3 lookAt, Vector3 direction, float pixelsPerMetre, string caption)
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
        for (var frame = 0; frame < 2; frame++)
        {
            screen.Frame(() =>
            {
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
    /// </summary>
    private static void Guide()
    {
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
        var settingsRight = (settings as Window, new Vector2(510, 20), (Vector2?)new Vector2(800, 640));
        for (var i = 0; i < guide.StepCount; i++)
        {
            guide.Show(i);
            var inSettings = i is 3 or 4 or 7;
            var both = i == 5;
            if (both)
                ShootTogether($"guide-{i + 1}", new Vector2(1790, 740), mainAt, settingsRight, (guide, new Vector2(1330, 150), null));
            else if (inSettings)
                ShootTogether($"guide-{i + 1}", new Vector2(1300, 700), settingsLeft, (guide, new Vector2(840, 150), null));
            else
                ShootTogether($"guide-{i + 1}", new Vector2(960, 740), mainAt, (guide, new Vector2(510, 150), null));
        }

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

        GuideMarks.Active = false;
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
        main.Show(MainWindow.Tab.Mine);
        Shoot("main-hug-mine", main, new Vector2(470, 980));

        BodyShot("body-hug-side", game, new object(), new Vector3(0f, 1.1f, 0.2f), new Vector3(-1f, -0.1f, 0f), 520f, "Aria and Mira in a hug, from the side");
        BodyShot("body-hug-above", game, new object(), new Vector3(0f, 1.1f, 0.2f), new Vector3(0.05f, -1f, 0.1f), 700f, "The same from above");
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
        main.Show(MainWindow.Tab.Mine);
        Shoot("main-touch-mine", main, new Vector2(470, 900));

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
