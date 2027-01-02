using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace Entwine.Windows;

/// <summary> The building blocks every Entwine window is made of: switches, cards, pills, icon buttons, rows of settings. </summary>
internal static class Ui
{
    private static float S => Theme.Scale;

    internal static IDisposable? IconFont() => Theme.PushIconFont?.Invoke();

    /// <summary> Two icons of Entwine's own, drawn by hand: a peg for what goes into others, a ring for what takes them in. No glyph of the icon font has these numbers. </summary>
    internal const FontAwesomeIcon Peg = (FontAwesomeIcon)0xE0F1, Ring = (FontAwesomeIcon)0xE0F2;

    private static readonly string OwnSizeGlyph = FontAwesomeIcon.DotCircle.ToIconString();

    private static Vector2 IconSize(FontAwesomeIcon icon)
    {
        using var font = IconFont();
        return ImGui.CalcTextSize(icon is Peg or Ring ? OwnSizeGlyph : Glyph(icon));
    }

    private static readonly Dictionary<FontAwesomeIcon, string> Glyphs = new();

    /// <summary> An icon as the letter the icon font has for it: made once and then kept, for icons are drawn in every frame. </summary>
    private static string Glyph(FontAwesomeIcon icon)
    {
        if (!Glyphs.TryGetValue(icon, out var glyph))
            Glyphs[icon] = glyph = icon.ToIconString();
        return glyph;
    }

    /// <summary> Draws the peg or the ring on a field 24 wide with its middle on a point; <paramref name="side"/> is how large that field is on screen. </summary>
    private static void OwnIcon(ImDrawListPtr list, FontAwesomeIcon icon, Vector2 centre, float side, uint colour)
    {
        // A little over a line high, so they are as large as the font's own icons beside them.
        side *= 1.3f;
        var unit = side / 24f;
        var from = new Vector2(MathF.Round(centre.X - side * 0.5f), MathF.Round(centre.Y - side * 0.5f));
        Vector2 At(float x, float y) => from + new Vector2(x, y) * unit;
        if (icon == Ring)
        {
            list.AddCircle(At(12f, 12f), 7.8f * unit, colour, 0, MathF.Max(1.5f, 3.4f * unit));
            list.AddCircleFilled(At(12f, 12f), MathF.Max(1f, 1.9f * unit), colour);
            return;
        }

        // Its foot, its shaft and its rounded head, pointing right. The three meet on whole pixels and do not overlap: a faint colour would show it.
        var (foot, head) = (MathF.Round(At(4.8f, 0f).X), MathF.Round(At(15.5f, 0f).X));
        list.AddRectFilled(At(2f, 5.5f), new Vector2(foot, At(0f, 18.5f).Y), colour, 1.4f * unit, ImDrawFlags.RoundCornersLeft);
        list.AddRectFilled(new Vector2(foot, MathF.Round(At(0f, 9f).Y)), new Vector2(head, MathF.Round(At(0f, 15f).Y)), colour);
        list.PathLineTo(new Vector2(head, At(0f, 7.2f).Y));
        list.PathArcTo(new Vector2(head + 1.5f * unit, At(0f, 12f).Y), 4.8f * unit, -MathF.PI * 0.5f, MathF.PI * 0.5f);
        list.PathLineTo(new Vector2(head, At(0f, 16.8f).Y));
        list.PathFillConvex(colour);
    }

    /// <summary> Draws an icon with its middle on a point, <paramref name="times"/> its usual size. </summary>
    public static void IconAt(ImDrawListPtr list, FontAwesomeIcon icon, Vector2 centre, uint colour, float times)
    {
        using var font = IconFont();
        if (icon is Peg or Ring)
        {
            OwnIcon(list, icon, centre, ImGui.CalcTextSize(OwnSizeGlyph).Y * times, colour);
            return;
        }

        var glyph = Glyph(icon);
        var size = ImGui.CalcTextSize(glyph) * times;
        list.AddText(ImGui.GetFont(), ImGui.GetFontSize() * times, new Vector2(MathF.Round(centre.X - size.X * 0.5f), MathF.Round(centre.Y - size.Y * 0.5f)), colour, glyph);
    }

    /// <summary> The same, turned round its own middle by so many radians. </summary>
    public static unsafe void IconTurned(ImDrawListPtr list, FontAwesomeIcon icon, Vector2 centre, uint colour, float times, float turn)
    {
        var first = list.VtxBuffer.Size;
        IconAt(list, icon, centre, colour, times);
        var (low, high) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
        for (var i = first; i < list.VtxBuffer.Size; i++)
            (low, high) = (Vector2.Min(low, list.VtxBuffer.Data[i].Pos), Vector2.Max(high, list.VtxBuffer.Data[i].Pos));
        var (middle, sin, cos) = ((low + high) * 0.5f, MathF.Sin(turn), MathF.Cos(turn));
        for (var i = first; i < list.VtxBuffer.Size; i++)
        {
            ref var corner = ref list.VtxBuffer.Data[i];
            var off = corner.Pos - middle;
            corner.Pos = middle + new Vector2(off.X * cos - off.Y * sin, off.X * sin + off.Y * cos);
        }
    }

    /// <summary> Draws an icon with its middle on a point; returns how large it is. </summary>
    public static Vector2 IconAt(ImDrawListPtr list, FontAwesomeIcon icon, Vector2 centre, uint colour)
    {
        using var font = IconFont();
        if (icon is Peg or Ring)
        {
            var own = ImGui.CalcTextSize(OwnSizeGlyph);
            OwnIcon(list, icon, centre, own.Y, colour);
            return own;
        }

        var glyph = Glyph(icon);
        var size = ImGui.CalcTextSize(glyph);
        list.AddText(new Vector2(MathF.Round(centre.X - size.X * 0.5f), MathF.Round(centre.Y - size.Y * 0.5f)), colour, glyph);
        return size;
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

    /// <summary> A square button that shows only an icon, <paramref name="times"/> its usual size. </summary>
    public static bool IconButton(string id, FontAwesomeIcon icon, string? tooltip = null, Vector4? colour = null, float times = 1f)
    {
        var side = ImGui.GetFrameHeight();
        var min = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton(id, new Vector2(side, side));
        var hovered = ImGui.IsItemHovered();
        var held = ImGui.IsItemActive();

        var list = ImGui.GetWindowDrawList();
        if (hovered || held)
            list.AddRectFilled(min, min + new Vector2(side, side), Theme.U32(held ? Theme.RaisedHover : Theme.Raised), 6f * S);
        IconAt(list, icon, min + new Vector2(side, side) * 0.5f, Theme.U32(hovered ? Theme.Text : colour ?? Theme.Muted), times);

        if (tooltip != null && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            Tooltip(tooltip);
        return clicked;
    }

    // Discord's mark on a field 127 wide and 96 high, as pieces that each bulge outward and lie over each other: the body, two ears, two legs.
    private static readonly Vector2[][] DiscordPieces =
    [
        [new(19.39f, 8.09f), new(49f, 6.83f), new(78.14f, 6.83f), new(107.75f, 8.09f), new(118.01f, 26.4f), new(124.24f, 44.51f), new(126.94f, 62.44f), new(126.6f, 80.21f),
            new(87.54f, 85.25f), new(39.6f, 85.25f), new(0.54f, 80.21f), new(0.2f, 62.44f), new(2.9f, 44.51f), new(9.13f, 26.4f)],
        [new(19.39f, 8.09f), new(45.64f, 0f), new(49f, 6.83f), new(49f, 20f), new(16f, 20f)],
        [new(107.75f, 8.09f), new(111.14f, 20f), new(78.14f, 20f), new(78.14f, 6.83f), new(81.5f, 0f)],
        [new(1f, 70f), new(39.6f, 70f), new(39.6f, 85.25f), new(32.71f, 96.36f), new(0.54f, 80.21f)],
        [new(126.14f, 70f), new(126.6f, 80.21f), new(94.43f, 96.36f), new(87.54f, 85.25f), new(87.54f, 70f)],
    ];

    private static readonly Vector2[] DiscordPoints = new Vector2[16];

    /// <summary> A square button with Discord's mark, drawn by hand: the game's icon font has no brands. <paramref name="behind"/> is what it lies on. </summary>
    public static bool DiscordButton(string id, string tooltip, Vector4 behind)
    {
        var side = ImGui.GetFrameHeight();
        var min = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton(id, new Vector2(side, side));
        var hovered = ImGui.IsItemHovered();
        var held = ImGui.IsItemActive();

        var list = ImGui.GetWindowDrawList();
        var under = behind with { W = 1f };
        if (hovered || held)
        {
            var fill = held ? Theme.RaisedHover : Theme.Raised;
            list.AddRectFilled(min, min + new Vector2(side, side), Theme.U32(fill), 6f * S);
            under = Vector4.Lerp(under, fill with { W = 1f }, fill.W);
        }

        // The mark, then its two eyes in the colour under it.
        var unit = side * 0.66f / 127.14f;
        var from = min + new Vector2(side - 127.14f * unit, side - 96.36f * unit) * 0.5f;
        var ink = Theme.U32((hovered ? Theme.Text : Theme.Muted) with { W = 1f });
        foreach (var piece in DiscordPieces)
        {
            for (var i = 0; i < piece.Length; i++)
                DiscordPoints[i] = from + piece[i] * unit;
            list.AddConvexPolyFilled(ref DiscordPoints[0], piece.Length, ink);
        }

        foreach (var eye in (ReadOnlySpan<float>)[42.45f, 84.69f])
        {
            for (var i = 0; i < 12; i++)
            {
                var (sin, cos) = MathF.SinCos(MathF.Tau * i / 12f);
                DiscordPoints[i] = from + new Vector2(eye + cos * 11.45f, 52.97f + sin * 12.72f) * unit;
            }

            list.AddConvexPolyFilled(ref DiscordPoints[0], 12, Theme.U32(under));
        }

        if (ImGui.IsItemHovered())
            Tooltip(tooltip);
        return clicked;
    }

    /// <summary> A button with an optional icon in front of its words; "dim": there is nothing behind them yet. </summary>
    public static bool Button(string label, FontAwesomeIcon? icon = null, bool primary = false, float width = 0f, string? tooltip = null, bool dim = false)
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
        if (tooltip != null)
            Search.Named(shown, tooltip);

        var fill = primary
            ? (held ? Theme.PinkDeep : hovered ? Theme.Pink : Vector4.Lerp(Theme.PinkDeep, Theme.Pink, 0.35f))
            : (held ? Theme.PinkDeep : hovered ? Theme.RaisedHover : Theme.Raised);
        var ink = primary || held ? Theme.OnAccent : dim ? Theme.Muted : Theme.Text;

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

    /// <summary> A rounded label that switches something on and off, for a toolbar. </summary>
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
        if (tooltip != null)
            Search.Named(shown, tooltip);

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

    public static Vector2 SwitchSize => new Vector2(36f, 20f) * S;

    /// <summary> A sliding switch in a box as high as a framed control. </summary>
    public static bool Switch(string id, ref bool on, Vector4? colour = null, Vector4? offTint = null)
    {
        var size = SwitchSize;
        var box = new Vector2(size.X, MathF.Max(size.Y, ImGui.GetFrameHeight()));
        var corner = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton(id, box);
        var hovered = ImGui.IsItemHovered();
        if (clicked)
            on = !on;

        DrawSwitch(ImGui.GetWindowDrawList(), corner + new Vector2(0f, (box.Y - size.Y) * 0.5f), on, hovered, colour ?? Theme.Pink, offTint);
        return clicked;
    }

    /// <summary> How a switch looks, at its top left corner; for one that was asked for a click before what lies under it. </summary>
    private static void DrawSwitch(ImDrawListPtr list, Vector2 min, bool on, bool hovered, Vector4 tint, Vector4? offTint = null)
    {
        var (size, radius) = (SwitchSize, SwitchSize.Y * 0.5f);
        list.AddRectFilled(min, min + size, on ? Theme.U32(tint, hovered ? 1f : 0.88f) : Theme.U32(hovered ? Theme.RaisedHover : Theme.Raised), radius);
        if (!on)
            list.AddRect(min, min + size, offTint is { } outline ? Theme.U32(outline, hovered ? 1f : 0.85f) : Theme.U32(Theme.Line), radius, ImDrawFlags.None, offTint != null ? 1.5f * S : 1f);

        var knob = new Vector2(on ? min.X + size.X - radius : min.X + radius, min.Y + radius);
        list.AddCircleFilled(knob, radius - 3f * S, Theme.U32(on ? Theme.Knob : offTint ?? Theme.Muted), 20);
    }

    /// <summary> A switch with its words beside it; clicking the words flips it too. </summary>
    public static bool LabeledSwitch(string label, ref bool on, string? help = null, Vector4? colour = null)
    {
        ImGui.PushID(label);
        var changed = Switch("##switch", ref on, colour);
        SwitchesSeen?.Add((Visible(label), (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f));
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(Visible(label));
        Search.Named(Visible(label), help);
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

    /// <summary> A slider of the usual width that keeps its value within its range, also when a number is typed in with Ctrl-click. </summary>
    public static bool Slider(string label, float value, float min, float max, string format, float reset, Action<float> set, string? help = null)
    {
        ImGui.SetNextItemWidth(200f * S);
        var v = value;

        if (ImGui.SliderFloat(label, ref v, min, max, format) && !float.IsNaN(v))
            set(Math.Clamp(v, min, max));
        var finished = ImGui.IsItemDeactivatedAfterEdit();
        Search.Named(Visible(label), help);
        if (help != null && HelpLine.On)
            Help(help);
        if (RightClickResets(ref v, Math.Clamp(reset, min, max), format))
        {
            set(v);
            finished = true;
        }

        if (help != null && !HelpLine.On)
            Help(help);
        return finished;
    }

    /// <summary> A small rounded label. </summary>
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

    /// <summary> A pill's word as it is shown: with a capital first letter. </summary>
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

    /// <summary> Where a pill's text starts, from the top. </summary>
    private static float PillTextTop(float top, float height, float line) => MathF.Round(top + (height - line) * 0.5f - 1f * S);

    /// <summary> A small rounded label drawn at a place without taking any room, for a word that comes and goes. </summary>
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
        // Where the rows say it themselves no sign is needed: resting on the words is enough.
        if (HelpLine.On)
        {
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                HelpLine.Tip(text);
            return;
        }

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
        if (Unseen)
            return;

        if (HelpLine.On)
        {
            HelpLine.Tip(text);
            return;
        }

        if (HelpLine.SaysWhy(out var why))
            text = why;
        TooltipSeen?.Add(text);
        TooltipAtMouse(text, string.Empty, string.Empty);
    }

    /// <summary> The screen is filmed: no words come at the mouse, which may be in the picture. </summary>
    internal static bool Filmed { get; set; }

    /// <summary> The tooltip itself: up to three parts under each other, each quieter than the one before; an empty one is left out. </summary>
    internal static void TooltipAtMouse(string text, string second, string third, Vector4? colour = null)
    {
        if (Filmed)
            return;

        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(10f, 8f) * S);
        ImGui.BeginTooltip();
        ImGui.PushTextWrapPos(ImGui.GetFontSize() * 24f);
        if (text.Length > 0)
            ImGui.TextColored(colour ?? Theme.Text, text);
        if (second.Length > 0)
            ImGui.TextColored(Theme.Muted, second);
        if (third.Length > 0)
            ImGui.TextColored(Theme.Faint, third);
        ImGui.PopTextWrapPos();
        ImGui.EndTooltip();
        ImGui.PopStyleVar();
    }

    /// <summary> What is drawn now is only laid out, to know how high it is: nobody sees it, and nothing of it answers, says something or is marked. </summary>
    internal static bool Unseen { get; private set; }

    /// <summary> For how many frames something is laid out unseen: one, and the first time ever until its height, and with that a scroll bar, is settled. </summary>
    internal static int UnseenFor(bool known) => known ? 1 : 3;

    private static Vector2 unseenFrom;

    // How long what scrolls counts as in the next frame, while a page takes another's place in it; below 0 for as long as it is.
    private static float nextLength = -1f;
    private static readonly Dictionary<string, float> NextLengths = new();

    /// <summary> Lays out unseen what is drawn until <see cref="EndUnseen"/>, from "at"; after that the page goes on where it was. </summary>
    internal static void BeginUnseen(Vector2 at)
    {
        (Unseen, unseenFrom) = (true, ImGui.GetCursorPos());
        ImGui.SetCursorPos(at);

        // Not quite 0: ImGui leaves out a window that is.
        ImGui.PushStyleVar(ImGuiStyleVar.Alpha, 0.001f);
        ImGui.BeginDisabled(true);
    }

    internal static void EndUnseen()
    {
        ImGui.EndDisabled();
        ImGui.PopStyleVar();
        Unseen = false;
        ImGui.SetCursorPos(unseenFrom);
    }

    /// <summary> Lays out a page unseen from "at", or from the first line in sight below it: what is out of view draws nothing, and so tells no height. Returns how far down that is. </summary>
    internal static float BeginUnseenPage(Vector2 at)
    {
        var from = MathF.Max(at.Y, ImGui.GetScrollY());
        BeginUnseen(at with { Y = from });
        return from - at.Y;
    }

    /// <summary> Ends that; "takes": it is what shows from the next frame on. What scrolls then is as long as the one that shows, so no scroll bar flashes by. </summary>
    internal static void EndUnseenPage(bool takes, float shift)
    {
        // To the last thing on it, and the one before as long as it was all along: a few pixels less would push it up when it is scrolled to its end.
        var last = ImGui.GetItemRectMax().Y - ImGui.GetWindowPos().Y + ImGui.GetScrollY();
        var end = MathF.Max(ImGui.GetCursorPosY() - ImGui.GetStyle().ItemSpacing.Y, last) - shift;
        EndUnseen();
        nextLength = takes ? MathF.Max(end, 0f) : ImGui.GetScrollMaxY() > 0f ? ImGui.GetScrollMaxY() + ImGui.GetWindowHeight() : MathF.Max(ImGui.GetCursorPosY() - ImGui.GetStyle().ItemSpacing.Y, 0f);
    }

    /// <summary> Right before and at the end of a part of a window that scrolls pages which take each other's place. </summary>
    internal static void BeforePages(string name)
    {
        nextLength = -1f;
        if (NextLengths.Remove(name, out var length))
            ImGui.SetNextWindowContentSize(new Vector2(0f, length));
    }

    internal static void AfterPages(string name)
    {
        if (nextLength >= 0f)
            NextLengths[name] = nextLength;
        nextLength = -1f;
    }

    /// <summary> Everything as before, whatever happened in the middle of a page that was laid out. </summary>
    internal static void ForgetUnseen() => (Unseen, nextLength) = (false, -1f);

    /// <summary> For the checks only: while not null, every plain tooltip adds its words. </summary>
    internal static List<string>? TooltipSeen { get; set; }

    /// <summary> One with up to three parts under each other, each quieter than the one before; an empty one is left out. </summary>
    public static void Tooltip(string text, string second, string third)
    {
        if (Unseen)
            return;

        if (HelpLine.On)
        {
            HelpLine.Tip(text.Length > 0 ? text : second);
            if (text.Length > 0 && second.Length > 0)
                HelpLine.Add(second);
            if (third.Length > 0)
                HelpLine.Add(third);
            return;
        }

        if (HelpLine.SaysWhy(out var why))
            (text, second, third) = (why, string.Empty, string.Empty);

        TooltipAtMouse(text, second, third);
    }

    /// <summary> Text that wraps at the right edge of whatever it is in. </summary>
    public static void Wrapped(string text, Vector4? colour = null)
    {
        ImGui.PushTextWrapPos(0f);
        ImGui.TextColored(colour ?? Theme.Muted, text);
        ImGui.PopTextWrapPos();
    }

    /// <summary> The small title at the top of a card of settings: what its rows are about. </summary>
    public static void Section(string title)
    {
        ImGui.TextColored(Theme.Faint, title);
        Search.Named(title, title: true);
    }

    /// <summary> A card's title: an icon in pink, the words, and what the card is about behind a small sign. </summary>
    public static void CardTitle(FontAwesomeIcon icon, string title, string help = "")
    {
        Icon(icon, Theme.Pink);
        ImGui.SameLine(0f, 7f * S);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(title);
        Search.Named(title, help, title: true);
        if (help.Length > 0)
            Help(help);
    }

    /// <summary> A card's title with the card's own switch at the right edge. </summary>
    public static bool CardTitle(FontAwesomeIcon icon, string title, string help, ref bool on)
    {
        RowsSeen?.Add((title, null));
        CardTitle(icon, title, help);
        ImGui.SameLine(ImGui.GetContentRegionMax().X - SwitchSize.X);
        return Switch($"##{title}", ref on);
    }

    /// <summary> A title above a group of things: an icon in pink and the words. </summary>
    public static void Heading(FontAwesomeIcon icon, string title)
    {
        Icon(icon, Theme.Pink, framed: false);
        ImGui.SameLine(0f, 7f * S);
        ImGui.TextUnformatted(title);
        Search.Named(title, title: true);
    }

    /// <summary> The part of a label that is shown: ImGui hides everything after "##". </summary>
    private static string Visible(string label)
    {
        var cut = label.IndexOf("##", StringComparison.Ordinal);
        return cut < 0 ? label : label[..cut];
    }

    private static readonly Dictionary<(string Text, float Width), string> Shortened = new();

    /// <summary> The text as it fits in a width: as it is when it fits, otherwise cut short and ended with "...". </summary>
    public static string Fit(string text, float width)
    {
        if (text.Length == 0 || ImGui.CalcTextSize(text).X <= width)
            return text;

        if (Shortened.TryGetValue((text, width), out var known))
            return known;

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

    /// <summary> A text cut to so many lines of this width, with dots after what is left of it. </summary>
    public static string FitLines(string text, float width, int lines)
    {
        var most = ImGui.GetTextLineHeight() * (lines + 0.5f);
        if (text.Length == 0 || ImGui.CalcTextSize(text, false, width).Y <= most)
            return text;

        if (Shortened.TryGetValue((text, -width), out var known))
            return known;

        var (keep, upTo) = (0, text.Length - 1);
        while (keep < upTo)
        {
            var middle = (keep + upTo + 1) / 2;
            if (ImGui.CalcTextSize(text[..middle].TrimEnd() + "...", false, width).Y <= most)
                keep = middle;
            else
                upTo = middle - 1;
        }

        if (Shortened.Count >= 256)
            Shortened.Clear();
        return Shortened[(text, -width)] = text[..keep].TrimEnd() + "...";
    }

    private readonly record struct OpenCard(uint Key, bool Drawn, Vector4? Accent, float PadBottom, Vector2 SeenMin, Vector2 SeenMax, string? Mark, string Id, bool Pane = false, bool Framed = false);

    /// <summary> The name of the card being drawn, as given to <see cref="BeginCard"/>; empty outside one. </summary>
    internal static string CardId => Cards.Count > 0 ? Cards.Peek().Id : string.Empty;

    private static readonly Dictionary<uint, float> CardHeights = new();
    private static readonly Stack<OpenCard> Cards = new();

    /// <summary> Starts a panel that groups what follows, as high as its contents. </summary>
    /// "variant" is for a card that shows one of several things: each has a height of its own.
    public static bool BeginCard(string id, Vector4? accent = null, string? mark = null, int variant = 0)
    {
        var key = ImGui.GetID(id);
        var pad = new Vector2(12f, 10f) * S;
        var any = CardHeights.TryGetValue(key, out var known) ? known : 56f * S;
        var name = id;
        if (variant != 0)
            (key, name) = (unchecked(key * 31 + (uint)variant), $"{id}-{variant}");
        var height = CardHeights.TryGetValue(key, out known) ? known : any;

        var outside = ImGui.GetWindowDrawList();
        var seenMin = outside.GetClipRectMin();
        var seenMax = outside.GetClipRectMax();

        // A search result in this card: the page comes to it, also while the card is out of view and draws nothing.
        if (Search.ScrollsTo(id))
            ImGui.SetScrollFromPosY(ImGui.GetCursorScreenPos().Y - ImGui.GetWindowPos().Y, 0.15f);

        ImGui.PushStyleColor(ImGuiCol.ChildBg, Theme.Card);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, pad);
        ImGui.PushStyleVar(ImGuiStyleVar.ChildBorderSize, 1f);
        var drawn = ImGui.BeginChild(name, new Vector2(0f, height), true, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse) && !CardsOutOfView;
        ImGui.PopStyleVar(2);
        ImGui.PopStyleColor();

        Cards.Push(new OpenCard(key, drawn, accent, pad.Y, seenMin, seenMax, mark, id));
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

        var (cardMin, cardSize) = (ImGui.GetWindowPos(), ImGui.GetWindowSize());
        ImGui.EndChild();
        Search.CardDone(card.Id, card.Drawn, cardMin, cardMin + cardSize);
    }

    /// <summary> True inside a part of a page that scrolls by itself (<see cref="BeginPane"/>). </summary>
    internal static bool InPane => Cards.Count > 0 && Cards.Peek().Pane;

    /// <summary> Starts a part of a page that is as large as it is told and scrolls by itself, with a name like a card's. Ends with <see cref="EndPane"/>, drawn or not.
    /// "framed": it looks like a card too, and nothing in it gets narrower while it has to be scrolled. </summary>
    public static bool BeginPane(string id, Vector2 size, float pad = 0f, bool framed = false, string? mark = null)
    {
        var outside = ImGui.GetWindowDrawList();
        var (seenMin, seenMax) = (outside.GetClipRectMin(), outside.GetClipRectMax());
        if (framed)
        {
            // A narrow one has less room at its sides, or the words in it had to be small.
            // Told how wide it is inside, it can't be turned sideways for the bar that lies over its edge.
            pad = size.X < 290f * S ? MathF.Min(pad, 8f * S) : pad;
            ImGui.SetNextWindowContentSize(new Vector2(MathF.Floor(size.X) - 2f * pad, 0f));
        }

        ImGui.PushStyleColor(ImGuiCol.ChildBg, framed ? Theme.Card : Theme.Card with { W = 0f });
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(pad, 0f));
        ImGui.PushStyleVar(ImGuiStyleVar.ChildBorderSize, framed ? 1f : 0f);
        var drawn = ImGui.BeginChild(id, size, framed, framed ? ImGuiWindowFlags.NoScrollbar : ImGuiWindowFlags.None);
        ImGui.PopStyleVar(2);
        ImGui.PopStyleColor();
        Cards.Push(new OpenCard(0, drawn, null, 0f, seenMin, seenMax, mark, id, Pane: true, framed));
        return drawn;
    }

    public static void EndPane()
    {
        var pane = Cards.Pop();
        var (min, max) = (ImGui.GetWindowPos(), ImGui.GetWindowPos() + ImGui.GetWindowSize());
        if (pane.Drawn)
            SeePage(pane.Id);
        if (pane is { Drawn: true, Framed: true } && ImGui.GetScrollMaxY() > 0f)
            PaneBar(min, max);
        ImGui.EndChild();
        if (pane.Mark != null)
            GuideMarks.Clipped(pane.Mark, min, max, pane.SeenMin, pane.SeenMax);

        // One inside a card of the same name is a part of it: that card marks what is found in it.
        if (pane.Drawn && CardId != pane.Id)
            Search.PaneDone(pane.Id, min, max);
    }

    /// <summary> How far below its upper end the grip of <see cref="PaneBar"/> is held. </summary>
    private static float barHeld;

    /// <summary> The thin bar of a framed pane, over the empty edge at its right: as ImGui's own, but nothing has to make room for it. </summary>
    private static void PaneBar(Vector2 min, Vector2 max)
    {
        var (most, high, end) = (ImGui.GetScrollMaxY(), max.Y - min.Y, 5f * S);
        var way = high - 2f * end;
        var grip = MathF.Min(MathF.Max(way * high / (high + most), 24f * S), way);
        var top = min.Y + end + (way - grip) * Math.Clamp(ImGui.GetScrollY() / most, 0f, 1f);
        ImGui.PushClipRect(min, max, false);

        // It ends where the content does, or it would count as content itself and hold a pane open that got shorter.
        var tall = MathF.Max(MathF.Min(high - 1f, ImGui.GetCursorScreenPos().Y - ImGui.GetStyle().ItemSpacing.Y - min.Y), 1f);
        ImGui.SetCursorScreenPos(new Vector2(max.X - 8f * S, min.Y));
        ImGui.InvisibleButton("##bar", new Vector2(8f * S, tall));
        var (held, mouse) = (ImGui.IsItemActive(), ImGui.GetMousePos().Y);
        if (ImGui.IsItemActivated())
            barHeld = mouse >= top && mouse <= top + grip ? mouse - top : grip * 0.5f;
        if (held && way > grip)
            ImGui.SetScrollY(Math.Clamp((mouse - barHeld - min.Y - end) / (way - grip), 0f, 1f) * most);
        var ink = ImGui.GetColorU32(held ? ImGuiCol.ScrollbarGrabActive : ImGui.IsItemHovered() ? ImGuiCol.ScrollbarGrabHovered : ImGuiCol.ScrollbarGrab);
        ImGui.GetWindowDrawList().AddRectFilled(new Vector2(max.X - 6f * S, top), new Vector2(max.X - 2f * S, top + grip), ink, 2f * S);
        ImGui.PopClipRect();
    }

    /// <summary> One setting on a row: its name on the left, what it does behind a small sign, a switch at the right edge. </summary>
    public static bool SwitchRow(string label, string description, ref bool value, Vector4? colour = null, Vector4? offTint = null)
    {
        ImGui.PushID(label);
        var control = SwitchSize.X;
        var start = RowText(label, description, control, out var end);
        ImGui.SetCursorPos(new Vector2(start.X + ImGui.GetContentRegionAvail().X - control, start.Y));
        var changed = Switch("##switch", ref value, colour, offTint);
        SwitchesSeen?.Add((label, (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f));
        ImGui.SetCursorPos(end);
        ImGui.Dummy(Vector2.Zero);
        ImGui.PopID();
        return changed;
    }

    /// <summary> A number as a slider shows it, for its tooltip: the few printf forms the sliders use. </summary>
    public static string Shown(string format, float value)
    {
        var text = Regex.Replace(format, @"%\.(\d)f", m => value.ToString("F" + m.Groups[1].Value, CultureInfo.InvariantCulture));
        return text.Replace("%%", "%");
    }

    private static readonly Dictionary<string, string> UsualSaid = new();

    private static string UsualWords(string usual)
    {
        if (!UsualSaid.TryGetValue(usual, out var words))
            UsualSaid[usual] = words = $"Right click: back to {usual}.";
        return words;
    }

    /// <summary> For the slider just drawn: hovering says what a right click does, and a right click puts it back to how it comes. </summary>
    public static bool RightClickResets(ref float value, float reset, string format, string? shown = null)
    {
        if (!ImGui.IsItemHovered())
            return false;

        if (HelpLine.On)
            HelpLine.Add(UsualWords(shown ?? Shown(format, reset)));
        else if (!ImGui.IsItemActive())
            Tooltip($"Right click: back to {shown ?? Shown(format, reset)}, as it comes.");
        if (!ImGui.IsMouseClicked(ImGuiMouseButton.Right))
            return false;

        value = reset;
        return true;
    }

    /// <summary> One setting on a row with a slider at the right edge; a right click puts it back to <paramref name="reset"/>. </summary>
    public static bool SliderRow(string label, string description, ref float value, float min, float max, string format, float reset, out bool finished, string? resetShown = null)
    {
        ImGui.PushID(label);
        var control = 190f * S;
        var start = RowText(label, description, control, out var end);
        ImGui.SetCursorPos(new Vector2(start.X + ImGui.GetContentRegionAvail().X - control, start.Y));
        ImGui.SetNextItemWidth(control);
        var before = value;
        var changed = ImGui.SliderFloat("##slider", ref value, min, max, format);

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
        if (RightClickResets(ref value, Math.Clamp(reset, min, max), format, resetShown))
            changed = finished = true;

        ImGui.SetCursorPos(end);
        ImGui.Dummy(Vector2.Zero);
        ImGui.PopID();
        return changed;
    }

    /// <summary> One colour on a row, with a picker at the right edge; a right click puts it back to <paramref name="reset"/>. </summary>
    public static bool ColourRow(string label, string description, ref Vector3 value, Vector3 reset)
    {
        ImGui.PushID(label);
        var control = 190f * S;
        var start = RowText(label, description, control, out var end);
        ImGui.SetCursorPos(new Vector2(start.X + ImGui.GetContentRegionAvail().X - control, start.Y));
        ImGui.SetNextItemWidth(control);
        var changed = ImGui.ColorEdit3("##colour", ref value, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoLabel | ImGuiColorEditFlags.NoOptions);
        if (ImGui.IsItemHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Right))
        {
            value = reset;
            changed = true;
        }

        ImGui.SetCursorPos(end);
        ImGui.Dummy(Vector2.Zero);
        ImGui.PopID();
        return changed;
    }

    /// <summary> One setting on a row with a choice of a few at the right edge. </summary>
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
                // Two may have the same name.
                ImGui.PushID(i);
                if (ImGui.Selectable(choices[i], i == value) && i != value)
                {
                    value = i;
                    changed = true;
                }

                ImGui.PopID();
            }

            ImGui.EndCombo();
        }

        ImGui.SetCursorPos(end);
        ImGui.Dummy(Vector2.Zero);
        ImGui.PopID();
        return changed;
    }

    /// <summary> For the preview's checks only: every card says it is out of view, as when scrolled away. A page must stay as long as it was. </summary>
    internal static bool CardsOutOfView { get; set; }

    /// <summary> For the preview's checks only: while not null, where each scrolling page is, how far it can go, and how long it is. </summary>
    internal static Dictionary<string, (float At, float Most, float Length)>? PagesSeen { get; set; }

    /// <summary> Called at the end of a scrolling page, or of a part of one that scrolls by itself, for <see cref="PagesSeen"/>. </summary>
    internal static void SeePage(string name)
    {
        if (PagesSeen != null)
            PagesSeen[name] = (ImGui.GetScrollY(), ImGui.GetScrollMaxY(), ImGui.GetCursorPosY());
    }

    /// <summary> For the preview's checks only: while not null, every setting row drawn adds its name here, with the list it chooses from when it has one. </summary>
    internal static List<(string Label, string[]? Choices)>? RowsSeen { get; set; }

    /// <summary> For the preview's checks only: while not null, every row with a switch adds its name and where that switch is. </summary>
    internal static List<(string Label, Vector2 At)>? SwitchesSeen { get; set; }

    /// <summary> Set before a row: its setting is not as it comes, so the row has a dot behind its name. </summary>
    internal static bool NotUsual { get; set; }

    /// <summary> The dot behind something the user changed. </summary>
    internal static void ChangedDot(ImDrawListPtr list, Vector2 at) => list.AddCircleFilled(at, 3f * S, Theme.U32(Theme.Pink), 12);

    /// <summary> Draws the left part of a setting row and leaves room for a control this wide on the right. </summary>
    private static Vector2 RowText(string label, string description, float control, out Vector2 end, string[]? choices = null)
    {
        RowsSeen?.Add((label, choices));
        HelpLine.Named(label);
        var start = ImGui.GetCursorPos();
        var from = ImGui.GetCursorScreenPos();
        HelpLine.Row(from, from + new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetFrameHeight()), description);
        var help = !HelpLine.On && description.Length > 0 ? ImGui.GetTextLineHeight() + 6f * S : 0f;
        var sign = help + (NotUsual ? 12f * S : 0f);
        var room = ImGui.GetContentRegionAvail().X - control - 18f * S - sign;
        ImGui.AlignTextToFramePadding();
        ImGui.PushTextWrapPos(start.X + MathF.Max(room, 60f * S));
        ImGui.TextUnformatted(label);
        ImGui.PopTextWrapPos();
        Search.Named(label, description, row: true);
        if (NotUsual)
            ChangedDot(ImGui.GetWindowDrawList(), new Vector2(ImGui.GetItemRectMin().X + ImGui.CalcTextSize(label).X + help + 9f * S, from.Y + ImGui.GetFrameHeight() * 0.5f));
        NotUsual = false;
        if (description.Length > 0 && !HelpLine.On)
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

    /// <summary> Starts a row like the ones above for a control of the caller's own. </summary>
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

    /// <summary> For the preview's checks only: while true, every <see cref="More"/> is open. </summary>
    internal static bool AllMoreOpen { get; set; }

    /// <summary> A small "More" line in a card (or <paramref name="label"/>) that opens the rows few people need; true while open. Click it again to close. </summary>
    public static bool More(string id, ref bool open, string label = "More")
    {
        if (Search.Opens())
            open = true;
        ImGui.PushID(id);
        var min = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var height = ImGui.GetFrameHeight();
        if (ImGui.InvisibleButton("##more", new Vector2(MathF.Max(width, 1f), height)))
            open = !open;
        var hovered = ImGui.IsItemHovered();
        if (hovered)
            Tooltip(open ? "Hides these again." : "Settings few people need.");

        var shown = open || AllMoreOpen;
        var list = ImGui.GetWindowDrawList();
        var middle = min.Y + height * 0.5f;
        var colour = Theme.U32(hovered ? Theme.Text : Theme.Faint);
        IconAt(list, shown ? FontAwesomeIcon.ChevronUp : FontAwesomeIcon.ChevronDown, new Vector2(min.X + 7f * S, middle), colour);
        var text = shown ? "Less" : label;
        var size = ImGui.CalcTextSize(text);
        list.AddText(new Vector2(min.X + 20f * S, middle - size.Y * 0.5f), colour, text);
        ImGui.PopID();
        return shown;
    }

    /// <summary> A thin line between rows inside a card. </summary>
    public static void RowLine()
    {
        var min = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        ImGui.GetWindowDrawList().AddLine(min + new Vector2(0f, 2f * S), min + new Vector2(width, 2f * S), Theme.U32(Theme.Line, 0.7f));
        ImGui.Dummy(new Vector2(width, 5f * S));
    }

    /// <summary> Whether a choice of the last <see cref="Segmented"/> was pressed, the picked one too. </summary>
    internal static bool SegmentPressed { get; private set; }

    /// <summary> As many choices as <see cref="Segmented"/> shows at the most. </summary>
    private const int SegmentedMost = 12;

    /// <summary> A row of choices of which one is picked, shown as one rounded bar. Where names do not fit, the choices not picked show only their icon, with the name on hover. </summary>
    /// With <paramref name="tips"/> it stands in a card, as the parts of a page: each says what it has, and the search finds it.
    public static int Segmented(string id, int selected, ReadOnlySpan<string> labels, ReadOnlySpan<FontAwesomeIcon> icons, ReadOnlySpan<string> tips = default)
    {
        var width = ImGui.GetContentRegionAvail().X;
        var height = ImGui.GetFrameHeight() + 8f * S;
        var min = ImGui.GetCursorScreenPos();
        var list = ImGui.GetWindowDrawList();
        list.AddRectFilled(min, min + new Vector2(width, height), Theme.U32(tips.IsEmpty ? Theme.Card : Theme.Window), height * 0.5f);

        var inset = 3f * S;
        var gap = 7f * S;
        var pad = 12f * S;
        var count = Math.Min(labels.Length, SegmentedMost);
        Span<float> wide = stackalloc float[SegmentedMost];
        Span<byte> shows = stackalloc byte[SegmentedMost];
        const byte Both = 0, Named = 1, Mark = 2;
        var widest = 0f;
        for (var i = 0; i < count; i++)
            widest = MathF.Max(widest, ImGui.CalcTextSize(labels[i]).X + IconSize(icons[i]).X + gap + pad);

        var even = widest <= width / Math.Max(count, 1);
        for (var i = 0; i < count; i++)
            shows[i] = even || i == selected ? Both : Named;
        var total = SegmentWidths(labels, icons, shows, wide, count, gap, pad);
        if (!even && total > width)
        {
            for (var i = 0; i < count; i++)
                shows[i] = i == selected ? Both : Mark;
            total = SegmentWidths(labels, icons, shows, wide, count, gap, pad);
        }

        // Laid out for the one that is lit: one just pressed is lit from the next frame on.
        var picked = selected;
        var from = min.X;
        SegmentPressed = false;
        ImGui.PushID(id);
        for (var i = 0; i < count; i++)
        {
            var each = even ? width / count : wide[i] * width / MathF.Max(total, 1f);
            var segmentMin = new Vector2(from, min.Y);
            from += each;
            ImGui.SetCursorScreenPos(segmentMin);
            if (ImGui.InvisibleButton(labels[i], new Vector2(each, height)))
                (picked, SegmentPressed) = (i, true);
            var hovered = ImGui.IsItemHovered();
            if (i < tips.Length)
                Search.Named(labels[i]);
            if (hovered && i < tips.Length)
                Tooltip(tips[i]);
            else if (hovered && shows[i] == Mark)
                Tooltip(labels[i]);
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

            var middle = segmentMin.Y + height * 0.5f;
            var iconColour = Theme.U32(on ? Theme.Blend(1f - i / (float)Math.Max(1, count - 1)) : Theme.Faint);
            if (shows[i] == Mark)
            {
                IconAt(list, icons[i], new Vector2(segmentMin.X + each * 0.5f, middle), on ? iconColour : Theme.U32(hovered ? Theme.Muted : Theme.Faint));
                continue;
            }

            var withIcon = shows[i] == Both;
            var textSize = ImGui.CalcTextSize(labels[i]);
            var iconWidth = withIcon ? IconSize(icons[i]).X + gap : 0f;
            var x = segmentMin.X + (each - textSize.X - iconWidth) * 0.5f;
            if (withIcon)
                IconAt(list, icons[i], new Vector2(x + (iconWidth - gap) * 0.5f, middle), iconColour);
            list.AddText(new Vector2(MathF.Round(x + iconWidth), middle - textSize.Y * 0.5f), Theme.U32(on ? Theme.Text : Theme.Muted), labels[i]);
        }

        ImGui.PopID();
        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, height));
        return picked;
    }

    /// <summary> How wide <see cref="PickBar"/> is at the least with these names. </summary>
    public static float PickBarWidth(ReadOnlySpan<string> labels, ReadOnlySpan<string> behind = default)
    {
        var width = 0f;
        for (var i = 0; i < labels.Length; i++)
            width += ImGui.CalcTextSize(labels[i]).X + Behind(behind, i) + 18f * S;
        return width;
    }

    /// <summary> The room the quiet words behind a name take. </summary>
    private static float Behind(ReadOnlySpan<string> behind, int i) => i < behind.Length && behind[i].Length > 0 ? ImGui.CalcTextSize(behind[i]).X + 5f * S : 0f;

    /// <summary> A low bar of buttons this wide, of which the one picked is lit. One with a reason in <paramref name="whyNot"/> is dim, says it under the mouse and cannot be pressed;
    /// one marked in <paramref name="dots"/> has a small dot before its name, and what is in <paramref name="behind"/> stands quietly after it. Says which was pressed, -1 for none. </summary>
    public static int PickBar(string id, int selected, ReadOnlySpan<string> labels, float width, ReadOnlySpan<string> whyNot = default, ReadOnlySpan<bool> dots = default, ReadOnlySpan<string> behind = default)
    {
        var (height, inset) = (ImGui.GetFrameHeight(), 2f * S);
        var min = ImGui.GetCursorScreenPos();
        var list = ImGui.GetWindowDrawList();
        list.AddRectFilled(min, min + new Vector2(width, height), Theme.U32(Theme.Window), height * 0.5f);
        list.AddRect(min, min + new Vector2(width, height), Theme.U32(Theme.Line), height * 0.5f, ImDrawFlags.None, S);

        // Names as wide as they need, and what is left shared out.
        var (from, more) = (min.X, (width - PickBarWidth(labels, behind)) / Math.Max(labels.Length, 1));
        var pressed = -1;
        ImGui.PushID(id);
        for (var i = 0; i < labels.Length; i++)
        {
            var size = ImGui.CalcTextSize(labels[i]);
            var after = Behind(behind, i);
            var each = MathF.Max(size.X + after + 18f * S + more, 12f * S);
            var why = i < whyNot.Length ? whyNot[i] : string.Empty;
            ImGui.SetCursorScreenPos(new Vector2(from, min.Y));
            ImGui.PushID(i);
            var clicked = ImGui.InvisibleButton("pick", new Vector2(each, height));
            ImGui.PopID();
            var hovered = ImGui.IsItemHovered();
            if (clicked && why.Length == 0)
                pressed = i;
            if (hovered && why.Length > 0)
                Tooltip(why);

            var (boxMin, boxMax) = (new Vector2(from + inset, min.Y + inset), new Vector2(from + each - inset, min.Y + height - inset));
            var rounding = (boxMax.Y - boxMin.Y) * 0.5f;
            if (i == selected)
            {
                var (colour, faint) = (Theme.Blend(0.5f), why.Length > 0 ? 0.45f : 1f);
                list.AddRectFilled(boxMin, boxMax, Theme.U32(colour, 0.3f * faint), rounding);
                list.AddRect(boxMin, boxMax, Theme.U32(colour, 0.75f * faint), rounding, ImDrawFlags.None, S);
            }
            else if (hovered && why.Length == 0)
            {
                list.AddRectFilled(boxMin, boxMax, Theme.U32(Theme.RaisedHover, 0.5f), rounding);
            }

            var dot = i < dots.Length && dots[i] ? 9f * S : 0f;
            var name = Fit(labels[i], each - 10f * S - dot - after);
            var x = MathF.Round(from + (each - ImGui.CalcTextSize(name).X - dot - after) * 0.5f);
            if (dot > 0f)
                list.AddCircleFilled(new Vector2(x + 2.5f * S, min.Y + height * 0.5f), 2.5f * S, Theme.U32(Theme.Good), 12);
            var ink = why.Length > 0 ? Theme.U32(Theme.Faint, 0.6f) : Theme.U32(i == selected ? Theme.Text : Theme.Muted);
            list.AddText(new Vector2(x + dot, MathF.Round(min.Y + (height - size.Y) * 0.5f)), ink, name);
            if (after > 0f)
                list.AddText(new Vector2(MathF.Round(x + dot + ImGui.CalcTextSize(name).X + 5f * S), MathF.Round(min.Y + (height - size.Y) * 0.5f)), Theme.U32(i == selected ? Theme.Muted : Theme.Faint), behind[i]);
            from += each;
        }

        ImGui.PopID();
        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, height));
        return pressed;
    }

    /// <summary> Where the lit part of <see cref="RoleBar"/> is on its way to its place, and the frame it was drawn in last. </summary>
    private static (uint Id, float From, float Wide, int Frame) roleGlide;

    /// <summary> A role's colour, by its place in <see cref="RoleBar"/>: giving is blue, receiving is pink, both is the purple they mix to, and just touching stays quiet. </summary>
    public static Vector4 RoleColour(int role) => role switch
    {
        0 => Vector4.Lerp(Theme.Muted, Theme.Text, 0.35f),
        1 => Theme.Blue,
        2 => Theme.Pink,
        _ => Vector4.Lerp(Theme.Blend(0.5f), Theme.Lilac, 0.6f),
    };

    /// <summary> The plugin's main choice, Just touch, Giver, Receiver or Both: larger than other groups, the picked one glowing in its own colour.
    /// "first" is the role whose colour the first choice has; "locked" is a choice that cannot be picked yet, shown faint. </summary>
    public static int RoleBar(string id, int selected, ReadOnlySpan<string> labels, ReadOnlySpan<FontAwesomeIcon> icons, int first = 0, int locked = -1, string lockedTip = "",
        (string Label, string Hint)[][]? behind = null)
    {
        var width = ImGui.GetContentRegionAvail().X;
        var height = MathF.Round(ImGui.GetFrameHeight() + 15f * S);
        var min = ImGui.GetCursorScreenPos();
        var list = ImGui.GetWindowDrawList();
        var (inset, gap, pad) = (4f * S, 7f * S, 14f * S);
        list.AddRectFilled(min, min + new Vector2(width, height), Theme.U32(Theme.Window), height * 0.5f);
        list.AddRect(min, min + new Vector2(width, height), Theme.U32(Theme.Line), height * 0.5f, ImDrawFlags.None, S);

        // Every choice with its icon; in a narrow window only the picked one keeps it.
        Span<float> wide = stackalloc float[4];
        Span<byte> shows = stackalloc byte[4];
        shows.Clear();
        var total = SegmentWidths(labels, icons, shows, wide, labels.Length, gap, pad);
        if (total > width - inset * 2f)
        {
            for (var i = 0; i < labels.Length; i++)
                shows[i] = (byte)(i == selected ? 0 : 1);
            total = SegmentWidths(labels, icons, shows, wide, labels.Length, gap, pad);
        }

        var stretch = (width - inset * 2f) / total;
        ImGui.PushID(id);
        var from = min.X + inset;
        var hoveredAt = -1;
        Span<float> starts = stackalloc float[4];
        for (var i = 0; i < labels.Length; i++)
        {
            wide[i] *= stretch;
            starts[i] = from;
            ImGui.SetCursorScreenPos(new Vector2(from, min.Y));
            if (ImGui.InvisibleButton(labels[i], new Vector2(wide[i], height)) && i != locked)
                selected = i;
            Search.Named(labels[i]);

            // What only shows once this one is picked is found here until then: the search marks the choice it is behind.
            if (behind != null && i != selected && i < behind.Length)
            {
                foreach (var (label, hint) in behind[i])
                    Search.Named(label, hint);
            }

            if (ImGui.IsItemHovered())
            {
                if (i != locked)
                    hoveredAt = i;
                else if (lockedTip.Length > 0)
                    Tooltip(lockedTip);
            }

            from += wide[i];
        }

        if (selected >= 0)
        {
            var (glideFrom, glideWide) = Glide(ImGui.GetID("glide"), starts[selected], wide[selected]);
            DrawRole(list, new Vector2(glideFrom, min.Y + inset), new Vector2(glideFrom + glideWide, min.Y + height - inset), RoleColour(first + selected));
        }

        for (var i = 0; i < labels.Length; i++)
        {
            var (on, hovered) = (i == selected, i == hoveredAt);
            var middle = min.Y + height * 0.5f;
            if (hovered && !on)
                list.AddRectFilled(new Vector2(starts[i], min.Y + inset), new Vector2(starts[i] + wide[i], min.Y + height - inset), Theme.U32(Theme.Raised, 0.7f), height * 0.5f);

            var textSize = ImGui.CalcTextSize(labels[i]);
            var iconWidth = shows[i] == 0 ? IconSize(icons[i]).X + gap : 0f;
            var x = starts[i] + (wide[i] - textSize.X - iconWidth) * 0.5f;
            if (iconWidth > 0f)
                IconAt(list, icons[i], new Vector2(x + (iconWidth - gap) * 0.5f, middle), Theme.U32(on ? Theme.Text : RoleColour(first + i), i == locked ? 0.35f : on || hovered ? 1f : 0.7f));
            list.AddText(new Vector2(MathF.Round(x + iconWidth), MathF.Round(middle - textSize.Y * 0.5f)), Theme.U32(i == locked ? Theme.Faint : on || hovered ? Theme.Text : Theme.Muted), labels[i]);
        }

        ImGui.PopID();
        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, height));
        return selected;
    }

    /// <summary> Slides the lit part to its new place. One that was not on screen in the last frame starts there at once. </summary>
    private static (float From, float Wide) Glide(uint id, float from, float wide)
    {
        var frame = ImGui.GetFrameCount();
        var going = roleGlide.Id == id && frame - roleGlide.Frame == 1 && MathF.Abs(roleGlide.From - from) > 0.5f;
        var share = going ? 1f - MathF.Exp(-16f * Math.Clamp(ImGui.GetIO().DeltaTime, 0f, 0.1f)) : 1f;
        roleGlide = (id, going ? roleGlide.From + (from - roleGlide.From) * share : from, going ? roleGlide.Wide + (wide - roleGlide.Wide) * share : wide, frame);
        return (roleGlide.From, roleGlide.Wide);
    }

    /// <summary> The picked role: a bright edge, a fill that is lighter on the left, and a soft glow that breathes. </summary>
    private static void DrawRole(ImDrawListPtr list, Vector2 min, Vector2 max, Vector4 colour)
    {
        var breath = 0.5f + 0.5f * MathF.Sin((float)(ImGui.GetTime() * Math.PI * 0.6));
        (min, max) = (new Vector2(MathF.Round(min.X), min.Y), new Vector2(MathF.Round(max.X), max.Y));
        var rounding = (max.Y - min.Y) * 0.5f;
        for (var k = 4; k >= 1; k--)
        {
            var spread = new Vector2(k * 1.3f * S);
            list.AddRect(min - spread, max + spread, Theme.U32(colour, (0.12f + 0.1f * breath) * (5 - k) / 4f), rounding + spread.X, ImDrawFlags.None, 2f * S);
        }

        if (ImGui.GetStyle().Alpha < 1f)
        {
            // Greyed: one piece, as overlapping see-through ones would show.
            list.AddRectFilled(min, max, Theme.U32(Shade(0.46f)), rounding);
        }
        else
        {
            // Round ends in one colour each, and the middle running from the one to the other.
            var (left, right) = (Theme.U32(Shade(0.62f)), Theme.U32(Shade(0.3f)));
            var radius = MathF.Floor(rounding);
            list.AddCircleFilled(new Vector2(min.X + radius, (min.Y + max.Y) * 0.5f), rounding, left, 32);
            list.AddCircleFilled(new Vector2(max.X - radius, (min.Y + max.Y) * 0.5f), rounding, right, 32);
            list.AddRectFilledMultiColor(new Vector2(min.X + radius, min.Y), new Vector2(max.X - radius, max.Y), left, right, right, left);
        }

        list.AddRect(min, max, Theme.U32(colour), rounding, ImDrawFlags.None, 1.8f * S);

        Vector4 Shade(float share) => Vector4.Lerp(Theme.Window with { W = 1f }, colour, share);
    }

    /// <summary> How wide each choice of <see cref="Segmented"/> is with its icon and name (0), its name (1) or its icon (2); the sum. </summary>
    private static float SegmentWidths(ReadOnlySpan<string> labels, ReadOnlySpan<FontAwesomeIcon> icons, ReadOnlySpan<byte> how, Span<float> into, int count, float gap, float pad)
    {
        var sum = 0f;
        for (var i = 0; i < count; i++)
        {
            into[i] = how[i] switch
            {
                0 => ImGui.CalcTextSize(labels[i]).X + IconSize(icons[i]).X + gap + pad,
                1 => ImGui.CalcTextSize(labels[i]).X + pad,
                _ => IconSize(icons[i]).X + pad * 1.5f,
            };
            sum += into[i];
        }

        return sum;
    }

    /// <summary> How far each <see cref="StageBar"/> is filled on its way to the picked stage, from its left, and the frame it was drawn in last. </summary>
    private static readonly Dictionary<uint, (float To, int Frame)> StageGlides = new();

    /// <summary> Of the bar drawn last: the stage the mouse is over and the one that was clicked, also when it was the picked one; -1 for none. And how many stages it is filled over. </summary>
    private static int stageOver, stagePressed;
    private static float stageFilled;

    /// <summary> For the offline checks: the middle of each stage as last drawn. </summary>
    internal static readonly List<Vector2> StagesSeen = [];

    /// <summary> Whether every stage has room for its icon beside its name in a bar this wide. Of bars under each other either all have their icons or none. </summary>
    public static bool StageFits(ReadOnlySpan<string> labels, ReadOnlySpan<FontAwesomeIcon> icons, float width)
    {
        var each = (width - 8f * S) / labels.Length;
        for (var i = 0; i < labels.Length; i++)
        {
            if (ImGui.CalcTextSize(labels[i]).X + IconSize(icons[i]).X + 19f * S > each)
                return false;
        }

        return true;
    }

    /// <summary> Names in a <see cref="StageBar"/> smaller than this, against other words, are harder to read. </summary>
    private const float WellRead = 0.76f;

    /// <summary> How large the names in a bar this wide are, against other words, so that the longest fits its stop: 1 where they all do. A <see cref="StageBar"/> takes it as its "words".
    /// They stand closer together before they get smaller than can be read well. </summary>
    public static float StageWords(ReadOnlySpan<string> labels, float width)
    {
        var (each, widest) = ((width - 8f * S) / labels.Length, 1f);
        foreach (var label in labels)
            widest = MathF.Max(widest, ImGui.CalcTextSize(label).X);
        var words = MathF.Min(1f, (each - 9f * S) / widest);
        return words >= WellRead ? words : MathF.Min(WellRead, (each - 4f * S) / widest);
    }

    /// <summary> Stages that each add to the one before, in a bar filled up to the picked one, from blue to pink; the first is off and quiet. The mouse over one shows how far it would fill.
    /// From "locked" on none can be picked, and none at all while "still". "tips" false: what each does is said beside the bar. "offFirst" false: the first is a stage as the others are. </summary>
    public static int StageBar(string id, int selected, ReadOnlySpan<string> labels, ReadOnlySpan<FontAwesomeIcon> icons, ReadOnlySpan<string> hints, int locked = -1, string lockedTip = "", int asks = -1,
        bool still = false, bool tips = true, float tall = 0f, float words = 1f, bool offFirst = true, ReadOnlySpan<string> found = default)
    {
        bool Locked(int stage) => still || locked >= 0 && stage >= locked;
        var width = ImGui.GetContentRegionAvail().X;
        var height = MathF.Round(tall > 0f ? tall * S : ImGui.GetFrameHeight() + 15f * S);
        var min = ImGui.GetCursorScreenPos();
        var list = ImGui.GetWindowDrawList();
        var (inset, gap) = (4f * S, 7f * S);
        var (low, high) = (min.Y + inset, min.Y + height - inset);
        var from = min.X + inset;
        var each = (width - inset * 2f) / labels.Length;
        var last = labels.Length - 1;
        list.AddRectFilled(min, min + new Vector2(width, height), Theme.U32(Theme.Window), height * 0.5f);
        list.AddRect(min, min + new Vector2(width, height), Theme.U32(Theme.Line), height * 0.5f, ImDrawFlags.None, S);

        ImGui.PushID(id);
        StagesSeen.Clear();
        var (hoveredAt, roomy) = (-1, icons.Length > 0 && StageFits(labels, icons, width));
        stagePressed = -1;
        for (var i = 0; i < labels.Length; i++)
        {
            ImGui.SetCursorScreenPos(new Vector2(from + each * i, min.Y));
            if (ImGui.InvisibleButton(labels[i], new Vector2(each, height)) && !Locked(i))
                selected = stagePressed = i;
            // Under a title of its own that title is what is found. Where shorter names stand on it, the search knows them by those in "found".
            if (tips)
                Search.Named(found.IsEmpty ? labels[i] : found[i], hints[i]);
            if (ImGui.IsItemHovered())
                hoveredAt = i;
            StagesSeen.Add(new Vector2(from + each * (i + 0.5f), min.Y + height * 0.5f));
        }

        stageOver = hoveredAt;
        var glideId = ImGui.GetID("glide");
        ImGui.PopID();

        var frame = ImGui.GetFrameCount();
        var to = from + each * (selected + 1);
        if (StageGlides.TryGetValue(glideId, out var was) && frame - was.Frame == 1 && MathF.Abs(from + was.To - to) > 0.5f)
            to = from + was.To + (to - from - was.To) * (1f - MathF.Exp(-11f * Math.Clamp(ImGui.GetIO().DeltaTime, 0f, 0.1f)));
        if (StageGlides.Count > 32)
            StageGlides.Clear();
        StageGlides[glideId] = (to - from, frame);

        // One that is asked about before it is picked shows so too, a little brighter.
        var ahead = asks > selected ? asks : !Locked(hoveredAt) ? hoveredAt : -1;
        if (ahead > selected)
            GradientFill(list, new Vector2(from, low), new Vector2(from + each * (ahead + 1), high), StartAt(1f), EndAt(ahead), ahead == asks ? 0.3f : 0.16f);

        // The filled part, with its colours coming up as it leaves the first stage.
        var stage = (to - from) / each - 1f;
        stageFilled = stage + 1f;
        var (fillMin, fillMax) = (new Vector2(from, low), new Vector2(MathF.Round(to), high));
        var (start, end) = (StartAt(stage), EndAt(stage));
        var breath = 0.5f + 0.5f * MathF.Sin((float)(ImGui.GetTime() * Math.PI * 0.6));
        var rounding = (high - low) * 0.5f;
        // With -1 none is picked. On its way from there to the first it shows once there is room for its round ends.
        var fills = fillMax.X - fillMin.X >= fillMax.Y - fillMin.Y;
        for (var k = 4; k >= 1 && fills; k--)
        {
            var spread = new Vector2(k * 1.3f * S);
            var glow = (0.1f + 0.1f * breath) * (5 - k) / 4f * Math.Clamp(0.35f + stage, 0f, 1f);
            GradientFrame(list, fillMin - spread, fillMax + spread, rounding + spread.X - S - 0.5f, 2f * S, start with { W = glow * 0.5f }, end with { W = glow });
        }

        if (fills)
            GradientFill(list, fillMin, fillMax, Shade(start, 0.4f), Shade(end, 0.62f));
        if (fills && !still)
            Sweep(list, fillMin, fillMax, Math.Clamp(stage, 0f, 1f));

        // The picked stage lies on the filled part as a lighter piece, a little wider where the names have hardly any room.
        var inner = new Vector2(words < WellRead ? S : 3f * S, 3f * S);
        var (pieceMin, pieceMax) = (new Vector2(MathF.Round(to - each), low) + inner, fillMax - inner);
        var piece = (pieceMax.Y - pieceMin.Y) * 0.5f;
        if (stage > (offFirst ? 0.02f : -0.4f))
        {
            list.AddRectFilled(pieceMin, pieceMax, Theme.U32(end, 0.42f), piece);
            list.AddRect(pieceMin, pieceMax, Theme.U32(Vector4.Lerp(end, Theme.Text, 0.45f), 0.5f), piece, ImDrawFlags.None, S);
        }

        // As round as the middle of its own line, less half a pixel: two corners that meet in one point leave a spike there.
        if (fills)
            GradientFrame(list, fillMin, fillMax, rounding - 0.9f * S - 0.5f, 1.8f * S, start, end);

        for (var i = 0; i < labels.Length; i++)
        {
            var (on, hovered, passed) = (i == selected, i == hoveredAt && !Locked(i), i < selected);
            var middle = min.Y + height * 0.5f;
            if (i > 0 && i != selected && i != selected + 1)
            {
                var tick = MathF.Round(from + each * i);
                list.AddLine(new Vector2(tick, middle - 6f * S), new Vector2(tick, middle + 6f * S), passed ? Theme.U32(Theme.Text, 0.25f) : Theme.U32(Theme.Line), S);
            }

            var text = ImGui.CalcTextSize(labels[i]) * words;
            var iconWidth = roomy ? IconSize(icons[i]).X + gap : 0f;
            var x = from + each * i + (each - text.X - iconWidth) * 0.5f;
            if (roomy)
                IconAt(list, icons[i], new Vector2(x + (iconWidth - gap) * 0.5f, middle), on || passed ? Theme.U32(Theme.Text, on || hovered ? 1f : 0.75f) : Theme.U32(EndAt(i), Locked(i) ? 0.3f : hovered ? 1f : 0.7f));
            list.AddText(ImGui.GetFont(), ImGui.GetFontSize() * words, new Vector2(MathF.Round(x + iconWidth), MathF.Round(middle - text.Y * 0.5f)),
                on || hovered || i == asks ? Theme.U32(Theme.Text) : passed ? Theme.U32(Theme.Text, 0.75f) : Theme.U32(Locked(i) ? Theme.Faint : Theme.Muted), labels[i]);
        }

        if (tips && hoveredAt >= 0 && hoveredAt != selected && hoveredAt != asks && hints[hoveredAt].Length > 0)
            Tooltip(Locked(hoveredAt) && lockedTip.Length > 0 ? lockedTip : hints[hoveredAt]);

        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, height));
        return selected;

        Vector4 StartAt(float at) => Vector4.Lerp(Theme.Muted, Theme.Blue, offFirst ? Math.Clamp(at, 0f, 1f) : 1f);
        Vector4 EndAt(float at) => Vector4.Lerp(Theme.Muted, Between(MathF.Max(at, 0f) / MathF.Max(last, 1)), offFirst ? Math.Clamp(at, 0f, 1f) : 1f);

        // From blue to pink by way of the purple of Both, as straight between the two it turns gray.
        static Vector4 Between(float share) => share < 0.5f ? Vector4.Lerp(Theme.Blue, RoleColour(3), Math.Clamp(share * 2f, 0f, 1f)) : Vector4.Lerp(RoleColour(3), Theme.Pink, Math.Clamp(share * 2f - 1f, 0f, 1f));
        static Vector4 Shade(Vector4 colour, float share) => Vector4.Lerp(Theme.Window with { W = 1f }, colour, share);
    }

    /// <summary> For the offline checks: while not null, every <see cref="StageRow"/> drawn: the middle of each stop, the picked one, how far it is filled, and the words at its right. </summary>
    internal static List<(string Id, Vector2[] At, int Picked, float Filled, string Words, bool Still)>? StageRowsSeen { get; set; }

    /// <summary> A <see cref="StageBar"/> under its title, with what the picked stop means at the right, or the one under the mouse. Says which was pressed, the picked one too; -1 for none.
    /// "still" is why none can be picked now, and the whole is dim then; with "keeps" that is only said under the mouse. "quiet": so is what a stop means, in a narrow place. </summary>
    public static int StageRow(string id, string title, string help, int selected, ReadOnlySpan<string> labels, ReadOnlySpan<FontAwesomeIcon> icons, ReadOnlySpan<string> hints, int locked = -1, string lockedTip = "",
        string still = "", bool keeps = false, float tall = 0f, float size = 1f, bool quiet = false)
    {
        var (min, line, width) = (ImGui.GetCursorScreenPos(), ImGui.GetTextLineHeight(), ImGui.GetContentRegionAvail().X);
        var list = ImGui.GetWindowDrawList();
        var off = still.Length > 0;
        ImGui.Dummy(new Vector2(width, line));
        Search.Named(title, help);
        var overLine = ImGui.IsItemHovered();
        list.AddText(min, Theme.U32(Theme.Text, off ? 0.6f : 1f), title);

        ImGui.SetCursorScreenPos(new Vector2(min.X, min.Y + line + (tall > 0f ? 2f : 4f) * S));
        if (off)
            ImGui.PushStyleVar(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * 0.4f);
        StageBar(id, selected, labels, icons, hints, locked, still: off, tips: false, tall: tall, words: size);
        if (off)
            ImGui.PopStyleVar();

        // Too long for a narrow window: cut, and whole under the mouse.
        var (over, pressed) = (stageOver, stagePressed);
        var words = off && !(keeps && over < 0) ? still : over < 0 ? hints[selected] : locked >= 0 && over >= locked ? lockedTip : hints[over];
        var room = width - ImGui.CalcTextSize(title).X - 14f * S;
        var shown = quiet ? string.Empty : Fit(words, room);
        list.AddText(new Vector2(MathF.Round(min.X + width - ImGui.CalcTextSize(shown).X), min.Y), Theme.U32(over >= 0 && over != selected && !off ? Theme.Text : Theme.Muted, off ? 0.75f : 1f), shown);
        if (!ReferenceEquals(shown, words) && (over >= 0 || overLine))
            Tooltip(words);
        StageRowsSeen?.Add((id, [.. StagesSeen], selected, stageFilled, quiet ? words : shown, off));
        return pressed;
    }

    /// <summary> A light that passes over a filled bar now and then, from left to right. </summary>
    private static void Sweep(ImDrawListPtr list, Vector2 min, Vector2 max, float strength)
    {
        const double every = 4.2, takes = 1.3;
        var at = (float)(ImGui.GetTime() % every / takes);
        if (at >= 1f || strength <= 0f)
            return;

        // It comes up and goes away again on its way, so it has no edge at the round ends.
        strength *= MathF.Sin(at * MathF.PI);
        var (half, round) = (26f * S, (max.Y - min.Y) * 0.25f);
        var middle = min.X - half + (max.X - min.X + half * 2f) * at;
        var (light, none) = (Theme.U32(Theme.Text, 0.2f * strength), Theme.U32(Theme.Text, 0f));
        var (low, high) = (min.Y + 2f * S, max.Y - 2f * S);
        list.PushClipRect(new Vector2(min.X + round, low), new Vector2(max.X - round, high), true);
        list.AddRectFilledMultiColor(new Vector2(middle - half, low), new Vector2(middle, high), none, light, light, none);
        list.AddRectFilledMultiColor(new Vector2(middle, low), new Vector2(middle + half, high), light, none, none, light);
        list.PopClipRect();
    }

    /// <summary> A filled shape with round ends that runs from one colour on the left to another on the right. </summary>
    private static unsafe void GradientFill(ImDrawListPtr list, Vector2 min, Vector2 max, Vector4 left, Vector4 right, float alpha = 1f)
    {
        var first = list.VtxBuffer.Size;
        list.AddRectFilled(min, max, Theme.U32(Vector4.One, alpha), (max.Y - min.Y) * 0.5f);
        for (var i = first; i < list.VtxBuffer.Size; i++)
        {
            ref var corner = ref list.VtxBuffer.Data[i];
            var share = Math.Clamp((corner.Pos.X - min.X) / MathF.Max(max.X - min.X, 1f), 0f, 1f);
            corner.Col = ImGui.ColorConvertFloat4ToU32(Vector4.Lerp(left, right, share) with { W = 0f }) & 0x00FFFFFF | corner.Col & 0xFF000000;
        }
    }

    /// <summary> How wide <see cref="ChoicePill"/> is with these parts. </summary>
    public static float ChoicePillWidth(ReadOnlySpan<string> labels)
    {
        var width = 0f;
        foreach (var label in labels)
            width += PillPart(label);
        return width + 2f * PillInset * S;
    }

    /// <summary> The icons' size against usual, the room each gets whatever its shape, and the room round the lit part. </summary>
    private const float PillIcon = 0.8f, PillIconRoom = 16f, PillInset = 3f;

    private static float PillPart(string label) => ImGui.CalcTextSize(label).X + (PillIconRoom + 4f + 18f) * S;

    /// <summary> A small group of which one is picked: the picked one is lit. Returns the one picked now. </summary>
    public static int ChoicePill(string id, int selected, ReadOnlySpan<string> labels, ReadOnlySpan<FontAwesomeIcon> icons, Vector4 colour, string? tooltip = null)
    {
        var box = ImGui.GetFrameHeight();
        var height = MathF.Min(box, 26f * S);
        var size = new Vector2(ChoicePillWidth(labels), height);
        var corner = ImGui.GetCursorScreenPos();
        var min = corner + new Vector2(0f, MathF.Round((box - height) * 0.5f));
        var list = ImGui.GetWindowDrawList();
        var inset = PillInset * S;
        list.AddRectFilled(min, min + size, Theme.U32(Theme.Window), height * 0.5f);
        list.AddRect(min, min + size, Theme.U32(Theme.Line), height * 0.5f, ImDrawFlags.None, S);

        ImGui.PushID(id);
        var from = min.X + inset;
        var (anyHovered, wasOn) = (false, true);
        for (var i = 0; i < labels.Length; i++)
        {
            var each = PillPart(labels[i]);
            ImGui.SetCursorScreenPos(new Vector2(from, corner.Y));
            if (ImGui.InvisibleButton(labels[i], new Vector2(each, box)))
                selected = i;
            var hovered = ImGui.IsItemHovered();
            anyHovered |= ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled);
            var on = i == selected;

            var partMin = new Vector2(from + S, min.Y + inset);
            var partMax = new Vector2(from + each - S, min.Y + height - inset);
            var rounding = (partMax.Y - partMin.Y) * 0.5f;
            if (on)
            {
                list.AddRectFilled(partMin, partMax, Theme.U32(colour, hovered ? 0.42f : 0.3f), rounding);
                list.AddRect(partMin, partMax, Theme.U32(colour, 0.75f), rounding, ImDrawFlags.None, S);
                Glow(list, partMin, partMax, rounding, colour, 0.4f, 2);
            }
            else if (hovered)
            {
                list.AddRectFilled(partMin, partMax, Theme.U32(Theme.RaisedHover), rounding);
            }

            // A thin line between two that are both off: a lit one stands out by itself.
            if (i > 0 && !on && !wasOn)
                list.AddLine(new Vector2(from, partMin.Y + 4f * S), new Vector2(from, partMax.Y - 4f * S), Theme.U32(Theme.Line), S);
            wasOn = on;

            var middle = min.Y + height * 0.5f;
            var x = from + 9f * S;
            IconAt(list, icons[i], new Vector2(x + PillIconRoom * 0.5f * S, middle), Theme.U32(on ? colour : hovered ? Theme.Muted : Theme.Faint), PillIcon);
            list.AddText(new Vector2(MathF.Round(x + (PillIconRoom + 4f) * S), MathF.Round(middle - ImGui.GetTextLineHeight() * 0.5f)), Theme.U32(on || hovered ? Theme.Text : Theme.Muted), labels[i]);
            from += each;
        }

        ImGui.PopID();
        ImGui.SetCursorScreenPos(corner);
        ImGui.Dummy(new Vector2(size.X, box));
        if (tooltip != null && anyHovered)
            Tooltip(tooltip);
        return selected;
    }

    /// <summary> Tiles side by side across the room there is: where the first begins and how large each is. </summary>
    public readonly record struct TileRow(Vector2 Min, Vector2 Size, float Gap, bool Side = false)
    {
        public Vector2 At(int place) => new(MathF.Round(Min.X + place * (Size.X + Gap)), Min.Y);
    }

    /// <summary> Room for this many tiles side by side: low ones with the icon beside the name, or with <paramref name="side"/> small ones
    /// with the icon at the left and the words under the name. </summary>
    public static TileRow BeginTiles(int count, bool side = false)
    {
        var gap = (side ? 6f : 8f) * S;
        var height = side ? ImGui.GetTextLineHeight() * 2f + 12f * S : ImGui.GetFrameHeight() + 6f * S;
        return new TileRow(ImGui.GetCursorScreenPos(), new Vector2((ImGui.GetContentRegionAvail().X - gap * (count - 1)) / count, height), gap, side);
    }

    /// <summary> Goes on below a row of tiles. </summary>
    public static void EndTiles(in TileRow row)
    {
        ImGui.SetCursorScreenPos(row.Min);
        ImGui.Dummy(new Vector2(ImGui.GetContentRegionAvail().X, row.Size.Y));
    }

    /// <summary> One bar across the room there is, for a row of which a single one is picked: unlike tiles its parts are joined, so it reads as one choice. </summary>
    public static TileRow BeginChoice(int count, float width = 0f)
    {
        var min = ImGui.GetCursorScreenPos();
        var size = new Vector2(width > 0f ? width : ImGui.GetContentRegionAvail().X, MathF.Round(ImGui.GetFrameHeight() + 4f * S));
        var list = ImGui.GetWindowDrawList();
        list.AddRectFilled(min, min + size, Theme.U32(Theme.Window), size.Y * 0.5f);
        list.AddRect(min, min + size, Theme.U32(Theme.Line), size.Y * 0.5f, ImDrawFlags.None, S);
        return new TileRow(min, new Vector2((size.X - 2f * PillInset * S) / count, size.Y), 0f);
    }

    /// <summary> Where a part of a choice bar begins: the parts lie inside the bar's edge. </summary>
    public static Vector2 ChoiceAt(in TileRow row, int place) => row.At(place) + new Vector2(PillInset * S, 0f);

    /// <summary> One part of a choice bar: icon and name, lit when it is the picked one; true when clicked. End the bar with EndTiles.
    /// "may": it can be picked, else it is dim. "sign" is the size of the icon against usual. </summary>
    public static bool Choice(in TileRow row, int place, FontAwesomeIcon icon, string name, int picked, Vector4 colour, bool may = true, float sign = 1f)
    {
        var inset = PillInset * S;
        var from = ChoiceAt(row, place);
        ImGui.SetCursorScreenPos(from);
        ImGui.BeginDisabled(!may);
        var clicked = ImGui.InvisibleButton(name, row.Size);
        ImGui.EndDisabled();
        var (hovered, strength) = (may && ImGui.IsItemHovered(), may ? 1f : 0.45f);
        Search.Named(name);
        if (hovered)
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);

        var list = ImGui.GetWindowDrawList();
        var on = place == picked;
        var partMin = new Vector2(from.X + S, from.Y + inset);
        var partMax = new Vector2(from.X + row.Size.X - S, from.Y + row.Size.Y - inset);
        var rounding = (partMax.Y - partMin.Y) * 0.5f;
        if (on)
        {
            list.AddRectFilled(partMin, partMax, Theme.U32(colour, (hovered ? 0.42f : 0.3f) * strength), rounding);
            list.AddRect(partMin, partMax, Theme.U32(colour, 0.75f * strength), rounding, ImDrawFlags.None, S);
            Glow(list, partMin, partMax, rounding, colour, 0.4f * strength, 2);
        }
        else if (hovered)
        {
            list.AddRectFilled(partMin, partMax, Theme.U32(Theme.RaisedHover), rounding);
        }

        // A thin line between two that are both off: a lit one stands out by itself.
        if (place > 0 && !on && place - 1 != picked)
            list.AddLine(new Vector2(from.X, partMin.Y + 4f * S), new Vector2(from.X, partMax.Y - 4f * S), Theme.U32(Theme.Line), S);

        var gap = 7f * sign * S;
        var iconWidth = IconSize(icon).X * sign + gap;
        var left = from.X + (row.Size.X - iconWidth - ImGui.CalcTextSize(name).X) * 0.5f;
        IconAt(list, icon, new Vector2(left + (iconWidth - gap) * 0.5f, from.Y + row.Size.Y * 0.5f), Theme.U32(on ? colour : hovered ? Theme.Muted : Theme.Faint, strength), sign);
        list.AddText(new Vector2(MathF.Round(left + iconWidth), MathF.Round(from.Y + (row.Size.Y - ImGui.GetTextLineHeight()) * 0.5f)), Theme.U32(on || hovered ? Theme.Text : Theme.Muted, strength), name);
        return clicked;
    }

    /// <summary> One tile: an icon and a name, on a small one a few words under it, lit in its colour while on; true when clicked.
    /// <paramref name="keep"/> is room kept free at the right of a small tile, for a button that lies on it. </summary>
    public static bool Tile(in TileRow row, int place, FontAwesomeIcon icon, string name, string words, bool on, Vector4 colour, Vector4? wordsColour = null, float keep = 0f)
    {
        var (from, size) = (row.At(place), row.Size);
        ImGui.SetCursorScreenPos(from);
        var clicked = ImGui.InvisibleButton(name, size);
        var hovered = ImGui.IsItemHovered();
        if (hovered)
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);

        var list = ImGui.GetWindowDrawList();
        var rounding = 9f * S;
        list.AddRectFilled(from, from + size, Theme.U32(on ? Vector4.Lerp(Theme.Card, colour, 0.2f) : hovered ? Theme.Raised : Theme.Window), rounding);
        list.AddRect(from, from + size, Theme.U32(on ? colour : hovered ? Theme.Muted : Theme.Line), rounding, ImDrawFlags.None, (on ? 1.6f : 1f) * S);
        if (on)
            Glow(list, from, from + size, rounding, colour, 0.7f, 3);

        var iconInk = Theme.U32(on ? colour : hovered ? Theme.Muted : Theme.Faint);
        var nameInk = Theme.U32(on || hovered ? Theme.Text : Theme.Muted);
        var line = ImGui.GetTextLineHeight();
        if (row.Side)
        {
            var iconRoom = 20f * S;
            var textLeft = MathF.Round(from.X + 9f * S + iconRoom + 6f * S);
            var textTop = MathF.Round(from.Y + (size.Y - line * 2f - 1f * S) * 0.5f);
            IconAt(list, icon, new Vector2(from.X + 9f * S + iconRoom * 0.5f, from.Y + size.Y * 0.5f), iconInk, 1.1f);
            list.PushClipRect(new Vector2(textLeft, from.Y), new Vector2(from.X + size.X - 5f * S - keep, from.Y + size.Y), true);
            list.AddText(new Vector2(textLeft, textTop), nameInk, name);
            list.AddText(new Vector2(textLeft, textTop + line + 1f * S), Theme.U32(wordsColour ?? (on ? Theme.Muted : Theme.Faint)), words);
            list.PopClipRect();
            return clicked;
        }

        var iconWidth = IconSize(icon).X + 7f * S;
        var left = from.X + (size.X - iconWidth - ImGui.CalcTextSize(name).X) * 0.5f;
        IconAt(list, icon, new Vector2(left + (iconWidth - 7f * S) * 0.5f, from.Y + size.Y * 0.5f), iconInk);
        list.AddText(new Vector2(MathF.Round(left + iconWidth), MathF.Round(from.Y + (size.Y - line) * 0.5f)), nameInk, name);
        return clicked;
    }

    /// <summary> For the preview's checks only: while not null, every tile that opens a page adds what it showed. </summary>
    internal static List<(string Name, string Words, bool? On, bool Changed, Vector2 At, Vector2 SwitchAt)>? TopicTilesSeen { get; set; }

    /// <summary> A tile that opens a page: its name, in a few words how it stands, an arrow, a dot when something on its page was changed, and the page's own switch when it has one.
    /// Without a "page" all of it is a switch, and it has no arrow. Says whether the page was asked for, and whether the switch was pressed. </summary>
    public static (bool Opens, bool Flips) TopicTile(in TileRow row, int place, FontAwesomeIcon icon, string name, string words, bool lit, bool changed, bool? on, string tip, bool page = true)
    {
        var (from, size, line) = (row.At(place), row.Size, ImGui.GetTextLineHeight());
        var list = ImGui.GetWindowDrawList();
        var middle = from.Y + size.Y * 0.5f;
        var right = from.X + size.X - 10f * S;
        var switchMin = new Vector2(right - (page ? 15f * S : 0f) - SwitchSize.X, MathF.Round(middle - SwitchSize.Y * 0.5f));

        // Asked first, so a click on the switch is not a click on the tile it lies on.
        var (flips, overSwitch) = (false, false);
        if (on != null)
        {
            ImGui.SetCursorScreenPos(new Vector2(switchMin.X - 4f * S, from.Y));
            flips = ImGui.InvisibleButton($"{name} switch", new Vector2(SwitchSize.X + 8f * S, size.Y));
            overSwitch = ImGui.IsItemHovered();
        }

        ImGui.SetCursorScreenPos(from);
        var opens = ImGui.InvisibleButton(name, size);
        var hovered = ImGui.IsItemHovered();
        if (hovered)
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        if (hovered || overSwitch)
            Tooltip(tip);

        // In a card it is a little darker than that, to stand out from it.
        var over = hovered || overSwitch && !page;
        list.AddRectFilled(from, from + size, Theme.U32(over ? Theme.Raised : Cards.Count > 0 ? Theme.Window : Theme.Card), 8f * S);
        list.AddRect(from, from + size, Theme.U32(over ? Theme.Muted : Theme.Line), 8f * S, ImDrawFlags.None, S);
        var accent = Theme.Blend(0.5f);
        IconAt(list, icon, new Vector2(from.X + 20f * S, middle), Theme.U32(lit ? accent : Theme.Faint), 1.1f);
        if (page)
            IconAt(list, FontAwesomeIcon.ChevronRight, new Vector2(right - 3f * S, middle), Theme.U32(hovered ? Theme.Text : Theme.Faint), 0.75f);
        if (on is { } now)
            DrawSwitch(list, switchMin, now, overSwitch, Theme.Pink);

        var left = MathF.Round(from.X + 37f * S);
        var room = (on != null ? switchMin.X : right - 12f * S) - 5f * S - left;
        var top = MathF.Round(middle - line - 0.5f * S);
        var title = Fit(name, room - (changed ? 13f * S : 0f));
        list.AddText(new Vector2(left, top), Theme.U32(Theme.Text), title);
        if (changed)
            ChangedDot(list, new Vector2(left + ImGui.CalcTextSize(title).X + 9f * S, top + line * 0.5f + S));
        list.AddText(new Vector2(left, top + line + S), Theme.U32(lit ? accent : Theme.Faint), Fit(words, room));
        TopicTilesSeen?.Add((name, words, on, changed, new Vector2(from.X + 60f * S, middle), switchMin + SwitchSize * 0.5f));
        return page ? (opens, flips) : (false, opens || flips);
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

    /// <summary> Entwine's mark: two rings, one pink and one blue, each passing through the other. </summary>
    public static void Rings(ImDrawListPtr list, Vector2 centre, float radius, float thickness, float strength = 1f)
    {
        var behind = Theme.Window with { W = 1f };
        var apart = new Vector2(radius * 0.62f, 0f);
        var pink = Theme.U32(Vector4.Lerp(behind, Theme.Pink, strength));
        var blue = Theme.U32(Vector4.Lerp(behind, Theme.Blue, strength));
        list.AddCircle(centre - apart, radius, pink, 40, thickness);
        list.AddCircle(centre + apart, radius, blue, 40, thickness);

        list.PathArcTo(centre - apart, radius, -1.35f, -0.45f, 14);
        list.PathStroke(pink, ImDrawFlags.None, thickness);
    }

    /// <summary> A soft glow that comes and goes round something to press, about once every two seconds: slow enough to sit in the corner of the eye without nagging. </summary>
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

    /// <summary> A soft halo round the control that is on, for looks that have one (<see cref="Palette.Glow"/>); in the everyday look it draws nothing. </summary>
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

    /// <summary> A thin bar that fills from left to right, from one colour into the other. Less than 0: nobody knows how long it takes, and a piece of it goes along. </summary>
    public static void LoadBar(ImDrawListPtr list, Vector2 min, Vector2 size, float share, Vector4 from, Vector4 to)
    {
        var round = size.Y * 0.5f;
        list.AddRectFilled(min, min + size, Theme.U32(Theme.Line), round);
        if (share < 0f)
        {
            const float piece = 0.28f;
            var at = (float)(ImGui.GetTime() * 0.8 % 1.0) * (1f + piece) - piece;
            var (left, right) = (MathF.Max(at, 0f) * size.X, MathF.Min(at + piece, 1f) * size.X);
            if (right - left > size.Y)
                list.AddRectFilled(min + new Vector2(left, 0f), min + new Vector2(right, size.Y), Theme.U32(Theme.Muted), round);
            return;
        }

        var end = MathF.Min(share, 1f) * size.X;
        if (end >= 1f)
            list.AddRectFilledMultiColor(min, min + new Vector2(end, size.Y), Theme.U32(from), Theme.U32(to), Theme.U32(to), Theme.U32(from));
    }

    /// <summary> A round-cornered line round a place that goes from one colour at its left to another at its right. </summary>
    public static unsafe void GradientFrame(ImDrawListPtr list, Vector2 min, Vector2 max, float rounding, float thickness, Vector4 left, Vector4 right)
    {
        // Each end keeps its own colour for a while: the line has a corner where the change begins and where it is done.
        var first = list.VtxBuffer.Size;
        var width = max.X - min.X;
        var (from, to) = (min.X + width * 0.19f, max.X - width * 0.19f);
        var (low, high) = (min + new Vector2(thickness * 0.5f), max - new Vector2(thickness * 0.5f));
        list.PathArcToFast(low + new Vector2(rounding), rounding, 6, 9);
        list.PathLineTo(new Vector2(from, low.Y));
        list.PathLineTo(new Vector2(to, low.Y));
        list.PathArcToFast(new Vector2(high.X - rounding, low.Y + rounding), rounding, 9, 12);
        list.PathArcToFast(high - new Vector2(rounding), rounding, 0, 3);
        list.PathLineTo(new Vector2(to, high.Y));
        list.PathLineTo(new Vector2(from, high.Y));
        list.PathArcToFast(new Vector2(low.X + rounding, high.Y - rounding), rounding, 3, 6);
        list.PathStroke(Theme.U32(Vector4.One), ImDrawFlags.Closed, thickness);
        for (var i = first; i < list.VtxBuffer.Size; i++)
        {
            ref var corner = ref list.VtxBuffer.Data[i];
            var share = Math.Clamp((corner.Pos.X - from) / MathF.Max(to - from, 1f), 0f, 1f);
            var (colour, solid) = (Vector4.Lerp(left, right, share), corner.Col >> 24);
            corner.Col = ImGui.ColorConvertFloat4ToU32(colour with { W = 0f }) & 0x00FFFFFF | (uint)(solid * colour.W) << 24;
        }
    }

    /// <summary> A field that goes from one colour at its left to another at its right, with round corners at its top, and at its bottom where <paramref name="low"/>. </summary>
    public static unsafe void GradientFill(ImDrawListPtr list, Vector2 min, Vector2 max, float rounding, Vector4 left, Vector4 right, bool low = true)
    {
        var first = list.VtxBuffer.Size;
        var under = low ? rounding : 0f;
        list.PathArcToFast(min + new Vector2(rounding), rounding, 6, 9);
        list.PathArcToFast(new Vector2(max.X - rounding, min.Y + rounding), rounding, 9, 12);
        list.PathArcToFast(max - new Vector2(under), under, 0, 3);
        list.PathArcToFast(new Vector2(min.X + under, max.Y - under), under, 3, 6);
        list.PathFillConvex(Theme.U32(Vector4.One));
        var width = MathF.Max(max.X - min.X, 1f);
        for (var i = first; i < list.VtxBuffer.Size; i++)
        {
            ref var corner = ref list.VtxBuffer.Data[i];
            var (colour, solid) = (Vector4.Lerp(left, right, Math.Clamp((corner.Pos.X - min.X) / width, 0f, 1f)), corner.Col >> 24);
            corner.Col = ImGui.ColorConvertFloat4ToU32(colour with { W = 0f }) & 0x00FFFFFF | (uint)(solid * colour.W) << 24;
        }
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

    /// <summary> A thin line across, pink at one end and blue at the other, fading out toward the right; as wide as there is room, or <paramref name="width"/>. </summary>
    public static void GradientLine(float alpha = 0.9f, float width = 0f)
    {
        var min = ImGui.GetCursorScreenPos();
        if (width <= 0f)
            width = ImGui.GetContentRegionAvail().X;
        var pink = Theme.U32(Theme.Pink, alpha);
        var blue = Theme.U32(Theme.Blue, alpha * 0.35f);
        ImGui.GetWindowDrawList().AddRectFilledMultiColor(min, min + new Vector2(width, 2f * S), pink, blue, blue, pink);
        ImGui.Dummy(new Vector2(width, 2f * S));
    }
}
