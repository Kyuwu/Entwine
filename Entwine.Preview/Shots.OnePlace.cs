using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Entwine.Windows;

namespace Entwine.Preview;

internal static partial class Shots
{
    /// <summary> Each tab and page is in one place: a tab of the main window, or a page in the settings' list. </summary>
    private static void OnePlaceChecks(Action<string, bool> check)
    {
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        var pageOf = typeof(SettingsWindow).GetField("page", hidden)!;
        var tabOpenOf = typeof(SettingsWindow).GetField("tabOpen", hidden)!;

        var game = Populated();
        game.Config.AdultContent = true;
        game.Config.DebugSetups = true;
        game.Play(10);
        var settings = new SettingsWindow(game.Plugin);
        settings.Show(SettingsWindow.Page.General);
        var main = new MainWindow(game.Plugin);
        main.Show(MainWindow.Tab.Overview);

        string[] List()
        {
            RowsOf(settings, new Vector2(800, 700));
            return [.. SettingsWindow.ListSeen];
        }

        string[] Tabs()
        {
            RowsOf(main, new Vector2(470, 660));
            return [.. MainWindow.TabsSeen];
        }

        void Switch(MainItem item, bool on) => game.Config.MainShown = MainMenu.Switched(game.Config.MainShown, item, on);
        static string Said(string[] names) => string.Join(", ", names);

        var usual = List();
        check($"nothing chosen: the settings list their own pages, Dialogs and About ({Said(usual)})", usual.SequenceEqual(["General", "Keys", "Dialogs", "Toys", "Recording", "Help and fixes", "About"]));

        Switch(MainItem.Touch, false);
        var (without, row) = (List(), Tabs());
        check($"Touch switched off as a tab: it leaves the row ({Said(row)}) and is a page of the settings, after their own and before About ({Said(without)})",
            !row.Contains("Touch") && without.SequenceEqual(["General", "Keys", "Dialogs", "Toys", "Recording", "Help and fixes", "Touch", "About"]));

        settings.ShowTab(MainItem.Touch);
        Ui.TopicTilesSeen = [];
        RowsOf(settings, new Vector2(800, 1200));
        var tiles = Ui.TopicTilesSeen.Select(tile => tile.Name).Distinct().ToArray();
        Ui.TopicTilesSeen = null;
        check($"...and opened there it shows the tiles of Touch ({Said(tiles)})", tiles.Contains(PartsEditor.StayTile) && tiles.Contains(TopicPages.Name(Topic.TouchClicks)) && tiles.Contains(TopicPages.Name(Topic.TouchPlaces)) && (MainItem?)tabOpenOf.GetValue(settings) == MainItem.Touch);
        Shoot("settings-tab-touch", settings, new Vector2(800, 900));

        Switch(MainItem.Touch, true);
        var stays = List();
        check($"switched on again while it is the page open: it stays in the list until another is picked ({Said(stays)})", stays.Contains("Touch"));
        settings.Show(SettingsWindow.Page.General);
        var back = List();
        check($"...and is gone from the list once another is picked ({Said(back)})", back.SequenceEqual(usual));

        Switch(MainItem.Keys, true);
        var keysTab = (List(), Tabs());
        check($"Keys made a tab: it joins the row ({Said(keysTab.Item2)}) and leaves the settings' list ({Said(keysTab.Item1)})",
            keysTab.Item2.Contains("Keys") && !keysTab.Item1.Contains("Keys") && keysTab.Item1.Length == usual.Length - 1);

        Switch(MainItem.General, true);
        var own = List();
        check($"General made a tab while it is the page open: it stays until another page is picked ({Said(own)})", own.Contains("General"));
        settings.Show();
        var first = List();
        check($"the settings opened with nothing asked for: on the first page listed, not on one that is a tab now ({tabOpenOf.GetValue(settings)}; {Said(first)})",
            (MainItem?)tabOpenOf.GetValue(settings) == MainItem.Dialogs && !first.Contains("General") && first[0] == "Dialogs");
        Switch(MainItem.Dialogs, true);
        settings.Show();
        first = List();
        check($"...with that one a tab too, on the next ({pageOf.GetValue(settings)}; {Said(first)})", (SettingsWindow.Page)pageOf.GetValue(settings)! == SettingsWindow.Page.Toys && first[0] == "Toys");

        game.Config.MainShown = MainMenu.All.ToDictionary(entry => entry.Item.ToString(), _ => true);
        settings.Show();
        var none = List();
        check($"every one a tab: the settings are left with About ({Said(none)})", none.SequenceEqual(["About"]) && (SettingsWindow.Page)pageOf.GetValue(settings)! == SettingsWindow.Page.About);

        // The main window's own six off but one, and Body opened on someone else from the settings.
        game.Config.MainShown = MainMenu.All.ToDictionary(entry => entry.Item.ToString(), entry => entry.Item == MainItem.Overview);
        settings.Show(SettingsWindow.Page.General);
        var most = List();
        check($"only Overview left as a tab: the other five are pages of the settings, in their usual order ({Said(most)})",
            most.SequenceEqual(["General", "Pairs", "Keys", "Dialogs", "Toys", "Recording", "Help and fixes", "Touch", "Body", "Intimate", "Animations", "Companions", "About"]));
        Shoot("settings-tabs-as-pages", settings, new Vector2(800, 580));
        Shoot("settings-tabs-as-pages-low", settings, new Vector2(800, 420));

        settings.ShowCharacter("Brio Two");
        MainWindow.WhoSeen = string.Empty;
        RowsOf(settings, new Vector2(800, 1200));
        check($"Body opened on someone else where Body lives, in the settings: the Editing bar is there (\"{MainWindow.WhoSeen}\")",
            MainWindow.WhoSeen == MainWindow.EditingTitle("Brio Two") && (MainItem?)tabOpenOf.GetValue(settings) == MainItem.Body);
        Shoot("settings-tab-body-editing", settings, new Vector2(800, 900));

        game.Config.AdultContent = false;
        settings.ShowTab(MainItem.Intimate);
        var everyday = List();
        check($"without adult content Intimate and Toys are in neither place ({Said(everyday)})",
            !everyday.Contains("Intimate") && !everyday.Contains("Toys") && tabOpenOf.GetValue(settings) == null);
        game.Config.AdultContent = true;
    }
}
