using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Entwine.Windows;

namespace Entwine.Preview;

internal static partial class Shots
{
    /// <summary> Names of the made-up scenes: nothing with one of them in it belongs in the search's list. </summary>
    private static readonly string[] SceneNames = ["Aria", "Vale", "Mira", "Sol", "Brio Two", "Nym", "Tavi", "Lina", "Faye", "Tali", "Moon", "Companion Three", "Cleo", "Juno", "At the door"];

    private static readonly Regex Counted = new(@"\s*\(\d+\)$", RegexOptions.Compiled);
    private static readonly Regex Blank = new(@"\s+", RegexOptions.Compiled);

    /// <summary> The plugin's source file the search's list is written to. </summary>
    private static string SearchIndexPath([System.Runtime.CompilerServices.CallerFilePath] string here = "")
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here) ?? ".", "..", "Entwine", "Windows", "SearchIndex.cs"));

    /// <summary> Every place with the window that draws it, in the made-up scenes; the first of each place is the one the list is taken from. </summary>
    private static List<(string Place, Window Window, Vector2 Size, Vector2 Mouse)> SearchPlaces(FakeGame game, FakeGame companions)
    {
        var mainSize = new Vector2(470, 420);
        var mainMouse = new Vector2(250, 330);
        var settingsSize = new Vector2(800, 440);
        var settingsMouse = new Vector2(560, 330);
        var places = new List<(string, Window, Vector2, Vector2)>();
        foreach (var (item, _, _, _) in MainMenu.All)
        {
            if (item == MainItem.Companions)
            {
                places.Add((item.ToString(), CompanionsTab(companions, companions.Config.Companions![0]), mainSize, mainMouse));
            }
            else if (item == MainItem.Dialogs)
            {
                var main = new MainWindow(companions.Plugin);
                main.Show(MainWindow.Tab.Dialogs);
                places.Add((item.ToString(), main, mainSize, mainMouse));
            }
            else if (SettingsWindow.PageOf(item) is { } page)
            {
                var settings = new SettingsWindow(game.Plugin);
                SetPage(settings, page, "Aria Vale");
                places.Add((item.ToString(), settings, settingsSize, settingsMouse));
            }
            else
            {
                var main = new MainWindow(game.Plugin);
                main.Show((MainWindow.Tab)item);
                places.Add((item.ToString(), main, mainSize, mainMouse));
            }
        }

        var about = new SettingsWindow(game.Plugin);
        SetPage(about, SettingsWindow.Page.About, "Aria Vale");
        places.Add((Search.About, about, settingsSize, settingsMouse));
        return places;
    }

    private static (FakeGame Game, FakeGame Companions) SearchScene(bool adult, bool developer)
    {
        // A body with every part and every soft bone: what a body lacks has no row, and would be missing from the list.
        var game = Populated(Entwine.Tests.FakeCharacter.WithEverything(Vector3.Zero, 0f));
        game.Config.AdultContent = adult;
        game.Config.IntimateMode = adult;
        game.Config.DeveloperTools = developer;
        game.Animations = new PretendStage(MadeUpAnims.Tiles());

        // What the user does is picked: asked the first time, Body shows only that question.
        var mine = game.Config.SetupFor("Aria Vale");
        (mine.Role, mine.RoleGuessed) = (Entwine.Deform.PlayRole.Both, false);
        var companions = CompanionGame(("Lina Faye", Following), ("Tali Moon", Staying), ("Companion Three", Away));
        companions.Config.AdultContent = adult;
        companions.Config.DeveloperTools = developer;

        // Its first box shows all there is to set.
        companions.Config.Dialogues = [Story()];
        companions.Config.Dialogues[0].Boxes[0].Stays = Entwine.Dialogs.DialogStays.Seconds;
        return (game, companions);
    }

    /// <summary> Everything with a name that the windows draw, every fold open and every page walked from top to bottom. </summary>
    private static List<SearchSeen> Harvest(Walker walk, bool adult, bool developer)
    {
        var (game, companions) = SearchScene(adult, developer);
        var seen = new List<SearchSeen>();
        foreach (var (place, window, size, mouse) in SearchPlaces(game, companions))
        {
            var page = window is MainWindow ? "main" : "settings";
            walk.AllFolds(window, true);
            walk.Frames(window, size, 6);
            walk.AllFolds(window, true);
            walk.Frames(window, size, 3);
            Search.Seen = seen;
            walk.Wheel(window, size, page, mouse, down: true, slow: true);

            // On Pairs each card behind the cog is a page of its own.
            foreach (var view in place == nameof(MainItem.Pairs) ? new[] { "How", "Rest", "Kept", "See" } : [])
            {
                View((SettingsWindow)window, view);
                walk.Frames(window, size, 3);
            }

            Search.Seen = null;
            walk.Wheel(window, size, page, mouse, down: false);
            walk.AllFolds(window, false);
        }

        return seen;
    }

    private static string Tidy(string text) => Blank.Replace(text, " ").Trim();

    /// <summary> Names that say nothing by themselves: a button like these is found by the thing it belongs to. </summary>
    private static readonly HashSet<string> SaysNothing = new(StringComparer.OrdinalIgnoreCase) { "none", "Default", "Edit", "Turn on", "Turn off", "Ask", "Check", "New", "More", "Less", TopicPages.UsualLabel, TopicPages.UndoLabel };

    private static readonly HashSet<string> DialogRows = ["Look", "How long", "Seconds", "Size on screen"];

    private static bool Kept(SearchSeen seen)
    {
        var label = seen.Label;
        if (SaysNothing.Contains(label))
            return false;

        // Of a dialogue only what is set is worth finding: its buttons stand on the page anyway.
        if (seen.Place == nameof(MainItem.Dialogs) && !DialogRows.Contains(label))
            return false;

        if (label.Length < 2 || label.Length > 48 || !label.Any(char.IsLetter) || label.Contains('\n'))
            return false;

        foreach (var name in SceneNames)
        {
            if (label.Contains(name, StringComparison.Ordinal) || seen.Hint.Contains(name, StringComparison.Ordinal))
                return false;
        }

        return true;
    }

    /// <summary> The search's list as the windows give it now: each named thing once for its place and card, with what it needs worked out from scenes without it. </summary>
    private static List<SearchEntry> SearchList(Walker walk)
    {
        static (string, string, string) Key(SearchSeen seen) => (seen.Place, seen.Card, Counted.Replace(seen.Label, string.Empty));

        var full = Harvest(walk, adult: true, developer: true);
        var withoutAdult = Harvest(walk, adult: false, developer: true);
        var everyday = withoutAdult.Select(Key).ToHashSet();
        var plain = Harvest(walk, adult: true, developer: false).Select(Key).ToHashSet();
        var plainEveryday = Harvest(walk, adult: false, developer: false).Select(Key).ToHashSet();
        var inFull = full.Select(Key).ToHashSet();

        // What a thing is under: the title drawn last before it in its card. A title is under its card's first title.
        var first = new Dictionary<(string, string), string>();
        var last = new Dictionary<(string, string), string>();
        var order = MainMenu.All.Select(entry => entry.Item.ToString()).Append(Search.About).ToList();
        var entries = new List<SearchEntry>();
        var at = new Dictionary<(string, string, string), int>();
        // After the full pass, what is drawn only with adult content off: the same things in another card.
        foreach (var seen in full.Concat(withoutAdult.Where(seen => !inFull.Contains(Key(seen)))).OrderBy(seen => order.IndexOf(seen.Place)))
        {
            if (!Kept(seen))
                continue;

            var key = Key(seen);
            var card = (seen.Place, seen.Card);
            var hint = Tidy(seen.Hint);
            if (at.TryGetValue(key, out var known))
            {
                if (entries[known].Hint.Length == 0 && hint.Length > 0)
                    entries[known] = entries[known] with { Hint = hint };
                if (seen.Title && seen.Card.Length > 0)
                    last[card] = key.Item3;
                continue;
            }

            // A tab's own name alone says nothing its place does not say already.
            if (seen.Card.Length == 0 && key.Item3 == Search.PlaceLabel(seen.Place))
                continue;

            var under = seen.Title ? first.GetValueOrDefault(card, string.Empty) : last.GetValueOrDefault(card, string.Empty);
            if (seen.Title && seen.Card.Length > 0)
            {
                first.TryAdd(card, key.Item3);
                last[card] = key.Item3;
            }

            var needs = inFull.Contains(key)
                ? (everyday.Contains(key) ? SearchNeeds.None : SearchNeeds.Adult) | (plain.Contains(key) ? SearchNeeds.None : SearchNeeds.Developer)
                : SearchNeeds.NoAdult | (plainEveryday.Contains(key) ? SearchNeeds.None : SearchNeeds.Developer);
            at[key] = entries.Count;
            entries.Add(new SearchEntry(key.Item3, hint, seen.Place, seen.Card, under, needs));
        }

        return entries;
    }

    private static string Quoted(string text)
    {
        var made = new StringBuilder(text.Length + 2).Append('"');
        foreach (var c in text)
        {
            made.Append(c switch
            {
                '"' => "\\\"",
                '\\' => "\\\\",
                _ when c < ' ' => " ",
                _ => c.ToString(),
            });
        }

        return made.Append('"').ToString();
    }

    private static string SearchSource(List<SearchEntry> entries)
    {
        var made = new StringBuilder();
        made.Append("namespace Entwine.Windows;\n\n");
        made.Append("// Written by the preview (ENTWINE_ONLY=search with ENTWINE_WRITE=1), not by hand. Its check says when this list is out of date.\n");
        made.Append("internal static partial class Search\n{\n    internal static readonly SearchEntry[] All =\n    [\n");
        foreach (var entry in entries)
        {
            var needs = entry.Needs == SearchNeeds.None ? "SearchNeeds.None"
                : string.Join(" | ", Enum.GetValues<SearchNeeds>().Where(flag => flag != SearchNeeds.None && entry.Needs.HasFlag(flag)).Select(flag => $"SearchNeeds.{flag}"));
            made.Append($"        new({Quoted(entry.Label)}, {Quoted(entry.Hint)}, {Quoted(entry.Place)}, {Quoted(entry.Card)}, {Quoted(entry.Under)}, {needs}),\n");
        }

        made.Append("    ];\n}\n");
        return made.ToString();
    }

    /// <summary> The settings' search: its list is the one the windows give, it finds things, and each one found can be gone to and is marked there. </summary>
    private static int SearchChecks(string outputFolder)
    {
        var (passed, failed) = (0, 0);
        var say = Environment.GetEnvironmentVariable("ENTWINE_SAY") == "1";
        void Check(string name, bool ok)
        {
            if (say)
                Console.WriteLine($"{(ok ? "ok  " : "FAIL")}  {name}");
            if (ok)
            {
                passed++;
                return;
            }

            failed++;
            Console.WriteLine($"FAIL  search: {name}");
        }

        var walk = new Walker(960, 520);
        var list = SearchList(walk);
        var source = SearchSource(list);
        var same = list.SequenceEqual(Search.All);
        if (!same && Environment.GetEnvironmentVariable("ENTWINE_WRITE") == "1")
        {
            File.WriteAllText(SearchIndexPath(), source.Replace("\n", "\r\n"));
            Console.WriteLine($"the search's list is written anew ({list.Count} things, {SearchIndexPath()}): build the plugin and the preview again");
            walk.Done();
            return 1;
        }

        Check($"the search's list in the plugin is the one the windows give now ({Search.All.Length} in the plugin, {list.Count} drawn); when not, run this with ENTWINE_WRITE=1 and build again", same);
        var named = Search.All.Where(entry => SceneNames.Any(name => entry.Label.Contains(name) || entry.Hint.Contains(name))).Select(entry => entry.Label).ToList();
        Check($"nothing in the list carries a name out of the made-up scenes ({(named.Count == 0 ? "none" : string.Join(", ", named))})", named.Count == 0);
        var unsaid = Search.Said.Keys.Where(key => !Search.All.Any(entry => (entry.Place == key.Place || entry.Card == key.Place) && entry.Label == key.Label)).ToList();
        Check($"the words people say all belong to a setting that is there ({string.Join(", ", unsaid)})", unsaid.Count == 0);
        string[] hidden = ["Vagina", "Anus", "Butt", "Thighs", "Belly", "Chest", "How it moves", "How strong", "How wide"];
        var missed = hidden.Where(label => !Search.All.Any(entry => entry.Place == "Body" && entry.Label == label)).ToList();
        Check($"what was behind a fold or another setting is in the list too ({string.Join(", ", missed)} missing)", missed.Count == 0);
        var perPlace = Search.All.GroupBy(entry => entry.Place).ToDictionary(group => group.Key, group => group.Count());
        var empty = MainMenu.All.Select(entry => entry.Item.ToString()).Append(Search.About).Where(place => !perPlace.ContainsKey(place)).ToList();
        Check($"every tab and page has things to find ({string.Join(", ", perPlace.Select(pair => $"{pair.Key} {pair.Value}"))})", empty.Count == 0 && Search.All.Length > 150);

        // What it finds.
        var found = new List<SearchEntry>();
        string First() => found.Count > 0 ? $"{found[0].Label} on {found[0].Place}" : "nothing";
        Search.Find("holds stay", true, false, found);
        Check($"\"holds stay\" finds the tile on Touch first ({First()}, {found.Count} found)", found.Count > 0 && found[0] is { Label: "Holds stay", Place: "Touch" });
        Search.Find("STAY", true, false, found);
        Check($"capitals do not matter, and the start of a name comes before one in the middle ({First()})", found.Count > 1 && found[0].Label.StartsWith("Stay", StringComparison.OrdinalIgnoreCase));
        Search.Find("keys", true, false, found);
        Check($"a tab or page is found by its own name, first ({First()})", found.Count > 0 && found[0] is { Label: "Keys", Card: "" });
        Search.Find("adult content", false, false, found);
        Check($"\"adult content\" is found without adult content, on General ({First()})", found.Any(entry => entry is { Place: "General", Card: "adult" }));
        var adultOnly = Search.All.Where(entry => entry.Needs.HasFlag(SearchNeeds.Adult)).ToList();
        var developerOnly = Search.All.Where(entry => entry.Needs.HasFlag(SearchNeeds.Developer)).ToList();
        Check($"some things are there only with adult content ({adultOnly.Count}) and some only with developer tools ({developerOnly.Count})", adultOnly.Count > 10 && developerOnly.Count > 3);
        var leaks = 0;
        foreach (var entry in adultOnly.Concat(Search.All.Where(entry => entry.Place is "Intimate" or "Toys")))
        {
            Search.Find(entry.Label, false, true, found);
            leaks += found.Count(got => got == entry);
        }

        Check($"without adult content nothing adult is found, by any of their own names ({leaks} found)", leaks == 0);
        var shown = 0;
        foreach (var entry in developerOnly)
        {
            Search.Find(entry.Label, true, false, found);
            shown += found.Count(got => got == entry);
        }

        Check($"without developer tools nothing of theirs is found ({shown} found)", shown == 0);
        Search.Find("reset everything", false, false, found);
        var plainReset = found.Where(entry => entry.Label == "Reset everything").ToList();
        Search.Find("reset everything", true, false, found);
        var adultReset = found.Where(entry => entry.Label == "Reset everything").ToList();
        Check($"a thing that is there with and without adult content is found either way, once ({string.Join(", ", plainReset.Select(entry => entry.Card))} without, {string.Join(", ", adultReset.Select(entry => entry.Card))} with)",
            plainReset.Count == 1 && adultReset.Count == 1);
        var allE = Search.Find("e", true, true, found);
        Check($"a list that is cut says so: the best {found.Count} of {allE}", found.Count == 60 && allE > 60);
        Search.Find("companions", true, true, found);
        Check($"a tab is found once by its own name, not again as its card of the same name ({found.Count(entry => entry is { Label: "Companions", Place: "Companions" })} named Companions there)", found.Count(entry => entry is { Label: "Companions", Place: "Companions" }) == 1);
        foreach (var word in new[] { "dialogue", "talk box", "speech" })
        {
            Search.Find(word, false, false, found);
            Check($"\"{word}\" finds the Dialogs page ({First()})", found.Any(entry => entry.Place == "Dialogs"));
        }

        // Two rows on Intimate are called Full: each has everyday words of its own.
        Search.Find("old menu", true, false, found);
        Check($"\"old menu\" finds the menu that was there before, and no moment ({string.Join(", ", found.Select(entry => $"{entry.Label} in {entry.Card}"))})", found.Any(entry => entry is { Label: "Full", Card: "intimate-menu" }) && !found.Any(entry => entry.Card == "moments"));
        foreach (var (word, label) in new[] { ("creampie", "Full"), ("pussy", "In the vagina"), ("ass", "In the anus"), ("blowjob", "In the mouth") })
        {
            Search.Find(word, true, false, found);
            Check($"\"{word}\" finds the moment {label} ({found.Count} found)", found.Any(entry => entry.Label == label && entry.Card == "moments") && !found.Any(entry => entry is { Label: "Full", Card: "intimate-menu" }));
        }

        Search.Find("zzqx", true, true, found);
        Check("a word that is nowhere finds nothing", found.Count == 0);
        Search.Find("   ", true, true, found);
        Check("blanks alone find nothing", found.Count == 0);

        // Going there: every one of them, folds shut, from wherever the page was left.
        var (game, companions) = SearchScene(adult: true, developer: true);
        var places = SearchPlaces(game, companions).ToDictionary(place => place.Place);
        foreach (var (_, window, size, _) in places.Values)
        {
            walk.AllFolds(window, false);
            walk.Frames(window, size, 6);
        }

        var (byRow, byCard) = (0, new List<string>());
        var lost = new List<string>();
        var cut = new List<string>();
        foreach (var entry in Search.All)
        {
            var (_, window, size, _) = places[entry.Place];
            var adultNow = !entry.Needs.HasFlag(SearchNeeds.NoAdult);
            (game.Config.AdultContent, companions.Config.AdultContent) = (adultNow, adultNow);
            walk.AllFolds(window, false);
            Search.PointAt(entry);
            walk.Frames(window, size, 24);
            var marked = Search.Marked;
            var name = $"{entry.Label} ({entry.Place}, {entry.Card})";
            if (marked.Frame != walk.Frame)
                lost.Add(FormattableString.Invariant($"{name} page at {walk.Seen(window is MainWindow ? "main" : "settings").At:0} of {walk.Seen(window is MainWindow ? "main" : "settings").Most:0}"));
            else if (marked.Row)
                byRow++;
            else
                byCard.Add(name);

            // The marker lies in the window, and is more than a sliver of what it marks.
            if (marked.Frame == walk.Frame && (marked.Min.Y < walk.At.Y || marked.Max.Y > walk.At.Y + size.Y || marked.Max.Y - marked.Min.Y < 10f))
                cut.Add(name);
        }

        (game.Config.AdultContent, companions.Config.AdultContent) = (true, true);
        Search.Forget();
        Check($"every one of the {Search.All.Length} things can be gone to with its folds shut: {byRow} are marked themselves, {byCard.Count} by their card, {lost.Count} not at all"
              + (lost.Count > 0 ? $" ({string.Join("; ", lost.Take(12))})" : string.Empty), lost.Count == 0);
        Check($"nearly all are marked themselves and not only by their card ({byCard.Count}: {string.Join("; ", byCard.Take(16))})", byCard.Count <= Search.All.Length / 20);
        Check($"the marker is in view each time ({cut.Count} not: {string.Join("; ", cut.Take(8))})", cut.Count == 0);

        // After a while the page is the user's again: the wheel moves it although the marker is still up.
        if (Search.All.FirstOrDefault(entry => entry is { Place: "Tools", Card: "advanced" }) is { Label.Length: > 0 } far)
        {
            var (_, window, size, mouse) = places["Tools"];
            Search.PointAt(far);
            walk.Frames(window, size, 30);
            var before = walk.Seen("settings").At;
            walk.Screen.Wheel(mouse, 3f);
            walk.Frames(window, size, 4);
            var after = walk.Seen("settings").At;
            Check(FormattableString.Invariant($"once it is in view the page can be scrolled again ({before:0} to {after:0} px)"), before > 50f && after < before - 20f);
            Search.Forget();
            walk.Frames(window, size, 2);
            Check("with nothing pointed at there is no marker", Search.Marked.Frame != walk.Frame);
        }

        SearchBoxChecks(Check, walk, game, outputFolder);
        walk.Done();
        WhileEditing(Check, companions, "Lina Faye", "a companion");
        WhileEditing(Check, game, "Brio Two", "somebody set up by hand");
        Console.WriteLine($"the settings' search: {passed} passed, {failed} failed");
        return failed;
    }

    /// <summary> Everything of Body and Touch looked for while somebody else is edited: marked on their page where they have it, and otherwise on the user's own. </summary>
    private static void WhileEditing(Action<string, bool> check, FakeGame game, string who, string kind)
    {
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        (game.Config.AdultContent, game.Config.DebugSetups) = (true, true);
        var size = new Vector2(470, 660);
        var walk = new Walker(510, 700);
        var main = Editing(game.Plugin, who);

        // What these two bodies do not have: a line on the page says so, and the card is marked.
        string[] lacks = ["Penis", "Butt", "Thighs", "Belly"];
        var go = typeof(MainWindow).GetMethod("GoToFound", hidden)!;
        var (theirs, own, wrong) = (0, new List<string>(), new List<string>());
        foreach (var entry in Search.All.Where(entry => entry.Place is "Body" or "Touch" && !entry.Needs.HasFlag(SearchNeeds.NoAdult) && !entry.Needs.HasFlag(SearchNeeds.Developer)))
        {
            game.Plugin.EditingWho = who;
            walk.Frames(main, size, 2);
            go.Invoke(main, [entry]);
            walk.Frames(main, size, 24);
            var stays = game.Plugin.EditingWho == who;
            if (stays)
                theirs++;
            else
                own.Add(entry.Label);
            if (Search.Marked.Frame != walk.Frame || Search.Marked.Row == lacks.Contains(entry.Label))
                wrong.Add($"{entry.Label} ({entry.Place}, {(stays ? "theirs" : "own")})");
        }

        Search.Forget();
        game.Plugin.EditingWho = string.Empty;
        walk.Done();
        check($"looking for something while editing {kind} marks it each time: {theirs} on their page, {own.Count} on the user's own ({string.Join(", ", own)}); not marked: {string.Join("; ", wrong)}", theirs > 0 && wrong.Count == 0);
    }

    /// <summary> The box at the right of the page's title: typing lists what is found where the page is, a click goes there, the cross empties it. </summary>
    private static void SearchBoxChecks(Action<string, bool> check, Walker walk, FakeGame game, string outputFolder)
    {
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        var settings = new SettingsWindow(game.Plugin);
        SetPage(settings, SettingsWindow.Page.General, "Aria Vale");
        var size = new Vector2(800, 520);
        var screen = walk.Screen;
        var finder = (Finder)typeof(SettingsWindow).GetField("finder", hidden)!.GetValue(settings)!;
        bool Listing() => finder.Shown;
        string Text() => finder.Text;
        void Click(Vector2 at)
        {
            screen.Press(at);
            walk.Frames(settings, size, 2);
            screen.Release();
            walk.Frames(settings, size, 2);
        }

        walk.Frames(settings, size, 4);
        var box = Finder.BoxSeen;
        check($"the search box is in the page's head, at its right, with no cross while empty ({box.Min.X:0},{box.Min.Y:0} to {box.Max.X:0},{box.Max.Y:0})",
            box.Max.X > box.Min.X && box.Min.Y < walk.At.Y + 70f && box.Min.X > walk.At.X + size.X * 0.5f && Finder.ClearSeen == default && !Listing());

        Click((box.Min + box.Max) * 0.5f);
        foreach (var c in "stay")
            ImGui.GetIO().AddInputCharacter(c);
        walk.Frames(settings, size, 4);
        var listed = Finder.FoundSeen.ToList();
        check($"typed \"stay\": the page lists what was found, each with where it is ({listed.Count}: {string.Join("; ", listed.Take(4).Select(row => $"{row.Label} · {row.Where}"))})",
            Text() == "stay" && Listing() && listed.Count > 1 && listed.Any(row => row is { Label: "Holds stay" } && row.Where.StartsWith("Main window > Touch", StringComparison.Ordinal)));
        check("...and the cross is at the end of the box", Finder.ClearSeen.Max.X > Finder.ClearSeen.Min.X && Finder.ClearSeen.Min.X >= Finder.BoxSeen.Max.X - 1f);
        screen.MoveMouse(new Vector2(-10_000f, -10_000f));
        walk.Frames(settings, size, 2);
        screen.Save(Path.Combine(outputFolder, "settings-search.png"));

        // General is a page of the settings: a click on something found there shows that page, marked, and keeps the text.
        Click(walk.At + new Vector2(60f, 24f));
        finder.Text = "adult content";
        walk.Frames(settings, size, 3);
        finder.Shown = true;
        walk.Frames(settings, size, 3);
        var general = Search.All.First(entry => entry is { Place: "General", Card: "adult" });
        settings.GoTo(general);
        walk.Frames(settings, size, 20);
        check($"going to one on a page of the settings shows that page with the marker on it, and the box keeps its text (\"{Text()}\")",
            !Listing() && Text() == "adult content" && Search.Marked.Frame == walk.Frame);
        screen.Save(Path.Combine(outputFolder, "settings-search-marked.png"));

        Click((Finder.BoxSeen.Min + Finder.BoxSeen.Max) * 0.5f);
        check("a click in the box brings the list back", Listing());
        var cross = Finder.ClearSeen;
        Click((cross.Min + cross.Max) * 0.5f);
        walk.Frames(settings, size, 3);
        check($"the cross empties the box and the page is back (\"{Text()}\")", Text().Length == 0 && !Listing() && Finder.ClearSeen == default);
        Search.Forget();
    }
}
