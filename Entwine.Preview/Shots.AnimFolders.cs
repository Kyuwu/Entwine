using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Anims;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The folders of the Animations tab, on a list as long as somebody with many mods has: their pictures, and everything in them pressed as a user would. </summary>
internal static partial class Shots
{
    private static readonly Vector2 AnimNarrow = new(430, 620);
    private static readonly string[] Ten = ["Loved", "Last played", "Cuddles", "Standing", "Carrying", "Sitting", "One lying down", "Both lying down", "Chair or bench", "In bed"];

    /// <summary> The card's lower line with the shot off and on: no sign lies on another, whatever goes on, and nothing moves when it is switched. </summary>
    private static void ShotFits(Hand card, PretendStage stage, Vector2 size, Action<string, bool> check)
    {
        if (stage.State != AnimState.Playing)
        {
            check($"at {size.X} no shot of nothing", card.Seen.Shot == default);
            return;
        }

        // An icon button is 27 wide: so far apart their middles are at the least.
        const float apart = 26.5f;
        var (shot, end, cog, swap) = (card.Seen.Shot, card.Seen.End, card.Seen.Tools, card.Seen.Swap);
        check($"at {size.X} the shot stands beside Stop, and the cog above them ({shot.X:F0}, {end.X:F0}; {cog.X:F0})", shot != default && end.X - shot.X >= apart && MathF.Abs(end.Y - shot.Y) < 0.5f && cog.Y < end.Y - apart && cog.X <= 20 + size.X - 12f);
        card.Click(shot);
        card.Frames(2);
        check($"at {size.X} switched on nothing moves", card.Seen.Shot == shot && card.Seen.End == end && card.Seen.Tools == cog && card.Seen.Swap == swap);
        card.Click(card.Seen.Shot);
        card.Frames(2);
        check($"at {size.X} and off again", card.Seen.Shot == shot);
    }

    private static Vector2 TileIn(MainWindow.AnimsSeen seen, string name) => seen.Tiles.Where(t => t.Name == name).Select(t => (t.Min + t.Max) * 0.5f).First();
    private static Vector2 WayIn(MainWindow.AnimsSeen seen, string name) => seen.Narrows.First(n => n.Name == name).Middle;

    /// <summary> Presses something in the tab once, and leaves the mouse outside. </summary>
    private static void Press(MainWindow window, Vector2 size, Func<MainWindow.AnimsSeen, Vector2> what)
    {
        var hand = new Hand(window, size);
        hand.Frames(3);

        // Down to it, where the window is too low for all of them.
        hand.To(what);
        hand.Click(what(hand.Seen));
        hand.Rest(new Vector2(-1000f));
        Settle(window, size);
    }

    private static void FolderPictures(ManyAnims many)
    {
        foreach (var (size, name) in new[] { (AnimSize, "470"), (AnimNarrow, "430") })
        {
            // The first time: the mods are read, and then all folders are there at once.
            var stage = many.Stage();
            (stage.Ready, stage.Progress, stage.Shows) = (false, 0.42f, _ => false);
            var main = AnimTab(stage);
            Shoot($"folders-first-look-{name}", Settle(main, size), size);
            (stage.Ready, stage.Progress, stage.Shows) = (true, 1f, _ => true);
            Shoot($"folders-open-{name}", Settle(main, size), size);

            Press(main, size, seen => TileIn(seen, "Standing"));
            Shoot($"folders-one-{name}", main, size);
            Press(main, size, seen => TileIn(seen, "Forehead kiss"));
            Shoot($"folders-playing-{name}", main, size);
            Press(main, size, seen => seen.Back);
            Shoot($"folders-back-while-playing-{name}", main, size);

            stage.Stop();
            Press(main, size, seen => TileIn(seen, "Chair or bench"));
            Press(main, size, seen => WayIn(seen, "Calm"));
            Shoot($"folders-row-{name}", main, size);

            main = AnimTab(many.Stage());
            TypeSearch(main, size, "night");
            Shoot($"folders-search-{name}", main, size);

            // With only everyday ones: a few are one wall, and many are sorted by how the two are.
            main = AnimTab(many.Stage(everyday: true));
            Shoot($"folders-everyday-many-{name}", Settle(main, size), size);
            stage = many.Stage();
            stage.Shows = t => !t.Adult;
            Shoot($"folders-everyday-few-{name}", Settle(AnimTab(stage), size), size);

            // The mouse on a folder; waiting for somebody; and a long name beside Stop.
            main = AnimTab(many.Stage());
            Settle(main, size);
            hoverNext = Near(main, size, seen => TileIn(seen, "Sitting"));
            Shoot($"folders-hover-{name}", main, size);
            stage = many.Stage();
            stage.People = [new AnimPerson("Seraphina Featherstonehaugh Vale", AnimJoins.SaysYes), AnimPerson.Nobody];
            stage.Pick(stage.People[0]);
            main = AnimTab(stage);
            Settle(main, size);
            Press(main, size, seen => TileIn(seen, "Chair or bench"));
            Press(main, size, seen => TileIn(seen, "Tea for two"));
            Shoot($"folders-long-name-{name}", main, size);
            Press(main, size, seen => seen.Back);
            Shoot($"folders-back-while-waiting-{name}", main, size);
        }

        // Where they are seen less often: a large window and a low one, larger letters, the other look, as a page of the settings.
        var wide = new Vector2(1180, 900);
        Shoot("folders-wide", Settle(AnimTab(many.Stage()), wide), wide);
        var low = new Vector2(470, 420);
        Shoot("folders-low", Settle(AnimTab(many.Stage()), low), low);
        var least = new Vector2(430, 560);
        Shoot("folders-least-430", Settle(AnimTab(many.Stage(times: 2)), least), least);
        var broad = new Vector2(900, 480);
        var named = many.Stage();
        named.People = [new AnimPerson("Alphonse Winterbourne", AnimJoins.AtOnce), AnimPerson.Nobody];
        named.Pick(named.People[0]);
        var beside = AnimTab(named);
        Settle(beside, broad);
        Press(beside, broad, seen => TileIn(seen, "Sitting"));
        Shoot("folders-one-wide", beside, broad);
        Shoot("folders-large", Settle(AnimTab(many.Stage()), AnimSize * 1.5f, 1.5f), AnimSize * 1.5f, 1.5f);
        // Somebody who receives: pink is the user, blue the other one, in the line on top as in the everyday one that plays.
        var receives = many.Stage();
        receives.Receiver = true;
        var pink = AnimTab(receives);
        Settle(pink, AnimSize);
        Press(pink, AnimSize, seen => TileIn(seen, "Cuddles"));
        Press(pink, AnimSize, seen => TileIn(seen, seen.Tiles[0].Name));
        Shoot("folders-receiver", pink, AnimSize);
        Theme.Snap(Palette.Intimate);
        Shoot("folders-intimate-look", Settle(AnimTab(many.Stage()), AnimSize), AnimSize);
        Theme.Snap(Palette.Entwine);
        var game = CompanionGame(("Lina Faye", Following));
        game.Animations = many.Stage();
        game.Config.MainShown = MainMenu.Switched(null, MainItem.Animations, false);
        var settings = new SettingsWindow(game.Plugin);
        settings.ShowTab(MainItem.Animations);
        Settle(settings, new Vector2(800, 580));
        Shoot("folders-as-page", settings, new Vector2(800, 580));
    }

    /// <summary> The folders used as a user would, press by press. </summary>
    private static int FolderChecks(ManyAnims many)
    {
        var (passed, failed) = (0, 0);
        void Check(string name, bool ok)
        {
            (passed, failed) = ok ? (passed + 1, failed) : (passed, failed + 1);
            if (!ok)
                Console.WriteLine($"  FAILED: animations tab, folders: {name}");
        }

        var stage = many.Stage();
        var main = AnimTab(stage);
        Settle(main, AnimSize);
        var hand = new Hand(main, AnimSize);
        hand.Frames(4);
        List<string> Shown() => hand.Seen.Tiles.Select(t => t.Name).ToList();
        string Ways() => string.Join(", ", hand.Seen.Narrows.Select(n => n.Name));
        Vector2 Way(string name) => WayIn(hand.Seen, name);
        AnimTile Tile(string name) => stage.Tiles.First(t => t.Name == name);
        string Asked()
        {
            var words = string.Join(", ", stage.Asked);
            stage.Asked.Clear();
            return words;
        }

        Check($"the tab opens on ten folders ({string.Join(", ", Shown())})", Shown().SequenceEqual(Ten));
        Check($"all of them in sight at 470 by 660 (down to {hand.Seen.Tiles.Max(t => t.Max.Y):F0})", hand.Seen.Tiles.All(t => t.Max.Y <= 20 + 660));
        var counts = many.Tiles.GroupBy(t => t.Adult ? t.Kind.Folder : AnimFolder.Cuddles).OrderBy(g => g.Key).Select(g => g.Count()).ToArray();
        Check($"each animation is in one of the eight ({string.Join(", ", counts)})", many.Tiles.Count == 289 && counts.SequenceEqual([14, 57, 14, 46, 76, 21, 45, 16]));
        Check($"each has a picture, that shows what it is called and is no other folder's ({string.Join(", ", hand.Seen.Pictures)})", hand.Seen.Pictures.Count == 10 && hand.Seen.Pictures.All(p => p.There && (p.Folder is "Loved" or "Last played" || Tile(p.Name).Kind.Plain))
            && hand.Seen.Pictures.DistinctBy(p => p.Name).Count() == 10);
        Check($"only their ten pictures are asked for ({stage.Looked.Count})", stage.Looked.Count == 10);
        var narrow = AnimTab(many.Stage());
        Settle(narrow, AnimNarrow);
        var small = new Hand(narrow, AnimNarrow);
        small.Frames(4);
        Check($"and at 430 by 620 six of them, the rest under those ({small.Seen.Tiles.Count(t => t.Max.Y <= 20 + 620)})", small.Seen.Tiles.Count == 10 && small.Seen.Tiles.Count(t => t.Max.Y <= 20 + 620) >= 6);

        // Two clicks to a loved one.
        hand = new Hand(main, AnimSize);
        hand.Frames(4);
        hand.Click(hand.On("Loved"));
        hand.Frames(2);
        Check($"Loved opens on the loved ones, without a row to narrow nine ({string.Join(", ", Shown())})", Shown().Contains("Sunday hug") && Shown().All(n => stage.Loved(Tile(n))) && Ways().Length == 0);
        hand.Frames(30);
        hand.Click(hand.On("Sunday hug"));
        Check("a second click plays one", Asked() == "play Sunday hug" && stage.State == AnimState.Playing);
        hand.Click(hand.Heart("Waltz"));
        Check("a heart taken away leaves the tile where it is until the folder is opened again", Asked() == "unlove Waltz" && Shown().Contains("Waltz"));
        hand.Click(hand.Seen.Back);
        hand.Frames(3);
        Check($"the arrow brings the folders back ({string.Join(", ", Shown().Order())})", Shown().Order().SequenceEqual(Ten.Order()) && hand.Seen.Back == default && hand.Seen.End != default);
        hand.Click(hand.On("Loved"));
        hand.Frames(2);
        Check($"...and opened again it is gone ({string.Join(", ", Shown())})", !Shown().Contains("Waltz") && Shown().Contains("Sunday hug"));

        // Where one is from is said once the mouse rests on it, and not for every one it only passes.
        hand.Seen.From = string.Empty;
        hand.Rest(hand.On("Sunday hug"));
        hand.Frames(6);
        var brief = hand.Seen.From;
        hand.Frames(40);
        Check($"the mouse on one for a moment says nothing (\"{brief}\"), and resting there which mod it is from (\"{hand.Seen.From}\")", brief.Length == 0 && hand.Seen.From.StartsWith("Evening pack", StringComparison.Ordinal));
        hand.Rest(new Vector2(-1000f));
        hand.Frames(2);
        hand.Click(hand.Seen.Back);
        hand.Frames(3);

        // The way back is one button at one spot, whoever is picked and whatever goes on.
        foreach (var size in new[] { AnimSize, AnimNarrow })
        {
            var still = many.Stage();
            still.People = [PretendStage.Lina, new AnimPerson("Seraphina Featherstonehaugh Vale", AnimJoins.SaysYes), AnimPerson.Nobody];
            var tab = AnimTab(still);
            Settle(tab, size);
            var line = new Hand(tab, size);
            line.Frames(4);
            line.To(seen => TileIn(seen, "Both lying down"));
            line.Click(line.On("Both lying down"));
            line.Frames(2);
            var (back, places, fixedAt) = (line.Seen.Back, new List<Vector2>(), new List<(Vector2, Vector2, Vector2, Vector2)>());
            foreach (var person in still.People)
            {
                still.Pick(person);
                line.Frames(2);
                places.Add(line.Seen.Back);
                still.Play(still.Tiles.First(t => t.Kind.Folder == AnimFolder.BothLie));
                line.Frames(2);
                places.Add(line.Seen.Back);
                ShotFits(line, still, size, Check);
                places.Add(line.Seen.Back);
                Check($"at {size.X} the way back stands under the card and ends before the search, {still.State} ({line.Seen.BackEnd.X:F0}, {line.Seen.Search.X:F0})", line.Seen.BackEnd.X < line.Seen.Search.X - 20f && line.Seen.BackStart.Y > line.Seen.WhoEnd.Y + 30f);
                fixedAt.Add((line.Seen.Lead, line.Seen.Who, line.Seen.Tools, line.Seen.MainAt));
            }

            Check($"at {size.X} the way back never moves ({string.Join(", ", places)})", places.All(p => p == back));

            Check($"at {size.X} nothing on the card moves, whoever is picked and whatever goes on ({string.Join("; ", fixedAt.Distinct())})", fixedAt.Distinct().Count() == 1);

            // One that a pair chose has no tile here: the card names it, and has its arrows and its Stop where they always are.
            var stop = line.Seen.MainAt;
            still.Pick(still.People[1]);
            still.PlaysTheirs("Bench Hug");
            line.Frames(2);
            Check($"at {size.X} one that a pair chose can be swapped and stopped (\"{line.Seen.Title}\", \"{line.Seen.Said}\")", line.Seen.Swap != default && line.Seen.End == stop && line.Seen.Main == "Stop" && line.Seen.Picks == default);
            ShotFits(line, still, size, Check);
            Shoot($"animtab-theirs-{size.X}", Settle(tab, size), size);
            line.Click(line.Seen.BackEnd - new Vector2(8f, 10f));
            line.Frames(2);
            Check($"at {size.X} a click on the end of its name goes back as well", line.Seen.Tiles.Count == 10);
        }

        // Narrowed, and what that survives.
        hand = new Hand(main, AnimSize);
        hand.Frames(4);
        hand.Click(hand.On("Chair or bench"));
        hand.Frames(2);
        Check($"a large one offers what it can be narrowed to ({Ways()})", Ways() == "All, Face to face, From behind, Calm, Lively");
        foreach (var (name, way) in new[] { ("Face to face", AnimWays.Facing), ("From behind", AnimWays.Behind), ("Lively", AnimWays.Lively), ("Calm", AnimWays.Calm) })
        {
            hand.Click(Way(name));
            hand.Frames(2);
            Check($"{name} leaves those that are ({string.Join(", ", Shown())})", Shown().Count > 3 && Shown().Where(n => n != stage.Now?.Name).All(n => (Tile(n).Kind.Ways & way) != 0));
        }

        var before = Shown().Order().ToArray();
        var one = Shown()[1];
        hand.Click(hand.On(one));
        hand.Frames(2);
        Check("playing one changes neither the folder nor the choice", Shown().Order().SequenceEqual(before) && Ways().Length > 0);
        hand.ClickEnd();
        hand.Frames(2);
        Check("nor does stopping", stage.State == AnimState.Nothing && Shown().Order().SequenceEqual(before));
        stage.Pick(PretendStage.Mira);
        hand.Frames(2);
        Check("nor another person", Shown().Order().SequenceEqual(before));
        main.Show(MainWindow.Tab.Overview);
        hand.Frames(3);
        main.Show(MainWindow.Tab.Animations);
        hand.Frames(3);
        Check("nor another tab in between", Shown().Order().SequenceEqual(before) && hand.Seen.Back != default);
        stage.Shows = _ => false;
        hand.Frames(3);
        var (away, empty) = (hand.Seen.Back == default && Ways().Length == 0, hand.Seen.Quiet);
        stage.Shows = _ => true;
        hand.Frames(3);
        Check($"nor a moment without any, as between two zones (\"{empty}\")", away && empty.Length > 0 && Shown().Order().SequenceEqual(before) && hand.Seen.Back != default);
        stage.Shows = t => t.Name != before[0];
        hand.Frames(3);
        Check($"nor a mod that goes meanwhile: only its own is gone ({string.Join(", ", Shown().Order())})", !Shown().Contains(before[0]) && before.Skip(1).All(Shown().Contains) && hand.Seen.Back != default);
        stage.Shows = _ => true;
        hand.Frames(3);

        // The search goes through everything, and closing it leads back to the same place.
        hand.Click(hand.Seen.Search);
        hand.Frames(3);
        foreach (var letter in "night")
            ImGui.GetIO().AddInputCharacter(letter);
        hand.Frames(4);
        Check($"a search in a folder finds in all of them ({string.Join(", ", Shown())})", Shown().Contains("Night ride") && Shown().Contains("Night watch") && hand.Seen.Back == default && Ways().Length == 0);
        hand.Click(hand.Seen.Close);
        hand.Frames(3);
        Check("closing it leads back to the folder and the choice", Shown().Order().SequenceEqual(before));

        hand.Click(Way("All"));
        hand.Frames(2);
        Check("All brings back everything in the folder with one click", Shown().Any(n => (Tile(n).Kind.Ways & AnimWays.Calm) == 0));
        hand.Click(Way("Lively"));
        hand.Click(hand.Seen.Back);
        hand.Frames(3);
        hand.Click(hand.On("Standing"));
        hand.Frames(3);
        Check($"a choice never goes along into another folder ({string.Join(", ", Shown().Take(4))})", Shown().Any(n => (Tile(n).Kind.Ways & AnimWays.Lively) == 0));

        // What was played last: only what came to play.
        string[] Lately() => [.. stage.Lately.Select(t => t.Name)];
        var played = Lately();
        hand.Click(hand.Seen.Back);
        hand.Frames(3);
        hand.Click(hand.On("Carrying"));
        hand.Frames(3);
        hand.Click(hand.On("Princess carry"));
        hand.Click(hand.Seen.Back);
        hand.Frames(3);
        Check($"while somebody is waited for it is on the folder of the last played ({stage.State}, {hand.Seen.Pictures.First(p => p.Folder == "Last played").Name})", stage.State == AnimState.Waiting && hand.Seen.Pictures.First(p => p.Folder == "Last played").Name == "Princess carry");
        stage.Fails("Mira could not come.");
        hand.Frames(3);
        Check($"nobody came: it is not one of them ({hand.Seen.Pictures.First(p => p.Folder == "Last played").Name})", hand.Seen.Pictures.First(p => p.Folder == "Last played").Name == played[0] && Lately().SequenceEqual(played));
        stage.Pick(PretendStage.Lina);
        hand.Click(hand.On("Carrying"));
        hand.Frames(3);
        hand.Click(hand.On("Princess carry"));
        hand.Click(hand.Seen.Back);
        hand.Frames(3);
        hand.Click(hand.On("Last played"));
        hand.Frames(3);
        Check($"what plays is the first of the last played ({string.Join(", ", Shown().Take(3))})", Lately()[0] == "Princess carry" && hand.Seen.Tiles.MinBy(t => t.Min.Y * 1000 + t.Min.X).Name == "Princess carry");
        hand.Click(hand.Seen.Back);
        hand.Frames(3);

        // A folder under the mouse leafs through what is in it, and stands still under a click.
        stage.Looked.Clear();
        hand.Rest(hand.On("Sitting"));
        var leafed = new HashSet<string>();
        for (var i = 0; i < 12; i++)
        {
            hand.Frames(20);
            leafed.Add(hand.Seen.Pictures.First(p => p.Folder == "Sitting").Name);
            System.Threading.Thread.Sleep(5);
        }

        Check($"a folder under the mouse shows one after the other of its own ({string.Join(", ", leafed)})", leafed.Count >= 3 && leafed.All(n => Tile(n).Kind.Folder == AnimFolder.Sitting) && stage.Looked.Count(n => Tile(n).Kind.Folder == AnimFolder.Sitting) >= 3);
        hand.Rest(new Vector2(-1000f));

        // Others come and go while the folders are looked at: no picture changes for that, but the one that is gone.
        (string, string)[] Pictures() => [.. hand.Seen.Pictures.Select(p => (p.Folder, p.Name)).Order()];
        var pictures = Pictures();
        stage.Shows = t => pictures.Any(p => p.Item2 == t.Name) || t.Name[0] > 'F';
        hand.Frames(3);
        var fewer = Pictures();
        stage.Shows = _ => true;
        hand.Frames(3);
        Check($"mods that come and go leave the pictures as they are ({string.Join(", ", fewer)})", fewer.SequenceEqual(pictures) && Pictures().SequenceEqual(pictures) && Shown().Order().SequenceEqual(Ten.Order()));
        stage.Shows = t => t.Name != pictures.First(p => p.Item1 == "In bed").Item2;
        hand.Frames(3);
        Check($"a picture whose mod is gone is another one then ({Pictures().First(p => p.Item1 == "In bed")})", Pictures().Zip(pictures).All(p => p.First.Item1 == p.Second.Item1 && p.First == p.Second != (p.First.Item1 == "In bed")));
        stage.Shows = _ => true;
        hand.Frames(3);

        // The search opened and left empty: the folders are still there, and one that is opened then has its way back.
        hand.Click(hand.Seen.Search);
        hand.Frames(3);
        var stays = Shown().Order().SequenceEqual(Ten.Order());
        hand.Click(hand.On("Standing"));
        hand.Frames(3);
        Check("a folder opened with the search open and empty has its way back", stays && hand.Seen.Back != default && Shown().All(n => Tile(n).Kind.Folder == AnimFolder.Standing));
        hand.Click(hand.Seen.Back);
        hand.Frames(3);
        Check("...and it is one click", Shown().Order().SequenceEqual(Ten.Order()));

        FolderFills(many, Check);
        FolderSlips(many, Check);
        FolderSearch(many, Check);
        FolderNames(many, Check);

        // What the sorting says of figures anybody can see: by the code the game uses.
        var figures = MadeUpAnims.Many().ToDictionary(a => a.Tile.Name, a => AnimKind.Of(a.Tile.Anim.Place, a.Tile.OwnSpots, a.Clips), StringComparer.Ordinal);
        foreach (var (name, folder, ways, plain) in new[]
        {
            ("Waltz", AnimFolder.Standing, AnimWays.Facing | AnimWays.Lively, true), ("Back hug", AnimFolder.Standing, AnimWays.Behind | AnimWays.Calm, true), ("Princess carry", AnimFolder.Carrying, AnimWays.Calm, true),
            ("Side by side", AnimFolder.Standing, AnimWays.Calm, true), ("Back to back", AnimFolder.Sitting, AnimWays.Calm, true), ("Lap pillow", AnimFolder.OneLies, AnimWays.Calm, true),
            ("Big spoon", AnimFolder.BothLie, AnimWays.Behind | AnimWays.Calm, true), ("Two readers", AnimFolder.Seat, AnimWays.Calm, true), ("Shoulder rub", AnimFolder.Seat, AnimWays.Calm, false), ("Sleeping in", AnimFolder.Bed, AnimWays.Calm, true),
        })
            Check($"{name} is {figures[name]}", figures[name] == new AnimKind(folder, ways, plain));

        // A short list needs none of this, nor does one with everyday ones only that is as short; many of those are sorted by how the two are.
        string[] Opens(PretendStage on)
        {
            var tab = AnimTab(on);
            Settle(tab, AnimSize);
            var other = new Hand(tab, AnimSize);
            other.Frames(4);
            return [.. other.Seen.Tiles.Select(t => t.Name)];
        }

        var few = Opens(new PretendStage(MadeUpAnims.Tiles()));
        Check($"with a dozen animations there are no folders ({string.Join(", ", few)})", few.Contains("Slow dance") && !few.Contains("Standing"));
        stage = many.Stage();
        stage.Shows = t => !t.Adult;
        few = Opens(stage);
        Check($"nor with adult content off and fourteen left ({string.Join(", ", few)})", few.Contains("Bear hug") && !few.Contains("Cuddles") && !few.Contains("Loved"));
        few = Opens(many.Stage(everyday: true));
        Check($"many everyday ones are in the same folders, without the cuddles ({string.Join(", ", few)})", few.SequenceEqual(Ten.Where(n => n != "Cuddles")));

        // Off while a folder is open: what is left is shown, and nothing says that there was more.
        stage = many.Stage();
        main = AnimTab(stage);
        Settle(main, AnimSize);
        hand = new Hand(main, AnimSize);
        hand.Frames(3);
        hand.Click(hand.On("Standing"));
        hand.Frames(3);
        stage.Shows = t => !t.Adult;
        hand.Frames(3);
        Check($"adult content off while a folder is open: the everyday ones, and no way back to anywhere ({string.Join(", ", Shown())})", hand.Seen.Back == default && Ways().Length == 0 && Shown().Count > 5 && Shown().All(n => !Tile(n).Adult));
        stage.Shows = _ => true;
        hand.Frames(3);
        Check("...and on again: the folders", Shown().SequenceEqual(Ten));

        Console.WriteLine($"the folders of the Animations tab: {passed} passed, {failed} failed");
        return failed;
    }

    private static Hand Opened(PretendStage stage, Vector2 size)
    {
        var tab = AnimTab(stage);
        Settle(tab, size);
        var hand = new Hand(tab, size);
        hand.Frames(4);
        return hand;
    }

    /// <summary> Folders opened and closed with two clicks, as on the desktop: the second one is meant for nothing that it lands on. </summary>
    private static void FolderSlips(ManyAnims many, Action<string, bool> check)
    {
        foreach (var size in new[] { AnimSize, AnimNarrow, new Vector2(900, 660) })
        {
            var asked = new List<string>();
            foreach (var folder in Ten)
            {
                var stage = many.Stage();
                var hand = Opened(stage, size);
                stage.Asked.Clear();
                hand.To(seen => TileIn(seen, folder));
                hand.Click(hand.On(folder), 2);
                if (stage.Asked.Count > 0 || hand.Seen.Back == default)
                    asked.Add($"{folder}: {string.Join(", ", stage.Asked)}");
            }

            check($"at {size.X} two clicks on a folder open it and nothing more ({string.Join("; ", asked)})", asked.Count == 0);
        }

        var slips = many.Stage();
        var main = Opened(slips, AnimSize);
        slips.Asked.Clear();
        main.Click(main.Heart("Loved"), 2);
        check($"nor do two on the sign of the loved ones take a heart away ({string.Join(", ", slips.Asked)})", slips.Asked.Count == 0 && main.Seen.Back != default);
        main.Click(main.Seen.Back);
        main.Frames(3);
        slips.Asked.Clear();
        main.Click(main.On("Standing") with { Y = main.Tile("Standing").Min.Y + 8f });
        main.Click(main.On("Waltz"));
        check($"a quick click somewhere else is one that is meant ({string.Join(", ", slips.Asked)})", slips.Asked.SequenceEqual(["play Waltz"]));

        // Everyday ones only: there the first line of folders is large ones, and what they can be narrowed to comes up under the mouse.
        slips = many.Stage(everyday: true);
        slips.Shows = t => !slips.Loved(t);
        slips.Played([]);
        main = Opened(slips, AnimSize);
        var first = main.Seen.Tiles[0];
        main.Click(first.Min + new Vector2(100f, 2f), 2);
        main.Frames(2);
        var only = typeof(MainWindow).GetField("animOnly", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(main.Window);
        check($"nor do two on its upper edge narrow it ({first.Name}, {only})", main.Seen.Narrows.Count > 0 && main.Seen.Narrows.All(n => MathF.Abs(n.Middle.Y - first.Min.Y) < 24f) && only is AnimWays.None);

        // Where the arrow was the search is once the folders are back.
        slips = many.Stage();
        main = Opened(slips, AnimSize);
        main.Click(main.On("Standing"));
        main.Frames(2);
        var arrow = main.Seen.BackStart + new Vector2(9f, 14f);
        main.Click(arrow, 2);
        main.Frames(3);
        ImGui.GetIO().AddInputCharacter('w');
        main.Frames(3);
        var (back, folders) = (main.Seen.Back == default, main.Seen.Tiles.Count);
        main.Click(main.On("Sitting"));
        check($"two clicks on the arrow lead back once, and do not go into the search ({folders})", back && folders == 10 && main.Seen.Back != default && main.Seen.Tiles.Any(t => t.Name == "Back to back"));
    }

    /// <summary> What a search leaves behind in the folder it was opened in. </summary>
    private static void FolderSearch(ManyAnims many, Action<string, bool> check)
    {
        var stage = many.Stage();
        var hand = Opened(stage, AnimSize);
        List<string> Shown() => hand.Seen.Tiles.Select(t => t.Name).ToList();
        void Type(string words)
        {
            foreach (var letter in words)
                ImGui.GetIO().AddInputCharacter(letter);
            hand.Frames(4);
        }

        // Emptied by hand it is the same as closed.
        foreach (var (name, close) in new[] { ("Tango", true), (stage.Tiles[^1].Name, false) })
        {
            if (hand.Seen.Back == default)
                hand.Click(hand.On("Loved"));
            hand.Click(hand.Seen.Search);
            hand.Frames(3);
            Type(name);
            hand.Click(hand.Heart(name));
            if (close)
                hand.Click(hand.Seen.Close);
            else
                hand.Erase(name.Length);
            hand.Frames(4);
            hand.Wheel(new Vector2(235, 450), -20f);
            check($"a heart given out of a search is in Loved once that is {(close ? "closed" : "empty")} ({string.Join(", ", Shown())})", Shown().Contains(name));
            hand.Wheel(new Vector2(235, 450), 20f);
            hand.Frames(4);
        }

        hand.Click(hand.Seen.Back);
        hand.Frames(3);
        hand.Click(hand.On("Last played"));
        hand.Frames(3);
        hand.Click(hand.Seen.Search);
        hand.Frames(3);
        Type("Tango");
        hand.Click(hand.On("Tango"));
        hand.Click(hand.Seen.Close);
        hand.Frames(4);
        check($"what was played out of a search is the first of the last played ({string.Join(", ", Shown().Take(3))})", stage.Now?.Name == "Tango" && Shown().Contains("Tango") && hand.Seen.Tiles.MinBy(t => t.Min.Y * 1000 + t.Min.X).Name == "Tango");
        stage.Stop();

        // Far down in a large one, narrowed or not.
        hand.Click(hand.Seen.Back);
        hand.Frames(3);
        hand.Click(hand.On("Standing"));
        hand.Frames(3);
        foreach (var way in new[] { "All", "Lively" })
        {
            hand.Click(WayIn(hand.Seen, way));
            hand.Frames(3);
            var top = Shown();
            hand.Wheel(new Vector2(235, 450), -6f);
            hand.Frames(3);
            var down = Shown();
            hand.Click(hand.Seen.Search);
            hand.Frames(3);
            Type("hug");
            var found = Shown();
            hand.Click(hand.Seen.Close);
            hand.Frames(4);
            check($"a search that is closed leads back to where the folder was scrolled to ({way}: {string.Join(", ", down.Take(3))}, then {string.Join(", ", Shown().Take(3))})", !down.SequenceEqual(top) && !found.SequenceEqual(down) && Shown().SequenceEqual(down));
        }

        hand.Click(WayIn(hand.Seen, "All"));
        hand.Frames(3);
        check($"...and another choice begins at its beginning ({string.Join(", ", Shown().Take(3))})", Shown()[0] == "Slow dance" || Shown().Contains("Slow dance"));
        hand.Wheel(new Vector2(235, 450), -6f);
        hand.Click(hand.Seen.Back);
        hand.Frames(3);
        hand.Click(hand.Seen.Search);
        hand.Frames(3);
        Type("hug");
        hand.Click(hand.Seen.Close);
        hand.Frames(3);
        hand.Click(hand.On("One lying down"));
        hand.Frames(3);
        check($"...as does another folder ({string.Join(", ", Shown().Take(3))})", Shown().Contains("Lap pillow"));
    }

    /// <summary> Names that have the room they need: the companion's beside the way back, and those of the folders in the least window. </summary>
    private static void FolderNames(ManyAnims many, Action<string, bool> check)
    {
        foreach (var (name, width) in new[] { ("Lina Faye", 470f), ("Seraphina Vale", 560f), ("Mirabelle Ashgrove", 560f), ("Alphonse Winterbourne", 560f), ("Alphonse Winterbourne", 900f) })
        {
            var stage = many.Stage();
            stage.People = [new AnimPerson(name, AnimJoins.AtOnce), AnimPerson.Nobody];
            stage.Pick(stage.People[0]);
            var hand = Opened(stage, new Vector2(width, 660f));
            var whole = hand.Seen.WhoEnd.X;
            hand.Click(hand.On("Chair or bench"));
            hand.Frames(3);
            check($"at {width} \"{name}\" is as whole in a folder as on the folders ({hand.Seen.WhoEnd.X:F0} of {whole:F0})", hand.Seen.WhoEnd.X == whole);
        }

        // Low, so that the bar takes some of the width, and with as many as it takes for three figures.
        foreach (var (tall, times) in new[] { (620f, 1), (560f, 1), (560f, 2), (560f, 3), (660f, 3) })
        {
            var stage = many.Stage(times: times);
            var hand = Opened(stage, new Vector2(430f, tall));
            check($"at 430 by {tall} with {289 * times} animations every folder has its whole name, and with 289 how many are in it ({string.Join(", ", hand.Seen.Named.Where(n => n.Name != n.Shown || n.Count.Length == 0))})",
                hand.Seen.Named.Count == 10 && hand.Seen.Named.All(n => n.Name == n.Shown) && (times > 1 || hand.Seen.Named.All(n => n.Count.Length > 0)));
        }
    }

    /// <summary> The first time: while the mods are read, when the list comes, and with previews that take long or never come. </summary>
    private static void FolderFills(ManyAnims many, Action<string, bool> check)
    {
        var stage = many.Stage();
        (stage.Ready, stage.Progress, stage.Shows, stage.Bare) = (false, 0.42f, _ => false, _ => true);
        var hand = new Hand(AnimTab(stage), AnimSize);
        hand.Frames(3);
        var reads = hand.Seen.Quiet;
        check($"while the mods are read one line says so, and there is no folder yet (\"{reads}\")", reads == "Looking through your mods, 42%" && hand.Seen.Tiles.Count == 0 && hand.Seen.Back == default);
        (stage.Ready, stage.Progress, stage.Shows) = (true, 1f, _ => true);
        hand.Frames(10);
        check($"the list is there and the pictures are not: still that line, and no empty folder (\"{hand.Seen.Quiet}\")", hand.Seen.Quiet.StartsWith("Looking through your mods", StringComparison.Ordinal) && hand.Seen.Tiles.Count == 0);
        stage.Bare = _ => false;
        var (whole, frames) = (true, 0);
        for (; frames < 200 && hand.Seen.Tiles.Count == 0; frames++)
        {
            hand.Frames(1);
            System.Threading.Thread.Sleep(2);
        }

        for (var i = 0; i < 60; i++)
        {
            whole &= hand.Seen.Tiles.Select(t => t.Name).SequenceEqual(Ten) && hand.Seen.Pictures.All(p => p.There);
            hand.Frames(1);
        }

        check($"then all ten are there at once, each with its picture, and stay where they are (after {frames} frames)", whole && frames < 200);

        // One whose preview is lost, and nothing can make it again.
        stage = many.Stage();
        var tab = AnimTab(stage);
        Settle(tab, AnimSize);
        hand = new Hand(tab, AnimSize);
        hand.Frames(3);
        var lost = hand.Seen.Pictures.First(p => p.Folder == "Standing").Name;
        stage = many.Stage();
        stage.Bare = t => t.Name == lost;
        hand = new Hand(AnimTab(stage), AnimSize);
        for (var i = 0; i < 200; i++)
        {
            hand.Frames(1);
            System.Threading.Thread.Sleep(1);
        }

        var instead = hand.Seen.Pictures.First(p => p.Folder == "Standing");
        check($"one picture that never comes keeps nobody waiting, and gives way to the next ({lost}, then {instead})", hand.Seen.Tiles.Count == 10 && instead.There && instead.Name != lost && hand.Seen.Pictures.All(p => p.There));
    }
}
