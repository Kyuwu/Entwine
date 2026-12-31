using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> How fast a character's looping animations play, and the hooks the offline checks use to draw the Overview cards' Sync and Adjust row. </summary>
internal sealed partial class PartsEditor
{
    /// <summary> For the preview's pictures only: while not null, the Sync and Adjust row of an Overview card draws the view this gives for that character instead of asking the plugin. </summary>
    internal static Func<string?, ToolsView>? ToolsFor { get; set; }

    /// <summary> For the preview's checks only: while not null, the row writes here what it showed. </summary>
    internal static InStepRowSeen? InStepSeen { get; set; }

    /// <summary> For the preview's checks only: the card whose row <see cref="InStepSeen"/> is about; null for any. </summary>
    internal static string? InStepSeenFor { get; set; }

    /// <summary> The row as drawn: its words, where its two buttons and what is under it are, and their state. </summary>
    internal sealed class InStepRowSeen
    {
        public bool Drawn;
        public string Status = string.Empty, AdjustStatus = string.Empty;
        public Vector2 SyncAt, LineUpAt;
        public float SyncX = float.NaN, LineUpX = float.NaN;
        public bool SyncLit, LineUpLit, SyncPressable, LineUpPressable;
        public bool NudgesShown;
        public Vector2[] NudgeAt = new Vector2[8];
        public Vector2 HalfTurnAt, ExactAt, ResetAt;
        public Vector2[] WhoAt = new Vector2[3];
        public float WhoEnds, BesideBegins;
    }

    internal const string SpeedRow = "Animation speed";

    /// <summary> How fast this character's looping animations play, on Body: set here for the user and their own companions, out or not. </summary>
    private void DrawSpeedRow(CharacterSetup setup, bool mine, bool live)
    {
        var percent = setup.AnimSpeed * 100f;
        ImGui.BeginDisabled(!live);
        if (Ui.SliderRow(SpeedRow, mine
                    ? "How fast your looping emotes play. Pairs see it too. Intimate mode sets its own pace."
                    : "How fast this companion's looping emotes play. Your pairs see it too.",
                ref percent, CharacterSetup.MinAnimSpeed * 100f, CharacterSetup.MaxAnimSpeed * 100f, "%.0f %%", 100f, out var done))
            setup.AnimSpeed = Math.Clamp(percent / 100f, CharacterSetup.MinAnimSpeed, CharacterSetup.MaxAnimSpeed);
        if (done)
            Config.Save();
        ImGui.EndDisabled();
    }
}
