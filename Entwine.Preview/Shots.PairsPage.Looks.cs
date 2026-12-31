using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Interface;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> That what the Pairs page says is so, and that nothing on it is cut, gets narrower or moves away: part of the group pairspage, ENTWINE_STATE=clicks-looks for this alone. </summary>
internal static partial class Shots
{
    private static readonly (string Name, Action<Action<string, bool>> Run)[] PairsLooks =
    [
        ("clicks-looks-kept", PairsKeptLooks), ("clicks-looks-met", PairsMetLooks), ("clicks-looks-how", PairsHowLooks), ("clicks-looks-see", PairsSeeLooks), ("clicks-looks-card", PairsCardLooks), ("clicks-looks-foot", PairsFootLooks),
    ];

    /// <summary> Returns how many of the checks failed. </summary>
    private static int PairsPageLooks()
    {
        var (passed, failed) = (0, 0);
        var say = Environment.GetEnvironmentVariable("ENTWINE_SAY") == "1";
        void Check(string name, bool ok)
        {
            (passed, failed) = ok ? (passed + 1, failed) : (passed, failed + 1);
            if (say || !ok)
                Console.WriteLine($"{(ok ? "ok  " : "FAIL")}  pairs page, looks: {name}");
        }

        foreach (var (name, run) in PairsLooks)
        {
            if (!Wanted(name))
                continue;
            run(Check);
            PairRig.Done();
            SettingsWindow.PairsNow = null;
        }

        if (passed + failed > 0)
            Console.WriteLine($"the Pairs page, how it looks and what it says: {passed} passed, {failed} failed");
        return failed;
    }

    /// <summary> The page in one of its three widths, or in a window of another height. </summary>
    private static (PairRig Rig, SettingsWindow Page, SettingsWindow.PairsSeen Now) PairsAt(FakeGame game, int wide, float high = 0f)
    {
        var size = PairsWide.First(one => one.Page == wide).Window;
        var (window, page) = PairsWindow(game, tab: wide != 566);
        var now = SettingsWindow.PairsNow = new();
        return (new PairRig(window, high > 0f ? size with { Y = high } : size), page, now);
    }

    /// <summary> The words that stand on the card, from this far down. </summary>
    private static string OnCard(PairRig rig, float from = 0f) => string.Join(" ", rig.Words().Where(run => !run.Sign && run.Shows && run.Min.Y > from
        && run.Window.Contains("/pair", StringComparison.Ordinal) && !run.Window.Contains("/pairlist_", StringComparison.Ordinal)).Select(run => run.Text));

    private static string HintAt(PairRig rig, Vector2 at)
    {
        rig.Hover(at);
        var said = string.Join(" ", rig.Words().Where(run => run.Window.Contains("Tooltip", StringComparison.Ordinal)).Select(run => run.Text));
        rig.Away();
        return said;
    }

    /// <summary> Kept away: whoever is let back keeps their line until the card is left, so a second click hits nobody else, and a name is whole however narrow it is. </summary>
    private static void PairsKeptLooks(Action<string, bool> check)
    {
        foreach (var wide in new[] { 566, 406 })
        {
            var evening = new PairsEvening(PairStage.Everyone, away: false);
            var pairing = evening.Pairing;
            foreach (var (name, world) in new[] { ("Ivo Marr", 56u), ("Pim Orrin", 42u), ("Sel Tarn", 56u) })
                pairing.KeepAway(PairCrypto.Identity(name, world), KeptWhy.SentAway);
            var (rig, page, now) = PairsAt(evening.Game, wide);
            void Open(string view)
            {
                View(page, view);
                rig.Frames(3);
                Put(page, "cardSince", 0L);
                rig.Frames(1);
            }

            (string Name, string Group, bool Here, string Sign, Vector2 At)[] Rows() => [.. now.Rows.Where(row => row.Group == "Kept")];
            Open("Kept");
            var before = Rows();
            var words = rig.Words().Where(run => run.Shows).Select(run => run.Text).ToList();
            check($"{wide}: the whole name and the whole reason stand there ({string.Join(", ", before.Select(row => row.Name))})", before.Length == 3 && before.All(row => words.Contains(row.Name)) && words.Count(text => text == "You sent them away") == 3);
            rig.Click(before[0].At, stays: true);
            rig.Click(before[0].At);
            var after = Rows();
            check($"{wide}: a double click on Let back is for one of them alone ({string.Join(", ", pairing.KeptAway.Select(one => one.Identity))}), and no line moves ({string.Join("; ", after.Select(row => $"{row.Name} {row.Sign} {row.At}"))})",
                pairing.KeptAway.Count == 2 && after.Length == 3 && after.Select(row => (row.Name, row.At.Y)).SequenceEqual(before.Select(row => (row.Name, row.At.Y))) && OnCard(rig).Contains("Done", StringComparison.Ordinal));
            pairing.KeepAway(PairCrypto.Identity("Wilhelmina Overlongname", 73), KeptWhy.SentAway);
            rig.Frames(2);
            after = Rows();
            check($"{wide}: one who comes in meanwhile stands under them, so nobody moves then either, however long the name is ({string.Join(", ", after.Select(row => row.Name))})",
                after.Length == 4 && after.Take(3).Select(row => (row.Name, row.At.Y)).SequenceEqual(before.Select(row => (row.Name, row.At.Y))) && after[3].Name == "Wilhelmina Overlongname");
            Open("How");
            var door = OnCard(rig).Contains("3 people", StringComparison.Ordinal);
            Open("Kept");
            words = rig.Words().Where(run => run.Shows).Select(run => run.Text).ToList();
            check($"{wide}: opened anew, whoever is back is off the list, and every name is whole ({string.Join(", ", Rows().Select(row => row.Name))})",
                door && Rows().Select(row => row.Name).SequenceEqual(["Wilhelmina Overlongname", .. before.Skip(1).Select(row => row.Name)]) && Rows().All(row => words.Contains(row.Name)));
            evening.Done();
        }
    }

    /// <summary> The card of somebody just met says what they really get, and what really helps. </summary>
    private static void PairsMetLooks(Action<string, bool> check)
    {
        var evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
        var (game, pairing, config) = (evening.Game, evening.Pairing, evening.Config);
        var hand = new PairsHand(evening);
        string Met(string name)
        {
            hand.Pick(name);
            return hand.Now.Text;
        }

        void Rest(PairClose close)
        {
            pairing.Pick(string.Empty, string.Empty, rule => rule.Close = close);
            hand.Rig.Frames(3);
        }

        // They ended the pair, and what was picked for them holds as long as it is on the list.
        evening.Pick("Zara Vale", close: PairClose.Friends);
        evening.EndsAndMeets("Zara Vale");
        hand.Rig.Frames(3);
        var (zara, oro) = (evening.Link("Zara Vale").Identity, PairCrypto.Identity("Oro Finch", 42));
        Rest(PairClose.HandsOff);
        var said = Met("Zara Vale");
        check($"met again, with choices of their own above everyone's: it says what they may do ({pairing.CloseOf(zara)}, \"{said}\")", pairing.CloseOf(zara) == PairClose.Friends && said.Contains("can hug you", StringComparison.Ordinal) && !said.Contains("No hugs", StringComparison.Ordinal));
        said = Met("Oro Finch");
        check($"with nothing picked for them alone it is what everyone else may do (\"{said}\")", pairing.CloseOf(oro) == PairClose.HandsOff && said.Contains("No hugs and no touch, as you picked Hands off for everyone else.", StringComparison.Ordinal));
        pairing.Pick(game.Identity, oro, rule => rule.Close = PairClose.All);
        said = Met("Oro Finch");
        check($"more was picked for them once, but they are no pair any more: it is what everyone else may do (\"{said}\")", pairing.CloseOf(oro) == PairClose.HandsOff && said.Contains("as you picked Hands off for everyone else.", StringComparison.Ordinal));
        Rest(PairClose.All);
        pairing.Pick(game.Identity, oro, rule => rule.Close = PairClose.HandsOff);
        said = Met("Oro Finch");
        check($"Hands off picked for them alone is said as that ({pairing.CloseOf(oro)}, \"{said}\")", pairing.CloseOf(oro) == PairClose.HandsOff && said.Contains("No hugs and no touch, as you picked Hands off for them.", StringComparison.Ordinal));
        check($"...and what your hands do they see all the same (\"{said}\")", said.Contains("what your hands do", StringComparison.Ordinal));
        pairing.Pick(game.Identity, zara, rule => rule.Close = PairClose.HandsOff);
        said = Met("Zara Vale");
        check($"...for one who is on the list still as well (\"{said}\")", said.Contains("as you picked Hands off for them.", StringComparison.Ordinal));
        said = Met("Bastian Overlongname");
        check($"somebody met without 18+ sees what your hands do, and it says so (\"{said}\")", said.Contains("what your hands do", StringComparison.Ordinal) && said.Contains("No kisses, nothing 18+.", StringComparison.Ordinal));

        // Whom nothing comes from.
        evening.Meet(["Ivy Marsh"], [], "Ivy Marsh");
        ((Dictionary<string, long>)typeof(PairService).GetField("silentLights", AnyOf)!.GetValue(pairing)!)[PairCrypto.Identity("Ivy Marsh", 42)] = 0;
        hand.Rig.Frames(3);
        hand.PressList("more");
        said = Met("Ivy Marsh");
        check($"of one who sends nothing it says only what is known, and that they can be asked (\"{said}\")", said.Contains("You can ask them to pair.", StringComparison.Ordinal) && !said.Contains("remove", StringComparison.Ordinal) && hand.Now.At.ContainsKey("Ask to pair"));
        config.AdultContent = false;
        said = $"{Met("Lena Fair")} {Met("Bastian Overlongname")}";
        check($"with adult content off nothing of it is said (\"{said}\")", !said.Contains("18", StringComparison.Ordinal) && said.Contains("what your hands do", StringComparison.Ordinal));
        config.AdultContent = true;
        evening.Done();

        // A pair that came apart: what a new yes brings back, and what not.
        var other = new PairsEvening(PairStage.ByHand, away: false);
        hand = new PairsHand(other);
        other.Ends("Mira Sol");
        other.Ends("Zara Vale");
        hand.Rig.Frames(3);
        hand.Pick("Mira Sol");
        var (yes, plain) = (hand.Hint(hand.Now.At["Ask to pair"]), string.Empty);
        hand.Pick("Zara Vale");
        plain = hand.Hint(hand.Now.At["Ask to pair"]);
        check($"paired again their animations ask first, and where there was a yes that is said (\"{yes}\"; \"{plain}\")", yes.Contains("Their animations ask first again.", StringComparison.Ordinal) && plain == "They say yes, and you are paired again.");
        other.Done();
    }

    /// <summary> How you pair: what a lower step stops is said before it is picked, and of the sync plugins only what is known. </summary>
    private static void PairsHowLooks(Action<string, bool> check)
    {
        var evening = new PairsEvening(PairStage.Everyone);
        var (game, pairing, config) = (evening.Game, evening.Pairing, evening.Config);
        var hand = new PairsHand(evening);
        var rig = hand.Rig;
        View(hand.Page, "How");
        hand.Ready();
        var many = hand.Hint(hand.Now.At["By asking"]);
        foreach (var link in config.Links!)
            link.Auto = link.Name == "Tali Moon";
        var one = hand.Hint(hand.Now.At["By asking"]);
        foreach (var link in config.Links!)
            link.Auto = false;
        var none = hand.Hint(hand.Now.At["By asking"]);
        check($"the hint on By asking says that synced pairs wait then, while there are any (\"{many}\"; \"{one}\"; \"{none}\")", many.EndsWith("Your 5 synced pairs then wait until you pick Synced people too again.", StringComparison.Ordinal)
            && one.EndsWith("Your synced pair then waits until you pick Synced people too again.", StringComparison.Ordinal) && none == SettingsWindow.StageLine(PairStage.ByHand));

        // Mira was paired with by asking, and stands beside the user: she is synced too.
        List<nint> synced = [];
        game.SyncPlugins["LightlessSync.GetHandledAddresses"] = () => synced;
        pairing.SetStage(PairStage.AutoAsk);
        evening.Tick(() => pairing.SyncPluginsFound.Count == 1);
        rig.Frames(3);
        var nobody = hand.Said();
        check($"with nobody synced near it says only through which plugin (\"{nobody}\")", nobody.Contains("Through Lightless.", StringComparison.Ordinal) && !nobody.Contains("Nobody of it", StringComparison.Ordinal));
        synced.Add(game.Players.First(player => player.Name == "Mira Sol").Address);
        evening.Tick(() => pairing.AutoNearby > 0);
        rig.Frames(3);
        var asked = hand.Said();
        synced.Add(game.Players.First(player => player.Name == "Tali Moon").Address);
        pairing.KeepAway(evening.Link("Tali Moon").Identity, KeptWhy.SaidNo);
        evening.Tick(() => pairing.AutoNearby > 1);
        rig.Frames(3);
        var both = hand.Said();
        check($"whoever is near and synced counts, paired by asking or kept away as well ({pairing.AutoNearby})", asked.Contains("Through Lightless. 1 synced player near you.", StringComparison.Ordinal) && both.Contains("Through Lightless. 2 synced players near you.", StringComparison.Ordinal));
        game.SyncPlugins["Snowcloak.GetHandledAddresses"] = () => synced;
        evening.Tick(() => pairing.SyncPluginsFound.Count == 2);
        rig.Frames(3);
        both = hand.Said();
        game.SyncPlugins.Remove("LightlessSync.GetHandledAddresses");
        evening.Tick(() => pairing.SyncPluginsFound.Count == 1);
        rig.Frames(3);
        check("a sync plugin that is switched off is not named any more", both.Contains("Through Lightless, Snowcloak. 2 synced", StringComparison.Ordinal) && hand.Said().Contains("Through Snowcloak. 2 synced", StringComparison.Ordinal));

        // Before the first time: what they get, with and without what is for adults.
        config.EveryoneKnown = false;
        hand.Press("Anyone near too");
        var question = hand.Said();
        config.AdultContent = false;
        rig.Frames(2);
        var everyday = hand.Said();
        config.AdultContent = true;
        check($"the question before Anyone near says that they see what your hands do (\"{everyday}\")", SettingsWindow.EveryoneSeen.Asks && question.Contains("what your hands do", StringComparison.Ordinal) && everyday.Contains("what your hands do", StringComparison.Ordinal) && !everyday.Contains("18", StringComparison.Ordinal));
        config.EveryoneKnown = true;

        // However narrow it is, the names of the steps can be read.
        foreach (var wide in PairsWide.Select(static size => size.Page))
        {
            var (tight, page, _) = PairsAt(game, wide);
            View(page, "How");
            tight.Frames(3);
            var steps = tight.Words().Where(run => !run.Sign && Ui.StagesSeen.Exists(at => MathF.Abs(run.Middle.X - at.X) < 60f && MathF.Abs(run.Middle.Y - at.Y) < 8f)).ToList();
            check(FormattableString.Invariant($"{wide}: the three steps stand there large enough to read ({string.Join(", ", steps.Select(run => FormattableString.Invariant($"{run.Text} {run.Size:0.00}")))})"),
                steps.Count == 3 && steps.All(run => run.Size >= LeastWords) && (wide == 406 || steps[0].Text == "By asking"));
        }

        evening.Done();
    }

    /// <summary> What others can see: what comes in stands under whom it comes from, and the server's address is whole. </summary>
    private static void PairsSeeLooks(Action<string, bool> check)
    {
        var evening = new PairsEvening(PairStage.Everyone, met: ["Lena Fair", "Oro Finch"]);
        var (game, config) = (evening.Game, evening.Config);
        var setup = CharacterSetup.CreateDefault("Rhea Dusk");
        setup.Sanitize();
        var (code, tick) = (ShareCode.EncodeForPairs(setup), Environment.TickCount64);
        game.Deformer.Pairs.Set(77, code, tick, out _);
        game.Deformer.Pairs.Settle(static index => index == 77 ? (1077UL, "Rhea Dusk") : null, tick);

        // As the pairing hands them over, but settled at once: nobody stands in the game's own list here.
        string[] senders = ["Mira Sol", "Tali Moon", "Lena Fair", "Oro Finch"];
        for (var i = 0; i < senders.Length; i++)
            game.Deformer.Links.Set(80 + i, code, tick, out _, i < 2 ? Entwine.Pairs.Trust.Pair : i == 2 ? Entwine.Pairs.Trust.Light : Entwine.Pairs.Trust.Stranger, whose: senders[i]);
        game.Deformer.Links.Settle(index => index >= 80 && index < 80 + senders.Length ? ((ulong)(1000 + index), senders[index - 80]) : null, tick);
        var (rig, page, _) = PairsAt(game, 566, high: 1500f);
        View(page, "See");
        rig.Frames(4);
        string[] titles = ["Your pairs", "People you just met, on Anyone near", "Your sync plugin", "The Entwine server"];
        var said = OnCard(rig);
        var starts = titles.Select(title => said.IndexOf(title, StringComparison.Ordinal)).ToList();
        string Under(int k) => starts[k] < 0 || starts[k + 1] < 0 ? string.Empty : said[starts[k]..starts[k + 1]];
        check($"what comes in stands under whom it comes from: pairs (\"{Under(0)}\")", Under(0).Contains("Mira Sol:", StringComparison.Ordinal) && Under(0).Contains("Tali Moon:", StringComparison.Ordinal) && !Under(0).Contains("Lena Fair", StringComparison.Ordinal) && !Under(0).Contains("Rhea Dusk", StringComparison.Ordinal));
        check($"...people just met (\"{Under(1)}\")", Under(1).Contains("Lena Fair:", StringComparison.Ordinal) && Under(1).Contains("Oro Finch:", StringComparison.Ordinal) && !Under(1).Contains("Mira Sol", StringComparison.Ordinal));
        check($"...and your sync plugin (\"{Under(2)}\")", Under(2).Contains("Rhea Dusk:", StringComparison.Ordinal) && !Under(2).Contains("Mira Sol", StringComparison.Ordinal));
        check("people just met see what your hands do, and it says so", Under(1).Contains("what your hands do", StringComparison.Ordinal));
        config.AdultContent = false;
        rig.Frames(4);
        said = OnCard(rig);
        check("...without a word of what is for adults while that is off", said.Contains("what your hands do. A hug", StringComparison.Ordinal) && !said.Contains("18", StringComparison.Ordinal));
        config.AdultContent = true;

        foreach (var wide in PairsWide.Select(static size => size.Page))
        {
            (rig, page, var now) = PairsAt(game, wide);
            View(page, "See");
            Put(page, "showAddress", true);
            rig.Frames(3);
            rig.Wheel(-60f);
            rig.Wheel(-60f);
            var words = rig.Words();
            var box = words.Find(run => run.Shows && run.Text.StartsWith("https", StringComparison.Ordinal));
            check($"{wide}: the server's address is whole in its box (\"{box.Text}\"), with Default and Check", box.Text == HttpMailbox.DefaultAddress && words.Exists(run => run.Text == "Default" && run.Shows) && words.Exists(run => run.Text == "Check" && run.Shows));
        }

        evening.Done();
    }

    /// <summary> The card itself: the sign beside the name, the picture from border to border, and that nothing gets narrower once it has to be scrolled. </summary>
    private static void PairsCardLooks(Action<string, bool> check)
    {
        var evening = new PairsEvening(PairStage.ByHand);
        var (game, pairing, config) = (evening.Game, evening.Pairing, evening.Config);
        var (fenn, longest) = (evening.Link("Fenn Oakley"), game.Paired("Wwwwwwwwwwwwwwwwwwww Mmmmmmmmm", 42, "Mandragora"));
        var sign = ((char)FontAwesomeIcon.QuestionCircle).ToString();
        foreach (var wide in PairsWide.Select(static size => size.Page))
        {
            var (rig, page, now) = PairsAt(game, wide);
            foreach (var (link, title) in new[] { (fenn, "Fenn Oakley"), ((PairLink?)null, "Everyone else") })
            {
                page.ShowPerson(link?.Mine ?? string.Empty, link?.Identity ?? string.Empty);
                rig.Frames(4);
                var words = rig.Words();
                var name = words.Find(run => run.Text == title && run.Size > 1.1f);
                var help = words.Find(run => run.Sign && run.Text == sign && MathF.Abs(run.Middle.Y - name.Middle.Y) < 8f && run.Min.X > name.Max.X);
                var says = help.Text != null ? HintAt(rig, help.Middle) : string.Empty;
                config.AdultContent = false;
                rig.Frames(2);
                var everyday = help.Text != null ? HintAt(rig, help.Middle) : string.Empty;
                config.AdultContent = true;
                rig.Frames(2);
                check($"{wide}: beside {title} is a sign that says what a pick is worth (\"{name.Text}\", \"{says}\")", name.Text == title && help.Min.X - name.Max.X is > 2f and < 14f && says.Contains("What you pick holds on your screen at once.", StringComparison.Ordinal)
                    && says.Contains("A friend of you both may still see the two of you together.", StringComparison.Ordinal) && says.Contains("A very still 18+ animation", StringComparison.Ordinal) && everyday.Length > 0 && !everyday.Contains("18", StringComparison.Ordinal));
                var pause = words.Find(run => run.Text == "Pause");
                check($"{wide}: ...and it does not lie over Pause", link == null || pause.Text == "Pause" && help.Max.X < pause.Min.X - 20f);
            }

            page.ShowPerson(fenn.Mine, fenn.Identity);
            rig.Frames(4);
            var whole = HintAt(rig, rig.Words().Find(run => run.Text == "Fenn Oakley" && run.Size > 1.1f).Middle);
            page.ShowPerson(longest.Mine, longest.Identity);
            rig.Frames(4);
            var cut = HintAt(rig, rig.Words().Find(run => run.Text.StartsWith("Wwww", StringComparison.Ordinal) && run.Size > 1.1f).Middle);
            check($"{wide}: on the name itself is their world, and all of a name that is cut (\"{whole}\"; \"{cut}\")", whole == "Fenn Oakley, Lich" && cut == "Wwwwwwwwwwwwwwwwwwww Mmmmmmmmm Mandragora");

            // High enough to need no scrolling, and too low for that: the same width for all of it.
            var mira = evening.Link("Mira Sol");
            pairing.Pause(mira.Mine, mira.Identity, null);
            game.PairingTick();
            var seen = new List<(float Most, float From, float To, float First, float Last, float Bar)>();
            foreach (var high in new[] { 900f, 440f })
            {
                (rig, page, _) = PairsAt(game, wide, high);
                page.ShowPerson(mira.Mine, mira.Identity);
                rig.Settle();
                var (place, bars, person) = (PairPicture.PlaceSeen, rig.Bar("close").At, PairRig.Page);
                seen.Add((rig.Scroll("pairperson").Most, place.Min.X, place.Max.X, bars[0].X, bars[^1].X, (person.BarMin.X + person.BarMax.X) * 0.5f));
                var lies = PairsLies(rig);
                check($"{wide}, {high:0} high, paused: nothing is cut or lies over anything ({string.Join("; ", lies)})", lies.Count == 0);
            }

            var (free, tight) = (seen[0], seen[1]);
            check(FormattableString.Invariant($"{wide}: a card that scrolls is as wide as one that does not ({tight.Most:0} to scroll; picture {free.From:0} to {free.To:0} and {tight.From:0} to {tight.To:0}, stops {free.First:0} to {free.Last:0} and {tight.First:0} to {tight.Last:0})"),
                free.Most == 0f && tight.Most > 0f && free with { Most = 0f } == tight with { Most = 0f });
            check(FormattableString.Invariant($"{wide}: ...and the bar for how long stands in the middle of the picture ({tight.Bar:0.0} of {(tight.From + tight.To) * 0.5f:0.0})"), MathF.Abs(tight.Bar - (tight.From + tight.To) * 0.5f) < 1.1f);

            // The thin bar at its side: a press under its grip goes down, and so does the wheel.
            var side = new Vector2(tight.To - 4f, 20f + 440f - 24f);
            rig.Click(side);
            rig.Frames(3);
            var pressed = rig.Scroll("pairperson").At;
            rig.Wheel(40f);
            var back = rig.Scroll("pairperson").At;
            rig.Wheel(-1f);
            check(FormattableString.Invariant($"{wide}: it can be scrolled at its side, and with the wheel ({pressed:0}, {back:0}, {rig.Scroll("pairperson").At:0})"), pressed > 0f && back == 0f && rig.Scroll("pairperson").At > 0f);
            pairing.Resume(mira.Mine, mira.Identity);
            game.PairingTick();
        }

        evening.Done();
    }

    /// <summary> The lines at the bottom of a pair's card: whole, however narrow it is, with the two signs always at the same place. </summary>
    private static void PairsFootLooks(Action<string, bool> check)
    {
        var game = PairPageGame();
        var (pairing, config) = (game.Pairing, game.Config);
        config.MainShown = new Dictionary<string, bool> { ["Pairs"] = true };
        var (mira, kio, lina) = (LinkNamed(game, "Mira Sol"), LinkNamed(game, "Kio Aster"), LinkNamed(game, "Lina Faye"));
        foreach (var wide in PairsWide.Select(static size => size.Page))
        {
            ForgetPicks(game);
            var (rig, page, now) = PairsAt(game, wide, high: 760f);
            var wrong = new List<string>();
            var places = new List<(Vector2 Like, Vector2 Bin)>();
            void Look(string when)
            {
                rig.Frames(3);
                var foot = OnCard(rig, rig.Bar("cum").At[0].Y + 16f);
                var meant = $"{PairRig.Page.First} {PairRig.Page.Second}".Trim();
                // Under the line about another character of the user's own they can be asked, so that one can count too.
                if (foot != meant && foot != $"{meant} Ask to pair")
                    wrong.Add($"{when}: \"{foot}\" of \"{meant}\"");
                places.Add((PairRig.Page.LikeAt, PairRig.Page.BinAt));
            }

            page.ShowPerson(mira.Mine, mira.Identity);
            foreach (var cum in new[] { PairCum.Nowhere, PairCum.Body, PairCum.Inside })
            {
                pairing.Pick(mira.Mine, mira.Identity, rule => rule.Cum = cum);
                Look($"an older Entwine, {cum}");
            }

            pairing.PickPlays(mira, PairPlays.Always);
            mira.AsksAgain = true;
            Look("after a Stop");
            pairing.PickPlays(mira, PairPlays.Always);
            rig.Click(PairRig.Page.BinAt);
            Look("the bin asks");
            Put(page, "removeArmed", null);
            pairing.Pick(mira.Mine, mira.Identity, rule => rule.Close = PairClose.Friends);
            Look("one line again");
            game.LogIn("Tessa Rill");
            game.PairingTick();
            Look("another character");
            game.LogIn("Aria Vale");
            game.PairingTick();
            check($"{wide}: every word at the bottom of the card stands there ({string.Join("; ", wrong)})", wrong.Count == 0);
            check($"{wide}: ...and the two signs keep their place whatever it says ({string.Join(", ", places.Distinct())})", places.Distinct().Count() == 1 && places[0].Like.X > 0f);

            wrong.Clear();
            pairing.Pick(kio.Mine, kio.Identity, rule => rule.Cum = PairCum.Body);
            page.ShowPerson(kio.Mine, kio.Identity);
            Look("not known how old");
            page.ShowPerson(string.Empty, string.Empty);
            pairing.Pick(string.Empty, string.Empty, rule => rule.Cum = PairCum.Body);
            Look("everyone else");
            check($"{wide}: ...also while it is not known how old their Entwine is, and for everyone else ({string.Join("; ", wrong)})", wrong.Count == 0);
            ForgetPicks(game);

            // Scrolled to its end, the bin stays under the mouse when its question is shorter than what stood there.
            pairing.Pick(mira.Mine, mira.Identity, rule => rule.Cum = PairCum.Body);
            (rig, page, now) = PairsAt(game, wide, high: 440f);
            page.ShowPerson(mira.Mine, mira.Identity);
            rig.Settle();
            rig.Wheel(-40f);
            var bin = PairRig.Page.BinAt;
            rig.Click(bin, stays: true);
            rig.Frames(3);
            var (there, asks) = (PairRig.Page.BinAt, PairRig.Page.First);
            rig.Away();
            check($"{wide}: in a low window the bin stays where it is while it asks ({bin}, {there}, \"{asks}\")", rig.Scroll("pairperson").Most > 0f && bin == there && asks == "Click again to remove Mira.");
            Put(page, "removeArmed", null);
            ForgetPicks(game);
        }

        // A trouble with a long line, beside both signs.
        game.Mailbox.PutAnswer = static (kind, _) => kind == MailKind.Box ? PutResult.Refused : null;
        pairing.PickPlays(lina, PairPlays.Everyday);
        pairing.Pick(lina.Mine, lina.Identity, rule => rule.Cum = PairCum.Body);
        WaitFor(() =>
        {
            game.PairingTick();
            return pairing.StatusOf(lina).Problem.Length > 0;
        });
        foreach (var wide in PairsWide.Select(static size => size.Page))
        {
            var (rig, page, _) = PairsAt(game, wide, high: 760f);
            page.ShowPerson(lina.Mine, lina.Identity);
            rig.Frames(4);
            var foot = OnCard(rig, rig.Bar("cum").At[0].Y + 16f);
            check($"{wide}: what does not work is said whole (\"{foot}\")", foot.Length > 0 && foot == PairRig.Page.First && foot.EndsWith('.'));
        }

        game.Mailbox.PutAnswer = null;
        config.MainShown = null;
    }
}
