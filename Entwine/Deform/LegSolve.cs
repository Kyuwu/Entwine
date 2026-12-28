using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Entwine.Deform;

/// <summary> How a leg's joints stand, in radians: the hip (thigh forward, out to the side, turned about itself with the knee cap out), the knee's bend, and the ankle (toes down, turned, tilted). </summary>
internal struct LegAngles
{
    public float Flex, Out, Roll, Bend, Pitch, Turn, Tilt;

    public LegAngles(float flex, float side, float roll, float bend, float pitch = 0f, float turn = 0f, float tilt = 0f)
        => (Flex, Out, Roll, Bend, Pitch, Turn, Tilt) = (flex, side, roll, bend, pitch, turn, tilt);

    /// <summary> <paramref name="leg"/> of the way from <paramref name="a"/> to <paramref name="b"/> at the hip and knee, <paramref name="ankle"/> of the way at the ankle. </summary>
    public static LegAngles Mix(in LegAngles a, in LegAngles b, float leg, float ankle) => new(
        a.Flex + (b.Flex - a.Flex) * leg, a.Out + (b.Out - a.Out) * leg, a.Roll + (b.Roll - a.Roll) * leg, a.Bend + (b.Bend - a.Bend) * leg,
        a.Pitch + (b.Pitch - a.Pitch) * ankle, a.Turn + (b.Turn - a.Turn) * ankle, a.Tilt + (b.Tilt - a.Tilt) * ankle);

    public readonly bool IsFinite => float.IsFinite(Flex + Out + Roll + Bend + Pitch + Turn + Tilt);

    public float this[int i]
    {
        readonly get => i switch { 0 => Flex, 1 => Out, 2 => Roll, _ => Bend };
        set
        {
            switch (i)
            {
                case 0: Flex = value; break;
                case 1: Out = value; break;
                case 2: Roll = value; break;
                default: Bend = value; break;
            }
        }
    }
}

/// <summary> A leg as read this frame, in its body's model space: the hip, the pelvis's own front, up and outward, the pieces' lengths and ways as the animation has them, and the shin and foot against the skeleton's own pose at rest. </summary>
internal struct LegFrame
{
    public Vector3 Hip, Front, Up, Outward;
    public float Thigh, Piece, Shin;
    public Vector3 ThighWas, PieceWas, ShinWas, AxisWas;

    /// <summary> How far the animation has the knee piece bent from the thigh, in radians. </summary>
    public float PieceWasBend;

    /// <summary> How the shin and the foot are turned from the skeleton's own pose at rest, as the animation has them. </summary>
    public Quaternion ShinTurnWas, FootTurnWas;

    /// <summary> Which way the sole faces and the toes point in the skeleton's own pose at rest. </summary>
    public Vector3 SoleRest, ToesRest;

    /// <summary> The middle of the sole from the ankle, as the animation has it. </summary>
    public Vector3 InFoot;

    /// <summary> The animation's own angles, and how far the thigh may turn about itself either way. </summary>
    public LegAngles Was;
    public float RollLow, RollHigh;

    /// <summary> How much further than usual the toes may come up, in radians: of a foot that carries a body down on its hands. </summary>
    public float DorsiMore;

    /// <summary> How far past what a leg usually does the animation itself has it, in radians (see LegSolve.AsAnimated): kneeling astride somebody a thigh is turned in and a knee folded
    /// further than that, and the leg may always be where it is. </summary>
    public float BendMore, FlexMore, BackMore, OutMore, InMore;

    /// <summary> The other leg as it is now (hip, knee, the knee piece's end, ankle, the middle of its sole), and how near each of this leg's points may come to it (see LegSolve.SetOther). </summary>
    public LegPoints Other;
    public LegRoom Room;
    public bool HasOther;

    /// <summary> Pieces of somebody else's body the leg goes round where it can with its sole where it is to be: both ends of each, how many there are, and how near each of the leg's points
    /// may come to each (see LegSolve.SetBodies). </summary>
    public LegBodyEnds BodyEnds;
    public LegBodyRoom BodyRoom;
    public int Bodies;
}

[InlineArray(2 * LegSolve.BodyMost)]
internal struct LegBodyEnds
{
    private Vector3 first;
}

[InlineArray(LegSolve.ClearPoints * LegSolve.BodyMost)]
internal struct LegBodyRoom
{
    private float first;
}

[InlineArray(5)]
internal struct LegPoints
{
    private Vector3 first;
}

[InlineArray(LegSolve.ClearPoints)]
internal struct LegRoom
{
    private float first;
}

/// <summary> A leg's way round the other one: the angles it goes by first, those it goes by after that, and how many of the two there are. </summary>
internal struct LegWay
{
    public LegAngles First, Then;
    public int Count;
}

/// <summary> Where a leg is to put its sole: the point for the middle of the sole, which way it faces and the toes point (zero for as the leg carries them), and how much the facing counts. </summary>
internal struct LegGoal
{
    public Vector3 SoleAt, Sole, Toes;
    public float Facing;
}

/// <summary> A leg as the game bends it: thigh, a short piece at the knee, shin, foot; turned only as far as a hip, a knee and an ankle go. Pure arithmetic: no game, no window. </summary>
internal static class LegSolve
{
    private const float Degree = MathF.PI / 180f;

    /// <summary> How far the knee bends at the most, in radians. </summary>
    public const float BendMost = 150f * Degree;

    /// <summary> How far the thigh goes forward and up at the most: with the knee straight, and with it bent by <see cref="FlexFullFrom"/> or more. </summary>
    public const float FlexStraight = 90f * Degree, FlexMost = 130f * Degree, FlexFullFrom = 60f * Degree;

    /// <summary> How far the thigh goes back and in across the body at the most; and out to the side, rising evenly from the thigh back to it forward by <see cref="OutFullFrom"/> or more. </summary>
    public const float BackMost = 25f * Degree, InMost = 30f * Degree, OutDown = 50f * Degree, OutMost = 75f * Degree, OutFullFrom = 90f * Degree;

    /// <summary> How far the thigh turns about itself from how the animation has it, either way; and in all, out and in. </summary>
    public const float RollFree = 75f * Degree, RollOutMost = 60f * Degree, RollInMost = 45f * Degree;

    /// <summary> How far the ankle turns: toes up, toes down, the foot turned in or out, and tilted onto its edge. </summary>
    public const float DorsiMost = 25f * Degree, PlantarMost = 50f * Degree, TurnMost = 15f * Degree, TiltMost = 25f * Degree;

    /// <summary> How much further the toes come up at the most (see LegFrame.DorsiMore) under a body that goes low for a hand, as in a deep squat with the sole down. </summary>
    public const float DorsiLow = 25f * Degree;

    /// <summary> How fast any piece of a leg turns at the most, in radians a second. </summary>
    public const float TopSpeed = 300f * Degree;

    /// <summary> How far the thigh may go forward with the knee bent by <paramref name="bend"/>. </summary>
    public static float FlexLimit(float bend) => FlexStraight + (FlexMost - FlexStraight) * Math.Clamp(bend / FlexFullFrom, 0f, 1f);

    /// <summary> How far the thigh may go out to the side with it forward by <paramref name="flex"/>. </summary>
    public static float OutLimit(float flex) => OutDown + (OutMost - OutDown) * Math.Clamp((flex + BackMost) / (OutFullFrom + BackMost), 0f, 1f);

    /// <summary> How far the ankle is from the hip with the knee bent by <paramref name="bend"/> radians in all. </summary>
    public static float Reach(float thigh, float knee, float shin, float bend)
    {
        var (across, along) = Ankle(thigh, knee, shin, bend);
        return MathF.Sqrt(along * along + across * across);
    }

    /// <summary> Where the ankle is from the hip with the thigh along the first axis and the shin swung toward the second. </summary>
    private static (float Across, float Along) Ankle(float thigh, float knee, float shin, float bend)
    {
        var (halfSin, halfCos) = MathF.SinCos(0.5f * bend);
        var (sin, cos) = MathF.SinCos(bend);
        return (knee * halfSin + shin * sin, thigh + knee * halfCos + shin * cos);
    }

    /// <summary> The bend that puts the ankle <paramref name="distance"/> from the hip (as near as the leg gets), and how far the thigh then leads the line from hip to ankle, both in radians. </summary>
    public static (float Bend, float Lead) For(float thigh, float knee, float shin, float distance)
    {
        var (low, high) = (0f, BendMost);
        if (distance >= Reach(thigh, knee, shin, low))
            return (0f, 0f);

        if (distance > Reach(thigh, knee, shin, high))
        {
            for (var i = 0; i < 24; i++)
            {
                var middle = 0.5f * (low + high);
                if (Reach(thigh, knee, shin, middle) > distance)
                    low = middle;
                else
                    high = middle;
            }
        }
        else
        {
            low = high;
        }

        var bend = 0.5f * (low + high);
        var (across, along) = Ankle(thigh, knee, shin, bend);
        return (bend, MathF.Atan2(across, along));
    }

    /// <summary> The ways the three pieces run (unit length) with the ankle as near <paramref name="ankle"/> as the leg gets and the knee out toward <paramref name="kneeSide"/>; and the axis the knee turns about. </summary>
    public static bool Pose(Vector3 hip, Vector3 ankle, Vector3 kneeSide, float thigh, float knee, float shin,
        out Vector3 thighWay, out Vector3 kneeWay, out Vector3 shinWay, out Vector3 axis)
    {
        (thighWay, kneeWay, shinWay, axis) = (default, default, default, default);
        var line = ankle - hip;
        var distance = line.Length();
        if (distance < 1e-5f)
            return false;

        line /= distance;
        var side = kneeSide - Vector3.Dot(kneeSide, line) * line;
        if (side.LengthSquared() < 1e-8f)
            return false;

        side = Vector3.Normalize(side);
        var (bend, lead) = For(thigh, knee, shin, distance);
        thighWay = Turned(line, side, lead);
        kneeWay = Turned(line, side, lead - 0.5f * bend);
        shinWay = Turned(line, side, lead - bend);
        axis = Vector3.Normalize(Vector3.Cross(side, line));
        return true;
    }

    private static Vector3 Turned(Vector3 line, Vector3 side, float angle)
    {
        var (sin, cos) = MathF.SinCos(angle);
        return cos * line + sin * side;
    }

    /// <summary> A turn that takes the first two directions (at right angles) to the other two. </summary>
    public static Quaternion FrameTurn(Vector3 along, Vector3 axis, Vector3 alongNow, Vector3 axisNow)
        => Quaternion.Normalize(Frame(alongNow, axisNow) * Quaternion.Conjugate(Frame(along, axis)));

    private static Quaternion Frame(Vector3 along, Vector3 axis)
    {
        axis -= along * Vector3.Dot(axis, along);
        axis = axis.LengthSquared() > 1e-10f ? Vector3.Normalize(axis) : Vector3.Normalize(Vector3.Cross(along, MathF.Abs(along.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
        var third = Vector3.Cross(along, axis);
        return Quaternion.CreateFromRotationMatrix(new Matrix4x4(
            along.X, along.Y, along.Z, 0f,
            axis.X, axis.Y, axis.Z, 0f,
            third.X, third.Y, third.Z, 0f,
            0f, 0f, 0f, 1f));
    }

    /// <summary> The thigh's way and the knee cap's for hip angles, in the pelvis's directions; and the way the knee cap turns to with the thigh turned outward about itself. </summary>
    private static void HipWays(in LegFrame f, float flex, float side, float roll, out Vector3 thigh, out Vector3 cap)
    {
        var (sf, cf) = MathF.SinCos(flex);
        var (so, co) = MathF.SinCos(side);
        var (sr, cr) = MathF.SinCos(roll);
        var swing = sf * f.Front - cf * f.Up;
        thigh = co * swing + so * f.Outward;
        cap = cr * (cf * f.Front + sf * f.Up) + sr * (co * f.Outward - so * swing);
    }

    /// <summary> The hip's angles for a thigh along <paramref name="thigh"/> with its knee cap toward <paramref name="cap"/> (both unit, at right angles). </summary>
    public static (float Flex, float Out, float Roll) HipAngles(in LegFrame f, Vector3 thigh, Vector3 cap)
    {
        var flex = MathF.Atan2(Vector3.Dot(thigh, f.Front), -Vector3.Dot(thigh, f.Up));
        var side = MathF.Asin(Math.Clamp(Vector3.Dot(thigh, f.Outward), -1f, 1f));
        var (sf, cf) = MathF.SinCos(flex);
        var (so, co) = MathF.SinCos(side);
        var swing = sf * f.Front - cf * f.Up;
        var plain = cf * f.Front + sf * f.Up;
        var outward = co * f.Outward - so * swing;
        return (flex, side, MathF.Atan2(Vector3.Dot(cap, outward), Vector3.Dot(cap, plain)));
    }

    /// <summary> The knee piece's part of a bend: near the animation's own bend as the animation has it, the change shared evenly; further off, half. </summary>
    private static float PieceBend(in LegFrame f, float bend)
    {
        var even = DeformMath.SmoothStep(0f, 30f * Degree, MathF.Abs(bend - f.Was.Bend));
        var kept = f.PieceWasBend + 0.5f * (bend - f.Was.Bend);
        return kept + (0.5f * bend - kept) * even;
    }

    /// <summary> The ways the thigh, knee piece and shin run (unit length) at these angles, and the axis the knee turns about. </summary>
    public static void Ways(in LegFrame f, in LegAngles a, out Vector3 thigh, out Vector3 piece, out Vector3 shin, out Vector3 axis)
    {
        HipWays(f, a.Flex, a.Out, a.Roll, out thigh, out var cap);
        var (sp, cp) = MathF.SinCos(PieceBend(f, a.Bend));
        var (sb, cb) = MathF.SinCos(a.Bend);
        piece = cp * thigh - sp * cap;
        shin = cb * thigh - sb * cap;
        axis = Vector3.Normalize(Vector3.Cross(cap, thigh));
    }

    /// <summary> How each piece is turned from how the animation has it, at these angles, in model space. </summary>
    public static void Turns(in LegFrame f, in LegAngles a, out Quaternion thigh, out Quaternion piece, out Quaternion shin, out Quaternion foot)
    {
        Ways(f, a, out var thighWay, out var pieceWay, out var shinWay, out var axis);
        thigh = FrameTurn(f.ThighWas, f.AxisWas, thighWay, axis);
        shin = FrameTurn(f.ShinWas, f.AxisWas, shinWay, axis);
        piece = f.Piece > 0f ? FrameTurn(f.PieceWas, f.AxisWas, pieceWay, axis) : shin;
        foot = FootTurn(f, shin, a);
    }

    /// <summary> The foot's turn from how the animation has it, with the shin turned by <paramref name="shinTurn"/> and the ankle at the angles' own. </summary>
    private static Quaternion FootTurn(in LegFrame f, Quaternion shinTurn, in LegAngles a)
        => Quaternion.Normalize(shinTurn * f.ShinTurnWas * AnkleTurn(a.Pitch, a.Turn, a.Tilt) * Quaternion.Conjugate(f.FootTurnWas));

    /// <summary> The ankle's turn, in the shin's own frame at rest: toes down by <paramref name="pitch"/>, turned by <paramref name="turn"/>, tilted by <paramref name="tilt"/>. </summary>
    public static Quaternion AnkleTurn(float pitch, float turn, float tilt)
        => Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, tilt);

    /// <summary> The angles of an ankle's turn (see <see cref="AnkleTurn"/>). </summary>
    public static (float Pitch, float Turn, float Tilt) AnkleAngles(Quaternion joint)
    {
        var toes = Vector3.Transform(Vector3.UnitZ, joint);
        var pitch = MathF.Asin(Math.Clamp(-toes.Y, -1f, 1f));
        var turn = MathF.Atan2(toes.X, toes.Z);
        var rest = Quaternion.Conjugate(Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch)) * joint;
        if (rest.W < 0f)
            rest = Quaternion.Negate(rest);
        return (pitch, turn, 2f * MathF.Atan2(rest.Z, rest.W));
    }

    /// <summary> Lets a leg go as far as the animation has it, whatever that is, on top of what a leg usually does. </summary>
    public static void AsAnimated(ref LegFrame f)
    {
        ref readonly var was = ref f.Was;
        f.BendMore = MathF.Max(was.Bend - BendMost, 0f);
        f.FlexMore = MathF.Max(was.Flex - FlexLimit(was.Bend), 0f);
        f.BackMore = MathF.Max(-was.Flex - BackMost, 0f);
        f.OutMore = MathF.Max(was.Out - OutLimit(was.Flex), 0f);
        f.InMore = MathF.Max(-was.Out - InMost, 0f);
        (f.RollLow, f.RollHigh) = RollRange(was.Roll);
    }

    /// <summary> Brings angles within what the hip, knee and ankle do. </summary>
    public static void Within(in LegFrame f, ref LegAngles a)
    {
        a.Bend = Math.Clamp(a.Bend, 0f, BendMost + f.BendMore);
        a.Flex = Math.Clamp(a.Flex, -BackMost - f.BackMore, FlexLimit(a.Bend) + f.FlexMore);
        a.Out = Math.Clamp(a.Out, -InMost - f.InMore, OutLimit(a.Flex) + f.OutMore);
        a.Roll = Math.Clamp(a.Roll, f.RollLow, f.RollHigh);
        a.Pitch = Math.Clamp(a.Pitch, -DorsiMost - f.DorsiMore, PlantarMost);
        a.Turn = Math.Clamp(a.Turn, -TurnMost, TurnMost);
        a.Tilt = Math.Clamp(a.Tilt, -TiltMost, TiltMost);
    }

    /// <summary> How far the thigh may turn about itself: so far from the animation's own turn and within what a hip does, and always as far as the animation has it. </summary>
    public static (float Low, float High) RollRange(float was)
        => (MathF.Min(MathF.Max(was - RollFree, -RollInMost), was), MathF.Max(MathF.Min(was + RollFree, RollOutMost), was));

    private static float Low(in LegFrame f, int i) => i switch { 0 => -BackMost - f.BackMore, 1 => -InMost - f.InMore, 2 => f.RollLow, _ => 0f };

    private static float High(in LegFrame f, in LegAngles a, int i)
        => i switch { 0 => FlexLimit(a.Bend) + f.FlexMore, 1 => OutLimit(a.Flex) + f.OutMore, 2 => f.RollHigh, _ => BendMost + f.BendMore };

    /// <summary> How much a miss of the sole's place, its facing and its toes counts, against the thigh turned from the animation's way: a millimetre-scale place, a tenth of a turn for the rest. </summary>
    private const float PlaceSpread = 0.001f, SoleSpread = 0.2f, ToesSpread = 0.5f, RollSpread = 0.8f;

    private static float Between(Vector3 a, Vector3 b) => 2f * MathF.Asin(Math.Min(1f, 0.5f * Vector3.Distance(a, b)));

    private static Vector3 OffLine(Vector3 value, Vector3 line) => value - line * Vector3.Dot(value, line);

    private static Vector3 UnitOr(Vector3 value, Vector3 otherwise) => value.LengthSquared() > 1e-10f ? Vector3.Normalize(value) : otherwise;

    /// <summary> The ankle's angles nearest to the goal's facing that an ankle gets to, for a shin turned by <paramref name="shinTurn"/>; with how far off the sole and toes then face, in radians. </summary>
    private static (float Pitch, float Turn, float Tilt, float SoleOff, float ToesOff) AnkleFor(in LegFrame f, Quaternion shinTurn, in LegGoal goal)
    {
        if (goal.Facing <= 0f || goal.Sole == Vector3.Zero)
            return (f.Was.Pitch, f.Was.Turn, f.Was.Tilt, 0f, 0f);

        var shin = Quaternion.Normalize(shinTurn * f.ShinTurnWas);
        var carried = Vector3.Transform(f.ToesRest, shin * AnkleTurn(f.Was.Pitch, f.Was.Turn, f.Was.Tilt));
        var toes = UnitOr(OffLine(goal.Toes != Vector3.Zero ? goal.Toes : carried, goal.Sole),
            UnitOr(OffLine(Vector3.Transform(f.ToesRest, shin), goal.Sole), UnitOr(OffLine(f.Front, goal.Sole), Vector3.UnitX)));
        var joint = Quaternion.Conjugate(shin) * FrameTurn(f.ToesRest, f.SoleRest, toes, goal.Sole);
        var (pitch, turn, tilt) = AnkleAngles(Quaternion.Normalize(joint));
        pitch = f.Was.Pitch + (Math.Clamp(pitch, -DorsiMost - f.DorsiMore, PlantarMost) - f.Was.Pitch) * goal.Facing;
        turn = f.Was.Turn + (Math.Clamp(turn, -TurnMost, TurnMost) - f.Was.Turn) * goal.Facing;
        tilt = f.Was.Tilt + (Math.Clamp(tilt, -TiltMost, TiltMost) - f.Was.Tilt) * goal.Facing;
        var foot = shin * AnkleTurn(pitch, turn, tilt);
        var soleOff = Between(Vector3.Transform(f.SoleRest, foot), goal.Sole);
        var toesOff = goal.Toes != Vector3.Zero ? Between(Vector3.Transform(f.ToesRest, foot), toes) : 0f;
        return (pitch, turn, tilt, soleOff, toesOff);
    }

    /// <summary> How many points of a leg are kept clear of the other leg. </summary>
    public const int ClearPoints = 11;

    /// <summary> The points kept clear of the other leg (piece 0 the thigh, 1 the knee piece, 2 the shin; how far along it), and how near each may come, as a share of the leg's length: about two legs' thickness there. </summary>
    private static readonly (int Piece, float Along, float Room)[] Clear =
    [
        (0, 0.5f, 0.17f), (0, 0.65f, 0.16f), (0, 0.8f, 0.15f), (0, 1f, 0.13f), (1, 1f, 0.125f),
        (2, 0.17f, 0.12f), (2, 0.33f, 0.115f), (2, 0.5f, 0.11f), (2, 0.67f, 0.105f), (2, 0.83f, 0.1f), (2, 1f, 0.09f),
    ];

    /// <summary> How much going into the other leg counts: far more than a miss of the sole's place, so a leg stops short rather than go through. </summary>
    private const float ClearSpread = 0.00005f;

    private static Vector3 ClearPoint(in LegFrame f, int i, Vector3 thigh, Vector3 piece, Vector3 shin)
    {
        var (part, along, _) = Clear[i];
        var knee = f.Hip + thigh * f.Thigh;
        return part switch
        {
            0 => f.Hip + thigh * (f.Thigh * along),
            1 => knee + piece * (f.Piece * along),
            _ => knee + piece * f.Piece + shin * (f.Shin * along),
        };
    }

    private static float FromOther(in LegFrame f, Vector3 point)
    {
        var nearest = float.MaxValue;
        for (var i = 0; i < 4; i++)
        {
            var (a, b) = (f.Other[i], f.Other[i + 1]);
            var ab = b - a;
            var along = ab.LengthSquared() > 1e-10f ? Math.Clamp(Vector3.Dot(point - a, ab) / ab.LengthSquared(), 0f, 1f) : 0f;
            nearest = MathF.Min(nearest, Vector3.Distance(point, a + ab * along));
        }

        return nearest;
    }

    /// <summary> How far the toes are past the middle of the sole, as a share of how far that is before the ankle. </summary>
    private const float ToesOn = 0.6f;

    /// <summary> Sets the other leg (hip, knee, the knee piece's end, ankle, the middle of its sole; its foot goes on from there to the toes): this leg's points keep about two legs' thickness from it, or as far as the animation has them when that is nearer. </summary>
    public static void SetOther(ref LegFrame f, ReadOnlySpan<Vector3> other)
    {
        for (var i = 0; i < 5; i++)
            f.Other[i] = other[i];
        f.Other[4] += OffLine(other[4] - other[3], UnitOr(other[3] - other[2], Vector3.UnitY)) * ToesOn;
        f.HasOther = true;
        Ways(f, f.Was, out var thigh, out var piece, out var shin, out _);
        var length = f.Thigh + f.Piece + f.Shin;
        for (var i = 0; i < ClearPoints; i++)
            f.Room[i] = MathF.Max(0f, MathF.Min(Clear[i].Room * length, FromOther(f, ClearPoint(f, i, thigh, piece, shin)) - 0.006f * length));
    }

    /// <summary> How many pieces of bodies a leg goes round at the most: its own trunk, and of somebody else trunk, head, and both legs in two each. </summary>
    public const int BodyMost = 7;

    /// <summary> How much going into somebody else's body counts: less than a miss of the sole's place, which stays where it is; only the way the knee goes gives way. </summary>
    private const float BodySpread = 0.004f;

    /// <summary> Sets the pieces of somebody else's body: this leg's points keep about its own thickness from them, or as far as the animation has them when that is nearer. </summary>
    public static void SetBodies(ref LegFrame f, ReadOnlySpan<(Vector3 A, Vector3 B, float Radius)> pieces)
    {
        f.Bodies = Math.Min(pieces.Length, BodyMost);
        if (f.Bodies == 0)
            return;

        Ways(f, f.Was, out var thigh, out var piece, out var shin, out _);
        var length = f.Thigh + f.Piece + f.Shin;
        for (var b = 0; b < f.Bodies; b++)
        {
            var (from, to, radius) = pieces[b];
            (f.BodyEnds[2 * b], f.BodyEnds[2 * b + 1]) = (from, to);
            for (var i = 0; i < ClearPoints; i++)
                f.BodyRoom[b * ClearPoints + i] = MathF.Max(0f, MathF.Min(radius + 0.4f * Clear[i].Room * length, OffPiece(ClearPoint(f, i, thigh, piece, shin), from, to) - 0.006f * length));
        }
    }

    private static float OffPiece(Vector3 point, Vector3 a, Vector3 b)
    {
        var ab = b - a;
        var along = ab.LengthSquared() > 1e-10f ? Math.Clamp(Vector3.Dot(point - a, ab) / ab.LengthSquared(), 0f, 1f) : 0f;
        return Vector3.Distance(point, a + ab * along);
    }

    /// <summary> How far a point of the leg is too near to somebody else's body, at the most. </summary>
    private static float IntoBodies(in LegFrame f, int i, Vector3 point)
    {
        var most = 0f;
        for (var b = 0; b < f.Bodies; b++)
        {
            if (f.BodyRoom[b * ClearPoints + i] is > 0f and var room)
                most = MathF.Max(most, room - OffPiece(point, f.BodyEnds[2 * b], f.BodyEnds[2 * b + 1]));
        }

        return most;
    }

    /// <summary> How far the leg goes into the other one at these angles at the most, in model units. </summary>
    public static float Into(in LegFrame f, in LegAngles a)
    {
        if (!f.HasOther)
            return 0f;

        Ways(f, a, out var thigh, out var piece, out var shin, out _);
        var most = 0f;
        for (var i = 0; i < ClearPoints; i++)
            most = MathF.Max(most, f.Room[i] - FromOther(f, ClearPoint(f, i, thigh, piece, shin)));
        return most;
    }

    /// <summary> Angles near these with the leg out of the other one and the sole where these have it, as near as a few rounds get. </summary>
    public static LegAngles OutOfOther(in LegFrame f, in LegAngles a)
    {
        Span<Vector3> at = stackalloc Vector3[5];
        Points(f, a, at);
        var kept = f;
        (kept.Was.Pitch, kept.Was.Turn, kept.Was.Tilt) = (a.Pitch, a.Turn, a.Tilt);
        var found = Solve(kept, new LegGoal { SoleAt = at[4] }, a, 4).Angles;
        (found.Pitch, found.Turn, found.Tilt) = (a.Pitch, a.Turn, a.Tilt);
        return found;
    }

    /// <summary> How a leg is tried round the other one: so much further out to its own side, so much further up, in degrees; and how far the knee is bent then (none: as much as at either end). </summary>
    private static readonly float[] RoundOut = [0f, 8f, 16f, 26f, 36f], RoundUp = [0f, 20f, 40f], RoundBend = [-1f, 45f, 12f];

    /// <summary> Where a leg goes next on its way to <paramref name="to"/>: straight there where the other leg is not between, going no <paramref name="deeper"/> into it anywhere; else by up to
    /// two places first: forward on its own side and then over, to its side before that, or up on its own side and across from there. The way it is on is kept while it is good. </summary>
    /// <param name="search"> Whether a new way is looked for when that one is not. </param>
    /// <param name="blocked"> The other leg is between and there is no way round that was found. </param>
    public static LegAngles WayRound(in LegFrame f, in LegAngles from, in LegAngles to, float deeper, ref LegWay way, bool search, out bool blocked)
    {
        blocked = false;
        if (!f.HasOther || !Clears(f, to, deeper) || Free(f, from, to, deeper))
        {
            way = default;
            return to;
        }

        if (way.Count == 2 && Far(from, way.First) < 2f * Degree)
            way = new LegWay { First = way.Then, Count = 1 };
        if (way.Count > 0 && Free(f, from, way.First, deeper) && Free(f, way.Count == 1 ? way.First : way.Then, to, deeper) && (way.Count == 1 || Free(f, way.First, way.Then, deeper)))
            return way.First;

        way = default;
        blocked = !search || !Find(f, from, to, deeper, ref way);
        return blocked ? to : way.First;
    }

    private static bool Find(in LegFrame f, in LegAngles from, in LegAngles to, float deeper, ref LegWay way)
    {
        var low = MathF.Min(SoleHigh(f, from), SoleHigh(f, to));
        var (side, up, bent) = (MathF.Max(from.Out, to.Out), MathF.Max(from.Flex, to.Flex), MathF.Max(from.Bend, to.Bend));

        // The thigh turned about itself half way between the two ends, else as the animation has it: with both ends across the other leg only that gets out from under it.
        foreach (var roll in (ReadOnlySpan<float>)[0.5f * (from.Roll + to.Roll), f.Was.Roll])
        foreach (var aside in RoundOut)
        foreach (var lift in RoundUp)
        foreach (var knee in RoundBend)
        {
            var (flex, bend) = (lift > 0f ? up + lift * Degree : to.Flex, knee < 0f ? bent + lift * Degree : knee * Degree);
            var over = Place(f, from, to, flex, side + aside * Degree, roll, bend, low);
            if (!Clears(f, over, deeper))
                continue;

            var there = Free(f, from, over, deeper);
            if (Free(f, over, to, deeper))
            {
                if (there)
                {
                    way = new LegWay { First = over, Count = 1 };
                    return true;
                }

                var first = Place(f, from, to, from.Flex, side + aside * Degree, roll, bend, low);
                if (Free(f, first, over, deeper) && Free(f, from, first, deeper))
                {
                    way = new LegWay { First = first, Then = over, Count = 2 };
                    return true;
                }
            }
            else if (there)
            {
                var across = Place(f, from, to, flex, to.Out, to.Roll, bend, low);
                if (Free(f, across, to, deeper) && Free(f, over, across, deeper))
                {
                    way = new LegWay { First = over, Then = across, Count = 2 };
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary> Angles on the way between two others: the thigh so far forward, out and turned about itself, and the knee bent so far or as much more as keeps the sole no lower than
    /// <paramref name="low"/>. </summary>
    private static LegAngles Place(in LegFrame f, in LegAngles from, in LegAngles to, float flex, float side, float roll, float bend, float low)
    {
        var a = LegAngles.Mix(from, to, 0.5f, 0.5f);
        (a.Flex, a.Out, a.Roll, a.Bend) = (flex, side, roll, bend);
        Within(f, ref a);
        for (var i = 0; i < 6 && SoleHigh(f, a) < low; i++)
        {
            a.Bend += 12f * Degree;
            Within(f, ref a);
        }

        return a;
    }

    /// <summary> How high the middle of the sole is at these angles, in the body's model space. </summary>
    private static float SoleHigh(in LegFrame f, in LegAngles a)
    {
        Span<Vector3> at = stackalloc Vector3[5];
        Points(f, a, at);
        return at[4].Y;
    }

    /// <summary> True when a leg going evenly from one set of angles to another gets nowhere deeper into the other leg than so much. </summary>
    private static bool Free(in LegFrame f, in LegAngles from, in LegAngles to, float deeper)
    {
        var steps = Math.Clamp((int)MathF.Ceiling(Far(from, to) / (5f * Degree)), 1, 24);
        for (var i = steps; i > 0; i--)
        {
            if (!Clears(f, LegAngles.Mix(from, to, (float)i / steps, 0f), deeper))
                return false;
        }

        return true;
    }

    /// <summary> How far two sets of angles are from each other at the hip and the knee: the most any one of them differs, in radians. </summary>
    private static float Far(in LegAngles a, in LegAngles b)
    {
        var most = 0f;
        for (var i = 0; i < 4; i++)
            most = MathF.Max(most, MathF.Abs(b[i] - a[i]));
        return most;
    }

    /// <summary> True when a leg at these angles is nowhere deeper in the other one than so much. </summary>
    private static bool Clears(in LegFrame f, in LegAngles a, float deeper)
    {
        Ways(f, a, out var thigh, out var piece, out var shin, out _);
        for (var i = 0; i < ClearPoints; i++)
        {
            if (f.Room[i] - FromOther(f, ClearPoint(f, i, thigh, piece, shin)) > deeper)
                return false;
        }

        return true;
    }

    /// <summary> Where a leg's hip, knee, knee piece's end, ankle and the middle of its sole are at these angles. </summary>
    public static void Points(in LegFrame f, in LegAngles a, Span<Vector3> at)
    {
        Turns(f, a, out _, out _, out _, out var foot);
        Ways(f, a, out var thigh, out var piece, out var shin, out _);
        at[0] = f.Hip;
        at[1] = f.Hip + thigh * f.Thigh;
        at[2] = at[1] + piece * f.Piece;
        at[3] = at[2] + shin * f.Shin;
        at[4] = at[3] + Vector3.Transform(f.InFoot, foot);
    }

    private const int MissesAlone = 6 + ClearPoints, MissesMost = MissesAlone + ClearPoints;

    /// <summary> How far off the goal the leg is at these angles, each miss over how much it counts; and the angles with the ankle's own. </summary>
    private static LegAngles Miss(in LegFrame f, in LegGoal goal, LegAngles a, Span<float> miss)
    {
        Ways(f, a, out var thigh, out var piece, out var shin, out var axis);
        var shinTurn = FrameTurn(f.ShinWas, f.AxisWas, shin, axis);
        var ankle = AnkleFor(f, shinTurn, goal);
        (a.Pitch, a.Turn, a.Tilt) = (ankle.Pitch, ankle.Turn, ankle.Tilt);
        var sole = f.Hip + thigh * f.Thigh + piece * f.Piece + shin * f.Shin + Vector3.Transform(f.InFoot, FootTurn(f, shinTurn, a));
        var off = (sole - goal.SoleAt) / PlaceSpread;
        (miss[0], miss[1], miss[2]) = (off.X, off.Y, off.Z);
        miss[3] = (a.Roll - Math.Clamp(f.Was.Roll, f.RollLow, f.RollHigh)) / RollSpread;
        miss[4] = ankle.SoleOff * goal.Facing / SoleSpread;
        miss[5] = ankle.ToesOff * goal.Facing / ToesSpread;
        for (var i = 0; i < ClearPoints; i++)
        {
            var point = ClearPoint(f, i, thigh, piece, shin);
            miss[6 + i] = f.HasOther ? MathF.Max(0f, f.Room[i] - FromOther(f, point)) / ClearSpread : 0f;
            if (miss.Length > MissesAlone)
                miss[MissesAlone + i] = IntoBodies(f, i, point) / BodySpread;
        }

        return a;
    }

    private static float Squared(ReadOnlySpan<float> miss)
    {
        var sum = 0f;
        foreach (var m in miss)
            sum += m * m;
        return sum;
    }

    /// <summary> A leg's angles for a goal: the nearest the leg gets to it within what its joints do, from <paramref name="start"/>; with how far the sole stays from its place (model units, and as far again as the leg goes into the other one at the most) and how far off the goal the leg is in all. </summary>
    public static (LegAngles Angles, float Short, float Cost) Solve(in LegFrame f, in LegGoal goal, LegAngles start, int rounds)
    {
        var misses = f.Bodies > 0 ? MissesMost : MissesAlone;
        Span<float> miss = stackalloc float[misses], tried = stackalloc float[misses], jacobian = stackalloc float[misses * 4];
        Span<double> normal = stackalloc double[16], gradient = stackalloc double[4], step = stackalloc double[4];
        Span<bool> free = stackalloc bool[4];
        Within(f, ref start);
        var at = start;
        var full = Miss(f, goal, at, miss);
        var cost = Squared(miss);
        var damping = 1e-2;
        for (var round = 0; round < rounds; round++)
        {
            for (var k = 0; k < 4; k++)
            {
                var h = at[k] + 1e-3f > High(f, at, k) ? -1e-3f : 1e-3f;
                var moved = at;
                moved[k] += h;
                Miss(f, goal, moved, tried);
                for (var m = 0; m < misses; m++)
                    jacobian[m * 4 + k] = (tried[m] - miss[m]) / h;
            }

            for (var i = 0; i < 4; i++)
            {
                double g = 0;
                for (var m = 0; m < misses; m++)
                    g += jacobian[m * 4 + i] * miss[m];
                gradient[i] = g;
                for (var j = 0; j < 4; j++)
                {
                    double sum = 0;
                    for (var m = 0; m < misses; m++)
                        sum += jacobian[m * 4 + i] * jacobian[m * 4 + j];
                    normal[i * 4 + j] = sum;
                }

                free[i] = !(at[i] <= Low(f, i) + 1e-5f && gradient[i] > 0) && !(at[i] >= High(f, at, i) - 1e-5f && gradient[i] < 0);
            }

            var better = false;
            for (var attempt = 0; attempt < 5 && !better; attempt++)
            {
                if (!Step(normal, gradient, free, damping, step))
                {
                    damping *= 10;
                    continue;
                }

                var next = at;
                for (var k = 0; k < 4; k++)
                    next[k] += (float)step[k];
                Within(f, ref next);
                var nextFull = Miss(f, goal, next, tried);
                var nextCost = Squared(tried);
                if (nextCost < cost && float.IsFinite(nextCost))
                {
                    (at, full, cost, better) = (next, nextFull, nextCost, true);
                    tried.CopyTo(miss);
                    damping = Math.Max(damping * 0.3, 1e-7);
                }
                else
                {
                    damping *= 6;
                }
            }

            if (!better)
                break;
        }

        var into = 0f;
        for (var i = 0; i < ClearPoints; i++)
            into = MathF.Max(into, miss[6 + i] * ClearSpread);
        return (full, MathF.Sqrt(miss[0] * miss[0] + miss[1] * miss[1] + miss[2] * miss[2]) * PlaceSpread + into, cost);
    }

    /// <summary> Solves (normal + damping) step = -gradient for the free angles, leaving the others. </summary>
    private static bool Step(ReadOnlySpan<double> normal, ReadOnlySpan<double> gradient, ReadOnlySpan<bool> free, double damping, Span<double> step)
    {
        Span<double> m = stackalloc double[20];
        for (var i = 0; i < 4; i++)
        {
            for (var j = 0; j < 4; j++)
                m[i * 5 + j] = free[i] && free[j] ? normal[i * 4 + j] : 0;
            m[i * 5 + i] = free[i] ? normal[i * 4 + i] * (1 + damping) + 1e-6 : 1;
            m[i * 5 + 4] = free[i] ? -gradient[i] : 0;
        }

        for (var c = 0; c < 4; c++)
        {
            var pivot = c;
            for (var r = c + 1; r < 4; r++)
            {
                if (Math.Abs(m[r * 5 + c]) > Math.Abs(m[pivot * 5 + c]))
                    pivot = r;
            }

            if (Math.Abs(m[pivot * 5 + c]) < 1e-12)
                return false;
            if (pivot != c)
            {
                for (var j = 0; j < 5; j++)
                    (m[c * 5 + j], m[pivot * 5 + j]) = (m[pivot * 5 + j], m[c * 5 + j]);
            }

            for (var r = 0; r < 4; r++)
            {
                if (r == c)
                    continue;
                var factor = m[r * 5 + c] / m[c * 5 + c];
                for (var j = c; j < 5; j++)
                    m[r * 5 + j] -= factor * m[c * 5 + j];
            }
        }

        for (var i = 0; i < 4; i++)
            step[i] = m[i * 5 + 4] / m[i * 5 + i];
        return true;
    }

    /// <summary> Where a solve starts from besides the animation's own pose: hip forward, out to the side and the knee's bend, in degrees. </summary>
    private static readonly (float Flex, float Out, float Bend)[] Starts =
    [
        (20f, 15f, 30f), (55f, 25f, 70f), (90f, 30f, 100f), (115f, 35f, 135f), (5f, 40f, 10f), (-10f, 5f, 60f), (75f, -15f, 40f),
    ];

    /// <summary> As <see cref="Solve"/>, from the animation's pose and a few others, keeping the best. </summary>
    public static (LegAngles Angles, float Short, float Cost) Nearest(in LegFrame f, in LegGoal goal, int rounds = 12)
    {
        var best = Solve(f, goal, f.Was, rounds);
        var roll = Math.Clamp(f.Was.Roll, f.RollLow, f.RollHigh);
        foreach (var (flex, side, bend) in Starts)
        {
            var tried = Solve(f, goal, new LegAngles(flex * Degree, side * Degree, roll, bend * Degree, f.Was.Pitch, f.Was.Turn, f.Was.Tilt), rounds);
            if (tried.Short < best.Short - 0.002f || (tried.Short < best.Short + 0.002f && tried.Cost < best.Cost))
                best = tried;
        }

        return best;
    }

    private static float Angle(Quaternion a, Quaternion b) => 2f * MathF.Acos(Math.Min(1f, MathF.Abs(Quaternion.Dot(a, b))));

    /// <summary> How far any piece of the leg turns between two sets of angles, in radians. </summary>
    public static float Turned(in LegFrame f, in LegAngles a, in LegAngles b)
    {
        Turns(f, a, out var thigh, out var piece, out var shin, out var foot);
        return Turned(f, thigh, piece, shin, foot, b);
    }

    private static float Turned(in LegFrame f, Quaternion thigh, Quaternion piece, Quaternion shin, Quaternion foot, in LegAngles b)
    {
        Turns(f, b, out var thighB, out var pieceB, out var shinB, out var footB);
        return MathF.Max(MathF.Max(Angle(thigh, thighB), Angle(piece, pieceB)), MathF.Max(Angle(shin, shinB), Angle(foot, footB)));
    }

    /// <summary> As far from <paramref name="from"/> toward <paramref name="to"/> as no piece turns more than <paramref name="most"/> radians, from the pieces as the angles have them or, <paramref name="fromAnimation"/>, as the animation has them. </summary>
    public static LegAngles Toward(in LegFrame f, in LegAngles from, in LegAngles to, float most, bool fromAnimation = false)
    {
        var (thigh, piece, shin, foot) = (Quaternion.Identity, Quaternion.Identity, Quaternion.Identity, Quaternion.Identity);
        if (!fromAnimation)
            Turns(f, from, out thigh, out piece, out shin, out foot);
        if (Turned(f, thigh, piece, shin, foot, to) <= most)
            return to;

        var (low, high) = (0f, 1f);
        for (var i = 0; i < 12; i++)
        {
            var share = 0.5f * (low + high);
            if (Turned(f, thigh, piece, shin, foot, LegAngles.Mix(from, to, share, share)) <= most)
                low = share;
            else
                high = share;
        }

        return LegAngles.Mix(from, to, low, low);
    }
}
