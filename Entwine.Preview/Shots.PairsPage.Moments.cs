using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading;
using Entwine.Pairing;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> What comes by itself on the Pairs page and what is behind its cog: questions, requests, the steps, the first time, and the way in from elsewhere. </summary>
internal static partial class Shots
{
    /// <summary> Every way pairing can fail (PairingSession); the page has to say the whole of it. </summary>
    private static readonly string[] PairFailures =
    [
        "The key that arrived is not the one that was promised. Somebody may be interfering; do not pair right now.", "The key that arrived is not one to pair with. Somebody may be interfering; do not pair right now.",
        "Somebody else is pairing under your character's name with this character right now. Wait a few minutes and try again.", "The Entwine server did not take it. It may be full. Try again in a little while.",
        "Kit Harrow said no. If that was a slip, they can ask you.", "They cancelled or started again. Ask them again.", "Pairing cannot work on this computer: no key exchange works on it.",
    ];

    /// <summary> Questions and requests: they come by themselves but never under the mouse, and an answer here is the one on the pop-up. </summary>
    private static void PairsAskingClicks(Action<string, bool> check)
    {
        var evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
        var (game, pairing, config, prompts) = (evening.Game, evening.Pairing, evening.Config, evening.Prompts);
        var hand = new PairsHand(evening);
        var (rig, now) = (hand.Rig, hand.Now);
        var onCard = new Vector2(620f, 560f);
        bool Pops(string name) => game.Plugin.Toasts.All.Any(toast => toast is { Kind: ToastKind.Request, Leaving: false } && toast.Message.Contains(name, StringComparison.Ordinal));
        string[] Asking() => [.. now.Rows.Where(row => row.Group == "Asks").Select(row => row.Sign)];

        // A question while the mouse is on the card waits there; its row is up at once.
        hand.Pick("Mira Sol");
        rig.Hover(onCard);
        evening.Asks(evening.Comes("Nia Rowe", 56, "Lich"));
        prompts.Tick();
        rig.Frames(4);
        var (waits, rows) = (hand.Card, Asking());
        rig.Away();
        rig.Frames(2);
        check($"somebody asks while the mouse is on the card: the card stays ({waits}), the row is there ({string.Join(", ", rows)}), and off the card it shows them ({hand.Card})", waits == "Somebody Mira Sol" && rows.SequenceEqual(["Nia asks"]) && hand.Card == "Asks Nia Rowe");
        rig.Click(now.At["Decline"], stays: true);
        var early = pairing.Requests.Count;
        rig.Away();
        Thread.Sleep(520);
        rig.Frames(2);
        hand.Pick("Mira Sol");
        var turned = hand.Card;
        rig.Frames(5);
        check($"a button that came by itself takes no click in its first half second ({early} still asks)", early == 1 && Pops("Nia Rowe"));
        check($"a click on a name turns away from the question ({turned}), and it stays away ({hand.Card}), with its row", turned == "Somebody Mira Sol" && hand.Card == "Somebody Mira Sol" && Asking().Length == 1);
        rig.Click(hand.Row("Nia Rowe").At);
        check($"its row brings it back ({hand.Card}; \"{now.Text}\")", hand.Card == "Asks Nia Rowe" && now.Text.StartsWith("Wants to pair with you.", StringComparison.Ordinal));
        hand.Press("Accept");
        rig.Frames(3);
        prompts.Tick();
        var (runs, words, pops) = (hand.Card, now.Text, Pops("Nia Rowe"));
        evening.Tick(() => pairing.IsPaired(PairCrypto.Identity("Nia Rowe", 56)));
        rig.Frames(3);
        var paired = hand.Card;
        hand.Press("What Nia may do");
        check($"Accept pairs them, step by step on the card ({runs}: \"{words}\"; {paired}), the pop-up goes with it ({!pops}), and then it shows what they may do ({hand.Card})",
            runs == "Running Pairing with Nia" && words == "Found each other. One moment." && !pops && paired == "Paired You and Nia are paired" && hand.Card == "Somebody Nia Rowe" && rig.HasBar("close"));
        rig.Frames(5);
        check($"...and that they are paired is not said a second time ({hand.Card})", hand.Card == "Somebody Nia Rowe" && hand.Names.Count(name => name == "Nia Rowe") == 1);

        // Two at once: the one who asked first, and the other right after the answer, but not under the finger.
        evening.Asks(evening.Comes("Theo Lindqvist"));
        Thread.Sleep(20);
        var rhea = evening.Asks(evening.Comes("Rhea Dusk"));
        prompts.Tick();
        rig.Frames(3);
        rows = Asking();
        var first = hand.Card;
        hand.Ready();
        var at = now.At["Decline"];
        rig.Click(at, stays: true);
        rig.Click(at, stays: true);
        prompts.Tick();
        rig.Frames(3);
        check($"two at once have a row each ({string.Join(", ", rows)}); Decline is for the first one ({first}), the next comes right after it ({hand.Card}), and a second click on the same place does nothing to them",
            rows.SequenceEqual(["Theo asks", "Rhea asks"]) && first == "Asks Theo Lindqvist" && hand.Card == "Asks Rhea Dusk" && pairing.Requests is [{ Name: "Rhea Dusk" }] && !Pops("Theo") && Pops("Rhea") && !pairing.IsKeptAway(PairCrypto.Identity("Theo Lindqvist", 42)));
        rig.Away();
        rhea.Cancel();
        evening.Leave("Rhea Dusk");
        game.Mailbox.Plant(MailKind.Meet, PairCrypto.Meet(game.Identity, PairCrypto.Identity("Rhea Dusk", 42)).PromiseTheirs, [0]);
        evening.Comes("Rhea Dusk");
        evening.Tick(() => pairing.Requests.Count == 0);
        rig.Frames(3);
        check($"one who takes the question back is off the card and out of the list ({hand.Card})", hand.Card == "Somebody Nia Rowe" && Asking().Length == 0);

        // Somebody the sync plugin syncs the user with: here the user goes first, there they do.
        var ivy = evening.Synced("Ivy Dunn");
        rig.Frames(3);
        rows = Asking();
        words = now.Text;
        var both = now.At.ContainsKey("Ask to pair") && now.At.ContainsKey("Keep away") && !now.At.ContainsKey("Accept");
        hand.Press("Keep away");
        check($"where the user goes first it is they who are asked ({string.Join(", ", rows)}: \"{words}\"); Keep away keeps them away ({hand.Card})",
            rows.SequenceEqual(["Ask Ivy?"]) && words.EndsWith("Ask them to pair?", StringComparison.Ordinal) && both && hand.Card == "Gone Ivy is kept away" && pairing.KeptAway is [{ Why: KeptWhy.SaidNo } kept] && kept.Identity == ivy.Identity);
        hand.Press("Undo");
        evening.Tick(() => pairing.Requests.Exists(request => request.Identity == ivy.Identity));
        rig.Frames(3);
        var back = (pairing.IsKeptAway(ivy.Identity), string.Join(", ", Asking()));
        if (hand.Card != "Asks Ivy Dunn")
            rig.Click(hand.Row("Ivy Dunn").At);
        hand.Press("Ask to pair");
        rig.Frames(3);
        check($"...Undo lets them back, and the question with them ({back}); a yes sends the request ({hand.Card})", back == (false, "Ask Ivy?") && hand.Card == "Running Asked Ivy" && pairing.Session is { Auto: true, Accepted: true });
        hand.Press("Cancel");
        var aldo = evening.Synced("Aldo Birch");
        rig.Frames(3);
        words = now.Text;
        rows = Asking();
        hand.Press("Keep away");
        check($"where they go first they ask ({string.Join(", ", rows)}: \"{words}\"), and Keep away does as the pop-up does ({hand.Card})", rows.Contains("Aldo asks") && words.Contains("Your sync plugin syncs you two.", StringComparison.Ordinal) && hand.Card == "Gone Aldo is kept away" && pairing.IsKeptAway(aldo.Identity));

        // The user asks whoever they clicked in the game.
        game.Target = evening.Comes("Kit Harrow", FakeGame.HomeWorld, FakeGame.HomeWorldName);
        rig.Frames(3);
        hand.PressList("add");
        hand.Press("Ask to pair");
        rig.Frames(3);
        check($"whoever is clicked in the game is asked ({hand.Card}: \"{now.Text}\", \"{game.Plugin.Toasts.All[^1].Title}\")", hand.Card == "Running Asked Kit" && now.Text == "They have three minutes to say yes." && pairing.Session?.TheirName == "Kit Harrow" && game.Plugin.Toasts.All[^1].Title == "Pair request sent" && !hand.Has("Kit Harrow", "Add"));
        hand.Pick("Mira Sol");
        var row = now.Rows.First(one => one.Group == "Asked");
        rig.Click(row.At);
        check($"the request has a row while somebody else is on the card (\"{row.Sign}\"), and that leads back to it ({hand.Card})", row.Sign == "Asked Kit" && hand.Card == "Running Asked Kit");
        hand.Press("Cancel");
        check($"Cancel ends it ({hand.Card})", pairing.Session == null && hand.Card is "Add Kit Harrow" or "Somebody Mira Sol" && hand.Has("Kit Harrow", "Add"));

        // Somebody just met is asked, and says yes: one row, now as a pair.
        hand.Pick("Oro Finch");
        hand.Press("Ask to pair");
        rig.Frames(3);
        var oro = game.Players.First(player => player.Name == "Oro Finch");
        var asked = hand.Card;
        evening.Agrees(oro);
        rig.Frames(3);
        paired = hand.Card;
        hand.Press("What Oro may do");
        check($"somebody just met is asked as well ({asked}; {paired}), and is a pair then, once in the list ({hand.Card}, {hand.Names.Count(name => name == "Oro Finch")})", asked == "Running Asked Oro" && paired == "Paired You and Oro are paired" && hand.Card == "Somebody Oro Finch" && rig.HasBar("close") && hand.Names.Count(name => name == "Oro Finch") == 1);

        // They said no, as their Entwine writes it down; seen while the mouse is on somebody's card.
        var kit = game.Target!.Value;
        prompts.Ask(kit);
        evening.Tick(() => pairing.Session?.Stage == PairingStage.WaitingForThem);
        rig.Frames(3);
        hand.Pick("Mira Sol");
        rig.Hover(onCard);
        game.Mailbox.Plant(MailKind.Meet, PairCrypto.Meet(game.Identity, kit.Identity).PromiseTheirs, PairingSession.Declined);
        evening.Tick(() => pairing.Session?.Stage == PairingStage.Failed);
        rig.Frames(4);
        (waits, var failedRow) = (hand.Card, now.Rows.FirstOrDefault(one => one.Group == "Failed").Sign);
        rig.Away();
        rig.Frames(2);
        check($"one that did not work waits too ({waits}, \"{failedRow}\"), and then says why (\"{now.Text}\")", waits == "Somebody Mira Sol" && failedRow == "Kit: did not work" && hand.Card == "Failed Pairing with Kit did not work" && now.Text.StartsWith("Kit Harrow said no.", StringComparison.Ordinal));
        hand.Press("OK");
        game.Mailbox.Plant(MailKind.Meet, PairCrypto.Meet(game.Identity, kit.Identity).PromiseTheirs, [0]);
        check($"OK closes it ({hand.Card})", pairing.Session == null && hand.Card.StartsWith("Somebody", StringComparison.Ordinal));

        // The whole reason, word for word as it is drawn, in the settings and as a tab.
        foreach (var tab in new[] { false, true })
        {
            hand = new PairsHand(evening, tab);
            var cut = new List<string>();
            foreach (var why in PairFailures)
            {
                pairing.Ask(kit);
                evening.Tick(() => pairing.Session?.Stage == PairingStage.WaitingForThem);
                evening.Fails(why);
                hand.Rig.Frames(4);
                if (!hand.Said().Contains(why, StringComparison.Ordinal))
                    cut.Add($"\"{hand.Said()}\" of \"{why}\"");
                hand.Press("OK");
            }

            check($"the whole reason stands there each time{(tab ? ", as a tab too" : string.Empty)} ({(cut.Count == 0 ? $"{PairFailures.Length} of them" : string.Join("; ", cut))})", cut.Count == 0);
        }

        evening.Done();
    }

    /// <summary> Behind the cog: each step and the question before the last one, the switches of each, and the cards that go on from there. </summary>
    private static void PairsCogClicks(Action<string, bool> check)
    {
        var evening = new PairsEvening(PairStage.ByHand);
        var (game, pairing, config) = (evening.Game, evening.Pairing, evening.Config);
        config.EveryoneKnown = config.EveryoneAdult = false;
        evening.Link("Tali Moon").Auto = evening.Link("Elio Marsh").Auto = true;
        game.PairingTick();
        var hand = new PairsHand(evening);
        var (rig, now) = (hand.Rig, hand.Now);
        bool Has(string what) => now.At.ContainsKey(what);

        hand.Pick("Cael Dorn");
        hand.Press("cog");
        var how = hand.Card;
        hand.Press("cog");
        check($"the cog opens How you pair ({how}), and pressed again it is the same person as before ({hand.Card})", how == "How How you pair" && hand.Card == "Somebody Cael Dorn");
        hand.Press("cog");
        hand.Pick("Fenn Oakley");
        check($"a name clicked leads back to a person too ({hand.Card})", hand.Card == "Somebody Fenn Oakley");

        // Each step says what it means, and has its switches.
        hand.Press("cog");
        check($"By asking: what it means, how many wait for the next step, and both switches (\"{now.Line}\")", now is { Head: "Pairing is on", Line: "By asking" } && hand.Said().Contains(SettingsWindow.StageLine(PairStage.ByHand), StringComparison.Ordinal)
            && hand.Said().Contains("2 synced pairs wait until you pick Synced people too.", StringComparison.Ordinal) && Has("Others may ask me") && Has("Others can find me") && !Has("18+ with people I just met"));
        hand.Press("Synced people too");
        check($"Synced people too is picked with a click ({config.Stage}, \"{now.Line}\"), and says what it needs", config.Stage == PairStage.AutoAsk && now.Line == "With synced people too" && hand.Card == how && hand.Said().Contains(SettingsWindow.StageLine(PairStage.AutoAsk), StringComparison.Ordinal)
            && hand.Said().Contains("No sync plugin found. This needs Lightless, Snowcloak or PlayerSync.", StringComparison.Ordinal) && Has("Others can find me"));
        game.SyncPlugins["LightlessSync.GetHandledAddresses"] = () => new List<nint>();
        evening.Tick(() => pairing.SyncPluginsFound.Count > 0);
        rig.Frames(3);
        check("...and with one found, through which it goes", hand.Said().Contains("Through Lightless", StringComparison.Ordinal) && !hand.Said().Contains("No sync plugin found", StringComparison.Ordinal));

        // The question before the first time, and both answers.
        hand.Press("Anyone near too");
        check($"the first click on Anyone near asks, and turns nothing on ({config.Stage})", SettingsWindow.EveryoneSeen.Asks && config is { Stage: PairStage.AutoAsk, EveryoneKnown: false } && hand.Said().Contains("Pair with anyone near you?", StringComparison.Ordinal)
            && hand.Said().Contains("Nobody checks who is who.", StringComparison.Ordinal) && hand.Said().Contains("See it as public.", StringComparison.Ordinal) && !Has("Others may ask me") && !Has("Kept away"));
        hand.Press("Not now");
        check($"Not now leaves it as it was ({config.Stage})", !SettingsWindow.EveryoneSeen.Asks && config is { Stage: PairStage.AutoAsk, EveryoneKnown: false } && Has("Others may ask me"));
        hand.Press("Anyone near too");
        hand.Press("By asking");
        check($"another step picked instead ends the question as well ({config.Stage})", !SettingsWindow.EveryoneSeen.Asks && config is { Stage: PairStage.ByHand, EveryoneKnown: false });
        hand.Press("Anyone near too");
        hand.Pick("Cael Dorn");
        hand.Press("cog");
        check("...and so does a look at somebody", !SettingsWindow.EveryoneSeen.Asks && config is { Stage: PairStage.ByHand, EveryoneKnown: false });
        hand.Press("Anyone near too");
        hand.Press("Turn on");
        check($"Turn on turns it on ({config.Stage}, \"{now.Line}\"), and it says that it is public", config is { Stage: PairStage.Everyone, EveryoneKnown: true, EveryoneAdult: false } && now.Line == "With anyone near" && hand.Said().Contains("Public: anyone who knows your name can look up", StringComparison.Ordinal));
        check("on Anyone near one is found already: in place of that switch is the one for 18+", Has("Others may ask me") && !Has("Others can find me") && Has("18+ with people I just met") && SettingsWindow.EveryoneSeen.Switch);
        hand.Press("By asking");
        hand.Press("Anyone near too");
        check($"from then on it is picked without a question ({config.Stage})", config.Stage == PairStage.Everyone && !SettingsWindow.EveryoneSeen.Asks);
        var hint = hand.Hint(now.At["cog"]);
        check($"under the mouse the cog says it is public too (\"{hint}\")", hint.StartsWith("How you pair. Public:", StringComparison.Ordinal));

        // The switches.
        hand.Press("18+ with people I just met");
        var grown = config.EveryoneAdult;
        pairing.Pick(string.Empty, string.Empty, rule => rule.Close = PairClose.Everyday);
        rig.Frames(3);
        hand.Press("18+ with people I just met");
        check($"18+ with people just met is one press ({grown}); while everyone else may do less it can't be flipped ({config.EveryoneAdult}) and says why", grown && config.EveryoneAdult && hand.Said().Contains("Everyone else is on Nothing 18+", StringComparison.Ordinal));
        pairing.Pick(string.Empty, string.Empty, rule => rule.Close = PairClose.All);
        hand.Press("Others may ask me");
        var (ask, note) = (config.AcceptPairRequests, hand.Said().Contains("Only synced people can", StringComparison.Ordinal));
        hand.Press("Others may ask me");
        hand.Press("By asking");
        hand.Press("Others can find me");
        var find = config.Findable;
        hand.Press("Others can find me");
        check($"Others may ask me and Others can find me are one press each, and back ({ask} {note}, {find})", !ask && note && config.AcceptPairRequests && find && !config.Findable);

        // A server from before Anyone near.
        game.Mailbox.KeepsBrief = false;
        evening.Tick(() => pairing.EveryoneFits == false);
        rig.Frames(3);
        hint = hand.Hint(now.At["Anyone near too"]);
        hand.Press("Anyone near too");
        check($"with a server that can't do it, Anyone near can't be picked, and says why (\"{hint}\")", config.Stage == PairStage.ByHand && !SettingsWindow.EveryoneSeen.Asks && hint == "This server can't do Anyone near yet.");
        game.Mailbox.KeepsBrief = true;

        // The cards behind it, each with the way back.
        foreach (var (door, card) in new[] { ("What everyone else may do", "Rest Everyone else"), ("Kept away", "Kept Kept away"), ("What others can see", "See What others can see") })
        {
            hand.Press(door);
            var there = hand.Card;
            hand.Press("back");
            var back = hand.Card;
            hand.Press(door);
            hand.Press("cog");
            var again = hand.Card;
            hand.Press(door);
            hand.Pick("Cael Dorn");
            check($"{door}: a click opens it ({there}), the arrow and the cog lead back ({back}, {again}), a name to that person ({hand.Card})", there == card && back == how && again == how && hand.Card == "Somebody Cael Dorn");
            hand.Press("cog");
        }

        // What others can see, and the server's address at its end.
        evening.Tick(() => pairing.Online != null);
        hand.Press("What others can see");
        var see = hand.Said();
        rig.Wheel(-60f);
        see += " " + hand.Said();
        check($"What others can see tells of pairs, of people just met, of the sync plugin and of the server, with how many are online ({see.Length} letters)",
            new[] { "Your pairs", "People you just met, on Anyone near", "Your sync plugin", "The Entwine server", "people have pairing on right now.", "Nothing at all while pairing is off." }.All(words => see.Contains(words, StringComparison.Ordinal)));
        hand.Press("Use another server");
        rig.Wheel(-60f);
        var open = hand.Said().Contains("Server address", StringComparison.Ordinal);
        var usual = config.MailboxUrl;
        rig.Click(hand.Word("Default"));
        rig.Wheel(-60f);
        check($"the address waits behind Use another server ({open}), and Default puts it away again", open && config.MailboxUrl == usual && Has("Use another server"));
        config.MailboxUrl = "http://my own server";
        game.PairingTick();
        rig.Frames(3);
        rig.Wheel(-60f);
        var wrong = (now.Line, now.Warns, hand.Said().Contains("That address won't work.", StringComparison.Ordinal));
        rig.Click(hand.Word("Default"));
        game.PairingTick();
        rig.Frames(3);
        check($"an address that is wrong is said at the top and opens the box by itself ({wrong}); Default is the way back (\"{now.Line}\")", wrong == ("The server address is wrong", true, true) && config.MailboxUrl == usual && now.Line == "By asking");

        // Off and on again keeps the step, whichever it is.
        foreach (var stage in new[] { PairStage.ByHand, PairStage.AutoAsk, PairStage.Everyone })
        {
            pairing.SetStage(stage);
            rig.Frames(3);
            var at = now.At["switch"];
            Thread.Sleep(520);
            hand.Press("switch");
            var off = (config.Stage, now.Head, now.Line);
            rig.Click(at);
            check($"off with the switch ({off.Head}, {off.Line}), and Turn on in its very place brings {stage} back ({config.Stage})", off == (PairStage.Off, "Pairing is off", "Entwine connects to nothing") && config.Stage == stage);
            rig.Click(at);
            var twice = config.Stage;
            Thread.Sleep(520);
            rig.Click(at);
            check($"a second click right after Turn on does not turn it off again ({twice}), a moment later it does ({config.Stage})", twice == stage && config.Stage == PairStage.Off);
        }

        evening.Done();
    }

    /// <summary> The line under the head says what does not work, as a warning where the user has to do something about it or to wait for the server. </summary>
    private static void PairsHeadChecks(Action<string, bool> check)
    {
        // Asked for the first time, the server has two seconds to answer before a word of it.
        var fresh = new FakeGame();
        fresh.LogIn("Aria Vale");
        (fresh.Config.Enabled, fresh.Config.PairingEnabled) = (true, true);
        var (window, page) = PairsWindow(fresh, tab: false);
        var now = SettingsWindow.PairsNow = new();
        var rig = new PairRig(window, new Vector2(800f, 580f));
        var early = (now.Line, now.Warns);
        Put(page, "askingSince", Environment.TickCount64 - 2500);
        rig.Frames(2);
        check($"before the server has answered the first time nothing is said of it ({early}), after two seconds it is (\"{now.Line}\")", early == ("By asking", false) && now is { Line: "Looking for the server", Warns: true });

        var evening = new PairsEvening(PairStage.Everyone, away: false);
        var (game, pairing, config) = (evening.Game, evening.Pairing, evening.Config);
        now = new PairsHand(evening).Now;
        rig = new PairRig(PairsWindow(game, tab: false).Window, new Vector2(800f, 580f));
        var wrong = new List<string>();
        void Says(string words, bool warns, Action put, Func<bool> until, Action back)
        {
            put();
            evening.Tick(until);
            rig.Frames(3);
            if (now.Line != words || now.Warns != warns)
                wrong.Add($"\"{now.Line}\" in place of \"{words}\"");
            back();
            evening.Tick(() => pairing.State == MailboxState.Reachable && pairing.Identity.Length > 0);
        }

        Says("With anyone near", false, static () => { }, static () => true, static () => { });
        Says("Entwine itself is switched off", true, () => config.Enabled = false, static () => true, () => config.Enabled = true);
        Says("Log in with a character first", true, () => game.LogIn(string.Empty), () => pairing.Identity.Length == 0, () => game.LogIn("Aria Vale"));
        Says("Meeting people waits while you're in a duty", false, () => config.Paused = "in a duty", static () => true, () => config.Paused = string.Empty);
        Says("This server can't do Anyone near yet", true, () => game.Mailbox.KeepsBrief = false, () => pairing.EveryoneFits == false, () => game.Mailbox.KeepsBrief = true);
        Says("No answer from the server, trying again", true, () => game.Mailbox.Reachable = false, () => pairing.State == MailboxState.Unreachable, () => game.Mailbox.Reachable = true);
        check($"the head says what does not work, and which of it is a warning ({(wrong.Count == 0 ? "six ways" : string.Join("; ", wrong))})", wrong.Count == 0);
        evening.Done();
    }

    /// <summary> No pairs and nobody met: the three steps, each ticked off once it is done, and then the list. </summary>
    private static void PairsFirstClicks(Action<string, bool> check)
    {
        var evening = new PairsEvening(PairStage.ByHand, near: false, away: false);
        var (game, pairing, config) = (evening.Game, evening.Pairing, evening.Config);
        (config.Links, config.AutoPair, config.Everyone) = ([], false, false);
        pairing.SetStage(PairStage.Off);
        game.PairingTick();
        var hand = new PairsHand(evening);
        var (rig, now) = (hand.Rig, hand.Now);
        string Steps() => string.Join(", ", now.Rows.Where(row => row.Group == "Step").Select(row => row.Here ? "done" : row.Sign.Length > 0 ? row.Sign : "later"));

        check($"the first time there is no list but three steps ({Steps()}), and what it is for", hand.Names.Length == 0 && !now.At.ContainsKey("add") && Steps() == "now, later, later" && hand.Said(list: true).Contains("Paired, you see each other's hands, hugs and animations.", StringComparison.Ordinal));
        rig.Click(now.At["switch"]);
        check($"Turn on starts with By asking, and ticks off the first ({config.Stage}, {Steps()})", config.Stage == PairStage.ByHand && Steps() == "done, now, later");

        // Right after Turn on the cog takes no click for a moment, as it comes to lie under the mouse.
        Put(hand.Page, "turnedOnAt", 0L);
        hand.Press("cog");
        var how = hand.Card;
        hand.Press("cog");
        check($"the cog works here too ({how}), and leads back to the steps ({Steps()})", how == "How How you pair" && Steps() == "done, now, later");
        evening.Tick(() => pairing.Identity.Length > 0);
        game.Target = pairing.Me();
        rig.Frames(3);
        var self = Steps();
        game.Target = evening.Comes("Kit Harrow", FakeGame.HomeWorld, FakeGame.HomeWorldName);
        rig.Frames(3);
        check($"a click on a friend in the game ticks off the second ({Steps()}), one on yourself does not ({self})", Steps() == "done, done, now" && self == "done, now, later" && now.At.ContainsKey("Ask Kit Harrow"));

        // Questions and requests take the place of the steps.
        var stop = evening.Asks(evening.Comes("Nia Rowe", 56, "Lich"));
        rig.Frames(3);
        var asks = hand.Card;
        hand.Press("Decline");
        stop.Cancel();
        rig.Frames(3);
        check($"somebody who asks takes the place of the steps ({asks}), and after a no they are back ({Steps()})", asks == "Asks Nia Rowe" && Steps() == "done, done, now");
        hand.Press("Ask Kit Harrow");
        rig.Frames(3);
        var runs = hand.Card;
        evening.Agrees(game.Target.Value);
        rig.Frames(3);
        check($"Ask Kit Harrow asks them ({runs}); a yes, and the page has a list ({hand.Card}, {string.Join(", ", hand.Names)})", runs == "Running Asked Kit" && hand.Card == "Paired You and Kit are paired" && hand.Names.SequenceEqual(["Kit Harrow"]) && Steps().Length == 0);
        hand.Press("What Kit may do");
        hand.Press("bin");
        hand.Press("bin");
        var gone = hand.Card;
        game.Target = null;
        hand.Press("Undo");
        check($"the only pair removed: it is said ({gone}), and Undo brings the list back ({hand.Card})", gone == " Kit is removed, and kept away." && hand.Card == "Somebody Kit Harrow" && hand.Names.SequenceEqual(["Kit Harrow"]));
        evening.Done();
    }

    /// <summary> Opened from elsewhere on one person: from Overview, the game's menu or a pop-up, in the settings or as a tab. </summary>
    private static void PairsOutsideClicks(Action<string, bool> check)
    {
        var evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
        var (game, config) = (evening.Game, evening.Config);
        void Part(string field, object value) => typeof(Plugin).GetField(field, AnyOf)!.SetValue(game.Plugin, value);
        var vera = evening.Link("Vera Lund");
        foreach (var tab in new[] { false, true })
        {
            config.MainShown = new Dictionary<string, bool> { ["Pairs"] = tab };
            var hand = new PairsHand(evening, tab);
            Part("mainWindow", tab ? hand.Rig.Window : new MainWindow(game.Plugin));
            Part("settingsWindow", tab ? new SettingsWindow(game.Plugin) : hand.Page);
            var where = tab ? "as a tab" : "in the settings";
            game.Plugin.OpenPair(vera.Mine, vera.Identity);
            hand.Rig.Frames(3);
            check($"{where}: a pair opened from outside is on the card ({hand.Card})", hand.Card == "Somebody Vera Lund");
            var other = evening.Link("Wren Hollis");
            game.Plugin.OpenPair(other.Mine, other.Identity);
            hand.Rig.Frames(3);
            check($"{where}: and one of another character of the user's, as theirs (\"{SettingsWindow.PersonPageSeen?.First}\")", hand.Card == "Somebody Wren Hollis" && SettingsWindow.PersonPageSeen!.First.StartsWith("Paired as Nara.", StringComparison.Ordinal));
            game.Plugin.OpenPair(string.Empty, string.Empty);
            hand.Rig.Frames(3);
            var rest = hand.Card;
            hand.Press("back");
            check($"{where}: with nobody named it is what everyone else may do ({rest}), and its arrow leads to How you pair ({hand.Card})", rest == "Rest Everyone else" && hand.Card == "How How you pair");
            game.Plugin.OpenPair(string.Empty, PairCrypto.Identity("Oro Finch", 42));
            hand.Rig.Frames(3);
            check($"{where}: somebody just met opened from outside ({hand.Card})", hand.Card == "Somebody Oro Finch");
            game.Plugin.OpenPair(vera.Mine, "Nobody Here@42");
            hand.Rig.Frames(3);
            check($"{where}: one who is not there any more leads to the first who is ({hand.Card})", hand.Card == "Somebody Mira Sol");

            // While somebody asks, whoever is looked for goes first; the question keeps its row.
            var stop = evening.Asks(evening.Comes(tab ? "Rhea Dusk" : "Nia Rowe"));
            hand.Rig.Frames(3);
            var asks = hand.Card;
            game.Plugin.OpenPair(vera.Mine, vera.Identity);
            hand.Rig.Frames(5);
            check($"{where}: opened while somebody asks ({asks}), it is on whoever was looked for ({hand.Card}), and the question has its row", asks.StartsWith("Asks", StringComparison.Ordinal) && hand.Card == "Somebody Vera Lund" && hand.Now.Rows.Exists(row => row.Group == "Asks"));
            stop.Cancel();
            foreach (var request in evening.Pairing.Requests)
                evening.Pairing.Decline(request.Identity);
            hand.Page.ShowPairList();
        }

        // Shown anew the page begins with the first one who is here again, and with a list in order.
        config.MainShown = new Dictionary<string, bool> { ["Pairs"] = false };
        var again = new PairsHand(evening);
        again.Pick("Cael Dorn");
        SetPage(again.Page, SettingsWindow.Page.Keys, "Aria Vale");
        again.Rig.Frames(3);
        evening.Comes("Ana Brook");
        evening.Tick(() => evening.Pairing.NamesHere.Contains("Ana Brook"));
        again.Page.Show(SettingsWindow.Page.Pairs);
        again.Rig.Frames(3);
        check($"opened anew the list is in order without a click ({string.Join(", ", again.Names.Take(3))}), with its first one on the card ({again.Card})", again.Names[0] == "Ana Brook" && again.Card == "Somebody Ana Brook" && !again.Now.At.ContainsKey("more"));

        // The guide points at things here by name: each lies where it says, and what it is behind opens.
        GuideMarks.Active = true;
        var off = new List<string>();
        foreach (var (mark, where) in new (string, Func<Vector2>)[]
                 {
                     ("pairs-list", () => again.Row("Tali Moon").At), ("pairs-everyone", () => again.Row("Oro Finch").At), ("pairs-pairwith", () => again.Now.At["add"]),
                     ("pairs-switch", () => again.Now.At["By asking"]), ("pairs-more", () => again.Now.At["Others may ask me"]),
                 })
        {
            again.Page.ShowPairList();
            again.Rig.Frames(3);
            GuideMarks.ScrollTo(mark);
            again.Rig.Frames(12);
            var (there, at) = (GuideMarks.TryGet(mark, out var min, out var max), where());
            if (!there || at.X < min.X || at.Y < min.Y || at.X > max.X || at.Y > max.Y)
                off.Add($"{mark} ({min} to {max})");
        }

        again.Page.ShowPairList();
        again.Rig.Frames(3);
        var head = GuideMarks.TryGet("pairs-switch", out var from, out var to) && from.Y < again.Now.At["switch"].Y && to.X > again.Now.At["switch"].X;
        GuideMarks.ForgetScroll();
        GuideMarks.Active = false;
        check($"the guide's five marks lie where they say, and open what they are behind ({(off.Count == 0 ? "all" : string.Join(", ", off))}); with a person on the card its mark for the switch is the head ({head})", off.Count == 0 && head);
        evening.Done();
    }

    /// <summary> With adult content off no card, no row and no hint of the page has a word of it. </summary>
    private static void PairsEverydayClicks(Action<string, bool> check)
    {
        var evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
        var (game, pairing, config) = (evening.Game, evening.Pairing, evening.Config);
        pairing.Pick(evening.Link("Cael Dorn").Mine, evening.Link("Cael Dorn").Identity, rule => (rule.Close, rule.Cum) = (PairClose.Everyday, PairCum.Nowhere));
        pairing.PickPlays(evening.Link("Dara Finn"), PairPlays.Always);
        config.AdultContent = false;
        game.PairingTick(300);
        var hand = new PairsHand(evening);
        var said = new List<(string Where, string Words)>();
        void Look(string where) => said.Add((where, $"{hand.Said()} {hand.Said(list: true)}"));

        foreach (var name in new[] { "Mira Sol", "Lena Fair", "Oro Finch", "Cael Dorn", "Dara Finn", "Kio Aster" })
        {
            hand.Pick(name);
            Look(name);
            said.Add(($"the hint on {name}", hand.Hint(hand.Row(name).At)));
        }

        var bars = (hand.Rig.Bar("close").At.Length, hand.Rig.Bar("plays").At.Length, hand.Rig.HasBar("cum"));
        foreach (var view in new[] { "How", "Rest", "Kept", "See", "Add" })
        {
            View(hand.Page, view);
            hand.Rig.Frames(3);
            Look(view);
            hand.Rig.Wheel(-60f);
            Look(view);
            if (view == "How")
            {
                foreach (var what in new[] { "By asking", "Synced people too", "cog" })
                    said.Add(($"the hint on {what}", hand.Hint(hand.Now.At[what])));
                foreach (var help in hand.Rig.Words().Where(run => run.Text == "?" && run.Shows).ToList())
                    said.Add(("a question mark", hand.Hint(help.Middle)));
                check($"adult content off: How you pair has no switch for it ({string.Join(", ", hand.Now.At.Keys.Where(key => key.StartsWith("Others", StringComparison.Ordinal) || key.Contains("18", StringComparison.Ordinal)))})", !SettingsWindow.EveryoneSeen.Switch && !hand.Now.At.ContainsKey("18+ with people I just met"));
            }
        }

        config.EveryoneKnown = false;
        pairing.SetStage(PairStage.ByHand);
        View(hand.Page, "How");
        hand.Rig.Frames(3);
        hand.Press("Anyone near too");
        Look("the question before Anyone near");
        hand.Press("Not now");
        var stop = evening.Asks(evening.Comes("Nia Rowe"));
        hand.Rig.Frames(3);
        Look("a question");
        hand.Press("Accept");
        evening.Tick(() => pairing.IsPaired(PairCrypto.Identity("Nia Rowe", 42)));
        hand.Rig.Frames(3);
        Look("paired just now");
        hand.Press("What Nia may do");
        hand.Press("bin");
        hand.Press("bin");
        Look("removed");
        stop.Cancel();
        evening.Done();

        var slips = said.Where(one => one.Words.Contains("18+", StringComparison.Ordinal) || AdultOnly.IsMatch(one.Words) || one.Words.Contains("adult", StringComparison.OrdinalIgnoreCase)).Select(one => $"{one.Where}: {one.Words}").ToList();
        var silent = said.Where(one => one.Words.Trim().Length == 0).Select(one => one.Where).ToList();
        check($"adult content off: nothing of it on any card, row or hint ({said.Count} looked at, {(silent.Count == 0 ? "each with words" : $"nothing said by {string.Join(", ", silent)}")}; {(slips.Count == 0 ? "none" : string.Join("; ", slips))})", slips.Count == 0 && silent.Count == 0);
        check($"...and a pair has two bars, of three and two stops ({bars})", bars == (3, 2, false));
    }

    /// <summary> What a frame of each card leaves for the garbage collector once it stands, over a page without any of this. </summary>
    private static void PairsFrames(Action<string, bool> check)
    {
        var evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
        var (pairing, config) = (evening.Pairing, evening.Config);
        foreach (var name in new[] { "Oro Finch", "Bastian Overlongname" })
            pairing.KeepAway(PairCrypto.Identity(name, name == "Oro Finch" ? 42u : 56u), KeptWhy.SentAway);
        var hand = new PairsHand(evening);
        SettingsWindow.PairsNow = null;
        long Each()
        {
            hand.Rig.Settle();
            var bytes = GC.GetAllocatedBytesForCurrentThread();
            hand.Rig.Frames(100);
            return (GC.GetAllocatedBytesForCurrentThread() - bytes) / 100;
        }

        SetPage(hand.Page, SettingsWindow.Page.About, "Aria Vale");
        var none = Each();
        SetPage(hand.Page, SettingsWindow.Page.Pairs, "Aria Vale");
        var each = new List<(string View, long Bytes)>();
        foreach (var view in new[] { "Somebody", "How", "Rest", "Kept", "See", "Add" })
        {
            View(hand.Page, view);
            each.Add((view, Each() - none));
        }

        hand.Page.ShowPerson(string.Empty, PairCrypto.Identity("Lena Fair", 42));
        each.Add(("Met", Each() - none));
        check($"a frame of the page makes next to nothing for the garbage collector, whatever is on the card ({string.Join(", ", each.Select(one => $"{one.View} {one.Bytes}"))} bytes more than About with its {none})", each.All(one => one.Bytes < 3000));
        config.MainShown = null;
        evening.Done();
    }
}
