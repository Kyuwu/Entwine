using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text.RegularExpressions;
using Entwine.Pairing;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The Pairs page as a new player sees it, and "What's new" with adult content off. </summary>
internal static partial class Shots
{
    private static int settingsPagesFailed;

    private static void SettingsCheck(string name, bool ok)
    {
        if (ok)
        {
            Console.WriteLine($"ok    settings: {name}");
            return;
        }

        settingsPagesFailed++;
        Console.WriteLine($"FAIL  settings: {name}");
    }

    private static readonly string[] PairPills = ["Ready", "Nearby", "Not nearby", "Off", "Paused", "Resting", "problem", "other character", "logged out", "sent", "received"];

    /// <summary> On a game with pairing on and three pairs, one of them close: the list, what is behind the cog, the remove question on a pair's card, the server and the page while off. </summary>
    private static void PairsPageChecks(FakeGame game, SettingsWindow settings)
    {
        var size = new Vector2(800, 640);
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        void Set(string field, object? value) => typeof(SettingsWindow).GetField(field, flags)!.SetValue(settings, value);
        var now = SettingsWindow.PairsNow = new();
        bool Has(string what) => now.At.ContainsKey(what);

        RowsOf(settings, size);
        SettingsCheck($"Pairs: on By asking, the pairs at the left and whoever is clicked in the game on the card; the other ways to pair wait behind the cog ({SettingsWindow.StageSeen}; {string.Join(", ", SettingsWindow.PairRowsSeen)}; {now.View} {now.Title})",
            SettingsWindow.StageSeen == PairStage.ByHand && now is { Head: "Pairing is on", Line: "By asking", View: "Add", Title: "Brio Two" } && SettingsWindow.PairRowsSeen.Count == 3 && Has("cog") && !Has("Others may ask me") && !Has("Others can find me"));

        var pills = SettingsWindow.PairPillsSeen.ToList();
        SettingsCheck($"Pairs: every pair has one of the plain states, and the one close by is Ready ({string.Join(", ", pills)})",
            pills.Count == (game.Config.Links ?? []).Count && pills.All(pill => PairPills.Contains(pill)) && pills.Contains("Ready"));

        View(settings, "See");
        RowsOf(settings, size);
        var online = (string)typeof(SettingsWindow).GetField("onlineText", flags)!.GetValue(settings)!;
        SettingsCheck($"Pairs: the online count is a sentence under What others can see (\"{online}\")", online == $"{game.Pairing.Online} people have pairing on right now.");

        View(settings, "Add");
        RowsOf(settings, size);
        SettingsCheck("Pairs: with pair requests on, no line says they are off", !SettingsWindow.RequestsOffShown);
        game.Config.AcceptPairRequests = false;
        Shoot("settings-pairs-requests-off", settings, size);
        SettingsCheck("Pairs: with pair requests off, Add a friend says that friends can't ask you, with the way to let them", SettingsWindow.RequestsOffShown && Has("Let them ask"));
        game.Config.AcceptPairRequests = true;

        View(settings, "How");
        Shoot("settings-pairs-how", settings, size);
        SettingsCheck($"Pairs: behind the cog are who may ask and being found, and pairing through a sync plugin is a step, no switch ({string.Join(", ", now.At.Keys)})",
            Has("Others may ask me") && Has("Others can find me") && Has("Synced people too") && !now.At.Keys.Any(key => key.StartsWith("Auto", StringComparison.Ordinal)));

        var first = (game.Config.Links ?? []).First(link => !link.Auto);
        settings.ShowPerson(first.Mine, first.Identity);
        RowsOf(settings, size);
        Set("removeArmed", first);
        Set("removeArmedAt", Environment.TickCount64 + 60_000);
        Shoot("settings-pairs-remove-asked", settings, size);
        SettingsCheck($"Pairs: one click on the bin only asks (\"{SettingsWindow.PersonPageSeen?.First}\"); the pair is still there", (game.Config.Links ?? []).Contains(first) && SettingsWindow.PersonPageSeen?.First == "Click again to remove Mira.");
        settings.ShowPairList();

        View(settings, "See");
        Shoot("settings-pairs-privacy", settings, new Vector2(800, 1000));
        SettingsCheck("Pairs: with Entwine's own server the address waits behind Use another server", Has("Use another server") && !(bool)typeof(SettingsWindow).GetField("showAddress", flags)!.GetValue(settings)!);
        Set("showAddress", true);
        Shoot("settings-pairs-privacy-address", settings, new Vector2(800, 1000));
        SettingsCheck("Pairs: ...and once pressed the box is there instead", !Has("Use another server"));
        Set("showAddress", false);
        settings.ShowPairList();

        game.Config.PairingEnabled = false;
        game.PairingTick(300);
        RowsOf(settings, size);
        pills = SettingsWindow.PairPillsSeen.ToList();
        SettingsCheck($"Pairs, off: every pair is Off ({string.Join(", ", pills)})", pills.Count > 0 && pills.All(pill => pill == "Off"));
        SettingsCheck($"Pairs, off: nothing asks the server ({game.Pairing.State})", game.Pairing.State == MailboxState.Off);
        Shoot("settings-pairs-off", settings, size);

        // A click in the bar picks a step, and with it pairing is on.
        View(settings, "How");
        RowsOf(settings, size);
        Vector2 StageAt(PairStage stage) => new Vector2(20, 20) + (Ui.StagesSeen[(int)stage - 1] - new Vector2(20, 20)) / Zoom;
        hoverNext = StageAt(PairStage.AutoAsk);
        Shoot("settings-pairs-stage-hover", settings, size);
        SettingsCheck($"Pairs: the mouse over a step picks nothing ({game.Config.Stage})", game.Config.Stage == PairStage.Off);
        Shoot("settings-pairs-stage-auto", settings, size, 1f, StageAt(PairStage.AutoAsk));
        SettingsCheck($"Pairs: a click on the second step picks Synced people too ({game.Config.Stage}), three steps in all", game.Config.Stage == PairStage.AutoAsk && Ui.StagesSeen.Count == 3);
        Shoot("settings-pairs-stage-by-hand", settings, size, 1f, StageAt(PairStage.ByHand));
        SettingsCheck($"Pairs: and one on the first By asking ({game.Config.Stage})", game.Config is { Stage: PairStage.ByHand, PairingEnabled: true, AutoPair: false });
        settings.ShowPairList();
        SettingsWindow.PairsNow = null;
        game.PairingTick(700);
    }

    /// <summary> Words that only belong in what adult content shows, as the changelog's own check has them. </summary>
    private static readonly Regex AdultOnly = new(
        @"\b(cum|penis|vagina|anus|plugs?|sockets?|climax|intimate|moans?|toys?|nsfw|sex|crotch|balls|build-up|bulges?|mouth|strap|gags?|thrust|ahegao)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary> "What's new" with every version open, with adult content off and on: what it draws, and the line on what it hid. </summary>
    private static int WhatsNewAdult(IReadOnlyList<ChangelogVersion> all)
    {
        var before = settingsPagesFailed;
        ChangelogWindow AllOpen(bool adult)
        {
            var game = new FakeGame();
            game.LogIn("Aria Vale");
            game.Config.AdultContent = adult;
            game.Config.LastSeenVersion = all[0].Number;
            var window = new ChangelogWindow(game.Plugin);
            window.Show();
            var open = (HashSet<string>)typeof(ChangelogWindow).GetField("open", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;
            foreach (var version in all)
                open.Add(version.Number);
            return window;
        }

        var hiding = all.Count(version => version.AdultCount() > 0);
        var off = AllOpen(adult: false);
        Shoot("changelog-adult-off", off, WhatsNewSize);
        var seen = ChangelogWindow.TextSeen.ToList();
        var slips = seen.Where(text => AdultOnly.IsMatch(text)).Select(text => AdultOnly.Match(text).Value).Distinct().ToList();
        SettingsCheck($"what's new, adult off: none of the {seen.Count} lines it draws is for adults ({string.Join(", ", slips)})", slips.Count == 0 && seen.Count > 0);
        var said = seen.Count(text => IsHiddenLine(text));
        SettingsCheck($"what's new, adult off: each of the {hiding} versions with adult changes says how many it hid ({said})", said == hiding);
        var newest = all.First(version => version.AdultCount() > 0);
        SettingsCheck($"what's new, adult off: {newest.Number} says \"{AdultHidden(newest.AdultCount())}\"", seen.Contains(AdultHidden(newest.AdultCount())));
        SettingsCheck($"what's new, adult off: the plain taglines are shown ({all.Count(version => version.SafeTagline != null)} versions have one)",
            all.Where(version => version.SafeTagline != null).All(version => seen.Contains(version.SafeTagline!) && !seen.Contains(version.Tagline)));

        var gone = all.FirstOrDefault(version => version.Sections is { Count: > 0 } && version.Sections.All(section => section.Adult));
        if (gone != null)
        {
            var only = AllOpen(adult: false);
            var open = (HashSet<string>)typeof(ChangelogWindow).GetField("open", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(only)!;
            open.Clear();
            open.Add(gone.Number);
            Shoot("changelog-adult-off-all-hidden", only, WhatsNewSize, 1f, new Vector2(340, 112));
        }

        var mixed = all.FirstOrDefault(version => version.Number == "1.4.0.0");
        if (mixed != null)
        {
            foreach (var adult in new[] { false, true })
            {
                var one = AllOpen(adult);
                var open = (HashSet<string>)typeof(ChangelogWindow).GetField("open", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(one)!;
                open.Clear();
                open.Add(mixed.Number);
                Shoot(adult ? "changelog-mixed-adult-on" : "changelog-mixed-adult-off", one, WhatsNewSize with { Y = 1000 });
                var titles = (mixed.Sections ?? []).Where(section => adult || !section.Adult).Select(section => section.Title).Distinct().ToList();
                SettingsCheck($"what's new, adult {(adult ? "on" : "off")}: a section split in two shows under one title ({string.Join(", ", titles)})",
                    titles.All(title => ChangelogWindow.TextSeen.Count(text => text == title) == 1));
            }
        }

        var on = AllOpen(adult: true);
        Shoot("changelog-adult-on", on, WhatsNewSize);
        seen = ChangelogWindow.TextSeen.ToList();
        SettingsCheck("what's new, adult on: everything shows, the full taglines too, and nothing says it is hidden",
            !seen.Any(text => IsHiddenLine(text)) && all.All(version => seen.Contains(version.Tagline))
            && all.SelectMany(version => version.Sections ?? []).Where(section => section.Adult).SelectMany(section => section.Items).All(seen.Contains));

        return settingsPagesFailed - before;
    }

    private static bool IsHiddenLine(string text) => Regex.IsMatch(text, @"^[0-9]+ adult changes? hidden\.$");

    private static string AdultHidden(int count) => count == 1 ? "1 adult change hidden." : $"{count} adult changes hidden.";
}
