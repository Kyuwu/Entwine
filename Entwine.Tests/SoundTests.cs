using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Entwine.Sound;

namespace Entwine.Tests;

/// <summary>
/// Intimate mode's sounds, without the game: the game's and the user's own sound files read right, the stand-ins sound
/// like something, and a plap comes once a stroke.
/// </summary>
internal static class SoundTests
{
    public static void Run(T t)
    {
        Pcm(t);
        EmptyAndOdd(t);
        ModFiles(t);
        StandIns(t);
        Stereo(t);
        Strokes(t);
        OwnFiles(t);
    }

    /// <summary> Where the made-up sound file's one sound starts. </summary>
    private const int SoundAt = 0x90;

    private static string N(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    /// <summary> A made-up sound file: the header, the tables, one empty place and one sound of 16-bit PCM. </summary>
    private static byte[] PcmFile(short[] samples, int channels, int rate)
    {
        const int tables = 0x30, list = 0x60, empty = 0x70, sound = SoundAt;
        var data = new byte[sound + 0x20 + samples.Length * 2];
        "SEDBSSCF"u8.CopyTo(data);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(0x08), 3);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(0x0E), tables);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(tables + 0x04), 2);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(tables + 0x0C), list);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(list), empty);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(list + 4), sound);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(empty + 0x0C), -1);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(sound), samples.Length * 2);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(sound + 0x04), channels);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(sound + 0x08), rate);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(sound + 0x0C), 0x01);
        for (var i = 0; i < samples.Length; i++)
            BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(sound + 0x20 + i * 2), samples[i]);
        return data;
    }

    private static void Pcm(T t)
    {
        short[] made = [0, 16384, -16384, 32767, -32768, 100];
        var said = new List<string>();
        var clips = ScdReader.Read(PcmFile(made, 2, 44100), said);
        var right = clips.Count == 1 && clips[0] is { Channels: 2, Rate: 44100 } && clips[0].Samples.Length == made.Length
                    && clips[0].Samples.Zip(made).All(p => MathF.Abs(p.First - p.Second / 32768f) < 1e-6f);
        t.Check(N($"sound file: 16-bit PCM is read sample for sample, an empty place in the list left out ({clips.Count} sound(s); {string.Join("; ", said)})"), right && said.Count == 0);
    }

    private static void EmptyAndOdd(T t)
    {
        var said = new List<string>();
        var none = ScdReader.Read([1, 2, 3], said);
        t.Check("sound file: something that is no sound file gives nothing and says so", none.Count == 0 && said.Any(x => x.Contains("not a sound file")));

        var odd = PcmFile([1, 2, 3, 4], 1, 22050);
        BinaryPrimitives.WriteInt32LittleEndian(odd.AsSpan(SoundAt + 0x0C), 0x2A);
        said.Clear();
        var unknown = ScdReader.Read(odd, said);
        t.Check(N($"sound file: a codec it does not read is left out with a line ({string.Join("; ", said)})"), unknown.Count == 0 && said.Any(x => x.Contains("0x2A")));
    }

    /// <summary>
    /// Sound files an animation mod made (MS-ADPCM), where they are on this computer: a folder of .scd files named in the
    /// environment variable ENTWINE_SOUND_FILES. Left out where it is not set.
    /// </summary>
    private static void ModFiles(T t)
    {
        var folder = Environment.GetEnvironmentVariable("ENTWINE_SOUND_FILES");
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
        {
            Console.WriteLine("note  sound files: ENTWINE_SOUND_FILES is not set");
            return;
        }

        foreach (var file in Directory.GetFiles(folder, "*.scd"))
        {
            var said = new List<string>();
            var clips = ScdReader.Read(File.ReadAllBytes(file), said);
            var peak = clips.Count > 0 ? clips.Max(c => c.Samples.Max(MathF.Abs)) : 0f;
            var seconds = clips.Sum(c => c.Seconds);
            t.Check(N($"sound file {Path.GetFileName(file)}: {clips.Count} sound(s), {seconds:F2} s in all, loudest {peak:F2} ({string.Join("; ", said)})"),
                clips.Count > 0 && seconds > 0.05f && peak is > 0.02f and <= 1f && said.Count == 0);
        }
    }

    private static void StandIns(T t)
    {
        foreach (var (name, clips, longest) in new[] { ("plaps", SoundSynth.Plaps(), 0.2f), ("mouth", SoundSynth.Mouth(), 0.4f), ("climax", SoundSynth.Cum(), 0.6f) })
        {
            var peaks = clips.Select(c => c.Samples.Max(MathF.Abs)).ToList();
            var different = clips.Count > 1 && !clips[0].Samples.SequenceEqual(clips[1].Samples);
            t.Check(N($"stand-in {name}: {clips.Count} of them, a little different, each short ({clips.Max(c => c.Seconds):F2} s at the most) and not too loud ({peaks.Max():F2})"),
                clips.Count >= 3 && different && clips.All(c => c.Seconds is > 0.05f && c.Seconds <= longest) && peaks.All(p => p is > 0.3f and <= 0.85f)
                && clips.All(c => c.Samples.All(float.IsFinite)));
        }
    }

    private static void Stereo(T t)
    {
        var mono = new SoundClip([0f, 1f, 0f, -1f], 1, 24000);
        var stereo = ScdReader.ToStereo(mono, 48000);
        t.Check(N($"for the mixer: one channel at 24 kHz becomes two at 48 kHz, as long ({stereo.Length / 2} frames from 4), both sides the same"),
            stereo.Length == 16 && Enumerable.Range(0, 8).All(f => stereo[f * 2] == stereo[f * 2 + 1]) && MathF.Abs(stereo[2 * 2] - 1f) < 1e-6f);
    }

    /// <summary> Plays strokes into a StrokeBeat: how many plaps, how hard the hardest, and how many frames after each deepest point they came at the most. </summary>
    private static (int Plaps, float Hardest, int Late) Play(float hertz, float halfWay, float seconds, float fps, float jitter = 0f)
    {
        var beat = new StrokeBeat();
        var dt = 1f / fps;
        var (plaps, hardest, late, sinceDeepest) = (0, 0f, 0, 0);
        var lastDepth = float.NaN;
        var goingIn = false;
        for (var k = 0; k < (int)(seconds * fps); k++)
        {
            var time = k * dt;
            var depth = 0.10f + halfWay * MathF.Sin(2f * MathF.PI * hertz * time) + jitter * MathF.Sin(2f * MathF.PI * 10f * time);
            if (!float.IsNaN(lastDepth))
            {
                var nowIn = depth > lastDepth;
                if (goingIn && !nowIn)
                    sinceDeepest = 0;
                goingIn = nowIn;
            }

            lastDepth = depth;
            sinceDeepest++;
            var hard = beat.Step(depth, dt);
            if (hard > 0f)
            {
                plaps++;
                hardest = MathF.Max(hardest, hard);
                late = Math.Max(late, sinceDeepest);
            }
        }

        return (plaps, hardest, late);
    }

    /// <summary> Plaps from strokes: one a stroke at its deepest point, at any frame rate and pace; none from a shake or a plug held still. </summary>
    private static void Strokes(T t)
    {
        foreach (var fps in new[] { 30f, 60f, 144f })
        {
            var slow = Play(1f, 0.015f, 4f, fps);
            var fast = Play(2f, 0.015f, 4f, fps);
            t.Check(N($"plaps at {fps:F0} fps: one a stroke at its deepest point ({slow.Plaps} in four 1 s strokes, {fast.Plaps} at twice the pace), at most {Math.Max(slow.Late, fast.Late)} frame(s) after it; faster is louder ({slow.Hardest:F2} and {fast.Hardest:F2})"),
                slow.Plaps is >= 3 and <= 4 && fast.Plaps is >= 7 and <= 8 && Math.Max(slow.Late, fast.Late) <= (fps > 100f ? 8 : 4) && fast.Hardest > slow.Hardest);
        }

        var shortStrokes = Play(1.5f, 0.005f, 4f, 60f);
        var shake = Play(0f, 0f, 4f, 60f, jitter: 0.001f);
        var still = Play(0f, 0f, 4f, 60f);
        t.Check(N($"plaps: short strokes of 1 cm still give one each ({shortStrokes.Plaps} in 6); a shake of a millimetre and a plug held still give none ({shake.Plaps}, {still.Plaps})"),
            shortStrokes.Plaps is >= 5 and <= 6 && shake.Plaps == 0 && still.Plaps == 0);
    }

    /// <summary> A WAV file as a sound tool writes one: a "fmt " chunk (format, channels, rate, bits), a chunk it does not know, and the samples. </summary>
    private static byte[] WavFile(int format, int channels, int rate, int bits, byte[] samples, bool extensible = false)
    {
        var fmtSize = extensible ? 40 : 16;
        using var out_ = new MemoryStream();
        using var w = new BinaryWriter(out_);
        w.Write("RIFF"u8);
        w.Write(4 + 8 + fmtSize + 8 + 3 + 1 + 8 + samples.Length + (samples.Length & 1));
        w.Write("WAVE"u8);
        w.Write("fmt "u8);
        w.Write(fmtSize);
        w.Write((ushort)(extensible ? 0xFFFE : format));
        w.Write((ushort)channels);
        w.Write(rate);
        w.Write(rate * channels * bits / 8);
        w.Write((ushort)(channels * bits / 8));
        w.Write((ushort)bits);
        if (extensible)
        {
            w.Write((ushort)22);
            w.Write((ushort)bits);
            w.Write(0);
            w.Write((ushort)format);
            w.Write(new byte[14]);
        }

        // A chunk of an odd length, as tools leave in: it is padded to an even one and stepped over.
        w.Write("LIST"u8);
        w.Write(3);
        w.Write(new byte[] { 1, 2, 3, 0 });
        w.Write("data"u8);
        w.Write(samples.Length);
        w.Write(samples);
        return out_.ToArray();
    }

    /// <summary> The user's own sound files: WAV of every usual kind read sample for sample, long ones cut, anything else said and left out. </summary>
    private static void OwnFiles(T t)
    {
        short[] made = [0, 16384, -16384, 32767, -32768, 100];
        var pcm16 = new byte[made.Length * 2];
        for (var k = 0; k < made.Length; k++)
            BinaryPrimitives.WriteInt16LittleEndian(pcm16.AsSpan(k * 2), made[k]);
        var said = new List<string>();
        var wav = SoundFiles.Read(WavFile(1, 2, 44100, 16, pcm16), said);
        t.Check(N($"own sounds: a 16-bit WAV is read sample for sample, past a chunk it does not know ({wav.Count}; {string.Join("; ", said)})"),
            wav is [{ Channels: 2, Rate: 44100 } one] && one.Samples.Length == made.Length && one.Samples.Zip(made).All(p => MathF.Abs(p.First - p.Second / 32768f) < 1e-6f) && said.Count == 0);

        var floats = new byte[8];
        BinaryPrimitives.WriteSingleLittleEndian(floats, 0.5f);
        BinaryPrimitives.WriteSingleLittleEndian(floats.AsSpan(4), -0.25f);
        var f32 = SoundFiles.Read(WavFile(3, 1, 48000, 32, floats, extensible: true), said);
        var b24 = SoundFiles.Read(WavFile(1, 1, 22050, 24, [0x00, 0x00, 0x40, 0x00, 0x00, 0xC0]), said);
        var b8 = SoundFiles.Read(WavFile(1, 1, 8000, 8, [128, 255, 0]), said);
        t.Check(N($"own sounds: 32-bit float (in the extensible layout), 24-bit and 8-bit WAV are read too ({f32.Count}, {b24.Count}, {b8.Count})"),
            f32 is [{ Samples: [0.5f, -0.25f] }] && b24 is [{ Samples: [var a, var b] }] && MathF.Abs(a - 0.5f) < 1e-6f && MathF.Abs(b + 0.5f) < 1e-6f
            && b8 is [{ Samples: [var c, var d, var e] }] && c == 0f && MathF.Abs(d - 127f / 128f) < 1e-6f && e == -1f);

        // Longer than a sound may play: cut.
        var longOne = new byte[(int)(8000 * (SoundFiles.MostSeconds + 2f)) * 2];
        var cut = SoundFiles.Read(WavFile(1, 1, 8000, 16, longOne), said);
        t.Check(N($"own sounds: a sound longer than {SoundFiles.MostSeconds:F0} s is cut to that ({(cut.Count == 1 ? cut[0].Samples.Length / 8000f : 0f):F1} s)"),
            cut is [{ } c1] && c1.Samples.Length == (int)(8000 * SoundFiles.MostSeconds));

        // What is no sound, a kind of WAV it does not read, a file cut short, an MP3 without a reader, a broken Ogg.
        var lines = new List<string>();
        var nothing = SoundFiles.Read("just some text, not a sound at all"u8.ToArray(), lines);
        var adpcm = SoundFiles.Read(WavFile(2, 1, 22050, 4, [1, 2, 3, 4]), lines);
        var shortOne = WavFile(1, 1, 22050, 16, pcm16);
        var halfWay = SoundFiles.Read(shortOne.AsSpan(0, 30).ToArray(), lines);
        var mp3 = SoundFiles.Read([0x49, 0x44, 0x33, 4, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], lines);
        var mp3Read = SoundFiles.Read([0xFF, 0xFB, 0x90, 0x64, 0, 0, 0, 0, 0, 0, 0, 0], new List<string>(), _ => new SoundClip([0.1f, 0.2f], 1, 44100));
        var ogg = SoundFiles.Read("OggS\0\u0002 garbage that is no vorbis stream"u8.ToArray(), lines);
        var none = SoundFiles.Read(null, lines);
        t.Check(N($"own sounds: no sound, a WAV kind it does not read, a cut-short file, an MP3 without a reader, a broken Ogg and nothing give no sound and say why; an MP3 goes to the reader handed in ({mp3Read.Count}): {string.Join("; ", lines)}"),
            nothing.Count == 0 && adpcm.Count == 0 && halfWay.Count == 0 && mp3.Count == 0 && ogg.Count == 0 && none.Count == 0 && mp3Read.Count == 1
            && lines.Any(x => x.Contains("not a sound file")) && lines.Any(x => x.Contains("16-bit PCM")) && lines.Any(x => x.Contains("MP3")) && lines.Count >= 6);

        // A game sound file picked as one's own goes through the .scd reader.
        var scd = SoundFiles.Read(PcmFile(made, 1, 22050), new List<string>());
        t.Check(N($"own sounds: the game's own .scd works as one's own file too ({scd.Count})"), scd is [{ Channels: 1, Rate: 22050 }]);
    }
}
