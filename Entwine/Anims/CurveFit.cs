using System;
using System.Numerics;

namespace Entwine.Anims;

/// <summary> Smooth curves through many samples with few points: evenly spaced cubic B-splines, fitted for the least error over all samples.
/// A loop goes round: its last point is next to its first, so it closes by itself. </summary>
internal static class CurveFit
{
    /// <summary> How many points a curve of this many stretches has. </summary>
    public static int Points(int stretches, bool loop) => loop ? stretches : stretches + 3;

    /// <summary> How much the four points round a place along the curve (0 to the number of stretches) count, and the first of them. </summary>
    public static int Weights(float along, int stretches, bool loop, Span<float> weights)
    {
        var at = Math.Clamp((int)along, 0, stretches - 1);
        var f = along - at;
        var g = 1f - f;
        weights[0] = g * g * g / 6f;
        weights[1] = (3f * f * f * f - 6f * f * f + 4f) / 6f;
        weights[2] = (3f * g * g * g - 6f * g * g + 4f) / 6f;
        weights[3] = f * f * f / 6f;
        return loop ? at + stretches - 1 : at;
    }

    /// <summary> The number a curve has at a place, of points that lie <paramref name="each"/> apart. </summary>
    public static float At(ReadOnlySpan<float> points, int channel, int each, int stretches, bool loop, int first, ReadOnlySpan<float> weights)
    {
        var sum = 0f;
        for (var k = 0; k < 4; k++)
            sum += weights[k] * points[(loop ? (first + k) % stretches : first + k) * each + channel];
        return sum;
    }

    /// <summary> Where each sample lies along the curve and what it takes of which points, worked out once for all rows of a length. </summary>
    internal sealed class Plan
    {
        public readonly int Samples, Stretches, Count;
        public readonly bool Loop;
        private readonly int[] first;
        private readonly float[] weights;

        public Plan(int samples, int stretches, bool loop)
        {
            (Samples, Stretches, Loop, Count) = (samples, stretches, loop, Points(stretches, loop));
            first = new int[samples];
            weights = new float[4 * samples];
            for (var s = 0; s < samples; s++)
                first[s] = Weights(Along(s), stretches, loop, weights.AsSpan(4 * s, 4));
        }

        /// <summary> A loop's samples go up to one before the beginning again; else the first and the last are the ends. </summary>
        public float Along(int sample) => Loop ? (float)sample * Stretches / Samples : Samples > 1 ? (float)sample * Stretches / (Samples - 1) : 0f;

        private int Point(int sample, int k) => Loop ? (first[sample] + k) % Stretches : first[sample] + k;

        public void Evaluate(ReadOnlySpan<float> points, Span<float> into)
        {
            for (var s = 0; s < Samples; s++)
            {
                var sum = 0f;
                for (var k = 0; k < 4; k++)
                    sum += weights[4 * s + k] * points[Point(s, k)];
                into[s] = sum;
            }
        }

        private void Gather(ReadOnlySpan<float> samples, Span<float> into)
        {
            into.Clear();
            for (var s = 0; s < Samples; s++)
                for (var k = 0; k < 4; k++)
                    into[Point(s, k)] += weights[4 * s + k] * samples[s];
        }

        /// <summary> The points of the curve nearest to the samples (least squares, by conjugate gradients from a good first guess). </summary>
        public float[] Fit(ReadOnlySpan<float> samples)
        {
            var points = new float[Count];
            for (var i = 0; i < Count; i++)
            {
                // A point lies one stretch before where it counts most in an open curve.
                var along = Loop ? i : Math.Clamp(i - 1, 0, Stretches);
                var sample = Loop ? (int)((float)along * Samples / Stretches + 0.5f) % Samples : (int)((float)along * (Samples - 1) / Stretches + 0.5f);
                points[i] = samples[Math.Min(sample, Samples - 1)];
            }

            var rest = new float[Samples];
            var residual = new float[Count];
            var way = new float[Count];
            var pulled = new float[Count];
            Evaluate(points, rest);
            for (var s = 0; s < Samples; s++)
                rest[s] = samples[s] - rest[s];
            Gather(rest, residual);
            residual.CopyTo(way, 0);
            var size = Dot(residual, residual);
            var enough = size * 1e-8f + 1e-16f;
            for (var step = 0; step < 40 && size > enough; step++)
            {
                Evaluate(way, rest);
                var along = Dot(rest, rest);
                if (!(along > 1e-20f))
                    break;

                var far = size / along;
                Gather(rest, pulled);
                for (var i = 0; i < Count; i++)
                {
                    points[i] += far * way[i];
                    residual[i] -= far * pulled[i];
                }

                var next = Dot(residual, residual);
                var turn = next / size;
                size = next;
                for (var i = 0; i < Count; i++)
                    way[i] = residual[i] + turn * way[i];
            }

            return points;
        }

        private static float Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
        {
            var sum = 0f;
            var i = 0;
            for (; i + Vector<float>.Count <= a.Length; i += Vector<float>.Count)
                sum += Vector.Dot(new Vector<float>(a[i..]), new Vector<float>(b[i..]));
            for (; i < a.Length; i++)
                sum += a[i] * b[i];
            return sum;
        }
    }
}
