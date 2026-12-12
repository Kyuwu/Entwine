using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game.Config;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Entwine.Sound;

/// <summary> What a sound is for: a stroke at its deepest point, the same in a mouth, a pulse of a climax. </summary>
internal enum SoundKind
{
    Plap,
    Mouth,
    Cum,
}

/// <summary>
/// Intimate mode's sounds, played by the plugin itself on this computer: one plap for each stroke at its deepest point
/// (see <see cref="StrokeBeat"/>), so they keep to the pace, and a gush for each pulse of a climax. For each kind the user
/// picks in the settings: their own files (<see cref="SoundFiles"/>), none, or the default: a mod's own through
/// Penumbra at <see cref="PathOf"/> (the way an animation mod adds its own sound file), else the stand-ins of
/// <see cref="SoundSynth"/>. As loud as the game's own sound effects, times the user's own volume; silent where the
/// game is muted, or in the background while the game does not play sounds there. Any error switches it off for the
/// session with one line in the log; nothing of the game is touched.
/// </summary>
internal sealed class SoundService : IDisposable
{
    public const int MixRate = 48000;

    /// <summary> At the most this many sounds at once; more are left out. </summary>
    private const int MostVoices = 24;

    /// <summary> How often the game's volume and the mods' sound files are looked at again, in seconds. </summary>
    private const float LookEvery = 2f;

    private const string PenumbraResolve = "Penumbra.ResolveGameObjectPath";

    /// <summary> What the settings say while the stand-ins play. </summary>
    private const string StandIn = "Entwine's stand-in";

    /// <summary> The same, when the user's own files were picked but none could be played. </summary>
    private const string StandInForFiles = "Entwine's stand-in (your files could not be played)";

    /// <summary> Where a mod puts its own sound of each kind. </summary>
    public static string PathOf(SoundKind kind) => kind switch
    {
        SoundKind.Plap => "sound/entwine/plap.scd",
        SoundKind.Mouth => "sound/entwine/mouth.scd",
        _ => "sound/entwine/cum.scd",
    };

    private sealed class Bank
    {
        /// <summary> The clips played now, ready for the mixer; swapped whole when a mod's file comes or goes. </summary>
        public volatile float[][] Clips = [];

        /// <summary> What they came from: a file and when it was written, or the stand-ins. </summary>
        public string From = string.Empty;

        /// <summary> The same in a few words, for the settings. </summary>
        public volatile string Said = StandIn;

        /// <summary> The log was told the user's own files are gone: not again until some are there. </summary>
        public bool FilesGoneSaid;

        public volatile bool Loading;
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
    private int random = Environment.TickCount;

    public SoundService(Plugin plugin)
    {
        this.plugin = plugin;
        for (var k = 0; k < banks.Length; k++)
            banks[k].Clips = Ready(Synth((SoundKind)k));
    }

    /// <summary> True while sounds may play at all: switched on, adult content on, intimate mode on. </summary>
    /// <summary> Sounds are held back for now: nothing plays, nothing is read, and their settings are not shown. </summary>
    internal static readonly bool Playable = false;

    public bool On
    {
        get
        {
            var config = plugin.Configuration;
            return Playable && !broken && config.IntimateSounds && config.AdultContent && config.IntimateMode;
        }
    }

    /// <summary> Looks at the sound files again at the next tick: the user picked other ones. </summary>
    public void Refresh() => lookIn = 0f;

    /// <summary> Plays one sound of a kind at full strength, for the settings' button: on the game's own thread. </summary>
    public void Try(SoundKind kind)
    {
        if (!On)
            return;

        try
        {
            ReadGameVolume();
            Look(kind);
        }
        catch (Exception e)
        {
            Break(e);
            return;
        }

        Play(kind, 1f);
    }

    /// <summary> What one kind plays now, in a few words for the settings: "2 of your sounds", "a mod's", "Entwine's stand-in", "off". </summary>
    public string Playing(SoundKind kind) => banks[(int)kind].Said;

    /// <summary> Once a frame on the game's own thread: the game's volume, and whether a mod's sound file came or went. </summary>
    public void Tick(float dt)
    {
        if (broken || !On)
            return;

        lookIn -= dt;
        if (lookIn > 0f)
            return;

        lookIn = LookEvery;
        try
        {
            ReadGameVolume();
            for (var k = 0; k < banks.Length; k++)
                Look((SoundKind)k);
        }
        catch (Exception e)
        {
            Break(e);
        }
    }

    /// <summary>
    /// Plays one sound, from any thread: <paramref name="strength"/> 0 to 1 sets how loud, within the user's volume.
    /// Nothing while switched off, muted or broken.
    /// </summary>
    public void Play(SoundKind kind, float strength)
    {
        if (!On || silent)
            return;

        try
        {
            var clips = banks[(int)kind].Clips;
            if (clips.Length == 0)
                return;

            var mix = Mixer();
            if (mix == null)
                return;

            var pick = Next();
            var clip = clips[(int)((uint)pick % (uint)clips.Length)];
            var rate = 0.95f + 0.1f * ((pick >> 8 & 0xFF) / 255f);
            var gain = volume * plugin.Configuration.IntimateVolume * (0.35f + 0.65f * Math.Clamp(strength, 0f, 1f));
            if (gain <= 0.001f)
                return;

            lock (gate)
            {
                if (CountVoices(mix) >= MostVoices)
                    return;
                mix.AddMixerInput(new Voice(clip, rate, gain));
            }
        }
        catch (Exception e)
        {
            Break(e);
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            try
            {
                output?.Stop();
                output?.Dispose();
            }
            catch (Exception)
            {
                // Going away: nothing to tell.
            }

            output = null;
            mixer = null;
        }
    }

    private MixingSampleProvider? Mixer()
    {
        lock (gate)
        {
            if (mixer != null)
                return mixer;

            mixer = new MixingSampleProvider(WaveFormat.CreateIeeeFloatWaveFormat(MixRate, 2)) { ReadFully = true };
            output = new WaveOutEvent { DesiredLatency = 90, NumberOfBuffers = 3 };
            output.Init(mixer);
            output.Play();
            FileLog.Write("sounds: playing through the computer's default output");
            return mixer;
        }
    }

    private static int CountVoices(MixingSampleProvider mix)
    {
        var count = 0;
        foreach (var _ in mix.MixerInputs)
            count++;
        return count;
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

    /// <summary> Whether a mod gives its own sound of this kind; when that changes, its clips are read off the game's thread. </summary>
    private void Look(SoundKind kind)
    {
        var bank = banks[(int)kind];
        if (bank.Loading)
            return;

        // The user's own choice first: none of this kind, or their own files where any of them is still there.
        var config = plugin.Configuration;
        var source = config.SourceOf(kind);
        if (source == SoundSource.Off)
        {
            if (bank.From != "off")
            {
                (bank.From, bank.Clips, bank.Said) = ("off", [], "off");
                FileLog.Write($"sounds: {Name(kind)}: off");
            }

            return;
        }

        if (source == SoundSource.Files && LookAtFiles(kind, bank, config.FilesOf(kind)))
            return;

        var path = PathOf(kind);
        var file = string.Empty;
        try
        {
            file = Plugin.PluginInterface.GetIpcSubscriber<string, int, string>(PenumbraResolve).InvokeFunc(path, 0) ?? string.Empty;
        }
        catch (Exception)
        {
            // No Penumbra: the game's own files only.
        }

        string from;
        byte[]? bytes = null;
        if (file.Length > 0 && Path.IsPathRooted(file) && File.Exists(file))
        {
            from = $"{file}|{File.GetLastWriteTimeUtc(file).Ticks}";
        }
        else if (Plugin.Data.FileExists(path))
        {
            from = $"game:{path}";
            bytes = Plugin.Data.GetFile(path)?.Data;
        }
        else
        {
            from = "stand-in";
        }

        if (from == bank.From)
            return;

        bank.From = from;
        if (from == "stand-in")
        {
            (bank.Clips, bank.Said) = (Ready(Synth(kind)), StandIn);
            FileLog.Write($"sounds: {Name(kind)}: Entwine's stand-in (a Penumbra mod can give its own at {path})");
            return;
        }

        bank.Loading = true;
        var name = bytes != null ? path : Path.GetFileName(file);
        Task.Run(() =>
        {
            try
            {
                // A mod's file is read as the user's own are: no larger than they may be, each sound cut to their length.
                var said = new List<string>();
                var data = bytes ?? (new FileInfo(file).Length <= SoundFiles.MostBytes ? File.ReadAllBytes(file) : null);
                if (data == null)
                    said.Add($"larger than {SoundFiles.MostBytes / (1024 * 1024)} MB");
                var clips = data != null ? SoundFiles.Read(data, said) : [];
                foreach (var line in said)
                    FileLog.Write($"sounds: {Name(kind)} from {name}: {line}");
                if (clips.Count == 0)
                {
                    (bank.Clips, bank.Said) = (Ready(Synth(kind)), StandIn);
                    FileLog.Write($"sounds: {Name(kind)}: nothing playable in {name}, Entwine's stand-in instead");
                }
                else
                {
                    (bank.Clips, bank.Said) = (Ready(clips), "a mod's");
                    FileLog.Write($"sounds: {Name(kind)}: {clips.Count} sound(s) from {name}");
                }
            }
            catch (Exception e)
            {
                (bank.Clips, bank.Said) = (Ready(Synth(kind)), StandIn);
                FileLog.Write($"sounds: {Name(kind)}: {name} could not be read ({e.GetType().Name}: {e.Message}), Entwine's stand-in instead");
            }
            finally
            {
                bank.Loading = false;
            }
        });
    }

    /// <summary>
    /// The user's own files for one kind: read off the game's thread when they changed. False when none of them is
    /// there any more, so the default plays instead; true otherwise, also while they are being read.
    /// </summary>
    private bool LookAtFiles(SoundKind kind, Bank bank, List<string> picked)
    {
        var there = new List<string>();
        var stamp = new System.Text.StringBuilder("files:");
        foreach (var file in picked.ToArray())
        {
            if (there.Count >= SoundFiles.MostFiles || string.IsNullOrWhiteSpace(file) || !Path.IsPathRooted(file) || !File.Exists(file))
                continue;

            there.Add(file);
            stamp.Append(file).Append('|').Append(File.GetLastWriteTimeUtc(file).Ticks).Append(';');
        }

        if (there.Count == 0)
        {
            // The default is looked at instead, as if no files were picked.
            if (!bank.FilesGoneSaid)
            {
                bank.FilesGoneSaid = true;
                FileLog.Write($"sounds: {Name(kind)}: none of your files is there, the default plays instead");
            }

            return false;
        }

        bank.FilesGoneSaid = false;
        var from = stamp.ToString();
        if (from == bank.From)
            return true;

        bank.From = from;
        bank.Loading = true;
        Task.Run(() =>
        {
            try
            {
                var clips = new List<SoundClip>();
                foreach (var file in there)
                {
                    var said = new List<string>();
                    var size = new FileInfo(file).Length;
                    var read = size <= SoundFiles.MostBytes ? SoundFiles.Read(File.ReadAllBytes(file), said, Mp3) : [];
                    if (size > SoundFiles.MostBytes)
                        said.Add($"larger than {SoundFiles.MostBytes / (1024 * 1024)} MB");
                    foreach (var line in said)
                        FileLog.Write($"sounds: {Name(kind)} from {Path.GetFileName(file)}: {line}");
                    clips.AddRange(read);
                }

                if (clips.Count == 0)
                {
                    (bank.Clips, bank.Said) = (Ready(Synth(kind)), StandInForFiles);
                    FileLog.Write($"sounds: {Name(kind)}: none of your {there.Count} file(s) could be played, Entwine's stand-in instead");
                }
                else
                {
                    (bank.Clips, bank.Said) = (Ready(clips), clips.Count == 1 ? "1 of your sounds" : $"{clips.Count} of your sounds");
                    FileLog.Write($"sounds: {Name(kind)}: {clips.Count} sound(s) from your {there.Count} file(s)");
                }
            }
            catch (Exception e)
            {
                (bank.Clips, bank.Said) = (Ready(Synth(kind)), StandInForFiles);
                FileLog.Write($"sounds: {Name(kind)}: your files could not be read ({e.GetType().Name}: {e.Message}), Entwine's stand-in instead");
            }
            finally
            {
                bank.Loading = false;
            }
        });
        return true;
    }

    /// <summary> An MP3, by Windows' own decoder: null where that is not there or the file is not right. </summary>
    private static SoundClip? Mp3(byte[] data)
    {
        try
        {
            using var reader = new Mp3FileReaderBase(new MemoryStream(data), format => new AcmMp3FrameDecompressor(format));
            var provider = reader.ToSampleProvider();
            var channels = provider.WaveFormat.Channels;
            var rate = provider.WaveFormat.SampleRate;
            var most = (long)(rate * SoundFiles.MostSeconds) * channels;
            var samples = new List<float>();
            var buffer = new float[4096 * Math.Max(channels, 1)];
            int read;
            while (samples.Count < most && (read = provider.Read(buffer, 0, buffer.Length)) > 0)
            {
                for (var k = 0; k < read && samples.Count < most; k++)
                    samples.Add(buffer[k]);
            }

            return samples.Count > 0 ? new SoundClip(samples.ToArray(), channels, rate) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string Name(SoundKind kind) => kind switch { SoundKind.Plap => "plaps", SoundKind.Mouth => "mouth", _ => "climax" };

    private static List<SoundClip> Synth(SoundKind kind) => kind switch
    {
        SoundKind.Plap => SoundSynth.Plaps(),
        SoundKind.Mouth => SoundSynth.Mouth(),
        _ => SoundSynth.Cum(),
    };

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
        Dispose();
    }

    /// <summary> One clip playing once, a little faster or slower, at a set loudness: done when it has played out. </summary>
    private sealed class Voice(float[] clip, float rate, float gain) : ISampleProvider
    {
        private double at;

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(MixRate, 2);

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
                buffer[offset + written] = (clip[i * 2] + (clip[(i + 1) * 2] - clip[i * 2]) * t) * gain;
                buffer[offset + written + 1] = (clip[i * 2 + 1] + (clip[(i + 1) * 2 + 1] - clip[i * 2 + 1]) * t) * gain;
                written += 2;
                at += rate;
            }

            return written;
        }
    }
}
