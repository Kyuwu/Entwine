using System;

namespace Entwine.Sound;

/// <summary> What a sound is for: a stroke at its deepest point, the same in a mouth, a pulse of a climax, a moan now and then. </summary>
internal enum SoundKind
{
    Plap,
    Mouth,
    Cum,
    Moan,
}

/// <summary> Keeps a mix under the top by turning all of it down for a moment: many loud sounds at once stay whole, where the sound card would cut them flat. </summary>
internal sealed class SoundLimit
{
    /// <summary> The loudest a sample goes out; how long the mix stays down after a peak, and how long it then takes to come back up, in seconds. </summary>
    public const float Top = 0.95f, Stays = 0.04f, Back = 0.15f;

    private readonly float step = 1f - MathF.Exp(-1f / (Back * SoundVoice.MixRate));
    private float gain = 1f;
    private int held;

    /// <summary> Left and right in turns, as the mixer has them; both are turned down alike. A mix that stays under the top goes out untouched. </summary>
    public void Apply(Span<float> stereo)
    {
        for (var i = 0; i + 1 < stereo.Length; i += 2)
        {
            var loud = MathF.Max(MathF.Abs(stereo[i]), MathF.Abs(stereo[i + 1]));
            // Staying down between the peaks of one loud sound keeps its waves whole: coming up at once would press every top flat anew.
            if (held > 0)
                held--;
            else
                gain += (1f - gain) * step;

            // So close to all of it, it is all of it: a float would never get there by itself.
            if (gain > 0.9995f)
                gain = 1f;

            if (loud * gain > Top)
                (gain, held) = (Top / loud, (int)(Stays * SoundVoice.MixRate));
            if (gain >= 0.9999f)
                continue;

            stereo[i] *= gain;
            stereo[i + 1] *= gain;
        }
    }
}

/// <summary> A voice through a full mouth, one channel of it: what hums stays, and above that it is shut, as in recordings of the same voice with its mouth closed. </summary>
internal struct Muffle
{
    /// <summary> Up to where it is open, in Hz, as it is shut the most and as it gives a little; and where it hums. </summary>
    public const float Shut = 400f, Gives = 650f, Hums = 260f;

    /// <summary> How loud the hum is beside the rest, and how much still gets out past the lips. </summary>
    private const float HumLoud = 1.2f, Leaks = 0.02f;

    private static readonly float Turns = 2f * MathF.Sin(MathF.PI * Hums / SoundVoice.MixRate);
    private float one, two, three, four, low, band;

    /// <summary> How far it follows in one sample when it is open up to so many Hz. </summary>
    public static float Open(float hertz) => 1f - MathF.Exp(-2f * MathF.PI * hertz / SoundVoice.MixRate);

    public float Step(float sample, float open)
    {
        one += (sample - one) * open;
        two += (one - two) * open;
        low += Turns * band;
        band += Turns * (sample - low - band);
        three += (two + HumLoud * band - three) * MathF.Min(1.5f * open, 1f);
        four += (three - four) * MathF.Min(1.5f * open, 1f);
        return four + Leaks * sample;
    }
}

/// <summary> One sound playing once: a little faster or slower, at a set loudness, and duller the softer it is, the way a soft touch sounds. </summary>
internal sealed class SoundVoice
{
    /// <summary> The rate everything is mixed at: clips are brought to it before they play. </summary>
    public const int MixRate = 48000;

    /// <summary> How much of the full loudness the softest sound still has. </summary>
    public const float SoftestShare = 0.35f;

    private const float SwellsIn = 0.02f * MixRate;

    /// <summary> Up to where, in Hz, the softest sound keeps its highs; the hardest keeps all of them. </summary>
    private const float SoftestHighs = 1500f, AllHighs = 20000f;

    private readonly float[] clip;
    private readonly int channels;
    private readonly float rate, gainLeft, gainRight, open, from;
    private readonly bool muffled;
    private Muffle mouthLeft, mouthRight;
    private double at;
    private float left, right, fade = 1f;
    private volatile float leaves;
    private volatile bool begun, done;

    /// <summary> Some of it was handed to the mixer already; and all of it was, or it has faded. </summary>
    public bool Begun => begun;
    public bool Done => done;

    /// <summary> Makes room for another sound: gone within so many seconds. </summary>
    public void Fade(float seconds) => leaves = leaves > 0f ? MathF.Min(leaves, MathF.Max(seconds, 0.01f)) : MathF.Max(seconds, 0.01f);

    /// <summary> A clip has one channel or two. "from": where in it to begin, in seconds. "muffled": through a full mouth. </summary>
    public SoundVoice(float[] clip, float rate, float loudness, float strength, float sideLeft = 1f, float sideRight = 1f, int channels = 2, float from = 0f, bool muffled = false)
    {
        this.muffled = muffled;
        strength = Math.Clamp(strength, 0f, 1f);
        this.channels = channels;
        this.clip = clip;
        this.rate = rate;
        at = this.from = Math.Clamp(from * MixRate, 0f, clip.Length / channels);
        var gain = loudness * (SoftestShare + (1f - SoftestShare) * strength);
        (gainLeft, gainRight) = (gain * sideLeft, gain * sideRight);
        var highs = SoftestHighs * MathF.Pow(AllHighs / SoftestHighs, strength);
        open = 1f - MathF.Exp(-2f * MathF.PI * highs / MixRate);
    }

    /// <summary> Writes the next samples, two channels; fewer than asked means it has played out. </summary>
    public int Read(float[] buffer, int offset, int count)
    {
        var frames = clip.Length / channels;
        var written = 0;
        begun = true;
        var going = leaves > 0f ? 1f / (leaves * MixRate) : 0f;

        // It begins as a thrust is at its deepest, and the mouth gives a little as that one goes out.
        var mouth = muffled ? Muffle.Open(Muffle.Shut + (Muffle.Gives - Muffle.Shut) * Math.Clamp(((float)at / MixRate - from / MixRate) / 0.5f, 0f, 1f)) : 0f;
        while (written + 1 < count && fade > 0f)
        {
            fade = MathF.Max(0f, fade - going);
            var i = (int)at;
            if (i + 1 >= frames)
                break;

            var t = (float)(at - i);
            var (a, b, other) = (i * channels, (i + 1) * channels, channels - 1);
            left += (clip[a] + (clip[b] - clip[a]) * t - left) * open;
            right += (clip[a + other] + (clip[b + other] - clip[a + other]) * t - right) * open;

            // Begun in the middle it swells for a moment: a wave that starts at once is a click.
            var swells = from > 0f ? MathF.Min(fade, (float)(at - from) / SwellsIn) : fade;
            var (outLeft, outRight) = (left, right);
            if (muffled)
            {
                outLeft = mouthLeft.Step(left, mouth);
                outRight = channels == 1 ? outLeft : mouthRight.Step(right, mouth);
            }

            buffer[offset + written] = outLeft * gainLeft * swells;
            buffer[offset + written + 1] = outRight * gainRight * swells;
            written += 2;
            at += rate;
        }

        done |= written + 1 < count;
        return written;
    }
}
