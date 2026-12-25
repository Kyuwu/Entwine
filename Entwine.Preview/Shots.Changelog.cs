using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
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
        ChangelogWindow.PictureSource = Screen.Picture;
        var failed = OpensByItself(all) + PicturesShow(all);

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

    /// <summary> The pictures in the notes: each in the window's width and at its own place, those for adults only with adult content on, and their room there before they are. </summary>
    private static int PicturesShow(IReadOnlyList<ChangelogVersion> all)
    {
        var failed = 0;
        void Check(string name, bool ok)
        {
            failed += ok ? 0 : 1;
            Console.WriteLine($"{(ok ? "ok   " : "FAIL ")} what's new: {name}");
        }

        // The whole of the newest entry in one tall window: with adult content on, with it off, and while nothing has loaded yet.
        List<(string Name, Vector2 Min, Vector2 Max, bool Loaded)> Drawn(string file, bool adult)
        {
            var window = Opened(all.Count > 1 ? all[1].Number : string.Empty, adult: adult);
            window.Size = new Vector2(680, 4600);
            Shoot(file, window, new Vector2(680, 4600));
            return [.. ChangelogWindow.PicturesSeen];
        }

        string[] Named(bool adult) => all[0].Sections!.Where(section => section.Picture is { Length: > 0 } && (adult || !section.Adult)).Select(section => section.Picture!).ToArray();
        var (on, off) = (Drawn("changelog-pictures", true), Drawn("changelog-pictures-adult-off", false));
        Check($"with adult content on every picture of the newest version shows ({string.Join(", ", on.Select(picture => picture.Name))})", on.Select(picture => picture.Name).SequenceEqual(Named(true)) && on.All(picture => picture.Loaded));
        Check($"with it off only those of what still shows ({string.Join(", ", off.Select(picture => picture.Name))})", off.Select(picture => picture.Name).SequenceEqual(Named(false)) && (off.Count < on.Count || !all[0].Sections!.Any(section => section.Adult && section.Picture is { Length: > 0 })));
        Check("each lies inside the window, none over another", on.All(picture => picture.Min.X >= 20f && picture.Max.X <= 20f + 680f) && on.Zip(on.Skip(1)).All(pair => pair.First.Max.Y < pair.Second.Min.Y));

        ChangelogWindow.PictureSource = static _ => null;
        var waits = Drawn("changelog-pictures-loading", true);
        ChangelogWindow.PictureSource = static _ => throw new InvalidOperationException("no texture");
        var breaks = Drawn("changelog-pictures-loading", true);
        ChangelogWindow.PictureSource = Screen.Picture;
        Check("while they load, or where one cannot be, its room is there all the same and nothing moves",
            waits.Count == on.Count && waits.Zip(on).All(pair => !pair.First.Loaded && pair.First.Min == pair.Second.Min && pair.First.Max == pair.Second.Max) && breaks.Select(picture => picture.Min).SequenceEqual(waits.Select(picture => picture.Min)));
        return failed;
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

        Check("it has no cross and Escape does not close it while the notes are unread", window.Locked && !window.ShowCloseButton && !window.RespectCloseHotkey);
        window.IsOpen = false;
        window.OnClose();
        Check("closed some other way with the notes unread, they do not count as seen", game.Config.LastSeenVersion == older);
        Reading(window, game, Check);
        window.IsOpen = false;
        window.OnClose();
        Check("closing it remembers the running version as seen", game.Config.LastSeenVersion == Changelog.Running);
        var again = new ChangelogWindow(game.Plugin);
        again.OpenWhenDue(guideOpen: false);
        Check("it does not open by itself a second time", !again.Waiting && !again.IsOpen);
        again.Show();
        Check("opened from the settings afterwards, nothing is marked as new", again.IsOpen && again.Unseen == 0);
        Check("...and it closes as any window does", !again.Locked && again.ShowCloseButton && again.RespectCloseHotkey);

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

    /// <summary> The new notes have to be read to their end, or the button held until it is full: a click, a short hold or folding them shut does not do. Leaves the window read. </summary>
    private static void Reading(ChangelogWindow window, FakeGame game, Action<string, bool> check)
    {
        var size = WhatsNewSize;
        var screen = new Screen((int)size.X + 40, (int)size.Y + 40, fonts, 1f);
        Theme.PushIconFont = () =>
        {
            ImGui.PushFont(screen.IconFont);
            return FontPop.Instance;
        };

        void Frames(int count)
        {
            for (var frame = 0; frame < count; frame++)
            {
                screen.Frame(() =>
                {
                    if (!window.IsOpen)
                        return;
                    window.PreDraw();
                    ImGui.SetNextWindowPos(new Vector2(20, 20));
                    ImGui.SetNextWindowSize(size);
                    ImGui.Begin(window.WindowName, window.Flags | ImGuiWindowFlags.NoCollapse);
                    window.Draw();
                    ImGui.End();
                    window.PostDraw();
                });
            }
        }

        void Take(string name)
        {
            var file = System.IO.Path.Combine(output, name + ".png");
            screen.Save(file);
            Console.WriteLine(file);
        }

        var before = game.Config.LastSeenVersion;
        window.Show();
        Frames(6);
        Take("changelog-locked");
        screen.MoveMouse(window.ButtonAt);
        Frames(2);
        screen.Press(window.ButtonAt);
        Frames(3);
        screen.Release();
        Frames(3);
        check("a click on its button does not close it", window.IsOpen && window.Locked && game.Config.LastSeenVersion == before);

        // Held for most of the time: it fills with it, and empties once let go.
        screen.Press(window.ButtonAt);
        var most = (int)(ChangelogWindow.HoldFor * 60f * 0.6f);
        Frames(most);
        var filled = window.Held;
        Take("changelog-held");
        screen.Release();
        Frames(40);
        check($"held for part of the time it fills accordingly ({filled:F2}) and stays; let go it empties ({window.Held:F2})", filled is > 0.55f and < 0.65f && window.Held == 0f && window.IsOpen && window.Locked);

        screen.Press(window.ButtonAt);
        Frames(most);
        screen.MoveMouse(new Vector2(30f, 300f));
        Frames(40);
        check("dragged off it, it empties too", window.Held == 0f && window.IsOpen);
        screen.Release();
        Frames(2);

        screen.Press(window.ButtonAt);
        Frames((int)(ChangelogWindow.HoldFor * 60f) + 4);
        check("held until it is full it closes, and the running version counts as seen", !window.IsOpen && game.Config.LastSeenVersion == Changelog.Running);
        screen.Release();
        Frames(2);

        // Folded shut they are not read. Scrolled to the end they are, and the button is the usual one.
        game.Config.LastSeenVersion = before;
        window.Show();
        Frames(4);
        screen.Press(new Vector2(200f, 197f));
        Frames(2);
        screen.Release();
        Frames(6);
        check("the newest folded shut is not read", window.Locked);
        window.Show();
        Frames(4);
        screen.Wheel(new Vector2(340f, 400f), -4f);
        Frames(10);
        check("scrolled a little it is not read either", window.Locked && !window.ShowCloseButton);
        for (var turn = 0; turn < 80 && window.Locked; turn++)
        {
            screen.Wheel(new Vector2(340f, 400f), -4f);
            Frames(3);
        }

        Frames(3);
        Take("changelog-read");
        check("scrolled to the end of what is new it may be closed: the cross, Escape and the button's own click", !window.Locked && window.ShowCloseButton && window.RespectCloseHotkey && window.IsOpen);
        screen.Press(window.ButtonAt);
        Frames(2);
        screen.Release();
        Frames(2);
        check("then one click does", !window.IsOpen && game.Config.LastSeenVersion == Changelog.Running);
    }

    /// <summary> The window as it opens for somebody who last looked at this version; empty for "not known". </summary>
    private static ChangelogWindow Opened(string lastSeen, bool on = true, bool? adult = null)
    {
        var game = new FakeGame();
        game.LogIn("Aria Vale");
        game.Config.Enabled = on;
        game.Config.AdultContent = adult ?? game.Config.AdultContent;
        game.Config.LastSeenVersion = lastSeen;
        var window = new ChangelogWindow(game.Plugin);
        window.Show();
        return window;
    }
}
