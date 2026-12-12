using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace Entwine.Sound;

/// <summary> One sound, decoded: samples from -1 to 1, its channels interleaved. </summary>
internal sealed record SoundClip(float[] Samples, int Channels, int Rate)
{
    public float Seconds => Samples.Length / (float)Math.Max(Channels * Rate, 1);
}

/// <summary>
/// Reads the game's sound files (.scd) into plain samples, one clip per sound in the file. Knows what mod tools write:
/// 16-bit PCM, MS-ADPCM, and Ogg Vorbis as it is or with its header scrambled the way the game's version 2 does.
/// Anything else is left out, with a line saying why. No game types: the bytes come in, the clips go out.
/// </summary>
internal static class ScdReader
{
    private const int CodecPcm16 = 0x01, CodecOgg = 0x06, CodecAdpcm = 0x0C;

    public static List<SoundClip> Read(byte[] file, List<string> said)
    {
        var clips = new List<SoundClip>();
        if (file.Length < 0x40 || !file.AsSpan(0, 8).SequenceEqual("SEDBSSCF"u8))
        {
            said.Add("not a sound file (.scd)");
            return clips;
        }

        int I32(int at) => at >= 0 && at + 4 <= file.Length ? BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(at)) : -1;
        int U16(int at) => at >= 0 && at + 2 <= file.Length ? BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(at)) : -1;

        // The tables start where the header says; the third count is the sounds, the second offset their list.
        var tables = U16(0x0E);
        var count = U16(tables + 0x04);
        var list = I32(tables + 0x0C);
        if (tables <= 0 || count <= 0 || list <= 0)
        {
            said.Add("it holds no sounds");
            return clips;
        }

        for (var i = 0; i < count; i++)
        {
            var at = I32(list + 4 * i);
            if (at <= 0 || at + 0x20 > file.Length)
                continue;

            var size = I32(at);
            var channels = I32(at + 0x04);
            var rate = I32(at + 0x08);
            var codec = I32(at + 0x0C);
            var extraSize = I32(at + 0x18);
            var auxCount = U16(at + 0x1C);

            // Empty places in the list: no sound there.
            if (size <= 0 || codec < 0 || channels is < 1 or > 8 || rate is < 4000 or > 192000)
                continue;

            var extra = at + 0x20;
            if (auxCount > 0)
                extra += Math.Max(I32(extra + 0x04), 0);
            var start = extra + Math.Max(extraSize, 0);
            if (start < 0 || start >= file.Length)
            {
                said.Add($"sound {i + 1}: its data lies outside the file");
                continue;
            }

            try
            {
                var clip = codec switch
                {
                    CodecPcm16 => Pcm16(file.AsSpan(start, Math.Min(size, file.Length - start)), channels, rate),
                    CodecAdpcm => Adpcm(file, extra, extraSize, start, size, channels, rate),
                    CodecOgg => Ogg(file, extra, size, said, i),
                    _ => null,
                };

                if (clip == null)
                {
                    if (codec is not (CodecPcm16 or CodecAdpcm or CodecOgg))
                        said.Add($"sound {i + 1}: codec 0x{codec:X2} is not one Entwine reads");
                    continue;
                }

                clips.Add(clip);
            }
            catch (Exception e)
            {
                said.Add($"sound {i + 1}: could not be decoded ({e.GetType().Name}: {e.Message})");
            }
        }

        return clips;
    }

    private static SoundClip Pcm16(ReadOnlySpan<byte> data, int channels, int rate)
    {
        var samples = new float[data.Length / 2];
        for (var k = 0; k < samples.Length; k++)
            samples[k] = BinaryPrimitives.ReadInt16LittleEndian(data[(k * 2)..]) / 32768f;
        return new SoundClip(samples, channels, rate);
    }

    private static readonly int[] AdaptationTable = [230, 230, 230, 230, 307, 409, 512, 614, 768, 614, 512, 409, 307, 230, 230, 230];

    /// <summary>
    /// MS-ADPCM: the format block before the data says how long a block is, how many samples it holds and the seven
    /// (or more) pairs of coefficients. Each block starts with a header per channel, then four bits per sample.
    /// </summary>
    private static SoundClip? Adpcm(byte[] file, int extra, int extraSize, int start, int size, int channels, int rate)
    {
        if (extraSize < 0x16)
            return null;

        int U16(int at) => BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(at));
        int S16(int at) => BinaryPrimitives.ReadInt16LittleEndian(file.AsSpan(at));
        var blockAlign = U16(extra + 0x0C);
        var perBlock = U16(extra + 0x12);
        var coefCount = U16(extra + 0x14);
        if (blockAlign <= 7 * channels || perBlock < 2 || coefCount < 1 || extra + 0x16 + coefCount * 4 > file.Length)
            return null;

        var coef1 = new int[coefCount];
        var coef2 = new int[coefCount];
        for (var c = 0; c < coefCount; c++)
            (coef1[c], coef2[c]) = (S16(extra + 0x16 + c * 4), S16(extra + 0x18 + c * 4));

        var end = Math.Min(file.Length, start + size);
        var blocks = (end - start) / blockAlign;
        var output = new List<float>(blocks * perBlock * channels);
        Span<int> predictor = stackalloc int[channels];
        Span<int> delta = stackalloc int[channels];
        Span<int> s1 = stackalloc int[channels];
        Span<int> s2 = stackalloc int[channels];
        for (var b = 0; b < blocks; b++)
        {
            var at = start + b * blockAlign;
            for (var ch = 0; ch < channels; ch++)
                predictor[ch] = Math.Min(file[at + ch], coefCount - 1);
            at += channels;
            for (var ch = 0; ch < channels; ch++)
                delta[ch] = S16(at + ch * 2);
            at += 2 * channels;
            for (var ch = 0; ch < channels; ch++)
                s1[ch] = S16(at + ch * 2);
            at += 2 * channels;
            for (var ch = 0; ch < channels; ch++)
                s2[ch] = S16(at + ch * 2);
            at += 2 * channels;

            // The two samples in the header come first, the older one first.
            for (var ch = 0; ch < channels; ch++)
                output.Add(s2[ch] / 32768f);
            for (var ch = 0; ch < channels; ch++)
                output.Add(s1[ch] / 32768f);

            var blockEnd = start + (b + 1) * blockAlign;
            var ch2 = 0;
            for (var n = 0; n < (perBlock - 2) * channels && at < blockEnd; n++)
            {
                var nibble = (n & 1) == 0 ? file[at] >> 4 : file[at++] & 0x0F;
                var signed = nibble >= 8 ? nibble - 16 : nibble;
                var p = predictor[ch2];
                var predicted = ((s1[ch2] * coef1[p]) + (s2[ch2] * coef2[p])) >> 8;
                predicted = Math.Clamp(predicted + signed * delta[ch2], short.MinValue, short.MaxValue);
                (s2[ch2], s1[ch2]) = (s1[ch2], predicted);
                delta[ch2] = Math.Max(16, (AdaptationTable[nibble] * delta[ch2]) >> 8);
                output.Add(predicted / 32768f);
                ch2 = (ch2 + 1) % channels;
            }
        }

        return output.Count > 0 ? new SoundClip(output.ToArray(), channels, rate) : null;
    }

    /// <summary>
    /// Ogg Vorbis: after a header of its own and a seek table comes the Ogg stream. Version 2 scrambles the start of it
    /// (the Vorbis headers) with one byte; version 0 does not. Version 3 scrambles all of it with a table the game keeps,
    /// which Entwine does not: such a sound is left out, with a line saying so.
    /// </summary>
    private static SoundClip? Ogg(byte[] file, int extra, int size, List<string> said, int index)
    {
        var version = file[extra];
        var key = file[extra + 0x02];
        var seekTable = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(extra + 0x10));
        var vorbisHeader = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(extra + 0x14));
        if (version == 3)
        {
            said.Add($"sound {index + 1}: Ogg scrambled the version 3 way, which Entwine does not read (save it as Ogg without it, or as ADPCM)");
            return null;
        }

        // The Ogg stream starts after the 0x20-byte header and the seek table, header first.
        var from = extra + 0x20 + Math.Max(seekTable, 0);
        var length = Math.Min(file.Length - from, Math.Max(vorbisHeader, 0) + size);
        if (from <= 0 || length <= 0)
            return null;

        var bytes = file.AsSpan(from, length).ToArray();
        if (version == 2 && key != 0)
        {
            for (var k = 0; k < Math.Min(vorbisHeader, bytes.Length); k++)
                bytes[k] ^= key;
        }

        return OggVorbis(bytes, 60f);
    }

    /// <summary> An Ogg Vorbis stream as it is, decoded: at most <paramref name="mostSeconds"/> of it. Null when it holds nothing. </summary>
    public static SoundClip? OggVorbis(byte[] bytes, float mostSeconds)
    {
        using var reader = new NVorbis.VorbisReader(new MemoryStream(bytes), true);
        var channels = Math.Max(reader.Channels, 1);
        var most = (long)(Math.Max(reader.SampleRate, 1) * mostSeconds) * channels;
        var samples = new List<float>((int)Math.Min(Math.Max(reader.TotalSamples, 0) * channels, most));
        var buffer = new float[4096 * channels];
        int read;
        while (samples.Count < most && (read = reader.ReadSamples(buffer, 0, buffer.Length)) > 0)
        {
            for (var k = 0; k < read && samples.Count < most; k++)
                samples.Add(buffer[k]);
        }

        return samples.Count > 0 ? new SoundClip(samples.ToArray(), channels, reader.SampleRate) : null;
    }

    /// <summary> A clip as the mixer plays it: two channels at <paramref name="rate"/>, by straight-line steps between samples. </summary>
    public static float[] ToStereo(SoundClip clip, int rate)
    {
        var frames = clip.Samples.Length / clip.Channels;
        if (frames == 0)
            return [];

        var outFrames = (int)Math.Max(1, (long)frames * rate / clip.Rate);
        var output = new float[outFrames * 2];
        var step = clip.Rate / (double)rate;
        for (var f = 0; f < outFrames; f++)
        {
            var at = f * step;
            var i = (int)at;
            var t = (float)(at - i);
            var j = Math.Min(i + 1, frames - 1);
            i = Math.Min(i, frames - 1);
            float Channel(int frame, int ch) => clip.Samples[frame * clip.Channels + Math.Min(ch, clip.Channels - 1)];
            output[f * 2] = Channel(i, 0) + (Channel(j, 0) - Channel(i, 0)) * t;
            output[f * 2 + 1] = Channel(i, 1) + (Channel(j, 1) - Channel(i, 1)) * t;
        }

        return output;
    }
}
