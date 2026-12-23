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

/// <summary> One sound playing once: a little faster or slower, at a set loudness, and duller the softer it is, the way a soft touch sounds. </summary>
internal sealed class SoundVoice
{
    /// <summary> The rate everything is mixed at: clips are brought to it before they play. </summary>
    public const int MixRate = 48000;

    /// <summary> How much of the full loudness the softest sound still has. </summary>
    public const float SoftestShare = 0.35f;

    /// <summary> Up to where, in Hz, the softest sound keeps its highs; the hardest keeps all of them. </summary>
    private const float SoftestHighs = 1500f, AllHighs = 20000f;

    private readonly float[] clip;
    private readonly float rate, gainLeft, gainRight, open;
    private double at;
    private float left, right;

    public SoundVoice(float[] clip, float rate, float loudness, float strength, float sideLeft = 1f, float sideRight = 1f)
    {
        strength = Math.Clamp(strength, 0f, 1f);
        this.clip = clip;
        this.rate = rate;
        var gain = loudness * (SoftestShare + (1f - SoftestShare) * strength);
        (gainLeft, gainRight) = (gain * sideLeft, gain * sideRight);
        var highs = SoftestHighs * MathF.Pow(AllHighs / SoftestHighs, strength);
        open = 1f - MathF.Exp(-2f * MathF.PI * highs / MixRate);
    }

    /// <summary> Writes the next samples, two channels; fewer than asked means it has played out. </summary>
    public int Read(float[] buffer, int offset, int count)
    {
        var frames = clip.Length / 2;
        var written = 0;
        while (written + 1 < count)
        {
            var i = (int)at;
            if (i + 1 >= frames)
                break;

            var t = (float)(at - i);
            left += (clip[i * 2] + (clip[(i + 1) * 2] - clip[i * 2]) * t - left) * open;
            right += (clip[i * 2 + 1] + (clip[(i + 1) * 2 + 1] - clip[i * 2 + 1]) * t - right) * open;
            buffer[offset + written] = left * gainLeft;
            buffer[offset + written + 1] = right * gainRight;
            written += 2;
            at += rate;
        }

        return written;
    }
}
