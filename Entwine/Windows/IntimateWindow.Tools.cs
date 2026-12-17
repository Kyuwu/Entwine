using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace Entwine.Windows;

/// <summary> The bottom of the intimate menu: Sync and Line up side by side, Cum beside them while it can be pressed, and while the line-up is on, its nudges under them unless they were hidden. </summary>
internal sealed partial class IntimateWindow
{
    /// <summary> For the offline preview's checks: where the middle of Sync, of Line up, of its chevron and of Cum was drawn last (Cum: zero while it does not show). </summary>
    internal Vector2 SyncAt, LineUpAt, FoldAt, CumAt;

    /// <summary> For the offline preview's checks: where the middle of each nudge button and of Reset was drawn last. </summary>
    internal Vector2[] NudgeAt => nudges.NudgeAt;

    internal Vector2[] ValueAt => nudges.ValueAt;

    /// <inheritdoc/>
    internal Vector2 ResetAt => nudges.ResetAt;

    /// <summary> For the offline preview's checks: the nudges showed in the last frame. </summary>
    internal bool NudgesShown { get; private set; }

    private readonly LineUpNudges nudges = new();

    private void DrawTools(bool afterSockets)
    {
        var tools = view.Tools;
        var line = tools.LineUp;
        var width = Width * S;
        var list = ImGui.GetWindowDrawList();

        if (!afterSockets)
        {
            var top = ImGui.GetCursorScreenPos() + new Vector2(0f, 5f * S);
            list.AddLine(top, top + new Vector2(width, 0f), Theme.U32(Theme.Line, 0.55f));
            ImGui.Dummy(new Vector2(width, 10f * S));
        }
        else
        {
            ImGui.SetCursorScreenPos(ImGui.GetCursorScreenPos() + new Vector2(0f, 2f * S));
        }

        var height = ImGui.GetFrameHeight();
        var gap = 8f * S;
        var cum = view.Cum;
        var thirds = cum.Shows;
        var each = thirds ? MathF.Floor((width - 2f * gap) / 3f) : MathF.Floor((width - gap) * 0.5f);
        var min = ImGui.GetCursorScreenPos();

        var syncSize = new Vector2(each, height);
        SyncAt = min + syncSize * 0.5f;
        ImGui.SetCursorScreenPos(min);
        var sync = Bar("tools-sync", syncSize, tools.MaySync);
        DrawBar(list, min, syncSize, height * 0.5f, sync, tools.SyncLit, tools.MaySync);
        BarLabel(list, min, height, tools.SyncLit ? FontAwesomeIcon.Check : FontAwesomeIcon.SyncAlt, tools.SyncLit ? "Synced" : "Sync", tools.SyncLit, tools.MaySync, sync.Hovered, each);
        if (sync.Hovered)
            Ui.Tooltip(tools.SyncTip.Length > 0 ? tools.SyncTip : ToolsView.SyncWords);
        if (sync.Clicked)
            tools.Sync?.Invoke();

        var lineMin = new Vector2(thirds ? min.X + each + gap : min.X + width - each, min.Y);
        var fold = line.On ? height : 0f;
        var mainSize = new Vector2(each - fold, height);
        LineUpAt = lineMin + mainSize * 0.5f;
        ImGui.SetCursorScreenPos(lineMin);
        var toggle = Bar("tools-lineup", mainSize, line.May);
        var folder = default(BarState);
        if (line.On)
        {
            var foldMin = new Vector2(lineMin.X + each - fold, min.Y);
            FoldAt = foldMin + new Vector2(fold, height) * 0.5f;
            ImGui.SetCursorScreenPos(foldMin);
            folder = Bar("tools-fold", new Vector2(fold, height), true);
        }

        DrawBar(list, lineMin, new Vector2(each, height), height * 0.5f, toggle, line.On, line.May);
        BarLabel(list, lineMin, height, line.On ? FontAwesomeIcon.Check : FontAwesomeIcon.Crosshairs, line.On ? "Lined up" : "Line up", line.On, line.May, toggle.Hovered, each - fold);
        if (line.On)
        {
            var foldMin = new Vector2(lineMin.X + each - fold, min.Y);
            list.AddLine(new Vector2(foldMin.X, min.Y + 6f * S), new Vector2(foldMin.X, min.Y + height - 6f * S), Theme.U32(Theme.Line, 0.8f), S);
            if (folder.Hovered)
                list.AddRectFilled(foldMin + new Vector2(2f * S), foldMin + new Vector2(fold - 2f * S, height - 2f * S), Theme.U32(Theme.RaisedHover), (height - 4f * S) * 0.5f);
            Ui.IconAt(list, tools.NudgesOpen ? FontAwesomeIcon.ChevronUp : FontAwesomeIcon.ChevronDown, FoldAt, Theme.U32(folder.Hovered ? Theme.Text : Theme.Muted));
            if (folder.Hovered)
                Ui.Tooltip(tools.NudgesOpen ? "Hides the nudges." : "Shows the nudges.");
            if (folder.Clicked)
                tools.NudgesOpen = !tools.NudgesOpen;
        }

        if (toggle.Hovered)
            Ui.Tooltip(line.ButtonTip());
        if (toggle.Clicked)
            line.Toggle?.Invoke();

        CumAt = Vector2.Zero;
        if (thirds)
            DrawCum(list, new Vector2(min.X + width - each, min.Y), new Vector2(each, height));

        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, height));

        NudgesShown = line.On && tools.NudgesOpen;
        if (!NudgesShown)
            return;

        ImGui.Dummy(new Vector2(0f, 1f * S));
        nudges.Draw(line, width);
    }

    /// <summary> The Cum bar: six pulses with no build-up; greyed while a climax or a press goes on. </summary>
    private void DrawCum(ImDrawListPtr list, Vector2 min, Vector2 size)
    {
        var cum = view.Cum;
        CumAt = min + size * 0.5f;
        ImGui.SetCursorScreenPos(min);
        var press = Bar("tools-cum", size, cum.MayCum);
        DrawBar(list, min, size, size.Y * 0.5f, press, cum.Coming, cum.MayCum);
        BarLabel(list, min, size.Y, FontAwesomeIcon.Tint, cum.Coming ? "Coming" : "Cum", cum.Coming, cum.MayCum, press.Hovered, size.X);
        if (press.Hovered)
            Ui.Tooltip(cum.Coming ? "Coming now." : CumView.Tip);
        if (press.Clicked)
            cum.Cum?.Invoke();
    }

    /// <summary> What happened to one of the bottom buttons this frame. </summary>
    private readonly record struct BarState(bool Clicked, bool Hovered, bool Held);

    /// <summary> The pressable part of a button at the bottom. </summary>
    private static BarState Bar(string id, Vector2 size, bool may)
    {
        var clicked = ImGui.InvisibleButton(id, size) && may;
        return new BarState(clicked, ImGui.IsItemHovered(), may && ImGui.IsItemActive());
    }

    /// <summary> One button at the bottom: the socket bar's rounded look; lit is a thin outline in the accent with a soft glow; dim at 0.45 while it cannot be pressed. </summary>
    private static void DrawBar(ImDrawListPtr list, Vector2 min, Vector2 size, float rounding, BarState state, bool lit, bool may)
    {
        var strength = may ? 1f : 0.45f;
        var hovered = may && state.Hovered;
        list.AddRectFilled(min, min + size, Theme.U32(state.Held ? Vector4.Lerp(Theme.Raised, Theme.PinkDeep, 0.6f) : hovered ? Theme.RaisedHover : Theme.Raised, strength), rounding);
        if (!lit)
            return;

        list.AddRect(min, min + size, Theme.U32(Theme.Pink, 0.85f * strength), rounding, ImDrawFlags.None, 1.2f * S);
        if (may)
            Ui.Glow(list, min, min + size, rounding, Theme.Pink, 0.6f, 2);
    }

    /// <summary> The sign and the word of a button at the bottom, from its left end, cut short to its width. </summary>
    private static void BarLabel(ImDrawListPtr list, Vector2 min, float height, FontAwesomeIcon icon, string label, bool lit, bool may, bool hovered, float width)
    {
        var strength = may ? 1f : 0.45f;
        var x = min.X + 13f * S;
        var middle = min.Y + height * 0.5f;
        var iconWidth = 14f * S;
        Ui.IconAt(list, icon, new Vector2(x + iconWidth * 0.5f, middle), Theme.U32(lit ? Theme.Pink : may && hovered ? Theme.Text : Theme.Muted, strength));
        var textX = x + iconWidth + 7f * S;
        var shown = Ui.Fit(label, min.X + width - 8f * S - textX);
        var size = ImGui.CalcTextSize(shown);
        list.AddText(new Vector2(MathF.Round(textX), MathF.Round(middle - size.Y * 0.5f)), Theme.U32(Theme.Text, strength), shown);
    }
}
