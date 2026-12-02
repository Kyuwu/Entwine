using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace Entwine.Windows;

/// <summary>
/// The My character tab: the parts of the character the user is playing, and whether they are shared with the
/// user's pairs. This is the setup that is the user's own to decide; everybody else decides theirs.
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
                Ui.Wrapped("Log in to a character first. This tab holds the parts of the character you are playing.");
                return;
            }

            DrawSharingCard(name);

            if (deformer.Find(name) == null)
            {
                if (Ui.BeginCard("absent", Theme.Warn))
                {
                    ImGui.AlignTextToFramePadding();
                    ImGui.TextColored(Theme.Muted, "Your character is not in the scene, so its body cannot be checked.");
                    if (Ui.Button("Add myself to the scene", FontAwesomeIcon.Plus, primary: true))
                        deformer.Add(local);
                }

                Ui.EndCard();
            }

            parts.Draw(name, mine: true);
        }
    }

    /// <summary> One card: is the user's setup going out, and whose setups came in. </summary>
    private void DrawSharingCard(string name)
    {
        var deformer = plugin.Deformer;
        var share = Config.ShareWithPairs;
        if (!Ui.BeginCard("sharing", share ? Theme.Pink : null))
        {
            Ui.EndCard();
            return;
        }

        if (Ui.SwitchRow("Share my setup through a sync plugin",
                "A sync plugin that supports Entwine passes the parts you switched on to your pairs there, and nothing about what your character does. Pairs you make in Entwine itself (settings, Pairs page) do not need this.",
                ref share))
        {
            Config.ShareWithPairs = share;
            Config.Save();
            deformer.Refresh();
        }

        if (Config.ShareWithPairs)
        {
            if (deformer.LastAskedForLocal == 0)
            {
                Ui.Pill("waiting", Theme.Warn, framed: false);
                ImGui.SameLine(0f, 8f * Theme.Scale);
                Ui.Wrapped("No sync plugin has asked for your setup yet. It is passed on as soon as you run one that supports Entwine.");
            }
            else
            {
                var mine = Config.SavedSetup(name);
                Ui.Pill("shared", Theme.Good, framed: false);
                ImGui.SameLine(0f, 8f * Theme.Scale);
                Ui.Wrapped($"Picked up {Words.Ago(deformer.LastAskedForLocal)}: {(mine == null ? "the default parts" : Words.Summary(mine))}.");
            }
        }

        DrawOwnPairsLine();

        var count = 0;
        foreach (var received in deformer.AllReceived())
        {
            if (!received.Settled)
                continue;

            if (count++ == 0)
            {
                Ui.RowLine();
                ImGui.TextColored(Theme.Muted, Config.AcceptFromPairs ? "From your pairs right now" : "Sent by your pairs, but not used (switched off in the settings)");
            }

            Ui.Dot(Theme.Blue, framed: false);
            ImGui.SameLine(0f, 7f * Theme.Scale);
            ImGui.TextUnformatted(received.Name);
            ImGui.SameLine(0f, 8f * Theme.Scale);
            ImGui.TextColored(Theme.Muted, Words.Summary(received.Setup));
        }

        Ui.EndCard();
    }

    /// <summary> One line about the people paired with in Entwine itself, when there are any. </summary>
    private void DrawOwnPairsLine()
    {
        if (!Config.PairingEnabled)
            return;

        var pairing = plugin.Pairing;
        var mine = 0;
        var here = 0;
        foreach (var link in Config.Links ?? [])
        {
            if (pairing.Identity.Length == 0 || !link.IsFor(pairing.Identity))
                continue;

            mine += link.Share ? 1 : 0;
            here += pairing.IsHere(link) ? 1 : 0;
        }

        if (mine == 0 && here == 0)
            return;

        Ui.Pill("paired", Theme.Good, framed: false);
        ImGui.SameLine(0f, 8f * Theme.Scale);
        Ui.Wrapped($"Your setup goes to {Words.Count(mine, "pair")} you made in Entwine{(here > 0 ? $"; {here} of them nearby" : string.Empty)}.");
    }
}
