using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> The My character tab: the parts of the character the user is playing, and one line on who gets them; or, picked at the top, those of a companion or a character set up by hand. </summary>
internal sealed partial class MainWindow
{
    private void DrawMineTab()
    {
        var deformer = plugin.Deformer;
        lock (deformer.Gate)
        {
            if (LocalName() is not { } name)
                return;

            var other = DrawWho(name, out var theirOwn);
            if (other != null)
            {
                if (!theirOwn)
                    parts.Draw(other, mine: false);
                return;
            }

            DrawSharingCard();
            DrawAbsentCard(name);
            parts.Draw(name, mine: true);
        }
    }

    /// <summary> The Touch tab: how the user's character touches and may be touched; or the character picked at the top. </summary>
    private void DrawTouchTab()
    {
        var deformer = plugin.Deformer;
        lock (deformer.Gate)
        {
            if (LocalName() is not { } name)
                return;

            var other = DrawWho(name, out var theirOwn);
            if (other != null)
            {
                if (!theirOwn)
                    parts.DrawTouch(other, mine: false);
                return;
            }

            DrawAbsentCard(name);
            parts.DrawTouch(name);
        }
    }

    /// <summary> The Intimate tab: intimate mode with the way to its menu, the pace and the climax, what the user's own body does while something is in it, then the sounds, the guide lines and the shortcuts. With another character picked at the top, only what its body does. </summary>
    private void DrawIntimateTab()
    {
        var deformer = plugin.Deformer;
        var name = Plugin.ObjectTable.LocalPlayer?.Name.TextValue is { Length: > 0 } own ? own : null;
        lock (deformer.Gate)
        {
            if (DrawWho(name, out var theirOwn) is { } other)
            {
                if (!theirOwn)
                    parts.DrawIntimate(other, mine: false);
                return;
            }
        }

        intimate.DrawMode();
        lock (deformer.Gate)
        {
            intimate.DrawPace(parts, name);
            if (name != null)
                parts.DrawIntimate(name);
        }

        intimate.DrawRest();
    }

    /// <summary> The name of the character the user is playing; null, with a word on it, while not logged in. </summary>
    private string? LocalName()
    {
        var local = Plugin.ObjectTable.LocalPlayer;
        var name = local?.Name.TextValue ?? string.Empty;
        if (local != null && name.Length > 0)
            return name;

        ImGui.Dummy(new Vector2(0f, 20f * Theme.Scale));
        Centred("Not logged in", Theme.Text);
        Centred("Log in to a character first.", Theme.Muted);
        return null;
    }

    /// <summary> While the user's own character is not in the scene: a line that says so, with a button that adds it. </summary>
    private void DrawAbsentCard(string name)
    {
        var deformer = plugin.Deformer;
        var local = Plugin.ObjectTable.LocalPlayer;
        if (local == null || deformer.Find(name) != null)
            return;

        if (Ui.BeginCard("absent", Theme.Warn))
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Muted, "You are not in the scene yet.");
            const string label = "Add myself";
            var full = deformer.Scene.Count >= Deformer.MaxMembers;
            ImGui.SameLine(ImGui.GetContentRegionMax().X - Ui.ButtonWidth(label, FontAwesomeIcon.Plus));
            ImGui.BeginDisabled(full);
            if (Ui.Button(label, FontAwesomeIcon.Plus, primary: !full, tooltip: full
                    ? $"The scene is full ({Deformer.MaxMembers}). Take someone out on the Scene tab."
                    : "Adds your character to the scene."))
                deformer.Add(local);
            ImGui.EndDisabled();
        }

        Ui.EndCard();
    }

    /// <summary> One line: who gets the user's setup, and what became of the last change to it. </summary>
    private void DrawSharingCard()
    {
        var scale = Theme.Scale;
        var deformer = plugin.Deformer;
        var pairing = plugin.Pairing;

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
            if (Ui.Button(label, tooltip: "Pair with a friend, or share through a sync plugin."))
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

            if (ImGui.IsItemHovered())
            {
                Ui.Tooltip(nearby > 0
                    ? $"Your setup goes to {who}. {nearby} nearby {(nearby == 1 ? "gets" : "get")} changes right away."
                    : $"Your setup goes to {who}. None is nearby: it waits for when you meet.");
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
                    ? $"A sync plugin picked up your setup {Words.Ago(deformer.LastAskedForLocal)}."
                    : "No sync plugin has asked for your setup yet.");
            }
        }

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
        if (Ui.IconButton("sharing-settings", FontAwesomeIcon.Cog, "Who gets your setup."))
            plugin.OpenSettings(pairs > 0 || !throughPlugin ? SettingsWindow.Page.Pairs : SettingsWindow.Page.Sharing);

        Ui.EndCard();
    }
}
