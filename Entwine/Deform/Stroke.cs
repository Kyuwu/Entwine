using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Entwine.Deform;

// A place that lies along a plug's chain (PartTemplates.Shaft) instead of by bones of its own, and a hand on it: the
// hand closes round the shaft and strokes along it, base to near the tip and back, or holds it where it is asked to
// be. It follows the chain as it bends, also while it is in a socket; then only the part outside is offered. Two
// hands of one body on it take it one behind the other, a hand's width apart, and stroke together.

internal sealed partial class SpotState
{
    /// <summary> A place along a plug's chain (see <see cref="PartTemplates.Shaft"/>), read from the chain each frame. </summary>
    public bool IsShaft => Facts.Shaft;

    /// <summary> As many points as a shaft has at the most: one per chain bone and the tip past the last. </summary>
    public const int ShaftMost = PlugSolver.MaxBones + 1;

    /// <summary> For a shaft, this frame: the points along its middle line, base first and the tip last, in the world; how far each is from the base along the line, and how thick it is there, as a radius, both in metres. </summary>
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
    /// <summary> For a hand on a shaft: the side of it the palm is on, in the shaft's own body's model space, turned softly as either body moves. Zero until settled. </summary>
    public Vector3 ShaftSide;

    /// <summary> The other hand of the same body on the same shaft this frame, if any: the two take it one behind the other. </summary>
    public ActRun? ShaftMate;

    /// <summary> Which of the two this hand is, once settled: -1 the one nearer the base, 1 the one nearer the tip, 0 alone. And where it is between, eased. </summary>
    public int ShaftLane;
    public float ShaftLaneNow, ShaftLaneVelocity;

    /// <summary> How far apart the two hands' middles are along the shaft, in metres. </summary>
    public float ShaftSpacing;

    /// <summary>
    /// Where along the shaft the middle between the two hands (or the one hand) may be, in metres from the base, eased:
    /// a stroke goes from the first to the second. And where a single hand's own middle may be at all.
    /// </summary>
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

    /// <summary>
    /// For a pet on a shaft: the strokes it goes through, worked out once as it begins stroking (see LinkEngine.ShaftStrokes):
    /// each from one point of the stretch to another (0 the base end, 1 the tip end), and how long it takes, in strokes.
    /// </summary>
    public ShaftStroke[]? ShaftPlan;

    /// <summary> For two hands on a shaft: how much further apart they are just now than side by side, in metres, as the one nearer the tip plays there while the other keeps the base; and how far they have gone over to that, 0 to 1. </summary>
    public float ShaftSpread, ShaftTipWeight;

    /// <summary> How far the palm is turned round the shaft just now, from its side, in radians: a twist round the tip. </summary>
    public float ShaftTwist;
}

/// <summary> A point on a shaft's middle line: where it is, which way the line runs there (base to tip, unit length), and how thick it is there as a radius. </summary>
internal readonly record struct ShaftPoint(Vector3 At, Vector3 Way, float Radius);

/// <summary>
/// One stroke of a pet on a shaft: from one point of the stretch to another, 0 at the base end and 1 at the tip end,
/// taking <see cref="Length"/> strokes' time. <see cref="Twist"/>: lingers where it is, the palm turning round the tip
/// and back by that much, in radians. <see cref="Tip"/>: two hands part, the one nearer the tip doing this, the other
/// keeping the base.
/// </summary>
internal readonly record struct ShaftStroke(float From, float To, float Length, float Twist = 0f, bool Tip = false);

/// <summary> Pure arithmetic on a line of points with a thickness at each: no game, no window. </summary>
internal static class ShaftLine
{
    /// <summary>
    /// The point <paramref name="s"/> along the line from its first point (brought within it). Which way the line runs
    /// turns smoothly from one piece to the next instead of all at once at a joint, so a hand going along it turns
    /// with it evenly.
    /// </summary>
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

/// <summary>
/// A shaft as the fingers round it find it: round pieces from point to point of its middle line, as thick as it is
/// there, bent as it is. In the hand's own body's model space.
/// </summary>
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

    public readonly bool Within(Vector3 point, float distance) => Distance(point) <= distance;

    public void Keep(Vector3 centre, float reach)
    {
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
    /// <summary> How thick a shaft is taken to be on a body of usual size with its chain bones at their usual size, as a radius in metres; never thinner than <see cref="ShaftRadiusShare"/> of its length. </summary>
    public const float ShaftRadiusUsual = 0.018f, ShaftRadiusShare = 0.11f;

    /// <summary> How far the edge of a hand on a shaft stays from the body at its base, and from the entrance of a socket it is in, in metres. </summary>
    public const float ShaftBaseGap = 0.012f, ShaftEntranceGap = 0.01f;

    /// <summary>
    /// How far short of the tip a hand goes, as a share of the hand's width counted from the middle of the palm: a pet's
    /// strokes all the way, the fingers closing over the tip itself at the top; a hold a little short, so it stays on.
    /// </summary>
    public const float ShaftTipShare = 0.05f, ShaftHoldTipShare = 0.3f;

    /// <summary> How far a palm on a shaft stays off its skin, in metres: it is never pressed in. </summary>
    public const float ShaftClear = 0.003f;

    /// <summary> Between two hands on one shaft, as well as their widths, in metres: room for the thumb of the one nearer the tip, which lies along the shaft toward the other; and how far the two have to be able to go together for both to be on it. </summary>
    public const float ShaftHandsGap = 0.01f, ShaftTravelTwo = 0.01f;

    /// <summary> How far a shaft bends toward a hand on it at the most, in degrees, along the whole chain. </summary>
    public const float ShaftBend = 5f;

    /// <summary> How long a hand on a shaft takes to go over to its place behind or in front of the other, and to a new stretch to stroke, and to turn to another side of it, in seconds. </summary>
    private const float ShaftLaneTime = 0.3f, ShaftRangeTime = 0.25f, ShaftSideTime = 0.2f;

    /// <summary> How quickly a hand holding a shaft follows where it is asked to be along it, in seconds: the user's own after the mouse, a pair's after what their plugin says. </summary>
    private const float ShaftHoldTime = 0.08f, ShaftHoldTimeFar = 0.2f;

    private readonly List<(HandState Hand, ActRun Act)> shaftActs = new();

    // ---- reading ----

    /// <summary>
    /// Where a shaft is this frame: along the first penis plug of its body that is on and found, as its chain is in
    /// the pose right now, out to the tip. How much of it is outside a socket is only worked out anew once the plugs
    /// have been bent (<paramref name="afterPlugs"/>); before that, the last frame's answer stands.
    /// </summary>
    private static void ReadShaft(SpotState spot, PoseEditor editor, bool afterPlugs)
    {
        spot.LineWorld = Vector3.Zero;
        (spot.Round, spot.Dome, spot.Rise) = (0f, 0f, 0f);
        PlugState? plug = null;
        var onBody = false;
        foreach (var candidate in spot.Owner.Plugs)
        {
            if (candidate.Setup.Template is not (PartTemplates.Plug or PartTemplates.SoftPlug))
                continue;

            onBody |= !candidate.NotOnBody;
            if (candidate.Setup.Enabled && candidate.Found && candidate.Count >= 2)
            {
                plug = candidate;
                break;
            }
        }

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

        // How thick the chain is at each bone: its scale across the chain, as the plug's own girth is read.
        for (var i = 0; i < n; i++)
        {
            var along = i + 1 < n ? model[i + 1] - model[i] : model[i] - model[i - 1];
            var across = DeformMath.DominantAxis(Vector3.Transform(along, Quaternion.Conjugate(turned[i]))) switch
            {
                0 => 0.5f * (MathF.Abs(scale[i].Y) + MathF.Abs(scale[i].Z)),
                1 => 0.5f * (MathF.Abs(scale[i].X) + MathF.Abs(scale[i].Z)),
                _ => 0.5f * (MathF.Abs(scale[i].X) + MathF.Abs(scale[i].Y)),
            };
            girth[i] = float.IsFinite(across) ? Math.Clamp(across, 0.2f, 5f) : 1f;
        }

        var count = n;
        var tip = MathF.Max(plug.Setup.TipLength, 0f);
        if (tip > 1e-3f)
        {
            model[n] = model[n - 1] + (model[n - 1] - model[n - 2]) * tip;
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

        // As thick as its skin was measured round each bone of its chain (see SurfaceMeasure.Shaft), as its bones are
        // scaled now; where that was not measured, a guess: a longer one is thicker as well, as the same model made bigger is.
        var usual = MathF.Max(ShaftRadiusUsual * world, ShaftRadiusShare * length);
        var measured = spot.Owner.Surface;
        for (var i = 0; i < count; i++)
        {
            var name = i < plug.Names.Length ? plug.Names[i] : plug.Names.Length > 0 ? plug.Names[^1] : string.Empty;
            spot.ShaftRadius[i] = measured != null && name.Length > 0 && measured.TryShaft(name, out var round)
                ? Math.Clamp(round * world * girth[i], 0.004f, 0.1f)
                : Math.Clamp(usual * girth[i], 0.004f, 0.08f);
        }

        spot.ShaftCount = count;
        var was = spot.ShaftLength;
        spot.ShaftLength = length;

        // In a socket: only the part from the base to the entrance is outside, where the chain as it is bent now
        // passes the entrance. Before the plugs are bent this frame, what was outside last frame is kept.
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

        // The place itself: the middle of what is outside, on its upper side; the way the shaft runs there.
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

    /// <summary> The body's up, at a right angle to a way; its front where the way runs up or down. Unit length, in the world. </summary>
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

    // ---- what fits ----

    /// <summary> How wide a hand is across the palm, in metres: from the index finger's knuckle to the little finger's, and a finger's thickness either side. </summary>
    internal static float HandWidth(HandState hand)
    {
        var palm = MathF.Max(hand.PalmLength, 0.03f);
        if (hand.Owner.Editor is not { } editor || hand.FingerJoints[HandState.Index] == 0 || hand.FingerJoints[HandState.Little] == 0
            || !editor.TryGet(hand.Fingers[HandState.Index * 3], out var index) || !editor.TryGet(hand.Fingers[HandState.Little * 3], out var little))
            return palm * 0.85f;

        var span = Vector3.Distance(index.Pos, little.Pos) * editor.WorldPerModel * 1.3f;
        return float.IsFinite(span) ? Math.Clamp(span, palm * 0.6f, palm * 1.1f) : palm * 0.85f;
    }

    /// <summary>
    /// Where along a shaft the middle of a palm this wide may be, in metres from the base: a little off the body at the
    /// base, and up to near the tip, or while it is in a socket, up to a little short of the entrance.
    /// </summary>
    internal static (float Low, float High) ShaftRange(SpotState spot, float width, float tipShare = ShaftHoldTipShare)
    {
        // A hand round it lies a little aslant, its fingers toward the base: a little more room is left there.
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

    /// <summary>
    /// The stretch of a shaft from <paramref name="low"/> to <paramref name="high"/> (metres from its base), cut short at
    /// either end to where a hand gets without leaning over, round the point of it nearest the hand's shoulder: for a
    /// hand on its own body. Where not even that point is in reach, only that point.
    /// </summary>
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

        // Out from there to either end for as long as it stays in reach: halved down to the edge, so it moves smoothly
        // as the bodies move.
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

    /// <summary> Why a hand may not be on a shaft just now, or null: too little of it outside the socket it is in, or no room beside the other hand, or the other hand doing something else there. </summary>
    private static string? ShaftWhyNot(HandState hand, SpotState spot, ActKind kind, bool going)
    {
        var (low, high) = ShaftRange(spot, HandWidth(hand));
        if (spot.ShaftCount < 2 || high < low - 0.005f)
            return "in use";
        if (going)
            return null;

        foreach (var other in hand.Owner.Hands)
        {
            if (ReferenceEquals(other, hand) || other.Act is not { Phase: not ActPhase.Return } act || !ReferenceEquals(act.Spot, spot))
                continue;

            if (ActKinds.Played(kind) != act.Kind)
                return "the other hand does something else there";
            if (!ShaftRoomForTwo(spot, hand, other))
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
    private static bool FarSideOf(SpotState spot, HandState hand) => spot.IsShaft ? ShaftFarSide(spot, hand) : FarSide(spot, hand, -0.15f);

    // ---- two hands on one shaft ----

    /// <summary>
    /// After the acts are settled, before any hand moves: two hands of one body on the same shaft become a pair, one
    /// behind the other, and a pair's pets go in step: out together, down together, and every stroke together. Where
    /// the two no longer fit, the second lets go.
    /// </summary>
    private void PairShaftActs(List<Member> members, float dt)
    {
        foreach (var member in members)
        {
            shaftActs.Clear();
            foreach (var hand in member.Hands)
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
                    if (a.Kind != b.Kind || !ShaftRoomForTwo(spot, handA, handB))
                    {
                        // The one that came second lets go; the first goes on alone.
                        var (hand, act) = a.Serial > b.Serial ? (handA, a) : (handB, b);
                        EndAct(hand, act, a.Kind != b.Kind ? "the other hand does something else there" : "no room for two hands");
                        continue;
                    }

                    (a.ShaftMate, b.ShaftMate) = (b, a);
                    a.ShaftSpacing = b.ShaftSpacing = (HandWidth(handA) + HandWidth(handB)) * 0.5f + ShaftHandsGap;
                    if (a.ShaftLane == 0 || b.ShaftLane == 0 || a.ShaftLane == b.ShaftLane)
                    {
                        // Each to the end nearer to it, straight or crossed, whichever is the shorter way in all.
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

            // A hand alone on a shaft goes back to the middle of it.
            foreach (var (_, act) in shaftActs)
            {
                if (act.ShaftMate == null)
                    act.ShaftLane = 0;
            }
        }
    }

    // ---- what a pet on a shaft does ----

    /// <summary>
    /// The strokes of a pet on a shaft, about <paramref name="strokes"/> of them: long ones, base to tip and back, with
    /// play near the tip mixed in now and then: a slower one up that lingers over the tip, the palm turning round it and
    /// back; a few short ones over the top half; a slow long one. Which, and where, goes by <paramref name="seed"/> alone,
    /// so a pair's screen plays the same. It starts at the base end and every stroke begins where the last one ended.
    /// </summary>
    internal static ShaftStroke[] ShaftStrokes(int strokes, int seed)
    {
        var plan = new List<ShaftStroke>();
        var random = new Random(seed * 7919 + 17);
        var done = 0;
        var cycle = 0;
        while (done < Math.Max(strokes, 2))
        {
            // The first and every other cycle long; play only once the hand is going, and never twice in a row.
            var kind = cycle == 0 || plan.Count == 0 || plan[^1].Twist != 0f || plan[^1].Tip ? 0 : random.Next(4);
            switch (kind)
            {
                case 1:
                    // Up slower, lingers over the tip turning round it and back, and down.
                    plan.Add(new ShaftStroke(0f, 1f, 1.3f));
                    plan.Add(new ShaftStroke(1f, 1f, 1.4f, (random.Next(2) == 0 ? -1f : 1f) * ShaftTwistMost * DeformMath.RadiansPerDegree));
                    plan.Add(new ShaftStroke(1f, 0f, 1f));
                    done += 2;
                    break;
                case 2:
                    // Up, a few short ones over the top half, and down.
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
                    // A slow long one.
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

    /// <summary>
    /// Where a plan of strokes has the hand <paramref name="time"/> strokes' time into it: how far along the stretch
    /// (0 to 1), how far the palm is turned round the tip, and whether the one nearer the tip plays there alone. Every
    /// stroke sets off and stops gently, so nothing moves in a jump from one to the next.
    /// </summary>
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

        // The one further on leads; the other catches up softly rather than all at once.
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

    // ---- a hand on a shaft ----

    /// <summary>
    /// Once a frame for a hand on a shaft, before it is placed: how far along the shaft it may go, where it is between
    /// the two of a pair, which side of the shaft its palm is on, and for a pet, the stretch it strokes over.
    /// </summary>
    private void UpdateShaftRun(HandState hand, ActRun act, SpotState spot, float dt)
    {
        var width = HandWidth(hand);
        var (handLow, handHigh) = ShaftRange(spot, width, act.Kind == ActKind.Tap ? ShaftTipShare : ShaftHoldTipShare);
        handHigh -= act.ShaftEntranceMore;
        if (handHigh < handLow)
            handHigh = handLow;

        // On its own body only as far along as the arm gets without leaning over, for a stroke and for a hold alike.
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

        // Two hands share one stretch, so they go as one: what fits the one and the other.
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

        // The side its palm is on, turned softly, kept in the shaft's own body's space: the side toward its own
        // shoulder, and a little over the top from there, so the fingers go round underneath and the thumb over the top,
        // as a hand that comes from above holds anything that points at it. Straight over the top the wrist would have
        // to bend further than a wrist does.
        if (act.Target.Editor is { } theirs)
        {
            var here = ShaftAt(spot, act.ShaftS > 0f ? act.ShaftS : (act.ShaftLow + act.ShaftHigh) * 0.5f);
            var wanted = theirs.DirectionToModel(PalmSide(hand, here, UpSide(theirs, here.Way)));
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

        // A pet strokes the whole stretch, base to near the tip, whatever spot of it was clicked.
        if (act.Kind == ActKind.Tap)
        {
            act.Line = Vector2.UnitY;
            act.LineSet = true;
            act.StrokeReach = (act.ShaftHigh - act.ShaftLow) * 0.5f;
            act.On = new Vector2(0f, (act.ShaftLow + act.ShaftHigh) * 0.5f - spot.ShaftLength * 0.5f);
        }
    }

    /// <summary>
    /// Which side of a shaft a hand's palm goes on, in the world, at a right angle to it. Pointing at the hand, as from
    /// in front: the side toward the hand's own shoulder, a little over the top, so the fingers go round underneath and
    /// the thumb over the top. Running across in front of the hand, as from beside: on top, the fingers over the far
    /// side, as a bar in front of anybody is taken. In between, in between; from below, the other way up. Where the
    /// shoulder is right above, the hand's own side.
    /// </summary>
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
            // Its own side, as the hand lies by itself: the right hand's to the right.
            aside = own.DirectionToWorld(hand.IsRight ? -Vector3.UnitX : Vector3.UnitX);
            aside -= here.Way * Vector3.Dot(aside, here.Way) + up * Vector3.Dot(aside, up);
        }

        var over = high >= 0f ? 1f : -1f;
        var side = (aside.LengthSquared() > 1e-8f ? Vector3.Normalize(aside) : up) * pointing + up * (over * (PalmOver * pointing + (1f - pointing)));
        return side.LengthSquared() > 1e-8f ? Vector3.Normalize(side) : up;
    }

    /// <summary> How far over the top (or underneath) from its side a palm on a shaft goes: 0.45 is about 25 degrees. </summary>
    private const float PalmOver = 0.45f;

    /// <summary>
    /// The point on a shaft's skin that a hand's palm lies on, for "where on the place" <paramref name="on"/>: along the
    /// shaft from its middle for the middle of a pair (or the one hand), this hand's own place in the pair added, on the
    /// side the palm is on. <paramref name="facing"/> is the way the skin faces there, away from the middle line.
    /// </summary>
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

    /// <summary> For a hold on a shaft: the middle of the pair (or the one hand) follows where it is asked to be along it, softly, within what fits. Both hands of a pair go by the two asks together. </summary>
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

    /// <summary>
    /// How far a hand round a shaft sits back from it toward its wrist, in metres: a thin shaft goes under the bases of
    /// the fingers, as anything held in a fist does, not under the middle of the palm, or the fingers could not get round it.
    /// </summary>
    private static float ShaftGripShift(HandState hand, SpotState spot, float s)
    {
        var radius = ShaftAt(spot, s).Radius;
        return Math.Clamp(0.5f * hand.PalmLength - 0.9f * radius, 0f, 0.3f * hand.PalmLength);
    }

    /// <summary>
    /// Once the arm is placed: how far the palm of a hand on a shaft went into it, at its corners, its middle and the
    /// base of the thumb, where the wrist could not turn the palm as flat to it as asked; the hand is held out by that
    /// much from the next frame on, eased, so it never sinks in.
    /// </summary>
    /// <summary>
    /// How far a flat palm would go into a shaft, in metres, put with its middle at <paramref name="grip"/>, facing
    /// against <paramref name="side"/>, its fingers pointing <paramref name="fingers"/> (all in the world): where the
    /// shaft bends, or thickens, under a palm that lies flat.
    /// </summary>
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

    /// <param name="fingersModel"> The way the hand's fingers were asked to point, in its own body's model space, for a finger the body has no joints of. </param>
    private static void FitOnShaft(HandState hand, ActRun act, SpotState spot, Vector3 fingersModel, float dt)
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

        if (hand.FingerJoints[HandState.Thumb] > 0 && editor.TryGet(hand.Fingers[HandState.Thumb * 3], out var thumb))
            Try(editor.ToWorld(thumb.Pos), HandGrip.PadShare * hand.PalmLength);

        var wanted = deepest > float.MinValue ? Math.Clamp(act.ShaftPush + deepest, 0f, ShaftPushMost) : 0f;
        act.ShaftPush = wanted > act.ShaftPush ? wanted : DeformMath.Ease(act.ShaftPush, wanted, ref act.ShaftPushVelocity, dt, 0.4f);

        // The middle of the palm where it was asked to be along the shaft: a little more of the way each frame.
        var middle = (corners[0] + corners[1] + corners[2] + corners[3]) * 0.25f;
        var off = act.ShaftS - ShaftNearest(spot, middle);
        if (float.IsFinite(off))
            act.ShaftSlide = Math.Clamp(act.ShaftSlide + off * MathF.Min(1f, dt * 12f), -ShaftPushMost, ShaftPushMost);

        // How far along the shaft the hand reaches toward the tip, fingers and thumb as they lie now: never past the
        // entrance of a socket it is in, where the other body is. At the base it may touch the skin round it, as any
        // hand going all the way down does.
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
        Span<Vector3> joints = stackalloc Vector3[HandGrip.Joints + 1];
        for (var finger = HandState.Thumb; finger <= HandState.Little; finger++)
        {
            var count = FingerPoints(hand, editor, finger, fingersModel, joints);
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

    /// <summary>
    /// A hand on a shaft: the shaft bends a little toward it, more the nearer the tip the hand is, and the body feels it
    /// as a pet for as long as it is stroked. Said anew every frame; gone once the hand lets go.
    /// </summary>
    /// <param name="push"> How much the hand takes it along, 0 to 1. </param>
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

        // While it is in a socket, the socket has it: nothing to bend.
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

            // Two hands on it: both pull, together no further than one would alone.
            state.TurnTarget = state.HeldStep == stepCount ? SoftParts.SoftLimit(state.TurnTarget + turn, ShaftBend * DeformMath.RadiansPerDegree * give / giveScratch.Count) : turn;
            state.OffTarget = Vector3.Zero;
            state.BulgeTarget = 0f;
            state.HeldStep = stepCount;
        }
    }
}
