using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace Entwine.Windows;

/// <summary>
/// The building blocks every Entwine window is made of: switches, cards, pills, icon buttons, rows of settings.
/// They carry the look, so the windows themselves only say what goes where.
/// </summary>
internal static class Ui
{
    private static float S => Theme.Scale;

    // ---- icons ----

    private static IDisposable? IconFont() => Theme.PushIconFont?.Invoke();

    private static Vector2 IconSize(FontAwesomeIcon icon)
    {
        using var font = IconFont();
        return ImGui.CalcTextSize(icon.ToIconString());
    }

    /// <summary> Draws an icon with its middle on a point. </summary>
    public static void IconAt(ImDrawListPtr list, FontAwesomeIcon icon, Vector2 centre, uint colour)
    {
        using var font = IconFont();
        var glyph = icon.ToIconString();
        var size = ImGui.CalcTextSize(glyph);
        list.AddText(new Vector2(MathF.Round(centre.X - size.X * 0.5f), MathF.Round(centre.Y - size.Y * 0.5f)), colour, glyph);
    }

    /// <summary> An icon as an item on the current line, in a box as high as a framed control so it lines up with text beside it. </summary>
    public static void Icon(FontAwesomeIcon icon, Vector4 colour, bool framed = true)
    {
        var height = framed ? ImGui.GetFrameHeight() : ImGui.GetTextLineHeight();
        var width = 18f * S;
        var min = ImGui.GetCursorScreenPos();
        ImGui.Dummy(new Vector2(width, height));
        IconAt(ImGui.GetWindowDrawList(), icon, min + new Vector2(width, height) * 0.5f, Theme.U32(colour));
    }

    /// <summary> A square button that shows only an icon. </summary>
    public static bool IconButton(string id, FontAwesomeIcon icon, string? tooltip = null, Vector4? colour = null)
    {
        var side = ImGui.GetFrameHeight();
        var min = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton(id, new Vector2(side, side));
        var hovered = ImGui.IsItemHovered();
        var held = ImGui.IsItemActive();

        var list = ImGui.GetWindowDrawList();
        if (hovered || held)
            list.AddRectFilled(min, min + new Vector2(side, side), Theme.U32(held ? Theme.RaisedHover : Theme.Raised), 6f * S);
        IconAt(list, icon, min + new Vector2(side, side) * 0.5f, Theme.U32(hovered ? Theme.Text : colour ?? Theme.Muted));

        if (tooltip != null && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            Tooltip(tooltip);
        return clicked;
    }

    // ---- buttons ----

    /// <summary> A button with an optional icon in front of its words. <paramref name="primary"/> makes it the one to press. </summary>
    public static bool Button(string label, FontAwesomeIcon? icon = null, bool primary = false, float width = 0f, string? tooltip = null)
    {
        var shown = Visible(label);
        var textSize = ImGui.CalcTextSize(shown);
        var iconSize = icon is { } i ? IconSize(i) : Vector2.Zero;
        var gap = icon != null && shown.Length > 0 ? 7f * S : 0f;
        var pad = ImGui.GetStyle().FramePadding;
        var size = new Vector2(width > 0f ? width : textSize.X + iconSize.X + gap + pad.X * 2f, ImGui.GetFrameHeight());

        var min = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton(label, size);
        var hovered = ImGui.IsItemHovered();
        var held = ImGui.IsItemActive();

        var fill = primary
            ? (held ? Theme.PinkDeep : hovered ? Theme.Pink : Vector4.Lerp(Theme.PinkDeep, Theme.Pink, 0.35f))
            : (held ? Theme.PinkDeep : hovered ? Theme.RaisedHover : Theme.Raised);
        var ink = primary || held ? Theme.OnAccent : Theme.Text;

        var list = ImGui.GetWindowDrawList();
        if (primary)
            Glow(list, min, min + size, ImGui.GetStyle().FrameRounding);
        list.AddRectFilled(min, min + size, Theme.U32(fill), ImGui.GetStyle().FrameRounding);
        var x = min.X + (size.X - textSize.X - iconSize.X - gap) * 0.5f;
        if (icon is { } shownIcon)
        {
            IconAt(list, shownIcon, new Vector2(x + iconSize.X * 0.5f, min.Y + size.Y * 0.5f), Theme.U32(primary ? ink : Theme.Muted));
            x += iconSize.X + gap;
        }

        list.AddText(new Vector2(MathF.Round(x), min.Y + (size.Y - textSize.Y) * 0.5f), Theme.U32(ink), shown);

        if (tooltip != null && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            Tooltip(tooltip);
        return clicked;
    }

    /// <summary> How wide <see cref="Button"/> will be, for placing it against the right edge. </summary>
    public static float ButtonWidth(string label, FontAwesomeIcon? icon = null)
    {
        var shown = Visible(label);
        var iconWidth = icon is { } i ? IconSize(i).X + (shown.Length > 0 ? 7f * S : 0f) : 0f;
        return ImGui.CalcTextSize(shown).X + iconWidth + ImGui.GetStyle().FramePadding.X * 2f;
    }

    /// <summary> How wide <see cref="Chip"/> will be, for placing it against the right edge. </summary>
    public static float ChipWidth(string label, FontAwesomeIcon? icon)
        => ImGui.CalcTextSize(Visible(label)).X + (icon is { } i ? IconSize(i).X + 6f * S : 0f) + 20f * S;

    /// <summary> A rounded label that switches something on and off, for a toolbar. Without an icon it is only its words. </summary>
    public static bool Chip(string label, FontAwesomeIcon? icon, bool on, Vector4 colour, string? tooltip = null)
    {
        var shown = Visible(label);
        var textSize = ImGui.CalcTextSize(shown);
        var iconSize = icon is { } i ? IconSize(i) : Vector2.Zero;
        var gap = icon != null ? 6f * S : 0f;
        var pad = 10f * S;
        var size = new Vector2(textSize.X + iconSize.X + gap + pad * 2f, ImGui.GetFrameHeight());

        var min = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton(label, size);
        var hovered = ImGui.IsItemHovered();

        var list = ImGui.GetWindowDrawList();
        var rounding = size.Y * 0.5f;
        if (on)
        {
            list.AddRectFilled(min, min + size, Theme.U32(colour, hovered ? 0.42f : 0.32f), rounding);
            list.AddRect(min, min + size, Theme.U32(colour, 0.95f), rounding, ImDrawFlags.None, 1.5f * S);
        }
        else
        {
            if (hovered)
                list.AddRectFilled(min, min + size, Theme.U32(Theme.RaisedHover, 0.6f), rounding);
            list.AddRect(min, min + size, Theme.U32(hovered ? Theme.Muted : Theme.Line), rounding, ImDrawFlags.None, S);
        }

        var ink = Theme.U32(on ? colour : Theme.Faint);
        if (icon is { } shownIcon)
            IconAt(list, shownIcon, new Vector2(min.X + pad + iconSize.X * 0.5f, min.Y + size.Y * 0.5f), ink);
        list.AddText(new Vector2(min.X + pad + iconSize.X + gap, min.Y + (size.Y - textSize.Y) * 0.5f), Theme.U32(on ? Theme.Text : Theme.Faint), shown);

        if (tooltip != null && hovered)
            Tooltip(tooltip);
        return clicked;
    }

    // ---- switches ----

    public static Vector2 SwitchSize => new Vector2(36f, 20f) * S;

    /// <summary> A sliding switch in a box as high as a framed control. Returns true when it was flipped. </summary>
    /// <param name="offTint"> A colour the switch shows while it is off as well, as an outline and its knob: for the main switch, which is to be found at a glance while everything else is gray. </param>
    public static bool Switch(string id, ref bool on, Vector4? colour = null, Vector4? offTint = null)
    {
        var size = SwitchSize;
        var box = new Vector2(size.X, MathF.Max(size.Y, ImGui.GetFrameHeight()));
        var corner = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton(id, box);
        var hovered = ImGui.IsItemHovered();
        if (clicked)
            on = !on;

        var min = corner + new Vector2(0f, (box.Y - size.Y) * 0.5f);
        var radius = size.Y * 0.5f;
        var tint = colour ?? Theme.Pink;
        var list = ImGui.GetWindowDrawList();
        list.AddRectFilled(min, min + size, on ? Theme.U32(tint, hovered ? 1f : 0.88f) : Theme.U32(hovered ? Theme.RaisedHover : Theme.Raised), radius);
        if (!on)
            list.AddRect(min, min + size, offTint is { } outline ? Theme.U32(outline, hovered ? 1f : 0.85f) : Theme.U32(Theme.Line), radius, ImDrawFlags.None, offTint != null ? 1.5f * S : 1f);

        var knob = new Vector2(on ? min.X + size.X - radius : min.X + radius, min.Y + radius);
        list.AddCircleFilled(knob, radius - 3f * S, Theme.U32(on ? Theme.Knob : offTint ?? Theme.Muted), 20);
        return clicked;
    }

    /// <summary> A switch with its words beside it; clicking the words flips it too. </summary>
    public static bool LabeledSwitch(string label, ref bool on, string? help = null, Vector4? colour = null)
    {
        ImGui.PushID(label);
        var changed = Switch("##switch", ref on, colour);
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(Visible(label));
        if (ImGui.IsItemClicked())
        {
            on = !on;
            changed = true;
        }

        if (help != null)
            Help(help);
        ImGui.PopID();
        return changed;
    }

    // ---- sliders ----

    /// <summary>
    /// A slider of the usual width that keeps its value within its range, also when a number is typed in with
    /// Ctrl-click. A sign with <paramref name="help"/> follows it when given. Returns true the moment it is let go
    /// after a change, which is the time to save.
    /// </summary>
    public static bool Slider(string label, float value, float min, float max, string format, Action<float> set, string? help = null)
    {
        ImGui.SetNextItemWidth(200f * S);
        var v = value;

        // A typed number can be anything, "nan" included, which is no number at all: that one is ignored.
        if (ImGui.SliderFloat(label, ref v, min, max, format) && !float.IsNaN(v))
            set(Math.Clamp(v, min, max));
        var finished = ImGui.IsItemDeactivatedAfterEdit();
        if (help != null)
            Help(help);
        return finished;
    }

    // ---- small labels ----

    /// <summary> A small rounded label. It takes the height of a framed control unless told otherwise, so it sits level with text and buttons. </summary>
    public static void Pill(string text, Vector4 colour, string? tooltip = null, bool framed = true)
    {
        text = PillText(text);
        var textSize = ImGui.CalcTextSize(text);
        var pad = 8f * S;
        var height = PillHeight(textSize.Y);
        var box = new Vector2(textSize.X + pad * 2f, framed ? ImGui.GetFrameHeight() : ImGui.GetTextLineHeight());
        var corner = ImGui.GetCursorScreenPos();
        ImGui.Dummy(box);

        var min = corner + new Vector2(0f, MathF.Round((box.Y - height) * 0.5f));
        var list = ImGui.GetWindowDrawList();
        list.AddRectFilled(min, min + new Vector2(box.X, height), Theme.U32(colour, 0.17f), height * 0.5f);
        list.AddText(new Vector2(min.X + pad, PillTextTop(min.Y, height, textSize.Y)), Theme.U32(colour), text);

        if (tooltip != null && ImGui.IsItemHovered())
            Tooltip(tooltip);
    }

    /// <summary> How wide <see cref="PillAt"/> will be. </summary>
    public static float PillWidth(string text, FontAwesomeIcon? icon = null)
        => ImGui.CalcTextSize(PillText(text)).X + (icon is { } i ? IconSize(i).X + 5f * S : 0f) + 16f * S;

    private static readonly Dictionary<string, string> Capitalised = new(StringComparer.Ordinal);

    /// <summary> A pill's word as it is shown: with a capital first letter. Made once per word, not every frame. </summary>
    private static string PillText(string text)
    {
        if (text.Length == 0 || !char.IsLower(text[0]))
            return text;

        if (Capitalised.TryGetValue(text, out var known))
            return known;

        var shown = char.ToUpperInvariant(text[0]) + text[1..];
        if (Capitalised.Count >= 256)
            Capitalised.Clear();
        Capitalised[text] = shown;
        return shown;
    }

    /// <summary> How high a pill is: the line of text with a little room above and below. </summary>
    private static float PillHeight(float line) => MathF.Round(line + 4f * S);

    /// <summary>
    /// Where a pill's text starts, from the top. A line of text keeps room above its capitals for accents and
    /// little below for the tails of y and g, so text centred by its line sits low; a pixel higher, the letters
    /// themselves are in the middle.
    /// </summary>
    private static float PillTextTop(float top, float height, float line) => MathF.Round(top + (height - line) * 0.5f - 1f * S);

    /// <summary>
    /// A small rounded label drawn at a place without taking any room, for a word that comes and goes.
    /// Returns the two corners of what was drawn.
    /// </summary>
    /// <param name="leftMiddle"> Where its left edge is, and the height of its middle. </param>
    /// <param name="strength"> 1 is fully there; lower fades it out. </param>
    public static (Vector2 Min, Vector2 Max) PillAt(ImDrawListPtr list, Vector2 leftMiddle, string text, Vector4 colour, float strength = 1f, FontAwesomeIcon? icon = null)
    {
        strength = Math.Clamp(strength, 0f, 1f);
        text = PillText(text);
        var textSize = ImGui.CalcTextSize(text);
        var iconSize = icon is { } i ? IconSize(i) : Vector2.Zero;
        var gap = icon != null ? 5f * S : 0f;
        var pad = 8f * S;
        var size = new Vector2(textSize.X + iconSize.X + gap + pad * 2f, PillHeight(textSize.Y));
        var min = new Vector2(MathF.Round(leftMiddle.X), MathF.Round(leftMiddle.Y - size.Y * 0.5f));
        list.AddRectFilled(min, min + size, Theme.U32(colour, 0.17f * strength), size.Y * 0.5f);

        var x = min.X + pad;
        if (icon is { } shown)
        {
            IconAt(list, shown, new Vector2(x + iconSize.X * 0.5f, min.Y + size.Y * 0.5f), Theme.U32(colour, strength));
            x += iconSize.X + gap;
        }

        list.AddText(new Vector2(x, PillTextTop(min.Y, size.Y, textSize.Y)), Theme.U32(colour, strength), text);
        return (min, min + size);
    }

    /// <summary> A dot that says "here" or "not here", level with text beside it. </summary>
    public static void Dot(Vector4 colour, bool framed = true)
    {
        var height = framed ? ImGui.GetFrameHeight() : ImGui.GetTextLineHeight();
        var width = 10f * S;
        var min = ImGui.GetCursorScreenPos();
        ImGui.Dummy(new Vector2(width, height));
        ImGui.GetWindowDrawList().AddCircleFilled(min + new Vector2(width, height) * 0.5f, 4f * S, Theme.U32(colour), 16);
    }

    /// <summary> A small sign that explains the thing before it when the mouse rests on it. </summary>
    public static void Help(string text)
    {
        // Level with the middle of whatever it follows, be that plain text or a framed control.
        var middle = (ImGui.GetItemRectMin().Y + ImGui.GetItemRectMax().Y) * 0.5f;
        ImGui.SameLine(0f, 6f * S);
        var side = ImGui.GetTextLineHeight();
        var min = new Vector2(ImGui.GetCursorScreenPos().X, MathF.Round(middle - side * 0.5f));
        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(side, side));
        var hovered = ImGui.IsItemHovered();
        IconAt(ImGui.GetWindowDrawList(), FontAwesomeIcon.QuestionCircle, min + new Vector2(side, side) * 0.5f, Theme.U32(hovered ? Theme.Blue : Theme.Faint));
        if (hovered)
            Tooltip(text);
    }

    public static void Tooltip(string text)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(10f, 8f) * S);
        ImGui.BeginTooltip();
        ImGui.PushTextWrapPos(ImGui.GetFontSize() * 24f);
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
        ImGui.EndTooltip();
        ImGui.PopStyleVar();
    }

    // ---- text ----

    /// <summary> Text that wraps at the right edge of whatever it is in. </summary>
    public static void Wrapped(string text, Vector4? colour = null)
    {
        ImGui.PushTextWrapPos(0f);
        ImGui.TextColored(colour ?? Theme.Muted, text);
        ImGui.PopTextWrapPos();
    }

    /// <summary> The small title at the top of a card of settings: what its rows are about. </summary>
    public static void Section(string title) => ImGui.TextColored(Theme.Faint, title);

    /// <summary> A title above a group of things: an icon in pink and the words. </summary>
    public static void Heading(FontAwesomeIcon icon, string title)
    {
        Icon(icon, Theme.Pink, framed: false);
        ImGui.SameLine(0f, 7f * S);
        ImGui.TextUnformatted(title);
    }

    /// <summary> The part of a label that is shown: ImGui hides everything after "##". </summary>
    private static string Visible(string label)
    {
        var cut = label.IndexOf("##", StringComparison.Ordinal);
        return cut < 0 ? label : label[..cut];
    }

    private static readonly Dictionary<(string Text, float Width), string> Shortened = new();

    /// <summary>
    /// The text as it fits in a width: as it is when it fits, otherwise cut short and ended with "...". What was
    /// cut is remembered, so a long name does not make new strings frame after frame.
    /// </summary>
    public static string Fit(string text, float width)
    {
        if (text.Length == 0 || ImGui.CalcTextSize(text).X <= width)
            return text;

        if (Shortened.TryGetValue((text, width), out var known))
            return known;

        // The longest start of the text that still leaves room for the dots.
        var keep = 0;
        var most = text.Length - 1;
        while (keep < most)
        {
            var middle = (keep + most + 1) / 2;
            if (ImGui.CalcTextSize(text[..middle] + "...").X <= width)
                keep = middle;
            else
                most = middle - 1;
        }

        var shown = text[..keep].TrimEnd() + "...";
        if (Shortened.Count >= 256)
            Shortened.Clear();
        Shortened[(text, width)] = shown;
        return shown;
    }

    // ---- cards ----

    private readonly record struct OpenCard(uint Key, bool Drawn, Vector4? Accent, float PadBottom, Vector2 SeenMin, Vector2 SeenMax, string? Mark);

    private static readonly Dictionary<uint, float> CardHeights = new();
    private static readonly Stack<OpenCard> Cards = new();

    /// <summary>
    /// Starts a panel that groups what follows, as high as its contents. Always close it with <see cref="EndCard"/>;
    /// when this returns false the panel is out of view and its contents can be skipped.
    /// </summary>
    /// <param name="mark"> A name the guide can point at this panel by; see <see cref="GuideMarks"/>. </param>
    public static bool BeginCard(string id, Vector4? accent = null, string? mark = null)
    {
        // A panel is a window inside the window, which needs its height before its contents are known. So it is
        // as high as its contents turned out to be the frame before.
        var key = ImGui.GetID(id);
        var pad = new Vector2(12f, 10f) * S;
        var height = CardHeights.TryGetValue(key, out var known) ? known : 56f * S;

        // What can be seen of whatever holds the panel: a panel may be scrolled half out of it.
        var outside = ImGui.GetWindowDrawList();
        var seenMin = outside.GetClipRectMin();
        var seenMax = outside.GetClipRectMax();

        ImGui.PushStyleColor(ImGuiCol.ChildBg, Theme.Card);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, pad);
        ImGui.PushStyleVar(ImGuiStyleVar.ChildBorderSize, 1f);
        var drawn = ImGui.BeginChild(id, new Vector2(0f, height), true, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        ImGui.PopStyleVar(2);
        ImGui.PopStyleColor();

        Cards.Push(new OpenCard(key, drawn, accent, pad.Y, seenMin, seenMax, mark));
        return drawn;
    }

    public static void EndCard()
    {
        var card = Cards.Pop();
        if (card.Drawn)
        {
            CardHeights[card.Key] = MathF.Ceiling(ImGui.GetCursorPosY() - ImGui.GetStyle().ItemSpacing.Y + card.PadBottom);
            if (card.Mark != null)
                GuideMarks.Clipped(card.Mark, ImGui.GetWindowPos(), ImGui.GetWindowPos() + ImGui.GetWindowSize(), card.SeenMin, card.SeenMax);
            if (card.Accent is { } accent)
            {
                var min = ImGui.GetWindowPos();
                var size = ImGui.GetWindowSize();
                var inset = 9f * S;

                // The panel clips what is drawn in it a little inside its edge, and this sits right on the edge.
                // So it is cut off at the panel's own outline instead, and at the edge of whatever the panel
                // is scrolled out of: without that it shows on top of what lies above the scrolling part.
                var from = Vector2.Max(min, card.SeenMin);
                var to = Vector2.Min(min + size, card.SeenMax);
                if (to.X > from.X && to.Y > from.Y)
                {
                    var list = ImGui.GetWindowDrawList();
                    list.PushClipRect(from, to, false);
                    list.AddRectFilled(new Vector2(min.X + 1f, min.Y + inset), new Vector2(min.X + 1f + 3f * S, min.Y + size.Y - inset), Theme.U32(accent), 2f * S);
                    list.PopClipRect();
                }
            }
        }

        ImGui.EndChild();
    }

    // ---- rows of settings ----

    /// <summary> One setting on a row: its name on the left, what it does behind a small sign, a switch at the right edge. </summary>
    /// <param name="offTint"> As for <see cref="Switch"/>: a colour the switch keeps while off. </param>
    public static bool SwitchRow(string label, string description, ref bool value, Vector4? colour = null, Vector4? offTint = null)
    {
        ImGui.PushID(label);
        var control = SwitchSize.X;
        var start = RowText(label, description, control, out var end);
        ImGui.SetCursorPos(new Vector2(start.X + ImGui.GetContentRegionAvail().X - control, start.Y));
        var changed = Switch("##switch", ref value, colour, offTint);
        ImGui.SetCursorPos(end);
        ImGui.Dummy(Vector2.Zero);
        ImGui.PopID();
        return changed;
    }

    /// <summary>
    /// One setting on a row with a slider at the right edge. Returns true when the value changed this frame, typed
    /// values included. <paramref name="finished"/> is true the moment it is let go after a change: the time to save.
    /// </summary>
    public static bool SliderRow(string label, string description, ref float value, float min, float max, string format, out bool finished)
    {
        ImGui.PushID(label);
        var control = 190f * S;
        var start = RowText(label, description, control, out var end);
        ImGui.SetCursorPos(new Vector2(start.X + ImGui.GetContentRegionAvail().X - control, start.Y));
        ImGui.SetNextItemWidth(control);
        var before = value;
        var changed = ImGui.SliderFloat("##slider", ref value, min, max, format);

        // As in Slider: a typed "nan" is no number, and is ignored.
        if (changed && float.IsNaN(value))
        {
            value = before;
            changed = false;
        }
        else if (changed)
        {
            value = Math.Clamp(value, min, max);
        }

        finished = ImGui.IsItemDeactivatedAfterEdit();
        ImGui.SetCursorPos(end);
        ImGui.Dummy(Vector2.Zero);
        ImGui.PopID();
        return changed;
    }

    /// <summary> One setting on a row with a choice of a few at the right edge. Returns true when another was chosen. </summary>
    public static bool ChoiceRow(string label, string description, ref int value, string[] choices)
    {
        ImGui.PushID(label);
        var control = 190f * S;
        var start = RowText(label, description, control, out var end, choices);
        ImGui.SetCursorPos(new Vector2(start.X + ImGui.GetContentRegionAvail().X - control, start.Y));
        ImGui.SetNextItemWidth(control);
        var changed = false;
        var shown = value >= 0 && value < choices.Length ? choices[value] : string.Empty;
        if (ImGui.BeginCombo("##choice", shown))
        {
            for (var i = 0; i < choices.Length; i++)
            {
                if (ImGui.Selectable(choices[i], i == value) && i != value)
                {
                    value = i;
                    changed = true;
                }
            }

            ImGui.EndCombo();
        }

        ImGui.SetCursorPos(end);
        ImGui.Dummy(Vector2.Zero);
        ImGui.PopID();
        return changed;
    }

    /// <summary>
    /// For the preview's checks only: while not null, every setting row drawn adds its name here, with the list it
    /// chooses from when it has one. Null in the plugin, so nothing is kept.
    /// </summary>
    internal static List<(string Label, string[]? Choices)>? RowsSeen { get; set; }

    /// <summary>
    /// Draws the left part of a setting row and leaves room for a control this wide on the right. The row is one
    /// line: the name of the setting, and what it does behind a small sign for whoever wants to know.
    /// </summary>
    private static Vector2 RowText(string label, string description, float control, out Vector2 end, string[]? choices = null)
    {
        RowsSeen?.Add((label, choices));
        var start = ImGui.GetCursorPos();
        var sign = description.Length > 0 ? ImGui.GetTextLineHeight() + 6f * S : 0f;
        var room = ImGui.GetContentRegionAvail().X - control - 18f * S - sign;
        ImGui.AlignTextToFramePadding();
        ImGui.PushTextWrapPos(start.X + MathF.Max(room, 60f * S));
        ImGui.TextUnformatted(label);
        ImGui.PopTextWrapPos();
        if (description.Length > 0)
        {
            if (ImGui.IsItemHovered())
                Tooltip(description);
            Help(description);
        }

        end = ImGui.GetCursorPos();
        ImGui.SetCursorPos(start);
        return start;
    }

    private static readonly Stack<Vector2> RowEnds = new();

    /// <summary>
    /// Starts a row like the ones above for a control of the caller's own: the name on the left with what it does
    /// behind a small sign, and the cursor where a control this wide begins at the right edge, with that width set
    /// for the next item. Draw the control, then always close with <see cref="EndRow"/>.
    /// </summary>
    public static void BeginRow(string label, string description, float control)
    {
        ImGui.PushID(label);
        var start = RowText(label, description, control, out var end);
        RowEnds.Push(end);
        ImGui.SetCursorPos(new Vector2(start.X + ImGui.GetContentRegionAvail().X - control, start.Y));
        ImGui.SetNextItemWidth(control);
    }

    public static void EndRow()
    {
        ImGui.SetCursorPos(RowEnds.Pop());
        ImGui.Dummy(Vector2.Zero);
        ImGui.PopID();
    }

    /// <summary> How wide the control of a row with a choice or a slider is. </summary>
    public static float RowControl => 190f * S;

    /// <summary> A thin line between rows inside a card. </summary>
    public static void RowLine()
    {
        var min = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        ImGui.GetWindowDrawList().AddLine(min + new Vector2(0f, 2f * S), min + new Vector2(width, 2f * S), Theme.U32(Theme.Line, 0.7f));
        ImGui.Dummy(new Vector2(width, 5f * S));
    }

    // ---- navigation ----

    /// <summary> A row of choices of which one is picked, shown as one rounded bar. Returns the choice that is now picked. </summary>
    public static int Segmented(string id, int selected, ReadOnlySpan<string> labels, ReadOnlySpan<FontAwesomeIcon> icons)
    {
        var width = ImGui.GetContentRegionAvail().X;
        var height = ImGui.GetFrameHeight() + 8f * S;
        var min = ImGui.GetCursorScreenPos();
        var list = ImGui.GetWindowDrawList();
        list.AddRectFilled(min, min + new Vector2(width, height), Theme.U32(Theme.Card), height * 0.5f);

        var each = width / labels.Length;
        var inset = 3f * S;
        ImGui.PushID(id);
        for (var i = 0; i < labels.Length; i++)
        {
            var segmentMin = new Vector2(min.X + each * i, min.Y);
            ImGui.SetCursorScreenPos(segmentMin);
            if (ImGui.InvisibleButton(labels[i], new Vector2(each, height)))
                selected = i;
            var hovered = ImGui.IsItemHovered();
            var on = selected == i;

            var boxMin = segmentMin + new Vector2(inset, inset);
            var boxMax = segmentMin + new Vector2(each - inset, height - inset);
            if (on)
            {
                list.AddRectFilled(boxMin, boxMax, Theme.U32(Theme.Raised), (height - inset * 2f) * 0.5f);
                Glow(list, boxMin, boxMax, (height - inset * 2f) * 0.5f, strength: 0.7f, reach: 2);
            }
            else if (hovered)
                list.AddRectFilled(boxMin, boxMax, Theme.U32(Theme.Raised, 0.45f), (height - inset * 2f) * 0.5f);

            var textSize = ImGui.CalcTextSize(labels[i]);
            var iconSize = IconSize(icons[i]);
            var gap = 7f * S;
            var x = segmentMin.X + (each - textSize.X - iconSize.X - gap) * 0.5f;
            var middle = segmentMin.Y + height * 0.5f;
            // The last choice is the user's own, so it is the pink one; the first is everybody, in blue.
            IconAt(list, icons[i], new Vector2(x + iconSize.X * 0.5f, middle), Theme.U32(on ? Theme.Blend(1f - i / (float)Math.Max(1, labels.Length - 1)) : Theme.Faint));
            list.AddText(new Vector2(MathF.Round(x + iconSize.X + gap), middle - textSize.Y * 0.5f), Theme.U32(on ? Theme.Text : Theme.Muted), labels[i]);
        }

        ImGui.PopID();
        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, height));
        return selected;
    }

    /// <summary> How high <see cref="NavItem"/> is; <paramref name="tight"/> for a list that is short of room. </summary>
    public static float NavItemHeight(bool tight = false) => ImGui.GetFrameHeight() + (tight ? 2f : 8f) * S;

    /// <summary> One entry in the list of pages on the left of the settings window. </summary>
    public static bool NavItem(string label, FontAwesomeIcon icon, bool selected, float width, bool tight = false)
    {
        var height = NavItemHeight(tight);
        var min = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton(label, new Vector2(width, height));
        var hovered = ImGui.IsItemHovered();

        var list = ImGui.GetWindowDrawList();
        var max = min + new Vector2(width, height);
        if (selected)
        {
            list.AddRectFilled(min, max, Theme.U32(Theme.Raised), 8f * S);
            var barMin = new Vector2(min.X, min.Y + 8f * S);
            var barMax = new Vector2(min.X + 3f * S, max.Y - 8f * S);
            list.AddRectFilledMultiColor(barMin, barMax, Theme.U32(Theme.Pink), Theme.U32(Theme.Pink), Theme.U32(Theme.Blue), Theme.U32(Theme.Blue));
        }
        else if (hovered)
        {
            list.AddRectFilled(min, max, Theme.U32(Theme.Raised, 0.5f), 8f * S);
        }

        var middle = min.Y + height * 0.5f;
        IconAt(list, icon, new Vector2(min.X + 22f * S, middle), Theme.U32(selected ? Theme.Pink : hovered ? Theme.Text : Theme.Faint));
        var textSize = ImGui.CalcTextSize(label);
        list.AddText(new Vector2(min.X + 40f * S, middle - textSize.Y * 0.5f), Theme.U32(selected || hovered ? Theme.Text : Theme.Muted), label);
        return clicked;
    }

    // ---- drawings ----

    /// <summary> Entwine's mark: two rings, one pink and one blue, each passing through the other. </summary>
    /// <param name="strength"> 1 is full colour; lower fades the rings toward the window behind them. </param>
    public static void Rings(ImDrawListPtr list, Vector2 centre, float radius, float thickness, float strength = 1f)
    {
        // Faded by mixing with the background rather than by letting it show through: where the two rings
        // overlap, see-through colours would add up and show the joins.
        var behind = Theme.Window with { W = 1f };
        var apart = new Vector2(radius * 0.62f, 0f);
        var pink = Theme.U32(Vector4.Lerp(behind, Theme.Pink, strength));
        var blue = Theme.U32(Vector4.Lerp(behind, Theme.Blue, strength));
        list.AddCircle(centre - apart, radius, pink, 40, thickness);
        list.AddCircle(centre + apart, radius, blue, 40, thickness);

        // Blue lies over pink where they cross; putting pink back over blue at the upper crossing links the two.
        list.PathArcTo(centre - apart, radius, -1.35f, -0.45f, 14);
        list.PathStroke(pink, ImDrawFlags.None, thickness);
    }

    /// <summary>
    /// A soft glow that comes and goes round something to press, about once every two seconds: slow enough to
    /// sit in the corner of the eye without nagging.
    /// </summary>
    public static void Beckon(ImDrawListPtr list, Vector2 min, Vector2 max, Vector4 colour)
    {
        var breath = 0.5f + 0.5f * MathF.Sin((float)(ImGui.GetTime() * Math.PI));
        var rounding = (max.Y - min.Y) * 0.5f;
        for (var k = 1; k <= 3; k++)
        {
            var spread = new Vector2(k * 2f * S);
            list.AddRect(min - spread, max + spread, Theme.U32(colour, (0.05f + 0.13f * breath) * (4 - k) / 3f), rounding + k * 2f * S, ImDrawFlags.None, 2f * S);
        }
    }

    /// <summary>
    /// A soft halo round the control that is on, for looks that have one (<see cref="Palette.Glow"/>); in the
    /// everyday look it draws nothing. A thin outline in the accent, and a few fainter ones round it.
    /// </summary>
    /// <param name="reach"> How many faint outlines lie round the first: fewer where there is little room. </param>
    public static void Glow(ImDrawListPtr list, Vector2 min, Vector2 max, float rounding, Vector4? colour = null, float strength = 1f, int reach = 4)
    {
        var glow = Theme.Glow * strength;
        if (glow <= 0.01f)
            return;

        var tint = colour ?? Theme.Pink;
        var step = 1.5f * S;
        list.AddRect(min, max, Theme.U32(tint, 0.5f * glow), rounding, ImDrawFlags.None, S);
        for (var k = 1; k <= reach; k++)
        {
            var spread = new Vector2(k * step);
            list.AddRect(min - spread, max + spread, Theme.U32(tint, 0.2f * glow * (reach + 1 - k) / reach), rounding + k * step, ImDrawFlags.None, step);
        }
    }

    /// <summary> The same halo round a circle. </summary>
    public static void GlowCircle(ImDrawListPtr list, Vector2 centre, float radius, Vector4? colour = null, float strength = 1f, int reach = 6)
    {
        var glow = Theme.Glow * strength;
        if (glow <= 0.01f)
            return;

        var tint = colour ?? Theme.Pink;
        var step = 1.5f * S;
        for (var k = 1; k <= reach; k++)
            list.AddCircle(centre, radius + k * step, Theme.U32(tint, 0.2f * glow * (reach + 1 - k) / reach), 64, step);
    }

    /// <summary> A bar that fills from pink toward blue: how far along a link is. </summary>
    public static void LinkBar(float fraction, float width, string? caption = null)
    {
        fraction = float.IsFinite(fraction) ? Math.Clamp(fraction, 0f, 1f) : 0f;
        var height = 6f * S;
        var captionSize = caption != null ? ImGui.CalcTextSize(caption) : Vector2.Zero;
        var barWidth = caption != null ? width - captionSize.X - 10f * S : width;
        var box = new Vector2(width, MathF.Max(height, captionSize.Y));
        var corner = ImGui.GetCursorScreenPos();
        ImGui.Dummy(box);

        var min = corner + new Vector2(0f, (box.Y - height) * 0.5f);
        var max = min + new Vector2(barWidth, height);
        var list = ImGui.GetWindowDrawList();
        list.AddRectFilled(min, max, Theme.U32(Theme.Raised), height * 0.5f);

        var filled = MathF.Max(height, barWidth * fraction);
        if (fraction > 0f)
        {
            var end = Theme.U32(Theme.Blend(fraction));
            var start = Theme.U32(Theme.Pink);
            list.AddRectFilled(min, min + new Vector2(height, height), start, height * 0.5f);
            list.AddRectFilledMultiColor(min + new Vector2(height * 0.5f, 0f), min + new Vector2(filled - height * 0.5f, height), start, end, end, start);
            list.AddRectFilled(min + new Vector2(filled - height, 0f), min + new Vector2(filled, height), end, height * 0.5f);
        }

        if (caption != null)
            list.AddText(new Vector2(max.X + 10f * S, corner.Y + (box.Y - captionSize.Y) * 0.5f), Theme.U32(Theme.Muted), caption);
    }

    /// <summary> A thin line across, pink at one end and blue at the other, fading out toward the right. </summary>
    public static void GradientLine(float alpha = 0.9f)
    {
        var min = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var pink = Theme.U32(Theme.Pink, alpha);
        var blue = Theme.U32(Theme.Blue, alpha * 0.35f);
        ImGui.GetWindowDrawList().AddRectFilledMultiColor(min, min + new Vector2(width, 2f * S), pink, blue, blue, pink);
        ImGui.Dummy(new Vector2(width, 2f * S));
    }
}
