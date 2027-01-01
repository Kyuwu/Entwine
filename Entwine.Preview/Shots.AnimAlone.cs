using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Anims;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The two folders for the user alone, Dances and Solo, in the Animations tab: their pictures, and everything in them pressed as a user would. </summary>
internal static partial class Shots
{
    private static string[] Twelve => [.. Ten, "Dances", "Solo"];

    /// <summary> "animtab [folder] alone": these pictures and checks and no others. </summary>
    public static int RunAnimAlone(string folder, string fontFolder)
    {
        (output, fonts) = (folder, fontFolder);
        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        var many = new ManyAnims();
        AlonePictures(many);
        return AloneChecks(many) > 0 ? 1 : 0;
    }

    /// <summary> Forty dances and twenty-eight poses, each figure under a few names. </summary>
    private static IEnumerable<(AnimTile Tile, IReadOnlyList<PreviewClip> Clips)> ForOne()
    {
        var figures = MadeUpAnims.Solos().ToDictionary(a => a.Tile.Name, StringComparer.Ordinal);
        string[][] names =
        [
            ["Shuffle", "Two step", "Night out", "Street steps", "Old school"], ["Twirl", "Pirouette", "Spinning top", "Falling leaf", "Music box"], ["Clap along", "Festival clap", "Applause", "Bonfire song", "Drum circle"],
            ["Hands in the air", "Last song", "Summer stage", "Main stage", "Sunset party"], ["Robot", "Clockwork", "Tin soldier", "Wind-up toy", "Arcade"], ["Slow sway", "Late song", "Moonlight", "Quiet song", "Lost in thought"],
            ["Arabesque", "Swan", "First position", "On tiptoe", "Curtain call"], ["High kicks", "Can-can", "Marching band", "Cabaret", "Parade step"],
            ["Sit and read", "Study break", "Good book", "Exam week"], ["Nothing to do", "Flat on my back", "Lazy noon"], ["Arms crossed", "Not amused", "On guard"], ["Quiet mind", "Meditation", "Breathe in"], ["Big stretch", "Morning stretch", "Warm up"],
            ["Push-ups", "Training day", "Ten more"], ["Say cheese", "Selfie time", "Peace"], ["Waiting for you", "On the bench", "Deep in thought"], ["Star jumps", "Gym class", "Hooray"],
        ];

        // The figures take turns, so that the same one does not come again before all the others were there.
        for (var turn = 0; turn < names.Max(n => n.Length); turn++)
            foreach (var called in names.Where(n => n.Length > turn))
                if (figures[called[0]] is var (tile, clips))
                    yield return MadeUpAnims.Solo(called[turn], tile.Kind.Folder, tile.Anim.Place, clips);
    }

    private static void AlonePictures(ManyAnims many)
    {
        foreach (var (size, scale, name) in new[] { (AnimSize, 1f, "470"), (AnimNarrow, 1f, "430"), (new Vector2(900, 660), 1f, "900"), (AnimSize * 1.5f, 1.5f, "470-text-1.5") })
        {
            Vector2 At(MainWindow window, Func<MainWindow.AnimsSeen, Vector2> what)
            {
                var hand = new Hand(window, size, scale);
                hand.Frames(3);
                return what(hand.Seen);
            }

            void Go(MainWindow window, Func<MainWindow.AnimsSeen, Vector2> what)
            {
                var hand = new Hand(window, size, scale);
                hand.Frames(3);
                hand.To(what);
                hand.Click(what(hand.Seen));
                hand.Rest(new Vector2(-1000f));
                Settle(window, size, scale);
            }

            var main = AnimTab(many.Stage(alone: true));
            Shoot($"alone-wall-{name}", Settle(main, size, scale), size, scale);
            Go(main, seen => TileIn(seen, "Solo"));
            Shoot($"alone-solo-{name}", main, size, scale);
            Go(main, seen => seen.Back);
            Go(main, seen => TileIn(seen, "Dances"));
            Shoot($"alone-dances-{name}", main, size, scale);
            foreach (var (person, with) in new[] { (AnimPerson.Nobody, "just-me"), (PretendStage.Lina, "companion"), (PretendStage.Mira, "pair") })
            {
                var stage = many.Stage(alone: true);
                stage.Pick(person);
                main = AnimTab(stage);
                Settle(main, size, scale);
                Go(main, seen => TileIn(seen, "Dances"));
                Go(main, seen => TileIn(seen, "Clap along"));

                // With the mouse on another one, for what it says of itself.
                hoverNext = At(main, seen => TileIn(seen, "Robot"));
                MainWindow.AnimRests = 0.0;
                Shoot($"alone-plays-{with}-{name}", main, size, scale);
                MainWindow.AnimRests = 0.35;
                Go(main, seen => seen.Back);
                if (with == "companion")
                    Shoot($"alone-wall-plays-{name}", main, size, scale);
            }
        }

        // Only these two, only one of them, a few of everything on one wall, and a few for two beside many for one.
        var ones = ForOne().ToArray();
        Shoot("alone-only-470", Settle(AnimTab(new PretendStage(ones)), AnimSize), AnimSize);
        Shoot("alone-only-900", Settle(AnimTab(new PretendStage(ones)), new Vector2(900, 660)), new Vector2(900, 660));
        Shoot("alone-only-dances-470", Settle(AnimTab(new PretendStage(ones.Where(a => a.Tile.Kind.Folder == AnimFolder.Dances))), AnimSize), AnimSize);
        Shoot("alone-few-470", Settle(AnimTab(new PretendStage(MadeUpAnims.Tiles().Take(6).Concat(MadeUpAnims.Solos()))), AnimSize), AnimSize);
        var some = new PretendStage(MadeUpAnims.Tiles().Concat(ones), "Waltz", "Robot");
        some.Played(["Twirl", "Waltz"]);
        Shoot("alone-few-couples-470", Settle(AnimTab(some), AnimSize), AnimSize);
        var found = AnimTab(many.Stage(alone: true));
        TypeSearch(found, AnimSize, "st");
        Shoot("alone-search-470", found, AnimSize);
    }

    private static int AloneChecks(ManyAnims many)
    {
        var (passed, failed) = (0, 0);
        void Check(string name, bool ok)
        {
            (passed, failed) = ok ? (passed + 1, failed) : (passed, failed + 1);
            if (!ok)
                Console.WriteLine($"  FAILED: animations tab, for one person: {name}");
        }

        List<string> Shown(Hand hand) => [.. hand.Seen.Tiles.Select(tile => tile.Name)];
        string Ways(Hand hand) => string.Join(", ", hand.Seen.Narrows.Select(n => n.Name));
        AnimFolder FolderOf(PretendStage stage, string name) => stage.Tiles.First(tile => tile.Name == name).Kind.Folder;

        // The wall: both at its end, each with a picture of its own, and no line of it with a hole.
        foreach (var size in new[] { AnimSize, AnimNarrow, new Vector2(900, 660) })
        {
            var stage = many.Stage(alone: true);
            var hand = Opened(stage, size);
            var pictures = hand.Seen.Pictures.ToDictionary(p => p.Folder, p => p.Name);
            // The least window is too low for twelve: there the rest is scrolled to.
            var fits = size == AnimNarrow ? hand.Seen.Tiles.Count(t => t.Max.Y <= 20 + size.Y) >= 6 : hand.Seen.Tiles.All(t => t.Max.Y <= 20 + size.Y);
            Check($"at {size.X} Dances and Solo are the last of twelve folders, all in sight ({string.Join(", ", Shown(hand))}; down to {hand.Seen.Tiles.Max(t => t.Max.Y):F0} of {20 + size.Y})", Shown(hand).SequenceEqual(Twelve) && fits);
            Check($"at {size.X} each has one of its own for a picture ({pictures["Dances"]}, {pictures["Solo"]})", FolderOf(stage, pictures["Dances"]) == AnimFolder.Dances && FolderOf(stage, pictures["Solo"]) == AnimFolder.Solo && hand.Seen.Pictures.All(p => p.There));
            Check($"at {size.X} every folder has its whole name, and most how many there are in it ({string.Join(", ", hand.Seen.Named.Where(n => n.Name != n.Shown || n.Count.Length == 0))})", hand.Seen.Named.Count == 12 && hand.Seen.Named.All(n => n.Name == n.Shown) && hand.Seen.Named.Count(n => n.Count.Length > 0) >= 9);
        }

        string[] kinds = ["Cuddles", "Standing", "Carrying", "Sitting", "One lying down", "Both lying down", "Chair or bench", "In bed"];
        for (var gone = 0; gone < 8; gone++)
        {
            var stage = many.Stage(alone: true);
            stage.Shows = tile => tile.Solo || Array.IndexOf(kinds, tile.Adult ? KindNamed(tile.Kind.Folder) : "Cuddles") >= gone;
            foreach (var size in new[] { AnimSize, new Vector2(900, 660) })
            {
                var lines = Opened(stage, size).Seen.Tiles.GroupBy(t => t.Min.Y).ToArray();
                Check($"{lines.Sum(l => l.Count())} folders at {size.X} lie in full lines, and none alone in one ({string.Join(" ", lines.Select(l => l.Count()))}; {string.Join(" ", lines.Select(l => $"{l.Max(t => t.Max.X):F0}"))})",
                    lines.Length == 1 || lines.All(l => l.Count() > 1 && MathF.Abs(l.Max(t => t.Max.X) - lines[0].Max(t => t.Max.X)) < 5f && l.Count() <= lines[0].Count()));
            }
        }

        static string KindNamed(AnimFolder folder) => folder switch { AnimFolder.Standing => "Standing", AnimFolder.Carrying => "Carrying", AnimFolder.Sitting => "Sitting", AnimFolder.OneLies => "One lying down", AnimFolder.BothLie => "Both lying down", AnimFolder.Seat => "Chair or bench", _ => "In bed" };

        // Inside: only its own, by how much they move and nothing else, and one figure in the user's colour.
        foreach (var (name, folder) in new[] { ("Dances", AnimFolder.Dances), ("Solo", AnimFolder.Solo) })
        {
            var stage = many.Stage(alone: true);
            var hand = Opened(stage, AnimSize);
            var couple = TheOther(hand.Tile("Standing"));
            hand.Click(hand.On(name));
            hand.Rest(new Vector2(-1000f));
            hand.Frames(30);
            Check($"{name} has only its own, narrowed by how much they move alone ({Ways(hand)}; {string.Join(", ", Shown(hand))})", Ways(hand) == "All, Calm, Lively" && Shown(hand).All(n => FolderOf(stage, n) == folder));
            Check($"{name}: one figure on each, the user's, and nobody beside it ({couple} corners of another one on a tile for two)", couple > 100 && hand.Seen.Tiles.All(tile => TheOther(tile) == 0) && hand.Seen.Tiles.Take(6).All(tile => stage.Preview(stage.Tiles.First(t => t.Name == tile.Name)) is { Count: 1 }));
            hand.Click(WayIn(hand.Seen, "Calm"));
            hand.Frames(3);
            Check($"{name}: Calm leaves the calm ones ({string.Join(", ", Shown(hand))})", Shown(hand).Count > 2 && Shown(hand).All(n => (stage.Tiles.First(t => t.Name == n).Kind.Ways & AnimWays.Calm) != 0));
        }

        // A click plays it at once whoever is picked, with nothing to swap, and says no more than its name.
        foreach (var person in new[] { AnimPerson.Nobody, PretendStage.Lina, PretendStage.Mira, PretendStage.Tali })
        {
            var stage = many.Stage(alone: true);
            stage.Pick(person);
            var hand = Opened(stage, AnimSize);
            hand.Click(hand.On("Dances"));
            hand.Frames(30);
            stage.Asked.Clear();
            hand.Click(hand.On("Robot"));
            hand.Frames(40);
            var (asked, header) = (string.Join(", ", stage.Asked), MainWindow.HeaderSeen);
            hand.Click(hand.Sign("Robot"));
            Check($"with \"{person.Name}\" picked a click plays it at once and has no arrows ({asked}; \"{header}\"; {string.Join(", ", stage.Asked)})", asked == "play Robot" && string.Join(", ", stage.Asked) == asked && stage.State == AnimState.Playing && header == "Robot" && stage.With == person && hand.Seen.Swap == default);
            hand.Rest(hand.On("Twirl"));
            Check($"...and what is said of another one before the click is \"{hand.Seen.Note}\"", hand.Seen.Note == (person == PretendStage.Mira ? "Only you see it." : string.Empty));
            stage.Pick(person == PretendStage.Lina ? PretendStage.Tali : PretendStage.Lina);
            hand.Frames(3);
            Check("somebody else picked: it goes on, and Stop ends it", stage is { State: AnimState.Playing, Now.Name: "Robot" } && hand.Seen.End != default);
            hand.Click(hand.Seen.Back);
            hand.Frames(3);
            Check($"it is the first of the last played ({hand.Seen.Pictures.First(p => p.Folder == "Last played").Name})", hand.Seen.Pictures.First(p => p.Folder == "Last played").Name == "Robot");
            hand.ClickEnd();
            hand.Frames(2);
            Check("nothing plays after Stop", stage.State == AnimState.Nothing);
        }

        // A heart, and a search through all of them.
        {
            var stage = many.Stage(alone: true);
            var hand = Opened(stage, AnimSize);
            hand.Click(hand.On("Solo"));
            hand.Frames(30);
            hand.Click(hand.Heart("Quiet mind"));
            hand.Click(hand.Seen.Back);
            hand.Frames(3);
            hand.Click(hand.On("Loved"));
            hand.Frames(3);
            hand.Wheel(new Vector2(235, 450), -20f);
            Check($"one with a heart is among the loved ones ({string.Join(", ", Shown(hand))})", Shown(hand).Contains("Quiet mind"));
            hand.Click(hand.Seen.Search);
            hand.Frames(3);
            foreach (var letter in "song")
                ImGui.GetIO().AddInputCharacter(letter);
            hand.Frames(4);
            Check($"a search finds them with the rest ({string.Join(", ", Shown(hand))})", new[] { "Old song", "Quiet song", "Last song" }.All(Shown(hand).Contains));
        }

        // Where there is not everything.
        var ones = ForOne().ToArray();
        List<string> Opens(IEnumerable<(AnimTile, IReadOnlyList<PreviewClip>)> anims) => Shown(Opened(new PretendStage(anims), AnimSize));
        var few = MadeUpAnims.Tiles();
        Check($"nothing but these two: two folders ({string.Join(", ", Opens(ones))})", Opens(ones).SequenceEqual(["Dances", "Solo"]));
        Check("only one of the two: no folder, but what is in it", Opens(ones.Where(a => a.Tile.Kind.Folder == AnimFolder.Dances)).Contains("Shuffle"));
        Check($"a dozen for two beside them are the cuddles ({string.Join(", ", Opens(few.Concat(ones)))})", Opens(few.Concat(ones)).SequenceEqual(["Cuddles", "Dances", "Solo"]));
        Check("a few of each are one wall", Opens(few.Take(6).Concat(MadeUpAnims.Solos())).Contains("Slow dance"));

        Console.WriteLine($"the Animations tab, for one person: {passed} passed, {failed} failed");
        return failed;
    }

    /// <summary> How many corners in the receiver's colour there are on a tile, in the frame that was drawn last. </summary>
    private static unsafe int TheOther((string Name, Vector2 Min, Vector2 Max) tile)
    {
        var count = 0;
        var data = ImGui.GetDrawData().Handle;
        for (var i = 0; i < data->CmdListsCount; i++)
            for (var k = 0; k < data->CmdLists[i]->VtxBuffer.Size; k++)
            {
                var corner = data->CmdLists[i]->VtxBuffer.Data[k];
                var (r, g, b, a) = (corner.Col & 255, corner.Col >> 8 & 255, corner.Col >> 16 & 255, corner.Col >> 24);
                if (a > 200 && r > 90 && r > g + g / 3 && r > b && corner.Pos.X > tile.Min.X && corner.Pos.X < tile.Max.X && corner.Pos.Y > tile.Min.Y + 26f && corner.Pos.Y < tile.Max.Y - 24f)
                    count++;
            }

        return count;
    }
}
