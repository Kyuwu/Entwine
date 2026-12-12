using System;
using System.IO;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Entwine.Deform;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary>
/// The intimate look and its menu: the menu in every moment of its flow, each filled by the real state of the mode
/// run on a made-up clock (Tests.IntimateRun) through the bridge the plugin uses, the everyday windows in wine red
/// and gold, the two looks side by side, and the way from one to the other. And the checks that go with a look: that
/// every text reads on every surface, and that the change takes its 0.6 seconds without a jump.
/// </summary>
internal static partial class Shots
{
    /// <summary> One window on a shared screen: where, how large (null: as large as it makes itself), and the look it wears. </summary>
    private readonly record struct Placed(Window Window, Vector2 At, Vector2? Size = null, Palette? Look = null, Action? Before = null);

    /// <summary> Only these pictures and their checks, for "look" on the command line. Returns how many of the checks failed. </summary>
    public static int RunLook(string outputFolder, string fontFolder)
    {
        output = outputFolder;
        fonts = fontFolder;
        return Intimate();
    }

    /// <summary> Returns how many of the checks failed. </summary>
    private static int Intimate()
    {
        var failed = PaletteChecks.Run(fonts);

        // ---- the menu, moment by moment ----

        // Each a moment of the real flow: the mode begun, buttons pressed here or on the partner's screen, and the
        // clock run on to where the picture is taken.
        var moments = new (string File, string Caption, IntimateView View)[]
        {
            ("intimate-menu-1-just-started", "1  Just started", Moment(_ => { })),
            ("intimate-menu-2-slow", "2  Slow", Moment(run =>
            {
                run.PartnerPress(IntimateButton.Slower);
                run.Wait(0.4f);
                run.PartnerPress(IntimateButton.Slower);
            })),
            ("intimate-menu-3-fast", "3  Fast", Moment(run => run.Press(IntimateButton.Faster))),
            ("intimate-menu-4-build-up", "4  Build-up", Moment(run => run.Press(IntimateButton.Faster).Wait(1f).Press(IntimateButton.Climax).Wait(3f))),
            ("intimate-menu-5-climax", "5  Climax", Moment(run => run.Press(IntimateButton.Faster).To(IntimatePhase.Climax).Wait(1f))),
            ("intimate-menu-6-afterwards-not-ready", "6  Afterwards: not ready yet", Moment(run => run.To(IntimatePhase.After).Wait(1.5f))),
            ("intimate-menu-7-afterwards-ready", "7  Afterwards: Again is ready", Moment(run => run.To(IntimatePhase.After).Wait(Climax.AgainAfter + 0.5f))),
            ("intimate-menu-8-after-again", "8  The ten seconds after Again", Moment(run => run.To(IntimatePhase.After).Wait(Climax.AgainAfter + 0.5f).Press(IntimateButton.Again).Wait(3f))),
            ("intimate-menu-9-held-back", "9  Held back with Slower", Moment(run => run.Press(IntimateButton.Climax).Wait(3f).Press(IntimateButton.Slower))),
        };

        var menuAt = new Vector2(24, 24);
        var alone = new Vector2(376, 372);
        foreach (var (file, _, view) in moments)
            Compose(file, alone, 1f, null, new Placed(new IntimateWindow(view, () => true), menuAt, Look: Palette.Intimate));

        // All of them on one sheet, in the order they come.
        var cell = new Vector2(360, 380);
        var sheet = new Placed[moments.Length];
        for (var i = 0; i < moments.Length; i++)
        {
            var window = new IntimateWindow(moments[i].View, () => true) { WindowName = $"Entwine intimate###sheet-{i}" };
            sheet[i] = new Placed(window, new Vector2(20 + (i % 3) * cell.X, 44 + (i / 3) * cell.Y), Look: Palette.Intimate);
        }

        Compose("intimate-menu-all-states", new Vector2(20 + cell.X * 3, 24 + cell.Y * ((moments.Length + 2) / 3)), 1f, list =>
        {
            for (var i = 0; i < moments.Length; i++)
                list.AddText(new Vector2(22 + (i % 3) * cell.X, 20 + (i / 3) * cell.Y), 0xFFFFFFFF, moments[i].Caption);
        }, sheet);

        // With a companion: only this screen, and pinned. A long name. And the size people with a large screen set.
        var companion = Moment(_ => { }, "Lina Faye", paired: false);
        companion.Pinned = true;
        Compose("intimate-menu-companion-pinned", alone, 1f, null, new Placed(new IntimateWindow(companion, () => true), menuAt, Look: Palette.Intimate));

        var longName = Moment(run => run.PartnerPress(IntimateButton.Faster), "Maximiliana Starweaver-Longfellow");
        Compose("intimate-menu-long-name", alone, 1f, null, new Placed(new IntimateWindow(longName, () => true), menuAt, Look: Palette.Intimate));

        // Nothing loops, or the animations' speed cannot be set: the menu says so in its one line.
        var still = Moment(_ => { });
        still.Note = Entwine.Intimate.IntimateBridge.NoLoopNote;
        Compose("intimate-menu-no-loop", alone, 1f, null, new Placed(new IntimateWindow(still, () => true), menuAt, Look: Palette.Intimate));

        // ...but a press of a moment ago comes first, for a few seconds.
        var stillPressed = Moment(run => run.PartnerPress(IntimateButton.Slower));
        stillPressed.Note = Entwine.Intimate.IntimateBridge.NoLoopNote;
        Compose("intimate-menu-no-loop-pressed", alone, 1f, null, new Placed(new IntimateWindow(stillPressed, () => true), menuAt, Look: Palette.Intimate));

        Compose("intimate-menu-large", alone * 1.5f, 1.5f, null, new Placed(new IntimateWindow(moments[0].View, () => true), menuAt * 1.5f, Look: Palette.Intimate));

        // The mouse on the Climax button: its glow is all there.
        hoverNext = menuAt + new Vector2(164, 222);
        Compose("intimate-menu-hover", alone, 1f, null, new Placed(new IntimateWindow(moments[0].View, () => true), menuAt, Look: Palette.Intimate));

        // The menu in the everyday look, as it is for the first moment of the change.
        Compose("intimate-menu-everyday-look", alone, 1f, null, new Placed(new IntimateWindow(moments[0].View, () => true), menuAt, Look: Palette.Entwine));

        // ---- the everyday windows in the intimate look ----

        var game = Populated();
        var main = new MainWindow(game.Plugin);
        var settings = new SettingsWindow(game.Plugin);

        Theme.Snap(Palette.Intimate);
        main.Show(MainWindow.Tab.Scene);
        Shoot("intimate-look-main", main, new Vector2(470, 660));

        game.Config.ActsEnabled = true;
        main.Show(MainWindow.Tab.Touch);
        Shoot("intimate-look-touch", main, new Vector2(470, 1100));
        main.Show(MainWindow.Tab.Mine);
        Shoot("intimate-look-mine", main, new Vector2(470, 760));
        game.Config.ActsEnabled = false;

        SetPage(settings, SettingsWindow.Page.General, "Brio Two");
        Shoot("intimate-look-settings", settings, new Vector2(800, 580));
        SetPage(settings, SettingsWindow.Page.Others, "Brio Two");
        Shoot("intimate-look-settings-others", settings, new Vector2(800, 760));
        SetPage(settings, SettingsWindow.Page.Toys, "Brio Two");
        Shoot("intimate-look-settings-toys", settings, new Vector2(800, 580));

        // Switched off in this look as well: gray, the main switch the one thing in colour.
        var off = Populated();
        off.Config.Enabled = false;
        off.Play(60);
        Theme.Snap(false);
        Shoot("intimate-look-main-off", new MainWindow(off.Plugin), new Vector2(470, 620));
        Theme.Snap(true);
        Theme.Snap(Palette.Entwine);

        // ---- the two looks together ----

        main.Show(MainWindow.Tab.Scene);
        var second = new MainWindow(game.Plugin) { WindowName = "Entwine##EntwineMainSecond" };
        second.Show(MainWindow.Tab.Scene);
        var mainSize = new Vector2(470, 660);
        Compose("look-side-by-side-main", new Vector2(20 + 470 + 30 + 470 + 20, 44 + 660 + 20), 1f, list =>
        {
            list.AddText(new Vector2(22, 16), 0xFFFFFFFF, "Everyday");
            list.AddText(new Vector2(522, 16), 0xFFFFFFFF, "Intimate");
        },
            new Placed(main, new Vector2(20, 44), mainSize, Palette.Entwine),
            new Placed(second, new Vector2(520, 44), mainSize, Palette.Intimate));

        // The way from one to the other, in five moments of its 0.6 seconds.
        var steps = new[] { 0f, 0.15f, 0.3f, 0.45f, 0.6f };
        var small = new Vector2(430, 340);
        var strip = new Placed[steps.Length];
        for (var i = 0; i < steps.Length; i++)
        {
            var at = steps[i];
            var window = new MainWindow(game.Plugin) { WindowName = $"Entwine##EntwineMainFade{i}" };
            window.Show(MainWindow.Tab.Scene);
            strip[i] = new Placed(window, new Vector2(20 + i * (small.X + 16), 44), small, Before: () => FadeTo(at));
        }

        Compose("look-cross-fade", new Vector2(20 + steps.Length * (small.X + 16) + 4, 44 + small.Y + 20), 1f, list =>
        {
            for (var i = 0; i < steps.Length; i++)
                list.AddText(new Vector2(22 + i * (small.X + 16), 16), 0xFFFFFFFF, $"{steps[i].ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)} s");
        }, strip);

        // As it sits on the screen: the main window, and the menu beside it, with the one the main window has a plug
        // in. Brio Two is set up by hand, so the menu is only on this screen, and the user set the pace.
        var withBrio = Moment(run =>
        {
            run.Press(IntimateButton.Slower);
            run.Wait(0.4f);
            run.Press(IntimateButton.Slower);
        }, "Brio Two", paired: false);
        var beside = new IntimateWindow(withBrio, () => true) { WindowName = "Entwine intimate###beside" };
        Compose("intimate-menu-beside-main", new Vector2(20 + 470 + 24 + 328 + 24, 20 + 660 + 20), 1f, null,
            new Placed(main, new Vector2(20, 20), mainSize, Palette.Intimate),
            new Placed(beside, new Vector2(20 + 470 + 24, 20), Look: Palette.Intimate));

        Theme.Snap(Palette.Entwine);
        return failed + IntimateSettings() + Sockets();
    }

    // ---- where intimate mode is set ----

    /// <summary> The rows only intimate mode brings, by where they are. </summary>
    private static readonly string[] CardRows = ["Intimate mode", "Climax", "Climax face"];
    private static readonly string[] PageRows = ["Wine red and gold look", "Share with my partner", "Rock when still", "Build-up", "Climax by itself", "Sounds", "Volume", "Plap sounds", "Mouth sounds", "Climax sounds"];
    private const string KeyRow = "Intimate menu";

    /// <summary>
    /// The switch and the two climax rows on the user's own Intimate card, the Intimate page of the settings, and the menu's key
    /// on the Keys page: as they come, with the mode off, in both looks, and with adult content off, when nothing of
    /// it shows anywhere. Returns how many of the checks failed.
    /// </summary>
    private static int IntimateSettings()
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
            Console.WriteLine($"FAIL  intimate settings: {name}");
        }

        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        var game = Populated();
        var config = game.Config;
        var mine = config.SetupFor("Aria Vale");
        var main = new MainWindow(game.Plugin);
        var settings = new SettingsWindow(game.Plugin);
        var pageOf = typeof(SettingsWindow).GetField("page", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;

        // Every row of every tab and every page, by name; and the page the settings ended up on.
        System.Collections.Generic.List<string> Everywhere()
        {
            var rows = new System.Collections.Generic.List<string>();
            foreach (var tab in Enum.GetValues<MainWindow.Tab>())
            {
                main.Show(tab);
                foreach (var row in RowsOf(main, new Vector2(900, 2600)))
                    rows.Add(row.Label);
            }

            foreach (var page in Enum.GetValues<SettingsWindow.Page>())
            {
                SetPage(settings, page, "Brio Two");
                foreach (var row in RowsOf(settings, new Vector2(800, 2600)))
                    rows.Add(row.Label);
            }

            return rows;
        }

        System.Collections.Generic.List<string> Rows(Window window)
        {
            var rows = new System.Collections.Generic.List<string>();
            foreach (var row in RowsOf(window, new Vector2(900, 2600)))
                rows.Add(row.Label);
            return rows;
        }

        // ---- as it comes: adult content on, the mode on ----

        main.Show(MainWindow.Tab.Touch);
        var touch = Rows(main);
        Check("the user's own Intimate card has the switch, and the two climax rows", Array.TrueForAll(CardRows, touch.Contains));
        Shoot("intimate-card-on", main, new Vector2(470, 1180));

        SetPage(settings, SettingsWindow.Page.Others, "Brio Two");
        var others = Rows(settings);
        Check("another character's card has none of the three: it is as it was", !Array.Exists(CardRows, others.Contains) && others.Contains("Body reacts"));
        Shoot("intimate-card-others", settings, new Vector2(800, 1360));

        SetPage(settings, SettingsWindow.Page.Intimate, "Brio Two");
        var page = Rows(settings);
        Check("the Intimate page has its ten rows: look, sharing, rocking, the climax and sounds", Array.TrueForAll(PageRows, page.Contains) && page.Count == PageRows.Length);
        Shoot("intimate-settings-page", settings, new Vector2(800, 580));
        Shoot("intimate-settings-page-large", settings, new Vector2(800, 580) * 1.5f, 1.5f);
        Shoot("intimate-settings-page-smallest", settings, new Vector2(660, 420));

        SetPage(settings, SettingsWindow.Page.Keys, "Brio Two");
        Check("the Keys page has the menu's key", Rows(settings).Contains(KeyRow));
        Shoot("intimate-settings-keys", settings, new Vector2(800, 580));

        // A key chosen: the page of the mode names it. The same key as the emote wheel: the Keys page says so.
        (config.IntimateKey, config.WheelKey) = (2, 2);
        Shoot("intimate-settings-keys-same-key", settings, new Vector2(800, 580));
        config.WheelKey = 0;
        SetPage(settings, SettingsWindow.Page.Intimate, "Brio Two");
        Shoot("intimate-settings-page-key", settings, new Vector2(800, 580));
        config.IntimateKey = 0;

        SetPage(settings, SettingsWindow.Page.About, "Brio Two");
        Shoot("intimate-settings-about", settings, new Vector2(800, 1040));

        // This body takes no part in the climax: its face goes with it.
        mine.Climax = false;
        main.Show(MainWindow.Tab.Touch);
        touch = Rows(main);
        Check("a body that takes no part in the climax has no row for its face", touch.Contains("Climax") && !touch.Contains("Climax face"));
        Shoot("intimate-card-no-climax", main, new Vector2(470, 1180));
        mine.Climax = true;

        // ---- the mode's own switch off ----

        config.IntimateMode = false;
        touch = Rows(main);
        Check("the mode off: the card keeps the switch, and the climax rows go", touch.Contains("Intimate mode") && !touch.Contains("Climax") && !touch.Contains("Climax face"));
        Shoot("intimate-card-off", main, new Vector2(470, 1180));

        SetPage(settings, SettingsWindow.Page.Intimate, "Brio Two");
        Check("the mode off: its page is still there, with its rows", Array.TrueForAll(PageRows, Rows(settings).Contains) && (SettingsWindow.Page)pageOf.GetValue(settings)! == SettingsWindow.Page.Intimate);
        Shoot("intimate-settings-page-mode-off", settings, new Vector2(800, 580));
        SetPage(settings, SettingsWindow.Page.Keys, "Brio Two");
        Check("the mode off: the key is still chosen on the Keys page", Rows(settings).Contains(KeyRow));
        Shoot("intimate-settings-keys-mode-off", settings, new Vector2(800, 580));
        config.IntimateMode = true;

        // ---- in the intimate look ----

        Theme.Snap(Palette.Intimate);
        Shoot("intimate-look-card", main, new Vector2(470, 1180));
        SetPage(settings, SettingsWindow.Page.Intimate, "Brio Two");
        Shoot("intimate-look-settings-page", settings, new Vector2(800, 580));
        SetPage(settings, SettingsWindow.Page.Keys, "Brio Two");
        Shoot("intimate-look-settings-keys", settings, new Vector2(800, 580));
        Theme.Snap(Palette.Entwine);

        // ---- adult content off: nothing of it anywhere ----

        var with = Everywhere();
        config.AdultContent = false;
        var without = Everywhere();
        var left = without.FindAll(row => Array.IndexOf(CardRows, row) >= 0 || Array.IndexOf(PageRows, row) >= 0 || row == KeyRow);
        Check($"with adult content on, all {CardRows.Length + PageRows.Length + 1} rows are there",
            Array.TrueForAll(CardRows, with.Contains) && Array.TrueForAll(PageRows, with.Contains) && with.Contains(KeyRow));
        Check($"without adult content none of them is on any tab or page ({string.Join(", ", left)})", left.Count == 0);

        main.Show(MainWindow.Tab.Touch);
        Shoot("intimate-no-adult-touch", main, new Vector2(470, 1180));
        SetPage(settings, SettingsWindow.Page.General, "Brio Two");
        Shoot("intimate-no-adult-settings", settings, new Vector2(800, 580));
        SetPage(settings, SettingsWindow.Page.Keys, "Brio Two");
        Shoot("intimate-no-adult-keys", settings, new Vector2(800, 580));
        SetPage(settings, SettingsWindow.Page.About, "Brio Two");
        Shoot("intimate-no-adult-about", settings, new Vector2(800, 1040));

        // The page itself asked for without adult content: the General page, under its own title.
        SetPage(settings, SettingsWindow.Page.Intimate, "Brio Two");
        var asked = Rows(settings);
        Check("without adult content the Intimate page is the General page", (SettingsWindow.Page)pageOf.GetValue(settings)! == SettingsWindow.Page.General && asked.Contains("Adult content (18+)"));
        Shoot("intimate-no-adult-page", settings, new Vector2(800, 580));
        config.AdultContent = true;

        Console.WriteLine($"intimate settings, every window: {passed} passed, {failed} failed");
        return failed;
    }

    /// <summary> The look as it is this long after the change from the everyday one to the intimate one began. </summary>
    private static void FadeTo(float seconds)
    {
        Theme.Snap(Palette.Entwine);
        Theme.Use(Palette.Intimate);
        for (var gone = 0f; gone < seconds - 1e-4f; gone += 0.01f)
            Theme.Tick(true, 0.01f);
    }

    /// <summary>
    /// A moment of the real flow as the menu shows it: intimate mode begun on a made-up clock with Mira Sol, a pair
    /// whose screen follows (or with somebody else, whose does not), then whatever <paramref name="then"/> does.
    /// </summary>
    private static IntimateView Moment(Action<IntimateRun> then, string partner = "Mira Sol", bool paired = true)
    {
        var run = new IntimateRun { PartnerName = partner, Paired = paired }.Begin();
        then(run);
        lock (run.Gate)
            run.Fill();
        return run.View;
    }

    /// <summary>
    /// Several windows on one screen, each in the look it is given, drawn in this order. They are drawn for a
    /// little while first, so what eases in them has settled. <paramref name="backdrop"/> draws behind them: captions.
    /// </summary>
    private static void Compose(string name, Vector2 screenSize, float scale, Action<ImDrawListPtr>? backdrop, params Placed[] windows)
    {
        var screen = new Screen((int)screenSize.X, (int)screenSize.Y, fonts, scale);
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
                    backdrop?.Invoke(ImGui.GetBackgroundDrawList());
                    foreach (var placed in windows)
                    {
                        if (placed.Look is { } look)
                            Theme.Snap(look);
                        placed.Before?.Invoke();

                        var window = placed.Window;
                        if (!window.DrawConditions())
                            continue;

                        window.PreDraw();
                        ImGui.SetNextWindowPos(placed.At);
                        if (placed.Size is { } size)
                            ImGui.SetNextWindowSize(size);
                        ImGui.Begin(window.WindowName, window.Flags | ImGuiWindowFlags.NoCollapse);
                        window.Draw();
                        ImGui.End();
                        window.PostDraw();
                    }
                });
            }
        }

        Frames(12);
        if (hoverNext is { } hover)
        {
            hoverNext = null;
            screen.MoveMouse(hover);
            Frames(4);
        }

        var file = Path.Combine(output, name + ".png");
        screen.Save(file);
        Console.WriteLine(file);
        Theme.Snap(Palette.Entwine);
    }
}
