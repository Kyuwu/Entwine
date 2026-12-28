using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Anims;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Pairs;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The Overview tab in the moments it is made for: with one person, just after an animation ended, with a full house and a question, and with nobody near. </summary>
internal static partial class Shots
{
    private static readonly Vector2 MomentSize = new(470, 660);

    /// <summary> As much of the page as the window shows when it is as large as it comes, in pixels. </summary>
    private const float PageShows = 485f;

    private static (AnimTile Tile, IReadOnlyList<PreviewClip> Clips)[]? momentAnims;

    /// <summary> The first one stands beside the user, hand in hand. </summary>
    private static bool momentBeside;

    /// <summary> Aria with Lina, a pair who stands close, and whoever else is given. The stage has the animations of the tab. </summary>
    private static (FakeGame Game, PretendStage Stage, MainWindow Main) MomentScene(params string[] others)
    {
        var game = new FakeGame();
        game.LogIn("Aria Vale");
        (game.Config.Enabled, game.Config.HandsEnabled, game.Config.AdultContent) = (true, true, false);
        game.Companions.Pretend = new Dictionary<string, CompanionView>();
        game.Add("Aria Vale", FakeCharacter.WithPlug(Vector3.Zero, 0f), SetupSource.Mine);
        var people = new List<AnimPerson>();
        for (var i = 0; i < others.Length; i++)
        {
            var companion = others[i] is "Tali Moon" or "Nia Rowe";
            var place = i == 0 ? momentBeside ? new Vector3(-0.6f, 0f, 0f) : new Vector3(0f, 0f, 1.2f) : new Vector3(-3f + i * 1.5f, 0f, 4f + i % 2);
            var setup = CharacterSetup.CreateDefault(others[i]);
            setup.Sanitize();
            var body = game.Add(others[i], FakeCharacter.WithSockets(place, momentBeside && i == 0 ? 0f : 180f), companion ? SetupSource.Debug : SetupSource.Pair, setup);
            if (!companion)
                game.Received(body, 100, setup);
            body.Member.FromCompanion = companion;
            if (companion)
                game.Companions.Pretend[others[i]] = new CompanionView(true, false, true, CompanionMode.Following, false, string.Empty);
            people.Add(new AnimPerson(others[i], companion ? AnimJoins.AtOnce : AnimJoins.SaysYes, companion ? string.Empty : others[i]));
        }

        game.Config.Companions = [new CompanionConfig { Name = "Tali Moon" }, new CompanionConfig { Name = "Nia Rowe" }];
        momentAnims ??= [.. MadeUpAnims.Tiles().Concat(MadeUpAnims.Solos())];
        var stage = new PretendStage(momentAnims) { People = [.. people, AnimPerson.Nobody] };
        stage.Pick(stage.People[0]);
        stage.Asked.Clear();
        game.Animations = stage;
        game.Play(30);
        var main = new MainWindow(game.Plugin);
        main.Show(MainWindow.Tab.Overview);
        return (game, stage, main);
    }

    /// <summary> What the page shows, once its picture is there: that is worked out aside. </summary>
    private static MainWindow.OverviewSeen MomentSeen(ToolsRig rig)
    {
        var seen = new MainWindow.OverviewSeen();
        for (var tries = 0; tries < 200; tries++)
        {
            rig.Frames(2);
            seen = MainWindow.OverviewSeenNow = new MainWindow.OverviewSeen();
            rig.Frames(1);
            MainWindow.OverviewSeenNow = null;
            if (seen.Now.Picture.Length == 0 || seen.Now.PictureThere)
                break;
            System.Threading.Thread.Sleep(5);
        }

        return seen;
    }

    private static ToolsRig MomentRig(MainWindow main, Vector2 size, float scale = 1f, Palette? look = null) => new(main, size * scale + new Vector2(40f), new Vector2(20f), size * scale, scale, look ?? Palette.Entwine);

    private static (int Passed, int Failed) OverviewMoments()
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
            Console.WriteLine($"FAIL  overview, moments: {name}");
        }

        string Buttons(MainWindow.OverviewSeen.PersonSeen card) => string.Join(", ", card.Buttons.Select(b => b.May ? b.Label : $"no {b.Label}"));
        Vector2 At(MainWindow.OverviewSeen.PersonSeen card, string label) => card.Buttons.Find(b => b.Label == label).At;
        void Picture(string name, MainWindow main, float scale = 1f, Vector2? size = null)
        {
            using (var rig = MomentRig(main, size ?? MomentSize, scale))
                MomentSeen(rig);
            Shoot(name, main, (size ?? MomentSize) * scale, scale);
        }

        // ---- with one person ----
        {
            var (game, stage, main) = MomentScene("Lina Faye");
            var tile = stage.Tiles.First(t => !t.Solo);
            using (var rig = MomentRig(main, MomentSize))
            {
                var quiet = MomentSeen(rig);
                Check($"somebody near and nothing plays: who they are, no picture, and the way to an animation ({Describe(quiet.Now)})",
                    quiet.Now is { Name: "Lina Faye", Line: "paired with you", Picture: "" } && Buttons(quiet.Now) == "Animation" && quiet.Tiles.Count == 0);
                stage.Play(tile);
                var waits = MomentSeen(rig);
                Check($"she is asked: the card says what is waited for, and the way out is Cancel ({Describe(waits.Now)})", waits.Now.Line == $"{tile.Name}: waiting for Lina" && Buttons(waits.Now).StartsWith("Cancel", StringComparison.Ordinal));
                stage.Comes();
                var plays = MomentSeen(rig);
                Check($"it plays: her name, what of, its moving picture, and Stop and the swap ({Describe(plays.Now)}, picture {plays.Now.PictureThere})",
                    plays.Now is { Name: "Lina Faye", PictureThere: true } && plays.Now.Line == tile.Name && Buttons(plays.Now) is "Stop, Swap" or "Stop, Adjust, Swap" or "Stop, no Adjust, Swap");
                Check($"with one person the whole page is {plays.AddAt.Y - plays.Now.Height:F0} px and more, and shows without scrolling ({PageEnds(plays, game):F0} of {PageShows:F0})", PageEnds(plays, game) <= PageShows);
                rig.Click(At(plays.Now, "Swap"));
                Check($"the swap changes parts ({string.Join(", ", stage.Asked)})", stage.Asked.Contains("swap"));
                rig.Click(At(plays.Now, "Stop"));
                Check($"Stop ends it ({string.Join(", ", stage.Asked)})", stage.Asked[^1] == "stop" && stage.State == AnimState.Nothing);
            }

            stage.Play(tile);
            stage.Comes();
            Picture("moment-one", main);
            Picture("moment-one-430", main, 1f, new Vector2(430, 560));
            Picture("moment-one-large", main, 1.5f);

            // ---- it ended ----
            stage.Ends("you moved");
            stage.Asked.Clear();
            using (var rig = MomentRig(main, MomentSize))
            {
                var over = MomentSeen(rig);
                Check($"the user moved: the card says so, and Play again lies over the picture ({Describe(over.Now)})",
                    over.Now is { Name: "Lina Faye", PictureThere: true } && over.Now.Line == $"{tile.Name} ended: you moved" && Buttons(over.Now) == "Play again, Another");
                stage.WhyNotAgain = "Too far away. Stand closer.";
                var far = MomentSeen(rig);
                rig.Click(At(far.Now, "Play again"));
                Check($"while that cannot be, Play again is dim and does nothing ({Buttons(far.Now)}; {string.Join(", ", stage.Asked)})", Buttons(far.Now).StartsWith("no Play again", StringComparison.Ordinal) && stage.Asked.Count == 0);
                stage.WhyNotAgain = string.Empty;
                rig.Click(At(over.Now, "Play again"));
                Check($"a click plays it once more ({string.Join(", ", stage.Asked)})", stage.Asked.Count > 0 && stage.Asked[0] == "again" && stage.Asked.Count(a => a == "again") == 1);
            }

            stage.Comes();
            stage.Ends("you moved");
            Picture("moment-ended", main);
            using (var rig = MomentRig(main, MomentSize))
            {
                stage.Last = stage.Last! with { Why = string.Empty };
                Check("ended by hand: it only says that it stopped", MomentSeen(rig).Now.Line == $"{tile.Name} stopped");
                stage.LastAgo = 900f;
                var later = MomentSeen(rig).Now;
                Check($"a while later it is about her again, with the picture still there to play it ({Describe(later)})", later.Line == "paired with you" && later.PictureThere && Buttons(later).StartsWith("Play again", StringComparison.Ordinal));
                stage.Last = stage.Last with { Picture = new AnimPicture("Their own", false) };
                Check("one that she chose cannot be asked for from here: no Play again", !MomentSeen(rig).Now.Buttons.Exists(b => b.Label == "Play again"));
                stage.Last = null;
            }
        }

        // ---- the usual evening: it plays, they hold hands, and Adjust was used ----
        {
            momentBeside = true;
            var (game, stage, main) = MomentScene("Lina Faye", "Mira Sol");
            momentBeside = false;
            var tools = new ToolsView();
            Playing(tools, "Lina Faye", new LineUpOffset(0.03f, 0f, 0f, -14f));
            tools.NudgesOpen = false;
            PartsEditor.ToolsFor = who => who == "Lina Faye" ? tools : new ToolsView();
            try
            {
                stage.Play(stage.Tiles.First(t => !t.Solo));
                stage.Comes();
                Picture("moment-usual", main);
                Picture("moment-usual-430", main, 1f, new Vector2(430, 560));
                using var rig = MomentRig(main, MomentSize);
                var seen = MomentSeen(rig);
                Check($"what goes on stands on the picture, and beside the buttons who was moved ({Describe(seen.Now)})",
                    seen.Now.On.SequenceEqual(["holding hands"]) && Buttons(seen.Now) == "Stop, Adjust, Swap" && seen.Now.Story.StartsWith("Lina ", StringComparison.Ordinal));
                rig.Click(At(seen.Now, "Adjust"));
                var open = MomentSeen(rig);
                Check($"Adjust opens its arrows in the card, and Done shuts them ({Describe(open.Now)})", tools.NudgesOpen && Buttons(open.Now) == "Stop, Done, Swap" && open.Now.Height > seen.Now.Height + 60f);
                rig.Screen.Save(System.IO.Path.Combine(output, "moment-usual-adjust.png"));
            }
            finally
            {
                PartsEditor.ToolsFor = null;
            }
        }

        // ---- a full house, and a question ----
        {
            var (game, stage, main) = MomentScene("Lina Faye", "Mira Sol", "Tali Moon", "Juno Reed", "Bram Ashdown", "Kio Aster");
            var tile = stage.Tiles.First(t => !t.Solo);
            var other = stage.Tiles.Last(t => !t.Solo);
            stage.Couples = [new AnimCouple("Bram Ashdown", "Juno Reed", other.Name)];
            stage.NotWith["Kio Aster"] = AnimSession.Older;
            stage.Play(tile);
            stage.Comes();
            stage.Asks = new AnimAsk(AnimPicture.Of(other), new AnimPerson("Mira Sol", AnimJoins.SaysYes, "Mira Sol"), 0, false);
            Picture("moment-full", main);
            Picture("moment-full-430", main, 1f, new Vector2(430, 660));
            Picture("moment-full-large", main, 1.5f);
            Picture("moment-full-wide", main, 1f, new Vector2(860, 560));
            Theme.Snap(Palette.Intimate);
            using (var warm = MomentRig(main, MomentSize, 1f, Palette.Intimate))
                MomentSeen(warm);
            Shoot("moment-full-intimate", main, MomentSize);
            Theme.Snap(Palette.Entwine);

            using var rig = MomentRig(main, MomentSize);
            var seen = MomentSeen(rig);
            Check($"a tile each, and one for the two who play together ({string.Join("; ", seen.Tiles.Select(Describe))})",
                seen.Tiles.Select(t => t.Name).Order().SequenceEqual(new[] { "Mira Sol", "Tali Moon", "Kio Aster", "Juno and Bram" }.Order()) && seen.Tiles.Find(t => t.Name == "Juno and Bram").Words == $"{other.Name}, together");
            Check($"only who does not get through has the colour of a warning ({string.Join("; ", seen.Tiles.Where(t => t.Wrong).Select(Describe))})",
                seen.Tiles.Where(t => t.Wrong).Select(t => t.Name).SequenceEqual(["Kio Aster"]) && seen.Tiles.Find(t => t.Name == "Kio Aster").Words == "needs a newer Entwine");
            Check($"the whole page still shows without scrolling ({PageEnds(seen, game):F0} of {PageShows:F0})", PageEnds(seen, game) <= PageShows);
            Check($"the question is on the page: what, who, and for how long ({string.Join("; ", seen.Asks)})", seen.Asks is [{ Words: "Mira asks, 24 s left" } ask] && ask.Title == other.Name);

            // A tile opens and shuts, and has what there is to do.
            rig.Click(seen.Tiles.Find(t => t.Name == "Mira Sol").At);
            var open = MomentSeen(rig);
            Check($"a click on a tile opens what there is to do with them ({string.Join("; ", open.Open.Select(Describe))})", open.Open is [{ Name: "Mira Sol", Out: "Take out" } card] && Buttons(card) == "Animation");
            Picture("moment-full-open", main, 1f, new Vector2(470, 760));
            rig.Click(open.Tiles.Find(t => t.Name == "Juno and Bram").At);
            var two = MomentSeen(rig);
            Check($"the tile of two has both of them ({string.Join("; ", two.Open.Select(Describe))})", two.Open.Select(o => o.Name).Order().SequenceEqual(["Bram Ashdown", "Juno Reed"]));
            rig.Click(two.Tiles.Find(t => t.Name == "Juno and Bram").At);
            Check("another click shuts it", MomentSeen(rig).Open.Count == 0);
            rig.Click(open.Tiles.Find(t => t.Name == "Kio Aster").At);
            var old = MomentSeen(rig);
            Check($"with an older Entwine there is no animation to pick ({string.Join("; ", old.Open.Select(Describe))})", old.Open is [{ } kio] && Buttons(kio) == "no Animation");
            rig.Click(old.Tiles.Find(t => t.Name == "Tali Moon").At);
            var tali = MomentSeen(rig);
            Check($"a companion says what it does, and can be sent home ({string.Join("; ", tali.Open.Select(Describe))})", tali.Open is [{ Name: "Tali Moon", Edit: true, Out: "Send home" }] && tali.Tiles.Find(t => t.Name == "Tali Moon").Words == "follows you");

            stage.Asked.Clear();
            rig.Click(seen.Asks[0].YesAt);
            Check($"Accept on the page is the answer ({string.Join(", ", stage.Asked)}), and the question is gone", stage.Asked.SequenceEqual(["yes"]) && MomentSeen(rig).Asks.Count == 0);
            stage.Asks = new AnimAsk(AnimPicture.Of(other), new AnimPerson("Mira Sol", AnimJoins.SaysYes, "Mira Sol"), 0, false, "Too far away. Stand closer.");
            var not = MomentSeen(rig);
            rig.Click(not.Asks[0].NoAt);
            Check($"what is in the way of a yes is said (\"{not.Asks[0].Words}\"), and Decline is an answer too ({string.Join(", ", stage.Asked)})", not.Asks[0].Words == "Too far away. Stand closer." && stage.Asked[^1] == "no");

            // What is behind the dots: where they are is what the card says, and it opens.
            rig.Click(MomentSeen(rig).Now.MenuAt);
            rig.Frames(3);
            Check("the dots on the card open what is seldom needed", ImGui.IsPopupOpen(string.Empty, ImGuiPopupFlags.AnyPopupId | ImGuiPopupFlags.AnyPopupLevel));
            rig.Screen.Save(System.IO.Path.Combine(output, "moment-menu.png"));
            rig.Click(new Vector2(240f, 40f));

            // A frame of the fullest page leaves next to nothing to be cleared up.
            rig.Frames(30);
            var made = GC.GetAllocatedBytesForCurrentThread();
            rig.Frames(60);
            made = GC.GetAllocatedBytesForCurrentThread() - made;
            main.Show(MainWindow.Tab.Touch);
            rig.Frames(30);
            var other2 = GC.GetAllocatedBytesForCurrentThread();
            rig.Frames(60);
            other2 = GC.GetAllocatedBytesForCurrentThread() - other2;
            main.Show(MainWindow.Tab.Overview);
            rig.Frames(3);
            Console.WriteLine($"  a frame of the full page makes {made / 60} bytes, one of Touch {other2 / 60}");
            Check($"the page makes no more for each frame than Touch does, and 4 KB ({made / 60} against {other2 / 60} bytes)", made / 60 < other2 / 60 + 4096);

            // To the tab, with her picked.
            rig.Click(MomentSeen(rig).Tiles.Find(t => t.Name == "Mira Sol").At);
            var mira = MomentSeen(rig);
            stage.Asked.Clear();
            rig.Click(At(mira.Open[0], "Animation"));
            Check($"Animation goes to the tab with her picked ({string.Join(", ", stage.Asked)})", stage.Asked.SequenceEqual(["pick Mira Sol"]) && (MainWindow.Tab)typeof(MainWindow).GetField("tab", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(main)! == MainWindow.Tab.Animations);
        }

        // ---- who the card is about does not jump about ----
        {
            var (game, stage, main) = MomentScene("Lina Faye", "Mira Sol", "Juno Reed");
            stage.Couples = [];
            using var rig = MomentRig(main, MomentSize);
            var before = MomentSeen(rig).Now.Name;
            game.Deformer.Find("Mira Sol")!.Runtime.LastRoot = new Vector3(0.4f, 0f, 0f);
            var after = MomentSeen(rig).Now.Name;
            game.Deformer.Find("Lina Faye")!.Present = false;
            var gone = MomentSeen(rig);
            Check($"the card stays with who it is about while others walk by ({before}, {after}), goes to who is nearest once they are away ({gone.Now.Name}), and says who is away ({string.Join("; ", gone.Aside)})",
                before == "Lina Faye" && after == before && gone.Now.Name == "Mira Sol" && gone.Aside.Contains("Away: Lina"));
        }

        // ---- nobody near ----
        {
            var (game, stage, main) = MomentScene();
            var solo = stage.Tiles.First(t => t.Solo);
            stage.Play(solo);
            Picture("moment-nobody", main);
            using var rig = MomentRig(main, MomentSize);
            var seen = MomentSeen(rig);
            Check($"nobody near and a dance: just the user, moving, with Stop ({Describe(seen.Now)})", seen.Now is { Name: "Just you", PictureThere: true } && seen.Now.Line == solo.Name && Buttons(seen.Now) == "Stop");
            Check($"the companions at home can be called from here ({string.Join("; ", seen.Tiles.Select(Describe))})", seen.Tiles.Count == 2 && seen.Tiles.All(t => t is { Home: true, Words: "at home, click to call" }));
            rig.Click(seen.Tiles[0].At);
            Check("a click calls it and opens nothing", MomentSeen(rig).Open.Count == 0);

            Check($"without a pair, one quiet line leads to pairing while something else goes on, and no card ({string.Join("; ", seen.Aside)})", !seen.PairCard && seen.Aside.SequenceEqual(["Pair with a friend"]));
            stage.Stop();
            Check("with nothing going on the card to pair from is there", MomentSeen(rig).PairCard);

            // The user's own switches.
            CharacterSetup Mine() => game.Config.SetupFor("Aria Vale");
            (Mine().Hugs, Mine().HugBehind, Mine().HugSide, Mine().Holding, Mine().Kiss) = (true, true, false, true, false);
            var chips = MomentSeen(rig).Chips;
            Vector2 Chip(string label) => chips.Find(c => c.Label == label).At;
            rig.Click(Chip("Hug"));
            var hugless = Entwine.Deform.Together.HugsOf(Mine());
            rig.Click(Chip("Hug"));
            var hugs = Entwine.Deform.Together.HugsOf(Mine());
            Check($"Hug switches every way off at once, and the same ones on again ({hugless}, {hugs})", hugless == HugKinds.None && hugs == (HugKinds.Front | HugKinds.Behind));
            rig.Click(Chip("Hands"));
            rig.Click(Chip("Kiss"));
            Check($"Hands and Kiss are switches as well ({Mine().Holding}, {Mine().Kiss})", !Mine().Holding && Mine().Kiss);
        }

        return (passed, failed);
    }

    /// <summary> Where the page ends, against where it begins under the tabs: by its last line, the user's own. </summary>
    private static float PageEnds(MainWindow.OverviewSeen seen, FakeGame game) => seen.AddAt.Y + 14f - (20f + MomentSize.Y - PageShows - 10f);
}
