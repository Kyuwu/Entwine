using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The main window's own menu: the Editing bar over Body, Touch and Intimate, and the tabs the user chose in the Main window tabs fold on General. </summary>
internal static partial class Shots
{
    /// <summary> The main window's own tabs, without the pages of the settings a user can add as tabs. </summary>
    private static readonly MainWindow.Tab[] OwnTabs = [MainWindow.Tab.Overview, MainWindow.Tab.Touch, MainWindow.Tab.Body, MainWindow.Tab.Intimate, MainWindow.Tab.Companions];

    private static int MainMenuShots()
    {
        var passed = 0;
        var failed = 0;
        void Check(string name, bool ok)
        {
            if (ok)
                passed++;
            else
            {
                failed++;
                Console.WriteLine($"  FAILED: main menu: {name}");
            }
        }

        var tabOf = typeof(MainWindow).GetField("tab", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var editingOf = typeof(MainWindow).GetProperty("editing", BindingFlags.NonPublic | BindingFlags.Instance)!;

        var plain = Populated();
        plain.Config.DebugSetups = false;
        plain.Play(10);
        var plainMain = new MainWindow(plain.Plugin);
        plainMain.Show(MainWindow.Tab.Body);
        RowsOf(plainMain, new Vector2(470, 760));
        Check("nothing opened with Edit: no Editing bar, Body is the user's own", MainWindow.WhoSeen.Length == 0);
        Check($"nothing chosen: the seven usual tabs, Overview first and Pairs last ({string.Join(", ", MainWindow.TabsSeen)})", MainWindow.TabsSeen.SequenceEqual(["Overview", "Touch", "Body", "Intimate", "Animations", "Companions", "Pairs"]));
        Shoot("main-menu-usual", plainMain, new Vector2(470, 660));
        Shoot("main-menu-usual-430", plainMain, new Vector2(430, 660));

        var game = Populated();
        game.Config.DebugSetups = true;
        game.Play(10);
        var main = new MainWindow(game.Plugin);
        main.Show(MainWindow.Tab.Body);
        RowsOf(main, new Vector2(470, 760));
        Check($"with setting up by hand on there is still no picker at the top: the user's own (\"{MainWindow.WhoSeen}\")", MainWindow.WhoSeen.Length == 0);
        Shoot("main-who-me", main, new Vector2(470, 760));

        main.ShowCharacter("Brio Two");
        var rows = RowsOf(main, new Vector2(470, 1400)).Select(r => r.Label).ToList();
        Check($"Edit on Brio Two opens Body with the Editing bar (\"{MainWindow.WhoSeen}\")",
            MainWindow.WhoSeen == MainWindow.EditingTitle("Brio Two") && MainWindow.WhoSeen == "Editing Brio Two · only on your screen" && (MainWindow.Tab)tabOf.GetValue(main)! == MainWindow.Tab.Body);
        Shoot("main-who-other-mine", main, new Vector2(470, 900));

        // A click on the row of tabs only changes the tab; Show, from outside the window, goes back to the user's own.
        void PickTab(MainWindow window, MainWindow.Tab which) => tabOf.SetValue(window, which);

        PickTab(main, MainWindow.Tab.Touch);
        RowsOf(main, new Vector2(470, 1400));
        Check("the Editing bar stays on the Touch tab", MainWindow.WhoSeen == MainWindow.EditingTitle("Brio Two"));
        Shoot("main-who-other-touch", main, new Vector2(470, 900));

        var doneAt = Vector2.Zero;
        using (var doneRig = new ToolsRig(main, new Vector2(520, 960), new Vector2(20, 20), new Vector2(470, 900), 1f, Palette.Entwine))
        {
            doneRig.Frames(3);
            doneAt = MainWindow.DoneAt;
            doneRig.Click(doneAt);
            doneRig.Frames(2);
        }

        Check($"Done goes back to the user's own on the same tab (Done at {doneAt.X:F0},{doneAt.Y:F0}; bar \"{MainWindow.WhoSeen}\")",
            doneAt != Vector2.Zero && MainWindow.WhoSeen.Length == 0 && (string)editingOf.GetValue(main)! == string.Empty && (MainWindow.Tab)tabOf.GetValue(main)! == MainWindow.Tab.Touch);

        // Intimate is about the user's own rounds: a click on it ends editing somebody else, as any other tab does.
        main.ShowCharacter("Brio Two");
        RowsOf(main, new Vector2(470, 760));
        PickTab(main, MainWindow.Tab.Intimate);
        var intimate = RowsOf(main, new Vector2(470, 760)).Select(r => r.Label).ToList();
        Check($"on Intimate it is the user's own again ({string.Join(", ", intimate)})", intimate.Contains("Intimate mode") && (string)editingOf.GetValue(main)! == string.Empty);

        main.ShowCharacter("Brio Two");
        RowsOf(main, new Vector2(470, 760));
        PickTab(main, MainWindow.Tab.Overview);
        RowsOf(main, new Vector2(470, 760));
        PickTab(main, MainWindow.Tab.Body);
        RowsOf(main, new Vector2(470, 760));
        Check("leaving for Overview closes the Editing bar: back on Body it is the user's own", MainWindow.WhoSeen.Length == 0 && (string)editingOf.GetValue(main)! == string.Empty);

        main.ShowCharacter("Nobody Here");
        RowsOf(main, new Vector2(470, 760));
        Check("a name that cannot be edited opens the user's own", MainWindow.WhoSeen.Length == 0 && (string)editingOf.GetValue(main)! == string.Empty);

        game.Config.SetupFor("Mira Sol");
        main.ShowCharacter("Mira Sol");
        RowsOf(main, new Vector2(470, 760));
        Check($"a pair is never edited, even with a setup saved for them: no bar, no switch (\"{MainWindow.WhoSeen}\", switch \"{MainWindow.OverrideSeen}\")", MainWindow.WhoSeen.Length == 0 && MainWindow.OverrideSeen.Length == 0);
        Shoot("main-who-paired", main, new Vector2(470, 400));
        game.Config.SetPrefersOwn("Mira Sol", true);
        game.Assign();
        main.ShowCharacter("Mira Sol");
        RowsOf(main, new Vector2(470, 760));
        Check($"set aside from before, the pair can be opened so the switch can be turned off (switch {MainWindow.OverrideSeen})", MainWindow.OverrideSeen == "on" && MainWindow.WhoSeen == MainWindow.EditingTitle("Mira Sol"));
        Shoot("main-who-paired-left-on", main, new Vector2(470, 900));
        game.Config.SetPrefersOwn("Mira Sol", false);
        game.Assign();
        RowsOf(main, new Vector2(470, 760));
        Check("switched off, Mira Sol is a pair again and the bar closes by itself", MainWindow.WhoSeen.Length == 0 && (string)editingOf.GetValue(main)! == string.Empty);

        game.Config.Setups!.Add(CharacterSetup.CreateOpen("Gone Away"));
        main.ShowCharacter("Gone Away");
        RowsOf(main, new Vector2(470, 760));
        Check($"one set up before and not in the scene opens from Help and fixes, Edit one (\"{MainWindow.WhoSeen}\")", MainWindow.WhoSeen == MainWindow.EditingTitle("Gone Away"));
        Shoot("main-who-gone", main, new Vector2(470, 520));
        game.Config.ForgetSetup("Gone Away");
        RowsOf(main, new Vector2(470, 760));
        Check("forgotten, the bar closes and the user's own shows again", MainWindow.WhoSeen.Length == 0 && game.Config.SavedSetup("Gone Away") == null);

        var companionGame = Populated();
        companionGame.Config.DebugSetups = false;
        companionGame.Config.Companions = [new Entwine.Companions.CompanionConfig { Name = "Nova Starling" }];
        companionGame.Play(10);
        var companionMain = new MainWindow(companionGame.Plugin);
        companionMain.ShowCharacter("Nova Starling");
        RowsOf(companionMain, new Vector2(470, 900));
        Check($"a companion opens with the Editing bar, setting up by hand off, and the bar says it is your companion, not only on your screen (\"{MainWindow.WhoSeen}\")", MainWindow.WhoSeen == "Editing Nova Starling · your companion");
        Check($"a companion that is not summoned says to summon it, not to wait till it is close (\"{MainWindow.WhoNoteSeen}\")",
            companionGame.Plugin.Deformer.Find("Nova Starling") == null && MainWindow.WhoNoteSeen == MainWindow.NotOutWords && MainWindow.WhoNoteSeen == "Not out now. Summon it on Companions to see it on the body.");
        Shoot("main-editing-companion", companionMain, new Vector2(470, 900));

        // The guide and the settings open Body from outside the window: that shows the user's own, even with a companion left open with Edit.
        typeof(Plugin).GetField("mainWindow", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(companionGame.Plugin, companionMain);
        var adultWas = companionGame.Config.AdultContent;
        companionGame.Config.AdultContent = true;
        PickTab(companionMain, MainWindow.Tab.Touch);
        RowsOf(companionMain, new Vector2(470, 900));
        Check("before: the companion is still open with Edit on Touch", MainWindow.WhoSeen == MainWindow.EditingTitle("Nova Starling", companion: true));
        companionGame.Plugin.OpenMain(MainWindow.Tab.Body);
        var ownBody = new PartsEditor.BodySeen();
        PartsEditor.Seen = ownBody;
        RowsOf(companionMain, new Vector2(470, 1400));
        PartsEditor.Seen = null;
        Check($"opened from outside, Body shows the user's own: no Editing bar, the user's own role card (bar \"{MainWindow.WhoSeen}\", asked {ownBody.Asked}, card {ownBody.RoleCard})",
            MainWindow.WhoSeen.Length == 0 && (string)editingOf.GetValue(companionMain)! == string.Empty && (MainWindow.Tab)tabOf.GetValue(companionMain)! == MainWindow.Tab.Body
            && (ownBody.Asked || ownBody.RoleCard));
        companionGame.Config.AdultContent = adultWas;
        companionMain.ShowCharacter("Nova Starling");
        RowsOf(companionMain, new Vector2(470, 900));
        Check("Edit on the companion again opens it on Body", MainWindow.WhoSeen == MainWindow.EditingTitle("Nova Starling", companion: true) && (MainWindow.Tab)tabOf.GetValue(companionMain)! == MainWindow.Tab.Body);
        companionMain.ShowCharacter("Brio Two");
        RowsOf(companionMain, new Vector2(470, 760));
        Check("with setting up by hand off, someone who is not a companion cannot be edited", MainWindow.WhoSeen.Length == 0);

        game.Config.MainShown = new Dictionary<string, bool> { ["Mine"] = false, ["Pairs"] = true };
        game.Config.MainOrder = ["Scene", "Companions", "Mine", "Touch", "Intimate"];
        main.Show(MainWindow.Tab.Overview);
        RowsOf(main, new Vector2(470, 660));
        Check($"tabs saved before they were renamed keep their order and switches: Scene is Overview, Mine is Body ({string.Join(", ", MainWindow.TabsSeen)})",
            MainWindow.TabsSeen.SequenceEqual(["Overview", "Companions", "Touch", "Intimate", "Animations", "Pairs"]));
        Shoot("main-menu-from-before", main, new Vector2(470, 660));

        game.Config.MainShown = new Dictionary<string, bool> { ["Companions"] = false, ["Pairs"] = true, ["Tools"] = true };
        game.Config.MainOrder = MainMenu.Moved(null, MainItem.Body, -1);
        main.Show(MainWindow.Tab.Overview);
        RowsOf(main, new Vector2(470, 660));
        Check($"the tabs follow the menu: Companions gone, Body before Touch, Pairs and Help and fixes at the end ({string.Join(", ", MainWindow.TabsSeen)})",
            MainWindow.TabsSeen.SequenceEqual(["Overview", "Body", "Touch", "Intimate", "Animations", "Pairs", "Help and fixes"]));
        Shoot("main-menu-custom", main, new Vector2(470, 660));

        main.Show(MainWindow.Tab.Pairs);
        SettingsWindow.StageSeen = null;
        var pairs = RowsOf(main, new Vector2(470, 1200)).Select(r => r.Label).ToList();
        Check($"the Pairs tab holds the Pairs page ({SettingsWindow.StageSeen})", SettingsWindow.StageSeen != null);
        Shoot("main-menu-pairs", main, new Vector2(470, 900));

        main.Show(MainWindow.Tab.Companions);
        RowsOf(main, new Vector2(470, 660));
        Check("a tab switched off still comes up when something asks for it, for as long as it is shown", MainWindow.TabsSeen.Contains("Companions"));
        tabOf.SetValue(main, MainWindow.Tab.Overview);
        RowsOf(main, new Vector2(470, 660));
        Check("...and is gone again once another tab is picked", !MainWindow.TabsSeen.Contains("Companions"));

        game.Config.AdultContent = false;
        main.Show(MainWindow.Tab.Intimate);
        RowsOf(main, new Vector2(470, 660));
        Check("without adult content Intimate never shows, even when asked for", !MainWindow.TabsSeen.Contains("Intimate") && (MainWindow.Tab)tabOf.GetValue(main)! != MainWindow.Tab.Intimate);
        game.Config.AdultContent = true;

        game.Config.MainShown = MainMenu.All.ToDictionary(entry => entry.Item.ToString(), _ => true);
        main.Show(MainWindow.Tab.Body);
        Shoot("main-menu-all-470", main, new Vector2(470, 660));
        Shoot("main-menu-all-430", main, new Vector2(430, 660));

        var settings = new SettingsWindow(game.Plugin);
        SetPage(settings, SettingsWindow.Page.Menu, "Brio Two");
        Shoot("settings-menu-custom", settings, new Vector2(800, 1000));
        var fresh = Populated();
        var freshSettings = new SettingsWindow(fresh.Plugin);
        SetPage(freshSettings, SettingsWindow.Page.Menu, "Brio Two");
        var menuRows = RowsOf(freshSettings, new Vector2(800, 900)).Select(r => r.Label).ToList();
        Check($"the Main window tabs fold on General has a switch per tab and no Icons only switch, as narrow windows fall back to icons by themselves ({string.Join(", ", menuRows)})",
            !menuRows.Contains("Icons only") && MainMenu.All.All(entry => menuRows.Contains(entry.Label)));
        Shoot("settings-menu", freshSettings, new Vector2(800, 1000));
        fresh.Config.AdultContent = false;
        Shoot("settings-menu-everyday", freshSettings, new Vector2(800, 1000));

        TabIconChecks(Check);
        OnePlaceChecks(Check);
        ListChecks(Check);

        Console.WriteLine($"the main window's menu: {passed} passed, {failed} failed");
        return failed;
    }

    /// <summary> One icon per tab, the one meant for it, and the same one on the settings page a tab shows. </summary>
    private static void TabIconChecks(Action<string, bool> check)
    {
        var meant = new Dictionary<MainItem, Dalamud.Interface.FontAwesomeIcon>
        {
            [MainItem.Overview] = Dalamud.Interface.FontAwesomeIcon.Users,
            [MainItem.Companions] = Dalamud.Interface.FontAwesomeIcon.Walking,
            [MainItem.Body] = Dalamud.Interface.FontAwesomeIcon.User,
            [MainItem.Touch] = Dalamud.Interface.FontAwesomeIcon.HandHoldingHeart,
            [MainItem.Intimate] = Dalamud.Interface.FontAwesomeIcon.Fire,
            [MainItem.Animations] = Dalamud.Interface.FontAwesomeIcon.Film,
            [MainItem.Dialogs] = Dalamud.Interface.FontAwesomeIcon.CommentDots,
            [MainItem.Pairs] = Dalamud.Interface.FontAwesomeIcon.Handshake,
            [MainItem.Toys] = Dalamud.Interface.FontAwesomeIcon.Bolt,
            [MainItem.Keys] = Dalamud.Interface.FontAwesomeIcon.Keyboard,
            [MainItem.Tools] = Dalamud.Interface.FontAwesomeIcon.Wrench,
            [MainItem.General] = Dalamud.Interface.FontAwesomeIcon.SlidersH,
            [MainItem.Recording] = Dalamud.Interface.FontAwesomeIcon.Video,
        };
        var items = Enum.GetValues<MainItem>();
        check($"one tab icon per tab ({MainWindow.TabIcons.Length} icons, {MainMenu.All.Length} tabs)",
            MainWindow.TabIcons.Length == MainMenu.All.Length && MainMenu.All.Length == items.Length);
        var wrong = items.Where(item => !meant.TryGetValue(item, out var icon) || MainWindow.IconOf(item) != icon).ToList();
        check($"every tab shows its own icon ({(wrong.Count == 0 ? "all right" : string.Join(", ", wrong.Select(item => $"{item}: {MainWindow.IconOf(item)}")))})", wrong.Count == 0);
        check("no two tabs share an icon", MainWindow.TabIcons.Distinct().Count() == MainWindow.TabIcons.Length);

        // The settings take a page's icon and name from its tab, so the two cannot differ; what can is which page is which tab.
        var differ = new List<string>();
        foreach (var item in items)
        {
            if (SettingsWindow.PageOf(item) is { } page && SettingsWindow.ItemOf(page) != item)
                differ.Add($"{item}: page {page} is tab {SettingsWindow.ItemOf(page)}");
        }

        var own = items.Count(item => SettingsWindow.PageOf(item) != null);
        check($"a settings page and its tab are one thing: {own} pages of the settings' own, each its own tab ({(differ.Count == 0 ? "all the same" : string.Join("; ", differ))})",
            differ.Count == 0 && own == 6 && SettingsWindow.ItemOf(SettingsWindow.Page.About) == null && SettingsWindow.ItemOf(SettingsWindow.Page.Menu) == MainItem.General);
    }
}
