using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Anims;

/// <summary> Which part of an animation for two the user has, whether it is they who are only drawn where the other one stands, and how the two are set apart in it from its first moment on. With a companion
/// (<paramref name="Either"/>) the user may set either of the two, and <paramref name="Own"/> is where they are themselves against where the animation has them. </summary>
/// <param name="Out"> The moment at which it stands still while the one who gives is to be outside (<see cref="OutMoment"/>); null for one that never does. </param>
/// <param name="Held"> And there it begins, held until a place is picked. </param>
/// <param name="Gives"> Who of the two that is, by name. </param>
internal readonly record struct AnimSpots(int Mine, bool IMove, LineUpOffset Apart, bool Either = false, LineUpOffset Own = default, double? Out = null, bool Held = false, string? Gives = null);

/// <summary>
/// How two who play an animation are set apart by hand (Adjust), on top of how it has them. One offset for the two: where the second part is against the first, in the animation's own frame. So it says the
/// same after a swap, on either screen and whoever the user is. Only one of the two is moved by it: the one who came to the other's spot. With a companion the user may move their own body as well
/// (<see cref="Choose"/>), which has an offset of its own then (<see cref="Own"/>). With the deformer's gate held; makes nothing new in a frame.
/// </summary>
internal sealed class AnimApart
{
    /// <summary> The furthest the two go apart, whichever way across the ground, and up or down, in metres. </summary>
    public const float Most = 1f, MostUp = 0.5f;

    private int mine;
    private bool iMove;

    /// <summary> How far in front of each other the two stand in one that is made for spots of their own, in metres; 0 for on one spot. </summary>
    private float far;

    /// <summary> A big step: how much of the way is over (0 to 1), from where, and to where, which follows a nudge meanwhile. </summary>
    private float glide = 1f;
    private LineUpOffset glideFrom, glideTo, ownFrom, ownTo;

    /// <summary> The second part against the first, as set. </summary>
    public LineUpOffset Kept { get; private set; }

    /// <summary> The pair's screen has the two the same way. False for a companion, and for a pair whose Entwine knows nothing of this. </summary>
    public bool Shared { get; set; }

    /// <summary> What is set is there again the next time. Not on this computer for one that a pair chose: theirs keeps it, when it knows of this. </summary>
    public bool Stays { get; set; }

    /// <summary> The same as the user sees it: the other one against them. </summary>
    public LineUpOffset View => mine == 0 ? Kept : Other(Kept, far);

    /// <summary> The user may choose which of the two the arrows move: with a companion, as nobody else has a screen of their own on which to be moved. And whether they move the user. </summary>
    public bool Chooses { get; private set; }
    public bool MoveMe { get; private set; }

    /// <summary> Where the user's own body is set off from where the animation has it, by the arrows moving them. Nothing but with a companion. </summary>
    public LineUpOffset Own { get; private set; }

    /// <summary> What the arrows show and change: the one they move against the other, as both are drawn. </summary>
    public LineUpOffset Rows => MoveMe == (mine == 1) ? Kept : Other(Kept, far);

    /// <summary> Where the one who came to the other's spot is to be against where the animation has them, and how far on the way there they are shown; and how far the user's own body is on its way. </summary>
    private LineUpOffset goal;
    public LineUpOffset Shown { get; private set; }
    private LineUpOffset ownShown;

    /// <summary> Whether it is this one who came to the other's spot: the user, or the other one. </summary>
    public bool Moves(bool user) => user == iMove;

    /// <summary> How far off somebody is shown right now from where the animation has them. </summary>
    public LineUpOffset ShownOf(bool user) => user == iMove ? Shown : user ? ownShown : default;

    /// <summary> The arrows move the first part of one in which the two stand opposite each other. The first turns on a spot of their own there, and with that the second goes a long way round: how far the two may
    /// go is counted from where the second is, and not in what this user sees. </summary>
    public bool Opposite => MoveMe != (mine == 1) && far != 0f;

    /// <summary> Another animation begins, or the same one goes on with the parts swapped or a body changed. It counts at once: whoever is laid is led over from how they were shown anyway. </summary>
    public void Begin(in AnimSpots spots, float far)
    {
        (mine, iMove, this.far, Kept, Chooses) = (spots.Mine, spots.IMove, far, Within(spots.Apart), spots.Either && !spots.IMove);
        (Own, MoveMe) = (Chooses ? Within(spots.Own) : LineUpOffset.Zero, MoveMe && Chooses);
        goal = Goes();
        (Shown, ownShown, glide) = (goal, Own, 1f);
    }

    /// <summary> Where the one who came to the other's spot goes by <see cref="Kept"/>: against the other one, wherever that one was put. </summary>
    private LineUpOffset Goes() => iMove ? mine == 1 ? Kept : Other(Kept, far) : Along(Own, View, far);

    /// <summary> Which of the two the arrows move from now on: the user, or the other one. Nobody goes anywhere by it. False where there is nothing to choose, and for the one they move already. </summary>
    public bool Choose(bool me)
    {
        if (!Chooses || me == MoveMe)
            return false;

        MoveMe = me;
        return true;
    }

    /// <summary> One nudge of the one the arrows move, as the other one sees it; not past where they may go. </summary>
    public bool Nudge(LineUpAxis axis, int direction, LineUpStep step)
    {
        var (view, goes) = (Rows, LineUpSteps.Of(axis, step));
        if (!Opposite)
        {
            var (least, most) = RangeOf(axis);
            return Place(view.With(axis, Math.Clamp(view.Of(axis) + goes * Math.Sign(direction), least, most)));
        }

        // As much of the step as there is room for.
        for (var least = LineUpSteps.Of(axis, LineUpStep.Fine); goes >= least; goes *= 0.5f)
        {
            if (Place(view.With(axis, view.Of(axis) + goes * Math.Sign(direction))))
                return true;
        }

        return false;
    }

    /// <summary> The one the arrows move straight to a spot, as the other one sees it. The other one stays where they are. </summary>
    public bool Place(in LineUpOffset rows)
    {
        var held = Rounded(Opposite ? rows : Within(rows));
        if (!rows.IsFinite || held == Rounded(Rows) || !Fits(held))
            return false;

        var own = Own;
        if (MoveMe)
        {
            // As near to where the animation has them as rounding goes is there.
            own = OwnBy(held);
            if (own.Near(LineUpOffset.Zero))
                own = LineUpOffset.Zero;
        }

        Set(MoveMe == (mine == 1) ? held : Other(held, far), own);
        return true;
    }

    /// <summary> Where the user is against where the animation has them once they are so against the other one, who stays. </summary>
    private LineUpOffset OwnBy(in LineUpOffset rows) => Against(goal, Other(rows, far), far);

    /// <summary> The two may be so: opposite each other a large turn of the first has the second further off than that, and then nobody goes anywhere. Nor does the user go further than that from where the
    /// animation has them. </summary>
    private bool Fits(in LineUpOffset rows)
    {
        var next = MoveMe == (mine == 1) ? rows : Other(rows, far);
        if (!next.Near(Within(next)))
            return false;

        // A little more room than the arrows have by their own numbers: those are rounded, and an edge they say is one is to be reached.
        var own = MoveMe ? OwnBy(rows) : LineUpOffset.Zero;
        return Vector3.Distance(own.Local, Within(own).Local) < EdgeRoom;
    }

    private const float EdgeRoom = 0.002f;

    /// <summary> The least and the most one axis of the rows may say with the others as they are: as far as the two may go apart, and for the user no further from where the animation has them either. </summary>
    public (float Least, float Most) RangeOf(LineUpAxis axis)
    {
        var rows = Rows;
        var (least, most) = Opposite ? (float.NegativeInfinity, float.PositiveInfinity) : Range(axis, rows);
        if (!MoveMe || axis == LineUpAxis.Turn)
            return (least, most);

        // A metre more on this axis is a metre for them as well, whichever way that is as the animation has it. Where they are now is always as far as they may be, however it was rounded.
        var now = rows.Of(axis);
        var from = OwnBy(rows.With(axis, 0f)).Local;
        var way = OwnBy(rows.With(axis, 1f)).Local - from;
        if (axis == LineUpAxis.Up)
            return (MathF.Min(now, MathF.Max(least, -MostUp - from.Y)), MathF.Max(now, MathF.Min(most, MostUp - from.Y)));

        var along = from.X * way.X + from.Z * way.Z;
        var room = MathF.Sqrt(MathF.Max(along * along - (from.X * from.X + from.Z * from.Z) + Most * Most, 0f));
        return (MathF.Min(now, MathF.Max(least, -along - room)), MathF.Max(now, MathF.Min(most, room - along)));
    }

    /// <summary> Which clicks do nothing any more where the numbers do not say so (<see cref="Opposite"/>): a bit for each way of each axis (<see cref="Bit"/>), and <see cref="HalfRound"/>. </summary>
    public int Stuck()
    {
        if (!Opposite)
            return 0;

        var (view, stuck) = (Rows, 0);
        for (var axis = LineUpAxis.Forward; axis <= LineUpAxis.Turn; axis++)
        {
            for (var way = -1; way <= 1; way += 2)
                stuck |= Fits(view.With(axis, view.Of(axis) + way * LineUpSteps.Of(axis, LineUpStep.Small))) ? 0 : Bit(axis, way);
        }

        return Fits(view.With(LineUpAxis.Turn, view.Turn + 180f)) ? stuck : stuck | HalfRound;
    }

    public const int HalfRound = 1 << 8;

    public static int Bit(LineUpAxis axis, int way) => 1 << ((int)axis * 2 + (way > 0 ? 1 : 0));

    /// <summary> As the animation has the two; false when they are already. </summary>
    public bool Back()
    {
        if (Kept == LineUpOffset.Zero && Own == LineUpOffset.Zero)
            return false;

        Set(LineUpOffset.Zero, LineUpOffset.Zero, softly: true);
        return true;
    }

    /// <summary> The pair's screen has the two this way now. </summary>
    public void Follow(in LineUpOffset theirs) => Set(Within(theirs), Own);

    private void Set(in LineUpOffset next, in LineUpOffset own, bool softly = false)
    {
        // Moved themselves, the user goes and the other one stays: to the last digit, however long the user drags.
        var (was, ownWas, stays) = (goal, Own, MoveMe && !softly);
        (Kept, Own) = (next, own);
        if (!stays)
            goal = Goes();
        if (softly || LineUpState.Leaps(was, goal) || LineUpState.Leaps(ownWas, Own))
            (glide, glideFrom, glideTo, ownFrom, ownTo) = (0f, Shown, goal, ownShown, Own);
    }

    /// <summary> Once a frame: a nudge is followed as Adjust follows one, and a big step as Reset there. </summary>
    public void Step(float dt)
    {
        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) : 0f;
        var part = 1f - MathF.Exp(-dt / LineUpState.NudgeEase);
        if (glide < 1f)
        {
            (glide, glideTo, ownTo) = (MathF.Min(glide + dt / LineUpState.EaseTime, 1f), LineUpState.Toward(glideTo, goal, part), LineUpState.Toward(ownTo, Own, part));
            var way = LineUpMath.Ease(glide);
            (Shown, ownShown) = (LineUpState.Toward(glideFrom, glideTo, way), LineUpState.Toward(ownFrom, ownTo, way));
            return;
        }

        if (Shown != goal)
            Shown = LineUpState.Toward(Shown, goal, part);
        if (ownShown != Own)
            ownShown = LineUpState.Toward(ownShown, Own, part);
    }

    // ---- the numbers ----

    /// <summary> The same arrangement seen from the other one of the two. Opposite each other each turns on a spot of their own, <paramref name="far"/> in front of the other. </summary>
    internal static LineUpOffset Other(in LineUpOffset offset, float far)
    {
        if (far == 0f || offset == LineUpOffset.Zero)
            return offset.Inverse();

        var (local, back) = (offset.Local, Quaternion.Conjugate(offset.Turning));
        return LineUpOffset.FromLocal(Vector3.Transform(new Vector3(local.X, -local.Y, far + local.Z), back) - new Vector3(0f, 0f, far), -offset.Turn);
    }

    /// <summary> Where the other one is against where the animation has them, when they are so against the user (<paramref name="view"/>) and the user is set off by <paramref name="own"/>: the two go along as one
    /// piece. The user turns on the spot, and the other one on theirs, <paramref name="far"/> in front of it. </summary>
    internal static LineUpOffset Along(in LineUpOffset own, in LineUpOffset view, float far)
    {
        if (own == LineUpOffset.Zero)
            return view;

        var spot = new Vector3(0f, 0f, far);
        return LineUpOffset.FromLocal(own.Local + Vector3.Transform(spot + view.Local, own.Turning) - spot, own.Turn + view.Turn);
    }

    /// <summary> The other way round: how far the user is set off when the other one is there and the two are so against each other. </summary>
    internal static LineUpOffset Against(in LineUpOffset there, in LineUpOffset view, float far)
    {
        var (spot, turn) = (new Vector3(0f, 0f, far), LineUpOffset.Wrap(there.Turn - view.Turn));
        return LineUpOffset.FromLocal(there.Local + spot - Vector3.Transform(spot + view.Local, new LineUpOffset(0f, 0f, 0f, turn).Turning), turn);
    }

    /// <summary> No further than the two may go apart, and nothing for what is no number. </summary>
    public static LineUpOffset Within(in LineUpOffset offset)
    {
        if (!offset.IsFinite)
            return LineUpOffset.Zero;

        var across = MathF.Sqrt(offset.Forward * offset.Forward + offset.Right * offset.Right);
        var share = across > Most ? Most / across : 1f;
        return new LineUpOffset(offset.Forward * share, offset.Right * share, Math.Clamp(offset.Up, -MostUp, MostUp), LineUpOffset.Wrap(offset.Turn));
    }

    /// <summary> On the smallest steps there are for it: millimetres and tenths of a degree, as a pair is told it. </summary>
    public static LineUpOffset Rounded(in LineUpOffset offset) => (offset with { Turn = MathF.Round(offset.Turn * 10f) / 10f }).Quantized();

    /// <summary> The least and the most one axis may say with the others as they are. </summary>
    public static (float Least, float Most) Range(LineUpAxis axis, in LineUpOffset at)
    {
        if (axis == LineUpAxis.Turn)
            return (float.NegativeInfinity, float.PositiveInfinity);

        var beside = axis switch { LineUpAxis.Forward => at.Right, LineUpAxis.Right => at.Forward, _ => 0f };
        var room = axis == LineUpAxis.Up ? MostUp : MathF.Sqrt(MathF.Max(Most * Most - beside * beside, 0f));
        return (-room, room);
    }
}

/// <summary> How far the second part of an animation is set off from the first by hand (Adjust), in metres and degrees to the left: ahead of it, to its right and up. And how far the user's own body is set off
/// from where the animation has it, for when it is played with a companion. </summary>
public sealed class AnimSetApart
{
    /// <summary> So many are kept at the most: the one that was set the longest ago goes first. </summary>
    internal const int MostKept = 300;

    /// <summary> Which animation, by its id. </summary>
    public string Id { get; set; } = string.Empty;
    public float Ahead { get; set; }
    public float Right { get; set; }
    public float Up { get; set; }
    public float Turn { get; set; }

    public float MeAhead { get; set; }
    public float MeRight { get; set; }
    public float MeUp { get; set; }
    public float MeTurn { get; set; }

    /// <summary> No further than Adjust goes, and nothing where that is no number. </summary>
    internal LineUpOffset Offset() => AnimApart.Within(new LineUpOffset(Ahead, Right, Up, Turn));

    /// <inheritdoc cref="Offset"/>
    internal LineUpOffset Me() => AnimApart.Within(new LineUpOffset(MeAhead, MeRight, MeUp, MeTurn));

    internal static void Tidy(List<AnimSetApart>? kept)
    {
        if (kept == null)
            return;

        kept.RemoveAll(one => one == null || string.IsNullOrWhiteSpace(one.Id) || one.Offset() == LineUpOffset.Zero && one.Me() == LineUpOffset.Zero);
        if (kept.Count > MostKept)
            kept.RemoveRange(0, kept.Count - MostKept);
    }
}
