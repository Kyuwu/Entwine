using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Configuration;
using Entwine.Bones;
using Entwine.Deform;

namespace Entwine;

[Serializable]
public class Configuration : IPluginConfiguration
{
    public const int CurrentVersion = 17;

    public int Version { get; set; } = 0;

    public bool WindowOpen { get; set; } = true;

    /// <summary> The guide opened by itself once already. </summary>
    public bool GuideShown { get; set; } = false;

    /// <summary> The version of Entwine whose changes the user last looked at in "What's new", as "0.13.0.0". </summary>
    public string LastSeenVersion { get; set; } = string.Empty;

    /// <summary> The main switch. </summary>
    public bool Enabled { get; set; } = false;

    /// <summary> All of Entwine waits while the user is in a duty or in a fight, and goes on after it. </summary>
    public bool OffInDuty { get; set; } = true;

    /// <summary> What it waits for now, "in combat" or "in a duty"; empty while it does not (<see cref="Plugin.WatchBusy"/>). Not saved. </summary>
    internal string Paused { get; set; } = string.Empty;

    /// <summary> It does something now: the main switch is on, and it does not wait for a duty or a fight to be over. </summary>
    internal bool Works => Enabled && Paused.Length == 0;

    /// <summary> Why it does nothing, for the user. </summary>
    internal string OffWords => !Enabled || Paused.Length == 0 ? "Entwine is off." : $"Entwine waits while you're {Paused}.";

    /// <summary> Every setting as it comes: what a right click on a slider goes back to. </summary>
    internal static readonly Configuration Defaults = new();

    /// <summary> Seconds to fade an effect in or out. </summary>
    public float BlendTime { get; set; } = 0.25f;

    /// <summary> Adds the members of the party to the scene automatically. </summary>
    public bool PartyMode { get; set; } = false;

    /// <summary> Once the switch for hands taking hold of each other. Always on now (see <see cref="Prepare"/>), as each setup has its own; only the offline checks turn it off. </summary>
    public bool HandsEnabled { get; set; } = true;

    /// <summary> The key that, held, lets a click on another character be a pet or a hold with one hand: the left button for the left one, the right for the right. </summary>
    public int ActKey { get; set; } = 1;

    /// <summary> The same with both hands at once. Both keys go by their place in Windows.ActInput.KeyNames. </summary>
    public int ActBothKey { get; set; } = 2;

    /// <summary> Entwine shows in the game's server info bar, at the top right, where a click switches it on or off. </summary>
    public bool ServerBar { get; set; } = true;

    /// <summary> How much shows while petting and holding: nothing, the marks, or a dot on every place in reach too (see Windows.ActInput.RingNames). </summary>
    public int ActRings { get; set; } = 1;

    /// <summary> How often a hand has pulled clothes off, up to the few times it takes to know how (see Windows.ActInput.Lessons). </summary>
    public int PullsDone { get; set; }

    /// <summary> Petting and holding the user's own body with the mouse, as others' (see Windows.ActInput): only where its own hands reach, never an arm. </summary>
    public bool ActsOnSelf { get; set; } = false;

    /// <summary> With the touch key held, hands and feet go on the ground, walls and furniture too (see Windows.ActInput.ThingKey). Off: the mouse touches people only. </summary>
    public bool TouchThings { get; set; } = true;

    /// <summary> Petting and holding hands go by the places' guessed shapes, as before 1.6, and not by the skin each body's models really show (Deform.TouchSkin).
    /// Off for everyone as 1.7 comes: it took the place of "Real skin", whatever that was set to. </summary>
    public bool LegacyTouch { get; set; } = false;

    /// <summary> How the user's own hands go about a pet: slow and light, as it comes, or quicker and closer. Pairs see it. </summary>
    public Deform.TouchFeel TouchFeel { get; set; } = Deform.TouchFeel.Natural;

    /// <summary> What a quick click with a hand does: a slap where there is something to slap and a pet everywhere else, always a pet, or always a slap. Only a pet while adult content is off
    /// for either of the two (Deform.LinkEngine.MaySlap). </summary>
    public Deform.ClickDoes ClickDoes { get; set; } = Deform.ClickDoes.Auto;

    /// <summary> A hand held on a penis goes on stroking by itself while the mouse stands still, in the rhythm it was moved in. </summary>
    public bool KeepsGoing { get; set; } = true;

    /// <summary> A hand that holds someone stays where it is let go, as a placed hand, until it is lifted. Its key, held as the button is let go, turns this round for that one hold. </summary>
    public bool HandsStay { get; set; } = false;

    /// <summary> That key, by its place in Windows.ActInput.KeyNames: Shift as it comes. </summary>
    public int StayKey { get; set; } = 3;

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

    /// <summary> The intimate menu as one slim strip: the pace, Climax and Cum, without the rest. </summary>
    public bool IntimateCompact { get; set; } = false;

    /// <summary> The intimate menu that shows what the moment needs and nothing else. Off: the menu as it was until 1.9, full or compact. </summary>
    public bool IntimateNewMenu { get; set; } = true;

    /// <summary> Once a round ends by itself its menu stays until the user closes it. Off: it goes with the round, as until 1.10. </summary>
    public bool IntimateMenuStays { get; set; } = true;

    /// <summary> A round of intimate mode begins with Stay in place on; as last pressed on the menu. </summary>
    public bool IntimateStay { get; set; } = true;

    /// <summary> How the user's own climax ends, as last picked on the menu: pulled out, and where aimed (Deform.FinishAim). A round begins with it. </summary>
    public bool IntimatePullOut { get; set; } = false;
    public int IntimateAim { get; set; } = 0;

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

    /// <summary> The user's own cum: its colour (0 to 1 each), how much (0 to 1), how thick (0 to 1), how see-through (0 to 1), and how long it stays once landed (a place in Cum.CumLook.StaysFor). </summary>
    public System.Numerics.Vector3 CumColour { get; set; } = Cum.CumLook.UsualColour;
    public float CumAmount { get; set; } = Cum.CumLook.UsualAmount;
    public float CumThickness { get; set; } = Cum.CumLook.UsualThickness;
    public float CumSeeThrough { get; set; } = Cum.CumLook.UsualSeeThrough;
    public int CumStays { get; set; } = Cum.CumLook.UsualStays;

    /// <summary> How fast what the user holds inside runs out once nothing keeps it in: a place in Cum.CumHeld.DripFor. </summary>
    public int HeldDrips { get; set; } = Cum.CumHeld.UsualSpeed;

    /// <summary> What the user comes from when their body has both: 0 the penis (cum), 1 the pussy (squirt). A body with one of the two comes from that one. </summary>
    public int CumFrom { get; set; } = 0;

    /// <summary> Whether anything comes out of the user's own penis, and out of their own pussy: at a climax and with the Cum button. </summary>
    public bool CumShoots { get; set; } = true;
    public bool CumSquirts { get; set; } = true;

    /// <summary> What they come from as it stands, as <see cref="CumFrom"/>: the one picked, or the other while only that one is switched on. </summary>
    internal int ComesFrom => CumShoots == CumSquirts ? CumFrom : CumShoots ? 0 : 1;

    /// <summary> The user's own squirt: its colour, how much, how far it sprays, how see-through (0 to 1 each), and how long it stays (a place in Cum.CumLook.StaysFor). </summary>
    public System.Numerics.Vector3 SquirtColour { get; set; } = Cum.CumLook.SquirtColour;
    public float SquirtAmount { get; set; } = Cum.CumLook.UsualAmount;
    public float SquirtFar { get; set; } = Cum.CumSim.UsualFar;
    public float SquirtSeeThrough { get; set; } = Cum.CumLook.SquirtSeeThrough;
    public int SquirtStays { get; set; } = Cum.CumLook.SquirtStays;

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

    /// <summary> A penis keeps its own size through animations that shrink, grow or stretch it (Deform.OwnSize). </summary>
    public bool KeepOwnSize { get; set; } = true;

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

    /// <summary> Moans while it goes on: a voice, so off until switched on. </summary>
    public SoundChoice MoanSounds { get; set; } = new() { Source = SoundSource.Off };

    /// <summary> The voice profiles the user made, and the ready-made ones they changed (Sound.VoiceProfiles). </summary>
    public List<Sound.VoiceProfile>? VoiceProfiles { get; set; }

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

    /// <summary> The fit lines over the game while a plug is linked (Settings, Help and fixes): off as it comes. </summary>
    public bool ShowGuides { get; set; } = false;

    /// <summary> What of the fit lines shows while they are on: the plug's path and bones. </summary>
    public bool GuidePath { get; set; } = true;

    public bool GuideOpening { get; set; } = true;

    public bool GuideRoom { get; set; } = true;

    /// <summary> One saved setup per character name. </summary>
    public List<CharacterSetup>? Setups { get; set; }

    /// <summary> The main window's tabs in the user's order, by name; null or missing ones in the default order. </summary>
    public List<string>? MainOrder { get; set; }

    /// <summary> The main window's tabs the user switched on or off, by name; the rest as by default. </summary>
    public Dictionary<string, bool>? MainShown { get; set; }

    /// <summary> Debug: characters that send no setup use one made by hand on this computer, saved under their name. </summary>
    public bool DebugSetups { get; set; } = false;

    /// <summary> Settings, Help and fixes: shows the tools for testing and finding faults. Off: only the few that help a player. </summary>
    public bool DeveloperTools { get; set; } = false;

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

    /// <summary> How far pairing goes: the bar on the Pairs page. Read out of the two switches it took the place of, so a file from before and the switch on Overview mean what they did. </summary>
    internal Pairing.PairStage Stage => !PairingEnabled ? Pairing.PairStage.Off : !AutoPair ? Pairing.PairStage.ByHand : Everyone ? Pairing.PairStage.Everyone : Pairing.PairStage.AutoAsk;

    /// <summary> True for a pair that is kept while nothing goes to it or comes from it: one the user paused, and one auto-pairing made while that is off. </summary>
    internal bool Rests(Pairing.PairLink link) => link.Auto && !AutoPair || IsPaused(link);

    /// <summary> True for a pair the user paused, until they resume or its time is over. </summary>
    internal bool IsPaused(Pairing.PairLink link) => Pairing.PairRules.Paused(this, link.Mine, link.Identity);

    /// <summary> What the user picked for single pairs, and for everyone else (<see cref="Pairing.PairRules"/>). </summary>
    public List<Pairing.PairRule>? PairRules { get; set; }

    /// <summary> Characters the user keeps away (<see cref="Pairing.PairService.KeepAway"/>): not asked about by themselves until the user lets them back. The same as <see cref="EveryoneSkip"/>. </summary>
    public List<string>? AutoPairSkip { get; set; }

    /// <summary> Why each of them is kept away, for whom that is known. </summary>
    public List<Pairing.KeptOne>? KeptFor { get; set; }

    /// <summary> With <see cref="AutoPair"/> on: everybody near who has this on too is a light pair, without a question (<see cref="Pairing.Strangers"/>). </summary>
    public bool Everyone { get; set; } = false;

    /// <summary> Those light pairs see and do what is for adults as well, where both have this on. </summary>
    public bool EveryoneAdult { get; set; } = false;

    /// <summary> Characters the user keeps away from that. An older Entwine had other names here than in <see cref="AutoPairSkip"/>; they are put together when the file is read. </summary>
    public List<string>? EveryoneSkip { get; set; }

    /// <summary> What it means to pair with everyone was said once, and the user turned it on. </summary>
    public bool EveryoneKnown { get; set; } = false;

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

    /// <summary> An animation of the Animations tab goes on while the user walks. With a pair each screen goes by its own, so it takes both. </summary>
    public bool AnimWalks { get; set; } = false;

    /// <summary> Whoever carries the other one in it takes real steps then, as the game has them (Anims.Strides). Off: they glide. Only how it looks on this screen. </summary>
    public bool AnimCarrierWalks { get; set; } = true;

    /// <summary> The sounds an animation of the Animations tab brings with it are heard, and what the game plays under it. Off: both are silent, on this computer only. </summary>
    public bool AnimSounds { get; set; } = false;

    /// <summary> The effects an animation of the Animations tab asks for show (Anims.AnimEffects). </summary>
    public bool AnimEffects { get; set; } = false;

    /// <summary> Toward a climax an animation for two of the Animations tab makes a last thrust: a stroke of its own ends in deep just as it begins, where it stays; pulled out, it stays just outside (Anims.LastThrust). </summary>
    public bool AnimLastThrust { get; set; } = true;

    /// <summary> An animation for two of the Animations tab begins standing still, where it has the two, until one of them picks a place in intimate mode's menu; and stands still just
    /// outside whenever Outside is picked (Anims.OutHold). </summary>
    public bool AnimPauses { get; set; } = true;

    /// <summary> The pictures of the animations show the user, and whoever they are with, as they look; off: as figures of bones (Portraits.BodyPictures). On this computer only. </summary>
    public bool RealBodies { get; set; } = true;

    /// <summary> And the picture of the two on the Pairs page. </summary>
    public bool RealBodiesPairs { get; set; } = true;

    /// <summary> The good shot swings slowly to and fro round whoever it shows (Deform.ShotLook). </summary>
    public bool ShotDrifts { get; set; } = false;

    /// <summary> The good shot goes without the game's windows (Interop.ShotScreen). </summary>
    public bool ShotHidesWindows { get; set; } = true;

    /// <summary> But with the chat. </summary>
    public bool ShotKeepsChat { get; set; } = true;

    /// <summary> Record mode: OBS films what plays (Recording.RecordService), by its own connection on this computer. </summary>
    public bool ObsEnabled { get; set; } = false;
    public int ObsPort { get; set; } = Recording.ObsLink.DefaultPort;

    /// <summary> The password of that, as the user typed it: never logged, and in nothing that is shared. </summary>
    public string ObsPassword { get; set; } = string.Empty;

    /// <summary> How OBS was before a recording that broke off; null while there is nothing to put back. </summary>
    public Recording.ObsKept? ObsKept { get; set; }

    /// <summary> What is filmed: the shape (Recording.FrameBox.Shapes), the place of the frame in shares of the screen, how many loops (Recording.RecordWish), and the fades in seconds. </summary>
    public int RecordShape { get; set; } = 1;
    public float[]? RecordFrame { get; set; }
    public int RecordLoops { get; set; } = 2;
    public float RecordFade { get; set; } = 1f;

    /// <summary> The Animations tab: the animations with a heart, by their ids. </summary>
    public List<string>? AnimHearts { get; set; }

    /// <summary> The animations that were played last, by their ids, the last one first; also those that are not there now. </summary>
    public List<string>? AnimLately { get; set; }

    /// <summary> Which part the user plays in an animation they swapped the parts of, by its id: 0 for the first, who gives as far as that is known. </summary>
    public Dictionary<string, int>? AnimParts { get; set; }

    /// <summary> How the two are set apart by hand in an animation, for those where they are; the one that was set last comes last. </summary>
    public List<Anims.AnimSetApart>? AnimApart { get; set; }

    /// <summary> Who an animation was last played with, by name; empty while there was nobody yet. </summary>
    public string AnimWith { get; set; } = string.Empty;

    /// <summary> How many of the pairs' companions show at once, 1 to 4: the game's slots for such characters are shared with the user's own companions and with GPose tools. </summary>
    public int PairsCompanionsMost { get; set; } = 2;

    /// <summary> Companions walk round walls and take the stairs, by the paths of the MappingTheRealm plugin when it is installed. </summary>
    public bool CompanionPaths { get; set; } = true;

    /// <summary> A click or a command can make a companion the game's target, outside fights and duties. The game's server is told of nobody then (<see cref="Interop.TargetGuard"/>). </summary>
    public bool CompanionsTargetable { get; set; } = true;

    /// <summary> The little thing that circles the user. On this screen alone, never sent to pairs. </summary>
    public Companions.OrbiterConfig? Orbiter { get; set; }

    /// <summary> The second and the third of them (see <see cref="OrbiterAt"/>). </summary>
    public List<Companions.OrbiterConfig>? MoreOrbiters { get; set; }

    /// <summary> The settings of one of the user's floating friends, from 0: one there was none of yet begins as the first is. </summary>
    internal Companions.OrbiterConfig OrbiterAt(int which)
    {
        var first = Orbiter ??= new Companions.OrbiterConfig();
        if (which <= 0)
            return first;

        var more = MoreOrbiters ??= [];
        while (more.Count < which)
            more.Add(first.Another());
        return more[which - 1];
    }

    /// <summary> The dialogues the user made, in their order; and how large their box is on the screen, against the game's own. </summary>
    public List<Dialogs.Dialogue>? Dialogues { get; set; }
    public float DialogSize { get; set; } = 1f;

    /// <summary> The moodles and the effects of mods the user added to the Keys page, in their order. </summary>
    public List<Pops.KeyPop>? KeyPops { get; set; }

    /// <summary> Whether moodles and effects come by themselves, what comes at which moment (the name of a Pops.Moment), and the moodles one put on. On this computer only. </summary>
    public bool MomentPopsOn { get; set; } = true;
    public Dictionary<string, Pops.KeyPop>? MomentPops { get; set; }
    public List<Pops.WornMoodle>? MomentMoodles { get; set; }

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

    /// <summary> How each kind of notification comes (see <see cref="NoteOf"/>). </summary>
    public NoteChoice? NoteRequests { get; set; }
    public NoteChoice? NoteSuccess { get; set; }
    public NoteChoice? NoteWarnings { get; set; }
    public NoteChoice? NoteInfo { get; set; }

    /// <summary> Notifications come at the left of the screen instead of the right. </summary>
    public bool NotesLeft { get; set; } = false;

    /// <summary> How far below the top of the screen notifications begin. </summary>
    public float NotesDown { get; set; } = 50f;

    /// <summary> How long notifications without a question stay, times their usual time. </summary>
    public float NotesTime { get; set; } = 1f;

    /// <summary> A click on a notification without a question closes it. </summary>
    public bool NotesClickCloses { get; set; } = false;

    internal const float NotesDownMost = 800f, NotesTimeLeast = 0.5f, NotesTimeMost = 4f;

    /// <summary> How notifications of a kind come. </summary>
    internal NoteChoice NoteOf(Windows.ToastKind kind) => kind switch
    {
        Windows.ToastKind.Request => NoteRequests ??= new(),
        Windows.ToastKind.Success => NoteSuccess ??= new(),
        Windows.ToastKind.Warning => NoteWarnings ??= new(),
        _ => NoteInfo ??= new(),
    };

    /// <summary> Puts right what a file may have wrong about notifications. </summary>
    private void PrepareNotes()
    {
        foreach (var kind in Enum.GetValues<Windows.ToastKind>())
        {
            var note = NoteOf(kind);
            note.Sound = Math.Clamp(note.Sound, 0, NoteChoice.Sounds);

            // A question has to show, or nobody can answer it.
            if (!Enum.IsDefined(note.Where) || (kind == Windows.ToastKind.Request && note.Where is NoteWhere.Chat or NoteWhere.Off))
                note.Where = NoteWhere.PopUp;
        }

        NotesDown = float.IsFinite(NotesDown) ? Math.Clamp(NotesDown, 0f, NotesDownMost) : 50f;
        NotesTime = float.IsFinite(NotesTime) ? Math.Clamp(NotesTime, NotesTimeLeast, NotesTimeMost) : 1f;
    }

    /// <summary> Brings a loaded file up to date and fills in the lists. </summary>
    public void Prepare()
    {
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

        // They were on as they came until 1.6 and saved that way, so most never chose them.
        if (Version < 16)
        {
            ShowGuides = false;
        }

        // The lips came as a place in 1.8: on for a face that is open to touch already, so they are no exception nobody made.
        if (Version is > 0 and < 17)
        {
            foreach (var setup in Setups ?? [])
            {
                if (setup != null && PartTemplates.IsOffered(setup, PartTemplates.Cheeks) && PartTemplates.IsOffered(setup, PartTemplates.Nose))
                    PartTemplates.SetOffered(setup, PartTemplates.Lips, true);
            }
        }

        var rolesCame = Version is > 0 and < 15;

        HandsEnabled = true;
        Version = CurrentVersion;
        LastSeenVersion ??= string.Empty;
        ActKey = Math.Clamp(ActKey, 0, Windows.ActInput.KeyNames.Length - 1);
        ActBothKey = Math.Clamp(ActBothKey, 0, Windows.ActInput.KeyNames.Length - 1);
        StayKey = Math.Clamp(StayKey, 0, Windows.ActInput.KeyNames.Length - 1);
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
        var cum = new Cum.CumLook(CumColour, CumAmount, CumThickness, CumStays, CumSeeThrough);
        (CumColour, CumAmount, CumThickness, CumSeeThrough, CumStays) = (cum.Colour, cum.Amount, cum.Thickness, cum.SeeThrough, cum.Stays);
        var squirt = Cum.CumLook.Squirt(SquirtColour, SquirtAmount, SquirtStays, SquirtSeeThrough);
        (SquirtColour, SquirtAmount, SquirtSeeThrough, SquirtStays) = (squirt.Colour, squirt.Amount, squirt.SeeThrough, squirt.Stays);
        SquirtFar = float.IsFinite(SquirtFar) ? Math.Clamp(SquirtFar, 0f, 1f) : Cum.CumSim.UsualFar;
        CumFrom = Math.Clamp(CumFrom, 0, 1);
        HeldDrips = Math.Clamp(HeldDrips, 0, Cum.CumHeld.DripFor.Length - 1);
        SoundWeight = Math.Clamp(SoundWeight, 0, 2);
        if (!Enum.IsDefined(TouchFeel))
            TouchFeel = Deform.TouchFeel.Natural;
        if (!Enum.IsDefined(ClickDoes))
            ClickDoes = Deform.ClickDoes.Auto;

        PrepareNotes();

        static float Share(float volume) => float.IsFinite(volume) ? Math.Clamp(volume, 0f, 1.5f) : 1f;
        foreach (var kind in Enum.GetValues<Sound.SoundKind>())
        {
            var sounds = SoundsOf(kind);
            sounds.Source = Enum.IsDefined(sounds.Source) ? sounds.Source : Defaults.SoundsOf(kind).Source;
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
        Dialogues = Dialogs.Dialogue.SanitizeAll(Dialogues);
        KeyPops = Pops.KeyPop.SanitizeAll(KeyPops);
        MomentPops = Pops.Moments.Sanitize(MomentPops);
        MomentMoodles = Pops.WornMoodle.SanitizeAll(MomentMoodles);
        foreach (var id in new List<string>(KeyBinds.Keys))
        {
            if (id.StartsWith(Windows.Hotkeys.PopPrefix, StringComparison.Ordinal) && !KeyPops.Exists(one => id.AsSpan(Windows.Hotkeys.PopPrefix.Length).SequenceEqual(one.Id)))
                KeyBinds.Remove(id);
        }

        DialogSize = float.IsFinite(DialogSize) ? Math.Clamp(DialogSize, 0.6f, 1.6f) : 1f;
        ObsPort = ObsPort is > 0 and < 65536 ? ObsPort : Recording.ObsLink.DefaultPort;
        ObsPassword ??= string.Empty;
        RecordShape = Math.Clamp(RecordShape, 0, Recording.FrameBox.Shapes.Length - 1);
        RecordFade = float.IsFinite(RecordFade) ? Math.Clamp(RecordFade, 0.1f, 10f) : 1f;
        AnimHearts?.RemoveAll(string.IsNullOrWhiteSpace);
        AnimLately?.RemoveAll(string.IsNullOrWhiteSpace);
        Anims.AnimSetApart.Tidy(AnimApart);
        AnimWith ??= string.Empty;
        Orbiter ??= new Entwine.Companions.OrbiterConfig();
        Orbiter.Sanitize();
        MoreOrbiters?.RemoveAll(one => one == null);
        if (MoreOrbiters is { Count: >= Entwine.Companions.OrbiterGroup.Most } more)
            more.RemoveRange(Entwine.Companions.OrbiterGroup.Most - 1, more.Count - (Entwine.Companions.OrbiterGroup.Most - 1));
        MoreOrbiters?.ForEach(one => one.Sanitize());
        PairsCompanionsMost = Math.Clamp(PairsCompanionsMost, 1, Entwine.Companions.MirrorPlan.MostAllowed);
        Setups ??= [];
        SceneNames ??= [];
        PreferOwn ??= [];
        PreferOwn.RemoveAll(string.IsNullOrWhiteSpace);
        Links ??= [];
        AutoPairSkip ??= [];
        AutoPairSkip.RemoveAll(string.IsNullOrWhiteSpace);
        EveryoneSkip ??= [];
        EveryoneSkip.RemoveAll(string.IsNullOrWhiteSpace);
        AutoPairSkip = [.. AutoPairSkip.Union(EveryoneSkip)];
        EveryoneSkip = [.. AutoPairSkip];
        KeptFor ??= [];
        KeptFor.RemoveAll(one => one == null || !AutoPairSkip.Contains(one.Identity));
        foreach (var one in KeptFor)
        {
            one.World ??= string.Empty;
            if (!Enum.IsDefined(one.Why))
                one.Why = Pairing.KeptWhy.Before;
        }

        Links.RemoveAll(link => link == null || string.IsNullOrWhiteSpace(link.Identity) || link.SecretBytes() == null);
        foreach (var link in Links)
        {
            link.Name ??= string.Empty;
            link.World ??= string.Empty;
            link.Mine ??= string.Empty;
            if (!Enum.IsDefined(link.Yes))
                link.Yes = Pairing.PairPlays.Ask;
            if (!Enum.IsDefined(link.Clothes))
                link.Clothes = Pairing.PairClothes.Never;
        }

        // Until 1.10.0 nobody came off these lists by being paired later: whoever is a pair now and has no reason beside them is no longer kept away.
        AutoPairSkip.RemoveAll(who => Links.Exists(link => link.Identity == who) && !KeptFor.Exists(one => one.Identity == who));
        EveryoneSkip = [.. AutoPairSkip];

        PairRules ??= [];
        PairRules.RemoveAll(static rule => rule == null || !rule.Sanitize());

        if (string.IsNullOrWhiteSpace(MailboxUrl))
            MailboxUrl = Pairing.HttpMailbox.DefaultAddress;
        Setups.RemoveAll(s => s == null);
        foreach (var setup in Setups)
            setup.Sanitize();
        Sound.VoiceProfiles.Tend(this);

        // Roles came in: each setup gets the role its parts add up to, so nothing changes, and the player's own is asked about once on Body.
        // After the setups are tidied, so parts saved without their ready-made name are known by it.
        if (rolesCame)
        {
            foreach (var setup in Setups)
                PlayRoles.Migrate(setup, IsCompanion(setup.Name));
        }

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

        var created = FreshSetup(name);
        Setups.Add(created);
        return created;
    }

    /// <summary> What a character starts with, one of the user's own companions too (see <see cref="CharacterSetup.CreateOpen"/>). Not saved. </summary>
    public CharacterSetup FreshSetup(string name)
    {
        var fresh = CharacterSetup.CreateOpen(name);
        fresh.Sanitize();
        Sound.VoiceProfiles.Pick(this, fresh, Sound.Voices.ByItself);
        return fresh;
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

    /// <summary> Notes a change: listeners hear of it now, the file gets it within a moment (see <see cref="SaveWhenDue()"/>). </summary>
    public void Save() => Save(Environment.TickCount64);

    /// <summary> The same at a time given, for the checks. </summary>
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
        try
        {
            Plugin.PluginInterface.SavePluginConfig(this);
        }
        catch
        {
            // Not on the disk (full, or the file is in use): it goes with the next save, or as the plugin unloads.
            unsavedSmall = true;
            throw;
        }
    }
}

/// <summary> Where a kind of notification shows. </summary>
public enum NoteWhere
{
    PopUp,
    Both,
    Chat,
    Off,
}

/// <summary> How one kind of notification comes. </summary>
public sealed class NoteChoice
{
    /// <summary> The game has this many chat sounds, &lt;se.1&gt; to &lt;se.16&gt;. </summary>
    internal const int Sounds = 16;

    public NoteWhere Where { get; set; } = NoteWhere.PopUp;

    /// <summary> The game's chat sound it comes with; 0 for none. </summary>
    public int Sound { get; set; } = 0;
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
