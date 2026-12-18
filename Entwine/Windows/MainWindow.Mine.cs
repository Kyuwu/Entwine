using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> The Body tab: what the character the user is playing does and its parts, its jiggle, face and speed, and one line on who gets them; or, opened with Edit, those of a companion or a character set up by hand. </summary>
internal sealed partial class MainWindow
{
    private void DrawBodyTab()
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

    /// <summary> The Touch tab: how the user's character touches and may be touched; or the character opened with Edit. </summary>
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

    /// <summary> The Intimate tab: intimate mode with what it is doing and the way to its menu, cum, the sounds, and one More with the rest (the pace and the climax, each sound, what the user's own body does). With another character opened with Edit, only what its body does. </summary>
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

        var (why, reason) = NearestWhy();
        var fix = Together.FixedByMyRole(reason) ? "Change mine" : reason == WhyNotIn.NotWithThem ? "Change" : null;
        if (intimate.DrawMode(why, fix, reason == WhyNotIn.NotWithThem ? "Who your hands and parts work with: General, in the settings." : "What you do: on Body."))
        {
            if (reason == WhyNotIn.NotWithThem)
                plugin.OpenSettings(SettingsWindow.Page.General);
            else
                Show(Tab.Body);
        }

        intimate.DrawCum();
        intimate.DrawSounds();
        lock (deformer.Gate)
        {
            if (intimate.DrawMore(parts, name) && name != null)
                parts.DrawIntimate(name);
        }
    }

    /// <summary> What the user's own body has for adults, for /entwine role and its keys. Call with the scene's lock held. </summary>
    internal BodyHas BodyFor(string name) => parts.OwnBodyFor(name);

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
            ImGui.TextColored(Theme.Muted, "You are not in it yet.");
            const string label = TryAloneLabel;
            var full = deformer.Scene.Count >= Deformer.MaxMembers;
            ImGui.SameLine(ImGui.GetContentRegionMax().X - Ui.ButtonWidth(label, FontAwesomeIcon.Plus));
            ImGui.BeginDisabled(full);
            if (Ui.Button(label, FontAwesomeIcon.Plus, primary: !full, tooltip: full
                    ? $"The scene is full ({Deformer.MaxMembers}). Take someone out on Overview."
                    : TryAloneTip))
                SetAlone(true, null);
            ImGui.EndDisabled();
        }

        Ui.EndCard();
    }

    /// <summary> Only when something is wrong with who gets the user's setup: nobody gets it, or the last change could not be sent yet. Nothing while all is well. </summary>
    private void DrawSharingCard()
    {
        var pairing = plugin.Pairing;
        var pairs = 0;
        if (Config.PairingEnabled && pairing.Identity.Length > 0)
        {
            foreach (var link in Config.Links ?? [])
                pairs += link.IsFor(pairing.Identity) ? 1 : 0;
        }

        // A sync plugin that supports Entwine passes it on once it asked for it.
        var shared = pairs > 0 || plugin.Deformer.LastAskedForLocal != 0;
        var stuck = shared && SyncFeedback.Out(plugin, Environment.TickCount64).Stuck;
        if (shared && !stuck)
            return;

        if (!Ui.BeginCard("sharing", stuck ? Theme.Warn : null))
        {
            Ui.EndCard();
            return;
        }

        var right = ImGui.GetContentRegionMax().X;
        Ui.Icon(FontAwesomeIcon.ShareAlt, stuck ? Theme.Warn : Theme.Faint);
        ImGui.SameLine(0f, 7f * Theme.Scale);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Muted, stuck ? "Your last change is not sent yet." : "Not shared with anyone");
        var label = stuck ? "Pairs" : "Set up";
        ImGui.SameLine(right - Ui.ButtonWidth(label));
        if (Ui.Button(label, tooltip: stuck ? "Who gets your setup, and whether the pairing server can be reached." : "Pair with a friend in Entwine. A sync plugin that supports Entwine shares it by itself."))
            plugin.OpenSettings(SettingsWindow.Page.Pairs);

        Ui.EndCard();
    }
}
