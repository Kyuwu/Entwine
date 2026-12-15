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
        if (!Ui.BeginCard("intimate-mode", on ? Theme.Pink : null, "intimate-mode"))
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

    private float? mostDragged;

    private static readonly string[] CumDrawers = ["Liquid", "Simple drops"];
    private static readonly string[] CumDepths = ["As the camera says", "Flipped", "Never (on top)"];

    /// <summary> The card for cum: shots, what lands and stays, what flows out of an opening, and how it looks. </summary>
    private void DrawCum()
    {
        var on = Config.IntimateMode;
        if (Ui.BeginCard("intimate-cum", null, "intimate-cum"))
        {
            ImGui.BeginDisabled(!on);
            var cum = Config.CumEnabled;
            if (Ui.CardTitle(FontAwesomeIcon.Tint, "Cum",
                    "Shoots with each pulse of a climax, lands and sticks, runs down the skin and drips. After a climax inside it seeps out, gushes out as the penis comes out and drips for a while. You see it on your screen; a partner with this version of Entwine sees it too.",
                    ref cum))
            {
                Config.CumEnabled = cum;
                Config.Save();
            }

            Ui.RowLine();
            ImGui.BeginDisabled(!cum);
            var shown = Config.CumShown;
            if (Ui.SwitchRow("My partner sees mine", "Your partner's screen shows your cum as you set it here. Off: they don't see yours.", ref shown))
            {
                Config.CumShown = shown;
                Config.Save();
            }

            var leaks = Config.CumLeaks;
            if (Ui.SwitchRow("Flows out of holes", "After a climax inside, it seeps out round the penis, gushes out when it comes out, runs down and drips.", ref leaks))
            {
                Config.CumLeaks = leaks;
                Config.Save();
            }

            Ui.RowLine();
            Ui.Section("How mine looks");
            var colour = Config.CumColour;
            if (Ui.ColourRow("Colour", "Right click: back to the usual off-white.", ref colour, Fluid.FluidLook.UsualColour))
            {
                Config.CumColour = colour;
                Config.Save();
            }

            var amount = Config.CumAmount * 100f;
            if (Ui.SliderRow("Amount", "How much comes out with each pulse, and how far it flies.", ref amount, 0f, 100f, "%.0f %%", 60f, out var amountDone))
                Config.CumAmount = Math.Clamp(amount / 100f, 0f, 1f);
            if (amountDone)
                Config.Save();

            var thick = Config.CumThickness * 100f;
            if (Ui.SliderRow("Thickness", "Thin runs and drips quickly; thick clings, strings and stays milky.", ref thick, 0f, 100f, "%.0f %%", 50f, out var thickDone))
                Config.CumThickness = Math.Clamp(thick / 100f, 0f, 1f);
            if (thickDone)
                Config.Save();

            var stays = Config.CumStays;
            if (Ui.ChoiceRow("Stays", "How long it stays once it has landed before it fades. Clean up takes it all away at once.", ref stays, Fluid.FluidLook.StaysLabels))
            {
                Config.CumStays = Math.Clamp(stays, 0, Fluid.FluidLook.StaysLabels.Length - 1);
                Config.Save();
            }

            Ui.RowLine();
            Ui.Section("Drawing");
            var drawer = Config.CumDrawer;
            if (Ui.ChoiceRow("Look", "Liquid: drawn into the game's picture, shiny and see-through where thin. Simple drops: plain drops drawn over the game, for when the liquid looks wrong.", ref drawer, CumDrawers))
            {
                Config.CumDrawer = Math.Clamp(drawer, 0, CumDrawers.Length - 1);
                Config.Save();
            }

            var depth = Config.CumDepth;
            if (Ui.ChoiceRow("Hidden behind things", "If the liquid shows through bodies, or never shows at all, try Flipped. Never draws it over everything.", ref depth, CumDepths))
            {
                Config.CumDepth = Math.Clamp(depth, 0, CumDepths.Length - 1);
                Config.Save();
            }

            // Taken when the slider is let go: a new number of drops starts the drops afresh.
            var most = mostDragged ?? Config.CumMost;
            if (Ui.SliderRow("Most drops", "How many drops there may be at once. Fewer is lighter on your computer. Changing it clears what is out.", ref most, Fluid.FluidSim.LeastDrops, Fluid.FluidSim.MostDrops, "%.0f", 3000f, out var mostDone))
                mostDragged = most;
            if (mostDone)
            {
                Config.CumMost = (int)MathF.Round(most);
                Config.Save();
                mostDragged = null;
            }

            Ui.RowLine();
            if (Ui.Button("Clean up", FontAwesomeIcon.Broom, tooltip: "Takes all of it away, on your partner's screen too. Also /entwine clean."))
                plugin.Fluid.RequestClean();
            ImGui.SameLine(0f, 8f * S);
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Faint, plugin.FluidDrawer.Failure != null && Config.CumDrawer == 0 ? "The liquid could not be drawn, so simple drops show." : plugin.Fluid.Status);
            ImGui.EndDisabled();
            ImGui.EndDisabled();
        }

        Ui.EndCard();
    }

    /// <summary> The cards under the body's own: the sounds, the guide lines, and the keys and commands of the menu. </summary>
    public void DrawRest()
    {
        var on = Config.IntimateMode;
        DrawCum();

        if (GuideMarks.TakeScroll("intimate-sounds"))
            ImGui.SetScrollY(MathF.Max(0f, ImGui.GetCursorPosY() - ImGui.GetStyle().ItemSpacing.Y));
        if (Ui.BeginCard("intimate-sounds", null, "intimate-sounds"))
        {
            ImGui.BeginDisabled(!on);
            var sounds = Config.IntimateSounds;
            if (Ui.CardTitle(FontAwesomeIcon.VolumeUp, "Sounds",
                    "A slide each way and a hit at the bottom of every stroke, by how fast and how wet it is, and sounds at the climax. Only you hear them. The speaker button on the menu switches them too. With an animation mod that has its own sounds you hear both.",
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

            var carries = Config.SoundDistance;
            if (Ui.SliderRow("Distance", "How far from the camera you still hear them. Up close they are at full volume; further away they get quieter and duller.", ref carries,
                    SoundPlace.LeastCarries, SoundPlace.MostCarries, "%.0f m", SoundPlace.UsualCarries, out var carriesDone))
                Config.SoundDistance = Math.Clamp(carries, SoundPlace.LeastCarries, SoundPlace.MostCarries);
            if (carriesDone)
                Config.Save();

            var sides = Config.SoundSides;
            if (Ui.SwitchRow("Left and right", "Sounds come from where they happen: more in the left or the right ear. Off: the same in both.", ref sides))
            {
                Config.SoundSides = sides;
                Config.Save();
            }

            var background = Config.SoundMuteInBackground;
            if (Ui.SwitchRow("Mute while tabbed out", "No sounds while the game is not the window in front.", ref background))
            {
                Config.SoundMuteInBackground = background;
                Config.Save();
                plugin.Sounds?.Refresh();
            }

            Ui.RowLine();
            Ui.Section("What plays");
            DrawSoundRow(SoundKind.Plap, "Plap sounds", "plaps", "A hit at the deepest point of each stroke, picked by how fast and how wet it is.",
                Config.ThrustVolume, value => Config.ThrustVolume = value);
            DrawSoundRow(null, "Slides", "slides", "A slide for each way of a stroke, and a sound for going in and for coming out. They go with Entwine's own plap sounds.",
                Config.SlideVolume, value => Config.SlideVolume = value);
            DrawSoundRow(SoundKind.Mouth, "Mouth sounds", "mouth sounds", "A wet sound with each stroke in a mouth, wetter when deep, a pop when it leaves and a swallow at a climax.",
                Config.MouthVolume, value => Config.MouthVolume = value);
            var gags = Config.GagSounds;
            if (Ui.SwitchRow("Gags", "Gagging when it goes very deep in a mouth. A voice, so it has its own switch. Goes with Entwine's own mouth sounds.", ref gags))
            {
                Config.GagSounds = gags;
                Config.Save();
            }

            DrawSoundRow(SoundKind.Cum, "Climax sounds", "climax sounds", "A sound with each pulse of a climax, by where it lands: inside, in a mouth or outside.",
                Config.CumVolume, value => Config.CumVolume = value);
            DrawSoundRow(SoundKind.Moan, "Moans", "moans", "A moan now and then, more often the harder it goes, and one with a climax. Entwine has none of its own: pick your files with the folder button.",
                Config.MoanVolume, value => Config.MoanVolume = value);

            Ui.RowLine();
            Ui.Section("How it sounds");
            var wet = Config.SoundWetness;
            if (Ui.ChoiceRow("Wetness", "Builds by itself: dry at first, wetter with every stroke, soaked after a climax inside. Or keep it one way.", ref wet, WetnessChoices))
            {
                Config.SoundWetness = Math.Clamp(wet, 0, WetnessChoices.Length - 1);
                Config.Save();
            }

            var weight = Config.SoundWeight;
            if (Ui.ChoiceRow("Weight", "How heavy hits land. Heavy puts a low thump under more of them.", ref weight, WeightChoices))
            {
                Config.SoundWeight = Math.Clamp(weight, 0, WeightChoices.Length - 1);
                Config.Save();
            }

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


    private static readonly string[] WetnessChoices = ["Builds by itself", "Always dry", "Always wet", "Always sloppy"];
    private static readonly string[] WeightChoices = ["Soft", "Natural", "Heavy"];

    /// <summary> One kind of sound on a row: how loud it is next to the others, a button to hear one, a button for the user's own files, and its switch. Slides (no kind) have no files of the user's own. </summary>
    private void DrawSoundRow(SoundKind? kind, string label, string what, string help, float volume, Action<float> setVolume)
    {
        var button = ImGui.GetFrameHeight();
        var gap = 4f * S;
        var control = SoundRowControl;
        var mine = kind is { } k ? Config.SoundsOf(k) : null;
        var files = mine?.Files;
        var ownFiles = mine is { Source: SoundSource.Files } && files is { Count: > 0 };
        var on = mine != null ? mine.Source != SoundSource.Off : Config.SlideSounds;

        Ui.BeginRow(label, $"{help} The slider sets how loud the {what} are next to the rest.", control);
        ImGui.BeginDisabled(!on);
        ImGui.SetNextItemWidth(control - 2f * (button + gap) - (Ui.SwitchSize.X + gap));
        var shown = volume * 100f;
        if (ImGui.SliderFloat("##volume", ref shown, 0f, 150f, "%.0f %%") && float.IsFinite(shown))
            setVolume(Math.Clamp(shown / 100f, 0f, 1.5f));
        if (ImGui.IsItemDeactivatedAfterEdit())
            Config.Save();
        if (Ui.RightClickResets(ref shown, 100f, "%.0f %%"))
        {
            setVolume(1f);
            Config.Save();
        }

        ImGui.EndDisabled();

        ImGui.SameLine(0f, gap);
        if (kind is { } heard)
        {
            var playing = plugin.Sounds?.Playing(heard) ?? string.Empty;
            ImGui.BeginDisabled(!on || plugin.Sounds is not { On: true });
            if (Ui.IconButton("try", FontAwesomeIcon.Play, playing.Length > 0 ? $"Play one. Now: {playing}." : "Play one."))
                plugin.Sounds?.Try(heard);
            ImGui.EndDisabled();

            ImGui.SameLine(0f, gap);
            var picked = files is { Count: > 0 } ? string.Join("\n", files.ConvertAll(Path.GetFileName)) : "None picked.";
            var back = heard == SoundKind.Moan ? "Right-click: forget them." : "Right-click: back to Entwine's own.";
            if (Ui.IconButton("pick", FontAwesomeIcon.FolderOpen,
                    $"Use your own files for the {what}: WAV, Ogg, MP3 or .scd, one at random each time (up to {SoundFiles.MostFiles}, {SoundFiles.MostSeconds:F0} s each).\n{picked}{(files is { Count: > 0 } ? "\n" + back : string.Empty)}",
                    ownFiles ? Theme.Pink : null))
                PickSounds(heard, label);
            if (files is { Count: > 0 } && ImGui.IsItemHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Right))
            {
                files.Clear();
                if (mine!.Source == SoundSource.Files)
                    mine.Source = heard == SoundKind.Moan ? SoundSource.Off : SoundSource.Own;
                Config.Save();
                plugin.Sounds?.Refresh();
            }
        }
        else
        {
            ImGui.Dummy(new Vector2(2f * button + gap, button));
        }

        ImGui.SameLine(0f, gap);
        var flipped = on;
        if (Ui.Switch("##on", ref flipped))
        {
            if (mine == null)
            {
                Config.SlideSounds = flipped;
                Config.Save();
            }
            else if (!flipped)
            {
                mine.Source = SoundSource.Off;
                Config.Save();
                plugin.Sounds?.Refresh();
            }
            else if (files is { Count: > 0 })
            {
                mine.Source = SoundSource.Files;
                Config.Save();
                plugin.Sounds?.Refresh();
            }
            else if (kind == SoundKind.Moan)
            {
                PickSounds(SoundKind.Moan, label);
            }
            else
            {
                mine.Source = SoundSource.Own;
                Config.Save();
                plugin.Sounds?.Refresh();
            }
        }

        if (kind == SoundKind.Moan && files is not { Count: > 0 } && ImGui.IsItemHovered())
            Ui.Tooltip("Pick your own moans first: Entwine has none of its own.");
        Ui.EndRow();
    }

    /// <summary> How wide the controls of a sound's row are: its volume, two buttons and its switch. </summary>
    private static float SoundRowControl => 236f * S;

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
