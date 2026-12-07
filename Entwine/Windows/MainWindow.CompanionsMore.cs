using System;
using System.IO;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiFileDialog;
using Entwine.Companions;

namespace Entwine.Windows;

/// <summary>
/// The rows of the Companions tab for what companions do besides the rest: a look from a file, reacting when petted,
/// walking hand in hand, the emote wheel, and finding the way round walls.
/// </summary>
internal sealed partial class MainWindow
{
    private const string LookFromFile = "From a file (MCDF)";

    private static readonly string[] ReactChoices = ["Nothing", "Leans in", "Leans in, emotes"];

    // The file picker, made when first needed, and the path while it is being typed.
    private FileDialogManager? lookFiles;
    private CompanionConfig? lookFileFor;
    private string lookFileTyped = string.Empty;
    private bool lookFileTyping;
    private bool lookFileFocus;

    /// <summary> In the Look list: a look from a file. Picking it without a file opens the file picker. </summary>
    private void LookFileChoice(CompanionService service, CompanionConfig companion)
    {
        if (!ImGui.Selectable(LookFromFile, companion.Look == CompanionLook.File))
            return;

        if (companion.LookFile.Length > 0)
            LookChanged(service, companion, () => companion.Look = CompanionLook.File);
        else
            OpenLookFile(service, companion);
    }

    /// <summary> What the Look list shows for a look from a file: the file's name. </summary>
    private static string LookFileShown(CompanionConfig companion)
        => companion.LookFile.Length > 0 ? Path.GetFileNameWithoutExtension(companion.LookFile) : LookFromFile;

    /// <summary> Under Look, while it comes from a file: the file, to type or pick. Draws the file picker when it is open. </summary>
    private void DrawLookFileRow(CompanionService service, CompanionConfig companion)
    {
        if (companion.Look == CompanionLook.File)
        {
            if (!ReferenceEquals(lookFileFor, companion))
            {
                lookFileFor = companion;
                lookFileTyping = false;
            }

            var scale = Theme.Scale;
            var frame = ImGui.GetFrameHeight();
            var width = Ui.RowControl - frame - 4f * scale;
            Ui.BeginRow("File", "A look a friend saved for you: an MCDF file from Lightless. Its mods, glamour and body go on this companion only.", Ui.RowControl);
            if (!lookFileTyping)
            {
                // The file's name in a field; a click on it lets the whole path be typed or pasted.
                ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetColorU32(ImGuiCol.FrameBg));
                ImGui.PushStyleColor(ImGuiCol.ButtonHovered, ImGui.GetColorU32(ImGuiCol.FrameBgHovered));
                ImGui.PushStyleColor(ImGuiCol.ButtonActive, ImGui.GetColorU32(ImGuiCol.FrameBgActive));
                ImGui.PushStyleVar(ImGuiStyleVar.ButtonTextAlign, new Vector2(0f, 0.5f));
                var name = Path.GetFileName(companion.LookFile);
                if (ImGui.Button($"{Ui.Fit(name, width - ImGui.GetStyle().FramePadding.X * 2f)}##lookfile", new Vector2(width, frame)))
                {
                    (lookFileTyping, lookFileFocus, lookFileTyped) = (true, true, companion.LookFile);
                }

                ImGui.PopStyleVar();
                ImGui.PopStyleColor(3);
                if (ImGui.IsItemHovered())
                    Ui.Tooltip($"{companion.LookFile}\nClick to type or paste another path.");
            }
            else
            {
                if (lookFileFocus)
                {
                    ImGui.SetKeyboardFocusHere();
                    lookFileFocus = false;
                }

                ImGui.SetNextItemWidth(width);
                ImGui.InputTextWithHint("##lookpath", "path to a .mcdf file", ref lookFileTyped, 1024);
                if (ImGui.IsItemDeactivated())
                {
                    lookFileTyping = false;
                    var typed = lookFileTyped.Trim().Trim('"');
                    if (typed.Length > 0 && typed != companion.LookFile)
                        LookChanged(service, companion, () => companion.LookFile = typed);
                }
            }

            ImGui.SameLine(0f, 4f * scale);
            if (Ui.IconButton("browse", FontAwesomeIcon.FolderOpen, "Pick a file."))
                OpenLookFile(service, companion);
            Ui.EndRow();
        }

        lookFiles?.Draw();
    }

    private void OpenLookFile(CompanionService service, CompanionConfig companion)
    {
        lookFiles ??= new FileDialogManager();
        var start = companion.LookFile.Length > 0 ? Path.GetDirectoryName(companion.LookFile) : null;
        lookFiles.OpenFileDialog("Pick a look file", "Look files{.mcdf}", (picked, files) =>
        {
            if (picked && files.Count > 0 && files[0] is { Length: > 0 } file)
                LookChanged(service, companion, () => (companion.Look, companion.LookFile) = (CompanionLook.File, file));
        }, 1, start, false);
    }

    /// <summary> In "What it does": walking hand in hand, and what it does when petted. </summary>
    private void DrawCompanionMore(CompanionService service, CompanionConfig companion)
    {
        var hand = companion.HandInHand;
        if (Ui.SwitchRow("Holds my hand when walking", "While it follows, it walks beside your free hand and holds it, at your pace. It keeps holding when you stop.", ref hand))
        {
            companion.HandInHand = hand;
            Config.Save();
        }

        var reacts = (int)companion.Reacts;
        if (Ui.ChoiceRow("When petted", "Pet it and its head leans into your hand. With emotes it now and then plays a small happy one.", ref reacts, ReactChoices))
        {
            companion.Reacts = (CompanionReaction)reacts;
            Config.Save();
        }
    }

    /// <summary> Beside the emote picker: puts the picked emote on the wheel, or takes it off. </summary>
    private void DrawWheelPin(CompanionService service, CompanionConfig companion, EmoteChoice? chosen)
    {
        var emotes = service.Emotes;
        if (chosen is not { } emote)
        {
            Ui.IconButton("pin", FontAwesomeIcon.Thumbtack, "Pick an emote or a pose to pin it to the wheel.", Theme.Faint);
            return;
        }

        var pinned = CompanionWheel.Pinned(companion, emotes, emote.Id);
        if (Ui.IconButton("pin", FontAwesomeIcon.Thumbtack, pinned ? "On the wheel. Click to take it off." : "Pin it to the wheel.", pinned ? Theme.Pink : Theme.Muted))
        {
            if (CompanionWheel.Toggle(companion, emotes, emote.Id))
            {
                Config.Save();
                FileLog.Write($"companions: {companion.Name}: {emote.Name} {(pinned ? "taken off" : "pinned to")} the wheel");
            }
            else
            {
                plugin.Toasts.Say("Wheel full", $"{CompanionWheel.MostPinned} fit. Take one off first.", ToastKind.Info, TimeSpan.FromSeconds(4));
            }
        }
    }

    /// <summary> Under the list: finding the way round walls, and the key for the wheel. </summary>
    private void DrawCompanionListMore(CompanionService service)
    {
        Ui.RowLine();
        var paths = Config.CompanionPaths;
        if (Ui.SwitchRow("Paths round walls", "With the vnavmesh plugin, companions walk round walls and take the stairs. Without it they come straight.", ref paths))
        {
            Config.CompanionPaths = paths;
            Config.Save();
            FileLog.Write(paths ? "companions: paths round walls on" : "companions: paths round walls off: companions come straight");
        }

        if (paths && !service.PathsPresent)
            Ui.Wrapped("vnavmesh is not installed.", Theme.Muted);

        var key = Config.WheelKey;
        if (Ui.ChoiceRow("Wheel key", "Opens the emote wheel at the mouse. /entwine wheel does too, also from a macro. Pick a key the game does not use.", ref key, CompanionWheel.KeyNames))
        {
            Config.WheelKey = key;
            Config.Save();
        }
    }
}
