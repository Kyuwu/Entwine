using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> The line-up's nudges, the same in the intimate menu and in the Overview cards' Sync and Line up row. </summary>
internal sealed class LineUpNudges
{
    /// <summary> A held nudge goes again after this many seconds, then this often; held longer than <see cref="RepeatFastAfter"/>, this often. </summary>
    public const float RepeatAfter = 0.4f, RepeatEvery = 0.125f, RepeatFastAfter = 1.6f, RepeatFast = 0.04f;

    /// <summary> For the offline preview's checks: where the middle of each nudge button was drawn last, two a row (left, right), and of Reset. </summary>
    public readonly Vector2[] NudgeAt = new Vector2[8];

    /// <inheritdoc/>
    public Vector2 ResetAt;

    /// <summary> Where the last row was drawn: its top left corner and its height, for something drawn at its right end. </summary>
    public Vector2 LastRowAt { get; private set; }

    public float RowHeight => 26f * S;

    private int held = -1;
    private float heldFor, nextAt;

    /// <summary> The row being dragged or typed in, -1 for none; where the drag has the value; the number being typed. </summary>
    private int dragging = -1, typing = -1;
    private bool typingBegun, dragMoved;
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
        var big = ImGui.GetIO().KeyShift;
        var origin = ImGui.GetCursorScreenPos();
        var anyHeld = false;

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
                var limit = AtLimit(axis, value, way);
                var tip = !line.May ? line.ButtonTip() : limit ? "As far as it goes." : LineUpView.NudgeTip(axis, way, line.Partner);
                ImGui.SetCursorScreenPos(at);
                if (Button(id, side == 0 ? LeftIcon(axis) : RightIcon(axis), button, line.May && !limit, tip, ref anyHeld))
                    line.Nudge?.Invoke(axis, way, big);
            }

            DrawValue(line, i, axis, value, new Vector2(leftAt.X + button + 3f * S, middle - button * 0.5f), new Vector2(valueWidth - 6f * S, button), big);
        }

        if (!anyHeld)
            held = -1;

        var rows = LineUpView.Rows.Length;
        var last = origin + new Vector2(0f, rows * rowHeight + 4f * S);
        LastRowAt = last;
        if (line.Companion || !line.On)
        {
            var reach = line.Reach();
            var reachSize = ImGui.CalcTextSize(reach);
            list.AddText(new Vector2(last.X, MathF.Round(last.Y + (rowHeight - reachSize.Y) * 0.5f)), Theme.U32(Theme.Muted), reach);
        }
        else
        {
            DrawMover(line, last, rowHeight, button);
        }

        const string resetLabel = "Reset";
        var zero = line.Offset == LineUpOffset.Zero;
        var resetSize = new Vector2(ImGui.CalcTextSize(resetLabel).X + 12f * S + 7f * S + 20f * S, button);
        var resetMin = new Vector2(last.X + width - resetSize.X, last.Y + (rowHeight - button) * 0.5f);
        ResetAt = resetMin + resetSize * 0.5f;
        ImGui.SetCursorScreenPos(resetMin);
        var can = line.May && !zero;
        ImGui.BeginDisabled(!can);
        var clicked = ImGui.InvisibleButton("nudge-reset", resetSize);
        ImGui.EndDisabled();
        var hovered = can && ImGui.IsItemHovered();
        var down = can && ImGui.IsItemActive();
        var strength = can ? 1f : 0.45f;
        var rounding = 6f * S;
        list.AddRectFilled(resetMin, resetMin + resetSize, Theme.U32(down ? Theme.PinkDeep : hovered ? Theme.RaisedHover : Theme.Raised, strength), rounding);
        var x = resetMin.X + 10f * S;
        Ui.IconAt(list, FontAwesomeIcon.UndoAlt, new Vector2(x + 6f * S, resetMin.Y + button * 0.5f), Theme.U32(down ? Theme.OnAccent : hovered ? Theme.Text : Theme.Muted, strength));
        var resetText = ImGui.CalcTextSize(resetLabel);
        list.AddText(new Vector2(x + 12f * S + 7f * S, MathF.Round(resetMin.Y + (button - resetText.Y) * 0.5f)), Theme.U32(down ? Theme.OnAccent : Theme.Text, strength), resetLabel);
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            Ui.Tooltip(!line.May ? line.ButtonTip() : zero ? "Already on your spot, facing your way." : "Back to your spot, facing your way.");
        if (clicked && can)
            line.Reset?.Invoke();

        ImGui.SetCursorScreenPos(origin);
        ImGui.Dummy(new Vector2(width, rows * rowHeight + 4f * S + rowHeight));
    }

    /// <summary> For the offline preview's checks: where the middle of the two choices of who moves was drawn last (the partner, the user). </summary>
    public readonly Vector2[] MoverAt = new Vector2[2];

    /// <summary> The row that says who is drawn on the other's spot: the partner, or the user. </summary>
    private void DrawMover(LineUpView line, Vector2 row, float rowHeight, float button)
    {
        var list = ImGui.GetWindowDrawList();
        var middle = row.Y + rowHeight * 0.5f;
        const string label = "Moves";
        var labelSize = ImGui.CalcTextSize(label);
        list.AddText(new Vector2(row.X, MathF.Round(middle - labelSize.Y * 0.5f)), Theme.U32(Theme.Faint), label);

        var them = Ui.Fit(line.Partner.Length > 0 ? ToolsView.FirstName(line.Partner) : "Them", 70f * S);
        var words = new[] { them, "Me" };
        var pad = 8f * S;
        var sizes = new[] { ImGui.CalcTextSize(words[0]).X + pad * 2f, ImGui.CalcTextSize(words[1]).X + pad * 2f };
        var x = row.X + labelSize.X + 8f * S;
        var can = line.May && line.Mover != null;
        for (var i = 0; i < 2; i++)
        {
            var me = i == 1;
            var on = line.MoveMe == me;
            var min = new Vector2(x, middle - button * 0.5f);
            var size = new Vector2(sizes[i], button);
            MoverAt[i] = min + size * 0.5f;
            ImGui.SetCursorScreenPos(min);
            ImGui.PushID(200 + i);
            ImGui.BeginDisabled(!can);
            var clicked = ImGui.InvisibleButton("mover", size);
            ImGui.EndDisabled();
            ImGui.PopID();
            var hovered = can && ImGui.IsItemHovered();
            var strength = can ? 1f : 0.45f;
            list.AddRectFilled(min, min + size, Theme.U32(on ? Theme.PinkDeep : hovered ? Theme.RaisedHover : Theme.Raised, strength), 6f * S);
            // The side picked stays readable when it can't be changed: only its fill is dimmed.
            var text = ImGui.CalcTextSize(words[i]);
            list.AddText(new Vector2(MathF.Round(min.X + (size.X - text.X) * 0.5f), MathF.Round(min.Y + (size.Y - text.Y) * 0.5f)), Theme.U32(on ? Theme.OnAccent : hovered ? Theme.Text : Theme.Muted, on ? 1f : strength), words[i]);
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                Ui.Tooltip(!line.May ? line.ButtonTip() : line.MoverTip(me));
            if (clicked && can && !on)
                line.Mover!(me);
            x += size.X + 4f * S;
        }
    }

    /// <summary> A row's value: its words in a field that drags left and right, takes a typed number on a double-click, and goes to zero on a right-click. </summary>
    private void DrawValue(LineUpView line, int row, LineUpAxis axis, float value, Vector2 min, Vector2 size, bool big)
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
                line.Place!(line.Offset.With(axis, LineUpView.FromShown(axis, typed)), true);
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
                dragValue += dx * LineUpView.PerPixel(axis, big);
                dragValue = axis == LineUpAxis.Turn ? LineUpOffset.Wrap(dragValue) : Math.Clamp(dragValue, -(axis == LineUpAxis.Up ? LineUpOffset.MaxUp : LineUpOffset.MaxReach), axis == LineUpAxis.Up ? LineUpOffset.MaxUp : LineUpOffset.MaxReach);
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
            line.Place!(line.Offset.With(axis, 0f), true);

        if (hovered || active)
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEw);
        list.AddRectFilled(min, min + size, Theme.U32(active ? Theme.RaisedHover : Theme.Raised, active ? 1f : hovered ? 1f : can ? 0.8f : 0.35f), 6f * S);

        if (hovered && !active)
            Ui.Tooltip(LineUpView.ValueTip(axis));

        var shownValue = active && dragging == row ? dragValue : value;
        var words = LineUpView.Words(axis, shownValue);
        var wordsSize = ImGui.CalcTextSize(words);
        var still = axis == LineUpAxis.Turn ? MathF.Abs(LineUpOffset.Wrap(shownValue)) < 0.5f : MathF.Abs(shownValue) < 0.0005f;
        list.AddText(new Vector2(MathF.Round(min.X + (size.X - wordsSize.X) * 0.5f), MathF.Round(min.Y + (size.Y - wordsSize.Y) * 0.5f)),
            Theme.U32(still ? Theme.Muted : Theme.Text, line.May ? 1f : 0.6f), words);
        ImGui.PopID();
    }

    /// <summary> Where the partner is, in a few words, for a line while the nudges are hidden: "3 cm ahead, 14 degrees left", or "on your spot, facing your way". </summary>
    public static string Summary(LineUpOffset offset)
    {
        var parts = new System.Collections.Generic.List<string>(4);
        foreach (var axis in LineUpView.Rows)
        {
            var value = offset.Of(axis);
            var still = axis == LineUpAxis.Turn ? MathF.Abs(LineUpOffset.Wrap(value)) < 0.5f : MathF.Abs(value) < 0.0005f;
            if (!still)
                parts.Add(LineUpView.Words(axis, value));
        }

        return parts.Count == 0 ? "on your spot, facing your way" : string.Join(", ", parts);
    }

    /// <summary> A nudge the way given would take the partner past where nudges may go. </summary>
    private static bool AtLimit(LineUpAxis axis, float value, int way)
    {
        var most = axis switch
        {
            LineUpAxis.Turn => float.PositiveInfinity,
            LineUpAxis.Up => LineUpOffset.MaxUp,
            _ => LineUpOffset.MaxReach,
        };
        return value * way >= most - 0.0005f;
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
