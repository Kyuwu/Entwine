using System;
using System.Globalization;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary>
/// What the menu and the Touch card show of the line-up with one partner, and what their buttons do: one button that
/// turns it on and off, and under it, while it is on, four rows of nudges and a reset. Filled with the rest of
/// <see cref="ToolsView"/> (Intimate.PartnerTools.ViewOf); the windows only read it and call back. Nothing in here
/// touches the game.
/// </summary>
internal sealed class LineUpView
{
    /// <summary> The button does something: both of you are drawn, and it is not the climax. </summary>
    public bool May { get; set; }

    /// <summary> Why the button does nothing, in a few words for its tooltip, such as "Not during the climax."; empty while it does. </summary>
    public string WhyNot { get; set; } = string.Empty;

    public bool On { get; set; }

    /// <summary> The partner's screen draws it too, the mirror way: a pair whose Entwine knows the line-up. </summary>
    public bool Both { get; set; }

    /// <summary> Only this screen can draw it: a companion, somebody without Entwine, or a pair whose Entwine does not know it. </summary>
    public bool Alone { get; set; }

    /// <summary> Neither: a pair whose screen has said nothing yet. Theirs draws it too if their Entwine is new enough. </summary>
    public bool Maybe => !Both && !Alone;

    /// <summary> Who the user is with, by first name, for the words on the button. </summary>
    public string Partner { get; set; } = string.Empty;

    /// <summary> Where the partner is drawn against the user, as set: not the eased value. </summary>
    public LineUpOffset Offset { get; set; }

    /// <summary> Why it last ended by itself, in a few words; empty for none. </summary>
    public string Ended { get; set; } = string.Empty;

    public Action? Toggle { get; set; }

    /// <summary> One nudge: which way, + or -, and whether Shift was held for a big step. </summary>
    public Action<LineUpAxis, int, bool>? Nudge { get; set; }

    public Action? Reset { get; set; }

    /// <summary> The four rows, in the order they show. </summary>
    public static readonly LineUpAxis[] Rows = [LineUpAxis.Forward, LineUpAxis.Right, LineUpAxis.Up, LineUpAxis.Turn];

    /// <summary> The word in front of a row. </summary>
    public static string Label(LineUpAxis axis) => axis switch
    {
        LineUpAxis.Forward => "Forward",
        LineUpAxis.Right => "Sideways",
        LineUpAxis.Up => "Height",
        _ => "Turn",
    };

    /// <summary> What one row says of where the partner is: "3 cm ahead", "2 cm left", "0 cm", "level", "15 deg right", "straight". </summary>
    public static string Words(LineUpAxis axis, float value)
    {
        if (axis == LineUpAxis.Turn)
        {
            var degrees = (int)MathF.Round(MathF.Abs(LineUpOffset.Wrap(value)));
            return degrees == 0 ? "straight" : degrees == 180 ? "turned round" : $"{degrees}\u00B0 {(value > 0f ? "left" : "right")}";
        }

        var cm = MathF.Round(MathF.Abs(value) * 1000f) / 10f;
        if (cm < 0.05f)
            return axis == LineUpAxis.Up ? "level" : "0 cm";

        var number = cm % 1f == 0f ? ((int)cm).ToString(CultureInfo.InvariantCulture) : cm.ToString("0.0", CultureInfo.InvariantCulture);
        var way = axis switch
        {
            LineUpAxis.Forward => value > 0f ? "ahead" : "back",
            LineUpAxis.Right => value > 0f ? "right" : "left",
            _ => value > 0f ? "up" : "down",
        };
        return $"{number} cm {way}";
    }

    /// <summary> The tooltip of a nudge button: what it does, with the step sizes. </summary>
    public static string NudgeTip(LineUpAxis axis, int direction, string partner)
    {
        var who = partner.Length > 0 ? partner : "them";
        return (axis, direction > 0) switch
        {
            (LineUpAxis.Forward, true) => $"Moves {who} 1 cm forward. Shift: 10 cm.",
            (LineUpAxis.Forward, false) => $"Moves {who} 1 cm back. Shift: 10 cm.",
            (LineUpAxis.Right, true) => $"Moves {who} 1 cm to your right. Shift: 10 cm.",
            (LineUpAxis.Right, false) => $"Moves {who} 1 cm to your left. Shift: 10 cm.",
            (LineUpAxis.Up, true) => $"Moves {who} 1 cm up. Shift: 5 cm.",
            (LineUpAxis.Up, false) => $"Moves {who} 1 cm down. Shift: 5 cm.",
            (_, true) => $"Turns {who} 1\u00B0 to the left. Shift: 15\u00B0.",
            _ => $"Turns {who} 1\u00B0 to the right. Shift: 15\u00B0.",
        };
    }

    /// <summary>
    /// The words at the left of the last nudge row: which screens draw it, once that is known; nothing while it is not
    /// (the tooltips say it then). While on and dim (the climax) it still says which.
    /// </summary>
    public string Reach() => !May && !On ? "Both need to be drawn" : Both ? "Both screens" : Alone ? "Only your screen" : string.Empty;

    /// <summary> The tooltip of the button itself. </summary>
    public string ButtonTip()
    {
        var who = Partner.Length > 0 ? Partner : "them";
        if (!May)
            return WhyNot.Length > 0 ? WhyNot : "Both of you need to be drawn.";
        if (On)
            return Both ? "Lined up on both screens. Click to let go." : Alone ? "Lined up only on your screen. Click to let go." : $"Lined up. Click to let go.\n{ToolsView.ReachMaybe}";
        var also = Both ? "Their screen draws you on theirs." : Alone ? "Only on your screen." : ToolsView.ReachMaybe;
        return $"Draws {who} on your spot, facing your way. Nobody really moves.\n{also}";
    }
}
