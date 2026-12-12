using System;
using System.Collections.Generic;
using Dalamud.Configuration;
using Entwine.Bones;
using Entwine.Deform;

namespace Entwine;

[Serializable]
public class Configuration : IPluginConfiguration
{
    public const int CurrentVersion = 13;

    public int Version { get; set; } = 0;

    public bool WindowOpen { get; set; } = true;

    /// <summary> The guide opened by itself once already. It does not do so again; the settings and /entwine guide still open it. </summary>
    public bool GuideShown { get; set; } = false;

    /// <summary>
    /// The version of Entwine whose changes the user last looked at in "What's new", as "0.13.0.0". Empty: not
    /// known, which is how settings from before that window start out. A newer version shows the window once.
    /// </summary>
    public string LastSeenVersion { get; set; } = string.Empty;

    // ---- the links ----

    /// <summary> The main switch. Off: no bone is ever written. </summary>
    public bool Enabled { get; set; } = false;

    /// <summary> Seconds to fade an effect in or out. </summary>
    public float BlendTime { get; set; } = 0.25f;

    /// <summary> Adds the members of the party to the scene automatically. </summary>
    public bool PartyMode { get; set; } = false;

    /// <summary> Hands of different characters take hold of each other when they come close. </summary>
    public bool HandsEnabled { get; set; } = true;

    /// <summary>
    /// Holding and petting with the mouse: the user's hands do so where they click on another character while the key
    /// is held, and other characters' hands do so to the user's character where its setup allows. Off until the user
    /// switches it on.
    /// </summary>
    public bool ActsEnabled { get; set; } = false;

    /// <summary>
    /// The key that, held, lets a click on another character be a pet or a hold with one hand (the left
    /// button for the left hand, the right for the right), and the one for both hands at once. Each is one of
    /// <see cref="Windows.ActInput.KeyNames"/>, by its place in that list; 0 is no key.
    /// </summary>
    public int ActKey { get; set; } = 1;

    /// <inheritdoc cref="ActKey"/>
    public int ActBothKey { get; set; } = 2;

    /// <summary> Entwine shows in the game's server info bar, at the top right, where a click switches it on or off. On to begin with. </summary>
    public bool ServerBar { get; set; } = true;

    /// <summary>
    /// How the rings on the places others allow show while the key is held (see Windows.ActInput.RingNames): 0 not
    /// at all, 1 faint, as a guide to where the places are, 2 clear, as they were when a ring was the only thing to click on.
    /// </summary>
    public int ActRings { get; set; } = 1;

    /// <summary>
    /// Petting and holding the user's own body with the mouse, as others' (see Windows.ActInput): only where its own
    /// hands reach, never an arm. Only counts while <see cref="ActsEnabled"/> is on. Off until the user switches it on.
    /// </summary>
    public bool ActsOnSelf { get; set; } = false;

    /// <summary>
    /// Adult content: plugs and sockets, the adult places to touch, and anything else for adults. Off, which it is
    /// until the user switches it on, all of it is hidden, does nothing, and is not passed on to pairs.
    /// </summary>
    public bool AdultContent { get; set; } = false;

    // ---- toys ----

    /// <summary> The toy link to Intiface Central on this computer. Off until the user switches it on; needs adult content. </summary>
    public bool ToysEnabled { get; set; } = false;

    /// <summary> Where Intiface Central listens: a ws:// address on this computer. </summary>
    public string ToyAddress { get; set; } = Toys.ToyLink.DefaultAddress;

    /// <summary> The strongest any toy runs, 0 to 1, whatever its own settings say. </summary>
    public float ToyMost { get; set; } = 0.7f;

    /// <summary> Toys stay still while the user is in combat. </summary>
    public bool ToysPauseInCombat { get; set; } = true;

    /// <summary> How each toy is driven, by its name. </summary>
    public List<Toys.ToySetting>? ToySettings { get; set; }

    // ---- intimate mode ----

    /// <summary>
    /// Intimate mode: once a plug is in a socket of another body, its menu opens and the pace and the climax can be
    /// set. On to begin with, and nothing of it is there without adult content: no menu, no look, no change of any
    /// animation's speed, and nothing said to or taken from a pair.
    /// </summary>
    public bool IntimateMode { get; set; } = true;

    /// <summary> While intimate mode is on, Entwine's windows wear the wine red and gold look. Off: they stay as they are. </summary>
    public bool IntimateLook { get; set; } = true;

    /// <summary>
    /// The presses of the intimate menu go to the partner, when that is one of the user's own pairs who is shared
    /// with, and the partner's are taken. Off: intimate mode stays on this screen only.
    /// </summary>
    public bool IntimateShare { get; set; } = true;

    /// <summary> Before 1.1: the key that brought the intimate menu back, one of <see cref="Companions.CompanionWheel.KeyNames"/> by its place. Taken into <see cref="KeyBinds"/>, then 0. </summary>
    public int IntimateKey { get; set; } = 0;

    /// <summary> In intimate mode, with no looping animation to slow down or speed up, the hips of the body whose plug is in rock by themselves at the pace picked. Off to begin with. </summary>
    public bool RockWhenStill { get; set; } = false;

    /// <summary>
    /// How long the build-up to a climax takes, in seconds from the press. The shortest is the climax's own; longer, the
    /// pace first steps up to the fastest by itself (see Intimate.ClimaxPlan). As before 1.1 to begin with.
    /// </summary>
    public float ClimaxBuildUp { get; set; } = Deform.Climax.BuildFor;

    /// <summary> After this many minutes at a pace a climax comes by itself, with the build-up above; 0 for never, as to begin with. </summary>
    public float ClimaxTimer { get; set; } = 0f;

    /// <summary> In intimate mode, a plap at the deepest point of each stroke (a wet one in a mouth) and a gush with each pulse of a climax, played by the plugin (Sound.SoundService). On to begin with. </summary>
    public bool IntimateSounds { get; set; } = true;

    /// <summary> How loud those sounds are, 0 to 1, on top of the game's own sound effect volume. </summary>
    public float IntimateVolume { get; set; } = 0.7f;

    /// <summary> Where intimate mode's plaps come from: a mod's own or else the stand-ins, the user's own files, or none. </summary>
    public SoundSource PlapSound { get; set; } = SoundSource.Default;

    /// <summary> The same for a mouth's sounds. </summary>
    public SoundSource MouthSound { get; set; } = SoundSource.Default;

    /// <summary> The same for the sounds with each pulse of a climax. </summary>
    public SoundSource CumSound { get; set; } = SoundSource.Default;

    /// <summary> The user's own sound files for plaps, picked in the settings (WAV, Ogg, MP3 or .scd): one of them plays at random each time. </summary>
    public List<string> PlapFiles { get; set; } = new();

    /// <summary> The same for a mouth's sounds. </summary>
    public List<string> MouthFiles { get; set; } = new();

    /// <summary> The same for the sounds with each pulse of a climax. </summary>
    public List<string> CumFiles { get; set; } = new();

    /// <summary> Where one kind of intimate mode's sounds come from. </summary>
    internal SoundSource SourceOf(Sound.SoundKind kind) => kind switch
    {
        Sound.SoundKind.Plap => PlapSound,
        Sound.SoundKind.Mouth => MouthSound,
        _ => CumSound,
    };

    internal void SetSource(Sound.SoundKind kind, SoundSource source)
    {
        if (kind == Sound.SoundKind.Plap)
            PlapSound = source;
        else if (kind == Sound.SoundKind.Mouth)
            MouthSound = source;
        else
            CumSound = source;
    }

    /// <summary> The user's own files for one kind of intimate mode's sounds. </summary>
    internal List<string> FilesOf(Sound.SoundKind kind) => kind switch
    {
        Sound.SoundKind.Plap => PlapFiles,
        Sound.SoundKind.Mouth => MouthFiles,
        _ => CumFiles,
    };

    /// <summary> Who the parts of the user's own character may link with. Everybody in the scene, as before this setting. </summary>
    public LinkWith LinkWith { get; set; } = LinkWith.Everyone;

    public bool ShowGuides { get; set; } = true;

    /// <summary> One saved setup per character name. Null until first use; see <see cref="Prepare"/>. </summary>
    public List<CharacterSetup>? Setups { get; set; }

    // ---- pairs ----

    /// <summary>
    /// Hands the setup of the user's own character to a sync plugin that asks for it, which passes it on to the
    /// user's pairs. Off: a sync plugin is told there is nothing to share.
    /// </summary>
    public bool ShareWithPairs { get; set; } = false;

    /// <summary> Uses the setups that other players send for their own characters. </summary>
    public bool AcceptFromPairs { get; set; } = true;

    /// <summary>
    /// Debug: characters that send no setup use one made by hand on this computer, saved under their name. This
    /// is how the plugin worked before setups could be sent. Off to begin with: new players took the page for their
    /// own character, or for a way to try pairing out.
    /// </summary>
    public bool DebugSetups { get; set; } = false;

    /// <summary> Debug: characters for which the hand-made setup is used even though they send their own. </summary>
    public List<string>? PreferOwn { get; set; }

    // ---- Entwine's own pairs ----

    /// <summary>
    /// Entwine's own pairing. Off, which it is until the user switches it on, Entwine makes no connection of any
    /// kind. On, it talks to the mailbox below: about the people in <see cref="Links"/>, and with the two switches
    /// below about the players near the user.
    /// </summary>
    public bool PairingEnabled { get; set; } = false;

    /// <summary>
    /// While pairing is on, players nearby may ask to pair, from the game's menu on the user's character, and get a
    /// notification with Accept and Decline. To notice them, the meeting places of the players nearby are looked into.
    /// </summary>
    public bool AcceptPairRequests { get; set; } = true;

    /// <summary>
    /// While pairing is on, a mark under the user's character name lets nearby Entwine users find them, and the
    /// marks of the players nearby are looked for. Off until the user switches it on.
    /// </summary>
    public bool Findable { get; set; } = false;

    /// <summary>
    /// While pairing is on, the people a sync plugin (Lightless, Snowcloak, PlayerSync) syncs the user with are
    /// asked about while they are near, if they have this on as well; each side accepts once with a click, and nothing
    /// is paired without it. Off until the user switches it on; switching it off removes the pairs it made.
    /// </summary>
    public bool AutoPair { get; set; } = false;

    /// <summary>
    /// Characters whose auto-pair the user removed, or whose auto-pair request the user declined or let run out:
    /// not auto-paired or asked about again until auto-pairing goes off and on.
    /// </summary>
    public List<string>? AutoPairSkip { get; set; }

    /// <summary> Where the mailbox is. </summary>
    public string MailboxUrl { get; set; } = Pairing.HttpMailbox.DefaultAddress;

    /// <summary> The characters the user paired with, each with the secret the two plugins agreed on. Replaced, never changed in place. </summary>
    public List<Pairing.PairLink>? Links { get; set; }

    /// <summary> Random bytes made on this computer the first time pairing is used. They prove to the mailbox that a box is rewritten by whoever wrote it first. </summary>
    public string? DeviceSecret { get; set; }

    /// <summary> Characters the user added to the scene, to bring them back after a reload. </summary>
    public List<string>? SceneNames { get; set; }

    // ---- companions ----

    /// <summary>
    /// The user's companions: characters of their own making that can be summoned beside them. Each has its parts
    /// saved under its name in <see cref="Setups"/>, like any character set up by hand. Replaced, never changed in place.
    /// </summary>
    public List<Companions.CompanionConfig>? Companions { get; set; }

    /// <summary>
    /// The user's pairs (Entwine's own, auto-paired ones included) see the user's companions that are out, while they
    /// are near: each pair's Entwine summons the same companion on their own screen. On to begin with: pairs chose each
    /// other, and pairing itself is off until the user switches it on. A pair the user shares nothing with gets nothing.
    /// </summary>
    public bool ShowCompanionsToPairs { get; set; } = true;

    /// <summary> The companions of the user's pairs show on the user's screen while their owner is near. On to begin with, like the switch above. </summary>
    public bool ShowPairsCompanions { get; set; } = true;

    /// <summary> How many of the pairs' companions show at once, 1 to 4: the game's slots for such characters are shared with the user's own companions and with GPose tools. </summary>
    public int PairsCompanionsMost { get; set; } = 2;

    /// <summary> Companions walk round walls and take the stairs, by the paths of the vnavmesh plugin when it is installed. Without it they come straight. </summary>
    public bool CompanionPaths { get; set; } = true;

    /// <summary> Before 1.1: the key that opened the companions' emote wheel, one of <see cref="Companions.CompanionWheel.KeyNames"/> by its place. Taken into <see cref="KeyBinds"/>, then 0. </summary>
    public int WheelKey { get; set; } = 0;

    /// <summary> The keys the user chose, by what they do (see Windows.Hotkeys): any key with or without Ctrl, Alt and Shift, or a side mouse button. None to begin with. </summary>
    public Dictionary<string, Windows.KeyChord>? KeyBinds { get; set; }

    // ---- test motion ----

    public string TestBone { get; set; } = "n_hara";
    public float TestAmplitude { get; set; } = 0.10f;
    public float TestPeriod { get; set; } = 3.0f;

    // ---- probe and diagnostics ----

    public string BoneA { get; set; } = "j_kosi";
    public string BoneB { get; set; } = "j_kosi";
    public BoneAxis AxisA { get; set; } = BoneAxis.PlusX;
    public BoneAxis AxisB { get; set; } = BoneAxis.PlusX;

    public bool ShowOverlay { get; set; } = true;
    public float AxisLength { get; set; } = 0.08f;

    /// <summary> Where in the frame the probe reads. Anything but the render hook is for comparison only. </summary>
    public SamplePoint SamplePoint { get; set; } = SamplePoint.RenderHook;

    public bool LogStats { get; set; } = false;

    /// <summary>
    /// Fallback for testing: write the bones just before the hooked game function instead of just after it.
    /// Before it, the order against Customize+ is no longer guaranteed.
    /// </summary>
    public bool WriteEarly { get; set; } = false;

    /// <summary>
    /// Brings a loaded file up to date and fills in the lists. Lists get no default in their properties: the JSON
    /// loader would add the saved entries on top of the default ones.
    /// </summary>
    public void Prepare()
    {
        if (Version < 1)
        {
            // Version 0 had one fixed pair of characters and kept its bone settings loose in this file. They were
            // the defaults the setups now start from. The test motion moves a whole character again.
            TestBone = "n_hara";
        }

        if (Version == 0)
        {
            // A first start. Nothing is new to somebody who has only just arrived, and the guide opens for them:
            // "What's new" waits for the next version. Settings from before version 10, which brought that window,
            // keep an empty last seen version, and so are shown it once.
            LastSeenVersion = Changelog.Running;
        }

        if (Version < 3 && PairingEnabled)
        {
            // Pairing was switched on when it only talked about the user's pairs. Taking requests means looking up
            // the players nearby, so it waits until the user switches it on themselves.
            AcceptPairRequests = false;
        }

        if (Version is > 0 and < 4)
        {
            // Settings from before the switch existed: the adult parts were simply there, and in use. They stay so.
            AdultContent = true;
        }

        if (Version is > 0 and < 5)
        {
            // Setting up other characters by hand was on for everybody, and confused new players: it goes off once.
            // The setups made by hand stay saved, for whoever switches it on again in Tools.
            DebugSetups = false;
        }

        if (Version is > 0 and < 6)
        {
            // Places others may touch used to start switched off, so touching did nothing until both had found the
            // chips. A setup that never had a single place gets them all once; one with any place is left as it is.
            foreach (var setup in Setups ?? [])
            {
                if (setup != null && (setup.Spots == null || setup.Spots.Count == 0))
                    PartTemplates.AllowEverywhere(setup);
            }
        }

        if (Version is > 0 and < 7 && !HandsEnabled)
        {
            // There was one switch for everything hands do, off to begin with. It is gone: the Touch card's rows say
            // what hands do. Whoever had it off keeps hands that hold nobody's, the row they can now switch on there.
            foreach (var setup in Setups ?? [])
            {
                if (setup != null)
                    setup.Holding = false;
            }
        }

        if (Version is > 0 and < 11)
        {
            // A place used to say apart whether a hand may rest, hold or pet there. It is one switch now: a place that
            // allowed any of them allows all three; one that allowed none stays off.
            foreach (var setup in Setups ?? [])
            {
                if (setup != null)
                    PartTemplates.OfferWholePlaces(setup);
            }
        }

        if (Version < 13)
        {
            // Before 1.1 the wheel and the intimate menu each picked a key from a short list. They are kept as they
            // were, as keys of the kind every action has now.
            KeyBinds ??= new Dictionary<string, Windows.KeyChord>();
            if (Windows.Hotkeys.FromOld(WheelKey) is { } wheel)
                KeyBinds.TryAdd(Windows.Hotkeys.Wheel, wheel);
            if (Windows.Hotkeys.FromOld(IntimateKey) is { } menu)
                KeyBinds.TryAdd(Windows.Hotkeys.Menu, menu);
            WheelKey = IntimateKey = 0;
        }

        HandsEnabled = true;
        Version = CurrentVersion;
        LastSeenVersion ??= string.Empty;
        ActKey = Math.Clamp(ActKey, 0, Windows.ActInput.KeyNames.Length - 1);
        ActBothKey = Math.Clamp(ActBothKey, 0, Windows.ActInput.KeyNames.Length - 1);
        KeyBinds ??= new Dictionary<string, Windows.KeyChord>();
        foreach (var id in new List<string>(KeyBinds.Keys))
        {
            if (KeyBinds[id] is not { IsSet: true })
                KeyBinds.Remove(id);
        }
        ClimaxBuildUp = float.IsFinite(ClimaxBuildUp) ? Math.Clamp(ClimaxBuildUp, Intimate.ClimaxPlan.BuildLeast, Intimate.ClimaxPlan.BuildMost) : Deform.Climax.BuildFor;
        ClimaxTimer = float.IsFinite(ClimaxTimer) ? Math.Clamp(ClimaxTimer, 0f, Intimate.ClimaxPlan.TimerMost) : 0f;
        PlapSound = Enum.IsDefined(PlapSound) ? PlapSound : SoundSource.Default;
        MouthSound = Enum.IsDefined(MouthSound) ? MouthSound : SoundSource.Default;
        CumSound = Enum.IsDefined(CumSound) ? CumSound : SoundSource.Default;
        foreach (var files in new[] { PlapFiles ??= new(), MouthFiles ??= new(), CumFiles ??= new() })
        {
            files.RemoveAll(string.IsNullOrWhiteSpace);
            if (files.Count > Sound.SoundFiles.MostFiles)
                files.RemoveRange(Sound.SoundFiles.MostFiles, files.Count - Sound.SoundFiles.MostFiles);
        }
        ActRings = Math.Clamp(ActRings, 0, Windows.ActInput.RingNames.Length - 1);
        ToySettings ??= [];
        ToySettings.RemoveAll(setting => setting == null);
        foreach (var setting in ToySettings)
            setting.Sanitize();
        ToyMost = float.IsFinite(ToyMost) ? Math.Clamp(ToyMost, 0f, 1f) : 0.7f;
        if (!Toys.ToyLink.TryParse(ToyAddress, out _))
            ToyAddress = Toys.ToyLink.DefaultAddress;
        // Version 8 brought companions. Settings from before have none, and nothing else of theirs changes: the
        // setups made by hand stay as they are, whether or not a companion is later given one of their names.
        // Version 9 gave each companion two more choices, which those saved before get as a new one has them: it
        // looks at the user while it is their target, and it does not stand in them for emotes.
        // Slapping was taken out later, with nothing to bring up to date: a place's switch for pats and slaps is read
        // under its old name as the one for pets, the hardest slap a setup allowed is no longer read and goes with the
        // next save, and a toy that followed slaps follows pets, under the same number.
        // Version 12 brought intimate mode. Settings from before get its switches as a new user has them: the mode,
        // its look and sharing with the partner on, no key, no rocking. Nothing else of theirs changes, and without
        // adult content none of it does anything.
        Companions = Entwine.Companions.CompanionConfig.SanitizeAll(Companions);
        PairsCompanionsMost = Math.Clamp(PairsCompanionsMost, 1, Entwine.Companions.MirrorPlan.MostAllowed);
        WheelKey = Math.Clamp(WheelKey, 0, Entwine.Companions.CompanionWheel.KeyNames.Length - 1);
        IntimateKey = Math.Clamp(IntimateKey, 0, Entwine.Companions.CompanionWheel.KeyNames.Length - 1);
        Setups ??= [];
        SceneNames ??= [];
        PreferOwn ??= [];
        PreferOwn.RemoveAll(string.IsNullOrWhiteSpace);
        Links ??= [];
        AutoPairSkip ??= [];
        AutoPairSkip.RemoveAll(string.IsNullOrWhiteSpace);
        Links.RemoveAll(link => link == null || string.IsNullOrWhiteSpace(link.Identity) || link.SecretBytes() == null);
        foreach (var link in Links)
        {
            link.Name ??= string.Empty;
            link.World ??= string.Empty;
            link.Mine ??= string.Empty;
        }

        if (string.IsNullOrWhiteSpace(MailboxUrl))
            MailboxUrl = Pairing.HttpMailbox.DefaultAddress;
        Setups.RemoveAll(s => s == null);
        foreach (var setup in Setups)
            setup.Sanitize();

        BlendTime = float.IsFinite(BlendTime) ? Math.Clamp(BlendTime, 0f, 1.5f) : 0.25f;
        TestAmplitude = float.IsFinite(TestAmplitude) ? Math.Clamp(TestAmplitude, 0.01f, 0.5f) : 0.10f;
        TestPeriod = float.IsFinite(TestPeriod) ? Math.Clamp(TestPeriod, 0.5f, 10f) : 3f;
        if (string.IsNullOrWhiteSpace(TestBone))
            TestBone = "n_hara";
    }

    /// <summary> The saved setup for a character, made from the defaults the first time. </summary>
    public CharacterSetup SetupFor(string name)
    {
        Setups ??= [];
        foreach (var setup in Setups)
        {
            if (string.Equals(setup.Name, name, StringComparison.Ordinal))
                return setup;
        }

        var created = CharacterSetup.CreateOpen(name);
        created.Sanitize();
        Setups.Add(created);
        return created;
    }

    /// <summary> The saved setup for a character if there is one; never makes one. </summary>
    public CharacterSetup? SavedSetup(string name)
    {
        foreach (var setup in Setups ?? [])
        {
            if (string.Equals(setup.Name, name, StringComparison.Ordinal))
                return setup;
        }

        return null;
    }

    /// <summary> True when one of the user's companions has this name. </summary>
    public bool IsCompanion(string name)
    {
        foreach (var companion in Companions ?? [])
        {
            if (string.Equals(companion.Name, name, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    public bool PrefersOwn(string name) => PreferOwn != null && PreferOwn.Contains(name);

    public void SetPrefersOwn(string name, bool prefer)
    {
        // Replaced, never changed in place: the render hook may be reading it.
        var next = new List<string>(PreferOwn ?? []);
        next.Remove(name);
        if (prefer)
            next.Add(name);
        PreferOwn = next;
    }

    /// <summary> Raised after every save. Runs on whichever thread saved, so listeners only set a flag. </summary>
    [field: NonSerialized]
    public event Action? Saved;

    // ---- saving ----
    //
    // Writing the settings file takes the game's thread about a hundredth of a second, more with many setups. So a
    // change made in a window is noted at once (whoever listens hears of it right away) and written a moment later,
    // once nothing more has changed for a second: several clicks in a row are one write. What must not be lost, a
    // new pair's secret above all, is written at once with SaveNow. Unloading the plugin writes what still waits.

    /// <summary> A change is written once nothing more has changed for this long, in milliseconds... </summary>
    internal const long SaveQuietFor = 1000;

    /// <summary> ...and after this long at the latest while changes keep coming. </summary>
    internal const long SaveAtLatest = 5000;

    // When the oldest change that is not in the file yet was made (0: the file is up to date), and the newest.
    [NonSerialized]
    private long unsavedSince;

    [NonSerialized]
    private long unsavedLast;

    // Something small changed that is not worth a write of its own: it goes along with the next one, or when the plugin unloads.
    [NonSerialized]
    private volatile bool unsavedSmall;

    /// <summary> How many times the file was written. For the offline checks. </summary>
    [NonSerialized]
    internal int Written;

    /// <summary> Notes a change: listeners hear of it now, the file gets it within a moment (see <see cref="SaveWhenDue"/>). </summary>
    public void Save() => Save(Environment.TickCount64);

    /// <inheritdoc cref="Save()"/>
    /// <param name="now"> Milliseconds that only ever go up; the offline checks bring their own. </param>
    internal void Save(long now)
    {
        now = Math.Max(1, now);
        System.Threading.Interlocked.Exchange(ref unsavedLast, now);
        System.Threading.Interlocked.CompareExchange(ref unsavedSince, now, 0);
        Saved?.Invoke();
    }

    /// <summary> Writes the file now. For what must not be lost should the game stop within the next second. </summary>
    public void SaveNow()
    {
        Write();
        Saved?.Invoke();
    }

    /// <summary>
    /// Notes a change that is not worth a write of its own, such as the main window opening or closing: it is written
    /// with the next save, or when the plugin unloads. Nobody is told.
    /// </summary>
    public void SaveWithNext() => unsavedSmall = true;

    /// <summary> True while a change waits to be written. </summary>
    internal bool HasUnsaved() => System.Threading.Interlocked.Read(ref unsavedSince) != 0 || unsavedSmall;

    /// <summary> Every frame on the game's main thread: writes what waits, once it is time. True when it wrote. </summary>
    internal bool SaveWhenDue() => SaveWhenDue(Environment.TickCount64);

    internal bool SaveWhenDue(long now)
    {
        var since = System.Threading.Interlocked.Read(ref unsavedSince);
        if (since == 0)
            return false;

        // A clock that went backwards (it never should) writes at once rather than never.
        if (now >= since && now - System.Threading.Interlocked.Read(ref unsavedLast) < SaveQuietFor && now - since < SaveAtLatest)
            return false;

        Write();
        return true;
    }

    /// <summary> Writes what waits, if anything does. For unloading the plugin. </summary>
    internal void Flush()
    {
        if (HasUnsaved())
            Write();
    }

    private void Write()
    {
        // Cleared first: a change made while the file is written waits for the next write.
        System.Threading.Interlocked.Exchange(ref unsavedSince, 0);
        unsavedSmall = false;
        Written++;
        Plugin.PluginInterface.SavePluginConfig(this);
    }
}

/// <summary> Where one kind of intimate mode's sounds come from. </summary>
public enum SoundSource
{
    /// <summary> A Penumbra mod's own sound file, else Entwine's stand-ins. </summary>
    Default,

    /// <summary> The user's own files, picked in the settings. </summary>
    Files,

    /// <summary> None of this kind. </summary>
    Off,
}
