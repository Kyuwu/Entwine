using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Entwine.Deform;
using Entwine.Pairs;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The Overview tab: the first run with no pairs, trying alone, the large card and the tiles, and why nothing goes in, with the button that fixes it. What it does with an animation is in <see cref="OverviewMoments"/>. </summary>
internal static partial class Shots
{
    /// <summary> Returns how many of the checks failed. </summary>
    private static int OverviewShots()
    {
        var passed = 0;
        var failed = 0;
        void Check(string name, bool ok)
        {
            if (ok)
            {
                passed++;
                return;
            }

            failed++;
            Console.WriteLine($"FAIL  overview: {name}");
        }

        // The very first run: logged in, nothing paired, nobody in.
        var fresh = new FakeGame();
        fresh.LogIn("Aria Vale");
        var first = new MainWindow(fresh.Plugin);
        var seen = OverviewOf(first, new Vector2(470, 760));
        Shoot("overview-first-run", first, new Vector2(470, 760));
        Shoot("overview-first-run-430", first, new Vector2(430, 760));
        Check($"no pairs yet: the Pair with a friend card, with the pairing switch, the button for the target and what they need (\"{seen.PairButton}\", \"{seen.PairLine}\")",
            seen is { PairCard: true, PairButton: "Ask to pair", PairLine: "Click a friend in the game first." });
        Check($"nobody else: the card is about the user alone (\"{seen.Now.Name}\", \"{seen.Now.Line}\"), the user's own switches are under it ({string.Join(", ", seen.Chips.Select(c => c.Label))}), and the header says that Entwine is off (\"{MainWindow.HeaderSeen}\")",
            seen is { Now: { Name: "Just you", Line: "Entwine is off.", Buttons.Count: 0 }, Own: "Aria Vale", Tiles.Count: 0 } && seen.Chips.Select(c => c.Label).SequenceEqual(["Hands", "Hug", "Kiss"])
            && MainWindow.HeaderSeen == "Switched off. Nothing moves.");
        fresh.Config.Enabled = true;
        OverviewOf(first, new Vector2(470, 760));
        Check($"switched on with nobody close, the header says so in words (\"{MainWindow.HeaderSeen}\")", MainWindow.HeaderSeen == "Nobody close");
        fresh.Config.Enabled = false;

        fresh.Config.PairingEnabled = true;
        var offPairing = OverviewOf(first, new Vector2(470, 760));
        Check($"pairing on but nobody targeted: the button waits and says why (\"{offPairing.PairLine}\")", offPairing is { PairCard: true, PairButton: "Ask to pair" } && offPairing.PairLine.Length > 0);
        fresh.Config.PairingEnabled = false;
        (fresh.Config.AutoPair, fresh.Config.Everyone) = (true, true);
        var onAgain = OverviewOf(first, new Vector2(470, 760)).PairPublic;
        fresh.Config.Everyone = false;
        var notAgain = OverviewOf(first, new Vector2(470, 760)).PairPublic;
        fresh.Config.AutoPair = false;
        Check($"where switching pairing on brings Anyone near back, the card says so beforehand ({onAgain}, {notAgain}, {seen.PairPublic})", onAgain && !notAgain && !seen.PairPublic);

        fresh.Config.Enabled = true;
        fresh.Add("Aria Vale", FakeCharacter.WithPlug(Vector3.Zero, 0f), SetupSource.Mine);
        fresh.Play(30);
        var alone = OverviewOf(first, new Vector2(470, 760));
        Shoot("overview-alone", first, new Vector2(470, 760));
        Check($"nobody close: the card says so (\"{alone.Now.Line}\")", alone.Now is { Name: "Just you", Line: "Nobody else is near." });

        // One part off after an error: said in a card of its own, and the rest of the page is there as ever.
        typeof(Deformer).GetProperty(nameof(Deformer.PartOff))!.SetValue(fresh.Deformer, "Kissing");
        var partOff = OverviewOf(first, new Vector2(470, 760));
        Shoot("overview-part-off", first, new Vector2(470, 760));
        Check("one part off after an error: the page is there all the same", partOff.Now is { Name: "Just you", Line: "Nobody else is near." });
        typeof(Deformer).GetProperty(nameof(Deformer.PartOff))!.SetValue(fresh.Deformer, null);

        // A scene with a pair, one set up by hand and one not using Entwine.
        var game = Populated();
        game.Config.AdultContent = true;
        var main = new MainWindow(game.Plugin);
        var unpicked = OverviewOf(main, new Vector2(470, 760));
        Check($"before What I do is picked, the user's own line says not picked, not Both (\"{unpicked.Role}\")", unpicked.Role == MainWindow.NotPicked);
        PlayRoles.Choose(game.Config.SetupFor("Aria Vale"), PlayRole.Both);
        game.Play(10);
        var full = OverviewOf(main, new Vector2(470, 760));
        Shoot("overview-scene", main, new Vector2(470, 760));
        Shoot("overview-scene-430", main, new Vector2(430, 760));
        Shoot("overview-scene-large", main, new Vector2(470, 760) * 1.5f, 1.5f);
        Check("with pairs there is no Pair with a friend card", !full.PairCard);
        Check($"the header says who is here in words, not a count of links (\"{MainWindow.HeaderSeen}\")",
            MainWindow.HeaderSeen.StartsWith("With ", StringComparison.Ordinal) || MainWindow.HeaderSeen.StartsWith("Holding hands with ", StringComparison.Ordinal) || MainWindow.HeaderSeen.StartsWith("Hugging ", StringComparison.Ordinal));
        Check($"the user's own line says what they do: Both on a body with only a penis says giver (\"{full.Role}\")", full.Role == "giver");
        Check($"the card is about who holds on to the user, with what goes on and no more ({Describe(full.Now)})", full.Now is { Name: "Brio Two" or "Mira Sol", On.Count: > 0 } && full.Now.Why.Length == 0);
        Check($"everybody else who can do something has a tile, with who they are to the user ({string.Join("; ", full.Tiles.Select(Describe))})",
            full.Tiles is [{ Name: "Mira Sol" or "Brio Two", Wrong: false, Home: false }] && full.Tiles[0].Name != full.Now.Name);
        Check($"one without Entwine is a quiet line, not a tile ({string.Join("; ", full.Aside)})", full.Aside.SequenceEqual(["Without Entwine: Nym"]) || full.Aside.SequenceEqual(["Away: Nym"]));
        string[] numbers = ["%", " cm", "degrees"];
        var said = full.Tiles.Select(tile => tile.Words).Concat(full.Now.On).Append(full.Now.Line).ToList();
        Check($"no numbers in what goes on: no %, cm or degrees ({string.Join(" | ", said.Where(s => numbers.Any(s.Contains)))})", !said.Any(s => numbers.Any(s.Contains)));

        game.Config.AdultContent = false;
        var everyday = OverviewOf(main, new Vector2(470, 760));
        Shoot("overview-scene-everyday", main, new Vector2(470, 760));
        Check($"with adult content off: no word on what anybody does in play for adults, and nothing of sex ({Describe(everyday.Now)}; \"{everyday.Role}\")",
            everyday.Role.Length == 0 && everyday.Now.Pills.Count == 0 && !everyday.Now.On.Any(w => w.Contains(" in ", StringComparison.Ordinal)) && everyday.Now.Why.Length == 0);
        game.Config.AdultContent = true;

        // Switched off: nothing can move, so nothing says what goes on, or offers anything.
        game.Config.Enabled = false;
        var off = OverviewOf(main, new Vector2(470, 760));
        Shoot("overview-off", main, new Vector2(470, 760));
        Check($"switched off: the card says so and has no buttons, nothing goes on, and the tiles only say who they are ({Describe(off.Now)}; {string.Join("; ", off.Tiles.Select(Describe))})",
            off.Now is { Line: "Entwine is off.", Buttons.Count: 0, On.Count: 0, Why: "" } && off.Tiles.All(tile => tile.Words is "paired with you" or "only on your screen"));
        game.Config.Enabled = true;

        // Taken out, brought back, then another taken out: the line names the one out now.
        var party = Populated();
        foreach (var body in party.Bodies)
            body.Member.FromPairs = body.Member.Source != SetupSource.Mine;
        var leftWindow = new MainWindow(party.Plugin);
        party.Deformer.Remove(party.Deformer.Find("Mira Sol")!, byUser: true);
        party.Play(10);
        var outMira = OverviewOf(leftWindow, new Vector2(470, 1100)).LeftOut;
        party.Deformer.BringBackParty();
        party.Play(30);
        var none = OverviewOf(leftWindow, new Vector2(470, 1100)).LeftOut;
        party.Deformer.Remove(party.Deformer.Find("Brio Two")!, byUser: true);
        party.Play(10);
        var outBrio = OverviewOf(leftWindow, new Vector2(470, 1100)).LeftOut;
        Check($"taken out: the line names who is out now, after they were brought back too (\"{outMira}\", \"{none}\", \"{outBrio}\")",
            outMira.Contains("Mira Sol", StringComparison.Ordinal) && none.Length == 0
            && outBrio.Contains("Brio Two", StringComparison.Ordinal) && !outBrio.Contains("Mira Sol", StringComparison.Ordinal));

        // Both only give, a step apart: the card says why only while one of them plays an emote, with the button that changes the user's own; the Intimate tab says it either way.
        var giving = TouchScene(mine: setup => PlayRoles.Choose(setup, PlayRole.Give), juno: setup => PlayRoles.Choose(setup, PlayRole.Give));
        giving.Config.AdultContent = true;
        giving.Config.IntimateMode = true;
        giving.Play(10);
        var why = new MainWindow(giving.Plugin);
        var talk = OverviewOf(why, new Vector2(470, 760)).Now;
        giving.Deformer.Find(Juno)!.Looping = true;
        var both = OverviewOf(why, new Vector2(470, 760)).Now;
        Shoot("overview-why-both-give", why, new Vector2(470, 760));
        giving.Deformer.Find(Juno)!.Looping = false;
        Check($"both only give: nothing of it while they only stand there (\"{talk.Why}\"), and one line with Change mine once one plays an emote ({Describe(both)})",
            talk.Why.Length == 0 && both is { Name: Juno, Why: "You are both Giver. One of you picks Receiver or Both.", WhyButton: "Change mine" } && both.Pills.Contains("giver"));
        why.Show(MainWindow.Tab.Intimate);
        RowsOf(why, new Vector2(470, 900));
        Check($"the Intimate tab says the same for the one closest (\"{IntimatePanel.StatusSeen}\")", IntimatePanel.StatusSeen == "You are both Giver. One of you picks Receiver or Both.");
        Shoot("intimate-status-why", why, new Vector2(470, 520));

        var junoOff = TouchScene(mine: setup => (setup.Hugs, setup.Kiss) = (true, true), juno: setup => setup.Hugs = setup.HugBehind = setup.HugSide = setup.Kiss = false);
        var theirsOff = OverviewOf(new MainWindow(junoOff.Plugin), new Vector2(470, 760)).Now;
        Check($"hugs and kisses off for them: their menu says so (\"{theirsOff.Off}\")", theirsOff.Off == "Juno has hugs and kisses off.");

        // Of somebody just met kisses are cut on both sides, and a step for everyone else is not one for them.
        var kisses = TouchScene(mine: setup => (setup.Hugs, setup.Kiss) = (true, true), juno: setup => (setup.Hugs, setup.Kiss) = (true, false));
        string OffAs(ReceivedSetup? sent)
        {
            kisses.Deformer.Find(Juno)!.Received = sent;
            return OverviewOf(new MainWindow(kisses.Plugin), new Vector2(470, 760)).Now.Off;
        }

        var (asPair, asMet) = (OffAs(new ReceivedSetup { Trust = Trust.Pair, Whose = "Juno Ash@42" }), OffAs(new ReceivedSetup { Trust = Trust.Stranger, Whose = "Juno Ash@42" }));
        Check($"no kisses with somebody just met is not told as their choice (\"{asPair}\", \"{asMet}\")", asPair == "Juno has kisses off." && asMet == "No kisses with somebody you just met.");
        var forRest = OffAs(new ReceivedSetup { Trust = Trust.Pair, Whose = "Juno Ash@42", Close = Entwine.Pairing.PairClose.Friends });
        kisses.Config.PairRules = [new Entwine.Pairing.PairRule { Mine = kisses.Plugin.Pairing.Identity, Identity = "Juno Ash@42", Own = true, Close = Entwine.Pairing.PairClose.Friends }];
        var forThem = OffAs(new ReceivedSetup { Trust = Trust.Pair, Whose = "Juno Ash@42", Close = Entwine.Pairing.PairClose.Friends });
        Check($"what was picked for everyone else is not said to be picked for them (\"{forRest}\", \"{forThem}\")", forRest == "You picked As friends for everyone else, on Pairs." && forThem == "You picked As friends for Juno, on Pairs.");
        var otherWays = TouchScene(mine: setup => (setup.Hugs, setup.HugBehind, setup.Kiss) = (false, true, false), juno: setup => (setup.Hugs, setup.HugBehind, setup.HugSide) = (true, false, false));
        var ways = OverviewOf(new MainWindow(otherWays.Plugin), new Vector2(470, 760));
        Check($"only From behind on for the user: Hug is on for them, and that the other one has another kind is said (\"{ways.Now.Off}\")",
            ways.Chips.Exists(c => c is { Label: "Hug", On: true }) && ways.Now.Off == "Juno has other kinds of hugs on than you.");

        var (more, wrong) = OverviewMoments();
        passed += more;
        failed += wrong;

        // Setting up by hand is only in Settings, Help and fixes, behind Developer tools and its own switch.
        var settings = new SettingsWindow(game.Plugin);
        game.Config.DebugSetups = false;
        game.Config.DeveloperTools = true;
        SetPage(settings, SettingsWindow.Page.Tools, "Brio Two");
        var byHandOff = RowsOf(settings, new Vector2(800, 2600)).Select(row => row.Label).ToList();
        Check($"Help and fixes, Developer tools on: the switch for setting up by hand ({string.Join(", ", byHandOff)})", byHandOff.Contains("Set up other characters by hand"));
        Shoot("settings-tools-byhand-off", settings, new Vector2(800, 1100));
        game.Config.DebugSetups = true;
        Shoot("settings-tools-byhand-on", settings, new Vector2(800, 1100));
        game.Config.DeveloperTools = false;
        var byHandHidden = RowsOf(settings, new Vector2(800, 2600)).Select(row => row.Label).ToList();
        Check($"...and with Developer tools off it is not there, only a line that it is on, with Turn it off ({string.Join(", ", byHandHidden)})", !byHandHidden.Contains("Set up other characters by hand"));

        Console.WriteLine($"overview: {passed} passed, {failed} failed");
        return failed;
    }

    private static string Describe(MainWindow.OverviewSeen.PersonSeen card)
        => $"{card.Name} [{string.Join(", ", card.Pills)}] \"{card.Line}\" {string.Join(", ", card.On)} ({string.Join(", ", card.Buttons.Select(b => b.May ? b.Label : $"no {b.Label}"))})"
            + (card.Story.Length > 0 ? $" \"{card.Story}\"" : string.Empty) + (card.Why.Length > 0 ? $" why: {card.Why} [{card.WhyButton}]" : string.Empty);

    private static string Describe(MainWindow.OverviewSeen.TileSeen tile) => $"{tile.Name}: {tile.Words}{(tile.Wrong ? " (!)" : string.Empty)}";

    /// <summary> Draws a window on the Overview tab a few frames, as <see cref="Shoot"/> does, and returns what the tab showed in the last. </summary>
    private static MainWindow.OverviewSeen OverviewOf(Window window, Vector2 size)
    {
        var margin = new Vector2(20, 20);
        var screen = new Screen((int)(size.X + margin.X * 2), (int)(size.Y + margin.Y * 2), fonts);
        Theme.PushIconFont = () =>
        {
            ImGui.PushFont(screen.IconFont);
            return FontPop.Instance;
        };

        var seen = new MainWindow.OverviewSeen();
        try
        {
            for (var frame = 0; frame < 6; frame++)
            {
                if (frame == 5)
                    MainWindow.OverviewSeenNow = seen;

                screen.Frame(() =>
                {
                    window.PreDraw();
                    ImGui.SetNextWindowPos(margin);
                    ImGui.SetNextWindowSize(size);
                    ImGui.Begin(window.WindowName, window.Flags | ImGuiWindowFlags.NoCollapse);
                    window.Draw();
                    ImGui.End();
                    window.PostDraw();
                });
            }
        }
        finally
        {
            MainWindow.OverviewSeenNow = null;
        }

        return seen;
    }
}
