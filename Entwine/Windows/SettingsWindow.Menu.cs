using System;
using System.Collections.Generic;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace Entwine.Windows;

/// <summary> On General, folded: which tabs the main window shows, and in which order. </summary>
internal sealed partial class SettingsWindow
{
    /// <summary> What each tab holds, in a few words, for the rows of the fold. </summary>
    internal static string TabHolds(MainItem item) => MainMenu.All[(int)item].Lead;

    /// <summary> The main window's tabs, folded shut until opened: each with left and right, what it holds, and a switch. </summary>
    private void DrawTabsFold()
    {
        if (BeginFold("menu-tabs", FontAwesomeIcon.Bars, "Main window tabs", ref showTabs, "menu-tabs"))
        {
            Ui.Wrapped("Switch tabs on or off and move them. A tab that is off is a page here instead; pages here can be tabs too.");
            ImGui.Spacing();
            var order = MainMenu.Order(Config.MainOrder);
            for (var i = 0; i < order.Count; i++)
                DrawMenuRow(order[i], i == 0, i == order.Count - 1);

            Ui.RowLine();
            const string reset = "Back to the defaults";
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Faint, "The five usual tabs, in the usual order.");
            ImGui.SameLine(ImGui.GetContentRegionMax().X - Ui.ButtonWidth(reset, FontAwesomeIcon.Undo));
            var custom = Config.MainOrder != null || Config.MainShown != null;
            ImGui.BeginDisabled(!custom);
            if (Ui.Button(reset, FontAwesomeIcon.Undo))
            {
                Config.MainOrder = null;
                Config.MainShown = null;
                Config.Save();
                FileLog.Write("settings: the main window's tabs are back to the defaults");
            }

            ImGui.EndDisabled();
        }

        Ui.EndCard();
    }

    /// <summary> One tab: left and right, its icon and name, what it holds, and its switch. </summary>
    private void DrawMenuRow(MainItem item, bool first, bool last)
    {
        var scale = S;
        var on = MainMenu.IsOn(Config.MainShown, item);
        var adultMissing = MainMenu.NeedsAdult(item) && !Config.AdultContent;
        var lastOne = on && !MainMenu.CanSwitchOff(Config.MainOrder, Config.MainShown, Config.AdultContent, item);
        var right = ImGui.GetContentRegionMax().X;
        var lit = on && !adultMissing;

        ImGui.PushID(item.ToString());
        ImGui.BeginDisabled(first);
        if (Ui.IconButton("left", FontAwesomeIcon.ChevronLeft, "Move left."))
            Move(item, -1);
        ImGui.EndDisabled();
        ImGui.SameLine(0f, 2f * scale);
        ImGui.BeginDisabled(last);
        if (Ui.IconButton("right", FontAwesomeIcon.ChevronRight, "Move right."))
            Move(item, 1);
        ImGui.EndDisabled();

        ImGui.SameLine(0f, 10f * scale);
        Ui.Icon(MainWindow.IconOf(item), lit ? Theme.Pink : Theme.Faint, framed: false);
        ImGui.SameLine(0f, 8f * scale);
        ImGui.AlignTextToFramePadding();
        var label = MainMenu.Label(item);
        Ui.RowsSeen?.Add((label, null));
        ImGui.TextColored(lit ? Theme.Text : Theme.Muted, label);
        Search.Named(label, "On: a tab of the main window. Off: a page of the settings.", row: true);

        var switchX = right - Ui.SwitchSize.X;
        var widest = 0f;
        foreach (var entry in MainMenu.All)
            widest = MathF.Max(widest, ImGui.CalcTextSize(entry.Label).X);
        ImGui.SameLine(ImGui.GetItemRectMin().X - ImGui.GetWindowPos().X + ImGui.GetScrollX() + widest + 16f * scale);
        var room = switchX - ImGui.GetCursorPosX() - 10f * scale;
        var holds = adultMissing ? "Needs adult content (above)." : TabHolds(item);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Faint, Ui.Fit(holds, room));
        if (ImGui.IsItemHovered())
            Ui.Tooltip(holds);

        ImGui.SameLine(switchX);
        ImGui.BeginDisabled(lastOne || adultMissing);
        var flipped = on;
        if (Ui.Switch("##on", ref flipped))
        {
            var chosen = MainMenu.Switched(Config.MainShown, item, flipped);
            Config.MainShown = chosen;
            Config.Save();
            FileLog.Write($"settings: the main window's {label} tab is {(flipped ? "shown" : "hidden")}");
        }

        ImGui.EndDisabled();
        if (lastOne && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            Ui.Tooltip("At least one tab stays.");
        ImGui.PopID();
    }

    private void Move(MainItem item, int by)
    {
        Config.MainOrder = MainMenu.Moved(Config.MainOrder, item, by);
        Config.Save();
    }
}
