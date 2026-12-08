using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary>
/// A probe, not pictures: each window and tab drawn for a few hundred frames by the real window code, with the time
/// and the garbage one frame of it costs. Run: Entwine.Preview.exe opprobe windows
/// </summary>
internal static partial class Shots
{
    private static (double MedianUs, double P95Us, double Bytes, double FirstMs) Frames(Window window, Vector2 size, int count = 300, Action? alongside = null)
    {
        var margin = new Vector2(20, 20);
        var screen = new Screen((int)(size.X + margin.X * 2), (int)(size.Y + margin.Y * 2), fonts);
        Theme.PushIconFont = () =>
        {
            ImGui.PushFont(screen.IconFont);
            return FontPop.Instance;
        };

        long ticks = 0, bytes = 0;
        void One()
        {
            screen.Frame(() =>
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                var began = Stopwatch.GetTimestamp();
                alongside?.Invoke();
                window.PreDraw();
                ImGui.SetNextWindowPos(margin);
                ImGui.SetNextWindowSize(size);
                ImGui.Begin(window.WindowName, window.Flags | ImGuiWindowFlags.NoCollapse);
                window.Draw();
                ImGui.End();
                window.PostDraw();
                ticks = Stopwatch.GetTimestamp() - began;
                bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            });
        }

        One();
        var first = ticks * 1000.0 / Stopwatch.Frequency;
        for (var i = 0; i < 30; i++)
            One();

        var times = new double[count];
        double garbage = 0;
        for (var i = 0; i < count; i++)
        {
            One();
            times[i] = ticks * 1_000_000.0 / Stopwatch.Frequency;
            garbage += bytes;
        }

        Array.Sort(times);
        return (times[count / 2], times[(int)(count * 0.95)], garbage / count, first);
    }

    private static void Row(string name, (double MedianUs, double P95Us, double Bytes, double FirstMs) cost, Dictionary<string, int>? counts = null, int frames = 331)
    {
        var asks = string.Empty;
        if (counts != null)
        {
            lock (counts)
            {
                asks = counts.Count == 0 ? "  asks of the game: none" : "  asks of the game a frame: " + string.Join(", ", counts.OrderByDescending(pair => pair.Value).Take(5).Select(pair => $"{pair.Key} x{(double)pair.Value / frames:0.#}"));
                counts.Clear();
            }
        }

        Console.WriteLine($"  {name,-44} median {cost.MedianUs,7:F0} us  p95 {cost.P95Us,7:F0} us  garbage {cost.Bytes / 1024,7:F1} KB a frame = {cost.Bytes * 60 / 1024 / 1024,5:F2} MB/s at 60 fps{asks}");
    }

    /// <summary>
    /// The first frames of the windows in a fresh process, made ready the way the plugin makes them as it loads: the
    /// windows are built from the given game and the screen is up before the clock runs, and nothing else of the
    /// plugin runs here. The returned function draws them, timed: the main window (Scene tab), then its My character
    /// tab, "What's new" and the settings window, one frame each, right after one another. It gives the milliseconds
    /// of the four draws added up. Call it straight after the engine's first step, as the game draws the windows in
    /// the same frame as that step.
    /// </summary>
    public static Func<double> PrepareFirstFrames(string fontFolder, FakeGame game)
    {
        fonts = fontFolder;
        var screen = new Screen(860, 820, fonts);
        Theme.PushIconFont = () =>
        {
            ImGui.PushFont(screen.IconFont);
            return FontPop.Instance;
        };

        var main = new MainWindow(game.Plugin);
        var changelog = new ChangelogWindow(game.Plugin);
        var settings = new SettingsWindow(game.Plugin);

        // ImGui's own first frame on a new screen, which the game's screen, up long before, does not have.
        screen.Frame(() => { });

        return () =>
        {
            var total = FirstDraw(screen, main, new Vector2(470, 660));
            main.Show(MainWindow.Tab.Mine);
            total += FirstDraw(screen, main, new Vector2(470, 760));
            changelog.Show();
            total += FirstDraw(screen, changelog, new Vector2(560, 640));
            total += FirstDraw(screen, settings, new Vector2(800, 580));
            return total;
        };
    }

    /// <summary> One frame of one window on a screen that is already up; the milliseconds the window's own code took. </summary>
    private static double FirstDraw(Screen screen, Window window, Vector2 size)
    {
        long ticks = 0;
        screen.Frame(() =>
        {
            var began = Stopwatch.GetTimestamp();
            window.PreDraw();
            ImGui.SetNextWindowPos(new Vector2(20, 20));
            ImGui.SetNextWindowSize(size);
            ImGui.Begin(window.WindowName, window.Flags | ImGuiWindowFlags.NoCollapse);
            window.Draw();
            ImGui.End();
            window.PostDraw();
            ticks = Stopwatch.GetTimestamp() - began;
        });
        return ticks * 1000.0 / Stopwatch.Frequency;
    }

    /// <summary>
    /// How soon after a pair is made the user's setup is in the new pair's box, as the pictures of the Pairs page play
    /// it: the moment that decides whether the new pair's row says "sent" in the picture taken right after.
    /// </summary>
    public static void ProbePaired(int times)
    {
        var lastTick = typeof(PairService).GetField("lastTick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        for (var n = 0; n < times; n++)
        {
            var game = Populated();
            var config = game.Config;
            config.PairingEnabled = true;
            game.Target = game.Player("Brio Two", 14);
            game.PairingTick(700);
            PairingSession.Pause = TimeSpan.FromMilliseconds(20);
            game.Pairing.StartPairing();
            var brio = game.Target!.Value;
            var other = new PairingSession(game.Mailbox, System.Security.Cryptography.RandomNumberGenerator.GetBytes(32), brio.Identity, game.Identity, "Aria Vale", FakeGame.HomeWorldName);
            using var stop = new System.Threading.CancellationTokenSource();
            var run = other.RunAsync(stop.Token);
            WaitFor(() => game.Pairing.Session?.Stage == PairingStage.Compare && other.Stage == PairingStage.Compare);
            other.Confirm();
            game.PairingTick();
            var early = game.Pairing.JustPaired.Length > 0;
            System.Threading.Thread.Sleep(1500);
            stop.Cancel();
            run.Wait(2000);

            lastTick.SetValue(game.Pairing, 0L);
            game.Pairing.Tick();
            var made = game.Pairing.JustPaired.Length > 0;
            System.Threading.Thread.Sleep(300);
            lastTick.SetValue(game.Pairing, 0L);
            game.Pairing.Tick();
            var told = Environment.TickCount64;
            var link = (config.Links ?? []).LastOrDefault(l => l.Identity == brio.Identity);
            long seen = 0, stamped = 0;
            while (link != null && Environment.TickCount64 - told < 3000)
            {
                var status = game.Pairing.StatusOf(link);
                if (status.Published)
                {
                    (seen, stamped) = (Environment.TickCount64, status.PublishedAt);
                    break;
                }

                System.Threading.Thread.Sleep(1);
            }

            Console.WriteLine($"  pair made at once {early}, at the look around after the pause {made}; the setup is in the new pair's box {(seen == 0 ? "not within 3 s" : $"{seen - told} ms")} after the look around that told of the pair (stamped {stamped - told} ms)");
            config.PairingEnabled = false;
            game.Pairing.Tick();
            System.Threading.Thread.Sleep(200);
        }
    }

    public static void ProbeFirstFrames(string fontFolder)
    {
        fonts = fontFolder;
        var game = Populated();
        var main = new MainWindow(game.Plugin);
        var first = Frames(main, new Vector2(470, 660), 5);
        Console.WriteLine($"  the main window's first frame ever (Scene tab): {first.FirstMs:F1} ms; a frame once warm: {first.MedianUs / 1000:F2} ms");
        main.Show(MainWindow.Tab.Mine);
        var mine = Frames(main, new Vector2(470, 760), 5);
        Console.WriteLine($"  its My character tab, first frame: {mine.FirstMs:F1} ms; warm: {mine.MedianUs / 1000:F2} ms");
        var changelog = new ChangelogWindow(game.Plugin);
        changelog.Show();
        var news = Frames(changelog, new Vector2(560, 640), 5);
        Console.WriteLine($"  \"What's new\", first frame: {news.FirstMs:F1} ms; warm: {news.MedianUs / 1000:F2} ms");
        var settings = new SettingsWindow(game.Plugin);
        var general = Frames(settings, new Vector2(800, 580), 5);
        Console.WriteLine($"  the settings window, first frame: {general.FirstMs:F1} ms; warm: {general.MedianUs / 1000:F2} ms");
    }

    public static void ProbeWindows(string fontFolder)
    {
        fonts = fontFolder;
        Console.WriteLine("each window drawn for 300 frames by the real window code (ImGui without a screen); a scene of 4 characters, 1 of them away");
        Console.WriteLine("the game's own services are slower stand-ins here: where a window asks the game many times a frame, the game does that part faster");

        var game = Populated();

        // A made-up camera, so what is drawn over the game picture is drawn as in the game.
        game.Camera = world => new Vector2(240f + world.X * 200f, 400f - world.Y * 200f);
        var counts = OpProbe.CountServices();

        // Nothing open: what is drawn over the game every frame regardless.
        var nothing = new MainWindow(game.Plugin);
        var wheel = new EmoteWheel(game.Plugin);
        var closed = Frames(new Hollow(), new Vector2(200, 100), 300, () =>
        {
            Theme.Tick(game.Config.Enabled, 1f / 60f);
            game.Plugin.Overlay.Draw();
            wheel.PollKey();
        });
        Row("every window closed (overlay, wheel key)", closed, counts);

        var main = new MainWindow(game.Plugin);
        foreach (var tab in Enum.GetValues<MainWindow.Tab>())
        {
            if (tab == MainWindow.Tab.Companions)
                continue;

            main.Show(tab);
            Row($"main window, {tab}", Frames(main, new Vector2(470, 760)), counts);
        }

        var three = CompanionGame(("Lina Faye", Following with { Targeted = true }), ("Tali Moon", Staying), ("Companion Three", Away));
        var threeCounts = OpProbe.CountServices();
        Row("main window, Companions (3, 2 out)", Frames(CompanionsTab(three), new Vector2(470, 960)), threeCounts);

        game = Populated();
        counts = OpProbe.CountServices();
        var settings = new SettingsWindow(game.Plugin);
        foreach (var page in Enum.GetValues<SettingsWindow.Page>())
        {
            SetPage(settings, page, "Brio Two");
            Row($"settings, {page}", Frames(settings, new Vector2(800, page == SettingsWindow.Page.Others ? 760 : 640)), counts);
        }

        // The Pairs page with pairs on it, pairing running.
        var paired = Populated();
        paired.Config.PairingEnabled = true;
        var theirs = CharacterSetup.CreateDefault("Mira Sol");
        theirs.Sanitize();
        paired.Player("Mira Sol", 12, 42, "Phoenix");
        paired.Target = paired.Player("Brio Two", 14);
        paired.Paired("Mira Sol", 42, "Phoenix", theirs);
        paired.Paired("Nym Tavi", FakeGame.HomeWorld, FakeGame.HomeWorldName);
        paired.Paired("Kio Aster", 56, "Lich");
        paired.Paired("Tali Moon", 56, "Lich");
        paired.Mailbox.Online = 36;
        paired.PairingTick(700);
        var pairedCounts = OpProbe.CountServices();
        var pairsPage = new SettingsWindow(paired.Plugin);
        SetPage(pairsPage, SettingsWindow.Page.Pairs, "Brio Two");
        Row("settings, Pairs, pairing on with 4 pairs", Frames(pairsPage, new Vector2(800, 640)), pairedCounts);
        var pairedMain = new MainWindow(paired.Plugin);
        Row("main window, Scene, pairing on with 4 pairs", Frames(pairedMain, new Vector2(470, 760)), pairedCounts);
        paired.Config.PairingEnabled = false;
        paired.PairingTick();

        var changelog = new ChangelogWindow(game.Plugin);
        changelog.Show();
        Row("What's new", Frames(changelog, new Vector2(560, 640)), counts);

        var guideMain = new MainWindow(game.Plugin);
        var guide = new GuideWindow(game.Plugin, guideMain.Show, page => SetPage(settings, page, "Brio Two"));
        guide.Start();
        Row("the guide, step 1 (beside the main window)", Frames(guide, new Vector2(420, 420), 300, () =>
        {
            guideMain.PreDraw();
            ImGui.SetNextWindowPos(new Vector2(480, 20));
            ImGui.SetNextWindowSize(new Vector2(470, 700));
            ImGui.Begin(guideMain.WindowName, guideMain.Flags | ImGuiWindowFlags.NoCollapse);
            guideMain.Draw();
            ImGui.End();
            guideMain.PostDraw();
        }), counts);
        GuideMarks.Active = false;
    }

    /// <summary> A window with nothing in it, so only what is drawn alongside is measured. </summary>
    private sealed class Hollow : Window
    {
        public Hollow() : base("##hollow")
        {
        }

        public override void Draw()
        {
        }
    }
}
