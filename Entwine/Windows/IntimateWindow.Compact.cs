using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace Entwine.Windows;

/// <summary> The compact menu: one slim strip with Slower, the pace, Faster, Climax, the button back to the full menu, the cross that ends the round, and Cum and Push out. </summary>
internal sealed partial class IntimateWindow
{
    /// <summary> What the button to the strip says, and the one back to the full menu. </summary>
    internal const string CompactTip = "Compact menu: one slim strip with the pace and Climax.", FullTip = "Full menu: Into, Sync and Adjust.", FullTipSolo = "Full menu.";

    /// <summary> What Push out says when hovered. </summary>
    private const string PushOutTip = "Push out: lets out what fills you. Pairs see it too.";

    /// <summary> Where the middle of the button between the full menu and the strip was drawn last, in whole pixels so switching there and back ends where it began. </summary>
    internal Vector2 FormAt;

    /// <summary> For the offline preview's checks: the strip was drawn in the last frame. </summary>
    internal bool CompactShown { get; private set; }

    /// <summary> For the offline preview's checks: the strip's pace, its Climax (or Again, or its countdown), and the whole strip, as drawn last. </summary>
    internal (Vector2 Min, Vector2 Max) StripPace, StripClimax, Strip;

    /// <summary> For the offline preview's checks: as drawn last, the dot and name of the pace, the words in the Climax pill, and what the window shows. </summary>
    internal (Vector2 Min, Vector2 Max) StripPaceText, StripLabel, StripClip;

    /// <summary> For the offline preview's checks: the strip's signs as drawn last, the first <see cref="StripIconCount"/> of them. </summary>
    internal readonly (Vector2 Min, Vector2 Max)[] StripIcons = new (Vector2 Min, Vector2 Max)[8];

    internal int StripIconCount;

    /// <summary> The room the dot before the pace's name takes, before scaling. </summary>
    internal const float PaceDotRoom = 11f;

    /// <summary> How long Cum and Push out ignore clicks after they show up or move, in seconds: a click meant for what was there lets nothing out. </summary>
    internal const double Settle = 0.4;

    private float cumWas = float.MinValue, pushWas = float.MinValue;
    private double movedAt = double.MinValue;

    private string paceTip = string.Empty, paceTipFor = string.Empty;
    private (bool InStep, bool Solo, bool Here) paceTipOf;

    /// <summary> How long Cum and Push out ignore clicks where another button of the menu was before it moved, in seconds. </summary>
    internal const double Guarded = 1.5;

    // Switching between the two forms: where the pressed button was, and where the window goes next frame.
    private Vector2? pressedAt, placeTo;
    private bool keptOnce, keptForm, placed, givenKept;
    private (Vector2? At, ImGuiCond When) given;
    private Vector2 keptAt, keptSize;

    // The menu had nobody in it but the user, and how far under its top the middle of the round button was.
    private bool keptSolo;
    private float keptMiddle;
    private int edgeFrames;

    // Cum and Push out go before Slower while the strip is against the screen's right edge, so the rest stays put as they come and go.
    private bool cumLeft;
    private float leftRoom, groupWas, shiftBy;

    // Where the strip's other buttons were before they last moved, and when: Cum and Push out take no click there for a while.
    private (Vector2 Min, Vector2 Max) core, guard;
    private double guardAt = double.MinValue;

    // When the strip took the full menu's place: Cum and Push out take no click at all for a while after, wherever they land.
    private double switchedAt = double.MinValue;

    private void SetCompact(bool on)
    {
        pressedAt = FormAt;
        (EndArmed, endArmedAt) = (false, double.MinValue);
        view.Compact = on;
        view.SetCompact?.Invoke(on);
    }

    /// <summary> At the end of each frame: after a switch the new form's button goes under the one pressed, and after a switch or a change of size the window is kept inside the game's screen. The move is made at the start of the next frame. </summary>
    private void KeepOnScreen(bool compact)
    {
        var at = ImGui.GetWindowPos();
        var size = ImGui.GetWindowSize();
        view.Record?.MenuLies?.Invoke(at, at + size);
        if (keptOnce && compact != keptForm)
        {
            // Still the old form's size this frame: line the buttons up now, fit it to the screen once it has its new size.
            if (pressedAt is { } pressed)
                placeTo = new Vector2(MathF.Round(at.X + pressed.X - FormAt.X), MathF.Round(at.Y + pressed.Y - FormAt.Y));
            (pressedAt, edgeFrames) = (null, 3);
        }
        else if (keptOnce && !compact && keptSolo != view.Solo)
        {
            // Somebody came in or went: the rows above the buttons come or go, and the window moves by as much, so the buttons stay under the mouse.
            (placeTo, edgeFrames) = (new Vector2(at.X, MathF.Round(at.Y + keptMiddle - (MiddleAt.Y - at.Y))), 3);
        }
        else if (shiftBy != 0f)
        {
            // Cum and Push out came or went before Slower: the window moves by as much, so the rest stays where it was.
            // The screen's edge is seen to once the window has its new size.
            (placeTo, shiftBy, edgeFrames) = (new Vector2(MathF.Round(at.X - shiftBy), at.Y), 0f, 0);
        }
        else
        {
            if (size != keptSize)
                edgeFrames = 3;
            if (edgeFrames > 0)
            {
                edgeFrames--;
                var inside = Inside(at, size);
                if (inside != at)
                    placeTo = inside;
            }
        }

        (keptOnce, keptForm, keptAt, keptSize) = (true, compact, at, size);
        (keptSolo, keptMiddle) = (view.Solo, MiddleAt.Y - at.Y);
    }

    /// <summary> Where a window at <paramref name="at"/> goes to be all inside the game's screen; one wholly elsewhere, on another monitor, stays. </summary>
    private static Vector2 Inside(Vector2 at, Vector2 size)
    {
        var viewport = ImGui.GetMainViewport();
        var low = viewport.WorkPos;
        var high = viewport.WorkPos + viewport.WorkSize;
        if (at.X >= high.X || at.Y >= high.Y || at.X + size.X <= low.X || at.Y + size.Y <= low.Y)
            return at;
        return Vector2.Max(low, Vector2.Min(at, high - size));
    }

    /// <summary> The strip: the pace buttons round its name, Climax beside them, the full menu's button, the cross that ends the round (and the lock while the character stays in place), then Cum and Push out while they can be used, or before Slower against the right edge. Nothing that comes and goes moves the rest. </summary>
    private void DrawCompact()
    {
        SoundsAt = StayAt = SyncAt = LineUpAt = FoldAt = CumAt = PushOutAt = EndAt = PauseAt = Vector2.Zero;
        RoleShown = ToolsWhyShown = string.Empty;
        SocketAt[0] = SocketAt[1] = Vector2.Zero;
        NudgesShown = false;
        StripIconCount = 0;

        var list = ImGui.GetWindowDrawList();
        StripClip = (list.GetClipRectMin(), list.GetClipRectMax());
        var line = ImGui.GetTextLineHeight();
        var min = ImGui.GetCursorScreenPos();
        var height = MathF.Round(MathF.Max(30f * S, line + 13f * S));
        var round = new Vector2(height);
        var middle = min.Y + height * 0.5f;
        var stage = view.Stage;
        var cum = view.Cum;
        var count = (cum.Shows ? 1 : 0) + (cum.MayPushOut ? 1 : 0);
        var group = count == 0 ? 0f : MathF.Round(6f * S + count * height + (count - 1) * 4f * S);
        var now = ImGui.GetTime();
        var room = Arrange(group, now, out var changing);
        var x = min.X + room;

        SlowerAt = new Vector2(x, min.Y) + round * 0.5f;
        var slower = StripButton("strip-slower", FontAwesomeIcon.Minus, new Vector2(x, min.Y), round, view.MaySlower, false);
        if (view.MaySlower && slower.Hovered)
            Ui.Tooltip(SlowerTip);
        if (slower.Clicked)
            view.Slower?.Invoke();
        x += height + 4f * S;

        // The pace: a dot, green while the other's screen follows, then its name, and the steps under them.
        var dot = 3f * S;
        var dotRoom = PaceDotRoom * S;
        var paceWidth = MathF.Round(MathF.Max(MathF.Max(ImGui.CalcTextSize(Deform.IntimatePace.Rising).X, ImGui.CalcTextSize(Deform.IntimatePace.Labels[0]).X) + dotRoom, 60f * S) + 8f * S);
        var name = Ui.Fit(PaceName, paceWidth - dotRoom);
        var nameWidth = ImGui.CalcTextSize(name).X;
        var block = line + 9f * S;
        var top = MathF.Round(middle - block * 0.5f);
        var left = MathF.Round(x + (paceWidth - dotRoom - nameWidth) * 0.5f);
        list.AddCircleFilled(new Vector2(left + dot, top + line * 0.5f + 1f * S), dot, Theme.U32(view.InStep ? Theme.Good : Theme.Faint), 12);
        list.AddText(new Vector2(left + dotRoom, top), Theme.U32(Theme.Text), name);
        StripPaceText = (new Vector2(left, top), new Vector2(left + dotRoom + nameWidth, top + line));
        DrawSteps(list, new Vector2(x, top + line + 4f * S), paceWidth, 5f * S, 2f * S, 1);
        StripPace = (new Vector2(x, min.Y), new Vector2(x + paceWidth, min.Y + height));
        ImGui.SetCursorScreenPos(new Vector2(x, min.Y));
        ImGui.Dummy(new Vector2(paceWidth, height));
        var said = Status();
        if (ImGui.IsItemHovered())
            Ui.Tooltip(PaceTip(said));
        x += paceWidth + 4f * S;

        FasterAt = new Vector2(x, min.Y) + round * 0.5f;
        var faster = StripButton("strip-faster", FontAwesomeIcon.Plus, new Vector2(x, min.Y), round, view.MayFaster, false);
        if (view.MayFaster && faster.Hovered)
            Ui.Tooltip(FasterTip);
        if (faster.Clicked)
            view.Faster?.Invoke();
        x += height + 8f * S;

        var pill = new Vector2(MathF.Round(MathF.Max(96f * S, ImGui.CalcTextSize(Deform.IntimatePace.Together).X + 48f * S)), height);
        DrawStripClimax(list, new Vector2(x, min.Y), pill);
        x += pill.X + 6f * S;

        var frame = ImGui.GetFrameHeight();
        var buttonTop = min.Y + MathF.Round((height - frame) * 0.5f);
        ImGui.SetCursorScreenPos(new Vector2(x, buttonTop));
        FormAt = new Vector2(MathF.Floor(x + frame * 0.5f), MathF.Floor(buttonTop + frame * 0.5f));
        if (Ui.IconButton("strip-full", FontAwesomeIcon.ExpandAlt, view.Solo ? FullTipSolo : FullTip))
            SetCompact(false);
        DrawnIcon(ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        x += frame + 2f * S;

        // The cross, as on the full menu: the first click asks, a second one a moment later ends the round for both.
        ImGui.SetCursorScreenPos(new Vector2(x, buttonTop));
        DrawEnd("strip-end");
        DrawnIcon(EndRect.Min, EndRect.Max);
        x += frame;

        if (view.Stay)
        {
            x += 2f * S;
            ImGui.SetCursorScreenPos(new Vector2(x, buttonTop));
            StayAt = new Vector2(x, buttonTop) + new Vector2(frame * 0.5f);
            if (Ui.IconButton("strip-stay", FontAwesomeIcon.Lock, StayWords, Theme.Pink))
            {
                view.Stay = false;
                view.SetStay?.Invoke(false);
                view.KeepStay?.Invoke(false);
            }

            DrawnIcon(ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            x += frame;
        }

        // As the lock: only while it is on, for the way back.
        ShotAt = Vector2.Zero;
        if (view.Shot)
        {
            x += 2f * S;
            ImGui.SetCursorScreenPos(new Vector2(x, buttonTop));
            DrawShot("strip-shot");
            DrawnIcon(ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            x += frame;
        }

        var end = x;
        var coreNow = (new Vector2(min.X + room, min.Y), new Vector2(end, min.Y + height));
        if (coreNow != core)
        {
            if (core.Max.X > core.Min.X)
                (guard, guardAt) = (core, now);
            core = coreNow;
        }

        // Cum and Push out: after the rest, or before Slower against the right edge, Cum nearest the rest either way.
        // In the frame they come or go they are not drawn: the window moves first. Right after they show up or move they take no click.
        float cumX = float.MinValue, pushX = float.MinValue;
        if (!changing && cumLeft)
        {
            var right = min.X + room - 6f * S;
            if (cum.Shows)
                (cumX, right) = (right - height, right - height - 4f * S);
            if (cum.MayPushOut)
                pushX = right - height;
        }
        else if (!changing)
        {
            var after = end + 6f * S;
            if (cum.Shows)
                (cumX, after) = (after, after + height + 4f * S);
            if (cum.MayPushOut)
                pushX = after;
        }

        if (cumX != cumWas || pushX != pushWas)
            (cumWas, pushWas, movedAt) = (cumX, pushX, now);

        if (cumX != float.MinValue)
        {
            CumAt = new Vector2(cumX, min.Y) + round * 0.5f;
            var press = StripButton("strip-cum", FontAwesomeIcon.Tint, new Vector2(cumX, min.Y), round, cum.MayCum, cum.Coming);
            if (press.Hovered)
                Ui.Tooltip(cum.Coming ? "Coming now." : cum.WhyNot.Length > 0 ? cum.WhyNot : CumView.Tip);
            if (press.Clicked && Calm(new Vector2(cumX, min.Y), round, now))
                cum.Cum?.Invoke();
        }

        if (pushX != float.MinValue)
        {
            PushOutAt = new Vector2(pushX, min.Y) + round * 0.5f;
            var press = StripButton("strip-push-out", FontAwesomeIcon.AngleDoubleDown, new Vector2(pushX, min.Y), round, true, false);
            if (press.Hovered)
                Ui.Tooltip(PushOutTip);
            if (press.Clicked && Calm(new Vector2(pushX, min.Y), round, now))
                cum.PushOut?.Invoke();
        }

        var first = MathF.Min(min.X + room, MathF.Min(cumX == float.MinValue ? float.MaxValue : cumX, pushX == float.MinValue ? float.MaxValue : pushX));
        var last = MathF.Max(end, MathF.Max(cumX, pushX) + height);
        Strip = (new Vector2(first, min.Y), new Vector2(last, min.Y + height));
        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(MathF.Ceiling(end - min.X - room + group), height));
    }

    /// <summary> The room to leave before Slower. Cum and Push out go there when the strip would run off the right of the screen.
    /// When they come or go, "changing" is set and the window moves, so the other buttons stay in place. </summary>
    private float Arrange(float group, double now, out bool changing)
    {
        changing = false;
        if (!keptOnce || !keptForm)
        {
            // Just switched from the full menu: Cum and Push out take no click where it was for a while.
            if (keptOnce)
                (guard, guardAt, switchedAt) = ((keptAt, keptAt + keptSize), now, now);
            (cumLeft, leftRoom, groupWas, shiftBy, core) = (false, 0f, group, 0f, default);
            return 0f;
        }

        if (group == groupWas)
            return leftRoom;

        var viewport = ImGui.GetMainViewport();
        var high = viewport.WorkPos.X + viewport.WorkSize.X;
        var at = ImGui.GetWindowPos().X;
        var left = group > 0f && (cumLeft || at < high && at + ImGui.GetWindowSize().X + group - groupWas > high + 0.5f);
        var was = leftRoom;
        (changing, cumLeft, leftRoom, groupWas) = (true, left, left ? group : 0f, group);
        shiftBy = leftRoom - was;
        return was;
    }

    /// <summary> Whether Cum or Push out at <paramref name="at"/> takes a click: not right after it showed up or moved, and not for a while where another button was before it moved. </summary>
    private bool Calm(Vector2 at, Vector2 size, double now)
    {
        if (now - movedAt < Settle || now - switchedAt < Guarded)
            return false;
        var max = at + size;
        var overlaps = at.X < guard.Max.X && max.X > guard.Min.X && at.Y < guard.Max.Y && max.Y > guard.Min.Y;
        return !(overlaps && now - guardAt < Guarded);
    }

    /// <summary> The pace's tooltip: the line of status, then whether the pace is the same on both screens; made again only when either changes. </summary>
    private string PaceTip(string said)
    {
        var of = (view.InStep, view.Solo, view.OnlyHere);
        if (!ReferenceEquals(said, paceTipFor) || of != paceTipOf || paceTip.Length == 0)
        {
            (paceTipFor, paceTipOf) = (said, of);
            var shared = PaceWords;
            paceTip = said.Length > 0 ? $"{said}\n{shared}." : $"{shared}.";
        }

        return paceTip;
    }

    /// <summary> Notes where a sign of the strip was drawn, for the offline preview's checks. </summary>
    private void DrawnIcon(Vector2 min, Vector2 max)
    {
        if (StripIconCount < StripIcons.Length)
            StripIcons[StripIconCount++] = (min, max);
    }

    /// <summary> A round button of the strip with only a sign on it; lit has the accent's outline. </summary>
    private BarState StripButton(string id, FontAwesomeIcon icon, Vector2 min, Vector2 size, bool may, bool lit)
    {
        var list = ImGui.GetWindowDrawList();
        ImGui.SetCursorScreenPos(min);
        var state = Bar(id, size, may);
        DrawBar(list, min, size, size.Y * 0.5f, state, lit, may);
        var ink = lit ? Theme.Pink : may && (state.Hovered || state.Held) ? Theme.Text : Theme.Muted;
        var centre = min + size * 0.5f;
        var drawn = Ui.IconAt(list, icon, centre, Theme.U32(ink, may ? 1f : 0.45f));
        DrawnIcon(centre - drawn * 0.5f, centre + drawn * 0.5f);
        return state;
    }

    /// <summary> The strip's Climax: a pill in the accent; during the build-up the seconds left as it runs out, during the climax filled and beating, afterwards Again. </summary>
    private void DrawStripClimax(ImDrawListPtr list, Vector2 min, Vector2 size)
    {
        MiddleAt = min + size * 0.5f;
        StripClimax = (min, min + size);
        GuideMarks.Rect("menu-climax", min, min + size);
        ImGui.SetCursorScreenPos(min);
        switch (view.Stage)
        {
            case IntimateStage.BuildUp:
                StripCountdown(list, min, size);
                break;
            case IntimateStage.Climax:
                StripTogether(list, min, size);
                break;
            case IntimateStage.After:
                if (StripPill("strip-again", min, size, FontAwesomeIcon.Redo, "Again", Theme.Blue, AgainTip, view.MayAgain, Ready(view.AgainIn, view.StageLength)))
                    view.Again?.Invoke();
                break;
            case IntimateStage.Going when view.Lingers:
                if (StripPill("strip-start", min, size, FontAwesomeIcon.Play, "Start", Theme.Pink, StartTip, view.MayStart, 0f))
                    view.Start?.Invoke();
                break;
            default:
                if (StripPill("strip-climax", min, size, FontAwesomeIcon.Heart, "Climax", Theme.Pink, ClimaxTip, view.MayClimax, Ready(view.ClimaxIn, Deform.Climax.RestAfterAgain), view.Solo ? view.Ring : -1f))
                    view.Climax?.Invoke();
                break;
        }
    }

    /// <summary> The pill as a button: an outline in a colour with a soft glow, a sign and a word; while it waits, it fills from the left as it gets ready, and in a round alone with the ring. </summary>
    private bool StripPill(string id, Vector2 min, Vector2 size, FontAwesomeIcon icon, string label, Vector4 colour, string tooltip, bool enabled, float ready, float ring = -1f)
    {
        var clicked = ImGui.InvisibleButton(id, size) && enabled;
        var hovered = enabled && ImGui.IsItemHovered();
        var held = enabled && ImGui.IsItemActive();
        var list = ImGui.GetWindowDrawList();
        var max = min + size;
        var rounding = size.Y * 0.5f;

        var breath = 0.5f + 0.5f * MathF.Sin((float)(ImGui.GetTime() * Math.PI * 0.5));
        if (enabled)
            Ui.Glow(list, min, max, rounding, colour, hovered ? 1.1f : 0.45f + 0.3f * breath, 3);

        var fill = held ? Vector4.Lerp(Theme.Raised, colour, 0.35f) : hovered ? Theme.RaisedHover : Theme.Raised;
        list.AddRectFilled(min, max, Theme.U32(fill, enabled ? 1f : 0.6f), rounding);
        if (!enabled && ready > 0.01f && ready < 1f)
            PartPill(list, min, max, rounding, ready, Theme.U32(colour, 0.3f));
        else if (enabled && ring > 0.01f)
            PartPill(list, min, max, rounding, MathF.Min(ring, 1f), Theme.U32(colour, 0.3f + (ring >= 1f ? 0.15f * breath : 0f)));
        list.AddRect(min + new Vector2(S), max - new Vector2(S), Theme.U32(colour, enabled ? 1f : 0.4f), rounding - S, ImDrawFlags.None, 2f * S);

        PillLabel(list, min, size, icon, label, Theme.U32(colour, enabled ? 1f : 0.4f), Theme.U32(Theme.Text, enabled ? 1f : 0.45f));
        if (hovered)
            Ui.Tooltip(tooltip);
        else if (!enabled && ImGui.IsItemHovered())
            Ui.Tooltip("Ready in a moment.");
        return clicked;
    }

    /// <summary> The build-up in the strip: the pill drains from the right as the seconds go, with the seconds left in it. </summary>
    private void StripCountdown(ImDrawListPtr list, Vector2 min, Vector2 size)
    {
        ImGui.Dummy(size);
        var max = min + size;
        var rounding = size.Y * 0.5f;
        var length = float.IsFinite(view.StageLength) ? MathF.Max(0.1f, view.StageLength) : 0.1f;
        var left = Math.Clamp(1f - StageTime / length, 0f, 1f);
        var beat = Beat(2.2f);

        Ui.Glow(list, min, max, rounding, Theme.Pink, 0.5f + 0.4f * beat, 3);
        list.AddRectFilled(min, max, Theme.U32(Theme.Raised), rounding);
        if (left > 0.002f)
            PartPill(list, min, max, rounding, left, Theme.U32(Theme.Pink, 0.35f + 0.15f * beat));
        list.AddRect(min + new Vector2(S), max - new Vector2(S), Theme.U32(Theme.Pink), rounding - S, ImDrawFlags.None, 2f * S);

        var count = (int)Math.Clamp(MathF.Ceiling(length - StageTime), 0f, Seconds.Length - 1);
        var number = Seconds[count];
        var unit = count == 1 ? "second" : "seconds";
        var numberWidth = ImGui.CalcTextSize(number).X;
        var gap = 4f * S;
        var x = MathF.Round(min.X + (size.X - numberWidth - gap - ImGui.CalcTextSize(unit).X) * 0.5f);
        var y = MathF.Round(min.Y + (size.Y - ImGui.GetTextLineHeight()) * 0.5f);
        var unitWidth = ImGui.CalcTextSize(unit).X;
        list.AddText(new Vector2(x, y), Theme.U32(Theme.Text), number);
        list.AddText(new Vector2(x + numberWidth + gap, y), Theme.U32(Theme.Text, 0.8f), unit);
        StripLabel = (new Vector2(x, y), new Vector2(x + numberWidth + gap + unitWidth, y + ImGui.GetTextLineHeight()));
    }

    /// <summary> The climax in the strip: the pill filled in the accent, beating. </summary>
    private void StripTogether(ImDrawListPtr list, Vector2 min, Vector2 size)
    {
        ImGui.Dummy(size);
        var max = min + size;
        var rounding = size.Y * 0.5f;
        var beat = Beat(ClimaxBeat);

        Ui.Glow(list, min, max, rounding, Vector4.Lerp(Theme.Pink, Theme.Blue, beat), 0.8f + 0.4f * beat, 3);
        list.AddRectFilled(min, max, Theme.U32(Theme.PinkDeep), rounding);
        var inset = new Vector2(2f * S);
        list.AddRectFilled(min + inset, max - inset, Theme.U32(Vector4.Lerp(Theme.Pink, Theme.PinkBright, 0.2f + 0.5f * beat)), rounding - 2f * S);

        var ink = Theme.U32(Theme.Window with { W = 1f });
        PillLabel(list, min, size, FontAwesomeIcon.Heart, view.Solo ? Deform.IntimatePace.Coming : Deform.IntimatePace.Together, ink, ink);
    }

    /// <summary> The part of a pill from its left end to <paramref name="part"/> of its length, in a colour. </summary>
    private static void PartPill(ImDrawListPtr list, Vector2 min, Vector2 max, float rounding, float part, uint colour)
    {
        list.PushClipRect(min, new Vector2(min.X + (max.X - min.X) * part, max.Y), true);
        list.AddRectFilled(min, max, colour, rounding);
        list.PopClipRect();
    }

    /// <summary> A sign and a word, side by side in the middle of a pill. </summary>
    private void PillLabel(ImDrawListPtr list, Vector2 min, Vector2 size, FontAwesomeIcon icon, string label, uint iconColour, uint textColour)
    {
        var textSize = ImGui.CalcTextSize(label);
        var iconWidth = 14f * S;
        var gap = 6f * S;
        var x = MathF.Round(min.X + (size.X - iconWidth - gap - textSize.X) * 0.5f);
        var middle = min.Y + size.Y * 0.5f;
        var iconCentre = new Vector2(x + iconWidth * 0.5f, middle);
        var iconSize = Ui.IconAt(list, icon, iconCentre, iconColour);
        var textAt = new Vector2(x + iconWidth + gap, MathF.Round(middle - textSize.Y * 0.5f));
        list.AddText(textAt, textColour, label);
        StripLabel = (Vector2.Min(iconCentre - iconSize * 0.5f, textAt), Vector2.Max(iconCentre + iconSize * 0.5f, textAt + textSize));
    }
}
