using System;
using System.Buffers.Binary;
using System.Numerics;

namespace Entwine.Deform;

// The line-up: on this screen, the partner is drawn exactly where the user stands and facing the same way, or at a
// small offset from there that paired animations may need. Only the drawing moves: nobody's place in the game
// changes, nothing goes to the game's server, and the user's own character is never moved. This file has no game
// types: the four ways a nudge goes and the offset they make, which the menu and the Touch card show; the maths in the
// world; one partner's state with its rules for when it ends by itself; and the record that keeps a paired partner's
// screen in step.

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

/// <summary>
/// Where the partner is drawn against the user, in the user's own frame: so many metres ahead, to the right and up,
/// and turned so many degrees to the left. Zero is the same spot, facing the same way.
/// </summary>
internal readonly record struct LineUpOffset(float Forward, float Right, float Up, float Turn)
{
    /// <summary> As far as a nudge may take the partner from the user's spot, ahead or behind and to either side, in metres. </summary>
    public const float MaxReach = 1.5f;

    /// <summary> As far up or down, in metres. </summary>
    public const float MaxUp = 0.5f;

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

    /// <summary> Within the limits, with the turn between -180 (not included) and 180 degrees. Anything not a number is 0. </summary>
    public LineUpOffset Clamped() => new(
        float.IsFinite(Forward) ? Math.Clamp(Forward, -MaxReach, MaxReach) : 0f,
        float.IsFinite(Right) ? Math.Clamp(Right, -MaxReach, MaxReach) : 0f,
        float.IsFinite(Up) ? Math.Clamp(Up, -MaxUp, MaxUp) : 0f,
        float.IsFinite(Turn) ? Wrap(Turn) : 0f);

    /// <summary> On the steps the record keeps, so both screens hold the very same numbers. </summary>
    public LineUpOffset Quantized() => new(Step(Forward, PerMetre), Step(Right, PerMetre), Step(Up, PerMetre), Wrap(Step(Turn, PerDegree)));

    private static float Step(float value, float per) => MathF.Round(value * per) / per;

    /// <summary>
    /// The same arrangement as the partner sees it: where the user is drawn against the partner, in the partner's
    /// frame. Used for the partner's screen, which draws the user onto the partner the mirror way.
    /// </summary>
    public LineUpOffset Inverse()
    {
        var back = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -Turn * Radians);
        return FromLocal(-Vector3.Transform(Local, back), -Turn);
    }

    /// <summary> One nudge: a small step, or a big one, one way or the other. The result is clamped and on the record's steps. </summary>
    public LineUpOffset Nudged(LineUpAxis axis, int direction, bool big)
    {
        var sign = Math.Sign(direction);
        var step = LineUpSteps.Of(axis, big) * sign;
        var moved = axis switch
        {
            LineUpAxis.Forward => this with { Forward = Forward + step },
            LineUpAxis.Right => this with { Right = Right + step },
            LineUpAxis.Up => this with { Up = Up + step },
            _ => this with { Turn = Turn + step },
        };
        return moved.Clamped().Quantized();
    }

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

    public static float Of(LineUpAxis axis, bool big) => axis switch
    {
        LineUpAxis.Turn => big ? BigTurn : SmallTurn,
        LineUpAxis.Up => big ? BigUp : Small,
        _ => big ? Big : Small,
    };
}

/// <summary>
/// Where a body stands for the line-up: its drawn root across the ground, the height of the ground under it (the
/// game's own place for it), and the way its drawn root faces, as an angle about the up axis in radians.
/// Taking the height from the ground keeps each body's own height above it: heels, or a plugin that lifts the body.
/// </summary>
internal readonly record struct LineUpAnchor(Vector3 Spot, float Yaw);

/// <summary> The maths of the line-up, in world space. </summary>
internal static class LineUpMath
{
    /// <summary> The anchor of a body from its drawn root and the height of its place in the game. </summary>
    public static LineUpAnchor AnchorOf(Vector3 rootPosition, Quaternion rootRotation, float groundHeight)
        => new(new Vector3(rootPosition.X, groundHeight, rootPosition.Z), Yaw(rootRotation));

    /// <summary>
    /// The way a rotation faces, as an angle about the up axis: 0 faces +Z, a quarter turn faces +X, as the game
    /// counts a character's facing. A rotation that looks straight up or down goes by where its right side points.
    /// </summary>
    public static float Yaw(Quaternion rotation)
    {
        var ahead = Vector3.Transform(Vector3.UnitZ, rotation);
        if (ahead.X * ahead.X + ahead.Z * ahead.Z > 1e-6f)
            return MathF.Atan2(ahead.X, ahead.Z);

        // Its left side (+X) is a quarter turn to the left of where it faces.
        var left = Vector3.Transform(Vector3.UnitX, rotation);
        return MathF.Atan2(left.X, left.Z) - MathF.PI * 0.5f;
    }

    public static Quaternion YawTurn(float radians) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, radians);

    /// <summary>
    /// Where the partner's drawn root goes: on the user's spot moved by the offset, at the height of the user's ground
    /// plus the partner's own height above theirs, facing the user's way turned by the offset. Whatever tilt the
    /// partner's root has besides its facing stays.
    /// </summary>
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

    /// <summary>
    /// Where a companion of the user's own stands for the line-up, and the way it faces (radians): the user's spot
    /// moved by the offset, on the user's ground. A companion is the user's own character made on this computer, so
    /// its place itself is set, and the game draws it there with all it carries.
    /// </summary>
    public static (Vector3 Position, float Facing) CompanionSpot(in LineUpAnchor user, in LineUpOffset offset)
    {
        var position = user.Spot + Vector3.Transform(offset.Local, YawTurn(user.Yaw));
        return (position, WrapRadians(user.Yaw + offset.Turn * MathF.PI / 180f));
    }

    /// <summary>
    /// Where a companion is put this frame on its way between where it stood and the spot the line-up asks for: part
    /// of the way across and round, by the line-up's weight. Turns the short way.
    /// </summary>
    public static (Vector3 Position, float Facing) CompanionStep(Vector3 from, float fromFacing, Vector3 spot, float facing, float weight)
    {
        var w = Math.Clamp(float.IsFinite(weight) ? weight : 0f, 0f, 1f);
        return (Vector3.Lerp(from, spot, w), WrapRadians(fromFacing + WrapRadians(facing - fromFacing) * w));
    }

    /// <summary>
    /// A companion that Line up stopped asking while it still stood part of the way (the line-up stopped at once: it
    /// broke, or Entwine let go of every bone): how far on its way it is this frame as it eases back by itself, at the
    /// pace a line-up eases out, from <paramref name="weight"/> last frame. 0 once it is back.
    /// </summary>
    public static float CompanionBack(float weight, float dt)
    {
        if (!float.IsFinite(weight) || weight <= 0f)
            return 0f;

        // From the eased weight back to the ramp it came from (smoothstep turned round), a step down, and eased again.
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
/// <param name="Rev"> The number of the last change, by either of the two. </param>
/// <param name="On"> The line-up is on. </param>
/// <param name="Offset"> The offset as the sender holds it, already on the record's steps. </param>
/// <param name="InSenderFrame"> True when <paramref name="Offset"/> is in the sender's own frame; false when it is in the frame of the one who reads it. </param>
/// <param name="Heard"> The reader's plugin run whose word the sender last took in (a tag pairing gives each run, never 0); 0 before any. </param>
/// <param name="From"> Not in the record: the sender's plugin run, filled in by pairing as it hands the record on. 0 where nobody knows (offline), and numbers then compare as always. </param>
/// <param name="HeardYou"> Not in the record: <paramref name="Heard"/> is the reader's own run, so the sender's number already counts on from the reader's. Filled in by pairing. </param>
internal readonly record struct LineUpShared(ushort Rev, bool On, LineUpOffset Offset, bool InSenderFrame, uint Heard = 0, uint From = 0, bool HeardYou = false);

/// <summary> What the line-up saw this frame, for its rules of when it ends by itself. </summary>
/// <param name="Drawn"> Both bodies are drawn this frame. </param>
/// <param name="UserPlace"> Where the user's own character is in the game. </param>
/// <param name="PartnerPlace"> Where the partner is in the game: their real place, never where they are drawn. </param>
/// <param name="PartnerMoves"> The partner moves by themselves: false for a companion, which the line-up itself puts in place. </param>
/// <param name="Gone"> The partner is not in the scene at all any more: as not drawn, with its own words. </param>
internal readonly record struct LineUpSeen(bool Drawn, Vector3 UserPlace, Vector3 PartnerPlace, bool PartnerMoves = true, bool Gone = false);

/// <summary>
/// The line-up with one partner on one screen: whether it is on, the offset, the number of the last change, how far
/// the drawing has eased in, and the rules for when it ends by itself. The offset is held in one of two frames: this
/// screen's own (as set here), or the partner's (as heard), so both screens hold the very same numbers and each draws
/// the other the mirror way. Of two changes the higher number counts; of two with the same number, the one of
/// whoever the two agree on beforehand (the same rule as the pace). A plugin that starts anew counts from one again,
/// so its first word is weighed by who pressed since (see <see cref="Hear"/>), not by its number. Kept for the
/// session: off again, the offset stays for the next time with the same partner. Intimate mode starting or ending
/// changes nothing here.
/// </summary>
internal sealed class LineUpState
{
    /// <summary> How long the drawing takes to ease in and out, in seconds. </summary>
    public const float EaseTime = 0.3f;

    /// <summary> How quickly a nudge is followed: the time it takes to get about two thirds of the way, in seconds. </summary>
    public const float NudgeEase = 0.05f;

    /// <summary> It ends by itself once the two real places are further apart than this, in metres. </summary>
    public const float FarEnd = 3f;

    /// <summary> It ends by itself once either of the two has moved this far from where they were when it began, in metres. </summary>
    public const float MovedEnd = 1f;

    /// <summary> It ends by itself once one of the two has not been drawn for this long, in seconds. A redraw is over well before. </summary>
    public const float GoneEnd = 2f;

    /// <summary> Entwine switched off: how long a line-up that showed waits on the user's spot at most for the user's own hands, hug and plugs to let go, in seconds. </summary>
    public const float OffHoldMost = 3f;

    public bool On { get; private set; }

    /// <summary> The offset as last set, in the frame <see cref="Mine"/> says. </summary>
    public LineUpOffset Offset { get; private set; }

    /// <summary> True when <see cref="Offset"/> is in this screen's own frame. </summary>
    public bool Mine { get; private set; } = true;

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

    /// <summary> The offset the drawing shows right now, on its way to <see cref="View"/> after a nudge. </summary>
    public LineUpOffset Shown { get; private set; }

    /// <summary> Why it last ended by itself, in a few words for the menu; empty when it did not, or since it was turned on again. </summary>
    public string Ended { get; private set; } = string.Empty;

    private float ramp;
    private bool placed;
    private Vector3 userStart, partnerStart;
    private float goneFor;

    /// <summary> The offset as this screen sees it: where the partner is drawn against the user. </summary>
    public LineUpOffset View => Mine ? Offset : Offset.Inverse();

    /// <summary> True when one number of a change comes after another, counting round past 65535. </summary>
    public static bool Newer(ushort a, ushort b) => a != b && (ushort)(a - b) < 0x8000;

    /// <summary> The later of two numbers of a change. </summary>
    public static ushort Later(ushort a, ushort b) => Newer(a, b) ? a : b;

    /// <summary> The button: on, or off again. </summary>
    public void Toggle() => Set(!On);

    public void Set(bool on)
    {
        if (on == On)
            return;

        On = on;
        placed = false;
        goneFor = 0f;
        Ended = string.Empty;
        Changed();
    }

    /// <summary> One nudge of the partner's drawing, in this screen's own frame. False when it changed nothing (at a limit). </summary>
    public bool Nudge(LineUpAxis axis, int direction, bool big)
    {
        var view = View;
        var next = view.Nudged(axis, direction, big);
        if (next == view && Mine)
            return false;

        Offset = next;
        Mine = true;
        Changed();
        return true;
    }

    /// <summary> Back to the same spot, facing the same way. False when it was so already. </summary>
    public bool Reset()
    {
        if (Offset == LineUpOffset.Zero)
            return false;

        Offset = LineUpOffset.Zero;
        Mine = true;
        Changed();
        return true;
    }

    private void Changed()
    {
        Rev++;
        Dirty = true;
        Touched = true;
    }

    /// <summary> What to tell the partner right now. </summary>
    public LineUpShared Share() => new(Rev, On, Offset, Mine, Heard);

    /// <summary>
    /// True when the partner's number was counted apart from this screen's, so it says nothing of which change came
    /// later: their plugin started anew since this screen last heard them, or this one did and has not heard them
    /// yet, and their word does not build on anything this screen said.
    /// </summary>
    public bool CountedApart(in LineUpShared theirs) => theirs.From != 0 && theirs.From != Heard && !theirs.HeardYou;

    /// <summary>
    /// The partner's screen said this. True when it changed anything here. Take it only from exactly this partner:
    /// what anybody else says is dropped by whoever calls this.
    /// A word counted apart (see <see cref="CountedApart"/>) is weighed by who pressed since a plugin started anew,
    /// not by its number: a screen with nothing of its own yet takes it as it is; one that heard this partner before
    /// takes it too (their plugin started anew, so their word is a press made since, or what this screen said); one
    /// that never heard them keeps its own press (this plugin started anew, and their word is from before). In the
    /// last two the number goes past both and the partner is told, so nothing either screen said before counts
    /// against it.
    /// </summary>
    /// <param name="theirsWinsTies"> The partner's change counts when both made one with the same number: true on exactly one of the two screens. </param>
    public bool Hear(in LineUpShared theirs, bool theirsWinsTies)
    {
        if (!theirs.Offset.IsFinite)
            return false;

        var apart = CountedApart(theirs);
        var heardBefore = Heard;
        if (theirs.From != 0)
            Heard = theirs.From;

        var mine = !theirs.InSenderFrame;
        var same = theirs.On == On && theirs.Offset == Offset && mine == Mine;
        var rev = theirs.Rev;
        if (apart && Touched)
        {
            // Past both numbers, and the partner is told, whenever the two say different things.
            rev = Later(Rev, theirs.Rev);
            if (!same)
            {
                rev++;
                Dirty = true;
            }

            // Nothing to take: both say the same, or this screen's own press stays.
            if (same || heardBefore == 0)
            {
                Rev = rev;
                return false;
            }
        }
        else if (!apart && !(theirs.Rev != Rev ? Newer(theirs.Rev, Rev) : theirsWinsTies && !same))
        {
            // Counted together: the later change counts, and a tie goes the way the two agree on.
            return false;
        }

        if (theirs.On != On)
        {
            placed = false;
            goneFor = 0f;
            Ended = string.Empty;
        }

        Rev = rev;
        On = theirs.On;
        Offset = theirs.Offset.Clamped();
        Mine = mine;
        Touched = true;
        return !same;
    }

    /// <summary>
    /// Once a frame: the rules for when it ends by itself, then the easing. Returns true on the frame it ended by
    /// itself (the partner is then to be told, see <see cref="Dirty"/>).
    /// </summary>
    /// <param name="holdOut"> Off, it waits where it is instead of easing out: while Entwine is switched off and the
    /// user's own hands and plugs still ease out of the partner, so they do not follow the partner back to their real place. </param>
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

        // In and out over EaseTime, from wherever it is, so turning it back on halfway out does not jump.
        ramp = Math.Clamp(ramp + (On ? dt : holdOut ? 0f : -dt) / EaseTime, 0f, 1f);

        // A nudge is followed quickly but not in one jump; with nothing shown it is simply there.
        var view = View;
        if (ramp <= 0f)
        {
            Shown = view;
        }
        else
        {
            var k = 1f - MathF.Exp(-dt / NudgeEase);
            var turn = LineUpOffset.Wrap(view.Turn - Shown.Turn);
            var next = new LineUpOffset(
                Shown.Forward + (view.Forward - Shown.Forward) * k,
                Shown.Right + (view.Right - Shown.Right) * k,
                Shown.Up + (view.Up - Shown.Up) * k,
                LineUpOffset.Wrap(Shown.Turn + turn * k));

            // Within a tenth of a millimetre and a hundredth of a degree it is there.
            Shown = Close(next, view) ? view : next;
        }

        return ended;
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
            // Where the two were when it began (or came back into view): moving away from here ends it.
            (userStart, partnerStart, placed) = (seen.UserPlace, seen.PartnerPlace, true);
            return string.Empty;
        }

        if (Across(seen.UserPlace, seen.PartnerPlace) > FarEnd)
            return "you are too far apart";
        if (Across(seen.UserPlace, userStart) > MovedEnd)
            return "you moved";
        if (seen.PartnerMoves && Across(seen.PartnerPlace, partnerStart) > MovedEnd)
            return "they moved";
        return string.Empty;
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

    /// <summary> Off at once with nothing left to ease: Entwine let go of every bone or Line up broke, the zone changed, a logout. True when it was on. </summary>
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
        Shown = View;
        return was;
    }
}

/// <summary>
/// The line-up as it goes to a paired partner: one record of a live box (30 bytes, as a pet, a hold or intimate
/// mode's record is), of its own kind (<see cref="ToolsWire.LineUpKind"/>), so plugins from before the line-up skip
/// it. The number where a pet's goes is left at 0, so a plugin from before pets never counts it.
/// <code>
/// bytes 0-3    0 (where a pet's number goes)
/// byte  4      17
/// byte  5      bit 0 on, bit 1 the offset is in the sender's frame; the rest 0
/// bytes 6-7    the number of the change
/// bytes 8-9    ahead, mm        bytes 10-11  right, mm        bytes 12-13  up, mm
/// bytes 14-15  turned left, hundredths of a degree
/// bytes 16-19  the reader's plugin run whose word the sender last took in; 0 before any
/// bytes 20-29  0
/// </code>
/// </summary>
internal static class LineUpWire
{
    public const byte Kind = ToolsWire.LineUpKind;

    public const int Bytes = 30;

    private const byte OnFlag = 1, SenderFrameFlag = 2;

    public static void Write(Span<byte> record, in LineUpShared shared)
    {
        record[..Bytes].Clear();
        record[4] = Kind;
        record[5] = (byte)((shared.On ? OnFlag : 0) | (shared.InSenderFrame ? SenderFrameFlag : 0));
        BinaryPrimitives.WriteUInt16LittleEndian(record[6..], shared.Rev);
        var offset = shared.Offset.Clamped();
        BinaryPrimitives.WriteInt16LittleEndian(record[8..], Short(offset.Forward, LineUpOffset.PerMetre));
        BinaryPrimitives.WriteInt16LittleEndian(record[10..], Short(offset.Right, LineUpOffset.PerMetre));
        BinaryPrimitives.WriteInt16LittleEndian(record[12..], Short(offset.Up, LineUpOffset.PerMetre));
        BinaryPrimitives.WriteInt16LittleEndian(record[14..], Short(offset.Turn, LineUpOffset.PerDegree));
        BinaryPrimitives.WriteUInt32LittleEndian(record[16..], shared.Heard);
    }

    /// <summary> Reads one record. False for any other kind, and for one that says what no line-up can be. </summary>
    public static bool TryRead(ReadOnlySpan<byte> record, out LineUpShared shared)
    {
        shared = default;
        if (record.Length < Bytes || record[4] != Kind || BinaryPrimitives.ReadUInt32LittleEndian(record) != 0)
            return false;

        int forward = BinaryPrimitives.ReadInt16LittleEndian(record[8..]);
        int right = BinaryPrimitives.ReadInt16LittleEndian(record[10..]);
        int up = BinaryPrimitives.ReadInt16LittleEndian(record[12..]);
        int turn = BinaryPrimitives.ReadInt16LittleEndian(record[14..]);
        var reach = (int)(LineUpOffset.MaxReach * LineUpOffset.PerMetre);
        var lift = (int)(LineUpOffset.MaxUp * LineUpOffset.PerMetre);
        if (Math.Abs(forward) > reach || Math.Abs(right) > reach || Math.Abs(up) > lift || turn <= -18000 || turn > 18000)
            return false;

        // Flags this plugin does not know (a later one may say more) are left unread.
        var flags = record[5];
        var offset = new LineUpOffset(forward / LineUpOffset.PerMetre, right / LineUpOffset.PerMetre, up / LineUpOffset.PerMetre, turn / LineUpOffset.PerDegree);
        shared = new LineUpShared(BinaryPrimitives.ReadUInt16LittleEndian(record[6..]), (flags & OnFlag) != 0, offset, (flags & SenderFrameFlag) != 0,
            BinaryPrimitives.ReadUInt32LittleEndian(record[16..]));
        return true;
    }

    private static short Short(float value, float per)
        => float.IsFinite(value) ? (short)Math.Clamp((int)MathF.Round(value * per), short.MinValue, short.MaxValue) : (short)0;
}
