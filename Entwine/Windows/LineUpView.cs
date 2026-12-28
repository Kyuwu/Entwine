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

    /// <summary> How far each axis goes, where the numbers alone do not say so (<see cref="AnimApart.RangeOf"/>, <see cref="LineUpState.BothRange"/>), and that this was said. </summary>
    public (float Least, float Most)[] Room { get; } = new (float, float)[4];
    public bool HasRoom { get; set; }

    /// <inheritdoc cref="AnimApart.Stuck"/>
    public int Stuck { get; set; }

    /// <summary> The way the user faces against the frame the numbers are in, in degrees to the left. </summary>
    public float Faces { get; set; }

    /// <summary> In an animation: how far the partner, both as one and the user were each moved, as the user sees it, by <see cref="LineUpWho"/>. Outside of one, with the two as one: where the partner is against the user, and
    /// no more than that. </summary>
    public LineUpOffset[] Each { get; } = new LineUpOffset[3];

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

    /// <summary> Both are where they really are, or as the animation has them, where the numbers of the one who moves do not say so; null where they do. </summary>
    public bool? Home { get; set; }

    /// <summary> Both are where they really are. </summary>
    public bool AtReal => Home ?? (!BothMoved && Offset.Near(Real));

    /// <summary> There is something for Reset to take back: in an animation of whom the arrows move, and else of either. </summary>
    public bool MayReset => May && (InAnimation && Who != LineUpWho.Both ? !Offset.Near(LineUpOffset.Zero) : !AtReal);

    /// <summary> Line up has something to do here at all: not in an animation, and not with the two as one. </summary>
    public bool LinesUp => !InAnimation && Who != LineUpWho.Both;

    /// <summary> The least and the most one axis may say with the others as they are. </summary>
    public (float Least, float Most) Range(LineUpAxis axis) => HasRoom ? Room[(int)axis] : InAnimation ? AnimApart.Range(axis, Offset) : LineUpMath.Range(axis, Offset, Real);

    /// <summary> A nudge this way does nothing any more. </summary>
    public bool AtEdge(LineUpAxis axis, int direction)
        => InAnimation && (Stuck & AnimApart.Bit(axis, direction)) != 0 || Range(axis) is var (least, most) && (direction > 0 ? Offset.Of(axis) >= most - 0.0005f : Offset.Of(axis) <= least + 0.0005f);

    // ---- as the rows show it ----

    /// <summary> Everything above is in a frame of its own. The rows go by the user's own eyes: which of its four ways is ahead for them is the one nearest to the way they face, so many quarters to the left of it.
    /// The numbers stay the same ones, with another name or the other way round. Outside of an animation the partner's are counted from where the user faces already. </summary>
    private int Quarters => InAnimation || Who != LineUpWho.Them ? QuartersOf(Faces) : 0;

    private static int QuartersOf(float faces) => (int)MathF.Round(LineUpOffset.Wrap(faces) / 90f) & 3;

    /// <summary> Which axis a row is about, and whether it goes the same way (1) or the other (-1). </summary>
    private static (LineUpAxis Axis, int Way) Behind(LineUpAxis row, int quarters) => (row, quarters) switch
    {
        (LineUpAxis.Forward, 1) => (LineUpAxis.Right, -1),
        (LineUpAxis.Forward, 2) => (LineUpAxis.Forward, -1),
        (LineUpAxis.Forward, 3) => (LineUpAxis.Right, 1),
        (LineUpAxis.Right, 1) => (LineUpAxis.Forward, 1),
        (LineUpAxis.Right, 2) => (LineUpAxis.Right, -1),
        (LineUpAxis.Right, 3) => (LineUpAxis.Forward, -1),
        _ => (row, 1),
    };

    private (LineUpAxis Axis, int Way) Behind(LineUpAxis row) => Behind(row, Quarters);

    /// <summary> An offset as somebody sees it who faces so many degrees to the left in its frame. </summary>
    internal static LineUpOffset ByEyes(in LineUpOffset offset, float faces)
    {
        var quarters = QuartersOf(faces);
        var ((ahead, one), (right, other)) = (Behind(LineUpAxis.Forward, quarters), Behind(LineUpAxis.Right, quarters));
        return new LineUpOffset(one * offset.Of(ahead), other * offset.Of(right), offset.Up, offset.Turn);
    }

    /// <summary> What a row says. </summary>
    public float RowValue(LineUpAxis row) => Behind(row) is var (axis, way) ? way * Offset.Of(axis) : 0f;

    /// <summary> Where the one who moves is once a row says this. </summary>
    public LineUpOffset WithRow(LineUpAxis row, float value) => Behind(row) is var (axis, way) ? Offset.With(axis, way * value) : Offset;

    /// <summary> The least and the most a row may say. </summary>
    public (float Least, float Most) RowRange(LineUpAxis row)
    {
        var (axis, way) = Behind(row);
        var (least, most) = Range(axis);
        return way > 0 ? (least, most) : (-most, -least);
    }

    /// <summary> A nudge of a row this way does nothing any more. </summary>
    public bool RowAtEdge(LineUpAxis row, int direction) => Behind(row) is var (axis, way) && AtEdge(axis, way * direction);

    public void NudgeRow(LineUpAxis row, int direction, LineUpStep step)
    {
        var (axis, way) = Behind(row);
        Nudge?.Invoke(axis, way * direction, step);
    }

    /// <summary> All four of them. </summary>
    public LineUpOffset AllRows => ByEyes(Offset, Quarters * 90f);

    /// <summary> Where somebody is, in a few words, for a line while the rows are hidden: "3 cm ahead, 14 degrees left", or "on your spot, facing your way". </summary>
    public static string Summary(LineUpOffset offset, bool me = false, bool both = false)
    {
        var parts = new System.Collections.Generic.List<string>(4);
        foreach (var axis in Rows)
        {
            var value = offset.Of(axis);
            if (!Still(axis, value))
                parts.Add(Words(axis, value));
        }

        return parts.Count > 0 ? string.Join(", ", parts) : both ? "not moved" : me ? "on their spot, facing their way" : "on your spot, facing your way";
    }

    private (LineUpOffset, LineUpOffset, LineUpOffset, LineUpWho, bool, string) toldFor;
    private string told = string.Empty;

    /// <summary> Who was moved and how far, in words for a line while the arrows are shut: "Juno 3 cm ahead; you 5 cm up". Made anew only when that changes. </summary>
    public string Story()
    {
        var now = InAnimation ? (Each[0], Each[1], Each[2], LineUpWho.Them, AtReal, Partner) : (AllRows, Who == LineUpWho.Both ? Each[0] : LineUpOffset.Zero, LineUpOffset.Zero, Who, AtReal, Partner);
        if (told.Length > 0 && now == toldFor)
            return told;

        toldFor = now;
        if (!InAnimation)
        {
            // Not moved as one, somebody may have been moved alone all the same.
            if (Who == LineUpWho.Both)
                return told = AtReal ? "where you both are" : AllRows.Near(LineUpOffset.Zero) ? $"{(Partner.Length > 0 ? Partner : "they")} {Summary(Each[0])}" : $"both {Summary(AllRows, both: true)}";
            return told = $"{(MoveMe ? "you" : Partner.Length > 0 ? Partner : "they")} {Summary(AllRows, MoveMe)}";
        }

        var parts = new System.Collections.Generic.List<string>(3);
        for (var who = LineUpWho.Them; who <= LineUpWho.Me; who++)
        {
            if (!Each[(int)who].Near(LineUpOffset.Zero))
                parts.Add($"{(who == LineUpWho.Me ? "you" : who == LineUpWho.Both ? "both" : Partner.Length > 0 ? Partner : "they")} {Summary(Each[(int)who])}");
        }

        return told = parts.Count == 0 ? "as the animation has you" : string.Join("; ", parts);
    }

    /// <summary> Why it last ended by itself, in a few words; empty for none. </summary>
    public string Ended { get; set; } = string.Empty;

    public Action? Toggle { get; set; }

    /// <summary> One nudge: which way, + or -, and how big a step. </summary>
    public Action<LineUpAxis, int, LineUpStep>? Nudge { get; set; }

    /// <summary> The one who moves exactly on the other's spot. </summary>
    public Action? LineUp { get; set; }

    /// <summary> Back to where both really are. </summary>
    public Action? Reset { get; set; }

    /// <summary> Whom the arrows move, on both screens. </summary>
    public LineUpWho Who { get; set; }

    /// <summary> The user's own character is the one who moves. </summary>
    public bool MoveMe => Who == LineUpWho.Me;

    /// <summary> With a companion: Adjust is on with this person as well, by first name, who has a say in where the user is. The arrows do not move the user here meanwhile. Empty for nobody. </summary>
    public string MeTaken { get; set; } = string.Empty;

    /// <summary> With a companion: Adjust with somebody else has the user somewhere else, so this one is only about the companion. </summary>
    public bool MeElsewhere { get; set; }

    /// <summary> Picks who moves. </summary>
    public Action<LineUpWho>? Mover { get; set; }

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

    private static readonly System.Collections.Generic.Dictionary<(LineUpAxis, bool, LineUpWho, string), string> NudgeTips = new();

    /// <summary> The tooltip of a nudge button: what it does, with the step sizes. Made once for each partner: eight buttons ask every frame. </summary>
    public static string NudgeTip(LineUpAxis axis, int direction, string partner, LineUpWho moves)
    {
        if (NudgeTips.TryGetValue((axis, direction > 0, moves, partner), out var made))
            return made;

        var who = moves switch { LineUpWho.Me => "you", LineUpWho.Both => "you both", _ => partner.Length > 0 ? partner : "them" };
        return NudgeTips[(axis, direction > 0, moves, partner)] = (axis, direction > 0) switch
        {
            (LineUpAxis.Forward, true) => $"Moves {who} 1 cm the way you face. Shift: 10 cm, Ctrl: 1 mm.",
            (LineUpAxis.Forward, false) => $"Moves {who} 1 cm back from the way you face. Shift: 10 cm, Ctrl: 1 mm.",
            (LineUpAxis.Right, true) => $"Moves {who} 1 cm to your right. Shift: 10 cm, Ctrl: 1 mm.",
            (LineUpAxis.Right, false) => $"Moves {who} 1 cm to your left. Shift: 10 cm, Ctrl: 1 mm.",
            (LineUpAxis.Up, true) => $"Moves {who} 1 cm up. Shift: 5 cm, Ctrl: 1 mm.",
            (LineUpAxis.Up, false) => $"Moves {who} 1 cm down. Shift: 5 cm, Ctrl: 1 mm.",
            (_, true) => $"Turns {who} 1\u00B0 to the left. Shift: 15\u00B0, Ctrl: 0.1\u00B0.",
            _ => $"Turns {who} 1\u00B0 to the right. Shift: 15\u00B0, Ctrl: 0.1\u00B0.",
        };
    }

    private string Them => Partner.Length > 0 ? Partner : "them";

    /// <summary> Whom the arrows move, in words. </summary>
    private string Whom => Who switch { LineUpWho.Me => "you", LineUpWho.Both => "you both", _ => Them };

    /// <summary> The half turn on the Turn row does something. </summary>
    public bool MayHalfTurn => May && !(InAnimation && (Stuck & AnimApart.HalfRound) != 0);

    /// <summary> What an arrow says that does nothing any more while an animation plays. </summary>
    public const string AsFar = "As far as it goes.";

    /// <summary> The tooltip of the half turn on the Turn row. </summary>
    public string HalfTurnTip() => !May ? ButtonTip() : !MayHalfTurn ? AsFar : $"Turns {Whom} half round.";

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
    public string ResetTip() => !May ? ButtonTip() : InAnimation ? AtReal ? "You are both as the animation has you." : $"Back to where the animation has {Whom}." : MeElsewhere ? AtReal ? $"{(Partner.Length > 0 ? Partner : "They")} did not move." : $"Puts {Them} back." : AtReal ? "You are both where you really are." : "Back to where you both really are.";

    /// <summary> The words at the left of the last nudge row: which screens draw it, once that is known; nothing while it is not (the tooltips say it then). </summary>
    public string Reach() => !May && !On ? "Both need to be drawn" : Companion ? "Your pairs see it too" : Both ? "Both screens" : Alone ? "Only your screen" : string.Empty;

    /// <summary> The user cannot be moved here, as Adjust with a person has them; nor can the two as one. </summary>
    public bool MayMove(LineUpWho who) => May && Mover != null && (who == LineUpWho.Them || MeTaken.Length == 0);

    /// <summary> The tooltip of the choice of who moves. </summary>
    public string MoverTip(LineUpWho who)
    {
        if (who != LineUpWho.Them && MeTaken.Length > 0)
            return $"Adjust is on with {MeTaken} too. Move yourself there.";

        var screens = Companion ? " Your pairs see it too." : Both ? " Their screen shows the same." : Alone ? " Only on your screen." : $" {MaybeWords}";
        return who switch
        {
            LineUpWho.Me => $"The arrows move you. Your camera and name stay where you really are.{screens}",
            LineUpWho.Both => $"The arrows move you both as one.{screens}",
            _ => $"The arrows move {Them}.{screens}",
        };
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
            return On ? $"On, {screens}. Click to hide the arrows: what you set stays." : $"Moves and turns {who}, you or both while the animation goes on, {screens}.{(Stays ? " It is kept for this animation." : string.Empty)}";
        }

        if (On)
            return Companion ? "On. Your pairs see it too. Click to let go." : Both ? "On, on both screens. Click to let go." : Alone ? "On, only on your screen. Click to let go." : $"On. Click to let go.\n{MaybeWords}";
        if (Companion)
            return $"Moves and turns {who}, you or both, from where you both are now. Your pairs see it too.";
        var also = Both ? "Their screen shows the same." : Alone ? "Only on your screen." : MaybeWords;
        return $"Moves and turns {who}, you or both, from where you both are now. Nobody really moves.\n{also}";
    }
}
