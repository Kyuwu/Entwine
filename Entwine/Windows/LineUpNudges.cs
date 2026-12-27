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

    /// <summary> For the offline preview's checks: where the last chip of Moves ends and where Line up begins, from left to right. </summary>
    public float MoverEnds, ExactBegins;

    /// <summary> Where the last row was drawn: its top left corner and its height, for something drawn at its right end. </summary>
    public Vector2 LastRowAt { get; private set; }

    public float RowHeight => 26f * S;

    private int held = -1;
    private float heldFor, nextAt;

    /// <summary> The row being dragged or typed in, -1 for none; where the drag has the value; the number being typed. </summary>
    private int dragging = -1, typing = -1;
    private bool typingBegun, dragMoved, movesMe;
    private float dragValue, dragMouseX, typed;

    /// <summary> For the offline preview's checks: where the middle of each row's value was drawn last. </summary>
    public readonly Vector2[] ValueAt = new Vector2[4];

    private static float S => Theme.Scale;

    /// <summary> Draws the rows at the cursor, <paramref name="width"/> wide, and leaves the cursor under them. </summary>
    public void Draw(LineUpView line, float width)
    {
        var list = ImGui.GetWindowDrawList();
        var rowHeight = RowHeight;
        var button = 22f * S;
        var valueWidth = 112f * S;
        var step = LineUpView.StepFor(ImGui.GetIO().KeyCtrl, ImGui.GetIO().KeyShift);
        var origin = ImGui.GetCursorScreenPos();
        var anyHeld = false;

        // The arrows move the other one all of a sudden, as the partner's screen can have it: what was held or dragged was about the one before, and ends there.
        if (movesMe != line.MoveMe)
            (movesMe, held, dragging, typing) = (line.MoveMe, -1, -1, -1);

        for (var i = 0; i < LineUpView.Rows.Length; i++)
        {
            var axis = LineUpView.Rows[i];
            var row = origin + new Vector2(0f, i * rowHeight);
            var middle = row.Y + rowHeight * 0.5f;
            var label = LineUpView.Label(axis);
            var labelSize = ImGui.CalcTextSize(label);
            list.AddText(new Vector2(row.X, MathF.Round(middle - labelSize.Y * 0.5f)), Theme.U32(Theme.Faint), label);

            var leftWay = axis == LineUpAxis.Turn ? 1 : -1;
            var value = line.Offset.Of(axis);
            var leftAt = new Vector2(row.X + width - button * 2f - valueWidth, middle - button * 0.5f);
            var rightAt = new Vector2(row.X + width - button, middle - button * 0.5f);
            for (var side = 0; side < 2; side++)
            {
                var way = side == 0 ? leftWay : -leftWay;
                var at = side == 0 ? leftAt : rightAt;
                var id = i * 2 + side;
                NudgeAt[id] = at + new Vector2(button * 0.5f);
                var limit = line.AtEdge(axis, way);
                var tip = !line.May ? line.ButtonTip() : limit ? line.InAnimation ? LineUpView.AsFar : "As far as the game can draw it." : LineUpView.NudgeTip(axis, way, line.Partner, line.MoveMe);
                ImGui.SetCursorScreenPos(at);
                if (Button(id, side == 0 ? LeftIcon(axis) : RightIcon(axis), button, line.May && !limit, tip, ref anyHeld))
                    line.Nudge?.Invoke(axis, way, step);
            }

            if (axis == LineUpAxis.Turn)
            {
                const string half = "180\u00B0";
                var size = new Vector2(ImGui.CalcTextSize(half).X + 12f * S, button);
                var at = new Vector2(leftAt.X - 3f * S - size.X, leftAt.Y);
                HalfTurnAt = at + size * 0.5f;
                if (Chip("half-turn", null, half, at, size, line.MayHalfTurn && line.Place != null, line.HalfTurnTip()))
                    line.Place!(line.Offset.With(axis, value + 180f), true);
            }

            DrawValue(line, i, axis, value, new Vector2(leftAt.X + button + 3f * S, middle - button * 0.5f), new Vector2(valueWidth - 6f * S, button), step);
        }

        if (!anyHeld)
            held = -1;

        var rows = LineUpView.Rows.Length;
        var last = origin + new Vector2(0f, rows * rowHeight + 4f * S);
        LastRowAt = last;

        const string resetLabel = "Reset", exactLabel = "Line up";
        var top = last.Y + (rowHeight - button) * 0.5f;
        var resetSize = new Vector2(ImGui.CalcTextSize(resetLabel).X + 35f * S, button);
        var resetMin = new Vector2(last.X + width - resetSize.X, top);
        var exactSize = new Vector2(ImGui.CalcTextSize(exactLabel).X + 35f * S, button);
        var exactMin = new Vector2(resetMin.X - 4f * S - exactSize.X, top);
        (ExactAt, ResetAt, ExactBegins) = (exactMin + exactSize * 0.5f, resetMin + resetSize * 0.5f, exactMin.X);

        var room = exactMin.X - 6f * S - last.X;
        if (!line.On || line is { InAnimation: true, Chooses: false })
        {
            var reach = Ui.Fit(line.Reach(), room);
            MoverEnds = last.X + ImGui.CalcTextSize(reach).X;
            var reachSize = ImGui.CalcTextSize(reach);
            list.AddText(new Vector2(last.X, MathF.Round(last.Y + (rowHeight - reachSize.Y) * 0.5f)), Theme.U32(Theme.Muted), reach);
        }
        else
        {
            DrawMover(line, last, rowHeight, button, room);
        }

        // On and off: exactly on the other's spot, and back to where the one who moves was before that, or else to where both really are.
        var undoes = before is { } was && was.With == line.Partner && was.Me == line.MoveMe && was.At != LineUpOffset.Zero ? was.At : (LineUpOffset?)null;
        if (Chip("line-up-exact", FontAwesomeIcon.Crosshairs, exactLabel, exactMin, exactSize, line.May && !line.InAnimation && (!line.Exact || undoes != null || !line.AtReal), line.LineUpTip(undoes != null), line.Exact && !line.AtReal))
        {
            if (!line.Exact)
            {
                before = (line.Partner, line.MoveMe, line.Offset);
                line.LineUp?.Invoke();
            }
            else
            {
                before = null;
                if (undoes is { } back)
                    line.Place?.Invoke(back, true);
                else
                    line.Reset?.Invoke();
            }
        }

        if (Chip("nudge-reset", FontAwesomeIcon.UndoAlt, resetLabel, resetMin, resetSize, line.May && !line.AtReal, line.ResetTip()))
            line.Reset?.Invoke();

        ImGui.SetCursorScreenPos(origin);
        ImGui.Dummy(new Vector2(width, rows * rowHeight + 4f * S + rowHeight));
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

    /// <summary> The row that says who moves: the partner, or the user; <paramref name="room"/> wide at most, a long name cut short. </summary>
    private void DrawMover(LineUpView line, Vector2 row, float rowHeight, float button, float room)
    {
        var list = ImGui.GetWindowDrawList();
        var middle = row.Y + rowHeight * 0.5f;
        const string label = "Moves";
        var labelSize = ImGui.CalcTextSize(label);
        list.AddText(new Vector2(row.X, MathF.Round(middle - labelSize.Y * 0.5f)), Theme.U32(Theme.Faint), label);

        var pad = 8f * S;
        var rest = labelSize.X + 8f * S + ImGui.CalcTextSize("Me").X + pad * 4f + 4f * S;
        var them = Ui.Fit(line.Partner.Length > 0 ? ToolsView.FirstName(line.Partner) : "Them", MathF.Min(70f * S, room - rest));
        var words = new[] { them, "Me" };
        var sizes = new[] { ImGui.CalcTextSize(words[0]).X + pad * 2f, ImGui.CalcTextSize(words[1]).X + pad * 2f };
        var x = row.X + labelSize.X + 8f * S;
        var can = line.May && line.Mover != null;
        for (var i = 0; i < 2; i++)
        {
            var me = i == 1;
            var on = line.MoveMe == me;
            var may = can && !(me && line.MeTaken.Length > 0);
            var min = new Vector2(x, middle - button * 0.5f);
            var size = new Vector2(sizes[i], button);
            ImGui.SetCursorScreenPos(min);
            ImGui.PushID(200 + i);
            ImGui.BeginDisabled(!may);
            var clicked = ImGui.InvisibleButton("mover", size);
            ImGui.EndDisabled();
            ImGui.PopID();
            var hovered = may && ImGui.IsItemHovered();
            var strength = may ? 1f : 0.45f;
            list.AddRectFilled(min, min + size, Theme.U32(on ? Theme.PinkDeep : hovered ? Theme.RaisedHover : Theme.Raised, strength), 6f * S);
            // The side picked stays readable when it can't be changed: only its fill is dimmed.
            var text = ImGui.CalcTextSize(words[i]);
            list.AddText(new Vector2(MathF.Round(min.X + (size.X - text.X) * 0.5f), MathF.Round(min.Y + (size.Y - text.Y) * 0.5f)), Theme.U32(on ? Theme.OnAccent : hovered ? Theme.Text : Theme.Muted, on ? 1f : strength), words[i]);
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                Ui.Tooltip(!line.May ? line.ButtonTip() : line.MoverTip(me));
            if (clicked && may && !on)
                line.Mover!(me);
            x += size.X + 4f * S;
        }

        MoverEnds = x - 4f * S;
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
                line.Place!(line.Offset.With(axis, Within(line, axis, LineUpView.FromShown(axis, typed))), true);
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
                line.Place!(line.Offset.With(axis, dragValue), false);
            }
        }

        if (dragging == row && ImGui.IsItemDeactivated())
        {
            if (dragMoved)
                line.Place?.Invoke(line.Offset.With(axis, dragValue), true);
            dragging = -1;
        }

        if (hovered && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
        {
            (typing, typingBegun, typed) = (row, false, LineUpView.Shown(axis, value));
            dragging = -1;
        }

        if (hovered && ImGui.IsItemClicked(ImGuiMouseButton.Right))
            line.Place!(line.Offset.With(axis, Within(line, axis, 0f)), true);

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

        var (least, most) = line.Range(axis);
        return float.IsFinite(value) ? Math.Clamp(value, least, most) : line.Offset.Of(axis);
    }

    /// <summary> Where the one who moves is, in a few words, for a line while the rows are hidden: "3 cm ahead, 14 degrees left", or "on your spot, facing your way". </summary>
    public static string Summary(LineUpOffset offset, bool me = false, bool inAnimation = false, bool bothMoved = false)
    {
        var parts = new System.Collections.Generic.List<string>(4);
        foreach (var axis in LineUpView.Rows)
        {
            var value = offset.Of(axis);
            if (!LineUpView.Still(axis, value))
                parts.Add(LineUpView.Words(axis, value));
        }

        return parts.Count == 0 ? inAnimation ? bothMoved ? "both moved together" : "as the animation has you" : me ? "on their spot, facing their way" : "on your spot, facing your way" : string.Join(", ", parts);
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
