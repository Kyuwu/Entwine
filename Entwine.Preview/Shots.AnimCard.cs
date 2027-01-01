using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The card above the animations: its pictures, and everything on it pressed as a user would. </summary>
internal static partial class Shots
{
    private static readonly Vector2 AnimOwn = new(660, 840);

    /// <summary> In its usual size, the smallest and a large one: nothing played yet, ended, asked, asked while another goes on, others beside it, a song to pick on the folders, and the options. </summary>
    private static void CardPictures(ManyAnims many)
    {
        foreach (var (size, name) in new[] { (AnimSize, "470"), (new Vector2(430, 560), "430"), (AnimOwn, "660") })
        {
            void Card(string of, Action<PretendStage> set, string open = "", Func<MainWindow.AnimsSeen, Vector2>? press = null)
            {
                var stage = many.Stage();
                set(stage);
                var main = AnimTab(stage);
                Settle(main, size);
                if (open.Length > 0)
                    Press(main, size, seen => TileIn(seen, open));
                if (press != null)
                    Press(main, size, press);
                Shoot($"card-{of}-{name}", Settle(main, size), size);
            }

            AnimTile Tile(PretendStage stage, string tile) => stage.Tiles.First(t => t.Name == tile);
            Card("plays", stage => stage.Play(Tile(stage, "Slow dance")), "Standing");
            Card("ended", stage =>
            {
                stage.Play(Tile(stage, "Slow dance"));
                stage.Ends("you moved");
            });
            Card("first", stage => stage.Played([]));
            Card("refused", stage =>
            {
                stage.Pick(PretendStage.Mira);
                stage.Play(Tile(stage, "Slow dance"));
                stage.Fails("Mira said no.");
            });
            Card("asks-next", AsksNext, "Standing");
            Card("beside", Beside, "Standing");
            Card("song", stage =>
            {
                stage.Picks["Slow dance"] = OneSetting;
                stage.Play(Tile(stage, "Slow dance"));
            }, press: seen => seen.Picks);
            Card("options", stage => stage.Play(Tile(stage, "Slow dance")), press: seen => seen.Tools);
        }
    }

    /// <summary> One plays with Mira, and she is asked for the next. </summary>
    private static void AsksNext(PretendStage stage)
    {
        stage.Pick(PretendStage.Mira);
        stage.Play(stage.Tiles.First(t => t.Name == "Waltz"));
        stage.Still = AnimPicture.Of(stage.Tiles.First(t => t.Name == "Slow dance"));
    }

    /// <summary> Two couples and one alone play beside what the user does. </summary>
    private static void Beside(PretendStage stage)
    {
        stage.Play(stage.Tiles.First(t => t.Name == "Slow dance"));
        stage.Besides = [new AnimBeside("Tali Moon", "Nia Reed", "Waltz", true), new AnimBeside("Oro Kell", string.Empty, "Robot", true)];
    }

    private static int CardChecks(ManyAnims many)
    {
        var (passed, failed) = (0, 0);
        void Check(string name, bool ok)
        {
            (passed, failed) = ok ? (passed + 1, failed) : (passed, failed + 1);
            if (!ok)
                Console.WriteLine($"  FAILED: animations tab, card: {name}");
        }

        string Asked(PretendStage stage)
        {
            var words = string.Join(", ", stage.Asked);
            stage.Asked.Clear();
            return words;
        }

        // Stop and Play again are one button: the second click of a double click is not meant for what it became.
        var stage = many.Stage();
        var hand = Opened(stage, AnimSize);
        stage.Play(stage.Tiles.First(t => t.Name == "Slow dance"));
        hand.Frames(40);
        Asked(stage);
        hand.Click(hand.Seen.MainAt);
        stage.Last = new AnimLast(AnimPicture.Of(stage.Tiles.First(t => t.Name == "Slow dance")), PretendStage.Lina, string.Empty, 0, true);
        hand.Click(hand.Seen.MainAt);
        Check($"a double click on Stop only stops ({string.Join(", ", stage.Asked)})", Asked(stage) == "stop" && stage.State == AnimState.Nothing && hand.Seen is { Main: "Play again", Title: "Slow dance", Said: "stopped" });
        hand.Frames(40);
        hand.Click(hand.Seen.MainAt);
        Check("a moment later it plays it again", Asked(stage) == "again, play Slow dance" && stage.State == AnimState.Playing);
        hand.Click(hand.Seen.MainAt);
        Check("and the second click of that does not stop it", Asked(stage).Length == 0 && stage.State == AnimState.Playing);

        // What ended, and why it cannot be played again.
        stage.Ends("you moved");
        hand.Frames(40);
        Check($"it says what ended and why (\"{hand.Seen.Title}\", \"{hand.Seen.Said}\")", hand.Seen is { Title: "Slow dance", Said: "ended: you moved" } && hand.Seen.Again != default && hand.Seen.End == default);
        stage.WhyNotAgain = "Lina is not there.";
        hand.Frames(2);
        hand.Click(hand.Seen.MainAt);
        Check("one that cannot be played again is grey, and a click does nothing", hand.Seen.Again == default && Asked(stage).Length == 0);

        // Without a last one, as after a reload, it is the first of those that are written down; and with none of them there is nothing to press.
        stage = many.Stage();
        hand = Opened(stage, AnimSize);
        var first = stage.Lately[0].Name;
        Asked(stage);
        hand.Frames(40);
        Check($"after a reload the last one is still known (\"{hand.Seen.Title}\", \"{hand.Seen.Said}\")", hand.Seen.Title == first && hand.Seen.Said == "played last");
        hand.Click(hand.Seen.MainAt);
        Check("and plays with whoever is picked", Asked(stage) == $"play {first}");
        stage = many.Stage();
        stage.Played([]);
        hand = Opened(stage, AnimSize);
        hand.Frames(40);
        hand.Click(hand.Seen.MainAt);
        Check($"the first time there is nothing to press (\"{hand.Seen.Title}\")", hand.Seen.Title == "Nothing played yet" && hand.Seen.Again == default && Asked(stage).Length == 0);

        // Nothing came of it: why is said on the card as well, also with the folders in sight, and the button asks for that one.
        stage = many.Stage();
        stage.Pick(PretendStage.Mira);
        hand = Opened(stage, AnimSize);
        stage.Play(stage.Tiles.First(t => t.Name == "Waltz"));
        hand.Frames(3);
        Check($"who is waited for is said (\"{hand.Seen.Title}\", \"{hand.Seen.Said}\", {hand.Seen.Main})", hand.Seen is { Title: "Waltz", Said: "waiting for Mira", Main: "Cancel" });
        stage.Fails("Mira said no.");
        hand.Frames(40);
        Asked(stage);
        Check($"and why nothing came of it (\"{hand.Seen.Said}\")", hand.Seen is { Title: "Waltz", Said: "Mira said no.", Main: "Play again" });
        hand.Click(hand.Seen.MainAt);
        Check("the button asks once more", Asked(stage) == "play Waltz");

        // While the mods are read nobody knows whether anything was played.
        stage = many.Stage();
        (stage.Ready, stage.Progress, stage.Shows) = (false, 0.42f, _ => false);
        hand = new Hand(AnimTab(stage), AnimSize);
        hand.Frames(4);
        Check($"while the mods are read it does not say that nothing was played (\"{hand.Seen.Title}\")", hand.Seen.Title.Length == 0 && hand.Seen.Again == default);

        // Somebody else came meanwhile: it says with whom it was.
        stage = many.Stage();
        hand = Opened(stage, AnimSize);
        stage.Play(stage.Tiles.First(t => t.Name == "Waltz"));
        stage.Ends("you moved");
        stage.Pick(PretendStage.Mira);
        hand.Frames(4);
        Check($"with somebody else picked by now it says who it was with (\"{hand.Seen.Said}\")", hand.Seen.Said == "with Lina, ended: you moved");

        // Opened from its tile the panel is not beside the folders: there the card's sign opens it with one click.
        stage = many.Stage();
        stage.Picks["Slow dance"] = OneSetting;
        stage.Play(stage.Tiles.First(t => t.Name == "Slow dance"));
        hand = Opened(stage, AnimSize);
        hand.Click(hand.On("Standing"));
        hand.Frames(30);
        hand.RightClick(hand.On("Slow dance"));
        hand.Frames(3);
        var opened = hand.Seen.PicksOf;
        hand.Click(hand.Seen.Back);
        hand.Frames(30);
        var gone = hand.Seen.PicksOf;
        hand.Click(hand.Seen.Picks);
        hand.Frames(3);
        Check($"a panel opened from its tile is not beside the folders, and one click on the card's sign brings it (\"{opened}\", \"{gone}\", \"{hand.Seen.PicksOf}\")", opened == "Slow dance" && gone.Length == 0 && hand.Seen.PicksOf == "Slow dance");

        // A pair is asked for the next one while one plays: that keeps its name and its Stop, and the question has a cross of its own.
        stage = many.Stage();
        AsksNext(stage);
        hand = Opened(stage, AnimSize);
        hand.Frames(40);
        Asked(stage);
        Check($"what plays on keeps its place (\"{hand.Seen.Title}\", \"{hand.Seen.Said}\", {hand.Seen.Main})", hand.Seen is { Title: "Slow dance", Said: "Waltz: waiting for Mira", Main: "Stop" } && hand.Seen.TakeBack != default);
        hand.Click(hand.Seen.TakeBack);
        Check("the cross takes the question back", Asked(stage) == "stop");
        AsksNext(stage);
        hand.Frames(40);
        Asked(stage);
        hand.Click(hand.Seen.MainAt);
        Check("Stop ends both", Asked(stage) == "stop all");

        // Others who play beside it.
        foreach (var size in new[] { AnimSize, new Vector2(430, 560), AnimOwn })
        {
            stage = many.Stage();
            stage.Play(stage.Tiles.First(t => t.Name == "Slow dance"));
            hand = Opened(stage, size);
            var places = (hand.Seen.Swap, hand.Seen.MainAt, hand.Seen.Shot, hand.Seen.Tools);
            stage.Besides = [new AnimBeside("Tali Moon", "Nia Reed", "Waltz", true), new AnimBeside("Oro Kell", string.Empty, "Robot", true)];
            hand.Frames(3);
            Check($"at {size.X} others who play come without moving a button ({hand.Seen.Besides.Count} in sight)", hand.Seen.Besides.Count >= 1 && places == (hand.Seen.Swap, hand.Seen.MainAt, hand.Seen.Shot, hand.Seen.Tools)
                && hand.Seen.Besides.All(b => b.Middle.X < hand.Seen.Shot.X - 60f));
        }

        // The song of what the card names: beside the folders too, and gone with the same click.
        stage = many.Stage();
        stage.Picks["Slow dance"] = OneSetting;
        stage.Play(stage.Tiles.First(t => t.Name == "Slow dance"));
        hand = Opened(stage, AnimSize);
        hand.Click(hand.Seen.Picks);
        hand.Frames(4);
        hand.Frames(30);
        Check($"its song and lights open beside the folders ({hand.Seen.PicksOf}, {hand.Seen.Tiles.Count} folders)", hand.Seen.PicksOf == "Slow dance" && hand.Seen.Tiles.Any(t => t.Name == "Standing") && hand.Seen.Tiles.All(t => t.Max.X < hand.Seen.PicksClose.X));
        hand.Click(hand.Seen.Picks);
        hand.Frames(4);
        Check("and shut again", hand.Seen.PicksOf.Length == 0);

        // Its cross: the second click is not meant for the folder that grows back under it.
        hand.Frames(30);
        hand.Click(hand.Seen.Picks);
        hand.Frames(30);
        hand.Click(hand.Seen.PicksClose, 2);
        hand.Frames(4);
        Check("a double click on its cross only shuts it", hand.Seen.PicksOf.Length == 0 && hand.Seen.Back == default && hand.Seen.Tiles.Any(t => t.Name == "Standing"));
        hand.Frames(30);

        // The options are a page, and an open folder is still open after it.
        hand.Click(hand.On("Standing"));
        hand.Frames(4);
        var (shown, cog) = (hand.Seen.Tiles.Select(t => t.Name).ToArray(), hand.Seen.Tools);
        var tiles = new List<(string Name, string Words, bool? On, bool Changed, Vector2 At, Vector2 SwitchAt)>();
        hand.Click(cog);
        hand.Frames(6);
        Ui.TopicTilesSeen = tiles;
        hand.Frames(1);
        Ui.TopicTilesSeen = null;
        Check($"the cog opens all ten ({string.Join(", ", tiles.Select(t => $"{t.Name} {t.Words}"))})", tiles.Select(t => t.Name).SequenceEqual(["Keep playing", "Real steps", "Sounds", "Effects", "Real bodies", "Shot drifts", "Hide windows", "Keep chat", "Final thrust", "Pause outside"]) && hand.Seen.Tiles.Count == 0
            && hand.Seen.Tools == cog);
        var config = CardConfig(hand);
        var sounds = config.AnimSounds;
        hand.Click(tiles[2].At);
        Check("a click anywhere on one flips it", config.AnimSounds != sounds);
        hand.Frames(30);
        hand.Click(cog);
        hand.Frames(6);
        Check("and the cog leads back to the same folder", hand.Seen.Tiles.Select(t => t.Name).SequenceEqual(shown));

        // So does the arrow, and its second click does not leave the folder as well.
        hand.Frames(30);
        hand.Click(cog);
        hand.Frames(30);
        hand.Click(hand.Seen.Back == default ? new Vector2(cog.X - AnimSize.X + 60f, 299f) : hand.Seen.Back, 2);
        hand.Frames(6);
        Check($"a double click on the arrow of the options leads back to the folder and no further ({hand.Seen.Tiles.Count} tiles)", hand.Seen.Tiles.Select(t => t.Name).SequenceEqual(shown) && hand.Seen.Back != default);

        // The way out of a folder: in no frame anything is asked for but what was there and what comes.
        hand.Frames(30);
        stage.Looked.Clear();
        hand.Click(hand.Seen.Back);
        hand.Frames(4);
        Check($"leaving a folder nothing else flashes by ({stage.Looked.Count} asked for)", stage.Looked.Count <= shown.Length + 10 && hand.Seen.Tiles.Any(t => t.Name == "Standing"));

        // The magnifier is a part of the search.
        hand.Frames(30);
        hand.Click(new Vector2(20f + 12f + 12f, hand.Seen.Search.Y));
        foreach (var letter in "waltz")
            Dalamud.Bindings.ImGui.ImGui.GetIO().AddInputCharacter(letter);
        hand.Frames(4);
        Check($"a click on the magnifier begins a search ({string.Join(", ", hand.Seen.Tiles.Select(t => t.Name))})", hand.Seen.Tiles.Any(t => t.Name == "Waltz") && hand.Seen.Tiles.All(t => t.Name != "Standing"));

        // In the lowest window there is still something to click, and the card with Stop stays where it is.
        var least = new Vector2(430, 340);
        stage = many.Stage();
        stage.Play(stage.Tiles.First(t => t.Name == "Slow dance"));
        hand = Opened(stage, least);
        Check($"in the lowest window the folders are at least that high ({hand.Seen.Tiles.Count} of them)", hand.Seen.Tiles.Count == 10 && hand.Seen.Tiles[0].Max.Y - hand.Seen.Tiles[0].Min.Y >= 89f);
        var (main, options) = (hand.Seen.MainAt, hand.Seen.Tools);
        hand.Click(options);
        hand.Frames(30);
        hand.Wheel(least * 0.8f, -3f);
        Check($"and the options are scrolled under the card, which stays ({hand.Seen.MainAt}, {hand.Seen.Tools})", hand.Seen.MainAt == main && hand.Seen.Tools == options);

        Console.WriteLine($"the Animations tab, its card: {passed} passed, {failed} failed");
        return failed;
    }

    private static Configuration CardConfig(Hand hand)
        => ((Plugin)typeof(MainWindow).GetField("plugin", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(hand.Window)!).Configuration;
}
