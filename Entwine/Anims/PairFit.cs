using System;
using System.Numerics;

namespace Entwine.Anims;

/// <summary>
/// How two people of an animation are to each other when both stand on the same spot, as they do in the game: metres, on average over the time they play.
/// <paramref name="Gap"/> is the least there is between any bone of one and any of the other, <paramref name="Trunk"/> that between their trunks, <paramref name="Same"/> how far each
/// joint is from the other one's same joint. <paramref name="Lead"/> says who gives: above 0 the first, and the further from 0 the surer.
/// </summary>
internal readonly record struct PairFit(float Gap, float Trunk, float Same, float Lead)
{
    private const int Moments = 24, PerBone = 5, TrunkBones = 3;

    /// <summary> Seconds between two looks: six seconds in all, which is what a preview shows. </summary>
    private const float Every = 0.25f;

    /// <summary> Two poses to choose from for one person: they lie in each other, joint on joint. <paramref name="many"/>: among three and more, where nobody ever stands opposite. </summary>
    public bool SamePerson(bool many) => Trunk < 0.07f && Same < (many ? 0.18f : 0.11f);

    /// <summary> Both are made to stand on a spot of their own, one opposite the other, for on the same one they are inside each other. </summary>
    public bool OwnSpots => Trunk < 0.07f;

    public bool Touch => Gap < 0.22f;

    /// <summary> Two clips stay together when they are equally long, or one goes round a whole number of times in the other. </summary>
    public static bool InTime(float a, float b)
    {
        var (less, more) = a < b ? (a, b) : (b, a);
        if (more - less < 0.05f)
            return true;
        var times = less < 0.2f ? 0f : MathF.Round(more / less);
        return times >= 2f && MathF.Abs(more - times * less) < 0.02f * less;
    }

    /// <summary>
    /// How sure it is that the one <see cref="Lead"/> points to gives, 0.5 to 1. The weights come from 191 animations whose mods say who gives. Tried on mods that were left out
    /// of the sum they were right for about 165 of the 191, and for 131 of the 141 they gave 0.7 or more. It is about animations for adults, and says nothing about who holds whom in a hug.
    /// </summary>
    public float LeadSure => 1f / (1f + MathF.Exp(-MathF.Abs(Lead)));

    public static PairFit Of(PreviewClip a, PreviewClip b, ClipFacts factsA, ClipFacts factsB)
    {
        const int points = PerBone * 21;
        Span<Vector3> one = stackalloc Vector3[PreviewClip.Joints], two = stackalloc Vector3[PreviewClip.Joints];
        Span<Vector3> alongOne = stackalloc Vector3[points], alongTwo = stackalloc Vector3[points];
        Span<Vector3> hipsOne = stackalloc Vector3[Moments], hipsTwo = stackalloc Vector3[Moments];
        var (gap, trunk, same, lead) = (0f, 0f, 0f, 0f);
        for (var k = 0; k < Moments; k++)
        {
            a.At(k * Every, one);
            b.At(k * Every, two);
            Along(one, alongOne);
            Along(two, alongTwo);
            var (least, inner) = (float.MaxValue, float.MaxValue);
            for (var i = 0; i < points; i++)
                for (var j = 0; j < points; j++)
                {
                    var far = Vector3.DistanceSquared(alongOne[i], alongTwo[j]);
                    least = MathF.Min(least, far);
                    if (i < TrunkBones * PerBone && j < TrunkBones * PerBone)
                        inner = MathF.Min(inner, far);
                }

            (gap, trunk) = (gap + MathF.Sqrt(least) / Moments, trunk + MathF.Sqrt(inner) / Moments);
            for (var j = 0; j < one.Length; j++)
                same += Vector3.Distance(one[j], two[j]) / (Moments * one.Length);

            (hipsOne[k], hipsTwo[k]) = (one[(int)FigureJoint.Hips], two[(int)FigureJoint.Hips]);
            lead += (1.17f * (Faces(one, two) - Faces(two, one)) + 1.94f * (Upright(one) - Upright(two)) + 1.25f * (hipsOne[k].Y - hipsTwo[k].Y)) / Moments;
        }

        lead += 0.62f * (MathF.Min(factsA.ShaftMoves, 60f) - MathF.Min(factsB.ShaftMoves, 60f)) / 60f - 1.47f * (MathF.Min(factsA.Open, 1f) - MathF.Min(factsB.Open, 1f));
        lead += 1.23f * 20f * (MathF.Min(Sway(hipsOne), 0.05f) - MathF.Min(Sway(hipsTwo), 0.05f));
        return new PairFit(gap, trunk, same, float.IsFinite(lead) ? lead : 0f);
    }

    /// <summary> Points along every bone, the trunk's first. </summary>
    private static void Along(ReadOnlySpan<Vector3> joints, Span<Vector3> points)
    {
        for (var i = 0; i < PreviewClip.Lines.Length; i++)
        {
            var (from, to) = PreviewClip.Lines[i];
            for (var k = 0; k < PerBone; k++)
                points[i * PerBone + k] = Vector3.Lerp(joints[(int)from], joints[(int)to], k / (PerBone - 1f));
        }
    }

    /// <summary> How much the front of one's hips is turned to the other's hips: 1 straight at them, -1 away. </summary>
    private static float Faces(ReadOnlySpan<Vector3> one, ReadOnlySpan<Vector3> other)
    {
        var up = one[(int)FigureJoint.Waist] - one[(int)FigureJoint.Hips];
        var front = Vector3.Cross(one[(int)FigureJoint.HipL] - one[(int)FigureJoint.HipR], up);
        var way = other[(int)FigureJoint.Hips] - one[(int)FigureJoint.Hips];
        return Vector3.Dot(front, way) / MathF.Max(front.Length() * way.Length(), 1e-6f);
    }

    private static float Upright(ReadOnlySpan<Vector3> one)
    {
        var up = one[(int)FigureJoint.Neck] - one[(int)FigureJoint.Hips];
        return up.Y / MathF.Max(up.Length(), 1e-6f);
    }

    /// <summary> How far the hips go to and fro, as the spread round their middle. </summary>
    private static float Sway(ReadOnlySpan<Vector3> hips)
    {
        var middle = Vector3.Zero;
        foreach (var at in hips)
            middle += at / hips.Length;
        var spread = 0f;
        foreach (var at in hips)
            spread += Vector3.DistanceSquared(at, middle) / hips.Length;
        return MathF.Sqrt(spread);
    }
}
