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

/// <summary> The Overview tab: the first run with no pairs, trying alone, the person cards with their rows and pills, and why nothing goes in, with the button that fixes it. </summary>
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
            seen is { PairCard: true, PairButton: "Pair with my target", PairLine: "Target a friend first." });
        var own = seen.Cards.FirstOrDefault();
        Check($"the user's own card comes first, short, with no X (\"{own?.Line}\")",
            own is { Own: true, Close: false, Edit: false } && own.Name == "Aria Vale" && own.Rows.Count == 0);
        Check($"nobody else: it says how others come in (\"{seen.EmptyLine}\"), and the header that Entwine is off (\"{MainWindow.HeaderSeen}\")",
            seen is { Empty: true, EmptyLine: "Pairs and companions show up here when they are close." } && MainWindow.HeaderSeen == "Switched off. Nothing moves.");
        fresh.Config.Enabled = true;
        OverviewOf(first, new Vector2(470, 760));
        Check($"switched on with nobody close, the header says so in words (\"{MainWindow.HeaderSeen}\")", MainWindow.HeaderSeen == "Nobody close");
        fresh.Config.Enabled = false;

        fresh.Config.PairingEnabled = true;
        var offPairing = OverviewOf(first, new Vector2(470, 760));
        Check($"pairing on but nobody targeted: the button waits and says why (\"{offPairing.PairLine}\")", offPairing is { PairCard: true, PairButton: "Pair with my target" } && offPairing.PairLine.Length > 0);
        fresh.Config.PairingEnabled = false;

        // Nobody close: the user's own character is in all the same.
        fresh.Config.Enabled = true;
        fresh.Add("Aria Vale", FakeCharacter.WithPlug(Vector3.Zero, 0f), SetupSource.Mine);
        fresh.Play(30);
        var alone = OverviewOf(first, new Vector2(470, 760));
        Shoot("overview-alone", first, new Vector2(470, 760));
        Check($"nobody close: the own card says nothing goes on (\"{alone.Cards.FirstOrDefault()?.Line}\")",
            alone.Cards.FirstOrDefault() is { Own: true, Line: "Nothing going on." });

        // One part off after an error: said in a card of its own, and the rest of the page is there as ever.
        typeof(Deformer).GetProperty(nameof(Deformer.PartOff))!.SetValue(fresh.Deformer, "Kissing");
        var partOff = OverviewOf(first, new Vector2(470, 760));
        Shoot("overview-part-off", first, new Vector2(470, 760));
        Check("one part off after an error: the user's own card is there all the same", partOff.Cards.FirstOrDefault() is { Own: true, Line: "Nothing going on." });
        typeof(Deformer).GetProperty(nameof(Deformer.PartOff))!.SetValue(fresh.Deformer, null);

        // A scene with a pair, one set up by hand and one not using Entwine.
        var game = Populated();
        game.Config.AdultContent = true;
        var main = new MainWindow(game.Plugin);
        var unpicked = OverviewOf(main, new Vector2(470, 1100)).Cards.FirstOrDefault();
        Check($"before What I do is picked, the own card says not picked, not Both, and the pill opens Body ({string.Join(", ", unpicked?.Pills ?? [])})",
            unpicked is { Own: true, PillOpensBody: true } && unpicked.Pills.SequenceEqual(["you", MainWindow.NotPicked]));
        PlayRoles.Choose(game.Config.SetupFor("Aria Vale"), PlayRole.Both);
        game.Play(10);
        var full = OverviewOf(main, new Vector2(470, 1100));
        Shoot("overview-scene", main, new Vector2(470, 1100));
        Shoot("overview-scene-430", main, new Vector2(430, 1100));
        Shoot("overview-scene-large", main, new Vector2(470, 1100) * 1.5f, 1.5f);
        Check($"with pairs there is no Pair with a friend card", !full.PairCard);
        Check($"the header says who is here in words, not a count of links (\"{MainWindow.HeaderSeen}\")",
            MainWindow.HeaderSeen.StartsWith("With ", StringComparison.Ordinal) || MainWindow.HeaderSeen.StartsWith("Holding hands with ", StringComparison.Ordinal) || MainWindow.HeaderSeen.StartsWith("Hugging ", StringComparison.Ordinal));
        Check($"the user's own card first, with its role pill: Both on a body with only a penis says gives ({string.Join(", ", full.Cards.FirstOrDefault()?.Pills ?? [])})",
            full.Cards.FirstOrDefault() is { Own: true, Close: false } mine && mine.Pills.SequenceEqual(["you", "giver"]));
        var mira = full.Cards.Find(card => card.Name == "Mira Sol");
        Check($"a pair's card: Paired and what they do, rows for holding hands, a hug and sex, no Edit ({Describe(mira)})",
            mira is { Edit: false } && mira.Pills.Contains("Paired") && mira.Pills.Count == 2 && Labels(mira).Take(3).SequenceEqual(["Hold hands", "Hug", "Sex"]));
        var brio = full.Cards.Find(card => card.Name == "Brio Two");
        Check($"one set up by hand: Only on your screen, with Edit ({Describe(brio)})", brio is { Edit: true } && brio.Pills.Contains("Only on your screen") && !brio.Pills.Contains("Only on my screen"));
        var nym = full.Cards.Find(card => card.Name == "Nym Tavi");
        Check($"one not using Entwine says so in words ({Describe(nym)})", nym != null && nym.Pills.Contains("Not using Entwine"));
        string[] numbers = ["%", " cm", "degrees"];
        var said = full.Cards.SelectMany(card => card.Rows.Select(row => row.Status).Append(card.Why).Append(card.Free)).ToList();
        Check($"no numbers on the cards: no %, cm or degrees ({string.Join(" | ", said.Where(s => numbers.Any(s.Contains)))})", !said.Any(s => numbers.Any(s.Contains)));
        Check($"what is free goes on one muted line ({string.Join(" | ", full.Cards.Select(card => card.Free).Where(f => f.Length > 0))})",
            full.Cards.Where(card => card.Free.Length > 0).All(card => card.Free.StartsWith("Free: ", StringComparison.Ordinal)));

        game.Config.AdultContent = false;
        var everyday = OverviewOf(main, new Vector2(470, 1100));
        Shoot("overview-scene-everyday", main, new Vector2(470, 1100));
        Check($"with adult content off: no Sex row and no role pill anywhere ({string.Join("; ", everyday.Cards.Select(Describe))})",
            everyday.Cards.All(card => !Labels(card).Contains("Sex") && !card.Pills.Any(p => p is "giver" or "receiver" or "both" or "just touch")));
        game.Config.AdultContent = true;

        // Switched off: nothing can move, so no card says what goes on, what could, or why not.
        game.Config.Enabled = false;
        var off = OverviewOf(main, new Vector2(470, 1100));
        Shoot("overview-off", main, new Vector2(470, 1100));
        var live = off.Cards.Where(card => card.Why.Length > 0 || card.Rows.Any(row => row.Label is "Sex" or "Hold hands" or "Hug"
            || row.Status == "now" || row.Status.StartsWith("walk side by side", StringComparison.Ordinal))).Select(Describe).ToList();
        Check($"switched off: no card has live rows or a why-not, and the own card says Entwine is off ({string.Join("; ", live)}; \"{off.Cards.FirstOrDefault()?.Line}\")",
            live.Count == 0 && off.Cards.FirstOrDefault() is { Own: true, Line: "Entwine is off." }
            && off.Cards.Where(card => !card.Own && card.Name != "Nym Tavi").All(card => card.Rows.Any(row => row.Status == "Entwine is off.")));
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
        Check($"taken out: the line names who is out now, after Bring back too (\"{outMira}\", \"{none}\", \"{outBrio}\")",
            outMira.Contains("Mira Sol", StringComparison.Ordinal) && none.Length == 0
            && outBrio.Contains("Brio Two", StringComparison.Ordinal) && !outBrio.Contains("Mira Sol", StringComparison.Ordinal));

        // Both only give, a step apart: the card says why, with the button that changes the user's own.
        var giving = TouchScene(mine: setup => PlayRoles.Choose(setup, PlayRole.Give), juno: setup => PlayRoles.Choose(setup, PlayRole.Give));
        giving.Config.AdultContent = true;
        giving.Config.IntimateMode = true;
        giving.Play(10);
        var why = new MainWindow(giving.Plugin);
        var both = OverviewOf(why, new Vector2(470, 760));
        Shoot("overview-why-both-give", why, new Vector2(470, 760));
        var juno = both.Cards.Find(card => card.Name == Juno);
        Check($"both only give: one line says so, with Change mine ({Describe(juno)})",
            juno is { Why: "You are both Giver. One of you picks Receiver or Both.", WhyButton: "Change mine" } && juno.Pills.Contains("giver"));
        why.Show(MainWindow.Tab.Intimate);
        RowsOf(why, new Vector2(470, 900));
        Check($"the Intimate tab says the same for the one closest (\"{IntimatePanel.StatusSeen}\")", IntimatePanel.StatusSeen == "You are both Giver. One of you picks Receiver or Both.");
        Shoot("intimate-status-why", why, new Vector2(470, 520));

        var hugsOff = TouchScene(mine: setup => setup.Hugs = false, juno: setup => setup.Hugs = true);
        var hugCard = OverviewOf(new MainWindow(hugsOff.Plugin), new Vector2(470, 760)).Cards.Find(card => card.Name == Juno);
        Check($"hugs off for the user: the Hug row says so, with Turn on ({Describe(hugCard)})",
            hugCard != null && hugCard.Rows.Exists(row => row is { Label: "Hug", Status: "off for you", Button: "Turn on" }));
        var junoOff = TouchScene(mine: setup => setup.Hugs = true, juno: setup => setup.Hugs = false);
        var theirsOff = OverviewOf(new MainWindow(junoOff.Plugin), new Vector2(470, 760)).Cards.Find(card => card.Name == Juno);
        Check($"hugs off for them: the Hug row names them, with no button ({Describe(theirsOff)})",
            theirsOff != null && theirsOff.Rows.Exists(row => row is { Label: "Hug", Status: "Juno has hugs off", Button: "" }));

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

    private static List<string> Labels(MainWindow.OverviewSeen.CardSeen? card) => card?.Rows.Select(row => row.Label).ToList() ?? [];

    private static string Describe(MainWindow.OverviewSeen.CardSeen? card)
        => card == null ? "no card" : $"{card.Name} [{string.Join(", ", card.Pills)}] {string.Join("; ", card.Rows.Select(r => $"{r.Label}: {r.Status}{(r.Button.Length > 0 ? $" [{r.Button}]" : string.Empty)}"))}"
                                      + (card.Why.Length > 0 ? $" why: {card.Why} [{card.WhyButton}]" : string.Empty) + (card.Free.Length > 0 ? $" {card.Free}" : string.Empty) + (card.Edit ? " Edit" : string.Empty);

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
