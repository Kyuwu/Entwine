using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Pairs;
using Entwine.Pops;
using Entwine.Tests;
using Entwine.Windows;
using When = Entwine.Pops.Moment;

namespace Entwine.Preview;

/// <summary> Moodles and effects that come by themselves: the page on the Intimate tab, and that each comes at its moment in a whole round, in an animation and with a floating friend. </summary>
internal static partial class Shots
{
    private static int MomentPopsAlone()
    {
        var (passed, failed) = (0, 0);
        MomentPops((name, ok) =>
        {
            (passed, failed) = ok ? (passed + 1, failed) : (passed, failed + 1);
            if (!ok)
                Console.WriteLine($"FAIL  {name}");
            else if (Environment.GetEnvironmentVariable("ENTWINE_ALL") == "1")
                Console.WriteLine($"ok    {name}");
        });
        Console.WriteLine($"moodles and effects by themselves: {passed} passed, {failed} failed");
        return failed;
    }

    private static void MomentPops(Action<string, bool> check)
    {
        var root = Path.Combine(Path.GetTempPath(), $"entwine-preview-moments-{Environment.ProcessId}");
        try
        {
            PopMods(Path.Combine(root, "effects"), 240);
            MadeUpMods(Path.Combine(root, "mods"));
            MomentPage(check, Path.Combine(root, "effects"));
            MomentRound(check);
            MomentReceives(check);
            MomentSlow(check);
            MomentCross(check);
            MomentLetsGo(check, Path.Combine(root, "effects"));
            MomentAnimation(check, root);
            MomentFriend(check, root);
            PairingChecks.RunMoments(check);
        }
        finally
        {
            PopPicker.Seen = null;
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    // ---- the page ----

    private static void MomentPage(Action<string, bool> check, string mods)
    {
        var (cozy, sleepy, love) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var game = Populated();
        var (config, service) = (game.Config, game.Plugin.Pops);
        (config.AdultContent, config.IntimateMode, config.CumEnabled, game.PopMods) = (true, true, true, mods);
        game.Moodles.Has = [(sleepy, "Sleepy", "Sleepy"), (cozy, "Cozy", "[color=Yellow]Cozy[/color]"), (love, "In love", "In love"), (Guid.NewGuid(), "At home/Tipsy", "Tipsy")];
        var main = new MainWindow(game.Plugin);
        main.Show(MainWindow.Tab.Intimate);
        var walk = new Walker(510, 700);
        var hand = new PopHand(walk, main, new Vector2(470, 660));
        hand.Frames(8);

        (string Name, string Words, bool? On, bool Changed, Vector2 At, Vector2 SwitchAt) Tile()
        {
            Ui.TopicTilesSeen = [];
            hand.Frames(2);
            var seen = Ui.TopicTilesSeen.Last(tile => tile.Name == TopicPages.Name(Topic.Moments));
            Ui.TopicTilesSeen = null;
            return seen;
        }

        void Press(Vector2 at)
        {
            walk.Screen.Press(at);
            hand.Frames(2);
            walk.Screen.Release();
            hand.Frames(5);
        }

        void Beside()
        {
            walk.Screen.MoveMouse(new Vector2(-1000f, -1000f));
            Press(new Vector2(walk.At.X + 30f, walk.At.Y + 640f));
        }

        void Rest(string picture)
        {
            walk.Screen.MoveMouse(new Vector2(-1000f, -1000f));
            hand.Frames(4);
            hand.Save(picture);
        }

        List<string> Picks() => hand.See().Where(one => one.What.StartsWith("pick ", StringComparison.Ordinal)).Select(one => one.What[5..]).ToList();
        bool Loaded()
        {
            for (var i = 0; i < 400 && hand.Shows("Looking through your mods..."); i++)
                System.Threading.Thread.Sleep(5);
            return hand.Shows("pick None");
        }

        Rest("moments-tiles");
        var tile = Tile();
        check($"moments: the tile is there, switched on, and says that nothing is picked (\"{tile.Words}\")", tile is { Words: "nothing picked", On: true, Changed: false });
        Press(tile.At);
        check($"moments: a click opens its page ({PagesOf(main).Intimate.Open})", PagesOf(main).Intimate.Open == Topic.Moments);
        var rows = hand.See().Where(one => one.What.StartsWith("row ", StringComparison.Ordinal)).Select(one => one.What[4..]).ToList();
        check($"moments: a row for each of them ({string.Join(", ", rows)})", rows.SequenceEqual(["In the vagina", "In the anus", "In the mouth", "Thrusting starts", "Close", "Climax", "Pulled out", "Full", "Resting after"]));
        Rest("moments-empty");

        // Somebody types at once, while the mods are still looked through for the first time.
        using (var read = new System.Threading.ManualResetEventSlim())
        {
            game.PopFile = _ =>
            {
                read.Wait(10_000);
                return null;
            };
            hand.Click("row Climax");
            hand.Type("glow");
            var (waits, unknown) = (hand.Shows("Looking through your mods..."), hand.Shows("Nothing by that name."));
            read.Set();
            for (var i = 0; i < 400 && hand.Shows("Looking through your mods..."); i++)
                System.Threading.Thread.Sleep(5);
            check($"moments: while the mods are looked through, what is typed is not said to be missing ({waits}, {unknown}), and then it is found ({string.Join(", ", Picks())})", waits && !unknown && Picks() is ["Warm glow", "Warm glow"]);
            game.PopFile = null;
            Beside();
        }

        var opened = hand.Click("row Climax") && Loaded();
        var listed = Picks();
        check($"moments: a row opens one list: None, the moodles, then the effects ({string.Join(", ", listed)})",
            opened && listed.SequenceEqual(["None", "Cozy", "In love", "Sleepy", "Tipsy", "Confetti", "Little stars 2", "Music notes", "Rain cloud", "Umbrella", "Warm glow", "Warm glow"]) && hand.Shows("Moodles") && hand.Shows("Effects from your mods"));
        Rest("moments-list");
        hand.Click("pick In love");
        check("moments: a pick closes the list and is that row's", service.PickOf("Climax") is { Kind: KeyPopKind.Moodle, Title: "In love" } first && first.Moodle == love && service.Picked == 1 && !hand.Shows("find"));
        hand.Click("row Thrusting starts");
        hand.Type("rainy warm");
        listed = Picks();
        hand.Click("pick Warm glow");
        check($"moments: the search finds an effect by its mod ({string.Join(", ", listed)})", listed is ["Warm glow"] && service.PickOf("Thrusting") is { Kind: KeyPopKind.Effect, Mod: "Rainy days" });
        hand.Click("row Full");
        hand.Type("nothing like it");
        var none = Picks().Count == 0 && hand.Shows("Nothing by that name.");
        hand.Click("find");
        Beside();
        check("moments: a click beside the list picks nothing", none && service.Picked == 2 && !hand.Shows("find"));
        check("moments: none of it is a key on the Keys page", service.All.Count == 0 && config.KeyBinds!.Count == 0);

        foreach (var (row, pick) in new[] { ("In the vagina", "Cozy"), ("Full", "Sleepy"), ("Resting after", "Confetti") })
        {
            hand.Click($"row {row}");
            hand.Click($"pick {pick}");
        }

        Rest("moments-picked");
        PagesOf(main).Intimate.Open = Topic.Home;
        hand.Frames(6);
        tile = Tile();
        check($"moments: the tile says how many are picked, with a dot (\"{tile.Words}\")", tile is { Words: "5 picked", Changed: true });
        Rest("moments-tiles-picked");
        Press(tile.SwitchAt);
        tile = Tile();
        check($"moments: its switch switches them off, and keeps what was picked (\"{tile.Words}\")", tile is { Words: "off", On: false } && !config.MomentPopsOn && service.Picked == 5 && PagesOf(main).Intimate.Open == Topic.Home);
        Press(tile.SwitchAt);

        Press(Tile().At);
        hand.Click("row Climax");
        hand.Click("pick None");
        check("moments: None takes a pick away", service.PickOf("Climax") == null && service.Picked == 4);
        Press(TopicPages.UsualAt);
        var cleared = service.Picked;
        Press(TopicPages.UsualAt);
        check($"moments: Back to usual clears them all, and Undo brings them back ({cleared}, {service.Picked})", cleared == 0 && service.Picked == 4 && config.MomentPopsOn);

        // Saved and read again, by the settings' own way; what is no moment any more is left out.
        var file = Newtonsoft.Json.Linq.JObject.Parse(OpProbe.SerializeLikeDalamud(config));
        ((Newtonsoft.Json.Linq.JObject)file["MomentPops"]!)["Kissing"] = file["MomentPops"]!["Full"]!.DeepClone();
        var back = (Configuration)OpProbe.DeserializeLikeDalamud(file.ToString())!;
        back.Prepare();
        check($"moments: the settings file keeps them ({string.Join(", ", back.MomentPops!.Keys)})", back.MomentPops!.Keys.Order().SequenceEqual(["Full", "Resting", "Thrusting", "Vagina"]) && back.MomentPops["Full"].Moodle == sleepy);

        // One of the two plugins is not there: the other half of the list still is.
        game.Moodles.Has = null;
        opened = hand.Click("row Climax") && Loaded();
        check("moments: without Moodles the list says so, and has the effects", opened && hand.Shows(PopService.NoMoodles) && Picks() is ["None", "Confetti", ..]);
        hand.Click("pick Umbrella");
        check("moments: ...which can be picked", service.PickOf("Climax") is { Kind: KeyPopKind.Effect, Title: "Umbrella" });
        (game.Moodles.Has, game.PopMods) = ([(cozy, "Cozy", "Cozy")], null);
        opened = hand.Click("row Climax") && hand.Shows("pick None");
        check("moments: without Penumbra the list says so, and has the moodles", opened && hand.Shows(PopShow.NeedsPenumbra) && Picks() is ["None", "Cozy"]);
        hand.Click("pick Cozy");

        // More moodles than the list shows: the effects are still there, under their own word.
        var bold = Guid.NewGuid();
        (game.Moodles.Has, game.PopMods) = ([.. Enumerable.Range(1, 120).Select(i => (Guid.NewGuid(), $"Mood {i:000}", $"Mood {i:000}")), (bold, "Long", "Looking for company tonight, the bold one")], mods);
        opened = hand.Click("row Climax") && Loaded();
        listed = Picks();
        check($"moments: with 121 moodles the effects are in the list all the same ({listed.Count} lines, \"{listed[^1]}\" last)",
            opened && listed.Count == 1 + 100 + 7 && listed[1] == "Looking for company tonight, the bold one" && listed[^1] == "Warm glow" && hand.Shows("Effects from your mods") && hand.Shows("21 more: type more of the name."));
        hand.Click("pick Looking for company tonight, the bold one");

        string TipOn(string what)
        {
            var seen = hand.See().Find(one => one.What == what);
            walk.Screen.MoveMouse(seen.At);
            hand.Frames(3);
            return HelpLine.Seen;
        }

        var tip = TipOn("row Climax");
        check($"moments: a name that is cut off is whole in the tooltip (\"{tip}\")", tip.StartsWith("Looking for company tonight, the bold one: a moodle of yours.", StringComparison.Ordinal));

        // What a switch keeps from coming says so, and only that; a click on it leads to the switch.
        Dictionary<string, string> Grey()
        {
            HelpLine.GreySeen = [];
            hand.Frames(1);
            var grey = HelpLine.GreySeen;
            HelpLine.GreySeen = null;
            return grey;
        }

        string Words(Dictionary<string, string> grey) => string.Join(", ", grey.Select(one => $"{one.Key}: {one.Value}"));
        var usual = Grey();
        config.IntimateMode = false;
        var modeOff = Grey();
        tip = TipOn("row Climax");
        hand.Frames(20);
        hand.Save("moments-mode-off");
        hand.Click("row Climax");
        var (to, opens) = (PagesOf(main).Intimate.Open, hand.Shows("find"));
        check($"moments: with intimate mode off what only a round has says so, and leads to the switch ({Words(modeOff)}; \"{tip}\", {to})",
            usual.Count == 0 && modeOff.Keys.SequenceEqual(["Close", "Climax", "Pulled out", "Resting after"]) && modeOff.Values.All(why => why == IntimatePanel.ModeOff) && tip == IntimatePanel.ModeOff && to == Topic.Home && !opens);
        (config.IntimateMode, config.CumEnabled, PagesOf(main).Intimate.Open) = (true, false, Topic.Moments);
        hand.Frames(6);
        var cumOff = Grey();
        hand.Click("row Full");
        (to, opens) = (PagesOf(main).Intimate.Open, hand.Shows("find"));
        check($"moments: with cum off Full says so, and leads to its switch ({Words(cumOff)}; {to})", cumOff.Count == 1 && cumOff.GetValueOrDefault("Full") == "Cum is off. Click to go to its switch." && to == Topic.Cum && !opens);
        (config.CumEnabled, config.MomentPopsOn, PagesOf(main).Intimate.Open) = (true, false, Topic.Moments);
        hand.Frames(6);
        var allOff = Grey();
        hand.Click("row Climax");
        check($"moments: with the page off every row says so, and none opens a list ({allOff.Count} rows, \"{allOff.GetValueOrDefault("Climax")}\")",
            allOff.Count == 9 && allOff.Values.All(why => why == "Moodles and effects are off: switch them on above.") && !hand.Shows("find") && PagesOf(main).Intimate.Open == Topic.Moments);
        walk.Done();
    }

    // ---- whole rounds ----

    /// <summary> Picks a moodle of its own for every moment, called as the moment is: what is put on and taken off says which came when. </summary>
    internal static List<string> MoodlesForEach(FakeGame game)
    {
        game.Moodles.Has = [.. Moments.All.Select(moment => (Guid.NewGuid(), moment.Key, moment.Key))];
        game.Config.MomentPops = game.Moodles.Has.ToDictionary(one => one.Title, one => KeyPop.Of(one.Id, one.Title));
        return game.Moodles.Did;
    }

    /// <summary> Those that came, in order; then those that went. </summary>
    internal static string Came(List<string> did) => string.Join(" ", did.Where(one => one[0] == '+').Select(one => one[1..]));
    internal static string Went(List<string> did) => string.Join(" ", did.Where(one => one[0] == '-').Select(one => one[1..]));

    /// <summary> A round in which Brio, a companion, goes to and fro on what Aria has. </summary>
    private static PlayedScene StrokingScene(bool away = true)
    {
        var scene = new PlayedScene(together: !away);
        var game = scene.Game;
        (game.Config.AdultContent, game.Config.IntimateMode, game.Config.CumEnabled, game.StepsCum) = (true, true, true, true);
        scene.Brio.Member.FromCompanion = true;
        scene.Each = () =>
        {
            scene.Service.Tick();
            game.Plugin.Pops.Tick(scene.Dt);
        };
        return scene;
    }

    /// <summary> As a looping emote goes on: as fast as the round has it, and only slower while it comes and after. "Out": all the way out with each stroke. </summary>
    private static void Strokes(PlayedScene scene, bool on, float hertz = 1.25f, bool outToo = false)
    {
        var (turns, middle, far) = (0f, outToo ? 0.21f : 0.12f, outToo ? 0.11f : 0.03f);
        scene.GamePart = !on ? null : () =>
        {
            turns += hertz * scene.State.Now.Speed * scene.Dt;
            scene.Brio.Character.Place(new Vector3(0f, 0.05f, middle + far * MathF.Sin(2f * MathF.PI * turns)), 180f, 1f);
        };
    }

    private static void MomentRound(Action<string, bool> check)
    {
        using var scene = StrokingScene();
        var did = MoodlesForEach(scene.Game);
        var saves = 0;
        scene.Game.Config.Saved += () => saves++;
        scene.Run(2f);
        check($"a round: nothing comes before it begins ({string.Join(" ", did)})", did.Count == 0);

        // In, held still, and only then to and fro.
        scene.Together();
        scene.Run(3f);
        check($"a round: in, and no more than that while nothing moves ({string.Join(" ", did)})", did.SequenceEqual(["+Vagina"]));
        Strokes(scene, true);
        scene.Run(5f);
        check($"a round: thrusting starts with the second stroke ({string.Join(" ", did)})", did.SequenceEqual(["+Vagina", "+Thrusting"]));
        scene.Service.View.Climax?.Invoke();
        scene.Until(() => scene.State.Now.Phase == IntimatePhase.Climax, 20f);
        scene.Run(1f);
        check($"a round: the lead-up, then the climax in its place ({string.Join(" ", did)})", did.SequenceEqual(["+Vagina", "+Thrusting", "+Close", "-Close", "+Climax"]));
        scene.Until(() => scene.State.Now.Phase == IntimatePhase.After, 20f);
        scene.Run(Climax.AgainAfter + 10f);
        check($"a round: resting after, still in, and no thrusting any more, though the loop goes on slowly ({string.Join(" ", did)})", Came(did) == "Vagina Thrusting Close Climax Resting" && Went(did) == "Close Thrusting Climax");
        check($"a round: the settings are written for what goes on, and not for what goes off ({saves} times)", saves == 5);

        // Again, and the other opening: what goes on goes on.
        did.Clear();
        scene.Service.View.Again?.Invoke();
        scene.Run(6f);
        check($"a round: Again, and it is thrusting once more ({string.Join(" ", did)})", did.SequenceEqual(["-Resting", "+Thrusting"]) || did.SequenceEqual(["+Thrusting", "-Resting"]));
        did.Clear();
        scene.Service.View.PickSocket?.Invoke(Entwine.Intimate.IntimateBridge.IndexOf(SocketPick.Anus));
        scene.Run(6f);

        check($"a round: from the vagina to the anus, one ends as the other begins ({string.Join(" ", did)})", did.SequenceEqual(["-Vagina", "+Anus"]));
        did.Clear();
        scene.Service.View.PickSocket?.Invoke(Entwine.Intimate.IntimateBridge.IndexOf(SocketPick.Outside));
        scene.Run(6f);
        check($"a round: Outside, and it is pulled out ({string.Join(" ", did)})", Came(did) == "PulledOut" && Went(did).Split(' ').Order().SequenceEqual(["Anus", "Thrusting"]));
        scene.Service.View.PickSocket?.Invoke(Entwine.Intimate.IntimateBridge.IndexOf(SocketPick.Vagina));
        scene.Run(6f);
        did.Clear();

        // Pulled out to cum: until the two go on.
        scene.Service.View.PickFinish?.Invoke(true);
        scene.Service.View.Climax?.Invoke();
        scene.Until(() => scene.State.Now.Phase == IntimatePhase.After, 30f);
        scene.Run(3f);
        check($"a round: pulled out to cum ({string.Join(" ", did)})", Came(did) == "Close PulledOut Climax Resting" && Went(did).Split(' ').Order().SequenceEqual(["Climax", "Close", "Thrusting", "Vagina"]));
        did.Clear();
        Strokes(scene, false);
        scene.Away();
        scene.Until(() => !scene.State.Active, 30f);
        scene.Run(2f);
        check($"a round: over, and none of them is left ({string.Join(" ", did)}; {scene.Game.Moodles.On.Count} on, {scene.Game.Config.MomentMoodles!.Count} written down)",
            did.Count == 2 && did.All(one => one[0] == '-') && scene.Game.Moodles.On.Count == 0 && scene.Game.Config.MomentMoodles.Count == 0);
    }

    /// <summary> Strokes that go all the way out, at the slowest pace and through the climax and the rest: what is out for longer and longer is one moment. </summary>
    private static void MomentSlow(Action<string, bool> check)
    {
        using var scene = StrokingScene(away: false);
        var did = MoodlesForEach(scene.Game);
        Strokes(scene, true, outToo: true);
        var (most, outFor) = (0f, 0f);
        scene.GamePart += () =>
        {
            outFor = scene.In ? 0f : outFor + scene.Dt;
            most = MathF.Max(most, outFor);
        };
        scene.Run(6f);
        for (var i = 0; i < 3; i++)
            scene.Service.View.Slower?.Invoke();
        scene.Run(12f);
        var slowest = scene.State.Now.Speed;
        scene.Service.View.Climax?.Invoke();
        scene.Until(() => scene.State.Now.Phase == IntimatePhase.After, 30f);
        scene.Run(12f);
        check($"slow strokes all the way out: in the vagina once, from the first one to the rest ({string.Join(" ", did)}; {slowest:F2} of the speed, out for {most:F1} s at the most)",
            most > MomentWatch.Ends && slowest < 0.45f && did.Count(one => one is "+Vagina" or "-Vagina") == 1 && Came(did) == "Vagina Thrusting Close Climax Resting");
    }

    /// <summary> The user ends the round with the cross, and the emote goes on: nothing of it is left, until the two were apart. </summary>
    private static void MomentCross(Action<string, bool> check)
    {
        using var scene = StrokingScene();
        var (game, did) = (scene.Game, MoodlesForEach(scene.Game));
        scene.Brio.Member.FromCompanion = false;
        scene.Mine.Member.FromCompanion = true;
        game.LogIn("Brio Two");
        game.Assign();
        Strokes(scene, true);
        scene.Run(6f);
        scene.Service.View.Climax?.Invoke();
        scene.Until(() => scene.State.Now.Phase == IntimatePhase.After, 30f);
        scene.Run(Climax.AgainAfter + 1f);
        scene.Service.View.Again?.Invoke();
        scene.Run(6f);
        var before = game.Plugin.Pops.On;
        did.Clear();
        scene.Service.View.Leave?.Invoke();
        scene.Run(MomentWatch.Ends + 0.1f);
        var (after, at) = (game.Plugin.Pops.On, string.Join(" ", did));
        scene.Run(10f);
        check($"the cross: with the emote still going on only Full is left, and nothing comes back ({before}, then {after}: {at}; later {string.Join(" ", did)})",
            before == (When.Vagina | When.Thrusting | When.Full) && after == When.Full && scene.In && Came(did).Length == 0 && !scene.State.Active);
        did.Clear();
        Strokes(scene, false);
        scene.Away();
        scene.Run(4f);
        Strokes(scene, true);
        scene.Run(6f);
        check($"the cross: apart for a moment and in again, it begins anew ({string.Join(" ", did)})", did.SequenceEqual(["+Vagina", "+Thrusting"]) && scene.State.Active);
    }

    /// <summary> The user is the one it goes into: the same places count, and what stays in them. </summary>
    private static void MomentReceives(Action<string, bool> check)
    {
        using var scene = StrokingScene();
        var game = scene.Game;
        scene.Brio.Member.FromCompanion = false;
        scene.Mine.Member.FromCompanion = true;
        game.LogIn("Brio Two");
        game.Assign();
        var did = MoodlesForEach(game);
        Strokes(scene, true);
        scene.Run(6f);
        check($"receiving: the same places count, and thrusting ({string.Join(" ", did)}; gives {scene.State.Gives})", did.SequenceEqual(["+Vagina", "+Thrusting"]) && scene.State is { Active: true, Gives: false });
        scene.Service.View.Climax?.Invoke();
        scene.Until(() => scene.State.Now.Phase == IntimatePhase.After, 30f);
        scene.Run(2f);
        check($"receiving: full from the climax on ({string.Join(" ", did)})", Came(did) is "Vagina Thrusting Close Climax Full Resting" or "Vagina Thrusting Close Full Climax Resting");
        did.Clear();
        Strokes(scene, false);
        scene.Away();
        scene.Until(() => !scene.State.Active, 30f);
        scene.Run(2f);
        check($"receiving: full outlasts the round ({string.Join(" ", did)})", Went(did).Split(' ').Order().SequenceEqual(["Resting", "Vagina"]) && game.Moodles.On.Count == 1);
        game.Plugin.Cum.Clean(all: false);
        scene.Run(2f);
        check($"receiving: until nothing is left in there ({string.Join(" ", did)})", did[^1] == "-Full" && game.Moodles.On.Count == 0);
    }

    /// <summary> Every way in which it ends in the middle; and effects beside those of keys. </summary>
    private static void MomentLetsGo(Action<string, bool> check, string mods)
    {
        using var scene = StrokingScene();
        var (game, config, pops) = (scene.Game, scene.Game.Config, scene.Game.Plugin.Pops);
        game.PopMods = mods;
        var did = MoodlesForEach(game);
        var glow = new KeyPop { Kind = KeyPopKind.Effect, Mod = "Party pack", Path = "vfx/made_up/warm_glow.avfx", Title = "Warm glow" };
        config.MomentPops!["Thrusting"] = glow;
        Strokes(scene, true);
        var shown = game.PopOut.Out;

        // What is read aside has its time.
        bool Waits(Func<bool> so, float seconds)
        {
            for (var i = 0; i < seconds * 20f && !so(); i++)
            {
                scene.Run(0.05f);
                System.Threading.Thread.Sleep(2);
            }

            return so();
        }

        var came = Waits(() => shown.Count == 1, 10f);
        check($"effects: thrusting shows its effect, once ({shown.Count} shown)", came && did.SequenceEqual(["+Vagina"]) && config.HasUnsaved());
        var key = pops.Add(glow)!;
        pops.Press(key.Id);
        check($"effects: the same one by a key is there beside it ({shown.Count})", Waits(() => shown.Count == 2, 5f));

        // Strokes stop and go on while the effect is still there.
        Strokes(scene, false);
        scene.Together();
        var stops = Waits(() => (pops.On & When.Thrusting) == 0, 6f);
        Strokes(scene, true, 2f);
        var again = Waits(() => (pops.On & When.Thrusting) != 0, 4f);
        check($"effects: thrusting stops and starts while the effect is still there, and it does not begin anew ({shown.Count} shown)", stops && again && shown.Count == 2);

        void Ends(string how, Action off, Action on)
        {
            Waits(() => game.Plugin.Deformer.Pops.Count == 0, 12f);
            shown.Clear();
            Strokes(scene, false);
            scene.Together();
            Waits(() => (pops.On & When.Thrusting) == 0, 8f);
            Strokes(scene, true);
            var ready = Waits(() => shown.Count == 1 && game.Moodles.On.Count == 1, 10f);
            did.Clear();
            off();
            scene.Run(0.05f);
            var gone = string.Join(" ", did);
            on();
            var returns = Waits(() => (pops.On & When.Vagina) != 0, 10f);
            check($"{how}: its moodle goes at once ({gone}; {ready}), and comes back ({returns})", ready && gone == "-Vagina" && returns && game.Moodles.On.Count == 1);
        }

        Ends("the page off", () => config.MomentPopsOn = false, () => config.MomentPopsOn = true);
        Ends("Entwine off", () => config.Enabled = false, () => config.Enabled = true);
        Ends("adult content off", () => config.AdultContent = false, () => config.AdultContent = true);
        var picks = config.MomentPops;
        Ends("every pick cleared", () => config.MomentPops = [], () => config.MomentPops = picks);

        // Between two zones nobody can be asked: it goes as soon as they are back.
        did.Clear();
        game.PopsAway = true;
        scene.Run(2f);
        var asked = did.Count;
        game.PopsAway = false;
        scene.Run(0.05f);
        check($"another zone: nothing is asked on the way, and then it goes ({asked}, {string.Join(" ", did)})", asked == 0 && did.SequenceEqual(["-Vagina"]));
        Waits(() => game.Moodles.On.Count == 1, 5f);
        did.Clear();
        pops.TakeOff();
        check($"unloading: all of it goes ({string.Join(" ", did)})", did.SequenceEqual(["-Vagina"]) && game.Moodles.On.Count == 0 && config.MomentMoodles!.Count == 0);

        // The game went down in the middle of it: the next start reads the settings, and nothing goes on any more.
        Waits(() => game.Moodles.On.Count == 1, 5f);
        var left = (Configuration)OpProbe.DeserializeLikeDalamud(OpProbe.SerializeLikeDalamud(config))!;
        left.Prepare();
        var inFile = left.MomentMoodles!.Count;
        (config.MomentMoodles, config.MomentPops) = (left.MomentMoodles, []);
        did.Clear();
        new PopService(game.Plugin, game.Moodles, Path.Combine(mods, "none"), () => null, _ => null, _ => false) { Away = () => false }.Tick(scene.Dt);
        check($"after a crash: the next start takes off what was on ({inFile} in the file, {string.Join(" ", did)})", inFile == 1 && did.SequenceEqual(["-Vagina"]) && game.Moodles.On.Count == 0);

        // By the user's own hand: on before, and a key in the middle.
        scene.Run(0.1f);
        config.MomentPops = picks;
        game.Moodles.On.Add(picks["Vagina"].Moodle);
        did.Clear();
        scene.Run(2f);
        var there = (pops.On & When.Vagina) != 0;
        config.MomentPops = [];
        scene.Run(0.5f);
        check($"by hand: one that was on already is left alone ({did.Count}; its moment came: {there})", there && did.Count == 0 && game.Moodles.On.Count == 1);
        game.Moodles.On.Clear();
        config.MomentPops = picks;
        scene.Run(1f);
        var own = pops.Add(KeyPop.Of(picks["Vagina"].Moodle, "Mine"))!;
        pops.Press(own.Id);
        var off = game.Moodles.On.Count == 0;
        scene.Run(1f);
        off &= game.Moodles.On.Count == 0;
        pops.Press(own.Id);
        did.Clear();
        config.MomentPops = [];
        scene.Run(0.5f);
        check($"by hand: a key takes it off in the middle, and what the key puts on stays after ({off}, {did.Count})", off && did.Count == 0 && game.Moodles.On.Count == 1);

        // What cannot be done, twice: no toast for it, and one line in the log.
        var log = new List<string>();
        void Hear(string line) => log.Add(line);
        FileLog.Heard += Hear;
        game.Moodles.On.Clear();
        (game.Moodles.Takes, config.MomentPops) = (false, new() { ["Vagina"] = picks["Vagina"], ["Thrusting"] = new KeyPop { Kind = KeyPopKind.Effect, Mod = "Gone", Path = glow.Path, Title = "Gone glow" } });
        bool Again()
        {
            Strokes(scene, false);
            scene.Away();
            scene.Run(3f);
            var gone = (pops.On & (When.Vagina | When.Thrusting)) == 0;
            Strokes(scene, true);
            var comes = Waits(() => (pops.On & When.Vagina) != 0 && (pops.On & When.Thrusting) != 0, 8f);
            Waits(() => false, 1f);
            return gone && comes;
        }

        var times = (Again() ? 1 : 0) + (Again() ? 1 : 0);
        FileLog.Heard -= Hear;
        var said = game.Plugin.Toasts.All.Select(toast => toast.Message).ToList();
        int Lines(string what) => log.Count(line => line.Contains(what, StringComparison.Ordinal));
        check($"what cannot be done makes no toast, and is one line in the log ({Lines("did not take it")}, {Lines(PopShow.ModGone)}; came {times} times; toasts: {string.Join(" ", said)})",
            times == 2 && Lines("In the vagina: Moodles did not take it") == 1 && Lines("did not take it") == 1 && Lines(PopShow.ModGone) == 1 && !said.Exists(one => one.Contains("did not take it", StringComparison.Ordinal) || one.Contains(PopShow.ModGone, StringComparison.Ordinal)));

        // The row says why, until it goes on again or something else is picked.
        var tip = RowTip(game, "In the vagina");
        check($"what cannot be done is said on its row (\"{tip}\"; {pops.WhyNot("Thrusting")})",
            tip.Contains(PopService.NotTaken, StringComparison.Ordinal) && RowTip(game, "Thrusting starts").Contains(PopShow.ModGone, StringComparison.Ordinal) && pops.WhyNot("Climax").Length == 0);
        var has = game.Moodles.Has;
        game.Moodles.Has = [];
        var (came2, gone) = (Again(), pops.WhyNot("Vagina"));
        (game.Moodles.Has, game.Moodles.Takes) = (has, true);
        var (came3, fine) = (Again(), pops.WhyNot("Vagina"));
        pops.Pick("Thrusting", glow);
        check($"...one that is gone from Moodles says that, and what is mended says nothing (\"{gone}\", then \"{fine}\")", came2 && came3 && gone == PopService.MoodleGone && fine.Length == 0 && pops.WhyNot("Thrusting").Length == 0);
        config.MomentPops = [];
        scene.Run(0.1f);

        // A body that takes no part comes near: nothing of it is shown to anybody.
        config.MomentPops = picks;
        scene.Run(1f);
        did.Clear();
        scene.Cleo.Member.Runtime.NoAdult = true;
        scene.Cleo.Character.Place(new Vector3(0.6f, 0f, 0.2f), 270f, 1f);
        scene.Run(2f);
        check($"with a body near that takes no part all of it goes ({string.Join(" ", did)})", did.SequenceEqual(["-Vagina"]) && game.Moodles.On.Count == 0);
    }

    /// <summary> What the tooltip says on a row of the page, with the mouse on its button. </summary>
    private static string RowTip(FakeGame game, string row)
    {
        var main = new MainWindow(game.Plugin);
        main.Show(MainWindow.Tab.Intimate);
        PagesOf(main).Intimate.Open = Topic.Moments;
        var walk = new Walker(510, 700);
        var hand = new PopHand(walk, main, new Vector2(470, 660));
        hand.Frames(8);
        walk.Screen.MoveMouse(hand.See().Find(one => one.What == $"row {row}").At);
        hand.Frames(3);
        walk.Done();
        return HelpLine.Seen;
    }

    // ---- an animation of the Animations tab ----

    private static void MomentAnimation(Action<string, bool> check, string root)
    {
        foreach (var mode in new[] { true, false })
        {
            using var scene = new AnimScene(root);
            var (game, intimate) = (scene.Game, scene.Game.Plugin.Intimate);
            var name = mode ? "an animation" : "an animation with intimate mode off";
            game.Config.IntimateMode = mode;

            // As it comes, it stands still until a place is picked.
            game.Config.AnimPauses = mode;
            var did = MoodlesForEach(game);
            scene.Each = () => game.Plugin.Pops.Tick(AnimScene.Dt);
            scene.Run(1f);
            var plays = scene.Click(AnimJoined);
            if (mode)
            {
                scene.Run(3f);
                check($"{name}: while it stands still and waits for a place nothing comes ({string.Join(" ", did)}; waits {scene.Layer.Paused})", plays && scene.Layer.Paused && did.Count == 0);
                intimate.View.PickSocket?.Invoke(Entwine.Intimate.IntimateBridge.IndexOf(SocketPick.Vagina));
                intimate.Window.IsOpen = false;
            }

            scene.Run(8f);
            check($"{name}: in and thrusting, with its menu closed ({string.Join(" ", did)}; round {intimate.State.Active})", plays && did.SequenceEqual(["+Vagina", "+Thrusting"]) && intimate.State.Active == mode);
            if (mode)
            {
                intimate.View.Climax?.Invoke();
                scene.Until(() => intimate.State.Now.Phase == IntimatePhase.After && scene.Layer.Rests, 2400);
                scene.Run(5f);
                check($"{name}: the lead-up, the climax with its last thrust, and the rest after ({string.Join(" ", did)})", Came(did) == "Vagina Thrusting Close Climax Resting" && Went(did) == "Close Thrusting Climax");

                // The round is left, and the animation goes on by itself.
                did.Clear();
                intimate.Leave();
                scene.Run(6f);
                check($"{name}: the round left, it goes on thrusting without one ({string.Join(" ", did)})", did.Contains("-Resting") && did.Contains("+Thrusting") && game.Moodles.On.Count == 2 && !intimate.State.Active);
            }

            did.Clear();
            scene.Service.Stop();
            scene.Run(6f);
            check($"{name}: stopped, and both go ({string.Join(" ", did)})", did.Order().SequenceEqual(["-Thrusting", "-Vagina"]) && game.Moodles.On.Count == 0);
        }
    }

    // ---- a floating friend ----

    private static void MomentFriend(Action<string, bool> check, string folder)
    {
        var model = FriendChecks.Cumming(folder);
        using (var g = FriendChecks.Made(OwnModels.Id, OrbiterPlace.Mouth, model, FakeCharacter.Soft(Vector3.Zero, 0f)))
        {
            var did = MoodlesForEach(g.Game);
            g.Service.Summon();
            g.Run(1f);
            g.Game.Command("intimate");
            g.Until(() =>
            {
                g.Game.Plugin.Pops.Tick(FriendGame.Dt);
                return false;
            }, 15f);
            check($"a floating friend in the mouth counts as one there ({string.Join(" ", did)})", did.SequenceEqual(["+Mouth", "+Thrusting"]));
        }

        foreach (var pulls in new[] { false, true })
        {
            using var g = FriendChecks.Made(OwnModels.Id, OrbiterPlace.Vagina, model);
            g.Game.Config.Orbiter!.PullOut = pulls;
            var did = MoodlesForEach(g.Game);
            g.Service.Summon();
            bool Until(Func<bool> so, float seconds) => g.Until(() =>
            {
                g.Game.Plugin.Pops.Tick(FriendGame.Dt);
                return so();
            }, seconds);

            Until(() => false, 1f);
            g.Game.Command("intimate");
            var state = g.Game.Plugin.Intimate.State;
            Until(() => state.Touch.Does == SoloHand.Friend, 20f);
            Until(() => false, 8f);
            check($"a floating friend{(pulls ? " that pulls out" : string.Empty)}: in and thrusting ({string.Join(" ", did)})", did.SequenceEqual(["+Vagina", "+Thrusting"]));
            did.Clear();
            g.Game.Plugin.Intimate.View.Climax?.Invoke();
            Until(() => state.Now.Phase == IntimatePhase.After, 30f);
            Until(() => false, 4f);

            // Its last stroke before the climax is a long one: about then thrusting is over, and does not come back.
            check($"a floating friend{(pulls ? " that pulls out" : string.Empty)}: through the climax ({string.Join(" ", did)})",
                did.Remove("-Thrusting") && string.Join(" ", did) == (pulls ? "+Close -Close +Climax +PulledOut -Vagina -Climax +Resting -PulledOut +Vagina" : "+Close -Close +Climax +Full -Climax +Resting"));
        }

        // One with a pull-out that the user sent out again, in the middle of it or in the lead-up: it is not that one that comes now.
        foreach (var leads in new[] { false, true })
        {
            using var g = FriendChecks.Made(OwnModels.Id, OrbiterPlace.Vagina, model);
            g.Game.Config.Orbiter!.PullOut = true;
            var did = MoodlesForEach(g.Game);
            g.Service.Summon();
            bool Until(Func<bool> so, float seconds) => g.Until(() =>
            {
                g.Game.Plugin.Pops.Tick(FriendGame.Dt);
                return so();
            }, seconds);

            Until(() => false, 1f);
            g.Game.Command("intimate");
            var state = g.Game.Plugin.Intimate.State;
            Until(() => did.Contains("+Thrusting"), 20f);
            void Press() => g.Game.Plugin.Intimate.View.Climax?.Invoke();
            if (leads)
                Press();
            Until(() => false, 1.5f);
            var (_, goesIn) = g.Group.Toggle(OrbiterPlace.Vagina);
            if (!leads)
            {
                Until(() => did.Contains("-Vagina"), 10f);
                Press();
            }

            Until(() => state.Now.Phase == IntimatePhase.After, 30f);
            Until(() => false, 2f);
            check($"a floating friend sent out again {(leads ? "in the lead-up" : "before the climax")} is not pulled out by it ({string.Join(" ", did)})", !goesIn && Came(did) == "Vagina Thrusting Close Climax Resting");
        }
    }
}
