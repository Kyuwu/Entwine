using System;
using System.Collections.Generic;
using Dalamud.Configuration;
using Entwine.Bones;
using Entwine.Deform;

namespace Entwine;

[Serializable]
public class Configuration : IPluginConfiguration
{
    public const int CurrentVersion = 14;

    public int Version { get; set; } = 0;

    public bool WindowOpen { get; set; } = true;

    /// <summary> The guide opened by itself once already. </summary>
    public bool GuideShown { get; set; } = false;

    /// <summary> The version of Entwine whose changes the user last looked at in "What's new", as "0.13.0.0". </summary>
    public string LastSeenVersion { get; set; } = string.Empty;

    /// <summary> The main switch. </summary>
    public bool Enabled { get; set; } = false;

    /// <summary> Seconds to fade an effect in or out. </summary>
    /// <summary> Every setting as it comes: what a right click on a slider goes back to. </summary>
    internal static readonly Configuration Defaults = new();

    public float BlendTime { get; set; } = 0.25f;

    /// <summary> Adds the members of the party to the scene automatically. </summary>
    public bool PartyMode { get; set; } = false;

    /// <summary> Hands of different characters take hold of each other when they come close. </summary>
    public bool HandsEnabled { get; set; } = true;

    /// <summary> Holding and petting with the mouse: the user's hands do so where they click on another character while the key is held. </summary>
    public bool ActsEnabled { get; set; } = false;

    /// <summary> The key that, held, lets a click on another character be a pet or a hold with one hand (the left button for the left hand. </summary>
    public int ActKey { get; set; } = 1;

    /// <inheritdoc/>
    public int ActBothKey { get; set; } = 2;

    /// <summary> Entwine shows in the game's server info bar, at the top right, where a click switches it on or off. </summary>
    public bool ServerBar { get; set; } = true;

    /// <summary> How the rings on the places others allow show while the key is held (see Windows.ActInput.RingNames). </summary>
    public int ActRings { get; set; } = 1;

    /// <summary> Petting and holding the user's own body with the mouse, as others' (see Windows.ActInput): only where its own hands reach, never an arm. </summary>
    public bool ActsOnSelf { get; set; } = false;

    /// <summary> Petting and holding hands go by the skin each body's models really show (Deform.TouchSkin): a palm and fingers rest on it, an arm keeps out of it as it can. Off: by the places' guessed shapes. </summary>
    public bool TouchRealSkin { get; set; } = true;

    /// <summary> What a click pets and holds with (see Windows.ActInput): hands, feet, or each time what reaches (<see cref="TouchHands"/>, <see cref="TouchFeet"/>, <see cref="TouchAuto"/>). </summary>
    public int TouchWith { get; set; } = TouchHands;

    public const int TouchHands = 0, TouchFeet = 1, TouchAuto = 2;

    /// <summary> Settings from before Auto: feet were chosen. Only read, never written. </summary>
    public bool TouchWithFeet
    {
        set
        {
            if (value)
                TouchWith = TouchFeet;
        }
    }

    /// <summary> Adult content: plugs and sockets, the adult places to touch, and anything else for adults. </summary>
    public bool AdultContent { get; set; } = false;

    /// <summary> The toy link to Intiface Central on this computer. </summary>
    public bool ToysEnabled { get; set; } = false;

    /// <summary> Where Intiface Central listens: a ws:// address on this computer. </summary>
    public string ToyAddress { get; set; } = Toys.ToyLink.DefaultAddress;

    /// <summary> The strongest any toy runs, 0 to 1, whatever its own settings say. </summary>
    public float ToyMost { get; set; } = 0.7f;

    /// <summary> Toys stay still while the user is in combat. </summary>
    public bool ToysPauseInCombat { get; set; } = true;

    /// <summary> How each toy is driven, by its name. </summary>
    public List<Toys.ToySetting>? ToySettings { get; set; }

    /// <summary> Intimate mode: once a plug is in a socket of another body, its menu opens and the pace and the climax can be set. </summary>
    public bool IntimateMode { get; set; } = true;

    /// <summary> While intimate mode is on, Entwine's windows wear the wine red and gold look. </summary>
    public bool IntimateLook { get; set; } = true;

    /// <summary> The presses of the intimate menu go to the partner, when that is one of the user's own pairs who is shared with, and the partner's are taken. </summary>
    public bool IntimateShare { get; set; } = true;

    /// <summary> Before 1.1: the key that brought the intimate menu back, one of <see cref="Companions.CompanionWheel.KeyNames"/> by its place. </summary>
    public int IntimateKey { get; set; } = 0;

    /// <summary> In intimate mode, with no looping animation to slow down or speed up, the hips of the body whose plug is in rock by themselves at the pace picked. </summary>
    public bool RockWhenStill { get; set; } = false;

    /// <summary> How long the build-up to a climax takes, in seconds from the press. </summary>
    public float ClimaxBuildUp { get; set; } = Deform.Climax.BuildFor;

    /// <summary> After this many minutes at a pace a climax comes by itself, with the build-up above; 0 for never, as to begin with. </summary>
    public float ClimaxTimer { get; set; } = 0f;

    /// <summary> Cum on this screen: shots that fly, land and stick, strings and drips, and what flows out of an opening after a climax inside. Off until switched on. </summary>
    public bool CumEnabled { get; set; } = false;

    /// <summary> A partner who has cum on sees the user's own as well (it goes with the intimate record, as its look). </summary>
    public bool CumShown { get; set; } = true;

    /// <summary> The user's own cum: its colour (0 to 1 each), how much (0 to 1), how thick (0 to 1), and how long it stays once landed (a place in Fluid.FluidLook.StaysFor). </summary>
    public System.Numerics.Vector3 CumColour { get; set; } = Fluid.FluidLook.UsualColour;
    public float CumAmount { get; set; } = 0.6f;
    public float CumThickness { get; set; } = 0.5f;
    public int CumStays { get; set; } = 2;

    /// <summary> After a climax inside, it seeps out round the penis, gushes out as it comes out, and drips for a while after. </summary>
    public bool CumLeaks { get; set; } = true;

    /// <summary> How it is drawn: 0 smooth (Entwine draws it as a liquid into the game's picture), 1 simple (drops drawn over the game). </summary>
    public int CumDrawer { get; set; } = 0;

    /// <summary> How many drops there may be at once. </summary>
    public int CumMost { get; set; } = 3000;

    /// <summary> How the liquid goes by the game's depth: 0 as the camera says, 1 flipped, 2 not at all (drawn over everything). </summary>
    public int CumDepth { get; set; } = 0;

    /// <summary> In intimate mode, a slide each way and a hit at the deepest point of each stroke (a wet one in a mouth) and a gush with each pulse of a climax, played by the plugin (Sound.SoundService). </summary>
    public bool IntimateSounds { get; set; } = true;

    /// <summary> How loud those sounds are, 0 to 1, on top of the game's own sound effect volume. </summary>
    public float IntimateVolume { get; set; } = 0.7f;

    /// <summary> How far from the camera those sounds carry, in metres: full up close, gone at this distance. </summary>
    public float SoundDistance { get; set; } = Sound.SoundPlace.UsualCarries;

    /// <summary> Sounds come from where they happen, to the left or the right of the camera. </summary>
    public bool SoundSides { get; set; } = true;

    /// <summary> No sound while the game is not the window in front. </summary>
    public bool SoundMuteInBackground { get; set; } = true;

    /// <summary> The slides of each stroke, with going in and coming out. </summary>
    public bool SlideSounds { get; set; } = true;

    /// <summary> Gags when it goes very deep in a mouth: a voice, so off until switched on. </summary>
    public bool GagSounds { get; set; } = false;

    /// <summary> How loud each kind is next to the others, 0 to 1.5. </summary>
    public float ThrustVolume { get; set; } = 1f;
    public float SlideVolume { get; set; } = 1f;
    public float MouthVolume { get; set; } = 1f;
    public float CumVolume { get; set; } = 1f;
    public float MoanVolume { get; set; } = 1f;

    /// <summary> How wet a scene sounds: 0 builds by itself, 1 always dry, 2 always wet, 3 always sloppy. </summary>
    public int SoundWetness { get; set; } = 0;

    /// <summary> How heavy hits sound: 0 soft, 1 natural, 2 heavy. </summary>
    public int SoundWeight { get; set; } = 1;

    /// <summary> What intimate mode's plaps play: Entwine's own sounds, the user's own files, or nothing. </summary>
    public SoundChoice PlapSounds { get; set; } = new();

    /// <summary> The same for a mouth's sounds. </summary>
    public SoundChoice MouthSounds { get; set; } = new();

    /// <summary> The same for the sounds with each pulse of a climax. </summary>
    public SoundChoice CumSounds { get; set; } = new();

    /// <summary> Moans now and then while it goes on: only the user's own files, Entwine has none of its own. </summary>
    public SoundChoice MoanSounds { get; set; } = new() { Source = SoundSource.Off };

    /// <summary> What one kind of intimate mode's sounds plays. </summary>
    internal SoundChoice SoundsOf(Sound.SoundKind kind) => kind switch
    {
        Sound.SoundKind.Plap => PlapSounds ??= new(),
        Sound.SoundKind.Mouth => MouthSounds ??= new(),
        Sound.SoundKind.Cum => CumSounds ??= new(),
        _ => MoanSounds ??= new() { Source = SoundSource.Off },
    };

    /// <summary> Who the parts of the user's own character may link with. </summary>
    public LinkWith LinkWith { get; set; } = LinkWith.Everyone;

    public bool ShowGuides { get; set; } = true;

    /// <summary> What of the guide lines shows while they are on: the plug's path and bones. </summary>
    public bool GuidePath { get; set; } = true;

    public bool GuideOpening { get; set; } = true;

    public bool GuideRoom { get; set; } = true;

    /// <summary> One saved setup per character name. </summary>
    public List<CharacterSetup>? Setups { get; set; }

    /// <summary> Hands the setup of the user's own character to a sync plugin that asks for it, which passes it on to the user's pairs. </summary>
    public bool ShareWithPairs { get; set; } = false;

    /// <summary> Uses the setups that other players send for their own characters. </summary>
    public bool AcceptFromPairs { get; set; } = true;

    /// <summary> The main window's tabs in the user's order, by name; null or missing ones in the default order. </summary>
    public List<string>? MainOrder { get; set; }

    /// <summary> The main window's tabs the user switched on or off, by name; the rest as by default. </summary>
    public Dictionary<string, bool>? MainShown { get; set; }

    /// <summary> The main window's tabs show only their icons, with the name on hover. </summary>
    public bool MainIconsOnly { get; set; } = false;

    /// <summary> Debug: characters that send no setup use one made by hand on this computer, saved under their name. </summary>
    public bool DebugSetups { get; set; } = false;

    /// <summary> Debug: characters for which the hand-made setup is used even though they send their own. </summary>
    public List<string>? PreferOwn { get; set; }

    /// <summary> Entwine's own pairing. </summary>
    public bool PairingEnabled { get; set; } = false;

    /// <summary> While pairing is on, players nearby may ask to pair, from the game's menu on the user's character, and get a notification with Accept and Decline. </summary>
    public bool AcceptPairRequests { get; set; } = true;

    /// <summary> While pairing is on, a mark under the user's character name lets nearby Entwine users find them, and the marks of the players nearby are looked for. </summary>
    public bool Findable { get; set; } = false;

    /// <summary> While pairing is on, the people a sync plugin (Lightless, Snowcloak, PlayerSync) syncs the user with are asked about while they are near, if they have this on as well. </summary>
    public bool AutoPair { get; set; } = false;

    /// <summary> Characters whose auto-pair the user removed, or whose auto-pair request the user declined or let run out. </summary>
    public List<string>? AutoPairSkip { get; set; }

    /// <summary> Where the mailbox is. </summary>
    public string MailboxUrl { get; set; } = Pairing.HttpMailbox.DefaultAddress;

    /// <summary> The characters the user paired with, each with the secret the two plugins agreed on. </summary>
    public List<Pairing.PairLink>? Links { get; set; }

    /// <summary> Random bytes made on this computer the first time pairing is used. </summary>
    public string? DeviceSecret { get; set; }

    /// <summary> Characters the user added to the scene, to bring them back after a reload. </summary>
    public List<string>? SceneNames { get; set; }

    /// <summary> The user's companions: characters of their own making that can be summoned beside them. </summary>
    public List<Companions.CompanionConfig>? Companions { get; set; }

    /// <summary> The user's pairs (Entwine's own, auto-paired ones included) see the user's companions that are out, while they are near. </summary>
    public bool ShowCompanionsToPairs { get; set; } = true;

    /// <summary> The companions of the user's pairs show on the user's screen while their owner is near. </summary>
    public bool ShowPairsCompanions { get; set; } = true;

    /// <summary> How many of the pairs' companions show at once, 1 to 4: the game's slots for such characters are shared with the user's own companions and with GPose tools. </summary>
    public int PairsCompanionsMost { get; set; } = 2;

    /// <summary> Companions walk round walls and take the stairs, by the paths of the vnavmesh plugin when it is installed. </summary>
    public bool CompanionPaths { get; set; } = true;

    /// <summary> Before 1.1: the key that opened the companions' emote wheel, one of <see cref="Companions.CompanionWheel.KeyNames"/> by its place. </summary>
    public int WheelKey { get; set; } = 0;

    /// <summary> The keys the user chose, by what they do (see Windows.Hotkeys): any key with or without Ctrl, Alt and Shift, or a side mouse button. </summary>
    public Dictionary<string, Windows.KeyChord>? KeyBinds { get; set; }

    public string TestBone { get; set; } = "n_hara";
    public float TestAmplitude { get; set; } = 0.10f;
    public float TestPeriod { get; set; } = 3.0f;

    public string BoneA { get; set; } = "j_kosi";
    public string BoneB { get; set; } = "j_kosi";
    public BoneAxis AxisA { get; set; } = BoneAxis.PlusX;
    public BoneAxis AxisB { get; set; } = BoneAxis.PlusX;

    public bool ShowOverlay { get; set; } = true;
    public float AxisLength { get; set; } = 0.08f;

    /// <summary> Where in the frame the probe reads. </summary>
    public SamplePoint SamplePoint { get; set; } = SamplePoint.RenderHook;

    public bool LogStats { get; set; } = false;

    /// <summary> Fallback for testing: write the bones just before the hooked game function instead of just after it. </summary>
    public bool WriteEarly { get; set; } = false;

    /// <summary> Brings a loaded file up to date and fills in the lists. </summary>
    public void Prepare()
    {
        if (Version < 1)
        {
            TestBone = "n_hara";
        }

        if (Version == 0)
        {
            LastSeenVersion = Changelog.Running;
        }

        if (Version < 3 && PairingEnabled)
        {
            AcceptPairRequests = false;
        }

        if (Version is > 0 and < 4)
        {
            AdultContent = true;
        }

        if (Version is > 0 and < 5)
        {
            DebugSetups = false;
        }

        if (Version is > 0 and < 6)
        {
            foreach (var setup in Setups ?? [])
            {
                if (setup != null && (setup.Spots == null || setup.Spots.Count == 0))
                    PartTemplates.AllowEverywhere(setup);
            }
        }

        if (Version is > 0 and < 7 && !HandsEnabled)
        {
            foreach (var setup in Setups ?? [])
            {
                if (setup != null)
                    setup.Holding = false;
            }
        }

        if (Version is > 0 and < 11)
        {
            foreach (var setup in Setups ?? [])
            {
                if (setup != null)
                    PartTemplates.OfferWholePlaces(setup);
            }
        }

        if (Version < 13)
        {
            KeyBinds ??= new Dictionary<string, Windows.KeyChord>();
            if (Windows.Hotkeys.FromOld(WheelKey) is { } wheel)
                KeyBinds.TryAdd(Windows.Hotkeys.Wheel, wheel);
            if (Windows.Hotkeys.FromOld(IntimateKey) is { } menu)
                KeyBinds.TryAdd(Windows.Hotkeys.Menu, menu);
            WheelKey = IntimateKey = 0;
        }

        if (Version is > 0 and < 14)
        {
            foreach (var setup in Setups ?? [])
            {
                if (setup == null)
                    continue;

                if (PartTemplates.IsOffered(setup, PartTemplates.Thighs) || PartTemplates.IsOffered(setup, PartTemplates.Feet))
                    PartTemplates.SetOffered(setup, PartTemplates.LowerLegs, true);
                if (PartTemplates.IsOffered(setup, PartTemplates.Shaft))
                    PartTemplates.SetOffered(setup, PartTemplates.Balls, true);
            }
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
        IntimateVolume = float.IsFinite(IntimateVolume) ? Math.Clamp(IntimateVolume, 0f, 1f) : Defaults.IntimateVolume;
        SoundDistance = float.IsFinite(SoundDistance) ? Math.Clamp(SoundDistance, Sound.SoundPlace.LeastCarries, Sound.SoundPlace.MostCarries) : Sound.SoundPlace.UsualCarries;
        ThrustVolume = Share(ThrustVolume);
        SlideVolume = Share(SlideVolume);
        MouthVolume = Share(MouthVolume);
        CumVolume = Share(CumVolume);
        MoanVolume = Share(MoanVolume);
        SoundWetness = Math.Clamp(SoundWetness, 0, 3);
        CumAmount = float.IsFinite(CumAmount) ? Math.Clamp(CumAmount, 0f, 1f) : 0.6f;
        CumThickness = float.IsFinite(CumThickness) ? Math.Clamp(CumThickness, 0f, 1f) : 0.5f;
        CumStays = Math.Clamp(CumStays, 0, Fluid.FluidLook.StaysFor.Length - 1);
        CumDrawer = Math.Clamp(CumDrawer, 0, 1);
        CumDepth = Math.Clamp(CumDepth, 0, 2);
        CumMost = Math.Clamp(CumMost, Fluid.FluidSim.LeastDrops, Fluid.FluidSim.MostDrops);
        var colour = CumColour;
        CumColour = float.IsFinite(colour.X + colour.Y + colour.Z) ? System.Numerics.Vector3.Clamp(colour, System.Numerics.Vector3.Zero, System.Numerics.Vector3.One) : Fluid.FluidLook.UsualColour;
        SoundWeight = Math.Clamp(SoundWeight, 0, 2);

        static float Share(float volume) => float.IsFinite(volume) ? Math.Clamp(volume, 0f, 1.5f) : 1f;
        foreach (var kind in Enum.GetValues<Sound.SoundKind>())
        {
            var sounds = SoundsOf(kind);
            sounds.Source = Enum.IsDefined(sounds.Source) ? sounds.Source : SoundSource.Own;
            if (kind == Sound.SoundKind.Moan && sounds.Source == SoundSource.Own)
                sounds.Source = SoundSource.Off;
            sounds.Files ??= new();
            sounds.Files.RemoveAll(string.IsNullOrWhiteSpace);
            if (sounds.Files.Count > Sound.SoundFiles.MostFiles)
                sounds.Files.RemoveRange(Sound.SoundFiles.MostFiles, sounds.Files.Count - Sound.SoundFiles.MostFiles);
        }
        ActRings = Math.Clamp(ActRings, 0, Windows.ActInput.RingNames.Length - 1);
        ToySettings ??= [];
        ToySettings.RemoveAll(setting => setting == null);
        foreach (var setting in ToySettings)
            setting.Sanitize();
        ToyMost = float.IsFinite(ToyMost) ? Math.Clamp(ToyMost, 0f, 1f) : 0.7f;
        if (!Toys.ToyLink.TryParse(ToyAddress, out _))
            ToyAddress = Toys.ToyLink.DefaultAddress;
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

    /// <summary> Forgets a character set up by hand: its saved setup and whether its own was set aside. </summary>
    public bool ForgetSetup(string name)
    {
        var gone = Setups?.RemoveAll(s => string.Equals(s.Name, name, StringComparison.Ordinal)) ?? 0;
        if (PrefersOwn(name))
            SetPrefersOwn(name, false);
        return gone > 0;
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
        var next = new List<string>(PreferOwn ?? []);
        next.Remove(name);
        if (prefer)
            next.Add(name);
        PreferOwn = next;
    }

    /// <summary> Raised after every save. </summary>
    [field: NonSerialized]
    public event Action? Saved;

    /// <summary> A change is written once nothing more has changed for this long, in milliseconds... </summary>
    internal const long SaveQuietFor = 1000;

    /// <summary> ...and after this long at the latest while changes keep coming. </summary>
    internal const long SaveAtLatest = 5000;

    [NonSerialized]
    private long unsavedSince;

    [NonSerialized]
    private long unsavedLast;

    [NonSerialized]
    private volatile bool unsavedSmall;

    /// <summary> How many times the file was written. </summary>
    [NonSerialized]
    internal int Written;

    /// <summary> Notes a change: listeners hear of it now, the file gets it within a moment (see <see cref="SaveWhenDue"/>). </summary>
    public void Save() => Save(Environment.TickCount64);

    /// <inheritdoc/>
    internal void Save(long now)
    {
        now = Math.Max(1, now);
        System.Threading.Interlocked.Exchange(ref unsavedLast, now);
        System.Threading.Interlocked.CompareExchange(ref unsavedSince, now, 0);
        Saved?.Invoke();
    }

    /// <summary> Writes the file now. </summary>
    public void SaveNow()
    {
        Write();
        Saved?.Invoke();
    }

    /// <summary> Notes a change that is not worth a write of its own, such as the main window opening or closing: it is written with the next save, or when the plugin unloads. </summary>
    public void SaveWithNext() => unsavedSmall = true;

    /// <summary> True while a change waits to be written. </summary>
    internal bool HasUnsaved() => System.Threading.Interlocked.Read(ref unsavedSince) != 0 || unsavedSmall;

    /// <summary> Every frame on the game's main thread: writes what waits, once it is time. </summary>
    internal bool SaveWhenDue() => SaveWhenDue(Environment.TickCount64);

    internal bool SaveWhenDue(long now)
    {
        var since = System.Threading.Interlocked.Read(ref unsavedSince);
        if (since == 0)
            return false;

        if (now >= since && now - System.Threading.Interlocked.Read(ref unsavedLast) < SaveQuietFor && now - since < SaveAtLatest)
            return false;

        Write();
        return true;
    }

    /// <summary> Writes what waits, if anything does. </summary>
    internal void Flush()
    {
        if (HasUnsaved())
            Write();
    }

    private void Write()
    {
        System.Threading.Interlocked.Exchange(ref unsavedSince, 0);
        unsavedSmall = false;
        Written++;
        Plugin.PluginInterface.SavePluginConfig(this);
    }
}

/// <summary> Where one kind of intimate mode's sounds come from. </summary>
public enum SoundSource
{
    /// <summary> Entwine's own sounds. </summary>
    Own,

    /// <summary> The user's own files, picked in the settings. </summary>
    Files,

    /// <summary> None of this kind. </summary>
    Off,
}

/// <summary> What one kind of intimate mode's sounds plays. </summary>
public sealed class SoundChoice
{
    public SoundSource Source { get; set; } = SoundSource.Own;

    /// <summary> The user's own files (WAV, Ogg, MP3 or .scd): one of them plays at random each time. </summary>
    public List<string> Files { get; set; } = new();
}
