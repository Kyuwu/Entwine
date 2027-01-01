using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Entwine.Windows;

namespace Entwine.Preview;

internal static partial class Shots
{
    /// <summary> Every tab and page, folds shut and open: as long wherever it is scrolled to, so it never jumps back, and it stays at its end. </summary>
    private static int PagesStay()
    {
        var (passed, failed) = (0, 0);
        var say = Environment.GetEnvironmentVariable("ENTWINE_SAY") == "1";
        void Check(string name, bool ok)
        {
            if (say)
                Console.WriteLine($"{(ok ? "ok  " : "FAIL")}  {name}");
            if (ok)
            {
                passed++;
                return;
            }

            failed++;
            Console.WriteLine($"FAIL  pages stay: {name}");
        }

        var game = Populated();
        game.Config.AdultContent = true;
        game.Config.IntimateMode = true;
        game.Config.DeveloperTools = true;
        game.Animations = new PretendStage(MadeUpAnims.Tiles());
        var companions = CompanionGame(("Lina Faye", Following), ("Tali Moon", Staying), ("Companion Three", Away));
        companions.Config.AdultContent = true;

        var walk = new Walker(960, 520);
        var screen = walk.Screen;
        void Frames(Window window, Vector2 size, int count) => walk.Frames(window, size, count);
        void AllFolds(Window window, bool open) => walk.AllFolds(window, open);
        (float At, float Most, float Length) Seen(string page) => walk.Seen(page);
        void Wheel(Window window, Vector2 size, string page, Vector2 mouse, bool down, bool slow = false) => walk.Wheel(window, size, page, mouse, down, slow);

        void Page(string name, Window window, Vector2 size, string page, Vector2 mouse)
        {
            foreach (var open in new[] { false, true })
            {
                var word = $"{name}, folds {(open ? "open" : "shut")}";
                AllFolds(window, open);
                Ui.PagesSeen!.Remove(page);
                Frames(window, size, 6);
                AllFolds(window, open);
                Frames(window, size, 3);
                if (!Ui.PagesSeen.ContainsKey(page))
                {
                    Check($"{word}: the page is drawn at all", false);
                    continue;
                }

                // Slowly down and back up first: every card has been in view once, so its height is known.
                Wheel(window, size, page, mouse, down: true, slow: true);
                Wheel(window, size, page, mouse, down: false);

                // Step by step to the end: cards leave the view at the top and come into it at the bottom, and the page stays as long.
                Frames(window, size, 3);
                var (least, most, places) = (Seen(page).Length, Seen(page).Length, 1);
                for (var turn = 0; turn < 600; turn++)
                {
                    var before = Seen(page).At;
                    screen.Wheel(mouse, -0.5f);
                    Frames(window, size, 3);
                    var now = Seen(page);
                    (least, most) = (MathF.Min(least, now.Length), MathF.Max(most, now.Length));
                    places++;

                    if (MathF.Abs(now.At - before) < 0.5f)
                        break;
                }

                Wheel(window, size, page, mouse, down: false);
                screen.MoveMouse(new Vector2(-10_000f, -10_000f));
                Frames(window, size, 3);
                Ui.CardsOutOfView = true;
                Frames(window, size, 3);
                var away = Seen(page).Length;
                Ui.CardsOutOfView = false;
                Frames(window, size, 3);
                Check(FormattableString.Invariant($"{word}: as long wherever it is scrolled to ({least:0} to {most:0} px at {places} places), and with every card out of view ({away:0} px)"),
                    most - least < 1f && MathF.Abs(away - most) < 1f);

                Wheel(window, size, page, mouse, down: true);
                screen.MoveMouse(new Vector2(-10_000f, -10_000f));
                Frames(window, size, 3);
                var end = Seen(page);
                var (moved, grew) = (0f, 0f);
                for (var frame = 0; frame < 20; frame++)
                {
                    Frames(window, size, 1);
                    var now = Seen(page);
                    moved = MathF.Max(moved, MathF.Abs(now.At - end.At));
                    grew = MathF.Max(grew, MathF.Abs(now.Most - end.Most));
                }

                Check(FormattableString.Invariant($"{word}: scrolled to its end ({end.At:0} of {end.Most:0} px) it stays there (moved {moved:0.#} px, length changed {grew:0.#} px in 20 frames)"),
                    moved < 0.5f && grew < 0.5f && end.At >= end.Most - 0.5f);
                Wheel(window, size, page, mouse, down: false);
            }

            AllFolds(window, false);
        }

        var mainSize = new Vector2(470, 420);
        var mainMouse = new Vector2(250, 330);
        var main = new MainWindow(game.Plugin);
        foreach (var tab in Enum.GetValues<MainWindow.Tab>())
        {
            if (tab == MainWindow.Tab.Companions)
                continue;

            main.Show(tab);
            Page($"main window, {MainMenu.Label((MainItem)tab)}", main, mainSize, "main", mainMouse);
        }

        foreach (var (tab, topic) in TopicPlaces)
        {
            if (topic == Topic.Home)
                continue;
            ShowTopic(main, tab, topic);

            // Beside the list of voices, which scrolls by itself.
            Page($"main window, {topic}", main, mainSize, "main", topic == Topic.Sounds ? new Vector2(38f, 330f) : mainMouse);
        }

        foreach (var tab in new[] { MainWindow.Tab.Touch, MainWindow.Tab.Body })
            Page($"main window on someone else, {MainMenu.Label((MainItem)tab)}", Editing(game.Plugin, "Brio Two", tab), mainSize, "main", mainMouse);

        Page("main window, Companions, the list", CompanionsTab(companions), mainSize, "main", mainMouse);
        Page("main window, Companions, a page", CompanionsTab(companions, companions.Config.Companions![0]), mainSize, "main", mainMouse);
        var friendPage = CompanionsTab(companions);
        friendPage.ShowFriend(0);
        Page("main window, Companions, a floating friend", friendPage, mainSize, "main", mainMouse);
        var wide = new Vector2(900, 420);
        Page("main window, Companions wide, the list", CompanionsTab(companions), wide, "companions-list", new Vector2(150, 330));
        Page("main window, Companions wide, the one picked", CompanionsTab(companions), wide, "companions-details", new Vector2(700, 330));

        var settingsSize = new Vector2(800, 440);
        var settingsMouse = new Vector2(560, 330);
        foreach (var page in new[] { SettingsWindow.Page.General, SettingsWindow.Page.Pairs, SettingsWindow.Page.Keys, SettingsWindow.Page.Toys, SettingsWindow.Page.Tools, SettingsWindow.Page.About })
        {
            var settings = new SettingsWindow(game.Plugin);
            SetPage(settings, page, "Aria Vale");
            Page($"settings, {page}", settings, settingsSize, "settings", settingsMouse);
        }

        var rest = new SettingsWindow(game.Plugin);
        SetPage(rest, SettingsWindow.Page.Pairs, "Aria Vale");
        rest.ShowPerson(string.Empty, string.Empty);
        Page("settings, Pairs with the page of everyone else", rest, settingsSize, "settings", settingsMouse);

        var others = new SettingsWindow(game.Plugin);
        others.ShowSetupTools("Brio Two");
        Page("settings, Help and fixes on someone else", others, settingsSize, "settings", settingsMouse);

        // The main window's own tabs as pages of the settings, as when the user took them out of the row.
        foreach (var item in new[] { MainItem.Overview, MainItem.Touch, MainItem.Body, MainItem.Intimate, MainItem.Animations, MainItem.Companions })
        {
            var scene = item == MainItem.Companions ? companions : game;
            var asPage = new SettingsWindow(scene.Plugin);
            asPage.ShowTab(item);
            Page($"settings, {MainMenu.Label(item)} as a page", asPage, settingsSize, "settings", settingsMouse);
        }

        var editing = new SettingsWindow(game.Plugin);
        editing.ShowCharacter("Brio Two");
        Page("settings, Body as a page on someone else", editing, settingsSize, "settings", settingsMouse);

        walk.Done();
        game.Config.DeveloperTools = false;
        Console.WriteLine($"pages stay where scrolled: {passed} passed, {failed} failed");
        return failed;
    }
}
