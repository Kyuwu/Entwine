using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The main window's own menu: the bar that picks whose parts My character, Touch and Intimate show, and the tabs the user chose on the Main menu page. </summary>
internal static partial class Shots
{
    /// <summary> The main window's own tabs, without the pages of the settings a user can add as tabs. </summary>
    private static readonly MainWindow.Tab[] OwnTabs = [MainWindow.Tab.Scene, MainWindow.Tab.Companions, MainWindow.Tab.Mine, MainWindow.Tab.Touch, MainWindow.Tab.Intimate];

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
        var editingOf = typeof(MainWindow).GetField("editing", BindingFlags.NonPublic | BindingFlags.Instance)!;

        var plain = Populated();
        plain.Config.DebugSetups = false;
        plain.Play(10);
        var plainMain = new MainWindow(plain.Plugin);
        plainMain.Show(MainWindow.Tab.Mine);
        RowsOf(plainMain, new Vector2(470, 760));
        Check("with no companions and setting up by hand off there is no bar: My character is as it was", MainWindow.WhoSeen.Length == 0);
        Check("nothing chosen: the five usual tabs", MainWindow.TabsSeen.SequenceEqual(["Scene", "Companions", "My character", "Touch", "Intimate"]));

        var game = Populated();
        game.Config.DebugSetups = true;
        game.Play(10);
        var main = new MainWindow(game.Plugin);
        main.Show(MainWindow.Tab.Mine);
        RowsOf(main, new Vector2(470, 760));
        Check($"with setting up by hand on, the bar is there and picks the user's own (\"{MainWindow.WhoSeen}\")", MainWindow.WhoSeen == "Aria Vale  (me)");
        Shoot("main-who-me", main, new Vector2(470, 760));

        main.ShowCharacter("Brio Two");
        var rows = RowsOf(main, new Vector2(470, 1400)).Select(r => r.Label).ToList();
        Check($"picking Brio Two shows Brio Two on My character (\"{MainWindow.WhoSeen}\")", MainWindow.WhoSeen == "Brio Two" && (MainWindow.Tab)tabOf.GetValue(main)! == MainWindow.Tab.Mine);
        Shoot("main-who-other-mine", main, new Vector2(470, 900));

        main.Show(MainWindow.Tab.Touch);
        RowsOf(main, new Vector2(470, 1400));
        Check("the pick stays on the Touch tab", MainWindow.WhoSeen == "Brio Two");
        Shoot("main-who-other-touch", main, new Vector2(470, 900));

        main.Show(MainWindow.Tab.Intimate);
        var intimate = RowsOf(main, new Vector2(470, 1600)).Select(r => r.Label).ToList();
        Check($"on Intimate it shows only Brio Two's body, not the user's mode, sounds or shortcuts ({string.Join(", ", intimate)})",
            intimate.Contains("Body reacts") && !intimate.Contains("Intimate mode") && !intimate.Contains("Sounds"));
        Shoot("main-who-other-intimate", main, new Vector2(470, 900));

        main.ShowCharacter("Nobody Here");
        RowsOf(main, new Vector2(470, 760));
        Check("a name that cannot be set up falls back to the user's own", MainWindow.WhoSeen == "Aria Vale  (me)" && (string)editingOf.GetValue(main)! == string.Empty);

        game.Config.SetupFor("Mira Sol");
        main.ShowCharacter("Mira Sol");
        RowsOf(main, new Vector2(470, 760));
        Check($"a pair cannot be set up by hand: the switch is greyed (\"{MainWindow.WhoSeen}\", switch {MainWindow.OverrideSeen})", MainWindow.WhoSeen == "Mira Sol" && MainWindow.OverrideSeen == "off");
        Shoot("main-who-paired", main, new Vector2(470, 400));
        game.Config.SetPrefersOwn("Mira Sol", true);
        game.Assign();
        RowsOf(main, new Vector2(470, 760));
        Check($"left on from before, it can still be switched off (switch {MainWindow.OverrideSeen})", MainWindow.OverrideSeen == "on");
        Shoot("main-who-paired-left-on", main, new Vector2(470, 900));
        game.Config.SetPrefersOwn("Mira Sol", false);
        game.Assign();

        game.Config.Setups!.Add(CharacterSetup.CreateOpen("Gone Away"));
        main.ShowCharacter("Gone Away");
        RowsOf(main, new Vector2(470, 760));
        Check($"one set up before and not in the scene can be picked (\"{MainWindow.WhoSeen}\")", MainWindow.WhoSeen == "Gone Away  (not in the scene)");
        Shoot("main-who-gone", main, new Vector2(470, 520));
        game.Config.ForgetSetup("Gone Away");
        RowsOf(main, new Vector2(470, 760));
        Check("removed, it is gone from the bar and the user's own shows again", MainWindow.WhoSeen == "Aria Vale  (me)" && game.Config.SavedSetup("Gone Away") == null);

        game.Config.MainShown = new Dictionary<string, bool> { ["Companions"] = false, ["Pairs"] = true, ["Tools"] = true };
        game.Config.MainOrder = MainMenu.Moved(null, MainItem.Touch, -1);
        main.Show(MainWindow.Tab.Scene);
        RowsOf(main, new Vector2(470, 660));
        Check($"the tabs follow the menu: Companions gone, Touch before My character, Pairs and Tools at the end ({string.Join(", ", MainWindow.TabsSeen)})",
            MainWindow.TabsSeen.SequenceEqual(["Scene", "Touch", "My character", "Intimate", "Pairs", "Tools"]));
        Shoot("main-menu-custom", main, new Vector2(470, 660));

        main.Show(MainWindow.Tab.Pairs);
        var pairs = RowsOf(main, new Vector2(470, 1200)).Select(r => r.Label).ToList();
        Check($"the Pairs tab holds the Pairs page ({string.Join(", ", pairs.Take(4))})", pairs.Count > 0);
        Shoot("main-menu-pairs", main, new Vector2(470, 900));

        main.Show(MainWindow.Tab.Companions);
        RowsOf(main, new Vector2(470, 660));
        Check("a tab switched off still comes up when something asks for it, for as long as it is shown", MainWindow.TabsSeen.Contains("Companions"));
        tabOf.SetValue(main, MainWindow.Tab.Scene);
        RowsOf(main, new Vector2(470, 660));
        Check("...and is gone again once another tab is picked", !MainWindow.TabsSeen.Contains("Companions"));

        game.Config.AdultContent = false;
        main.Show(MainWindow.Tab.Intimate);
        RowsOf(main, new Vector2(470, 660));
        Check("without adult content Intimate never shows, even when asked for", !MainWindow.TabsSeen.Contains("Intimate") && (MainWindow.Tab)tabOf.GetValue(main)! != MainWindow.Tab.Intimate);
        game.Config.AdultContent = true;

        game.Config.MainShown = MainMenu.All.ToDictionary(entry => entry.Item.ToString(), _ => true);
        main.Show(MainWindow.Tab.Mine);
        Shoot("main-menu-all-470", main, new Vector2(470, 660));
        Shoot("main-menu-all-430", main, new Vector2(430, 660));
        game.Config.MainIconsOnly = true;
        Shoot("main-menu-icons", main, new Vector2(470, 660));
        game.Config.MainIconsOnly = false;

        var settings = new SettingsWindow(game.Plugin);
        SetPage(settings, SettingsWindow.Page.Menu, "Brio Two");
        Shoot("settings-menu-custom", settings, new Vector2(800, 700));
        var fresh = Populated();
        var freshSettings = new SettingsWindow(fresh.Plugin);
        SetPage(freshSettings, SettingsWindow.Page.Menu, "Brio Two");
        var menuRows = RowsOf(freshSettings, new Vector2(800, 900)).Select(r => r.Label).ToList();
        Check($"the Main menu page has its switches ({string.Join(", ", menuRows)})", menuRows.Contains("Icons only"));
        Shoot("settings-menu", freshSettings, new Vector2(800, 700));
        fresh.Config.AdultContent = false;
        Shoot("settings-menu-everyday", freshSettings, new Vector2(800, 700));

        Console.WriteLine($"the main window's menu: {passed} passed, {failed} failed");
        return failed;
    }
}
