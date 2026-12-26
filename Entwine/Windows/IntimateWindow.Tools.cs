using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace Entwine.Windows;

/// <summary> The bottom of the intimate menu: Sync and Adjust side by side, or one grey line while neither works; while Adjust is on, its rows under them unless they were hidden; then Cum now (just me) and Push out while they can be used. </summary>
internal sealed partial class IntimateWindow
{
    /// <summary> For the offline preview's checks: where the middle of Sync, of Adjust, of its chevron and of Cum was drawn last (zero while it does not show). </summary>
    internal Vector2 SyncAt, LineUpAt, FoldAt, CumAt;

    /// <summary> For the offline preview's checks: the rows of Adjust, with where each of their buttons was drawn last. </summary>
    internal LineUpNudges Rows => nudges;

    internal Vector2[] NudgeAt => nudges.NudgeAt;

    internal Vector2[] ValueAt => nudges.ValueAt;

    /// <inheritdoc/>
    internal Vector2 ResetAt => nudges.ResetAt;

    /// <summary> For the offline preview's checks: the nudges showed in the last frame. </summary>
    internal bool NudgesShown { get; private set; }

    private readonly LineUpNudges nudges = new();

    /// <summary> For the offline preview's checks: the grey line drawn in place of Sync and Adjust while neither works; empty while they show. </summary>
    internal string ToolsWhyShown = "";

    private string toolsWhyFor = string.Empty, toolsWhy = string.Empty;

    /// <summary> A round alone has no Sync and no Adjust: nothing of them shows. </summary>
    private void NoTools()
    {
        SyncAt = LineUpAt = FoldAt = Vector2.Zero;
        ToolsWhyShown = string.Empty;
        NudgesShown = false;
    }

    private void DrawTools(bool afterSockets)
    {
        var tools = view.Tools;
        var line = tools.LineUp;
        var width = Width * S;
        var list = ImGui.GetWindowDrawList();
        SyncAt = LineUpAt = FoldAt = Vector2.Zero;
        ToolsWhyShown = string.Empty;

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
        var min = ImGui.GetCursorScreenPos();

        // Neither can be pressed and Adjust is not on: one grey line says why, in a row as high as the buttons so nothing moves.
        if (!tools.MaySync && !line.May && !line.On)
        {
            var why = ToolsWhy(tools.SyncTip, line.WhyNot);
            ToolsWhyShown = Ui.Fit(why, width);
            var size = ImGui.CalcTextSize(ToolsWhyShown);
            list.AddText(new Vector2(MathF.Round(min.X + (width - size.X) * 0.5f), MathF.Round(min.Y + (height - size.Y) * 0.5f)), Theme.U32(Theme.Faint), ToolsWhyShown);
            ImGui.Dummy(new Vector2(width, height));
            NudgesShown = false;
            return;
        }

        var each = MathF.Floor((width - gap) * 0.5f);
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

        var lineMin = new Vector2(min.X + width - each, min.Y);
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
        BarLabel(list, lineMin, height, line.On ? FontAwesomeIcon.Check : FontAwesomeIcon.ArrowsAlt, line.On ? "Adjusting" : "Adjust", line.On, line.May, toggle.Hovered, each - fold);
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

        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, height));

        NudgesShown = line.On && tools.NudgesOpen;
        if (!NudgesShown)
            return;

        ImGui.Dummy(new Vector2(0f, 1f * S));
        nudges.Draw(line, width);
    }

    /// <summary> The grey line in place of Sync and Adjust: why neither works, made again only when the reasons change. </summary>
    private string ToolsWhy(string syncWhy, string lineWhy)
    {
        var key = syncWhy.Length > 0 ? syncWhy : lineWhy;
        if (ReferenceEquals(key, toolsWhyFor) && toolsWhy.Length > 0)
            return toolsWhy;

        toolsWhyFor = key;
        toolsWhy = WhyNoTools(syncWhy, lineWhy);
        return toolsWhy;
    }

    /// <summary> Why neither Sync nor Adjust works, in one line. </summary>
    internal static string WhyNoTools(string syncWhy, string lineWhy)
    {
        const string climax = "Not during the climax.";
        if (syncWhy == climax || lineWhy == climax)
            return "Sync and Adjust are back after the climax.";
        if (syncWhy.Contains("looping", StringComparison.Ordinal))
            return NoLoopWords;
        return syncWhy.Length > 0 ? syncWhy : lineWhy.Length > 0 ? lineWhy : NoLoopWords;
    }

    /// <summary> The grey line while neither plays a looping animation. </summary>
    internal const string NoLoopWords = "Sync needs a looping animation.";

    /// <summary> What Cum says on the full menu. </summary>
    internal const string CumLabel = "Cum now (just me)", PushOutLabel = "Push out";

    private (bool Cum, bool Push, float Top) cumRowWas;
    private double cumRowAt = double.MinValue;

    /// <summary> The last row: Cum now (just me) while the user's own penis can, and Push out while the user is filled and nothing is in. Right after either comes, goes or moves in the window, neither takes a click. </summary>
    private void DrawCumRow()
    {
        var cum = view.Cum;
        CumAt = PushOutAt = Vector2.Zero;
        var now = ImGui.GetTime();

        // Alone Climax is the one button for it; Cum keeps its key and /entwine cum.
        var shows = cum.Shows && !view.Solo;
        if (!shows && !cum.MayPushOut)
        {
            if (cumRowWas != default)
                (cumRowWas, cumRowAt) = (default, now);
            return;
        }

        var width = Width * S;
        var height = ImGui.GetFrameHeight();
        var gap = 8f * S;
        var list = ImGui.GetWindowDrawList();
        ImGui.Dummy(new Vector2(width, 2f * S));
        var min = ImGui.GetCursorScreenPos();
        var top = MathF.Round(min.Y - ImGui.GetWindowPos().Y);
        var row = (shows, cum.MayPushOut, top);
        if (row != cumRowWas)
            (cumRowWas, cumRowAt) = (row, now);
        var calm = now - cumRowAt >= Settle;

        var pushWidth = cum.MayPushOut ? MathF.Floor(shows ? MathF.Max(ImGui.CalcTextSize(PushOutLabel).X + 48f * S, (width - gap) * 0.38f) : width) : 0f;
        var cumWidth = shows ? (cum.MayPushOut ? width - gap - pushWidth : width) : 0f;
        if (shows)
        {
            var size = new Vector2(cumWidth, height);
            CumAt = min + size * 0.5f;
            ImGui.SetCursorScreenPos(min);
            var press = Bar("tools-cum", size, cum.MayCum);
            DrawBar(list, min, size, height * 0.5f, press, cum.Coming, cum.MayCum);
            BarLabel(list, min, height, FontAwesomeIcon.Tint, cum.Coming ? "Coming" : CumLabel, cum.Coming, cum.MayCum, press.Hovered, cumWidth);
            if (press.Hovered)
                Ui.Tooltip(cum.Coming ? "Coming now." : cum.WhyNot.Length > 0 ? cum.WhyNot : CumView.Tip);
            if (press.Clicked && calm)
                cum.Cum?.Invoke();
        }

        if (cum.MayPushOut)
        {
            var from = new Vector2(min.X + width - pushWidth, min.Y);
            var size = new Vector2(pushWidth, height);
            PushOutAt = from + size * 0.5f;
            ImGui.SetCursorScreenPos(from);
            var press = Bar("tools-push-out", size, true);
            DrawBar(list, from, size, height * 0.5f, press, false, true);
            BarLabel(list, from, height, FontAwesomeIcon.AngleDoubleDown, PushOutLabel, false, true, press.Hovered, pushWidth);
            if (press.Hovered)
                Ui.Tooltip(PushOutTip);
            if (press.Clicked && calm)
                cum.PushOut?.Invoke();
        }

        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, height));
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
