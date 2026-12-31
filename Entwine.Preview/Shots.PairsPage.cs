using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The Pairs page as a whole, in every state people will see: in the settings as they first open, and as a tab of the main window.
/// ENTWINE_STATE narrows it to states with these words in their names. </summary>
internal static partial class Shots
{
    private static readonly (string Name, uint World, string WorldName)[] PairsAway =
    [
        ("Ana Brook", 42, "Phoenix"), ("Cael Dorn", 56, "Lich"), ("Dara Finn", 42, "Phoenix"), ("Elio Marsh", FakeGame.HomeWorld, FakeGame.HomeWorldName), ("Fenn Oakley", 56, "Lich"), ("Hana Rook", 42, "Phoenix"),
        ("Ida Lorne", 56, "Lich"), ("Jory Pell", FakeGame.HomeWorld, FakeGame.HomeWorldName), ("Kio Aster", 56, "Lich"), ("Lior Vance", 42, "Phoenix"), ("Maren Holt", 66, "Odin"), ("Nym Tavi", FakeGame.HomeWorld, FakeGame.HomeWorldName),
        ("Orla Quill", 42, "Phoenix"), ("Pax Winter", 56, "Lich"), ("Runa Frey", 66, "Odin"), ("Sorin Blake", FakeGame.HomeWorld, FakeGame.HomeWorldName), ("Vera Lund", 42, "Phoenix"), ("Wren Hollis", 56, "Lich"),
    ];

    private static readonly string[] MorePairs = ["Aldo Birch", "Bea Thorn", "Cleo Hart", "Dov Ember", "Edda Lark", "Finn Oake", "Gwen Ash", "Hugo Reed", "Iris Cole", "Jun Vale", "Kara Wynn", "Leif Stone", "Maya Fenn", "Noor Wells", "Otis Crane", "Pia Snow", "Quinn Marlow", "Rhea Dusk", "Soren Pike"];

    private static readonly string[] MetByAll = ["Lena Fair", "Sana Wren", "Oro Finch", "Bastian Overlongname"],
        MetInVenue = ["Ayla Mist", "Bram Holt", "Cora Field", "Dane Rowan", "Esme Blair", "Falk Orden", "Gaia Penn", "Hale Strand", "Inka Moss", "Jace Tully", "Kaya Bloom", "Lars Venn"], MetGrown = ["Lena Fair", "Sana Wren", "Esme Blair", "Lars Venn"];

    /// <summary> An evening on the Pairs page: pairs near and away, and people met, each with their own mark and setup in the mailbox. </summary>
    private sealed class PairsEvening
    {
        public readonly FakeGame Game = Populated();
        public PairPrompts Prompts = null!;
        private readonly CancellationTokenSource others = new();
        private int seat = 40;

        public Configuration Config => Game.Config;

        public PairService Pairing => Game.Pairing;

        public PairsEvening(PairStage stage, bool near = true, bool away = true, string[]? met = null, string[]? more = null)
        {
            (PairRequests.LookEvery, Strangers.LookEvery, AutoPairs.LookEvery, AutoPairs.LookIdleEvery, SyncPlugins.AskEvery) = (Quick, Quick, Quick, Quick, TimeSpan.Zero);
            (Config.AdultContent, Config.PairingEnabled, Config.EveryoneKnown, Config.EveryoneAdult) = (true, true, true, true);
            Config.MainShown = new Dictionary<string, bool> { ["Pairs"] = true };
            (Game.Mailbox.KeepsBrief, Game.Mailbox.Online) = (true, 36);
            Pairing.SetStage(stage);
            typeof(Plugin).GetProperty(nameof(Plugin.ContextMenu), BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, Stand.Make<Dalamud.Plugin.Services.IContextMenu>());
            Prompts = new PairPrompts(Game.Plugin);
            typeof(Plugin).GetField("<Prompts>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(Game.Plugin, Prompts);

            foreach (var (name, world, worldName) in new[] { ("Mira Sol", 42u, "Phoenix"), ("Tali Moon", 42u, "Phoenix"), ("Zara Vale", FakeGame.HomeWorld, FakeGame.HomeWorldName) })
            {
                if (near)
                    PairedOfToday(Game, name, seat++, world, worldName);
                else
                    Game.Paired(name, world, worldName);
            }

            foreach (var (name, world, worldName) in away ? PairsAway : [])
                Game.Paired(name, world, worldName, mine: name == "Wren Hollis" ? PairCrypto.Identity("Nara Vale", FakeGame.HomeWorld) : null);
            foreach (var name in more ?? [])
                Game.Paired(name, 42, "Phoenix");
            foreach (var link in Config.Links!)
                link.Auto = stage >= PairStage.AutoAsk && link.Name is "Tali Moon" or "Zara Vale" or "Elio Marsh" or "Lior Vance" or "Sorin Blake";
            Pick("Mira Sol", yes: PairPlays.Everyday);
            if (away)
            {
                Pick("Nym Tavi", yes: PairPlays.Everyday, close: PairClose.Friends);
                Pairing.Pause(Link("Kio Aster").Mine, Link("Kio Aster").Identity, TimeSpan.FromMinutes(42));
            }

            Meet(met ?? [], MetGrown);
            Tick(() => !near || Pairing.NamesHere.Count >= 3);
        }

        private static readonly TimeSpan Quick = TimeSpan.FromMilliseconds(20);

        public PairLink Link(string name) => Config.Links!.First(link => link.Name == name);

        public void Pick(string name, PairPlays yes = PairPlays.Ask, PairClose close = PairClose.All)
        {
            var link = Link(name);
            Pairing.PickPlays(link, yes);
            if (close != PairClose.All)
                Pairing.Pick(link.Mine, link.Identity, rule => rule.Close = close);
        }

        public Seen Comes(string name, uint world = 42, string worldName = "Phoenix") => Game.Player(name, seat++, world, worldName);

        /// <summary> Lets the service go on until something is so. </summary>
        public void Tick(Func<bool> until, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
        {
            var there = false;
            WaitFor(() =>
            {
                Game.PairingTick();
                return there = until();
            });
            if (!there)
                Console.WriteLine($"  (line {line})");
        }

        /// <summary> People who picked Anyone near too, some of them with 18+ on. Those in "silent" send nothing. </summary>
        public void Meet(string[] who, string[] adult, params string[] silent)
        {
            if (who.Length == 0)
                return;
            foreach (var name in who)
                Marks(Comes(name, name.Length % 2 == 0 ? 56u : 42u, name.Length % 2 == 0 ? "Lich" : "Phoenix"), adult.Contains(name), silent.Contains(name));
            Tick(() => who.All(name => Pairing.LightsHere.Exists(one => one.Link.Name == name && (one.Grown || !adult.Contains(name)))));
        }

        /// <summary> Leaves there what the Entwine of somebody on Anyone near does: their mark, and with it what they have on. </summary>
        private void Marks(Seen them, bool adult, bool silent)
        {
            Tick(() => Game.Mailbox.Peek(MailKind.Meet, PairCrypto.Open(Game.Identity)) is { Length: > 1 });
            var key = PairKey.Make()!;
            Game.Mailbox.Plant(MailKind.Meet, PairCrypto.Open(them.Identity), [1, .. key.PublicKey]);
            var secret = PairCrypto.OpenSecret(key, Game.Mailbox.Peek(MailKind.Meet, PairCrypto.Open(Game.Identity))![1..], them.Identity, Game.Identity, them.GameObjectId, Pairing.Me()!.Value.GameObjectId);
            var address = PairCrypto.BoxAddress(secret, them.Identity);
            if (silent)
                return;
            var box = PairCrypto.Seal(secret, them.Identity, address, new BoxContent(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), them.Identity, ShareCode.EncodeForPairs(Setup), Grown: adult));
            Game.Mailbox.Plant(MailKind.Brief, address, box);
            Game.Mailbox.Plant(MailKind.Box, address, box);
        }

        /// <summary> A pair took the user off their list, and is on Anyone near too: they are met, and stand on the user's own list still. </summary>
        public void EndsAndMeets(string name)
        {
            Ends(name);
            Marks(Game.Players.First(player => player.Name == name), adult: false, silent: false);
            Tick(() => Pairing.LightsHere.Exists(one => one.Link.Name == name));
        }

        /// <summary> Somebody near who only lets others find them, and whether they can be asked. </summary>
        public Seen Finds(string name, bool asks)
        {
            Config.Findable = true;
            var them = Comes(name);
            Game.Mailbox.Plant(MailKind.Meet, PairCrypto.Here(them.Identity), [1, asks ? (byte)1 : (byte)0]);
            Tick(() => Pairing.Found.Exists(one => one.Identity == them.Identity));
            return them;
        }

        /// <summary> Everybody of these names walks off. </summary>
        public void Leave(params string[] who)
        {
            Game.Players.RemoveAll(player => who.Contains(player.Name));
            Tick(() => !Pairing.NamesHere.Any(who.Contains) && !Pairing.LightsHere.Exists(one => who.Contains(one.Link.Name)));
        }

        /// <summary> Somebody a sync plugin syncs the user with, who picked Synced people too. With half of them the user goes first, and the others leave a request at once. </summary>
        public Seen Synced(string name, uint world = 42, string worldName = "Phoenix")
        {
            var them = Comes(name, world, worldName);
            synced.Add(them.Address);
            Game.SyncPlugins["LightlessSync.GetHandledAddresses"] = () => synced;
            Game.Mailbox.Plant(MailKind.Meet, PairCrypto.AutoMark(them.Identity, Game.Identity).Mine, AutoPairs.On);
            if (!AutoPairs.Asks(Game.Identity, them.Identity))
                _ = new PairingSession(Game.Mailbox, RandomNumberGenerator.GetBytes(32), them.Identity, Game.Identity, Game.LocalName, FakeGame.HomeWorldName) { Auto = true, Accepted = true }.RunAsync(others.Token);
            Tick(() => Pairing.Requests.Exists(request => request.Auto && request.Identity == them.Identity));
            return them;
        }

        private readonly List<nint> synced = [];

        /// <summary> Nobody else's Entwine goes on after this. </summary>
        public void Done() => others.Cancel();

        /// <summary> The other one says yes, or asks at the same time: the two are paired. </summary>
        public void Agrees(Seen them)
        {
            var stop = new CancellationTokenSource();
            _ = new PairingSession(Game.Mailbox, RandomNumberGenerator.GetBytes(32), them.Identity, Game.Identity, Game.LocalName, FakeGame.HomeWorldName).RunAsync(stop.Token);
            Tick(() => Pairing.JustPaired == them.Name && Pairing.IsPaired(them.Identity));
            stop.Cancel();
        }

        private static readonly CharacterSetup Setup = CharacterSetup.CreateDefault("Lena Fair");

        /// <summary> Somebody near asks to pair, as their own plugin would leave it. </summary>
        public CancellationTokenSource Asks(Seen them)
        {
            var stop = new CancellationTokenSource();
            var other = new PairingSession(Game.Mailbox, RandomNumberGenerator.GetBytes(32), them.Identity, Game.Identity, Game.LocalName, FakeGame.HomeWorldName);
            _ = other.RunAsync(stop.Token);
            Tick(() => Pairing.Requests.Exists(request => request.Identity == them.Identity));
            return stop;
        }

        /// <summary> A pair on whom nothing comes any more: they took the user off their list. </summary>
        public void Ends(string name)
        {
            var link = Link(name);
            var address = PairCrypto.BoxAddress(link.SecretBytes()!, link.Identity);
            Game.Mailbox.Plant(MailKind.Box, address, PairCrypto.Seal(link.SecretBytes()!, link.Identity, address, new BoxContent(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 5000, link.Identity, string.Empty)));
            Tick(() => Pairing.StatusOf(link).Received is { Length: 0 });
        }

        /// <summary> The attempt that runs fails for this reason. </summary>
        public void Fails(string why)
        {
            var session = Pairing.Session!;
            ((CancellationTokenSource)typeof(PairService).GetField("sessionStop", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(Pairing)!).Cancel();
            Thread.Sleep(100);
            typeof(PairingSession).GetMethod("Set", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(session, [PairingStage.Failed, why]);
        }
    }

    private static void View(SettingsWindow page, string view) => typeof(SettingsWindow).GetMethod("OpenView", BindingFlags.NonPublic | BindingFlags.Instance)!
        .Invoke(page, [Enum.Parse(typeof(SettingsWindow).GetNestedType("PairsView", BindingFlags.NonPublic)!, view)]);

    private static void Put(SettingsWindow page, string field, object? value) => typeof(SettingsWindow).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(page, value);

    private static string[]? pairsStates;

    /// <summary> How wide the page is in the settings as they first open, as a tab of the main window, and in that at its narrowest; and the windows that make it so. </summary>
    private static readonly (int Page, Vector2 Window)[] PairsWide = [(566, new Vector2(800f, 580f)), (446, new Vector2(470f, 660f)), (406, new Vector2(430f, 560f))];

    /// <summary> How many states were looked over, and what was wrong in them. </summary>
    private static int pairsLooked;

    private static readonly List<string> pairsWrong = [];

    /// <summary> The page in the settings, or as a tab of the main window; it opens as it does by itself. </summary>
    private static (Window Window, SettingsWindow Page) PairsWindow(FakeGame game, bool tab)
    {
        if (!tab)
        {
            var own = new SettingsWindow(game.Plugin);
            SetPage(own, SettingsWindow.Page.Pairs, "Aria Vale");
            return (own, own);
        }

        var main = new MainWindow(game.Plugin);
        main.Show(MainWindow.Tab.Pairs);
        main.ShowPerson("nobody", "nobody");
        var page = (SettingsWindow)typeof(MainWindow).GetField("pages", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(main)!;
        page.ShowPairList();
        Put(page, "passNow", false);
        return (main, page);
    }

    /// <summary> One state in all three widths, each saved and looked over. "put" sets up the page before the picture, "act" does something with the mouse. "low": how high the windows are. </summary>
    private static void PairsState(string name, PairsEvening evening, Action<SettingsWindow>? put = null, Action<PairRig, SettingsWindow>? act = null, float low = 0f)
    {
        foreach (var (wide, size) in PairsWide)
        {
            var (window, page) = PairsWindow(evening.Game, tab: wide != 566);
            SettingsWindow.PairsNow = new();
            var rig = new PairRig(window, low > 0f ? size with { Y = low } : size);
            put?.Invoke(page);
            rig.Frames(4);
            act?.Invoke(rig, page);
            rig.Frames(2);

            // What came by itself takes clicks again, and the bars and the two have come to rest.
            Put(page, "cardSince", 0L);
            rig.Settle();
            rig.Save($"pairspage-{name}-{wide}");

            // With the mouse on something, what it says lies over the page.
            if (act != null)
                rig.Away();
            PairsLook($"{name}-{wide}", rig, saves: false);
            if (low == 0f && wide != 406 && Ui.PagesSeen!.Any(static part => part.Key is not ("pairlist" or "pairsee") && part.Value.Most > 0f))
            {
                pairsWrong.Add("scrolls");
                Console.WriteLine($"FAIL  pairs page, {name}-{wide}: the card has to be scrolled ({string.Join(", ", Ui.PagesSeen!.Select(static part => $"{part.Key} {part.Value.Most:0}"))})");
            }
        }
    }

    private static void PairsLook(string name, PairRig rig, bool saves = true)
    {
        if (saves)
            rig.Save($"pairspage-{name}");
        pairsLooked++;
        foreach (var wrong in PairsLies(rig))
        {
            pairsWrong.Add(wrong);
            Console.WriteLine($"FAIL  pairs page, {name}: {wrong}");
        }
    }

    /// <summary> A window with words over each other, words that are cut at its edge, dots that say nothing under the mouse, a button that runs out at its side, words too small to read,
    /// and a name over the legs of somebody on a picture. </summary>
    private sealed class Untidy() : Window("Untidy")
    {
        private readonly PairPicture picture = new();

        public override void Draw()
        {
            var (at, list) = (ImGui.GetCursorScreenPos(), ImGui.GetWindowDrawList());
            list.AddText(at, 0xFFFFFFFF, "Mira Sol");
            list.AddText(at + new Vector2(20f, 4f), 0xFFFFFFFF, "Pause");
            list.AddText(at + new Vector2(0f, 40f), 0xFFFFFFFF, "Basti...");
            list.AddText(at + new Vector2(255f, 80f), 0xFFFFFFFF, "Everything");
            ImGui.SetCursorScreenPos(new Vector2(list.GetClipRectMax().X + 4f - Ui.ButtonWidth("Let them ask"), at.Y + 100f));
            Ui.Button("Let them ask");
            list.AddText(ImGui.GetFont(), ImGui.GetFontSize() * 0.6f, at + new Vector2(120f, 0f), 0xFFFFFFFF, "As friends");
            picture.Draw(list, at + new Vector2(0f, 140f), new Vector2(260f, 112f), Entwine.Windows.PairScene.Of(PairStand.Met), "untidy", string.Empty);
            if (PairPicture.BonesSeen is { Count: > 0 } bones)
                list.AddText(bones[^1].From - new Vector2(4f, 14f), 0xFFFFFFFF, "Celeste");
        }
    }

    /// <summary> The least the words may be on this page, against the usual ones. </summary>
    private const float LeastWords = 0.74f;

    /// <summary> Whether somebody on the picture stands where this is, or nearer to it than "beside": a bone is about two pixels thick to either side. </summary>
    private static bool OnFigure(Vector2 min, Vector2 max, float beside = 2f)
    {
        foreach (var (from, to) in PairPicture.BonesSeen!)
        {
            for (var i = 0; i <= 24; i++)
            {
                var at = Vector2.Lerp(from, to, i / 24f);
                if (at.X > min.X - beside && at.X < max.X + beside && at.Y > min.Y - beside && at.Y < max.Y + beside)
                    return true;
            }
        }

        return false;
    }

    /// <summary> What is wrong with how the page lies there: words that are cut or too small, that lie over others or over somebody on the picture, or that do not fit their stop,
    /// buttons cut at the side, and a page that has to be scrolled as a whole. </summary>
    private static List<string> PairsLies(PairRig rig)
    {
        var wrong = new List<string>();
        var grounds = DrawnWords.Grounds();
        var words = rig.Words().FindAll(static run => run.Shows && !run.Window.Contains("Tooltip", StringComparison.Ordinal));
        bool Scrolls(DrawnWords.Run run) => Ui.PagesSeen!.Any(part => part.Value.Most > 0f && run.Window.Contains($"/{part.Key}_", StringComparison.Ordinal));
        foreach (var run in words)
        {
            if (run.CutAcross || run.CutDown && !Scrolls(run))
                wrong.Add($"\"{run.Text}\" is cut");
            else if (grounds.Where(ground => ground.Holds(run)).OrderBy(static ground => ground.Size).FirstOrDefault().CutAcross)
                wrong.Add($"what \"{run.Text}\" stands on is cut");
            if (!run.Sign && run.Size < LeastWords)
                wrong.Add(FormattableString.Invariant($"\"{run.Text}\" is only {run.Size:0.00} of the usual size"));
            if (OnFigure(run.Min, run.Max))
                wrong.Add($"\"{run.Text}\" lies over somebody on the picture");
        }

        if (SettingsWindow.PersonPageSeen is { BarMax.X: > 0f } seen && OnFigure(seen.BarMin, seen.BarMax, 5f))
            wrong.Add("the bar for how long lies over somebody on the picture");

        for (var i = 0; i < words.Count; i++)
        {
            for (var k = i + 1; k < words.Count; k++)
            {
                var (one, two) = (words[i], words[k]);
                var over = Vector2.Min(one.Max, two.Max) - Vector2.Max(one.Min, two.Min);
                if (over is { X: > 1.5f, Y: > 1.5f } && one.Text != two.Text)
                    wrong.Add($"\"{one.Text}\" and \"{two.Text}\" lie over each other");
            }
        }

        foreach (var bar in Ui.StageRowsSeen!)
        {
            var each = bar.At[1].X - bar.At[0].X;
            foreach (var run in words.Where(run => bar.At.Any(at => MathF.Abs(run.Middle.Y - at.Y) < 8f && MathF.Abs(run.Middle.X - at.X) < each * 0.5f) && run.Max.X - run.Min.X > each - 4f))
                wrong.Add($"\"{run.Text}\" is wider than its stop");
        }

        foreach (var whole in new[] { "main", "settings" })
        {
            if (rig.Scroll(whole).Most > 0f)
                wrong.Add($"the page itself scrolls, by {rig.Scroll(whole).Most:0} px");
        }

        // What is cut short with dots is whole under the mouse, or stands there whole as well, as a name on the picture does under it.
        foreach (var run in words.Where(static run => run.Text.EndsWith("...", StringComparison.Ordinal) && !run.CutDown))
        {
            rig.Hover(run.Middle);
            var said = string.Join(" ", rig.Words().Where(static tip => tip.Window.Contains("Tooltip", StringComparison.Ordinal)).Select(static tip => tip.Text));
            if (!said.Contains(run.Text[..^3], StringComparison.Ordinal) && !words.Exists(other => other.Window == run.Window && other.Text != run.Text && other.Text.StartsWith(run.Text[..^3], StringComparison.Ordinal)))
                wrong.Add($"\"{run.Text}\" is not whole under the mouse (\"{said}\")");
            rig.Away();
        }

        return wrong;
    }

    private static bool Wanted(params string[] names) => pairsStates == null || names.Any(name => pairsStates.Any(name.Contains));

    /// <summary> Every state of the page, to be looked at, and what a click does on it (ENTWINE_STATE=clicks for that alone); returns how many of those checks failed. </summary>
    private static int PairsPage()
    {
        pairsStates = Environment.GetEnvironmentVariable("ENTWINE_STATE") is { Length: > 0 } some ? some.Split(',') : null;
        PairingSession.Pause = TimeSpan.FromMilliseconds(20);
        var paces = (PairRequests.LookEvery, Strangers.LookEvery, AutoPairs.LookEvery, AutoPairs.LookIdleEvery, SyncPlugins.AskEvery);
        pairsLooked = 0;
        pairsWrong.Clear();
        void State(string name, PairsEvening evening, Action<SettingsWindow>? put = null, Action<PairRig, SettingsWindow>? act = null, float low = 0f)
        {
            if (Wanted(name))
                PairsState(name, evening, put, act, low);
        }

        string[] usual = ["evening", "clicked", "asks", "synced-question", "you-ask", "failed-long", "failed-no-answer", "rest", "met-grown", "met-usual", "how-anyone", "kept-list", "see", "see-address", "find", "own-clicked", "self-clicked", "away-picked", "requests-off"];
        if (Wanted(usual))
        {
            var evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
            var (game, pairing, config) = (evening.Game, evening.Pairing, evening.Config);
            State("evening", evening);
            State("rest", evening, page => page.ShowPerson(string.Empty, string.Empty));
            State("met-grown", evening, page => page.ShowPerson(string.Empty, PairCrypto.Identity("Lena Fair", 42)));
            State("met-usual", evening, page => page.ShowPerson(string.Empty, PairCrypto.Identity("Bastian Overlongname", 56)));
            State("away-picked", evening, page => page.ShowPerson(evening.Link("Wren Hollis").Mine, evening.Link("Wren Hollis").Identity));
            config.KeptFor = [new() { Identity = PairCrypto.Identity("Ryn Dale", 73), World = "Twintania", Why = KeptWhy.RanOut }, new() { Identity = PairCrypto.Identity("Sel Tarn", 56), World = "Lich", Why = KeptWhy.SentAway }, new() { Identity = PairCrypto.Identity("Pim Orrin", 42), World = "Phoenix", Why = KeptWhy.Removed }];
            config.AutoPairSkip = [PairCrypto.Identity("Ivo Marr", 56), .. config.KeptFor.Select(one => one.Identity)];
            config.EveryoneSkip = [.. config.AutoPairSkip];
            State("how-anyone", evening, page => View(page, "How"));
            State("kept-list", evening, page => View(page, "Kept"));
            if (Wanted("kept-back", "kept-long"))
            {
                // One of them let back, and one with a long name besides.
                var (kept, skipped, all) = (config.KeptFor, config.AutoPairSkip, config.EveryoneSkip);
                State("kept-back", evening, page => View(page, "Kept"), (rig, _) =>
                {
                    rig.Click(SettingsWindow.PairsNow!.Rows.Last(row => row.Group == "Kept").At);
                    (config.KeptFor, config.AutoPairSkip, config.EveryoneSkip) = ([.. kept!], [.. skipped!], [.. all!]);
                    rig.Click(SettingsWindow.PairsNow!.Rows.First(row => row.Group == "Kept").At, stays: true);
                });
                (config.KeptFor, config.AutoPairSkip, config.EveryoneSkip) = (kept, skipped, all);
                pairing.KeepAway(PairCrypto.Identity("Wilhelmina Overlongname", 56), KeptWhy.SentAway);
                State("kept-long", evening, page => View(page, "Kept"));
                (config.KeptFor, config.AutoPairSkip, config.EveryoneSkip) = (kept, skipped, all);
            }

            game.SyncPluginAsked(31);
            State("see", evening, page => View(page, "See"));
            State("see-address", evening, null, (rig, page) =>
            {
                View(page, "See");
                Put(page, "showAddress", true);
                rig.Frames(3);
                rig.Wheel(-40f);
            });
            State("find", evening, page => { Put(page, "findOpen", true); Put(page, "pairsFind", "or"); });
            config.AcceptPairRequests = false;
            State("requests-off", evening, page => View(page, "Add"));
            config.AcceptPairRequests = true;

            var kit = evening.Comes("Kit Harrow", FakeGame.HomeWorld, FakeGame.HomeWorldName);
            game.Target = kit;
            evening.Tick(() => true);
            State("clicked", evening);
            if (Wanted("self-clicked"))
            {
                game.Target = pairing.Me();
                State("self-clicked", evening, page => View(page, "Add"));
                game.Target = kit;
            }

            if (Wanted("you-ask", "failed-long"))
            {
                pairing.StartPairing();
                evening.Tick(() => pairing.Session?.Stage == PairingStage.WaitingForThem);
                State("you-ask", evening);
                evening.Fails("The key that arrived is not the one that was promised. Somebody may be interfering; do not pair right now.");
                State("failed-long", evening);
                pairing.CancelPairing();
            }

            game.Target = null;
            if (Wanted("failed-no-answer"))
            {
                pairing.Ask(game.Players.First(player => player.Name == "Bastian Overlongname"));
                evening.Fails("No answer from Bastian Overlongname. They need pairing switched on in Entwine, with pair requests on or pressing Pair too.");
                State("failed-no-answer", evening);
                pairing.CancelPairing();
            }

            if (Wanted("asks"))
            {
                var (one, two) = (evening.Asks(evening.Comes("Nia Rowe", 56, "Lich")), evening.Asks(evening.Comes("Theo Lindqvist", 42)));
                State("asks", evening);
                one.Cancel();
                two.Cancel();
                foreach (var request in pairing.Requests)
                    pairing.Ignore(request.Identity);
            }

            if (Wanted("synced-question"))
            {
                var ivy = evening.Comes("Ivy Dunn");
                game.SyncPlugins["LightlessSync.GetHandledAddresses"] = () => new List<nint> { ivy.Address };
                game.Mailbox.Plant(MailKind.Meet, PairCrypto.AutoMark(ivy.Identity, game.Identity).Mine, AutoPairs.On);
                evening.Tick(() => pairing.Requests.Exists(request => request.Auto));
                State("synced-question", evening);
            }
        }

        if (Wanted("hover", "least", "round-look"))
        {
            var evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
            void Over(PairRig rig, Func<Vector2> at)
            {
                rig.Hover(at());
                Thread.Sleep(520);
                rig.Hover(at());
            }

            Vector2 Name(string name) => SettingsWindow.PairsNow!.Rows.First(row => row.Name == name).At;
            State("hover-name", evening, null, (rig, _) => Over(rig, () => Name("Tali Moon")));
            State("hover-stop", evening, null, (rig, _) => Over(rig, () => rig.Bar("plays").At[3]));
            State("hover-cog", evening, null, (rig, _) => Over(rig, () => SettingsWindow.PairsNow!.At["cog"]));
            State("hover-like", evening, null, (rig, _) => Over(rig, () => SettingsWindow.PairsNow!.At["like"]));
            Theme.Snap(Palette.Intimate);
            State("round-look", evening);
            Theme.Snap(Palette.Entwine);
            if (Wanted("least"))
            {
                // The least each of the two windows can be, and larger letters.
                foreach (var (tab, size, scale) in new[] { (false, new Vector2(660f, 420f), 1f), (false, new Vector2(660f, 420f), 1.5f), (true, new Vector2(430f, 460f), 1f), (true, new Vector2(430f, 560f), 1.5f) })
                {
                    foreach (var view in new[] { "Somebody", "How", "Rest", "Kept", "See", "Add" })
                    {
                        var (window, page) = PairsWindow(evening.Game, tab);
                        var least = new PairRig(window, size, scale);
                        View(page, view);
                        least.Settle();
                        PairsLook(FormattableString.Invariant($"least-{view}-{(tab ? "tab" : "settings")}-{scale * 100:0}"), least);
                    }
                }
            }
        }

        if (Wanted("removed", "sent-away", "paired", "more", "paused", "broken", "silent"))
        {
            var evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
            var (game, pairing) = (evening.Game, evening.Pairing);
            State("paused", evening, page =>
            {
                pairing.Pause(evening.Link("Mira Sol").Mine, evening.Link("Mira Sol").Identity, null);
                game.PairingTick();
                page.ShowPerson(evening.Link("Mira Sol").Mine, evening.Link("Mira Sol").Identity);
            });
            pairing.Resume(evening.Link("Mira Sol").Mine, evening.Link("Mira Sol").Identity);
            evening.Tick(() => pairing.NamesHere.Contains("Mira Sol"));
            State("more", evening, page =>
            {
                game.Players.RemoveAll(player => player.Name == "Ana Brook");
                evening.Tick(() => !pairing.NamesHere.Contains("Ana Brook"));
                Put(page, "namesStale", true);
            }, (rig, _) =>
            {
                game.Players.RemoveAll(player => player.Name == "Tali Moon");
                if (!game.Players.Exists(player => player.Name == "Ana Brook"))
                    evening.Comes("Ana Brook");
                evening.Tick(() => pairing.NamesHere.Contains("Ana Brook") && !pairing.NamesHere.Contains("Tali Moon"));
                if (!game.Players.Exists(player => player.Name == "June Ash"))
                    evening.Meet(["June Ash"], []);
                rig.Frames(3);
                game.Players.RemoveAll(player => player.Name is "Ana Brook" or "June Ash");
                evening.Tick(() => !pairing.NamesHere.Contains("Ana Brook"));
                evening.Comes("Ana Brook");
                evening.Comes("Tali Moon");
                rig.Frames(3);
                evening.Tick(() => pairing.NamesHere.Contains("Ana Brook"));
            });
            if (Wanted("silent"))
            {
                evening.Meet(["Ivy Marsh"], [], "Ivy Marsh");
                var silent = (Dictionary<string, long>)typeof(PairService).GetField("silentLights", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(pairing)!;
                var ivy = game.Players.First(player => player.Name == "Ivy Marsh").Identity;
                silent[ivy] = 0;
                State("silent", evening, page => page.ShowPerson(string.Empty, ivy));
            }

            State("sent-away", evening, null, (_, page) => typeof(SettingsWindow).GetMethod("SendOff", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(page, [game.Players.First(player => player.Name == "Sana Wren").Identity, "Sana Wren", null]));
            if (Wanted("broken"))
            {
                pairing.SetStage(PairStage.AutoAsk);
                evening.Ends("Zara Vale");
                State("broken", evening, page => page.ShowPerson(evening.Link("Zara Vale").Mine, evening.Link("Zara Vale").Identity));
                game.Players.RemoveAll(player => player.Name == "Zara Vale");
                evening.Tick(() => !pairing.NamesHere.Contains("Zara Vale"));
                State("broken-away", evening, page => page.ShowPerson(evening.Link("Zara Vale").Mine, evening.Link("Zara Vale").Identity));
                pairing.SetStage(PairStage.Everyone);
            }

            State("removed", evening, null, (_, page) =>
            {
                var ana = evening.Config.Links!.First(link => link.Name is "Cael Dorn" or "Dara Finn" or "Fenn Oakley");
                typeof(SettingsWindow).GetMethod("SendOff", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(page, [ana.Identity, ana.Name, ana]);
            });
            if (Wanted("paired"))
            {
                game.Target = evening.Comes("Kit Harrow", FakeGame.HomeWorld, FakeGame.HomeWorldName);
                game.PairingTick();
                pairing.StartPairing();
                var other = new PairingSession(game.Mailbox, RandomNumberGenerator.GetBytes(32), game.Target.Value.Identity, game.Identity, "Aria Vale", FakeGame.HomeWorldName);
                using var stop = new CancellationTokenSource();
                _ = other.RunAsync(stop.Token);
                WaitFor(() => pairing.Session?.Stage == PairingStage.Compare && other.Stage == PairingStage.Compare);
                pairing.Confirm();
                stop.Cancel();
                evening.Tick(() => pairing.NamesHere.Contains("Kit Harrow"));
                State("paired", evening);
            }
        }

        if (Wanted("how-synced", "how-asking", "question", "no-sync-plugin", "old-server", "how-off", "off", "lesser", "synced-evening"))
        {
            var evening = new PairsEvening(PairStage.AutoAsk);
            var (game, pairing, config) = (evening.Game, evening.Pairing, evening.Config);
            State("no-sync-plugin", evening, page => View(page, "How"));
            game.SyncPlugins["LightlessSync.GetHandledAddresses"] = () => game.Players.Where(player => player.Name is "Tali Moon" or "Zara Vale").Select(player => player.Address).ToList();
            evening.Tick(() => pairing.SyncPluginsFound.Count > 0);
            State("synced-evening", evening);
            State("how-synced", evening, page => View(page, "How"));
            config.EveryoneKnown = false;
            State("question", evening, page => { View(page, "How"); Put(page, "everyoneAsks", true); });
            config.EveryoneKnown = true;
            pairing.SetStage(PairStage.Everyone);
            pairing.Pick(string.Empty, string.Empty, rule => rule.Close = PairClose.Everyday);
            State("lesser", evening, page => View(page, "How"));
            pairing.Pick(string.Empty, string.Empty, rule => rule.Close = PairClose.All);
            pairing.SetStage(PairStage.ByHand);
            evening.Tick(() => true);
            State("how-asking", evening, page => View(page, "How"));
            game.Mailbox.KeepsBrief = false;
            State("old-server", evening, page => View(page, "How"));
            game.Mailbox.KeepsBrief = true;
            pairing.SetStage(PairStage.Everyone);
            pairing.SetStage(PairStage.Off);
            game.PairingTick();
            State("off", evening);
            State("how-off", evening, page => View(page, "How"));
        }

        if (Wanted("first-off", "first-on", "first-clicked", "first-asks", "first-how"))
        {
            var evening = new PairsEvening(PairStage.ByHand, near: false, away: false);
            var game = evening.Game;
            evening.Config.Links = [];
            evening.Pairing.SetStage(PairStage.Off);
            game.PairingTick();
            State("first-off", evening);
            evening.Pairing.SetStage(PairStage.ByHand);
            evening.Tick(() => true);
            State("first-on", evening);
            State("first-how", evening, page => View(page, "How"));
            game.Target = evening.Comes("Kit Harrow", FakeGame.HomeWorld, FakeGame.HomeWorldName);
            State("first-clicked", evening);
            game.Target = null;
            if (Wanted("first-asks"))
            {
                evening.Asks(evening.Comes("Nia Rowe", 56, "Lich"));
                State("first-asks", evening);
            }
        }

        if (Wanted("nobody"))
            State("nobody", new PairsEvening(PairStage.Everyone, near: false));
        if (Wanted("venue"))
            State("venue", new PairsEvening(PairStage.Everyone, met: [.. MetByAll, .. MetInVenue]));
        if (Wanted("clothes"))
        {
            // With Clothes on there is a fourth bar on the card of a pair made by hand: the picture is lower then.
            var evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
            var mira = evening.Link("Mira Sol");
            evening.Config.SetupFor("Aria Vale").Clothes.On = true;
            State("clothes", evening, page => page.ShowPerson(mira.Mine, mira.Identity));
            evening.Pairing.PickClothes(mira, PairClothes.Always);
            State("clothes-picked", evening, null, (rig, _) => rig.Hover(SettingsWindow.PairsNow!.Rows.First(row => row.Name == "Mira Sol").At));
            evening.Pairing.Pause(mira.Mine, mira.Identity, null);
            evening.Tick(() => !evening.Pairing.IsHere(mira));
            State("clothes-paused", evening, page => page.ShowPerson(mira.Mine, mira.Identity));
        }

        if (Wanted("forty", "low", "long-name"))
        {
            var evening = new PairsEvening(PairStage.Everyone, met: MetByAll, more: MorePairs);
            State("forty", evening);
            State("low", evening, low: 440f);
            var longest = PairedOfToday(evening.Game, "Wwwwwwwwwwwwwwwwwwww Mmmmmmmmm", 70, 42, "Mandragora");
            evening.Pairing.PickPlays(longest, PairPlays.Everyday);
            evening.Pairing.Pick(longest.Mine, longest.Identity, rule => rule.Cum = PairCum.Inside);
            evening.Tick(() => evening.Pairing.IsHere(longest) && evening.Pairing.KeepsCum(longest.Identity) != null);
            State("long-name", evening, page => page.ShowPerson(longest.Mine, longest.Identity));
            evening.Pairing.Pause(longest.Mine, longest.Identity, null);
            evening.Tick(() => !evening.Pairing.IsHere(longest));
            State("long-name-paused", evening, page => page.ShowPerson(longest.Mine, longest.Identity));
            State("low-paused", evening, page => page.ShowPerson(longest.Mine, longest.Identity), low: 440f);
            evening.Pairing.Resume(longest.Mine, longest.Identity);
            evening.Tick(() => evening.Pairing.IsHere(longest));

            // Near, but nothing of theirs has come: how old their Entwine is is not known.
            var rhea = evening.Link("Rhea Dusk");
            evening.Comes("Rhea Dusk");
            evening.Pairing.Pick(rhea.Mine, rhea.Identity, rule => rule.Cum = PairCum.Inside);
            evening.Tick(() => evening.Pairing.IsHere(rhea));
            State("long-name-not-heard", evening, page => page.ShowPerson(rhea.Mine, rhea.Identity));
        }

        if (Wanted("everyday", "server-gone", "server-wrong", "logged-out", "entwine-off", "duty"))
        {
            var evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
            var (game, config) = (evening.Game, evening.Config);
            config.AdultContent = false;
            game.PairingTick(300);
            State("everyday", evening);
            State("everyday-met", evening, page => page.ShowPerson(string.Empty, PairCrypto.Identity("Lena Fair", 42)));
            State("everyday-how", evening, page => View(page, "How"));
            State("everyday-see", evening, page => View(page, "See"));
            config.AdultContent = true;
            config.Paused = "in a duty";
            evening.Tick(() => evening.Pairing.LightsHere.Count == 0);
            State("duty", evening);
            config.Paused = string.Empty;
            config.Enabled = false;
            State("entwine-off", evening);
            config.Enabled = true;
            game.Mailbox.Reachable = false;
            evening.Tick(() => evening.Pairing.State == MailboxState.Unreachable);
            State("server-gone", evening);
            var address = config.MailboxUrl;
            config.MailboxUrl = "http://my own server";
            game.PairingTick();
            State("server-wrong", evening, page => View(page, "See"), (rig, _) => rig.Wheel(-40f));
            config.MailboxUrl = address;
            game.Mailbox.Reachable = true;
            game.LogIn(string.Empty);
            evening.Tick(() => evening.Pairing.Identity.Length == 0);
            State("logged-out", evening);
        }

        PairRig.Done();
        SettingsWindow.PairsNow = null;
        var found = pairsLooked > 0 ? PairsLies(new PairRig(new Untidy(), new Vector2(300f, 320f))) : [];
        if (pairsLooked > 0 && found.Count != 6)
        {
            pairsWrong.Add("the look itself");
            Console.WriteLine($"FAIL  pairs page: of a window with six things wrong the look finds {string.Join("; ", found)}");
        }

        PairRig.Done();
        if (pairsLooked > 0)
            Console.WriteLine($"the Pairs page looked over: {pairsLooked} pictures, {pairsWrong.Count} things that stick out, are cut or lie over each other");
        var failed = pairsWrong.Count + PairsPageClicks() + PairsPageLooks();
        PairingSession.Pause = TimeSpan.FromSeconds(1.5);
        (PairRequests.LookEvery, Strangers.LookEvery, AutoPairs.LookEvery, AutoPairs.LookIdleEvery, SyncPlugins.AskEvery) = paces;
        return failed;
    }
}
