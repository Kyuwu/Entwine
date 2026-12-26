using System;
using System.Collections.Generic;

namespace Entwine.Sound;

/// <summary> Where the sounds of an animation go: the plugin's own mixer (SoundService), or something made up for the checks. </summary>
internal interface ISoundOut
{
    /// <summary> There will be sounds, so be ready. Asked every frame while there may be. </summary>
    void Needed();

    /// <summary> How loud something in this place is, left and right. </summary>
    (float Left, float Right) HeardAt(System.Numerics.Vector3 at);

    void Start(ModVoice voice);
}

/// <summary> The sounds of one of the game's sound files, read: for a file with one sound in several takes, any of them. </summary>
internal sealed class ModSound(IReadOnlyList<ModSound.Take> takes, bool one, float[] loud)
{
    /// <summary> Longer than this is no sound of an animation, in seconds. </summary>
    public const float Longest = 480f;

    /// <summary> Samples as they are kept, channels side by side: a song is long, and half as large this way. </summary>
    public sealed record Take(short[] Samples, int Channels, int Rate)
    {
        public float Seconds => Samples.Length / (float)Math.Max(Channels * Rate, 1);
    }

    public IReadOnlyList<Take> Takes => takes;

    public long Bytes
    {
        get
        {
            var all = 0L;
            foreach (var take in takes)
                all += take.Samples.Length * 2L;
            return all;
        }
    }

    /// <summary> The sound with this number; of one that has several takes any, by <paramref name="any"/>. Null for none. </summary>
    public Take? Of(int index, int any) => takes.Count == 0 ? null : one ? takes[(int)((uint)any % (uint)takes.Count)] : takes[Math.Min(index, takes.Count - 1)];

    /// <summary> How loud the file says the sound with this number is, 1 for as it is recorded. </summary>
    public float LoudOf(int index) => loud.Length == 0 ? 1f : loud[one ? 0 : Math.Clamp(index, 0, loud.Length - 1)];

    /// <summary> Louder than this no file makes itself. </summary>
    private const float Loudest = 2f;

    /// <summary> What the file says of the loudness of each of its sounds: a list of where they are, and in each a number. One that makes no sense counts as none. </summary>
    private static float[] Louds(byte[] file, int tables, int sounds)
    {
        var list = tables + 0x20;
        if (tables <= 0 || sounds is <= 0 or > 1024 || list + sounds * 4 > file.Length)
            return [];

        var made = new float[sounds];
        for (var i = 0; i < sounds; i++)
        {
            var at = BitConverter.ToUInt32(file, list + i * 4);
            var said = at > 0 && at + 12 <= file.Length ? BitConverter.ToSingle(file, (int)at + 8) : 1f;
            made[i] = said is >= 0.01f and <= 10f ? Math.Min(said, Loudest) : 1f;
        }

        return made;
    }

    /// <summary> Null for a file with nothing in it that can be played. </summary>
    public static ModSound? Read(byte[] file, List<string> said)
    {
        var clips = ScdReader.Read(file, said, Longest);
        var takes = new List<Take>(clips.Count);
        foreach (var clip in clips)
        {
            if (clip.Small is { } song && clip.Channels <= 2)
            {
                takes.Add(new Take(song, clip.Channels, clip.Rate));
                continue;
            }

            var length = clip.Small?.Length ?? clip.Samples.Length;
            if (length == 0 || clip.Seconds > Longest + 1f)
                continue;

            // More than two channels: the first two are left and right.
            var channels = Math.Min(clip.Channels, 2);
            var frames = length / clip.Channels;
            var samples = new short[frames * channels];
            for (var i = 0; i < frames; i++)
            {
                for (var c = 0; c < channels; c++)
                    samples[i * channels + c] = clip.Small != null ? clip.Small[i * clip.Channels + c] : (short)(Math.Clamp(clip.Samples[i * clip.Channels + c], -1f, 1f) * short.MaxValue);
            }

            takes.Add(new Take(samples, channels, clip.Rate));
        }

        var tables = file.Length > 16 ? file[14] | file[15] << 8 : 0;
        var sounds = tables > 0 && tables + 2 <= file.Length ? file[tables] | file[tables + 1] << 8 : 1;
        return takes.Count > 0 ? new ModSound(takes, sounds <= 1, Louds(file, tables, sounds)) : null;
    }
}

/// <summary> One of them playing: from any moment of it, once or over and over, louder and softer as its place asks, until it is over or is let go of softly. Read on the sound card's thread. </summary>
internal sealed class ModVoice(ModSound.Take take, bool endless, float from)
{
    /// <summary> How long it takes to go to another loudness, in seconds. </summary>
    private const float Glides = 0.04f;

    private readonly double step = take.Rate / (double)SoundVoice.MixRate;
    private double at = Math.Max(from, 0f) * take.Rate;
    private volatile float left, right;
    private volatile float leaves;
    private float nowLeft = -1f, nowRight, fade = 1f;
    private volatile bool done;

    public bool Done => done;
    public float Seconds => take.Seconds;

    public void Place(float toLeft, float toRight) => (left, right) = (toLeft, toRight);

    /// <summary> Gone in so many seconds. </summary>
    public void Stop(float seconds) => leaves = Math.Max(seconds, 0.01f);

    /// <summary> Writes the next samples, two channels; fewer than asked means it is over. </summary>
    public int Read(float[] buffer, int offset, int count)
    {
        var (samples, channels) = (take.Samples, take.Channels);
        var frames = samples.Length / channels;
        var (toLeft, toRight, leaving) = (left, right, leaves);
        if (nowLeft < 0f)
            (nowLeft, nowRight) = (toLeft, toRight);
        var glide = 1f / (Glides * SoundVoice.MixRate);
        var going = leaving > 0f ? 1f / (leaving * SoundVoice.MixRate) : 0f;
        var written = 0;
        while (written + 1 < count && fade > 0f)
        {
            var i = (int)at;
            if (i + 1 >= frames)
            {
                if (!endless || frames < 2)
                    break;
                at -= frames - 1;
                continue;
            }

            var part = (float)(at - i);
            nowLeft += Math.Clamp(toLeft - nowLeft, -glide, glide);
            nowRight += Math.Clamp(toRight - nowRight, -glide, glide);
            fade = MathF.Max(0f, fade - going);
            var one = samples[i * channels] + (samples[(i + 1) * channels] - samples[i * channels]) * part;
            var other = channels == 1 ? one : samples[i * channels + 1] + (samples[(i + 1) * channels + 1] - samples[i * channels + 1]) * part;
            buffer[offset + written] = one / 32768f * nowLeft * fade;
            buffer[offset + written + 1] = other / 32768f * nowRight * fade;
            written += 2;
            at += step;
        }

        done |= written < count;
        return written;
    }
}
