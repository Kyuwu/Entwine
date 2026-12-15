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
