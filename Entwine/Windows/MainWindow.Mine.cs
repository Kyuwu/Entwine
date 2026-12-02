using Dalamud.Bindings.ImGui;
using Entwine.Deform;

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
                ImGui.Spacing();
                ImGui.PushTextWrapPos(0f);
                ImGui.TextDisabled("Log in to a character first. This tab holds the parts of the character you are playing.");
                ImGui.PopTextWrapPos();
                return;
            }

            Section("Sharing with pairs");
            if (Tick("Share my setup with my pairs", Config.ShareWithPairs, out var share,
                    "Lets a sync plugin pick up the parts you switched on below and pass them to your pairs, who then see your character with exactly those parts. Only the parts that are on are passed: their bones and their settings. Not your name, and nothing about what your character does. Entwine itself still sends nothing; without a sync plugin that supports it, nothing leaves this computer."))
            {
                Config.ShareWithPairs = share;
                Config.Save();
                deformer.Refresh();
            }

            DrawSharingStatus(name);

            Section($"{name}'s parts");
            var member = deformer.Find(name);
            if (member == null)
            {
                ImGui.AlignTextToFramePadding();
                ImGui.TextDisabled("Your character is not in the scene, so its body cannot be checked.");
                ImGui.SameLine();
                if (ImGui.SmallButton("Add myself"))
                    deformer.Add(local);
            }

            DrawSetupBody(name);
        }
    }

    /// <summary> In plain words: is the user's setup going out, and whose setups came in. </summary>
    private void DrawSharingStatus(string name)
    {
        var deformer = plugin.Deformer;
        ImGui.Indent(24f * Theme.Scale);
        ImGui.PushTextWrapPos(0f);

        if (!Config.ShareWithPairs)
        {
            ImGui.TextDisabled("Off. Nothing about your character leaves this computer.");
        }
        else if (deformer.LastAskedForLocal == 0)
        {
            ImGui.TextColored(Warn, "Waiting. No sync plugin has asked for your setup yet.");
            ImGui.TextDisabled("It is passed on as soon as you run a sync plugin that supports Entwine.");
        }
        else
        {
            var mine = Config.SavedSetup(name);
            ImGui.TextColored(Good, $"A sync plugin picked up your setup {Ago(deformer.LastAskedForLocal)}.");
            ImGui.TextDisabled(mine == null ? "It passes on the default parts." : $"It passes on: {Summary(mine)}.");
        }

        var count = 0;
        foreach (var received in deformer.Pairs.All)
        {
            if (!received.Settled)
                continue;

            if (count++ == 0)
                ImGui.TextUnformatted(Config.AcceptFromPairs ? "From your pairs right now:" : "Sent by your pairs, but not used (switched off on the Scene tab):");
            ImGui.BulletText($"{received.Name}: {Summary(received.Setup)}");
        }

        if (count == 0 && deformer.LastReceived != 0)
            ImGui.TextDisabled("No pair nearby is sending a setup right now.");

        ImGui.PopTextWrapPos();
        ImGui.Unindent(24f * Theme.Scale);
    }
}
