using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> The rows of Adjust, the same in the intimate menu and in the Overview cards' Sync and Adjust row. </summary>
internal sealed class LineUpNudges
{
    /// <summary> A held nudge goes again after this many seconds, then this often; held longer than <see cref="RepeatFastAfter"/>, this often. </summary>
    public const float RepeatAfter = 0.4f, RepeatEvery = 0.125f, RepeatFastAfter = 1.6f, RepeatFast = 0.04f;

    /// <summary> For the offline preview's checks: where the middle of each nudge button was drawn last, two a row (left, right), and of the half turn, Line up and Reset. </summary>
    public readonly Vector2[] NudgeAt = new Vector2[8];

    /// <inheritdoc/>
    public Vector2 HalfTurnAt, ExactAt, ResetAt;

    /// <summary> For the offline preview's checks: where the middle of each choice of who moves was drawn, where their bar ends and where the first button beside it begins, from left to right. </summary>
    public readonly Vector2[] WhoAt = new Vector2[3];
    public float WhoEnds, BesideBegins;

    private static float RowHeight => 26f * S;

    private int held = -1;
    private float heldFor, nextAt;

    /// <summary> The row being dragged or typed in, -1 for none; where the drag has the value; the number being typed. </summary>
    private int dragging = -1, typing = -1;
    private bool typingBegun, dragMoved;
    private LineUpWho moves;
    private float dragValue, dragMouseX, typed;

    /// <summary> For the offline preview's checks: where the middle of each row's value was drawn last. </summary>
    public readonly Vector2[] ValueAt = new Vector2[4];

    private static float S => Theme.Scale;

    /// <summary> Draws who moves and the rows at the cursor, <paramref name="width"/> wide, and leaves the cursor under them. </summary>
    /// <param name="wide"> Where there is more room, as on an Overview card: the rows two by two, and words on the buttons beside who moves. </param>
    public void Draw(LineUpView line, float width, bool wide = false)
    {
        var list = ImGui.GetWindowDrawList();
        var (rowHeight, button, apart) = (RowHeight, 22f * S, 14f * S);
        var step = LineUpView.StepFor(ImGui.GetIO().KeyCtrl, ImGui.GetIO().KeyShift);
        var origin = ImGui.GetCursorScreenPos();
        var anyHeld = false;

        // The arrows move somebody else all of a sudden, as the partner's screen can have it: what was held or dragged was about the one before, and ends there.
        if (moves != line.Who)
            (moves, held, dragging, typing) = (line.Who, -1, -1, -1);

        var top = DrawWho(line, origin, width, wide) + 5f * S;
        var names = 0f;
        foreach (var axis in LineUpView.Rows)
            names = MathF.Max(names, ImGui.CalcTextSize(LineUpView.Label(axis)).X);
        var two = wide && (width - apart) * 0.5f >= names + button * 2f + 90f * S;
        var each = two ? MathF.Floor((width - apart) * 0.5f) : width;
        var valueWidth = two ? MathF.Min(each - names - button * 2f - 6f * S, 112f * S) : 112f * S;

        for (var i = 0; i < LineUpView.Rows.Length; i++)
        {
            var axis = LineUpView.Rows[i];
            var row = origin + (two ? new Vector2(i / 2 * (each + apart), top + i % 2 * rowHeight) : new Vector2(0f, top + i * rowHeight));
            var middle = row.Y + rowHeight * 0.5f;
            var label = LineUpView.Label(axis);
            var labelSize = ImGui.CalcTextSize(label);
            list.AddText(new Vector2(row.X, MathF.Round(middle - labelSize.Y * 0.5f)), Theme.U32(Theme.Faint), label);

            var leftWay = axis == LineUpAxis.Turn ? 1 : -1;
            var value = line.RowValue(axis);
            var leftAt = new Vector2(row.X + each - button * 2f - valueWidth, middle - button * 0.5f);
            var rightAt = new Vector2(row.X + each - button, middle - button * 0.5f);
            for (var side = 0; side < 2; side++)
            {
                var way = side == 0 ? leftWay : -leftWay;
                var at = side == 0 ? leftAt : rightAt;
                var id = i * 2 + side;
                NudgeAt[id] = at + new Vector2(button * 0.5f);
                var limit = line.RowAtEdge(axis, way);
                var tip = !line.May ? line.ButtonTip() : limit ? line.InAnimation ? LineUpView.AsFar : "As far as the game can draw it." : LineUpView.NudgeTip(axis, way, line.Partner, line.Who);
                ImGui.SetCursorScreenPos(at);
                if (Button(id, side == 0 ? LeftIcon(axis) : RightIcon(axis), button, line.May && !limit, tip, ref anyHeld))
                    line.NudgeRow(axis, way, step);
            }

            if (axis == LineUpAxis.Turn && !wide)
            {
                var size = HalfTurnSize(button);
                HalfTurn(line, new Vector2(leftAt.X - 3f * S - size.X, leftAt.Y), size);
            }

            DrawValue(line, i, axis, value, new Vector2(leftAt.X + button + 3f * S, middle - button * 0.5f), new Vector2(valueWidth - 6f * S, button), step);
        }

        if (!anyHeld)
            held = -1;

        ImGui.SetCursorScreenPos(origin);
        ImGui.Dummy(new Vector2(width, top + rowHeight * (two ? 2 : LineUpView.Rows.Length)));
    }

    private static Vector2 HalfTurnSize(float height) => new(ImGui.CalcTextSize(Half).X + 12f * S, height);

    private const string Half = "180\u00B0";

    private void HalfTurn(LineUpView line, Vector2 at, Vector2 size)
    {
        HalfTurnAt = at + size * 0.5f;
        if (Chip("half-turn", null, Half, at, size, line.MayHalfTurn && line.Place != null, line.HalfTurnTip()))
            line.Place!(line.WithRow(LineUpAxis.Turn, line.RowValue(LineUpAxis.Turn) + 180f), true);
    }

    private const float SmallSign = 0.8f;

    private static readonly FontAwesomeIcon[] WhoIcons = [FontAwesomeIcon.User, FontAwesomeIcon.UserFriends, FontAwesomeIcon.User];

    /// <summary> The first row: who moves, as one bar like every choice of one in Entwine, and beside it what is done with whoever that is. Reset only shows while there is something to take back, and Line up where it
    /// does anything; the bar is as wide either way, so nothing moves under the mouse. Says how high the row is. </summary>
    private float DrawWho(LineUpView line, Vector2 origin, float width, bool wide)
    {
        const string resetLabel = "Reset", exactLabel = "Line up";
        var (button, gap) = (22f * S, (wide ? 4f : 6f) * S);
        var high = MathF.Round(ImGui.GetFrameHeight() + 4f * S);
        var round = new Vector2(high);
        var (reset, exact, half) = wide
            ? (new Vector2(ImGui.CalcTextSize(resetLabel).X + 35f * S, button), new Vector2(ImGui.CalcTextSize(exactLabel).X + 35f * S, button), HalfTurnSize(button))
            : (round, round, Vector2.Zero);
        var beside = reset.X + gap + (line.InAnimation ? 0f : exact.X + gap) + (wide ? half.X + gap : 0f);
        var bar = wide ? MathF.Min(width - beside - 4f * S, 262f * S) : width - beside;

        ImGui.SetCursorScreenPos(origin);
        var row = Ui.BeginChoice(3, bar);
        for (var i = 0; i < 3; i++)
        {
            var who = (LineUpWho)i;
            var may = line.MayMove(who);
            var room = row.Size.X - 28f * S;
            var name = who switch { LineUpWho.Me => "Me", LineUpWho.Both => "Both", _ => Ui.Fit(line.Partner.Length > 0 ? ToolsView.FirstName(line.Partner) : "Them", room) };
            ImGui.PushID(200 + i);
            var clicked = Ui.Choice(row, i, WhoIcons[i], name, (int)line.Who, who switch { LineUpWho.Me => Theme.Pink, LineUpWho.Both => Theme.Blend(0.5f), _ => Theme.Blue }, may, SmallSign);
            ImGui.PopID();
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                Ui.Tooltip(!line.May ? line.ButtonTip() : line.MoverTip(who));
            WhoAt[i] = Ui.ChoiceAt(row, i) + row.Size * 0.5f;
            if (clicked && may && line.Who != who)
                line.Mover!(who);
        }

        WhoEnds = origin.X + bar;
        var at = new Vector2(origin.X + width, origin.Y);
        Vector2 Next(Vector2 size)
        {
            at.X -= size.X;
            var min = new Vector2(at.X, origin.Y + (high - size.Y) * 0.5f);
            at.X -= gap;
            BesideBegins = min.X;
            return min;
        }

        (ExactAt, ResetAt) = (Vector2.Zero, Vector2.Zero);
        var resetMin = Next(reset);
        if (line.MayReset)
        {
            ResetAt = resetMin + reset * 0.5f;
            if (wide ? Chip("nudge-reset", FontAwesomeIcon.UndoAlt, resetLabel, resetMin, reset, true, line.ResetTip()) : Round("nudge-reset", FontAwesomeIcon.UndoAlt, resetMin, reset, true, line.ResetTip()))
                line.Reset?.Invoke();
        }

        if (!line.InAnimation)
        {
            var exactMin = Next(exact);
            if (line.LinesUp)
                LineUpButton(line, wide ? exactLabel : null, exactMin, exact);
        }

        if (wide)
            HalfTurn(line, Next(half), half);
        return high;
    }

    /// <summary> On and off: exactly on the other's spot, and back to where the one who moves was before that, or else to where both really are. </summary>
    private void LineUpButton(LineUpView line, string? label, Vector2 min, Vector2 size)
    {
        ExactAt = min + size * 0.5f;
        var undoes = before is { } was && was.With == line.Partner && was.Me == line.MoveMe && was.At != LineUpOffset.Zero ? was.At : (LineUpOffset?)null;
        var (can, tip, lit) = (line.May && (!line.Exact || undoes != null || !line.AtReal), line.LineUpTip(undoes != null), line.Exact && !line.AtReal);
        if (!(label != null ? Chip("line-up-exact", FontAwesomeIcon.Crosshairs, label, min, size, can, tip, lit) : Round("line-up-exact", FontAwesomeIcon.Crosshairs, min, size, can, tip, lit)))
            return;

        if (!line.Exact)
        {
            before = (line.Partner, line.MoveMe, line.Offset);
            line.LineUp?.Invoke();
            return;
        }

        before = null;
        if (undoes is { } back)
            line.Place?.Invoke(back, true);
        else
            line.Reset?.Invoke();
    }

    /// <summary> A round button with a sign alone, as high as the bar it stands beside. </summary>
    private static bool Round(string id, FontAwesomeIcon icon, Vector2 min, Vector2 size, bool can, string tooltip, bool lit = false)
    {
        var list = ImGui.GetWindowDrawList();
        ImGui.SetCursorScreenPos(min);
        ImGui.BeginDisabled(!can);
        var clicked = ImGui.InvisibleButton(id, size);
        ImGui.EndDisabled();
        var (hovered, down) = (can && ImGui.IsItemHovered(), can && ImGui.IsItemActive());
        var strength = can ? 1f : 0.45f;
        list.AddRectFilled(min, min + size, Theme.U32(down ? Theme.PinkDeep : hovered ? Theme.RaisedHover : Theme.Raised, strength), size.Y * 0.5f);
        if (lit)
            list.AddRect(min, min + size, Theme.U32(Theme.Pink, 0.85f * strength), size.Y * 0.5f, ImDrawFlags.None, 1.2f * S);
        Ui.IconAt(list, icon, min + size * 0.5f, Theme.U32(down ? Theme.OnAccent : lit ? Theme.Pink : hovered ? Theme.Text : Theme.Muted, strength), 0.9f);
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            Ui.Tooltip(tooltip);
        return clicked && can;
    }

    /// <summary> Where the one who moves was before Line up put them exactly on the other's spot: with whom, whether that was the user, and where. </summary>
    private (string With, bool Me, LineUpOffset At)? before;

    /// <summary> A small button with a word, and a sign before it or none; true when it was pressed. </summary>
    private static bool Chip(string id, FontAwesomeIcon? icon, string label, Vector2 min, Vector2 size, bool can, string tooltip, bool lit = false)
    {
        var list = ImGui.GetWindowDrawList();
        ImGui.SetCursorScreenPos(min);
        ImGui.BeginDisabled(!can);
        var clicked = ImGui.InvisibleButton(id, size);
        ImGui.EndDisabled();
        var hovered = can && ImGui.IsItemHovered();
        var down = can && ImGui.IsItemActive();
        var strength = can ? 1f : 0.45f;
        list.AddRectFilled(min, min + size, Theme.U32(down ? Theme.PinkDeep : hovered ? Theme.RaisedHover : Theme.Raised, strength), 6f * S);
        if (lit)
            list.AddRect(min, min + size, Theme.U32(Theme.Pink, 0.85f * strength), 6f * S, ImDrawFlags.None, 1.2f * S);
        var text = ImGui.CalcTextSize(label);
        var x = min.X + (size.X - text.X) * 0.5f;
        if (icon is { } sign)
        {
            x = min.X + 27f * S;
            Ui.IconAt(list, sign, new Vector2(min.X + 14f * S, min.Y + size.Y * 0.5f), Theme.U32(down ? Theme.OnAccent : lit ? Theme.Pink : hovered ? Theme.Text : Theme.Muted, strength));
        }

        list.AddText(new Vector2(MathF.Round(x), MathF.Round(min.Y + (size.Y - text.Y) * 0.5f)), Theme.U32(down ? Theme.OnAccent : Theme.Text, strength), label);
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            Ui.Tooltip(tooltip);
        return clicked && can;
    }

    /// <summary> A row's value: its words in a field that drags left and right, takes a typed number on a double-click, and goes to zero on a right-click. </summary>
    private void DrawValue(LineUpView line, int row, LineUpAxis axis, float value, Vector2 min, Vector2 size, LineUpStep step)
    {
        var list = ImGui.GetWindowDrawList();
        var can = line.May && line.Place != null;
        ValueAt[row] = min + size * 0.5f;
        ImGui.SetCursorScreenPos(min);
        ImGui.PushID(100 + row);

        if (typing == row && can)
        {
            ImGui.SetNextItemWidth(size.X);
            if (!typingBegun)
            {
                ImGui.SetKeyboardFocusHere();
                typingBegun = true;
            }

            var entered = ImGui.InputFloat("##typed", ref typed, 0f, 0f, "%.1f", ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.AutoSelectAll);
            if (entered || ImGui.IsItemDeactivatedAfterEdit())
            {
                line.Place!(line.WithRow(axis, Within(line, axis, LineUpView.FromShown(axis, typed))), true);
                typing = -1;
            }
            else if (ImGui.IsItemDeactivated())
            {
                typing = -1;
            }

            if (ImGui.IsItemHovered())
                Ui.Tooltip(axis == LineUpAxis.Turn ? "Degrees, + is to the left. Enter to set, Esc to leave it." : "Centimetres. Enter to set, Esc to leave it.");
            ImGui.PopID();
            return;
        }

        if (typing == row)
            typing = -1;

        ImGui.BeginDisabled(!can);
        ImGui.InvisibleButton("value", size);
        ImGui.EndDisabled();
        var hovered = can && ImGui.IsItemHovered();
        var active = can && ImGui.IsItemActive();
        if (can && ImGui.IsItemActivated())
            (dragging, dragValue, dragMoved, dragMouseX) = (row, value, false, ImGui.GetIO().MousePos.X);

        if (active && dragging == row)
        {
            var mouseX = ImGui.GetIO().MousePos.X;
            var dx = float.IsFinite(mouseX) && float.IsFinite(dragMouseX) ? mouseX - dragMouseX : 0f;
            dragMouseX = mouseX;
            if (dx != 0f && float.IsFinite(dx))
            {
                dragValue = Within(line, axis, dragValue + dx * LineUpView.PerPixel(axis, step));
                dragMoved = true;
                line.Place!(line.WithRow(axis, dragValue), false);
            }
        }

        if (dragging == row && ImGui.IsItemDeactivated())
        {
            if (dragMoved)
                line.Place?.Invoke(line.WithRow(axis, dragValue), true);
            dragging = -1;
        }

        if (hovered && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
        {
            (typing, typingBegun, typed) = (row, false, LineUpView.Shown(axis, value));
            dragging = -1;
        }

        if (hovered && ImGui.IsItemClicked(ImGuiMouseButton.Right))
            line.Place!(line.WithRow(axis, Within(line, axis, 0f)), true);

        if (hovered || active)
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEw);
        list.AddRectFilled(min, min + size, Theme.U32(active ? Theme.RaisedHover : Theme.Raised, active ? 1f : hovered ? 1f : can ? 0.8f : 0.35f), 6f * S);

        if (hovered && !active)
            Ui.Tooltip(LineUpView.ValueTip(axis));

        var shownValue = active && dragging == row ? dragValue : value;
        var words = LineUpView.Words(axis, shownValue);
        var wordsSize = ImGui.CalcTextSize(words);
        var still = LineUpView.Still(axis, shownValue);
        list.AddText(new Vector2(MathF.Round(min.X + (size.X - wordsSize.X) * 0.5f), MathF.Round(min.Y + (size.Y - wordsSize.Y) * 0.5f)),
            Theme.U32(still ? Theme.Muted : Theme.Text, line.May ? 1f : 0.6f), words);
        ImGui.PopID();
    }

    /// <summary> A dragged or typed value of a row, no further than the one who moves can be drawn. </summary>
    private static float Within(LineUpView line, LineUpAxis axis, float value)
    {
        if (axis == LineUpAxis.Turn)
            return LineUpOffset.Wrap(value);

        var (least, most) = line.RowRange(axis);
        return float.IsFinite(value) ? Math.Clamp(value, least, most) : line.RowValue(axis);
    }

    /// <summary> A small square button with an icon. </summary>
    private bool Button(int id, FontAwesomeIcon icon, float size, bool can, string tooltip, ref bool anyHeld)
    {
        var min = ImGui.GetCursorScreenPos();
        ImGui.PushID(id);
        ImGui.BeginDisabled(!can);
        ImGui.InvisibleButton("nudge", new Vector2(size));
        ImGui.EndDisabled();
        ImGui.PopID();

        var fire = false;
        var down = can && ImGui.IsItemActive();
        if (can && ImGui.IsItemActivated())
        {
            (held, heldFor, nextAt) = (id, 0f, RepeatAfter);
            fire = true;
        }
        else if (down && held == id)
        {
            var dt = ImGui.GetIO().DeltaTime;
            if (dt > 0f && float.IsFinite(dt))
                heldFor += dt;

            if (heldFor >= nextAt)
            {
                fire = true;
                nextAt = MathF.Max(nextAt + (heldFor >= RepeatFastAfter ? RepeatFast : RepeatEvery), heldFor - RepeatFast);
            }
        }

        anyHeld |= down && held == id;
        var hovered = can && ImGui.IsItemHovered();
        var strength = can ? 1f : 0.45f;
        var list = ImGui.GetWindowDrawList();
        list.AddRectFilled(min, min + new Vector2(size), Theme.U32(down ? Theme.PinkDeep : hovered ? Theme.RaisedHover : Theme.Raised, strength), 6f * S);
        Ui.IconAt(list, icon, min + new Vector2(size * 0.5f), Theme.U32(down ? Theme.OnAccent : hovered ? Theme.Text : Theme.Muted, strength));
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            Ui.Tooltip(tooltip);
        return fire;
    }

    private static FontAwesomeIcon LeftIcon(LineUpAxis axis) => axis switch
    {
        LineUpAxis.Forward => FontAwesomeIcon.ChevronDown,
        LineUpAxis.Right => FontAwesomeIcon.ChevronLeft,
        LineUpAxis.Up => FontAwesomeIcon.AngleDoubleDown,
        _ => FontAwesomeIcon.Undo,
    };

    private static FontAwesomeIcon RightIcon(LineUpAxis axis) => axis switch
    {
        LineUpAxis.Forward => FontAwesomeIcon.ChevronUp,
        LineUpAxis.Right => FontAwesomeIcon.ChevronRight,
        LineUpAxis.Up => FontAwesomeIcon.AngleDoubleUp,
        _ => FontAwesomeIcon.Redo,
    };
}
