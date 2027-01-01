using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game.Config;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Entwine.Sound;

/// <summary> Intimate mode's sounds, played by the plugin itself on this computer. </summary>
internal sealed class SoundService : ISoundOut, IRoundOut, IDisposable
{
    public const int MixRate = SoundVoice.MixRate;

    /// <summary> What the sound card is handed ahead, in milliseconds, and in how many pieces. Three pieces of 20 ran dry fourteen times a second: small holes, heard as a crackle. </summary>
    private const int Ahead = 100, Pieces = 10;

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
    private volatile SoundQueue? queue;
    private float toldDry;
    private int random = Environment.TickCount;

    /// <summary> The sounds Entwine brings along, by category, ready for the mixer: null until they are read, empty when the plugin has none. </summary>
    private volatile Dictionary<string, float[][]>? pack;
    private readonly Dictionary<string, SoundDeck> decks = new(StringComparer.Ordinal);
    private readonly Speaker tried = new();
    private int packAsked;

    /// <summary> Where sounds are heard from: the camera, read once a frame on the game's own thread; null while it is not known. </summary>
    private volatile Ear? ear;

    private readonly SoundLanes lanes = new();

    /// <summary> What is still heard of this round fades within so many seconds, or only its voices. </summary>
    public void Hush(object round, float within, bool voices = false)
    {
        lock (gate)
            lanes.Hush(round, within, voices);
    }

    private readonly int[] began = new int[Enum.GetValues<SoundLane>().Length];
    private float countedFor;

    /// <summary> Counts what begins, for a line in the log now and then: so "too much at once" can be told from it. </summary>
    private void Count(SoundLane lane) => began[(int)lane]++;

    private void TellCount(float dt)
    {
        countedFor += dt;
        if (countedFor < 30f)
            return;

        lock (gate)
        {
            if (began.Sum() >= 20)
                FileLog.Write($"sounds: in {countedFor:F0} s began {string.Join(", ", Enum.GetValues<SoundLane>().Where(lane => began[(int)lane] > 0).Select(lane => $"{began[(int)lane]} {(lane == SoundLane.None ? "others" : lane)}"))}");
            Array.Clear(began);
        }

        countedFor = 0f;
    }

    /// <summary> How many sounds play right now: counted here, the mixer's own list is the audio thread's. </summary>
    private int voices;

    public SoundService(Plugin plugin)
    {
        this.plugin = plugin;
        Shelf = new VoiceShelf(Path.Combine(Plugin.PluginInterface.GetPluginConfigDirectory(), "voices"), FileLog.Write, Mp3);
        Task.Run(Shelf.Look);
    }

    /// <summary> The voices the user brought along. </summary>
    public VoiceShelf Shelf { get; }

    /// <summary> True while sounds may play at all: switched on, adult content on, and intimate mode on or somebody else's round or animation heard here (<see cref="Watched"/>). </summary>
    public bool On
    {
        get
        {
            var config = plugin.Configuration;
            return !broken && config.IntimateSounds && config.AdultContent && (config.IntimateMode || watchedFor > 0f);
        }
    }

    private volatile float watchedFor;

    /// <summary> What pairs near do among themselves is heard here this frame, or the Sounds page shows: said every frame while it is. That needs adult content and the sound switch, not the switch of
    /// intimate mode, which is for the user's own rounds. The first time, the choices and the files are looked at right away. </summary>
    public void Watched()
    {
        if (watchedFor <= 0f)
            Refresh();
        watchedFor = 2f;
    }

    /// <summary> Looks at the choices and the files again at the next tick: the user changed something. </summary>
    public void Refresh() => lookIn = 0f;

    /// <summary> The recordings of one voice: read when somebody near has it, and let go of a while after. </summary>
    private sealed class VoiceBank
    {
        public volatile Dictionary<string, float[][]>? Pools;
        public long UsedAt;
    }

    private readonly ConcurrentDictionary<string, VoiceBank> voiceBanks = new(StringComparer.Ordinal);
    private VoiceKind? trying;
    private float tryingHeat = 0.5f;
    private long tryingSince;

    /// <summary> How long a voice nobody needs any more is kept, in milliseconds. </summary>
    private const long VoiceKept = 300_000;

    /// <summary> Somebody in a round here has this voice: its recordings are read off the game's thread, before the first moan where it can be. Not while moans are off, or are
    /// the user's own files. </summary>
    public void Need(VoiceKind? voice)
    {
        if (voice != null && On && UsesPack(SoundKind.Moan))
            Read(voice);
    }

    private void Read(VoiceKind voice)
    {
        // Asked every frame of a round: nothing is made here for a voice that is there already.
        var bank = voiceBanks.GetOrAdd(voice.Id, static (_, asked) => asked.Service.BeginReading(asked.Voice), (Service: this, Voice: voice));
        bank.UsedAt = Environment.TickCount64;
    }

    /// <summary> Starts reading the recordings of a voice off the game's thread. </summary>
    private VoiceBank BeginReading(VoiceKind voice)
    {
        var made = new VoiceBank();
        Task.Run(() =>
        {
            var said = new List<string>();
            Dictionary<string, float[][]> read = [];
            try
            {
                read = Voices.IsOwn(voice.Id) ? Shelf.Load(voice, said) : SoundPack.Load(typeof(SoundService).Assembly, MixRate, said, pool => Voices.IdOf(pool) == voice.Id);
            }
            catch (Exception e)
            {
                said.Add($"{e.GetType().Name}: {e.Message}");
            }

            foreach (var clips in read.Values)
            {
                foreach (var clip in clips)
                    MoanClip.Of(clip);
            }

            made.Pools = read;
            var sounds = 0;
            foreach (var pool in read.Values)
                sounds += pool.Length;
            FileLog.Write($"sounds: the voice \"{voice.Id}\" is read: {sounds} moans{(said.Count > 0 ? $" ({string.Join("; ", said)})" : string.Empty)}");
        });
        return made;
    }

    /// <summary> A voice to be heard from the settings plays as soon as it is read; and one that nobody needed for a while is let go of. </summary>
    private void TendVoices()
    {
        // Not much later, out of nowhere: one that could not play soon is forgotten.
        if (!On || Environment.TickCount64 - tryingSince > 5000)
            trying = null;
        if (trying is { } voice && voiceBanks.TryGetValue(voice.Id, out var ready) && ready.Pools != null)
        {
            trying = null;
            PlayLayer(SoundRecipes.Moan(voice, tryingHeat, 0.5f));
        }

        foreach (var (id, bank) in voiceBanks)
        {
            if (bank.Pools != null && Environment.TickCount64 - bank.UsedAt > VoiceKept)
                voiceBanks.TryRemove(id, out _);
        }
    }

    /// <summary> A voice was changed or taken away: what was read of it is let go of. </summary>
    public void Forget(string id) => voiceBanks.TryRemove(id, out _);

    /// <summary> A pack that was brought in is the voice of whoever it was meant for from now on; and how it went is said, wherever the user is by then. </summary>
    private void TendShelf()
    {
        if (Shelf.Take() is not { Said.Length: > 0 } brought)
            return;

        if (brought.Voice is not { } voice)
        {
            plugin.Toasts.Say("Voice", brought.Said, Windows.ToastKind.Warning, TimeSpan.FromSeconds(8));
            return;
        }

        Forget(voice.Id);
        lock (plugin.Deformer.Gate)
            VoiceProfiles.Pick(plugin.Configuration, plugin.Configuration.SetupFor(brought.For), voice.Id);
        plugin.Configuration.Save();
        var here = string.Equals(brought.For, plugin.Deformer.LocalName, StringComparison.Ordinal);
        var heard = SourceOf(SoundKind.Moan) switch { SoundSource.Own => string.Empty, SoundSource.Files => " You hear your own files for moans.", _ => " Moans are off: switch them on to hear it." };
        plugin.Toasts.Say("Voice", here ? $"{voice.Name} is your voice now, with {brought.Said}.{heard}" : $"{voice.Name} is the voice of {brought.For} now, with {brought.Said}.", Windows.ToastKind.Success, TimeSpan.FromSeconds(7));
        if (here)
            TryVoice(voice);
    }

    /// <summary> Lets the user hear a voice they pick, also while moans are off or are their own files. Plays as soon as it is read. "heat": how intense, 0 to 1. </summary>
    public void TryVoice(VoiceKind voice, float heat = 0.5f)
    {
        if (!On)
            return;

        (trying, tryingHeat, tryingSince) = (voice, heat, Environment.TickCount64);
        Read(voice);
        TendVoices();
    }

    /// <summary> Plays one sound of a kind at full strength, for the settings' button, a moan in this voice: on the game's own thread. </summary>
    public void Try(SoundKind kind, VoiceKind? voice = null)
    {
        Refresh();
        Tick(0f);
        if (kind == SoundKind.Moan && UsesPack(kind))
        {
            if (voice != null)
                TryVoice(voice);
            return;
        }

        if (UsesPack(kind))
        {
            var layers = new SoundLayer[3];
            var count = kind switch
            {
                SoundKind.Plap => SoundRecipes.Hit(1f, 0.5f, 0.5f, layers),
                SoundKind.Mouth => SoundRecipes.MouthHit(0.6f, 0.7f, false, layers),
                _ => SoundRecipes.Pulse(0, 1f, SoundRecipes.Inside, layers),
            };
            for (var i = 0; i < count; i++)
                PlayLayer(layers[i]);
            return;
        }

        Play(kind, 1f);
    }

    /// <summary> True when a kind plays the sounds Entwine brings along, in layers: they are read, and the user did not pick their own files or switch the kind off. </summary>
    public bool UsesPack(SoundKind kind)
        => pack is { Count: > 0 } && plugin.Configuration.SoundsOf(kind).Source == SoundSource.Own;

    /// <summary> Plays one moan: the one of the pack, null where nobody there has its voice, or one of the user's files where they picked some. "full": of somebody with a full
    /// mouth. Says how long it is in seconds, 0 when nothing plays. </summary>
    public float Moan(SoundLayer? own, float loud, Vector3? at = null, float fits = float.MaxValue, object? round = null, Speaker? speaker = null, bool full = false)
        => !UsesPack(SoundKind.Moan) ? Play(SoundKind.Moan, loud, at, fits, round, full) : own is { } layer ? PlayLayer(layer, at, fits, round, speaker) : 0f;

    /// <summary> Plays one sound of a mix from the pack, from any thread. Says how long it is in seconds, 0 when nothing plays. "fits": none that takes longer, in seconds.
    /// "round": whatever it is a part of, whose sounds make room for each other (<see cref="SoundLanes"/>); null for one by itself. "speaker": of a moan, who says it. </summary>
    public float PlayLayer(in SoundLayer layer, Vector3? at = null, float fits = float.MaxValue, object? round = null, Speaker? speaker = null)
    {
        if (!On || silent)
            return 0f;

        try
        {
            var whose = Voices.IdOf(layer.Pool);
            var pools = whose.Length == 0 ? pack : voiceBanks.TryGetValue(whose, out var bank) ? bank.Pools : null;
            var config = plugin.Configuration;
            var group = SoundRecipes.GroupOf(layer.Pool);
            if ((group == SoundGroup.Slide && !config.SlideSounds) || (group == SoundGroup.Gag && !config.GagSounds))
                return 0f;

            var heard = SoundPlace.From(at, ear, config.SoundDistance, config.SoundSides);
            var loudness = volume * config.IntimateVolume * layer.Gain * group switch
            {
                SoundGroup.Thrust => config.ThrustVolume,
                SoundGroup.Slide => config.SlideVolume,
                SoundGroup.Climax => config.CumVolume,
                SoundGroup.Voice => config.MoanVolume,
                _ => config.MouthVolume,
            };
            if (MathF.Max(heard.Left, heard.Right) * loudness <= 0.001f)
                return 0f;

            if (pools == null || !pools.TryGetValue(layer.Pool, out var clips) || clips.Length == 0 || loudness <= 0.001f || Volatile.Read(ref voices) >= MostVoices)
                return 0f;

            var pick = Next();
            var rate = layer.Rate * (0.96f + 0.08f * ((pick >> 8 & 0xFF) / 255f));
            lock (gate)
            {
                var said = layer;
                float[] clip;
                if (group == SoundGroup.Voice)
                {
                    // Nobody draws their moans: the next one goes by the one before it, and by how much time there is.
                    speaker ??= tried;
                    if (speaker.Pick.Say(layer, clips, fits) is not { } next)
                        return 0f;
                    (clip, said, rate) = (clips[next.Card], next.Said, next.Said.Rate);

                    // What a full mouth takes from it is mostly given back: it is to sound shut, not gone.
                    if (said.Muffled)
                        loudness *= MathF.Pow(MoanClip.Of(clip).Lost, 0.8f);

                    // The breath after the one before it makes way.
                    speaker.Last?.Fade(0.08f);
                }
                else
                {
                    if (!decks.TryGetValue(layer.Pool, out var deck) || deck.Count != clips.Length)
                        decks[layer.Pool] = deck = new SoundDeck(clips.Length, (uint)pick);
                    clip = clips[deck.Draw()];
                }

                var mix = Mixer();
                Interlocked.Increment(ref voices);
                var lane = SoundRecipes.LaneOf(layer);
                if (round != null && lane != SoundLane.Voice && lanes.Speaks(round))
                    loudness *= SoundLanes.Under;
                var sound = new SoundVoice(clip, rate, loudness, said.Strength * heard.Clear, heard.Left, heard.Right, channels: 1, from: said.From, muffled: said.Muffled);
                if (group == SoundGroup.Voice)
                    speaker!.Last = sound;
                if (round != null)
                    lanes.Begin(round, lane, sound);
                Count(lane);
                mix.AddMixerInput(new Voice(sound));
                return ((group == SoundGroup.Voice ? MoanClip.Of(clip).Ends : clip.Length / (float)MixRate) - said.From) / rate;
            }
        }
        catch (Exception e)
        {
            Break(e);
            return 0f;
        }
    }

    /// <summary> Where a kind's sounds come from: Entwine's own, the user's files, or none. </summary>
    public SoundSource SourceOf(SoundKind kind) => plugin.Configuration.SoundsOf(kind).Source;

    /// <summary> Reads the pack once, off the game's thread. </summary>
    private void ReadPack()
    {
        if (pack != null || Interlocked.Exchange(ref packAsked, 1) != 0)
            return;

        Task.Run(() =>
        {
            var said = new List<string>();
            Dictionary<string, float[][]> read;
            try
            {
                read = SoundPack.Load(typeof(SoundService).Assembly, MixRate, said, static pool => Voices.IdOf(pool).Length == 0);
            }
            catch (Exception e)
            {
                read = new Dictionary<string, float[][]>();
                said.Add($"{e.GetType().Name}: {e.Message}");
            }

            var sounds = 0;
            foreach (var pool in read.Values)
                sounds += pool.Length;
            foreach (var name in SoundRecipes.All)
            {
                if (!read.ContainsKey(name))
                    said.Add($"no sounds for {name}");
            }

            pack = read;
            FileLog.Write(sounds > 0
                ? $"sounds: the pack is read: {sounds} sounds in {read.Count} categories{(said.Count > 0 ? $" ({string.Join("; ", said)})" : string.Empty)}"
                : $"sounds: no pack to play ({string.Join("; ", said)}); Entwine's made sounds play instead");
        });
    }

    /// <summary> What one kind plays now, in a few words for the settings: "2 of your sounds", "Entwine's own", "off". </summary>
    public string Playing(SoundKind kind) => banks[(int)kind].Said;

    /// <summary> Once a frame on the game's own thread: now and then, the game's volume and what each kind plays. </summary>
    public void Tick(float dt)
    {
        neededFor = MathF.Max(0f, neededFor - dt);
        toldDry += dt;
        if (toldDry >= 60f && queue?.Take() is var (times, worst) && times > 0)
        {
            toldDry = 0f;
            FileLog.Write($"sounds: the output ran dry {times} time(s), the worst for {worst:F0} ms: heard as a crackle");
        }

        watchedFor = MathF.Max(0f, watchedFor - dt);
        if (!broken && Awake)
            ReadEar();
        TendVoices();
        TendShelf();
        TellCount(dt);

        lookIn -= dt;
        if (broken || lookIn > 0f)
            return;

        lookIn = LookEvery;
        if (!Awake)
        {
            Close();
            return;
        }

        try
        {
            ReadGameVolume();
            if (!On)
                return;
            ReadPack();
            foreach (var kind in Enum.GetValues<SoundKind>())
                Look(kind);
        }
        catch (Exception e)
        {
            Break(e);
        }
    }

    private volatile float neededFor;

    /// <summary> An animation of the Animations tab has sounds of its own, also outside of intimate mode: the sound card and the place they are heard from are kept ready for a while. </summary>
    public void Needed() => neededFor = 2f;

    private bool Awake => On || neededFor > 0f;

    /// <summary> How loud something at this place is, left and right, by the game's own volume. </summary>
    public (float Left, float Right) HeardAt(Vector3 at)
    {
        if (silent || broken)
            return (0f, 0f);
        var heard = SoundPlace.From(at, ear, SoundPlace.UsualCarries, true);
        return (heard.Left * volume * ModGain, heard.Right * volume * ModGain);
    }

    /// <summary> How loud a mod's sounds are beside the game's: the game plays them a little under the full of the file. </summary>
    private const float ModGain = 0.75f;

    /// <summary> Lets a sound of an animation go into the mix. </summary>
    public void Start(ModVoice voice)
    {
        if (broken)
            return;

        try
        {
            lock (gate)
            {
                var mix = Mixer();
                Interlocked.Increment(ref voices);
                mix.AddMixerInput(new Played(voice));
            }
        }
        catch (Exception e)
        {
            Break(e);
        }
    }

    /// <summary> Plays one sound, from any thread: <paramref name="strength"/> 0 to 1 sets how loud and how bright, within the user's volume. Says how long it is in seconds, 0
    /// when nothing plays. "fits": none that takes longer, in seconds. "round": as for a sound of the pack. </summary>
    public float Play(SoundKind kind, float strength, Vector3? at = null, float fits = float.MaxValue, object? round = null, bool muffled = false)
    {
        if (!On || silent)
            return 0f;

        try
        {
            var bank = banks[(int)kind];
            var clips = bank.Clips;
            var config = plugin.Configuration;
            var heard = SoundPlace.From(at, ear, config.SoundDistance, config.SoundSides);
            var loudness = volume * config.IntimateVolume * kind switch
            {
                SoundKind.Plap => config.ThrustVolume,
                SoundKind.Mouth => config.MouthVolume,
                SoundKind.Cum => config.CumVolume,
                _ => config.MoanVolume,
            };
            if (MathF.Max(heard.Left, heard.Right) * loudness <= 0.001f)
                return 0f;

            if (clips.Length == 0 || loudness <= 0.001f || Volatile.Read(ref voices) >= MostVoices)
                return 0f;

            var pick = Next();
            var index = (int)((uint)pick % (uint)clips.Length);
            var spread = kind == SoundKind.Moan ? 0.04f : 0.12f;
            var rate = 1f - spread * 0.5f + spread * ((pick >> 8 & 0xFF) / 255f);
            bool Fits(int one) => clips[one].Length / (2f * MixRate * rate) <= fits;
            for (var tries = 0; tries < clips.Length && ((clips.Length > 1 && index == bank.Last) || !Fits(index)); tries++)
                index = (index + 1) % clips.Length;
            if (!Fits(index) && bank.Last >= 0 && bank.Last < clips.Length)
                index = bank.Last;
            if (!Fits(index))
                return 0f;
            bank.Last = index;
            lock (gate)
            {
                var mix = Mixer();
                Interlocked.Increment(ref voices);
                var lane = kind switch { SoundKind.Moan => SoundLane.Voice, SoundKind.Cum => SoundLane.Pulse, _ => SoundLane.Hit };
                if (round != null && lane != SoundLane.Voice && lanes.Speaks(round))
                    loudness *= SoundLanes.Under;
                var sound = new SoundVoice(clips[index], rate, loudness, strength * heard.Clear, heard.Left, heard.Right, muffled: muffled);
                if (round != null)
                    lanes.Begin(round, lane, sound);
                Count(lane);
                mix.AddMixerInput(new Voice(sound));
            }

            return clips[index].Length / (2f * MixRate * rate);
        }
        catch (Exception e)
        {
            Break(e);
            return 0f;
        }
    }

    public void Dispose()
    {
        Shelf.Dispose();
        Close();
    }

    /// <summary> Lets the sound card go: opened again when the next sound plays. </summary>
    private void Close()
    {
        WaveOutEvent? was;
        lock (gate)
        {
            (was, output, mixer, lost, voices) = (output, null, null, false, 0);
            lanes.Clear();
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

        // What was in the old mix is never heard to its end, and would count as being heard for good.
        lanes.Clear();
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
                var card = new WaveOutEvent { DesiredLatency = Ahead, NumberOfBuffers = Pieces };
                card.PlaybackStopped += (_, stopped) =>
                {
                    if (!ReferenceEquals(output, card))
                        return;

                    lost = true;
                    Interlocked.Exchange(ref voices, 0);
                    FileLog.Write($"sounds: the output stopped ({stopped.Exception?.Message ?? "no reason given"}); opened again with the next sound");
                };
                queue = new SoundQueue(Ahead, Pieces);
                card.Init(new Limited(mix, queue));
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
        silent = masterOff || effectsOff || (!front && (plugin.Configuration.SoundMuteInBackground || !always));
    }

    /// <summary> Where the camera is and which way is to its right, for how far away and to which side a sound is. </summary>
    private unsafe void ReadEar()
    {
        try
        {
            var cameras = FFXIVClientStructs.FFXIV.Client.Game.Control.CameraManager.Instance();
            if (cameras == null || cameras->Camera == null)
            {
                ear = null;
                return;
            }

            var scene = &cameras->Camera->CameraBase.SceneCamera;
            Vector3 at = scene->Object.Position;
            Vector3 looksAt = scene->LookAtVector;
            var forward = looksAt - at;
            var right = Vector3.Cross(Vector3.UnitY, forward);
            if (forward.Length() < 1e-4f || right.Length() < 1e-4f || !float.IsFinite(at.X + at.Y + at.Z))
            {
                ear = null;
                return;
            }

            forward = Vector3.Normalize(forward);
            right = Vector3.Normalize(right);
            var ahead = at + forward * 5f;
            if (Plugin.GameGui.WorldToScreen(ahead + right, out var one) && Plugin.GameGui.WorldToScreen(ahead - right, out var other) && one.X < other.X)
                right = -right;
            ear = new Ear(at, right);
        }
        catch (Exception)
        {
            ear = null;
        }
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
                clips.AddRange(SoundFiles.ReadFile(file, said, static data => Mp3(data, SoundFiles.MostSeconds)));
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
                (bank.Clips, bank.Said) = ([], picked ? "none of your files could be played" : Own);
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
    private static SoundClip? Mp3(byte[] data, float seconds)
    {
        try
        {
            using var reader = new Mp3FileReaderBase(new MemoryStream(data), format => new AcmMp3FrameDecompressor(format));
            var provider = reader.ToSampleProvider();
            var channels = provider.WaveFormat.Channels;
            var most = (int)(provider.WaveFormat.SampleRate * seconds) * channels;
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

    /// <summary> The whole mix, kept under the top (<see cref="SoundLimit"/>). </summary>
    private sealed class Limited(ISampleProvider mix, SoundQueue dry) : ISampleProvider
    {
        private readonly SoundLimit limit = new();

        public WaveFormat WaveFormat => mix.WaveFormat;

        public int Read(float[] buffer, int offset, int count)
        {
            dry.Reads(Stopwatch.GetTimestamp());
            var read = mix.Read(buffer, offset, count);
            limit.Apply(buffer.AsSpan(offset, read));
            return read;
        }
    }

    /// <summary> A sound of an animation in the mix. </summary>
    private sealed class Played(ModVoice voice) : ISampleProvider
    {
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(MixRate, 2);

        public int Read(float[] buffer, int offset, int count) => voice.Read(buffer, offset, count);
    }

    /// <summary> A sound in the mix. </summary>
    private sealed class Voice(SoundVoice voice) : ISampleProvider
    {
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(MixRate, 2);

        public int Read(float[] buffer, int offset, int count) => voice.Read(buffer, offset, count);
    }
}
