using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace Entwine.Windows;

/// <summary> The settings' search: a box above the list of pages; what it finds is listed where the page is, and a click goes there and marks it. </summary>
internal sealed partial class SettingsWindow
{
    /// <summary> What is typed into the search box. </summary>
    private string searchText = string.Empty;

    /// <summary> True while what was found is listed where the page is. Picking a page, or something found on one, shows the page again; the box brings the list back. </summary>
    private bool searchShown;

    private readonly List<SearchEntry> found = new();
    private readonly List<(string Long, string Short)> foundWhere = new();
    private (string Text, bool Adult, bool Developer, int Tabs) foundFor = (string.Empty, false, false, -1);
    private string foundTitle = string.Empty;

    /// <summary> For the offline checks: what the search listed last, as name and where. </summary>
    internal static readonly List<(string Label, string Where)> FoundSeen = new();

    /// <summary> For the offline checks: where the search box was drawn last. </summary>
    internal static (Vector2 Min, Vector2 Max) SearchBoxSeen;

    /// <summary> For the offline checks: where the cross that empties the box was drawn last; nothing while the box is empty. </summary>
    internal static (Vector2 Min, Vector2 Max) SearchClearSeen;

    private const string SearchTip = "Finds a setting, here or in the main window. Click one to go there: it is marked for you.";

    private void DrawSearchBox(float width)
    {
        // One field: the box and, while it holds text, a cross at its end that empties it.
        var height = ImGui.GetFrameHeight();
        var min = ImGui.GetCursorScreenPos();
        var cross = searchText.Length > 0 ? height : 0f;
        var list = ImGui.GetWindowDrawList();
        list.AddRectFilled(min, min + new Vector2(width, height), ImGui.GetColorU32(ImGuiCol.FrameBg), ImGui.GetStyle().FrameRounding);

        ImGui.PushStyleColor(ImGuiCol.FrameBg, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.FrameBgActive, Vector4.Zero);
        ImGui.SetNextItemWidth(width - cross);
        var before = searchText;
        ImGui.InputTextWithHint("##search", "Search", ref searchText, 48);
        ImGui.PopStyleColor(3);
        SearchBoxSeen = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        var any = searchText.AsSpan().Trim().Length > 0;
        if (!any)
            searchShown = false;
        else if (ImGui.IsItemActivated() || !string.Equals(searchText, before, StringComparison.Ordinal))
        {
            // A list that comes up, or a new one, starts at its top: the best are first.
            listToTop |= !searchShown || !string.Equals(searchText, before, StringComparison.Ordinal);
            searchShown = true;
        }

        // Enter goes to the first one found.
        if (ImGui.IsItemDeactivated() && (ImGui.IsKeyPressed(ImGuiKey.Enter) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter)) && searchShown && Refound() && found.Count > 0)
            GoTo(found[0]);
        if (ImGui.IsItemHovered() && !ImGui.IsItemActive())
            Ui.Tooltip(SearchTip);

        SearchClearSeen = default;
        if (cross > 0f)
        {
            ImGui.SameLine(0f, 0f);
            if (ImGui.InvisibleButton("##clear", new Vector2(cross, height)))
                (searchText, searchShown) = (string.Empty, false);
            var over = ImGui.IsItemHovered();
            SearchClearSeen = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            Ui.IconAt(list, FontAwesomeIcon.Times, (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f, Theme.U32(over ? Theme.Text : Theme.Faint), 0.8f);
            if (over)
                Ui.Tooltip("Clear the search.");
        }
    }

    // Set when the list of what was found should start at its top again.
    private bool listToTop;

    /// <summary> Looks again when the text or what is switched on changed; always true. </summary>
    private bool Refound()
    {
        var tabs = 0;
        foreach (var item in MainMenu.Shown(Config.MainOrder, Config.MainShown, Config.AdultContent))
            tabs |= 1 << (int)item;

        var now = (searchText.Trim(), Config.AdultContent, Config.DeveloperTools, tabs);
        if (now == foundFor)
            return true;

        foundFor = now;
        var all = Search.Find(now.Item1, now.AdultContent, now.DeveloperTools, found);
        foundWhere.Clear();
        foreach (var entry in found)
        {
            var place = Search.PlaceLabel(entry.Place);
            var window = Search.ItemOf(entry.Place) is { } item && (tabs & (1 << (int)item)) != 0 ? "Main window" : "Settings";
            var brief = $"{window} > {place}";
            foundWhere.Add((entry.Under.Length > 0 && entry.Under != entry.Label ? $"{brief} > {entry.Under}" : brief, brief));
        }

        foundTitle = found.Count switch
        {
            0 => "Nothing found",
            1 => "1 found",
            _ when all > found.Count => $"The best {found.Count} of {all}",
            _ => $"{found.Count} found",
        };
        return true;
    }

    /// <summary> What the search found, where the page is: a line each, with where it is. </summary>
    private void DrawFound()
    {
        Refound();
        FoundSeen.Clear();
        if (found.Count == 0)
        {
            Ui.Wrapped(Config.AdultContent ? "Try another word, or the start of one." : "Try another word, or the start of one. Adult settings are found only with adult content on.");
            return;
        }

        SearchEntry? picked = null;
        if (Ui.BeginCard("found"))
        {
            for (var i = 0; i < found.Count; i++)
            {
                if (DrawFoundRow(i, found[i], foundWhere[i]))
                    picked = found[i];
            }
        }

        Ui.EndCard();
        if (picked is { } entry)
            GoTo(entry);
    }

    private static bool DrawFoundRow(int index, SearchEntry entry, (string Long, string Short) where)
    {
        ImGui.PushID(index);
        var min = ImGui.GetCursorScreenPos();
        var width = MathF.Max(ImGui.GetContentRegionAvail().X, 1f);
        var height = ImGui.GetFrameHeight() + 2f * S;
        var clicked = ImGui.InvisibleButton("##found", new Vector2(width, height));
        var hovered = ImGui.IsItemHovered();
        var list = ImGui.GetWindowDrawList();
        if (hovered)
        {
            list.AddRectFilled(min, min + new Vector2(width, height), Theme.U32(Theme.Raised), 6f * S);
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        }

        var middle = min.Y + height * 0.5f;
        var icon = Search.ItemOf(entry.Place) is { } item ? MainWindow.IconOf(item) : FontAwesomeIcon.InfoCircle;
        Ui.IconAt(list, icon, new Vector2(min.X + 12f * S, middle), Theme.U32(Theme.Pink));

        // Where it is at the right: with its card's title when there is room for that beside the name.
        var (left, right) = (min.X + 28f * S, min.X + width - 8f * S);
        var gap = 12f * S;
        var name = ImGui.CalcTextSize(entry.Label).X;
        var place = right - left - name - gap >= ImGui.CalcTextSize(where.Long).X ? where.Long : where.Short;
        var placeWide = ImGui.CalcTextSize(place).X;
        var room = right - left - placeWide - gap;
        var label = Ui.Fit(entry.Label, MathF.Max(room, 60f * S));
        var y = MathF.Round(middle - ImGui.GetTextLineHeight() * 0.5f);
        list.AddText(new Vector2(left, y), Theme.U32(Theme.Text), label);
        var used = ImGui.CalcTextSize(label).X + gap;
        if (entry.Hint.Length > 0 && room - used > 70f * S)
            list.AddText(new Vector2(left + used, y), Theme.U32(Theme.Faint), Ui.Fit(entry.Hint, room - used));
        list.AddText(new Vector2(right - placeWide, y), Theme.U32(Theme.Muted), place);
        if (hovered && entry.Hint.Length > 0)
            Ui.Tooltip(entry.Hint);

        FoundSeen.Add((entry.Label, where.Long));
        ImGui.PopID();
        return clicked;
    }

    /// <summary> Goes to something that was found: opens its tab or page in the window it lives in, and points at it there. </summary>
    internal void GoTo(SearchEntry entry)
    {
        Search.PointAt(entry);
        if (Search.ItemOf(entry.Place) is not { } item)
        {
            (page, tabOpen, searchShown) = (Page.About, null, false);
            return;
        }

        // In the main window the list stays here, for the next one to look at.
        if (IsTab(item) && plugin.ShowInMain(item))
            return;

        ShowTab(item);
        searchShown = false;
    }
}
