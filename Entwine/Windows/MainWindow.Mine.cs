using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> The Body tab: what the user's character does and a tile for everything about its body;
/// or, opened with Edit, those of a companion or a character set up by hand. </summary>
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

            parts.DrawTouch(name);
        }
    }

    /// <summary> The Intimate tab: intimate mode, a tile for cum, the sounds, the pace, the menu, and moodles and effects, and the page behind each.
    /// It is about the user's own rounds only: opening it ends editing someone else. </summary>
    private void DrawIntimateTab()
    {
        var name = Plugin.ObjectTable.LocalPlayer?.Name.TextValue is { Length: > 0 } own ? own : null;
        intimate.Follow();
        if (intimate.Pages.Shows(Topic.Home))
            DrawIntimateHome(name);
        intimate.DrawPages(parts, name);
        if (!intimate.Pages.BeginNext(out var next))
            return;

        if (next == Topic.Home)
            DrawIntimateHome(name);
        else
            intimate.DrawPage(next, parts, name);
        intimate.Pages.EndNext();
    }

    private void DrawIntimateHome(string? name)
    {
        var (why, reason) = NearestWhy();
        var fix = Together.FixedByMyRole(reason) ? "Change mine" : reason == WhyNotIn.NotWithThem ? "Change" : null;
        if (intimate.DrawMode(why, fix, reason == WhyNotIn.NotWithThem ? "Who your hands and parts work with: on General." : "What you do: on Body."))
        {
            if (reason == WhyNotIn.NotWithThem)
                plugin.OpenSettings(SettingsWindow.Page.General);
            else
                GoTo(Tab.Body);
        }

        intimate.DrawTiles(parts, name);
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

    /// <summary> Only when something is wrong with who gets the user's setup: nobody gets it, or the last change could not be sent yet. Nothing while all is well. </summary>
    private void DrawSharingCard()
    {
        var pairing = plugin.Pairing;
        var pairs = 0;
        if (Config.PairingEnabled && pairing.Identity.Length > 0)
        {
            foreach (var link in Config.Links ?? [])
                pairs += link.IsFor(pairing.Identity) && !Config.Rests(link) ? 1 : 0;
        }

        // A sync plugin that supports Entwine passes it on once it asked for it.
        var shared = pairs > 0 || plugin.Deformer.LastAskedForLocal != 0;
        var stuck = shared && SyncFeedback.Out(plugin, Environment.TickCount64).Stuck;
        if (shared && !stuck)
            return;

        if (!Ui.BeginCard("not-shared", stuck ? Theme.Warn : null))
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
        if (Ui.Button(label, tooltip: stuck ? "Opens Pairs. The top there says whether the Entwine server answers." : "Ask a friend to pair. A sync plugin that knows Entwine shares it by itself."))
            plugin.OpenSettings(SettingsWindow.Page.Pairs);

        Ui.EndCard();
    }
}
