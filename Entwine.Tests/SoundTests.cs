using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Entwine.Sound;

namespace Entwine.Tests;

/// <summary> Intimate mode's sounds, without the game: the game's and the user's own sound files read right, Entwine's own sounds sound like something, and a plap comes once a stroke. </summary>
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
        Moans(t);
        OwnFiles(t);
    }

    /// <summary> Strokes once a second for a while, each landing this hard: how many moans of two seconds come, and the shortest silence between two. </summary>
    private static (int Count, float LeastApart) MoansOver(float seconds, float hard, float fps)
    {
        var beat = new MoanBeat(11);
        var (count, last, least, dt) = (0, float.NegativeInfinity, float.PositiveInfinity, 1f / fps);
        for (var k = 0; k < (int)(seconds * fps); k++)
        {
            var now = k * dt;
            var stroke = k % (int)fps == 0 ? hard : 0f;
            var loud = beat.Step(stroke, false, dt);
            if (loud <= 0f)
                continue;

            beat.Played(2f);
            least = MathF.Min(least, now - last - 2f);
            (count, last) = (count + 1, now);
        }

        return (count, least);
    }

    private static void Moans(T t)
    {
        foreach (var fps in new[] { 30f, 144f })
        {
            var soft = MoansOver(60f, 0.1f, fps);
            var hard = MoansOver(60f, 1f, fps);
            t.Check(N($"moans at {fps:F0} fps: one at a time, never over each other (the shortest silence between two is {MathF.Min(soft.LeastApart, hard.LeastApart):F1} s), more often the harder it goes ({soft.Count} soft and {hard.Count} hard in a minute)"),
                soft.Count is >= 6 and <= 12 && hard.Count > soft.Count && hard.Count <= 20 && soft.LeastApart >= 0f && hard.LeastApart >= 0f);
        }

        var beat = new MoanBeat();
        var early = beat.Step(1f, false, 0.5f);
        var none = beat.Step(0f, false, 5f);
        var withClimax = beat.Step(0f, true, 0.016f);
        beat.Played(3f);
        var during = beat.Step(1f, true, 2.9f);
        beat.Reset();
        var afterReset = beat.Step(1f, false, 0.1f);
        t.Check(N($"moans: none in the first {MoanBeat.FirstAfter:F1} s, none without a stroke, a full one with a climax ({withClimax:F1}), none while one still plays, and none right after a new start"),
            early == 0f && none == 0f && withClimax == 1f && during == 0f && afterReset == 0f);
        // How loud the first moan is after a while of strokes this hard and this far apart, for the user's own files or Entwine's own voices.
        static float Loud(float hard, float every, float intense, bool own)
        {
            var (voice, loud, until) = (new MoanBeat(11) { Own = own, Ways = new VoiceWays(0.5f, intense, false) }, 0f, 0f);
            for (var k = 0; k < 30 * 60; k++)
            {
                until -= 1f / 60f;
                var stroke = until <= 0f;
                until = stroke ? every : until;
                if (voice.Step(stroke ? hard : 0f, false, 1f / 60f) is > 0f and var now)
                {
                    loud = now;
                    voice.Played(0.4f);
                }
            }

            return loud;
        }

        var (calm, wild, meek, fierce) = (Loud(0.1f, 2f, 0.5f, false), Loud(1f, 0.5f, 0.5f, false), Loud(0.5f, 1f, 0f, false), Loud(0.5f, 1f, 1f, false));
        t.Check(N($"moans: the user's own files are softer in a calm round than in a wild one ({calm:F2} and {wild:F2}), and go by \"How intense\" ({meek:F2} and {fierce:F2}); Entwine's own voices have their loudness elsewhere"),
            calm >= MoanBeat.Softest && calm < 0.8f && wild > calm + 0.15f && wild <= 1f && fierce > meek + 0.15f && Loud(0.1f, 2f, 0.5f, true) == 1f);
        t.Check("moans: none are made by code, they are recorded ones of the pack or the files picked", SoundSynth.Make(SoundKind.Moan).Count == 0);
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

    /// <summary> Sound files an animation mod made (MS-ADPCM), where they are on this computer: a folder of .scd files named in the environment variable ENTWINE_SOUND_FILES. </summary>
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
        foreach (var (kind, name, longest) in new[] { (SoundKind.Plap, "plaps", 0.3f), (SoundKind.Mouth, "mouth", 0.45f), (SoundKind.Cum, "climax", 0.8f) })
        {
            var clips = SoundSynth.Make(kind);
            var peaks = clips.Select(c => c.Samples.Max(MathF.Abs)).ToList();
            var different = clips.Count > 1 && !clips[0].Samples.SequenceEqual(clips[1].Samples);

            var early = clips.All(c => Loudest(c, 0f, 0.03f) > 0.5f * c.Samples.Max(MathF.Abs));
            var ends = clips.All(c => MathF.Abs(c.Samples[^1]) < 0.01f && MathF.Abs(c.Samples[0]) < 0.05f);
            t.Check(N($"Entwine's own {name}: {clips.Count} of them, a little different, each short ({clips.Max(c => c.Seconds):F2} s at the most), as loud as each other ({peaks.Min():F2} to {peaks.Max():F2}), heard at once and ending in silence"),
                clips.Count >= 4 && different && early && ends && clips.All(c => c.Seconds is > 0.05f && c.Seconds <= longest)
                && peaks.All(p => p is > 0.5f and <= SoundSynth.Peak + 1e-4f) && peaks.Max() - peaks.Min() < 0.01f && clips.All(c => c.Samples.All(float.IsFinite)));
        }

        Squirts(t);
        var clip = ScdReader.ToStereo(SoundSynth.Plaps()[0], SoundVoice.MixRate);
        var (hard, soft) = (Played(clip, 1f), Played(clip, 0f));
        t.Check(N($"a soft plap is quieter and duller than a hard one (loudest {soft.Max(MathF.Abs):F2} against {hard.Max(MathF.Abs):F2}; highs {Highs(soft):F2} against {Highs(hard):F2} of it)"),
            soft.Max(MathF.Abs) < 0.6f * hard.Max(MathF.Abs) && hard.Max(MathF.Abs) <= SoundSynth.Peak + 1e-3f && Highs(soft) < 0.6f * Highs(hard));
    }

    /// <summary> A gush is heard: recorded wet sounds, thinner and softer than the climax they come with; and a mix that is too loud is rounded off, never cut flat. </summary>
    private static void Squirts(T t)
    {
        var layers = new SoundLayer[2];
        var counts = (SoundRecipes.Squirt(0, 0.4f, layers), 0, 0);
        var small = layers[0];
        counts.Item2 = SoundRecipes.Squirt(1, 1f, layers);
        var first = layers[0];
        counts.Item3 = SoundRecipes.Squirt(4, 0.5f, layers);
        var later = layers[0];
        var pulse = new SoundLayer[2];
        SoundRecipes.Pulse(0, 1f, SoundRecipes.Inside, pulse);
        t.Check(N($"squirt, played: a small spurt on the way is a drip, softer and quicker ({small.Gain:F2} loud at {small.Rate:F2}) than the first gush of a climax ({first.Gain:F2} at {first.Rate:F2}); later ones are softer again ({later.Gain:F2}); recorded sounds of the pack, at half the loudness of the climax's own pulse ({pulse[0].Gain:F2}) at the most"),
            counts == (1, 1, 1) && small.Pool == SoundRecipes.CumDrip && first.Pool == SoundRecipes.CumOutside && later.Pool == SoundRecipes.CumOutside
            && small.Gain < 0.6f * first.Gain && small.Rate > first.Rate + 0.1f && later.Gain < first.Gain && later.Rate > first.Rate
            && first.Gain <= 0.5f * pulse[0].Gain + 1e-4f && SoundRecipes.All.Contains(first.Pool) && SoundRecipes.All.Contains(small.Pool));

        // Many loud sounds at once, left and right in turns: what would go far over the top comes out whole, under it.
        var loud = new float[SoundVoice.MixRate * 2];
        for (var i = 0; i < loud.Length; i += 2)
            (loud[i], loud[i + 1]) = (2.6f * MathF.Sin(i * 0.013f) + 0.9f * MathF.Sin(i * 0.081f), 1.9f * MathF.Sin(i * 0.013f + 0.4f));
        var soft = loud.Select(s => s * 0.2f).ToArray();
        var (before, quiet) = (loud.ToArray(), soft.ToArray());
        new SoundLimit().Apply(loud);
        new SoundLimit().Apply(soft);

        // After the first twentieth of a second: next to no samples in a row at the top, and the wave has its own shape, only smaller.
        var (flat, from, same, own, was) = (0, SoundVoice.MixRate / 20 * 2, 0d, 0d, 0d);
        for (var i = from; i < loud.Length; i += 2)
        {
            flat += MathF.Abs(loud[i]) >= SoundLimit.Top - 1e-5f && MathF.Abs(loud[i - 2]) >= SoundLimit.Top - 1e-5f ? 1 : 0;
            (same, own, was) = (same + loud[i] * before[i], own + loud[i] * loud[i], was + before[i] * before[i]);
        }

        var shape = same / Math.Sqrt(own * was);
        t.Check(N($"a mix that is too loud is turned down, not cut flat: peaks of {before.Max(MathF.Abs):F1} come out at {loud.Max(MathF.Abs):F2}, the wave keeps its shape ({shape:F4} of 1; {flat} of {(loud.Length - from) / 2} samples sit at the top next to another, where a louder peak came), left and right alike; a quiet mix (peaks {quiet.Max(MathF.Abs):F2}) goes out untouched"),
            before.Max(MathF.Abs) > 3f && loud.Max(MathF.Abs) <= SoundLimit.Top + 1e-4f && flat <= 48 && shape > 0.999 && soft.SequenceEqual(quiet)
            && MathF.Abs(loud[^2] / before[^2] - loud[^1] / before[^1]) < 1e-3f);
    }

    private static float Loudest(SoundClip clip, float from, float to)
        => clip.Samples.Skip((int)(from * clip.Rate)).Take((int)((to - from) * clip.Rate)).Max(MathF.Abs);

    /// <summary> One clip played through, as the mixer would: both channels, one after the other. </summary>
    private static float[] Played(float[] clip, float strength, float rate = 1f)
    {
        var voice = new SoundVoice(clip, rate, 1f, strength);
        var buffer = new float[clip.Length + 64];
        var read = voice.Read(buffer, 0, buffer.Length);
        return buffer.AsSpan(0, read).ToArray();
    }

    /// <summary> How much of a sound is in its fast changes: the step from one sample to the next against the samples themselves. </summary>
    private static float Highs(float[] stereo)
    {
        var (steps, all) = (0f, 1e-9f);
        for (var i = 2; i < stereo.Length; i += 2)
        {
            steps += MathF.Abs(stereo[i] - stereo[i - 2]);
            all += MathF.Abs(stereo[i]);
        }

        return steps / all;
    }

    /// <summary> For the ear: writes Entwine's own sounds into a folder as WAV files, one each, "listen.wav", and a whole round with its voice. </summary>
    public static int Write(string folder)
    {
        Directory.CreateDirectory(folder);
        var banks = new Dictionary<SoundKind, float[][]>();
        foreach (var (kind, name) in new[] { (SoundKind.Plap, "plap"), (SoundKind.Mouth, "mouth"), (SoundKind.Cum, "climax") })
        {
            var clips = SoundSynth.Make(kind);
            banks[kind] = clips.Select(c => ScdReader.ToStereo(c, SoundVoice.MixRate)).ToArray();
            for (var k = 0; k < clips.Count; k++)
                WriteWav(Path.Combine(folder, $"{name}-{k + 1}.wav"), banks[kind][k]);
            Console.WriteLine(N($"{name}: {clips.Count} sounds, {clips.Min(c => c.Seconds):F2} to {clips.Max(c => c.Seconds):F2} s"));
        }

        var mix = new float[SoundVoice.MixRate * 2 * 30];
        var random = new Random(7);
        var at = 0.3f;
        void Add(SoundKind kind, float strength)
        {
            var clips = banks[kind];
            var played = Played(clips[random.Next(clips.Length)], strength, 0.94f + 0.12f * (float)random.NextDouble());
            var first = (int)(at * SoundVoice.MixRate) * 2;
            for (var i = 0; i < played.Length && first + i < mix.Length; i++)
                mix[first + i] += played[i] * 0.8f;
        }

        foreach (var kind in new[] { SoundKind.Plap, SoundKind.Mouth })
        {
            foreach (var (every, strength, count) in new[] { (1.1f, 0.2f, 4), (0.7f, 0.5f, 6), (0.45f, 0.8f, 8), (0.3f, 1f, 10) })
            {
                for (var k = 0; k < count; k++, at += every * (0.96f + 0.08f * (float)random.NextDouble()))
                    Add(kind, Math.Clamp(strength + 0.1f * ((float)random.NextDouble() - 0.5f), 0f, 1f));
            }

            at += 0.8f;
        }

        for (var k = 0; k < 7; k++, at += 0.55f + 0.12f * k)
            Add(SoundKind.Cum, 1f - 0.11f * k);
        var length = Math.Min(mix.Length, (int)((at + 1f) * SoundVoice.MixRate) * 2);
        WriteWav(Path.Combine(folder, "listen.wav"), mix.AsSpan(0, length).ToArray());
        Console.WriteLine(N($"listen.wav: {length / 2f / SoundVoice.MixRate:F1} s, loudest {mix.Max(MathF.Abs):F2}"));
        SoundPackTests.WriteRound(folder);
        return 0;
    }

    internal static void WriteWav(string path, float[] stereo)
    {
        using var file = new BinaryWriter(File.Create(path));
        var bytes = stereo.Length * 2;
        file.Write("RIFF"u8);
        file.Write(36 + bytes);
        file.Write("WAVEfmt "u8);
        file.Write(16);
        file.Write((short)1);
        file.Write((short)2);
        file.Write(SoundVoice.MixRate);
        file.Write(SoundVoice.MixRate * 4);
        file.Write((short)4);
        file.Write((short)16);
        file.Write("data"u8);
        file.Write(bytes);
        foreach (var sample in stereo)
            file.Write((short)MathF.Round(Math.Clamp(sample, -1f, 1f) * 32767f));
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

        var longOne = new byte[(int)(8000 * (SoundFiles.MostSeconds + 2f)) * 2];
        var cut = SoundFiles.Read(WavFile(1, 1, 8000, 16, longOne), said);
        t.Check(N($"own sounds: a sound longer than {SoundFiles.MostSeconds:F0} s is cut to that ({(cut.Count == 1 ? cut[0].Samples.Length / 8000f : 0f):F1} s)"),
            cut is [{ } c1] && c1.Samples.Length == (int)(8000 * SoundFiles.MostSeconds));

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

        var scd = SoundFiles.Read(PcmFile(made, 1, 22050), new List<string>());
        t.Check(N($"own sounds: the game's own .scd works as one's own file too ({scd.Count})"), scd is [{ Channels: 1, Rate: 22050 }]);
    }
}
