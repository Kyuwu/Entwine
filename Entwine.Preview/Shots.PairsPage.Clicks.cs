using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using Entwine.Pairing;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> What a click does on the Pairs page: the list that keeps its order, every kind of person in it, and what is picked for them. </summary>
internal static partial class Shots
{
    /// <summary> The Pairs page in one window that stays open from click to click, and what it wrote down of itself last. </summary>
    private sealed class PairsHand
    {
        public readonly PairsEvening Evening;
        public readonly SettingsWindow Page;
        public readonly PairRig Rig;
        public readonly SettingsWindow.PairsSeen Now = new();

        public PairsHand(PairsEvening evening, bool tab = false)
        {
            Evening = evening;
            (var window, Page) = PairsWindow(evening.Game, tab);
            SettingsWindow.PairsNow = Now;
            Rig = new PairRig(window, tab ? new Vector2(470f, 660f) : new Vector2(800f, 580f));
        }

        private Configuration Config => Evening.Config;

        /// <summary> What the card shows, and of whom. </summary>
        public string Card => $"{Now.View} {SettingsWindow.PersonPageSeen?.Name ?? Now.Title}";

        /// <summary> The names of the list, without questions and requests. </summary>
        public string[] Names => [.. Now.Rows.Where(row => row.Group is "Here" or "Away" or "Your pairs").Select(row => row.Name)];

        public (string Name, string Group, bool Here, string Sign, Vector2 At) Row(string name) => Now.Rows.First(row => row.Name == name);

        public bool Has(string name, string group) => Now.Rows.Exists(row => row.Name == name && row.Group == group);

        /// <summary> A click on a name, once the list is turned so far that it is there. </summary>
        public void Pick(string name) => PressList(() => Row(name).At);

        /// <summary> The same for the pill that puts the list in order, the magnifier, and Add a friend. </summary>
        public void PressList(string what) => PressList(() => Now.At[what]);

        private void PressList(Func<Vector2> at)
        {
            for (var turns = 0; turns < 40 && at().Y is < 170f or > 560f; turns++)
                Rig.Wheel(new Vector2(at().X, 400f), at().Y > 560f ? -1f : 1f);
            Rig.Click(at());
        }

        /// <summary> A click on something of the card or the head, once what came by itself takes clicks. </summary>
        public void Press(string what)
        {
            Ready();
            Rig.Click(Now.At[what]);
        }

        public void Ready()
        {
            Put(Page, "cardSince", 0L);
            Rig.Frames(1);
        }

        /// <summary> The words that really stand on the card, or in the list. </summary>
        public string Said(bool list = false) => string.Join(" ", Rig.Words().Where(run => !run.Sign && run.Shows && run.Window.Contains("/pair", StringComparison.Ordinal)
            && run.Window.Contains("/pairlist_", StringComparison.Ordinal) == list).Select(run => run.Text));

        /// <summary> Where these words stand, for what has no place of its own written down. </summary>
        public Vector2 Word(string text) => Rig.Words().First(run => run.Text == text && run.Shows).Middle;

        /// <summary> What is said under the mouse there. </summary>
        public string Hint(Vector2 at)
        {
            Rig.Hover(at);
            var said = string.Join(" ", Rig.Words().Where(run => run.Window.Contains("Tooltip", StringComparison.Ordinal)).Select(run => run.Text));
            Rig.Away();
            return said;
        }

        /// <summary> All that is picked for anybody, each under whom it is for, to see afterwards for whom something changed. </summary>
        public Dictionary<string, string> Picks()
        {
            var all = (Config.PairRules ?? []).ToDictionary(rule => $"{rule.Mine}|{rule.Identity}", rule => $"{rule.Own} {rule.Close} {rule.Cum} {rule.NoPlays} {rule.PausedUntil}");
            foreach (var link in Config.Links ?? [])
                all[$"{link.Mine}|{link.Identity}"] = $"{all.GetValueOrDefault($"{link.Mine}|{link.Identity}")} {link.Yes} {link.AsksAgain}";
            return all;
        }

        public string[] ChangedSince(Dictionary<string, string> before)
        {
            var now = Picks();
            return [.. now.Keys.Union(before.Keys).Where(who => now.GetValueOrDefault(who) != before.GetValueOrDefault(who))];
        }
    }

    private static readonly (string Name, Action<Action<string, bool>> Run)[] PairsClicks =
    [
        ("clicks-list", PairsListClicks), ("clicks-who", PairsWhoClicks), ("clicks-picks", PairsPickClicks), ("clicks-asking", PairsAskingClicks), ("clicks-cog", PairsCogClicks),
        ("clicks-head", PairsHeadChecks), ("clicks-first", PairsFirstClicks), ("clicks-outside", PairsOutsideClicks), ("clicks-everyday", PairsEverydayClicks), ("clicks-frames", PairsFrames),
        ("clicks-twice", PairsTwiceClicks), ("clicks-alone", PairsAloneClicks), ("clicks-turn", PairsTurnClicks), ("clicks-reach", PairsReachClicks), ("clicks-still", PairsStillClicks), ("clicks-widths", PairsTurnLooks),
        ("clicks-older", PairsOlderClicks), ("clicks-shorter", PairsShorterClicks), ("clicks-again", PairsAgainClicks), ("clicks-truer", PairsTruerClicks),
        ("clicks-found", PairsFoundClicks), ("clicks-verify", PairsVerifyClicks), ("clicks-chance", PairsChance),
    ];

    /// <summary> Every click on the page; ENTWINE_STATE=clicks for all of them, or one of the names above. Returns how many of the checks failed. </summary>
    private static int PairsPageClicks()
    {
        var (passed, failed) = (0, 0);
        var say = Environment.GetEnvironmentVariable("ENTWINE_SAY") == "1";
        void Check(string name, bool ok)
        {
            (passed, failed) = ok ? (passed + 1, failed) : (passed, failed + 1);
            if (say || !ok)
                Console.WriteLine($"{(ok ? "ok  " : "FAIL")}  pairs page: {name}");
        }

        foreach (var (name, run) in PairsClicks)
        {
            if (!Wanted(name))
                continue;
            run(Check);
            PairRig.Done();
            SettingsWindow.PairsNow = null;
        }

        if (passed + failed > 0)
            Console.WriteLine($"the Pairs page, clicked through: {passed} passed, {failed} failed");
        return failed;
    }

    /// <summary> Everybody stands there once and keeps their place, whoever comes and goes meanwhile. </summary>
    private static void PairsListClicks(Action<string, bool> check)
    {
        var evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
        var (game, pairing, config) = (evening.Game, evening.Pairing, evening.Config);
        var hand = new PairsHand(evening);
        var (rig, now) = (hand.Rig, hand.Now);

        check($"by itself the first one who is here is on the card ({hand.Card}), and the page itself has nothing to scroll", hand.Card == "Somebody Mira Sol" && rig.Scroll("settings").Most == 0f);
        var names = hand.Names;
        check($"everybody stands there once: here first, then away from A to Z ({string.Join(", ", names)})", names.Length == 25 && names.Distinct().Count() == 25 && names.Skip(7).SequenceEqual(names.Skip(7).Order(StringComparer.Ordinal)));
        check($"by asking, by a sync plugin or just met, it is one list: first the pairs, then the ones met with 18+ on ({string.Join(", ", names.Take(7))})",
            names.Take(7).SequenceEqual(["Mira Sol", "Tali Moon", "Zara Vale", "Lena Fair", "Sana Wren", "Bastian Overlongname", "Oro Finch"]) && now.Rows.Take(7).All(row => row is { Group: "Here", Here: true }));
        check($"the words on it are the ones drawn, with how many there are (\"{string.Join(" ", hand.Said(list: true).Split(' ').Take(4))}\")", hand.Said(list: true).StartsWith("Here 7 Mira Sol", StringComparison.Ordinal) && hand.Said(list: true).Contains("Away 18", StringComparison.Ordinal));
        check($"a sign stands only where something is different ({string.Join(", ", now.Rows.Where(row => row.Sign.Length > 0).Select(row => $"{row.Name} {row.Sign}"))})",
            now.Rows.Where(row => row.Sign.Length > 0).Select(row => $"{row.Name} {row.Sign}").SequenceEqual(["Lena Fair 18+", "Sana Wren 18+", "Kio Aster pause"]));

        // Under the mouse is the rest of it.
        var (tali, zara, sana, oro) = (hand.Hint(hand.Row("Tali Moon").At), hand.Hint(hand.Row("Ana Brook").At), hand.Hint(hand.Row("Sana Wren").At), hand.Hint(hand.Row("Oro Finch").At));
        check($"under the mouse: whole name, world, how things stand, and how they came (\"{tali}\"; \"{zara}\"; \"{sana}\"; \"{oro}\")",
            tali.StartsWith("Tali Moon, Phoenix Here.", StringComparison.Ordinal) && tali.EndsWith("Came through your sync plugin.", StringComparison.Ordinal) && zara.StartsWith("Ana Brook, Phoenix", StringComparison.Ordinal) && !zara.Contains("sync plugin", StringComparison.Ordinal)
            && sana.Contains("18+ is on for you both", StringComparison.Ordinal) && oro.Contains("Just met", StringComparison.Ordinal) && !oro.Contains("18+", StringComparison.Ordinal));

        hand.Pick("Nym Tavi");
        var nym = hand.Hint(hand.Row("Nym Tavi").At);
        hand.Pick("Wren Hollis");
        var wren = hand.Hint(hand.Row("Wren Hollis").At);
        check($"...and what is picked for them alone, or for whom of the user's characters they count (\"{nym}\"; \"{wren}\")", nym.EndsWith("As friends, everyday animations just start", StringComparison.Ordinal) && wren.Contains("Paired as Nara. It counts while you play them.", StringComparison.Ordinal));
        hand.Pick("Tali Moon");
        check($"a click on a name shows them ({hand.Card})", hand.Card == "Somebody Tali Moon");

        // The list is in order by itself for a moment after a switch, but not after that.
        hand.Press("switch");
        check($"with pairing off all of them stand under one title, from A to Z ({hand.Names.Length})", now.Rows.Count == 21 && now.Rows.All(row => row is { Group: "Your pairs", Here: false }) && hand.Names.SequenceEqual(hand.Names.Order(StringComparer.Ordinal))
            && hand.Said(list: true).StartsWith("Your pairs 21", StringComparison.Ordinal));
        hand.Press("switch");
        evening.Tick(() => pairing.LightsHere.Count == 4 && pairing.NamesHere.Count == 7);
        rig.Frames(3);
        check($"switched on again they are back where they were, without a click ({string.Join(", ", hand.Names.Take(7))})", hand.Names.SequenceEqual(names));
        Thread.Sleep(5100);
        rig.Frames(3);
        var order = hand.Names;
        var places = now.Rows.Select(row => row.At).ToList();
        evening.Leave("Tali Moon", "Oro Finch");
        evening.Comes("Ana Brook");
        evening.Tick(() => pairing.NamesHere.Contains("Ana Brook"));
        rig.Frames(3);
        check($"two leave and one comes: every name is where it was, Tali and Oro in grey, Ana lit ({hand.Row("Tali Moon").Here}, {hand.Row("Oro Finch").Here}, {hand.Row("Ana Brook").Here})",
            hand.Names.SequenceEqual(order) && now.Rows.Select(row => row.At).SequenceEqual(places) && !hand.Row("Tali Moon").Here && !hand.Row("Oro Finch").Here && hand.Row("Ana Brook") is { Here: true, Group: "Away" });
        evening.Meet(["June Ash"], []);
        rig.Frames(3);
        var more = hand.Said(list: true).Contains("Show 2 more", StringComparison.Ordinal);
        check($"somebody met meanwhile is counted, and stands nowhere yet ({more})", more && hand.Names.SequenceEqual(order));
        hand.PressList("more");
        check($"Show 2 more puts the list in order ({string.Join(", ", hand.Names.Take(7))})",
            hand.Names.Take(7).SequenceEqual(["Ana Brook", "Mira Sol", "Zara Vale", "Lena Fair", "Sana Wren", "Bastian Overlongname", "June Ash"]) && !hand.Names.Contains("Oro Finch") && !now.At.ContainsKey("more") && hand.Row("Tali Moon").Group == "Away" && hand.Names.Distinct().Count() == hand.Names.Length);

        // They ended it, and are met through Anyone near: once, as just met. Paired with on another character too: once, as for this one.
        evening.EndsAndMeets("Zara Vale");
        game.Paired("Mira Sol", 42, "Phoenix", mine: PairCrypto.Identity("Nara Vale", FakeGame.HomeWorld));
        game.PairingTick();
        rig.Frames(3);
        hand.Pick("Zara Vale");
        check($"a pair the other side ended who is met again stands there once, as just met ({hand.Names.Count(name => name == "Zara Vale")}, \"{now.Text}\")", hand.Names.Count(name => name == "Zara Vale") == 1 && now.Text.StartsWith("Paired until you part", StringComparison.Ordinal) && SettingsWindow.PersonPageSeen == null);
        hand.Pick("Mira Sol");
        check($"one paired with on two characters stands there once, as for the one played ({hand.Names.Count(name => name == "Mira Sol")}, {SettingsWindow.PersonPageSeen?.Pill})", hand.Names.Count(name => name == "Mira Sol") == 1 && SettingsWindow.PersonPageSeen is { Name: "Mira Sol", Pill: not "other character" });

        var nara = config.Links!.Last(link => link.Name == "Mira Sol");
        hand.Page.ShowPerson(nara.Mine, nara.Identity);
        rig.Frames(3);
        rig.Click(rig.Bar("close").At[1]);
        check($"...and opened as the other one's, a pick is for that one alone (\"{SettingsWindow.PersonPageSeen?.First}\")", SettingsWindow.PersonPageSeen is { Name: "Mira Sol", Pill: "other character" }
            && PairRules.For(config, nara.Mine, nara.Identity).Close == PairClose.Friends && PairRules.For(config, game.Identity, nara.Identity).Close == PairClose.All);

        // The box that finds a name.
        hand.PressList("find");
        rig.Type("or");
        check($"the magnifier turns into a box: typed \"or\", it leaves who has that in their name ({string.Join(", ", hand.Names)})", hand.Names.SequenceEqual(["Cael Dorn", "Ida Lorne", "Jory Pell", "Lior Vance", "Orla Quill", "Sorin Blake"]) && !now.At.ContainsKey("find"));
        rig.Erase(2);
        rig.Type("odin");
        check($"...and it goes by world too ({string.Join(", ", hand.Names)})", hand.Names.SequenceEqual(["Maren Holt", "Runa Frey"]));
        rig.Type("x");
        check($"...and says when there is nobody (\"{hand.Said(list: true)}\")", hand.Names.Length == 0 && hand.Said(list: true).Contains("Nobody found.", StringComparison.Ordinal));
        rig.Erase(5);
        rig.Click(new Vector2(600f, 560f));
        check("left empty it folds away, and all are there again", now.At.ContainsKey("find") && hand.Names.Length == 25);
        evening.Done();

        // As a tab there is less room: a number alone, and no pill.
        var tab = new PairsHand(evening, tab: true);
        Put(tab.Page, "namesSettle", 0L);
        evening.Leave("Ana Brook");
        tab.Rig.Frames(3);
        evening.Comes("Cael Dorn", 56, "Lich");
        evening.Tick(() => pairing.NamesHere.Contains("Cael Dorn"));
        tab.Rig.Frames(3);
        check($"as a tab the one who came is a +1, and nobody has a pill beside the name (\"{string.Join(" ", tab.Said(list: true).Split(' ').Take(8))}\")", tab.Said(list: true).Contains("+1", StringComparison.Ordinal) && tab.Now.Rows.All(row => row.Sign != "18+") && !tab.Said(list: true).Contains("18+", StringComparison.Ordinal));

        var few = new PairsHand(new PairsEvening(PairStage.ByHand, away: false));
        check($"with three pairs there is nothing to look for, and no magnifier ({string.Join(", ", few.Names)})", few.Names.Length == 3 && !few.Now.At.ContainsKey("find"));
    }

    /// <summary> A click on each kind of person shows what there is to know and to do about them. </summary>
    private static void PairsWhoClicks(Action<string, bool> check)
    {
        var evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
        var (game, pairing, config) = (evening.Game, evening.Pairing, evening.Config);
        evening.Finds("Pia Snow", asks: true);
        evening.Finds("Otis Crane", asks: false);
        var hand = new PairsHand(evening);
        var (rig, now) = (hand.Rig, hand.Now);
        bool Bars() => rig.HasBar("close") && rig.HasBar("plays") && rig.HasBar("cum");

        hand.Pick("Zara Vale");
        check($"a pair who is here: the three bars, Pause and the bin ({hand.Card})", hand.Card == "Somebody Zara Vale" && Bars() && SettingsWindow.PersonPageSeen is { Pill: "Ready" or "sent" or "received", PauseAt.X: > 0f, BinAt.X: > 0f });
        hand.Pick("Cael Dorn");
        check($"a pair who is away: the same ({hand.Card}, {SettingsWindow.PersonPageSeen?.Pill})", hand.Card == "Somebody Cael Dorn" && Bars() && SettingsWindow.PersonPageSeen is { Pill: "Not nearby" });
        hand.Pick("Wren Hollis");
        check($"a pair of another character says for whom it counts (\"{SettingsWindow.PersonPageSeen?.First}\")", hand.Card == "Somebody Wren Hollis" && Bars() && SettingsWindow.PersonPageSeen is { First: "Paired as Nara. It counts while you play them." });
        hand.Pick("Kio Aster");
        check($"a paused pair has Resume in the place of Pause (\"{SettingsWindow.PersonPageSeen?.First}\")", SettingsWindow.PersonPageSeen is { Name: "Kio Aster", Paused: true } && hand.Said().Contains("Resume", StringComparison.Ordinal) && rig.Bar("close").Still);

        // What somebody met gets is told as it is: with 18+ on for both all a pair gets, else what is for everybody.
        hand.Pick("Lena Fair");
        var (lena, title) = (now.Text, hand.Said());
        hand.Pick("Oro Finch");
        check($"somebody met with 18+ on gets what a pair gets, and it says so (\"{lena}\")", title.Contains("18+ on", StringComparison.Ordinal) && lena.Contains("18+ is on for you both, so they get what your pairs get", StringComparison.Ordinal) && lena.Contains("They can't start animations with you", StringComparison.Ordinal));
        check($"somebody met without it: companions, dances, a hug and hands, and nothing of 18+ (\"{now.Text}\")", hand.Card == "Somebody Oro Finch" && !hand.Said().Contains("18+ on", StringComparison.Ordinal) && now.Text.Contains("No kisses, nothing 18+.", StringComparison.Ordinal) && now.At.ContainsKey("Ask to pair") && now.At.ContainsKey("Keep away") && !Bars());
        pairing.Pick(string.Empty, string.Empty, rule => rule.Close = PairClose.HandsOff);
        rig.Frames(3);
        check($"...and with everyone else on Hands off there is no hug or touch in it (\"{now.Text}\")", now.Text.Contains("No hugs and no touch, as you picked Hands off for everyone else.", StringComparison.Ordinal));
        pairing.Pick(string.Empty, string.Empty, rule => rule.Close = PairClose.All);
        hand.Pick("Lena Fair");
        evening.Leave("Lena Fair");
        rig.Frames(3);
        var requests = pairing.Session;
        hand.Press("Ask to pair");
        check($"somebody met who left stays on the card and in the list, and can't be asked (\"{now.Text}\")", hand.Card == "Somebody Lena Fair" && now.Text.StartsWith("Not near you any more.", StringComparison.Ordinal) && hand.Has("Lena Fair", "Here") && !now.At.ContainsKey("Keep away") && pairing.Session == requests);

        // Nothing of theirs comes for half a minute.
        evening.Meet(["Ivy Marsh"], [], "Ivy Marsh");
        ((Dictionary<string, long>)typeof(PairService).GetField("silentLights", AnyOf)!.GetValue(pairing)!)[PairCrypto.Identity("Ivy Marsh", 42)] = 0;
        rig.Frames(3);
        hand.PressList("more");
        hand.Pick("Ivy Marsh");
        check($"of one who sends nothing it says so, and how to go on (\"{now.Text}\")", now.Text == "They share nothing with you now. You can ask them to pair.");

        // Two who only let themselves be found.
        hand.Pick("Pia Snow");
        var (pia, asks) = (now.Text, now.At.ContainsKey("Ask to pair"));
        hand.Pick("Otis Crane");
        hand.Press("Ask to pair");
        check($"somebody who can be found: that they have Entwine, and Ask to pair (\"{pia}\"); one who takes no requests can't be asked, and it says why (\"{now.Text}\")",
            pia == "Has Entwine too. Not paired with you." && asks && !now.At.ContainsKey("Keep away") && now.Text.EndsWith("Otis lets nobody ask them.", StringComparison.Ordinal) && pairing.Session == null);
        var hint = hand.Hint(hand.Row("Pia Snow").At);
        check($"their row says it under the mouse (\"{hint}\")", hint.StartsWith("Pia Snow, Phoenix Has Entwine.", StringComparison.Ordinal));

        // Add a friend, and whoever is clicked in the game.
        hand.PressList("add");
        check($"Add a friend says how it is done (\"{now.Text}\")", hand.Card == "Add Add a friend" && now.Text.StartsWith("Click them in the game, then ask them here.", StringComparison.Ordinal));
        game.Target = evening.Comes("Kit Harrow", FakeGame.HomeWorld, FakeGame.HomeWorldName);
        rig.Frames(3);
        check($"clicked in the game, their name stands on that row and on the card ({hand.Card})", hand.Has("Kit Harrow", "Add") && hand.Card == "Add Kit Harrow" && now.At.ContainsKey("Ask to pair"));
        var picks = pairing.Session;
        game.Target = pairing.Me();
        rig.Frames(3);
        hand.Press("Ask to pair");
        check($"clicked on yourself it says so, and asks nobody (\"{now.Text}\")", now.Text.StartsWith("That is you.", StringComparison.Ordinal) && pairing.Session == picks && hand.Has("Add a friend", "Add"));
        game.Target = game.Players.First(player => player.Name == "Mira Sol");
        rig.Frames(3);
        hand.Press("Ask to pair");
        check($"a pair who is clicked is paired already (\"{now.Text}\")", now.Text.Contains("Mira Sol are paired already", StringComparison.Ordinal) && pairing.Session == picks);
        pairing.Pause(evening.Link("Mira Sol").Mine, evening.Link("Mira Sol").Identity, null);
        rig.Frames(3);
        var paused = now.Text;
        hand.Press("Resume");
        check($"one you paused is to be resumed first, with the button for it (\"{paused}\")", paused.StartsWith("You paused Mira. Resume first.", StringComparison.Ordinal) && !pairing.IsPaused(evening.Link("Mira Sol").Identity));

        // As many pairs as fit.
        for (var i = config.Links!.Count; i < PairService.MaxLinks; i++)
            game.Paired($"Pair {i:00} Test", 42, "Phoenix");
        game.Target = game.Players.First(player => player.Name == "Kit Harrow");
        rig.Frames(3);
        hand.Press("Ask to pair");
        check($"with 48 pairs nobody can be asked, and it says so (\"{now.Text}\")", now.Text.StartsWith("You have 48 pairs", StringComparison.Ordinal) && pairing.Session == picks);
        game.Target = null;
        config.AcceptPairRequests = false;
        rig.Frames(3);
        var shut = SettingsWindow.RequestsOffShown && hand.Said().Contains("Friends can't ask you now.", StringComparison.Ordinal);
        hand.Press("Let them ask");
        check($"while nobody may ask the user it is said there, with the way to let them ({shut})", shut && config.AcceptPairRequests && !SettingsWindow.RequestsOffShown);
        evening.Done();
    }

    /// <summary> What is picked goes to whoever is on the card and to nobody else; pausing, removing and keeping away, and the way back from each. </summary>
    private static void PairsPickClicks(Action<string, bool> check)
    {
        var evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
        var (game, pairing, config) = (evening.Game, evening.Pairing, evening.Config);
        var hand = new PairsHand(evening);
        var (rig, now) = (hand.Rig, hand.Now);

        var wrong = new List<string>();
        foreach (var name in new[] { "Tali Moon", "Cael Dorn", "Wren Hollis", "Mira Sol", string.Empty })
        {
            if (name.Length > 0)
                hand.Pick(name);
            else
                hand.Page.ShowPerson(string.Empty, string.Empty);
            rig.Frames(2);
            var who = name.Length > 0 ? $"{evening.Link(name).Mine}|{evening.Link(name).Identity}" : "|";
            foreach (var (bar, stop) in new[] { ("cum", 2), ("plays", 0), ("close", 1), ("close", 3), ("plays", 1) })
            {
                var before = hand.Picks();
                var had = rig.Bar(bar).Picked;
                rig.Click(rig.Bar(bar).At[stop]);
                if (had == stop || rig.Bar(bar).Picked != stop || hand.ChangedSince(before) is not [var changed] || changed != who)
                    wrong.Add($"{name} {bar} {stop} ({had} to {rig.Bar(bar).Picked}, {string.Join(", ", hand.ChangedSince(before))})");
            }
        }

        check($"a stop pressed counts for whoever is on the card, and changes nothing for anybody else, for four people and everyone else ({(wrong.Count == 0 ? "25 presses" : string.Join("; ", wrong))})", wrong.Count == 0);

        // Paused and resumed, at one and the same place.
        hand.Pick("Tali Moon");
        var (row, pause) = (hand.Row("Tali Moon").At, SettingsWindow.PersonPageSeen!.PauseAt);
        var picked = hand.Picks();
        rig.Click(pause);
        game.PairingTick();
        rig.Frames(3);
        var toast = game.Plugin.Toasts.All[^1];
        check($"Pause pauses them until the user resumes, with a word on it (\"{toast.Title}\"), and the row stays where it is with a sign ({hand.Row("Tali Moon").Sign})",
            pairing.IsPaused(evening.Link("Tali Moon").Identity) && toast.Title == "Tali is paused" && hand.Row("Tali Moon") is { Sign: "pause", Group: "Here" } still && still.At == row && SettingsWindow.PersonPageSeen is { Paused: true });
        check($"...Resume stands in the same place ({pause}, {SettingsWindow.PersonPageSeen!.PauseAt})", SettingsWindow.PersonPageSeen.PauseAt == pause);
        rig.Click(pause);
        game.PairingTick();
        rig.Frames(3);
        check($"...and all is as it was then ({string.Join(", ", hand.ChangedSince(picked))})", hand.ChangedSince(picked).Length == 0 && hand.Row("Tali Moon").Sign.Length == 0 && hand.Row("Tali Moon").At == row);

        // Removed, and back: the same pair with its choices.
        var nym = evening.Link("Nym Tavi");
        var order = hand.Names;
        picked = hand.Picks();
        hand.Pick("Nym Tavi");
        hand.Press("bin");
        var asked = (config.Links!.Contains(nym), SettingsWindow.PersonPageSeen?.First);
        hand.Pick("Cael Dorn");
        hand.Pick("Nym Tavi");
        hand.Press("bin");
        var again = config.Links!.Contains(nym);
        Put(hand.Page, "removeArmedAt", Environment.TickCount64 - 5000);
        rig.Frames(2);
        hand.Press("bin");
        var late = config.Links!.Contains(nym);
        hand.Press("bin");
        check($"the bin asks once ({asked}), anew after a look at somebody else ({again}) and after a while ({late}); then they are off the list and kept away ({hand.Card})",
            asked == (true, "Click again to remove Nym.") && again && late && !config.Links!.Contains(nym) && hand.Card == "Gone Nym is removed" && !hand.Names.Contains("Nym Tavi") && pairing.KeptAway is [{ Why: KeptWhy.Removed } kept] && kept.Identity == nym.Identity);
        check($"...and the card says both (\"{hand.Said()}\")", hand.Said().Contains("And kept away, so they don't come back by themselves.", StringComparison.Ordinal));
        game.PairingTick();
        rig.Frames(3);
        hand.Press("Undo");
        check($"Undo brings the very same pair back, with what was picked, at its place in the list ({hand.Card}, {string.Join(", ", hand.ChangedSince(picked))})",
            config.Links!.Contains(nym) && !pairing.IsKeptAway(nym.Identity) && hand.ChangedSince(picked).Length == 0 && hand.Card == "Somebody Nym Tavi" && hand.Names.SequenceEqual(order) && PairRules.For(config, nym.Mine, nym.Identity).Close == PairClose.Friends && nym.Yes == PairPlays.Everyday);

        // Somebody just met sent away, and back.
        hand.Pick("Sana Wren");
        hand.Press("Keep away");
        var sana = PairCrypto.Identity("Sana Wren", 42);
        var sent = (hand.Card, hand.Names.Contains("Sana Wren"), pairing.IsKeptAway(sana), pairing.KeptAway is [{ Why: KeptWhy.SentAway }]);
        check($"Keep away sends somebody just met off, and says where they are ({sent}; \"{now.Text}\")", sent == ("Gone Sana is kept away", false, true, true) && now.Text == "You find them under Kept away, behind the cog.");
        evening.Tick(() => pairing.LightsHere.Count == 3);
        hand.Press("Undo");
        evening.Tick(() => pairing.LightsHere.Exists(one => one.Link.Name == "Sana Wren"));
        rig.Frames(3);
        check($"...and Undo lets them back, at their place ({pairing.IsKeptAway(sana)}, {hand.Row("Sana Wren").Group})", !pairing.IsKeptAway(sana) && hand.Row("Sana Wren").Group == "Here" && !now.At.ContainsKey("more"));

        // Something else picked: the way back is under Kept away then, for each of them apart.
        hand.Pick("Oro Finch");
        hand.Press("Keep away");
        hand.Pick("Cael Dorn");
        hand.Press("bin");
        hand.Press("bin");
        hand.Pick("Tali Moon");
        rig.Frames(5);
        check($"it is said until something else is picked ({hand.Card}), and does not come back", hand.Card == "Somebody Tali Moon");
        hand.Press("cog");
        var door = hand.Said().Contains("Kept away 2 people", StringComparison.Ordinal);
        hand.Press("Kept away");
        var list = now.Rows.Where(one => one.Group == "Kept").Select(one => $"{one.Name}: {one.Sign}").ToList();
        hand.Ready();
        rig.Click(now.Rows.First(one => one is { Name: "Oro Finch", Group: "Kept" }).At);
        check($"Kept away has them with the reason, the latest first ({string.Join(", ", list)}), and Let back is for one of them alone ({string.Join(", ", pairing.KeptAway.Select(one => one.Identity))})",
            door && list.SequenceEqual(["Cael Dorn: Removed", "Oro Finch: You sent them away"]) && pairing.KeptAway is [var left] && left.Identity.StartsWith("Cael Dorn", StringComparison.Ordinal) && hand.Card == "Kept Kept away");
        rig.Click(now.Rows.First(one => one.Group == "Kept").At);
        check($"...and with the last one let back it says that there is nobody (\"{hand.Said()}\")", pairing.KeptAway.Count == 0 && hand.Said().EndsWith("Nobody.", StringComparison.Ordinal));
        evening.Done();

        // A pair that came apart: asked anew from here, once they are near.
        var other = new PairsEvening(PairStage.ByHand, away: false);
        hand = new PairsHand(other);
        other.Ends("Zara Vale");
        hand.Rig.Frames(3);
        hand.Pick("Zara Vale");
        var broken = (hand.Row("Zara Vale").Sign, SettingsWindow.PersonPageSeen!.First, hand.Now.At.ContainsKey("Ask to pair"));
        check($"a pair they ended: a warning in the list, the reason on the card, and Ask to pair in the place of Pause ({broken})", broken is { Item1: "warning", Item3: true } && broken.First.StartsWith("They share nothing with you", StringComparison.Ordinal));
        other.Leave("Zara Vale");
        hand.Rig.Frames(3);
        var why = hand.Hint(hand.Now.At["Ask to pair"]);
        hand.Press("Ask to pair");
        check($"...while they are not near it can't be pressed, and says why (\"{why}\")", other.Pairing.Session == null && why.Contains("not near you", StringComparison.Ordinal));
        var zara = other.Comes("Zara Vale", FakeGame.HomeWorld, FakeGame.HomeWorldName);
        other.Tick(() => other.Pairing.SeenHere(zara.Identity) != null || other.Pairing.NearbyOf(zara.Identity) != null);
        hand.Rig.Frames(3);
        hand.Press("Ask to pair");
        check($"...near again it asks them ({hand.Card})", other.Pairing.Session?.Theirs == zara.Identity && hand.Card == "Running Asked Zara");
        other.Agrees(zara);
        hand.Rig.Frames(3);
        check($"...and once they say yes the two are a pair again, one on the list ({hand.Card}, {string.Join(", ", hand.Names)})", hand.Card == "Paired You and Zara are paired" && hand.Names.Count(one => one == "Zara Vale") == 1 && hand.Row("Zara Vale").Sign.Length == 0);

        // The server does not take what the user has on: that is no reason to pair anew.
        other.Game.Mailbox.PutAnswer = static (kind, _) => kind == MailKind.Box ? PutResult.Refused : null;
        var mira = other.Link("Mira Sol");
        other.Pairing.Pick(mira.Mine, mira.Identity, rule => rule.Cum = PairCum.Body);
        other.Tick(() => other.Pairing.StatusOf(mira).Problem.Length > 0);
        hand.Pick("Mira Sol");
        var said = SettingsWindow.PersonPageSeen!.First;
        check($"while the server does not take it the card says so (\"{said}\"), with Pause as ever and nobody to ask anew", hand.Row("Mira Sol").Sign == "warning" && said.Contains(PairSync.NotTaken, StringComparison.Ordinal) && !hand.Now.At.ContainsKey("Ask to pair") && hand.Said().Contains("Pause", StringComparison.Ordinal));
        other.Game.Mailbox.PutAnswer = null;
        other.Done();
    }
}
