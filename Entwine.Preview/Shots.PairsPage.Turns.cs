using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using Entwine.Pairing;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> How the Pairs page behaves while more than one thing goes on: double clicks, what the user turned away from, a page without a list, and who is clicked in the game. </summary>
internal static partial class Shots
{
    private static string StepsOf(PairsHand hand) => string.Join(", ", hand.Now.Rows.Where(row => row.Group == "Step").Select(row => row.Here ? "done" : row.Sign.Length > 0 ? row.Sign : "later"));

    private static string[] Going(PairsHand hand) => [.. hand.Now.Rows.Where(row => row.Group is "Asks" or "Asked" or "Failed").Select(row => row.Sign)];

    /// <summary> Another page and this one again, as somebody goes through the settings. </summary>
    private static void Reopen(PairsHand hand)
    {
        hand.Page.Show(SettingsWindow.Page.General);
        hand.Rig.Frames(6);
        hand.Page.Show(SettingsWindow.Page.Pairs);
        hand.Rig.Frames(4);
    }

    /// <summary> A button that puts another card in its place: the second click of a double click may not press what lies there now. </summary>
    private static void PairsTwiceClicks(Action<string, bool> check)
    {
        foreach (var tab in new[] { false, true })
        {
            var where = tab ? "as a tab" : "in the settings";
            var evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
            var (game, pairing, config) = (evening.Game, evening.Pairing, evening.Config);
            var hand = new PairsHand(evening, tab);
            var rig = hand.Rig;
            void Twice(Vector2 at)
            {
                rig.Click(at, stays: true);
                rig.Click(at, stays: true);
            }

            // Undo after both ways to be rid of somebody.
            foreach (var (name, how) in new[] { ("Tali Moon", "bin"), ("Sana Wren", "Keep away") })
            {
                hand.Pick(name);
                var picks = hand.Picks();
                hand.Press(how);
                if (how == "bin")
                    hand.Press(how);
                evening.Tick(() => !pairing.LightsHere.Exists(light => light.Link.Name == name));
                rig.Frames(3);
                hand.Ready();
                Twice(hand.Now.At["Undo"]);
                check($"{where}: a double click on Undo after {(how == "bin" ? "Remove" : how)} brings {name} back and picks nothing for anybody ({hand.Card}, {string.Join(", ", hand.ChangedSince(picks))})",
                    hand.Card.EndsWith(name, StringComparison.Ordinal) && hand.ChangedSince(picks).Length == 0 && !pairing.IsKeptAway(PairCrypto.Identity(name, 42)));
                rig.Away();
            }

            // What came after the first click takes clicks again a moment later.
            hand.Pick("Tali Moon");
            hand.Press("bin");
            hand.Press("bin");
            rig.Frames(3);
            hand.Ready();
            rig.Click(hand.Now.At["Undo"]);
            Thread.Sleep(520);
            rig.Frames(1);
            var before = hand.Picks();
            rig.Click(rig.Bar("close").At[1]);
            check($"{where}: half a second later the card takes clicks ({string.Join(", ", hand.ChangedSince(before))})", hand.ChangedSince(before).Length == 1);

            // The doors behind the cog, and the way back.
            config.AutoPairSkip = [.. Enumerable.Range(0, 9).Select(i => PairCrypto.Identity($"Kept Number{i}", 42))];
            config.EveryoneSkip = [.. config.AutoPairSkip];
            var slips = new List<string>();
            foreach (var door in new[] { "What everyone else may do", "Kept away", "What others can see" })
            {
                foreach (var aside in new[] { 0f, tab ? 110f : 165f })
                {
                    hand.Page.ShowPairList();
                    rig.Frames(2);
                    rig.Click(hand.Now.At["cog"]);
                    before = hand.Picks();
                    Twice(hand.Now.At[door] + new Vector2(aside, 0f));
                    if (hand.Card.StartsWith("How", StringComparison.Ordinal) || hand.ChangedSince(before).Length > 0 || config.AutoPairSkip.Count != 9)
                        slips.Add($"{door} {aside}: {hand.Card}, {string.Join(", ", hand.ChangedSince(before))}, {config.AutoPairSkip.Count} kept away");
                    rig.Away();
                }
            }

            check($"{where}: a double click on a door behind the cog opens it, and presses nothing there ({(slips.Count == 0 ? "three doors" : string.Join("; ", slips))})", slips.Count == 0);
            hand.Page.ShowPairList();
            (config.AutoPairSkip, config.EveryoneSkip) = ([], []);

            // Paired, and on to what they may do.
            var kit = evening.Comes("Kit Harrow", FakeGame.HomeWorld, FakeGame.HomeWorldName);
            pairing.Ask(kit);
            evening.Agrees(kit);
            rig.Frames(4);
            hand.Ready();
            before = hand.Picks();
            Twice(hand.Now.At["What Kit may do"]);
            check($"{where}: a double click on What Kit may do shows it, and picks nothing ({hand.Card}, {string.Join(", ", hand.ChangedSince(before))})", hand.Card == "Somebody Kit Harrow" && hand.ChangedSince(before).Length == 0);
            rig.Away();

            // A name is clicked on purpose: their card takes a click at once.
            rig.Click(hand.Row("Mira Sol").At);
            rig.Click(rig.Bar("close").At[1]);
            check($"{where}: a click on a name shows a card that takes clicks at once ({string.Join(", ", hand.ChangedSince(before))})", hand.ChangedSince(before) is [var mira] && mira.EndsWith("Mira Sol@42", StringComparison.Ordinal));
            rig.Click(hand.Now.At["cog"]);
            rig.Click(hand.Now.At["Others may ask me"]);
            check($"{where}: and the cog too", !config.AcceptPairRequests);
            evening.Done();
        }

        // A question that takes the place of the first page comes by itself as well.
        var first = new PairsEvening(PairStage.ByHand, near: false, away: false);
        first.Config.Links = [];
        first.Tick(() => true);
        var alone = new PairsHand(first);
        first.Asks(first.Comes("Nia Rowe", 56, "Lich"));
        alone.Rig.Frames(3);
        alone.Rig.Click(alone.Now.At["Decline"]);
        check($"a question in the place of the first page takes no click at once either ({first.Pairing.Requests.Count} still asks)", first.Pairing.Requests.Count == 1);
        first.Done();
    }

    /// <summary> With nobody in the list: the first page stays, with the way back from what was just done, and with who asks. </summary>
    private static void PairsAloneClicks(Action<string, bool> check)
    {
        var evening = new PairsEvening(PairStage.ByHand, near: false, away: false);
        var (game, pairing, config) = (evening.Game, evening.Pairing, evening.Config);
        config.Links = [];
        game.Paired("Kit Harrow", 42, "Phoenix");
        evening.Tick(() => true);
        var hand = new PairsHand(evening);
        var (rig, now) = (hand.Rig, hand.Now);
        bool Has(string what) => now.At.ContainsKey(what);
        void Remove()
        {
            hand.Press("bin");
            hand.Press("bin");
            rig.Frames(3);
        }

        Remove();
        check($"the only pair removed: the steps stay, with one line above them and Undo ({StepsOf(hand)}; \"{hand.Said(list: true)}\")", StepsOf(hand) == "done, now, later" && Has("Undo") && hand.Said(list: true).Contains("Kit is removed", StringComparison.Ordinal));
        var steps = now.Rows.Where(row => row.Group == "Step").Select(row => row.At).ToList();
        game.Target = evening.Comes("Nia Rowe", 56, "Lich");
        evening.Tick(() => true);
        rig.Frames(3);
        check($"...and a friend clicked in the game can be asked there ({StepsOf(hand)})", StepsOf(hand) == "done, done, now" && Has("Ask Nia Rowe") && Has("Undo"));
        game.Target = null;
        Reopen(hand);
        check($"...and opened anew it is not said again (\"{hand.Said(list: true)}\")", !Has("Undo") && StepsOf(hand) == "done, now, later" && !hand.Said(list: true).Contains("removed", StringComparison.Ordinal));
        check("...with the steps where they were", now.Rows.Where(row => row.Group == "Step").Select(row => row.At).SequenceEqual(steps));

        // Undo from there.
        game.Paired("Kit Harrow", 42, "Phoenix");
        pairing.LetBack(PairCrypto.Identity("Kit Harrow", 42));
        rig.Frames(3);
        Remove();
        if (Has("Undo"))
            hand.Press("Undo");
        check($"Undo there brings the list back ({hand.Card})", hand.Card == "Somebody Kit Harrow" && hand.Names.SequenceEqual(["Kit Harrow"]));

        // The last pair removed while somebody asks whom the user turned away from.
        var stop = evening.Asks(game.Players.First(player => player.Name == "Nia Rowe"));
        rig.Frames(3);
        hand.Pick("Kit Harrow");
        Remove();
        check($"the last pair removed while somebody asks: the steps, the way back and the question are all there ({string.Join(", ", Going(hand))}; {StepsOf(hand)})", Going(hand).SequenceEqual(["Nia asks"]) && Has("Undo") && StepsOf(hand).Length > 0);
        hand.Ready();
        if (Going(hand).Length > 0)
            rig.Click(hand.Row("Nia Rowe").At);
        hand.Press("Decline");
        rig.Frames(3);
        check($"...and after a no to the question the way back still is (\"{hand.Said(list: true)}\")", Has("Undo") && StepsOf(hand).Length > 0 && Going(hand).Length == 0);
        stop.Cancel();
        evening.Done();

        // A no to the very first question of a sync plugin.
        evening = new PairsEvening(PairStage.AutoAsk, near: false, away: false);
        (pairing, evening.Config.Links) = (evening.Pairing, []);
        evening.Tick(() => true);
        hand = new PairsHand(evening);
        (rig, now) = (hand.Rig, hand.Now);
        evening.Synced("Ivy Dunn");
        rig.Frames(3);
        hand.Press("Keep away");
        rig.Frames(3);
        check($"a no to the very first question: the steps, and the way back from it ({StepsOf(hand)}; \"{hand.Said(list: true)}\")", StepsOf(hand) == "done, now, later" && Has("Undo") && hand.Said(list: true).Contains("Ivy is kept away", StringComparison.Ordinal));
        hand.Press("Undo");
        evening.Tick(() => pairing.Requests.Count == 1);
        rig.Frames(3);
        check($"...which brings the question back ({hand.Card})", hand.Card == "Asks Ivy Dunn");
        evening.Done();

        // The cog and back while somebody asks, and while a request runs.
        evening = new PairsEvening(PairStage.ByHand, near: false, away: false);
        (game, pairing, evening.Config.Links) = (evening.Game, evening.Pairing, []);
        evening.Tick(() => true);
        hand = new PairsHand(evening);
        (rig, now) = (hand.Rig, hand.Now);
        evening.Asks(evening.Comes("Nia Rowe", 56, "Lich"));
        rig.Frames(3);
        rig.Click(now.At["cog"]);
        rig.Click(now.At["cog"]);
        rig.Frames(3);
        var (rows, there) = (Going(hand), StepsOf(hand));
        if (rows.Length > 0)
            rig.Click(hand.Row("Nia Rowe").At);
        check($"a question turned away from with the cog has its row above the steps ({string.Join(", ", rows)}; {there}), and that leads back to it ({hand.Card})", rows.SequenceEqual(["Nia asks"]) && there == "done, now, later" && hand.Card == "Asks Nia Rowe");
        pairing.Ignore(pairing.Requests[0].Identity);
        game.Target = evening.Comes("Kit Harrow", FakeGame.HomeWorld, FakeGame.HomeWorldName);
        evening.Tick(() => pairing.Requests.Count == 0);
        rig.Frames(3);
        hand.Press("Ask Kit Harrow");
        rig.Frames(3);
        rig.Click(now.At["cog"]);
        rig.Click(now.At["cog"]);
        rig.Frames(3);
        (rows, there) = (Going(hand), StepsOf(hand));
        if (rows.Length > 0)
            rig.Click(hand.Row("Kit Harrow").At);
        check($"...and so has a request of the user's own ({string.Join(", ", rows)}; {there}; {hand.Card})", rows.SequenceEqual(["Asked Kit"]) && there.Length > 0 && hand.Card == "Running Asked Kit" && Has("Cancel"));
        hand.Press("Cancel");
        game.Target = null;

        // Friends who can't ask, and the step that comes on again.
        evening.Config.AcceptPairRequests = false;
        rig.Frames(3);
        var (shown, off) = (SettingsWindow.RequestsOffShown, hand.Said(list: true).Contains("Friends can't ask you now.", StringComparison.Ordinal));
        if (Has("Let them ask"))
            hand.Press("Let them ask");
        check($"with no pairs yet it is said too that friends can't ask, with the way to let them ({shown}, {off})", shown && off && evening.Config.AcceptPairRequests && !SettingsWindow.RequestsOffShown && StepsOf(hand).Length > 0);
        foreach (var (stage, hint, open) in new[] { (PairStage.ByHand, "You pair by asking then.", false), (PairStage.AutoAsk, "On again: with synced people too, as before.", false), (PairStage.Everyone, "On again: with anyone near, as before.", true) })
        {
            pairing.SetStage(stage);
            evening.Tick(() => true);
            rig.Frames(3);

            // Turn off takes no click right after Turn on: that is the second one of a double click.
            Thread.Sleep(520);
            hand.Press("switch");
            var said = hand.Hint(now.At["switch"]);
            var plain = hand.Said(list: true).Contains("public", StringComparison.OrdinalIgnoreCase);
            hand.Press("switch");
            check($"with no pairs Turn on says the step that comes on ({stage}: \"{said}\"), and with Anyone near the page says that it is public ({plain})", said == hint && plain == open && evening.Config.Stage == stage);
        }

        // The first one met stands in the list at once, and it stays when they walk off.
        pairing.SetStage(PairStage.Everyone);
        evening.Leave("Nia Rowe", "Kit Harrow");
        rig.Frames(3);
        Thread.Sleep(5100);
        Reopen(hand);
        there = StepsOf(hand);
        evening.Meet(["Lena Fair"], []);
        rig.Frames(3);
        check($"the first one met stands in the list at once ({there}; {string.Join(", ", hand.Names)}; {hand.Card})", there.Length > 0 && hand.Names.SequenceEqual(["Lena Fair"]) && hand.Row("Lena Fair").Here && !Has("more") && hand.Card == "Somebody Lena Fair");
        evening.Leave("Lena Fair");
        rig.Frames(3);
        check($"...and once they walked off the page does not turn over ({string.Join(", ", hand.Names)}; \"{StepsOf(hand)}\")", hand.Names.SequenceEqual(["Lena Fair"]) && !hand.Row("Lena Fair").Here && StepsOf(hand).Length == 0);
        evening.Meet(["Oro Finch"], []);
        rig.Frames(3);
        check($"...and the next one is there at once too ({string.Join(", ", hand.Names)})", hand.Names.Contains("Oro Finch") && !Has("more"));
        evening.Done();
    }

    /// <summary> A click on a name or the cog turns away from everything that goes on; what is new comes by itself, and in the order that helps. </summary>
    private static void PairsTurnClicks(Action<string, bool> check)
    {
        var evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
        var (game, pairing) = (evening.Game, evening.Pairing);
        var hand = new PairsHand(evening);
        var (rig, now) = (hand.Rig, hand.Now);
        evening.Asks(evening.Comes("Nia Rowe", 56, "Lich"));
        Thread.Sleep(20);
        evening.Asks(evening.Comes("Theo Lindqvist"));
        rig.Frames(4);
        var two = hand.Card;
        hand.Pick("Zara Vale");
        rig.Frames(4);
        check($"two ask ({two}): one click on a name shows that one ({hand.Card}), and both keep their rows ({string.Join(", ", Going(hand))})", two == "Asks Nia Rowe" && hand.Card == "Somebody Zara Vale" && Going(hand).SequenceEqual(["Nia asks", "Theo asks"]));
        evening.Asks(evening.Comes("Rhea Dusk"));
        rig.Frames(4);
        var third = hand.Card;
        rig.Click(now.At["cog"]);
        rig.Frames(4);
        check($"a third one who asks then comes by themselves ({third}), and one press on the cog turns away from all three ({hand.Card})", third == "Asks Rhea Dusk" && hand.Card == "How How you pair" && Going(hand).Length == 3);

        // Among several the user picks one: that one stays, and after the answer the others come.
        evening.Asks(evening.Comes("Ari Stone"));
        rig.Frames(4);
        var fourth = hand.Card;
        Thread.Sleep(20);
        evening.Asks(evening.Comes("Bo Marsh"));
        rig.Frames(4);
        rig.Click(hand.Row("Bo Marsh").At);
        rig.Frames(6);
        var picked = hand.Card;
        hand.Press("Decline");
        rig.Frames(4);
        check($"a click on the row of one who asks shows them and stays ({fourth}, {picked}); after the answer the one before comes back ({hand.Card})", fourth == "Asks Ari Stone" && picked == "Asks Bo Marsh" && hand.Card == "Asks Ari Stone");
        evening.Done();

        // An own request and a question.
        evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
        (game, pairing) = (evening.Game, evening.Pairing);
        hand = new PairsHand(evening);
        (rig, now) = (hand.Rig, hand.Now);
        hand.Pick("Oro Finch");
        hand.Press("Ask to pair");
        rig.Frames(3);
        evening.Asks(evening.Comes("Nia Rowe", 56, "Lich"));
        rig.Frames(4);
        hand.Pick("Zara Vale");
        rig.Frames(4);
        check($"the same with a request of the user's own and a question ({hand.Card}; {string.Join(", ", Going(hand))})", hand.Card == "Somebody Zara Vale" && Going(hand).SequenceEqual(["Nia asks", "Asked Oro"]));
        pairing.CancelPairing();
        evening.Done();

        // Removed, and then somebody else is paired with.
        evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
        (game, pairing) = (evening.Game, evening.Pairing);
        hand = new PairsHand(evening);
        (rig, now) = (hand.Rig, hand.Now);
        hand.Pick("Tali Moon");
        hand.Press("bin");
        hand.Press("bin");
        rig.Away();
        rig.Frames(3);
        var gone = hand.Card;
        var nia = evening.Comes("Nia Rowe", 56, "Lich");
        evening.Asks(nia);
        rig.Frames(4);
        hand.Press("Accept");
        rig.Frames(3);
        evening.Tick(() => pairing.IsPaired(nia.Identity));
        rig.Frames(5);
        check($"removed ({gone}), then somebody else accepted: the card says that ({hand.Card})", gone == "Gone Tali is removed" && hand.Card == "Paired You and Nia are paired");
        hand.Pick("Cael Dorn");
        hand.Press("bin");
        hand.Press("bin");
        rig.Frames(3);
        gone = hand.Card;
        Reopen(hand);
        check($"opened anew the page does not begin with who was removed ({gone}; {hand.Card})", gone == "Gone Cael is removed" && hand.Card.StartsWith("Somebody", StringComparison.Ordinal) && !now.At.ContainsKey("Undo"));

        // One removed while a question waits for the mouse to leave the card.
        hand.Pick("Dara Finn");
        rig.Hover(new Vector2(620f, 560f));
        evening.Asks(evening.Comes("Theo Lindqvist"));
        rig.Frames(3);
        hand.Ready();
        rig.Click(now.At["bin"], stays: true);
        rig.Click(now.At["bin"], stays: true);
        rig.Frames(3);
        gone = hand.Card;
        rig.Away();
        rig.Frames(3);
        check($"removed while a question waits: first the way back ({gone}), and off the card the question ({hand.Card})", gone == "Gone Dara is removed" && hand.Card == "Asks Theo Lindqvist");
        hand.Press("Decline");
        rig.Frames(3);
        check($"...and after that the way back again ({hand.Card})", hand.Card == "Gone Dara is removed");
        evening.Done();

        // A request that did not work, and then a question.
        evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
        (game, pairing) = (evening.Game, evening.Pairing);
        hand = new PairsHand(evening);
        (rig, now) = (hand.Rig, hand.Now);
        pairing.Ask(game.Players.First(player => player.Name == "Oro Finch"));
        evening.Fails("No answer from Oro Finch. Maybe pairing is off for them, or they let nobody ask.");
        rig.Frames(4);
        var failed = hand.Card;
        Thread.Sleep(20);
        evening.Asks(evening.Comes("Nia Rowe", 56, "Lich"));
        rig.Frames(4);
        check($"a question after one that did not work ({failed}) goes before it ({hand.Card}), and that keeps its row ({string.Join(", ", Going(hand))})", failed == "Failed Pairing with Oro did not work" && hand.Card == "Asks Nia Rowe" && Going(hand).SequenceEqual(["Nia asks", "Oro: did not work"]));
        if (now.Rows.Exists(row => row.Group == "Failed"))
            rig.Click(now.Rows.First(row => row.Group == "Failed").At);
        rig.Frames(5);
        var again = hand.Card;
        hand.Press("OK");
        rig.Frames(4);
        check($"...which leads back to it and stays ({again}); after OK the question is there ({hand.Card})", again == failed && hand.Card == "Asks Nia Rowe" && pairing.Session == null);
        evening.Done();

        // A question over a card behind the cog, and a second one while the first is accepted.
        evening = new PairsEvening(PairStage.ByHand, away: false);
        (game, pairing) = (evening.Game, evening.Pairing);
        hand = new PairsHand(evening);
        (rig, now) = (hand.Rig, hand.Now);
        hand.Press("cog");
        hand.Press("Kept away");
        rig.Hover(new Vector2(620f, 560f));
        evening.Asks(evening.Comes("Nia Rowe", 56, "Lich"));
        rig.Frames(4);
        var kept = hand.Card;
        rig.Away();
        rig.Frames(2);
        var over = hand.Card;
        hand.Press("Decline");
        rig.Frames(3);
        check($"a question over a card that was opened by hand waits for the mouse ({kept}, {over}), and after the answer that card is there again ({hand.Card})", kept == "Kept Kept away" && over == "Asks Nia Rowe" && hand.Card == kept);
        var theo = evening.Comes("Theo Lindqvist");
        evening.Asks(theo);
        Thread.Sleep(20);
        evening.Asks(evening.Comes("Rhea Dusk"));
        rig.Frames(4);
        hand.Ready();
        rig.Click(now.At["Accept"], stays: true);
        rig.Frames(4);
        var runs = hand.Card;
        rig.Away();
        rig.Frames(2);
        check($"one accepted while a second one asks: the card goes on with the first ({runs}), and off it the second says what Accept would stop ({hand.Card}; {hand.Said().Contains("Accept stops pairing with Theo.", StringComparison.Ordinal)})",
            runs == "Running Pairing with Theo" && hand.Card == "Asks Rhea Dusk" && hand.Said().Contains("Accept stops pairing with Theo.", StringComparison.Ordinal));
        evening.Tick(() => pairing.IsPaired(theo.Identity));
        hand.Press("Decline");
        rig.Frames(3);
        check($"...and then that the two are paired ({hand.Card})", hand.Card == "Paired You and Theo are paired");
        evening.Done();

        // Pairing switched off with a question open, and a request that ends while the page is closed.
        evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
        (game, pairing) = (evening.Game, evening.Pairing);
        hand = new PairsHand(evening);
        (rig, now) = (hand.Rig, hand.Now);
        hand.Pick("Zara Vale");
        evening.Asks(evening.Comes("Nia Rowe", 56, "Lich"));
        rig.Frames(4);
        var asks = hand.Card;
        rig.Click(now.At["switch"]);
        game.PairingTick();
        rig.Frames(4);
        check($"pairing switched off with a question open ({asks}): it is gone, and the card is who was there before ({hand.Card}; {string.Join(", ", Going(hand))})", asks == "Asks Nia Rowe" && hand.Card == "Somebody Zara Vale" && Going(hand).Length == 0);
        evening.Done();
        evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
        (game, pairing) = (evening.Game, evening.Pairing);
        hand = new PairsHand(evening);
        (rig, now) = (hand.Rig, hand.Now);
        hand.Pick("Oro Finch");
        hand.Press("Ask to pair");
        rig.Frames(3);
        hand.Page.Show(SettingsWindow.Page.General);
        rig.Frames(4);
        evening.Agrees(game.Players.First(player => player.Name == "Oro Finch"));
        hand.Page.Show(SettingsWindow.Page.Pairs);
        rig.Frames(4);
        check($"a request that got its yes while the page was closed: it says so ({hand.Card}; {string.Join(", ", Going(hand))})", hand.Card == "Paired You and Oro are paired" && Going(hand).Length == 0);
        evening.Done();
    }

    /// <summary> Whoever is clicked in the game can be reached and asked, and what stands there about them is so. </summary>
    private static void PairsReachClicks(Action<string, bool> check)
    {
        // A pair of the user's other character.
        var evening = new PairsEvening(PairStage.ByHand);
        var (game, pairing, config) = (evening.Game, evening.Pairing, evening.Config);
        var hand = new PairsHand(evening);
        var (rig, now) = (hand.Rig, hand.Now);
        hand.Pick("Wren Hollis");
        var away = now.At.ContainsKey("Ask to pair");
        hand.Page.ShowPairList();
        var wren = game.Target = evening.Comes("Wren Hollis", 56, "Lich");
        evening.Tick(() => true);
        rig.Frames(4);
        check($"a pair of another character clicked in the game stands on Add a friend and on the card ({hand.Card}: \"{now.Text}\")", hand.Has("Wren Hollis", "Add") && hand.Card == "Add Wren Hollis" && now.Text.StartsWith("Paired as Nara.", StringComparison.Ordinal) && now.At.ContainsKey("Ask to pair"));
        rig.Click(now.Rows.First(row => row is { Name: "Wren Hollis", Group: "Away" }).At);
        var said = (hand.Card, SettingsWindow.PersonPageSeen?.First, Ui.PagesSeen!["pairperson"].Most);
        var near = now.At.ContainsKey("Ask to pair");
        if (near)
            hand.Press("Ask to pair");
        rig.Frames(3);
        check($"their own card has Ask to pair while they are near ({near}, away {away}; {said}; {hand.Card})", near && !away && said.Item1 == "Somebody Wren Hollis" && said.Most == 0f && hand.Card == "Running Asked Wren" && pairing.Session?.Theirs == wren.Value.Identity);
        if (pairing.Session != null)
            evening.Agrees(wren.Value);
        rig.Frames(3);
        check($"...and after a yes they are a pair of both, once in the list ({config.Links!.Count(link => link.Name == "Wren Hollis")}, {hand.Names.Count(name => name == "Wren Hollis")})", config.Links!.Count(link => link.Name == "Wren Hollis") == 2 && hand.Names.Count(name => name == "Wren Hollis") == 1);
        evening.Done();

        // Somebody who lets others find them, and somebody met, who came after the page was opened.
        evening = new PairsEvening(PairStage.ByHand);
        (game, config, config.Findable) = (evening.Game, evening.Config, true);
        hand = new PairsHand(evening);
        (rig, now) = (hand.Rig, hand.Now);
        Thread.Sleep(50);
        rig.Frames(4);
        game.Target = evening.Finds("Kit Harrow", asks: true);
        evening.Tick(() => true);
        rig.Frames(4);
        check($"somebody who can be found and came later is on Add a friend once clicked in the game ({hand.Card}: \"{now.Text}\")", hand.Has("Kit Harrow", "Add") && hand.Card == "Add Kit Harrow" && now.Text == "Has Entwine too. Not paired with you." && now.At.ContainsKey("Ask to pair"));
        if (now.At.ContainsKey("more"))
            hand.PressList("more");
        rig.Frames(3);
        check($"...and once they have a place it is Add a friend again ({hand.Card})", hand.Has("Add a friend", "Add") && hand.Names.Contains("Kit Harrow"));
        game.Mailbox.Plant(MailKind.Meet, PairCrypto.Here(game.Target.Value.Identity), [0]);
        evening.Tick(() => evening.Pairing.Found.Count == 0);
        rig.Frames(3);
        hand.PressList("add");
        check($"...and where they are found no more but still stand there they can be asked ({hand.Card}: \"{now.Text}\")", hand.Has("Kit Harrow", "Add") && now.Text == "Not paired with you yet. They need Entwine with pairing on too.");
        evening.Done();

        // Somebody just met, and a synced pair that waits: both clicked, and Add a friend pressed.
        evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
        (game, pairing, config) = (evening.Game, evening.Pairing, evening.Config);
        hand = new PairsHand(evening);
        (rig, now) = (hand.Rig, hand.Now);
        game.Target = game.Players.First(player => player.Name == "Oro Finch");
        evening.Tick(() => true);
        rig.Frames(3);
        hand.PressList("add");
        check($"Add a friend with somebody just met clicked in the game says what they get (\"{now.Text}\")", hand.Card == "Add Oro Finch" && now.Text.StartsWith("Paired until you part", StringComparison.Ordinal) && now.At.ContainsKey("Ask to pair") && now.At.ContainsKey("Keep away"));
        pairing.SetStage(PairStage.ByHand);
        game.Target = game.Players.First(player => player.Name == "Tali Moon");
        evening.Tick(() => true);
        hand.Page.ShowPairList();
        rig.Frames(3);
        check($"a synced pair that waits, clicked in the game, can be asked, and it is not called broken ({hand.Card}: \"{now.Text}\")", hand.Card == "Add Tali Moon" && now.Text == "You are paired already. It waits until you pick Synced people too. Ask, and you are paired by asking.");
        hand.Press("Ask to pair");
        rig.Frames(3);
        evening.Agrees(game.Target.Value);
        rig.Frames(3);
        check($"...and asked it waits no longer ({hand.Card}, {config.Links!.Count(link => link.Name == "Tali Moon")})", hand.Card == "Paired You and Tali are paired" && config.Links!.Count(link => link.Name == "Tali Moon") == 1 && !evening.Link("Tali Moon").Auto);
        evening.Ends("Mira Sol");
        game.Target = game.Players.First(player => player.Name == "Mira Sol");
        evening.Tick(() => true);
        rig.Frames(3);
        hand.PressList("add");
        check($"one that came apart: what is so, and the way back (\"{now.Text}\")", now.Text == "They share nothing with you now. You can ask them to pair again.");
        evening.Done();

        // One request at a time.
        evening = new PairsEvening(PairStage.AutoAsk);
        (game, pairing, config) = (evening.Game, evening.Pairing, evening.Config);
        hand = new PairsHand(evening);
        (rig, now) = (hand.Rig, hand.Now);
        var oro = game.Target = evening.Comes("Oro Finch");
        evening.Tick(() => true);
        rig.Frames(3);
        hand.Press("Ask to pair");
        rig.Frames(3);
        game.Target = evening.Comes("Kit Harrow", FakeGame.HomeWorld, FakeGame.HomeWorldName);
        evening.Tick(() => true);
        rig.Frames(3);
        hand.PressList("add");
        const string busy = "You are asking Oro now. Cancel that first, or wait.";
        var hint = hand.Hint(now.At["Ask to pair"]);
        hand.Press("Ask to pair");
        check($"while Oro is asked nobody else can be, and it says why ({hand.Card}; \"{hint}\"; {pairing.Session?.TheirName})", hand.Card == "Add Kit Harrow" && hint == busy && hand.Said().Contains(busy, StringComparison.Ordinal) && pairing.Session?.Theirs == oro.Value.Identity);
        hand.Pick("Mira Sol");
        evening.Asks(evening.Comes("Nia Rowe", 56, "Lich"));
        rig.Frames(4);
        const string stops = "Accept stops your request to Oro.";
        var (at, quiet) = (now.At["Accept"], hand.Said().Contains(stops, StringComparison.Ordinal));
        rig.Click(now.Rows.First(row => row.Group == "Asked").At);
        hand.Press("Cancel");
        rig.Frames(4);
        check($"a question then says that Accept stops it ({quiet}), and without it the buttons are where they were ({at}, {now.At.GetValueOrDefault("Accept")})", quiet && hand.Card == "Asks Nia Rowe" && now.At["Accept"] == at && !hand.Said().Contains("stops your request", StringComparison.Ordinal));
        hand.Press("Decline");
        game.Target = oro;
        rig.Frames(3);
        hand.PressList("add");
        hand.Press("Ask to pair");
        rig.Frames(2);
        hand.Pick("Mira Sol");
        evening.Synced("Ivy Dunn");
        rig.Frames(4);
        check($"the same where the user is the one to ask ({hand.Card}; \"{hand.Said()}\")", hand.Card == "Asks Ivy Dunn" && hand.Said().Contains("Ask to pair stops your request to Oro.", StringComparison.Ordinal));
        hand.Press("Ask to pair");
        rig.Frames(3);
        check($"...and there it can be pressed ({pairing.Session?.TheirName})", pairing.Session?.TheirName == "Ivy Dunn");
        evening.Done();

        // The words and the button on the narrowest page.
        evening = new PairsEvening(PairStage.ByHand, away: false);
        evening.Config.AcceptPairRequests = false;
        foreach (var (wide, size) in PairsWide)
        {
            var (window, page) = PairsWindow(evening.Game, tab: wide != 566);
            SettingsWindow.PairsNow = new();
            rig = new PairRig(window, size);
            View(page, "Add");
            rig.Frames(4);
            var run = rig.Words().First(run => run.Text == "Let them ask");
            check($"Let them ask is whole on the page {wide} wide (its words end at {run.Max.X:0}, the card at {run.Clip.Z:0})", run.Max.X + 8f <= run.Clip.Z && SettingsWindow.RequestsOffShown);
        }
    }

    /// <summary> What stays where it is: names under the mouse, a row that comes back, who is on the card, and whose pair it is. </summary>
    private static void PairsStillClicks(Action<string, bool> check)
    {
        var evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
        var (game, pairing, config) = (evening.Game, evening.Pairing, evening.Config);
        var hand = new PairsHand(evening);
        var (rig, now) = (hand.Rig, hand.Now);

        // A question while the mouse is on the list.
        var tali = hand.Row("Tali Moon").At;
        rig.Hover(tali);
        var stop = evening.Asks(evening.Comes("Nia Rowe", 56, "Lich"));
        rig.Frames(4);
        var (still, asks) = (hand.Row("Tali Moon").At, hand.Card);
        rig.Click(tali, stays: true);
        var clicked = hand.Card;
        rig.Away();
        rig.Frames(2);
        check($"a question while the mouse is on the list moves no name ({tali.Y}, {still.Y}), though the card has it ({asks}): a click is for whoever was there ({clicked}); then it has its row ({string.Join(", ", Going(hand))})",
            still == tali && asks == "Asks Nia Rowe" && clicked == "Somebody Tali Moon" && Going(hand).SequenceEqual(["Nia asks"]));
        tali = hand.Row("Tali Moon").At;
        rig.Hover(tali);
        pairing.Ignore(pairing.Requests[0].Identity);
        stop.Cancel();
        rig.Frames(4);
        still = hand.Row("Tali Moon").At;
        rig.Away();
        rig.Frames(2);
        check($"...and one that goes meanwhile neither ({tali.Y}, {still.Y}; without the mouse {hand.Row("Tali Moon").At.Y})", still == tali && hand.Row("Tali Moon").At.Y < tali.Y);

        // Whose question is on the card, seen in the list.
        var (one, two) = (evening.Asks(evening.Comes("Theo Lindqvist")), evening.Asks(evening.Comes("Rhea Dusk")));
        rig.Frames(4);
        var pink = new List<(int Most, int Least)>();
        foreach (var name in new[] { "Theo Lindqvist", "Rhea Dusk" })
        {
            var (most, least) = (0, 255);
            for (var i = 0; i < 8; i++)
            {
                rig.Save("pairspage-asks-glow");
                using var file = File.OpenRead(Path.Combine(output, "pairspage-asks-glow.png"));
                var picture = Png.Load(file)!.Value;
                var red = picture.Rgba[((int)hand.Row(name).At.Y * picture.Width + (int)hand.Row(name).At.X + 60) * 4];
                (most, least) = (Math.Max(most, red), Math.Min(least, red));
                Thread.Sleep(200);
                rig.Frames(1);
            }

            pink.Add((most, least));
        }

        check($"of two who ask the one on the card is clearly fuller and holds still, the other glows ({hand.Card}; {pink[0]}, {pink[1]})", hand.Card == "Asks Theo Lindqvist" && pink[0].Least > pink[1].Most + 20 && pink[0].Most - pink[0].Least < 4 && pink[1].Most - pink[1].Least > 10);
        foreach (var request in pairing.Requests)
            pairing.Ignore(request.Identity);
        one.Cancel();
        two.Cancel();
        rig.Frames(3);

        // Undo puts somebody back where they were.
        string hint;
        hand.Page.ShowPairList();
        rig.Frames(3);
        var order = hand.Names;
        hand.Pick("Sana Wren");
        hand.Press("Keep away");
        rig.Frames(3);
        evening.Tick(() => pairing.LightsHere.Count == 3);
        rig.Frames(3);
        hand.Ready();
        rig.Click(now.At["Undo"], stays: true);
        rig.Frames(3);
        var (back, words, names) = (hand.Card, now.Text, hand.Names);
        rig.Away();
        hint = names.Contains("Sana Wren") ? hand.Hint(hand.Row("Sana Wren").At) : string.Empty;
        evening.Tick(() => pairing.LightsHere.Exists(light => light.Link.Name == "Sana Wren"));
        rig.Frames(3);
        check($"Undo after Keep away stays with them ({back}: \"{words}\"), at their old place in the list ({names.SequenceEqual(order)}, \"{hint}\")", back.EndsWith("Sana Wren", StringComparison.Ordinal) && words == "They are back in a moment." && names.SequenceEqual(order) && hint.EndsWith(words, StringComparison.Ordinal));
        check($"...and once they are met again it is their card ({hand.Card}), with nobody left to show ({now.At.ContainsKey("more")})", hand.Card == "Somebody Sana Wren" && now.Text.StartsWith("Paired until you part", StringComparison.Ordinal) && hand.Row("Sana Wren").Here && hand.Names.SequenceEqual(order) && !now.At.ContainsKey("more"));
        rig.Away();
        hand.Pick("Tali Moon");
        hand.Press("bin");
        hand.Press("bin");
        rig.Frames(3);
        hand.Press("Undo");
        check($"a pair who is here is back at their own place too ({string.Join(", ", hand.Names.Take(4))})", hand.Names.SequenceEqual(order) && hand.Card == "Somebody Tali Moon");

        // Kept away on a question of the sync plugin: the card waits for it to come back, though the mouse is on it.
        var ivy = evening.Synced("Ivy Dunn");
        rig.Frames(3);
        hand.Press("Keep away");
        rig.Frames(3);
        hand.Ready();
        rig.Click(now.At["Undo"], stays: true);
        rig.Frames(2);
        back = hand.Card;
        evening.Tick(() => pairing.Requests.Exists(request => request.Identity == ivy.Identity));
        rig.Frames(3);
        check($"Undo after a no to a synced question stays with them ({back}) until it is there again ({hand.Card})", back.EndsWith("Ivy Dunn", StringComparison.Ordinal) && hand.Card == "Asks Ivy Dunn");
        hand.Press("Keep away");
        evening.Done();

        // Who is on the card by itself, while the list is put in order.
        evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
        pairing = evening.Pairing;
        hand = new PairsHand(evening);
        (rig, now) = (hand.Rig, hand.Now);
        var first = hand.Card;
        evening.Comes("Ana Brook");
        evening.Tick(() => pairing.NamesHere.Contains("Ana Brook"));
        rig.Frames(3);
        hand.PressList("more");
        rig.Frames(3);
        check($"Show 1 more puts the list in order ({hand.Names[0]}) and leaves who is on the card ({first}, {hand.Card})", hand.Names[0] == "Ana Brook" && first == "Somebody Mira Sol" && hand.Card == first);
        Reopen(hand);
        check($"...opened anew it is the first one ({hand.Card})", hand.Card == "Somebody Ana Brook");
        evening.Done();

        // Another character logs in with the page open.
        evening = new PairsEvening(PairStage.ByHand);
        (game, pairing, config) = (evening.Game, evening.Pairing, evening.Config);
        var nara = game.Paired("Mira Sol", 42, "Phoenix", mine: PairCrypto.Identity("Nara Vale", FakeGame.HomeWorld));
        evening.Tick(() => true);
        hand = new PairsHand(evening);
        (rig, now) = (hand.Rig, hand.Now);
        hand.Page.ShowPerson(nara.Mine, nara.Identity);
        rig.Frames(3);
        var other = SettingsWindow.PersonPageSeen?.Pill;
        game.LogIn(string.Empty);
        evening.Tick(() => pairing.Identity.Length == 0);
        rig.Frames(3);
        game.LogIn("Aria Vale");
        evening.Tick(() => pairing.Identity == game.Identity && pairing.NamesHere.Contains("Mira Sol"));
        rig.Frames(3);
        check($"the pair of another character opened from elsewhere stays on the card while the user is away between two places ({SettingsWindow.PersonPageSeen?.Pill})", SettingsWindow.PersonPageSeen is { Name: "Mira Sol", Pill: "other character" });
        hand.Pick("Mira Sol");
        var own = SettingsWindow.PersonPageSeen?.Pill;
        game.LogIn("Nara Vale");
        evening.Tick(() => pairing.Identity == game.Identity && pairing.NamesHere.Contains("Mira Sol"));
        rig.Frames(5);
        var picks = hand.Picks();
        hand.Ready();
        rig.Click(rig.Bar("close").At[1]);
        check($"another character logs in: the card is about their own pair (\"{other}\", \"{own}\", \"{SettingsWindow.PersonPageSeen?.Pill}\"), and a pick is for that one ({string.Join(", ", hand.ChangedSince(picks))})",
            other == "other character" && own != other && SettingsWindow.PersonPageSeen is { Pill: not "other character" } && hand.ChangedSince(picks) is [var changed] && changed.StartsWith("Nara Vale", StringComparison.Ordinal));
        evening.Done();

        // Nobody new near: the list says so, where nothing else stands or under the mouse.
        evening = new PairsEvening(PairStage.Everyone, near: false);
        (game, pairing, config) = (evening.Game, evening.Pairing, evening.Config);
        hand = new PairsHand(evening);
        (rig, now) = (hand.Rig, hand.Now);
        const string anyone = "Nobody new near you is on Anyone near.", findable = "Nobody new near you lets others find them.";
        evening.Tick(() => pairing.State == MailboxState.Reachable);
        rig.Frames(3);
        var empty = hand.Said(list: true).Contains(anyone, StringComparison.Ordinal);
        config.Paused = "in a duty";
        game.PairingTick();
        rig.Frames(3);
        var duty = hand.Said(list: true).Contains("Nobody new", StringComparison.Ordinal);
        config.Paused = string.Empty;
        evening.Comes("Mira Sol");
        evening.Tick(() => pairing.NamesHere.Contains("Mira Sol"));
        Reopen(hand);
        var beside = (hand.Said(list: true).Contains("Nobody new", StringComparison.Ordinal), hand.Hint(hand.Word("Here")));
        check($"with nobody met it says so where Here is empty ({empty}), not while meeting people waits ({duty}), and beside a pair under the mouse ({beside})", empty && !duty && beside == (false, anyone));
        evening.Meet(["Lena Fair"], []);
        rig.Frames(3);
        check($"...and with somebody met not at all (\"{hand.Hint(hand.Word("Here"))}\")", hand.Hint(hand.Word("Here")).Length == 0);
        pairing.SetStage(PairStage.ByHand);
        config.Findable = true;
        evening.Leave("Mira Sol", "Lena Fair");
        rig.Frames(1);
        Put(hand.Page, "namesSettle", 0L);
        Put(hand.Page, "findsFrom", 0L);
        Reopen(hand);
        check($"the same with Others can find me (\"{hand.Said(list: true)[..60]}\")", hand.Said(list: true).Contains(findable, StringComparison.Ordinal));
        evening.Done();
    }

    /// <summary> What these states look like, each in all three widths and looked over as the others are. </summary>
    private static void PairsTurnLooks(Action<string, bool> check)
    {
        var (before, looked) = (pairsWrong.Count, pairsLooked);
        void Press(PairRig rig, SettingsWindow page, params string[] what)
        {
            foreach (var one in what)
            {
                Put(page, "cardSince", 0L);
                rig.Frames(1);
                rig.Click(SettingsWindow.PairsNow!.At[one]);
                rig.Frames(2);
            }
        }

        Vector2 Row(string name, string group) => SettingsWindow.PairsNow!.Rows.First(row => row.Name == name && row.Group == group).At;

        // Without a list.
        var evening = new PairsEvening(PairStage.ByHand, near: false, away: false);
        var (game, pairing, config) = (evening.Game, evening.Pairing, evening.Config);
        void Again()
        {
            config.Links = [];
            game.Paired("Kit Harrow", 42, "Phoenix");
            pairing.LetBack(PairCrypto.Identity("Kit Harrow", 42));
            game.PairingTick();
        }

        void SendOff(PairRig rig, SettingsWindow page)
        {
            typeof(SettingsWindow).GetMethod("SendOff", AnyOf)!.Invoke(page, [evening.Link("Kit Harrow").Identity, "Kit Harrow", evening.Link("Kit Harrow")]);
            rig.Frames(3);
        }

        PairsState("alone-removed", evening, _ => Again(), SendOff);
        PairsState("alone-removed-low", evening, _ => Again(), SendOff, low: 460f);
        game.Target = evening.Comes("Nia Rowe", 56, "Lich");
        evening.Asks(evening.Comes("Theo Lindqvist"));
        config.AcceptPairRequests = true;
        PairsState("alone-all", evening, _ => Again(), (rig, page) =>
        {
            rig.Click(SettingsWindow.PairsNow!.Rows.First(row => row.Group is "Here" or "Away").At);
            SendOff(rig, page);
        });
        config.Links = [];
        pairing.Ignore(pairing.Requests[0].Identity);
        pairing.Ask(evening.Comes("Rhea Dusk"));
        evening.Tick(() => pairing.Session?.Stage == PairingStage.WaitingForThem);
        PairsState("alone-busy", evening, page => page.ShowPairList(), (rig, _) =>
        {
            rig.Click(SettingsWindow.PairsNow!.At["cog"]);
            rig.Click(SettingsWindow.PairsNow!.At["cog"]);
        });
        pairing.CancelPairing();
        config.AcceptPairRequests = false;
        evening.Tick(() => pairing.Requests.Count == 0);
        PairsState("alone-shut", evening);
        game.Target = null;
        PairsState("alone-shut-nobody", evening);
        PairsState("alone-shut-low", evening, low: 460f);
        config.AcceptPairRequests = true;
        pairing.SetStage(PairStage.Everyone);
        pairing.SetStage(PairStage.Off);
        game.PairingTick();
        PairsState("alone-public", evening);
        evening.Done();

        // Beside a list.
        evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
        (game, pairing, config) = (evening.Game, evening.Pairing, evening.Config);
        var oro = game.Players.First(player => player.Name == "Oro Finch");
        pairing.Ask(oro);
        evening.Tick(() => pairing.Session?.Stage == PairingStage.WaitingForThem);
        PairsState("busy-met", evening, page => page.ShowPerson(string.Empty, PairCrypto.Identity("Lena Fair", 42)));
        evening.Asks(evening.Comes("Nia Rowe", 56, "Lich"));
        evening.Asks(evening.Comes("Theo Lindqvist"));
        PairsState("busy-asks", evening);
        PairsState("two-turned-away", evening, null, (rig, _) => rig.Click(Row("Zara Vale", "Here")));
        foreach (var request in pairing.Requests)
            pairing.Ignore(request.Identity);
        pairing.CancelPairing();
        PairsState("back", evening, page =>
        {
            pairing.LetBack();
            evening.Tick(() => pairing.LightsHere.Count == 4);
            Put(page, "namesStale", true);
            page.ShowPerson(string.Empty, PairCrypto.Identity("Sana Wren", 42));
        }, (rig, page) =>
        {
            Press(rig, page, "Keep away");
            evening.Tick(() => pairing.LightsHere.Count == 3);
            rig.Frames(2);
            Press(rig, page, "Undo");
        });
        game.Target = evening.Comes("Wren Hollis", 56, "Lich");
        evening.Tick(() => true);
        PairsState("other-clicked", evening);
        PairsState("other-near", evening, page => page.ShowPerson(evening.Link("Wren Hollis").Mine, evening.Link("Wren Hollis").Identity));
        pairing.Ask(oro);
        evening.Tick(() => pairing.Session?.Stage == PairingStage.WaitingForThem);
        PairsState("other-near-busy", evening, page => page.ShowPerson(evening.Link("Wren Hollis").Mine, evening.Link("Wren Hollis").Identity));
        pairing.CancelPairing();
        pairing.SetStage(PairStage.ByHand);
        game.Target = game.Players.First(player => player.Name == "Tali Moon");
        evening.Tick(() => true);
        PairsState("waits-clicked", evening);
        config.AcceptPairRequests = false;
        PairsState("shut", evening, page => View(page, "Add"));
        evening.Done();
        evening = new PairsEvening(PairStage.Everyone, near: false);
        evening.Tick(() => evening.Pairing.State == MailboxState.Reachable);
        PairsState("nobody-new", evening);
        evening.Done();
        check($"these states look tidy too ({pairsLooked - looked} pictures, {string.Join("; ", pairsWrong.Skip(before))})", pairsWrong.Count == before);
    }
}
