using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> How fast a character's looping animations play, and the hooks the offline checks use to draw the Overview cards' Sync and Line up row. </summary>
internal sealed partial class PartsEditor
{
    /// <summary> For the preview's pictures only: while not null, the Sync and Line up row of an Overview card draws the view this gives for that character instead of asking the plugin. </summary>
    internal static Func<string?, ToolsView>? ToolsFor { get; set; }

    /// <summary> For the preview's checks only: while not null, the row writes here what it showed. </summary>
    internal static InStepRowSeen? InStepSeen { get; set; }

    /// <summary> For the preview's checks only: the card whose row <see cref="InStepSeen"/> is about; null for any. </summary>
    internal static string? InStepSeenFor { get; set; }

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

    /// <summary> How fast this character's looping animations play, on Body: set here for the user and their own companions, shown for a pair who set it. </summary>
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
}
