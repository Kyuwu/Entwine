using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;
using Entwine.Pairs;

namespace Entwine.Windows;

/// <summary> The bar at the top of My character, Touch and Intimate that picks whose parts they show: the user's own, a companion's, or those of a character set up by hand. </summary>
internal sealed partial class MainWindow
{
    /// <summary> The other character the three tabs show; empty for the user's own. </summary>
    private string editing = string.Empty;

    private string? forgetAsked;
    private long forgetAskedAt;

    /// <summary> For the offline checks: what the bar last showed as picked; empty when there was no bar. </summary>
    internal static string WhoSeen = string.Empty;

    /// <summary> For the offline checks: the switch to set up a pair by hand, last drawn "on" or "off" to press; empty when there was none. </summary>
    internal static string OverrideSeen = string.Empty;

    /// <summary> Brings My character to the front on another character: this one, or the first there is. </summary>
    public void ShowCharacter(string? name)
    {
        string? pick = name;
        if (pick == null)
        {
            lock (plugin.Deformer.Gate)
            {
                var others = OtherNames(Plugin.ObjectTable.LocalPlayer?.Name.TextValue);
                pick = others.Count > 0 ? others[0] : null;
            }
        }

        if ((pick ?? string.Empty) != editing)
        {
            editing = pick ?? string.Empty;
            parts.Reset();
        }

        Show(Tab.Mine);
        BringToFront();
    }

    /// <summary> The characters besides the user that can be set up here: companions always, and with setting up by hand on, everyone in the scene and everyone set up before. </summary>
    private List<string> OtherNames(string? local)
    {
        var names = new List<string>();
        foreach (var companion in Config.Companions ?? [])
        {
            if (companion.Name != local && !names.Contains(companion.Name))
                names.Add(companion.Name);
        }

        if (!Config.DebugSetups)
            return names;

        foreach (var member in plugin.Deformer.Scene)
        {
            if (member.Name != local && !names.Contains(member.Name))
                names.Add(member.Name);
        }

        foreach (var saved in Config.Setups ?? [])
        {
            if (saved.Name != local && !names.Contains(saved.Name))
                names.Add(saved.Name);
        }

        return names;
    }

    private string WhoLabel(string name)
        => Config.IsCompanion(name) ? $"{name}  (companion)"
            : plugin.Deformer.Find(name) == null ? $"{name}  (not in the scene)"
            : name;

    /// <summary> The bar that picks whose parts the tab shows; only there when there is someone besides the user. Returns the other character picked, or null for the user's own. theirOwn: that character sends its own setup, so there is nothing to set. </summary>
    private string? DrawWho(string? local, out bool theirOwn)
    {
        theirOwn = false;
        WhoSeen = string.Empty;
        OverrideSeen = string.Empty;
        var names = OtherNames(local);
        if (names.Count == 0 || (editing.Length > 0 && !names.Contains(editing)))
        {
            if (editing.Length > 0)
                parts.Reset();
            editing = string.Empty;
        }

        if (names.Count == 0)
            return null;

        var scale = Theme.Scale;
        var other = editing.Length > 0;
        var deformer = plugin.Deformer;
        if (Ui.BeginCard("who", other ? Theme.Lilac : null))
        {
            var right = ImGui.GetContentRegionMax().X;
            Ui.Icon(other ? FontAwesomeIcon.UserEdit : FontAwesomeIcon.User, other ? Theme.Lilac : Theme.Faint);
            ImGui.SameLine(0f, 7f * scale);
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Muted, "Setting up");
            ImGui.SameLine(0f, 8f * scale);

            const string back = "Back to me";
            var backWidth = other ? Ui.ButtonWidth(back, FontAwesomeIcon.User) + 8f * scale : 0f;
            var me = local == null ? "Me" : $"{local}  (me)";
            ImGui.SetNextItemWidth(MathF.Max(120f * scale, right - ImGui.GetCursorPosX() - backWidth));
            WhoSeen = other ? WhoLabel(editing) : me;
            if (ImGui.BeginCombo("##who", WhoSeen))
            {
                if (ImGui.Selectable(me, !other) && other)
                {
                    editing = string.Empty;
                    parts.Reset();
                }

                foreach (var name in names)
                {
                    if (ImGui.Selectable(WhoLabel(name), name == editing) && name != editing)
                    {
                        editing = name;
                        parts.Reset();
                    }
                }

                ImGui.EndCombo();
            }

            if (ImGui.IsItemHovered() && !ImGui.IsPopupOpen("##who"))
                Ui.Tooltip("Whose parts these tabs show: yours, a companion's, or a character you set up by hand.");

            if (other)
            {
                ImGui.SameLine(right - backWidth + 8f * scale);
                if (Ui.Button(back, FontAwesomeIcon.User, tooltip: "Your own parts again."))
                {
                    editing = string.Empty;
                    parts.Reset();
                }
            }

            if (other && editing.Length > 0)
                theirOwn = DrawWhoNote(deformer.Find(editing));
        }

        Ui.EndCard();
        return editing.Length > 0 ? editing : null;
    }

    /// <summary> One line under the bar on the character picked: what changes reach, or why there is nothing to set; with a way to remove one set up by hand. Returns whether it sends its own setup. </summary>
    private bool DrawWhoNote(SceneMember? member)
    {
        var name = editing;
        var deformer = plugin.Deformer;
        var companion = Config.IsCompanion(name);
        var removable = !companion && Config.SavedSetup(name) != null;
        var right = ImGui.GetContentRegionMax().X;
        var asking = forgetAsked == name && Environment.TickCount64 - forgetAskedAt < 4000;
        var label = asking ? "Really remove?" : "Remove";
        var buttonWidth = removable ? Ui.ButtonWidth(label, FontAwesomeIcon.TrashAlt) + 10f * Theme.Scale : 0f;

        var theirOwn = member?.Source == SetupSource.Pair;
        var (note, colour) = member == null ? ("Not in the scene. Add it on the Scene tab to see it work.", Theme.Warn)
            : member.Received != null && !Config.AcceptFromPairs ? ($"{name} sends their own setup, but using pairs' setups is off (Sharing). You see this instead.", Theme.Blue)
            : member.Received != null && Config.PrefersOwn(name) ? ($"{name} sends their own setup, but you set it aside. You see this instead.", Theme.Blue)
            : member.Received != null ? ($"{name} sends their own setup ({Words.Summary(member.Received.Setup, Config.AdultContent)}). Nothing to set here.", Theme.Blue)
            : companion ? ("Your companion: its parts, and where it may be touched.", Theme.Muted)
            : ($"Only on your screen. {name} sees none of this.", Theme.Muted);

        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + MathF.Max(80f * Theme.Scale, right - buttonWidth - ImGui.GetCursorPosX()));
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(colour, note);
        ImGui.PopTextWrapPos();

        if (removable)
        {
            ImGui.SameLine(right - buttonWidth + 10f * Theme.Scale);
            if (Ui.Button($"{label}###forget", FontAwesomeIcon.TrashAlt,
                    tooltip: asking ? "Click again to remove it for good." : member == null
                        ? "Removes this character and what you set up for it."
                        : "Removes what you set up for this character. While it is in the scene it starts again from the defaults."))
            {
                if (asking)
                {
                    Config.ForgetSetup(name);
                    Config.Save();
                    deformer.Refresh();
                    FileLog.Write($"main window: the setup made by hand for {name} is removed");
                    forgetAsked = null;
                    editing = string.Empty;
                    parts.Reset();
                    return false;
                }

                forgetAsked = name;
                forgetAskedAt = Environment.TickCount64;
            }
        }

        if (member?.Received != null && Config.AcceptFromPairs)
        {
            // While paired, what they chose is what is shown; a switch left on from before can still be switched off.
            var prefer = Config.PrefersOwn(name);
            OverrideSeen = prefer ? "on" : "off";
            ImGui.BeginDisabled(!prefer);
            if (Ui.LabeledSwitch($"Set {name} up myself instead", ref prefer, prefer
                    ? "On from before. Switch it off to see what they chose. Once off, it stays off while you are paired."
                    : $"Paired: you see the setup {name} chose."))
            {
                Config.SetPrefersOwn(name, prefer);
                Config.Save();
                deformer.Refresh();
                theirOwn = !prefer;
            }

            ImGui.EndDisabled();
            if (!prefer && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                Ui.Tooltip($"Paired: you see the setup {name} chose.");
        }

        return theirOwn;
    }
}
