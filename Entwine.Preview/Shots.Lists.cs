using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Companions;
using Entwine.Windows;

namespace Entwine.Preview;

internal static partial class Shots
{
    /// <summary> A long list scrolls by itself, and the page stays as it is. And a companion that is a copy of the user says its look is synced. </summary>
    private static void ListChecks(Action<string, bool> check)
    {
        var game = Populated();
        game.Config.PairingEnabled = true;
        for (var i = (game.Config.Links ?? []).Count; i < 3; i++)
            game.Paired($"Friend {i} Test", 40, "Phoenix");
        var few = game.Config.Links!.Count;
        var settings = new SettingsWindow(game.Plugin);
        SetPage(settings, SettingsWindow.Page.Pairs, "Aria Vale");
        var now = SettingsWindow.PairsNow = new();
        RowsOf(settings, new Vector2(800, 580));
        check($"the foot of the settings' side menu is the way to the Discord (\"{SettingsWindow.FootSeen}\", {SettingsWindow.DiscordUrl}), not a second main switch",
            SettingsWindow.FootSeen == SettingsWindow.DiscordLabel && SettingsWindow.DiscordUrl.StartsWith("https://discord.gg/", StringComparison.Ordinal));
        check($"a few pairs ({few}): all of them on the list, and nothing to look for one with", SettingsWindow.PairRowsSeen.Count == few && !now.At.ContainsKey("find"));

        for (var i = 1; i <= 23; i++)
            game.Paired($"Pair {i:00} Test", 40, i % 2 == 0 ? "Twintania" : "Phoenix");
        var all = few + 23;
        var rig = new PairRig(settings, new Vector2(800, 580));
        check($"{all} pairs: all of them on one list, which scrolls by itself, with no page turner ({SettingsWindow.PairRowsSeen.Count}, {rig.Scroll("pairlist").Most:0} px)",
            SettingsWindow.PairRowsSeen.Count == all && rig.Scroll("pairlist").Most > 0f && rig.Scroll("settings").Most == 0f && now.At.ContainsKey("find"));
        rig.Save("settings-pairs-many");
        var (lastAt, away) = (now.Rows[^1].At.Y, now.Rows.First(row => row.Group == "Away").At);
        rig.Wheel(away, -40f);
        check($"...and turned to its end the last one is in view ({now.Rows[^1].Name}, {lastAt:0} to {now.Rows[^1].At.Y:0})", lastAt > 600f && now.Rows[^1].At.Y < 590f);
        rig.Wheel(away, 40f);

        Put(settings, "findOpen", true);
        Put(settings, "pairsFind", "pair 07");
        rig.Frames(2);
        check($"the box finds one by name, capitals or not ({string.Join(", ", SettingsWindow.PairRowsSeen)})", SettingsWindow.PairRowsSeen.SequenceEqual(["Pair 07 Test"]));
        Put(settings, "pairsFind", "twintania");
        rig.Frames(2);
        check($"...and by world ({SettingsWindow.PairRowsSeen.Count} rows)", SettingsWindow.PairRowsSeen.Count == game.Config.Links!.Count(link => link.World == "Twintania"));
        PairRig.Done();
        SettingsWindow.PairsNow = null;

        // What a companion's page says of what its pairs see.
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
            with.Count == 3 && with[0] is { Pill: "follows you", Synced: MainWindow.SyncedPill } && with[1].Synced == MainWindow.VanillaPill && with[2].Synced.Length == 0);
        Shoot("companions-look-synced", CompanionsTab(companions), new Vector2(620, 440));
        Shoot("companions-look-synced-470", CompanionsTab(companions), new Vector2(470, 440));

        companions.Config.PairingEnabled = false;
        var off = Rows(companions);
        check("with pairing off nothing goes to anyone, so there is no such chip", off.All(row => row.Synced.Length == 0));
        Pairing.SyncPlugins.AskEvery = TimeSpan.FromSeconds(3);
    }
}
