using System;
using System.IO;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiFileDialog;
using Entwine.Sound;

namespace Entwine.Windows;

/// <summary> What the Intimate tab of the main window has for every character at once. </summary>
internal sealed partial class IntimatePanel
{
    private readonly Plugin plugin;

    public IntimatePanel(Plugin plugin) => this.plugin = plugin;

    private Configuration Config => plugin.Configuration;

    private static float S => Theme.Scale;

    /// <summary> What the first card said the mode was doing when it was last drawn, for the checks. </summary>
    internal static string StatusSeen { get; private set; } = string.Empty;

    /// <summary> The label of the button that shows the menu, for the checks. </summary>
    internal const string OpenMenuLabel = "Show the menu";

    /// <summary> The button that starts a round alone, what it says under the mouse, and what stands beside it. </summary>
    internal const string StartLabel = "Start", StartTip = "Starts on your own and opens the menu. Whoever joins you is in it.\nWith Touch myself on, touching yourself starts it too. Also /entwine intimate and its key.",
        StartWords = "Or by itself, once something goes in.";

    /// <summary> For the checks: Start was drawn and could be pressed. </summary>
    internal static bool StartSeen { get; private set; }

    /// <summary> Whether the first card had the button that shows the menu when it was last drawn: only while the mode is going on. For the checks. </summary>
    internal static bool MenuButtonSeen { get; private set; }

    /// <summary> Whether the first card had Start again when it was last drawn: only after a round was ended while something is still in. For the checks. </summary>
    internal static bool StartAgainSeen { get; private set; }

    /// <summary> The button after the reason nothing goes in, as last drawn ("Change mine", "Change"); empty while there was none. For the checks. </summary>
    internal static string WhyButtonSeen { get; private set; } = string.Empty;

    /// <summary> What the card says after a round was ended, until nothing is in. </summary>
    internal const string RoundEnded = "Round ended. It starts again once you pull out.", StartAgainLabel = "Start again";

    /// <summary> The picker for the user's own sound files, while it is open: drawn with the window, after everything else. </summary>
    public void DrawDialogs() => soundPicker.Draw();

    /// <summary> The first card: the intimate mode switch, what it is doing or why nothing goes in, and Show the menu.
    /// Returns true when the button after the reason was pressed. </summary>
    public bool DrawMode(string why, string? whyButton = null, string? whyTip = null)
    {
        var pressed = false;
        var on = Config.IntimateMode;
        if (!Ui.BeginCard("intimate-mode", on ? Theme.Pink : null, "intimate-mode"))
        {
            Ui.EndCard();
            return false;
        }

        if (Ui.CardTitle(FontAwesomeIcon.Fire, "Intimate mode", "Starts by itself once something goes in, or on your own with Start. A small menu sets the pace and the climax.", ref on))
        {
            Config.IntimateMode = on;
            Config.Save();
        }

        Ui.RowLine();
        var top = ImGui.GetCursorPosY();

        var (running, with, left) = on && plugin.Intimate is { } service ? service.Status : (false, string.Empty, false);
        MenuButtonSeen = running;
        StartAgainSeen = StartSeen = false;
        WhyButtonSeen = string.Empty;
        if (running)
        {
            if (Ui.Button(OpenMenuLabel, FontAwesomeIcon.ExternalLinkAlt, tooltip: "Shows the menu with the pace and the climax."))
                plugin.Intimate?.OpenMenu();
            ImGui.SameLine(0f, 8f * S);
        }

        if (left)
        {
            // Ended while something is still in: it waits until it is out, or for Start again.
            StartAgainSeen = true;
            if (Ui.Button(StartAgainLabel, FontAwesomeIcon.Redo, tooltip: "Starts the round again now, at the usual pace. /entwine intimate does too."))
                plugin.Intimate?.OpenMenu();
            ImGui.SameLine(0f, 8f * S);
            DrawStatus(RoundEnded, Theme.Muted, ImGui.GetContentRegionMax().X);
        }
        else if (!running && on && why.Length > 0)
        {
            DrawStart();
            if (whyButton != null)
            {
                var right = ImGui.GetContentRegionMax().X;
                var width = Ui.ButtonWidth(whyButton);
                var line = ImGui.GetCursorPosY();
                DrawStatus(why, Theme.Warn, right - width - 8f * S);
                ImGui.SameLine(right - width);
                ImGui.SetCursorPosY(line);
                pressed = Ui.Button(whyButton, tooltip: whyTip);
                WhyButtonSeen = whyButton;
            }
            else
            {
                DrawStatus(why, Theme.Warn, ImGui.GetContentRegionMax().X);
            }
        }
        else
        {
            var never = plugin.Intimate is { OwnTakesNoPart: true };
            if (on && !running && !never)
                DrawStart();
            DrawStatus(!on ? "Off."
                : never ? PartsEditor.TakesNoPart
                : running ? (with.Length > 0 ? goingWith.Get(0, with, string.Empty, static (a, _) => $"Going on with {a}.") : "Going on alone.")
                : StartWords, running ? Theme.Pink : Theme.Faint, ImGui.GetContentRegionMax().X);
        }

        // Always room for two lines, so what is under the card does not move with what it says.
        ImGui.SetCursorPosY(MathF.Max(ImGui.GetCursorPosY() - ImGui.GetStyle().ItemSpacing.Y, top + ImGui.GetTextLineHeight() * 2f + ImGui.GetStyle().FramePadding.Y + 2f * S));
        ImGui.Dummy(Vector2.Zero);
        Ui.EndCard();
        return pressed;
    }

    /// <summary> How it stands, beside the buttons in front of it: two lines at the most, and with the mouse on it the whole of it. </summary>
    private static void DrawStatus(string words, Vector4 colour, float right)
    {
        StatusSeen = words;
        ImGui.AlignTextToFramePadding();
        var shown = Ui.FitLines(words, MathF.Max(40f * S, right - ImGui.GetCursorPosX()), 2);
        ImGui.PushTextWrapPos(right);
        ImGui.TextColored(colour, shown);
        ImGui.PopTextWrapPos();
        if (!ReferenceEquals(shown, words) && ImGui.IsItemHovered())
            Ui.Tooltip(words);
    }

    /// <summary> Start, in front of the line that says how else it begins; dim with the reason while something keeps the user from being in it alone. </summary>
    private void DrawStart()
    {
        if (plugin.Intimate is not { } service)
            return;

        var may = Config.Works && service.WhyNotAlone.Length == 0 && !service.Stopped;
        ImGui.BeginDisabled(!may);
        if (Ui.Button(StartLabel, FontAwesomeIcon.Play, primary: true, tooltip: StartTip))
            service.OpenMenu();
        ImGui.EndDisabled();
        StartSeen = may;
        if (!may && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            Ui.Tooltip(Config.Works ? service.NotNowWords : Config.OffWords);
        ImGui.SameLine(0f, 8f * S);
    }

    private readonly Phrases goingWith = new();

    /// <summary> How cum from a penis looks: the rows under the bar with Penis picked. </summary>
    private void DrawCumRows()
    {
        var colour = Config.CumColour;
        Ui.NotUsual = Config.CumColour != Configuration.Defaults.CumColour;
        if (Ui.ColourRow("Colour", "Right click: back to the usual off-white.", ref colour, Cum.CumLook.UsualColour))
        {
            Config.CumColour = colour;
            Config.Save();
        }

        var amount = Config.CumAmount * 100f;
        Ui.NotUsual = Differs(Config.CumAmount, Configuration.Defaults.CumAmount);
        if (Ui.SliderRow("Amount", "How much comes out with each pulse, and how far it flies.", ref amount, 0f, 100f, "%.0f %%", Cum.CumLook.UsualAmount * 100f, out var amountDone))
            Config.CumAmount = Math.Clamp(amount / 100f, 0f, 1f);
        if (amountDone)
            Config.Save();

        var thick = Config.CumThickness * 100f;
        Ui.NotUsual = Differs(Config.CumThickness, Configuration.Defaults.CumThickness);
        if (Ui.SliderRow(ThickLabel, ThickHelp, ref thick, 0f, 100f, "%.0f %%", Cum.CumLook.UsualThickness * 100f, out var thickDone))
            Config.CumThickness = Math.Clamp(thick / 100f, 0f, 1f);
        if (thickDone)
            Config.Save();

        var seeThrough = Config.CumSeeThrough * 100f;
        Ui.NotUsual = Differs(Config.CumSeeThrough, Configuration.Defaults.CumSeeThrough);
        if (Ui.SliderRow("See-through", "How see-through it is: 0 is solid, 100 nearly water. The milky clouds stay denser.", ref seeThrough, 0f, 100f, "%.0f %%", Cum.CumLook.UsualSeeThrough * 100f, out var seeThroughDone))
            Config.CumSeeThrough = Math.Clamp(seeThrough / 100f, 0f, 1f);
        if (seeThroughDone)
            Config.Save();

        var stays = Config.CumStays;
        Ui.NotUsual = Config.CumStays != Configuration.Defaults.CumStays;
        if (Ui.ChoiceRow("Stays", "How long it stays once it has landed. Clean up takes it away at once.", ref stays, Cum.CumLook.StaysLabels))
        {
            Config.CumStays = Math.Clamp(stays, 0, Cum.CumLook.StaysMost);
            Config.Save();
        }
    }

    /// <summary> How squirt looks: the rows under the bar with Pussy picked. "Reach" stands where cum has how thick it is. </summary>
    private void DrawSquirtRows()
    {
        var colour = Config.SquirtColour;
        Ui.NotUsual = Config.SquirtColour != Configuration.Defaults.SquirtColour;
        if (Ui.ColourRow("Colour", "Right click: back to the usual clear.", ref colour, Cum.CumLook.SquirtColour))
        {
            Config.SquirtColour = colour;
            Config.Save();
        }

        var amount = Config.SquirtAmount * 100f;
        Ui.NotUsual = Differs(Config.SquirtAmount, Configuration.Defaults.SquirtAmount);
        if (Ui.SliderRow("Amount", "How much comes out with each pulse.", ref amount, 0f, 100f, "%.0f %%", Cum.CumLook.UsualAmount * 100f, out var amountDone))
            Config.SquirtAmount = Math.Clamp(amount / 100f, 0f, 1f);
        if (amountDone)
            Config.Save();

        var far = Config.SquirtFar * 100f;
        Ui.NotUsual = Differs(Config.SquirtFar, Configuration.Defaults.SquirtFar);
        if (Ui.SliderRow(ReachLabel, ReachHelp, ref far, 0f, 100f, "%.0f %%", Cum.CumSim.UsualFar * 100f, out var farDone))
            Config.SquirtFar = Math.Clamp(far / 100f, 0f, 1f);
        if (farDone)
            Config.Save();

        var seeThrough = Config.SquirtSeeThrough * 100f;
        Ui.NotUsual = Differs(Config.SquirtSeeThrough, Configuration.Defaults.SquirtSeeThrough);
        if (Ui.SliderRow("See-through", "How see-through it is: 0 is solid, 100 nearly water.", ref seeThrough, 0f, 100f, "%.0f %%", Cum.CumLook.SquirtSeeThrough * 100f, out var seeThroughDone))
            Config.SquirtSeeThrough = Math.Clamp(seeThrough / 100f, 0f, 1f);
        if (seeThroughDone)
            Config.Save();

        var stays = Config.SquirtStays;
        Ui.NotUsual = Config.SquirtStays != Configuration.Defaults.SquirtStays;
        if (Ui.ChoiceRow("Stays", "How long wet skin and puddles stay. Clean up takes them away at once.", ref stays, Cum.CumLook.StaysLabels))
        {
            Config.SquirtStays = Math.Clamp(stays, 0, Cum.CumLook.StaysMost);
            Config.Save();
        }
    }

    /// <summary> The bar on the Cum card: what the user comes from. The rows under it are those of the one picked. </summary>
    internal static readonly string[] CumFrom = ["Penis", "Pussy"];

    /// <summary> Which of the two the bar showed picked when the card was last drawn, for the checks. </summary>
    internal static int CumFromSeen { get; private set; }

    internal const string NoPussyTip = "Your character has no pussy switched on.", NoPenisTip = "Your character has no penis switched on.";

    internal const string ThickLabel = "Thickness", ThickHelp = "How thick the ropes and drops are.", ReachLabel = "Reach", ReachHelp = "How far it sprays: from a dribble to a long arc.";

    /// <summary> The rows only one of the two has, by its place on the bar: the search finds them there while the other is picked. </summary>
    private static readonly (string Label, string Hint)[][] CumOnlyRows = [[(ThickLabel, ThickHelp)], [(ReachLabel, ReachHelp)]];

    private static readonly FontAwesomeIcon[] CumFromIcons = [Ui.Peg, Ui.Ring];

    /// <summary> What the Cum card says it does. </summary>
    internal const string CumHelp = "Cum or squirt at the climax, or with Cum on the menu. With a penis and a pussy on, a climax with somebody does both. Pairs see it too. Needs Penumbra.";

    /// <summary> Switches one kind of sound on or off: on plays the user's own files when there are some, Entwine's own otherwise; moans need files first. </summary>
    private void SetSound(SoundKind? kind, SoundChoice? mine, bool on, string label)
    {
        if (mine == null)
        {
            Config.SlideSounds = on;
            Config.Save();
            return;
        }

        if (!on)
            mine.Source = SoundSource.Off;
        else if (mine.Files is { Count: > 0 })
            mine.Source = SoundSource.Files;
        else if (kind == SoundKind.Moan)
        {
            PickSounds(SoundKind.Moan, label);
            return;
        }
        else
            mine.Source = SoundSource.Own;

        Config.Save();
        plugin.Sounds?.Refresh();
    }

    /// <summary> The row about what animations do with a penis, on My parts. </summary>
    internal const string SizeRow = "Keep penis size";

    /// <summary> The row that moves the hips by themselves, and the build-up's slider, as they are named now. </summary>
    internal const string RockRow = "Move hips without an animation", LeadUpRow = "Lead-up to climax";

    /// <summary> Each sound with how loud it is next to the rest, a way to hear one, the user's own files and its switch; then how far they carry and how they sound. </summary>
    private void DrawSoundDetails()
    {
        DrawSoundRow(SoundKind.Plap, "Plap sounds", "plaps", "A hit at the deepest point of each stroke.",
            Config.ThrustVolume, value => Config.ThrustVolume = value);
        DrawSoundRow(null, "Slides", "slides", "A slide each way of a stroke, and a sound going in and coming out.",
            Config.SlideVolume, value => Config.SlideVolume = value);
        DrawSoundRow(SoundKind.Mouth, "Mouth sounds", "mouth sounds", "A wet sound with each stroke in a mouth, a pop when it leaves, a swallow at a climax.",
            Config.MouthVolume, value => Config.MouthVolume = value);
        var gags = Config.GagSounds;
        Ui.NotUsual = gags != Configuration.Defaults.GagSounds;
        if (Ui.SwitchRow("Gags", "Gagging when it goes very deep in a mouth. As loud as the mouth sounds.", ref gags))
        {
            Config.GagSounds = gags;
            Config.Save();
        }

        DrawSoundRow(SoundKind.Cum, "Climax sounds", "climax sounds", "A sound with each pulse of a climax, by where it lands.",
            Config.CumVolume, value => Config.CumVolume = value);
        DrawSoundRow(SoundKind.Moan, "Moans", "moans", "A moan now and then, and one with a climax. Entwine has none of its own: switching it on asks for your files.",
            Config.MoanVolume, value => Config.MoanVolume = value);

        var carries = Config.SoundDistance;
        Ui.NotUsual = Differs(Config.SoundDistance, Configuration.Defaults.SoundDistance);
        if (Ui.SliderRow("Distance", "How far from the camera you still hear them.", ref carries,
                SoundPlace.LeastCarries, SoundPlace.MostCarries, "%.0f m", SoundPlace.UsualCarries, out var carriesDone))
            Config.SoundDistance = Math.Clamp(carries, SoundPlace.LeastCarries, SoundPlace.MostCarries);
        if (carriesDone)
            Config.Save();

        var sides = Config.SoundSides;
        Ui.NotUsual = Config.SoundSides != Configuration.Defaults.SoundSides;
        if (Ui.SwitchRow("Left and right", "Sounds come from where they happen: more in the left or the right ear. Off: the same in both.", ref sides))
        {
            Config.SoundSides = sides;
            Config.Save();
        }

        var background = Config.SoundMuteInBackground;
        Ui.NotUsual = Config.SoundMuteInBackground != Configuration.Defaults.SoundMuteInBackground;
        if (Ui.SwitchRow("Mute while tabbed out", "No sounds while the game is not the window in front.", ref background))
        {
            Config.SoundMuteInBackground = background;
            Config.Save();
            plugin.Sounds?.Refresh();
        }

        var wet = Config.SoundWetness;
        Ui.NotUsual = Config.SoundWetness != Configuration.Defaults.SoundWetness;
        if (Ui.ChoiceRow("Wetness", "Builds by itself: dry at first, soaked after a climax inside. Or keep it one way.", ref wet, WetnessChoices))
        {
            Config.SoundWetness = Math.Clamp(wet, 0, WetnessChoices.Length - 1);
            Config.Save();
        }

        var weight = Config.SoundWeight;
        Ui.NotUsual = Config.SoundWeight != Configuration.Defaults.SoundWeight;
        if (Ui.ChoiceRow("Weight", "How heavy hits land. Heavy puts a low thump under more of them.", ref weight, WeightChoices))
        {
            Config.SoundWeight = Math.Clamp(weight, 0, WeightChoices.Length - 1);
            Config.Save();
        }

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

        var usual = mine != null ? Configuration.Defaults.SoundsOf(kind!.Value).Source : SoundSource.Own;
        Ui.NotUsual = MathF.Abs(volume - 1f) > 0.004f || (mine?.Source ?? (Config.SlideSounds ? SoundSource.Own : SoundSource.Off)) != usual;
        Ui.BeginRow(label, help, control);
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
                    $"Your own files for the {what}: WAV, Ogg, MP3 or .scd, up to {SoundFiles.MostFiles}, {SoundFiles.MostSeconds:F0} s each.\n{picked}{(files is { Count: > 0 } ? "\n" + back : string.Empty)}",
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
            SetSound(kind, mine, flipped, label);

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
