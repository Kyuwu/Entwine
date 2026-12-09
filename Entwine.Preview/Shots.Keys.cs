using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Entwine.Companions;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary>
/// The Keys page of the settings, and that every setting is in one place: every key Entwine lets the user choose is
/// chosen there and nowhere else, and no other setting shows twice. Every tab of the main window and every page of
/// the settings is drawn, with everything on that can show a row, and the rows are counted by name.
/// </summary>
internal static partial class Shots
{
    private const int VkEscapeForCheck = 0x1B;

    /// <summary> Returns how many of the checks failed. </summary>
    private static int Keys()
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
            Console.WriteLine($"FAIL  keys: {name}");
        }

        // Everything on that brings rows with it: petting and holding, adult content, characters set up by hand, and
        // companions, one of them out.
        var game = CompanionGame(("Lina Faye", Following), ("Tali Moon", Away));
        game.Config.ActsEnabled = true;
        game.Config.AdultContent = true;
        game.Config.DebugSetups = true;

        var seen = new Dictionary<string, List<(string Label, string[]? Choices)>>();
        var main = new MainWindow(game.Plugin);
        foreach (var tab in Enum.GetValues<MainWindow.Tab>())
        {
            main.Show(tab);
            seen[$"main window, {tab}"] = RowsOf(main, new Vector2(900, 2600));
        }

        // The Companions tab also as most have it: the details under the list.
        main.Show(MainWindow.Tab.Companions);
        seen["main window, Companions at 470"] = RowsOf(main, new Vector2(470, 2600));

        var settings = new SettingsWindow(game.Plugin);
        foreach (var fold in new[] { "showPairTest", "showMeasure", "showDiagnostics" })
            typeof(SettingsWindow).GetField(fold, BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(settings, true);
        foreach (var page in Enum.GetValues<SettingsWindow.Page>())
        {
            SetPage(settings, page, "Lina Faye");
            seen[$"settings, {page}"] = RowsOf(settings, new Vector2(800, 2600));
        }

        static bool IsKey(string[]? choices) => ReferenceEquals(choices, ActInput.KeyNames) || ReferenceEquals(choices, CompanionWheel.KeyNames);

        // Since 1.1 every action has a key of the user's own choosing, each a row of its own on the Keys page, named
        // after what it does; the two held for petting and holding still pick from their list.
        var actions = Hotkeys.Actions.Select(action => action.Label).Concat(Hotkeys.Parts(true).Select(part => part.Label)).ToHashSet();
        var keys = seen["settings, Keys"];
        Check("the Keys page has the key for one hand and the one for both hands", keys.Count(row => ReferenceEquals(row.Choices, ActInput.KeyNames)) == 2);
        Check("the Keys page has the key for the companions' emote wheel", keys.Count(row => row.Label == "Emote wheel" && row.Choices == null) == 1);
        Check("the Keys page has the key for the intimate menu", keys.Count(row => row.Label == "Intimate menu" && row.Choices == null) == 1);
        Check("...and no row picks from the short list of keys from before 1.1", !keys.Any(row => ReferenceEquals(row.Choices, CompanionWheel.KeyNames)));
        Check($"the Keys page has nothing but keys ({string.Join(", ", keys.Where(row => !IsKey(row.Choices) && !actions.Contains(row.Label)).Select(row => row.Label))})",
            keys.All(row => IsKey(row.Choices) || (row.Choices == null && actions.Contains(row.Label))));
        foreach (var (where, rows) in seen)
        {
            if (where != "settings, Keys")
                Check($"{where} has no key to choose ({string.Join(", ", rows.Where(row => IsKey(row.Choices)).Select(row => row.Label))})", !rows.Any(row => IsKey(row.Choices)));
        }

        // No setting in two places. The parts of My character, the Touch tab, and another character on the Other
        // characters page are the same cards, for two characters; the Companions tab is drawn at two widths.
        static string Place(string where) => where switch
        {
            "main window, Companions at 470" => "main window, Companions",
            "main window, Mine" or "main window, Touch" or "settings, Others" => "the parts cards",
            _ => where,
        };
        // A key on the Keys page is named after what it does, so "Climax" there is the key, not the setting.
        var twice = seen.SelectMany(pair => pair.Value.Where(row => pair.Key != "settings, Keys" || !actions.Contains(row.Label))
                .Select(row => (row.Label, Where: Place(pair.Key)))).Distinct()
            .GroupBy(row => row.Label).Where(group => group.Count() > 1)
            .Select(group => $"{group.Key}: {string.Join(", ", group.Select(row => row.Where))}").ToList();
        Check($"no setting is in two places ({string.Join("; ", twice)})", twice.Count == 0);

        // Set once for every companion, so together in the settings, on the General page.
        foreach (var label in new[] { "Walk round walls", "Pairs see my companions", "Show my pairs' companions" })
            Check($"\"{label}\" is on the General page, with the other companion settings", seen["settings, General"].Any(row => row.Label == label));

        // Petting and holding is switched on the Touch card, where its row says what it is doing; its keys are on Keys.
        Check("petting and holding has no second switch in the settings", seen.All(pair => !pair.Value.Any(row => row.Label.StartsWith("Pet and hold", StringComparison.Ordinal))));

        // Entwine's own switch is at the foot of the list of pages, so the General page does not repeat it.
        Check("the General page does not repeat Entwine's own switch", !seen["settings, General"].Any(row => row.Label == "Entwine is on"));

        // Setting up other characters by hand is switched in Tools; the Other characters page only says it is on.
        Check("setting up by hand is switched in Tools only", seen.Count(pair => pair.Value.Any(row => row.Label == "Set up other characters by hand")) == 1
            && seen["settings, Tools"].Any(row => row.Label == "Set up other characters by hand"));

        // The guide lines are for plugs: without adult content their switch is gone with them.
        game.Config.AdultContent = false;
        SetPage(settings, SettingsWindow.Page.General, "Lina Faye");
        Check("without adult content there is no switch for the guide lines of plugs", !RowsOf(settings, new Vector2(800, 2600)).Any(row => row.Label == "Guide lines"));
        game.Config.AdultContent = true;

        // Keys are read from Windows itself: Dalamud gives ImGui no letters outside a text field. With a made-up
        // keyboard: Alt+E is taken as a key, only Alt+E counts as it, and a side mouse button works the same way.
        var keyboard = new HashSet<int>();
        var windowsKeys = Hotkeys.KeyHeld;
        Hotkeys.KeyHeld = keyboard.Contains;
        try
        {
            const int alt = 0x12, keyE = 0x45, mouse4 = 0x05;
            var hot = game.Plugin.Hotkeys;
            hot.Choose(Hotkeys.Sync);
            hot.Poll();
            keyboard.UnionWith([alt, keyE]);
            hot.Poll();
            var chord = hot.Of(Hotkeys.Sync);
            Check($"choosing a key takes Alt+E from the keyboard (took {Hotkeys.Words(chord)})",
                chord is { Alt: true, Ctrl: false, Shift: false, Mouse: 0 } && chord.Key == (int)ImGuiKey.E && hot.Choosing == null);
            Check("Alt+E counts as that key while held", chord != null && Hotkeys.Down(chord));
            keyboard.Remove(alt);
            Check("E alone does not", chord != null && !Hotkeys.Down(chord));

            keyboard.Clear();
            hot.Choose(Hotkeys.LineUp);
            hot.Poll();
            keyboard.Add(mouse4);
            hot.Poll();
            var side = hot.Of(Hotkeys.LineUp);
            Check($"a side mouse button can be chosen, and counts while held (took {Hotkeys.Words(side)})", side is { Mouse: 4 } && Hotkeys.Down(side));

            keyboard.Clear();
            keyboard.Add(keyE);
            hot.Choose(Hotkeys.Climax);
            hot.Poll();
            Check("a key already held as choosing starts is not taken", hot.Choosing == Hotkeys.Climax && hot.Of(Hotkeys.Climax) == null);
            keyboard.Add(VkEscapeForCheck);
            hot.Poll();
            Check("Esc stops choosing and takes nothing", hot.Choosing == null && hot.Of(Hotkeys.Climax) == null);
        }
        finally
        {
            Hotkeys.KeyHeld = windowsKeys;
            game.Config.KeyBinds?.Clear();
        }

        Console.WriteLine($"keys and settings in one place, every window: {passed} passed, {failed} failed");

        // The page itself: with a key chosen for each, with large text, at the smallest the window goes with every
        // page in its list, and without adult content.
        var shown = Populated();
        shown.Config.KeyBinds = new Dictionary<string, KeyChord>
        {
            [Hotkeys.Wheel] = Hotkeys.FromOld(1)!,
            [Hotkeys.Sync] = new KeyChord { Key = (int)ImGuiKey.E, Alt = true },
            [Hotkeys.LineUp] = new KeyChord { Mouse = 4 },
        };
        var keysPage = new SettingsWindow(shown.Plugin);
        SetPage(keysPage, SettingsWindow.Page.Keys, "Brio Two");
        Shoot("settings-keys-chosen", keysPage, new Vector2(800, 580));
        Shoot("settings-keys-large", keysPage, new Vector2(800, 580) * 1.5f, 1.5f);
        Shoot("settings-keys-smallest", keysPage, new Vector2(660, 420));
        shown.Config.AdultContent = false;
        Shoot("settings-keys-everyday", keysPage, new Vector2(660, 420));
        return failed;
    }

    /// <summary> The setting rows a window draws, by name and with the list each chooses from: a few frames, so that it has settled, and the last one counted. </summary>
    private static List<(string Label, string[]? Choices)> RowsOf(Window window, Vector2 size)
    {
        var margin = new Vector2(20, 20);
        var screen = new Screen((int)(size.X + margin.X * 2), (int)(size.Y + margin.Y * 2), fonts);
        Theme.PushIconFont = () =>
        {
            ImGui.PushFont(screen.IconFont);
            return FontPop.Instance;
        };

        var rows = new List<(string Label, string[]? Choices)>();
        try
        {
            for (var frame = 0; frame < 6; frame++)
            {
                if (frame == 5)
                    Ui.RowsSeen = rows;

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
        finally
        {
            Ui.RowsSeen = null;
        }

        return rows;
    }
}
