using System;
using System.IO;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiFileDialog;
using Entwine.Intimate;
using Entwine.Sound;

namespace Entwine.Windows;

/// <summary> What the Intimate tab of the main window has for every character at once. </summary>
internal sealed class IntimatePanel
{
    private readonly Plugin plugin;

    public IntimatePanel(Plugin plugin) => this.plugin = plugin;

    private Configuration Config => plugin.Configuration;

    private static float S => Theme.Scale;

    /// <summary> What the first card said the mode was doing when it was last drawn, for the checks. </summary>
    internal static string StatusSeen { get; private set; } = string.Empty;

    /// <summary> The label of the button that opens the menu, for the checks. </summary>
    internal const string OpenMenuLabel = "Open the menu";

    /// <summary> The picker for the user's own sound files, while it is open: drawn with the window, after everything else. </summary>
    public void DrawDialogs() => soundPicker.Draw();

    /// <summary> The first card: the mode's switch, what it is doing, the button that opens its menu, and who and what it reaches. </summary>
    public void DrawMode()
    {
        var on = Config.IntimateMode;
        if (!Ui.BeginCard("intimate-mode", on ? Theme.Pink : null))
        {
            Ui.EndCard();
            return;
        }

        if (Ui.CardTitle(FontAwesomeIcon.Fire, "Intimate mode", "Starts by itself once a penis goes in. A small menu then sets the pace and the climax, for both of you.", ref on))
        {
            Config.IntimateMode = on;
            Config.Save();
        }

        Ui.RowLine();

        var (running, with) = on && plugin.Intimate is { } service ? service.Status : (false, string.Empty);
        ImGui.BeginDisabled(!running);
        if (Ui.Button(OpenMenuLabel, FontAwesomeIcon.ExternalLinkAlt,
                tooltip: running ? "Shows the menu with the pace and the climax." : on ? "The menu opens once intimate mode is going on." : "Intimate mode is off."))
            plugin.Intimate?.OpenMenu();
        ImGui.EndDisabled();
        ImGui.SameLine(0f, 8f * S);
        ImGui.AlignTextToFramePadding();
        StatusSeen = !on
            ? "Off."
            : running ? (with.Length > 0 ? $"Going on with {with}." : "Going on.") : "Waiting: it starts once a penis goes in.";
        ImGui.TextColored(running ? Theme.Pink : Theme.Faint, StatusSeen);

        Ui.RowLine();
        ImGui.BeginDisabled(!on);
        var share = Config.IntimateShare;
        if (Ui.SwitchRow("Share with my partner",
                "With a pair made in Entwine, what you press goes to them and what they press comes to you. Off: only your screen.",
                ref share))
        {
            Config.IntimateShare = share;
            Config.Save();
        }

        var look = Config.IntimateLook;
        if (Ui.SwitchRow("Wine red and gold look", "Entwine's windows turn wine red and gold while intimate mode is on. Off: they stay pink and blue.", ref look))
        {
            Config.IntimateLook = look;
            Config.Save();
        }

        ImGui.EndDisabled();
        Ui.EndCard();
    }

    /// <summary> The second card: the pace and the climax, with what the user's own body (<paramref name="name"/>) shows of the climax. </summary>
    public void DrawPace(PartsEditor parts, string? name)
    {
        if (Ui.BeginCard("intimate-pace"))
        {
            Ui.CardTitle(FontAwesomeIcon.Heartbeat, "Pace and climax", "How a round goes and how it ends. The buttons on the menu set the pace.");
            Ui.RowLine();
            ImGui.BeginDisabled(!Config.IntimateMode);
            var rock = Config.RockWhenStill;
            if (Ui.SwitchRow("Rock when still", "With no looping animation to slow, the hips rock at the pace.", ref rock))
            {
                Config.RockWhenStill = rock;
                Config.Save();
            }

            var build = Config.ClimaxBuildUp;
            if (Ui.SliderRow("Build-up", "From pressing Climax to the climax. Longer than 6 s: the pace first steps up to the fastest by itself. Slower holds back.",
                    ref build, Intimate.ClimaxPlan.BuildLeast, Intimate.ClimaxPlan.BuildMost, "%.0f s", Deform.Climax.BuildFor, out var buildDone))
                Config.ClimaxBuildUp = build;
            if (buildDone)
                Config.Save();

            var timer = Config.ClimaxTimer;
            if (Ui.SliderRow("Climax by itself", "After this many minutes at a pace, with the build-up above. 0: never. The menu counts down.",
                    ref timer, 0f, Intimate.ClimaxPlan.TimerMost, timer < 0.5f ? "never" : "%.0f min", 0f, out var timerDone, "never"))
                Config.ClimaxTimer = MathF.Round(timer);
            if (timerDone)
                Config.Save();

            if (name != null)
                parts.DrawClimax(name);
            ImGui.EndDisabled();
        }

        Ui.EndCard();
    }

    /// <summary> The cards under the body's own: the sounds, the guide lines, and the keys and commands of the menu. </summary>
    public void DrawRest()
    {
        var on = Config.IntimateMode;
        if (Ui.BeginCard("intimate-sounds"))
        {
            ImGui.BeginDisabled(!on);
            var sounds = Config.IntimateSounds;
            if (Ui.CardTitle(FontAwesomeIcon.VolumeUp, "Sounds",
                    "A plap each time it goes in, at the pace you go, and sounds at the climax. Only you hear them. The speaker button on the menu switches them too. With an animation mod that has its own sounds you hear both.",
                    ref sounds))
            {
                Config.IntimateSounds = sounds;
                Config.Save();
            }

            Ui.RowLine();
            ImGui.BeginDisabled(!sounds);
            var loud = Config.IntimateVolume * 100f;
            if (Ui.SliderRow("Volume", "On top of the game's own sound effect volume. Muted where the game is.", ref loud, 0f, 100f, "%.0f %%", Configuration.Defaults.IntimateVolume * 100f, out var loudDone))
                Config.IntimateVolume = Math.Clamp(loud / 100f, 0f, 1f);
            if (loudDone)
                Config.Save();

            DrawSoundRow(SoundKind.Plap, "Plap sounds", "plaps");
            DrawSoundRow(SoundKind.Mouth, "Mouth sounds", "mouth sounds");
            DrawSoundRow(SoundKind.Cum, "Climax sounds", "climax sounds");
            DrawSoundRow(SoundKind.Moan, "Moans", "moans");
            ImGui.EndDisabled();
            ImGui.EndDisabled();
        }

        Ui.EndCard();

        if (Ui.BeginCard("intimate-guides"))
        {
            var guides = Config.ShowGuides;
            if (Ui.CardTitle(FontAwesomeIcon.DraftingCompass, "Guide lines", "Drawn over the game while a penis or another plug is linked. Only you see them.", ref guides))
            {
                Config.ShowGuides = guides;
                Config.Save();
            }

            Ui.RowLine();
            ImGui.BeginDisabled(!guides);
            var path = Config.GuidePath;
            if (Ui.SwitchRow("Path and bones", "Blue: the path it bends along. Orange dots: its bones.", ref path))
            {
                Config.GuidePath = path;
                Config.Save();
            }

            var opening = Config.GuideOpening;
            if (Ui.SwitchRow("Opening", "Pink: the way in, and the edge of a vagina or anus as it is spread, taken from the body's own skin.", ref opening))
            {
                Config.GuideOpening = opening;
                Config.Save();
            }

            var room = Config.GuideRoom;
            if (Ui.SwitchRow("Room inside", "Green: the room inside the body that what is in keeps to.", ref room))
            {
                Config.GuideRoom = room;
                Config.Save();
            }

            ImGui.EndDisabled();
        }

        Ui.EndCard();

        if (Ui.BeginCard("intimate-menu"))
        {
            Ui.CardTitle(FontAwesomeIcon.Keyboard, "Shortcuts");
            Ui.RowLine();
            ImGui.BeginDisabled(!on);
            var key = plugin.Hotkeys.Of(Hotkeys.Menu);
            if (key != null)
                Command(Hotkeys.Words(key), "shows or hides the menu");
            Command("/entwine intimate", "brings the menu back");
            Command("/entwine intimate off", "leaves intimate mode");
            ImGui.EndDisabled();
            if (key == null)
            {
                const string keys = "Choose a key";
                if (Ui.Button(keys, FontAwesomeIcon.Keyboard, tooltip: "A key that shows or hides the menu. On the Keys page of the settings."))
                    plugin.OpenSettings(SettingsWindow.Page.Keys);
            }
        }

        Ui.EndCard();
    }

    private static void Command(string command, string does)
    {
        ImGui.TextColored(Theme.Blue, command);
        ImGui.SameLine(170f * S);
        ImGui.TextColored(Theme.Muted, does);
    }

    /// <summary> Where the user picks their own sound files: drawn with the window, shown only while open. </summary>
    private readonly FileDialogManager soundPicker = new();

    private static readonly string[] SoundChoices = ["Entwine's", "My files", "Off"];

    /// <summary> One kind of sound on a row: what it plays (Entwine's own, the user's own files, or nothing), a button to pick the files, and one to hear a sound of it. </summary>
    private void DrawSoundRow(SoundKind kind, string label, string what)
    {
        var button = ImGui.GetFrameHeight();
        var gap = 4f * S;
        var mine = Config.SoundsOf(kind);
        var files = mine.Files;
        var ownToo = kind != SoundKind.Moan;
        var theirs = $"My files: WAV, Ogg, MP3 or .scd files you pick, one at random each time (up to {SoundFiles.MostFiles}, {SoundFiles.MostSeconds:F0} s each). Off: no {what}.";
        Ui.BeginRow(label,
            ownToo ? $"Entwine's: the sounds Entwine makes itself. {theirs}" : $"A moan now and then while it goes on, more often the harder it goes, and one with a climax. {theirs}",
            Ui.RowControl);
        ImGui.SetNextItemWidth(Ui.RowControl - 2f * (button + gap));
        var choice = (int)mine.Source;
        if (ImGui.BeginCombo("##source", SoundChoices[Math.Clamp(choice, 0, SoundChoices.Length - 1)]))
        {
            for (var i = ownToo ? 0 : 1; i < SoundChoices.Length; i++)
            {
                if (!ImGui.Selectable(SoundChoices[i], i == choice) || i == choice)
                    continue;

                if ((SoundSource)i == SoundSource.Files && files.Count == 0)
                {
                    PickSounds(kind, label);
                    continue;
                }

                mine.Source = (SoundSource)i;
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
        ImGui.BeginDisabled(mine.Source == SoundSource.Off || plugin.Sounds is not { On: true });
        if (Ui.IconButton("try", FontAwesomeIcon.Play, playing.Length > 0 ? $"Play one. Now: {playing}." : "Play one."))
            plugin.Sounds?.Try(kind);
        ImGui.EndDisabled();
        Ui.EndRow();
    }

    /// <summary> Opens the picker for one kind's files; what is picked replaces what was, and is played from then on. </summary>
    private void PickSounds(SoundKind kind, string label)
    {
        var files = Config.SoundsOf(kind).Files;
        var start = files.Count > 0 && Path.GetDirectoryName(files[0]) is { Length: > 0 } folder && Directory.Exists(folder)
            ? folder
            : Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
        soundPicker.OpenFileDialog($"{label}: pick your own", SoundFiles.Filter, (ok, paths) =>
        {
            if (!ok || paths is not { Count: > 0 })
                return;

            var choice = Config.SoundsOf(kind);
            var mine = choice.Files;
            mine.Clear();
            foreach (var path in paths)
            {
                if (mine.Count < SoundFiles.MostFiles && !string.IsNullOrWhiteSpace(path) && !mine.Contains(path))
                    mine.Add(path);
            }

            choice.Source = SoundSource.Files;
            Config.Save();
            plugin.Sounds?.Refresh();
        }, SoundFiles.MostFiles, start, true);
    }
}
