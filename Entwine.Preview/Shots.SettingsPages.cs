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

    private static readonly string[] PairPills = ["Ready", "Nearby", "Not nearby", "Paused", "Resting", "problem", "other character", "logged out", "sent", "received"];

    /// <summary> On a game with pairing on and three pairs, one of them close: the folds, the pills, the remove question, the mailbox and the page while off. </summary>
    private static void PairsPageChecks(FakeGame game, SettingsWindow settings)
    {
        var size = new Vector2(800, 640);
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        void Set(string field, object? value) => typeof(SettingsWindow).GetField(field, flags)!.SetValue(settings, value);

        var rows = RowsOf(settings, new Vector2(800, 1600)).Select(row => row.Label).ToList();
        SettingsCheck($"Pairs: the stages on By hand, then Pair with someone and Your pairs; the other ways to pair are folded away ({SettingsWindow.StageSeen}; {string.Join(", ", rows)})",
            SettingsWindow.StageSeen == PairStage.ByHand && !rows.Contains("Accept pair requests") && !rows.Contains("Let nearby Entwine users find me"));

        var pills = SettingsWindow.PairPillsSeen.ToList();
        SettingsCheck($"Pairs: every pair has one of the plain pills, and the one close by is Ready ({string.Join(", ", pills)})",
            pills.Count == (game.Config.Links ?? []).Count(link => !link.Auto) && pills.All(pill => PairPills.Contains(pill)) && pills.Contains("Ready"));

        var online = (string)typeof(SettingsWindow).GetField("onlineText", flags)!.GetValue(settings)!;
        SettingsCheck($"Pairs: the online count is a sentence on this page (\"{online}\")", online == $"{game.Pairing.Online} people have pairing on right now.");

        SettingsCheck("Pairs: with pair requests on, no line says they are off", !SettingsWindow.RequestsOffShown);
        game.Config.AcceptPairRequests = false;
        Shoot("settings-pairs-requests-off", settings, size);
        SettingsCheck("Pairs: with pair requests off (the fold shut), a line under the stages says friends can't ask you", SettingsWindow.RequestsOffShown);
        game.Config.AcceptPairRequests = true;
        RowsOf(settings, new Vector2(800, 1600));

        Set("showMoreWays", true);
        rows = RowsOf(settings, new Vector2(800, 1600)).Select(row => row.Label).ToList();
        SettingsCheck("Pairs: More ways to pair holds Accept pair requests and being found, and auto-pair is a stage now",
            rows.Contains("Accept pair requests") && rows.Contains("Let nearby Entwine users find me") && !rows.Any(row => row.StartsWith("Auto-pair", StringComparison.Ordinal)));
        Shoot("settings-pairs-more-ways", settings, new Vector2(800, 900));
        Set("showMoreWays", false);

        var first = (game.Config.Links ?? []).First(link => !link.Auto);
        Set("removeArmed", first);
        Set("removeArmedAt", Environment.TickCount64 + 60_000);
        Shoot("settings-pairs-remove-asked", settings, size);
        SettingsCheck("Pairs: one click on the bin only asks; the pair is still there", (game.Config.Links ?? []).Contains(first));
        Set("removeArmed", null);

        Set("showMailbox", true);
        Shoot("settings-pairs-privacy", settings, new Vector2(800, 1000));
        SettingsCheck("Pairs: with Entwine's own mailbox the address waits behind Use another mailbox", !(bool)typeof(SettingsWindow).GetField("showAddress", flags)!.GetValue(settings)!);
        Set("showAddress", true);
        Shoot("settings-pairs-privacy-address", settings, new Vector2(800, 1000));
        Set("showAddress", false);
        Set("showMailbox", false);

        game.Config.PairingEnabled = false;
        game.PairingTick(300);
        RowsOf(settings, new Vector2(800, 1600));
        pills = SettingsWindow.PairPillsSeen.ToList();
        SettingsCheck($"Pairs, off: every pair shows Paused ({string.Join(", ", pills)})", pills.Count > 0 && pills.All(pill => pill == "Paused"));
        SettingsCheck($"Pairs, off: the mailbox is off ({game.Pairing.State})", game.Pairing.State == MailboxState.Off);
        Shoot("settings-pairs-off", settings, size);

        // A click in the bar picks a stage.
        Vector2 StageAt(int stage) => new Vector2(20, 20) + (Ui.StagesSeen[stage] - new Vector2(20, 20)) / Zoom;
        hoverNext = StageAt(2);
        Shoot("settings-pairs-stage-hover", settings, size);
        SettingsCheck($"Pairs: the mouse over a stage picks nothing ({game.Config.Stage})", game.Config.Stage == PairStage.Off);
        Shoot("settings-pairs-stage-auto", settings, size, 1f, StageAt(2));
        SettingsCheck($"Pairs: a click on the third stage picks Auto-ask ({game.Config.Stage}), four stages in all", game.Config.Stage == PairStage.AutoAsk && Ui.StagesSeen.Count == 4);
        Shoot("settings-pairs-stage-by-hand", settings, size, 1f, StageAt(1));
        SettingsCheck($"Pairs: and one on the second By hand ({game.Config.Stage})", game.Config is { Stage: PairStage.ByHand, PairingEnabled: true, AutoPair: false });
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
