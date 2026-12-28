using System;

namespace Entwine.Windows;

/// <summary> Sync and Adjust with one partner, as the intimate menu's bottom row and the Overview cards' Sync and Adjust row show them. </summary>
internal sealed class ToolsView
{
    /// <summary> What Sync does, in the same words wherever it is said: the menu, the Touch card, the chat, the settings. </summary>
    public const string SyncWords = "Puts their animation in step with yours. Yours never jumps.";

    /// <summary> The last line of a tooltip of Sync or Adjust while it is not known yet whether the partner's Entwine has them. </summary>
    public const string ReachMaybe = "Their screen too, with Entwine 1.0 or newer.";

    /// <summary> Who, by name as the scene has it; empty for nobody. </summary>
    public string Partner { get; set; } = string.Empty;

    /// <summary> One of the user's own companions: everything stays on this screen. </summary>
    public bool Companion { get; set; }

    /// <summary> Drawn this frame. </summary>
    public bool Here { get; set; }

    /// <summary> Sync does something: both play a looping animation the game shows, and it is not the climax. </summary>
    public bool MaySync { get; set; }

    /// <summary> The Sync button's tooltip: what it does and which screens, or why it is dim. </summary>
    public string SyncTip { get; set; } = string.Empty;

    /// <summary> A sync on this screen a moment ago: the button reads "Synced", lit, for 2 s. </summary>
    public bool SyncLit { get; set; }

    /// <summary> In a round: Sync is on, as it is from the start; and the two are really kept together right now. </summary>
    public bool SyncKeeps { get; set; }
    public bool SyncHolds { get; set; }

    /// <summary> Switches that off and on. </summary>
    public Action? SwitchSync { get; set; }

    /// <summary> Puts the partner's looping animation in step with the user's. </summary>
    public Action? Sync { get; set; }

    public LineUpView LineUp { get; } = new();

    /// <summary> The nudges show under the row while the line-up is on. </summary>
    public bool NudgesOpen { get; set; } = true;

    /// <summary> Words for the menu's status line and the Emotes row of an Overview card: a press of Sync, Adjust or Line up here or on the partner's screen ("Animations synced."), or why Adjust let go; empty for none. </summary>
    public string ToolNote { get; set; } = string.Empty;

    /// <summary> <see cref="ToolNote"/> is about a press: it comes before a pace press. </summary>
    public bool ToolNoteFresh { get; set; }

    /// <summary> One more with every press shown in <see cref="ToolNote"/>, so a second Sync shows again. </summary>
    public int PressNumber { get; set; }

    /// <summary> When the press or let-go in <see cref="ToolNote"/> was, by the tools' clock: its words are made once. </summary>
    public long NoteAt { get; set; }

    /// <summary> Who pressed last, and what. </summary>
    public IntimateBy LastBy { get; set; }

    public IntimateMove LastMove { get; set; }

    /// <summary> Opens the arrows of Adjust, and shuts them again. Shut with nothing moved it is off again; moved, the two stay as they are and it stays on. </summary>
    public void OpenAdjust()
    {
        var open = LineUp.On && NudgesOpen;
        NudgesOpen = !open;
        if (open ? LineUp.InAnimation || LineUp.AtReal : !LineUp.On)
            LineUp.Toggle?.Invoke();
    }

    /// <summary> What was said last is about Adjust, not about Sync. </summary>
    public bool NoteIsAdjusts => LastMove is IntimateMove.Adjusts or IntimateMove.LinedUp or IntimateMove.LetGo;

    /// <summary> The Touch card's short status: "with Mira", "synced with Mira", "adjusting with Mira", "lined up with Mira", "nobody close". </summary>
    public string Status()
    {
        var first = FirstName(Partner);
        return first.Length == 0 ? "nobody close" : LineUp.On ? LineUp.Exact ? $"lined up with {first}" : $"adjusting with {first}" : SyncLit ? $"synced with {first}" : $"with {first}";
    }

    /// <summary> The status line's words for one press or let-go. </summary>
    public static string NoteFor(IntimateMove move, IntimateBy by, string partner, string why = "")
    {
        var them = FirstName(partner);
        var theirs = by == IntimateBy.Them && them.Length > 0;
        return move switch
        {
            IntimateMove.Synced => theirs ? $"{them} synced the animations." : "Animations synced.",
            IntimateMove.Adjusts => theirs ? $"{them} turned on Adjust." : "Adjust is on.",
            IntimateMove.LinedUp => theirs ? $"{them} lined you up." : "Lined up.",
            IntimateMove.LetGo when by == IntimateBy.Nobody => why.Length > 0 ? $"Let go: {why}." : "Let go.",
            IntimateMove.LetGo => theirs ? $"{them} let go." : "Let go.",
            _ => string.Empty,
        };
    }

    /// <summary> The first word of a name: "Mira" of "Mira Sol". </summary>
    public static string FirstName(string name)
    {
        var cut = name.IndexOf(' ', StringComparison.Ordinal);
        return cut > 0 ? name[..cut] : name;
    }
}
