using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace Entwine.Sound;

/// <summary> Sound files the user picks in the settings for intimate mode: WAV, Ogg Vorbis or the game's own .scd, read here; MP3 through a reader the plugin hands in. </summary>
internal static class SoundFiles
{
    /// <summary> As many files as one kind of sound takes. </summary>
    public const int MostFiles = 16;

    /// <summary> As long as one sound plays, in seconds: past that it is cut. </summary>
    public const float MostSeconds = 10f;

    /// <summary> As large as a file that is read, in bytes. </summary>
    public const long MostBytes = 32L * 1024 * 1024;

    /// <summary> The kinds of file taken, for the file picker. </summary>
    public const string Filter = "Sounds{.wav,.ogg,.mp3,.scd}";

    /// <summary> The sounds in the file at a path; one too large is not read at all. "seconds" and "bytes": how much of it, for recordings that are cut up. </summary>
    public static List<SoundClip> ReadFile(string path, List<string> said, Func<byte[], SoundClip?>? mp3 = null, float seconds = MostSeconds, long bytes = MostBytes)
    {
        try
        {
            if (new System.IO.FileInfo(path).Length <= bytes)
                return Read(System.IO.File.ReadAllBytes(path), said, mp3, seconds, bytes);

            // Of a WAV the beginning is enough: the rest would be cut off anyway.
            using var file = System.IO.File.OpenRead(path);
            var start = new byte[12];
            if (file.ReadAtLeast(start, start.Length, throwOnEndOfStream: false) == start.Length && Is(start, 0, "RIFF") && Is(start, 8, "WAVE"))
            {
                var data = new byte[bytes];
                file.Position = 0;
                file.ReadAtLeast(data, data.Length, throwOnEndOfStream: false);
                return Read(data, said, mp3, seconds, bytes);
            }

            said.Add($"the file is larger than {bytes / (1024 * 1024)} MB");
        }
        catch (Exception e)
        {
            // In use by another program, or not allowed: only this one is left out.
            said.Add($"the file could not be opened ({e.GetType().Name})");
        }

        return [];
    }

    /// <summary> The sounds in one file, by what its first bytes say it is (not by its name). </summary>
    public static List<SoundClip> Read(byte[]? data, List<string> said, Func<byte[], SoundClip?>? mp3 = null, float seconds = MostSeconds, long bytes = MostBytes)
    {
        var clips = new List<SoundClip>();
        try
        {
            if (data == null || data.Length < 12)
            {
                said.Add("the file is empty or too short to be a sound");
                return clips;
            }

            if (data.Length > bytes)
            {
                said.Add($"the file is larger than {bytes / (1024 * 1024)} MB");
                return clips;
            }

            SoundClip? one = null;
            if (Is(data, 0, "RIFF") && Is(data, 8, "WAVE"))
                one = Wav(data, said, seconds);
            else if (Is(data, 0, "OggS"))
                one = ScdReader.OggVorbis(data, seconds) ?? Nothing(said, "the Ogg file holds no sound Entwine can play (only Ogg Vorbis is read)");
            else if (Is(data, 0, "SEDBSSCF"))
                clips.AddRange(ScdReader.Read(data, said));
            else if (IsMp3(data))
                one = mp3 != null ? mp3(data) ?? Nothing(said, "the MP3 could not be read") : Nothing(said, "MP3 is not read here");
            else
                said.Add("not a sound file Entwine knows (WAV, Ogg, MP3 or the game's .scd)");

            if (one != null)
                clips.Add(one);
        }
        catch (Exception e)
        {
            said.Add($"the file could not be read ({e.GetType().Name})");
        }

        if (clips.Count > MostFiles)
            clips.RemoveRange(MostFiles, clips.Count - MostFiles);
        for (var i = clips.Count - 1; i >= 0; i--)
        {
            var clip = clips[i];
            var most = (long)(clip.Rate * seconds) * clip.Channels;
            if (clip.Channels <= 0 || clip.Rate <= 0 || clip.Samples.Length < clip.Channels)
            {
                clips.RemoveAt(i);
                continue;
            }

            if (clip.Samples.Length > most)
            {
                clips[i] = clip with { Samples = clip.Samples.AsSpan(0, (int)most).ToArray() };
                said.Add($"longer than {seconds:F0} s: cut to that");
            }
        }

        return clips;
    }

    /// <summary> True for the start of an MP3: its tag, or the first frame's sync bits. </summary>
    private static bool IsMp3(byte[] data)
        => data.Length >= 3 && (Is(data, 0, "ID3") || (data[0] == 0xFF && (data[1] & 0xE0) == 0xE0));

    private static SoundClip? Nothing(List<string> said, string why)
    {
        said.Add(why);
        return null;
    }

    private static bool Is(byte[] data, int at, string text)
    {
        if (data.Length < at + text.Length)
            return false;
        for (var k = 0; k < text.Length; k++)
        {
            if (data[at + k] != text[k])
                return false;
        }

        return true;
    }

    /// <summary> A WAV file: whole-number samples of 8, 16, 24 or 32 bits, or 32-bit floating point, any channels. </summary>
    private static SoundClip? Wav(byte[] data, List<string> said, float seconds)
    {
        var (format, channels, rate, bits) = (0, 0, 0, 0);
        var (start, length) = (-1, 0);
        var at = 12;
        while (at + 8 <= data.Length)
        {
            var size = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at + 4)), int.MaxValue);
            var body = at + 8;
            if (Is(data, at, "fmt ") && body + 16 <= data.Length)
            {
                format = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(body));
                channels = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(body + 2));
                rate = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(body + 4));
                bits = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(body + 14));

                if (format == 0xFFFE && size >= 40 && body + 26 <= data.Length)
                    format = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(body + 24));
            }
            else if (Is(data, at, "data"))
            {
                start = body;
                length = Math.Min(size, data.Length - body);
                break;
            }

            var next = (long)body + size + (size & 1);
            if (next > data.Length)
                break;
            at = (int)next;
        }

        if (channels is < 1 or > 8 || rate is < 4000 or > 384000)
            return Nothing(said, "the WAV file does not say how it is laid out");
        if (start < 0 || length <= 0)
            return Nothing(said, "the WAV file holds no sound");

        var floating = format == 3 && bits == 32;
        if (!floating && (format != 1 || bits is not (8 or 16 or 24 or 32)))
            return Nothing(said, $"the WAV file is of a kind Entwine does not read (kind {format}, {bits} bits): save it as 16-bit PCM");

        var bytesEach = bits / 8;
        var count = length / bytesEach;
        count -= count % channels;
        var most = (long)(rate * seconds) * channels;
        count = (int)Math.Min(count, most);
        var samples = new float[count];
        for (var k = 0; k < count; k++)
        {
            var p = start + k * bytesEach;
            samples[k] = floating ? BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(p))
                : bits switch
                {
                    8 => (data[p] - 128) / 128f,
                    16 => BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(p)) / 32768f,
                    24 => ((data[p] | (data[p + 1] << 8) | ((sbyte)data[p + 2] << 16))) / 8388608f,
                    _ => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(p)) / 2147483648f,
                };
            if (!float.IsFinite(samples[k]))
                samples[k] = 0f;
            samples[k] = Math.Clamp(samples[k], -1f, 1f);
        }

        return count > 0 ? new SoundClip(samples, channels, rate) : Nothing(said, "the WAV file holds no sound");
    }
}
