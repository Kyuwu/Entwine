using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary>
/// The line-up's nudges, the same in the intimate menu and under the Touch card's "In step" row: four rows (forward,
/// sideways, height, turn), each its word, a button either side of where the partner is, and under them which screens
/// draw it and Reset. A button held down nudges again after 0.4 s, 8 times a second. Everything comes from a
/// <see cref="LineUpView"/>, and every press goes back through it; this keeps only which button is held.
/// </summary>
internal sealed class LineUpNudges
{
    /// <summary> A held nudge goes again after this many seconds, then this often. </summary>
    public const float RepeatAfter = 0.4f, RepeatEvery = 0.125f;

    /// <summary> For the offline preview's checks: where the middle of each nudge button was drawn last, two a row (left, right), and of Reset. </summary>
    public readonly Vector2[] NudgeAt = new Vector2[8];

    /// <inheritdoc cref="NudgeAt"/>
    public Vector2 ResetAt;

    /// <summary> Where the last row was drawn: its top left corner and its height, for something drawn at its right end. </summary>
    public Vector2 LastRowAt { get; private set; }

    public float RowHeight => 26f * S;

    // The button held down (row x 2 + side), how long it has been, and how many times it went again.
    private int held = -1;
    private float heldFor;
    private int repeated;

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

            // The left button lowers the value and the right one raises it, but for the turn: the left one turns to
            // the left, which is up.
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

            var words = LineUpView.Words(axis, value);
            var wordsSize = ImGui.CalcTextSize(words);
            var still = axis == LineUpAxis.Turn ? MathF.Abs(LineUpOffset.Wrap(value)) < 0.5f : MathF.Abs(value) < 0.0005f;
            list.AddText(new Vector2(MathF.Round(leftAt.X + button + (valueWidth - wordsSize.X) * 0.5f), MathF.Round(middle - wordsSize.Y * 0.5f)),
                Theme.U32(still ? Theme.Muted : Theme.Text, line.May ? 1f : 0.6f), words);
        }

        if (!anyHeld)
            held = -1;

        // The last row: which screens draw it, and the way back to the same spot.
        var last = origin + new Vector2(0f, LineUpView.Rows.Length * rowHeight + 4f * S);
        LastRowAt = last;
        var reach = line.Reach();
        var reachSize = ImGui.CalcTextSize(reach);
        list.AddText(new Vector2(last.X, MathF.Round(last.Y + (rowHeight - reachSize.Y) * 0.5f)), Theme.U32(Theme.Muted), reach);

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
        ImGui.Dummy(new Vector2(width, LineUpView.Rows.Length * rowHeight + 4f * S + rowHeight));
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

    /// <summary> A nudge the way given would take the partner past where nudges may go. The turn goes round. </summary>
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

    /// <summary>
    /// A small square button with an icon. True once when pressed down, and again while held: after
    /// <see cref="RepeatAfter"/>, every <see cref="RepeatEvery"/>, at most once a frame. Dim and deaf when it cannot be pressed.
    /// </summary>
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
            (held, heldFor, repeated) = (id, 0f, 0);
            fire = true;
        }
        else if (down && held == id)
        {
            var dt = ImGui.GetIO().DeltaTime;
            if (dt > 0f && float.IsFinite(dt))
                heldFor += dt;

            var due = heldFor >= RepeatAfter ? (int)((heldFor - RepeatAfter) / RepeatEvery) + 1 : 0;
            if (due > repeated)
            {
                repeated = due;
                fire = true;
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
