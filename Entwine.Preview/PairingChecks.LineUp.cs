using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Pairing;
using Entwine.Pairs;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

// Line up through the whole plugin: the Touch card's view, the commands, the frame as the deformer runs it, and two
// paired plugins through the mailbox. Before a plug is in, with intimate mode and adult content off, with a partner
// who has no setup at all (no plug, no link: nothing else of Entwine touches that body), through intimate mode
// starting and ending, and every way it ends. The user's own body is never drawn anywhere else.
internal static unsafe partial class PairingChecks
{
    /// <summary> Returns how many checks failed. </summary>
    public static int RunLineUp()
    {
        var (passedBefore, failedBefore) = (passed, failed);
        var (pause, round, fetch, settle, away) = (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor);
        PairingSession.Pause = TimeSpan.FromMilliseconds(15);
        PairService.RoundEvery = TimeSpan.FromMilliseconds(20);
        PairSync.FetchEvery = TimeSpan.FromMilliseconds(60);
        PairSync.SettleFor = TimeSpan.FromMilliseconds(20);
        PairSync.AwaySettleFor = TimeSpan.FromMilliseconds(40);
        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        try
        {
            LineUpAlone();
            LineUpThroughTheMode();
            LineUpCompanion();
            LineUpTwoScreens();
            LineUpRestart();
            LineUpSwitchedOff();
            LineUpRestartWhileOn();
        }
        finally
        {
            (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor) = (pause, round, fetch, settle, away);
            Theme.Snap(Palette.Entwine);
            Theme.Snap(true);
        }

        Console.WriteLine($"line up, whole plugin: {passed - passedBefore} passed, {failed - failedBefore} failed");
        return failed - failedBefore;
    }

    /// <summary> One plugin, Aria's, with Mira standing 1.5 m off and turned a quarter: Mira's setup is none at all. </summary>
    private sealed class LineUpScene : IDisposable
    {
        public readonly FakeGame Game = new();
        public readonly FakeCharacter Mine = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        public readonly FakeCharacter Hers;
        public readonly Body Aria, Mira;

        public static readonly Vector3 MiraAt = new(1.2f, 0f, 0.9f);

        public LineUpScene(bool adult, SetupSource hers = SetupSource.None, bool companion = false)
        {
            Game.LogIn("Aria Vale");
            Game.Config.Enabled = true;
            Game.Config.DebugSetups = hers == SetupSource.Debug;
            Game.Config.AdultContent = adult;
            Game.Config.IntimateMode = adult;
            Game.Config.ActsEnabled = false;
            Hers = FakeCharacter.WithSockets(MiraAt, 90f);
            Aria = Game.Add("Aria Vale", Mine, SetupSource.Mine);
            Mira = Game.Add(companion ? "Lina" : "Mira Sol", Hers, hers);
            Mira.Member.FromCompanion = companion;
            Game.Seat(Aria, 0, 1);
            Game.Seat(Mira, 5, 1005);
            Frames(3);
        }

        public PartnerTools Tools => Game.Plugin.Tools;

        public void Frames(int count)
        {
            for (var i = 0; i < count; i++)
                Game.Frame();
        }

        /// <summary> The Touch card's row on the user's own card, as the card fills it. </summary>
        public ToolsView Card() => Tools.ViewOf(Tools.Who());

        /// <summary> Where Mira's body is drawn: her root bone, and a bone in front of her hips, in the world. </summary>
        public (Vector3 Root, Vector3 Front) Drawn() => (Hers.WorldNow("n_root"), Hers.WorldNow("iv_omanko"));

        /// <summary> Mira drawn on Aria's spot, facing Aria's way (+Z), at this offset ahead; her place in the game where it was. </summary>
        public bool OnSpot(float ahead, out string said)
        {
            var (root, front) = Drawn();
            Vector3 game = Hers.Skel->Transform.Position;
            said = FormattableString.Invariant($"root {root.X:F3} {root.Y:F3} {root.Z:F3}, front {front.X:F3} {front.Z:F3}, game {game.X:F2} {game.Z:F2}");
            return Vector3.Distance(root, new Vector3(0f, 0f, ahead)) < 1e-3f && front.Z > root.Z + 0.02f && MathF.Abs(front.X - root.X) < 1e-3f && game == MiraAt;
        }

        public string Chat(string words)
        {
            Game.Chat.Clear();
            Game.Command(words);
            return Game.Chat.Count == 1 ? Game.Chat[0] : string.Join(" | ", Game.Chat);
        }

        public void Dispose()
        {
            Mine.Dispose();
            Hers.Dispose();
        }
    }

    private static void LineUpAlone()
    {
        using var scene = new LineUpScene(adult: false);
        var tools = scene.Tools;

        // Adult content and intimate mode off, no plug, Mira with no setup: the card offers Line up for her.
        var who = tools.Who();
        var card = scene.Card();
        Check($"line up, adult content off: the card's row is for the nearest within 3 m ({who.Name} at {who.Distance:F2} m), may be pressed, says \"{card.Status()}\"",
            who.Name == "Mira Sol" && card.LineUp.May && !card.LineUp.On && card.Status() == "with Mira" && card.LineUp.Reach() == "Only your screen");

        card.LineUp.Toggle!();
        scene.Frames(30);
        card = scene.Card();
        var drawn = scene.OnSpot(0f, out var where);
        Check($"line up, adult content off, no plug, Mira with no setup: drawn on Aria's spot facing her way, her place in the game untouched ({where}); the card says \"{card.Status()}\", the status line \"{card.ToolNote}\"",
            drawn && card.LineUp.On && card.Status() == "lined up with Mira" && card.ToolNote == "Lined up." && card.ToolNoteFresh && !scene.Game.Plugin.Intimate.State.Active);
        Check($"line up: the user's own body is never drawn anywhere else ({scene.Aria.Editor.DrawnAtCount} times; Mira's {scene.Mira.Editor.DrawnAtCount})",
            scene.Aria.Editor.DrawnAtCount == 0 && scene.Mira.Editor.DrawnAtCount > 0);

        // The nudges, and the commands as the card's own.
        card.LineUp.Nudge!(LineUpAxis.Forward, 1, true);
        scene.Frames(30);
        var ahead = scene.OnSpot(0.1f, out var aheadWhere);
        var reset = scene.Chat("lineup reset");
        scene.Frames(30);
        var back = scene.OnSpot(0f, out _);
        var again = scene.Chat("lineup reset");
        Check($"line up: Shift-nudged ahead, she is drawn 10 cm ahead ({aheadWhere}); \"/entwine lineup reset\": \"{reset}\", then \"{again}\"",
            ahead && back && reset == "[Entwine] Nudges for Mira reset." && again == "[Entwine] Nudges for Mira are at zero already.");

        var off = scene.Chat("lineup");
        scene.Frames(30);
        var home = scene.Hers.PoseIsUntouched(out _);
        var on = scene.Chat("lineup mira");
        var nobody = scene.Chat("lineup Zed");
        scene.Frames(30);
        Check($"line up: \"/entwine lineup\" toggles (\"{off}\", \"{on}\"), off leaves her pose the game's own, a name not here says \"{nobody}\"",
            off == "[Entwine] Let go of Mira." && home && on == "[Entwine] Lined up with Mira." && nobody == "[Entwine] Zed is not here." && scene.OnSpot(0f, out _));

        // Every way it ends. She walks off: let go by itself, said in the status line.
        scene.Hers.Place(LineUpScene.MiraAt + new Vector3(0f, 0f, 1.3f), 90f, 1f);
        scene.Frames(30);
        card = scene.Card();
        var walked = card.ToolNote;
        scene.Hers.Place(LineUpScene.MiraAt, 90f, 1f);
        scene.Frames(30);
        Check($"line up: Mira walks 1.3 m: let go by itself (\"{walked}\"), her pose the game's own again", walked == "Let go: they moved." && !scene.Card().LineUp.On && scene.Hers.PoseIsUntouched(out _));

        // Not drawn for over 2 s.
        scene.Chat("lineup");
        scene.Frames(10);
        scene.Mira.Member.Present = false;
        scene.Frames(150);
        scene.Mira.Member.Present = true;
        scene.Frames(5);
        Check($"line up: Mira not drawn for 2.5 s: let go (\"{scene.Card().ToolNote}\")", !scene.Card().LineUp.On && scene.Card().ToolNote == "Let go: one of you is not drawn.");

        // Entwine switched off: it ends and eases out (nothing holds Mira here), and it stays off when Entwine comes back.
        scene.Chat("lineup");
        scene.Frames(30);
        scene.Game.Config.Enabled = false;
        scene.Frames(1);
        var offNow = !scene.Tools.LineUpWith("Mira Sol")!.On && scene.Tools.LineUpWith("Mira Sol")!.Showing;
        var refused = scene.Chat("lineup");
        scene.Frames(30);
        var eased = !scene.Tools.LineUpWith("Mira Sol")!.Showing && scene.Hers.PoseIsUntouched(out _);
        scene.Game.Config.Enabled = true;
        scene.Frames(30);
        Check($"line up: Entwine switched off ends it and it eases out, a command then says \"{refused}\", and it stays off when Entwine is on again (\"{scene.Card().ToolNote}\")",
            offNow && eased && refused == "[Entwine] Entwine is off." && !scene.Card().LineUp.On && scene.Hers.PoseIsUntouched(out _));

        // A zone change, and Entwine letting go of every bone: at once.
        scene.Chat("lineup");
        scene.Frames(30);
        typeof(PartnerTools).GetMethod("OnZone", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(tools, [(uint)132]);
        var zone = scene.Tools.LineUpWith("Mira Sol")!;
        var zoneOff = !zone.On && !zone.Showing && zone.Ended == "zone change";
        scene.Frames(1);
        scene.Chat("lineup");
        scene.Frames(30);
        lock (scene.Game.Deformer.Gate)
            tools.Released();
        var released = scene.Tools.LineUpWith("Mira Sol")!;
        Check($"line up: a zone change ends it at once (\"{zone.Ended}\"), and so does Entwine letting go of every bone (\"{released.Ended}\")",
            zoneOff && !released.On && !released.Showing && released.Ended == "Entwine stopped");

        // More than 3 m off: the card's row says so and a press does nothing.
        scene.Hers.Place(new Vector3(0f, 0f, 4f), 90f, 1f);
        scene.Frames(3);
        var far = tools.ViewOf(tools.Who(null, "Mira"));
        var farSaid = scene.Chat("lineup Mira");
        Check($"line up: Mira 4 m off by name: dim (\"{far.LineUp.WhyNot}\"), and the command says \"{farSaid}\"",
            !far.LineUp.May && far.LineUp.WhyNot == "Mira is 4.0 m away. Stand within 3 m." && farSaid == "[Entwine] Mira is 4.0 m away. Stand within 3 m.");
    }

    /// <summary> Adult content and intimate mode on: lined up before the plug, the plug goes in, the mode starts and ends; the line-up stays. </summary>
    private static void LineUpThroughTheMode()
    {
        using var scene = new LineUpScene(adult: true, SetupSource.Debug);
        var game = scene.Game;
        scene.Aria.Member.Looping = scene.Mira.Member.Looping = true;
        game.Plugin.Intimate.Pace = new CountedPace();
        var tools = scene.Tools;
        var card = scene.Card();
        card.LineUp.Toggle!();
        for (var k = 0; k < 12; k++)
            card.LineUp.Nudge!(LineUpAxis.Forward, 1, false);
        for (var k = 0; k < 12; k++)
            card.LineUp.Nudge!(LineUpAxis.Turn, 1, true);

        // Her socket sits 5 cm lower than his plug as she stands: one Shift-nudge up.
        card.LineUp.Nudge!(LineUpAxis.Up, 1, true);
        var before = game.Plugin.Intimate.State.Active;
        var began = false;
        for (var k = 0; k < 240 && !began; k++)
        {
            scene.Frames(1);
            began = game.Plugin.Intimate.State.Active;
        }

        var line = tools.LineUpWith("Mira Sol")!;
        Check($"line up before the plug: lined up face to face 12 cm ahead and 5 cm up, the plug goes in and intimate mode starts by itself; the line-up stays on ({LineUpMath.Describe(line.View)})",
            !before && began && line.On && line.Weight == 1f);

        // Touch: the places of her body the hands and the mouse go by are where her body is drawn.
        var spots = scene.Mira.Member.Runtime.Spots.Where(s => s.Found).ToList();
        var nearest = spots.Count > 0 ? spots.Min(s => LineUpMath.Across(s.WorldPos, new Vector3(0f, 0f, 0.12f))) : float.NaN;
        var real = spots.Count > 0 ? spots.Min(s => LineUpMath.Across(s.WorldPos, LineUpScene.MiraAt)) : float.NaN;
        Check($"line up: her {spots.Count} places are where she is drawn ({nearest:F2} m from there at most near; {real:F2} m from where the game has her)",
            spots.Count > 0 && nearest < 0.3f && real > 0.8f);

        // The menu shows the very same view as the card.
        game.Plugin.Intimate.Draw();
        var menu = game.Plugin.Intimate.View;
        Check("line up: the intimate menu's row is the card's own view", ReferenceEquals(menu.Tools, scene.Card()) && menu.LineUp.On);

        // Dim from the press of Climax until the climax is over.
        menu.Climax?.Invoke();
        scene.Frames(2);
        var dim = scene.Card();
        var dimSaid = dim.LineUp.WhyNot;
        var dimMay = dim.LineUp.May;
        Check($"line up: dim from the press of Climax (\"{dimSaid}\"), and still on", !dimMay && dimSaid == "Not during the climax." && dim.LineUp.On);

        // Intimate mode ends (its switch off): the line-up does not.
        game.Config.IntimateMode = false;
        var ended = false;
        for (var k = 0; k < 600 && !ended; k++)
        {
            scene.Frames(1);
            ended = !game.Plugin.Intimate.State.Active;
        }

        scene.Frames(30);
        Check($"line up: intimate mode ends, the line-up stays on, Mira still drawn on Aria's spot ({scene.Drawn().Root.Z:F3} ahead)", ended && tools.LineUpWith("Mira Sol")!.On && scene.Drawn().Root.Z is > 0.11f and < 0.13f);
    }

    /// <summary> A companion: asked to stand on the user's spot, none of its bones written. </summary>
    private static void LineUpCompanion()
    {
        using var scene = new LineUpScene(adult: false, SetupSource.Debug, companion: true);
        var card = scene.Card();
        card.LineUp.Toggle!();
        scene.Frames(30);
        var asks = (System.Collections.IDictionary)typeof(Entwine.Companions.CompanionService).GetField("lineUpAsks", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(scene.Game.Companions)!;
        var asked = asks.Contains("Lina") ? ((CompanionLineUp Ask, long At))asks["Lina"]! : default;
        card = scene.Card();
        Check($"line up with a companion: it is asked to stand on Aria's spot ({asked.Ask.Spot}, weight {asked.Ask.Weight:F2}), none of its bones written, only this screen (\"{card.LineUp.Reach()}\")",
            asked.Ask.Weight == 1f && asked.Ask.Spot.Length() < 1e-4f && scene.Hers.PoseIsUntouched(out _) && card.LineUp.Alone && card.LineUp.Reach() == "Only your screen");
    }

    /// <summary> Two paired plugins, intimate mode and adult content off, pets and holds off: a press on one screen reaches the other. </summary>
    private static void LineUpTwoScreens()
    {
        using var two = new Lovers();
        var (aria, mira) = (two.Aria, two.Mira);
        foreach (var game in new[] { aria, mira })
        {
            game.Config.ActsEnabled = false;
            game.Config.AdultContent = false;
            game.Config.IntimateMode = false;
        }

        // What went into Aria's boxes for Mira, by kind of record.
        var kinds = new List<byte[]>();
        aria.Mailbox.OnRead = (kind, address, data) =>
        {
            var secret = (aria.Config.Links ?? []).FirstOrDefault(l => l.Identity == mira.Identity)?.SecretBytes() ?? [];
            if (kind == MailKind.Live && secret.Length > 0 && PairCrypto.TryOpenLive(secret, aria.Identity, address, data, out var plain))
            {
                lock (kinds)
                    kinds.Add(Enumerable.Range(0, plain[16]).Select(i => plain[17 + i * 30 + 4]).ToArray());
            }

            return data;
        };

        two.Live(300);
        var paired = aria.Pairing.StartPairing() & mira.Pairing.StartPairing();
        var ready = paired && two.Until(() => two.AriaMira.Member.Source == SetupSource.Pair && two.MiraAria.Member.Source == SetupSource.Pair, 8000);

        // Before anything is pressed: no live box is written, and neither screen knows yet what the other's Entwine has.
        two.Live(1500);
        var ariaCard = aria.Plugin.Tools.ViewOf(aria.Plugin.Tools.Who());
        var miraSays = mira.Plugin.Tools.ViewOf(mira.Plugin.Tools.Who()).LineUp;
        Check($"line up, two screens, adult content off: before anything is pressed no live box was written ({aria.Mailbox.LivePuts}), and each card says \"{ariaCard.LineUp.Reach()}\"",
            ready && aria.Mailbox.LivePuts == 0 && kinds.Count == 0 && ariaCard.LineUp.Maybe && miraSays.Maybe && ariaCard.LineUp.Reach().Length == 0
            && ariaCard.LineUp.ButtonTip().EndsWith("Nobody really moves.\nTheir screen too, with Entwine 1.0 or newer.", StringComparison.Ordinal));

        // Aria lines up on her card: Mira's screen lines up too, the mirror way, and says who did it.
        ariaCard.LineUp.Toggle!();
        var both = two.Until(() => mira.Plugin.Tools.LineUpWith("Aria Vale") is { On: true, Weight: 1f } && aria.Plugin.Tools.LineUpWith("Mira Sol") is { Weight: 1f }, 6000);
        two.Live(200);
        var miraCard = mira.Plugin.Tools.ViewOf(mira.Plugin.Tools.Who());
        var onAria = two.AriaMira.Character.WorldNow("n_root");
        var onMira = two.MiraAria.Character.WorldNow("n_root");
        Check(FormattableString.Invariant($"line up, two screens: Aria presses; Mira's screen lines up too (\"{miraCard.Status()}\", \"{miraCard.ToolNote}\"); Mira drawn on Aria's spot on Aria's screen ({onAria.Z:F3}), Aria on Mira's spot on Mira's ({onMira.Z:F3})"),
            both && miraCard.LineUp.On && miraCard.Status() == "lined up with Aria" && onAria.Length() < 1e-3f && MathF.Abs(onMira.Z - 1.5f) < 1e-3f);
        var knows = two.Until(() => aria.Plugin.Tools.ViewOf(aria.Plugin.Tools.Who()).LineUp.Both && mira.Plugin.Tools.ViewOf(mira.Plugin.Tools.Who()).LineUp.Both, 3000);
        Check($"line up, two screens: once each read a box of the other's, both cards say \"{aria.Plugin.Tools.ViewOf(aria.Plugin.Tools.Who()).LineUp.Reach()}\"", knows);

        // Mira nudges Aria 10 cm forward on her screen: Aria's screen draws Mira the mirror way, 10 cm behind her.
        miraCard.LineUp.Nudge!(LineUpAxis.Forward, 1, true);
        var nudged = two.Until(() => aria.Plugin.Tools.LineUpWith("Mira Sol")?.View.Forward == -0.1f, 6000);
        two.Live(300);
        onAria = two.AriaMira.Character.WorldNow("n_root");
        int[] seenAfter;
        lock (kinds)
            seenAfter = kinds.SelectMany(k => k).Select(b => (int)b).Distinct().ToArray();
        Check(FormattableString.Invariant($"line up, two screens: Mira nudges; Aria's screen draws Mira 10 cm behind her ({onAria.Z:F3}); the boxes now carry the record (kinds [{string.Join(",", seenAfter)}])"),
            nudged && MathF.Abs(onAria.Z + 0.1f) < 1e-3f && seenAfter.Contains(LineUpWire.Kind) && !seenAfter.Contains(IntimateWire.Kind));

        // Mira lets go: Aria's screen lets go too.
        miraCard.LineUp.Toggle!();
        var letGo = two.Until(() => aria.Plugin.Tools.LineUpWith("Mira Sol") is { On: false, Showing: false }, 6000);
        two.Live(100);
        ariaCard = aria.Plugin.Tools.ViewOf(aria.Plugin.Tools.Who());
        var home = two.AriaMira.Character.WorldNow("n_root");
        Check(FormattableString.Invariant($"line up, two screens: Mira lets go; Aria's screen lets go too (\"{ariaCard.ToolNote}\"), Mira drawn where the game has her again ({home.Z:F3})"),
            letGo && ariaCard.ToolNote == "Mira let go." && MathF.Abs(home.Z - 1.5f) < 1e-3f);

        // Aria lines up again and then switches Entwine off: her screen lets go at once, and Mira's lets go too.
        ariaCard.LineUp.Toggle!();
        var again = two.Until(() => mira.Plugin.Tools.LineUpWith("Aria Vale") is { On: true, Weight: 1f }, 6000);
        aria.Config.Enabled = false;
        var offThere = two.Until(() => mira.Plugin.Tools.LineUpWith("Aria Vale") is { On: false, Showing: false }, 6000);
        aria.Config.Enabled = true;
        two.Live(100);
        Check($"line up, two screens: Aria lines up again ({again}) and switches Entwine off: Mira's screen lets go too (\"{mira.Plugin.Tools.ViewOf(mira.Plugin.Tools.Who()).ToolNote}\")",
            again && offThere && aria.Plugin.Tools.LineUpWith("Mira Sol") is { On: false });

        // Off on both, nothing changed since: some time later (30 s, here 3 s) neither screen tells or reads for it.
        var quietFor = PairService.ToolsQuiet;
        PairService.ToolsQuiet = TimeSpan.FromSeconds(3);
        try
        {
            two.Live(6000);
            var (puts, reads) = (aria.Mailbox.LivePuts, aria.Mailbox.LiveReads);
            two.Live(2000);
            Check($"line up, two screens: off on both and nothing changed: after the quiet time, 2 s with {aria.Mailbox.LivePuts - puts} live box writes and {aria.Mailbox.LiveReads - reads} reads",
                aria.Mailbox.LivePuts == puts && aria.Mailbox.LiveReads == reads);
        }
        finally
        {
            PairService.ToolsQuiet = quietFor;
        }
    }

    /// <summary>
    /// Two paired plugins; the line-up was used with many nudges and let go, then Mira's plugin starts anew (a
    /// reload) while Aria's goes on, and Mira presses Line up before her screen heard anything of Aria's. Aria's
    /// screen follows, and both stay lined up.
    /// </summary>
    private static void LineUpRestart()
    {
        var log = new List<string>();
        void Heard(string line)
        {
            if (line.Contains("line-up", StringComparison.Ordinal))
            {
                lock (log)
                    log.Add(line);
            }
        }

        FileLog.Heard += Heard;
        try
        {
            using var two = new Lovers();
            foreach (var game in new[] { two.Aria, two.Mira })
            {
                game.Config.ActsEnabled = false;
                game.Config.AdultContent = false;
                game.Config.IntimateMode = false;
            }

            two.Live(300);
            var paired = two.Aria.Pairing.StartPairing() & two.Mira.Pairing.StartPairing();
            var ready = paired && two.Until(() => two.AriaMira.Member.Source == SetupSource.Pair && two.MiraAria.Member.Source == SetupSource.Pair, 8000);
            var aria = two.Aria.Plugin.Tools;

            // When Aria's box for Mira is written, as the mailbox sees it.
            var toMira = PairCrypto.LiveAddress((two.Aria.Config.Links ?? []).First(l => l.Identity == two.Mira.Identity).SecretBytes() ?? [], two.Aria.Identity);
            long ariaWrote = 0;
            two.Aria.Mailbox.PutAnswer = (kind, address) =>
            {
                if (kind == MailKind.Live && address == toMira)
                    Interlocked.Exchange(ref ariaWrote, Environment.TickCount64);
                return null;
            };

            // Aria lines up, nudges 30 times and lets go: her change number is far ahead of anything a new plugin counts.
            aria.ViewOf(aria.Who()).LineUp.Toggle!();
            var on = two.Until(() => two.Mira.Plugin.Tools.LineUpWith("Aria Vale") is { On: true }, 6000);
            for (var i = 0; i < 30; i++)
            {
                aria.ViewOf(aria.Who()).LineUp.Nudge!(LineUpAxis.Forward, 1, false);
                two.Live(20);
            }

            var nudged = two.Until(() => two.Mira.Plugin.Tools.LineUpWith("Aria Vale")?.Rev == aria.LineUpWith("Mira Sol")?.Rev, 6000);
            aria.ViewOf(aria.Who()).LineUp.Toggle!();
            var off = two.Until(() => two.Mira.Plugin.Tools.LineUpWith("Aria Vale") is { On: false, Showing: false }, 6000);
            var ariaRev = aria.LineUpWith("Mira Sol")?.Rev ?? 0;

            // Aria's box is written every second for a few seconds after a change; once it has not been for 3.3 s, what
            // it says is too old for a screen to take.
            var quiet = two.Until(() => Environment.TickCount64 - Interlocked.Read(ref ariaWrote) >= 3300, 12000);

            // Mira's plugin starts anew and she presses Line up as soon as her card lets her.
            two.RestartMira();
            var mira = two.Mira.Plugin.Tools;
            var may = two.Until(() => mira.ViewOf(mira.Who()).LineUp.May, 3000);
            mira.ViewOf(mira.Who()).LineUp.Toggle!();
            var pressedAt = Environment.TickCount64;
            var followed = two.Until(() => aria.LineUpWith("Mira Sol") is { On: true, Weight: 1f } && mira.LineUpWith("Aria Vale") is { On: true, Weight: 1f }, 6000);
            var tookMs = Environment.TickCount64 - pressedAt;
            var ariaCard = aria.ViewOf(aria.Who());

            // For 13 s more, with the box written again every second while it is on.
            var stayed = two.Until(() => aria.LineUpWith("Mira Sol") is not { On: true } || mira.LineUpWith("Aria Vale") is not { On: true }, 13000) == false;
            var (a, m) = (aria.LineUpWith("Mira Sol"), mira.LineUpWith("Aria Vale"));

            // Which screen saw that the two counted apart depends on whose box was read first: Aria's (Mira's
            // plugin started anew, her press taken) or Mira's (Aria's older word heard, the press kept). One of them, once.
            string[] said;
            lock (log)
                said = log.Where(l => l.Contains("started anew", StringComparison.Ordinal) || l.Contains("first word", StringComparison.Ordinal)).ToArray();
            var oneLine = said.Length == 1 && (said[0].Contains("line-up: Mira Sol's Entwine started anew; took what their screen says (on,", StringComparison.Ordinal)
                                               || said[0].Contains("line-up: first word from Aria Vale's screen; kept what you pressed here (on,", StringComparison.Ordinal));
            Check($"line up, two screens: Mira's plugin starts anew after Aria's line-up went to change {ariaRev}; Mira presses Line up before her screen heard Aria's; Aria's screen follows in {tookMs} ms (\"{ariaCard.ToolNote}\") and both stay lined up for 13 s (Aria {(a?.On == true ? "on" : "off")} rev {a?.Rev}, Mira {(m?.On == true ? "on" : "off")} rev {m?.Rev}); log: {string.Join(" | ", said)}",
                ready && on && nudged && off && ariaRev >= 32 && quiet && may && followed && stayed && ariaCard.ToolNote == "Mira lined you up."
                && a is { On: true } && m is { On: true } && a.Rev == m.Rev && oneLine);
        }
        finally
        {
            FileLog.Heard -= Heard;
        }
    }
}
