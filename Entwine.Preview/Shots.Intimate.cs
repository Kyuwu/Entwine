using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Entwine.Deform;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The intimate look and its menu: the menu in every moment of its flow. </summary>
internal static partial class Shots
{
    /// <summary> One window on a shared screen: where, how large (null: as large as it makes itself), and the look it wears. </summary>
    private readonly record struct Placed(Window Window, Vector2 At, Vector2? Size = null, Palette? Look = null, Action? Before = null);

    /// <summary> Only these pictures and their checks, for "look" on the command line. </summary>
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

        var cell = new Vector2(360, 420);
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

        var companion = Moment(_ => { }, "Lina Faye", paired: false);
        companion.Stay = true;
        Compose("intimate-menu-companion-stay", alone, 1f, null, new Placed(new IntimateWindow(companion, () => true), menuAt, Look: Palette.Intimate));

        var longName = Moment(run => run.PartnerPress(IntimateButton.Faster), "Maximiliana Starweaver-Longfellow");
        Compose("intimate-menu-long-name", alone, 1f, null, new Placed(new IntimateWindow(longName, () => true), menuAt, Look: Palette.Intimate));

        var still = Moment(_ => { });
        still.Note = Entwine.Intimate.IntimateBridge.NoLoopNote;
        Compose("intimate-menu-no-loop", alone, 1f, null, new Placed(new IntimateWindow(still, () => true), menuAt, Look: Palette.Intimate));

        var stillPressed = Moment(run => run.PartnerPress(IntimateButton.Slower));
        stillPressed.Note = Entwine.Intimate.IntimateBridge.NoLoopNote;
        Compose("intimate-menu-no-loop-pressed", alone, 1f, null, new Placed(new IntimateWindow(stillPressed, () => true), menuAt, Look: Palette.Intimate));

        Compose("intimate-menu-large", alone * 1.5f, 1.5f, null, new Placed(new IntimateWindow(moments[0].View, () => true), menuAt * 1.5f, Look: Palette.Intimate));

        hoverNext = menuAt + new Vector2(164, 222);
        Compose("intimate-menu-hover", alone, 1f, null, new Placed(new IntimateWindow(moments[0].View, () => true), menuAt, Look: Palette.Intimate));

        Compose("intimate-menu-everyday-look", alone, 1f, null, new Placed(new IntimateWindow(moments[0].View, () => true), menuAt, Look: Palette.Entwine));

        var game = Populated();
        var main = new MainWindow(game.Plugin);
        var settings = new SettingsWindow(game.Plugin);

        Theme.Snap(Palette.Intimate);
        main.Show(MainWindow.Tab.Overview);
        Shoot("intimate-look-main", main, new Vector2(470, 660));

        main.Show(MainWindow.Tab.Touch);
        Shoot("intimate-look-touch", main, new Vector2(470, 1100));
        main.Show(MainWindow.Tab.Body);
        Shoot("intimate-look-mine", main, new Vector2(470, 760));

        SetPage(settings, SettingsWindow.Page.General, "Brio Two");
        Shoot("intimate-look-settings", settings, new Vector2(800, 580));
        Shoot("intimate-look-main-others", Editing(game.Plugin, "Brio Two"), new Vector2(470, 760));
        SetPage(settings, SettingsWindow.Page.Toys, "Brio Two");
        Shoot("intimate-look-settings-toys", settings, new Vector2(800, 580));

        var off = Populated();
        off.Config.Enabled = false;
        off.Play(60);
        Theme.Snap(false);
        Shoot("intimate-look-main-off", new MainWindow(off.Plugin), new Vector2(470, 620));
        Theme.Snap(true);
        Theme.Snap(Palette.Entwine);

        main.Show(MainWindow.Tab.Overview);
        var second = new MainWindow(game.Plugin) { WindowName = "Entwine##EntwineMainSecond" };
        second.Show(MainWindow.Tab.Overview);
        var mainSize = new Vector2(470, 660);
        Compose("look-side-by-side-main", new Vector2(20 + 470 + 30 + 470 + 20, 44 + 660 + 20), 1f, list =>
        {
            list.AddText(new Vector2(22, 16), 0xFFFFFFFF, "Everyday");
            list.AddText(new Vector2(522, 16), 0xFFFFFFFF, "Intimate");
        },
            new Placed(main, new Vector2(20, 44), mainSize, Palette.Entwine),
            new Placed(second, new Vector2(520, 44), mainSize, Palette.Intimate));

        var steps = new[] { 0f, 0.15f, 0.3f, 0.45f, 0.6f };
        var small = new Vector2(430, 340);
        var strip = new Placed[steps.Length];
        for (var i = 0; i < steps.Length; i++)
        {
            var at = steps[i];
            var window = new MainWindow(game.Plugin) { WindowName = $"Entwine##EntwineMainFade{i}" };
            window.Show(MainWindow.Tab.Overview);
            strip[i] = new Placed(window, new Vector2(20 + i * (small.X + 16), 44), small, Before: () => FadeTo(at));
        }

        Compose("look-cross-fade", new Vector2(20 + steps.Length * (small.X + 16) + 4, 44 + small.Y + 20), 1f, list =>
        {
            for (var i = 0; i < steps.Length; i++)
                list.AddText(new Vector2(22 + i * (small.X + 16), 16), 0xFFFFFFFF, $"{steps[i].ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)} s");
        }, strip);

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

    /// <summary> The rows only intimate mode brings, by where they are. </summary>
    private static readonly string[] CardRows = ["My climax"];
    private static readonly string[] PageRows = [IntimatePanel.RockRow, IntimatePanel.LeadUpRow, "Climax by itself", IntimatePanel.SizeRow, IntimatePanel.QuietRow, "Sounds", "Volume", "Plap sounds", "Mouth sounds", "Climax sounds"];
    private const string KeyRow = "Intimate menu";

    /// <summary> The switch and the two climax rows on the user's own Intimate card, the Intimate page of the settings, and the menu's key on the Keys page. </summary>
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

        System.Collections.Generic.List<string> Everywhere()
        {
            var rows = new System.Collections.Generic.List<string>();
            foreach (var tab in OwnTabs)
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

        var tabOf = typeof(MainWindow).GetField("tab", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var panel = typeof(MainWindow).GetField("intimate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(main)!;
        var moreOf = typeof(IntimatePanel).GetField("more", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        main.Show(MainWindow.Tab.Intimate);
        var touch = Rows(main);
        string[] firstRows = ["Intimate mode", "Cum", "Colour", "Amount", "Thickness", "See-through", "Stays", "Sounds", "Volume", "Plap sounds", "Slides", "Mouth sounds", "Gags", "Climax sounds", "Moans"];
        Check($"as it comes the Intimate tab is short: the mode, Cum and how it looks, the Sounds with Volume and a switch for each, and one More ({string.Join(", ", touch)})",
            touch.SequenceEqual(firstRows));
        Check("the rest waits under that one More: the pace and the climax, the body's climax row, how loud each sound is",
            !Array.Exists(CardRows, touch.Contains) && !touch.Contains(IntimatePanel.LeadUpRow) && !touch.Contains(IntimatePanel.CompactRow) && !touch.Contains("Body reacts"));
        Check($"it says what the mode is doing (\"{IntimatePanel.StatusSeen}\"), and while it waits there is Start in place of the button for its menu",
            IntimatePanel.StatusSeen == IntimatePanel.StartWords && IntimatePanel.StartSeen && !IntimatePanel.MenuButtonSeen && IntimatePanel.OpenMenuLabel == "Show the menu");
        game.Plugin.Intimate.OwnTakesNoPart = true;
        Rows(main);
        var (never, start) = (IntimatePanel.StatusSeen, IntimatePanel.StartSeen);
        game.Plugin.Intimate.OwnTakesNoPart = false;
        Rows(main);
        Check($"on a body that takes no part it says only that (\"{never}\"), with no Start ({!start})", never == PartsEditor.TakesNoPart && !start && IntimatePanel.StartSeen);
        Shoot("intimate-tab-short", main, new Vector2(470, 900));

        moreOf.SetValue(panel, true);
        var open = Rows(main);
        Check("once More is open it has the body's climax row and the rows that were a page of the settings: the hips, the lead-up, the climax and the sounds",
            Array.TrueForAll(CardRows, open.Contains) && Array.TrueForAll(PageRows, open.Contains));
        string[] order = ["Intimate mode", "Sounds", "Volume", "Plap sounds", "Moans", IntimatePanel.CompactRow, IntimatePanel.RockRow, IntimatePanel.LeadUpRow, "Climax by itself", "My climax", IntimatePanel.SizeRow, IntimatePanel.QuietRow,
            "Distance", "Weight", "Body reacts", "Trembles", "Opens up", "As wide as what is in", "Bulge", "Bends against bodies"];
        string[] moved = ["Climax face", "Face", "Jiggle", "Mouth face", "At the climax", "While it goes on", "On thrusts"];
        Check($"the faces and the jiggle on thrusts are on Body now, not here ({string.Join(", ", open.Where(moved.Contains))})", !Array.Exists(moved, open.Contains));
        var inOrder = true;
        for (var i = 0; i < order.Length; i++)
            inOrder &= open.IndexOf(order[i]) >= 0 && (i == 0 || open.IndexOf(order[i]) > open.IndexOf(order[i - 1]));
        Check($"its rows go: the mode, the sounds, then under More the menu, the pace and the climax with the body's own, each sound, then the body part by part ({string.Join(", ", open)})", inOrder);
        string[] moreRows = ["Distance", "Left and right", "Mute while tabbed out", "Wetness", "Weight"];
        Check("few people need them: the sounds' distance, sides, muting, wetness and weight wait under More", !Array.Exists(moreRows, touch.Contains));
        Check($"...and are there once More is open, after the sounds ({string.Join(", ", open)})",
            Array.TrueForAll(moreRows, open.Contains) && open.IndexOf("Distance") > open.IndexOf("Moans") && open.IndexOf("Weight") > open.IndexOf("Distance"));
        Shoot("intimate-card-on", main, new Vector2(470, 2400));

        // The Cum card: the same rows on and off, grey while off.
        var cumWas = config.CumEnabled;
        config.CumEnabled = false;
        var cumOff = Rows(main);
        config.CumEnabled = true;
        Ui.AllMoreOpen = true;
        var withCum = Rows(main);
        Shoot("intimate-cum-card", main, new Vector2(470, 2600));
        var fromPenis = IntimatePanel.CumFromSeen;

        // With Pussy picked the rows under the bar are the squirt's: how far it sprays where cum has how thick it is.
        var fromWas = config.CumFrom;
        config.CumFrom = 1;
        var withSquirt = Rows(main);
        Shoot("intimate-cum-card-pussy", main, new Vector2(470, 2600));
        string[] squirtRows = ["Colour", "Amount", "Reach", "See-through", "Stays"];
        Check($"the Cum card starts on Penis, and Pussy can be picked: nothing on it waits to be made any more ({string.Join(", ", IntimatePanel.CumFrom)})",
            fromPenis == 0 && IntimatePanel.CumFromSeen == 1 && !Array.Exists(IntimatePanel.CumFrom, label => label.Contains("WIP")));
        Check($"with Pussy picked its rows are the squirt's: colour, amount, reach, see-through and how long it stays ({string.Join(", ", withSquirt)})",
            Array.TrueForAll(squirtRows, withSquirt.Contains) && !withSquirt.Contains("Thickness") && withSquirt.Count == withCum.Count);
        config.CumFrom = fromWas;
        Ui.AllMoreOpen = false;
        config.CumEnabled = cumWas;
        string[] cumRows = ["Colour", "Amount", "Thickness", "See-through", "Stays"];
        Check($"the Cum card off keeps its rows, grey as on the other cards ({string.Join(", ", cumOff.Take(6))})", cumOff.Contains("Cum") && Array.TrueForAll(cumRows, cumOff.Contains));
        Shoot("intimate-cum-card-off", main, new Vector2(470, 1000));
        Check($"the Cum card on: colour, amount, thickness, see-through and how long it stays, before the sounds ({string.Join(", ", withCum)})",
            Array.TrueForAll(cumRows, withCum.Contains) && withCum.IndexOf("Stays") < withCum.IndexOf("Volume") && withCum.IndexOf("Colour") > withCum.IndexOf("Intimate mode"));
        Shoot("intimate-tab-large", main, new Vector2(470, 2400) * 1.5f, 1.5f);
        moreOf.SetValue(panel, false);
        Shoot("intimate-tab-smallest", main, new Vector2(430, 660));
        moreOf.SetValue(panel, true);

        string[] guideRows = ["Show fit lines", "Path and dots", "Opening", "Room inside"];
        var withGuides = Rows(main);
        Check("the Intimate tab no longer has the fit lines", !Array.Exists(guideRows, withGuides.Contains));
        SetPage(settings, SettingsWindow.Page.General, "Brio Two");
        Check("...and General has no switch for them", !Rows(settings).Contains("Show fit lines"));
        SetPage(settings, SettingsWindow.Page.Tools, "Brio Two");
        var guidesWere = config.ShowGuides;
        config.ShowGuides = false;
        var toolRowsOff = Rows(settings);
        Check($"Settings, Help and fixes has the fit lines, called Show fit lines, without the developer tools; while off, only that switch: no switches that look on ({string.Join(", ", toolRowsOff)})",
            toolRowsOff.Contains("Show fit lines") && !toolRowsOff.Contains("Path and dots") && !toolRowsOff.Contains("Opening") && !toolRowsOff.Contains("Room inside"));
        Shoot("settings-tools-fit-lines-off", settings, new Vector2(800, 900));
        config.ShowGuides = true;
        var toolRows = Rows(settings);
        Check($"...switched on, a switch for each part of them, with no word of bones ({string.Join(", ", toolRows)})", Array.TrueForAll(guideRows, toolRows.Contains) && !toolRows.Contains("Path and bones"));
        Shoot("settings-tools-fit-lines", settings, new Vector2(800, 900));
        config.ShowGuides = guidesWere;
        Check("a new user has the fit lines off, with all three parts ready for when they switch them on",
            new Configuration() is { ShowGuides: false, GuidePath: true, GuideOpening: true, GuideRoom: true });

        main.Show(MainWindow.Tab.Touch);
        var onTouch = Rows(main);
        Check("the Touch tab has none of it any more", !Array.Exists(CardRows, onTouch.Contains) && !Array.Exists(PageRows, onTouch.Contains));

        var brio = Editing(game.Plugin, "Brio Two", MainWindow.Tab.Intimate);
        var others = Rows(brio);
        Check("another character's card has none of the three: it is as it was", !Array.Exists(CardRows, others.Contains) && others.Contains("Body reacts"));
        Shoot("intimate-card-others", brio, new Vector2(470, 1360));

        Check("the settings have no page for it any more", !Array.Exists(Enum.GetNames<SettingsWindow.Page>(), name => name == "Intimate"));

        SetPage(settings, SettingsWindow.Page.Keys, "Brio Two");
        Check("the Keys page has the menu's key", Rows(settings).Contains(KeyRow));
        Shoot("intimate-settings-keys", settings, new Vector2(800, 580));

        (config.IntimateKey, config.WheelKey) = (2, 2);
        Shoot("intimate-settings-keys-same-key", settings, new Vector2(800, 580));
        config.WheelKey = 0;
        main.Show(MainWindow.Tab.Intimate);
        Shoot("intimate-tab-key", main, new Vector2(470, 1560));
        config.IntimateKey = 0;

        SetPage(settings, SettingsWindow.Page.About, "Brio Two");
        Shoot("intimate-settings-about", settings, new Vector2(800, 1040));

        var edged = (mine.Sockets ?? []).FindAll(s => s != null && SurfaceRules.HasEdge(s.Template));
        main.Show(MainWindow.Tab.Intimate);
        touch = Rows(main);
        Check("a vagina or anus has a switch for opening as wide as what is in it, off as it comes, and no slider for how wide while it is off",
            edged.Count > 0 && edged.TrueForAll(s => !s.OpenToFit) && touch.Contains("As wide as what is in") && !touch.Contains("How wide"));
        edged.ForEach(s => s.OpenToFit = true);
        touch = Rows(main);
        Ui.AllMoreOpen = true;
        var widened = Rows(main);
        Ui.AllMoreOpen = false;
        Check("...switched on, it has a slider for how wide, under More", touch.Contains("As wide as what is in") && !touch.Contains("How wide") && widened.Contains("How wide"));
        Shoot("intimate-card-fit", main, new Vector2(470, 1800));
        edged.ForEach(s => s.OpenToFit = false);

        main.Show(MainWindow.Tab.Body);
        Check("Body has the face at the climax with the other faces", Rows(main) is var faces && faces.Contains("At the climax") && faces.IndexOf("At the climax") > faces.IndexOf("While it goes on"));
        mine.Climax = false;
        main.Show(MainWindow.Tab.Intimate);
        touch = Rows(main);
        main.Show(MainWindow.Tab.Body);
        Check("a body that takes no part in the climax has no row for its face on Body", touch.Contains("My climax") && !Rows(main).Contains("At the climax"));
        main.Show(MainWindow.Tab.Intimate);
        Shoot("intimate-card-no-climax", main, new Vector2(470, 1560));
        mine.Climax = true;

        config.IntimateMode = false;
        touch = Rows(main);
        Check($"the mode off: the tab keeps its rows, the body's climax rows with them, and says so (\"{IntimatePanel.StatusSeen}\")",
            Array.TrueForAll(PageRows, touch.Contains) && Array.TrueForAll(CardRows, touch.Contains) && IntimatePanel.StatusSeen == "Off.");
        Shoot("intimate-card-off", main, new Vector2(470, 1560));
        SetPage(settings, SettingsWindow.Page.Keys, "Brio Two");
        Check("the mode off: the key is still chosen on the Keys page", Rows(settings).Contains(KeyRow));
        Shoot("intimate-settings-keys-mode-off", settings, new Vector2(800, 580));
        config.IntimateMode = true;

        Theme.Snap(Palette.Intimate);
        Shoot("intimate-look-card", main, new Vector2(470, 1560));
        SetPage(settings, SettingsWindow.Page.Keys, "Brio Two");
        Shoot("intimate-look-settings-keys", settings, new Vector2(800, 580));
        Theme.Snap(Palette.Entwine);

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

        main.Show(MainWindow.Tab.Intimate);
        var asked = Rows(main);
        Check("without adult content asking for the Intimate tab shows the tab before it, Body", (MainWindow.Tab)tabOf.GetValue(main)! == MainWindow.Tab.Body && !Array.Exists(PageRows, asked.Contains));
        Shoot("intimate-no-adult-page", main, new Vector2(470, 1180));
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

    /// <summary> A moment of the real flow as the menu shows it: intimate mode begun on a made-up clock with Mira Sol. </summary>
    private static IntimateView Moment(Action<IntimateRun> then, string partner = "Mira Sol", bool paired = true)
    {
        var run = new IntimateRun { PartnerName = partner, Paired = paired }.Begin();
        then(run);
        lock (run.Gate)
            run.Fill();
        return run.View;
    }

    /// <summary> Several windows on one screen, each in the look it is given, drawn in this order. </summary>
    private static void Compose(string name, Vector2 screenSize, float scale, Action<ImDrawListPtr>? backdrop, params Placed[] windows)
    {
        (screenSize, scale) = (screenSize * Zoom, scale * Zoom);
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
                        ImGui.SetNextWindowPos(placed.At * Zoom);
                        if (placed.Size is { } size)
                            ImGui.SetNextWindowSize(size * Zoom);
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
