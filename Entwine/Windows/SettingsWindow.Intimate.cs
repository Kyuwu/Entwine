using System;
using System.IO;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiFileDialog;
using Entwine.Companions;
using Entwine.Sound;

namespace Entwine.Windows;

/// <summary>
/// The Intimate page: what is set once about intimate mode and then left alone. Its look, whether the menu's presses
/// go to the partner, and rocking when no animation loops; how the climax comes; its sounds; and how the menu is
/// brought back. The mode's own switch is on the Intimate card of the Touch tab, its key on the Keys page. Only shown
/// with adult content on.
/// </summary>
internal sealed partial class SettingsWindow
{
    /// <summary> Where the user picks their own sound files: drawn with the window, shown only while open. </summary>
    private readonly FileDialogManager soundPicker = new();

    private static readonly string[] SoundChoices = ["Default", "My files", "Off"];

    /// <summary>
    /// One kind of sound on a row: where it comes from (the default, the user's own files, or none), a button to pick
    /// the files, and one to hear a sound of it.
    /// </summary>
    private void DrawSoundRow(SoundKind kind, string label, string what)
    {
        var button = ImGui.GetFrameHeight();
        var gap = 4f * S;
        var files = Config.FilesOf(kind);
        Ui.BeginRow(label,
            $"Default: a Penumbra mod's {SoundService.PathOf(kind)} if one is on, else Entwine's stand-in. My files: WAV, Ogg, MP3 or .scd files you pick, one at random each time (up to {SoundFiles.MostFiles}, {SoundFiles.MostSeconds:F0} s each). Off: no {what}.",
            Ui.RowControl);
        ImGui.SetNextItemWidth(Ui.RowControl - 2f * (button + gap));
        var choice = (int)Config.SourceOf(kind);
        if (ImGui.BeginCombo("##source", SoundChoices[Math.Clamp(choice, 0, SoundChoices.Length - 1)]))
        {
            for (var i = 0; i < SoundChoices.Length; i++)
            {
                if (!ImGui.Selectable(SoundChoices[i], i == choice) || i == choice)
                    continue;

                // My files without any picked yet: the picker opens right away.
                if ((SoundSource)i == SoundSource.Files && files.Count == 0)
                {
                    PickSounds(kind, label);
                    continue;
                }

                Config.SetSource(kind, (SoundSource)i);
                Config.Save();
                plugin.Sounds?.Refresh();
            }

            ImGui.EndCombo();
        }

        ImGui.SameLine(0f, gap);
        var picked = files.Count == 0 ? "None picked yet." : string.Join("\n", files.ConvertAll(Path.GetFileName));
        if (Ui.IconButton("pick", FontAwesomeIcon.FolderOpen, $"Pick your own {what}.\n{picked}"))
            PickSounds(kind, label);

        ImGui.SameLine(0f, gap);
        var playing = plugin.Sounds?.Playing(kind) ?? string.Empty;
        ImGui.BeginDisabled(Config.SourceOf(kind) == SoundSource.Off || plugin.Sounds is not { On: true });
        if (Ui.IconButton("try", FontAwesomeIcon.Play, playing.Length > 0 ? $"Play one. Now: {playing}." : "Play one."))
            plugin.Sounds?.Try(kind);
        ImGui.EndDisabled();
        Ui.EndRow();
    }

    /// <summary> Opens the picker for one kind's files; what is picked replaces what was, and is played from then on. </summary>
    private void PickSounds(SoundKind kind, string label)
    {
        var files = Config.FilesOf(kind);
        var start = files.Count > 0 && Path.GetDirectoryName(files[0]) is { Length: > 0 } folder && Directory.Exists(folder)
            ? folder
            : Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
        soundPicker.OpenFileDialog($"{label}: pick your own", SoundFiles.Filter, (ok, paths) =>
        {
            if (!ok || paths is not { Count: > 0 })
                return;

            var mine = Config.FilesOf(kind);
            mine.Clear();
            foreach (var path in paths)
            {
                if (mine.Count < SoundFiles.MostFiles && !string.IsNullOrWhiteSpace(path) && !mine.Contains(path))
                    mine.Add(path);
            }

            Config.SetSource(kind, SoundSource.Files);
            Config.Save();
            plugin.Sounds?.Refresh();
        }, SoundFiles.MostFiles, start, true);
    }

    private void DrawIntimate()
    {
        var on = Config.IntimateMode;
        if (Ui.BeginCard("intimate-mode", on ? Theme.Pink : null))
        {
            // The switch itself is on the Touch tab. While it is off nothing here does anything: one line says so,
            // and the rows are gray.
            if (!on)
            {
                Status("Off", Theme.Muted, "Intimate mode is off. Switch it on in the Touch tab.");
                Ui.RowLine();
            }

            ImGui.BeginDisabled(!on);
            var look = Config.IntimateLook;
            if (Ui.SwitchRow("Wine red and gold look", "Entwine's windows turn wine red and gold while intimate mode is on. Off: they stay pink and blue.", ref look))
            {
                Config.IntimateLook = look;
                Config.Save();
            }

            var share = Config.IntimateShare;
            if (Ui.SwitchRow("Share with my partner",
                    "With a pair made in Entwine, what you press goes to them and what they press comes to you. Off: only your screen.",
                    ref share))
            {
                Config.IntimateShare = share;
                Config.Save();
            }

            var rock = Config.RockWhenStill;
            if (Ui.SwitchRow("Rock when still", "With no looping animation to slow, the hips rock at the pace.", ref rock))
            {
                Config.RockWhenStill = rock;
                Config.Save();
            }

            ImGui.EndDisabled();
        }

        Ui.EndCard();

        // How the climax comes: a longer build-up, and a climax by itself after a while. Both are presses the partner's
        // Entwine already knows, so they work with any partner (Intimate.ClimaxPlan).
        if (Ui.BeginCard("intimate-climax"))
        {
            Ui.Section("The climax");
            ImGui.BeginDisabled(!on);
            var build = Config.ClimaxBuildUp;
            if (Ui.SliderRow("Build-up", "From pressing Climax to the climax. Longer than 6 s: the pace first steps up to the fastest by itself. Slower holds back.",
                    ref build, Intimate.ClimaxPlan.BuildLeast, Intimate.ClimaxPlan.BuildMost, "%.0f s", out var buildDone))
                Config.ClimaxBuildUp = build;
            if (buildDone)
                Config.Save();

            var timer = Config.ClimaxTimer;
            if (Ui.SliderRow("Climax by itself", "After this many minutes at a pace, with the build-up above. 0: never. The menu counts down.",
                    ref timer, 0f, Intimate.ClimaxPlan.TimerMost, timer < 0.5f ? "never" : "%.0f min", out var timerDone))
                Config.ClimaxTimer = MathF.Round(timer);
            if (timerDone)
                Config.Save();

            ImGui.EndDisabled();
        }

        Ui.EndCard();

        // Sounds, played by Entwine itself: the user's own files, a Penumbra mod's, or Entwine's stand-ins.
        if (SoundService.Playable)
        {
            if (Ui.BeginCard("intimate-sounds"))
            {
                Ui.Section("Sounds");
                ImGui.BeginDisabled(!on);
                var sounds = Config.IntimateSounds;
                if (Ui.SwitchRow("Sounds",
                        "A plap each time it goes in, at the pace you go, and sounds at the climax. Pick your own sounds below. Switch off an animation mod's own sound, or you hear both.",
                        ref sounds))
                {
                    Config.IntimateSounds = sounds;
                    Config.Save();
                }

                ImGui.BeginDisabled(!sounds);
                var loud = Config.IntimateVolume * 100f;
                if (Ui.SliderRow("Volume", "On top of the game's own sound effect volume. Muted where the game is.", ref loud, 0f, 100f, "%.0f %%", out var loudDone))
                    Config.IntimateVolume = Math.Clamp(loud / 100f, 0f, 1f);
                if (loudDone)
                    Config.Save();

                DrawSoundRow(SoundKind.Plap, "Plap sounds", "plaps");
                DrawSoundRow(SoundKind.Mouth, "Mouth sounds", "mouth sounds");
                DrawSoundRow(SoundKind.Cum, "Climax sounds", "climax sounds");
                ImGui.EndDisabled();
                ImGui.EndDisabled();
            }

            Ui.EndCard();
        }

        // The menu opens by itself; this is how it comes back once it was closed, and the way out.
        if (Ui.BeginCard("intimate-menu"))
        {
            Ui.Section("The menu");
            ImGui.BeginDisabled(!on);
            var key = plugin.Hotkeys.Of(Hotkeys.Menu);
            if (key != null)
                Command(Hotkeys.Words(key), "shows or hides it");
            Command("/entwine intimate", "brings it back");
            Command("/entwine intimate off", "leaves intimate mode");
            ImGui.EndDisabled();
            if (key == null)
            {
                const string keys = "Choose a key";
                if (Ui.Button(keys, FontAwesomeIcon.Keyboard, tooltip: "A key that shows or hides the menu. On the Keys page."))
                    page = Page.Keys;
            }
        }

        Ui.EndCard();
    }
}
