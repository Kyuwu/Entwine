using System;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary>
/// The pictures of "What's new": as it opens by itself after an update, with two and with many versions not seen
/// yet, every version folded and the list scrolled, at a large size, while Entwine is switched off, and the row on
/// the About page of the settings that opens it again.
/// </summary>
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

        // Updated by one version: the newest is open and marked as the one that is running.
        Shoot("changelog-update", Opened(all.Count > 1 ? all[1].Number : string.Empty), WhatsNewSize);

        // Two versions came out since the last look: both are open, and the top says so.
        if (all.Count > 2)
            Shoot("changelog-two-unseen", Opened(all[2].Number), WhatsNewSize);

        // Away for a long while: only the newest is open, the others are marked as new.
        if (all.Count > 11)
            Shoot("changelog-many-unseen", Opened(all[11].Number), WhatsNewSize);

        // Opened from the settings, everything seen: nothing is new, only the running version is marked. Folded shut
        // and scrolled half way down, as somebody looking for an older version has it.
        var seen = Opened(all[0].Number);
        ((HashSet<string>)typeof(ChangelogWindow).GetField("open", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(seen)!).Clear();
        Shoot("changelog-folded", seen, WhatsNewSize);
        wheelNext = (new Vector2(340, 360), -4f);
        Shoot("changelog-folded-scrolled", seen, WhatsNewSize);

        // Two older versions folded open by a click on their lines, further down the list: one with sections, and
        // above it one that says what it brought in a single message.
        Shoot("changelog-older-open", seen, WhatsNewSize, 1f, new Vector2(340, 412), new Vector2(340, 374));

        // At the size people with a large screen set.
        Shoot("changelog-large", Opened(all.Count > 1 ? all[1].Number : string.Empty), WhatsNewSize * 1.5f, 1.5f);

        // While Entwine is switched off the other windows are gray; this one is a message and keeps its colour.
        var off = Opened(all.Count > 1 ? all[1].Number : string.Empty, on: false);
        Theme.Snap(false);
        Shoot("changelog-while-off", off, WhatsNewSize);
        Theme.Snap(true);

        // Where it is opened again: beside the version on the About page.
        var game = Populated();
        var settings = new SettingsWindow(game.Plugin);
        SetPage(settings, SettingsWindow.Page.About, "Brio Two");
        Shoot("settings-about-whatsnew", settings, new Vector2(800, 580));
        return failed > 0 ? 1 : 0;
    }

    /// <summary>
    /// When the window shows itself, with the whole plugin behind it: once after an update, at a quiet moment, and
    /// never again for that version once it was closed. Returns how many of these checks failed.
    /// </summary>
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

        // What the game says about the moment; a new made-up game puts its own stand-ins back.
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

        // Somebody who updated: it waits for a character, for the guide to be gone, and for a quiet moment.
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

        // Closing it, by the button or by the cross, is what counts.
        window.IsOpen = false;
        window.OnClose();
        Check("closing it remembers the running version as seen", game.Config.LastSeenVersion == Changelog.Running);
        var again = new ChangelogWindow(game.Plugin);
        again.OpenWhenDue(guideOpen: false);
        Check("it does not open by itself a second time", !again.Waiting && !again.IsOpen);
        again.Show();
        Check("opened from the settings afterwards, nothing is marked as new", again.IsOpen && again.Unseen == 0);

        // Opened by hand before its moment came: that was the showing.
        var early = new FakeGame();
        early.Config.LastSeenVersion = older;
        Game();
        var byHand = new ChangelogWindow(early.Plugin);
        byHand.Show();
        Check("opened by hand while it was waiting, it shows what is new and waits no longer", byHand.IsOpen && !byHand.Waiting && byHand.Unseen == expected);

        // A first start: the guide is what opens, and this version counts as seen.
        var first = new FakeGame();
        first.LogIn("Aria Vale");
        Game();
        var fresh = new ChangelogWindow(first.Plugin);
        fresh.OpenWhenDue(guideOpen: false);
        Check("on a first start it does not open", !fresh.Waiting && !fresh.IsOpen && first.Config.LastSeenVersion == Changelog.Running);

        // Settings from before the window existed: shown once, the newest version as the new one.
        var before = new FakeGame();
        before.LogIn("Aria Vale");
        before.Config.LastSeenVersion = string.Empty;
        Game();
        var once = new ChangelogWindow(before.Plugin);
        once.OpenWhenDue(guideOpen: false);
        Check("for settings from before it opens once, with the newest version as the new one", once.IsOpen && once.Unseen == 1);

        // Whatever comes next starts from a game that says nothing.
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
