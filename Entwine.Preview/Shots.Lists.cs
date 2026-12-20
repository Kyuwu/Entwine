using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Entwine.Companions;
using Entwine.Windows;

namespace Entwine.Preview;

internal static partial class Shots
{
    /// <summary> Long lists stay short: the pairs come a page at a time. And a companion that is a copy of the user says its look is synced. </summary>
    private static void ListChecks(Action<string, bool> check)
    {
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        var game = Populated();
        game.Config.PairingEnabled = true;
        var few = (game.Config.Links ?? []).Count(link => !link.Auto);
        var settings = new SettingsWindow(game.Plugin);
        SetPage(settings, SettingsWindow.Page.Pairs, "Aria Vale");
        Ui.PagerSeen = string.Empty;
        RowsOf(settings, new Vector2(800, 900));
        check($"the foot of the settings' side menu is the way to the Discord (\"{SettingsWindow.FootSeen}\", {SettingsWindow.DiscordUrl}), not a second main switch",
            SettingsWindow.FootSeen == SettingsWindow.DiscordLabel && SettingsWindow.DiscordUrl.StartsWith("https://discord.gg/", StringComparison.Ordinal));
        check($"a few pairs ({few}): all of them on the list, with no page turner (\"{Ui.PagerSeen}\")", SettingsWindow.PairRowsSeen.Count == few && Ui.PagerSeen.Length == 0);

        for (var i = 1; i <= 23; i++)
            game.Paired($"Pair {i:00} Test", 40, i % 2 == 0 ? "Twintania" : "Phoenix");
        var all = few + 23;
        RowsOf(settings, new Vector2(800, 900));
        check($"{all} pairs: the list shows {SettingsWindow.PairsPerPage} of them and a page turner under them (\"{Ui.PagerSeen}\"; {string.Join(", ", SettingsWindow.PairRowsSeen.Take(3))}...)",
            SettingsWindow.PairRowsSeen.Count == SettingsWindow.PairsPerPage && Ui.PagerSeen == $"1 to {SettingsWindow.PairsPerPage} of {all}");
        Shoot("settings-pairs-pages", settings, new Vector2(800, 760));

        typeof(SettingsWindow).GetField("pairsPage", hidden)!.SetValue(settings, 99);
        RowsOf(settings, new Vector2(800, 900));
        var lastFrom = (all - 1) / SettingsWindow.PairsPerPage * SettingsWindow.PairsPerPage;
        check($"a page past the end is the last page, with what is left (\"{Ui.PagerSeen}\", {SettingsWindow.PairRowsSeen.Count} rows)",
            Ui.PagerSeen == $"{lastFrom + 1} to {all} of {all}" && SettingsWindow.PairRowsSeen.Count == all - lastFrom);

        typeof(SettingsWindow).GetField("pairsFind", hidden)!.SetValue(settings, "pair 07");
        Ui.PagerSeen = string.Empty;
        RowsOf(settings, new Vector2(800, 900));
        check($"the box finds one by name, capitals or not ({string.Join(", ", SettingsWindow.PairRowsSeen)}), and one row needs no page turner",
            SettingsWindow.PairRowsSeen.SequenceEqual(["Pair 07 Test"]) && Ui.PagerSeen.Length == 0);
        typeof(SettingsWindow).GetField("pairsFind", hidden)!.SetValue(settings, "phoenix");
        RowsOf(settings, new Vector2(800, 900));
        check($"...and by world ({SettingsWindow.PairRowsSeen.Count} rows, \"{Ui.PagerSeen}\")", SettingsWindow.PairRowsSeen.Count == SettingsWindow.PairsPerPage && Ui.PagerSeen == $"1 to {SettingsWindow.PairsPerPage} of 12");

        // The chip beside a companion's state.
        List<(string Name, string Pill, string Synced)> Rows(FakeGame scene, float width = 620f)
        {
            MainWindow.CompanionPillsSeen = [];
            RowsOf(CompanionsTab(scene), new Vector2(width, 700));
            var rows = MainWindow.CompanionPillsSeen;
            MainWindow.CompanionPillsSeen = null;
            return rows.Skip(Math.Max(0, rows.Count - 3)).ToList();
        }

        var companions = CompanionGame(("Lina Faye", Following), ("Tali Moon", Following), ("Companion Three", Away));
        companions.Config.PairingEnabled = true;
        var kept = companions.Config.Companions!;
        (kept[0].Look, kept[1].Look, kept[2].Look) = (CompanionLook.Me, CompanionLook.Design, CompanionLook.Me);
        var none = Rows(companions);
        check($"no sync plugin: the ones that are out say \"{MainWindow.VanillaPill}\", as their pairs see them without mods ({string.Join(", ", none.Select(row => $"{row.Name} {row.Pill} {row.Synced}"))})",
            none.Count == 3 && none[0].Synced == MainWindow.VanillaPill && none[1].Synced == MainWindow.VanillaPill && none[2].Synced.Length == 0);

        companions.SyncPlugins[Pairing.SyncPlugins.Known[0].Function] = () => new List<nint>();
        Pairing.SyncPlugins.AskEvery = TimeSpan.Zero;
        var with = Rows(companions);
        check($"with a sync plugin: the one that is a copy of me and out says \"{MainWindow.SyncedPill}\" after its state; a design says \"{MainWindow.VanillaPill}\", and one that is away says nothing "
              + $"({string.Join(", ", with.Select(row => $"{row.Name} {row.Pill} {row.Synced}"))})",
            with.Count == 3 && with[0] is { Pill: "following", Synced: MainWindow.SyncedPill } && with[1].Synced == MainWindow.VanillaPill && with[2].Synced.Length == 0);
        Shoot("companions-look-synced", CompanionsTab(companions), new Vector2(620, 440));
        var narrow = Rows(companions, 470f);
        check($"at the main window's usual width the chips are one word each, and still there ({string.Join(", ", narrow.Select(row => $"{row.Name} {row.Pill} {row.Synced}"))})",
            narrow.Count == 3 && narrow[0].Synced == MainWindow.SyncedShort && narrow[1].Synced == MainWindow.VanillaShort && narrow[2].Synced.Length == 0);
        Shoot("companions-look-synced-470", CompanionsTab(companions), new Vector2(470, 440));

        companions.Config.PairingEnabled = false;
        var off = Rows(companions);
        check("with pairing off nothing goes to anyone, so there is no such chip", off.All(row => row.Synced.Length == 0));
        Pairing.SyncPlugins.AskEvery = TimeSpan.FromSeconds(3);
    }
}
