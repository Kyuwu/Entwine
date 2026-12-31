using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The Touch tab: its card and tiles, the page behind each, and what every click on them does. </summary>
internal static partial class Shots
{
    private static readonly string[] LimbTiles = ["Hands", "Feet", "Auto"], ClickTiles = [.. PartsEditor.ClickChoices.Select(choice => choice.Name)], FeelTiles = ["Gentle", "Natural", "Firm"];

    private static readonly Topic[] TouchPlaces = [Topic.Home, Topic.TouchHold, Topic.TouchHugs, Topic.TouchKiss, Topic.TouchRest, Topic.TouchPlaces, Topic.TouchClicks];

    /// <summary> What Touch showed in one frame: its tiles, its bars, its rows, and the lines of the card at the top. </summary>
    private sealed record TouchSeen(List<(string Name, string Words, bool? On, bool Changed, Vector2 At, Vector2 SwitchAt)> Tiles, List<(string Name, bool On, Vector2 At)> Bars, List<string> Rows, string? Notice, string Now, string Mouse)
    {
        public (string Name, string Words, bool? On, bool Changed, Vector2 At, Vector2 SwitchAt) Tile(Topic topic) => Tile(TopicPages.Name(topic));
        public (string Name, string Words, bool? On, bool Changed, Vector2 At, Vector2 SwitchAt) Tile(string name) => Tiles.Find(tile => tile.Name == name);
        public Vector2 Bar(string name) => Bars.Find(bar => bar.Name == name).At;
        public string[] Lit(string[] of) => [.. Bars.Where(bar => of.Contains(bar.Name) && bar.On).Select(bar => bar.Name)];
    }

    /// <summary> Returns how many of the checks failed. </summary>
    private static int TouchCardShots()
    {
        var (passed, failed) = (0, 0);
        void Check(string name, bool ok)
        {
            (passed, failed) = ok ? (passed + 1, failed) : (passed, failed + 1);
            if (!ok)
                Console.WriteLine($"FAIL  touch: {name}");
        }

        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        var walk = new Walker(510, 700);
        var size = new Vector2(470, 660);
        TouchPictures(walk, size, Check);
        TouchMoments(walk, size, Check);
        TouchClicks(walk, size, Check, own: true);
        TouchClicks(walk, size, Check, own: false);
        TouchUsual(walk, size, Check);
        walk.Done();
        Console.WriteLine($"touch: {passed} passed, {failed} failed");
        return failed;
    }

    /// <summary> Opens a page of Touch as from elsewhere; on somebody else's when one is edited. </summary>
    private static void ShowTouch(MainWindow main, Topic topic) => PagesOf(main).Touch.Open = topic;

    private static TouchSeen SeeTouch(Walker walk, Window window, Vector2 size)
    {
        walk.Screen.MoveMouse(new Vector2(-10_000f, -10_000f));
        walk.Frames(window, size, 6);
        (Ui.TopicTilesSeen, PartsEditor.BarsSeen, Ui.RowsSeen) = ([], [], []);
        walk.Frames(window, size, 1);
        var seen = new TouchSeen(Ui.TopicTilesSeen, PartsEditor.BarsSeen, [.. Ui.RowsSeen.Select(row => row.Label)], PartsEditor.TouchNoticeSeen, PartsEditor.TouchNowSeen, PartsEditor.MouseLineSeen);
        (Ui.TopicTilesSeen, PartsEditor.BarsSeen, Ui.RowsSeen) = (null, null, null);
        return seen;
    }

    private static void ClickTouch(Walker walk, Window window, Vector2 size, Vector2 at)
    {
        walk.Screen.Press(at);
        walk.Frames(window, size, 2);
        walk.Screen.Release();
        walk.Frames(window, size, 4);
    }

    /// <summary> Every page as it comes, for the user and for a companion, in both sizes of the window: a picture of each, and nothing to scroll. </summary>
    private static void TouchPictures(Walker walk, Vector2 size, Action<string, bool> check)
    {
        void Save(string name)
        {
            walk.Screen.MoveMouse(new Vector2(-10_000f, -10_000f));
            walk.Screen.Save(Path.Combine(output, name + ".png"));
        }

        var tall = new List<string>();
        foreach (var (who, adult) in new[] { ("mine", true), ("mine", false), ("companion", true), ("companion", false) })
        {
            var game = who == "mine" ? TouchScene() : CompanionTouchScene();
            game.Config.AdultContent = adult;
            var main = who == "mine" ? new MainWindow(game.Plugin) : Editing(game.Plugin, Nova, MainWindow.Tab.Touch);
            main.Show(MainWindow.Tab.Touch);
            if (who != "mine")
                game.Plugin.EditingWho = Nova;
            foreach (var wide in new[] { 470f, 430f })
            {
                foreach (var topic in TouchPlaces)
                {
                    ShowTouch(main, topic);
                    walk.Frames(main, size with { X = wide }, 9);
                    if (walk.Seen("main").Most > 0.5f)
                        tall.Add(FormattableString.Invariant($"{topic} of {who}, {(adult ? "adult" : "everyday")}, {wide:0} wide: {walk.Seen("main").Most:0} px"));
                    if (wide == 470f)
                        Save($"touch-{who}-{(adult ? "adult" : "everyday")}-{topic}".ToLowerInvariant());
                }
            }
        }

        check($"every page fits a window of 660 high, 470 and 430 wide, the user's and a companion's ({string.Join("; ", tall.Take(8))})", tall.Count == 0);
    }

    /// <summary> What the card at the top and the tiles say, in the states they can be in. </summary>
    private static void TouchMoments(Walker walk, Vector2 size, Action<string, bool> check)
    {
        TouchSeen See(FakeGame game, string? picture = null, Topic topic = Topic.Home, string who = "")
        {
            var main = new MainWindow(game.Plugin);
            main.Show(MainWindow.Tab.Touch);
            game.Plugin.EditingWho = who;
            ShowTouch(main, topic);
            var seen = SeeTouch(walk, main, size);
            if (picture != null)
                walk.Screen.Save(Path.Combine(output, $"touch-{picture}.png"));
            game.Plugin.EditingWho = string.Empty;
            return seen;
        }

        // The user's right foot holding Juno's shoulder: what the line begins with, or empty without a foot.
        static string FootOnJuno(FakeGame game)
        {
            var (aria, juno) = (game.Bodies.First(b => b.Name == "Aria Vale").Member.Runtime, game.Bodies.First(b => b.Name == Juno).Member.Runtime);
            var (foot, spot) = (aria.Feet.FirstOrDefault(f => f.IsRight), juno.Spots.FirstOrDefault(s => s.Found && s.Setup.Enabled));
            if (foot == null || spot == null)
                return string.Empty;

            foot.Act = new ActRun { Kind = ActKind.Hold, Target = juno, Spot = spot };
            return $"{foot.Setup.Name} on {juno.Label}'s {spot.Setup.Name.ToLowerInvariant()}";
        }

        static void LeftShoulder(CharacterSetup mine) => (mine.Hands![0].PinTo, mine.Hands[0].PinSpot) = (Juno, "Left shoulder");

        string[] byHand = [PartsEditor.StayTile, PartsEditor.ThingsTile, PartsEditor.SelfTile, PartsEditor.LeanTile, "Click and feel"], grownHand = [.. byHand[..4], PartsEditor.KeepsTile, "Click and feel"],
            itself = ["Hold hands", "Hugs", "Kiss", "Rest a hand", "Nobody may touch my"];
        var plain = See(TouchScene());
        string Names(TouchSeen of) => string.Join(", ", of.Tiles.Select(tile => tile.Name));
        check($"first all there is about touching by hand, then what happens by itself ({Names(plain)})", plain.Tiles.Select(tile => tile.Name).SequenceEqual([.. byHand, .. itself]));
        check("only Click and feel and the places are without a switch", plain.Tiles.Where(tile => tile.On == null).Select(tile => tile.Name).SequenceEqual(["Click and feel", "Nobody may touch my"]));
        check($"as it comes a click uses the hands, and the first line says how (\"{plain.Mouse}\")", plain.Lit(LimbTiles).SequenceEqual(["Hands"]) && plain.Mouse == "Hold Alt and click someone to touch them." && plain.Now == plain.Mouse && new Configuration().TouchWith == Configuration.TouchHands);
        check("with every hand on there is no notice", plain.Notice == null);
        var noKey = TouchScene();
        (noKey.Config.ActKey, noKey.Config.ActBothKey) = (0, 0);
        var keyless = See(noKey);
        noKey.Plugin.Acts.KeepOn = true;
        check($"without a key it says what to switch on (\"{keyless.Now}\"), and with that on only to click (\"{See(noKey).Now}\")", keyless.Now == "Switch on Keep mouse on, then click someone." && See(noKey).Now == "Click someone to touch them.");

        // Rows, page by page: with adult content on there is more, and not on a body that takes no part.
        var grown = TouchScene();
        grown.Config.AdultContent = true;
        var small = TouchScene();
        small.Config.AdultContent = true;
        small.Bodies.First(b => b.Name == "Aria Vale").Member.Runtime.NoAdult = true;
        List<string> Rows(FakeGame game, Topic topic) => See(game, topic: topic).Rows;
        var (handGrown, handSmall) = (See(grown, "grown"), See(small, "small"));
        check($"Keeps going is for adults: there with adult content on, and not on a body that takes no part ({Names(handGrown)} / {Names(handSmall)})", handGrown.Tiles.Select(tile => tile.Name).SequenceEqual([.. grownHand, .. itself]) && handSmall.Tiles.Select(tile => tile.Name).SequenceEqual([.. byHand, .. itself.Where(page => page != "Kiss")]));
        var (clicksPlain, clicksGrown, clicksSmall) = (See(TouchScene(), topic: Topic.TouchClicks), See(grown, topic: Topic.TouchClicks), See(small, topic: Topic.TouchClicks));
        check("what a click does is for adults: there with adult content on, By place as it comes, and not without it or on a body that takes no part",
            clicksGrown.Lit(ClickTiles).SequenceEqual(["By place"]) && clicksPlain.Lit(ClickTiles).Length == 0 && clicksSmall.Lit(ClickTiles).Length == 0 && clicksGrown.Lit(FeelTiles).SequenceEqual(["Natural"]) && clicksPlain.Lit(FeelTiles).SequenceEqual(["Natural"]));
        check($"...with the marks and the old touching under them ({string.Join(", ", clicksGrown.Rows)})", clicksGrown.Rows.SequenceEqual([PartsEditor.TeaseTile, PartsEditor.MarksRowLabel, PartsEditor.LegacyRowLabel]) && clicksPlain.Rows.SequenceEqual([PartsEditor.MarksRowLabel, PartsEditor.LegacyRowLabel]) && clicksSmall.Rows.SequenceEqual(clicksPlain.Rows) && new Configuration() is { LegacyTouch: false, ActRings: 1 });
        check("Hold hands is one slider for both hands, Hugs three ways and the arms, Kiss the eyes, Rest a hand how far", Rows(grown, Topic.TouchHold).SequenceEqual(["Hold hands", PartsEditor.TakesHoldLabel])
            && Rows(grown, Topic.TouchHugs).SequenceEqual(["Hugs", PartsEditor.FrontRow, PartsEditor.BehindRow, PartsEditor.SideRow, PartsEditor.ArmsGoLabel]) && Rows(grown, Topic.TouchKiss).SequenceEqual(["Kiss", PartsEditor.EyesCloseLabel])
            && Rows(grown, Topic.TouchRest).SequenceEqual(["Rest a hand", PartsEditor.ReachOutLabel]) && Rows(grown, Topic.TouchPlaces).SequenceEqual([PartsEditor.MovePlaceLabel]));

        // Entwine off: the own body is not in the scene and is read by itself. A small one has nothing for adults then either.
        var alone = new FakeGame();
        alone.LogIn("Aria Vale");
        alone.Config.AdultContent = true;
        alone.OwnBody = Entwine.Tests.FakeCharacter.WithPlug(Vector3.Zero, 0f);
        var loneRows = Rows(alone, Topic.TouchClicks);
        alone.OwnSmall = true;
        check("with Entwine off the rows for adults are there as ever, and not on a small body", loneRows.Contains(PartsEditor.TeaseTile) && !Rows(alone, Topic.TouchClicks).Contains(PartsEditor.TeaseTile));
        See(alone, "entwine-off");

        // What goes on.
        var resting = TouchScene(LeftShoulder);
        var rests = See(resting, "resting");
        check($"a hand put somewhere: the line says where (\"{rests.Now}\"), and Holds stay that it does (\"{rests.Tile(PartsEditor.StayTile).Words}\")", rests.Now.Contains("left shoulder", StringComparison.Ordinal) && rests.Tile(PartsEditor.StayTile).Words == "1 hold stays");
        var aria = resting.Bodies.First(b => b.Name == "Aria Vale").Member.Runtime;
        check($"...it does rest there ({aria.Hands[0].Use} {aria.Hands[0].Spot?.Setup.Name ?? "nothing"}), and that goes to pairs", aria.Hands[0] is { Use: HandUse.Placed, Spot.Setup.Name: "Left shoulder" }
            && ShareCode.TryDecode(resting.Deformer.LocalCodeForLinks(), out var kept, out _) && kept.Hands![0] is { PinTo: Juno, PinSpot: "Left shoulder" });
        var waits = See(TouchScene(m => (m.Hands![0].PinTo, m.Hands[0].PinSpot) = (Juno, "Left side of the waist"), juno: t => PartTemplates.Set(t, PartTemplates.Waist, false)));
        check($"one that cannot get there says why (\"{waits.Now}\")", waits.Now.Contains(" waits: ", StringComparison.Ordinal));
        var footActs = TouchScene();
        footActs.Config.TouchWith = Configuration.TouchFeet;
        var acting = FootOnJuno(footActs);
        var foot = See(footActs);
        check($"while a foot holds the line says which and where (\"{foot.Now}\"), Feet is lit, and a click is with a foot (\"{foot.Mouse}\")", acting.Length > 0 && foot.Now.Contains(acting, StringComparison.Ordinal) && foot.Lit(LimbTiles).SequenceEqual(["Feet"]) && foot.Mouse == "Hold Alt and click someone to touch them with your foot.");
        var auto = TouchScene();
        auto.Config.TouchWith = Configuration.TouchAuto;
        check("with Auto that is lit", See(auto).Lit(LimbTiles).SequenceEqual(["Auto"]));

        // Holds that stay, one of them waiting: chips under the tiles, so nothing moves when one comes or goes.
        var keptScene = TouchScene();
        var keptList = (List<ActInput.KeptHold>)typeof(ActInput).GetField("kept", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(keptScene.Plugin.Acts)!;
        keptList.Add(new ActInput.KeptHold { Owner = Juno, Place = "Left shoulder", Right = true, Feet = false, Own = false, On = Vector2.Zero, Running = true });
        keptList.Add(new ActInput.KeptHold { Owner = Juno, Place = "Right hip", Right = false, Feet = false, Own = false, On = Vector2.Zero, Running = false });
        var holds = See(keptScene, "kept");
        check($"two holds that stay are counted (\"{holds.Tile(PartsEditor.StayTile).Words}\"), and no tile moved for them", holds.Tile(PartsEditor.StayTile).Words == "2 holds stay" && holds.Tiles.Select(tile => tile.At).SequenceEqual(plain.Tiles.Select(tile => tile.At)));

        // Hands off.
        var off = See(TouchScene(m => m.Hands!.ForEach(h => h.Enabled = false)), "hands-off");
        var oneOff = See(TouchScene(m => m.Hands![0].Enabled = false), "one-hand-off");
        check($"with both hands off the card says so (\"{off.Notice}\"), with one it names that one (\"{oneOff.Notice}\")", off.Notice == "Your hands are off: none of this happens." && off.Now == plain.Now && oneOff.Notice is { } one && one.StartsWith("Your ", StringComparison.Ordinal) && one.EndsWith(" hand is off.", StringComparison.Ordinal));

        // The tiles in words.
        var words = TouchScene(m => (m.Holding, m.Hugs, m.HugBehind, m.HugSide, m.Kiss) = (false, false, true, true, false));
        words.Config.HandsStay = true;
        PartTemplates.SetOffered(words.Config.SetupFor("Aria Vale"), PartTemplates.Nose, false);
        var said = See(words, "words");
        check($"the tiles say how things stand ({string.Join("; ", said.Tiles.Select(tile => $"{tile.Name}: {tile.Words}"))})", said.Tile(Topic.TouchHold).Words == "off" && said.Tile(Topic.TouchHugs).Words is "two ways" or "right now" or "held right now"
            && said.Tile(Topic.TouchKiss).Words == "off" && said.Tile(PartsEditor.StayTile).Words == "where you let go" && said.Tile(Topic.TouchPlaces).Words == "1 place");

        // A companion: the mouse has its hands while Keep mouse on is lit. Somebody set up by hand has none of the mouse.
        var companion = CompanionTouchScene();
        var its = See(companion, "companion", who: Nova);
        companion.Plugin.Acts.PlayWith(Nova);
        var playing = See(companion, "companion-playing", who: Nova);
        check($"a companion has the same tiles but the last, which is how close others get ({string.Join(", ", its.Tiles.Select(tile => tile.Name))}); the row says what a click does while the mouse has its hands (\"{its.Mouse}\", then \"{playing.Mouse}\")",
            its.Tiles.Select(tile => tile.Name).SequenceEqual([.. grownHand.Select(name => name == PartsEditor.SelfTile ? PartsEditor.ItselfTile : name), .. itself[..4], PartsEditor.TheirPlaces]) && its.Mouse == "With Keep mouse on you touch as Nova." && playing.Mouse == "Click someone: Nova touches them.");
        var others = TouchScene();
        others.Config.SetPrefersOwn(Juno, true);
        others.Assign();
        var made = See(others, "by-hand", who: Juno);
        check($"somebody set up by hand has nothing of the mouse ({Names(made)})", made.Bars.Count == 0 && made.Tiles.Select(tile => tile.Name).SequenceEqual([.. itself[..4], PartsEditor.TheirPlaces]));

        var old = Newtonsoft.Json.JsonConvert.DeserializeObject<Configuration>("{\"TouchWithFeet\": true}")!;
        var autoKept = Newtonsoft.Json.JsonConvert.DeserializeObject<Configuration>(Newtonsoft.Json.JsonConvert.SerializeObject(new Configuration { TouchWith = Configuration.TouchAuto }))!;
        check("settings from before Auto with feet chosen come up as Feet, and Auto is saved and read back as Auto",
            old.TouchWith == Configuration.TouchFeet && autoKept.TouchWith == Configuration.TouchAuto && !Newtonsoft.Json.JsonConvert.SerializeObject(new Configuration()).Contains("TouchWithFeet", StringComparison.Ordinal));
        check($"what is beside a holding hand says what letting go does: \"{ActInput.StayWords(false, "Shift", false)}\", \"{ActInput.StayWords(true, "Shift", true)}\", \"{ActInput.StayWords(true, "Shift", false)}\", \"{ActInput.StayWords(false, "Shift", true)}\", and nothing with neither",
            ActInput.StayWords(false, "Shift", false) == "Shift: stays when you let go" && ActInput.StayWords(true, "Shift", true) == "stays when you let go" && ActInput.StayWords(true, "Shift", false).EndsWith("(Shift: lets go)", StringComparison.Ordinal)
            && ActInput.StayWords(false, "Shift", true) == "lets go when you do" && ActInput.StayWords(false, null, false).Length == 0
            && ActInput.StayKeyName(new Configuration()) == "Shift" && ActInput.StayKeyName(new Configuration { StayKey = 1 }) == null && ActInput.StayKeyName(new Configuration { StayKey = 0 }) == null);
    }

    /// <summary> Every switch, bar and row clicked: each changes its own setting and nothing else, on the user's own page and on a companion's. </summary>
    private static void TouchClicks(Walker walk, Vector2 size, Action<string, bool> check, bool own)
    {
        var game = own ? TouchScene() : CompanionTouchScene();
        game.Config.AdultContent = true;
        var (its, mine, acts, config) = (game.Config.SetupFor(own ? "Aria Vale" : Nova), game.Config.SetupFor("Aria Vale"), game.Plugin.Acts, game.Config);
        var main = new MainWindow(game.Plugin);
        main.Show(MainWindow.Tab.Touch);
        game.Plugin.EditingWho = own ? string.Empty : Nova;
        var whose = own ? "" : "a companion's page: ";
        static string Of(CharacterSetup setup)
            => $"{setup.Holding} {setup.Hugs} {setup.HugBehind} {setup.HugSide} {setup.HugArms} {setup.Kiss} {setup.KissEyes} {string.Join(',', setup.Hands!.Select(h => $"{h.Touch}{h.Enabled}"))} {setup.LeanOver} {setup.Bend} {setup.FeetToo}";
        string[] State() => [.. Of(its).Split(' '), own ? "" : Of(mine), acts.KeepOn.ToString(), acts.PlayAs, config.HandsStay.ToString(), config.ActsOnSelf.ToString(), config.KeepsGoing.ToString(), config.TouchWith.ToString(), config.TouchThings.ToString(),
            config.ClickDoes.ToString(), config.TouchFeel.ToString(), config.ActRings.ToString(), config.LegacyTouch.ToString()];
        TouchSeen See() => SeeTouch(walk, main, size);
        int Changed(string[] was) => was.Zip(State(), static (a, b) => a != b).Count(static other => other);

        // Only the ways to hug that are on count as one setting here: the switch on the tile is for all three.
        (its.Hugs, its.HugBehind, its.HugSide) = (false, true, false);
        foreach (var topic in new[] { Topic.TouchHold, Topic.TouchHugs, Topic.TouchKiss, Topic.TouchRest })
        {
            var before = State();
            ClickTouch(walk, main, size, See().Tile(topic).SwitchAt);
            var (once, stayed) = (Changed(before), PagesOf(main).Touch.Open == Topic.Home);
            ClickTouch(walk, main, size, See().Tile(topic).SwitchAt);
            check($"{whose}the switch on {TopicPages.Name(topic)} switches that and nothing else, opens no page, and a second click puts it back ({once} changed, {string.Join(' ', State())})", once == 1 && stayed && State().SequenceEqual(before));
            ClickTouch(walk, main, size, See().Tile(topic).At);
            var opened = PagesOf(main).Touch.Open;
            check($"{whose}a click on the rest of {TopicPages.Name(topic)} opens its page and switches nothing ({opened})", opened == topic && State().SequenceEqual(before));
            ShowTouch(main, Topic.Home);
        }

        // Ways picked one by one say nothing of what was on before.
        (its.Hugs, its.HugBehind, its.HugSide) = (true, true, true);
        ClickTouch(walk, main, size, See().Tile(Topic.TouchHugs).SwitchAt);
        ClickTouch(walk, main, size, See().Tile(Topic.TouchHugs).SwitchAt);
        var three = (its.Hugs, its.HugBehind, its.HugSide);
        ClickTouch(walk, main, size, See().Tile(Topic.TouchHugs).SwitchAt);
        ShowTouch(main, Topic.TouchHugs);
        See();
        ClickTouch(walk, main, size, RowAt(walk, main, size, PartsEditor.FrontRow));
        ClickTouch(walk, main, size, RowAt(walk, main, size, PartsEditor.FrontRow));
        ShowTouch(main, Topic.Home);
        ClickTouch(walk, main, size, See().Tile(Topic.TouchHugs).SwitchAt);
        var after = (its.Hugs, its.HugBehind, its.HugSide);
        check($"{whose}the switch on Hugs brings back the three ways that were on ({three}), and only face to face once a way was picked by hand since ({after})", three == (true, true, true) && after == (true, false, false));

        (its.Hugs, its.HugBehind, its.HugSide) = (true, false, false);
        var all = State();
        See();
        ClickTouch(walk, main, size, PartsEditor.TouchSwitchAt);
        See();
        var off = its.Hands!.TrueForAll(hand => !hand.Enabled);
        ClickTouch(walk, main, size, PartsEditor.TouchSwitchAt);
        check($"{whose}the switch in the card's title switches every hand off, and on again, and nothing else", off && State().SequenceEqual(all));

        var limbs = See();
        foreach (var limb in (int[])[2, 1, 0])
        {
            ClickTouch(walk, main, size, limbs.Bar(LimbTiles[limb]));
            check($"{whose}a click on {LimbTiles[limb]} picks it", config.TouchWith == limb);
        }

        // Rows are found by their names: a click at the right end of each, where its switch is.
        void Row(Topic topic, string label, Func<bool> now)
        {
            ShowTouch(main, topic);
            var before = State();
            var was = now();
            See();
            var at = RowAt(walk, main, size, label);
            ClickTouch(walk, main, size, at);
            var (flipped, once) = (now() != was, Changed(before));
            ClickTouch(walk, main, size, at);
            check($"{whose}{label} switches that and nothing else, and back ({once} changed)", at != default && flipped && once == 1 && State().SequenceEqual(before));
            ShowTouch(main, Topic.Home);
        }

        Row(Topic.Home, PartsEditor.KeepOnLabel, () => own ? acts.KeepOn : acts.PlayAs == Nova);
        Row(Topic.TouchHugs, PartsEditor.BehindRow, () => its.HugBehind);
        Row(Topic.TouchHugs, PartsEditor.SideRow, () => its.HugSide);
        Row(Topic.TouchHugs, PartsEditor.FrontRow, () => its.Hugs);
        its.Kiss = true;
        Row(Topic.TouchKiss, own ? PartsEditor.EyesCloseLabel : $"{Nova}'s eyes close", () => its.KissEyes);
        void Tile(string name, Func<bool> now)
        {
            ShowTouch(main, Topic.Home);
            var (before, was) = (State(), now());
            var tile = See().Tile(name);
            ClickTouch(walk, main, size, tile.At);
            var (flipped, once, stayed) = (now() != was, Changed(before), PagesOf(main).Touch.Open == Topic.Home);
            ClickTouch(walk, main, size, tile.SwitchAt);
            check($"{whose}a click anywhere on {name} switches that and nothing else, and one on its switch back ({once} changed)", flipped && once == 1 && stayed && State().SequenceEqual(before));
        }

        Tile(PartsEditor.StayTile, () => config.HandsStay);
        Tile(PartsEditor.LeanTile, () => its.LeanOver);
        Tile(PartsEditor.ThingsTile, () => config.TouchThings);
        Tile(own ? PartsEditor.SelfTile : PartsEditor.ItselfTile, () => config.ActsOnSelf);
        Tile(PartsEditor.KeepsTile, () => config.KeepsGoing);
        Row(Topic.TouchClicks, PartsEditor.TeaseTile, () => its.Bend == BendPose.Teasing);
        Row(Topic.TouchClicks, PartsEditor.LegacyRowLabel, () => config.LegacyTouch);

        ShowTouch(main, Topic.TouchClicks);
        var bars = See();
        foreach (var feel in Enum.GetValues<TouchFeel>().Reverse())
        {
            ClickTouch(walk, main, size, bars.Bar(feel.ToString()));
            check($"{whose}a click on {feel} picks it", config.TouchFeel == feel);
        }

        foreach (var does in Enum.GetValues<ClickDoes>().Reverse())
        {
            ClickTouch(walk, main, size, bars.Bar(ClickTiles[(int)does]));
            check($"{whose}a click on {ClickTiles[(int)does]} picks it", config.ClickDoes == does);
        }

        config.TouchFeel = TouchFeel.Natural;
        main.Show(MainWindow.Tab.Touch);
        game.Plugin.EditingWho = string.Empty;
    }

    /// <summary> Where the switch of a row is, by its name; nowhere when the page has no such row. </summary>
    private static Vector2 RowAt(Walker walk, Window window, Vector2 size, string label)
    {
        Ui.SwitchesSeen = [];
        walk.Frames(window, size, 1);
        var at = Ui.SwitchesSeen.Find(row => row.Label == label).At;
        Ui.SwitchesSeen = null;
        return at;
    }

    /// <summary> Dots, Back to usual and Undo, page by page. </summary>
    private static void TouchUsual(Walker walk, Vector2 size, Action<string, bool> check)
    {
        var game = TouchScene();
        var config = game.Config;
        config.AdultContent = true;
        config.Setups!.RemoveAll(s => s.Name == "Aria Vale");
        var mine = config.SetupFor("Aria Vale");
        var main = new MainWindow(game.Plugin);
        main.Show(MainWindow.Tab.Touch);
        string Whole() => Newtonsoft.Json.JsonConvert.SerializeObject(config);
        string Dots()
        {
            ShowTouch(main, Topic.Home);
            return string.Join(", ", SeeTouch(walk, main, size).Tiles.Where(tile => tile.Changed).Select(tile => tile.Name));
        }

        check($"as it comes no tile has a dot ({Dots()})", Dots().Length == 0);
        var changes = new (Topic Topic, bool Switch, Action Change)[]
        {
            (Topic.TouchHold, true, () => mine.Hands!.ForEach(hand => hand.GrabDistance = 0.4f)),
            (Topic.TouchHugs, true, () => (mine.HugArms, mine.Hugs, mine.HugBehind) = ((HugArms)1, false, true)),
            (Topic.TouchKiss, true, () => mine.KissEyes = false),
            (Topic.TouchRest, true, () => mine.Hands!.ForEach(hand => hand.TouchDistance = 0.5f)),
            (Topic.TouchClicks, false, () => (config.ClickDoes, config.TouchFeel, config.ActRings, config.LegacyTouch, mine.Bend) = (ClickDoes.Slap, TouchFeel.Firm, 0, true, BendPose.Teasing)),
            (Topic.TouchPlaces, false, () =>
            {
                PartTemplates.SetOffered(mine, PartTemplates.Nose, false);
                PartTemplates.SetOffered(mine, PartTemplates.Butt, false);
                (mine.FeetToo, mine.Spots!.Find(spot => spot.Template == PartTemplates.Back)!.Offset) = (false, new Vector3(0.02f, 0.01f, 0f));
            }),
        };
        foreach (var (topic, hasSwitch, change) in changes)
        {
            var clean = Whole();
            change();
            var changed = Whole();
            var dots = Dots();
            check($"{TopicPages.Name(topic)} changed: a dot on that tile and on no other ({dots})", dots == TopicPages.Name(topic) && changed != clean);
            ShowTouch(main, topic);
            walk.Frames(main, size, 6);
            var at = walk.At + new Vector2(470f - 24f - (hasSwitch ? 44f : 0f) - 40f, 183f);
            ClickTouch(walk, main, size, at);
            check($"...Back to usual puts all of it back", Whole() == clean);
            ClickTouch(walk, main, size, at + new Vector2(20f, 0f));
            check($"...and Undo brings all of it back", Whole() == changed);
            ClickTouch(walk, main, size, at);
            check($"...and once more ({Dots()})", Whole() == clean && Dots().Length == 0);
        }

        // A tile without a page has its dot as well.
        config.HandsStay = true;
        var stays = Dots();
        config.HandsStay = false;
        check($"Holds stay switched on: a dot on it ({stays})", stays == PartsEditor.StayTile);

        // Its own switch gives the tile a dot, and the page no button that would do nothing.
        mine.Holding = false;
        var own = Dots();
        ShowTouch(main, Topic.TouchHold);
        walk.Frames(main, size, 6);
        var before = Whole();
        ClickTouch(walk, main, size, walk.At + new Vector2(470f - 24f - 44f - 40f, 183f));
        check($"Hold hands switched off: a dot ({own}), and nothing to put back on its page", own == "Hold hands" && Whole() == before);
        mine.Holding = true;

        // The tab again, and coming from elsewhere: the tiles.
        ShowTouch(main, Topic.TouchClicks);
        walk.Frames(main, size, 6);
        ClickTouch(walk, main, size, walk.At + new Vector2(115f, 128f));
        var tab = PagesOf(main).Touch.Open;
        ShowTouch(main, Topic.TouchClicks);
        main.Show(MainWindow.Tab.Touch);
        check($"a click on the tab, open already, is the way back to the tiles ({tab}), and whoever comes from elsewhere finds them", tab == Topic.Home && PagesOf(main).Touch.Open == Topic.Home);
        ShowTouch(main, Topic.TouchClicks);
        walk.Frames(main, size, 6);
        ClickTouch(walk, main, size, walk.At + new Vector2(34f, 183f));
        check($"and so is the arrow ({PagesOf(main).Touch.Open})", PagesOf(main).Touch.Open == Topic.Home);
    }

    /// <summary> The scene of the Touch card pictures: <see cref="PlacedScene"/> with petting and holding on. </summary>
    private static FakeGame TouchScene(Action<CharacterSetup>? mine = null, Action<CharacterSetup>? juno = null)
    {
        var game = PlacedScene(hugs: false, mine, juno);
        game.Play(10);
        return game;
    }

    /// <summary> The companion of the Touch card pictures. </summary>
    private const string Nova = "Nova Starling";

    /// <summary> <see cref="TouchScene"/> with a companion of the user's out beside them, and adult content on. </summary>
    private static FakeGame CompanionTouchScene()
    {
        var game = TouchScene();
        game.Config.AdultContent = true;
        var nova = game.Add(Nova, Entwine.Tests.FakeCharacter.WithSockets(new Vector3(0.75f, 0f, 0.55f), 235f), Entwine.Pairs.SetupSource.Debug);
        nova.Member.FromCompanion = true;
        game.Config.Companions = [new Entwine.Companions.CompanionConfig { Name = Nova }];
        game.Play(10);
        return game;
    }
}
