using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> The Touch card's "In step" row: Sync and Line up with another character, before a plug is in, with intimate mode off, and with adult content off alike. </summary>
internal sealed partial class PartsEditor
{
    /// <summary> For the preview's pictures only: while not null, the row draws the view this gives for a card (null for the user's own) instead of asking the plugin. </summary>
    internal static Func<string?, ToolsView>? ToolsFor { get; set; }

    /// <summary> For the preview's checks only: while not null, the row writes here what it showed. </summary>
    internal static InStepRowSeen? InStepSeen { get; set; }

    /// <summary> The row as drawn: its words, where its two buttons and what is under it are, and their state. </summary>
    internal sealed class InStepRowSeen
    {
        public bool Drawn;
        public string Status = string.Empty;
        public Vector2 SyncAt, LineUpAt, FoldAt;
        public float SyncX = float.NaN, LineUpX = float.NaN;
        public bool SyncLit, LineUpLit, SyncPressable, LineUpPressable;
        public bool NudgesShown;
        public Vector2[] NudgeAt = new Vector2[8];
        public Vector2 ResetAt;
    }

    private readonly LineUpNudges inStepNudges = new();

    private const string InStepLabel = "In step";

    /// <summary> How fast this character's looping animations play, under "In step": set here for the user and their own companions, shown for a pair who set it. </summary>
    private void DrawSpeedRow(CharacterSetup setup, SceneMember? member, bool mine, bool live)
    {
        var mirrored = member != null && member.FromCompanion ? plugin.Companions?.MirrorSpeed(member.Name) : null;
        var settable = mine || (member is { FromCompanion: true } && mirrored == null);
        if (!settable)
        {
            var theirs = mirrored ?? (member != null ? setup.AnimSpeed : 1f);
            if (!Entwine.Intimate.HandSpeed.Set(theirs))
                return;

            Ui.BeginRow("Animation speed", "How fast their looping emotes play, as they set it in their own Entwine.", Ui.RowControl);
            ImGui.TextColored(Theme.Muted, $"{theirs * 100f:F0} %");
            Ui.EndRow();
            return;
        }

        var percent = setup.AnimSpeed * 100f;
        ImGui.BeginDisabled(!live);
        if (Ui.SliderRow("Animation speed", mine
                    ? "How fast your looping emotes play. Kept, and pairs with Entwine see you at this speed too. Intimate mode's pace takes over while it runs."
                    : "How fast this companion's looping emotes play. Kept, and pairs who see your companions see it at this speed too.",
                ref percent, CharacterSetup.MinAnimSpeed * 100f, CharacterSetup.MaxAnimSpeed * 100f, "%.0f %%", 100f, out var done))
            setup.AnimSpeed = Math.Clamp(percent / 100f, CharacterSetup.MinAnimSpeed, CharacterSetup.MaxAnimSpeed);
        if (done)
            Config.Save();
        ImGui.EndDisabled();
    }

    private void DrawInStepRow(bool mine, string name, bool live)
    {
        var card = mine ? null : name;
        var tools = ToolsFor?.Invoke(card) ?? plugin.Tools.ViewOf(plugin.Tools.Who(card));
        var line = tools.LineUp;
        var someone = tools.Partner.Length > 0;
        var here = someone && tools.Here;
        var active = here && (line.On || tools.SyncLit);
        var (buttonX, switchX) = RowControls();

        var start = ImGui.GetCursorPosX();
        var frame = ImGui.GetFrameHeight();
        var corner = ImGui.GetCursorScreenPos();
        var side = 22f * S;
        var tip = mine
            ? $"Sync puts their animation in step with yours. Yours never jumps. Line up draws them on your spot, facing your way. Nobody really moves.\n{Entwine.Intimate.ToolsWho.Whom} Also /entwine sync and /entwine lineup."
            : $"Sync puts {ToolsView.FirstName(name)}'s animation in step with yours. Yours never jumps. Line up draws them on your spot, facing your way. Nobody really moves.";
        ImGui.Dummy(new Vector2(side, frame));
        if (ImGui.IsItemHovered())
            Ui.Tooltip(tip);

        var list = ImGui.GetWindowDrawList();
        var centre = Ui.Crisp(corner + new Vector2(side * 0.5f, frame * 0.5f));
        var ink = active ? Theme.U32(Theme.Blend(0.5f)) : Theme.U32(here ? Theme.Muted : Theme.Faint, 0.8f);
        var apart = new Vector2(MathF.Round(2.5f * S), 0f);
        var thick = (active ? 1.8f : 1.3f) * S;
        list.AddCircle(centre - apart, 3.6f * S, ink, 16, thick);
        list.AddCircle(centre + apart, 3.6f * S, ink, 16, thick);

        ImGui.SameLine(0f, 7f * S);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(here ? Theme.Text : Theme.Muted, InStepLabel);
        if (ImGui.IsItemHovered())
            Ui.Tooltip(tip);

        var status = !live ? (mine ? "nearest within 3 m" : $"with {ToolsView.FirstName(name)}")
            : tools.ToolNote.Length > 0 && someone ? tools.ToolNote
            : !someone ? tools.Status() : !tools.Here ? "not here" : tools.Status();
        var colour = !live ? Theme.Faint : active ? Theme.Blend(0.5f) : here ? Theme.Muted : Theme.Faint;
        var statusX = start + 132f * S;
        ImGui.SameLine(statusX);
        var shown = Ui.Fit(status, buttonX - 8f * S - statusX);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(colour, shown);
        if (ImGui.IsItemHovered() && someone && live)
        {
            var who = tools.Companion ? $"{tools.Partner}, your companion" : tools.Partner;
            Ui.Tooltip(tools.ToolNote.Length > 0 ? $"{tools.ToolNote}\n{who}" : who);
        }

        var seen = InStepSeen;
        if (seen != null)
            (seen.Drawn, seen.Status) = (true, shown);

        var maySync = live && tools.MaySync;
        ImGui.SameLine(buttonX);
        ImGui.BeginDisabled(!maySync);
        var syncTip = !live ? "Entwine is off." : tools.SyncTip.Length > 0 ? tools.SyncTip : ToolsView.SyncWords;
        var synced = Ui.IconButton("instep-sync", tools.SyncLit ? FontAwesomeIcon.Check : FontAwesomeIcon.SyncAlt, syncTip, tools.SyncLit ? Theme.Pink : null);
        ImGui.EndDisabled();
        if (seen != null)
            (seen.SyncX, seen.SyncAt, seen.SyncLit, seen.SyncPressable) = (ImGui.GetItemRectMin().X, (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f, tools.SyncLit, maySync);
        if (synced && maySync)
            tools.Sync?.Invoke();

        var mayLineUp = live && line.May;
        ImGui.SameLine(switchX + (Ui.SwitchSize.X - frame) * 0.5f);
        ImGui.BeginDisabled(!mayLineUp);
        var lined = Ui.IconButton("instep-lineup", FontAwesomeIcon.Crosshairs, live ? line.ButtonTip() : "Entwine is off.", line.On ? Theme.Pink : null);
        ImGui.EndDisabled();
        if (seen != null)
            (seen.LineUpX, seen.LineUpAt, seen.LineUpLit, seen.LineUpPressable) = (ImGui.GetItemRectMin().X, (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f, line.On, mayLineUp);
        if (mine)
            GuideMarks.Row("touch-instep", corner);
        if (lined && mayLineUp)
            line.Toggle?.Invoke();

        if (seen != null)
            seen.NudgesShown = line.On && tools.NudgesOpen;
        if (!line.On)
            return;

        BeginRowPanel(out var top);
        var foldRoom = frame + 4f * S;
        var width = ImGui.GetContentRegionMax().X - ImGui.GetCursorPosX() - foldRoom;
        Vector2 foldAt;
        if (tools.NudgesOpen)
        {
            inStepNudges.Draw(line, width);
            foldAt = inStepNudges.LastRowAt + new Vector2(width + 4f * S, (inStepNudges.RowHeight - frame) * 0.5f);
            if (seen != null)
                (seen.NudgeAt, seen.ResetAt) = ((Vector2[])inStepNudges.NudgeAt.Clone(), inStepNudges.ResetAt);
        }
        else
        {
            var at = ImGui.GetCursorScreenPos();
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Muted, Ui.Fit(line.MoveMe ? $"you move; {LineUpNudges.Summary(line.Offset)}" : LineUpNudges.Summary(line.Offset), width));
            foldAt = new Vector2(at.X + width + 4f * S, at.Y);
        }

        var after = ImGui.GetCursorScreenPos();
        ImGui.SetCursorScreenPos(foldAt);
        if (Ui.IconButton("instep-fold", tools.NudgesOpen ? FontAwesomeIcon.ChevronUp : FontAwesomeIcon.ChevronDown, tools.NudgesOpen ? "Hides the nudges." : "Shows the nudges."))
            tools.NudgesOpen = !tools.NudgesOpen;
        if (seen != null)
            seen.FoldAt = foldAt + new Vector2(frame * 0.5f);
        ImGui.SetCursorScreenPos(after);
        ImGui.Dummy(Vector2.Zero);
        EndRowPanel(top);
    }
}
