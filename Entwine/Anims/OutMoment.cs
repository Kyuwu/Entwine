using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Anims;

/// <summary>
/// The moment of an animation for two at which the one who gives is just out: where it stands still while Outside is picked, or nothing yet (<see cref="OutHold"/>). By the hips of the two, as both are made to
/// measure: the first moment at which they are about as far apart as the strokes take them. Not the furthest of all: a long one has them walk up to each other, or change places. Pure arithmetic, for a worker.
/// </summary>
internal static class OutMoment
{
    /// <summary> Moments a second that are looked at, and how much of it, in seconds: its first strokes. </summary>
    private const float PerSecond = 30f, Looked = 12f;

    /// <summary> Out is this share of the way from where the hips are nearest to where a stroke has them, and a stroke is no longer than this, in metres. </summary>
    private const float Share = 0.85f, Longest = 0.16f;

    /// <summary> Strokes shorter than this are none, in metres: it stands still as it begins. </summary>
    private const float Least = 0.012f;

    /// <summary> Hips that never come nearer than this, in metres, have nothing to do with each other. </summary>
    private const float Near = 0.42f;

    /// <summary> The same for a cast of two and the bodies it was made to measure for, in that order. Null for any other cast, and for an everyday one: nothing goes in there. </summary>
    public static double? Of(IReadOnlyList<FittedMotion> cast, IReadOnlyList<AnimBody> bodies)
        => cast is [{ Everyday: false } one, { Everyday: false } two] && bodies.Count >= 2 ? Of(one, bodies[0], two, bodies[1]) : null;

    /// <summary> Null where there is nothing to be out of: the hips are never near each other, or those of one are at the other's head. </summary>
    public static double? Of(FittedMotion one, in AnimBody first, FittedMotion two, in AnimBody second)
    {
        var longest = MathF.Max(one.Motion.Duration, two.Motion.Duration);
        if (!(longest > 0f))
            return null;

        var (a, b) = (new Figure(one.Motion, first.Bones, one), new Figure(two.Motion, second.Bones, two));
        var count = Math.Clamp((int)(MathF.Min(longest, Looked) * PerSecond), 1, (int)(Looked * PerSecond));
        var far = new float[count];
        var (hips, heads) = (0f, 0f);
        for (var s = 0; s < count; s++)
        {
            a.At(AnimPlay.TimeOf(one.Motion, longest, s / PerSecond), null, true);
            b.At(AnimPlay.TimeOf(two.Motion, longest, s / PerSecond), null, true);
            var (hipsA, hipsB) = (a.Place(Figure.FirstOfTrunk) * first.Size, b.Place(Figure.FirstOfTrunk) * second.Size);
            far[s] = Vector3.Distance(hipsA, hipsB);
            hips += far[s];
            heads += MathF.Min(Vector3.Distance(hipsA, b.Place(Figure.Head) * second.Size), Vector3.Distance(hipsB, a.Place(Figure.Head) * first.Size));
        }

        return heads < hips ? null : Of(far) is { } at ? at / (double)PerSecond : null;
    }

    /// <summary> Which of these moments it is, by how far apart the hips are at each. </summary>
    internal static int? Of(ReadOnlySpan<float> far)
    {
        var (least, most) = (float.MaxValue, 0f);
        foreach (var metres in far)
            (least, most) = (MathF.Min(least, metres), MathF.Max(most, metres));
        if (!(least <= Near) || !float.IsFinite(most))
            return null;

        var way = MathF.Min(most - least, Longest);
        if (way < Least)
            return 0;

        for (var s = 0; s < far.Length; s++)
        {
            if (far[s] < least + Share * way)
                continue;

            // On to the end of that stroke, where the hips turn: there it stands best.
            while (s > 0 && s + 1 < far.Length && far[s + 1] > far[s] && far[s] < least + Longest)
                s++;
            return s;
        }

        return 0;
    }
}
