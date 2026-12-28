using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Anims;

/// <summary> Which part of an animation for two the user has, whether it is they who are only drawn where the other one stands, and how the two are set apart in it from its first moment on. The user may
/// set either of the two (<paramref name="Either"/>), and <paramref name="Host"/> is where the one whose spot it is was put against where the animation has them. </summary>
/// <param name="Out"> The moment at which it stands still while the one who gives is to be outside (<see cref="OutMoment"/>); null for one that never does. </param>
/// <param name="Held"> And there it begins, held until a place is picked. </param>
/// <param name="Gives"> Who of the two that is, by name. </param>
internal readonly record struct AnimSpots(int Mine, bool IMove, LineUpOffset Apart, bool Either = false, LineUpOffset Host = default, double? Out = null, bool Held = false, string? Gives = null);

/// <summary>
/// How two who play an animation are set apart by hand (Adjust), on top of how it has them. One offset for the two: where the second part is against the first, in the animation's own frame. So it says the
/// same after a swap, on either screen and whoever the user is. By it the one goes who came to the other's spot, the guest. The user may move the one whose spot it is as well, the host
/// (<see cref="Choose(LineUpWho)"/>), who has an offset of their own for that (<see cref="Host"/>), or both as one piece. With the deformer's gate held; makes nothing new in a frame.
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
    private LineUpOffset glideFrom, glideTo, hostFrom, hostTo;

    /// <summary> How far the two were moved as one, and how far each of them besides, from where the animation has them: what the arrows say. What a pair is told is only what comes of it, <see cref="Kept"/> and
    /// <see cref="Host"/>. </summary>
    private LineUpOffset pair, hostOwn, guestOwn;

    /// <summary> The two are on their way as one piece: and how the guest is shown against the host meanwhile. </summary>
    private bool whole;
    private LineUpOffset guestShown;

    /// <summary> The second part against the first, as set. </summary>
    public LineUpOffset Kept { get; private set; }

    /// <summary> The pair's screen has the two the same way. False for a companion, and for a pair whose Entwine knows nothing of this. </summary>
    public bool Shared { get; set; }

    /// <summary> What is set is there again the next time. Not on this computer for one that a pair chose: theirs keeps it, when it knows of this. </summary>
    public bool Stays { get; set; }

    /// <summary> The same as the user sees it: the other one against them. </summary>
    public LineUpOffset View => mine == 0 ? Kept : Other(Kept, far);

    /// <summary> The user may choose whom the arrows move; and who that is. </summary>
    public bool Chooses { get; private set; }
    public LineUpWho Who { get; private set; }

    /// <summary> Where the host is set off from where the animation has them: the user, with a companion and with a pair who came to them; or else the pair. </summary>
    public LineUpOffset Host { get; private set; }

    /// <summary> The arrows move the host alone, and the guest stays where they are. </summary>
    private bool MovesHost => Who != LineUpWho.Both && (Who == LineUpWho.Me) != iMove;

    /// <summary> The guest against the host. </summary>
    private LineUpOffset Guest => iMove == (mine == 1) ? Kept : Other(Kept, far);

    /// <summary> What the arrows show and change: how far whoever they move was moved from where the animation has them. The two as one are not in what each of them says. </summary>
    public LineUpOffset Rows => OffOf(Who);

    /// <inheritdoc cref="Rows"/>
    public LineUpOffset OffOf(LineUpWho who) => who == LineUpWho.Both ? pair : (who == LineUpWho.Me) == iMove ? guestOwn : hostOwn;

    /// <summary> The way the user faces against the frame that this one's numbers are in, in degrees to the left. </summary>
    public float FacesIn(LineUpWho who) => OffOf(LineUpWho.Me).Turn + (iMove && far != 0f ? 180f : 0f) + (who == LineUpWho.Both ? pair.Turn : 0f);

    /// <summary> Somebody is somewhere else than the animation has them. </summary>
    public bool Moved => Kept != LineUpOffset.Zero || Host != LineUpOffset.Zero;

    /// <summary> Where the one who came to the other's spot is to be against where the animation has them, and how far on the way there they are shown; and how far the host is on theirs. </summary>
    private LineUpOffset goal;
    public LineUpOffset Shown { get; private set; }
    private LineUpOffset hostShown;

    /// <summary> Whether it is this one who came to the other's spot: the user, or the other one. </summary>
    public bool Moves(bool user) => user == iMove;

    /// <summary> How far off somebody is shown right now from where the animation has them. </summary>
    public LineUpOffset ShownOf(bool user) => user == iMove ? Shown : hostShown;

    /// <summary> Another animation begins, or the same one goes on with the parts swapped or a body changed. It counts at once: whoever is laid is led over from how they were shown anyway. </summary>
    public void Begin(in AnimSpots spots, float far)
    {
        var goesOn = Moved && iMove == spots.IMove && Kept == spots.Apart && Host == spots.Host;
        (mine, iMove, this.far, Kept, Chooses) = (spots.Mine, spots.IMove, far, Within(spots.Apart), spots.Either);
        (Host, Who) = (Within(spots.Host), Chooses ? Who : LineUpWho.Them);
        goal = Goes();
        if (goesOn)
            (hostOwn, guestOwn) = (pair.Inverse().Then(Host), Seen(pair, goal, far));
        else
            Tell();
        (Shown, hostShown, glide, whole) = (goal, Host, 1f, false);
    }

    /// <summary> Who was moved, where nothing but the outcome is known: both as one where they are to each other as the animation has them, or else each by themselves. </summary>
    private void Tell() => (pair, hostOwn, guestOwn) = Kept == LineUpOffset.Zero ? (Host, LineUpOffset.Zero, LineUpOffset.Zero) : (LineUpOffset.Zero, Host, goal);

    /// <summary> Where the one who came to the other's spot goes by <see cref="Kept"/>: against the other one, wherever that one was put. </summary>
    private LineUpOffset Goes() => Along(Host, Guest, far);

    /// <summary> Whom the arrows move from now on. Nobody goes anywhere by it. False where there is nothing to choose, and for whom they move already. </summary>
    public bool Choose(LineUpWho who)
    {
        if (!Chooses || who == Who)
            return false;

        Who = who;
        return true;
    }

    /// <summary> One nudge of whom the arrows move; not past where they may go. </summary>
    public bool Nudge(LineUpAxis axis, int direction, LineUpStep step)
    {
        var (rows, goes) = (Rows, LineUpSteps.Of(axis, step));
        if (axis != LineUpAxis.Turn)
        {
            var (least, most) = RangeOf(axis);
            return Place(rows.With(axis, Math.Clamp(rows.Of(axis) + goes * Math.Sign(direction), least, most)));
        }

        // As much of the step as there is room for.
        for (var least = LineUpSteps.Of(axis, LineUpStep.Fine); goes >= least; goes *= 0.5f)
        {
            if (Place(rows.With(axis, rows.Turn + goes * Math.Sign(direction))))
                return true;
        }

        return false;
    }

    /// <summary> Whom the arrows move straight to a spot. The other one stays where they are, and with both the two stay as they are to each other. </summary>
    public bool Place(in LineUpOffset rows)
    {
        if (!rows.IsFinite)
            return false;

        // Whoever was a long way off already, as with the first of two opposite each other turned round, goes on from there.
        var held = Rounded(rows);
        if (!Fits(held))
            held = Rounded(Within(rows));
        return held != Rounded(Rows) && Fits(held) && Put(held, softly: false);
    }

    private bool Put(in LineUpOffset rows, bool softly)
    {
        var to = With(rows);
        if (Who == LineUpWho.Both)
            pair = rows;
        else if (MovesHost)
            hostOwn = rows;
        else
            guestOwn = rows;
        Set(to.Kept, to.Host, to.Goal, softly, asOne: Who == LineUpWho.Both);
        return true;
    }

    /// <summary> Where the host and the guest would be, and the second part against the first, with whom the arrows move there. Whoever does not go is where they are to the last digit, however long somebody drags. </summary>
    private (LineUpOffset Host, LineUpOffset Goal, LineUpOffset Kept) With(in LineUpOffset rows)
    {
        if (Who == LineUpWho.Both)
            return (rows.Then(hostOwn), Along(rows, guestOwn, far), Kept);

        var (host, to) = MovesHost ? (pair.Then(rows), goal) : (Host, Along(pair, rows, far));
        var guest = Seen(host, to, far);
        var kept = iMove == (mine == 1) ? guest : Other(guest, far);

        // As near as rounding goes is there.
        return (host.Near(LineUpOffset.Zero) ? LineUpOffset.Zero : host, to, kept.Near(LineUpOffset.Zero) ? LineUpOffset.Zero : kept);
    }

    /// <summary> The two may be so: no further apart than they may go, and the host no further from where the animation has them. A little more room than the arrows have by their own numbers: those are rounded,
    /// and an edge they say is one is to be reached. </summary>
    private bool Fits(in LineUpOffset rows)
    {
        var (host, _, kept) = With(rows);
        return kept.Near(Within(kept)) && Vector3.Distance(host.Local, Within(host).Local) < EdgeRoom;
    }

    private const float EdgeRoom = 0.002f;

    /// <summary> The least and the most one axis of the rows may say with the others as they are. </summary>
    public (float Least, float Most) RangeOf(LineUpAxis axis)
    {
        var rows = Rows;
        var (least, most) = (float.NegativeInfinity, float.PositiveInfinity);
        if (axis == LineUpAxis.Turn)
            return (least, most);

        // A metre more on this axis is a metre for the host or between the two, or for both of these, whichever way that is for them.
        var (from, there) = (With(rows.With(axis, 0f)), With(rows.With(axis, 1f)));
        Narrow(from.Host.Local, there.Host.Local, axis, ref least, ref most);
        Narrow(from.Kept.Local, there.Kept.Local, axis, ref least, ref most);

        // Where they are now is always as far as they may be, however it was rounded.
        var now = rows.Of(axis);
        return (MathF.Min(now, least), MathF.Max(now, most));
    }

    private static void Narrow(Vector3 from, Vector3 there, LineUpAxis axis, ref float least, ref float most)
    {
        var way = there - from;
        if (way.LengthSquared() < 0.5f)
            return;

        if (axis == LineUpAxis.Up)
        {
            var middle = -from.Y * MathF.Sign(way.Y);
            (least, most) = (MathF.Max(least, middle - MostUp), MathF.Min(most, middle + MostUp));
            return;
        }

        var along = from.X * way.X + from.Z * way.Z;
        var room = MathF.Sqrt(MathF.Max(along * along - (from.X * from.X + from.Z * from.Z) + Most * Most, 0f));
        (least, most) = (MathF.Max(least, -along - room), MathF.Min(most, room - along));
    }

    /// <summary> Which turns do nothing any more, which no number says: opposite each other the guest goes a long way round as the host turns. A bit for each way (<see cref="Bit"/>), and <see cref="HalfRound"/>. </summary>
    public int Stuck()
    {
        var (rows, stuck) = (Rows, 0);
        for (var way = -1; way <= 1; way += 2)
            stuck |= Fits(rows.With(LineUpAxis.Turn, rows.Turn + way * LineUpSteps.SmallTurn)) ? 0 : Bit(LineUpAxis.Turn, way);
        return Fits(rows.With(LineUpAxis.Turn, rows.Turn + 180f)) ? stuck : stuck | HalfRound;
    }

    public const int HalfRound = 1 << 8;

    public static int Bit(LineUpAxis axis, int way) => 1 << ((int)axis * 2 + (way > 0 ? 1 : 0));

    /// <summary> Whom the arrows move back to where the animation has them; with both that is everything. False when they are there. </summary>
    public bool Back()
    {
        if (Who == LineUpWho.Both || !Fits(LineUpOffset.Zero))
            return BackAll();
        return Rows != LineUpOffset.Zero && Put(LineUpOffset.Zero, softly: true);
    }

    /// <summary> As the animation has the two; false when they are already. </summary>
    public bool BackAll()
    {
        if (!Moved && pair == LineUpOffset.Zero)
            return false;

        (pair, hostOwn, guestOwn) = (LineUpOffset.Zero, LineUpOffset.Zero, LineUpOffset.Zero);
        Set(LineUpOffset.Zero, LineUpOffset.Zero, LineUpOffset.Zero, softly: true);
        return true;
    }

    /// <summary> The pair's screen has the two this way now. Who it was that moved is told by what stayed. </summary>
    public void Follow(in LineUpOffset theirs, in LineUpOffset theirHost)
    {
        var (kept, host) = (Within(theirs), Within(theirHost));
        var asOne = kept.Near(Kept) && !host.Near(Host);
        var guest = iMove == (mine == 1) ? kept : Other(kept, far);
        var to = Along(host, guest, far);
        if (asOne)
            pair = host.Then(hostOwn.Inverse());
        else if (kept == LineUpOffset.Zero)
            (pair, hostOwn, guestOwn) = (host, LineUpOffset.Zero, LineUpOffset.Zero);
        else
            (hostOwn, guestOwn) = (pair.Inverse().Then(host), Seen(pair, to, far));
        Set(kept, host, to, asOne: asOne);
    }

    /// <param name="asOne"> The two go as one piece, also on the way there. </param>
    private void Set(in LineUpOffset kept, in LineUpOffset host, in LineUpOffset to, bool softly = false, bool asOne = false)
    {
        var (was, hostWas) = (goal, Host);
        (Kept, Host, goal) = (kept, host, to);
        if (asOne && !whole)
            guestShown = Seen(hostShown, Shown, far);
        whole = asOne;
        if (softly || LineUpState.Leaps(was, goal) || LineUpState.Leaps(hostWas, Host))
            (glide, glideFrom, glideTo, hostFrom, hostTo) = (0f, Shown, goal, hostShown, Host);
    }

    /// <summary> Once a frame: a nudge is followed as Adjust follows one, and a big step as Reset there. </summary>
    public void Step(float dt)
    {
        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) : 0f;
        var part = 1f - MathF.Exp(-dt / LineUpState.NudgeEase);
        if (glide < 1f)
        {
            (glide, glideTo, hostTo) = (MathF.Min(glide + dt / LineUpState.EaseTime, 1f), LineUpState.Toward(glideTo, goal, part), LineUpState.Toward(hostTo, Host, part));
            var way = LineUpMath.Ease(glide);
            (Shown, hostShown) = (LineUpState.Toward(glideFrom, glideTo, way), LineUpState.Toward(hostFrom, hostTo, way));
        }
        else
        {
            if (Shown != goal && !whole)
                Shown = LineUpState.Toward(Shown, goal, part);
            if (hostShown != Host)
                hostShown = LineUpState.Toward(hostShown, Host, part);
        }

        if (!whole)
            return;

        guestShown = LineUpState.Toward(guestShown, Guest, part);
        Shown = Along(hostShown, guestShown, far);
        if (glide >= 1f && hostShown == Host && guestShown == Guest)
            (whole, Shown) = (false, goal);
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

    /// <summary> Where the guest is against where the animation has them, when they are so against the host (<paramref name="view"/>) and the host is set off by <paramref name="host"/>: the two go along as one
    /// piece. The host turns on the spot, and the guest on theirs, <paramref name="far"/> in front of it. </summary>
    internal static LineUpOffset Along(in LineUpOffset host, in LineUpOffset view, float far)
    {
        if (host == LineUpOffset.Zero)
            return view;

        var spot = new Vector3(0f, 0f, far);
        return LineUpOffset.FromLocal(host.Local + Vector3.Transform(spot + view.Local, host.Turning) - spot, host.Turn + view.Turn);
    }

    /// <summary> The other way round: the guest against the host, from where each of them is. </summary>
    internal static LineUpOffset Seen(in LineUpOffset host, in LineUpOffset there, float far)
    {
        if (host == LineUpOffset.Zero)
            return there;

        var spot = new Vector3(0f, 0f, far);
        return LineUpOffset.FromLocal(Vector3.Transform(there.Local + spot - host.Local, Quaternion.Conjugate(host.Turning)) - spot, there.Turn - host.Turn);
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
