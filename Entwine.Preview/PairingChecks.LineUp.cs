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
            // Four parts that know nothing of each other, to run side by side: ENTWINE_ONLY says which, and any other word is all of it.
            var only = Environment.GetEnvironmentVariable("ENTWINE_ONLY") ?? string.Empty;
            var all = only is not ("picks" or "modes" or "screens" or "restarts");
            if (all || only == "picks")
            {
                LineUpAlone();
                LineUpPicks();
                LineUpByKey();
            }

            if (all || only == "modes")
            {
                LineUpOlderPair();
                LineUpThroughTheMode();
                LineUpMovedAway();
                LineUpCompanion();
                LineUpTwoCompanions();
                LineUpCompanionNudges();
            }

            if (all || only == "screens")
            {
                LineUpTwoScreens();
            }

            if (all || only == "restarts")
            {
                LineUpRestart();
                LineUpSwitchedOff();
                LineUpRestartWhileOn();
            }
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

    /// <summary> Adjust switched on and Line up pressed, on somebody's card. </summary>
    internal static void AdjustOn(ToolsView card) => LineUpScene.LineUpOn(card);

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

        /// <summary> Adjust on, then its Line up: exactly on one spot, as people get there with the buttons. </summary>
        public static void LineUpOn(ToolsView card)
        {
            card.LineUp.Toggle!();
            card.LineUp.LineUp!();
        }

        /// <summary> Mira drawn right where the game has her, facing her own way. </summary>
        public bool AtHome(out string said)
        {
            var (root, front) = Drawn();
            var way = front - root;
            said = FormattableString.Invariant($"{Vector3.Distance(root, MiraAt) * 1000f:F2} mm from where the game has her, facing {MathF.Atan2(way.X, way.Z) * 180f / MathF.PI:F0}");
            return Vector3.Distance(root, MiraAt) < 1.5e-3f && way.X > 0.02f && MathF.Abs(way.Z) < 2e-3f;
        }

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

        var who = tools.Who();
        var card = scene.Card();
        Check($"line up, adult content off: the card's row is for the nearest within 3 m ({who.Name} at {who.Distance:F2} m), may be pressed, says \"{card.Status()}\"",
            who.Name == "Mira Sol" && card.LineUp.May && !card.LineUp.On && card.Status() == "with Mira" && card.LineUp.Reach() == "Only your screen");

        card.LineUp.Toggle!();
        var jumped = 0f;
        for (var k = 0; k < 30; k++)
        {
            scene.Frames(1);
            jumped = MathF.Max(jumped, Vector3.Distance(scene.Drawn().Root, LineUpScene.MiraAt));
        }

        card = scene.Card();
        var stays = scene.AtHome(out var home0);
        Check($"adjust: turned on, Mira stays where she is ({home0}; at most {jumped * 1000f:F2} mm on the way), {LineUpMath.Describe(card.LineUp.Offset)}; the card says \"{card.Status()}\", the status line \"{card.ToolNote}\"",
            stays && jumped < 1.5e-3f && card.LineUp is { On: true, Exact: false, AtReal: true } && card.Status() == "adjusting with Mira" && card.ToolNote == "Adjust is on.");

        card.LineUp.Place!(card.LineUp.Offset.With(LineUpAxis.Turn, card.LineUp.Offset.Turn + 180f), true);
        scene.Frames(30);
        var (halfRoot, halfFront) = scene.Drawn();
        Check(FormattableString.Invariant($"adjust: the half turn turns her round in place ({Vector3.Distance(halfRoot, LineUpScene.MiraAt) * 1000f:F2} mm off, her front {(halfFront - halfRoot).X * 100f:F1} cm along X, away from where it was)"),
            Vector3.Distance(halfRoot, LineUpScene.MiraAt) < 1.5e-3f && (halfFront - halfRoot).X < -0.02f);
        card = scene.Card();
        card.LineUp.Reset!();
        scene.Frames(30);
        Check("adjust: Reset puts her back where she really is, and Adjust stays on", scene.AtHome(out _) && scene.Card().LineUp is { On: true, AtReal: true });

        for (var k = 0; k < 150; k++)
            card.LineUp.Nudge!(LineUpAxis.Up, 1, LineUpStep.Big);
        scene.Frames(60);
        var high = scene.Drawn().Root.Y;
        Check(FormattableString.Invariant($"adjust: 150 big steps up stop at {high:F2} m, still drawn and still on"), high is > 5.4f and < 5.6f && scene.Card().LineUp.On);
        card.LineUp.LineUp!();
        scene.Frames(60);
        card = scene.Card();
        var drawn = scene.OnSpot(0f, out var where);
        Check($"line up, adult content off, no plug, Mira with no setup: drawn on Aria's spot facing her way, her place in the game untouched ({where}); the card says \"{card.Status()}\", the status line \"{card.ToolNote}\"",
            drawn && card.LineUp.On && card.Status() == "lined up with Mira" && card.ToolNote == "Lined up." && card.ToolNoteFresh && !scene.Game.Plugin.Intimate.State.Active);
        Check($"line up: with Mira the one who moves, the user's own body is not drawn anywhere else ({scene.Aria.Editor.DrawnAtCount} times; Mira's {scene.Mira.Editor.DrawnAtCount})",
            scene.Aria.Editor.DrawnAtCount == 0 && scene.Mira.Editor.DrawnAtCount > 0 && !card.LineUp.MoveMe);

        var (ariaWas, miraWas) = (scene.Mine.WorldNow("n_root"), scene.Hers.WorldNow("n_root"));
        var swapJump = 0f;
        for (var k = 0; k < 40; k++)
        {
            if (k % 8 == 0)
                card.LineUp.Mover!(k % 16 == 0 ? LineUpWho.Me : LineUpWho.Them);
            scene.Frames(1);
            swapJump = MathF.Max(swapJump, MathF.Max(Vector3.Distance(scene.Mine.WorldNow("n_root"), ariaWas), Vector3.Distance(scene.Hers.WorldNow("n_root"), miraWas)));
        }

        card = scene.Card();
        Check(FormattableString.Invariant($"adjust: Moves pressed five times, Mira 1.5 m from where the game has her: both stay drawn where they were ({swapJump * 1000f:F2} mm at most), and Reset can be pressed"),
            card.LineUp is { MoveMe: true, AtReal: false, BothMoved: true } && swapJump < 0.002f);
        card.LineUp.Reset!();
        scene.Frames(30);
        Check("adjust: Reset after the swap puts Mira back where she really is, with Me still the one who moves", scene.AtHome(out _) && scene.Card().LineUp is { MoveMe: true, AtReal: true, BothMoved: false });

        card.LineUp.LineUp!();
        scene.Frames(30);
        var (ariaThen, miraThen) = (scene.Aria.Editor.DrawnAtCount, scene.Mira.Editor.DrawnAtCount);
        scene.Frames(10);
        card = scene.Card();
        var ariaAt = scene.Mine.WorldNow("n_root");
        var miraAt = scene.Hers.WorldNow("n_root");
        Check(FormattableString.Invariant($"line up, \"Who moves: Me\": Aria is drawn on Mira's spot ({Vector3.Distance(ariaAt, LineUpScene.MiraAt) * 100f:F1} cm from where the game has Mira) and Mira stands where the game has her ({Vector3.Distance(miraAt, LineUpScene.MiraAt) * 100f:F1} cm; drawn elsewhere {scene.Mira.Editor.DrawnAtCount - miraThen} times since)"),
            card.LineUp is { MoveMe: true, Exact: true } && scene.Aria.Editor.DrawnAtCount > ariaThen && scene.Mira.Editor.DrawnAtCount == miraThen && Vector3.Distance(ariaAt, LineUpScene.MiraAt) < 0.002f && Vector3.Distance(miraAt, LineUpScene.MiraAt) < 0.002f);
        card.LineUp.Reset!();
        card.LineUp.Mover!(LineUpWho.Them);
        card.LineUp.LineUp!();
        scene.Frames(30);

        card.LineUp.Nudge!(LineUpAxis.Forward, 1, LineUpStep.Big);
        scene.Frames(30);
        var ahead = scene.OnSpot(0.1f, out var aheadWhere);
        var reset = scene.Chat("adjust reset");
        scene.Frames(30);
        var back = scene.AtHome(out _);
        var again = scene.Chat("adjust reset");
        var exactly = scene.Chat("lineup");
        scene.Frames(30);
        Check($"line up: Shift-nudged ahead, she is drawn 10 cm ahead ({aheadWhere}); \"/entwine adjust reset\": \"{reset}\", then \"{again}\"; \"/entwine lineup\" while adjusting: \"{exactly}\"",
            ahead && back && reset == "[Entwine] You and Mira are where you really are again." && again == "[Entwine] You and Mira are where you really are already."
            && exactly == "[Entwine] Lined up with Mira." && scene.OnSpot(0f, out _));

        var off = scene.Chat("lineup");
        scene.Frames(30);
        var home = scene.Hers.PoseIsUntouched(out _);
        var on = scene.Chat("lineup mira");
        var nobody = scene.Chat("lineup Zed");
        scene.Frames(30);
        Check($"line up: \"/entwine lineup\" toggles (\"{off}\", \"{on}\"), off leaves her pose the game's own, a name not here says \"{nobody}\"",
            off == "[Entwine] Let go of Mira." && home && on == "[Entwine] Lined up with Mira." && nobody == "[Entwine] Zed is not here." && scene.OnSpot(0f, out _));

        var adjustOff = scene.Chat("adjust");
        scene.Frames(30);
        var adjustOn = scene.Chat("adjust mira");
        scene.Frames(30);
        Check($"adjust: \"/entwine adjust\" lets go (\"{adjustOff}\") and starts anew from where both are, not from the last time (\"{adjustOn}\")",
            adjustOff == "[Entwine] Let go of Mira." && adjustOn == "[Entwine] Adjust is on with Mira." && scene.AtHome(out _));

        scene.Hers.Place(LineUpScene.MiraAt + new Vector3(0f, 0f, 1.3f), 90f, 1f);
        scene.Frames(30);
        card = scene.Card();
        var walked = card.ToolNote;
        scene.Hers.Place(LineUpScene.MiraAt, 90f, 1f);
        scene.Frames(30);
        Check($"line up: Mira walks 1.3 m: let go by itself (\"{walked}\"), her pose the game's own again", walked == "Let go: they moved." && !scene.Card().LineUp.On && scene.Hers.PoseIsUntouched(out _));

        scene.Chat("lineup");
        scene.Frames(10);
        scene.Mira.Member.Present = false;
        scene.Frames(150);
        scene.Mira.Member.Present = true;
        scene.Frames(5);
        Check($"line up: Mira not drawn for 2.5 s: let go (\"{scene.Card().ToolNote}\")", !scene.Card().LineUp.On && scene.Card().ToolNote == "Let go: one of you is not drawn.");

        scene.Chat("lineup");
        scene.Frames(30);
        scene.Game.Config.Enabled = false;
        scene.Frames(1);
        var offNow = !scene.Tools.LineUpWith("Mira Sol")!.On && scene.Tools.LineUpWith("Mira Sol")!.Showing;
        var refused = scene.Chat("lineup");
        // On one spot a tongue is in a mouth too: that lets go first, then she goes back.
        scene.Frames(70);
        var eased = !scene.Tools.LineUpWith("Mira Sol")!.Showing && scene.Hers.PoseIsUntouched(out _);
        scene.Game.Config.Enabled = true;
        scene.Frames(30);
        Check($"line up: Entwine switched off ends it and it eases out, a command then says \"{refused}\", and it stays off when Entwine is on again (\"{scene.Card().ToolNote}\")",
            offNow && eased && refused == "[Entwine] Entwine is off." && !scene.Card().LineUp.On && scene.Hers.PoseIsUntouched(out _));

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

        scene.Hers.Place(new Vector3(0f, 0f, 4f), 90f, 1f);
        scene.Frames(3);
        var far = tools.ViewOf(tools.Who(null, "Mira"));
        var farSaid = scene.Chat("lineup Mira");
        Check($"line up: Mira 4 m off by name: dim (\"{far.LineUp.WhyNot}\"), and the command says \"{farSaid}\"",
            !far.LineUp.May && far.LineUp.WhyNot == "Mira is 4.0 m away. Stand within 3 m." && farSaid == "[Entwine] Mira is 4.0 m away. Stand within 3 m.");
    }

    /// <summary> The Line up key and "/entwine lineup", as in 1.8: pressed again they let go, nudged in between or not; "lineup reset" puts the two on one spot again. </summary>
    private static void LineUpByKey()
    {
        using var scene = new LineUpScene(adult: false);
        string Say(string words)
        {
            var said = scene.Chat(words);
            scene.Frames(30);
            return said["[Entwine] ".Length..];
        }

        void Nudge()
        {
            for (var k = 0; k < 2; k++)
                scene.Card().LineUp.Nudge!(LineUpAxis.Forward, 1, LineUpStep.Big);
            scene.Frames(30);
        }

        bool On() => scene.Card().LineUp.On;
        var none = Say("lineup reset");
        var still = !On();
        var first = Say("lineup");
        Nudge();
        var nudged = scene.OnSpot(0.2f, out _);
        var again = Say("lineup");
        Check($"line up by key: \"{first}\", nudged 20 cm ({nudged}), pressed again \"{again}\", and she is back where the game has her",
            first == "Lined up with Mira." && nudged && again == "Let go of Mira." && !On() && scene.Hers.PoseIsUntouched(out _));

        Say("lineup");
        Nudge();
        var reset = Say("lineup reset");
        var spot = On() && scene.OnSpot(0f, out _);
        var twice = Say("lineup reset");
        Check($"line up by key: \"lineup reset\" says \"{none}\" while nothing is on, puts her on one spot again after a nudge (\"{reset}\") and says so when she is (\"{twice}\")",
            still && none == "Adjust is not on with Mira." && spot && reset == "Lined up with Mira." && twice == "Lined up with Mira already." && On());

        // Begun with Adjust, or gone back with its Reset, the two are not lined up: the first press does that, the next lets go.
        var home = Say("adjust reset") == "You and Mira are where you really are again." && scene.AtHome(out _);
        var from = Say("lineup");
        scene.Card().LineUp.Mover!(LineUpWho.Me);
        Nudge();
        var swapped = Say("lineup");
        scene.Card().LineUp.Mover!(LineUpWho.Them);
        Say("adjust");
        Nudge();
        var fromAdjust = Say("lineup");
        var exact = scene.OnSpot(0f, out _);
        Nudge();
        var last = Say("lineup");
        Check($"line up by key: after \"adjust reset\" it lines up (\"{from}\") and then lets go, also with who moves changed meanwhile (\"{swapped}\"); so it does from Adjust, nudged (\"{fromAdjust}\", \"{last}\")",
            home && from == "Lined up with Mira." && swapped == "Let go of Mira." && fromAdjust == "Lined up with Mira." && exact && last == "Let go of Mira." && !On());
    }

    /// <summary> A pair on 1.8 and one on this Entwine, by what their boxes say: which screens the card says it shows on. </summary>
    private static void LineUpOlderPair()
    {
        using var scene = new LineUpScene(adult: false);
        void Knows() => scene.Tools.PairsKnow([(5, 1005UL, ToolsWire.Knows.Sync | ToolsWire.Knows.LineUp)]);
        LineUpView Line() => scene.Card().LineUp;
        void Ahead(int steps)
        {
            for (var k = 0; k < Math.Abs(steps); k++)
                Line().Nudge!(LineUpAxis.Forward, Math.Sign(steps), LineUpStep.Big);
            scene.Frames(30);
        }

        // What their screen says back once it heard: on 1.8 with nothing of the one who does not move, and off where it cannot show it.
        void Back(bool older)
        {
            var said = scene.Tools.LineUpWith("Mira Sol")!.Share();
            if (older)
                said = (LineUpWire.ForOlder(said) ?? said) with { Still = null };
            scene.Tools.HearLineUp(5, 1005, said with { InSenderFrame = !said.InSenderFrame, SenderMoves = !said.SenderMoves, From = 7, HeardYou = true }, true);
        }

        Knows();
        Line().Toggle!();
        scene.Frames(30);
        Back(older: true);
        var near = (Line().Reach(), Line().ButtonTip());
        Ahead(8);
        var before = (Line().Offset, Line().Reach());
        Back(older: true);
        scene.Frames(30);
        var far = (Line().Offset, Line().Reach(), Line().ButtonTip(), Line().On);
        Ahead(-8);
        var nearAgain = Line().Reach();
        Check($"line up, a pair on 1.8: \"{near.Item1}\"; {far.Offset.Local.Length():F1} m off \"{far.Item2}\" (\"{far.Item3}\"), and it stays on here; near again \"{nearAgain}\"",
            near == ("Both screens", "On, on both screens. Click to let go.") && far.On && far.Offset == before.Offset && far.Offset.Local.Length() > 1.6f && before.Item2 == "Only your screen" && far.Item2 == "Only your screen"
            && far.Item3 == "On, only on your screen. Click to let go." && nearAgain == "Both screens");

        Ahead(8);
        Back(older: false);
        var thisOne = Line().Reach();
        Line().Toggle!();
        scene.Frames(30);
        Check($"line up, a pair on this Entwine: \"{thisOne}\" that far off too", thisOne == "Both screens" && !Line().On);

        // One whose screen has said nothing of it yet, standing 2 m off.
        using var other = new LineUpScene(adult: false);
        other.Hers.Place(new Vector3(0f, 0f, 2f), 180f, 1f);
        other.Frames(3);
        other.Tools.PairsKnow([(5, 1005UL, ToolsWire.Knows.Sync | ToolsWire.Knows.LineUp)]);
        var ask = other.Card().LineUp;
        var unsure = (ask.ButtonTip(), ask.Reach());
        other.Tools.PairsKnow([(5, 1005UL, null)]);
        var unheard = other.Card().LineUp.ButtonTip();
        Check($"line up, a pair 2 m off whose screen has said nothing of it: \"{unsure.Item1.Split('\n')[^1]}\"",
            unsure.Item1.EndsWith("Their screen too, with Entwine 1.8.1 or newer.", StringComparison.Ordinal) && unsure.Item2.Length == 0 && unheard.EndsWith("Their screen too, with Entwine 1.8.1 or newer.", StringComparison.Ordinal));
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
        LineUpScene.LineUpOn(card);
        for (var k = 0; k < 12; k++)
            card.LineUp.Nudge!(LineUpAxis.Forward, 1, LineUpStep.Small);
        for (var k = 0; k < 12; k++)
            card.LineUp.Nudge!(LineUpAxis.Turn, 1, LineUpStep.Big);

        card.LineUp.Nudge!(LineUpAxis.Up, 1, LineUpStep.Big);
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

        var spots = scene.Mira.Member.Runtime.Spots.Where(s => s.Found).ToList();
        var nearest = spots.Count > 0 ? spots.Min(s => LineUpMath.Across(s.WorldPos, new Vector3(0f, 0f, 0.12f))) : float.NaN;
        var real = spots.Count > 0 ? spots.Min(s => LineUpMath.Across(s.WorldPos, LineUpScene.MiraAt)) : float.NaN;
        Check($"line up: her {spots.Count} places are where she is drawn ({nearest:F2} m from there at most near; {real:F2} m from where the game has her)",
            spots.Count > 0 && nearest < 0.3f && real > 0.8f);

        game.Plugin.Intimate.Tick();
        game.Plugin.Intimate.Draw();
        var menu = game.Plugin.Intimate.View;
        Check("line up: the intimate menu's row is the card's own view", ReferenceEquals(menu.Tools, scene.Card()) && menu.LineUp.On);

        menu.Climax?.Invoke();
        scene.Frames(2);
        var dim = scene.Card();
        var dimSaid = dim.LineUp.WhyNot;
        var dimMay = dim.LineUp.May;
        Check($"line up: dim from the press of Climax (\"{dimSaid}\"), and still on", !dimMay && dimSaid == "Not during the climax." && dim.LineUp.On);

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

    /// <summary> Lined up before the plug, as in <see cref="LineUpThroughTheMode"/>, until intimate mode is on and paced; then a line-up step, each frame before the plugin's. </summary>
    private static bool LinedUpAndPaced(LineUpScene scene, Action? before = null)
    {
        var game = scene.Game;
        scene.Aria.Member.Looping = scene.Mira.Member.Looping = true;
        game.Plugin.Intimate.Pace = new CountedPace();
        var card = scene.Card();
        LineUpScene.LineUpOn(card);
        for (var k = 0; k < 12; k++)
            card.LineUp.Nudge!(LineUpAxis.Forward, 1, LineUpStep.Small);
        for (var k = 0; k < 12; k++)
            card.LineUp.Nudge!(LineUpAxis.Turn, 1, LineUpStep.Big);
        card.LineUp.Nudge!(LineUpAxis.Up, 1, LineUpStep.Big);

        var began = false;
        for (var k = 0; k < 240 && !began; k++)
        {
            before?.Invoke();
            scene.Frames(1);
            began = game.Plugin.Intimate.State.Active;
        }

        for (var k = 0; k < 60; k++)
        {
            before?.Invoke();
            scene.Frames(1);
        }

        return began;
    }

    /// <summary> Lines that start so, heard while something runs. </summary>
    private static List<string> Hear(string start, Action run)
    {
        var heard = new List<string>();
        void Heard(string line)
        {
            if (line.StartsWith(start, StringComparison.Ordinal))
                heard.Add(line);
        }

        FileLog.Heard += Heard;
        try
        {
            run();
        }
        finally
        {
            FileLog.Heard -= Heard;
        }

        return heard;
    }

    /// <summary> In intimate mode, Line up lets go as Aria moves away past a metre in one step (no walk): the pace lets go for that reason. </summary>
    private static void LineUpMovedAway()
    {
        using var scene = new LineUpScene(adult: true, SetupSource.Debug);
        var began = LinedUpAndPaced(scene);
        var line = scene.Tools.LineUpWith("Mira Sol")!;
        var heard = Hear("animation speed: ", () =>
        {
            scene.Mine.Place(new Vector3(0f, 0f, -1.1f), 0f, 1f);
            scene.Frames(30);
        });
        Check($"line up, intimate mode: Aria steps 1.1 m back at once, Line up lets go (\"{line.Ended}\"), and so does the pace: \"{heard.FirstOrDefault()}\"",
            began && !line.On && line.Ended == LineUpState.YouMoved && heard.FirstOrDefault() == "animation speed: given back: moved away" && scene.Game.Plugin.Intimate.State.Active);
    }

    /// <summary> A companion lined up in intimate mode, nudged 20 cm back and forth five frames apart: its place moves fast, yet its steering stands, so the pace stays on. Here its steering does what the
    /// companion service does with the line-up's ask each frame; seen only from its place, the same nudges would look like walking. </summary>
    private static void LineUpCompanionNudges()
    {
        string Nudged(bool steered)
        {
            using var scene = new LineUpScene(adult: true, SetupSource.Debug, companion: true);
            var asks = (System.Collections.IDictionary)typeof(Entwine.Companions.CompanionService).GetField("lineUpAsks", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(scene.Game.Companions)!;
            var steer = new Entwine.Companions.Steering();
            var (from, fromFacing) = (LineUpScene.MiraAt, MathF.PI / 2f);
            steer.Place(from, fromFacing);
            var telling = true;
            void Serve()
            {
                if (asks.Contains("Lina"))
                {
                    var (ask, _) = ((CompanionLineUp Ask, long At))asks["Lina"]!;
                    var (spot, facing) = LineUpMath.CompanionStep(from, fromFacing, ask.Spot, ask.Facing, ask.Weight);
                    steer.Place(spot, facing);
                }

                scene.Hers.Place(steer.Position, steer.Facing * 180f / MathF.PI, 1f);
                if (telling)
                    scene.Mira.Member.Steered(Entwine.Companions.CompanionService.Walks(steer, Entwine.Companions.Gait.Idle));
            }

            if (!LinedUpAndPaced(scene, Serve))
                return "intimate mode did not begin";

            if (!steered)
            {
                telling = false;
                Thread.Sleep(600);
            }

            var card = scene.Card();
            var heard = Hear("animation speed: given back", () =>
            {
                card.LineUp.Nudge!(LineUpAxis.Forward, -1, LineUpStep.Big);
                for (var k = 0; k < 60; k++)
                {
                    if (k % 5 == 0)
                    {
                        card.LineUp.Nudge!(LineUpAxis.Forward, k % 10 == 0 ? 1 : -1, LineUpStep.Big);
                        card.LineUp.Nudge!(LineUpAxis.Forward, k % 10 == 0 ? 1 : -1, LineUpStep.Big);
                    }

                    Serve();
                    scene.Frames(1);
                }
            });
            return heard.FirstOrDefault() ?? "nothing";
        }

        var (steered, placeOnly) = (Nudged(true), Nudged(false));
        Check($"line up, a companion in intimate mode: 20 cm nudges back and forth, its steering standing: \"{steered}\" (seen from its place only: \"{placeOnly}\")",
            steered == "nothing" && placeOnly == "animation speed: given back: walking");
    }

    /// <summary> A companion: asked to stand on the user's spot, none of its bones written. </summary>
    private static void LineUpCompanion()
    {
        using var scene = new LineUpScene(adult: false, SetupSource.Debug, companion: true);
        var card = scene.Card();
        var asks = (System.Collections.IDictionary)typeof(Entwine.Companions.CompanionService).GetField("lineUpAsks", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(scene.Game.Companions)!;
        CompanionLineUp Asked() => asks.Contains("Lina") ? (((CompanionLineUp Ask, long At))asks["Lina"]!).Ask : default;
        card.LineUp.Toggle!();
        scene.Frames(30);
        var stay = Asked();
        card.LineUp.LineUp!();
        scene.Frames(30);
        var spot = Asked().Spot;

        // The companion service really puts it there; Reset still knows where it stood.
        scene.Hers.Place(spot, 0f, 1f);
        scene.Frames(3);
        card = scene.Card();
        var mayReset = !card.LineUp.AtReal;
        card.LineUp.Reset!();
        scene.Frames(60);
        var home = Asked();
        Check(FormattableString.Invariant($"adjust with a companion: asked to stay where it stands ({Vector3.Distance(stay.Spot, LineUpScene.MiraAt) * 1000f:F2} mm off), then, really put on Aria's spot, Reset asks it back to where it stood ({Vector3.Distance(home.Spot, LineUpScene.MiraAt) * 1000f:F2} mm off, {home.Facing * 180f / MathF.PI:F1} degrees)"),
            stay.Weight == 1f && Vector3.Distance(stay.Spot, LineUpScene.MiraAt) < 1.5e-3f && spot.Length() < 1e-4f && mayReset && Vector3.Distance(home.Spot, LineUpScene.MiraAt) < 1.5e-3f && MathF.Abs(home.Facing - MathF.PI / 2f) < 1e-3f);
        scene.Hers.Place(LineUpScene.MiraAt, 90f, 1f);
        card.LineUp.LineUp!();
        scene.Frames(60);
        var asked = asks.Contains("Lina") ? ((CompanionLineUp Ask, long At))asks["Lina"]! : default;
        card = scene.Card();
        Check($"line up with a companion: it is asked to stand on Aria's spot ({asked.Ask.Spot}, weight {asked.Ask.Weight:F2}), none of its bones written, drawn here and told to pairs who see your companions (\"{card.LineUp.Reach()}\")",
            asked.Ask.Weight == 1f && asked.Ask.Spot.Length() < 1e-4f && scene.Hers.PoseIsUntouched(out _) && card.LineUp.Alone && card.LineUp.Companion && card.LineUp.Reach() == "Your pairs see it too");

        // And the user themselves: the companion stays where it was put, and pairs are told where the user is.
        card.LineUp.Reset!();
        scene.Frames(60);
        var told = scene.Tools.TryShareSpot(out _, out _, out _, out _);
        var stood = Asked().Spot;
        card = scene.Card();
        card.LineUp.Mover!(LineUpWho.Me);
        for (var k = 0; k < 5; k++)
            card.LineUp.Nudge!(LineUpAxis.Up, 1, LineUpStep.Small);
        scene.Frames(60);
        card = scene.Card();
        var mine = scene.Mine.WorldNow("n_root");
        var shares = scene.Tools.TryShareSpot(out var withIndex, out _, out var companion, out var said);
        Check(FormattableString.Invariant($"adjust with a companion, the arrows move Aria: she is drawn 5 cm up ({mine.Y * 100f:F1}), it stays where it stood ({Vector3.Distance(Asked().Spot, stood) * 1000f:F2} mm), none of its bones written; pairs are told where she is, with nobody, and nothing before she moved ({LineUpMath.Describe(said.Offset)})"),
            card.LineUp is { MoveMe: true, On: true, AtReal: false } && MathF.Abs(mine.Y - 0.05f) < 2e-3f && MathF.Abs(mine.X) + MathF.Abs(mine.Z) < 2e-3f && Vector3.Distance(Asked().Spot, stood) < 1e-3f && scene.Hers.PoseIsUntouched(out _)
            && !told && shares && companion && withIndex == -1 && said is { On: true, Moves: false } && MathF.Abs(said.Offset.Up - 0.05f) < 1.5e-3f && card.LineUp.MoverTip(LineUpWho.Me).EndsWith(" Your pairs see it too.", StringComparison.Ordinal));
        card.LineUp.Reset!();
        scene.Frames(60);
        mine = scene.Mine.WorldNow("n_root");
        var reset = scene.Card().LineUp.AtReal && mine.Length() < 1.5e-3f && !scene.Tools.TryShareSpot(out _, out _, out _, out _);
        card.LineUp.Toggle!();
        scene.Frames(60);
        Check($"adjust with a companion: Reset has both where they are, and let go nothing is left of it", reset && scene.Mine.PoseIsUntouched(out _) && !scene.Tools.LineUpShowing);
    }

    /// <summary> Two companions and a person: the user's own body is in one line-up at a time, goes over without a leap, and by where it is drawn the others go. </summary>
    private static void LineUpTwoCompanions()
    {
        using var scene = new LineUpScene(adult: false, SetupSource.Debug, companion: true);
        using var second = FakeCharacter.WithSockets(new Vector3(-1f, 0f, 0.8f), 200f);
        using var third = FakeCharacter.WithSockets(new Vector3(0.9f, 0f, -0.8f), 30f);
        var tali = scene.Game.Add("Tali", second, SetupSource.Debug);
        tali.Member.FromCompanion = true;
        scene.Game.Seat(tali, 7, 1007);
        var mira = scene.Game.Add("Mira Sol", third, SetupSource.None);
        scene.Game.Seat(mira, 9, 1009);
        scene.Frames(3);
        var asks = (System.Collections.IDictionary)typeof(Entwine.Companions.CompanionService).GetField("lineUpAsks", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(scene.Game.Companions)!;
        Vector3 Asked(string name) => asks.Contains(name) ? (((CompanionLineUp Ask, long At))asks[name]!).Ask.Spot : new Vector3(float.NaN);
        LineUpView Card(string name) => scene.Tools.ViewOf(scene.Tools.Who(name)).LineUp;
        var (most, last) = (0f, scene.Mine.WorldNow("n_root"));
        void Frames(int count)
        {
            for (var k = 0; k < count; k++)
            {
                scene.Frames(1);
                var now = scene.Mine.WorldNow("n_root");
                (most, last) = (MathF.Max(most, Vector3.Distance(now, last)), now);
            }
        }

        Vector3 Me() => scene.Mine.WorldNow("n_root");

        // On with Tali once before: which of them was the first is not to matter.
        Card("Tali").Toggle!();
        Frames(30);
        Card("Tali").Toggle!();
        Frames(30);
        Card("Lina").Toggle!();
        Frames(30);
        Card("Lina").Mover!(LineUpWho.Me);
        Card("Lina").LineUp!();
        Frames(60);
        var onLina = Vector3.Distance(Me(), LineUpScene.MiraAt) < 2e-3f;
        most = 0f;
        Card("Tali").Toggle!();
        Frames(30);
        var stays = Vector3.Distance(Asked("Tali"), new Vector3(-1f, 0f, 0.8f)) < 2e-3f && most < 1e-4f && Card("Tali") is { MoveMe: false, AtReal: true, On: true };
        Card("Tali").LineUp!();
        Frames(60);
        Check(FormattableString.Invariant($"adjust with two companions: the user is drawn on Lina's spot; Tali, on as well, stays where she stands, and lined up she goes to where the user is drawn ({Vector3.Distance(Asked("Tali"), LineUpScene.MiraAt) * 1000f:F2} mm off) and not to where the game has them"),
            onLina && stays && Vector3.Distance(Asked("Tali"), LineUpScene.MiraAt) < 2e-3f && Card("Tali").Exact && most < 1e-4f);

        // Dragged a millimetre at a time from the user, who is drawn at an angle: straight on, and nothing to the side.
        Card("Lina").Nudge!(LineUpAxis.Turn, 1, LineUpStep.Big);
        Card("Lina").Nudge!(LineUpAxis.Turn, 1, LineUpStep.Big);
        Frames(60);
        Card("Tali").LineUp!();
        for (var k = 1; k <= 300; k++)
            Card("Tali").Place!(Card("Tali").Offset.With(LineUpAxis.Forward, k * 0.0004f), false);
        var dragged = Card("Tali").Offset;
        for (var k = 0; k < 20; k++)
            Card("Tali").Nudge!(LineUpAxis.Forward, 1, LineUpStep.Fine);
        var clicked = Card("Tali").Offset;
        Frames(60);
        var (front, side) = (Asked("Tali") - Me(), Card("Tali"));
        Check(FormattableString.Invariant($"adjust with two companions: Tali dragged 12 cm ahead of the user, who is drawn at an angle, by a fraction of a millimetre at a time goes straight ahead ({dragged}), and twenty of the finest clicks are 2 cm more ({clicked}, {front.Length() * 100f:F1} cm from the user)"),
            dragged.Near(new LineUpOffset(0.12f, 0f, 0f, 0f)) && clicked.Near(new LineUpOffset(0.14f, 0f, 0f, 0f)) && MathF.Abs(front.Length() - 0.14f) < 2e-3f && side.MeElsewhere);

        // Back, and now the arrows with Tali move the user.
        Card("Tali").Reset!();
        Frames(60);
        var words = Card("Tali").ResetTip();
        Check($"adjust with two companions: back she is where she was, which says nothing of the user (\"{words}\", \"{scene.Tools.Command("adjust reset Tali")}\")",
            words == "Tali did not move." && Vector3.Distance(Asked("Tali"), new Vector3(-1f, 0f, 0.8f)) < 2e-3f && Card("Tali").AtReal);
        var (lina, taliAt) = (Asked("Lina"), Asked("Tali"));
        most = 0f;
        Card("Tali").Mover!(LineUpWho.Me);
        Frames(30);
        var leap = most;
        var (was, over) = (Me(), Card("Tali").MoveMe && !Card("Lina").MoveMe);
        for (var k = 0; k < 5; k++)
            Card("Tali").Nudge!(LineUpAxis.Up, 1, LineUpStep.Small);
        Frames(60);
        var one = scene.Tools.TryShareSpot(out _, out _, out var companion, out var said);
        Check(FormattableString.Invariant($"adjust with two companions: Me with Tali takes the user over from Lina's without a leap ({leap * 1000f:F2} mm), 5 cm up is 5 cm up from there ({(Me() - was).Y * 100f:F1}), both companions stay ({Vector3.Distance(Asked("Lina"), lina) * 1000f:F2} and {Vector3.Distance(Asked("Tali"), taliAt) * 1000f:F2} mm), and pairs are told the one place where the user is"),
            over && leap < 2e-3f && Vector3.Distance(Me() - was, new Vector3(0f, 0.05f, 0f)) < 2e-3f && Vector3.Distance(Asked("Lina"), lina) < 2e-3f && Vector3.Distance(Asked("Tali"), taliAt) < 2e-3f
            && one && companion && Vector3.Distance(said.Offset.Local, Me()) < 3e-3f && Card("Lina").On && Card("Tali").On);

        // A person's goes first.
        most = 0f;
        Card("Mira Sol").Toggle!();
        Frames(60);
        var tali2 = Card("Tali");
        var refused = !scene.Tools.SetMover(scene.Tools.Who("Tali"), LineUpWho.Me) && !scene.Tools.SetMover(scene.Tools.Who("Tali"), LineUpWho.Both);
        Check(FormattableString.Invariant($"adjust with a person on top: the user goes home softly ({most * 1000f:F0} mm in a frame, {Me().Length() * 1000f:F2} mm off), both companions stay, and who moves with them is not to choose meanwhile (\"{tali2.MoverTip(LineUpWho.Me)}\")"),
            Card("Mira Sol").On && most is > 1e-3f and < 0.2f && Me().Length() < 2e-3f && Vector3.Distance(Asked("Lina"), lina) < 3e-3f && Vector3.Distance(Asked("Tali"), taliAt) < 3e-3f
            && tali2 is { MoveMe: false, MeTaken: "Mira" } && refused && tali2.MoverTip(LineUpWho.Me) == "Adjust is on with Mira too. Move yourself there.");

        Card("Mira Sol").Mover!(LineUpWho.Me);
        Card("Mira Sol").LineUp!();
        Frames(60);
        var onMira = Vector3.Distance(Me(), new Vector3(0.9f, 0f, -0.8f)) < 2e-3f;
        Card("Lina").LineUp!();
        Frames(60);
        Check("adjust with a person on top: moved there the user is on that one's spot, that line-up stays on, and a companion lined up goes there too",
            onMira && Card("Mira Sol") is { On: true, MoveMe: true } && Vector3.Distance(Asked("Lina"), new Vector3(0.9f, 0f, -0.8f)) < 3e-3f);

        // On and off again right away, while the user is still on the way back: they get there, and then the arrows do what they did.
        Card("Mira Sol").Toggle!();
        Frames(60);
        Card("Lina").Mover!(LineUpWho.Me);
        Card("Lina").Nudge!(LineUpAxis.Up, 1, LineUpStep.Big);
        Frames(60);
        var up = Me().Y;
        Card("Mira Sol").Toggle!();
        Frames(4);
        var busy = scene.Tools.LineUp(scene.Tools.Who("Lina"), orLetGo: false).Words;
        Card("Mira Sol").Toggle!();
        most = 0f;
        Frames(60);
        var there = Me().Length();
        Card("Lina").Mover!(LineUpWho.Me);
        Card("Lina").Nudge!(LineUpAxis.Up, 1, LineUpStep.Big);
        Frames(60);
        Check(FormattableString.Invariant($"adjust with a person on and off again at once: the user gets home ({up * 100f:F0} cm up before, {there * 1000f:F2} mm after, {most * 1000f:F0} mm in a frame at the most; \"{busy}\"), and the arrows with Lina move them again ({Me().Y * 100f:F1} cm)"),
            up > 0.045f && there < 2e-3f && busy == "Wait until you are back." && Card("Lina").MoveMe && MathF.Abs(Me().Y - 0.05f) < 2e-3f);
        Card("Mira Sol").Toggle!();
        Frames(60);

        foreach (var name in new[] { "Mira Sol", "Lina", "Tali" })
            Card(name).Toggle!();
        Frames(60);
        Check("adjust with all three let go: nothing is left of it", !scene.Tools.LineUpShowing && scene.Mine.PoseIsUntouched(out _) && third.PoseIsUntouched(out _));
    }

    /// <summary> Two paired plugins, intimate mode and adult content off, pets and holds off: a press on one screen reaches the other. </summary>
    private static void LineUpTwoScreens()
    {
        using var two = new Lovers();
        var (aria, mira) = (two.Aria, two.Mira);
        foreach (var game in new[] { aria, mira })
        {
            game.Config.AdultContent = false;
            game.Config.IntimateMode = false;
        }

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

        two.Live(1500);
        var ariaCard = aria.Plugin.Tools.ViewOf(aria.Plugin.Tools.Who());
        var miraSays = mira.Plugin.Tools.ViewOf(mira.Plugin.Tools.Who()).LineUp;
        Check($"line up, two screens, adult content off: before anything is pressed no live box was written ({aria.Mailbox.LivePuts}), and each card says \"{ariaCard.LineUp.Reach()}\"",
            ready && aria.Mailbox.LivePuts == 0 && kinds.Count == 0 && ariaCard.LineUp.Maybe && miraSays.Maybe && ariaCard.LineUp.Reach().Length == 0
            && ariaCard.LineUp.ButtonTip().EndsWith("Nobody really moves.\nTheir screen too, with Entwine 1.0 or newer.", StringComparison.Ordinal));

        ariaCard.LineUp.Toggle!();
        var begun = two.Until(() => mira.Plugin.Tools.LineUpWith("Aria Vale") is { On: true, Weight: 1f } && aria.Plugin.Tools.LineUpWith("Mira Sol") is { Weight: 1f }, 6000);
        two.Live(200);
        var (stillOnAria, stillOnHers) = (two.AriaMira.Character.WorldNow("n_root"), two.MiraHers.Character.WorldNow("n_root"));
        var adjusting = mira.Plugin.Tools.ViewOf(mira.Plugin.Tools.Who());
        Check(FormattableString.Invariant($"adjust, two screens: Aria turns it on; on both screens Mira stays where she is ({stillOnAria.Z:F3} on Aria's, {stillOnHers.Z:F3} on her own), Mira's card says \"{adjusting.Status()}\" and \"{adjusting.ToolNote}\", and both cards show the same rows ({LineUpMath.Describe(adjusting.LineUp.Offset)})"),
            begun && MathF.Abs(stillOnAria.Z - 1.5f) < 1.5e-3f && MathF.Abs(stillOnHers.Z - 1.5f) < 1.5e-3f && adjusting.Status() == "adjusting with Aria" && adjusting.ToolNote == "Aria turned on Adjust."
            && adjusting.LineUp.Offset.Near(aria.Plugin.Tools.ViewOf(aria.Plugin.Tools.Who()).LineUp.Offset));

        ariaCard.LineUp.LineUp!();
        two.Until(() => mira.Plugin.Tools.LineUpWith("Aria Vale") is { Exact: true }, 6000);
        two.Live(300);
        var both = two.Until(() => mira.Plugin.Tools.LineUpWith("Aria Vale") is { On: true, Weight: 1f } && aria.Plugin.Tools.LineUpWith("Mira Sol") is { Weight: 1f }, 6000);
        two.Live(200);
        var miraCard = mira.Plugin.Tools.ViewOf(mira.Plugin.Tools.Who());
        var onAria = two.AriaMira.Character.WorldNow("n_root");
        var miraOnHers = two.MiraHers.Character.WorldNow("n_root");
        var ariaOnMiras = two.MiraAria.Character.WorldNow("n_root");
        Check(FormattableString.Invariant($"line up, two screens: Aria presses; Mira's screen lines up too (\"{miraCard.Status()}\", \"{miraCard.ToolNote}\"); Mira is the one drawn on Aria's spot on both screens ({onAria.Z:F3} on Aria's, {miraOnHers.Z:F3} on Mira's own), and Aria stays where she is on Mira's ({ariaOnMiras.Z:F3})"),
            both && miraCard.LineUp.On && miraCard.Status() == "lined up with Aria" && miraCard.ToolNote == "Aria lined you up." && onAria.Length() < 1e-3f && miraOnHers.Length() < 1e-3f && ariaOnMiras.Length() < 1e-3f && miraCard.LineUp.MoveMe);
        var knows = two.Until(() => aria.Plugin.Tools.ViewOf(aria.Plugin.Tools.Who()).LineUp.Both && mira.Plugin.Tools.ViewOf(mira.Plugin.Tools.Who()).LineUp.Both, 3000);
        Check($"line up, two screens: once each read a box of the other's, both cards say \"{aria.Plugin.Tools.ViewOf(aria.Plugin.Tools.Who()).LineUp.Reach()}\"", knows);

        miraCard.LineUp.Nudge!(LineUpAxis.Forward, 1, LineUpStep.Big);
        var nudged = two.Until(() => aria.Plugin.Tools.LineUpWith("Mira Sol")?.View.Forward == 0.1f, 6000);
        two.Live(300);
        onAria = two.AriaMira.Character.WorldNow("n_root");
        int[] seenAfter;
        lock (kinds)
            seenAfter = kinds.SelectMany(k => k).Select(b => (int)b).Distinct().ToArray();
        Check(FormattableString.Invariant($"line up, two screens: Mira nudges herself forward; Aria's screen draws her 10 cm ahead ({onAria.Z:F3}); the boxes now carry the record (kinds [{string.Join(",", seenAfter)}])"),
            nudged && MathF.Abs(onAria.Z - 0.1f) < 1e-3f && seenAfter.Contains(LineUpWire.Kind) && !seenAfter.Contains(IntimateWire.Kind));

        var (ariaHere, miraHere) = (two.AriaHers.Character.WorldNow("n_root"), two.AriaMira.Character.WorldNow("n_root"));
        aria.Plugin.Tools.ViewOf(aria.Plugin.Tools.Who()).LineUp.Mover!(LineUpWho.Me);
        var swapped = two.Until(() => mira.Plugin.Tools.LineUpWith("Aria Vale") is { MoveSelf: false }, 6000);
        two.Live(300);
        var (ariaMoved, miraMoved) = (Vector3.Distance(two.AriaHers.Character.WorldNow("n_root"), ariaHere), Vector3.Distance(two.AriaMira.Character.WorldNow("n_root"), miraHere));
        var miraOnMiras = Vector3.Distance(two.MiraHers.Character.WorldNow("n_root"), miraHere);
        var ariaOnMirasNow = Vector3.Distance(two.MiraAria.Character.WorldNow("n_root"), ariaHere);
        Check(FormattableString.Invariant($"adjust, two screens: Aria picks Me; on her screen nobody moves ({ariaMoved * 1000f:F2} and {miraMoved * 1000f:F2} mm), and on Mira's neither ({ariaOnMirasNow * 1000f:F2} and {miraOnMiras * 1000f:F2} mm)"),
            swapped && ariaMoved < 0.002f && miraMoved < 0.002f && miraOnMiras < 0.002f && ariaOnMirasNow < 0.002f);
        aria.Plugin.Tools.ViewOf(aria.Plugin.Tools.Who()).LineUp.Mover!(LineUpWho.Them);
        two.Until(() => mira.Plugin.Tools.LineUpWith("Aria Vale") is { MoveSelf: true }, 6000);

        miraCard.LineUp.Toggle!();
        var letGo = two.Until(() => aria.Plugin.Tools.LineUpWith("Mira Sol") is { On: false, Showing: false }, 6000);
        two.Live(100);
        ariaCard = aria.Plugin.Tools.ViewOf(aria.Plugin.Tools.Who());
        var home = two.AriaMira.Character.WorldNow("n_root");
        Check(FormattableString.Invariant($"line up, two screens: Mira lets go; Aria's screen lets go too (\"{ariaCard.ToolNote}\"), Mira drawn where the game has her again ({home.Z:F3})"),
            letGo && ariaCard.ToolNote == "Mira let go." && MathF.Abs(home.Z - 1.5f) < 1e-3f);

        ariaCard.LineUp.Toggle!();
        var again = two.Until(() => mira.Plugin.Tools.LineUpWith("Aria Vale") is { On: true, Weight: 1f }, 6000);
        aria.Config.Enabled = false;
        var offThere = two.Until(() => mira.Plugin.Tools.LineUpWith("Aria Vale") is { On: false, Showing: false }, 6000);
        aria.Config.Enabled = true;
        two.Live(100);
        Check($"line up, two screens: Aria lines up again ({again}) and switches Entwine off: Mira's screen lets go too (\"{mira.Plugin.Tools.ViewOf(mira.Plugin.Tools.Who()).ToolNote}\")",
            again && offThere && aria.Plugin.Tools.LineUpWith("Mira Sol") is { On: false });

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

    /// <summary> Two paired plugins; the line-up was used with many nudges and let go. </summary>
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
                game.Config.AdultContent = false;
                game.Config.IntimateMode = false;
            }

            two.Live(300);
            var paired = two.Aria.Pairing.StartPairing() & two.Mira.Pairing.StartPairing();
            var ready = paired && two.Until(() => two.AriaMira.Member.Source == SetupSource.Pair && two.MiraAria.Member.Source == SetupSource.Pair, 8000);
            var aria = two.Aria.Plugin.Tools;

            var toMira = PairCrypto.LiveAddress((two.Aria.Config.Links ?? []).First(l => l.Identity == two.Mira.Identity).SecretBytes() ?? [], two.Aria.Identity);
            long ariaWrote = 0;
            two.Aria.Mailbox.PutAnswer = (kind, address) =>
            {
                if (kind == MailKind.Live && address == toMira)
                    Interlocked.Exchange(ref ariaWrote, Environment.TickCount64);
                return null;
            };

            aria.ViewOf(aria.Who()).LineUp.Toggle!();
            var on = two.Until(() => two.Mira.Plugin.Tools.LineUpWith("Aria Vale") is { On: true }, 6000);
            for (var i = 0; i < 30; i++)
            {
                aria.ViewOf(aria.Who()).LineUp.Nudge!(LineUpAxis.Forward, 1, LineUpStep.Small);
                two.Live(20);
            }

            var nudged = two.Until(() => two.Mira.Plugin.Tools.LineUpWith("Aria Vale")?.Rev == aria.LineUpWith("Mira Sol")?.Rev, 6000);
            aria.ViewOf(aria.Who()).LineUp.Toggle!();
            var off = two.Until(() => two.Mira.Plugin.Tools.LineUpWith("Aria Vale") is { On: false, Showing: false }, 6000);
            var ariaRev = aria.LineUpWith("Mira Sol")?.Rev ?? 0;

            var quiet = two.Until(() => Environment.TickCount64 - Interlocked.Read(ref ariaWrote) >= 3300, 12000);

            two.RestartMira();
            var mira = two.Mira.Plugin.Tools;
            var may = two.Until(() => mira.ViewOf(mira.Who()).LineUp.May, 3000);
            mira.ViewOf(mira.Who()).LineUp.Toggle!();
            var pressedAt = Environment.TickCount64;
            var followed = two.Until(() => aria.LineUpWith("Mira Sol") is { On: true, Weight: 1f } && mira.LineUpWith("Aria Vale") is { On: true, Weight: 1f }, 6000);
            var tookMs = Environment.TickCount64 - pressedAt;
            var ariaCard = aria.ViewOf(aria.Who());

            var stayed = two.Until(() => aria.LineUpWith("Mira Sol") is not { On: true } || mira.LineUpWith("Aria Vale") is not { On: true }, 13000) == false;
            var (a, m) = (aria.LineUpWith("Mira Sol"), mira.LineUpWith("Aria Vale"));

            string[] said;
            lock (log)
                said = log.Where(l => l.Contains("started anew", StringComparison.Ordinal) || l.Contains("first word", StringComparison.Ordinal)).ToArray();
            var oneLine = said.Length == 1 && (said[0].Contains("line-up: Mira Sol's Entwine started anew; took what their screen says (on,", StringComparison.Ordinal)
                                               || said[0].Contains("line-up: first word from Aria Vale's screen; kept what you pressed here (on,", StringComparison.Ordinal));
            Check($"line up, two screens: Mira's plugin starts anew after Aria's line-up went to change {ariaRev}; Mira presses Adjust before her screen heard Aria's; Aria's screen follows in {tookMs} ms (\"{ariaCard.ToolNote}\") and both stay lined up for 13 s (Aria {(a?.On == true ? "on" : "off")} rev {a?.Rev}, Mira {(m?.On == true ? "on" : "off")} rev {m?.Rev}); log: {string.Join(" | ", said)}",
                ready && on && nudged && off && ariaRev >= 32 && quiet && may && followed && stayed && ariaCard.ToolNote == "Mira turned on Adjust."
                && a is { On: true } && m is { On: true } && a.Rev == m.Rev && oneLine);
        }
        finally
        {
            FileLog.Heard -= Heard;
        }
    }
}
