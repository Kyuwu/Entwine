using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Anims;

/// <summary> Which part of an animation for two the user has, whether it is they who are only drawn where the other one stands, and how the two are set apart in it from its first moment on. </summary>
internal readonly record struct AnimSpots(int Mine, bool IMove, LineUpOffset Apart);

/// <summary>
/// How two who play an animation are set apart by hand (Adjust), on top of how it has them. One offset for the two: where the second part is against the first, in the animation's own frame. So it says the
/// same after a swap, on either screen and whoever the user is. Only one of the two is moved by it: the one who came to the other's spot. With the deformer's gate held; makes nothing new in a frame.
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
    private LineUpOffset glideFrom, glideTo;

    /// <summary> The second part against the first, as set. </summary>
    public LineUpOffset Kept { get; private set; }

    /// <summary> The pair's screen has the two the same way. False for a companion, and for a pair whose Entwine knows nothing of this. </summary>
    public bool Shared { get; set; }

    /// <summary> What is set is there again the next time. Not on this computer for one that a pair chose: theirs keeps it, when it knows of this. </summary>
    public bool Stays { get; set; }

    /// <summary> The same as the user sees it: the other one against them. What the arrows show and change. </summary>
    public LineUpOffset View => mine == 0 ? Kept : Other(Kept, far);

    /// <summary> Where the one who is moved is to be against the one who is not, and how far on the way there they are shown. </summary>
    private LineUpOffset Goal => iMove == (mine == 1) ? Kept : Other(Kept, far);
    public LineUpOffset Shown { get; private set; }

    /// <summary> Whether it is this one who is moved: the user, or the other one. </summary>
    public bool Moves(bool user) => user == iMove;

    /// <summary> The user has the second part of one in which the two stand opposite each other. The first turns on a spot of their own there, and with that the second goes a long way round: how far the two may
    /// go is counted from where the second is, and not in what this user sees. </summary>
    public bool Opposite => mine == 1 && far != 0f;

    /// <summary> Another animation begins, or the same one goes on with the parts swapped or a body changed. It counts at once: whoever is laid is led over from how they were shown anyway. </summary>
    public void Begin(in AnimSpots spots, float far)
    {
        (mine, iMove, this.far, Kept) = (spots.Mine, spots.IMove, far, Within(spots.Apart));
        (Shown, glide) = (Goal, 1f);
    }

    /// <summary> One nudge of the other one, as the user sees it; not past where they may go. </summary>
    public bool Nudge(LineUpAxis axis, int direction, LineUpStep step)
    {
        var (view, goes) = (View, LineUpSteps.Of(axis, step));
        if (!Opposite)
        {
            var (least, most) = Range(axis, view);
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

    /// <summary> The other one straight to a spot, as the user sees it. </summary>
    public bool Place(in LineUpOffset view)
    {
        var held = Rounded(Opposite ? view : Within(view));
        if (!view.IsFinite || held == Rounded(View) || !Fits(held))
            return false;

        Set(mine == 0 ? held : Other(held, far));
        return true;
    }

    /// <summary> The two may be so: opposite each other a large turn of the first has the second further off than that, and then nobody goes anywhere. </summary>
    private bool Fits(in LineUpOffset view)
    {
        var next = mine == 0 ? view : Other(view, far);
        return next.Near(Within(next));
    }

    /// <summary> Which clicks do nothing any more where the numbers do not say so (<see cref="Opposite"/>): a bit for each way of each axis (<see cref="Bit"/>), and <see cref="HalfRound"/>. </summary>
    public int Stuck()
    {
        if (!Opposite)
            return 0;

        var (view, stuck) = (View, 0);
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
        if (Kept == LineUpOffset.Zero)
            return false;

        Set(LineUpOffset.Zero, softly: true);
        return true;
    }

    /// <summary> The pair's screen has the two this way now. </summary>
    public void Follow(in LineUpOffset theirs) => Set(Within(theirs));

    private void Set(in LineUpOffset next, bool softly = false)
    {
        var was = Goal;
        Kept = next;
        if (softly || LineUpState.Leaps(was, Goal))
            (glide, glideFrom, glideTo) = (0f, Shown, Goal);
    }

    /// <summary> Once a frame: a nudge is followed as Adjust follows one, and a big step as Reset there. </summary>
    public void Step(float dt)
    {
        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) : 0f;
        var part = 1f - MathF.Exp(-dt / LineUpState.NudgeEase);
        if (glide < 1f)
        {
            (glide, glideTo) = (MathF.Min(glide + dt / LineUpState.EaseTime, 1f), LineUpState.Toward(glideTo, Goal, part));
            Shown = LineUpState.Toward(glideFrom, glideTo, LineUpMath.Ease(glide));
        }
        else if (Shown != Goal)
        {
            Shown = LineUpState.Toward(Shown, Goal, part);
        }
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

/// <summary> How far the second part of an animation is set off from the first by hand (Adjust), in metres and degrees to the left: ahead of it, to its right and up. </summary>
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

    /// <summary> No further than Adjust goes, and nothing where that is no number. </summary>
    internal LineUpOffset Offset() => AnimApart.Within(new LineUpOffset(Ahead, Right, Up, Turn));

    internal static void Tidy(List<AnimSetApart>? kept)
    {
        if (kept == null)
            return;

        kept.RemoveAll(one => one == null || string.IsNullOrWhiteSpace(one.Id) || one.Offset() == LineUpOffset.Zero);
        if (kept.Count > MostKept)
            kept.RemoveRange(0, kept.Count - MostKept);
    }
}
