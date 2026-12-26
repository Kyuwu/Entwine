using System;
using System.Collections.Generic;
using System.Linq;

namespace Entwine.Anims;

/// <summary>
/// Which makes are of one animation, by how they move. Names alone put another animation under a picture, or the two people of the same one the other way round: here every make is held
/// against the one that is shown.
/// </summary>
internal static class Makes
{
    /// <summary> Two clips this far apart, in metres a joint, are clearly not the same movement; the same one for a big man and for a small woman stays well under it. </summary>
    public const float Unlike = 0.27f;

    /// <summary> And this far when somebody else in it is this much further off. </summary>
    private const float Unlikely = 0.2f, Further = 0.4f;

    /// <summary>
    /// Who in <paramref name="make"/> is who in <paramref name="shown"/>: for each person shown the place of the one who moves like that. As they stand, unless another way fits clearly better.
    /// Also how far they are apart that way.
    /// </summary>
    public static int[] Order(IReadOnlyList<ClipFacts> shown, IReadOnlyList<ClipFacts> make, out float[] off)
    {
        var count = shown.Count;
        var far = new float[count, count];
        for (var i = 0; i < count; i++)
            for (var j = 0; j < count; j++)
                far[i, j] = Off(shown[i], make[j]);

        var straight = Enumerable.Range(0, count).ToArray();
        var (best, least) = (straight, Sum(straight));
        var other = 0.6f * least;
        if (least > 0.1f * count)
            Try(new int[count], 0, 0, 0f);
        off = best.Select((j, i) => far[i, j]).ToArray();
        return best;

        float Sum(int[] order) => order.Select((j, i) => far[i, j]).Sum();

        void Try(int[] order, int person, int used, float sum)
        {
            if (sum >= other)
                return;
            if (person == count)
            {
                (best, other) = ([.. order], sum);
                return;
            }

            for (var j = 0; j < count; j++)
            {
                if ((used >> j & 1) != 0)
                    continue;
                order[person] = j;
                Try(order, person + 1, used | 1 << j, sum + far[person, j]);
            }
        }
    }

    /// <summary> True when nobody in a make moves like the one shown: then it is another animation, whatever it is called. </summary>
    public static bool Another(float[] off) => off.Min() is var least && (least > Unlike || least > Unlikely && off.Max() > Further);

    /// <summary> True when two makes are the same clips, or the same movement written down once more, whoever is first. </summary>
    public static bool Same(IReadOnlyList<ClipFacts> one, IReadOnlyList<ClipFacts> two)
    {
        if (one.Count != two.Count)
            return false;

        Span<bool> taken = stackalloc bool[two.Count];
        foreach (var clip in one)
        {
            var at = -1;
            for (var j = 0; at < 0 && j < two.Count; j++)
                if (!taken[j] && Same(clip, two[j]))
                    at = j;
            if (at < 0)
                return false;
            taken[at] = true;
        }

        return true;
    }

    public static bool Same(ClipFacts one, ClipFacts two)
        => one.Key == two.Key || one.Model == two.Model && MathF.Abs(one.Seconds - two.Seconds) < Late && one.Shape is { } a && two.Shape is { } b && a.Same(b);

    /// <summary> Seconds two clips of one movement can differ. </summary>
    public const float Late = 0.02f;

    /// <summary> Nothing can be said about a clip that has no shape: then names are believed. </summary>
    private static float Off(ClipFacts one, ClipFacts two) => one.Key == two.Key || one.Shape is not { } a || two.Shape is not { } b ? 0f : a.Off(b);

    /// <summary> A make with its people in another order. </summary>
    public static AnimVariant Turned(AnimVariant make, int[] order, float[] off) => make with { Parts = [.. order.Select(j => make.Parts[j])], Off = off.Max() };
}
