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
        game.Config.AdultContent = true;
        game.Config.DebugSetups = true;

        var seen = new Dictionary<string, List<(string Label, string[]? Choices)>>();
        var main = new MainWindow(game.Plugin);
        foreach (var tab in OwnTabs)
        {
            main.Show(tab);
            Ui.AllMoreOpen = tab is MainWindow.Tab.Touch or MainWindow.Tab.Companions;
            seen[$"main window, {tab}"] = RowsOf(main, new Vector2(900, 2600));
            Ui.AllMoreOpen = false;
        }

        main.Show(MainWindow.Tab.Companions);
        Ui.AllMoreOpen = true;
        seen["main window, Companions at 470"] = RowsOf(main, new Vector2(470, 2600));
        Ui.AllMoreOpen = false;

        var settings = new SettingsWindow(game.Plugin);
        game.Config.DeveloperTools = false;
        SetPage(settings, SettingsWindow.Page.Tools, "Lina Faye");
        var helpRows = RowsOf(settings, new Vector2(800, 2600));
        Check($"Help and fixes, Developer tools off: the scene and the log, the backup, the fit lines and the switch, nothing set up by hand ({string.Join(", ", helpRows.Select(row => row.Label))})",
            helpRows.Any(row => row.Label == "Developer tools") && !helpRows.Any(row => row.Label == "Set up other characters by hand"));

        game.Config.DeveloperTools = true;
        foreach (var fold in new[] { "showPairTest", "showMeasure", "showDiagnostics" })
            typeof(SettingsWindow).GetField(fold, BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(settings, true);
        foreach (var page in Enum.GetValues<SettingsWindow.Page>())
        {
            if (page == SettingsWindow.Page.Menu)
                continue;
            SetPage(settings, page, "Lina Faye");
            seen[$"settings, {page}"] = RowsOf(settings, new Vector2(800, 2600));
            if (page != SettingsWindow.Page.Pairs)
                continue;

            // The switches of this page are behind its cog, and are no usual rows.
            var pairs = SettingsWindow.PairsNow = new();
            View(settings, "How");
            RowsOf(settings, new Vector2(800, 580));
            var switches = pairs.At.Keys.Where(label => label.StartsWith("Others", StringComparison.Ordinal)).ToList();
            seen[$"settings, {page}"].AddRange(switches.Select(label => (label, (string[]?)null)));
            Check($"Pairs has its two switches behind the cog ({string.Join(", ", switches)})", switches.Count == 2);
            settings.ShowPairList();
            SettingsWindow.PairsNow = null;
        }

        SetPage(settings, SettingsWindow.Page.Menu, "Lina Faye");
        var menuRows = RowsOf(settings, new Vector2(800, 2600));
        Check("the old Main menu page opens General with the main window's tabs folded open",
            (SettingsWindow.Page)typeof(SettingsWindow).GetField("page", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(settings)! == SettingsWindow.Page.General
            && menuRows.Any(row => row.Label == "Adult content (18+)") && MainMenu.All.All(entry => menuRows.Any(row => row.Label == entry.Label)));
        game.Config.DeveloperTools = false;

        static bool IsKey(string[]? choices) => ReferenceEquals(choices, ActInput.KeyNames) || ReferenceEquals(choices, CompanionWheel.KeyNames);

        var actions = Hotkeys.Actions.Concat(Hotkeys.Roles).Select(action => action.Label).Concat(Hotkeys.Parts(true).Select(Hotkeys.PartLabel)).ToHashSet();
        var keyLabels = seen["settings, Keys"].Select(row => row.Label).ToList();
        Check($"the Keys page names the mouth and the tongue as Body does, and has What I do under My parts ({string.Join(", ", keyLabels.Where(label => label.StartsWith("What I do", StringComparison.Ordinal) || label is "Penis in my mouth" or "My tongue in them" or "Mouth" or "Tongue"))})",
            keyLabels.Contains("Penis in my mouth") && keyLabels.Contains("My tongue in them") && !keyLabels.Contains("Mouth") && !keyLabels.Contains("Tongue")
            && Hotkeys.Roles.All(role => keyLabels.Contains(role.Label)) && keyLabels.Contains("End the round") && !keyLabels.Contains("Leave intimate mode"));
        var keys = seen["settings, Keys"];
        Check("the Keys page has the key for one hand, the one for both hands and the one that makes a hold stay", keys.Count(row => ReferenceEquals(row.Choices, ActInput.KeyNames)) == 3 && keys.Any(row => row.Label == "Hold stays"));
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
            "main window, Body" or "main window, Touch" or "main window, Intimate" or "settings, Others" => "the parts cards",
            _ => where,
        };
        var twice = seen.SelectMany(pair => pair.Value.Where(row => pair.Key != "settings, Keys" || !actions.Contains(row.Label))
                .Select(row => (row.Label, Where: Place(pair.Key)))).Distinct()
            .GroupBy(row => row.Label).Where(group => group.Count() > 1)
            .Select(group => $"{group.Key}: {string.Join(", ", group.Select(row => row.Where))}").ToList();
        Check($"no setting is in two places ({string.Join("; ", twice)})", twice.Count == 0);

        foreach (var label in new[] { "Walk round walls", "My pairs' companions" })
            Check($"\"{label}\" is on the Companions tab, with the companions, and no more in General", seen["main window, Companions"].Any(row => row.Label == label) && !seen["settings, General"].Any(row => row.Label == label));

        Check($"\"{PartsEditor.MarksRowLabel}\" is on the Touch tab, under More, and no more in General",
            seen["main window, Touch"].Any(row => row.Label == PartsEditor.MarksRowLabel) && !seen.Any(pair => pair.Key.StartsWith("settings", StringComparison.Ordinal) && pair.Value.Any(row => row.Label == PartsEditor.MarksRowLabel)));

        Check("petting and holding has no second switch in the settings, only its key on the Keys page (Pet and hold without holding a key)",
            seen.All(pair => !pair.Value.Any(row => row.Label.StartsWith("Pet and hold", StringComparison.Ordinal) && !(pair.Key == "settings, Keys" && actions.Contains(row.Label))))
            && keys.Count(row => row.Label == "Pet and hold without holding a key (on/off)" && row.Choices == null) == 1);

        Check("the General page does not repeat Entwine's own switch", !seen["settings, General"].Any(row => row.Label == "Entwine is on"));

        Check("setting up by hand is switched in Help and fixes only, behind Developer tools", seen.Count(pair => pair.Value.Any(row => row.Label == "Set up other characters by hand")) == 1
            && seen["settings, Tools"].Any(row => row.Label == "Set up other characters by hand"));

        game.Config.AdultContent = false;
        SetPage(settings, SettingsWindow.Page.General, "Lina Faye");
        Check("without adult content there is no switch for the fit lines of plugs", !RowsOf(settings, new Vector2(800, 2600)).Any(row => row.Label is "Show fit lines" or "Guide lines"));
        SetPage(settings, SettingsWindow.Page.Tools, "Lina Faye");
        Check("...not in Help and fixes either", !RowsOf(settings, new Vector2(800, 2600)).Any(row => row.Label is "Show fit lines" or "Path and bones" or "Path and dots"));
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
