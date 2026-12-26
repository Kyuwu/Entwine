using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading.Tasks;
using Entwine.Anims;
using Entwine.Sound;
using static Entwine.Tests.AnimSoundFiles;

namespace Entwine.Tests;

/// <summary> The sounds of the tab's animations: read out of a file's timeline, found in the mods, and played as its time goes on. </summary>
internal static class AnimSoundTests
{
    private static byte[] Timeline(params (short At, int Loop, string Path, int Index)[] sounds)
    {
        const int part = 32;
        var names = sounds.Select(f => Encoding.ASCII.GetBytes(f.Path + "\0")).ToArray();
        var parts = 12 + sounds.Length * part;
        var bytes = new byte[parts + names.Sum(n => n.Length)];
        void Int(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(at), value);
        "TMLB"u8.CopyTo(bytes);
        Int(4, bytes.Length);
        Int(8, sounds.Length);
        var text = parts;
        for (var i = 0; i < sounds.Length; i++)
        {
            var at = 12 + i * part;
            "C063"u8.CopyTo(bytes.AsSpan(at));
            Int(at + 4, part);
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(at + 10), sounds[i].At);
            Int(at + 12, sounds[i].Loop);
            Int(at + 20, text - at - 8);
            Int(at + 24, sounds[i].Index);
            names[i].CopyTo(bytes, text);
            text += names[i].Length;
        }

        return bytes;
    }

    private sealed class Out : ISoundOut
    {
        public readonly List<ModVoice> Voices = [];
        public int Ready;
        public void Needed() => Ready++;
        public (float Left, float Right) HeardAt(Vector3 at) => (1f, 1f);
        public void Start(ModVoice voice) => Voices.Add(voice);
    }

    public static void Run(T t)
    {
        var one = Timeline((0, 1, "vfx/Test/Song.scd", 0), (45, 1, "sound/test/clap.scd", 2), (60, -1, "sound/test/hum.scd", 0), (90, 1, "vfx/test/glow.avfx", 0));
        var cues = ClipSounds.Read(one, .., 0);
        t.Check($"sounds: out of a timeline, in its own seconds, and nothing that is no sound ({cues.Count})",
            cues is [{ At: 0f, Path: "vfx/test/song.scd", Endless: false }, { At: 1.5f, Path: "sound/test/clap.scd", Index: 2 }, { At: 2f, Endless: true }]);
        var random = new Random(4);
        var threw = 0;
        for (var i = 0; i < 20000; i++)
        {
            var broken = (byte[])one.Clone();
            for (var k = random.Next(1, 6); k > 0; k--)
                broken[random.Next(broken.Length)] = (byte)random.Next(256);
            try
            {
                threw += ClipSounds.Read(broken.AsSpan(0, random.Next(broken.Length + 1)), .., random.Next(2)).All(c => c.At >= 0f && c.Path.EndsWith(".scd", StringComparison.Ordinal)) ? 0 : 1;
            }
            catch (Exception)
            {
                threw++;
            }
        }

        t.Check($"sounds: 20,000 broken timelines throw nothing ({threw})", threw == 0);

        // The files: of one sound with takes any of them, of several the one asked for.
        var takes = ModSound.Read(SoundFile(1, 4), [])!;
        var several = ModSound.Read(SoundFile(4, 4), [])!;
        t.Check("sounds: one with four takes plays any of them, and of four sounds the one that is asked for",
            Enumerable.Range(0, 4).Select(i => takes.Of(0, i)).Distinct().Count() == 4 && Enumerable.Range(0, 4).All(i => several.Of(2, i) == several.Takes[2]) && several.Of(9, 0) == several.Takes[3]);
        t.Check("sounds: what is no sound file is none", ModSound.Read([1, 2, 3], []) == null && ModSound.Read(new byte[4096], []) == null);

        // A voice: at its loudness, over at its end, on and on where it is to, and softly gone.
        var buffer = new float[960];
        float Play(ModVoice voice, int blocks, out int read)
        {
            var (peak, all) = (0f, 0);
            for (var i = 0; i < blocks; i++)
            {
                var got = voice.Read(buffer, 0, buffer.Length);
                all += got;
                for (var k = 0; k < got; k++)
                    peak = MathF.Max(peak, MathF.Abs(buffer[k]));
            }

            read = all / 2;
            return peak;
        }

        var once = new ModVoice(takes.Takes[3], false, 0f);
        once.Place(0.5f, 0.5f);
        var loud = Play(once, 20, out var length);
        t.Check($"sounds: once, at half ({loud:F3}, {length} of 4800 samples)", MathF.Abs(loud - 8000f / 32768f * 0.5f) < 0.001f && length is > 4790 and <= 4800 && once.Done);
        var endless = new ModVoice(takes.Takes[3], true, 0f);
        endless.Place(1f, 1f);
        Play(endless, 60, out length);
        var running = !endless.Done && length == 60 * 480;
        endless.Stop(0.05f);
        Play(endless, 20, out _);
        t.Check("sounds: over and over until it is let go of, and then gone softly", running && endless.Done);
        var late = new ModVoice(takes.Takes[3], false, 0.06f);
        late.Place(1f, 1f);
        Play(late, 20, out length);
        t.Check($"sounds: begun in the middle it has only the rest ({length})", length is > 1900 and < 1930);

        InTheMods(t);
        AsItPlays(t);
        Steps(t);
    }

    /// <summary> Feet that come down: out of the timeline, by the ground and the body, and as loud as a file says it is. </summary>
    private static void Steps(T t)
    {
        const int part = 28;
        var bytes = new byte[12 + 3 * part];
        void Int(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(at), value);
        "TMLB"u8.CopyTo(bytes);
        Int(4, bytes.Length);
        Int(8, 3);
        foreach (var (i, frame, on, foot) in new[] { (0, 30, 1, 35), (1, 15, 1, 34), (2, 45, 0, 34) })
        {
            var at = 12 + i * part;
            "C042"u8.CopyTo(bytes.AsSpan(at));
            Int(at + 4, part);
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(at + 10), (short)frame);
            Int(at + 12, on);
            Int(at + 20, foot);
        }

        var cues = ClipSounds.Read(bytes, .., 0);
        t.Check($"steps: out of a timeline, in order, and none that is switched off ({cues.Count})", cues is [{ At: 0.5f, Foot: true, Path: "" }, { At: 1f, Foot: true }]);

        t.Check("steps: by the ground's number in the game's maps, and by a man's or a woman's foot", Footsteps.FileOf(10, 801) == "sound/foot/foot/fs_carpet_f_f_shoes.scd" && Footsteps.FileOf(4, 101) == "sound/foot/foot/fs_stone_m_f_shoes.scd"
            && Footsteps.FileOf(11, 1401).Contains("snow_f", StringComparison.Ordinal) && Footsteps.GroundOf(0x20700B) == 11 && new[] { 0, 14, 18, 31, -1 }.All(g => Footsteps.FileOf(g, 801).Length == 0));
        if (GameInstall.Data is { } game)
            t.Check("steps: the game has a file for every ground that is heard", Enumerable.Range(0, 32).SelectMany(g => new[] { Footsteps.FileOf(g, 801), Footsteps.FileOf(g, 101) }).Where(f => f.Length > 0).All(game.FileExists));

        var asked = new List<string>();
        var steps = new Footsteps(path =>
        {
            asked.Add(path);
            return () => SoundFile(1, 4);
        });
        var first = steps.On(4, 801, 0);
        t.Check("steps: a file is looked for once in a while and not with every step, and no ground asks for none", first != null && ReferenceEquals(first, steps.On(4, 801, 20_000)) && !ReferenceEquals(first, steps.On(4, 801, 40_000)) && steps.On(0, 801, 0) == null && asked.Count == 2);

        // As loud as the file says: half as loud is heard half as loud.
        var soft = SoundFile(1, 1, 4800, 16000);
        // Where its recording is moves to the end, and what it says of its one sound goes behind that.
        var recording = soft.AsSpan(0x50, 4).ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(soft.AsSpan(0x30 + 12), soft.Length);
        BinaryPrimitives.WriteInt32LittleEndian(soft.AsSpan(0x50), soft.Length + 4);
        soft = [.. soft, .. recording, .. new byte[8], .. BitConverter.GetBytes(0.5f), .. new byte[8]];
        var half = ModSound.Read(soft, []);
        t.Check($"sounds: as loud as the file says ({half?.LoudOf(0):F2}), and one that says nothing that makes sense is as it is", half?.LoudOf(0) == 0.5f && ModSound.Read(SoundFile(1, 1), [])!.LoudOf(0) == 1f && ModSound.Read(SoundFile(4, 4), [])!.LoudOf(3) == 1f);

        var (to, sounds) = (new Out(), new AnimSounds());
        var where = new List<(int, Vector3)>();
        sounds.Steps = (person, at) =>
        {
            where.Add((person, at));
            return person == 0 ? Task.FromResult(half) : null;
        };
        Span<Vector3> places = stackalloc Vector3[AnimPlay.Most];
        places[0] = new Vector3(1f, 2f, 3f);
        sounds.Step([(0, cues[0]), (1, cues[1])], 1, true, false, to, places, 0.016f);
        first?.Wait();
        var buffer = new float[9600];
        var got = to.Voices.Count == 1 ? to.Voices[0].Read(buffer, 0, buffer.Length) : 0;
        t.Check($"steps: asked for where whoever steps is, and heard as softly as the file says ({buffer.Max(MathF.Abs):F3}); on no ground there is none", to.Voices.Count == 1 && got > 0 && where is [(0, { X: 1f, Y: 2f }), (1, _)] && MathF.Abs(buffer.Max(MathF.Abs) - 16000f / 32768f * 0.5f) < 0.01f);
    }

    private static void InTheMods(T t)
    {
        var root = Path.Combine(Path.GetTempPath(), $"entwine-animsounds-{Environment.ProcessId}");
        try
        {
            void Mod(string folder, string game, string file, byte[]? bytes)
            {
                Directory.CreateDirectory(Path.Combine(root, folder));
                File.WriteAllText(Path.Combine(root, folder, "meta.json"), "{\"FileVersion\":3,\"Name\":\"" + folder + "\"}");
                File.WriteAllText(Path.Combine(root, folder, "default_mod.json"), "{\"Files\":{\"" + game + "\":\"" + file.Replace("\\", "\\\\") + "\"}}");
                if (bytes != null)
                    File.WriteAllBytes(Path.Combine(root, folder, file), bytes);
            }

            Mod("Own", "sound/a.scd", "a.scd", SoundFile(1, 1, 4800, 1000));
            Mod("Other", "sound/a.scd", "a.scd", SoundFile(1, 1, 4800, 9000));
            Mod("Shared", "sound/b.scd", "b.scd", SoundFile(1, 1, 4800, 5000));
            Mod("Sly", "sound/c.scd", "..\\outside.scd", null);
            File.WriteAllBytes(Path.Combine(root, "outside.scd"), SoundFile(1, 1));
            var sounds = new ModSounds(root, path => path == "sound/game.scd" ? SoundFile(1, 1, 4800, 7000) : null);
            short First(string mod, string path) => sounds.Get(mod, path).Result?.Takes[0].Samples[0] ?? 0;
            t.Check("sounds: its own mod's file goes first, then another mod's, then the game's own; and one that is nowhere is none",
                First("Own", "sound/a.scd") is > 950 and < 1050 && First("Other", "sound/a.scd") > 8900 && First("Own", "sound/b.scd") > 4900 && First("Own", "sound/game.scd") > 6900 && First("Own", "sound/none.scd") == 0);
            t.Check("sounds: never a file outside of the mod's own folder", First("Sly", "sound/c.scd") == 0);
            t.Check("sounds: asked for again it is not read again", ReferenceEquals(sounds.Get("Own", "sound/a.scd").Result, sounds.Get("Own", "sound/a.scd").Result));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    /// <summary> Driven by hand: the cues as they come up, and what becomes of them. </summary>
    private static void AsItPlays(T t)
    {
        var clap = Task.FromResult(ModSound.Read(SoundFile(1, 1), []));
        var hum = new TaskCompletionSource<ModSound?>();
        var sounds = new AnimSounds();
        var to = new Out();
        void Tick(int turn, bool on, bool muted, params (int, SoundCue)[] due) => sounds.Step(due, turn, on, muted, to, stackalloc Vector3[AnimPlay.Most], 0.016f);
        SoundCue Cue(Task<ModSound?>? sound, bool endless = false) => new(0f, "x.scd", 0, endless) { Sound = sound };

        var (first, on, late) = (Cue(clap), Cue(clap, endless: true), Cue(hum.Task));
        Tick(1, true, false, (0, first), (1, on));
        t.Check("sounds: played as they come up", to.Voices.Count == 2 && sounds.Count == 2);
        Tick(1, true, false, (1, on));
        t.Check("sounds: one that goes on by itself is not begun twice", to.Voices.Count == 2);
        Tick(1, true, false, (0, late));
        for (var i = 0; i < 30; i++)
            Tick(1, true, false);
        hum.SetResult(clap.Result);
        Tick(1, true, false);
        t.Check("sounds: a short one that was read too late is left out", to.Voices.Count == 2);
        Tick(2, true, false, (0, first));
        var buffer = new float[9600];
        for (var i = 0; i < 12; i++)
            to.Voices[1].Read(buffer, 0, buffer.Length);
        t.Check("sounds: another animation takes over from the one before", to.Voices.Count == 3 && to.Voices[1].Done && sounds.Count == 1);
        Tick(2, true, true, (0, first));
        t.Check("sounds: muted there is none, and what played goes", to.Voices.Count == 3 && sounds.Count == 0);
        Tick(2, true, false, (0, first));
        Tick(2, false, false);
        t.Check("sounds: and with the animation over neither", sounds.Count == 0);
    }
}
