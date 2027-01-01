using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> Every frame around a click on a tab, a tile or the way back shows what was there before or what is there after, never anything in between. ENTWINE_ONLY=still runs only these. </summary>
internal static partial class Shots
{
    private static int StillShots()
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
            Console.WriteLine($"FAIL  still: {name}");
        }

        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        const int frames = 7;
        var size = new Vector2(470, 660);
        var usual = size;
        var walk = new Walker(510, 700);

        // How many points of two pictures are not alike, from the row of tabs down: in the head of the window things move by themselves.
        int Apart(byte[] a, byte[] b)
        {
            var apart = 0;
            for (var i = 510 * 4 * 132; i < a.Length; i += 4)
            {
                if (Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2]) > 60)
                    apart++;
            }

            return apart;
        }

        void Click(MainWindow main, string what, Vector2 at)
        {
            var nowhere = new Vector2(-10_000f, -10_000f);
            walk.Screen.MoveMouse(nowhere);
            walk.Frames(main, size, 5);
            var before = walk.Screen.Picture();
            walk.Screen.Press(at);
            walk.Frames(main, size, 3);
            var under = walk.Screen.Picture();
            walk.Screen.Release();
            var pictures = new List<byte[]>();
            for (var i = 0; i < frames; i++)
            {
                walk.Frames(main, size, 1);
                pictures.Add(walk.Screen.Picture());
                walk.Screen.MoveMouse(nowhere);
            }

            walk.Frames(main, size, 8);
            var after = walk.Screen.Picture();
            var between = pictures.Select(one => Math.Min(Math.Min(Apart(one, before), Apart(one, under)), Apart(one, after))).ToList();
            var bad = between.FindIndex(apart => apart > 250);
            if (bad >= 0)
                Png.Save(Path.Combine(output, $"still-{what.Replace(' ', '-').Replace(',', '-')}-{bad}.png"), 510, 700, pictures[bad]);
            Check($"{what}: no frame in between (points that are neither, frame by frame: {string.Join(", ", between)})", bad < 0 && Apart(before, after) > 250);
        }

        // Fresh each time: a page opened for the first time is the hardest.
        foreach (var tab in new[] { MainWindow.Tab.Body, MainWindow.Tab.Intimate, MainWindow.Tab.Touch })
        {
            var game = Populated(Entwine.Tests.FakeCharacter.WithEverything(Vector3.Zero, 0f));
            PlayRoles.Choose(game.Config.SetupFor("Aria Vale"), PlayRole.Both);
            var main = new MainWindow(game.Plugin);
            main.Show(tab);
            walk.Frames(main, size, 8);
            Ui.TopicTilesSeen = [];
            walk.Frames(main, size, 1);
            // What only switches opens no page.
            var tiles = Ui.TopicTilesSeen.Where(tile => TopicPages.Has(tile.Name)).ToList();
            Ui.TopicTilesSeen = null;
            foreach (var (name, _, _, _, at, _) in tiles)
            {
                Click(main, $"{tab}, {name}", at);
                Click(main, $"{tab}, back from {name}", walk.At + new Vector2(34f, 183f));
            }

            Click(main, $"{tab}, {tiles[0].Name} again", tiles[0].At);
            Click(main, $"{tab}, back by the tab", walk.At + new Vector2(tab == MainWindow.Tab.Body ? 175f : tab == MainWindow.Tab.Intimate ? 232f : 115f, 128f));
        }

        var with = CompanionGame(("Lina Faye", Following), ("Tali Moon", Staying), ("Companion Three", Away));
        with.Config.AdultContent = true;
        with.Orbiter.Pretend = new OrbiterView(true, true, string.Empty);
        var list = new MainWindow(with.Plugin);
        list.Show(MainWindow.Tab.Companions);
        walk.Frames(list, size, 8);
        MainWindow.WhosSeen = [];
        walk.Frames(list, size, 1);
        var rows = MainWindow.WhosSeen;
        MainWindow.WhosSeen = null;
        foreach (var row in rows.Where(row => row.Opens))
        {
            Click(list, $"Companions, {row.Name}", row.At);
            Click(list, $"Companions, back from {row.Name}", walk.At + new Vector2(34f, 178f));
        }

        foreach (var (name, x) in new[] { ("With me", 178f), ("Emotes", 284f), ("Body", 390f), ("Look", 72f) })
        {
            if (name == "With me")
                Click(list, "Companions, Lina Faye once more", rows[0].At);
            Click(list, $"Companions, the part {name}", walk.At + new Vector2(x, 268f));
        }

        // With somebody else on Body: they stay until the other tab is there.
        var edits = Editing(with.Plugin, "Lina Faye");
        walk.Frames(edits, size, 8);
        Click(edits, "from Body on a companion to Overview", walk.At + new Vector2(45f, 128f));
        Check("...and after that nobody is edited any more", with.Plugin.EditingWho.Length == 0);

        // The same by another road than the row of tabs, as a grey row that leads elsewhere: the user's own page never flashes by.
        with.Plugin.EditingWho = "Lina Faye";
        edits.Show(MainWindow.Tab.Body);
        with.Plugin.EditingWho = "Lina Faye";
        PagesOf(edits).Body.Open = Topic.Jiggle;
        walk.Frames(edits, size, 8);
        var from = walk.Screen.Picture();
        edits.Show(MainWindow.Tab.Animations);
        var road = new List<byte[]>();
        for (var i = 0; i < frames; i++)
        {
            walk.Frames(edits, size, 1);
            road.Add(walk.Screen.Picture());
        }

        walk.Frames(edits, size, 8);
        var there = walk.Screen.Picture();
        var strange = road.Select(one => Math.Min(Apart(one, from), Apart(one, there))).ToList();
        Check($"from a companion's page to another tab by another road: no frame in between ({string.Join(", ", strange)}), and nobody is edited after it (\"{with.Plugin.EditingWho}\")", strange.TrueForAll(apart => apart <= 250) && with.Plugin.EditingWho.Length == 0);

        // From tab to tab.
        var tabs = Populated(Entwine.Tests.FakeCharacter.WithEverything(Vector3.Zero, 0f));
        var whole = new MainWindow(tabs.Plugin);
        whole.Show(MainWindow.Tab.Overview);
        walk.Frames(whole, size, 8);
        foreach (var (name, x) in new[] { ("Touch", 125f), ("Body", 190f), ("Intimate", 221f), ("Companions", 409f), ("Body", 162f), ("Touch", 111f), ("Overview", 45f) })
            Click(whole, $"tab {name}", walk.At + new Vector2(x, 128f));

        // A window too low for the tiles, scrolled down a little: a scroll bar comes and goes with the page, and a page opened from there is whole at once.
        size = new Vector2(470, 380);
        foreach (var tab in new[] { MainWindow.Tab.Body, MainWindow.Tab.Touch })
        {
            var low = Populated(Entwine.Tests.FakeCharacter.WithEverything(Vector3.Zero, 0f));
            PlayRoles.Choose(low.Config.SetupFor("Aria Vale"), PlayRole.Both);
            var small = new MainWindow(low.Plugin);
            small.Show(tab);
            walk.Frames(small, size, 8);
            for (var turn = 0; turn < 3; turn++)
            {
                walk.Screen.Wheel(walk.At + new Vector2(235f, 260f), -1f);
                walk.Frames(small, size, 2);
            }

            Ui.TopicTilesSeen = [];
            walk.Frames(small, size, 1);
            var seen = Ui.TopicTilesSeen;
            Ui.TopicTilesSeen = null;
            foreach (var (name, _, _, _, at, _) in seen.Where(tile => tile.At.Y > walk.At.Y + 175f && tile.At.Y < walk.At.Y + 350f && TopicPages.Has(tile.Name)))
            {
                Click(small, $"a low window, {tab}, {name}", at);
                Click(small, $"a low window, {tab}, back from {name}", walk.At + new Vector2(34f, 183f));
            }
        }

        // The options of Animations, behind the cog on its card, in both sizes. Without any animations, as those move by themselves.
        foreach (var high in new[] { usual, size })
        {
            size = high;
            var film = CompanionGame(("Lina Faye", Following));
            film.Animations = new PretendStage([]);
            var anims = new MainWindow(film.Plugin);
            anims.Show(MainWindow.Tab.Animations);
            MainWindow.AnimSeen = new MainWindow.AnimsSeen();
            walk.Frames(anims, size, 8);
            var cog = MainWindow.AnimSeen.Tools;
            MainWindow.AnimSeen = null;
            Click(anims, $"Animations, its options, {size.Y} high", cog);
            Click(anims, $"Animations, back from them, {size.Y} high", walk.At + new Vector2(34f, 283f));
            Click(anims, $"Animations, its options again, {size.Y} high", cog);

            // Not as the second click of a double one.
            walk.Frames(anims, size, 30);
            Click(anims, $"Animations, shut by the cog, {size.Y} high", cog);
        }

        size = usual;
        walk.Done();
        Console.WriteLine($"nothing jumps: {passed} passed, {failed} failed");
        return failed;
    }
}
