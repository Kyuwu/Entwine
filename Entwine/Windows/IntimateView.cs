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

    /// <summary> Line up: one of the two put exactly on the other's spot. </summary>
    LinedUp,

    /// <summary> Adjust: turned off by a press, or it let go by itself. </summary>
    LetGo,

    /// <summary> Adjust: turned on, from where both are. </summary>
    Adjusts,
}

/// <summary> What the pace moves in a round alone. </summary>
internal enum SoloMoves
{
    /// <summary> Nothing yet: no hand strokes and no emote loops. </summary>
    Nothing,
    RightHand,
    LeftHand,
    Emote,

    /// <summary> The floating friend, in one of the user's openings. </summary>
    Friend,
}

/// <summary> What the intimate menu shows, and what its buttons do. </summary>
internal sealed class IntimateView
{
    /// <summary> How many paces there are, from the slowest to the fastest. </summary>
    public const int Paces = Deform.IntimatePace.Top + 1;

    /// <summary> The mode is on: the menu shows. </summary>
    public bool Active { get; set; }

    /// <summary> No round goes on and the menu stays as it was, at rest, until the user closes it or the next round begins. </summary>
    public bool Lingers { get; set; }

    /// <summary> While it lingers: a round alone can be started now, what starts one, and what closes the menu. </summary>
    public bool MayStart { get; set; }
    public Action? Start { get; set; }
    public Action? Shut { get; set; }

    /// <summary> What the user's vagina and anus hold, and those of whoever the round is or was with: their places on the menu fill with it. </summary>
    public Entwine.Cum.HeldNow[] OwnHolds { get; } = new Entwine.Cum.HeldNow[Entwine.Cum.CumHeld.Openings];
    public Entwine.Cum.HeldNow[] TheirHolds { get; } = new Entwine.Cum.HeldNow[Entwine.Cum.CumHeld.Openings];

    /// <summary> The round has nobody in it but the user: the menu has no rows for two then. </summary>
    public bool Solo { get; set; }

    /// <summary> Alone: what the pace moves, how full the ring round Climax is (0 to 1), and that nobody else sees anything of it. </summary>
    public SoloMoves Moves { get; set; }
    public float Ring { get; set; }
    public bool OnlyHere { get; set; }

    /// <summary> What the menu's line says in a round alone while nothing else is to be said: what the pace moves, or how to give it something to move. </summary>
    internal static string SoloIdle(SoloMoves moves) => moves switch
    {
        SoloMoves.RightHand => "The pace moves your right hand.",
        SoloMoves.LeftHand => "The pace moves your left hand.",
        SoloMoves.Emote => "The pace moves your emote.",
        SoloMoves.Friend => "The pace moves your floating friend.",
        _ => "Touch yourself, or play a looping emote.",
    };

    /// <summary> Who the user is with, by name; empty alone. </summary>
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

    /// <summary> The user sees a good shot of the two instead of the usual camera. </summary>
    public bool Shot { get; set; }

    /// <summary> Why that cannot be, in a few words; empty while it can. </summary>
    public string ShotNote { get; set; } = string.Empty;

    /// <summary> Intimate mode's sounds are on: the speaker in the menu's corner shows it and switches them. </summary>
    public bool Sounds { get; set; } = true;

    /// <summary> The menu shows what the moment needs and nothing else; off: the full menu, or the strip. </summary>
    public bool Moments { get; set; }

    /// <summary> The menu is one slim strip: Slower, the pace, Faster, Climax, Cum and Push out. </summary>
    public bool Compact { get; set; }

    /// <summary> Record mode, which the menu has on its other side; null where there is none. </summary>
    public Recording.RecordView? Record { get; set; }

    /// <summary> Sync and Line up with the partner. </summary>
    public ToolsView Tools { get; set; } = new();

    /// <summary> The Cum bar beside them, and Push out. </summary>
    public CumView Cum { get; } = new();

    /// <summary> This and those below go straight to <see cref="Tools"/>, the view the Overview card draws too. </summary>
    public bool MaySync { get => Tools.MaySync; set => Tools.MaySync = value; }

    public string SyncTip { get => Tools.SyncTip; set => Tools.SyncTip = value; }

    public Action? Sync { get => Tools.Sync; set => Tools.Sync = value; }

    public LineUpView LineUp => Tools.LineUp;

    public bool NudgesOpen { get => Tools.NudgesOpen; set => Tools.NudgesOpen = value; }

    public string ToolNote { get => Tools.ToolNote; set => Tools.ToolNote = value; }

    public bool ToolNoteFresh { get => Tools.ToolNoteFresh; set => Tools.ToolNoteFresh = value; }

    public int PressNumber { get => Tools.PressNumber; set => Tools.PressNumber = value; }

    /// <summary> The row of sockets shows. </summary>
    public bool ShowSockets { get; set; }

    /// <summary> It is in a mouth, at one, or about to go into one: nothing of the row can be picked then, and what was picked holds nothing. </summary>
    public bool InMouth { get; set; }

    /// <summary> How many there are in the row at the most: the vagina, the anus, and outside. </summary>
    public const int Sockets = 3;

    /// <summary> The row's names as the windows show them: the vagina's, the anus's, then "Outside". Empty for one the body does not have. </summary>
    public string[] SocketNames { get; } = [string.Empty, string.Empty, string.Empty];

    /// <summary> Which of them the plug is in, or lies outside by: 0, 1, 2, or -1 for none. </summary>
    public int SocketIn { get; set; } = -1;

    /// <summary> Which of them was picked: 0, 1, 2, or -1 for none yet. </summary>
    public int SocketPicked { get; set; } = -1;

    /// <summary> Which of them the plug can go over to right now. </summary>
    public bool[] SocketReach { get; } = [false, false, false];

    /// <summary> With a floating friend out and a model of it that goes in: the row that sends one into each of the user's own openings, or back round them. </summary>
    public bool ShowFriend { get; set; }

    /// <summary> That row's names: the user's own vagina, anus and mouth. </summary>
    public static readonly string[] FriendNames = ["Vagina", "Anus", "Mouth"];

    /// <summary> Which of them the user's body has on now. </summary>
    public bool[] FriendReach { get; } = [false, false, false];

    /// <summary> Which of them have a floating friend sent to them. </summary>
    public bool[] FriendIn { get; } = [false, false, false];

    /// <summary> Which of them somebody else has right now: no friend goes there meanwhile. </summary>
    public bool[] FriendTaken { get; } = [false, false, false];

    /// <summary> How many friends are out that go in. </summary>
    public int FriendsOut { get; set; } = 1;

    /// <summary> One of them was pressed: sends a friend there, or takes the one that has it out. </summary>
    public Action<int>? PickFriend { get; set; }

    /// <summary> Its model cums: the row also has its finish, in the opening or pulled out over it; and which is picked. </summary>
    public bool FriendCums { get; set; }
    public bool FriendPullOut { get; set; }

    /// <summary> Picks its finish: pulled out (true) or in. </summary>
    public Action<bool>? PickFriendFinish { get; set; }

    /// <summary> Pulled out, where it cums: as <see cref="Aim"/>, every place in reach, for it flies there; and picks that. </summary>
    public int FriendAim { get; set; }
    public Action<int>? PickFriendAim { get; set; }

    /// <summary> How deep it goes, as a share of how far it can; and sets that, true once the slider is let go. </summary>
    public float FriendDepth { get; set; } = 1f;
    public Action<float, bool>? SetFriendDepth { get; set; }

    /// <summary> The Finish row shows: a penis is with the other body, so there is a way for the climax to end. </summary>
    public bool ShowFinish { get; set; }

    /// <summary> The Finish row does something: not during the climax itself. </summary>
    public bool MayFinish { get; set; }

    /// <summary> Pull out is picked: it comes out just before the climax, and cum lands outside. </summary>
    public bool PullOut { get; set; }

    /// <summary> What Inside says while the partner wants a pull-out, which only they take back; empty while they do not. </summary>
    public string PullOutHeld { get; set; } = string.Empty;

    /// <summary> It only ever ends outside with this one, as one of the two picked that for the other: neither changes it here, and <see cref="PullOutHeld"/> says why. </summary>
    public bool FinishSettled { get; set; }

    /// <summary> Where a pull-out is aimed: 0 straight ahead, 1 the face, 2 the chest, 3 the belly, 4 the back. </summary>
    public int Aim { get; set; }

    /// <summary> Which of those can be aimed at as the two are now. </summary>
    public bool[] AimReach { get; } = [true, false, false, false, false];

    /// <summary> Why one of those is none to pick though it may be in reach: whoever it lands on wants none there. Empty where nothing is against it. </summary>
    public string[] AimNot { get; } = [string.Empty, string.Empty, string.Empty, string.Empty, string.Empty];

    /// <summary> The partner's Entwine is from before 1.8: Outside and a pull-out show only on this screen. </summary>
    public bool FinishHereOnly { get; set; }

    /// <summary> Inside or Pull out was pressed: true for Pull out. </summary>
    public Action<bool>? PickFinish { get; set; }

    /// <summary> An aim was picked, by its number as <see cref="Aim"/> has it. </summary>
    public Action<int>? PickAim { get; set; }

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

    /// <summary> One of the row was pressed: 0 for the vagina, 1 for the anus, 2 for outside. </summary>
    public Action<int>? PickSocket { get; set; }

    /// <summary> Staying in place or not, as the user just chose. </summary>
    public Action<bool>? SetStay { get; set; }

    /// <summary> The user pressed the lock, and did not only get free some other way: the next round begins as they have it now. </summary>
    public Action<bool>? KeepStay { get; set; }

    /// <summary> The shot or the usual camera, as the user just chose with the camera sign. </summary>
    public Action<bool>? SetShot { get; set; }

    /// <summary> Sounds on or off, as the user just chose with the speaker. </summary>
    public Action<bool>? SetSounds { get; set; }

    /// <summary> The strip or the full menu, as the user just chose on the menu. </summary>
    public Action<bool>? SetCompact { get; set; }

    /// <summary> The user closed the menu. </summary>
    public Action? Close { get; set; }

    /// <summary> The round is with a real pair: the menu has a Pause for them. </summary>
    public bool MayPause { get; set; }

    /// <summary> Pauses the pair the round is with, which ends the round as well. </summary>
    public Action? PausePair { get; set; }

    /// <summary> The user ended the round with End on the menu: as the Leave key and /entwine intimate off. </summary>
    public Action? Leave { get; set; }
}
