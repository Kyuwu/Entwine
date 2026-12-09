using System;

namespace Entwine.Windows;

/// <summary>
/// Sync and Line up with one partner, as the intimate menu's bottom row and the Touch card's "In step" row show them.
/// One per partner for the session, filled by Intimate.PartnerTools.ViewOf just before it is drawn; the menu
/// (IntimateView.Tools) and the card draw the very same one, so they always agree. The windows only read it and call
/// back. Nothing in here touches the game, so the preview fills one by hand for its pictures.
/// </summary>
internal sealed class ToolsView
{
    /// <summary> What Sync does, in the same words wherever it is said: the menu, the Touch card, the chat, the settings. </summary>
    public const string SyncWords = "Puts their animation in step with yours. Yours never jumps.";

    /// <summary> The last line of a tooltip of Sync or Line up while it is not known yet whether the partner's Entwine has them. </summary>
    public const string ReachMaybe = "Their screen too, with Entwine 1.0 or newer.";

    /// <summary> Who, by name as the scene has it; empty for nobody. </summary>
    public string Partner { get; set; } = string.Empty;

    /// <summary> One of the user's own companions: everything stays on this screen. </summary>
    public bool Companion { get; set; }

    /// <summary> Drawn this frame. </summary>
    public bool Here { get; set; }

    // ---- Sync ----

    /// <summary> Sync does something: both play a looping animation the game shows, and it is not the climax. </summary>
    public bool MaySync { get; set; }

    /// <summary> The Sync button's tooltip: what it does and which screens, or why it is dim. </summary>
    public string SyncTip { get; set; } = string.Empty;

    /// <summary> A sync on this screen a moment ago: the button reads "Synced", lit, for 2 s. </summary>
    public bool SyncLit { get; set; }

    /// <summary> Puts the partner's looping animation in step with the user's. The user's own never jumps. </summary>
    public Action? Sync { get; set; }

    // ---- Line up ----

    public LineUpView LineUp { get; } = new();

    /// <summary> The nudges show under the row while the line-up is on. The chevron flips this; it is kept for the session. </summary>
    public bool NudgesOpen { get; set; } = true;

    // ---- the last press, for the status line ----

    /// <summary>
    /// Words for the menu's status line and the Touch card's row: a press of Sync or Line up here or on the partner's
    /// screen ("Animations synced.", "Mira lined you up."), or why the line-up let go ("Let go: you moved."); empty for
    /// none. Kept 4 s after a press and 6 s after a let-go.
    /// </summary>
    public string ToolNote { get; set; } = string.Empty;

    /// <summary> <see cref="ToolNote"/> is about a press: it comes before a pace press. False for why the line-up let go, which comes after the socket note. </summary>
    public bool ToolNoteFresh { get; set; }

    /// <summary> One more with every press shown in <see cref="ToolNote"/>, so a second Sync shows again. </summary>
    public int PressNumber { get; set; }

    /// <summary> When the press or let-go in <see cref="ToolNote"/> was, by the tools' clock: its words are made once. </summary>
    public long NoteAt { get; set; }

    /// <summary> Who pressed last, and what. </summary>
    public IntimateBy LastBy { get; set; }

    public IntimateMove LastMove { get; set; }

    /// <summary> The Touch card's short status: "with Mira", "synced with Mira", "lined up with Mira", "nobody close". </summary>
    public string Status()
    {
        var first = FirstName(Partner);
        return first.Length == 0 ? "nobody close" : LineUp.On ? $"lined up with {first}" : SyncLit ? $"synced with {first}" : $"with {first}";
    }

    /// <summary> The status line's words for one press or let-go. <paramref name="why"/>: why the line-up let go by itself, such as "you moved". </summary>
    public static string NoteFor(IntimateMove move, IntimateBy by, string partner, string why = "")
    {
        var them = FirstName(partner);
        var theirs = by == IntimateBy.Them && them.Length > 0;
        return move switch
        {
            IntimateMove.Synced => theirs ? $"{them} synced the animations." : "Animations synced.",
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
