using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game.Config;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Entwine.Sound;

/// <summary> Intimate mode's sounds, played by the plugin itself on this computer. </summary>
internal sealed class SoundService : IDisposable
{
    public const int MixRate = SoundVoice.MixRate;

    /// <summary> At the most this many sounds at once; more are left out. </summary>
    private const int MostVoices = 24;

    /// <summary> How often the game's volume and the user's sound files are looked at again, in seconds. </summary>
    private const float LookEvery = 2f;

    /// <summary> What the settings say while Entwine's own sounds play. </summary>
    private const string Own = "Entwine's own";

    /// <summary> One kind's sounds as they play now. </summary>
    private sealed class Bank
    {
        /// <summary> The clips, ready for the mixer; swapped whole when the choice or a file changes. </summary>
        public volatile float[][] Clips = [];

        /// <summary> What they came from: the files and when each was written, Entwine's own, or nothing. </summary>
        public string From = string.Empty;

        /// <summary> The same in a few words, for the settings. </summary>
        public volatile string Said = Own;

        public volatile bool Loading;

        /// <summary> The clip played last: not the same one twice in a row. </summary>
        public int Last = -1;
    }

    private readonly Plugin plugin;
    private readonly Bank[] banks = Array.ConvertAll(Enum.GetValues<SoundKind>(), _ => new Bank());
    private readonly object gate = new();
    private WaveOutEvent? output;
    private MixingSampleProvider? mixer;
    private float lookIn;
    private volatile float volume = 1f;
    private volatile bool silent;
    private volatile bool broken;
    private volatile bool lost;
    private int random = Environment.TickCount;

    /// <summary> How many sounds play right now: counted here, the mixer's own list is the audio thread's. </summary>
    private int voices;

    public SoundService(Plugin plugin) => this.plugin = plugin;

    /// <summary> True while sounds may play at all: switched on, adult content on, intimate mode on. </summary>
    public bool On
    {
        get
        {
            var config = plugin.Configuration;
            return !broken && config.IntimateSounds && config.AdultContent && config.IntimateMode;
        }
    }

    /// <summary> Looks at the choices and the files again at the next tick: the user changed something. </summary>
    public void Refresh() => lookIn = 0f;

    /// <summary> Plays one sound of a kind at full strength, for the settings' button: on the game's own thread. </summary>
    public void Try(SoundKind kind)
    {
        Refresh();
        Tick(0f);
        Play(kind, 1f);
    }

    /// <summary> What one kind plays now, in a few words for the settings: "2 of your sounds", "Entwine's own", "off". </summary>
    public string Playing(SoundKind kind) => banks[(int)kind].Said;

    /// <summary> Once a frame on the game's own thread: now and then, the game's volume and what each kind plays. </summary>
    public void Tick(float dt)
    {
        lookIn -= dt;
        if (broken || lookIn > 0f)
            return;

        lookIn = LookEvery;
        if (!On)
        {
            Close();
            return;
        }

        try
        {
            ReadGameVolume();
            foreach (var kind in Enum.GetValues<SoundKind>())
                Look(kind);
        }
        catch (Exception e)
        {
            Break(e);
        }
    }

    /// <summary> Plays one sound, from any thread: <paramref name="strength"/> 0 to 1 sets how loud and how bright, within the user's volume. Says how long it is in seconds, 0 when nothing plays. </summary>
    public float Play(SoundKind kind, float strength)
    {
        if (!On || silent)
            return 0f;

        try
        {
            var bank = banks[(int)kind];
            var clips = bank.Clips;
            var loudness = volume * plugin.Configuration.IntimateVolume;
            if (clips.Length == 0 || loudness <= 0.001f || Volatile.Read(ref voices) >= MostVoices)
                return 0f;

            var pick = Next();
            var index = (int)((uint)pick % (uint)clips.Length);
            if (clips.Length > 1 && index == bank.Last)
                index = (index + 1) % clips.Length;
            bank.Last = index;
            var spread = kind == SoundKind.Moan ? 0.04f : 0.12f;
            var rate = 1f - spread * 0.5f + spread * ((pick >> 8 & 0xFF) / 255f);
            lock (gate)
            {
                var mix = Mixer();
                Interlocked.Increment(ref voices);
                mix.AddMixerInput(new Voice(new SoundVoice(clips[index], rate, loudness, strength)));
            }

            return clips[index].Length / (2f * MixRate * rate);
        }
        catch (Exception e)
        {
            Break(e);
            return 0f;
        }
    }

    public void Dispose() => Close();

    /// <summary> Lets the sound card go: opened again when the next sound plays. </summary>
    private void Close()
    {
        WaveOutEvent? was;
        lock (gate)
        {
            (was, output, mixer, lost) = (output, null, null, false);
        }

        try
        {
            was?.Stop();
            was?.Dispose();
        }
        catch (Exception)
        {
        }
    }

    /// <summary> The mix the sounds go into, inside the gate. </summary>
    private MixingSampleProvider Mixer()
    {
        if (mixer != null && !lost)
            return mixer;

        var was = output;
        (output, lost, voices) = (null, false, 0);
        var mix = new MixingSampleProvider(WaveFormat.CreateIeeeFloatWaveFormat(MixRate, 2)) { ReadFully = true };
        mix.MixerInputEnded += (_, _) => Interlocked.Decrement(ref voices);
        mixer = mix;
        Task.Run(() =>
        {
            try
            {
                was?.Dispose();
            }
            catch (Exception)
            {
            }

            try
            {
                var card = new WaveOutEvent { DesiredLatency = 60, NumberOfBuffers = 3 };
                card.PlaybackStopped += (_, stopped) =>
                {
                    if (!ReferenceEquals(output, card))
                        return;

                    lost = true;
                    FileLog.Write($"sounds: the output stopped ({stopped.Exception?.Message ?? "no reason given"}); opened again with the next sound");
                };
                card.Init(mix);
                lock (gate)
                {
                    if (!ReferenceEquals(mixer, mix))
                    {
                        card.Dispose();
                        return;
                    }

                    output = card;
                }

                card.Play();
                FileLog.Write("sounds: playing through the computer's default output");
            }
            catch (Exception e)
            {
                Break(e);
            }
        });
        return mix;
    }

    private int Next()
    {
        var x = Interlocked.Increment(ref random) * 2654435761u;
        return (int)(x ^ (x >> 15));
    }

    /// <summary> The game's sound effect volume as a share, and whether it is muted, or in the background without sound. </summary>
    private void ReadGameVolume()
    {
        var config = Plugin.GameConfig.System;
        var master = config.TryGet(nameof(SystemConfigOption.SoundMaster), out uint m) ? m / 100f : 1f;
        var effects = config.TryGet(nameof(SystemConfigOption.SoundSe), out uint s) ? s / 100f : 1f;
        var masterOff = config.TryGet(nameof(SystemConfigOption.IsSndMaster), out bool mm) && mm;
        var effectsOff = config.TryGet(nameof(SystemConfigOption.IsSndSe), out bool sm) && sm;
        var always = config.TryGet(nameof(SystemConfigOption.IsSoundAlways), out bool a) && a;
        var front = Windows.Hotkeys.GameInFront();
        volume = Math.Clamp(master * effects, 0f, 1f);
        silent = masterOff || effectsOff || (!front && !always);
    }

    /// <summary> What one kind should play, by the user's choice; when that changed, it is made or read off the game's thread. </summary>
    private void Look(SoundKind kind)
    {
        var bank = banks[(int)kind];
        if (bank.Loading)
            return;

        var choice = plugin.Configuration.SoundsOf(kind);
        var files = new List<string>();
        var from = "own";
        if (choice.Source == SoundSource.Off)
        {
            from = "off";
        }
        else if (choice.Source == SoundSource.Files)
        {
            var stamp = new StringBuilder("files:");
            foreach (var file in choice.Files.ToArray())
            {
                if (files.Count >= SoundFiles.MostFiles || string.IsNullOrWhiteSpace(file) || !Path.IsPathRooted(file) || !File.Exists(file))
                    continue;

                files.Add(file);
                stamp.Append(file).Append('|').Append(File.GetLastWriteTimeUtc(file).Ticks).Append(';');
            }

            from = files.Count > 0 ? stamp.ToString() : "own, the files are gone";
        }

        if (from == bank.From)
            return;

        bank.From = from;
        if (from == "off")
        {
            (bank.Clips, bank.Said) = ([], "off");
            FileLog.Write($"sounds: {Name(kind)}: off");
            return;
        }

        bank.Loading = true;
        Task.Run(() => Load(kind, bank, files, choice.Source == SoundSource.Files));
    }

    /// <summary> Reads the user's files for one kind, or makes Entwine's own where there are none or none can be played. </summary>
    private static void Load(SoundKind kind, Bank bank, List<string> files, bool picked)
    {
        var clips = new List<SoundClip>();
        try
        {
            foreach (var file in files)
            {
                var said = new List<string>();
                clips.AddRange(SoundFiles.ReadFile(file, said, Mp3));
                foreach (var line in said)
                    FileLog.Write($"sounds: {Name(kind)} from {Path.GetFileName(file)}: {line}");
            }
        }
        catch (Exception e)
        {
            clips.Clear();
            FileLog.Write($"sounds: {Name(kind)}: your files could not be read ({e.GetType().Name}: {e.Message})");
        }

        try
        {
            if (clips.Count == 0 && kind == SoundKind.Moan)
            {
                (bank.Clips, bank.Said) = ([], picked ? "none of your files could be played" : "none picked yet");
                if (picked)
                    FileLog.Write("sounds: moans: none of your files could be played");
            }
            else if (clips.Count > 0)
            {
                (bank.Clips, bank.Said) = (Ready(clips), clips.Count == 1 ? "1 of your sounds" : $"{clips.Count} of your sounds");
                FileLog.Write($"sounds: {Name(kind)}: {clips.Count} sound(s) from your {files.Count} file(s)");
            }
            else
            {
                (bank.Clips, bank.Said) = (Ready(SoundSynth.Make(kind)), picked ? $"{Own} (your files could not be played)" : Own);
                FileLog.Write($"sounds: {Name(kind)}: Entwine's own{(picked ? ", none of your files could be played" : string.Empty)}");
            }
        }
        catch (Exception e)
        {
            FileLog.Write($"sounds: {Name(kind)}: could not be made ready ({e.GetType().Name}: {e.Message})");
        }
        finally
        {
            bank.Loading = false;
        }
    }

    /// <summary> An MP3, by Windows' own decoder: null where that is not there or the file is not right. </summary>
    private static SoundClip? Mp3(byte[] data)
    {
        try
        {
            using var reader = new Mp3FileReaderBase(new MemoryStream(data), format => new AcmMp3FrameDecompressor(format));
            var provider = reader.ToSampleProvider();
            var channels = provider.WaveFormat.Channels;
            var most = (int)(provider.WaveFormat.SampleRate * SoundFiles.MostSeconds) * channels;
            var samples = new List<float>();
            var buffer = new float[4096 * Math.Max(channels, 1)];
            int read;
            while (samples.Count < most && (read = provider.Read(buffer, 0, buffer.Length)) > 0)
                samples.AddRange(buffer.AsSpan(0, Math.Min(read, most - samples.Count)));
            return samples.Count > 0 ? new SoundClip(samples.ToArray(), channels, provider.WaveFormat.SampleRate) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string Name(SoundKind kind) => kind switch { SoundKind.Plap => "plaps", SoundKind.Mouth => "mouth", SoundKind.Cum => "climax", _ => "moans" };

    private static float[][] Ready(List<SoundClip> clips)
    {
        var ready = new List<float[]>(clips.Count);
        foreach (var clip in clips)
        {
            var stereo = ScdReader.ToStereo(clip, MixRate);
            if (stereo.Length > 0)
                ready.Add(stereo);
        }

        return ready.ToArray();
    }

    private void Break(Exception e)
    {
        if (broken)
            return;

        broken = true;
        FileLog.Write($"sounds: off for this session ({e.GetType().Name}: {e.Message}); everything else goes on");
        Close();
    }

    /// <summary> A sound in the mix. </summary>
    private sealed class Voice(SoundVoice voice) : ISampleProvider
    {
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(MixRate, 2);

        public int Read(float[] buffer, int offset, int count) => voice.Read(buffer, offset, count);
    }
}
