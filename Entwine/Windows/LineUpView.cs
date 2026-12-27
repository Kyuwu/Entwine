using System;
using System.Globalization;
using Entwine.Anims;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> What the menu and the Touch card show of Adjust with one partner, and what its buttons do. </summary>
internal sealed class LineUpView
{
    /// <summary> The button does something: both of you are drawn, and it is not the climax. </summary>
    public bool May { get; set; }

    /// <summary> Why the button does nothing, in a few words for its tooltip, such as "Not during the climax."; empty while it does. </summary>
    public string WhyNot { get; set; } = string.Empty;

    public bool On { get; set; }

    /// <summary> The partner's screen draws it too: a pair whose Entwine knows the line-up. </summary>
    public bool Both { get; set; }

    /// <summary> Only this screen can draw it: a companion, somebody without Entwine, or a pair whose Entwine does not know it. </summary>
    public bool Alone { get; set; }

    /// <summary> One of the user's own companions: drawn on this screen, and on their pairs' screens where those show the user's companions. </summary>
    public bool Companion { get; set; }

    /// <summary> An animation of the Animations tab plays on the two: the arrows set them apart in it, by how far from where it has them, with no Line up. </summary>
    public bool InAnimation { get; set; }

    /// <summary> Who moves can be chosen in it: with a companion. With a pair the arrows move the other one. </summary>
    public bool Chooses { get; set; }

    /// <summary> How far each axis goes in it while the arrows move the user (<see cref="AnimApart.RangeOf"/>). </summary>
    public (float Least, float Most)[] Room { get; } = new (float, float)[4];

    /// <summary> The arrows count from where this user sees the other one, and how far the two may go does not (<see cref="AnimApart.Opposite"/>): which clicks do nothing any more is said by itself then. </summary>
    public bool Opposite { get; set; }

    /// <inheritdoc cref="AnimApart.Stuck"/>
    public int Stuck { get; set; }

    /// <summary> What is set in it is there again the next time. </summary>
    public bool Stays { get; set; }

    /// <summary> Neither: a pair whose screen has said nothing yet. </summary>
    public bool Maybe => !Both && !Alone;

    /// <summary> Further off than an Entwine before 1.8.1 draws it: such a screen shows the two where they really are. </summary>
    public bool Far { get; set; }

    /// <summary> What the tooltips say while it is <see cref="Maybe"/>. </summary>
    private string MaybeWords => Far ? "Their screen too, with Entwine 1.8.1 or newer." : ToolsView.ReachMaybe;

    /// <summary> Who the user is with, by first name, for the words on the button. </summary>
    public string Partner { get; set; } = string.Empty;

    /// <summary> Where the one who moves is drawn against the other, in the other's frame, as set: not the eased value. </summary>
    public LineUpOffset Offset { get; set; }

    /// <summary> Where the one who moves really is against the other, in the same frame: where Reset goes back to. </summary>
    public LineUpOffset Real { get; set; }

    /// <summary> The one who moves is exactly on the other's spot, facing the same way. </summary>
    public bool Exact => !InAnimation && Offset == LineUpOffset.Zero;

    /// <summary> The one who does not move is drawn somewhere else than they really are too, from when that one was moved. </summary>
    public bool BothMoved { get; set; }

    /// <summary> Both are where they really are. </summary>
    public bool AtReal => !BothMoved && Offset.Near(Real);

    /// <summary> The least and the most one axis may say with the others as they are. </summary>
    public (float Least, float Most) Range(LineUpAxis axis) => !InAnimation ? LineUpMath.Range(axis, Offset, Real) : MoveMe ? Room[(int)axis] : Opposite ? (float.NegativeInfinity, float.PositiveInfinity) : AnimApart.Range(axis, Offset);

    /// <summary> A nudge this way does nothing any more. </summary>
    public bool AtEdge(LineUpAxis axis, int direction)
        => InAnimation && (Stuck & AnimApart.Bit(axis, direction)) != 0 || Range(axis) is var (least, most) && (direction > 0 ? Offset.Of(axis) >= most - 0.0005f : Offset.Of(axis) <= least + 0.0005f);

    /// <summary> Why it last ended by itself, in a few words; empty for none. </summary>
    public string Ended { get; set; } = string.Empty;

    public Action? Toggle { get; set; }

    /// <summary> One nudge: which way, + or -, and how big a step. </summary>
    public Action<LineUpAxis, int, LineUpStep>? Nudge { get; set; }

    /// <summary> The one who moves exactly on the other's spot. </summary>
    public Action? LineUp { get; set; }

    /// <summary> Back to where both really are. </summary>
    public Action? Reset { get; set; }

    /// <summary> The user's own character is the one who moves, on both screens; false: the partner is. </summary>
    public bool MoveMe { get; set; }

    /// <summary> With a companion: Adjust is on with this person as well, by first name, who has a say in where the user is. The arrows do not move the user here meanwhile. Empty for nobody. </summary>
    public string MeTaken { get; set; } = string.Empty;

    /// <summary> With a companion: Adjust with somebody else has the user somewhere else, so this one is only about the companion. </summary>
    public bool MeElsewhere { get; set; }

    /// <summary> Picks who moves: true for the user. </summary>
    public Action<bool>? Mover { get; set; }

    /// <summary> Straight to a spot, dragged or typed; true once the drag or the typing is done. </summary>
    public Action<LineUpOffset, bool>? Place { get; set; }

    /// <summary> How a row's value is typed and shown in a box: centimetres, or degrees. </summary>
    public static float Shown(LineUpAxis axis, float value) => axis == LineUpAxis.Turn ? LineUpOffset.Wrap(value) : value * 100f;

    /// <summary> A typed number back as the row keeps it. </summary>
    public static float FromShown(LineUpAxis axis, float typed) => axis == LineUpAxis.Turn ? LineUpOffset.Wrap(typed) : typed / 100f;

    /// <summary> How far one pixel of a drag moves a row: a millimetre, or half a degree; with Shift five times that, with Ctrl a fifth. </summary>
    public static float PerPixel(LineUpAxis axis, LineUpStep step) => (axis == LineUpAxis.Turn ? 0.5f : 0.001f) * step switch { LineUpStep.Big => 5f, LineUpStep.Fine => 0.2f, _ => 1f };

    /// <summary> The step the keys held right now ask for. </summary>
    public static LineUpStep StepFor(bool ctrl, bool shift) => ctrl ? LineUpStep.Fine : shift ? LineUpStep.Big : LineUpStep.Small;

    /// <summary> The tooltip of a row's value. </summary>
    public static string ValueTip(LineUpAxis axis) => axis switch
    {
        LineUpAxis.Turn => "Drag to turn. Shift: faster, Ctrl: finer.\nDouble-click: type degrees (+ is left). Right-click: straight.",
        LineUpAxis.Up => "Drag to move. Shift: faster, Ctrl: finer.\nDouble-click: type centimetres (+ is up). Right-click: level.",
        LineUpAxis.Right => "Drag to move. Shift: faster, Ctrl: finer.\nDouble-click: type centimetres (+ is right). Right-click: 0.",
        _ => "Drag to move. Shift: faster, Ctrl: finer.\nDouble-click: type centimetres (+ is ahead). Right-click: 0.",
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

    /// <summary> What one row says of where the one who moves is: "3 cm ahead", "2 cm left", "0 cm", "level", "15 deg right", "straight". </summary>
    public static string Words(LineUpAxis axis, float value)
    {
        if (axis == LineUpAxis.Turn)
        {
            var turn = LineUpOffset.Wrap(value);
            var degrees = MathF.Round(MathF.Abs(turn) * 10f) / 10f;
            return degrees < 0.05f ? "straight" : degrees > 179.95f ? "turned round" : $"{Number(degrees)}\u00B0 {(turn > 0f ? "left" : "right")}";
        }

        var cm = MathF.Round(MathF.Abs(value) * 1000f) / 10f;
        if (cm < 0.05f)
            return axis == LineUpAxis.Up ? "level" : "0 cm";

        var way = axis switch
        {
            LineUpAxis.Forward => value > 0f ? "ahead" : "back",
            LineUpAxis.Right => value > 0f ? "right" : "left",
            _ => value > 0f ? "up" : "down",
        };
        return $"{Number(cm)} cm {way}";
    }

    /// <summary> Whole, or with its one decimal. </summary>
    private static string Number(float value) => value.ToString(value % 1f == 0f ? "0" : "0.0", CultureInfo.InvariantCulture);

    /// <summary> A row at nothing: its words are "0 cm", "level" or "straight". </summary>
    public static bool Still(LineUpAxis axis, float value) => axis == LineUpAxis.Turn ? MathF.Abs(LineUpOffset.Wrap(value)) < 0.05f : MathF.Abs(value) < 0.0005f;

    private static readonly System.Collections.Generic.Dictionary<(LineUpAxis, bool, bool, string), string> NudgeTips = new();

    /// <summary> The tooltip of a nudge button: what it does, with the step sizes. Made once for each partner: eight buttons ask every frame. </summary>
    public static string NudgeTip(LineUpAxis axis, int direction, string partner, bool me)
    {
        if (NudgeTips.TryGetValue((axis, direction > 0, me, partner), out var made))
            return made;

        var them = partner.Length > 0 ? partner : "them";
        var (who, whose, faces) = me ? ("you", partner.Length > 0 ? $"{partner}'s" : "their", partner.Length > 0 ? $"{partner} faces" : "they face") : (them, "your", "you face");
        return NudgeTips[(axis, direction > 0, me, partner)] = (axis, direction > 0) switch
        {
            (LineUpAxis.Forward, true) => $"Moves {who} 1 cm the way {faces}. Shift: 10 cm, Ctrl: 1 mm.",
            (LineUpAxis.Forward, false) => $"Moves {who} 1 cm back from the way {faces}. Shift: 10 cm, Ctrl: 1 mm.",
            (LineUpAxis.Right, true) => $"Moves {who} 1 cm to {whose} right. Shift: 10 cm, Ctrl: 1 mm.",
            (LineUpAxis.Right, false) => $"Moves {who} 1 cm to {whose} left. Shift: 10 cm, Ctrl: 1 mm.",
            (LineUpAxis.Up, true) => $"Moves {who} 1 cm up. Shift: 5 cm, Ctrl: 1 mm.",
            (LineUpAxis.Up, false) => $"Moves {who} 1 cm down. Shift: 5 cm, Ctrl: 1 mm.",
            (_, true) => $"Turns {who} 1\u00B0 to the left. Shift: 15\u00B0, Ctrl: 0.1\u00B0.",
            _ => $"Turns {who} 1\u00B0 to the right. Shift: 15\u00B0, Ctrl: 0.1\u00B0.",
        };
    }

    private string Them => Partner.Length > 0 ? Partner : "them";

    /// <summary> The half turn on the Turn row does something. </summary>
    public bool MayHalfTurn => May && !(InAnimation && (Stuck & AnimApart.HalfRound) != 0);

    /// <summary> What an arrow says that does nothing any more while an animation plays. </summary>
    public const string AsFar = "As far as it goes.";

    /// <summary> The tooltip of the half turn on the Turn row. </summary>
    public string HalfTurnTip() => !May ? ButtonTip() : !MayHalfTurn ? AsFar : $"Turns {(MoveMe ? "you" : Them)} half round.";

    /// <summary> The tooltip of Line up, beside Reset. </summary>
    public string LineUpTip(bool back = false)
    {
        if (InAnimation)
            return AnimLayer.Words;
        if (!May)
            return ButtonTip();
        var spot = MoveMe ? $"on {(Partner.Length > 0 ? $"{Partner}'s" : "their")} spot, facing the same way" : "on your spot, facing your way";
        if (Exact && (back || !AtReal))
            return $"{(MoveMe ? "You are" : Partner.Length > 0 ? $"{Partner} is" : "They are")} exactly {spot}. Click to go back to where {(!back ? MeElsewhere ? "they were" : "you both really are" : MoveMe ? "you were" : "they were")}.";
        return Exact ? $"{(MoveMe ? "You are" : Partner.Length > 0 ? $"{Partner} is" : "They are")} exactly {spot} already." : $"Puts {(MoveMe ? "you" : Them)} exactly {spot}.";
    }

    /// <summary> The tooltip of Reset. </summary>
    public string ResetTip() => !May ? ButtonTip() : InAnimation ? AtReal ? "You are both as the animation has you." : "Back to where the animation has you both." : MeElsewhere ? AtReal ? $"{(Partner.Length > 0 ? Partner : "They")} did not move." : $"Puts {Them} back." : AtReal ? "You are both where you really are." : "Back to where you both really are.";

    /// <summary> The words at the left of the last nudge row: which screens draw it, once that is known; nothing while it is not (the tooltips say it then). </summary>
    public string Reach() => !May && !On ? "Both need to be drawn" : Companion ? "Your pairs see it too" : Both ? "Both screens" : Alone ? "Only your screen" : string.Empty;

    /// <summary> The tooltip of the choice of who moves. </summary>
    public string MoverTip(bool me)
    {
        if (me && MeTaken.Length > 0)
            return $"Adjust is on with {MeTaken} too. Move yourself there.";

        var who = Partner.Length > 0 ? Partner : "them";
        var screens = Companion ? " Your pairs see it too." : Both ? " Their screen shows the same." : Alone ? " Only on your screen." : $" {MaybeWords}";
        return me
            ? $"The arrows move you. Your camera and name stay where you really are.{screens}"
            : $"The arrows move {who}.{screens}";
    }

    /// <summary> The tooltip of the button itself. </summary>
    public string ButtonTip()
    {
        var who = Partner.Length > 0 ? Partner : "them";
        if (!May)
            return WhyNot.Length > 0 ? WhyNot : "Both of you need to be drawn.";
        if (InAnimation)
        {
            var screens = Both ? "on both screens" : "only on your screen";
            return On ? $"On, {screens}. Click to hide the arrows: what you set stays." : $"Moves and turns {who}{(Chooses ? " or you" : string.Empty)} while the animation goes on, {screens}.{(Stays ? " It is kept for this animation." : string.Empty)}";
        }

        if (On)
            return Companion ? "On. Your pairs see it too. Click to let go." : Both ? "On, on both screens. Click to let go." : Alone ? "On, only on your screen. Click to let go." : $"On. Click to let go.\n{MaybeWords}";
        if (Companion)
            return $"Moves and turns {who} or you, from where you both are now. Your pairs see it too.";
        var also = Both ? "Their screen shows the same." : Alone ? "Only on your screen." : MaybeWords;
        return $"Moves and turns {who} or you, from where you both are now. Nobody really moves.\n{also}";
    }
}
