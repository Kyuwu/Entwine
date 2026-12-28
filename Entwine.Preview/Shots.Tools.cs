using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Entwine.Deform;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> Sync and Line up as people see them: the intimate menu's bottom row and the Overview cards' Sync and Line up row, in every state they have. And the checks: every button reaches what it does once, and a held nudge goes again. </summary>
internal static partial class Shots
{
    private static int toolsPassed, toolsFailed;

    private static void ToolsCheck(string name, bool ok)
    {
        if (ok)
        {
            toolsPassed++;
            return;
        }

        toolsFailed++;
        Console.WriteLine($"FAIL  sync and line up: {name}");
    }

    /// <summary> Returns how many of the checks failed. </summary>
    private static int Tools()
    {
        (toolsPassed, toolsFailed) = (0, 0);
        ToolsMenuShots();
        ToolsMenuClicks();
        ToolsMenuCum();
        ToolsMenuStatus();
        ToolsMenuSizes();
        ToolsCardShots();
        ToolsCardChecks();
        ToolsInAnimation();
        Console.WriteLine($"sync and line up, the menu and the Overview cards: {toolsPassed} passed, {toolsFailed} failed");
        return toolsFailed;
    }

    private const string SyncReady = ToolsView.SyncWords + "\nTheir screen does the same.";

    /// <summary> Both can be pressed, with a pair whose Entwine knows both. </summary>
    private static void Ready(ToolsView tools, string partner = "Mira Sol", bool companion = false)
    {
        tools.Partner = partner;
        tools.Companion = companion;
        tools.Here = true;
        tools.MaySync = true;
        tools.SyncTip = companion ? ToolsView.SyncWords + "\nOnly on your screen." : SyncReady;
        var line = tools.LineUp;
        (line.May, line.Both, line.Alone, line.Partner, line.WhyNot) = (true, !companion, companion, ToolsView.FirstName(partner), string.Empty);
        (line.Partner, line.Place, line.Mover) = (ToolsView.FirstName(partner), (_, _) => { }, _ => { });
    }

    /// <summary> On a lap, face to face: 22 cm ahead, 12 cm up, turned round. </summary>
    private static readonly LineUpOffset Lap = new(0.22f, 0f, 0.12f, 180f);

    /// <summary> Lined up, nudged a little: 3 cm ahead, 2 cm left, level, 14 degrees left. </summary>
    private static readonly LineUpOffset Nudged = new(0.03f, -0.02f, 0f, 14f);

    /// <summary> The menu at a moment of the real flow, with the bottom row as <paramref name="tools"/> fills it. </summary>
    private static IntimateView ToolsMoment(Action<ToolsView> tools, Action<IntimateRun>? then = null, string partner = "Mira Sol", bool paired = true, bool gives = true, PickSockets? sockets = null)
    {
        var run = new IntimateRun { PartnerName = partner, Paired = paired, Gives = gives, Sockets = sockets ?? BothInReach }.Begin();
        then?.Invoke(run);
        lock (run.Gate)
            run.Fill();
        Ready(run.View.Tools, partner, !paired);
        tools(run.View.Tools);
        return run.View;
    }

    private static void ToolsMenuShots()
    {
        var entered = BothInReach with { In = SocketPick.Vagina };
        var shots = new (string File, string Caption, IntimateView View)[]
        {
            ("intimate-menu-tools-1-receiver", "1  The one entered", ToolsMoment(_ => { }, gives: false, sockets: entered)),
            ("intimate-menu-tools-2-giver", "2  The giver", ToolsMoment(_ => { })),
            ("intimate-menu-tools-3-synced", "3  Synced here", ToolsMoment(t => (t.SyncLit, t.ToolNote, t.ToolNoteFresh, t.PressNumber) = (true, "Animations synced.", true, 1))),
            ("intimate-menu-tools-4-partner-synced", "4  Synced on Mira's screen", ToolsMoment(t => (t.SyncLit, t.ToolNote, t.ToolNoteFresh, t.PressNumber) = (true, "Mira synced the animations.", true, 1))),
            ("intimate-menu-tools-5-sync-dim-no-loop", "5  Sync dim: no loop", ToolsMoment(t => (t.MaySync, t.SyncTip) = (false, "They need a looping emote or pose."))),
            ("intimate-menu-tools-6-adjust-open", "6  Adjust, just turned on", ToolsMoment(t => (t.LineUp.On, t.LineUp.Offset, t.LineUp.Real, t.NudgesOpen, t.ToolNote, t.ToolNoteFresh) = (true, Lap, Lap, true, "Adjust is on.", true))),
            ("intimate-menu-tools-7-adjust-folded", "7  Adjust, rows hidden", ToolsMoment(t => (t.LineUp.On, t.LineUp.Offset, t.NudgesOpen) = (true, Nudged, false))),
            ("intimate-menu-tools-8-companion-your-screen-only", "8  Companion, lined up", ToolsMoment(t => (t.LineUp.On, t.LineUp.Companion, t.LineUp.Real, t.NudgesOpen) = (true, true, Lap, true), partner: "Lina Faye", paired: false)),
            ("intimate-menu-tools-9-let-go", "9  Let go by itself", ToolsMoment(t => (t.LineUp.Ended, t.LastMove, t.ToolNote, t.ToolNoteFresh) = ("you moved", IntimateMove.LetGo, ToolsView.NoteFor(IntimateMove.LetGo, IntimateBy.Nobody, "Mira Sol", "you moved"), false))),
            ("intimate-menu-tools-10-climax-dim", "10  During the climax", ToolsMoment(t =>
            {
                (t.MaySync, t.SyncTip) = (false, "Not during the climax.");
                (t.LineUp.May, t.LineUp.WhyNot, t.LineUp.On, t.LineUp.Offset, t.NudgesOpen) = (false, "Not during the climax.", true, Nudged, true);
            }, run => run.Press(IntimateButton.Faster).To(IntimatePhase.Climax).Wait(1f))),
            ("intimate-menu-tools-11-long-name", "11  A long name", ToolsMoment(t => (t.LineUp.On, t.LineUp.Offset, t.NudgesOpen) = (true, new LineUpOffset(-1.5f, 1.5f, -0.5f, 180f), true), partner: "Maximiliana Starweaver-Longfellow")),
        };

        var menuAt = new Vector2(24, 24);
        var size = new Vector2(376, 600);
        foreach (var (file, _, view) in shots)
            Compose(file, size, 1f, null, new Placed(new IntimateWindow(view, () => true) { WindowName = $"Entwine intimate###{file}" }, menuAt, Look: Palette.Intimate));

        var dim = shots[4];
        var measured = new IntimateWindow(dim.View, () => true) { WindowName = "Entwine intimate###tools-dim-tip" };
        DrawOnce(measured, menuAt, size, 1f);
        hoverNext = measured.SyncAt;
        Compose(dim.File, size, 1f, null, new Placed(measured, menuAt, Look: Palette.Intimate));

        var notKnown = ToolsMoment(t =>
        {
            (t.LineUp.On, t.LineUp.Offset, t.NudgesOpen, t.LineUp.Both, t.LineUp.Alone) = (true, Nudged, true, false, false);
            t.SyncTip = ToolsView.SyncWords + "\n" + ToolsView.ReachMaybe;
        });
        var notKnownMenu = new IntimateWindow(notKnown, () => true) { WindowName = "Entwine intimate###tools-not-known" };
        DrawOnce(notKnownMenu, menuAt, new Vector2(376, 620), 1f);
        hoverNext = notKnownMenu.LineUpAt;
        Compose("intimate-menu-tools-13-not-known-yet", new Vector2(376, 620), 1f, null, new Placed(notKnownMenu, menuAt, Look: Palette.Intimate));
        ToolsCheck($"menu: with a pair whose screen has said nothing yet, the nudges say nothing of which screens (\"{notKnown.LineUp.Reach()}\") and the tooltips end with \"{ToolsView.ReachMaybe}\"",
            notKnown.LineUp.Maybe && notKnown.LineUp.Reach().Length == 0 && notKnown.LineUp.ButtonTip().EndsWith("\n" + ToolsView.ReachMaybe, StringComparison.Ordinal)
            && notKnown.SyncTip.EndsWith("\n" + ToolsView.ReachMaybe, StringComparison.Ordinal));

        var neither = ToolsMoment(t =>
        {
            (t.MaySync, t.SyncTip) = (false, "You need a looping emote or pose.");
            (t.LineUp.May, t.LineUp.WhyNot) = (false, "Both of you need to be drawn.");
        });
        var neitherMenu = new IntimateWindow(neither, () => true) { WindowName = "Entwine intimate###tools-neither" };
        var withBoth = new IntimateWindow(ToolsMoment(_ => { }), () => true) { WindowName = "Entwine intimate###tools-with-both" };
        var neitherSize = DrawOnce(neitherMenu, menuAt, size, 1f);
        var bothSize = DrawOnce(withBoth, menuAt, size, 1f);
        Compose("intimate-menu-tools-14-neither-works", size, 1f, null, new Placed(neitherMenu, menuAt, Look: Palette.Intimate));
        ToolsCheck($"menu: neither Sync nor Line up works: no buttons, one grey line (\"{neitherMenu.ToolsWhyShown}\"), and the menu is as high as with them ({neitherSize.Y:F0}, {bothSize.Y:F0})",
            neitherMenu.SyncAt == Vector2.Zero && neitherMenu.LineUpAt == Vector2.Zero && neitherMenu.ToolsWhyShown == IntimateWindow.NoLoopWords && MathF.Abs(neitherSize.Y - bothSize.Y) < 0.5f
            && withBoth.ToolsWhyShown.Length == 0 && withBoth.SyncAt != Vector2.Zero);

        var climaxOff = ToolsMoment(t =>
        {
            (t.MaySync, t.SyncTip) = (false, "Not during the climax.");
            (t.LineUp.May, t.LineUp.WhyNot) = (false, "Not during the climax.");
        }, run => run.Press(IntimateButton.Faster).To(IntimatePhase.Climax).Wait(1f));
        var climaxMenu = new IntimateWindow(climaxOff, () => true) { WindowName = "Entwine intimate###tools-climax-off" };
        DrawOnce(climaxMenu, menuAt, size, 1f);
        Compose("intimate-menu-tools-15-climax-hidden", size, 1f, null, new Placed(climaxMenu, menuAt, Look: Palette.Intimate));
        ToolsCheck($"menu: during the climax with Line up off, the grey line says when they are back (\"{climaxMenu.ToolsWhyShown}\"); with Line up on the row stays (shot 10)",
            climaxMenu.ToolsWhyShown == "Sync and Adjust are back after the climax." && climaxMenu.SyncAt == Vector2.Zero);

        var large = ToolsMoment(t => (t.LineUp.On, t.LineUp.Offset, t.NudgesOpen) = (true, Nudged, true));
        Compose("intimate-menu-tools-12-large", size * 1.5f, 1.5f, null, new Placed(new IntimateWindow(large, () => true) { WindowName = "Entwine intimate###tools-large" }, menuAt * 1.5f, Look: Palette.Intimate));

        var cell = new Vector2(360, 600);
        var sheet = new Placed[shots.Length];
        for (var i = 0; i < shots.Length; i++)
            sheet[i] = new Placed(new IntimateWindow(shots[i].View, () => true) { WindowName = $"Entwine intimate###tools-sheet-{i}" }, new Vector2(20 + (i % 4) * cell.X, 44 + (i / 4) * cell.Y), Look: Palette.Intimate);
        Compose("intimate-menu-tools-all", new Vector2(20 + cell.X * 4, 24 + cell.Y * ((shots.Length + 3) / 4)), 1f, list =>
        {
            for (var i = 0; i < shots.Length; i++)
                list.AddText(new Vector2(22 + (i % 4) * cell.X, 20 + (i / 4) * cell.Y), 0xFFFFFFFF, shots[i].Caption);
        }, sheet);
    }

    /// <summary> Draws a window a few frames on a screen of its own, so it knows where it put things. </summary>
    private static Vector2 DrawOnce(Window window, Vector2 at, Vector2 screenSize, float scale, Vector2? size = null)
    {
        using var rig = new ToolsRig(window, screenSize, at, size, scale, Palette.Intimate);
        rig.Frames(6);
        return rig.Size;
    }

    /// <summary> One window on a screen with a mouse, drawn frame by frame in a look. </summary>
    private sealed class ToolsRig : IDisposable
    {
        public readonly Screen Screen;
        private readonly Window window;
        private readonly Vector2 at;
        private readonly Vector2? size;
        private readonly Palette look;
        private readonly Action? before;

        /// <summary> How large the window was in the last frame. </summary>
        public Vector2 Size;

        public ToolsRig(Window window, Vector2 screenSize, Vector2 at, Vector2? size, float scale, Palette look, Action? before = null)
        {
            Screen = new Screen((int)screenSize.X, (int)screenSize.Y, fonts, scale);
            var screen = Screen;
            Theme.PushIconFont = () =>
            {
                ImGui.PushFont(screen.IconFont);
                return FontPop.Instance;
            };
            (this.window, this.at, this.size, this.look, this.before) = (window, at, size, look, before);
            Theme.Snap(look);
        }

        public void Frames(int count)
        {
            for (var frame = 0; frame < count; frame++)
            {
                Screen.Frame(() =>
                {
                    before?.Invoke();
                    Theme.Snap(look);
                    window.PreDraw();
                    ImGui.SetNextWindowPos(at);
                    if (size is { } fixedSize)
                        ImGui.SetNextWindowSize(fixedSize);
                    ImGui.Begin(window.WindowName, window.Flags | ImGuiWindowFlags.NoCollapse);
                    window.Draw();
                    Size = ImGui.GetWindowSize();
                    ImGui.End();
                    window.PostDraw();
                });
            }
        }

        /// <summary> A click: down for two frames, up, and the mouse away. </summary>
        public void Click(Vector2 where, bool shift = false, bool ctrl = false)
        {
            if (ctrl)
                ImGui.GetIO().AddKeyEvent(ImGuiKey.ModCtrl, true);
            if (shift)
                ImGui.GetIO().AddKeyEvent(ImGuiKey.ModShift, true);
            Screen.Press(where);
            Frames(2);
            Screen.Release();
            Frames(3);
            if (shift)
                ImGui.GetIO().AddKeyEvent(ImGuiKey.ModShift, false);
            if (ctrl)
                ImGui.GetIO().AddKeyEvent(ImGuiKey.ModCtrl, false);
            Screen.MoveMouse(new Vector2(-10_000f, -10_000f));
            Frames(1);
        }

        public void Dispose() => Theme.Snap(Palette.Entwine);
    }

    /// <summary> What the buttons of a view called, as letters and numbers in order: "S" Sync, "T" Adjust, "L" Line up, "R" Reset, "N" a nudge. </summary>
    private sealed class ToolsCalls
    {
        public readonly List<string> Said = new();
        public readonly List<(LineUpAxis Axis, int Way, LineUpStep Step)> Nudges = new();
        public readonly List<LineUpWho> Movers = new();

        /// <summary> Wires a view's buttons to write here, and to change the view as the plugin would. </summary>
        public void Wire(ToolsView tools)
        {
            tools.Sync = () => Said.Add("S");
            tools.LineUp.Toggle = () =>
            {
                Said.Add("T");
                tools.LineUp.On = !tools.LineUp.On;
            };
            tools.LineUp.Nudge = (axis, way, step) =>
            {
                Said.Add("N");
                Nudges.Add((axis, way, step));
                tools.LineUp.Offset = tools.LineUp.Offset.Nudged(axis, way, step);
            };
            tools.LineUp.LineUp = () =>
            {
                Said.Add("L");
                tools.LineUp.Offset = LineUpOffset.Zero;
            };
            tools.LineUp.Reset = () =>
            {
                Said.Add("R");
                tools.LineUp.Offset = tools.LineUp.Real;
            };
            tools.LineUp.Place = (offset, done) =>
            {
                Said.Add(done ? "P" : "p");
                tools.LineUp.Offset = offset.Clamped().Quantized();
            };
            tools.LineUp.Mover = who =>
            {
                Movers.Add(who);
                tools.LineUp.Who = who;
            };
        }

        public string Take()
        {
            var said = string.Concat(Said);
            Said.Clear();
            return said;
        }
    }

    /// <summary> The eight nudges in the order they are drawn: the row, then its left button and its right one. </summary>
    private static readonly (LineUpAxis Axis, int Way)[] NudgeOrder =
    [
        (LineUpAxis.Forward, -1), (LineUpAxis.Forward, 1), (LineUpAxis.Right, -1), (LineUpAxis.Right, 1),
        (LineUpAxis.Up, -1), (LineUpAxis.Up, 1), (LineUpAxis.Turn, 1), (LineUpAxis.Turn, -1),
    ];

    /// <summary> A row's value dragged, set to zero with a right-click, and typed after a double-click. </summary>
    private static void ValueClicks(ToolsRig rig, Vector2[] valueAt, ToolsView tools, ToolsCalls calls, string where)
    {
        tools.LineUp.Offset = LineUpOffset.Zero;
        rig.Frames(2);
        var at = valueAt[0];
        rig.Screen.Press(at);
        rig.Frames(2);
        rig.Screen.MoveMouse(at + new Vector2(60f, 0f));
        rig.Frames(2);
        rig.Screen.MoveMouse(at + new Vector2(120f, 0f));
        rig.Frames(2);
        rig.Screen.Release();
        rig.Frames(2);
        rig.Screen.MoveMouse(new Vector2(-10_000f, -10_000f));
        rig.Frames(1);
        var dragged = calls.Take();
        ToolsCheck($"{where}: dragging the forward value 120 pixels to the right puts them {tools.LineUp.Offset.Forward * 100f:F1} cm ahead, placed as it goes and once more as it is let go (\"{dragged}\")",
            MathF.Abs(tools.LineUp.Offset.Forward - 0.12f) < 0.0015f && dragged.EndsWith('P') && dragged.Count(c => c == 'P') == 1 && dragged.Contains('p') && tools.LineUp.Offset.Turn == 0f);

        var turnAt = valueAt[3];
        ImGui.GetIO().AddMousePosEvent(turnAt.X, turnAt.Y);
        rig.Frames(1);
        ImGui.GetIO().AddMouseButtonEvent(1, true);
        rig.Frames(2);
        ImGui.GetIO().AddMouseButtonEvent(1, false);
        rig.Frames(2);
        tools.LineUp.Offset = tools.LineUp.Offset with { Turn = 30f };
        rig.Frames(1);
        ImGui.GetIO().AddMouseButtonEvent(1, true);
        rig.Frames(2);
        ImGui.GetIO().AddMouseButtonEvent(1, false);
        rig.Frames(2);
        rig.Screen.MoveMouse(new Vector2(-10_000f, -10_000f));
        rig.Frames(1);
        var zeroed = calls.Take();
        ToolsCheck($"{where}: a right-click on the turn sets it straight, and leaves the rest ({LineUpMath.Describe(tools.LineUp.Offset)}, \"{zeroed}\")",
            tools.LineUp.Offset.Turn == 0f && MathF.Abs(tools.LineUp.Offset.Forward - 0.12f) < 0.0015f && zeroed.EndsWith('P'));

        var upAt = valueAt[2];
        rig.Screen.Press(upAt);
        rig.Frames(1);
        rig.Screen.Release();
        rig.Frames(1);
        rig.Screen.Press(upAt);
        rig.Frames(1);
        rig.Screen.Release();
        rig.Frames(3);
        foreach (var c in "-12.5")
            ImGui.GetIO().AddInputCharacter(c);
        rig.Frames(2);
        ImGui.GetIO().AddKeyEvent(ImGuiKey.Enter, true);
        rig.Frames(1);
        ImGui.GetIO().AddKeyEvent(ImGuiKey.Enter, false);
        rig.Frames(2);
        rig.Screen.MoveMouse(new Vector2(-10_000f, -10_000f));
        rig.Frames(1);
        var typed = calls.Take();
        ToolsCheck($"{where}: a double-click on the height takes a typed number: -12.5 puts them {tools.LineUp.Offset.Up * 100f:F1} cm down (\"{typed}\")",
            MathF.Abs(tools.LineUp.Offset.Up + 0.125f) < 0.0005f && typed == "P" && MathF.Abs(tools.LineUp.Offset.Forward - 0.12f) < 0.0015f);
        tools.LineUp.Offset = LineUpOffset.Zero;
    }

    private static void ToolsMenuClicks()
    {
        var view = ToolsMoment(_ => { });
        var tools = view.Tools;
        var calls = new ToolsCalls();
        calls.Wire(tools);
        var menu = new IntimateWindow(view, () => true) { WindowName = "Entwine intimate###tools-clicks" };
        using var rig = new ToolsRig(menu, new Vector2(400, 640), new Vector2(24, 24), null, 1f, Palette.Intimate);
        rig.Frames(6);

        rig.Click(menu.SyncAt);
        ToolsCheck($"menu: Sync reaches what it does once (\"{string.Concat(calls.Said)}\")", calls.Take() == "S");
        rig.Click(menu.LineUpAt);
        rig.Frames(1);
        ToolsCheck($"menu: Adjust reaches what it does once, and the nudges show (\"{string.Concat(calls.Said)}\")", calls.Take() == "T" && tools.LineUp.On && menu.NudgesShown);

        rig.Click(menu.FoldAt);
        ToolsCheck("menu: the chevron hides the nudges, and calls nothing", !tools.NudgesOpen && !menu.NudgesShown && calls.Take().Length == 0 && tools.LineUp.On);
        rig.Click(menu.FoldAt);
        ToolsCheck("menu: ...and shows them again", tools.NudgesOpen && menu.NudgesShown && calls.Take().Length == 0);

        for (var i = 0; i < 8; i++)
            rig.Click(menu.NudgeAt[i]);
        ToolsCheck($"menu: each of the eight nudges reaches what it does once, the right way ({string.Join(", ", calls.Nudges.Select(n => $"{n.Axis} {n.Way}"))})",
            calls.Take() == "NNNNNNNN" && calls.Nudges.Select(n => (n.Axis, n.Way)).SequenceEqual(NudgeOrder) && calls.Nudges.All(n => n.Step == LineUpStep.Small));
        calls.Nudges.Clear();

        rig.Click(menu.NudgeAt[1], shift: true);
        ToolsCheck($"menu: with Shift a nudge is a big step ({tools.LineUp.Offset})", calls.Take() == "N" && calls.Nudges is [{ Step: LineUpStep.Big }] && MathF.Abs(tools.LineUp.Offset.Forward - 0.10f) < 0.0005f);
        calls.Nudges.Clear();

        rig.Click(menu.NudgeAt[1], ctrl: true);
        ToolsCheck($"menu: with Ctrl a nudge is a fine step ({tools.LineUp.Offset})", calls.Take() == "N" && calls.Nudges is [{ Step: LineUpStep.Fine }] && MathF.Abs(tools.LineUp.Offset.Forward - 0.101f) < 0.0002f);
        calls.Nudges.Clear();

        tools.LineUp.Real = Lap;
        rig.Click(menu.ResetAt);
        ToolsCheck($"menu: Reset reaches what it does once, back to where they really are ({tools.LineUp.Offset})", calls.Take() == "R" && tools.LineUp.Offset == Lap);
        rig.Click(menu.ResetAt);
        ToolsCheck("menu: Reset where they really are already is dim and does nothing", calls.Take().Length == 0);
        rig.Click(menu.Rows.HalfTurnAt);
        var turned = tools.LineUp.Offset;
        rig.Click(menu.Rows.HalfTurnAt);
        ToolsCheck($"menu: the half turn turns them round, and round again ({turned.Turn:F1}, {tools.LineUp.Offset.Turn:F1})", calls.Take() == "PP" && turned == Lap with { Turn = 0f } && tools.LineUp.Offset == Lap);
        rig.Click(menu.Rows.ExactAt);
        ToolsCheck("menu: Line up reaches what it does once", calls.Take() == "L" && tools.LineUp.Exact);
        rig.Click(menu.Rows.ExactAt);
        ToolsCheck($"menu: Line up pressed again takes them back to where they were ({tools.LineUp.Offset})", calls.Take() == "P" && tools.LineUp.Offset == Lap);
        (tools.LineUp.Real, tools.LineUp.Offset) = (LineUpOffset.Zero, LineUpOffset.Zero);
        rig.Frames(2);
        rig.Click(menu.Rows.ExactAt);
        ToolsCheck("menu: Line up where they really stand on one spot, with nothing to go back to, is dim and does nothing", calls.Take().Length == 0);

        rig.Screen.Press(menu.NudgeAt[1]);
        rig.Frames(21);
        var early = calls.Said.Count;
        rig.Frames(6);
        var first = calls.Said.Count;
        rig.Frames(120);
        var held = calls.Said.Count;
        rig.Screen.Release();
        rig.Frames(30);
        var after = calls.Said.Count;
        rig.Screen.MoveMouse(new Vector2(-10_000f, -10_000f));
        rig.Frames(1);
        ToolsCheck($"menu: a held nudge goes once, again after 0.4 s, then 8 times a second, 25 a second after 1.6 s, and stops when let go ({early} at 0.35 s, {first} at 0.45 s, {held} at 2.45 s, {after} after)",
            early == 1 && first == 2 && held is >= 28 and <= 34 && after == held);
        calls.Take();
        calls.Nudges.Clear();
        ValueClicks(rig, menu.ValueAt, tools, calls, "menu");

        tools.LineUp.Offset = new LineUpOffset(LineUpMath.MostAway, 0f, 0f, 0f);
        rig.Frames(1);
        rig.Click(menu.NudgeAt[1]);
        rig.Click(menu.NudgeAt[0]);
        ToolsCheck($"menu: at the edge the nudge further is dim and does nothing; back works ({string.Join(", ", calls.Nudges.Select(n => $"{n.Axis} {n.Way}"))})",
            calls.Take() == "N" && calls.Nudges is [(LineUpAxis.Forward, -1, LineUpStep.Small)]);
        calls.Nudges.Clear();

        (tools.MaySync, tools.LineUp.May) = (false, false);
        rig.Frames(1);
        rig.Click(menu.SyncAt);
        rig.Click(menu.LineUpAt);
        for (var i = 0; i < 8; i++)
            rig.Click(menu.NudgeAt[i]);
        rig.Click(menu.ResetAt);
        rig.Click(menu.Rows.ExactAt);
        rig.Click(menu.Rows.HalfTurnAt);
        ToolsCheck("menu: dim, Sync, Adjust, the nudges, the half turn, Line up and Reset do nothing", calls.Take().Length == 0 && tools.LineUp.On);
        rig.Click(menu.FoldAt);
        ToolsCheck("menu: dim, the chevron still hides the nudges", !tools.NudgesOpen && calls.Take().Length == 0);
    }

    private static void ToolsMenuStatus()
    {
        var run = new IntimateRun { Sockets = BothInReach }.Begin();
        var view = run.View;
        Ready(view.Tools);
        var menu = new IntimateWindow(view, () => true) { WindowName = "Entwine intimate###tools-status" };
        using var rig = new ToolsRig(menu, new Vector2(400, 640), new Vector2(24, 24), null, 1f, Palette.Intimate, () =>
        {
            lock (run.Gate)
                run.Fill();
        });
        rig.Frames(6);

        string Shown(Action set)
        {
            set();
            rig.Frames(2);
            return menu.StatusShown;
        }

        var tools = view.Tools;
        void Clear() => (tools.ToolNote, tools.ToolNoteFresh, view.Note) = (string.Empty, false, string.Empty);

        run.Press(IntimateButton.Faster);
        var both = Shown(() => (tools.ToolNote, tools.ToolNoteFresh, tools.PressNumber) = ("Animations synced.", true, 1));
        ToolsCheck($"status: a press of Sync comes before a pace press (\"{both}\")", both == "Animations synced.");

        run.Sockets = run.Sockets with { AnusInReach = false };
        run.Wait(0.1f);
        run.PickSocket(SocketPick.Anus);
        var socket = Shown(() => { });
        ToolsCheck($"status: a socket press of a moment ago comes before a press of Sync (\"{socket}\")", socket == "Anus is out of reach. Try another emote, or Adjust.");

        run.Sockets = BothInReach;
        run.Wait(5f);
        rig.Frames(300);
        run.Press(IntimateButton.Slower);
        var pace = Shown(() => (tools.ToolNote, tools.ToolNoteFresh) = ("Let go: you moved.", false));
        ToolsCheck($"status: a pace press comes before why the line-up let go (\"{pace}\")", pace == "You slowed down.");

        rig.Frames(300);
        var letGo = Shown(() => view.Note = Entwine.Intimate.IntimateBridge.NoLoopNote);
        ToolsCheck($"status: why the line-up let go comes before a note (\"{letGo}\")", letGo == "Let go: you moved.");

        Clear();
        var note = Shown(() => view.Note = Entwine.Intimate.IntimateBridge.NoLoopNote);
        ToolsCheck($"status: then the note (\"{note}\")", note == Entwine.Intimate.IntimateBridge.NoLoopNote);

        Clear();
        Shown(() => (tools.ToolNote, tools.ToolNoteFresh, tools.PressNumber) = ("Mira lined you up.", true, 2));
        var gone = Shown(() => (tools.ToolNote, tools.ToolNoteFresh) = (string.Empty, false));
        var again = Shown(() => (tools.ToolNote, tools.ToolNoteFresh, tools.PressNumber) = ("Mira lined you up.", true, 3));
        ToolsCheck($"status: a press shows, goes, and a second one shows again (\"{gone}\", \"{again}\")", gone != again && again == "Mira lined you up.");

        run.To(IntimatePhase.Climax).Wait(1f);
        var climax = Shown(() => (tools.ToolNote, tools.ToolNoteFresh) = ("Animations synced.", true));
        ToolsCheck($"status: during the climax its own words (\"{climax}\")", climax is "Both of you, now." or "Now.");
    }

    private static void ToolsMenuSizes()
    {
        Vector2 SizeOf(IntimateView view, float scale = 1f)
        {
            var menu = new IntimateWindow(view, () => true) { WindowName = $"Entwine intimate###tools-size-{Guid.NewGuid():N}" };
            return DrawOnce(menu, new Vector2(24, 24) * scale, new Vector2(600, 900) * scale, scale);
        }

        var entered = BothInReach with { In = SocketPick.Vagina };
        var receiver = SizeOf(ToolsMoment(_ => { }, gives: false, sockets: entered));
        var giver = SizeOf(ToolsMoment(_ => { }));
        var open = SizeOf(ToolsMoment(t => (t.LineUp.On, t.LineUp.Offset, t.NudgesOpen) = (true, Nudged, true)));
        var longName = SizeOf(ToolsMoment(t => (t.LineUp.On, t.LineUp.Offset, t.NudgesOpen) = (true, new LineUpOffset(-1.5f, 1.5f, -0.5f, 180f), true), partner: "Maximiliana Starweaver-Longfellow"));
        var large = SizeOf(ToolsMoment(t => (t.LineUp.On, t.LineUp.Offset, t.NudgesOpen) = (true, new LineUpOffset(-1.5f, 1.5f, -0.5f, 180f), true), partner: "Maximiliana Starweaver-Longfellow"), 1.5f);
        var plain = SizeOf(ToolsMoment(_ => { }, sockets: new PickSockets()));

        string Say(Vector2 size) => FormattableString.Invariant($"{size.X:0} by {size.Y:0}");
        // The role line under the header ("Giver: you · Receiver: Mira") costs one line: each height is that much more than before it.
        ToolsCheck($"menu: the one entered (the row of sockets, as the giver has it), nudges closed: {Say(receiver)}, within 340 by 410", receiver.X <= 340f && receiver.Y <= 410f && MathF.Abs(receiver.Y - giver.Y) < 0.5f);
        ToolsCheck($"menu: the giver, nudges closed: {Say(giver)}, within 340 by 410", giver.X <= 340f && giver.Y <= 410f);
        ToolsCheck($"menu: the giver, nudges open: {Say(open)}, within 340 by 560", open.X <= 340f && open.Y <= 560f);
        ToolsCheck($"menu: no row of sockets: {Say(plain)}, within 340 by 370", plain.X <= 340f && plain.Y <= 370f);

        ToolsCheck($"menu: a long name and the largest nudges fit: {Say(longName)}, as wide as ever", longName.X <= 300f + 28f + 0.5f && longName.Y <= 560f);
        ToolsCheck($"menu: at 150 % it fits as well: {Say(large)}, within {(300f + 28f) * 1.5f:0} wide and {560f * 1.5f:0} high", large.X <= (300f + 28f) * 1.5f + 0.5f && large.Y <= 560f * 1.5f);
    }

    private const string LongPartner = "Maximiliana Starweaver-Longfellow";

    /// <summary> The Overview tab with Juno's card drawing <paramref name="fill"/>'s view in its Sync and Line up row. </summary>
    private static (FakeGame Game, MainWindow Window, ToolsView Tools) InStepScene(Action<ToolsView> fill)
    {
        var game = TouchScene();
        var main = new MainWindow(game.Plugin);
        main.Show(MainWindow.Tab.Overview);
        var tools = new ToolsView();
        fill(tools);
        return (game, main, tools);
    }

    private static void ToolsCardShots()
    {
        var states = new (string Name, Action<ToolsView> Fill, float Height)[]
        {
            ("someone", t => Ready(t, Juno), 560f),
            ("synced", t =>
            {
                Ready(t, Juno);
                t.SyncLit = true;
            }, 560f),
            ("lined-up-open", t =>
            {
                Ready(t, Juno);
                (t.LineUp.On, t.LineUp.Offset, t.NudgesOpen) = (true, Nudged, true);
            }, 760f),
            ("lined-up-folded", t =>
            {
                Ready(t, Juno);
                (t.LineUp.On, t.LineUp.Offset, t.NudgesOpen) = (true, Nudged, false);
            }, 600f),
            ("companion", t =>
            {
                Ready(t, Juno, companion: true);
                (t.LineUp.On, t.LineUp.Companion, t.LineUp.Real, t.NudgesOpen) = (true, true, Lap, true);
            }, 760f),
            ("long-name", t =>
            {
                Ready(t, LongPartner);
                (t.LineUp.On, t.LineUp.Offset, t.NudgesOpen) = (true, new LineUpOffset(-1.5f, 1.5f, -0.5f, 180f), true);
            }, 760f),
            ("partner-synced", t =>
            {
                Ready(t, Juno);
                (t.SyncLit, t.ToolNote, t.ToolNoteFresh, t.PressNumber) = (true, ToolsView.NoteFor(IntimateMove.Synced, IntimateBy.Them, Juno), true, 1);
            }, 560f),
            ("partner-lined-up", t =>
            {
                Ready(t, Juno);
                (t.LineUp.On, t.NudgesOpen, t.ToolNote, t.LastMove, t.ToolNoteFresh, t.PressNumber) = (true, false, ToolsView.NoteFor(IntimateMove.LinedUp, IntimateBy.Them, Juno), IntimateMove.LinedUp, true, 1);
            }, 600f),
            ("let-go", t =>
            {
                Ready(t, Juno);
                (t.LineUp.Ended, t.LastMove, t.ToolNote, t.ToolNoteFresh) = ("you moved", IntimateMove.LetGo, ToolsView.NoteFor(IntimateMove.LetGo, IntimateBy.Nobody, Juno, "you moved"), false);
            }, 560f),
        };

        try
        {
            foreach (var (name, fill, height) in states)
            {
                var (_, main, tools) = InStepScene(fill);
                PartsEditor.ToolsFor = _ => tools;
                Shoot($"overview-tools-everyday-100-{name}", main, new Vector2(470, height));
                if (name is "lined-up-open" or "long-name" or "someone" or "partner-synced")
                    Shoot($"overview-tools-everyday-150-{name}", main, new Vector2(470, height) * 1.5f, 1.5f);
                if (name is "lined-up-open" or "synced")
                {
                    Theme.Snap(Palette.Intimate);
                    Shoot($"overview-tools-intimate-100-{name}", main, new Vector2(470, height));
                    Theme.Snap(Palette.Entwine);
                }
            }

            var (offGame, offMain, offTools) = InStepScene(t => Ready(t, Juno));
            offGame.Config.Enabled = false;
            PartsEditor.ToolsFor = _ => offTools;
            Shoot("overview-tools-everyday-100-entwine-off", offMain, new Vector2(470, 560));
            offGame.Config.Enabled = true;

            var others = TouchScene();
            var asked = new List<string?>();
            var theirs = new ToolsView();
            Ready(theirs, Juno);
            PartsEditor.ToolsFor = card =>
            {
                asked.Add(card);
                return theirs;
            };
            var overview = new MainWindow(others.Plugin);
            overview.Show(MainWindow.Tab.Overview);
            Shoot("overview-tools-everyday-100-asks", overview, new Vector2(470, 560));
            var settings = new SettingsWindow(others.Plugin);
            ToolsCheck($"card: each person card asks for the one it shows, never for the user ({string.Join(", ", asked.Distinct().Select(a => a ?? "own card"))})", asked.Count > 0 && asked.All(a => a == Juno));

            SetPage(settings, SettingsWindow.Page.About, Juno);
            Shoot("settings-about-in-chat", settings, new Vector2(800, 1500));
            var listed = SettingsWindow.CommandsSeen.Select(row => row.Command).ToList();
            string[] wanted = ["/entwine", "/entwine companion Name", "/entwine dismiss", "/entwine touch", "/entwine speed 70", "/entwine adjust", "/entwine adjust reset", "/entwine lineup"];
            string[] adult = ["/entwine role give", "/entwine cum", "/entwine cum push", "/entwine clean", "/entwine clean all", "/entwine toys stop"];
            ToolsCheck($"About lists the commands{(others.Config.AdultContent ? ", the adult ones too" : string.Empty)}, each once, and summon no more beside companion ({string.Join(", ", listed)})",
                wanted.All(listed.Contains) && (!others.Config.AdultContent || adult.All(listed.Contains)) && listed.Distinct().Count() == listed.Count && !listed.Any(c => c.Contains("summon", StringComparison.Ordinal)));
            var crowded = SettingsWindow.CommandsSeen.Where(row => row.WordsMin.Y < row.CommandMax.Y - 0.5f && row.WordsMin.X < row.CommandMax.X + 6f).Select(row => row.Command).ToList();
            ToolsCheck($"About: no command runs into its words ({string.Join(", ", crowded)})", crowded.Count == 0 && SettingsWindow.CommandsSeen.Count == listed.Count);
            var adultWas = others.Config.AdultContent;
            others.Config.AdultContent = true;
            Shoot("settings-about-in-chat-adult", settings, new Vector2(800, 1700));
            listed = SettingsWindow.CommandsSeen.Select(row => row.Command).ToList();
            ToolsCheck($"About with adult content: cum, push out, clean and toys stop are listed ({string.Join(", ", listed)})", adult.All(listed.Contains));
            crowded = SettingsWindow.CommandsSeen.Where(row => row.WordsMin.Y < row.CommandMax.Y - 0.5f && row.WordsMin.X < row.CommandMax.X + 6f).Select(row => row.Command).ToList();
            ToolsCheck($"About with adult content: no command runs into its words ({string.Join(", ", crowded)})", crowded.Count == 0);
            others.Config.AdultContent = adultWas;
        }
        finally
        {
            PartsEditor.ToolsFor = null;
        }
    }

    /// <summary> Draws a window a few frames and returns the large card of the Overview tab, which is about Juno, and its Sync and Adjust as the last frame drew them. </summary>
    private static (MainWindow.OverviewSeen.PersonSeen Card, PartsEditor.InStepRowSeen InStep) CardSeen(ToolsRig rig)
    {
        var overview = new MainWindow.OverviewSeen();
        var seen = new PartsEditor.InStepRowSeen();
        try
        {
            rig.Frames(3);
            MainWindow.OverviewSeenNow = overview;
            PartsEditor.InStepSeen = seen;
            rig.Frames(1);
        }
        finally
        {
            MainWindow.OverviewSeenNow = null;
            PartsEditor.InStepSeen = null;
        }

        return (overview.Now, seen);
    }

    /// <summary> What the card says besides Sync and Adjust, in a line, to compare. </summary>
    private static string OtherRows(MainWindow.OverviewSeen.PersonSeen card)
        => string.Join("; ", card.Buttons.Select(b => b.Label).Where(label => !InStepButtons.Contains(label)).Concat(card.On).Prepend(card.Line).Prepend(card.Name));

    private static readonly string[] InStepButtons = ["Sync", "Synced", "Adjust", "Done"];

    private static void ToolsCardChecks()
    {
        try
        {
            foreach (var scale in new[] { 1f, 1.5f })
            {
                var size = new Vector2(470, 1300) * scale;
                var (_, nobodyMain, nobodyTools) = InStepScene(t => (t.SyncTip, t.LineUp.WhyNot) = ("Nobody within 3 m.", "Nobody within 3 m."));
                PartsEditor.ToolsFor = _ => nobodyTools;
                string before;
                using (var rig = new ToolsRig(nobodyMain, size + new Vector2(40), new Vector2(20), size, scale, Palette.Entwine))
                {
                    var (card, nobody) = CardSeen(rig);
                    before = OtherRows(card);
                    ToolsCheck($"card at {scale * 100f:0} %: while neither loops and nothing was pressed, the card has no Sync or Line up, and no line for them ({before})",
                        card.Name == Juno && !nobody.Drawn && !card.Buttons.Exists(b => InStepButtons.Contains(b.Label)));
                }

                var (_, readyMain, readyTools) = InStepScene(t => Ready(t, Juno));
                PartsEditor.ToolsFor = _ => readyTools;
                using (var rig = new ToolsRig(readyMain, size + new Vector2(40), new Vector2(20), size, scale, Palette.Entwine))
                {
                    var (card, ready) = CardSeen(rig);
                    var right = 20f + size.X - 14f * scale;
                    ToolsCheck($"card at {scale * 100f:0} %: while one loops, Sync and Adjust are in the line of buttons, Sync first, both inside the card (Sync {ready.SyncX:F0}, Line up {ready.LineUpX:F0}, card ends {right:F0})",
                        ready is { Drawn: true, SyncPressable: true, LineUpPressable: true } && MathF.Abs(ready.LineUpAt.Y - ready.SyncAt.Y) < 1f && ready.SyncX > 20f + 8f * scale && ready.LineUpX > ready.SyncAt.X && ready.LineUpAt.X < right);
                    ToolsCheck($"card at {scale * 100f:0} %: the other rows are the same with the row there ({OtherRows(card)} | {before})", OtherRows(card) == before);
                }

                var (_, linedMain, linedTools) = InStepScene(t =>
                {
                    Ready(t, LongPartner);
                    (t.LineUp.On, t.LineUp.Offset, t.NudgesOpen) = (true, new LineUpOffset(-1.5f, 1.5f, -0.5f, 180f), true);
                });
                PartsEditor.ToolsFor = _ => linedTools;
                using (var rig = new ToolsRig(linedMain, size + new Vector2(40), new Vector2(20), size, scale, Palette.Entwine))
                {
                    var (card, lined) = CardSeen(rig);
                    ToolsCheck($"card at {scale * 100f:0} %: the rows above are the same whatever the Sync and Line up row shows ({OtherRows(card)} | {before})", OtherRows(card) == before);

                    var right = 20f + size.X - 14f * scale;
                    var inside = lined.NudgeAt.All(p => p.X > 20f && p.X < right) && lined.ResetAt.X < right && lined.WhoAt.All(p => p.X > 20f && p.X < right);
                    ToolsCheck($"card at {scale * 100f:0} %: a long name fits, cut short where it must (\"{lined.AdjustStatus}\"), and the nudges, who moves and Reset sit inside the card",
                        lined.NudgesShown && inside && lined.LineUpLit && lined.AdjustStatus == "Both screens" && lined.HalfTurnAt.X < lined.ExactAt.X && lined.ExactAt.X < lined.ResetAt.X && lined.WhoEnds < lined.BesideBegins);
                }
            }

            var (game, main, tools) = InStepScene(t => Ready(t, Juno));
            var calls = new ToolsCalls();
            calls.Wire(tools);
            PartsEditor.ToolsFor = _ => tools;
            var cardSize = new Vector2(470, 760);
            using (var rig = new ToolsRig(main, cardSize + new Vector2(40), new Vector2(20), cardSize, 1f, Palette.Entwine))
            {
                var (_, row) = CardSeen(rig);
                ToolsCheck($"card: while nothing was pressed nothing is said beside the buttons (\"{row.Status}\")", row is { Status: "", SyncPressable: true, LineUpPressable: true });

                var said = new List<string>();
                foreach (var (move, by, why) in new[] { (IntimateMove.Synced, IntimateBy.Them, ""), (IntimateMove.LinedUp, IntimateBy.Them, ""), (IntimateMove.Synced, IntimateBy.You, ""), (IntimateMove.Adjusts, IntimateBy.Them, ""), (IntimateMove.LetGo, IntimateBy.Nobody, "you moved") })
                {
                    (tools.ToolNote, tools.LastMove) = (ToolsView.NoteFor(move, by, Juno, why), move);
                    (_, row) = CardSeen(rig);
                    said.Add(move == IntimateMove.Synced ? row.Status : row.AdjustStatus);
                }

                (tools.ToolNote, tools.LastMove) = (string.Empty, IntimateMove.None);
                (_, row) = CardSeen(rig);
                ToolsCheck($"card: the row says what the menu says of a press or a let-go, then nothing again ({string.Join(" / ", said)} / {row.Status})",
                    said.SequenceEqual(["Juno synced the animations.", "Juno lined you up.", "Animations synced.", "Juno turned on Adjust.", "Let go: you moved."]) && row is { Status: "", AdjustStatus: "" });
                rig.Click(row.SyncAt);
                ToolsCheck("card: Sync reaches what it does once", calls.Take() == "S");
                rig.Click(row.LineUpAt);
                (_, row) = CardSeen(rig);
                ToolsCheck($"card: Adjust reaches what it does once; lit, with the nudges open under it (\"{row.AdjustStatus}\")", calls.Take() == "T" && row is { LineUpLit: true, NudgesShown: true, AdjustStatus: "Both screens" });

                for (var i = 0; i < 8; i++)
                    rig.Click(row.NudgeAt[i]);
                ToolsCheck($"card: each of the eight nudges reaches what it does once, the right way ({string.Join(", ", calls.Nudges.Select(n => $"{n.Axis} {n.Way}"))})",
                    calls.Take() == "NNNNNNNN" && calls.Nudges.Select(n => (n.Axis, n.Way)).SequenceEqual(NudgeOrder));
                calls.Nudges.Clear();

                tools.LineUp.Real = Lap;
                rig.Click(row.NudgeAt[1]);
                (_, row) = CardSeen(rig);
                rig.Click(row.ResetAt);
                ToolsCheck("card: Reset reaches what it does once", calls.Take() == "NR" && tools.LineUp.Offset == Lap);
                rig.Click(row.ResetAt);
                ToolsCheck("card: Reset where they really are already is gone", calls.Take().Length == 0 && CardSeen(rig).InStep.ResetAt == Vector2.Zero);
                rig.Click(row.HalfTurnAt);
                rig.Click(row.ExactAt);
                ToolsCheck("card: the half turn and Line up reach what they do once", calls.Take() == "PL" && tools.LineUp.Exact);
                tools.LineUp.Real = LineUpOffset.Zero;
                calls.Nudges.Clear();

                rig.Screen.Press(row.NudgeAt[3]);
                rig.Frames(21);
                var early = calls.Said.Count;
                rig.Frames(126);
                var held = calls.Said.Count;
                rig.Screen.Release();
                rig.Screen.MoveMouse(new Vector2(-10_000f, -10_000f));
                rig.Frames(3);
                ToolsCheck($"card: a held nudge goes again after 0.4 s, 8 times a second, faster after 1.6 s ({early} at 0.35 s, {held} at 2.45 s)", early == 1 && held is >= 28 and <= 34);
                calls.Take();
                calls.Nudges.Clear();

                // Who moves: each choice reaches it once, and the one that is picked already does nothing.
                (_, row) = CardSeen(rig);
                foreach (var at in row.WhoAt)
                    rig.Click(at);
                ToolsCheck($"card: a click on Both and on Me picks them, and on the one that moves already nothing ({string.Join(", ", calls.Movers)})", calls.Movers.SequenceEqual([LineUpWho.Both, LineUpWho.Me]) && calls.Take().Length == 0);
                tools.LineUp.Who = LineUpWho.Them;

                tools.LineUp.Offset = Nudged;
                (_, row) = CardSeen(rig);
                rig.Click(row.LineUpAt);
                (_, row) = CardSeen(rig);
                ToolsCheck($"card: Done shuts the arrows, for the menu as well; what was moved stays, and the row says it (\"{row.AdjustStatus}\")", !tools.NudgesOpen && !row.NudgesShown && tools.LineUp.On && calls.Take().Length == 0 && row.AdjustStatus == "Juno 3 cm ahead, 2 cm left, 14\u00B0 left");
                rig.Click(row.LineUpAt);
                (_, row) = CardSeen(rig);
                ToolsCheck("card: ...and Adjust shows them again", tools.NudgesOpen && row.NudgesShown && calls.Take().Length == 0);

                (tools.MaySync, tools.LineUp.May) = (false, false);
                (_, row) = CardSeen(rig);
                rig.Click(row.SyncAt);
                rig.Click(row.LineUpAt);
                for (var i = 0; i < 8; i++)
                    rig.Click(row.NudgeAt[i]);
                ToolsCheck("card: dim, Sync and the nudges do nothing, and Done only shuts the arrows", calls.Take().Length == 0 && tools.LineUp.On && !row.SyncPressable && !tools.NudgesOpen);

                (tools.MaySync, tools.LineUp.May) = (true, true);
                game.Config.Enabled = false;
                tools.ToolNote = "Juno lined you up.";
                (_, row) = CardSeen(rig);
                rig.Click(row.SyncAt);
                rig.Click(row.LineUpAt);
                ToolsCheck($"card: with Entwine off there are no buttons, and the card says that it is off",
                    calls.Take().Length == 0 && !row.Drawn && !row.SyncPressable && !row.LineUpPressable && CardSeen(rig).Card is { Line: "Entwine is off.", Buttons.Count: 0 });
                tools.ToolNote = string.Empty;
                game.Config.Enabled = true;
            }

            PartsEditor.ToolsFor = null;
            var (realGame, realMain, _) = InStepScene(_ => { });
            using (var rig = new ToolsRig(realMain, cardSize + new Vector2(40), new Vector2(20), cardSize, 1f, Palette.Entwine))
            {
                var (_, still) = CardSeen(rig);
                ToolsCheck($"card: through the plugin, with nobody looping, the row stays away (\"{still.Status}\")", !still.Drawn);
                realGame.Deformer.Find(Juno)!.Looping = true;
                var (_, real) = CardSeen(rig);
                ToolsCheck($"card: through the plugin the row comes once Juno loops (\"{real.Status}\")", real is { Drawn: true, Status: "" });
            }
        }
        finally
        {
            PartsEditor.ToolsFor = null;
        }
    }
}
