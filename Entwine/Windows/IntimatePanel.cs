using System;
using System.IO;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiFileDialog;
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

    /// <summary> The row of the switch between the full menu and the strip, for the checks. </summary>
    internal const string CompactRow = "Compact menu";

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
            ImGui.AlignTextToFramePadding();
            StatusSeen = RoundEnded;
            Ui.Wrapped(RoundEnded, Theme.Muted);
        }
        else if (!running && on && why.Length > 0)
        {
            DrawStart();
            StatusSeen = why;
            if (whyButton != null)
            {
                var right = ImGui.GetContentRegionMax().X;
                var width = Ui.ButtonWidth(whyButton);
                ImGui.PushTextWrapPos(right - width - 8f * S);
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(Theme.Warn, why);
                ImGui.PopTextWrapPos();
                ImGui.SameLine(right - width);
                pressed = Ui.Button(whyButton, tooltip: whyTip);
                WhyButtonSeen = whyButton;
            }
            else
            {
                Ui.Wrapped(why, Theme.Warn);
            }
        }
        else
        {
            var never = plugin.Intimate is { OwnTakesNoPart: true };
            if (on && !running && !never)
                DrawStart();
            ImGui.AlignTextToFramePadding();
            StatusSeen = !on ? "Off."
                : never ? PartsEditor.TakesNoPart
                : running ? (with.Length > 0 ? goingWith.Get(0, with, string.Empty, static (a, _) => $"Going on with {a}.") : "Going on alone.")
                : StartWords;
            ImGui.TextColored(running ? Theme.Pink : Theme.Faint, StatusSeen);
        }

        Ui.EndCard();
        return pressed;
    }

    /// <summary> Start, in front of the line that says how else it begins; dim with the reason while something keeps the user from being in it alone. </summary>
    private void DrawStart()
    {
        if (plugin.Intimate is not { } service)
            return;

        var may = Config.Enabled && service.WhyNotAlone.Length == 0 && !service.Stopped;
        ImGui.BeginDisabled(!may);
        if (Ui.Button(StartLabel, FontAwesomeIcon.Play, primary: true, tooltip: StartTip))
            service.OpenMenu();
        ImGui.EndDisabled();
        StartSeen = may;
        if (!may && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            Ui.Tooltip(Config.Enabled ? service.NotNowWords : "Entwine is off.");
        ImGui.SameLine(0f, 8f * S);
    }

    private readonly Phrases goingWith = new();

    /// <summary> The card for cum: its switch, how it looks and cleaning up. Off, all but the switch is grey. </summary>
    public void DrawCum()
    {
        var cum = Config.CumEnabled;
        if (!Ui.BeginCard("intimate-cum", cum ? Theme.Pink : null, "intimate-cum"))
        {
            Ui.EndCard();
            return;
        }

        if (Ui.CardTitle(FontAwesomeIcon.Tint, "Cum", CumHelp, ref cum))
        {
            Config.CumEnabled = cum;
            Config.Save();
        }

        Ui.RowLine();
        ImGui.BeginDisabled(!cum);
        // A body with one of the two comes from that one; with both, or while it is not known, from the one picked.
        var (hasPenis, hasPussy) = plugin.Cum?.OwnParts ?? (false, false);
        var from = hasPussy && !hasPenis ? 1 : hasPenis && !hasPussy ? 0 : Math.Clamp(Config.CumFrom, 0, 1);
        var locked = hasPenis == hasPussy ? -1 : 1 - from;
        var picked = Ui.RoleBar("cum-from", from, CumFrom, CumFromIcons, first: 1, locked: locked, lockedTip: locked == 1 ? NoPussyTip : NoPenisTip, behind: CumOnlyRows);
        if (picked != from && picked != locked && picked is 0 or 1)
        {
            Config.CumFrom = from = picked;
            Config.Save();
        }

        CumFromSeen = from;
        ImGui.Spacing();
        if (from == 1)
            DrawSquirtRows();
        else
            DrawCumRows();

        Ui.RowLine();
        if (Ui.Button("Clean up", FontAwesomeIcon.Broom, tooltip: "Takes the cum off you, on your pairs' screens too. Also /entwine clean."))
            plugin.Cum?.Clean(all: false);
        ImGui.SameLine(0f, 6f * S);
        if (Ui.Button("Clean everyone", FontAwesomeIcon.Broom, tooltip: "Takes away all cum on your screen, whoever's it is. Also /entwine clean all."))
            plugin.Cum?.Clean(all: true);
        ImGui.SameLine(0f, 8f * S);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Faint, cum ? plugin.Cum?.Status ?? string.Empty : string.Empty);
        ImGui.EndDisabled();
        Ui.EndCard();
    }

    /// <summary> How cum from a penis looks: the rows under the bar with Penis picked. </summary>
    private void DrawCumRows()
    {
        var colour = Config.CumColour;
        if (Ui.ColourRow("Colour", "Right click: back to the usual off-white.", ref colour, Cum.CumLook.UsualColour))
        {
            Config.CumColour = colour;
            Config.Save();
        }

        var amount = Config.CumAmount * 100f;
        if (Ui.SliderRow("Amount", "How much comes out with each pulse, and how far it flies.", ref amount, 0f, 100f, "%.0f %%", Cum.CumLook.UsualAmount * 100f, out var amountDone))
            Config.CumAmount = Math.Clamp(amount / 100f, 0f, 1f);
        if (amountDone)
            Config.Save();

        var thick = Config.CumThickness * 100f;
        if (Ui.SliderRow(ThickLabel, ThickHelp, ref thick, 0f, 100f, "%.0f %%", Cum.CumLook.UsualThickness * 100f, out var thickDone))
            Config.CumThickness = Math.Clamp(thick / 100f, 0f, 1f);
        if (thickDone)
            Config.Save();

        var seeThrough = Config.CumSeeThrough * 100f;
        if (Ui.SliderRow("See-through", "How see-through it is: 0 is solid, 100 nearly water. The milky clouds stay denser.", ref seeThrough, 0f, 100f, "%.0f %%", Cum.CumLook.UsualSeeThrough * 100f, out var seeThroughDone))
            Config.CumSeeThrough = Math.Clamp(seeThrough / 100f, 0f, 1f);
        if (seeThroughDone)
            Config.Save();

        var stays = Config.CumStays;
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
        if (Ui.ColourRow("Colour", "Right click: back to the usual clear.", ref colour, Cum.CumLook.SquirtColour))
        {
            Config.SquirtColour = colour;
            Config.Save();
        }

        var amount = Config.SquirtAmount * 100f;
        if (Ui.SliderRow("Amount", "How much comes out with each pulse.", ref amount, 0f, 100f, "%.0f %%", Cum.CumLook.UsualAmount * 100f, out var amountDone))
            Config.SquirtAmount = Math.Clamp(amount / 100f, 0f, 1f);
        if (amountDone)
            Config.Save();

        var far = Config.SquirtFar * 100f;
        if (Ui.SliderRow(ReachLabel, ReachHelp, ref far, 0f, 100f, "%.0f %%", Cum.CumSim.UsualFar * 100f, out var farDone))
            Config.SquirtFar = Math.Clamp(far / 100f, 0f, 1f);
        if (farDone)
            Config.Save();

        var seeThrough = Config.SquirtSeeThrough * 100f;
        if (Ui.SliderRow("See-through", "How see-through it is: 0 is solid, 100 nearly water.", ref seeThrough, 0f, 100f, "%.0f %%", Cum.CumLook.SquirtSeeThrough * 100f, out var seeThroughDone))
            Config.SquirtSeeThrough = Math.Clamp(seeThrough / 100f, 0f, 1f);
        if (seeThroughDone)
            Config.Save();

        var stays = Config.SquirtStays;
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
    internal const string CumHelp = "Cum or squirt at the climax, or with Cum on the menu. Pairs see it too. Needs Penumbra.";

    /// <summary> The Sounds card: its switch, the volume, and a switch for each kind of sound. How loud each is, your own files and the rest are under More. </summary>
    public void DrawSounds()
    {
        var on = Config.IntimateMode;
        if (GuideMarks.TakeScroll("intimate-sounds"))
            ImGui.SetScrollY(MathF.Max(0f, ImGui.GetCursorPosY() - ImGui.GetStyle().ItemSpacing.Y));
        if (!Ui.BeginCard("intimate-sounds", null, "intimate-sounds"))
        {
            Ui.EndCard();
            return;
        }

        ImGui.BeginDisabled(!on);
        var sounds = Config.IntimateSounds;
        if (Ui.CardTitle(FontAwesomeIcon.VolumeUp, "Sounds",
                "Strokes, the mouth and the climax. Only you hear them.",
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

        SoundSwitch(SoundKind.Plap, "Plap sounds", "A hit at the deepest point of each stroke.");
        SoundSwitch(null, "Slides", "A slide each way of a stroke, and a sound going in and coming out.");
        SoundSwitch(SoundKind.Mouth, "Mouth sounds", "A wet sound with each stroke in a mouth, and a pop when it leaves.");
        var gags = Config.GagSounds;
        if (Ui.SwitchRow("Gags", "Gagging when it goes very deep in a mouth.", ref gags))
        {
            Config.GagSounds = gags;
            Config.Save();
        }

        SoundSwitch(SoundKind.Cum, "Climax sounds", "A sound with each pulse of a climax.");
        SoundSwitch(SoundKind.Moan, "Moans", "A moan now and then. Entwine has none of its own: switching it on asks for your files.");
        ImGui.EndDisabled();
        ImGui.EndDisabled();
        Ui.EndCard();
    }

    /// <summary> One kind of sound as a plain switch on the Sounds card. </summary>
    private void SoundSwitch(SoundKind? kind, string label, string help)
    {
        var mine = kind is { } k ? Config.SoundsOf(k) : null;
        var on = mine != null ? mine.Source != SoundSource.Off : Config.SlideSounds;
        ImGui.PushID(label);
        if (Ui.SwitchRow(label, help, ref on))
            SetSound(kind, mine, on, label);
        ImGui.PopID();
    }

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

    /// <summary> The title of the one fold at the end of the tab. </summary>
    internal const string MoreTitle = "More: pace, each sound, my body";

    /// <summary> The one fold at the end of the Intimate tab: the menu's look, the pace and the climax, each sound on its own, and (as a card of its own under it) what the user's body does. Returns whether it is open. </summary>
    public bool DrawMore(PartsEditor parts, string? name)
    {
        // This fold shows the card under it too: a search result in that card opens it.
        if (Search.Opens("intimate"))
            more = true;

        // Scrolled out of view the fold is still open: saying it is not would drop the card under it, and the page would jump back.
        if (!Ui.BeginCard("intimate-more", null, "intimate-more"))
        {
            Ui.EndCard();
            return more || Ui.AllMoreOpen;
        }

        var shown = Ui.More("intimate-more-fold", ref more, MoreTitle);
        if (shown)
        {
            var on = Config.IntimateMode;
            Ui.Section("The menu");
            ImGui.BeginDisabled(!on);
            var compact = Config.IntimateCompact;
            if (Ui.SwitchRow(CompactRow, "The menu as one slim strip: the pace, Climax and Cum. The button on the menu switches too.", ref compact))
            {
                Config.IntimateCompact = compact;
                Config.Save();
            }

            Ui.RowLine();
            Ui.Section("Pace and climax");
            var rock = Config.RockWhenStill;
            if (Ui.SwitchRow(RockRow, "With somebody, and no looping animation to slow, the hips move at the pace by themselves.", ref rock))
            {
                Config.RockWhenStill = rock;
                Config.Save();
            }

            var build = Config.ClimaxBuildUp;
            if (Ui.SliderRow(LeadUpRow, "From pressing Climax to the climax. Past 6 s the pace steps up by itself first. Slower holds back.",
                    ref build, Intimate.ClimaxPlan.BuildLeast, Intimate.ClimaxPlan.BuildMost, "%.0f s", Deform.Climax.BuildFor, out var buildDone))
                Config.ClimaxBuildUp = build;
            if (buildDone)
                Config.Save();

            var timer = Config.ClimaxTimer;
            if (Ui.SliderRow("Climax by itself", "After this many minutes at a pace, with the lead-up above. 0: never. The menu counts down; alone, the ring fills.",
                    ref timer, 0f, Intimate.ClimaxPlan.TimerMost, timer < 0.5f ? "never" : "%.0f min", 0f, out var timerDone, "never"))
                Config.ClimaxTimer = MathF.Round(timer);
            if (timerDone)
                Config.Save();

            if (name != null)
                parts.DrawClimax(name);
            ImGui.EndDisabled();

            Ui.RowLine();
            Ui.Section("Animations");
            var size = Config.KeepOwnSize;
            if (Ui.SwitchRow(SizeRow, "Some animations shrink or stretch it. On: it keeps your own size. Off: as the animation has it.", ref size))
            {
                Config.KeepOwnSize = size;
                Config.Save();
            }

            var quiet = Config.MuteAnimationSounds;
            if (Ui.SwitchRow(QuietRow, "For you, your pairs and companions, while standing still out of a fight. Emote sounds go quiet too. A sound already playing stops when you start the animation again.", ref quiet))
            {
                Config.MuteAnimationSounds = quiet;
                Config.Save();
            }

            DrawSoundDetails();
        }

        Ui.EndCard();
        return shown;
    }

    /// <summary> The More fold is open. </summary>
    private bool more;

    /// <summary> The row that moves the hips by themselves, and the build-up's slider, as they are named now. </summary>
    internal const string SizeRow = "Keep penis size", QuietRow = "Mute animation sounds";
    internal const string RockRow = "Move hips without an animation", LeadUpRow = "Lead-up to climax";

    /// <summary> Under More: each sound with how loud it is next to the rest, a way to hear one and your own files; then how far they carry and how they sound. </summary>
    private void DrawSoundDetails()
    {
        var on = Config.IntimateMode && Config.IntimateSounds;
        Ui.RowLine();
        Ui.Section("Each sound");
        ImGui.BeginDisabled(!on);
        DrawSoundRow(SoundKind.Plap, "Plap sounds", "plaps", "A hit at the deepest point of each stroke.",
            Config.ThrustVolume, value => Config.ThrustVolume = value);
        DrawSoundRow(null, "Slides", "slides", "A slide each way of a stroke, and a sound going in and coming out.",
            Config.SlideVolume, value => Config.SlideVolume = value);
        DrawSoundRow(SoundKind.Mouth, "Mouth sounds", "mouth sounds", "A wet sound with each stroke in a mouth, a pop when it leaves, a swallow at a climax.",
            Config.MouthVolume, value => Config.MouthVolume = value);
        DrawSoundRow(SoundKind.Cum, "Climax sounds", "climax sounds", "A sound with each pulse of a climax, by where it lands.",
            Config.CumVolume, value => Config.CumVolume = value);
        DrawSoundRow(SoundKind.Moan, "Moans", "moans", "A moan now and then, and one with a climax. Pick your own files with the folder button.",
            Config.MoanVolume, value => Config.MoanVolume = value);

        var carries = Config.SoundDistance;
        if (Ui.SliderRow("Distance", "How far from the camera you still hear them.", ref carries,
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

        var wet = Config.SoundWetness;
        if (Ui.ChoiceRow("Wetness", "Builds by itself: dry at first, soaked after a climax inside. Or keep it one way.", ref wet, WetnessChoices))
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

        Ui.BeginRow(label, $"{help} The slider: how loud.", control);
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
