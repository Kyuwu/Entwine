using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The Companions tab: its list, the page behind each of them, the options, and that nothing got lost or jumps. ENTWINE_ONLY=who runs only these. </summary>
internal static partial class Shots
{
    private static int WhoShots()
    {
        var (passed, failed) = (0, 0);
        void Check(string name, bool ok)
        {
            if (ok)
            {
                passed++;
                return;
            }

            failed++;
            Console.WriteLine($"FAIL  who: {name}");
        }

        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        const string longName = "Wilhelmina Featherstone";
        var game = CompanionGame(("Lina Faye", Following), ("Tali Moon", Staying with { Looping = true }), (longName, Away));
        var (config, service) = (game.Config, game.Companions);
        config.AdultContent = true;
        config.PairingEnabled = true;
        game.Orbiter.Pretend = new OrbiterView(true, true, string.Empty);
        service.PretendPairs = [PairsRow("Biscuit", "Mira Sol", MirrorStatus.Shown), PairsRow("Nym Tavi", "Mira Sol", MirrorStatus.NotShown, "you show at most 1 of your pairs' companions at once")];
        var (lina, tali, away) = (config.Companions![0], config.Companions[1], config.Companions[2]);
        var asked = (Queue<Action>)typeof(CompanionService).GetField("asked", hidden)!.GetValue(service)!;
        var main = new MainWindow(game.Plugin);
        var walk = new Walker(510, 700);
        var size = new Vector2(470, 660);
        void Save(string name)
        {
            walk.Screen.MoveMouse(new Vector2(-10_000f, -10_000f));
            walk.Frames(main, size, 3);
            walk.Screen.Save(Path.Combine(output, name + ".png"));
        }

        void Click(Vector2 at)
        {
            walk.Screen.Press(at);
            walk.Frames(main, size, 2);
            walk.Screen.Release();
            walk.Frames(main, size, 4);
        }

        string TipAt(Vector2 at)
        {
            walk.Screen.MoveMouse(at);
            walk.Frames(main, size, 4);
            return HelpLine.Seen;
        }

        List<(string Name, string Words, bool Opens, Vector2 At, Vector2 ButtonAt)> List()
        {
            walk.Screen.MoveMouse(new Vector2(-10_000f, -10_000f));
            MainWindow.WhosSeen = [];
            walk.Frames(main, size, 1);
            var seen = MainWindow.WhosSeen;
            MainWindow.WhosSeen = null;
            return seen;
        }

        void Open(CompanionConfig? companion, int part = 0)
        {
            main.Show(MainWindow.Tab.Companions);
            main.ShowCompanion(companion);
            FriendGame.Set(main, "companionPage", part);
        }

        Topic Page() => WhoPages(main).Open;

        // The list, and every page.
        main.Show(MainWindow.Tab.Companions);
        walk.Frames(main, size, 8);
        Save("who-list");
        var list = List();
        Check($"the list has the companions, the floating friend and the pairs' companions, and says what each does ({string.Join(", ", list.Select(row => $"{row.Name}: {row.Words}"))})",
            list.Select(row => row.Name).SequenceEqual(["Lina Faye", "Tali Moon", longName, "Heart", "Biscuit", "Nym Tavi"]) && list[0].Words == "follows you" && list[2].Words == "at home" && list[3].Words == "floats round you"
            && list[4].Words == "Mira's, following" && list.Take(4).All(row => row.Opens) && list.Skip(4).All(row => !row.Opens));

        var tall = new List<string>();
        foreach (var small in new[] { false, true })
        {
            var window = new Vector2(small ? 430 : 470, 660);
            void Fits(string what)
            {
                walk.Frames(main, window, 7);
                if (walk.Seen("main").Most > 0.5f)
                    tall.Add(FormattableString.Invariant($"{what} at {window.X:0}: {walk.Seen("main").Most:0} px"));
            }

            Open(null);
            Fits("the list");
            foreach (var companion in new[] { lina, away })
            {
                for (var part = 0; part < 4; part++)
                {
                    Open(companion, part);
                    Fits($"{companion.Name}, part {part}");
                    if (small && ReferenceEquals(companion, away) && part == 0)
                        walk.Screen.Save(Path.Combine(output, "who-narrow-away.png"));
                    if (!small)
                        walk.Screen.Save(Path.Combine(output, $"who-{(ReferenceEquals(companion, lina) ? "out" : "home")}-{part}.png"));
                }
            }

            for (var part = 0; part < 2; part++)
            {
                main.ShowFriend(0);
                FriendGame.Set(main, "friendPage", part);
                Fits($"the floating friend, part {part}");
                if (!small)
                    walk.Screen.Save(Path.Combine(output, $"who-friend-{part}.png"));
            }

            WhoPages(main).Open = Topic.CompanionOptions;
            Fits("the options");
            if (!small)
                walk.Screen.Save(Path.Combine(output, "who-options.png"));
        }

        Check($"the list and every page fit a window of 660 high, 470 and 430 wide ({string.Join("; ", tall)})", tall.Count == 0);

        // What was on the tab before, each there exactly once.
        string[] everything =
        [
            "Name", "Look", "Mods", "Body shape", "Follows me", "Holds my hand when walking", "Follow distance", "Looks at me", "When petted", "Emote or pose", "Emote wheel is for it", "Does what I do", "Stands in me for emotes",
            "What it does", "Body", "Where", "Model", "Its size", "How far out", "How high", "How fast", "Walk round walls", "Can be targeted", "My pairs' companions",
        ];
        Open(lina);
        Ui.AllMoreOpen = true;
        var rows = RowsOf(main, new Vector2(470, 3200)).Select(row => row.Label).ToList();
        Ui.AllMoreOpen = false;
        Check($"everything that was on the tab is still there (missing: {string.Join(", ", everything.Where(row => !rows.Contains(row)))})", everything.All(rows.Contains));
        Check($"...and each of it once (twice: {string.Join(", ", rows.GroupBy(row => row).Where(group => group.Count() > 1).Select(group => group.Key))})", rows.Distinct().Count() == rows.Count);

        // What a click does.
        walk.Done();
        walk = new Walker(510, 700);
        main.Show(MainWindow.Tab.Companions);
        walk.Frames(main, size, 8);
        list = List();
        Click(list[1].At);
        Check($"a click on one opens its page (\"{MainWindow.DetailsTitleSeen}\", {Page()})", Page() == Topic.Companion && MainWindow.DetailsTitleSeen == "Tali Moon");
        var back = walk.At + new Vector2(12f + 12f + 10f, 160f + 10f + 18f);
        Click(back);
        Check($"the arrow is the way back to the list ({Page()})", Page() == Topic.Home && List().Count == 6);
        Click(list[1].At + new Vector2(list[1].ButtonAt.X + 48f - list[1].At.X, 0f));
        Check($"a click on the arrow at the end of a row opens it too ({Page()})", Page() == Topic.Companion);
        Click(walk.At + new Vector2(400f, 128f));
        Check($"a click on the tab, open already, is the way back as well ({Page()})", Page() == Topic.Home);
        asked.Clear();
        Click(list[0].ButtonAt);
        Check($"Dismiss in the list dismisses and opens no page ({asked.Count} asked, {Page()})", asked.Count == 1 && Page() == Topic.Home);
        Click(list[2].ButtonAt);
        Check($"...and so does Summon ({asked.Count} asked, {Page()})", asked.Count == 2 && Page() == Topic.Home);
        Click(list[4].At);
        Check($"a pair's companion has no page ({Page()})", Page() == Topic.Home);
        Click(list[4].ButtonAt);
        Check($"...but can be hidden ({asked.Count} asked); one that is not shown has no button ({list[5].ButtonAt})", asked.Count == 3 && list[5].ButtonAt == default);
        Click(list[3].At);
        Check($"a floating friend opens its page ({Page()})", Page() == Topic.Friend);
        main.Show(MainWindow.Tab.Overview);
        main.Show(MainWindow.Tab.Companions);
        Check($"whoever comes to the tab from elsewhere finds the list ({Page()})", Page() == Topic.Home);
        asked.Clear();

        // The page does not jump when they come and go.
        Open(lina);
        walk.Frames(main, size, 8);
        var out0 = walk.Seen("main").Length;
        service.Pretend!["Lina Faye"] = Away;
        walk.Frames(main, size, 8);
        var home0 = walk.Seen("main").Length;
        Check(FormattableString.Invariant($"the page is as long while it is out as at home ({out0:0.#} and {home0:0.#})"), MathF.Abs(out0 - home0) < 0.6f);
        HelpLine.GreySeen = [];
        for (var part = 0; part < 4; part++)
        {
            FriendGame.Set(main, "companionPage", part);
            walk.Frames(main, size, 2);
        }

        var homeGrey = HelpLine.GreySeen;
        HelpLine.GreySeen = [];
        service.Pretend["Lina Faye"] = Following;
        (lina.Look, lina.LookFile, lina.HandInHand) = (CompanionLook.File, @"C:\Models\beach.mcdf", true);
        for (var part = 0; part < 4; part++)
        {
            FriendGame.Set(main, "companionPage", part);
            walk.Frames(main, size, 2);
        }

        var outGrey = HelpLine.GreySeen;
        HelpLine.GreySeen = null;
        (lina.Look, lina.LookFile, lina.HandInHand) = (CompanionLook.Me, string.Empty, false);
        string Said(Dictionary<string, string> grey) => string.Join("; ", grey.Select(one => $"{one.Key}: {one.Value}"));
        Check($"at home the emote wheel is grey and says why, and the name is not ({Said(homeGrey)})", homeGrey.TryGetValue(MainWindow.WheelRow, out var wheel) && wheel == "Summon it first." && !homeGrey.ContainsKey("Name"));
        Check($"out, with an MCDF and holding hands, four rows are grey and each says why ({Said(outGrey)})",
            outGrey.ContainsKey("Name") && outGrey.ContainsKey(MainWindow.ModsRow) && outGrey.ContainsKey(MainWindow.ShapeRow) && outGrey.ContainsKey(MainWindow.FollowDistanceRow));

        // The tooltips.
        main.Show(MainWindow.Tab.Companions);
        walk.Frames(main, size, 4);
        var said = TipAt(list[0].At);
        Check($"the tooltip says what somebody of the list does (\"{said}\")", said == "It keeps its spot beside you.");
        said = TipAt(list[2].ButtonAt);
        Check($"...and what Summon does (\"{said}\")", said.StartsWith("Appears beside you.", StringComparison.Ordinal));
        said = TipAt(list[5].At);
        Check($"...and why a pair's companion is not shown (\"{said}\")", said.Contains("you show at most 1", StringComparison.Ordinal));
        Open(lina);
        walk.Frames(main, size, 4);
        said = TipAt(walk.At + new Vector2(180f, 268f));
        Check($"...and what a part of the page has (\"{said}\")", said.StartsWith("Following you, holding your hand", StringComparison.Ordinal));
        Click(walk.At + new Vector2(180f, 268f));
        Check($"a click on that part shows it ({FriendGame.Get<int>(main, "companionPage")})", FriendGame.Get<int>(main, "companionPage") == 1);

        // Deleting asks once, and ends at the list.
        Open(away);
        walk.Frames(main, size, 6);
        var delete = Vector2.Zero;
        for (var y = 300f; y < 600f && delete == default; y += 6f)
        {
            if (TipAt(walk.At + new Vector2(420f, y)).StartsWith("Deletes this companion", StringComparison.Ordinal))
                delete = walk.At + new Vector2(420f, y + 6f);
        }

        Click(delete);
        var first = asked.Count;
        Click(delete);
        Check($"Delete asks first, then deletes and goes back to the list ({first}, then {asked.Count}, {Page()})", first == 0 && asked.Count == 1 && Page() == Topic.Home);
        asked.Clear();
        config.Companions = [lina, tali];
        Open(tali);
        config.Companions = [lina];
        walk.Frames(main, size, 2);
        Check($"one that is gone while its page is open: the list, with no page of somebody else ({Page()})", Page() == Topic.Home);
        config.Companions = [lina, tali, away];

        // Making one opens its page.
        typeof(MainWindow).GetMethod("ShowNew", hidden)!.Invoke(main, [service]);
        walk.Frames(main, size, 4);
        var made = config.Companions[^1];
        Check($"a new one opens on its look (\"{MainWindow.DetailsTitleSeen}\", {Page()})", config.Companions.Count == 4 && Page() == Topic.Companion && MainWindow.DetailsTitleSeen == made.Name && FriendGame.Get<int>(main, "companionPage") == 0);
        config.Companions = [lina, tali, away];

        // The search opens the page and the part; nobody there: the list, where the first is made.
        main.Show(MainWindow.Tab.Companions);
        Search.PointAt(Search.All.First(entry => entry is { Place: "Companions", Label: "When petted" }));
        walk.Frames(main, size, 6);
        Check($"the search opens the page and its part ({Page()}, {FriendGame.Get<int>(main, "companionPage")})", Page() == Topic.Companion && FriendGame.Get<int>(main, "companionPage") == 1);
        Click(back);
        Check($"...and right after it the way back works ({Page()})", Page() == Topic.Home);
        Search.Forget();
        config.Companions = [];
        main.Show(MainWindow.Tab.Companions);
        Search.PointAt(Search.All.First(entry => entry is { Place: "Companions", Label: "When petted" }));
        walk.Frames(main, size, 6);
        Check($"without a companion the search ends at the list ({Page()})", Page() == Topic.Home);
        Search.Forget();
        Save("who-none");
        config.Companions = [lina, tali, away];

        // Who comes back by itself is not summoned, and what is on but cannot work says so.
        service.Pretend["Lina Faye"] = new CompanionView(false, true, false, CompanionMode.Following, false, string.Empty);
        (lina.Mirrors, lina.StandsInMe) = (false, true);
        Open(lina, 2);
        HelpLine.GreySeen = [];
        walk.Frames(main, size, 6);
        var soon = HelpLine.GreySeen;
        HelpLine.GreySeen = null;
        Check($"one that comes back soon: the wheel says so, not \"Summon it first.\" ({Said(soon)})", soon.TryGetValue(MainWindow.WheelRow, out var waits) && waits == "It comes back by itself soon.");
        said = TipAt(walk.At + new Vector2(100f, 415f));
        Check($"Stands in me, on with nothing to stand in for, says what it needs (\"{said}\")", said.StartsWith("Needs \"Does what I do\"", StringComparison.Ordinal));
        (lina.StandsInMe, service.Pretend["Lina Faye"]) = (false, Away);

        // At home the page does not offer a click for the page it is; the list does.
        Open(lina);
        walk.Frames(main, size, 4);
        said = TipAt(walk.At + new Vector2(110f, 178f));
        Check($"the top of a page says how it stands (\"{said}\")", said == "It is at home. Summon brings it.");
        main.Show(MainWindow.Tab.Companions);
        walk.Frames(main, size, 4);
        said = TipAt(list[0].At);
        Check($"...and its row that a click opens it (\"{said}\")", said == "Click for its page. Summon brings it.");

        // The search: a button no row has just now is found on the other one; a look from a file by its name.
        service.Pretend["Tali Moon"] = Away;
        game.Orbiter.Pretend = new OrbiterView(false, false, string.Empty);
        Search.PointAt(Search.All.First(entry => entry is { Place: "Companions", Label: "Dismiss", Card: "" }));
        walk.Frames(main, size, 6);
        Check("with everybody at home the search for Dismiss marks the button that is Summon now", Search.Marked.Frame == walk.Frame && Search.Marked.Row);
        Search.Forget();
        (service.Pretend["Lina Faye"], service.Pretend["Tali Moon"], game.Orbiter.Pretend) = (Following, Staying with { Looping = true }, new OrbiterView(true, true, string.Empty));
        var hits = new List<SearchEntry>();
        foreach (var word in new[] { "mcdf", "design", "follow", "jiggles" })
        {
            Search.Find(word, true, false, hits);
            Check($"\"{word}\" finds something on Companions ({string.Join(", ", hits.Select(hit => $"{hit.Label} ({hit.Place})").Take(5))})", hits.Exists(hit => hit.Place == "Companions"));
        }

        var wordy = Search.All.Where(entry => entry.Place == "Companions" && entry.Hint.Length > 120).Select(entry => $"{entry.Label}: {entry.Hint.Length}").ToList();
        Check($"what the line says of this tab fits its two lines ({string.Join(", ", wordy)})", wordy.Count == 0);

        // The guide's step on a floating friend points at the list, and keeps no page shut when there is none.
        var orbiter = config.Orbiter;
        foreach (var friends in new[] { true, false })
        {
            if (!friends)
                game.Orbiters.Remove(0);
            main.Show(MainWindow.Tab.Companions);
            GuideMarks.Active = true;
            GuideMarks.ScrollTo("friend-summon");
            walk.Frames(main, size, 14);
            Open(lina);
            walk.Frames(main, size, 4);
            Check($"with the guide open on it {(friends ? "and a floating friend" : "and none")}, a page can be opened ({Page()})", Page() == Topic.Companion);
            GuideMarks.ForgetScroll();
            GuideMarks.Active = false;
        }

        config.Orbiter = orbiter;
        orbiter.Unused = false;

        // The way back lands where the list was left.
        config.Companions = [.. Enumerable.Range(1, 12).Select(i => new CompanionConfig { Name = $"Companion {i:00}" })];
        main.Show(MainWindow.Tab.Companions);
        walk.Frames(main, size, 6);
        walk.Screen.Wheel(walk.At + new Vector2(200f, 400f), -4f);
        walk.Frames(main, size, 6);
        var was = walk.Seen("main").At;
        var row = List().First(one => one.At.Y > walk.At.Y + 260f);
        Click(row.At);
        var top = walk.Seen("main").At;
        Click(back);
        var now = walk.Seen("main").At;
        Check(FormattableString.Invariant($"back in a long list one is where one was ({was:0} px; the page began at {top:0}; {now:0})"), was > 20f && top == 0f && MathF.Abs(now - was) < 1f);
        main.Show(MainWindow.Tab.Companions);
        walk.Frames(main, size, 4);
        Click(row.At);
        main.Show(MainWindow.Tab.Companions);
        walk.Frames(main, size, 4);
        Check($"...and from elsewhere it starts at its top ({walk.Seen("main").At:0})", walk.Seen("main").At == 0f);
        config.Companions = [lina, tali, away];

        // Wide: the list beside the page.
        walk.Done();
        size = new Vector2(900, 660);
        walk = new Walker(940, 700);
        main.Show(MainWindow.Tab.Companions);
        walk.Frames(main, size, 8);
        list = List();
        Check($"in a wide window the first one's page stands beside the list (\"{MainWindow.DetailsTitleSeen}\", {list.Count} in the list)", MainWindow.DetailsTitleSeen == lina.Name && list.Count == 6);
        Click(list[1].At);
        Check($"...a click shows another there, with the list still there (\"{MainWindow.DetailsTitleSeen}\", {List().Count})", MainWindow.DetailsTitleSeen == tali.Name && List().Count == 6);
        Save("who-wide");
        size = new Vector2(740, 660);
        walk.Frames(main, size, 6);
        said = TipAt(List()[2].At);
        Check($"a name that is cut in the narrowest list is said whole (\"{said}\")", said.StartsWith(longName + ": ", StringComparison.Ordinal));
        Save("who-wide-least");
        size = new Vector2(900, 660);
        walk.Frames(main, size, 6);
        var options = walk.At + new Vector2(130f, 422f);
        Click(options);
        Check($"Options opens beside the list ({Page()})", Page() == Topic.CompanionOptions);
        Save("who-wide-options");
        said = TipAt(walk.At + new Vector2(392f, 183f));
        Check($"...with no arrow back, as the list is there (\"{said}\")", said != "Back to the list.");
        Click(options);
        Check($"...and shuts with the same button ({Page()}, \"{MainWindow.DetailsTitleSeen}\")", Page() == Topic.Home && MainWindow.DetailsTitleSeen == tali.Name);
        config.Companions = [];
        main.Show(MainWindow.Tab.Companions);
        Save("who-wide-none");
        walk.Done();
        Console.WriteLine($"the Companions tab: {passed} passed, {failed} failed");
        return failed;
    }
}
