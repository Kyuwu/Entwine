using System;
using System.Collections.Generic;

namespace Entwine.Sound;

/// <summary>
/// Stand-in sounds, made here from noise and tones, for while no mod gives its own: a plap, a wet one for a mouth, and
/// a gush for each pulse of a climax. A few of each, a little different, so they do not sound the same every time. No
/// files, no recordings: nothing of anyone else's.
/// </summary>
internal static class SoundSynth
{
    public const int Rate = 48000;

    /// <summary> Short knocks of skin on skin: a soft thump under a slap of noise. </summary>
    public static List<SoundClip> Plaps() => Make(4, 101, (random, k) => Plap(random, 1f + 0.06f * k));

    /// <summary> Wet sounds for a mouth: noise that opens and closes, with a little wobble. </summary>
    public static List<SoundClip> Mouth() => Make(3, 202, (random, k) => Wet(random, 0.22f + 0.03f * k));

    /// <summary> A gush for a pulse of a climax: low, bubbly, longer. </summary>
    public static List<SoundClip> Cum() => Make(3, 303, (random, k) => Gush(random, 0.42f + 0.05f * k));

    private static List<SoundClip> Make(int count, int seed, Func<Random, int, float[]> make)
    {
        var clips = new List<SoundClip>();
        var random = new Random(seed);
        for (var k = 0; k < count; k++)
            clips.Add(new SoundClip(make(random, k), 1, Rate));
        return clips;
    }

    private static float[] Plap(Random random, float pitch)
    {
        var length = (int)(0.14f * Rate);
        var samples = new float[length];
        var low = 0f;
        for (var i = 0; i < length; i++)
        {
            var t = i / (float)Rate;
            var noise = (float)(random.NextDouble() * 2.0 - 1.0);
            low += (noise - low) * 0.35f;
            var slap = low * MathF.Exp(-t / 0.016f);
            var thump = MathF.Sin(2f * MathF.PI * 105f * pitch * t) * MathF.Exp(-t / 0.035f);
            samples[i] = 0.75f * slap + 0.55f * thump;
        }

        return Normalise(samples, 0.8f);
    }

    private static float[] Wet(Random random, float seconds)
    {
        var length = (int)(seconds * Rate);
        var samples = new float[length];
        var low = 0f;
        for (var i = 0; i < length; i++)
        {
            var t = i / (float)Rate;
            var share = t / seconds;
            var noise = (float)(random.NextDouble() * 2.0 - 1.0);
            var open = 0.05f + 0.25f * MathF.Sin(MathF.PI * share);
            low += (noise - low) * open;
            var envelope = MathF.Sin(MathF.PI * share) * (0.7f + 0.3f * MathF.Sin(2f * MathF.PI * 28f * t));
            samples[i] = low * envelope;
        }

        return Normalise(samples, 0.6f);
    }

    private static float[] Gush(Random random, float seconds)
    {
        var length = (int)(seconds * Rate);
        var samples = new float[length];
        var low = 0f;
        var bubbles = 3 + random.Next(2);
        for (var i = 0; i < length; i++)
        {
            var t = i / (float)Rate;
            var share = t / seconds;
            var noise = (float)(random.NextDouble() * 2.0 - 1.0);
            low += (noise - low) * 0.08f;
            var bubble = 0.55f + 0.45f * MathF.Sin(2f * MathF.PI * bubbles * share * share);
            var fall = MathF.Sin(2f * MathF.PI * (70f - 25f * share) * t) * 0.35f;
            var envelope = MathF.Min(1f, share * 12f) * MathF.Exp(-share * 2.2f);
            samples[i] = (low * bubble + fall) * envelope;
        }

        return Normalise(samples, 0.7f);
    }

    private static float[] Normalise(float[] samples, float peak)
    {
        var most = 1e-6f;
        foreach (var s in samples)
            most = MathF.Max(most, MathF.Abs(s));
        for (var i = 0; i < samples.Length; i++)
            samples[i] *= peak / most;
        return samples;
    }
}
