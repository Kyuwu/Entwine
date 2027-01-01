using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Anims;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The Animations tab: its pictures, a click on everything in it, and what it costs. </summary>
internal static partial class Shots
{
    private static readonly Vector2 AnimSize = new(470, 660);

    /// <summary> A user with a companion out, and the tab open on a stage. </summary>
    private static MainWindow AnimTab(IAnimStage? stage, bool adult = true)
    {
        var game = CompanionGame(("Lina Faye", Following), ("Tali Moon", Away));
        game.Config.AdultContent = adult;
        game.Animations = stage;
        var main = new MainWindow(game.Plugin);
        main.Show(MainWindow.Tab.Animations);
        return main;
    }

    /// <summary> "animtab [folder] [made-up]": the pictures of the tab, with the everyday animations out of the mods on this computer where there are any and no others were asked for, and with its folders, always made up; then its checks. </summary>
    public static int RunAnimTab(string folder, string fontFolder, bool madeUp = false)
    {
        (output, fonts) = (folder, fontFolder);
        if (Entwine.Changelog.Versions.Count > 0)
            Entwine.Changelog.Running = Entwine.Changelog.Versions[0].Number;
        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);

        if (Environment.GetEnvironmentVariable("ENTWINE_ONLY") == "card")
        {
            CardPictures(new ManyAnims());
            return CardChecks(new ManyAnims()) > 0 ? 1 : 0;
        }

        var anims = madeUp ? [] : PretendStage.Everyday("E:/DAWNTRAILMODS");
        if (anims.Length < 8)
            anims = MadeUpAnims.Tiles();
        AnimPictures(anims);
        var many = new ManyAnims();
        FolderPictures(many);
        AlonePictures(many);
        ChoicePictures();
        CardPictures(many);
        var failed = AnimChecks() + FolderChecks(many) + AloneChecks(many) + CardChecks(many) + BodyChecks(many);
        AnimTimes(anims);
        FolderTimes(many);
        return failed > 0 ? 1 : 0;
    }

    private static void AnimPictures((AnimTile Tile, IReadOnlyList<PreviewClip> Clips)[] anims)
    {
        var names = anims.Select(a => a.Tile.Name).ToArray();
        string Named(string wish, int else1) => names.Contains(wish) ? wish : names[else1];
        var hearts = new[] { Named("Bench Hug", 0), Named("Spoon Cuddles", 6) };
        PretendStage Stage() => new(anims, hearts);
        AnimTile Tile(PretendStage stage, string name) => stage.Tiles.First(t => t.Name == name);
        var play = Named("Cuddling on the Bench", 4);

        var idle = AnimTab(Stage());
        Settle(idle, AnimSize);
        Shoot("animtab-idle", idle, AnimSize);
        hoverNext = new Vector2(100, 470);
        Shoot("animtab-hover", idle, AnimSize);
        hoverNext = Near(idle, AnimSize, seen => seen.Who);
        Shoot("animtab-people", idle, AnimSize, 1f, Near(idle, AnimSize, seen => seen.Who));

        var stage = Stage();
        var main = AnimTab(stage);
        stage.Play(Tile(stage, play));
        Shoot("animtab-playing", Settle(main, AnimSize), AnimSize);
        stage.Swap();
        hoverNext = Near(main, AnimSize, seen => seen.Swap);
        Shoot("animtab-swapped", Settle(main, AnimSize), AnimSize);

        stage = Stage();
        main = AnimTab(stage);
        stage.Pick(PretendStage.Mira);
        stage.Play(Tile(stage, Named("Glomp", 3)));
        Shoot("animtab-waiting", Settle(main, AnimSize), AnimSize);
        var narrow = new Vector2(430, 620);
        Shoot("animtab-430", Settle(main, narrow), narrow);

        stage.Fails("Mira could not come.");
        Shoot("animtab-not-come", Settle(main, AnimSize), AnimSize);

        stage = Stage();
        main = AnimTab(stage);
        stage.Pick(AnimPerson.Nobody);
        stage.Play(Tile(stage, play));
        Shoot("animtab-just-me", Settle(main, AnimSize), AnimSize);
        stage.Stop();
        stage.People = [AnimPerson.Nobody];
        hoverNext = Near(main, AnimSize, seen => seen.Who) + new Vector2(0f, 55f);
        Shoot("animtab-no-companion", main, AnimSize, 1f, Near(main, AnimSize, seen => seen.Who));

        stage = Stage();
        main = AnimTab(stage);
        stage.Play(Tile(stage, play));
        TypeSearch(main, AnimSize, "hug");
        Shoot("animtab-search", main, AnimSize);
        TypeSearch(main, AnimSize, "zzz");
        stage.Stop();
        Shoot("animtab-search-nothing", main, AnimSize);

        main = AnimTab(Stage());
        Settle(main, AnimSize, 1f, -4.5f);
        wheelNext = (new Vector2(235, 450), -4.5f);
        Shoot("animtab-scrolled", main, AnimSize);

        stage = Stage();
        main = AnimTab(stage);
        stage.Play(Tile(stage, play));
        Shoot("animtab-large", Settle(main, AnimSize * 1.5f, 1.5f), AnimSize * 1.5f, 1.5f);

        main = AnimTab(new PretendStage([]));
        Shoot("animtab-empty", main, AnimSize);
        main = AnimTab(new PretendStage([]) { Ready = false, Progress = 0.42f });
        Shoot("animtab-searching", main, AnimSize);
        main = AnimTab(new PretendStage([]) { Problem = "Penumbra is not there, so there are no mods to look through for animations." });
        Shoot("animtab-problem", main, AnimSize);

        stage = Stage();
        foreach (var name in names.Where((_, i) => i % 5 == 1))
            stage.Not[name] = "Not for one of these two bodies.";
        main = AnimTab(stage);
        Settle(main, AnimSize);
        hoverNext = Near(main, AnimSize, seen => seen.Tiles.First(t => stage.Not.ContainsKey(t.Name)).Min + new Vector2(70f, 80f));
        Shoot("animtab-unplayable", main, AnimSize);

        // Names and people that are too long, in a narrow window; also with the search open.
        const string endless = "A very long name for one slow cuddle on the bench";
        stage = new PretendStage(anims.Select((a, i) => i == 1 ? (a.Tile with { Anim = a.Tile.Anim with { Name = endless } }, a.Clips) : a));
        main = AnimTab(stage);
        stage.People = [new AnimPerson("Seraphina Featherstonehaugh Vale", AnimJoins.SaysYes), .. Enumerable.Range(1, 14).Select(i => new AnimPerson($"Companion {i}", i % 3 == 0 ? AnimJoins.Summoned : AnimJoins.AtOnce)), AnimPerson.Nobody];
        stage.Pick(stage.People[0]);
        stage.Play(Tile(stage, endless));
        stage.Comes();
        Settle(main, narrow);
        hoverNext = Near(main, narrow, seen => seen.Tiles.First(t => t.Name == endless).Min + new Vector2(70f, 80f));
        Shoot("animtab-long-names", main, narrow);
        Shoot("animtab-many-people", main, narrow, 1f, Near(main, narrow, seen => seen.Who));
        main = AnimTab(stage);
        TypeSearch(main, narrow, "cuddle");
        Shoot("animtab-long-search", main, narrow);

        // In Entwine's other look, and as a page of the settings for who took it out of the row.
        Theme.Snap(Palette.Intimate);
        stage = Stage();
        main = AnimTab(stage);
        stage.Play(Tile(stage, play));
        Shoot("animtab-intimate-look", Settle(main, AnimSize), AnimSize);
        Theme.Snap(Palette.Entwine);
        Theme.Snap(false);
        Shoot("animtab-off", main, AnimSize);
        Theme.Snap(true);

        var game = CompanionGame(("Lina Faye", Following));
        game.Animations = Stage();
        game.Config.MainShown = MainMenu.Switched(null, MainItem.Animations, false);
        var settings = new SettingsWindow(game.Plugin);
        settings.ShowTab(MainItem.Animations);
        Settle(settings, new Vector2(800, 580));
        Shoot("animtab-as-page", settings, new Vector2(800, 580));

        var wide = new Vector2(1180, 1240);
        main = AnimTab(new PretendStage(Many(anims, 120)));
        Settle(main, wide);
        Shoot("animtab-wide", main, wide);
    }

    /// <summary> The same animations over and over under other names, as many as somebody with many mods has; all of one kind, so that they are one wall and no folders. </summary>
    private static IEnumerable<(AnimTile, IReadOnlyList<PreviewClip>)> Many((AnimTile Tile, IReadOnlyList<PreviewClip> Clips)[] anims, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var (tile, clips) = anims[i % anims.Length];
            var name = i < anims.Length ? tile.Name : $"{tile.Name} {i / anims.Length + 1}";
            yield return (tile with { Anim = tile.Anim with { Id = $"{tile.Id}/{i}", Name = name }, Clips = [.. tile.Clips], Kind = new AnimKind(AnimFolder.Sitting, AnimWays.None, true) }, clips);
        }
    }

    /// <summary> Draws a window until its previews are there: from where they are seen is worked out aside. </summary>
    private static T Settle<T>(T window, Vector2 size, float scale = 1f, float wheel = 0f) where T : Dalamud.Interface.Windowing.Window
    {
        var hand = new Hand(window, size, scale);
        hand.Frames(4);
        if (wheel != 0f)
            hand.Wheel(size * 0.6f, wheel);
        for (var i = 0; i < 6; i++)
        {
            hand.Frames(4);
            System.Threading.Thread.Sleep(15);
        }

        hand.Frames(20);
        return window;
    }

    /// <summary> Where something in the tab is. </summary>
    private static Vector2 Near(MainWindow window, Vector2 size, Func<MainWindow.AnimsSeen, Vector2> what)
    {
        var hand = new Hand(window, size);
        hand.Frames(3);
        return what(hand.Seen);
    }

    private static void TypeSearch(MainWindow window, Vector2 size, string text)
    {
        typeof(MainWindow).GetField("animSearch", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(window, text);
        Settle(window, size);
    }

    /// <summary> A window on a screen of its own with a mouse that presses things in it. </summary>
    private sealed class Hand
    {
        private static readonly Vector2 Margin = new(20, 20);
        private readonly Dalamud.Interface.Windowing.Window window;
        private readonly Vector2 size;
        private readonly Screen screen;
        public readonly MainWindow.AnimsSeen Seen = new();
        public Dalamud.Interface.Windowing.Window Window => window;

        public Hand(Dalamud.Interface.Windowing.Window window, Vector2 size, float scale = 1f)
        {
            (this.window, this.size) = (window, size);
            screen = new Screen((int)(size.X + 2 * Margin.X), (int)(size.Y + 2 * Margin.Y), fonts, scale);
            Theme.PushIconFont = () =>
            {
                ImGui.PushFont(screen.IconFont);
                return FontPop.Instance;
            };
        }

        public void Frames(int count)
        {
            MainWindow.AnimSeen = Seen;
            for (var frame = 0; frame < count; frame++)
                screen.Frame(() =>
                {
                    window.PreDraw();
                    ImGui.SetNextWindowPos(Margin);
                    ImGui.SetNextWindowSize(size);
                    ImGui.Begin(window.WindowName, window.Flags | ImGuiWindowFlags.NoCollapse);
                    window.Draw();
                    ImGui.End();
                    window.PostDraw();
                });
            MainWindow.AnimSeen = null;
        }

        /// <summary> Where every corner in the picture is, added up: another number when anything moved. </summary>
        public unsafe double Corners()
        {
            var sum = 0d;
            var data = ImGui.GetDrawData().Handle;
            for (var i = 0; i < data->CmdListsCount; i++)
                for (var k = 0; k < data->CmdLists[i]->VtxBuffer.Size; k++)
                    sum += data->CmdLists[i]->VtxBuffer.Data[k].Pos.X * (k % 7 + 1) + data->CmdLists[i]->VtxBuffer.Data[k].Pos.Y;
            return sum;
        }

        public (string Name, Vector2 Min, Vector2 Max) Tile(string name) => Seen.Tiles.First(t => t.Name == name);

        /// <summary> Somewhere on a tile where nothing else lies. </summary>
        public Vector2 On(string name) => (Tile(name).Min + Tile(name).Max) * 0.5f;

        /// <summary> The heart at the upper right of a tile, and the sign of its mod's settings at its upper left. </summary>
        public Vector2 Heart(string name) => new(Tile(name).Max.X - 13f, Tile(name).Min.Y + 13f);
        public Vector2 Sign(string name) => Tile(name).Min + new Vector2(13f);

        /// <summary> A row in the list under one of the two names on the card. </summary>
        public static Vector2 RowUnder(Vector2 name, int row) => name + new Vector2(0f, 19f + 4f + 5f + 32f * row + 15f);

        public void Click(Vector2 at, int times = 1)
        {
            screen.MoveMouse(at);
            Frames(2);
            for (var i = 0; i < times; i++)
            {
                screen.Press(at);
                Frames(2);
                screen.Release();
                Frames(2);
            }
        }

        /// <summary> Stop or Cancel, once the card has had it for long enough to take a click. </summary>
        public void ClickEnd()
        {
            Frames(28);
            Click(Seen.End);
        }

        /// <summary> Down or up to a folder or a tile, where the window is too low for all of them. </summary>
        public void To(Func<MainWindow.AnimsSeen, Vector2> what)
        {
            for (var i = 0; i < 8 && what(Seen).Y > size.Y - 10f; i++)
                Wheel(size * 0.6f, -1f);
            for (var i = 0; i < 8 && Seen.Search != default && what(Seen).Y < Seen.Search.Y + 50f; i++)
                Wheel(size * 0.6f, 1f);
        }

        public void RightClick(Vector2 at)
        {
            screen.MoveMouse(at);
            Frames(2);
            ImGui.GetIO().AddMouseButtonEvent(1, true);
            Frames(2);
            ImGui.GetIO().AddMouseButtonEvent(1, false);
            Frames(2);
        }

        public void Save(string file) => screen.Save(file);

        public void Rest(Vector2 at)
        {
            screen.MoveMouse(at);
            Frames(3);
        }

        /// <summary> Takes the last letters out of the search again, one by one. </summary>
        public void Erase(int letters)
        {
            Click(Seen.Search);
            foreach (var key in Enumerable.Repeat(ImGuiKey.Backspace, letters).Prepend(ImGuiKey.End))
            {
                ImGui.GetIO().AddKeyEvent(key, true);
                Frames(1);
                ImGui.GetIO().AddKeyEvent(key, false);
                Frames(1);
            }
        }

        public void Wheel(Vector2 at, float amount)
        {
            screen.Wheel(at, amount);
            Frames(4);
        }
    }

    /// <summary> Everything in the tab pressed as a user would, on made-up animations: they are on every computer. </summary>
    private static int AnimChecks()
    {
        var (passed, failed) = (0, 0);
        void Check(string name, bool ok)
        {
            if (ok)
                passed++;
            else
            {
                failed++;
                Console.WriteLine($"  FAILED: animations tab: {name}");
            }
        }

        var anims = MadeUpAnims.Tiles();
        var stage = new PretendStage(anims, "Waltz");
        var main = AnimTab(stage);
        var hand = new Hand(main, AnimSize);
        hand.Frames(4);
        string Asked()
        {
            var words = string.Join(", ", stage.Asked);
            stage.Asked.Clear();
            return words;
        }

        List<string> Shown() => hand.Seen.Tiles.Select(t => t.Name).ToList();

        Check($"the tab is there, between Intimate and Companions ({string.Join(", ", MainWindow.TabsSeen)})", MainWindow.TabsSeen.SequenceEqual(["Overview", "Touch", "Body", "Intimate", "Animations", "Companions", "Pairs"]));
        Check($"the one with a heart comes first ({string.Join(", ", Shown())})", Shown()[0] == "Waltz");
        Check($"only what is on the screen is asked for ({stage.Looked.Count} of {anims.Length})", stage.Looked.SetEquals(Shown()) && stage.Looked.Count < anims.Length);
        var header = MainWindow.HeaderSeen;

        // The previews: there after a moment, and moving; also where they come in another list each time.
        stage.NewLists = true;
        Settle(main, AnimSize);
        stage.NewLists = false;
        hand = new Hand(main, AnimSize);
        hand.Frames(3);
        var before = hand.Corners();
        hand.Frames(1);
        Check($"the previews move in every frame ({before:F0} to {hand.Corners():F0})", before > 0 && Math.Abs(hand.Corners() - before) > 0.01);

        hand.Click(hand.On("Long hug"));
        Check("one click plays", Asked() == "play Long hug" && stage.State == AnimState.Playing);
        hand.Frames(2);
        Check($"the header says so (\"{MainWindow.HeaderSeen}\")", MainWindow.HeaderSeen == "Long hug with Lina Faye");
        hand.Click(hand.On("Long hug"), 2);
        Check("a click on the one that plays does nothing", Asked() == string.Empty && stage.State == AnimState.Playing);
        hand.ClickEnd();
        hand.Frames(2);
        Check($"Stop stops, and the header is its own again (\"{MainWindow.HeaderSeen}\")", Asked() == "stop" && stage.State == AnimState.Nothing && MainWindow.HeaderSeen == header);
        Check("with nothing playing there is no Stop", hand.Seen.End == default);

        hand.Click(hand.On("Lap pillow"), 2);
        Check("a double click plays and does not stop it again", Asked() == "play Lap pillow" && stage.State == AnimState.Playing);
        hand.Click(hand.On("Long hug"));
        Check("a click on another one plays that instead", Asked() == "play Long hug" && stage.Now?.Name == "Long hug");
        hand.Frames(30);
        hand.Click(hand.Seen.Swap);
        Check("the arrows between the two names swap them", Asked() == "swap" && stage.Mine(stage.Now!) == 1);
        hand.Click(hand.Sign("Lap pillow"));
        Check("the corner of a tile is the tile: the click plays it", Asked() == "play Lap pillow");

        var places = hand.Seen.Tiles.OrderBy(t => t.Name).ToArray();
        hand.Click(hand.Heart("Couch cuddle"));
        Check("a heart is no click on the tile", Asked() == "love Couch cuddle" && stage.Now?.Name == "Lap pillow");
        Check("...and no tile moves away under the mouse", hand.Seen.Tiles.OrderBy(t => t.Name).SequenceEqual(places) && stage.Tiles.Take(2).Any(t => t.Name == "Couch cuddle"));
        main.Show(MainWindow.Tab.Overview);
        hand.Rest(new Vector2(-1000f));
        stage.Looked.Clear();
        hand.Frames(3);
        Check($"on Overview only the one that plays is asked for ({string.Join(", ", stage.Looked)})", stage.Looked.SequenceEqual(["Lap pillow"]));
        // The tab before is drawn until the next one is laid out: a few frames.
        main.Show(MainWindow.Tab.Touch);
        hand.Frames(5);
        stage.Looked.Clear();
        hand.Frames(3);
        Check("on any other tab nothing at all is asked for", stage.Looked.Count == 0);
        main.Show(MainWindow.Tab.Animations);
        hand.Frames(3);
        Check($"...and when the tab is opened again it comes first with the others ({string.Join(", ", Shown().Take(3))})", Shown().Take(2).Order().SequenceEqual(["Couch cuddle", "Waltz"]));
        hand.Click(hand.Heart("Couch cuddle"));
        Check("a second click takes the heart away", Asked() == "unlove Couch cuddle");

        // The search: it finds by any words of the name, and the one that plays is always there.
        hand.Click(hand.Seen.Search);
        hand.Frames(3);
        foreach (var letter in "H hand")
            ImGui.GetIO().AddInputCharacter(letter);
        hand.Frames(4);
        Check($"the search takes the keyboard at once and finds by name ({string.Join(", ", Shown())})", Shown().Order().SequenceEqual(["Hand in hand", "Lap pillow"]));
        hand.ClickEnd();
        hand.Frames(2);
        Check($"...the one that played goes once it is stopped ({string.Join(", ", Shown())})", Asked() == "stop" && Shown().SequenceEqual(["Hand in hand"]));
        hand.Click(hand.On("Hand in hand"));
        Check("a click on one that was found plays it", Asked() == "play Hand in hand");
        foreach (var letter in "zz")
            ImGui.GetIO().AddInputCharacter(letter);
        hand.Click(hand.Seen.Close);
        hand.Frames(2);
        Check($"closing the search brings all back ({Shown().Count})", Shown().Count > 6);

        // Who with.
        hand.Click(hand.Seen.Who);
        hand.Frames(2);
        hand.Click(Hand.RowUnder(hand.Seen.Who, 1));
        Check($"the second in the menu is picked ({stage.With.Name})", Asked() == "pick Mira Sol" && stage.With == PretendStage.Mira);
        hand.Click(hand.On("Long hug"));
        hand.Frames(2);
        Check($"who has to say yes is waited for (\"{MainWindow.HeaderSeen}\")", Asked() == "play Long hug" && stage.State == AnimState.Waiting && MainWindow.HeaderSeen == "Waiting for Mira");
        hand.Click(hand.Heart("Long hug"));
        Check("while waiting there is no heart on it, and nothing to swap", Asked() == string.Empty && hand.Seen.Swap == default);
        hand.ClickEnd();
        Check("Cancel is where Stop is, and calls it off", Asked() == "stop" && stage.State == AnimState.Nothing);

        hand.Click(hand.On("Long hug"));
        stage.Fails("Mira could not come.");
        hand.Frames(3);
        Check($"who does not come: that stands where the waiting stood, and the tile may be clicked again (\"{MainWindow.HeaderSeen}\")", MainWindow.HeaderSeen == "Mira could not come." && hand.Seen.End == default);
        stage.Asked.Clear();
        hand.Click(hand.On("Long hug"));
        Check("...which asks her again", Asked() == "play Long hug" && stage.State == AnimState.Waiting);
        stage.Stop();
        stage.Asked.Clear();

        // One that can not be played.
        stage.Not["Long hug"] = "Not for one of these two bodies.";
        hand.Frames(2);
        hand.Click(hand.On("Long hug"));
        Check("one that can not be played is not asked for", Asked() == string.Empty && stage.State == AnimState.Nothing);

        // Scrolled away, the one that plays is not drawn, and Stop is still there.
        hand.Click(hand.On("Waltz"));
        hand.Wheel(hand.On("Long hug"), -20f);
        Check($"scrolled away the one that plays is not drawn, and Stop is still there ({string.Join(", ", Shown())})", !Shown().Contains("Waltz") && hand.Seen.End != default);
        stage.Asked.Clear();
        hand.ClickEnd();
        Check("...and works", Asked() == "stop");

        // What stands where there are no tiles, and nothing that hints at any others.
        string Quiet(PretendStage empty, bool adult)
        {
            var other = new Hand(AnimTab(empty, adult), AnimSize);
            other.Frames(3);
            return other.Seen.Quiet;
        }

        Check("nothing found yet says how far it is", Quiet(new PretendStage([]) { Ready = false, Progress = 0.42f }, true) == "Looking through your mods, 42%");
        Check("no animations at all says the same with adult content off as with it on", Quiet(new PretendStage([]), false) == Quiet(new PretendStage([]), true) && Quiet(new PretendStage([]), false).Length > 0);
        Check("a problem is said as it is", Quiet(new PretendStage([]) { Problem = "Penumbra is not there." }, true) == "Penumbra is not there.");

        // Every tab open at the least width: the row of tabs is as wide as the window and no more, which its own icons see to.
        foreach (var tab in new[] { MainWindow.Tab.Overview, MainWindow.Tab.Touch, MainWindow.Tab.Body, MainWindow.Tab.Intimate, MainWindow.Tab.Animations, MainWindow.Tab.Companions })
        {
            main.Show(tab);
            Shoot($"animtab-row-430-{tab.ToString().ToLowerInvariant()}", main, new Vector2(430, 340));

            // And what the cog on the card opens, at the size the window is made for.
            if (tab == MainWindow.Tab.Animations)
                Shoot("animtab-options", main, AnimSize, 1f, Near(main, AnimSize, seen => seen.Tools));
        }

        Console.WriteLine($"the Animations tab: {passed} passed, {failed} failed");
        return failed;
    }

    /// <summary> What the tab costs in a frame, all of it: small and large windows, and one with a hundred animations and more on the screen. </summary>
    private static void AnimTimes((AnimTile Tile, IReadOnlyList<PreviewClip> Clips)[] anims)
    {
        foreach (var (size, count) in new[] { (new Vector2(446, 480), anims.Length), (new Vector2(446, 480), 300), (new Vector2(900, 900), 300), (new Vector2(1600, 1300), 300) })
        {
            var stage = new PretendStage(Many(anims, count));
            stage.Play(stage.Tiles[2]);
            AnimTime($"{count}", AnimTab(stage), size);
        }
    }

    /// <summary> The same with the folders: all of them, and a large one that is open with its row. </summary>
    private static void FolderTimes(ManyAnims many)
    {
        foreach (var (size, open) in new[] { (new Vector2(446, 480), ""), (new Vector2(1600, 1300), ""), (new Vector2(446, 480), "Standing") })
        {
            var stage = many.Stage();
            var main = AnimTab(stage);
            Settle(main, AnimSize);
            if (open.Length > 0)
                Press(main, AnimSize, seen => TileIn(seen, open));
            stage.Play(stage.Tiles.First(t => t.Name == "Forehead kiss"));
            AnimTime(open.Length > 0 ? $"those in {open}" : "the folders", main, size);
        }
    }

    private static void AnimTime(string of, MainWindow main, Vector2 size)
    {
        const int frames = 600, warm = 200;
        var draw = typeof(MainWindow).GetMethod("DrawAnimationsTab", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.CreateDelegate<Action>(main);
        var screen = new Screen((int)size.X + 40, (int)size.Y + 40, fonts);
        Theme.PushIconFont = () =>
        {
            ImGui.PushFont(screen.IconFont);
            return FontPop.Instance;
        };
        var times = new double[frames];
        var bytes = new long[frames];
        var (corners, parts, shown) = (0, 0, 0);
        for (var f = -warm; f < frames; f++)
        {
            if (f == -warm + 20)
                System.Threading.Thread.Sleep(300);
            var at = f;
            screen.Frame(() =>
            {
                Theme.Push();
                ImGui.SetNextWindowPos(Vector2.Zero);
                ImGui.SetNextWindowSize(size + new Vector2(24f));
                ImGui.Begin("body");
                var had = GC.GetAllocatedBytesForCurrentThread();
                var began = Stopwatch.GetTimestamp();
                draw();
                if (at >= 0)
                {
                    times[at] = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
                    bytes[at] = GC.GetAllocatedBytesForCurrentThread() - had;
                }

                ImGui.End();
                Theme.Pop();
            });
        }

        unsafe
        {
            var data = ImGui.GetDrawData().Handle;
            for (var i = 0; i < data->CmdListsCount; i++)
            {
                corners = Math.Max(corners, data->CmdLists[i]->VtxBuffer.Size);
                parts = Math.Max(parts, data->CmdLists[i]->CmdBuffer.Size);
            }
        }

        var seen = new MainWindow.AnimsSeen();
        MainWindow.AnimSeen = seen;
        screen.Frame(() =>
        {
            Theme.Push();
            ImGui.SetNextWindowSize(size + new Vector2(24f));
            ImGui.Begin("body");
            draw();
            ImGui.End();
            Theme.Pop();
        });
        MainWindow.AnimSeen = null;
        shown = seen.Tiles.Count;
        Array.Sort(times);
        Array.Sort(bytes);
        Console.WriteLine(FormattableString.Invariant(
            $"the tab at {size.X} by {size.Y}, {shown} of {of} on the screen: {times[frames / 2]:F2} ms a frame in the middle, {times[frames * 95 / 100]:F2} at 95 in 100; {bytes[frames / 2]} bytes allocated, {bytes[^1]} at the most, {corners} corners in {parts} parts of its list"));
    }
}
