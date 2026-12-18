using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The pictures of "What's new": as it opens by itself after an update. </summary>
internal static partial class Shots
{
    private static readonly Vector2 WhatsNewSize = new(680, 640);

    /// <summary> Returns 1 when the list of versions is not in this program or cannot be read, 0 when it is. </summary>
    private static int WhatsNew()
    {
        var all = Changelog.Versions;
        if (all.Count == 0)
        {
            Console.WriteLine($"FAIL  what's new: the list of versions did not load ({Changelog.Problem ?? "it is empty"})");
            return 1;
        }

        Console.WriteLine($"ok    what's new: {all.Count} versions loaded from the built-in file, the newest {all[0].Number} ({all[0].Date})");
        var failed = OpensByItself(all);

        Shoot("changelog-update", Opened(all.Count > 1 ? all[1].Number : string.Empty), WhatsNewSize);

        if (all.Count > 2)
            Shoot("changelog-two-unseen", Opened(all[2].Number), WhatsNewSize);

        if (all.Count > 11)
            Shoot("changelog-many-unseen", Opened(all[11].Number), WhatsNewSize);

        var seen = Opened(all[0].Number);
        ((HashSet<string>)typeof(ChangelogWindow).GetField("open", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(seen)!).Clear();
        Shoot("changelog-folded", seen, WhatsNewSize);
        wheelNext = (new Vector2(340, 360), -4f);
        Shoot("changelog-folded-scrolled", seen, WhatsNewSize);

        Shoot("changelog-older-open", seen, WhatsNewSize, 1f, new Vector2(340, 412), new Vector2(340, 374));

        Shoot("changelog-large", Opened(all.Count > 1 ? all[1].Number : string.Empty), WhatsNewSize * 1.5f, 1.5f);

        var off = Opened(all.Count > 1 ? all[1].Number : string.Empty, on: false);
        Theme.Snap(false);
        Shoot("changelog-while-off", off, WhatsNewSize);
        Theme.Snap(true);

        var thanks = Opened(all[0].Number);
        typeof(ChangelogWindow).GetField("tab", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(thanks, 1);
        Shoot("changelog-contributors", thanks, WhatsNewSize);
        var named = ChangelogWindow.ContributorsSeen.Count;
        var listed = Contributors.Groups.Sum(group => group.People.Count);
        if (named != listed || listed == 0)
        {
            failed++;
            Console.WriteLine($"FAIL  what's new: the Contributors tab shows {named} of {listed} people");
        }
        else
        {
            Console.WriteLine($"ok    what's new: the Contributors tab thanks all {listed} people");
        }

        failed += WhatsNewAdult(all);

        var game = Populated();
        var settings = new SettingsWindow(game.Plugin);
        SetPage(settings, SettingsWindow.Page.About, "Brio Two");
        Shoot("settings-about-whatsnew", settings, new Vector2(800, 580));
        return failed > 0 ? 1 : 0;
    }

    /// <summary> When the window shows itself, with the whole plugin behind it: once after an update, at a quiet moment, and never again for that version once it was closed. </summary>
    private static int OpensByItself(IReadOnlyList<ChangelogVersion> all)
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
            Console.WriteLine($"FAIL  what's new: {name}");
        }

        var loggedIn = false;
        var gpose = false;
        ConditionFlag? busy = null;
        void Game()
        {
            var services = BindingFlags.NonPublic | BindingFlags.Static;
            typeof(Plugin).GetProperty(nameof(Plugin.ClientState), services)!.SetValue(null, Stand.Make<IClientState>((method, _) => method.Name switch
            {
                "get_IsLoggedIn" => loggedIn,
                "get_IsGPosing" => gpose,
                _ => null,
            }));
            typeof(Plugin).GetProperty(nameof(Plugin.Condition), services)!.SetValue(null, Stand.Make<ICondition>((method, args) =>
                method.Name == "get_Item" && args is { Length: 1 } && args[0] is ConditionFlag flag ? flag == busy : null));
        }

        var older = all.Count > 2 ? all[2].Number : string.Empty;
        var expected = all.Count > 2 ? 2 : 1;

        var game = new FakeGame();
        game.Config.LastSeenVersion = older;
        Game();
        var window = new ChangelogWindow(game.Plugin);
        Check("after an update it is waiting to be shown", window.Waiting && !window.IsOpen);
        window.OpenWhenDue(guideOpen: false);
        Check("it does not open before a character is logged in", !window.IsOpen && window.Waiting);
        game.LogIn("Aria Vale");
        loggedIn = true;
        window.OpenWhenDue(guideOpen: true);
        Check("it does not open over the guide", !window.IsOpen && window.Waiting);
        gpose = true;
        window.OpenWhenDue(guideOpen: false);
        Check("it does not open in GPose", !window.IsOpen && window.Waiting);
        gpose = false;
        foreach (var flag in new[] { ConditionFlag.InCombat, ConditionFlag.OccupiedInCutSceneEvent, ConditionFlag.WatchingCutscene, ConditionFlag.WatchingCutscene78, ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51 })
        {
            busy = flag;
            window.OpenWhenDue(guideOpen: false);
            Check($"it does not open while the game says {flag}", !window.IsOpen && window.Waiting);
        }

        busy = null;
        window.OpenWhenDue(guideOpen: false);
        Check($"at a quiet moment it opens, with the {expected} version(s) since the last look marked", window.IsOpen && !window.Waiting && window.Unseen == expected);
        Check("looking alone does not count as seen", game.Config.LastSeenVersion == older);

        window.IsOpen = false;
        window.OnClose();
        Check("closing it remembers the running version as seen", game.Config.LastSeenVersion == Changelog.Running);
        var again = new ChangelogWindow(game.Plugin);
        again.OpenWhenDue(guideOpen: false);
        Check("it does not open by itself a second time", !again.Waiting && !again.IsOpen);
        again.Show();
        Check("opened from the settings afterwards, nothing is marked as new", again.IsOpen && again.Unseen == 0);

        var early = new FakeGame();
        early.Config.LastSeenVersion = older;
        Game();
        var byHand = new ChangelogWindow(early.Plugin);
        byHand.Show();
        Check("opened by hand while it was waiting, it shows what is new and waits no longer", byHand.IsOpen && !byHand.Waiting && byHand.Unseen == expected);

        var first = new FakeGame();
        first.LogIn("Aria Vale");
        Game();
        var fresh = new ChangelogWindow(first.Plugin);
        fresh.OpenWhenDue(guideOpen: false);
        Check("on a first start it does not open", !fresh.Waiting && !fresh.IsOpen && first.Config.LastSeenVersion == Changelog.Running);

        var before = new FakeGame();
        before.LogIn("Aria Vale");
        before.Config.LastSeenVersion = string.Empty;
        Game();
        var once = new ChangelogWindow(before.Plugin);
        once.OpenWhenDue(guideOpen: false);
        Check("for settings from before it opens once, with the newest version as the new one", once.IsOpen && once.Unseen == 1);

        _ = new FakeGame();
        Console.WriteLine($"what's new, whole plugin: {passed} passed, {failed} failed");
        return failed;
    }

    /// <summary> The window as it opens for somebody who last looked at this version; empty for "not known". </summary>
    private static ChangelogWindow Opened(string lastSeen, bool on = true)
    {
        var game = new FakeGame();
        game.LogIn("Aria Vale");
        game.Config.Enabled = on;
        game.Config.LastSeenVersion = lastSeen;
        var window = new ChangelogWindow(game.Plugin);
        window.Show();
        return window;
    }
}
