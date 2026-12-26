using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace Entwine.Windows;

/// <summary> The button at the end of the line above the animations, left of Stop and the search, and the menu it opens: whether pairs see what one plays alone, the sounds and the effects. </summary>
internal sealed partial class MainWindow
{
    internal const string PairsSee = "Pairs see solos and dances", AnimSounds = "Animation sounds", AnimEffectsName = "Animation effects";
    private const string PairsSeeTip = "Pairs near you see your solos and dances, on your character. Those for adults only if they have adult content on too.",
        AnimSoundsTip = "The sounds an animation brings with it, music and steps too. Emotes and everything else keep their sound.",
        AnimEffectsTip = "What an animation shows besides the two of you, such as lights, smoke or something in a hand.";

    private const string ToolsPopup = "anim-tools";

    private const int AnimToolCount = 3;

    /// <summary> How wide the button is. None while something is typed into the search, which needs the room. </summary>
    private float AnimToolsWidth(float frame, float scale) => animSearching ? 0f : frame + 4f * scale;

    private void DrawAnimTools(in AnimNow now, Vector2 at, float frame, float scale)
    {
        if (animSearching)
            return;

        ImGui.SetCursorScreenPos(at);
        if (Ui.IconButton("tools", FontAwesomeIcon.SlidersH, "Who sees it, sounds and effects"))
            ImGui.OpenPopup(ToolsPopup);
        for (var i = 0; i < AnimToolCount; i++)
            Search.Named(AnimTool(i).Name, AnimTool(i).Tip);
        ImGui.SetNextWindowPos(at + new Vector2(frame, frame + 4f * scale), ImGuiCond.Always, new Vector2(1f, 0f));
        ImGui.SetNextWindowSize(new Vector2(268f * scale, 0f));
        if (!ImGui.BeginPopup(ToolsPopup))
            return;

        for (var i = 0; i < AnimToolCount; i++)
        {
            var (name, tip, on) = AnimTool(i);
            if (Ui.SwitchRow(name, tip, ref on))
                SetAnimTool(i, on);
            if (i == 0 && on && (!Config.PairingEnabled ? "Pairing is off, so only you see them." : now.Stage.ShareNote) is { Length: > 0 } says)
                Ui.Wrapped(says, Theme.Faint);
        }

        ImGui.EndPopup();
    }

    private (string Name, string Tip, bool On) AnimTool(int which) => which switch
    {
        0 => (PairsSee, PairsSeeTip, Config.PairsSeeSolo),
        1 => (AnimSounds, AnimSoundsTip, Config.AnimSounds),
        _ => (AnimEffectsName, AnimEffectsTip, Config.AnimEffects),
    };

    private void SetAnimTool(int which, bool on)
    {
        switch (which)
        {
            case 0: Config.PairsSeeSolo = on; break;
            case 1: Config.AnimSounds = on; break;
            default: Config.AnimEffects = on; break;
        }

        Config.Save();
    }
}
