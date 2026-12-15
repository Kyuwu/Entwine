using System;
using System.Collections.Generic;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace Entwine.Windows;

/// <summary> The Main menu page: which tabs the main window shows, in which order, and how. </summary>
internal sealed partial class SettingsWindow
{
    private void DrawMenu()
    {
        var order = MainMenu.Order(Config.MainOrder);
        if (Ui.BeginCard("menu-tabs", null, "menu-tabs"))
        {
            Ui.CardTitle(FontAwesomeIcon.Bars, "Tabs in the main window",
                "Switch tabs on or off and move them up or down. Pages of these settings can be tabs too, so you need only one window open, in GPose for example.");
            for (var i = 0; i < order.Count; i++)
                DrawMenuRow(order[i], i == 0, i == order.Count - 1);
        }

        Ui.EndCard();

        if (Ui.BeginCard("menu-look"))
        {
            var iconsOnly = Config.MainIconsOnly;
            if (Ui.SwitchRow("Icons only", "The tabs show their icon, and their name when you hover over them. Handy with many tabs or a narrow window.", ref iconsOnly))
            {
                Config.MainIconsOnly = iconsOnly;
                Config.Save();
            }

            Ui.RowLine();
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Muted, "The five usual tabs, in the usual order.");
            const string reset = "Back to the defaults";
            ImGui.SameLine(ImGui.GetContentRegionMax().X - Ui.ButtonWidth(reset, FontAwesomeIcon.Undo));
            var custom = Config.MainOrder != null || Config.MainShown != null || Config.MainIconsOnly;
            ImGui.BeginDisabled(!custom);
            if (Ui.Button(reset, FontAwesomeIcon.Undo))
            {
                Config.MainOrder = null;
                Config.MainShown = null;
                Config.MainIconsOnly = false;
                Config.Save();
                FileLog.Write("settings: the main window's tabs are back to the defaults");
            }

            ImGui.EndDisabled();
        }

        Ui.EndCard();
    }

    /// <summary> One tab: up and down, its icon and name, what it holds, and its switch. </summary>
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
        if (Ui.IconButton("up", FontAwesomeIcon.ChevronUp, "Move up: more to the left."))
            Move(item, -1);
        ImGui.EndDisabled();
        ImGui.SameLine(0f, 2f * scale);
        ImGui.BeginDisabled(last);
        if (Ui.IconButton("down", FontAwesomeIcon.ChevronDown, "Move down: more to the right."))
            Move(item, 1);
        ImGui.EndDisabled();

        ImGui.SameLine(0f, 10f * scale);
        Ui.Icon(MainWindow.TabIcons[(int)item], lit ? Theme.Pink : Theme.Faint, framed: false);
        ImGui.SameLine(0f, 8f * scale);
        ImGui.AlignTextToFramePadding();
        var label = MainMenu.Label(item);
        ImGui.TextColored(lit ? Theme.Text : Theme.Muted, label);

        var switchX = right - Ui.SwitchSize.X;
        var widest = 0f;
        foreach (var entry in MainMenu.All)
            widest = MathF.Max(widest, ImGui.CalcTextSize(entry.Label).X);
        ImGui.SameLine(ImGui.GetItemRectMin().X - ImGui.GetWindowPos().X + ImGui.GetScrollX() + widest + 16f * scale);
        var room = switchX - ImGui.GetCursorPosX() - 10f * scale;
        var lead = adultMissing ? "Needs adult content (General)." : MainMenu.All[(int)item].Lead;
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Faint, Ui.Fit(lead, room));
        if (ImGui.IsItemHovered())
            Ui.Tooltip(lead);

        ImGui.SameLine(switchX);
        ImGui.BeginDisabled(lastOne || adultMissing);
        var flipped = on;
        if (Ui.Switch("##on", ref flipped))
        {
            var chosen = new Dictionary<string, bool>(Config.MainShown ?? []) { [item.ToString()] = flipped };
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
