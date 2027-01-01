using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace Entwine.Windows;

/// <summary> The page behind the cog on the card above the animations: a tile to switch for walking on in one, the sounds, the effects, real bodies in the pictures,
/// what the good shot hides and whether it drifts, and with adult content on the last thrust toward a climax and the pause on Outside. </summary>
internal sealed partial class MainWindow
{
    internal const string PlaysOn = "Keep playing", CarrierWalks = "Real steps", AnimSounds = "Sounds", AnimEffectsName = "Effects", RealBodiesName = "Real bodies", ShotDrift = "Shot drifts", ShotHides = "Hide windows", ShotChat = "Keep chat", FinalThrust = "Final thrust",
        PauseOutside = "Pause outside";
    private const string PlaysOnTip = "An animation goes on when you walk, and you go along in it. With a pair both of you need this on, and to walk together.",
        CarrierWalksTip = "Who carries the other one walks or runs on their own legs, instead of gliding along. For your own animations it needs Keep playing.",
        AnimSoundsTip = "The sounds an animation brings with it, music and steps too. Emotes and everything else keep their sound.",
        AnimEffectsTip = "What an animation shows besides the two of you, such as lights, smoke or something in a hand.",
        RealBodiesTip = "The pictures and the small round faces show everybody as they look now. Off: figures of bones, and letters.",
        ShotDriftTip = "The good shot swings slowly to and fro round you. For videos.",
        ShotHidesTip = "The good shot goes without the game's windows: hotbars, map, party list and whatever you had open. One you open during it does show.",
        ShotChatTip = "The chat stays when the good shot hides the windows. Off: you only see it while you type.",
        FinalThrustTip = "A climax begins with a stroke that ends in deep and stays there until Again. With Pull out it stays just outside.",
        PauseOutsideTip = "Animations for two wait until one of you picks a place in the intimate menu, and again on Outside. With a pair both of you need this on.";

    /// <summary> The animations themselves, and the page with their options. </summary>
    private readonly TopicPages animPages = new() { BackTip = "Back to the animations." };
    private static readonly Topic[] AnimPages = [Topic.AnimOptions];
    private static readonly string[] AnimHome = [];

    /// <summary> How many switches there are: the last two are for adults. </summary>
    private int AnimToolCount => Config.AdultContent ? 10 : 8;

    private void DrawAnimOptions()
    {
        // From its first frame on a row says what it does at the mouse, without a question mark: the window asked before it was there.
        if (host == null && !Ui.Unseen && !HelpLine.On)
            HelpLine.Begin();
        var (changed, open) = (false, animPages.Open);
        for (var i = 0; i < AnimToolCount; i++)
            changed |= AnimTool(i) is var tool && tool.On != tool.Usual;
        if (animPages.Begin(Topic.AnimOptions, null, null, changed, AnimToolsToUsual))
        {
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(ImGui.GetStyle().ItemSpacing.X, 6f * Theme.Scale));
            var row = default(Ui.TileRow);
            for (var i = 0; i < AnimToolCount; i++)
            {
                if (i % 2 == 0)
                    row = Ui.BeginTiles(2, side: true);
                var (name, words, tip, icon, on, usual) = AnimTool(i);
                var (_, flips) = Ui.TopicTile(row, i % 2, icon, name, on ? words : "off", on, on != usual, on, tip, page: false);
                Search.Named(name, tip);
                if (flips)
                    SetAnimTool(i, !on);
                if (i % 2 == 1 || i == AnimToolCount - 1)
                    Ui.EndTiles(row);
            }

            ImGui.PopStyleVar();
        }

        TopicPages.End();
        if (open != Topic.Home && animPages.Open == Topic.Home)
            Turned();
    }

    /// <summary> All of them as they come, and what puts back how they were. </summary>
    private Action AnimToolsToUsual()
    {
        var were = new bool[AnimToolCount];
        for (var i = 0; i < were.Length; i++)
        {
            were[i] = AnimTool(i).On;
            SetAnimTool(i, AnimTool(i).Usual);
        }

        return () =>
        {
            for (var i = 0; i < were.Length; i++)
                SetAnimTool(i, were[i]);
        };
    }

    private (string Name, string Words, string Tip, FontAwesomeIcon Icon, bool On, bool Usual) AnimTool(int which) => which switch
    {
        0 => (PlaysOn, "while you walk", PlaysOnTip, FontAwesomeIcon.Walking, Config.AnimWalks, Configuration.Defaults.AnimWalks),
        1 => (CarrierWalks, "when carrying", CarrierWalksTip, FontAwesomeIcon.ShoePrints, Config.AnimCarrierWalks, Configuration.Defaults.AnimCarrierWalks),
        2 => (AnimSounds, "music and steps", AnimSoundsTip, FontAwesomeIcon.VolumeUp, Config.AnimSounds, Configuration.Defaults.AnimSounds),
        3 => (AnimEffectsName, "lights and smoke", AnimEffectsTip, FontAwesomeIcon.Magic, Config.AnimEffects, Configuration.Defaults.AnimEffects),
        4 => (RealBodiesName, "in the pictures", RealBodiesTip, FontAwesomeIcon.User, Config.RealBodies, Configuration.Defaults.RealBodies),
        5 => (ShotDrift, "slowly, for videos", ShotDriftTip, FontAwesomeIcon.Video, Config.ShotDrifts, Configuration.Defaults.ShotDrifts),
        6 => (ShotHides, "in the good shot", ShotHidesTip, FontAwesomeIcon.EyeSlash, Config.ShotHidesWindows, Configuration.Defaults.ShotHidesWindows),
        7 => (ShotChat, "in the good shot", ShotChatTip, FontAwesomeIcon.CommentDots, Config.ShotKeepsChat, Configuration.Defaults.ShotKeepsChat),
        8 => (FinalThrust, "toward a climax", FinalThrustTip, FontAwesomeIcon.Fire, Config.AnimLastThrust, Configuration.Defaults.AnimLastThrust),
        _ => (PauseOutside, "until you pick", PauseOutsideTip, FontAwesomeIcon.Pause, Config.AnimPauses, Configuration.Defaults.AnimPauses),
    };

    private void SetAnimTool(int which, bool on)
    {
        switch (which)
        {
            case 0: Config.AnimWalks = on; break;
            case 1: Config.AnimCarrierWalks = on; break;
            case 2: Config.AnimSounds = on; break;
            case 3: Config.AnimEffects = on; break;
            case 4: Config.RealBodies = on; break;
            case 5: Config.ShotDrifts = on; break;
            case 6: Config.ShotHidesWindows = on; break;
            case 7: Config.ShotKeepsChat = on; break;
            case 8: Config.AnimLastThrust = on; break;
            default: Config.AnimPauses = on; break;
        }

        Config.Save();
    }
}
