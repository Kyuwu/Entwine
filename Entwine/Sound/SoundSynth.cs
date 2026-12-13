using System;
using System.Collections.Generic;

namespace Entwine.Sound;

/// <summary> Entwine's own sounds, made here from noise, tones and bubbles: a plap of skin on skin, a wet gulp for a mouth, and a spurt for each pulse of a climax. </summary>
internal static class SoundSynth
{
    public const int Rate = 48000;

    /// <summary> The sounds of one kind. </summary>
    public static List<SoundClip> Make(SoundKind kind) => kind switch
    {
        SoundKind.Plap => Plaps(),
        SoundKind.Mouth => Mouth(),
        SoundKind.Cum => Cum(),
        _ => [],
    };

    /// <summary> Skin on skin: two quick slaps of noise a few milliseconds apart, a low thud under them, a little wet. </summary>
    public static List<SoundClip> Plaps() => Make(6, 101, Plap, 1f);

    /// <summary> A mouth: a low gulp, then air and spit drawn in, with small bubbles. </summary>
    public static List<SoundClip> Mouth() => Make(5, 202, Gulp, 0.7f);

    /// <summary> A pulse of a climax: a spurt that falls in pitch, a low squelch and many bubbles, then a drip or two. </summary>
    public static List<SoundClip> Cum() => Make(4, 303, Spurt, 0.85f);

    private static List<SoundClip> Make(int count, int seed, Func<Random, float[]> make, float level)
    {
        var clips = new List<SoundClip>();
        var random = new Random(seed);
        for (var k = 0; k < count; k++)
            clips.Add(new SoundClip(Finish(make(random), level), 1, Rate));
        return clips;
    }

    private static float[] Plap(Random random)
    {
        var pitch = Between(random, 0.88f, 1.14f);
        var samples = new float[(int)(0.22f * Rate)];

        Noise(samples, random, 0f, 0.09f, 1300f * pitch, 950f * pitch, 1.1f, 0.0005f, 0.02f, 1f);
        Noise(samples, random, Between(random, 0.006f, 0.011f), 0.1f, 850f * pitch, 650f * pitch, 1f, 0.001f, 0.03f, 0.65f);

        Noise(samples, random, 0f, 0.03f, 3800f, 3200f, 1.3f, 0.0003f, 0.005f, 0.18f);
        Tone(samples, 0f, 190f * pitch, 95f, 0.026f, 0.28f);
        Noise(samples, random, 0.002f, 0.24f, 380f * pitch, 280f * pitch, 0.9f, 0.003f, 0.045f, 0.5f);

        var bubbles = 2 + random.Next(3);
        for (var k = 0; k < bubbles; k++)
            Bubble(samples, Between(random, 0.008f, 0.05f), Between(random, 700f, 2200f), Between(random, 0.06f, 0.14f));
        return samples;
    }

    private static float[] Gulp(Random random)
    {
        var pitch = Between(random, 0.85f, 1.2f);
        var seconds = Between(random, 0.28f, 0.36f);
        var samples = new float[(int)(seconds * Rate)];

        Tone(samples, 0f, 420f * pitch, 190f * pitch, 0.028f, 0.6f);
        Bubble(samples, 0.004f, Between(random, 340f, 480f) * pitch, 0.5f);
        Noise(samples, random, 0f, 0.05f, 1500f, 900f, 0.8f, 0.001f, 0.012f, 0.3f);

        Noise(samples, random, 0.02f, seconds - 0.02f, 520f * pitch, 1500f * pitch, 0.3f, 0.05f, seconds * 0.38f, 0.6f, flutter: 0.5f);
        Noise(samples, random, 0.02f, seconds - 0.02f, 2400f, 3200f, 0.6f, 0.06f, seconds * 0.3f, 0.15f, flutter: 0.7f);

        var bubbles = 10 + random.Next(7);
        for (var k = 0; k < bubbles; k++)
        {
            var at = Between(random, 0.02f, seconds * 0.8f);
            Bubble(samples, at, Log(random, 600f, 3200f), Between(random, 0.1f, 0.3f) * (1f - 0.7f * at / seconds));
        }

        if (random.Next(2) == 0)
            Bubble(samples, seconds * 0.82f, Between(random, 800f, 1200f), 0.3f);
        return samples;
    }

    private static float[] Spurt(Random random)
    {
        var pitch = Between(random, 0.9f, 1.15f);
        var seconds = Between(random, 0.55f, 0.7f);
        var samples = new float[(int)(seconds * Rate)];

        Noise(samples, random, 0f, 0.45f, 2600f * pitch, 700f * pitch, 0.6f, 0.012f, 0.12f, 0.7f, flutter: 0.3f);
        Noise(samples, random, 0f, 0.4f, 260f * pitch, 180f * pitch, 0.7f, 0.008f, 0.09f, 0.4f);
        Tone(samples, 0f, 120f * pitch, 70f, 0.05f, 0.25f);

        var bubbles = 36 + random.Next(14);
        for (var k = 0; k < bubbles; k++)
        {
            var at = 0.015f - 0.15f * MathF.Log(1f - (float)random.NextDouble() * 0.96f);
            if (at >= seconds - 0.05f)
                continue;

            var share = at / seconds;
            Bubble(samples, at, Log(random, 500f, 4000f) * (1f - 0.4f * share), Between(random, 0.08f, 0.3f) * MathF.Exp(-at / 0.25f));
        }

        var drips = 1 + random.Next(2);
        for (var k = 0; k < drips; k++)
            Bubble(samples, Between(random, 0.6f, 0.85f) * seconds, Between(random, 900f, 1800f), 0.2f);
        return samples;
    }

    /// <summary> Adds noise let through one band, whose middle goes from <paramref name="from"/> to <paramref name="to"/> Hz over <paramref name="seconds"/>. </summary>
    private static void Noise(float[] samples, Random random, float start, float seconds, float from, float to, float width, float attack, float decay, float gain, float flutter = 0f)
    {
        var first = (int)(start * Rate);
        var count = Math.Min((int)(seconds * Rate), samples.Length - first);
        if (count <= 0)
            return;

        var burst = new float[count];
        var (low, band, slow, most) = (0f, 0f, 0f, 1e-6f);
        for (var i = 0; i < count; i++)
        {
            var t = i / (float)Rate;
            var share = i / (float)Math.Max(count - 1, 1);
            var middle = from * MathF.Pow(to / from, share);
            var f = 2f * MathF.Sin(MathF.PI * MathF.Min(middle, Rate / 6.5f) / Rate);
            var noise = (float)(random.NextDouble() * 2.0 - 1.0);
            low += f * band;
            band += f * (noise - low - width * band);

            slow += ((float)(random.NextDouble() * 2.0 - 1.0) - slow) * 0.004f;
            var uneven = 1f + flutter * Math.Clamp(slow * 14f, -1f, 1f);
            var envelope = MathF.Min(1f, t / attack) * MathF.Exp(-t / decay) * MathF.Min(1f, (count - i) / (0.004f * Rate));
            burst[i] = band * envelope * uneven;
            most = MathF.Max(most, MathF.Abs(burst[i]));
        }

        for (var i = 0; i < count; i++)
            samples[first + i] += burst[i] * (gain / most);
    }

    /// <summary> Adds a low tone that falls from one pitch to another as it dies away: the thud of something soft. </summary>
    private static void Tone(float[] samples, float start, float from, float to, float decay, float gain)
    {
        var first = (int)(start * Rate);
        var count = Math.Min((int)(decay * 7f * Rate), samples.Length - first);
        var phase = 0f;
        for (var i = 0; i < count; i++)
        {
            var t = i / (float)Rate;
            var pitch = to + (from - to) * MathF.Exp(-t / (decay * 0.6f));
            phase += 2f * MathF.PI * pitch / Rate;
            samples[first + i] += MathF.Sin(phase) * MathF.Min(1f, t / 0.002f) * MathF.Exp(-t / decay) * gain;
        }
    }

    /// <summary> Adds one bubble of air in something wet: a tone that rises a little while it dies away, the faster the higher it is. </summary>
    private static void Bubble(float[] samples, float start, float pitch, float gain)
    {
        var first = (int)(start * Rate);
        var damping = 0.13f * pitch + 0.0072f * MathF.Pow(pitch, 1.5f);
        var count = Math.Min((int)(6.9f / damping * Rate), samples.Length - first);
        var phase = 0f;
        for (var i = 0; i < count; i++)
        {
            var t = i / (float)Rate;
            phase += 2f * MathF.PI * pitch * (1f + 0.1f * damping * t) / Rate;
            samples[first + i] += MathF.Sin(phase) * MathF.Min(1f, t / 0.0006f) * MathF.Exp(-damping * t) * gain;
        }
    }

    /// <summary> Rounds the loudest peaks off, brings the whole to one loudness, and lets the end die away. </summary>
    private static float[] Finish(float[] samples, float level)
    {
        var most = 1e-6f;
        foreach (var s in samples)
            most = MathF.Max(most, MathF.Abs(s));

        var fade = Math.Min(samples.Length, (int)(0.012f * Rate));
        for (var i = 0; i < samples.Length; i++)
        {
            var end = MathF.Min(1f, (samples.Length - 1 - i) / (float)fade);
            samples[i] = MathF.Tanh(1.6f * samples[i] / most) / MathF.Tanh(1.6f) * Peak * level * end;
        }

        return samples;
    }

    /// <summary> As loud as the loudest sample of the loudest kind is. </summary>
    public const float Peak = 0.8f;

    private static float Between(Random random, float from, float to) => from + (to - from) * (float)random.NextDouble();

    /// <summary> A pitch between two, as likely low as high to the ear. </summary>
    private static float Log(Random random, float from, float to) => from * MathF.Pow(to / from, (float)random.NextDouble());
}
