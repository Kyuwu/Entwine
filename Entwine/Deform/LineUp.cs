using System;
using System.Buffers.Binary;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> One of the four ways the partner can be nudged. </summary>
internal enum LineUpAxis : byte
{
    /// <summary> Ahead of the user (+) or behind (-). </summary>
    Forward,

    /// <summary> To the user's right (+) or left (-). </summary>
    Right,

    /// <summary> Up (+) or down (-). </summary>
    Up,

    /// <summary> Turned to the left (+) or to the right (-), seen from above. </summary>
    Turn,
}

/// <summary> Whom the arrows of Adjust move: the partner, the two of them as one, or the user. </summary>
internal enum LineUpWho : byte
{
    Them,
    Both,
    Me,
}

/// <summary> How far one nudge goes: a click with Ctrl held, a click, or a click with Shift held. </summary>
internal enum LineUpStep : byte
{
    Fine,
    Small,
    Big,
}

/// <summary> Where the partner is drawn against the user, in the user's own frame: so many metres ahead, to the right and up, and turned so many degrees to the left. </summary>
internal readonly record struct LineUpOffset(float Forward, float Right, float Up, float Turn)
{
    /// <summary> The most the record can say of one way, in metres: whole millimetres in two bytes. How far somebody may really be moved is <see cref="LineUpMath.MostAway"/>. </summary>
    public const float MaxReach = 30f;

    /// <summary> The steps the record keeps: millimetres, and hundredths of a degree. </summary>
    public const float PerMetre = 1000f, PerDegree = 100f;

    public static readonly LineUpOffset Zero = default;

    private const float Radians = MathF.PI / 180f;

    public bool IsFinite => float.IsFinite(Forward) && float.IsFinite(Right) && float.IsFinite(Up) && float.IsFinite(Turn);

    /// <summary> In the user's model frame: +Z ahead, +X to the character's left (so -X right), +Y up. </summary>
    public Vector3 Local => new(-Right, Up, Forward);

    /// <summary> The turn as a rotation about the up axis, the way the game turns a character. </summary>
    public Quaternion Turning => Quaternion.CreateFromAxisAngle(Vector3.UnitY, Turn * Radians);

    public static LineUpOffset FromLocal(Vector3 local, float turnDegrees) => new(local.Z, -local.X, local.Y, Wrap(turnDegrees));

    /// <summary> Within the limits, with the turn between -180 (not included) and 180 degrees. </summary>
    public LineUpOffset Clamped() => new(
        float.IsFinite(Forward) ? Math.Clamp(Forward, -MaxReach, MaxReach) : 0f,
        float.IsFinite(Right) ? Math.Clamp(Right, -MaxReach, MaxReach) : 0f,
        float.IsFinite(Up) ? Math.Clamp(Up, -MaxReach, MaxReach) : 0f,
        float.IsFinite(Turn) ? Wrap(Turn) : 0f);

    /// <summary> On the steps the record keeps, so both screens hold the very same numbers. </summary>
    public LineUpOffset Quantized() => new(Step(Forward, PerMetre), Step(Right, PerMetre), Step(Up, PerMetre), Wrap(Step(Turn, PerDegree)));

    private static float Step(float value, float per) => MathF.Round(value * per) / per;

    /// <summary> The same arrangement as the partner sees it: where the user is drawn against the partner, in the partner's frame. </summary>
    public LineUpOffset Inverse()
    {
        var back = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -Turn * Radians);
        return FromLocal(-Vector3.Transform(Local, back), -Turn);
    }

    /// <summary> Another offset counted from where this one ends, as one offset from where this one begins. </summary>
    public LineUpOffset Then(in LineUpOffset next) => FromLocal(Local + Vector3.Transform(next.Local, Turning), Turn + next.Turn);

    /// <summary> One nudge: a step of this size, one way or the other. </summary>
    public LineUpOffset Nudged(LineUpAxis axis, int direction, LineUpStep step)
        => With(axis, Of(axis) + LineUpSteps.Of(axis, step) * Math.Sign(direction)).Clamped().Quantized();

    /// <summary> The same place and turn, but for what rounding to the record's steps in either one's frame makes of it. </summary>
    public bool Near(in LineUpOffset other)
        => MathF.Abs(Forward - other.Forward) < 0.0008f && MathF.Abs(Right - other.Right) < 0.0008f && MathF.Abs(Up - other.Up) < 0.0008f
           && MathF.Abs(Wrap(Turn - other.Turn)) < 0.06f;

    /// <summary> Degrees between -180 (not included) and 180. </summary>
    public static float Wrap(float degrees)
    {
        if (!float.IsFinite(degrees))
            return 0f;

        var d = degrees % 360f;
        if (d <= -180f)
            d += 360f;
        else if (d > 180f)
            d -= 360f;
        return d;
    }

    /// <summary> In numbers, for the log and the checks. </summary>
    public override string ToString()
        => FormattableString.Invariant($"ahead {Forward:0.###} m, right {Right:0.###} m, up {Up:0.###} m, turned {Turn:0.##} deg left");

    /// <summary> The same with one axis set to a value. </summary>
    public LineUpOffset With(LineUpAxis axis, float value) => axis switch
    {
        LineUpAxis.Forward => this with { Forward = value },
        LineUpAxis.Right => this with { Right = value },
        LineUpAxis.Up => this with { Up = value },
        _ => this with { Turn = Wrap(value) },
    };

    /// <summary> The value of one axis. </summary>
    public float Of(LineUpAxis axis) => axis switch
    {
        LineUpAxis.Forward => Forward,
        LineUpAxis.Right => Right,
        LineUpAxis.Up => Up,
        _ => Turn,
    };
}

/// <summary> How far one nudge goes. </summary>
internal static class LineUpSteps
{
    /// <summary> A click: one centimetre, or one degree. </summary>
    public const float Small = 0.01f, SmallTurn = 1f;

    /// <summary> A click with Shift held: ten centimetres (five up or down), or fifteen degrees. </summary>
    public const float Big = 0.10f, BigUp = 0.05f, BigTurn = 15f;

    /// <summary> A click with Ctrl held: a millimetre, or a tenth of a degree. </summary>
    public const float Fine = 0.001f, FineTurn = 0.1f;

    public static float Of(LineUpAxis axis, LineUpStep step) => step switch
    {
        LineUpStep.Fine => axis == LineUpAxis.Turn ? FineTurn : Fine,
        LineUpStep.Big => axis switch { LineUpAxis.Turn => BigTurn, LineUpAxis.Up => BigUp, _ => Big },
        _ => axis == LineUpAxis.Turn ? SmallTurn : Small,
    };
}

/// <summary> Where a body stands for the line-up: its drawn root across the ground. </summary>
internal readonly record struct LineUpAnchor(Vector3 Spot, float Yaw);

/// <summary> The maths of the line-up, in world space. </summary>
internal static class LineUpMath
{
    /// <summary> The anchor of a body from its drawn root and the height of its place in the game. </summary>
    public static LineUpAnchor AnchorOf(Vector3 rootPosition, Quaternion rootRotation, float groundHeight)
        => new(new Vector3(rootPosition.X, groundHeight, rootPosition.Z), Yaw(rootRotation));

    /// <summary> The way a rotation faces, as an angle about the up axis: 0 faces +Z, a quarter turn faces +X, as the game counts a character's facing. </summary>
    public static float Yaw(Quaternion rotation)
    {
        var ahead = Vector3.Transform(Vector3.UnitZ, rotation);
        if (ahead.X * ahead.X + ahead.Z * ahead.Z > 1e-6f)
            return MathF.Atan2(ahead.X, ahead.Z);

        var left = Vector3.Transform(Vector3.UnitX, rotation);
        return MathF.Atan2(left.X, left.Z) - MathF.PI * 0.5f;
    }

    public static Quaternion YawTurn(float radians) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, radians);

    /// <summary> How far from where the game has them somebody may be moved, in metres: a little less than they can be drawn (PoseEditor.MaxDrawnAway), as the two screens never have them at quite the same place. </summary>
    public const float MostAway = 5.5f;

    /// <summary> Where the partner stands against the user right now: the offset that draws the partner right where it is. </summary>
    public static LineUpOffset Between(in LineUpAnchor user, in LineUpAnchor partner)
        => LineUpOffset.FromLocal(Vector3.Transform(partner.Spot - user.Spot, YawTurn(-user.Yaw)), (partner.Yaw - user.Yaw) * 180f / MathF.PI);

    /// <summary> The least and the most one axis of an offset may say with the others as they are, so that the one who moves stays within <see cref="MostAway"/> of where they really are (<paramref name="real"/>, in the same frame). </summary>
    public static (float Least, float Most) Range(LineUpAxis axis, in LineUpOffset at, in LineUpOffset real)
    {
        if (axis == LineUpAxis.Turn)
            return (float.NegativeInfinity, float.PositiveInfinity);

        var middle = real.Of(axis);
        var others = (at.With(axis, middle).Local - real.Local).LengthSquared();
        var room = MathF.Sqrt(MathF.Max(MostAway * MostAway - others, 0f));
        return (middle - room, middle + room);
    }

    /// <summary> A nudge this way would take the one who moves past <see cref="MostAway"/>. </summary>
    public static bool AtEdge(LineUpAxis axis, int direction, in LineUpOffset at, in LineUpOffset real)
    {
        var (least, most) = Range(axis, at, real);
        return direction > 0 ? at.Of(axis) >= most - 0.0005f : at.Of(axis) <= least + 0.0005f;
    }

    /// <summary> A place moved by an offset in its own frame. </summary>
    public static LineUpAnchor Moved(in LineUpAnchor from, in LineUpOffset offset)
        => new(from.Spot + Vector3.Transform(offset.Local, YawTurn(from.Yaw)), from.Yaw + offset.Turn * MathF.PI / 180f);

    /// <summary> Where the partner's drawn root goes: on the user's spot moved by the offset. </summary>
    public static (Vector3 Position, Quaternion Rotation) Target(in LineUpAnchor user, in LineUpOffset offset, in LineUpAnchor partner, Vector3 partnerRoot, Quaternion partnerRotation)
    {
        var lift = partnerRoot.Y - partner.Spot.Y;
        var position = user.Spot + Vector3.Transform(offset.Local, YawTurn(user.Yaw)) + new Vector3(0f, lift, 0f);
        var turn = YawTurn(user.Yaw + offset.Turn * MathF.PI / 180f - partner.Yaw);
        return (position, Quaternion.Normalize(turn * partnerRotation));
    }

    /// <summary> Part of the way from where the root is to where it goes: 0 is where it is, 1 is there. </summary>
    public static (Vector3 Position, Quaternion Rotation) Blend(Vector3 fromPosition, Quaternion fromRotation, Vector3 toPosition, Quaternion toRotation, float weight)
    {
        var w = Math.Clamp(float.IsFinite(weight) ? weight : 0f, 0f, 1f);
        return (Vector3.Lerp(fromPosition, toPosition, w), Quaternion.Normalize(Quaternion.Slerp(fromRotation, toRotation, w)));
    }

    /// <summary> Where a companion of the user's own stands for the line-up, and the way it faces (radians): the user's spot moved by the offset, on the user's ground. </summary>
    public static (Vector3 Position, float Facing) CompanionSpot(in LineUpAnchor user, in LineUpOffset offset)
    {
        var position = user.Spot + Vector3.Transform(offset.Local, YawTurn(user.Yaw));
        return (position, WrapRadians(user.Yaw + offset.Turn * MathF.PI / 180f));
    }

    /// <summary> Where a companion is put this frame on its way between where it stood and the spot the line-up asks for: part of the way across and round, by the line-up's weight. </summary>
    public static (Vector3 Position, float Facing) CompanionStep(Vector3 from, float fromFacing, Vector3 spot, float facing, float weight)
    {
        var w = Math.Clamp(float.IsFinite(weight) ? weight : 0f, 0f, 1f);
        return (Vector3.Lerp(from, spot, w), WrapRadians(fromFacing + WrapRadians(facing - fromFacing) * w));
    }

    /// <summary> A companion that Line up stopped asking while it still stood part of the way: how far on its way it still is this frame, easing back by itself from <paramref name="weight"/> last frame. 0 once it is back. </summary>
    public static float CompanionBack(float weight, float dt)
    {
        if (!float.IsFinite(weight) || weight <= 0f)
            return 0f;

        var ramp = 0.5f - MathF.Sin(MathF.Asin(Math.Clamp(1f - 2f * Math.Min(weight, 1f), -1f, 1f)) / 3f);
        var next = Ease(ramp - (float.IsFinite(dt) ? Math.Max(dt, 0f) : 0f) / LineUpState.EaseTime);
        return next < 1e-4f ? 0f : next;
    }

    public static float WrapRadians(float radians)
    {
        if (!float.IsFinite(radians))
            return 0f;

        var r = radians % MathF.Tau;
        if (r <= -MathF.PI)
            r += MathF.Tau;
        else if (r > MathF.PI)
            r -= MathF.Tau;
        return r;
    }

    /// <summary> How far apart two places are across the ground, in metres. </summary>
    public static float Across(Vector3 a, Vector3 b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

    /// <summary> 0 to 1, slow at both ends: how the drawing eases in and out. </summary>
    public static float Ease(float ramp)
    {
        var s = Math.Clamp(float.IsFinite(ramp) ? ramp : 0f, 0f, 1f);
        return s * s * (3f - 2f * s);
    }

    /// <summary> An offset in numbers for the log. </summary>
    public static string Describe(in LineUpOffset offset)
        => FormattableString.Invariant($"ahead {offset.Forward * 100f:F1} cm, right {offset.Right * 100f:F1} cm, up {offset.Up * 100f:F1} cm, turned {offset.Turn:F1} deg left");
}

/// <summary> What the line-up shares with a paired partner: one record (see <see cref="LineUpWire"/>). </summary>
internal readonly record struct LineUpShared(ushort Rev, bool On, LineUpOffset Offset, bool InSenderFrame, uint Heard = 0, uint From = 0, bool HeardYou = false, bool SenderMoves = false, LineUpOffset? Still = null, bool? Both = null);

/// <summary> What the line-up saw this frame, for its rules of when it ends by itself. </summary>
internal readonly record struct LineUpSeen(bool Drawn, Vector3 UserPlace, Vector3 PartnerPlace, bool PartnerMoves = true, bool Gone = false);

/// <summary> The line-up with one partner on one screen: whether it is on. </summary>
internal sealed class LineUpState
{
    /// <summary> How long the drawing takes to ease in and out, in seconds. </summary>
    public const float EaseTime = 0.3f;

    /// <summary> How quickly a nudge is followed: the time it takes to get about two thirds of the way, in seconds. Line up and Reset take <see cref="EaseTime"/> instead. </summary>
    public const float NudgeEase = 0.05f;

    /// <summary> A change heard from the partner's screen that is bigger than this, in metres or degrees, is no nudge: it goes as Line up and Reset do. </summary>
    private const float LeapFrom = 0.25f, LeapTurn = 30f;

    /// <summary> It ends by itself once the two real places are further apart than this, in metres. </summary>
    public const float FarEnd = 3f;

    /// <summary> It ends by itself with the first step the user takes from where they were when it began, in metres: drawn at their spot any longer they would stick to it. The partner's own
    /// Entwine does the same and says so; an older one waits for a whole metre, so here it ends once they are seen this far off. </summary>
    public const float YouStep = 0.05f, TheyStep = 0.3f;

    /// <summary> One who has moved this far is not only a step off but away, in metres. </summary>
    public const float MovedAway = 1f;

    /// <summary> It ends by itself once one of the two has not been drawn for this long, in seconds. </summary>
    public const float GoneEnd = 2f;

    /// <summary> Entwine switched off: how long a line-up that showed waits on the user's spot at most for the user's own hands, hug and plugs to let go, in seconds. </summary>
    public const float OffHoldMost = 3f;

    public bool On { get; private set; }

    /// <summary> The offset as last set, in the frame <see cref="Mine"/> says. </summary>
    public LineUpOffset Offset { get; private set; }

    /// <summary> True when <see cref="Offset"/> is in this screen's own frame. </summary>
    public bool Mine { get; private set; } = true;

    /// <summary> True when the user's own character is the one who moves; false when the partner is. Both screens move the same one. </summary>
    public bool MoveSelf { get; private set; }

    /// <summary> The arrows move the two of them as one: whoever does not move goes, and the one who moves stays as they are to them. On both screens, where the partner's knows of it (since 1.10.0). </summary>
    public bool MoveBoth { get; private set; }

    public LineUpWho Who => MoveBoth ? LineUpWho.Both : MoveSelf ? LineUpWho.Me : LineUpWho.Them;

    /// <summary> Where the one who does not move is drawn against where the game has them, in their own frame: nothing, until who moves was swapped with that one moved already. </summary>
    public LineUpOffset Still { get; private set; }

    /// <summary> <see cref="Still"/> as the drawing shows it right now. </summary>
    public LineUpOffset StillShown { get; private set; }

    /// <summary> How far the arrows moved the two of them as one since this was turned on: round the middle between where both really are, ahead and to the right as the user really faces. Where one of them was moved
    /// alone is not in it, so it says the same whoever was picked before. </summary>
    public LineUpOffset Pair { get; private set; }

    /// <summary> The middle that <see cref="Pair"/> turns them round, against the user. It stays where it is while they are turned. </summary>
    private Vector3 middle;

    /// <summary> Where the one who does not move is without <see cref="Pair"/>, and what that goes with: kept as it is, so the many small steps of a drag never add up to a drift. </summary>
    private (LineUpOffset Pair, LineUpOffset Still, bool Self, LineUpOffset Own)? alone;

    /// <summary> What the last change of who moves came to: changed back with nothing else in between, everybody is where they were to the last digit, however often. </summary>
    private (LineUpOffset Offset, bool Mine, bool Self, LineUpOffset Real, LineUpOffset Was, LineUpOffset Is)? swapped;

    /// <summary> Where the game has the partner against the user, as last seen; null before both were drawn. </summary>
    private LineUpOffset? real;

    /// <summary> Every frame with both drawn: where the game has the partner against the user. </summary>
    public void See(in LineUpOffset partnerAgainstUser) => real = partnerAgainstUser.IsFinite ? partnerAgainstUser : null;

    /// <summary> Where the one who moves really is, in the frame of <see cref="Rows"/>; from where the partner really is against the user. </summary>
    public LineUpOffset RealRows(in LineUpOffset partnerAgainstUser) => Still.Inverse().Then(MoveSelf ? partnerAgainstUser.Inverse() : partnerAgainstUser);

    /// <summary> Where each of the two is to be against where the user really is, from where the partner really is against them; or, with <paramref name="shown"/>, where the drawing has them right now. For a
    /// companion: that one is put there, and does not only look it. </summary>
    public (LineUpOffset Me, LineUpOffset Them) Spots(in LineUpOffset partnerAgainstUser, bool shown = false)
    {
        var (still, rows) = shown ? (StillShown, Shown) : (Still, Rows);
        return Spots(partnerAgainstUser, still, rows);
    }

    private (LineUpOffset Me, LineUpOffset Them) Spots(in LineUpOffset partnerAgainstUser, in LineUpOffset still, in LineUpOffset rows)
    {
        if (!MoveSelf)
            return (still, still.Then(rows));

        var them = partnerAgainstUser.Then(still);
        return (them.Then(rows), them);
    }

    /// <summary> Where the user is to be against where they really are, as this line-up has them, by where the partner was seen last. </summary>
    public LineUpOffset Me => real is { } seen ? Spots(seen).Me : MoveSelf ? LineUpOffset.Zero : Still;

    /// <summary> As good as where the user really is: what rounding to the record's steps leaves of it. </summary>
    public static bool AtHome(in LineUpOffset me) => me.Local.LengthSquared() < 0.0012f * 0.0012f && MathF.Abs(me.Turn) < 0.08f;

    /// <summary> For a companion: this line-up has the user's own body somewhere else, or is on its way there or back. </summary>
    public bool HasMe => (On || Showing) && (MoveSelf || Still != LineUpOffset.Zero || StillShown != LineUpOffset.Zero);

    /// <summary> For a companion, which stood at <paramref name="home"/>: the user is where another line-up had them until now, and from now on this one has them; nothing for nowhere else, and then it has only the
    /// companion. That one stays where it is, and is the one who moves. </summary>
    public void TakeOver(in LineUpOffset home, in LineUpOffset me, in LineUpOffset meShown)
    {
        var (them, shown) = (Spots(home).Them, Spots(home, shown: true).Them);
        (MoveSelf, MoveBoth, Pair, Still, StillShown) = (false, false, LineUpOffset.Zero, me.Clamped().Quantized(), meShown);
        (Offset, Mine) = (Still.Inverse().Then(them).Clamped().Quantized(), true);
        Shown = meShown.Inverse().Then(shown);
        SentHome = false;
        if (glide < 1f)
            Glide();
        Changed();
    }

    /// <summary> The user is on their way back to where they really are (<see cref="SendMeHome"/>). </summary>
    public bool SentHome { get; private set; }

    /// <summary> For a companion: the user goes back to where they really are, and the companion stays where it was put. To be called every frame until <see cref="HasMe"/> is over: then the user is there, and this
    /// line-up has only the companion. </summary>
    public void SendMeHome(in LineUpOffset home)
    {
        var there = AtHome(Spots(home).Me) && AtHome(Spots(home, shown: true).Me);
        if (!Showing || there || SentHome && glide >= 1f && Shown == Rows)
        {
            TakeOver(home, LineUpOffset.Zero, LineUpOffset.Zero);
            return;
        }

        if (SentHome)
            return;

        See(home);
        (MoveBoth, Pair) = (false, LineUpOffset.Zero);
        if (!MoveSelf)
            Swap();
        Place(Spots(home).Them.Inverse());
        Glide();
        SentHome = true;
    }

    public ushort Rev { get; private set; }

    /// <summary> The partner's plugin run whose word this state last took in (see <see cref="LineUpShared.From"/>); 0 before any. </summary>
    public uint Heard { get; private set; }

    /// <summary> Something changed that the partner has not been told. </summary>
    public bool Dirty { get; set; }

    /// <summary> Either of the two pressed anything of it this session (here, or heard from the partner's screen): from then on it is said to a paired partner. </summary>
    public bool Touched { get; private set; }

    /// <summary> How far the drawing is on its way to the line-up: 0 where the game has the partner, 1 lined up. </summary>
    public float Weight => LineUpMath.Ease(ramp);

    /// <summary> True while there is anything to draw: on, or easing out. </summary>
    public bool Showing => ramp > 0f;

    /// <summary> The offset the drawing shows right now, on its way to <see cref="Rows"/> after a nudge, and in the same frame. </summary>
    public LineUpOffset Shown { get; private set; }

    /// <summary> Why it last ended by itself, in a few words for the menu; empty when it did not, or since it was turned on again. </summary>
    public string Ended { get; private set; } = string.Empty;

    /// <summary> What <see cref="Ended"/> says when one of the two moved away. </summary>
    public const string YouMoved = "you moved", TheyMoved = "they moved";

    /// <summary> It last ended by itself because one of the two moved away. </summary>
    public bool Moved => away && Ended is YouMoved or TheyMoved;
    private bool away;

    private float ramp;

    /// <summary> Line up and Reset: how far along the drawing is (0 to 1), from where it set out and where it goes, which follows a nudge meanwhile as softly as any; all the way while only nudges move it. </summary>
    private float glide = 1f;
    private LineUpOffset glideFrom, stillFrom, glideTo, stillTo;
    private bool placed;
    private Vector3 userStart, partnerStart;
    private float goneFor;

    /// <summary> The offset as this screen sees it: where the partner is drawn against the user. </summary>
    public LineUpOffset View => Mine ? Offset : Offset.Inverse();

    /// <summary> What the rows show and change: where the one who moves is drawn against where the other is drawn, in the other's frame. The same numbers on both screens. </summary>
    public LineUpOffset Rows => Mine == MoveSelf ? Offset.Inverse() : Offset;

    /// <summary> The one who moves is exactly on the other's spot, facing the same way. </summary>
    public bool Exact => Offset == LineUpOffset.Zero;

    /// <summary> They were put exactly on one spot since this was turned on, and Reset did not take them back: nudged from there it is still that line-up, for the key that lets go of it. </summary>
    public bool Lined { get; private set; }

    /// <summary> True when one number of a change comes after another, counting round past 65535. </summary>
    public static bool Newer(ushort a, ushort b) => a != b && (ushort)(a - b) < 0x8000;

    /// <summary> The later of two numbers of a change. </summary>
    public static ushort Later(ushort a, ushort b) => Newer(a, b) ? a : b;

    /// <summary> On with the offset as it was, or off again. </summary>
    public void Toggle() => Set(!On);

    /// <summary> On, with the partner drawn here against the user, as this screen sees it. </summary>
    public void Begin(LineUpOffset view)
    {
        if (On || !view.IsFinite)
            return;

        (Offset, Mine) = (view.Clamped().Quantized(), true);
        Glide();
        Set(true);
    }

    public void Set(bool on)
    {
        if (on == On)
            return;

        On = on;
        SentHome = false;
        if (on)
            (Still, Pair, Lined) = (LineUpOffset.Zero, LineUpOffset.Zero, false);
        placed = false;
        goneFor = 0f;
        Ended = string.Empty;
        Changed();
    }

    /// <summary> One nudge of the one who moves (see <see cref="Rows"/>). </summary>
    public bool Nudge(LineUpAxis axis, int direction, LineUpStep step) => Place(Rows.Nudged(axis, direction, step));

    /// <summary> The one who moves straight to a spot, as the rows have it: dragged or typed. It is kept in the rows' own frame, so many small steps never add up to a drift. </summary>
    /// <param name="exact"> Not on the record's steps: for a companion that is counted from where another line-up has the user, whose own steps lie askew to these. </param>
    public bool Place(LineUpOffset rows, bool exact = false)
    {
        if (!rows.IsFinite)
            return false;

        var next = exact ? rows.Clamped() : rows.Clamped().Quantized();
        if (next == Rows && Mine != MoveSelf)
            return false;

        (Offset, Mine) = (next, !MoveSelf);
        Changed();
        return true;
    }

    /// <summary> Who moves: the user's own character, the partner, or both as one. The two stay drawn where they are. </summary>
    public bool SetMover(LineUpWho who)
    {
        if (who == Who)
            return false;

        MoveBoth = who == LineUpWho.Both;
        if (!MoveBoth && MoveSelf != (who == LineUpWho.Me))
            Swap();
        Changed();
        return true;
    }

    /// <summary> The two as one this far from where they were before they went as one (<see cref="Pair"/>). </summary>
    public bool PlaceBoth(in LineUpOffset pair)
    {
        if (!pair.IsFinite)
            return false;

        var next = pair.Clamped().Quantized();
        if (next == Pair)
            return false;

        Centre();
        var (home, own) = (HomeOfStill, WithoutPair());
        var still = home.Inverse().Then(Whole(next)).Then(home).Then(own).Clamped().Quantized();
        if (still.Near(LineUpOffset.Zero))
            still = LineUpOffset.Zero;

        // Turned as one somebody may go a long way round: not to where they could not be drawn any more.
        if (real is { } seen)
        {
            var (was, to) = (Spots(seen), Spots(seen, still, Rows));
            if (TooFar(was.Me, to.Me, LineUpOffset.Zero) || TooFar(was.Them, to.Them, seen))
                return false;
        }

        (Pair, Still) = (next, still);
        alone = (Pair, Still, MoveSelf, own);
        Changed();
        return true;
    }

    private static bool TooFar(in LineUpOffset was, in LineUpOffset to, in LineUpOffset home)
        => Vector3.Distance(to.Local, home.Local) > MathF.Max(LineUpMath.MostAway + 0.001f, Vector3.Distance(was.Local, home.Local));

    /// <summary> Not turned yet, the two would turn round the middle between where both really are now. </summary>
    private void Centre()
    {
        if (Pair.Turn == 0f)
            middle = real is { } seen ? seen.Local * 0.5f : Vector3.Zero;
    }

    /// <summary> The two moved as one, as what it does to a place that is counted from where the user really is. </summary>
    private LineUpOffset Whole(in LineUpOffset pair) => LineUpOffset.FromLocal(middle + pair.Local - Vector3.Transform(middle, pair.Turning), pair.Turn);

    /// <summary> Where the one who does not move really is, against the user: what <see cref="Still"/> is counted from. </summary>
    private LineUpOffset HomeOfStill => MoveSelf && real is { } seen ? seen : LineUpOffset.Zero;

    /// <inheritdoc cref="alone"/>
    private LineUpOffset WithoutPair()
    {
        if (alone is { } kept && kept.Pair == Pair && kept.Still == Still && kept.Self == MoveSelf)
            return kept.Own;

        var home = HomeOfStill;
        return home.Inverse().Then(Whole(Pair).Inverse()).Then(home).Then(Still);
    }

    /// <summary> The partner's screen moved the two as one, and says only where the one who does not move is now: how far that was. <paramref name="own"/>: where that one was without it. </summary>
    private void FollowPair(in LineUpOffset own)
    {
        Centre();
        var home = HomeOfStill;
        var whole = home.Then(Still).Then(own.Inverse()).Then(home.Inverse());
        var pair = LineUpOffset.FromLocal(whole.Local - middle + Vector3.Transform(middle, whole.Turning), whole.Turn).Clamped().Quantized();
        Pair = pair.Near(LineUpOffset.Zero) ? LineUpOffset.Zero : pair;
        alone = (Pair, Still, MoveSelf, own);
    }

    /// <summary> The least and the most one axis of <see cref="Pair"/> may say: neither of the two further from where they really are than they can be drawn. </summary>
    public (float Least, float Most) BothRange(LineUpAxis axis, in LineUpOffset partnerAgainstUser)
    {
        var (least, most) = (float.NegativeInfinity, float.PositiveInfinity);
        if (axis == LineUpAxis.Turn)
            return (least, most);

        var way = axis switch { LineUpAxis.Forward => Vector3.UnitZ, LineUpAxis.Right => -Vector3.UnitX, _ => Vector3.UnitY };
        var now = Pair.Of(axis);
        var (me, them) = Spots(partnerAgainstUser);
        foreach (var off in (ReadOnlySpan<Vector3>)[me.Local - way * now, them.Local - partnerAgainstUser.Local - way * now])
        {
            var along = Vector3.Dot(off, way);
            var room = MathF.Sqrt(MathF.Max(LineUpMath.MostAway * LineUpMath.MostAway - (off.LengthSquared() - along * along), 0f));
            (least, most) = (MathF.Max(least, -along - room), MathF.Min(most, room - along));
        }

        return (MathF.Min(now, least), MathF.Max(now, most));
    }

    /// <summary> The other one moves from now on. The one who moved until now keeps the spot they were moved to, so nobody is drawn anywhere else than before. </summary>
    private void Swap()
    {
        if (On && Showing && real is { } seen)
        {
            var home = (MoveSelf ? seen.Inverse() : seen).Inverse();
            var still = home.Then(Still).Then(Rows).Clamped().Quantized();
            if (swapped is { } last && last.Is == Still && last.Offset == Offset && last.Mine == Mine && last.Self == MoveSelf && last.Real.Near(seen))
                still = last.Was;
            else if (still.Near(LineUpOffset.Zero))
                still = LineUpOffset.Zero;
            swapped = (Offset, Mine, !MoveSelf, seen, Still, still);
            Still = still;
            StillShown = home.Then(StillShown).Then(Shown);
        }
        else
        {
            Still = StillShown = LineUpOffset.Zero;
        }

        MoveSelf = !MoveSelf;
        Shown = Shown.Inverse();
        if (glide < 1f)
            Glide();
    }

    /// <summary> Both back where they really are, from where the partner really is against the user. </summary>
    public bool Back(LineUpOffset partnerAgainstUser)
    {
        var rows = MoveSelf ? partnerAgainstUser.Inverse() : partnerAgainstUser;
        if (!rows.IsFinite || (Still == LineUpOffset.Zero && Rows.Near(rows)))
            return false;

        (Still, Pair, Lined, SentHome) = (LineUpOffset.Zero, LineUpOffset.Zero, false, false);
        if (!Place(rows))
            Changed();
        Glide();
        return true;
    }

    /// <summary> The one who moves exactly on the other's spot, facing the same way. <paramref name="at"/>: where another line-up has the user, for a companion to be put there. </summary>
    public bool LineUp(LineUpOffset at = default)
    {
        if (at == LineUpOffset.Zero ? Exact : View.Near(at))
            return false;

        (Offset, Mine, SentHome) = (at, true, false);
        Glide();
        Changed();
        Lined |= On;
        return true;
    }

    /// <summary> The drawing goes from where it is now to where it was just set, as softly as when this is turned on: a big step at the pace of a nudge looks like a snap. </summary>
    private void Glide() => (glide, glideFrom, stillFrom, glideTo, stillTo) = (0f, Shown, StillShown, Rows, Still);

    private void Changed()
    {
        Rev++;
        Dirty = true;
        Touched = true;
        Lined |= On && Exact;
    }

    /// <summary> What to tell the partner right now. </summary>
    public LineUpShared Share() => new(Rev, On, Offset, Mine, Heard, SenderMoves: MoveSelf, Still: Still, Both: MoveBoth);

    /// <summary> True when the partner's number was counted apart from this screen's, so it says nothing of which change came later. </summary>
    public bool CountedApart(in LineUpShared theirs) => theirs.From != 0 && theirs.From != Heard && !theirs.HeardYou;

    /// <summary> The partner's screen said this. </summary>
    public bool Hear(in LineUpShared theirs, bool theirsWinsTies)
    {
        if (!theirs.Offset.IsFinite || theirs.Still is { IsFinite: false })
            return false;

        var apart = CountedApart(theirs);
        var heardBefore = Heard;
        if (theirs.From != 0)
            Heard = theirs.From;

        // This far off an Entwine from before 1.8.1 shows nothing and was told "off" (LineUpWire.ForOlder): its "off" is that said back, or its reset command, and lets go of nothing here.
        if (theirs is { On: false, Still: null } && (On || theirs.SenderMoves != MoveSelf) && !LineUpWire.OlderReads(Offset))
        {
            Rev = Later(Rev, theirs.Rev);
            return false;
        }

        var mine = !theirs.InSenderFrame;
        var self = !theirs.SenderMoves;
        var same = theirs.On == On && theirs.Offset == Offset && mine == Mine && self == MoveSelf && (theirs.Still ?? Still) == Still && (theirs.Both ?? MoveBoth) == MoveBoth;
        var rev = theirs.Rev;
        if (apart && Touched)
        {
            rev = Later(Rev, theirs.Rev);
            if (!same)
            {
                rev++;
                Dirty = true;
            }

            if (same || heardBefore == 0)
            {
                Rev = rev;
                return false;
            }
        }
        else if (!apart && !(theirs.Rev != Rev ? Newer(theirs.Rev, Rev) : theirsWinsTies && !same))
        {
            return false;
        }

        if (theirs.On != On)
        {
            placed = false;
            goneFor = 0f;
            Ended = string.Empty;
            Lined = false;
        }

        // One from before 1.10.0 knows no two as one: what it changes is about one of them.
        MoveBoth = theirs.Both ?? (MoveBoth && self == MoveSelf);

        // An Entwine from before says nothing of the one who does not move: swapped there, both stay where they are on this screen all the same.
        var (begins, swaps) = (theirs.On && !On, self != MoveSelf);
        if (swaps)
            Swap();
        else if (begins)
            Still = LineUpOffset.Zero;
        if (begins)
            Pair = LineUpOffset.Zero;
        var (rowsWere, stillWas, viewWas, ownWas) = (Rows, Still, View, WithoutPair());
        Still = theirs.Still?.Clamped() ?? Still;

        Rev = rev;
        On = theirs.On;
        Offset = theirs.Offset.Clamped();
        Mine = mine;
        Touched = true;
        Lined |= On && Exact;

        // The record has no room for how far the two went as one. They did where the one who does not move went and the other stayed as they were to them; and with both back where they really are nothing is left of it.
        if (Still == LineUpOffset.Zero && (!swaps && stillWas != Still && !View.Near(viewWas) || real is { } seen && Rows.Near(RealRows(seen))))
            Pair = LineUpOffset.Zero;
        else if (!begins && !swaps && Still != stillWas && View.Near(viewWas))
            FollowPair(ownWas);

        if (Leaps(rowsWere, Rows) || Leaps(stillWas, Still))
            Glide();
        return !same;
    }

    /// <summary> Once a frame: the rules for when it ends by itself, then the easing. </summary>
    public bool Step(in LineUpSeen seen, float dt, bool holdOut = false)
    {
        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) : 0f;
        var ended = false;
        if (On)
        {
            var why = WhyEnd(seen, dt);
            if (why.Length > 0)
            {
                On = false;
                Ended = why;
                Changed();
                ended = true;
            }
        }

        // Nothing showed until now: it begins at the offset itself, not on its way from an older one.
        var fresh = ramp <= 0f;
        var k = 1f - MathF.Exp(-dt / NudgeEase);
        ramp = Math.Clamp(ramp + (On ? dt : holdOut ? 0f : -dt) / EaseTime, 0f, 1f);
        if (fresh || ramp <= 0f)
        {
            (Shown, StillShown, glide) = (Rows, Still, 1f);
        }
        else if (glide < 1f)
        {
            (glide, glideTo, stillTo) = (MathF.Min(glide + dt / EaseTime, 1f), Toward(glideTo, Rows, k), Toward(stillTo, Still, k));
            var way = LineUpMath.Ease(glide);
            (Shown, StillShown) = (Toward(glideFrom, glideTo, way), Toward(stillFrom, stillTo, way));
        }
        else
        {
            (Shown, StillShown) = (Toward(Shown, Rows, k), Toward(StillShown, Still, k));
        }

        return ended;
    }

    /// <summary> Further from one offset to another than any one nudge goes. </summary>
    internal static bool Leaps(in LineUpOffset from, in LineUpOffset to)
        => Vector3.Distance(from.Local, to.Local) > LeapFrom || MathF.Abs(LineUpOffset.Wrap(to.Turn - from.Turn)) > LeapTurn;

    /// <summary> Part of the way from one offset to another, round the short way; there, once it is close. </summary>
    internal static LineUpOffset Toward(in LineUpOffset from, in LineUpOffset to, float part)
    {
        if (part >= 1f)
            return to;

        var next = new LineUpOffset(
            from.Forward + (to.Forward - from.Forward) * part,
            from.Right + (to.Right - from.Right) * part,
            from.Up + (to.Up - from.Up) * part,
            LineUpOffset.Wrap(from.Turn + LineUpOffset.Wrap(to.Turn - from.Turn) * part));
        return Close(next, to) ? to : next;
    }

    private static bool Close(in LineUpOffset a, in LineUpOffset b)
        => MathF.Abs(a.Forward - b.Forward) < 1e-4f && MathF.Abs(a.Right - b.Right) < 1e-4f && MathF.Abs(a.Up - b.Up) < 1e-4f
           && MathF.Abs(LineUpOffset.Wrap(a.Turn - b.Turn)) < 0.01f;

    private string WhyEnd(in LineUpSeen seen, float dt)
    {
        if (!seen.Drawn)
        {
            goneFor += dt;
            return goneFor <= GoneEnd ? string.Empty : seen.Gone ? "they left" : "one of you is not drawn";
        }

        goneFor = 0f;
        if (!placed)
        {
            (userStart, partnerStart, placed) = (seen.UserPlace, seen.PartnerPlace, true);
            return string.Empty;
        }

        if (Across(seen.UserPlace, seen.PartnerPlace) > FarEnd)
            return "you are too far apart";
        var (you, they) = (Across(seen.UserPlace, userStart), seen.PartnerMoves ? Across(seen.PartnerPlace, partnerStart) : 0f);
        away = MathF.Max(you, they) > MovedAway;
        return you > YouStep ? YouMoved : they > TheyStep ? TheyMoved : string.Empty;
    }

    private static float Across(Vector3 a, Vector3 b) => LineUpMath.Across(a, b);

    /// <summary> Off for a reason found outside the rules above (the bone writer refused); it eases out. </summary>
    public void EndBy(string why)
    {
        if (!On)
            return;

        On = false;
        Ended = why;
        Changed();
    }

    /// <summary> Off at once with nothing left to ease: Entwine let go of every bone or Line up broke, the zone changed, a logout. </summary>
    public bool Stop(string why = "")
    {
        var was = On;
        if (On)
        {
            Ended = why;
            Changed();
        }

        On = false;
        ramp = 0f;
        placed = false;
        goneFor = 0f;
        (Shown, StillShown, glide) = (Rows, Still, 1f);
        return was;
    }
}

/// <summary> The line-up as it goes to a paired partner: one record of a live box (30 bytes, as a pet or a hold is), of its own kind (<see cref="ToolsWire.LineUpKind"/>), so plugins from before the line-up skip it. </summary>
internal static class LineUpWire
{
    public const byte Kind = ToolsWire.LineUpKind;

    public const int Bytes = 30;

    private const byte OnFlag = 1, SenderFrameFlag = 2, SenderMovesFlag = 4, StillFlag = 8, KnowsBothFlag = 16, BothFlag = 32;

    /// <summary> The furthest an Entwine before 1.8.1 reads, ahead or to a side and up or down, in the record's steps. It leaves a record with more in it unread, the "off" in it too. </summary>
    private const int OlderReach = 1500, OlderUp = 500;

    /// <summary> An Entwine before 1.8.1 reads a record with this offset in it. </summary>
    public static bool OlderReads(in LineUpOffset offset)
        => Math.Abs((int)Short(offset.Forward, LineUpOffset.PerMetre)) <= OlderReach && Math.Abs((int)Short(offset.Right, LineUpOffset.PerMetre)) <= OlderReach
           && Math.Abs((int)Short(offset.Up, LineUpOffset.PerMetre)) <= OlderUp;

    /// <summary> What an Entwine before 1.8.1 is told beside a record it cannot read, null for one it can: that it is off, so there the two stand where they really are, as near to the offset as it can say.
    /// It goes behind the record itself: each reads the first one it can, so only that older one gets to it. </summary>
    public static LineUpShared? ForOlder(in LineUpShared shared)
    {
        if (OlderReads(shared.Offset))
            return null;

        const float reach = OlderReach / LineUpOffset.PerMetre, up = OlderUp / LineUpOffset.PerMetre;
        var at = shared.Offset;
        return shared with { On = false, Still = null, Offset = at with { Forward = Math.Clamp(at.Forward, -reach, reach), Right = Math.Clamp(at.Right, -reach, reach), Up = Math.Clamp(at.Up, -up, up) } };
    }

    public static void Write(Span<byte> record, in LineUpShared shared)
    {
        record[..Bytes].Clear();
        record[4] = Kind;
        record[5] = (byte)((shared.On ? OnFlag : 0) | (shared.InSenderFrame ? SenderFrameFlag : 0) | (shared.SenderMoves ? SenderMovesFlag : 0)
            | (shared.Both is { } both ? KnowsBothFlag | (both ? BothFlag : 0) : 0));
        BinaryPrimitives.WriteUInt16LittleEndian(record[6..], shared.Rev);
        var offset = shared.Offset.Clamped();
        BinaryPrimitives.WriteInt16LittleEndian(record[8..], Short(offset.Forward, LineUpOffset.PerMetre));
        BinaryPrimitives.WriteInt16LittleEndian(record[10..], Short(offset.Right, LineUpOffset.PerMetre));
        BinaryPrimitives.WriteInt16LittleEndian(record[12..], Short(offset.Up, LineUpOffset.PerMetre));
        BinaryPrimitives.WriteInt16LittleEndian(record[14..], Short(offset.Turn, LineUpOffset.PerDegree));
        BinaryPrimitives.WriteUInt32LittleEndian(record[16..], shared.Heard);
        if (shared.Still is not { } said)
            return;

        // The one who does not move, in bytes 20 to 26 and 29: 27 and 28 are a pet's age in every record and stay 0.
        var still = said.Clamped();
        record[5] |= StillFlag;
        BinaryPrimitives.WriteInt16LittleEndian(record[20..], Short(still.Forward, LineUpOffset.PerMetre));
        BinaryPrimitives.WriteInt16LittleEndian(record[22..], Short(still.Right, LineUpOffset.PerMetre));
        BinaryPrimitives.WriteInt16LittleEndian(record[24..], Short(still.Up, LineUpOffset.PerMetre));
        var turned = Short(still.Turn, LineUpOffset.PerDegree);
        (record[26], record[29]) = (unchecked((byte)turned), unchecked((byte)(turned >> 8)));
    }

    /// <summary> Reads one record. </summary>
    public static bool TryRead(ReadOnlySpan<byte> record, out LineUpShared shared)
    {
        shared = default;
        if (record.Length < Bytes || record[4] != Kind || BinaryPrimitives.ReadUInt32LittleEndian(record) != 0)
            return false;

        var flags = record[5];
        if (!TryOffset(record[8..], BinaryPrimitives.ReadInt16LittleEndian(record[14..]), out var offset))
            return false;

        LineUpOffset? still = null;
        if ((flags & StillFlag) != 0)
        {
            if (!TryOffset(record[20..], unchecked((short)(record[26] | (record[29] << 8))), out var said))
                return false;
            still = said;
        }

        shared = new LineUpShared(BinaryPrimitives.ReadUInt16LittleEndian(record[6..]), (flags & OnFlag) != 0, offset, (flags & SenderFrameFlag) != 0,
            BinaryPrimitives.ReadUInt32LittleEndian(record[16..]), SenderMoves: (flags & SenderMovesFlag) != 0, Still: still, Both: (flags & KnowsBothFlag) != 0 ? (flags & BothFlag) != 0 : null);
        return true;
    }

    /// <summary> An offset as the record has it: three numbers of two bytes, and the turn. False for one nobody writes. </summary>
    private static bool TryOffset(ReadOnlySpan<byte> bytes, int turn, out LineUpOffset offset)
    {
        int forward = BinaryPrimitives.ReadInt16LittleEndian(bytes);
        int right = BinaryPrimitives.ReadInt16LittleEndian(bytes[2..]);
        int up = BinaryPrimitives.ReadInt16LittleEndian(bytes[4..]);
        var reach = (int)(LineUpOffset.MaxReach * LineUpOffset.PerMetre);
        offset = new LineUpOffset(forward / LineUpOffset.PerMetre, right / LineUpOffset.PerMetre, up / LineUpOffset.PerMetre, turn / LineUpOffset.PerDegree);
        return Math.Abs(forward) <= reach && Math.Abs(right) <= reach && Math.Abs(up) <= reach && turn is > -18000 and <= 18000;
    }

    private static short Short(float value, float per)
        => float.IsFinite(value) ? (short)Math.Clamp((int)MathF.Round(value * per), short.MinValue, short.MaxValue) : (short)0;
}
