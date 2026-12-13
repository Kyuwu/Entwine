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

/// <summary> The Keys page of the settings, and that every setting is in one place. </summary>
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

        static string Place(string where) => where switch
        {
            "main window, Companions at 470" => "main window, Companions",
            "main window, Mine" or "main window, Touch" or "main window, Intimate" or "settings, Others" => "the parts cards",
            _ => where,
        };
        var twice = seen.SelectMany(pair => pair.Value.Where(row => pair.Key != "settings, Keys" || !actions.Contains(row.Label))
                .Select(row => (row.Label, Where: Place(pair.Key)))).Distinct()
            .GroupBy(row => row.Label).Where(group => group.Count() > 1)
            .Select(group => $"{group.Key}: {string.Join(", ", group.Select(row => row.Where))}").ToList();
        Check($"no setting is in two places ({string.Join("; ", twice)})", twice.Count == 0);

        foreach (var label in new[] { "Walk round walls", "Pairs see my companions", "Show my pairs' companions" })
            Check($"\"{label}\" is on the General page, with the other companion settings", seen["settings, General"].Any(row => row.Label == label));

        Check("petting and holding has no second switch in the settings", seen.All(pair => !pair.Value.Any(row => row.Label.StartsWith("Pet and hold", StringComparison.Ordinal))));

        Check("the General page does not repeat Entwine's own switch", !seen["settings, General"].Any(row => row.Label == "Entwine is on"));

        Check("setting up by hand is switched in Tools only", seen.Count(pair => pair.Value.Any(row => row.Label == "Set up other characters by hand")) == 1
            && seen["settings, Tools"].Any(row => row.Label == "Set up other characters by hand"));

        game.Config.AdultContent = false;
        SetPage(settings, SettingsWindow.Page.General, "Lina Faye");
        Check("without adult content there is no switch for the guide lines of plugs", !RowsOf(settings, new Vector2(800, 2600)).Any(row => row.Label == "Guide lines"));
        game.Config.AdultContent = true;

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
