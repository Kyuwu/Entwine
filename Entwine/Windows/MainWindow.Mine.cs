using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary>
/// The My character tab: the parts of the character the user is playing, and one line on who gets them. This is
/// the setup that is the user's own to decide; everybody else decides theirs.
/// </summary>
internal sealed partial class MainWindow
{
    private void DrawMineTab()
    {
        var deformer = plugin.Deformer;
        lock (deformer.Gate)
        {
            var local = Plugin.ObjectTable.LocalPlayer;
            var name = local?.Name.TextValue ?? string.Empty;
            if (local == null || name.Length == 0)
            {
                ImGui.Dummy(new Vector2(0f, 20f * Theme.Scale));
                Centred("Not logged in", Theme.Text);
                Centred("Log in to a character first.", Theme.Muted);
                return;
            }

            DrawSharingCard();

            if (deformer.Find(name) == null)
            {
                if (Ui.BeginCard("absent", Theme.Warn))
                {
                    ImGui.AlignTextToFramePadding();
                    ImGui.TextColored(Theme.Muted, "You are not in the scene yet.");
                    const string label = "Add myself";
                    var full = deformer.Scene.Count >= Deformer.MaxMembers;
                    ImGui.SameLine(ImGui.GetContentRegionMax().X - Ui.ButtonWidth(label, FontAwesomeIcon.Plus));
                    ImGui.BeginDisabled(full);
                    if (Ui.Button(label, FontAwesomeIcon.Plus, primary: !full, tooltip: full
                            ? $"The scene holds at most {Deformer.MaxMembers} characters. Take one out on the Scene tab to make room."
                            : "Your character joins the scene, so its body can be checked and its parts can link."))
                        deformer.Add(local);
                    ImGui.EndDisabled();
                }

                Ui.EndCard();
            }

            parts.Draw(name, mine: true);
        }
    }

    /// <summary>
    /// One line: who gets the user's setup, and what became of the last change to it. Everything that is set
    /// once, the switches and the pairs themselves, is a click away in the settings.
    /// </summary>
    private void DrawSharingCard()
    {
        var scale = Theme.Scale;
        var deformer = plugin.Deformer;
        var pairing = plugin.Pairing;

        // The pairs made in Entwine itself who get the setup, and how many of them are in sight.
        var pairs = 0;
        var nearby = 0;
        if (Config.PairingEnabled && pairing.Identity.Length > 0)
        {
            foreach (var link in Config.Links ?? [])
            {
                if (!link.IsFor(pairing.Identity) || !link.Share)
                    continue;

                pairs++;
                nearby += pairing.IsHere(link) ? 1 : 0;
            }
        }

        var throughPlugin = Config.ShareWithPairs;
        var shared = pairs > 0 || throughPlugin;
        if (!Ui.BeginCard("sharing", shared ? Theme.Pink : null))
        {
            Ui.EndCard();
            return;
        }

        var right = ImGui.GetContentRegionMax().X;
        Ui.Icon(FontAwesomeIcon.ShareAlt, shared ? Theme.Pink : Theme.Faint);
        ImGui.SameLine(0f, 7f * scale);
        ImGui.AlignTextToFramePadding();

        if (!shared)
        {
            ImGui.TextColored(Theme.Muted, "Not shared with anyone");
            const string label = "Set up";
            ImGui.SameLine(right - Ui.ButtonWidth(label));
            if (Ui.Button(label, tooltip: "Pair with a friend, or share through a sync plugin. Both are in the settings."))
                plugin.OpenSettings(SettingsWindow.Page.Pairs);
            Ui.EndCard();
            return;
        }

        ImGui.TextUnformatted("Shared with");
        if (pairs > 0)
        {
            ImGui.SameLine(0f, 8f * scale);
            var who = Words.Count(pairs, "pair");
            Ui.Pill(who, nearby > 0 ? Theme.Pink : Theme.Muted);

            // The words under the mouse are only put together while the mouse is there.
            if (ImGui.IsItemHovered())
            {
                Ui.Tooltip(nearby > 0
                    ? $"Your setup goes to {who} you made in Entwine. {nearby} of them {(nearby == 1 ? "is nearby and gets" : "are nearby and get")} every change right away."
                    : $"Your setup goes to {who} you made in Entwine. None of them is nearby: it waits in the mailbox for when you meet.");
            }
        }

        if (throughPlugin)
        {
            ImGui.SameLine(0f, (pairs > 0 ? 5f : 8f) * scale);
            var asked = deformer.LastAskedForLocal != 0;
            Ui.Pill("sync plugin", asked ? Theme.Pink : Theme.Warn);
            if (ImGui.IsItemHovered())
            {
                Ui.Tooltip(asked
                    ? $"A sync plugin picked your setup up {Words.Ago(deformer.LastAskedForLocal)} and passes it on to your pairs there."
                    : "No sync plugin has asked for your setup yet. It is passed on as soon as you run one that supports Entwine.");
            }
        }

        // What became of the last change, as long as there is room for it.
        var gear = right - ImGui.GetFrameHeight();
        var outgoing = SyncFeedback.Out(plugin, Environment.TickCount64);
        var (note, colour) = outgoing.Stuck ? ("not sent yet", Theme.Warn)
            : outgoing.Sending > 0 ? ("sending", Theme.Pink)
            : outgoing.SentAt != 0 ? ($"sent {Words.Ago(outgoing.SentAt)}", Theme.Muted)
            : (string.Empty, Theme.Muted);
        if (note.Length > 0)
        {
            ImGui.SameLine(0f, 9f * scale);
            if (ImGui.GetCursorPosX() + ImGui.CalcTextSize(note).X + 6f * scale <= gear)
            {
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(colour, note);
                if (outgoing.SentTip.Length > 0 && ImGui.IsItemHovered())
                    Ui.Tooltip(outgoing.SentTip);
            }
        }

        ImGui.SameLine(gear);
        if (Ui.IconButton("sharing-settings", FontAwesomeIcon.Cog, "Who gets your setup, in the settings."))
            plugin.OpenSettings(pairs > 0 || !throughPlugin ? SettingsWindow.Page.Pairs : SettingsWindow.Page.Sharing);

        Ui.EndCard();
    }
}
