using System;

namespace Entwine.Windows;

/// <summary> Where the two are in the flow: going at a pace, building up, the climax, and resting after it. </summary>
internal enum IntimateStage
{
    /// <summary> Going at the pace chosen. </summary>
    Going,

    /// <summary> From the press of Climax to the climax: a short while of going faster. </summary>
    BuildUp,

    /// <summary> The climax itself, for both at once. </summary>
    Climax,

    /// <summary> After it: slow, until one of them presses Again. </summary>
    After,
}

/// <summary> Who pressed last. </summary>
internal enum IntimateBy
{
    Nobody,
    You,
    Them,
}

/// <summary> What was pressed last. </summary>
internal enum IntimateMove
{
    None,
    Slower,
    Faster,
    Again,
    Climax,
    HeldBack,

    /// <summary> Sync: the other's looping animation was put in step with the user's. </summary>
    Synced,

    /// <summary> Line up: turned on. </summary>
    LinedUp,

    /// <summary> Line up: turned off by a press, or it let go by itself. </summary>
    LetGo,
}

/// <summary> What the intimate menu shows, and what its buttons do. </summary>
internal sealed class IntimateView
{
    /// <summary> How many paces there are, from the slowest to the fastest. </summary>
    public const int Paces = Deform.IntimatePace.Top + 1;

    /// <summary> The mode is on: the menu shows. </summary>
    public bool Active { get; set; }

    /// <summary> Who the user is with, by name. </summary>
    public string Partner { get; set; } = string.Empty;

    /// <summary> Who gives, from what is in right now: "Giver: you · Receiver: Mira", "Giver: Mira · Receiver: you" or "Both: Giver and Receiver"; empty for none. </summary>
    public string RoleLine { get; set; } = string.Empty;

    /// <summary> True when the other's screen follows this one: a pair who has the mode too. </summary>
    public bool InStep { get; set; }

    public IntimateStage Stage { get; set; }

    /// <summary> The pace picked, from 0, the slowest, to <see cref="Paces"/> - 1, the fastest. </summary>
    public int Pace { get; set; }

    /// <summary> What the menu calls the pace right now: its name while going and building up, "Together" during the climax, "Resting" afterwards. </summary>
    public string PaceLabel { get; set; } = string.Empty;

    /// <summary> How long the stage has been going, in seconds. </summary>
    public float StageTime { get; set; }

    /// <summary> How long the build-up or the climax lasts, in seconds; afterwards, how long until Again is ready. 0 while going at a pace. </summary>
    public float StageLength { get; set; }

    /// <summary> Afterwards: how many seconds until Again does something; 0 once it does. </summary>
    public float AgainIn { get; set; }

    /// <summary> Going at a pace: how many seconds until Climax does something again after Again; 0 once it does. </summary>
    public float ClimaxIn { get; set; }

    /// <summary> Slower does something: a step slower, or during the build-up it holds back. </summary>
    public bool MaySlower { get; set; }

    /// <summary> Faster does something. </summary>
    public bool MayFaster { get; set; }

    /// <summary> Either of the two pace buttons does something. </summary>
    public bool MayPace => MaySlower || MayFaster;

    /// <summary> Climax does something: not during a climax, and not in the first seconds after Again. </summary>
    public bool MayClimax { get; set; }

    /// <summary> Again does something: a few seconds after the climax. </summary>
    public bool MayAgain { get; set; }

    /// <summary> Who pressed last, and what: for the line of status. </summary>
    public IntimateBy LastBy { get; set; }

    public IntimateMove LastMove { get; set; }

    /// <summary> One plain line the menu shows in place of its usual status while something of the mode cannot work, such as "No looping animation to slow."; empty for none. </summary>
    public string Note { get; set; } = string.Empty;

    /// <summary> A longer build-up or the climax timer, in a few words: "Climax by itself in 4:12."; empty for none. </summary>
    public string AutoNote { get; set; } = string.Empty;

    /// <summary> <see cref="AutoNote"/> is of a build-up rising right now: it comes before any other line, also a press of a moment ago. </summary>
    public bool AutoRising { get; set; }

    /// <summary> The user's own character stays where it is: walking, turning and jumping do nothing until this is off again. </summary>
    public bool Stay { get; set; }

    /// <summary> Why the character cannot be kept in place, in a few words; empty while it can. </summary>
    public string StayNote { get; set; } = string.Empty;

    /// <summary> Intimate mode's sounds are on: the speaker in the menu's corner shows it and switches them. </summary>
    public bool Sounds { get; set; } = true;

    /// <summary> The menu is one slim strip: Slower, the pace, Faster, Climax, Cum and Push out. </summary>
    public bool Compact { get; set; }

    /// <summary> Sync and Line up with the partner. </summary>
    public ToolsView Tools { get; set; } = new();

    /// <summary> The Cum bar beside them, and Push out. </summary>
    public CumView Cum { get; } = new();

    /// <inheritdoc/>
    public bool MaySync { get => Tools.MaySync; set => Tools.MaySync = value; }

    /// <inheritdoc/>
    public string SyncTip { get => Tools.SyncTip; set => Tools.SyncTip = value; }

    /// <inheritdoc/>
    public bool SyncLit { get => Tools.SyncLit; set => Tools.SyncLit = value; }

    /// <inheritdoc/>
    public Action? Sync { get => Tools.Sync; set => Tools.Sync = value; }

    /// <inheritdoc/>
    public LineUpView LineUp => Tools.LineUp;

    /// <inheritdoc/>
    public bool NudgesOpen { get => Tools.NudgesOpen; set => Tools.NudgesOpen = value; }

    /// <inheritdoc/>
    public string ToolNote { get => Tools.ToolNote; set => Tools.ToolNote = value; }

    /// <inheritdoc/>
    public bool ToolNoteFresh { get => Tools.ToolNoteFresh; set => Tools.ToolNoteFresh = value; }

    /// <inheritdoc/>
    public int PressNumber { get => Tools.PressNumber; set => Tools.PressNumber = value; }

    /// <summary> The row of sockets shows. </summary>
    public bool ShowSockets { get; set; }

    /// <summary> The two sockets' names as the windows show them: the vagina's first, then the anus's. </summary>
    public string[] SocketNames { get; } = [string.Empty, string.Empty];

    /// <summary> Which of the two the plug is in: 0, 1, or -1 for neither. </summary>
    public int SocketIn { get; set; } = -1;

    /// <summary> Which of the two was picked: 0, 1, or -1 for none yet. </summary>
    public int SocketPicked { get; set; } = -1;

    /// <summary> Which of the two the plug can go over to right now. </summary>
    public bool[] SocketReach { get; } = [false, false];

    /// <summary> The row does something: not from the press of Climax to the end of the climax. </summary>
    public bool MayPickSocket { get; set; }

    /// <summary> The partner's screen follows the pace but its Entwine is from before socket picks: a pick moves the plug only on this screen. </summary>
    public bool SocketsHereOnly { get; set; }

    /// <summary> One plain line about the sockets, such as "Anus is out of reach." or "Mira picked anus."; empty for none. </summary>
    public string SocketNote { get; set; } = string.Empty;

    /// <summary> <see cref="SocketNote"/> is about a press of a moment ago: it comes before anything else for a few seconds. </summary>
    public bool SocketNoteFresh { get; set; }

    /// <summary> The name of the socket in use; empty while neither, or when there is nothing to pick between. </summary>
    public string SocketUsed { get; set; } = string.Empty;

    /// <summary> A step slower. </summary>
    public Action? Slower { get; set; }

    /// <summary> A step faster. </summary>
    public Action? Faster { get; set; }

    /// <summary> Starts the build-up to the climax, for both. </summary>
    public Action? Climax { get; set; }

    /// <summary> After the climax: goes on. </summary>
    public Action? Again { get; set; }

    /// <summary> One of the two sockets was pressed: 0 for the vagina, 1 for the anus. </summary>
    public Action<int>? PickSocket { get; set; }

    /// <summary> Staying in place or not, as the user just chose. </summary>
    public Action<bool>? SetStay { get; set; }

    /// <summary> Sounds on or off, as the user just chose with the speaker. </summary>
    public Action<bool>? SetSounds { get; set; }

    /// <summary> The strip or the full menu, as the user just chose on the menu. </summary>
    public Action<bool>? SetCompact { get; set; }

    /// <summary> The user closed the menu. </summary>
    public Action? Close { get; set; }

    /// <summary> The user ended the round with End on the menu: as the Leave key and /entwine intimate off. </summary>
    public Action? Leave { get; set; }
}
