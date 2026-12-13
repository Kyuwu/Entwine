using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Entwine.Deform;

internal sealed partial class SpotState
{
    /// <summary> A place along a plug's chain (see <see cref="PartTemplates.Shaft"/>), read from the chain each frame. </summary>
    public bool IsShaft => Facts.Shaft;

    /// <summary> As many points as a shaft has at the most: one per chain bone and the tip past the last. </summary>
    public const int ShaftMost = PlugSolver.MaxBones + 1;

    /// <summary> For a shaft, this frame: the points along its middle line, base first and the tip last, in the world. </summary>
    public readonly Vector3[] ShaftWorld = new Vector3[ShaftMost];
    public readonly float[] ShaftAt = new float[ShaftMost], ShaftRadius = new float[ShaftMost];
    public int ShaftCount;

    /// <summary> How long the shaft is, base to tip, and how much of that from the base is outside any socket, in metres. </summary>
    public float ShaftLength, ShaftOutside;

    /// <summary> The plug it lies along this frame, if any. </summary>
    public PlugState? ShaftPlug;
}

internal sealed partial class ActRun
{
    /// <summary> For a hand on a shaft: the side of it the palm is on, in the shaft's own body's model space, turned softly as either body moves. </summary>
    public Vector3 ShaftSide;

    /// <summary> The other hand of the same body on the same shaft this frame, if any: the two take it one behind the other. </summary>
    public ActRun? ShaftMate;

    /// <summary> Which of the two this hand is, once settled: -1 the one nearer the base, 1 the one nearer the tip, 0 alone. </summary>
    public int ShaftLane;
    public float ShaftLaneNow, ShaftLaneVelocity;

    /// <summary> How far apart the two hands' middles are along the shaft, in metres. </summary>
    public float ShaftSpacing;

    /// <summary> Where along the shaft the middle between the two hands (or the one hand) may be, in metres from the base, eased: a stroke goes from the first to the second. </summary>
    public float ShaftLow, ShaftHigh, ShaftLowVelocity, ShaftHighVelocity, ShaftHandLow, ShaftHandHigh;
    public bool ShaftRangeSet;

    /// <summary> The hand's stretch stops short of where it would end: on its own body, where its arm does not get further without leaning over. </summary>
    public bool ShaftShort;

    /// <summary> For a hold: where that middle is just now, following where it is asked to be softly; and how fast it moves, metres a second. </summary>
    public float ShaftHoldAt, ShaftHoldVelocity;
    public bool ShaftHoldSet;

    /// <summary> Where along the shaft the palm is this frame, in metres from the base. </summary>
    public float ShaftS;

    /// <summary> How far the hand is held out from the shaft beyond where it would lie, in metres, eased: as far as its palm went into it, where the wrist could not turn it flat. </summary>
    public float ShaftPush, ShaftPushVelocity;

    /// <summary> How far the hand is put along the shaft from where it is asked to be, in metres, so that its palm ends up there where the wrist could not turn the hand as asked. </summary>
    public float ShaftSlide;

    /// <summary> How much further from the entrance of a socket the shaft is in the hand keeps, in metres: as far as its fingers, lying aslant, went past it. </summary>
    public float ShaftEntranceMore, ShaftEntranceVelocity;

    /// <summary> For a pet on a shaft: the strokes it goes through, worked out once as it begins stroking (see LinkEngine.ShaftStrokes). </summary>
    public ShaftStroke[]? ShaftPlan;

    /// <summary> For two hands on a shaft: how much further apart they are just now than side by side, in metres, as the one nearer the tip plays there while the other keeps the base. </summary>
    public float ShaftSpread, ShaftTipWeight;

    /// <summary> How far the palm is turned round the shaft just now, from its side, in radians: a twist round the tip. </summary>
    public float ShaftTwist;
}

/// <summary> A point on a shaft's middle line: where it is, which way the line runs there (base to tip, unit length), and how thick it is there as a radius. </summary>
internal readonly record struct ShaftPoint(Vector3 At, Vector3 Way, float Radius);

/// <summary> One stroke of a pet on a shaft: from one point of the stretch to another, 0 at the base end and 1 at the tip end, taking <see cref="Length"/> strokes' time. </summary>
internal readonly record struct ShaftStroke(float From, float To, float Length, float Twist = 0f, bool Tip = false);

/// <summary> Pure arithmetic on a line of points with a thickness at each: no game, no window. </summary>
internal static class ShaftLine
{
    /// <summary> The point <paramref name="s"/> along the line from its first point (brought within it). </summary>
    public static ShaftPoint Sample(ReadOnlySpan<Vector3> points, ReadOnlySpan<float> at, ReadOnlySpan<float> radius, float s)
    {
        var n = points.Length;
        if (n == 0)
            return new ShaftPoint(Vector3.Zero, Vector3.UnitZ, 0f);
        if (n == 1)
            return new ShaftPoint(points[0], Vector3.UnitZ, radius[0]);

        s = Math.Clamp(float.IsFinite(s) ? s : 0f, 0f, at[n - 1]);
        var i = 0;
        while (i < n - 2 && s > at[i + 1])
            i++;

        var piece = at[i + 1] - at[i];
        var f = piece > 1e-6f ? Math.Clamp((s - at[i]) / piece, 0f, 1f) : 0f;
        var point = Vector3.Lerp(points[i], points[i + 1], f);
        var way = Vector3.Lerp(JointWay(points, i), JointWay(points, i + 1), f);
        way = way.LengthSquared() > 1e-10f ? Vector3.Normalize(way) : Way(points, i);
        return new ShaftPoint(point, way, radius[i] + (radius[i + 1] - radius[i]) * f);
    }

    /// <summary> How far along the line the point on it nearest to <paramref name="point"/> is, and how far off that is. </summary>
    public static float Nearest(ReadOnlySpan<Vector3> points, ReadOnlySpan<float> at, Vector3 point, out float distance)
    {
        distance = float.MaxValue;
        var best = 0f;
        for (var i = 0; i + 1 < points.Length; i++)
        {
            var (a, b) = (points[i], points[i + 1]);
            var ab = b - a;
            var length = ab.LengthSquared();
            var t = length > 1e-12f ? Math.Clamp(Vector3.Dot(point - a, ab) / length, 0f, 1f) : 0f;
            var d = Vector3.Distance(point, a + ab * t);
            if (d < distance)
                (distance, best) = (d, at[i] + (at[i + 1] - at[i]) * t);
        }

        return best;
    }

    /// <summary> The way one piece of the line runs, unit length. </summary>
    private static Vector3 Way(ReadOnlySpan<Vector3> points, int piece)
    {
        var d = points[Math.Min(piece + 1, points.Length - 1)] - points[Math.Max(Math.Min(piece, points.Length - 2), 0)];
        return d.LengthSquared() > 1e-12f ? Vector3.Normalize(d) : Vector3.UnitZ;
    }

    /// <summary> The way the line runs at a point of it: halfway between the pieces on either side. </summary>
    private static Vector3 JointWay(ReadOnlySpan<Vector3> points, int index)
    {
        var before = index > 0 ? Way(points, index - 1) : Way(points, 0);
        var after = index < points.Length - 1 ? Way(points, index) : Way(points, points.Length - 2);
        var way = before + after;
        return way.LengthSquared() > 1e-8f ? Vector3.Normalize(way) : after;
    }
}

/// <summary> A shaft as the fingers round it find it: round pieces from point to point of its middle line, as thick as it is there, bent as it is. </summary>
internal struct ShaftSurface : IGripSurface
{
    /// <summary> The points of the middle line, and how thick the shaft is at each as a radius (the fourth number). </summary>
    public ShaftPoints Points;
    public int Count;

    public static ShaftSurface Of(SpotState spot, PoseEditor editor)
    {
        var surface = new ShaftSurface { Count = Math.Min(spot.ShaftCount, ShaftPoints.Length) };
        var perWorld = 1f / MathF.Max(editor.WorldPerModel, 1e-4f);
        for (var i = 0; i < surface.Count; i++)
            surface.Points[i] = new Vector4(editor.ToModel(spot.ShaftWorld[i]), spot.ShaftRadius[i] * perWorld);
        return surface;
    }

    public readonly float Distance(Vector3 point)
    {
        var best = float.MaxValue;
        for (var i = 0; i + 1 < Count; i++)
        {
            var (a, b) = (Points[i], Points[i + 1]);
            var (from, to) = (new Vector3(a.X, a.Y, a.Z), new Vector3(b.X, b.Y, b.Z));
            var ab = to - from;
            var length = ab.LengthSquared();
            var t = length > 1e-12f ? Math.Clamp(Vector3.Dot(point - from, ab) / length, 0f, 1f) : 0f;
            best = MathF.Min(best, Vector3.Distance(point, from + ab * t) - (a.W + (b.W - a.W) * t));
        }

        return best;
    }
}

/// <summary> Room for a shaft's points: see <see cref="ShaftSurface"/>. </summary>
[InlineArray(Length)]
internal struct ShaftPoints
{
    public const int Length = SpotState.ShaftMost;
    private Vector4 first;
}

/// <summary> How a shaft gives under a hand: a little toward it, bent along the whole chain, the tip trailing. </summary>
internal static class ShaftParts
{
    private static readonly Dictionary<string, SoftPart> Made = new();

    /// <summary> The soft part for a chain of these bones, base first: made once for each chain. </summary>
    public static SoftPart Of(string[] bones)
    {
        var key = string.Join(',', bones);
        lock (Made)
        {
            if (!Made.TryGetValue(key, out var part))
            {
                if (Made.Count > 16)
                    Made.Clear();
                Made[key] = part = new SoftPart
                {
                    Bones = bones, Chain = true, Hertz = 2.6f, Damping = 0.6f, MostOffset = 0f, MostTurn = LinkEngine.ShaftBend,
                    ImpactTurn = LinkEngine.ShaftBend, Lever = 0.12f,
                };
            }

            return part;
        }
    }
}

internal sealed partial class LinkEngine
{
    /// <summary> How thick a shaft is taken to be on a body of usual size with its chain bones at their usual size, as a radius in metres. </summary>
    public const float ShaftRadiusUsual = 0.018f, ShaftRadiusShare = 0.11f;

    /// <summary> How far the edge of a hand on a shaft stays from the body at its base, and from the entrance of a socket it is in, in metres. </summary>
    public const float ShaftBaseGap = 0.012f, ShaftEntranceGap = 0.01f;

    /// <summary> How far short of the tip a hand goes, as a share of the hand's width counted from the middle of the palm. </summary>
    public const float ShaftTipShare = 0.05f, ShaftHoldTipShare = 0.3f;

    /// <summary> How far a palm on a shaft stays off its skin, in metres: it is never pressed in. </summary>
    public const float ShaftClear = 0.003f;

    /// <summary> Between two hands on one shaft, as well as their widths, in metres: room for the thumb of the one nearer the tip, which lies along the shaft toward the other. </summary>
    public const float ShaftHandsGap = 0.01f, ShaftTravelTwo = 0.01f;

    /// <summary> How far a shaft bends toward a hand on it at the most, in degrees, along the whole chain. </summary>
    public const float ShaftBend = 5f;

    /// <summary> How long a hand on a shaft takes to go over to its place behind or in front of the other, and to a new stretch to stroke, and to turn to another side of it, in seconds. </summary>
    private const float ShaftLaneTime = 0.3f, ShaftRangeTime = 0.25f, ShaftSideTime = 0.2f;

    /// <summary> How quickly a hand holding a shaft follows where it is asked to be along it, in seconds: the user's own after the mouse, a pair's after what their plugin says. </summary>
    private const float ShaftHoldTime = 0.08f, ShaftHoldTimeFar = 0.2f;

    private readonly List<(HandState Hand, ActRun Act)> shaftActs = new();

    /// <summary> Where a shaft is this frame: along the first penis plug of its body that is on and found, as its chain is in the pose right now, out to the tip. </summary>
    internal static PlugState? PenisOf(Member owner, out bool onBody)
    {
        onBody = false;
        foreach (var candidate in owner.Plugs)
        {
            if (candidate.Setup.Template is not (PartTemplates.Plug or PartTemplates.SoftPlug))
                continue;

            onBody |= !candidate.NotOnBody;
            if (candidate.Setup.Enabled && candidate.Found && candidate.Count >= 2)
                return candidate;
        }

        return null;
    }

    private static void ReadShaft(SpotState spot, PoseEditor editor, bool afterPlugs)
    {
        spot.LineWorld = Vector3.Zero;
        (spot.Round, spot.Dome, spot.Rise) = (0f, 0f, 0f);
        var plug = PenisOf(spot.Owner, out var onBody);
        spot.ShaftPlug = plug;
        if (plug == null)
        {
            spot.ShaftCount = 0;
            spot.NotOnBody = !onBody;
            spot.Problem = onBody ? "the penis is off" : "not on this body";
            return;
        }

        var n = plug.Count;
        var world = editor.WorldPerModel;
        Span<Vector3> model = stackalloc Vector3[SpotState.ShaftMost];
        Span<Vector3> scale = stackalloc Vector3[SpotState.ShaftMost];
        Span<Quaternion> turned = stackalloc Quaternion[SpotState.ShaftMost];
        Span<float> girth = stackalloc float[SpotState.ShaftMost];
        for (var i = 0; i < n; i++)
        {
            if (!editor.TryGet(plug.Chain[i], out var bone))
            {
                spot.ShaftCount = 0;
                spot.Problem = "pose not ready";
                return;
            }

            (model[i], scale[i], turned[i]) = (bone.Pos, bone.Scale, bone.Rot);
        }

        var lengthwise = 1f;
        for (var i = 0; i < n; i++)
        {
            var along = i + 1 < n ? model[i + 1] - model[i] : model[i] - model[i - 1];
            var axis = DeformMath.DominantAxis(Vector3.Transform(along, Quaternion.Conjugate(turned[i])));
            var across = axis switch
            {
                0 => 0.5f * (MathF.Abs(scale[i].Y) + MathF.Abs(scale[i].Z)),
                1 => 0.5f * (MathF.Abs(scale[i].X) + MathF.Abs(scale[i].Z)),
                _ => 0.5f * (MathF.Abs(scale[i].X) + MathF.Abs(scale[i].Y)),
            };

            if (i == n - 1)
                lengthwise = MathF.Abs(axis switch { 0 => scale[i].X, 1 => scale[i].Y, _ => scale[i].Z });

            if (plug.ThinnedNow && plug.Thinned[i] > 1e-3f)
                across /= plug.Thinned[i];
            girth[i] = float.IsFinite(across) ? Math.Clamp(across, 0.2f, 5f) : 1f;
        }

        var count = n;
        var measured = spot.Owner.Surface;
        var tip = MathF.Max(plug.Setup.TipLength, 0f);
        var last = model[n - 1] - model[n - 2];
        var skinEnd = measured != null && plug.Names.Length == n && plug.Names[n - 1] == SurfaceRules.ShaftChain[^1] && float.IsFinite(lengthwise)
            ? measured.ShaftTip * Math.Clamp(lengthwise, 0.2f, 5f) : 0f;
        if (skinEnd > 1e-3f && last.LengthSquared() > 1e-10f)
        {
            model[n] = model[n - 1] + Vector3.Normalize(last) * skinEnd;
            girth[n] = girth[n - 1];
            count = n + 1;
        }
        else if (tip > 1e-3f)
        {
            skinEnd = 0f;
            model[n] = model[n - 1] + last * tip;
            girth[n] = girth[n - 1];
            count = n + 1;
        }

        var length = 0f;
        for (var i = 0; i < count; i++)
        {
            spot.ShaftWorld[i] = editor.ToWorld(model[i]);
            if (i > 0)
                length += Vector3.Distance(spot.ShaftWorld[i], spot.ShaftWorld[i - 1]);
            spot.ShaftAt[i] = length;
        }

        if (!(length > 0.01f) || !float.IsFinite(length))
        {
            spot.ShaftCount = 0;
            spot.Problem = "pose not ready";
            return;
        }

        var usual = MathF.Max(ShaftRadiusUsual * world, ShaftRadiusShare * (plug.Solved && plug.Short < 1f ? MathF.Max(length, plug.Length) : length));
        for (var i = 0; i < count; i++)
        {
            var name = i < plug.Names.Length ? plug.Names[i] : plug.Names.Length > 0 ? plug.Names[^1] : string.Empty;
            spot.ShaftRadius[i] = measured != null && name.Length > 0 && measured.TryShaft(name, out var round)
                ? Math.Clamp((i == n && skinEnd > 1e-3f && measured.ShaftTipRound > 0f ? measured.ShaftTipRound : round) * world * girth[i], 0.004f, 0.1f)
                : Math.Clamp(usual * girth[i], 0.004f, 0.08f);
        }

        spot.ShaftCount = count;
        var was = spot.ShaftLength;
        spot.ShaftLength = length;

        if (afterPlugs || was <= 0f)
        {
            var outside = length;
            if (plug.Target is { Found: true } socket && plug.Solved && plug.Depth > 0.002f && plug.Weight > 0.05f)
                outside = ShaftLine.Nearest(spot.ShaftWorld.AsSpan(0, count), spot.ShaftAt.AsSpan(0, count), socket.WorldPos, out _);
            spot.ShaftOutside = Math.Clamp(outside, 0f, length);
        }
        else
        {
            spot.ShaftOutside = Math.Clamp(spot.ShaftOutside, 0f, length);
        }

        var middle = ShaftAt(spot, MathF.Min(length, spot.ShaftOutside) * 0.5f);
        var side = UpSide(editor, middle.Way);
        spot.AnchorWorld = middle.At;
        spot.WorldOut = side;
        spot.WorldPos = middle.At + side * middle.Radius;
        spot.LineWorld = middle.Way;
        spot.FrameRot = editor.RootRotation;
        spot.Scale = world;
        spot.Found = float.IsFinite(spot.WorldPos.X + spot.WorldPos.Y + spot.WorldPos.Z);
        spot.Problem = spot.Found ? string.Empty : "pose not ready";
    }

    /// <summary> The body's up, at a right angle to a way; its front where the way runs up or down. </summary>
    private static Vector3 UpSide(PoseEditor editor, Vector3 way)
    {
        var up = editor.DirectionToWorld(Vector3.UnitY);
        var side = up - way * Vector3.Dot(up, way);
        if (side.LengthSquared() < 0.04f)
        {
            var front = editor.DirectionToWorld(Vector3.UnitZ);
            side = front - way * Vector3.Dot(front, way);
        }

        return side.LengthSquared() > 1e-8f ? Vector3.Normalize(side) : up;
    }

    /// <summary> Once the plugs have been bent this frame: every shaft is read again, so a hand on one goes by the chain as it is now. </summary>
    private static void RereadShafts(List<Member> members)
    {
        foreach (var member in members)
        {
            foreach (var spot in member.Spots)
            {
                if (spot.IsShaft && spot.Found && member.Editor is { Ready: true } editor)
                    ReadShaft(spot, editor, afterPlugs: true);
            }
        }
    }

    /// <summary> The point on a shaft's middle line <paramref name="s"/> metres from its base. </summary>
    internal static ShaftPoint ShaftAt(SpotState spot, float s)
    {
        var n = spot.ShaftCount;
        return n == 0 ? new ShaftPoint(spot.AnchorWorld, spot.LineWorld, 0f) : ShaftLine.Sample(spot.ShaftWorld.AsSpan(0, n), spot.ShaftAt.AsSpan(0, n), spot.ShaftRadius.AsSpan(0, n), s);
    }

    /// <summary> How far from the base the point of a shaft's middle line nearest to a point is, in metres. </summary>
    internal static float ShaftNearest(SpotState spot, Vector3 point)
    {
        var n = spot.ShaftCount;
        return n < 2 ? 0f : ShaftLine.Nearest(spot.ShaftWorld.AsSpan(0, n), spot.ShaftAt.AsSpan(0, n), point, out _);
    }

    /// <summary> How wide a hand is across the palm, in metres: from the index finger's knuckle to the little finger's, and a finger's thickness either side. </summary>
    internal static float HandWidth(HandState hand)
    {
        if (hand.Foot)
            return FootWidth(hand);

        var palm = MathF.Max(hand.PalmLength, 0.03f);
        if (hand.Owner.Editor is not { } editor || hand.FingerJoints[HandState.Index] == 0 || hand.FingerJoints[HandState.Little] == 0
            || !editor.TryGet(hand.Fingers[HandState.Index * 3], out var index) || !editor.TryGet(hand.Fingers[HandState.Little * 3], out var little))
            return palm * 0.85f;

        var span = Vector3.Distance(index.Pos, little.Pos) * editor.WorldPerModel * 1.3f;
        return float.IsFinite(span) ? Math.Clamp(span, palm * 0.6f, palm * 1.1f) : palm * 0.85f;
    }

    /// <summary> Where along a shaft the middle of a palm this wide may be, in metres from the base. </summary>
    internal static (float Low, float High) ShaftRange(SpotState spot, float width, float tipShare = ShaftHoldTipShare)
    {
        var low = width * 0.6f + ShaftBaseGap;
        var inside = spot.ShaftOutside < spot.ShaftLength - 1e-3f;
        var high = inside ? spot.ShaftOutside - ShaftEntranceGap - width * 0.85f : spot.ShaftLength - width * tipShare;
        return (low, high);
    }

    /// <summary> The point of a shaft's skin <paramref name="s"/> metres from its base on the side toward a hand's shoulder. </summary>
    internal static Vector3 ShaftNearSide(HandState hand, SpotState spot, float s)
    {
        var here = ShaftAt(spot, s);
        var toward = hand.ShoulderPlain - here.At;
        toward -= here.Way * Vector3.Dot(toward, here.Way);
        return toward.LengthSquared() > 1e-8f ? here.At + Vector3.Normalize(toward) * here.Radius : here.At;
    }

    /// <summary> The stretch of a shaft from <paramref name="low"/> to <paramref name="high"/> (metres from its base). </summary>
    internal static (float Low, float High) ShaftInPlainReach(HandState hand, SpotState spot, float low, float high)
    {
        if (!(high > low) || spot.ShaftCount < 2)
            return (low, high);

        var nearest = low;
        var best = float.MaxValue;
        for (var k = 0; k <= 8; k++)
        {
            var s = low + (high - low) * (k / 8f);
            var away = Vector3.DistanceSquared(hand.ShoulderPlain, ShaftNearSide(hand, spot, s));
            if (away < best)
                (best, nearest) = (away, s);
        }

        float Edge(float end)
        {
            if (InPlainReach(hand, ShaftNearSide(hand, spot, end)))
                return end;

            var (inside, outside) = (nearest, end);
            for (var k = 0; k < 12; k++)
            {
                var middle = (inside + outside) * 0.5f;
                if (InPlainReach(hand, ShaftNearSide(hand, spot, middle)))
                    inside = middle;
                else
                    outside = middle;
            }

            return inside;
        }

        return (Edge(low), Edge(high));
    }

    /// <summary> True when two hands this wide both fit on a shaft, one behind the other, with room left to stroke. </summary>
    internal static bool ShaftRoomForTwo(SpotState spot, HandState one, HandState two)
    {
        var (a, b) = (HandWidth(one), HandWidth(two));
        var (low, high) = ShaftRange(spot, MathF.Max(a, b));
        return high - low - ((a + b) * 0.5f + ShaftHandsGap) >= ShaftTravelTwo;
    }

    /// <summary> Why a hand may not be on a shaft just now, or null: too little of it outside the socket it is in. </summary>
    private static string? ShaftWhyNot(HandState hand, SpotState spot, ActKind kind, bool going)
    {
        var (low, high) = ShaftRange(spot, HandWidth(hand));
        if (spot.ShaftCount < 2 || high < low - 0.005f)
            return "in use";
        if (going)
            return null;

        foreach (var other in hand.Owner.Limbs)
        {
            if (ReferenceEquals(other, hand) || other.Act is not { Phase: not ActPhase.Return } act || !ReferenceEquals(act.Spot, spot))
                continue;

            if (other.Foot != hand.Foot)
                return hand.Foot ? "a hand is on it" : "a foot is on it";
            if (ActKinds.Played(kind) != act.Kind)
                return hand.Foot ? "the other foot does something else there" : "the other hand does something else there";
            if (!hand.Foot && !ShaftRoomForTwo(spot, hand, other))
                return "no room for two hands";
        }

        return null;
    }

    /// <summary> True when a hand comes from behind the body a shaft is on, as no arm gets round to it. </summary>
    private static bool ShaftFarSide(SpotState spot, HandState hand)
    {
        if (spot.ShaftCount == 0)
            return false;

        var front = Vector3.Transform(Vector3.UnitZ, spot.FrameRot);
        return Vector3.Dot(front, hand.ShoulderWorld - spot.ShaftWorld[0]) < -0.1f;
    }

    /// <summary> On the far side of the body from a hand: by the way the place faces, or for a shaft, by the body's front. </summary>
    internal static bool FarSideOf(SpotState spot, HandState hand) => spot.IsShaft ? ShaftFarSide(spot, hand) : FarSide(spot, hand, -0.15f);

    /// <summary> After the acts are settled, before any hand moves: two hands of one body on the same shaft become a pair, one behind the other, and a pair's pets go in step. </summary>
    private void PairShaftActs(List<Member> members, float dt)
    {
        foreach (var member in members)
        {
            shaftActs.Clear();
            foreach (var hand in member.Limbs)
            {
                if (hand.Act is { Phase: not ActPhase.Return } act && act.Spot.IsShaft)
                    shaftActs.Add((hand, act));
                else if (hand.Act is { } done)
                    done.ShaftMate = null;
            }

            foreach (var (_, act) in shaftActs)
                act.ShaftMate = null;

            for (var i = 0; i < shaftActs.Count; i++)
            {
                for (var j = i + 1; j < shaftActs.Count; j++)
                {
                    var (handA, a) = shaftActs[i];
                    var (handB, b) = shaftActs[j];
                    if (a.ShaftMate != null || b.ShaftMate != null || !ReferenceEquals(a.Spot, b.Spot) || !ReferenceEquals(a.Target, b.Target))
                        continue;

                    var spot = a.Spot;
                    if (handA.Foot || handB.Foot)
                    {
                        if (handA.Foot != handB.Foot || a.Kind != b.Kind)
                        {
                            var (later, ends) = a.Serial > b.Serial ? (handA, a) : (handB, b);
                            EndAct(later, ends, handA.Foot != handB.Foot ? "the other is on it already" : "the other foot does something else there");
                            continue;
                        }

                        (a.ShaftMate, b.ShaftMate) = (b, a);
                        (a.ShaftLane, b.ShaftLane) = (0, 0);
                        if (a.Kind == ActKind.Tap)
                            InStep(a, b, dt);
                        continue;
                    }

                    if (a.Kind != b.Kind || !ShaftRoomForTwo(spot, handA, handB))
                    {
                        var (hand, act) = a.Serial > b.Serial ? (handA, a) : (handB, b);
                        EndAct(hand, act, a.Kind != b.Kind ? "the other hand does something else there" : "no room for two hands");
                        continue;
                    }

                    (a.ShaftMate, b.ShaftMate) = (b, a);
                    a.ShaftSpacing = b.ShaftSpacing = (HandWidth(handA) + HandWidth(handB)) * 0.5f + ShaftHandsGap;
                    if (a.ShaftLane == 0 || b.ShaftLane == 0 || a.ShaftLane == b.ShaftLane)
                    {
                        var (low, high) = ShaftRange(spot, MathF.Max(HandWidth(handA), HandWidth(handB)));
                        var middle = (low + high) * 0.5f;
                        var back = ShaftAt(spot, middle - a.ShaftSpacing * 0.5f).At;
                        var front = ShaftAt(spot, middle + a.ShaftSpacing * 0.5f).At;
                        var straight = Vector3.Distance(handA.ShoulderPlain, back) + Vector3.Distance(handB.ShoulderPlain, front);
                        var crossed = Vector3.Distance(handB.ShoulderPlain, back) + Vector3.Distance(handA.ShoulderPlain, front);
                        (a.ShaftLane, b.ShaftLane) = straight <= crossed ? (-1, 1) : (1, -1);
                    }

                    if (a.Kind == ActKind.Tap)
                        InStep(a, b, dt);
                }
            }

            foreach (var (_, act) in shaftActs)
            {
                if (act.ShaftMate == null)
                    act.ShaftLane = 0;
            }
        }
    }

    /// <summary> The strokes of a pet on a shaft, about <paramref name="strokes"/> of them. </summary>
    internal static ShaftStroke[] ShaftStrokes(int strokes, int seed)
    {
        var plan = new List<ShaftStroke>();
        var random = new Random(seed * 7919 + 17);
        var done = 0;
        var cycle = 0;
        while (done < Math.Max(strokes, 2))
        {
            var kind = cycle == 0 || plan.Count == 0 || plan[^1].Twist != 0f || plan[^1].Tip ? 0 : random.Next(4);
            switch (kind)
            {
                case 1:
                    plan.Add(new ShaftStroke(0f, 1f, 1.3f));
                    plan.Add(new ShaftStroke(1f, 1f, 1.4f, (random.Next(2) == 0 ? -1f : 1f) * ShaftTwistMost * DeformMath.RadiansPerDegree));
                    plan.Add(new ShaftStroke(1f, 0f, 1f));
                    done += 2;
                    break;
                case 2:
                    plan.Add(new ShaftStroke(0f, 1f, 1f));
                    for (var k = 0; k < 2; k++)
                    {
                        plan.Add(new ShaftStroke(1f, ShaftTopFrom, 0.55f, 0f, true));
                        plan.Add(new ShaftStroke(ShaftTopFrom, 1f, 0.55f, 0f, true));
                    }

                    plan.Add(new ShaftStroke(1f, 0f, 1f));
                    done += 4;
                    break;
                case 3:
                    plan.Add(new ShaftStroke(0f, 1f, 1.6f));
                    plan.Add(new ShaftStroke(1f, 0f, 1.3f));
                    done += 2;
                    break;
                default:
                    plan.Add(new ShaftStroke(0f, 1f, 1f));
                    plan.Add(new ShaftStroke(1f, 0f, 1f));
                    done += 2;
                    break;
            }

            cycle++;
        }

        return plan.ToArray();
    }

    /// <summary> Where short strokes over the top half turn, as a share of the stretch from the base end, and how far a palm turns round the tip at the most, in degrees. </summary>
    internal const float ShaftTopFrom = 0.5f, ShaftTwistMost = 25f;

    /// <summary> How long a plan of strokes takes, in strokes' time. </summary>
    internal static float ShaftPlanLength(ShaftStroke[] plan)
    {
        var length = 0f;
        foreach (var stroke in plan)
            length += stroke.Length;
        return length;
    }

    /// <summary> Where a plan of strokes has the hand <paramref name="time"/> strokes' time into it. </summary>
    internal static (float Along, float Twist, bool Tip, float Speed) ShaftPlanAt(ShaftStroke[] plan, float time)
    {
        var start = 0f;
        for (var i = 0; i < plan.Length; i++)
        {
            var stroke = plan[i];
            if (time <= start + stroke.Length || i == plan.Length - 1)
            {
                var share = Math.Clamp((time - start) / MathF.Max(stroke.Length, 1e-3f), 0f, 1f);
                var eased = 0.5f - 0.5f * MathF.Cos(MathF.PI * share);
                var speed = (stroke.To - stroke.From) * 0.5f * MathF.PI * MathF.Sin(MathF.PI * share) / MathF.Max(stroke.Length, 1e-3f);
                var twist = stroke.Twist * (0.5f - 0.5f * MathF.Cos(2f * MathF.PI * share));
                return (stroke.From + (stroke.To - stroke.From) * eased, twist, stroke.Tip, speed);
            }

            start += stroke.Length;
        }

        return (0f, 0f, false, 0f);
    }

    /// <summary> Two hands petting one shaft go together: both wait above it until both are there, come down together, and stroke as one. </summary>
    private static void InStep(ActRun a, ActRun b, float dt)
    {
        if (a.Phase == ActPhase.Out && b.Phase == ActPhase.Out)
        {
            if (a.OutTime > 0f && b.OutTime > 0f && a.Time >= a.OutTime && b.Time >= b.OutTime)
            {
                (a.Phase, b.Phase) = (ActPhase.Down, ActPhase.Down);
                (a.Time, b.Time) = (0f, 0f);
                (a.FromShare, b.FromShare) = (0f, 0f);
            }

            return;
        }

        if (a.Phase != b.Phase || a.Phase is not (ActPhase.Down or ActPhase.Stroke))
            return;

        var (lead, follow) = a.Time >= b.Time ? (a, b) : (b, a);
        if (a.Phase == ActPhase.Down)
        {
            follow.Time = lead.Time;
            return;
        }

        follow.Strokes = lead.Strokes = Math.Max(lead.Strokes, follow.Strokes);
        follow.StrokeFor = lead.StrokeFor;
        follow.Time += (lead.Time - follow.Time) * MathF.Min(1f, dt * 8f);
        if (lead.Time - follow.Time < 0.01f)
            follow.Time = lead.Time;
    }

    /// <summary> Once a frame for a hand on a shaft, before it is placed: how far along the shaft it may go. </summary>
    private void UpdateShaftRun(HandState hand, ActRun act, SpotState spot, float dt)
    {
        var width = HandWidth(hand);
        var (handLow, handHigh) = ShaftRange(spot, width, act.Kind == ActKind.Tap ? ShaftTipShare : ShaftHoldTipShare);
        handHigh -= act.ShaftEntranceMore;
        if (handHigh < handLow)
            handHigh = handLow;

        act.ShaftShort = false;
        if (ReferenceEquals(act.Target, hand.Owner))
        {
            var (reachLow, reachHigh) = ShaftInPlainReach(hand, spot, handLow, handHigh);
            act.ShaftShort = reachHigh < handHigh - 1e-3f;
            (handLow, handHigh) = (reachLow, reachHigh);
        }

        (act.ShaftHandLow, act.ShaftHandHigh) = (handLow, handHigh);

        var lane = act.ShaftMate != null ? act.ShaftLane : 0;
        act.ShaftLaneNow = DeformMath.Ease(act.ShaftLaneNow, lane, ref act.ShaftLaneVelocity, dt, ShaftLaneTime);
        if (act.ShaftSpacing <= 0f)
            act.ShaftSpacing = width + ShaftHandsGap;

        var half = MathF.Abs(act.ShaftLaneNow) * act.ShaftSpacing * 0.5f;
        var (low, high) = (handLow + half, handHigh - half);

        if (act.ShaftMate is { ShaftRangeSet: true } mate)
            (low, high) = (MathF.Max(low, mate.ShaftHandLow + half), MathF.Min(high, mate.ShaftHandHigh - half));
        if (high < low)
            low = high = (low + high) * 0.5f;

        if (!act.ShaftRangeSet)
        {
            (act.ShaftLow, act.ShaftHigh, act.ShaftRangeSet) = (low, high, true);
        }
        else
        {
            act.ShaftLow = DeformMath.Ease(act.ShaftLow, low, ref act.ShaftLowVelocity, dt, ShaftRangeTime);
            act.ShaftHigh = DeformMath.Ease(act.ShaftHigh, high, ref act.ShaftHighVelocity, dt, ShaftRangeTime);
        }

        if (act.ShaftHigh < act.ShaftLow)
            act.ShaftHigh = act.ShaftLow;

        if (act.Target.Editor is { } theirs)
        {
            var here = ShaftAt(spot, act.ShaftS > 0f ? act.ShaftS : (act.ShaftLow + act.ShaftHigh) * 0.5f);
            var side = hand.Foot ? SoleSide(hand, act, here, UpSide(theirs, here.Way)) : PalmSide(hand, here, UpSide(theirs, here.Way));

            if (!hand.Foot && hand.ShownStep == stepCount - 1 && hand.ShownForearmModel != Vector3.Zero && hand.Owner.Editor is { } own)
            {
                var forearm = own.DirectionToWorld(hand.ShownForearmModel);
                var acrossIt = forearm - here.Way * Vector3.Dot(forearm, here.Way);
                var says = DeformMath.SmoothStep(ForearmSaysFrom, ForearmSaysAll, acrossIt.Length());
                if (says > 0f)
                {
                    var beside = Vector3.Normalize(Vector3.Cross(here.Way, acrossIt));
                    var was = act.ShaftSide != Vector3.Zero ? theirs.DirectionToWorld(act.ShaftSide) : side;
                    var mixed = Vector3.Lerp(side, Vector3.Dot(beside, was) < 0f ? -beside : beside, says);
                    if (mixed.LengthSquared() > 1e-6f)
                        side = Vector3.Normalize(mixed);
                }
            }

            var wanted = theirs.DirectionToModel(side);
            if (act.ShaftSide == Vector3.Zero || !float.IsFinite(act.ShaftSide.X + act.ShaftSide.Y + act.ShaftSide.Z))
            {
                act.ShaftSide = wanted;
            }
            else
            {
                var turned = Vector3.Lerp(act.ShaftSide, wanted, dt > 0f ? 1f - MathF.Exp(-dt / ShaftSideTime) : 0f);
                act.ShaftSide = turned.LengthSquared() > 1e-6f ? Vector3.Normalize(turned) : wanted;
            }
        }

        if (act.Kind == ActKind.Tap)
        {
            act.Line = Vector2.UnitY;
            act.LineSet = true;
            act.StrokeReach = (act.ShaftHigh - act.ShaftLow) * 0.5f;
            act.On = new Vector2(0f, (act.ShaftLow + act.ShaftHigh) * 0.5f - spot.ShaftLength * 0.5f);
        }
    }

    /// <summary> Which side of a shaft a hand's palm goes on, in the world, at a right angle to it. </summary>
    internal static Vector3 PalmSide(HandState hand, in ShaftPoint here, Vector3 up)
    {
        var toward = hand.ShoulderPlain - here.At;
        var flatToward = toward - up * Vector3.Dot(toward, up);
        var flatWay = here.Way - up * Vector3.Dot(here.Way, up);
        var pointing = flatToward.LengthSquared() > 1e-6f && flatWay.LengthSquared() > 1e-6f
            ? MathF.Abs(Vector3.Dot(Vector3.Normalize(flatToward), Vector3.Normalize(flatWay))) * MathF.Sqrt(Math.Clamp(flatWay.LengthSquared(), 0f, 1f))
            : 1f;

        toward -= here.Way * Vector3.Dot(toward, here.Way);
        var high = Vector3.Dot(toward, up);
        var aside = toward - up * high;
        if (aside.LengthSquared() < 0.03f * 0.03f && hand.Owner.Editor is { } own)
        {
            aside = own.DirectionToWorld(hand.IsRight ? -Vector3.UnitX : Vector3.UnitX);
            aside -= here.Way * Vector3.Dot(aside, here.Way) + up * Vector3.Dot(aside, up);
        }

        var over = high >= 0f ? 1f : -1f;
        var side = (aside.LengthSquared() > 1e-8f ? Vector3.Normalize(aside) : up) * pointing + up * (over * (PalmOver * pointing + (1f - pointing)));
        return side.LengthSquared() > 1e-8f ? Vector3.Normalize(side) : up;
    }

    /// <summary> How much of the forearm has to run across a shaft before it says which side the palm is on, and from how much it alone says: the sine of the angle between them. </summary>
    private const float ForearmSaysFrom = 0.2f, ForearmSaysAll = 0.5f;

    /// <summary> How far over the top (or underneath) from its side a palm on a shaft goes: 0.45 is about 25 degrees. </summary>
    private const float PalmOver = 0.45f;

    /// <summary> The point on a shaft's skin that a hand's palm lies on, for "where on the place" <paramref name="on"/>. </summary>
    private static Vector3 ShaftSkin(ActRun act, SpotState spot, Vector2 on, out Vector3 facing, out float s)
    {
        var middle = Math.Clamp(spot.ShaftLength * 0.5f + on.Y, act.ShaftLow, MathF.Max(act.ShaftHigh, act.ShaftLow));
        s = Math.Clamp(middle + act.ShaftLaneNow * (act.ShaftSpacing * 0.5f + act.ShaftSpread), act.ShaftHandLow, MathF.Max(act.ShaftHandHigh, act.ShaftHandLow));
        var here = ShaftAt(spot, s);
        var side = act.Target.Editor is { } theirs && act.ShaftSide != Vector3.Zero ? theirs.DirectionToWorld(act.ShaftSide) : spot.WorldOut;
        side -= here.Way * Vector3.Dot(side, here.Way);
        if (act.ShaftTwist != 0f && side.LengthSquared() > 1e-8f)
            side = Vector3.Transform(side, Quaternion.CreateFromAxisAngle(here.Way, act.ShaftTwist));
        facing = side.LengthSquared() > 1e-8f ? Vector3.Normalize(side) : spot.WorldOut;
        return here.At + facing * here.Radius;
    }

    /// <summary> For a hold on a shaft: the middle of the pair (or the one hand) follows where it is asked to be along it, softly, within what fits. </summary>
    private static float ShaftHoldOn(HandState hand, ActRun act, SpotState spot, float dt)
    {
        var asked = act.On.Y;
        if (act.ShaftMate is { Kind: ActKind.Hold } mate)
            asked = (asked + mate.On.Y) * 0.5f;

        var wanted = Math.Clamp(spot.ShaftLength * 0.5f + asked, act.ShaftLow, MathF.Max(act.ShaftHigh, act.ShaftLow));
        if (!act.ShaftHoldSet)
        {
            (act.ShaftHoldAt, act.ShaftHoldVelocity, act.ShaftHoldSet) = (wanted, 0f, true);
        }
        else
        {
            var was = act.ShaftHoldAt;
            var velocity = 0f;
            act.ShaftHoldAt = DeformMath.Ease(act.ShaftHoldAt, wanted, ref velocity, dt, hand.Owner.IsLocal ? ShaftHoldTime : ShaftHoldTimeFar);
            act.ShaftHoldVelocity = dt > 0f ? (act.ShaftHoldAt - was) / dt : 0f;
        }

        return act.ShaftHoldAt - spot.ShaftLength * 0.5f;
    }

    /// <summary> How far a hand round a shaft sits back from it toward its wrist, in metres. </summary>
    private static float ShaftGripShift(HandState hand, SpotState spot, float s)
    {
        var radius = ShaftAt(spot, s).Radius;
        return Math.Clamp(0.5f * hand.PalmLength - 0.9f * radius, 0f, 0.3f * hand.PalmLength);
    }

    /// <summary> Once the arm is placed: how far the palm of a hand on a shaft went into it. </summary>
    private static float PalmIntoShaft(HandState hand, SpotState spot, Vector3 grip, Vector3 side, Vector3 fingers)
    {
        var length = hand.PalmLength;
        fingers -= side * Vector3.Dot(fingers, side);
        if (fingers.LengthSquared() < 1e-8f)
            return 0f;

        fingers = Vector3.Normalize(fingers);
        var across = Vector3.Cross(side, fingers);
        if (!(length > 0f) || across.LengthSquared() < 1e-8f)
            return 0f;

        across = Vector3.Normalize(across) * (HandWidth(hand) / 1.3f * 0.5f);
        var (wrist, knuckles) = (grip - fingers * (length * 0.5f), grip + fingers * (length * 0.5f));
        Span<Vector3> corners = [wrist + across * HandSurface.WristShare, wrist - across * HandSurface.WristShare, knuckles - across, knuckles + across];
        var round = HandShape.HalfThickness * length;
        var deepest = 0f;
        for (var u = 0; u <= 2; u++)
        {
            for (var v = 0; v <= 2; v++)
            {
                var point = Vector3.Lerp(Vector3.Lerp(corners[0], corners[3], u * 0.5f), Vector3.Lerp(corners[1], corners[2], u * 0.5f), v * 0.5f);
                var s = ShaftNearest(spot, point);
                if (s <= 1e-4f || s >= spot.ShaftLength - 1e-4f)
                    continue;

                var here = ShaftAt(spot, s);
                var off = point - here.At;
                off -= here.Way * Vector3.Dot(off, here.Way);
                deepest = MathF.Max(deepest, here.Radius + round + ShaftClear - off.Length());
            }
        }

        return MathF.Min(deepest, ShaftPushMost);
    }

    /// <summary> How near the first part of a finger may come to a shaft before the hand is moved out of it, as a share of a palm's length: half a pad. </summary>
    private const float FirstPartShare = 0.5f * HandGrip.PadShare;

    private static void FitOnShaft(HandState hand, ActRun act, SpotState spot, float dt)
    {
        var editor = hand.Owner.Editor!;
        if (!hand.HasPalm || hand.FingerJoints[HandState.Index] == 0 || hand.FingerJoints[HandState.Little] == 0
            || !editor.TryGet(hand.End, out var wrist) || !editor.TryGet(hand.Fingers[HandState.Index * 3], out var index) || !editor.TryGet(hand.Fingers[HandState.Little * 3], out var little))
            return;

        var (w, i, l) = (editor.ToWorld(wrist.Pos), editor.ToWorld(index.Pos), editor.ToWorld(little.Pos));
        var half = (i - l) * 0.5f;
        Span<Vector3> corners = [w + half * HandSurface.WristShare, w - half * HandSurface.WristShare, l, i];
        var round = HandShape.HalfThickness * hand.PalmLength;
        var deepest = float.MinValue;
        void Try(Vector3 point, float radius)
        {
            var s = ShaftNearest(spot, point);
            if (s <= 1e-4f || s >= spot.ShaftLength - 1e-4f)
                return;

            var here = ShaftAt(spot, s);
            var off = point - here.At;
            off -= here.Way * Vector3.Dot(off, here.Way);
            deepest = MathF.Max(deepest, here.Radius + radius - off.Length());
        }

        for (var u = 0; u <= 2; u++)
        {
            for (var v = 0; v <= 2; v++)
                Try(Vector3.Lerp(Vector3.Lerp(corners[0], corners[3], u * 0.5f), Vector3.Lerp(corners[1], corners[2], u * 0.5f), v * 0.5f), round);
        }

        Span<Vector3> joints = stackalloc Vector3[HandGrip.Joints + 1];
        var known = RestOf(hand, editor, out var rest);
        if (known && FingerShown(hand, rest[HandState.Thumb], HandState.Thumb, joints) > 0)
        {
            for (var k = 0; k <= 2; k++)
                Try(editor.ToWorld(Vector3.Lerp(joints[0], joints[1], k * 0.5f)), HandGrip.PadShare * hand.PalmLength);
        }
        else if (hand.FingerJoints[HandState.Thumb] > 0 && editor.TryGet(hand.Fingers[HandState.Thumb * 3], out var thumb))
        {
            Try(editor.ToWorld(thumb.Pos), HandGrip.PadShare * hand.PalmLength);
        }

        for (var finger = HandState.Index; known && finger <= HandState.Little; finger++)
        {
            if (FingerShown(hand, rest[finger], finger, joints) > 0)
            {
                Try(editor.ToWorld(Vector3.Lerp(joints[0], joints[1], 0.5f)), FirstPartShare * hand.PalmLength);
                Try(editor.ToWorld(joints[1]), FirstPartShare * hand.PalmLength);
            }
        }

        var wanted = deepest > float.MinValue ? Math.Clamp(act.ShaftPush + deepest, 0f, ShaftPushMost) : 0f;
        act.ShaftPush = wanted > act.ShaftPush ? wanted : DeformMath.Ease(act.ShaftPush, wanted, ref act.ShaftPushVelocity, dt, 0.4f);

        var middle = (corners[0] + corners[1] + corners[2] + corners[3]) * 0.25f;
        var off = act.ShaftS - ShaftNearest(spot, middle);
        if (float.IsFinite(off))
            act.ShaftSlide = Math.Clamp(act.ShaftSlide + off * MathF.Min(1f, dt * 12f), -ShaftPushMost, ShaftPushMost);

        if (spot.ShaftOutside >= spot.ShaftLength - 1e-3f && act.ShaftEntranceMore <= 0f)
            return;

        var furthest = float.MinValue;
        void Reach(Vector3 point)
        {
            var s = ShaftNearest(spot, point);
            var at = ShaftAt(spot, s);
            furthest = MathF.Max(furthest, s + MathF.Max(Vector3.Dot(point - at.At, at.Way), 0f));
        }

        foreach (var corner in corners)
            Reach(corner);
        for (var finger = HandState.Thumb; known && finger <= HandState.Little; finger++)
        {
            var count = FingerShown(hand, rest[finger], finger, joints);
            for (var k = 0; k <= count && count > 0; k++)
                Reach(editor.ToWorld(joints[k]));
        }

        var inside = spot.ShaftOutside < spot.ShaftLength - 1e-3f;
        var over = inside ? furthest - (spot.ShaftOutside - ShaftEntranceGap * 0.5f) : -ShaftMarginMost;
        act.ShaftEntranceMore = Settle(act.ShaftEntranceMore, over, ref act.ShaftEntranceVelocity, dt);
    }

    /// <summary> A margin that grows at once by as much as was gone past, and shrinks slowly once there is room to spare. </summary>
    private static float Settle(float margin, float past, ref float velocity, float dt)
    {
        if (!float.IsFinite(past))
            return margin;
        if (past > 0f)
        {
            velocity = 0f;
            return Math.Clamp(margin + past * MathF.Min(1f, dt * 15f), 0f, ShaftMarginMost);
        }

        return DeformMath.Ease(margin, MathF.Max(0f, margin + past), ref velocity, dt, 1.5f);
    }

    /// <summary> How much further than usual from an entrance a hand keeps at the most, in metres. </summary>
    private const float ShaftMarginMost = 0.05f;

    /// <summary> How far a hand is held out from a shaft at the most, in metres. </summary>
    private const float ShaftPushMost = 0.03f;

    /// <summary> What a hand round a shaft has under it, in the hand's own body's model space: the shaft where the palm is, as a bar. </summary>
    private static GripSurface ShaftGrip(SpotState spot, Vector3 point, Vector3 normal, PoseEditor editor)
    {
        var perWorld = 1f / MathF.Max(editor.WorldPerModel, 1e-4f);
        var here = ShaftAt(spot, ShaftNearest(spot, point));
        var surface = new GripSurface { Point = editor.ToModel(point), Normal = editor.DirectionToModel(normal) };
        surface.Normal = surface.Normal.LengthSquared() > 1e-8f ? Vector3.Normalize(surface.Normal) : Vector3.UnitZ;
        var axis = editor.DirectionToModel(here.Way);
        axis -= surface.Normal * Vector3.Dot(axis, surface.Normal);
        if (axis.LengthSquared() > 1e-6f)
        {
            surface.Axis = Vector3.Normalize(axis);
            surface.Round = here.Radius * perWorld;
        }

        return surface;
    }

    /// <summary> A hand on a shaft: the shaft bends a little toward it, more the nearer the tip the hand is, and the body feels it as a pet for as long as it is stroked. </summary>
    private void ShaftGive(Member target, SpotState spot, ActRun act, Vector3 side, float push, bool stroking)
    {
        if (stroking)
        {
            var felt = Math.Clamp(act.Strength, 0f, PetMost);
            target.PetPulse = MathF.Max(target.PetPulse, felt);
            target.PetPeak = MathF.Max(target.PetPeak, felt);
            target.Sensitive = MathF.Max(target.Sensitive, felt);
        }

        if (target.Editor is not { } editor || spot.ShaftPlug is not { } plug || spot.ShaftLength <= 0f)
            return;

        var give = Math.Clamp(target.Setup.Give, 0f, 1.5f);
        if (give <= 0f)
            return;

        if (spot.ShaftOutside < spot.ShaftLength - 1e-3f)
            return;

        var part = ShaftParts.Of(plug.Names);
        GivesFor(target, part, string.Empty, giveScratch);
        if (giveScratch.Count < 2)
            return;

        var lever = Math.Clamp(act.ShaftS / spot.ShaftLength, 0f, 1f);
        var angle = ShaftBend * DeformMath.RadiansPerDegree * give * (0.4f + 0.6f * lever) * Math.Clamp(push, 0f, 1f) / giveScratch.Count;
        var toward = editor.DirectionToModel(side);
        for (var i = 0; i < giveScratch.Count; i++)
        {
            var state = giveScratch[i];
            if (!editor.TryGet(editor.Find(state.Bone), out var now))
                continue;

            var next = i + 1 < giveScratch.Count && editor.TryGet(editor.Find(giveScratch[i + 1].Bone), out var after) ? after.Pos - now.Pos
                : i > 0 && editor.TryGet(editor.Find(giveScratch[i - 1].Bone), out var before) ? now.Pos - before.Pos : Vector3.Zero;
            var axis = Vector3.Cross(next, toward);
            if (axis.LengthSquared() < 1e-12f)
                continue;

            var turn = Vector3.Normalize(axis) * angle;

            state.TurnTarget = state.HeldStep == stepCount ? SoftParts.SoftLimit(state.TurnTarget + turn, ShaftBend * DeformMath.RadiansPerDegree * give / giveScratch.Count) : turn;
            state.OffTarget = Vector3.Zero;
            state.BulgeTarget = 0f;
            state.HeldStep = stepCount;
        }
    }
}
