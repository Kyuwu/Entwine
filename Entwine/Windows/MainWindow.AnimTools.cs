using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace Entwine.Windows;

/// <summary> The button at the end of the line above the animations, left of Stop and the search, and the menu it opens: walking on in one,
/// the sounds, the effects, whether the good shot drifts, and with adult content on the last thrust toward a climax and the pause on Outside. </summary>
internal sealed partial class MainWindow
{
    internal const string PlaysOn = "Keep playing while walking", CarrierWalks = "Real steps when carrying", AnimSounds = "Animation sounds", AnimEffectsName = "Animation effects", ShotDrift = "Shot drifts slowly", FinalThrust = "Final thrust",
        PauseOutside = "Pause on Outside";
    private const string PlaysOnTip = "An animation goes on when you walk, and you go along in it. With a pair both of you need this on, and to walk together.",
        CarrierWalksTip = "Who carries the other one walks or runs on their own legs, instead of gliding along. For your own animations it needs Keep playing while walking.",
        AnimSoundsTip = "The sounds an animation brings with it, music and steps too. Emotes and everything else keep their sound.",
        AnimEffectsTip = "What an animation shows besides the two of you, such as lights, smoke or something in a hand.",
        ShotDriftTip = "The good shot swings slowly to and fro round you. For videos.",
        FinalThrustTip = "Toward a climax an animation for two lets a stroke end in deep just as it begins, and stays there until Again. With Pull out it stays just outside.",
        PauseOutsideTip = "An animation for two starts standing still until one of you picks a place in the intimate menu, and waits just outside whenever Outside is picked. With a pair both of you need this on.";

    private const string ToolsPopup = "anim-tools";

    /// <summary> How many switches the menu has: the last two are for adults. </summary>
    private int AnimToolCount => Config.AdultContent ? 7 : 5;

    /// <summary> How wide the button is. None while something is typed into the search, which needs the room. </summary>
    private float AnimToolsWidth(float frame, float scale) => animSearching ? 0f : frame + 4f * scale;

    private void DrawAnimTools(in AnimNow now, Vector2 at, float frame, float scale)
    {
        if (animSearching)
            return;

        ImGui.SetCursorScreenPos(at);
        if (Ui.IconButton("tools", FontAwesomeIcon.SlidersH, "Walking, sounds, effects and the shot"))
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
        }

        ImGui.EndPopup();
    }

    private (string Name, string Tip, bool On) AnimTool(int which) => which switch
    {
        0 => (PlaysOn, PlaysOnTip, Config.AnimWalks),
        1 => (CarrierWalks, CarrierWalksTip, Config.AnimCarrierWalks),
        2 => (AnimSounds, AnimSoundsTip, Config.AnimSounds),
        3 => (AnimEffectsName, AnimEffectsTip, Config.AnimEffects),
        4 => (ShotDrift, ShotDriftTip, Config.ShotDrifts),
        5 => (FinalThrust, FinalThrustTip, Config.AnimLastThrust),
        _ => (PauseOutside, PauseOutsideTip, Config.AnimPauses),
    };

    private void SetAnimTool(int which, bool on)
    {
        switch (which)
        {
            case 0: Config.AnimWalks = on; break;
            case 1: Config.AnimCarrierWalks = on; break;
            case 2: Config.AnimSounds = on; break;
            case 3: Config.AnimEffects = on; break;
            case 4: Config.ShotDrifts = on; break;
            case 5: Config.AnimLastThrust = on; break;
            default: Config.AnimPauses = on; break;
        }

        Config.Save();
    }
}
