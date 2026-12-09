using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Pairs;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary>
/// Sync and Line up in the whole plugin, through the windows people use: the Touch card's "In step" row and the
/// intimate menu's bottom row drawn from the plugin itself (nothing filled by hand) and clicked, the commands, and the
/// frame as the deformer runs it, on made-up animation clocks. Aria Vale has a plug, Mira Sol sockets, Lina is a
/// companion. Sync before the plug; Line up before the plug with the nudges from the card; the plug goes in and
/// intimate mode starts by itself; the menu shows and drives the same state; the climax dims both; the mode ends and
/// both go on; a companion lined up and standing in follows the user's loop by itself; Entwine switched off lets go.
/// </summary>
internal static partial class Shots
{
    private static int togetherPassed, togetherFailed;

    private static void TogetherCheck(string name, bool ok)
    {
        if (ok)
        {
            togetherPassed++;
            return;
        }

        togetherFailed++;
        Console.WriteLine($"FAIL  sync and line up together: {name}");
    }

    /// <summary> Lets the pace be set, and counts nothing: intimate mode needs a pace that works to show its usual line. </summary>
    private sealed class TogetherPace : IPaceWriter
    {
        public bool Works => true;

        public void Write(in PaceTarget own, in PaceTarget partner, float speed, float dt)
        {
        }

        public void GiveBack()
        {
        }

        public void Forget()
        {
        }
    }

    /// <summary> Words that belong to adult content: none is in what the card shows while it is off. </summary>
    private static readonly string[] AdultWords = ["plug", "socket", "vagina", "anus", "mouth", "climax", "intimate", "penis", "pace"];

    /// <summary> Returns how many of the checks failed. </summary>
    private static int Together()
    {
        (togetherPassed, togetherFailed) = (0, 0);
        var log = new List<string>();
        void Hear(string line)
        {
            lock (log)
                log.Add(line);
        }

        var bodies = new List<FakeCharacter>();
        FileLog.Heard += Hear;
        try
        {
            TogetherScenario(log, bodies);
        }
        finally
        {
            FileLog.Heard -= Hear;
            foreach (var body in bodies)
                body.Dispose();
            Theme.Snap(Palette.Entwine);
            Theme.Snap(true);
        }

        Console.WriteLine($"sync and line up together, whole plugin: {togetherPassed} passed, {togetherFailed} failed");
        return togetherFailed;
    }

    private static void TogetherScenario(List<string> log, List<FakeCharacter> bodies)
    {
        var game = new FakeGame();
        game.LogIn("Aria Vale");
        game.Config.Enabled = true;
        game.Config.DebugSetups = true;
        game.Config.AdultContent = true;
        game.Config.IntimateMode = true;
        game.Config.ActsEnabled = false;
        game.Config.Companions = [new CompanionConfig { Name = "Lina" }];

        FakeCharacter Made(FakeCharacter body)
        {
            bodies.Add(body);
            return body;
        }

        var miraAt = new Vector3(1.2f, 0f, 0.9f);
        var linaAt = new Vector3(-2.2f, 0f, 1.0f);
        var aria = game.Add("Aria Vale", Made(FakeCharacter.WithPlug(Vector3.Zero, 0f)), SetupSource.Mine);
        var mira = game.Add("Mira Sol", Made(FakeCharacter.WithSockets(miraAt, 90f)), SetupSource.Debug);
        var lina = game.Add("Lina", Made(FakeCharacter.WithSockets(linaAt, 0f)), SetupSource.Debug);
        lina.Member.FromCompanion = true;
        game.Seat(aria, 0, 1);
        game.Seat(mira, 5, 1005);
        game.Seat(lina, 240, 1240);

        // Each plays a looping animation: where each is in its loop, by where the body is in memory.
        var loops = new SyncChecks.Loops();
        foreach (var (body, index, time) in new[] { (aria, 0, 1.0f), (mira, 5, 2.6f), (lina, 240, 0.3f) })
        {
            body.Member.Address = FakeGame.AddressAt(index);
            body.Member.Looping = true;
            loops.Add(body.Member.Address, time);
        }

        var (ariaAt, miraLoop, linaLoop) = (aria.Member.Address, mira.Member.Address, lina.Member.Address);
        var tools = game.Plugin.Tools;
        var intimate = game.Plugin.Intimate;
        tools.LoopGame = loops;
        intimate.Pace = new TogetherPace();

        // One made-up clock for intimate mode and for Sync and Line up, a sixtieth of a second a frame, so the climax
        // plays out in its own time however fast the frames are drawn here.
        var now = IntimateBridge.Now();
        intimate.Clock = () => now;
        tools.Clock = () => now;

        // As the game runs the plugin: the render hook's frame (the deformer, with Sync and Line up in it), then the
        // main thread's part of Sync, then what Plugin.Draw does before the windows.
        void Frames(int count)
        {
            for (var i = 0; i < count; i++)
            {
                loops.Step(1f / 60f);
                now += 1_000_000 / 60;
                game.Frame();
                tools.Tick();
                intimate.Draw();
            }
        }

        int Count(string start)
        {
            lock (log)
                return log.Count(l => l.StartsWith(start, StringComparison.Ordinal));
        }

        string Chat(string words)
        {
            game.Chat.Clear();
            game.Command(words);
            return string.Join(" | ", game.Chat);
        }

        LineUpOffset Offset(string name) => tools.LineUpWith(name)?.View ?? LineUpOffset.Zero;
        static bool Near(float a, float b) => MathF.Abs(a - b) < 1e-4f;

        Frames(3);

        // The Touch card of the user's own, drawn from the plugin: its In step row is for Mira, the nearest within 3 m.
        // Each window is drawn on a pretend screen of its own, made anew for each turn, since the pictures in between
        // take a screen of their own.
        var main = new MainWindow(game.Plugin);
        main.Show(MainWindow.Tab.Touch);
        var cardSize = new Vector2(470, 900);
        var menu = intimate.Window;
        var menuSize = new Vector2(380, 640);
        ToolsRig Card() => new(main, cardSize + new Vector2(40, 40), new Vector2(20, 20), cardSize, 1f, Palette.Entwine);
        ToolsRig Menu() => new(menu, menuSize + new Vector2(48, 48), new Vector2(24, 24), null, 1f, Palette.Intimate);
        PartsEditor.InStepRowSeen Row()
        {
            using var rig = Card();
            return CardSeen(rig).InStep;
        }

        // Clicks one place of the card's row, as the row was just drawn.
        void OnCard(Func<PartsEditor.InStepRowSeen, Vector2> where, bool shift = false)
        {
            using var rig = Card();
            var seen = CardSeen(rig).InStep;
            rig.Click(where(seen), shift);
        }

        void OnMenu(Func<IntimateWindow, Vector2> where)
        {
            using var rig = Menu();
            rig.Frames(6);
            rig.Click(where(menu));
        }

        bool MenuNudgesShown()
        {
            using var rig = Menu();
            rig.Frames(6);
            return menu.NudgesShown;
        }

        var row = Row();
        TogetherCheck($"card before the plug: the row is for the nearest (\"{row.Status}\"), Sync and Line up can be pressed",
            row.Drawn && row.Status == "with Mira" && row.SyncPressable && row.LineUpPressable && !intimate.State.Active);
        Shoot("together-1-card-before", main, cardSize);

        // Sync on the card: at the next frame Mira's loop is where Aria's is. Aria's never moves.
        OnCard(r => r.SyncAt);
        Frames(1);
        row = Row();
        var view = tools.ViewOf(tools.Who());
        TogetherCheck($"card Sync: Mira's loop follows Aria's ({loops.Apart(ariaAt, miraLoop) * 1000f:F3} ms apart, {loops.Bodies[miraLoop].Writes} write), the row says \"{row.Status}\", the status line \"{view.ToolNote}\"",
            loops.Apart(ariaAt, miraLoop) < 1e-3f && loops.Bodies[miraLoop].Writes == 1 && row.Status == "Animations synced." && row.SyncLit && view.ToolNote == "Animations synced."
            && Count("animation sync: Mira Sol follows your loop (pressed here)") == 1);

        // The row says it for as long as the menu would, then who it is with again.
        Frames((int)(PartnerTools.PressShows * 60f) + 2);
        row = Row();
        view = tools.ViewOf(tools.Who());
        TogetherCheck($"card Sync, {PartnerTools.PressShows:F0} s later: the row says who it is with again (\"{row.Status}\"), as the menu's note is gone (\"{view.ToolNote}\")",
            row.Status == "with Mira" && view.ToolNote.Length == 0);

        // Line up on the card, then the nudges under the row: 12 cm ahead, turned round, 5 cm up (her socket sits lower).
        OnCard(r => r.LineUpAt);
        Frames(30);
        row = Row();
        var drawnRoot = mira.Character.WorldNow("n_root");
        TogetherCheck(FormattableString.Invariant($"card Line up: Mira is drawn on Aria's spot (root {drawnRoot.X:F3} {drawnRoot.Z:F3}), the row says \"{row.Status}\" with the nudges open under it"),
            tools.LineUpWith("Mira Sol") is { On: true } && drawnRoot.Length() < 1e-3f && row.Status == "Lined up." && row.NudgesShown && row.LineUpLit);

        OnCard(r => r.NudgeAt[1], shift: true);
        OnCard(r => r.NudgeAt[1]);
        OnCard(r => r.NudgeAt[1]);
        for (var k = 0; k < 12; k++)
            OnCard(r => r.NudgeAt[6], shift: true);
        OnCard(r => r.NudgeAt[5], shift: true);
        var nudged = Offset("Mira Sol");
        TogetherCheck($"card nudges: 16 clicks set the line-up to {LineUpMath.Describe(nudged)}",
            Near(nudged.Forward, 0.12f) && Near(nudged.Right, 0f) && Near(nudged.Up, 0.05f) && Near(MathF.Abs(nudged.Turn), 180f));
        Shoot("together-2-card-lined-up", main, cardSize);

        // "/entwine sync": the nearest, Mira, again.
        var said = Chat("sync");
        Frames(1);
        TogetherCheck($"\"/entwine sync\": \"{said}\", Mira's loop put where Aria's is again ({loops.Bodies[miraLoop].Writes} writes)",
            said == "[Entwine] Mira's animation is put in step with yours. Only on your screen." && loops.Bodies[miraLoop].Writes == 2 && loops.Apart(ariaAt, miraLoop) < 1e-3f);

        // The plug goes in on the body that is only drawn lined up, and intimate mode starts by itself.
        var began = false;
        for (var k = 0; k < 240 && !began; k++)
        {
            Frames(1);
            began = intimate.State.Active;
        }

        Frames(2);
        TogetherCheck($"lined up before the plug: it goes in and intimate mode starts by itself, the line-up still on ({LineUpMath.Describe(Offset("Mira Sol"))})",
            began && tools.LineUpWith("Mira Sol") is { On: true, Weight: 1f });

        // The menu, drawn from the plugin: its bottom row is the card's own view, lit and with the nudges open.
        TogetherCheck("menu: its bottom row is the very view the card draws, lined up, with the nudges open",
            ReferenceEquals(intimate.View.Tools, tools.ViewOf(tools.Who())) && intimate.View.Tools.LineUp.On && MenuNudgesShown() && intimate.View.Tools.MaySync);

        // Sync in the menu.
        var writes = loops.Bodies[miraLoop].Writes;
        var number = intimate.View.Tools.PressNumber;
        OnMenu(m => m.SyncAt);
        Frames(1);
        view = intimate.View.Tools;
        TogetherCheck($"menu Sync: Mira's loop follows Aria's ({loops.Bodies[miraLoop].Writes - writes} write, {loops.Apart(ariaAt, miraLoop) * 1000f:F3} ms apart), the status line \"{view.ToolNote}\", press {view.PressNumber} after {number}",
            loops.Bodies[miraLoop].Writes == writes + 1 && loops.Apart(ariaAt, miraLoop) < 1e-3f && view.ToolNote == "Animations synced." && view.PressNumber > number);
        Compose("together-3-menu-lined-up-synced", menuSize + new Vector2(48, 48), 1f, null, new Placed(menu, new Vector2(24, 24), Look: Palette.Intimate));

        // The chevron in the menu hides the nudges on the card as well; the card's shows them in both again.
        OnMenu(m => m.FoldAt);
        row = Row();
        var hiddenOnCard = !row.NudgesShown && row.Status == "Animations synced." && tools.LineUpWith("Mira Sol") is { On: true };
        OnCard(r => r.FoldAt);
        TogetherCheck("the menu's chevron hides the nudges on the card too, and the card's shows them in the menu again", hiddenOnCard && MenuNudgesShown());

        // Dim from the press of Climax until the climax is over, in the menu and on the card alike.
        intimate.View.Climax?.Invoke();
        Frames(2);
        row = Row();
        view = intimate.View.Tools;
        writes = loops.Bodies[miraLoop].Writes;
        OnMenu(m => m.SyncAt);
        OnCard(r => r.SyncAt);
        Frames(2);
        TogetherCheck($"climax: Sync and Line up dim in the menu (\"{view.SyncTip}\", \"{view.LineUp.WhyNot}\", reach \"{view.LineUp.Reach()}\") and on the card; clicks do nothing ({loops.Bodies[miraLoop].Writes - writes} writes)",
            !view.MaySync && !view.LineUp.May && view.SyncTip == "Not during the climax." && view.LineUp.WhyNot == "Not during the climax." && view.LineUp.On && view.LineUp.Reach() == "Only your screen"
            && !row.SyncPressable && !row.LineUpPressable && loops.Bodies[miraLoop].Writes == writes);
        Compose("together-4-menu-climax", menuSize + new Vector2(48, 48), 1f, null, new Placed(menu, new Vector2(24, 24), Look: Palette.Intimate));

        var over = false;
        for (var k = 0; k < 900 && !over; k++)
        {
            Frames(1);
            over = intimate.State.Times(now).Phase == IntimatePhase.After;
        }

        Frames(2);
        view = tools.ViewOf(tools.Who());
        TogetherCheck("after the climax: both can be pressed again", over && view.MaySync && view.LineUp.May);

        // Intimate mode ends, adult content goes off: the line-up stays on, and Sync on the card still works.
        game.Config.IntimateMode = false;
        game.Config.AdultContent = false;
        var ended = false;
        for (var k = 0; k < 600 && !ended; k++)
        {
            Frames(1);
            ended = !intimate.State.Active;
        }

        Frames(30);
        writes = loops.Bodies[miraLoop].Writes;
        OnCard(r => r.SyncAt);
        Frames(1);
        row = Row();
        view = tools.ViewOf(tools.Who());
        var shown = new[] { row.Status, view.SyncTip, view.LineUp.ButtonTip(), view.LineUp.Reach(), view.ToolNote };
        TogetherCheck($"intimate mode ends and adult content goes off: still lined up, Sync on the card still moves Mira ({loops.Bodies[miraLoop].Writes - writes} write) and the row says so (\"{row.Status}\"), nothing shown is adult",
            ended && tools.LineUpWith("Mira Sol") is { On: true } && row.Status == "Animations synced." && loops.Bodies[miraLoop].Writes == writes + 1
            && shown.All(text => !AdultWords.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase))));
        Shoot("together-5-card-after-the-mode", main, cardSize);

        // Lina, a companion, lined up by name and then standing in for an emote: placed by its own object, and its
        // loop follows the user's each time it starts, with nobody pressing.
        var linaSaid = Chat("lineup Lina");
        game.Companions.Pretend = new Dictionary<string, CompanionView> { ["Lina"] = new(true, false, true, CompanionMode.Following, true, string.Empty, StandingIn: true) };
        Frames(30);
        loops.Anew(linaLoop);
        Frames(2);
        var first = loops.Apart(ariaAt, linaLoop);
        loops.Anew(linaLoop);
        Frames(2);
        var asks = (System.Collections.IDictionary)typeof(CompanionService).GetField("lineUpAsks", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(game.Companions)!;
        var asked = asks.Contains("Lina") ? ((CompanionLineUp Ask, long At))asks["Lina"]! : default;
        var starts = Count("animation sync: Lina stands in for you and starts its loop");
        TogetherCheck($"companion: \"{linaSaid}\"; asked onto Aria's spot (weight {asked.Ask.Weight:F2}), none of its bones written; standing in, its loop follows Aria's as it begins and at each new start ({first * 1000f:F3} and {loops.Apart(ariaAt, linaLoop) * 1000f:F3} ms), {starts} lines and writes; Mira still lined up",
            linaSaid == "[Entwine] Lined up with Lina." && asked.Ask.Weight == 1f && lina.Character.PoseIsUntouched(out _) && first < 1e-3f && loops.Apart(ariaAt, linaLoop) < 1e-3f
            && starts == 3 && loops.Bodies[linaLoop].Writes == starts && tools.LineUpWith("Mira Sol") is { On: true } && tools.LineUpWith("Lina") is { On: true });

        TogetherCheck($"the user's own: her loop was never written ({loops.Bodies[ariaAt].Writes}), her body never drawn anywhere else ({aria.Editor.DrawnAtCount})",
            loops.Bodies[ariaAt].Writes == 0 && aria.Editor.DrawnAtCount == 0);

        // Entwine switched off: everything lets go, and the line-ups ease out once nothing else on the bodies does.
        game.Companions.Pretend = null;
        game.Config.Enabled = false;
        Frames(3);
        var ending = tools.LineUpWith("Mira Sol") is { On: false } && tools.LineUpWith("Lina") is { On: false };
        Frames(240);
        var drawnThen = mira.Editor.DrawnAtCount;
        var off = Chat("lineup");
        Frames(10);
        TogetherCheck($"Entwine off: both line-ups end and ease out, then Mira is no longer drawn elsewhere ({mira.Editor.DrawnAtCount - drawnThen} times since), the sync lets go (one line), and a command says \"{off}\"",
            ending && tools.LineUpWith("Mira Sol") is { On: false, Showing: false } && tools.LineUpWith("Lina") is { On: false, Showing: false } && off == "[Entwine] Entwine is off."
            && mira.Editor.DrawnAtCount == drawnThen && Count("animation sync: no longer kept together with Mira Sol (Entwine is off)") == 1);
        game.Config.Enabled = true;
    }
}
