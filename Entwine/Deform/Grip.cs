using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Entwine.Deform;

/// <summary> Something fingers close onto: how far a point is above its skin, below zero inside. </summary>
internal interface IGripSurface
{
    float Distance(Vector3 point);
}

/// <summary> What a holding hand has under it, as far as its fingers need to know. </summary>
internal struct GripSurface : IGripSurface
{
    /// <summary> The point on the skin under the middle of the palm, and the way the skin faces there (unit length). </summary>
    public Vector3 Point, Normal;

    /// <summary> The radius of the ball, or of the limb. 0 for something flat. </summary>
    public float Round;

    /// <summary> For a limb: the way it runs, unit length, at a right angle to <see cref="Normal"/>. </summary>
    public Vector3 Axis;

    /// <summary> For a ball: how far it stands out from the body it is part of. </summary>
    public float Floor;

    /// <summary> For something that stands on the ground, as a foot: a point of the ground and the way up from it (unit length). </summary>
    public Vector3 Ground, Up;

    /// <summary> Where a measured place's outer skin is (see <see cref="SkinProfile"/>). </summary>
    public SkinView Skin, SkinWas, Twin;

    /// <summary> The body's real skin, as its models show it (see <see cref="TouchSkin"/>): where it is near, it is what counts, before any shape or outer skin. </summary>
    public RealSkinView Real;

    /// <summary> How much the measured outer skin counts here, 0 to 1, the one before it included; all of it where the real skin is known. </summary>
    public readonly float SkinShare => Real.On ? 1f : Skin.Profile == null ? 0f : Math.Clamp(Skin.Share + (SkinWas.Profile != null ? SkinWas.Share : 0f), 0f, 1f);

    /// <summary> True where what is under the hand was measured from the models: a measured outer skin or the real skin. </summary>
    public readonly bool Measured => Real.On || Skin.Profile != null;

    /// <summary> How far a point is above the skin; below zero, inside the body. </summary>
    public readonly float Distance(Vector3 point)
    {
        if (Real.On && Real.Distance(point, out _) is var real && float.IsFinite(real))
            return Up != Vector3.Zero ? MathF.Min(real, Vector3.Dot(point - Ground, Up)) : real;

        var shape = ShapeDistance(point);
        var distance = Up != Vector3.Zero ? MathF.Min(shape, Vector3.Dot(point - Ground, Up)) : shape;
        return Skin.Profile == null ? distance : OnSkin(distance, point);
    }

    /// <summary> As far out as the measured outer skin says, where it says further out than <paramref name="distance"/>. </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private readonly float OnSkin(float distance, Vector3 point)
    {
        distance = Skin.Union(distance, point);
        if (SkinWas.Profile != null)
            distance = SkinWas.Union(distance, point);
        return Twin.Profile != null ? Twin.Union(distance, point) : distance;
    }

    private readonly float ShapeDistance(Vector3 point)
    {
        var above = Vector3.Dot(point - Point, Normal);
        if (!(Round > 1e-5f))
            return above;

        var from = point - (Point - Normal * Round);
        if (Axis != Vector3.Zero)
            return (from - Axis * Vector3.Dot(from, Axis)).Length() - Round;

        var ball = from.Length() - Round;
        return Floor > 0f ? MathF.Min(ball, above + Floor) : ball;
    }
}

/// <summary> Another hand, as the fingers of the hand that holds it find it. </summary>
internal struct HandSurface : IGripSurface
{
    /// <summary> The palm's core: two corners at the wrist, then the little finger's and the index finger's knuckles. </summary>
    public Vector3 WristA, WristB, KnuckleA, KnuckleB;

    /// <summary> How far the palm's skin is from its core: half the hand's thickness. </summary>
    public float PalmRound;

    /// <summary> Round pieces of thumb and fingers, each from one end to the next: <see cref="Pieces"/> of them, and how thick they are about their middle line. </summary>
    public PieceEnds Ends;
    public int Pieces;
    public float PieceRound;

    /// <summary> The palm's core laid out from a wrist and its knuckles, narrower at the wrist (<see cref="WristShare"/>). </summary>
    public static HandSurface Of(Vector3 wrist, Vector3 index, Vector3 little, float palmRound, float pieceRound)
    {
        var half = (index - little) * 0.5f;
        var surface = new HandSurface { WristA = wrist + half * WristShare, WristB = wrist - half * WristShare, KnuckleA = little, KnuckleB = index, PalmRound = palmRound, PieceRound = pieceRound };
        return surface;
    }

    /// <summary> How wide a palm is at the wrist, as a share of how wide it is at the knuckles. </summary>
    public const float WristShare = 0.6f;

    /// <summary> Adds a round piece from one point to another, while there is room. </summary>
    public void Add(Vector3 from, Vector3 to)
    {
        if (Pieces >= PieceEnds.Length / 2)
            return;
        Ends[2 * Pieces] = from;
        Ends[2 * Pieces + 1] = to;
        Pieces++;
    }

    private readonly float PalmDistance(Vector3 point)
        => MathF.Min(Vector3.Distance(point, ClosestOnTriangle(point, WristA, WristB, KnuckleA)),
                     Vector3.Distance(point, ClosestOnTriangle(point, WristA, KnuckleA, KnuckleB))) - PalmRound;

    public readonly float Distance(Vector3 point)
    {
        var d = PalmDistance(point);
        for (var i = 0; i < Pieces; i++)
            d = MathF.Min(d, Segment(point, Ends[2 * i], Ends[2 * i + 1]) - PieceRound);
        return d;
    }

    private static float Segment(Vector3 p, Vector3 a, Vector3 b)
    {
        var ab = b - a;
        var length = ab.LengthSquared();
        var t = length < 1e-14f ? 0f : Math.Clamp(Vector3.Dot(p - a, ab) / length, 0f, 1f);
        return Vector3.Distance(p, a + ab * t);
    }

    /// <summary> The point of a triangle closest to a point (as in Ericson, Real-Time Collision Detection, 5.1.5). </summary>
    private static Vector3 ClosestOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        var ab = b - a;
        var ac = c - a;
        var ap = p - a;
        var d1 = Vector3.Dot(ab, ap);
        var d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0f && d2 <= 0f)
            return a;

        var bp = p - b;
        var d3 = Vector3.Dot(ab, bp);
        var d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0f && d4 <= d3)
            return b;

        var vc = d1 * d4 - d3 * d2;
        if (vc <= 0f && d1 >= 0f && d3 <= 0f)
            return a + ab * (d1 / (d1 - d3));

        var cp = p - c;
        var d5 = Vector3.Dot(ab, cp);
        var d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0f && d5 <= d6)
            return c;

        var vb = d5 * d2 - d1 * d6;
        if (vb <= 0f && d2 >= 0f && d6 <= 0f)
            return a + ac * (d2 / (d2 - d6));

        var va = d3 * d6 - d5 * d4;
        if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f)
            return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));

        var denominator = 1f / (va + vb + vc);
        return a + ab * (vb * denominator) + ac * (vc * denominator);
    }
}

/// <summary> What a hand's fingers are measured by. </summary>
internal static class HandGrip
{
    /// <summary> As many joints as a finger has at the most. </summary>
    public const int Joints = 3;

    /// <summary> How far above the skin a finger's bone lies when its pad is on it, as a share of the hand's length (wrist to the middle finger's base). </summary>
    public const float PadShare = 0.07f;
}

/// <summary> Room for the ends of a hand's round pieces: two for each of its thumb's and fingers' pieces. </summary>
[InlineArray(Length)]
internal struct PieceEnds
{
    public const int Length = 32;
    private Vector3 first;
}
