using System;
using System.Globalization;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> What the menu and the Touch card show of the line-up with one partner, and what their buttons do. </summary>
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

    /// <summary> One of the user's own companions: drawn on this screen, and on their pairs' screens where those show the user's companions. </summary>
    public bool Companion { get; set; }

    /// <summary> Neither: a pair whose screen has said nothing yet. </summary>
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

    /// <summary> The user's own character is the one drawn on the partner's spot, on both screens; false: the partner is drawn on the user's. </summary>
    public bool MoveMe { get; set; }

    /// <summary> Who is drawn on the other's spot: true for the user. </summary>
    public Action<bool>? Mover { get; set; }

    /// <summary> Straight to a spot, dragged or typed; true once the drag or the typing is done. </summary>
    public Action<LineUpOffset, bool>? Place { get; set; }

    /// <summary> How a row's value is typed and shown in a box: centimetres, or degrees. </summary>
    public static float Shown(LineUpAxis axis, float value) => axis == LineUpAxis.Turn ? LineUpOffset.Wrap(value) : value * 100f;

    /// <summary> A typed number back as the row keeps it. </summary>
    public static float FromShown(LineUpAxis axis, float typed) => axis == LineUpAxis.Turn ? LineUpOffset.Wrap(typed) : typed / 100f;

    /// <summary> How far one pixel of a drag moves a row: a millimetre, or half a degree; Shift five times that. </summary>
    public static float PerPixel(LineUpAxis axis, bool big) => (axis == LineUpAxis.Turn ? 0.5f : 0.001f) * (big ? 5f : 1f);

    /// <summary> The tooltip of a row's value. </summary>
    public static string ValueTip(LineUpAxis axis) => axis switch
    {
        LineUpAxis.Turn => "Drag to turn them, Shift for faster. Double-click: type degrees (+ is left). Right-click: straight.",
        LineUpAxis.Up => "Drag to move them, Shift for faster. Double-click: type centimetres (+ is up). Right-click: level.",
        LineUpAxis.Right => "Drag to move them, Shift for faster. Double-click: type centimetres (+ is right). Right-click: 0.",
        _ => "Drag to move them, Shift for faster. Double-click: type centimetres (+ is ahead). Right-click: 0.",
    };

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

    private static readonly System.Collections.Generic.Dictionary<(LineUpAxis, bool, string), string> NudgeTips = new();

    /// <summary> The tooltip of a nudge button: what it does, with the step sizes. Made once for each partner: eight buttons ask every frame. </summary>
    public static string NudgeTip(LineUpAxis axis, int direction, string partner)
    {
        if (NudgeTips.TryGetValue((axis, direction > 0, partner), out var made))
            return made;

        var who = partner.Length > 0 ? partner : "them";
        return NudgeTips[(axis, direction > 0, partner)] = (axis, direction > 0) switch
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

    /// <summary> The words at the left of the last nudge row: which screens draw it, once that is known; nothing while it is not (the tooltips say it then). </summary>
    public string Reach() => !May && !On ? "Both need to be drawn" : Companion ? "Your pairs see it too" : Both ? "Both screens" : Alone ? "Only your screen" : string.Empty;

    /// <summary> The tooltip of the choice of who moves. </summary>
    public string MoverTip(bool me)
    {
        var who = Partner.Length > 0 ? Partner : "them";
        var screens = Both ? " Their screen shows the same." : Alone ? " Only on your screen." : $" {ToolsView.ReachMaybe}";
        return me
            ? $"You are drawn on {who}'s spot, as they stand. Your camera and name stay where you really are.{screens}"
            : $"{who} is drawn on your spot, as you stand.{screens}";
    }

    /// <summary> The tooltip of the button itself. </summary>
    public string ButtonTip()
    {
        var who = Partner.Length > 0 ? Partner : "them";
        if (!May)
            return WhyNot.Length > 0 ? WhyNot : "Both of you need to be drawn.";
        if (On)
            return Companion ? "Lined up. Your pairs see it there too. Click to let go." : Both ? "Lined up on both screens. Click to let go." : Alone ? "Lined up only on your screen. Click to let go." : $"Lined up. Click to let go.\n{ToolsView.ReachMaybe}";
        if (Companion)
            return $"Puts {who} on your spot, facing your way. Your pairs see it there too.";
        var also = Both ? "Their screen draws you on theirs." : Alone ? "Only on your screen." : ToolsView.ReachMaybe;
        return $"Draws {who} on your spot, facing your way. Nobody really moves.\n{also}";
    }
}
