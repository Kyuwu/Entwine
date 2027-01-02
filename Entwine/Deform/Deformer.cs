using System;
using System.Collections.Generic;
using System.Diagnostics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Entwine.Bones;
using Entwine.Intimate;
using Entwine.Pairs;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using ObjectType = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType;

namespace Entwine.Deform;

/// <summary> Why a character is in the scene. </summary>
internal enum Origin
{
    /// <summary> The user added it. </summary>
    ByHand,

    /// <summary> Party mode added it. </summary>
    Party,

    /// <summary> It sent a setup. </summary>
    Pairs,

    /// <summary> The user's own character: always in while Entwine is on. </summary>
    Own,

    /// <summary> One of the user's own companions, summoned here. </summary>
    Companion,

    /// <summary> An actor of a posing tool, picked in the Animations tab. </summary>
    Actor,
}

/// <summary> One character in the scene: who it is, where it is right now, and its working state. </summary>
internal sealed class SceneMember
{
    public readonly string Name;
    public readonly ActorSlot Slot = new();
    public readonly Member Runtime;

    /// <summary> How it was drawn in the last step, as one number (see Deformer.DrawnOf). </summary>
    public int Drawn;

    /// <summary> The skeleton of its face that was looked at last, and on which body (see Deformer.SeeFaceRig). </summary>
    public nint FaceFile;
    public int FaceOf;

    /// <summary> Added by party mode, and removed by it when the character leaves the party. </summary>
    public bool FromParty;

    /// <summary> In the user's party right now, however it came into the scene. </summary>
    public bool InParty;

    /// <summary> Added because of a setup a pair sent, and removed when that setup goes. Also set for the user's own character. </summary>
    public bool FromPairs;

    /// <summary> One of the user's own companions (see Companions.CompanionService): a character made on this computer. </summary>
    public bool FromCompanion;

    /// <summary> An actor of a posing tool, in the scene for the Animations tab. It has a setup only while it plays, and before that nothing happens with it. </summary>
    public bool FromActor;
    public bool ActorPlays;
    public CharacterSetup? ActorSetup;

    /// <summary> Nobody else plays this one: it is there on this computer alone. </summary>
    public bool MadeHere => FromCompanion || FromActor;

    /// <summary> Added by the plugin rather than by the user. </summary>
    public bool Automatic => FromParty || FromPairs || MadeHere;

    /// <summary> The character is loaded and has a skeleton right now. </summary>
    public bool Present;

    /// <summary> In this GPose, the log has said which body stands for it there: its copy, or none. </summary>
    public bool GPoseSaid;

    /// <summary> A posing tool held its pose in the last step (the pose kept between frames), and how much it had held before. </summary>
    public bool PoseKept;

    /// <summary> This is a copy in group pose that stands somewhere else than its character outside it: what its limbs are on is not where pairs see it. </summary>
    public bool PosedAway;
    public long RestoredSeen;

    /// <summary> The game does not draw the character's model just now, though it is loaded: hidden, or the user's own in first person. </summary>
    public bool Hidden;

    /// <summary> Where the setup in use came from. </summary>
    public SetupSource Source;

    /// <summary> What this character's player sent, whether or not it is the setup in use. </summary>
    public ReceivedSetup? Received;

    /// <summary> What the character uses while it has no setup: nothing at all. </summary>
    public readonly CharacterSetup NoSetup;

    /// <summary> The animation of an emote that is over by itself which the character plays (0 for none), and for how long it has shown, in seconds. </summary>
    public ushort EmoteTimeline;
    public float EmoteSeconds;
    public ushort EmoteWaitedOut;

    /// <summary> The looping emote the character plays, empty for none: told to the log once as it begins, not again as it goes from its start into its loop. </summary>
    public string LoopName = string.Empty;

    /// <summary> The looping emote as the log is told of it: kept through the moments the game does not show a held pose (see <see cref="LoopHold"/>). </summary>
    public readonly LoopHold LoopHold = new();

    /// <summary> Where the character is in the game's memory this frame, 0 while it is not drawn; and whether it plays a looping animation (see Deformer.PlaysLoop). </summary>
    public nint Address;
    public bool Looping;

    /// <summary> The same, or an animation of Entwine's own is laid on it, which counts as one: that is how everything that looks at animations sees it. </summary>
    public bool Loops => Looping || Runtime.Animated;

    /// <summary> Its loop is over as its mode says (from a loop to Normal), while <see cref="Looping"/> still holds it a moment; and that loop's name, and whether its mode was a loop's last frame. </summary>
    public bool LoopEnded;
    public string EndedLoop = string.Empty;
    public bool LoopModeWas;

    /// <summary> Whether it walks or runs this frame, as where the game has it shows (see <see cref="MoveWatch"/>): an animation speed of Entwine's never slows it then. </summary>
    public readonly MoveWatch Moves = new();
    public bool Moving;

    /// <summary> The same whatever is laid on it: an animation of Entwine's own ends by this. And where the game has it. </summary>
    public bool Walks;
    public System.Numerics.Vector3 Place = new(float.NaN);

    /// <summary> And where the game draws it, which on a chair is not the same: before anything of Entwine's has it somewhere else. Kept while it is not drawn. </summary>
    public System.Numerics.Vector3 Stands = new(float.NaN);

    /// <summary> How fast the game lets its animations go in group pose, 0 while they are held still; 1 outside it. </summary>
    public float GameTime = 1f;

    /// <summary> For a companion Entwine moves: whether its steering walks it, and when that was last said (Environment.TickCount64). Places it is put on (Line up, standing in) are no walk. </summary>
    public volatile bool SteerWalks;
    public long SteerSaidAt;

    /// <summary> Its steering says whether it walks this frame. </summary>
    public void Steered(bool walks)
    {
        SteerWalks = walks;
        System.Threading.Volatile.Write(ref SteerSaidAt, Environment.TickCount64);
    }

    public SceneMember(string name)
    {
        Name = name;
        NoSetup = new CharacterSetup { Name = name, Plugs = [], Sockets = [], Hands = [] };
        Runtime = new Member(NoSetup, name);
    }
}

/// <summary> Connects the link engine to the game: keeps the list of characters in the scene. </summary>
internal sealed unsafe class Deformer
{
    public const int MaxMembers = 8;

    private readonly Plugin plugin;
    private readonly LinkEngine engine = new();
    private readonly EmoteWatch emotes = new();

    /// <summary> The game's own shut-eyes face on kissers (see <see cref="KissFaces"/>). </summary>
    private readonly ShutEyesFace eyesFace = new() { Note = FileLog.Write };

    /// <summary> And the faces the tab's animations ask for. </summary>
    private readonly AnimFace animFace = new() { Note = FileLog.Write };
    private readonly List<Member> faceScene = new();

    /// <summary> The game for the shut-eyes face: set by the plugin, null offline. </summary>
    public IFaceGame? FaceGame { get => eyesFace.Game; set => eyesFace.Game = animFace.Game = value; }

    /// <summary> How old the engine's last step may be for the kisses it worked out to count, in milliseconds. </summary>
    private const long FaceFresh = 250;

    /// <summary> Measures where the skin of the scene's characters really is, from the models they show. </summary>
    private readonly SkinReader skin = new();

    /// <summary> Saves a few seconds of the scene to a folder when asked (Settings, Help and fixes). </summary>
    public SceneRecorder SceneFile { get; } = new()
    {
        GameFile = path => Plugin.Data?.GetFile(path)?.Data, Note = FileLog.Write,
    };

    /// <summary> Longer than any emote that is over by itself plays, in seconds. </summary>
    private const float EmoteLongest = 30f;

    private readonly Dictionary<int, PoseEditor> editors = new();
    private readonly List<int> scratch = new();
    private readonly List<Member> stepping = new();
    private readonly HashSet<PoseEditor> used = new();
    private readonly HashSet<int> keptPoseNoted = new();

    private readonly List<SceneMember> scene = new();

    private readonly HashSet<string> leftOut = new(StringComparer.Ordinal);
    private readonly HashSet<string> wantedByParty = new(StringComparer.Ordinal);
    private readonly HashSet<string> partyNames = new(StringComparer.Ordinal);
    private readonly HashSet<string> wantedByPairs = new(StringComparer.Ordinal);
    private readonly List<(float Distance, IGameObject Actor, string Name)> nearby = new();
    private readonly Dictionary<string, IGameObject> byName = new(StringComparer.Ordinal);
    private bool byNameGathered;
    private long lastTicks;
    private long lastMaintain;

    private readonly Func<Member, bool> isDrawn, isLooping;

    private volatile bool localDirty = true;
    private string localCode = string.Empty;

    /// <summary> Guards the scene and everything the engine works on. </summary>
    public object Gate { get; } = new();

    /// <summary> The animation of the Animations tab, as it is laid on the bodies it plays on. </summary>
    public Anims.AnimLayer Anims { get; } = new() { Log = FileLog.Write };

    /// <summary> The effects the user's keys put on them. With the gate held. </summary>
    public Pops.PopShow Pops { get; } = new();

    /// <summary> What others play without the user: pairs near them, and their own companions. With the gate held. </summary>
    public List<Anims.AnimLayer> Others { get; } = new();

    public IReadOnlyList<SceneMember> Scene => scene;

    public IReadOnlyCollection<string> LeftOutOfParty => leftOut;

    /// <summary> Goes up each time someone is taken out or comes back, so a window can tell the list changed without reading it. </summary>
    public int LeftOutChanges { get; private set; }

    public void BringBackParty()
    {
        lock (Gate)
        {
            leftOut.Clear();
            LeftOutChanges++;
            lastMaintain = 0;
        }
    }

    /// <summary> The setups other players sent for their own characters. </summary>
    public PairSetups Pairs { get; } = new();

    /// <summary> The name of the user's own character, or empty while not logged in. </summary>
    public string LocalName { get; private set; } = string.Empty;

    /// <summary> Called on the game's main thread when the code a sync plugin should pass on has changed. </summary>
    public Action<string>? LocalCodeChanged;

    /// <summary> When a sync plugin last asked for the user's setup; zero if none ever did. </summary>
    public long LastAskedForLocal { get; private set; }

    /// <summary> When a sync plugin last picked up a setup other than the one it got before; zero if none ever did. </summary>
    public long LocalPickedUpAt { get; private set; }

    private string? lastGivenLocal;

    /// <summary> When a sync plugin last handed over or took away a setup; zero if none ever did. </summary>
    public long LastReceived { get; private set; }

    /// <summary> Why the last setup a sync plugin handed over was refused, or empty. </summary>
    public string LastReceiveProblem { get; private set; } = string.Empty;

    /// <summary> What a sync plugin gets when it asks for the user's setup: a code, or nothing while sharing is off or nobody is logged in. </summary>
    public string LocalCodeForPairs()
    {
        lock (Gate)
        {
            var now = Environment.TickCount64;
            LastAskedForLocal = now;
            var code = CurrentLocalCode();
            if (!string.Equals(code, lastGivenLocal, StringComparison.Ordinal))
            {
                if (lastGivenLocal != null || code.Length > 0)
                    LocalPickedUpAt = now;
                lastGivenLocal = code;
            }

            return code;
        }
    }

    /// <summary> For a sync plugin, whose road can't tell people apart: the least of what was picked for anybody. Pairs have their own box, which goes first. </summary>
    private string CurrentLocalCode() => Pairing.PairRules.Least(plugin.Configuration) is var (close, cum) ? EncodeLocal(close, cum) : string.Empty;

    private string EncodeLocal(Pairing.PairClose close = Pairing.PairClose.All, Pairing.PairCum cum = Pairing.PairCum.Anywhere, Clothes.Loose loose = Clothes.Loose.None)
    {
        if (LocalName.Length == 0)
            return string.Empty;

        var setup = plugin.Configuration.SavedSetup(LocalName);
        if (setup == null)
        {
            setup = CharacterSetup.CreateOpen(LocalName);
            setup.Sanitize();
        }

        var noAdult = Find(LocalName)?.Runtime.NoAdult ?? false;
        return ShareCode.EncodeFor(setup, close, cum, plugin.Configuration.AdultContent && !noAdult, plugin.Configuration.IntimateMode, Cum.CumService.Share(plugin.Configuration), noPart: noAdult, loose: loose);
    }

    /// <summary> The setups that came from the people the user paired with in Entwine itself. </summary>
    public PairSetups Links { get; } = new();

    /// <summary> The user's setup as a code for the people they paired with in Entwine itself, or nothing while nobody is logged in. With less than all of it
    /// for a pair who may only come so close, or whose cum may only go so far; and with what this one may do to the user's clothes. </summary>
    public string LocalCodeForLinks(Pairing.PairClose close = Pairing.PairClose.All, Pairing.PairCum cum = Pairing.PairCum.Anywhere, Clothes.Loose loose = Clothes.Loose.None)
    {
        lock (Gate)
            return EncodeLocal(close, cum, loose);
    }

    /// <summary> The user's setup for light pairs: only what is for everyone (<see cref="ShareCode.ForStrangers"/>). </summary>
    public string LocalCodeForStrangers()
    {
        lock (Gate)
        {
            if (LocalName.Length == 0)
                return string.Empty;

            var setup = plugin.Configuration.SavedSetup(LocalName);
            if (setup == null)
            {
                setup = CharacterSetup.CreateOpen(LocalName);
                setup.Sanitize();
            }

            return ShareCode.EncodeForStrangers(setup);
        }
    }

    /// <summary> Takes the setup one of the user's own pairs sent for the character at this index. </summary>
    public bool ReceiveFromLink(int objectIndex, string? code, out string problem, Trust trust = Trust.Pair, Pairing.PairClose close = Pairing.PairClose.All, string whose = "")
    {
        lock (Gate)
        {
            var now = Environment.TickCount64;
            var ok = Links.Set(objectIndex, code, now, out problem, trust, close, whose);
            if (Plugin.Framework.IsInFrameworkUpdateThread)
                Links.Settle(WhoIsAt, now);

            lastMaintain = 0;
            return ok;
        }
    }

    public void ForgetLink(int objectIndex)
    {
        lock (Gate)
        {
            if (Links.Clear(objectIndex))
                lastMaintain = 0;
        }
    }

    public void ForgetAllLinks()
    {
        lock (Gate)
        {
            if (Links.Count == 0)
                return;

            Links.ClearAll();
            lastMaintain = 0;
        }
    }

    /// <summary> Every setup held for somebody else's character, whichever way it came; one per character, the one in use first. </summary>
    public IEnumerable<ReceivedSetup> AllReceived()
    {
        foreach (var received in Links.All)
            yield return received;

        foreach (var received in Pairs.All)
        {
            if (Links.Find(received.ObjectIndex, received.GameObjectId, string.Empty) == null)
                yield return received;
        }
    }

    /// <summary> True while exactly this code is held for the character at the index. </summary>
    public bool HoldsLink(int objectIndex, string code)
    {
        lock (Gate)
            return Links.Holds(objectIndex, code);
    }

    /// <summary> A sync plugin hands over the setup a pair made for the character at this index. </summary>
    public bool Receive(int objectIndex, string? code)
    {
        lock (Gate)
        {
            var now = Environment.TickCount64;
            var ok = Pairs.Set(objectIndex, code, now, out var problem);
            LastReceived = now;
            LastReceiveProblem = ok ? string.Empty : problem;
            if (!ok)
                FileLog.Write($"pairs: setup for object #{objectIndex} refused: {problem}");

            if (Plugin.Framework.IsInFrameworkUpdateThread)
                Pairs.Settle(WhoIsAt, now);

            lastMaintain = 0;
            return ok;
        }
    }

    /// <summary> A sync plugin takes a pair's setup away again. </summary>
    public void Forget(int objectIndex)
    {
        lock (Gate)
        {
            if (Pairs.Clear(objectIndex))
                LastReceived = Environment.TickCount64;

            lastMaintain = 0;
        }
    }

    private static (ulong Id, string Name)? WhoIsAt(int index)
    {
        var actor = Plugin.ObjectTable[index];
        if (actor == null)
            return null;

        return (actor.GameObjectId, ActorNames.Of(actor));
    }

    /// <summary> Makes the next upkeep run happen right away, after a setting that changes who uses which setup. </summary>
    public void Refresh()
    {
        lock (Gate)
        {
            lastMaintain = 0;
            localDirty = true;
        }
    }

    /// <summary> Works out which setup each character uses. </summary>
    private void AssignSetups()
    {
        var config = plugin.Configuration;
        foreach (var member in scene)
        {
            var id = member.Slot.IsSet ? member.Slot.GameObjectId : 0;
            var received = Links.Find(member.Slot.ObjectIndex, id, member.Name)
                ?? (Pairing.PairRules.Bars(config, member.Name) ? null : Pairs.Find(member.Slot.ObjectIndex, id, member.Name));
            member.Received = received;

            // One made by hand on this computer is no way round what the user picked for them.
            var byHand = config.DebugSetups && !Pairing.PairRules.Limited(config, member.Name);
            CharacterSetup setup;
            if (LocalName.Length > 0 && string.Equals(member.Name, LocalName, StringComparison.Ordinal))
            {
                setup = config.SetupFor(member.Name);
                member.Source = SetupSource.Mine;
            }
            else if (member.FromCompanion)
            {
                member.Received = null;
                setup = config.SetupFor(member.Name);
                member.Source = SetupSource.Debug;
            }
            else if (member.FromActor)
            {
                // Kept with the actor and not in the settings: the next one of this name is another one.
                member.Received = null;
                setup = member.ActorPlays ? config.SavedSetup(member.Name) ?? (member.ActorSetup ??= config.FreshSetup(member.Name)) : member.NoSetup;
                member.Source = member.ActorPlays ? SetupSource.Debug : SetupSource.None;
            }
            else if (received != null && !(byHand && config.PrefersOwn(member.Name)))
            {
                setup = received.Setup;
                member.Source = SetupSource.Pair;
            }
            else if (byHand)
            {
                setup = config.SetupFor(member.Name);
                member.Source = SetupSource.Debug;
            }
            else
            {
                setup = member.NoSetup;
                member.Source = SetupSource.None;
            }

            if (!ReferenceEquals(member.Runtime.Setup, setup))
            {
                member.Runtime.Setup = setup;
                FileLog.Write($"scene: {member.Name} now uses {Describe(member.Source)}");
            }
        }
    }

    private static string Describe(SetupSource source) => source switch
    {
        SetupSource.Mine => "your own setup",
        SetupSource.Pair => "the setup its player sent",
        SetupSource.Debug => "a setup made by hand here",
        _ => "no setup",
    };

    /// <summary> The user's own setup as it would be sent, when it has changed since it was last announced; null otherwise. </summary>
    private string? TakeLocalChange()
    {
        if (!localDirty)
            return null;

        localDirty = false;
        var code = CurrentLocalCode();
        if (string.Equals(code, localCode, StringComparison.Ordinal))
            return null;

        localCode = code;
        return code;
    }

    /// <summary> Runs the back-and-forth test motion. </summary>
    public bool TestRunning { get; set; }

    public SceneMember? TestMover { get; set; }

    public string TestStatus => engine.TestStatus;

    /// <summary> Set when the deformer hit an error and switched itself off. </summary>
    public string? Fault { get; private set; }

    /// <summary> What an error has switched off by itself, in words, while all else goes on; null while nothing is. </summary>
    public string? PartOff { get; private set; }

    /// <summary> For the checks: lets one part of the engine fail once. </summary>
    internal void FailOnce(EnginePart part) => engine.FailsIn = part;

    /// <summary> When the engine last worked out a frame, in milliseconds of <see cref="Environment.TickCount64"/>; zero after everything was released. </summary>
    public long LastStepAt { get; private set; }

    /// <summary> True when these two may link as far as the user's choice of who goes: as the engine judged it last frame. </summary>
    public bool MayLink(SceneMember a, SceneMember b) => engine.MayLink(a.Runtime, b.Runtime);

    /// <summary> When each stroke of the plug that is in reaches its deepest point: a plap. </summary>
    private readonly Sound.SoundDirector director = new();

    /// <summary> The strokes of a floating friend in a round with somebody, beside those of the two; and which of the friends is heard: the same one for as long as it is in. </summary>
    private readonly Sound.SoundDirector friendDirector = new();
    private readonly List<Sound.SoundLayer> friendLayers = new();
    private int friendHeard;
    private System.Numerics.Vector3 friendAt;

    /// <summary> The socket the sounds had a plug in at their last step: asked once more on the step after, for a stroke that landed as the plug let go. </summary>
    private SocketState? soundSocket;
    private readonly List<Sound.SoundLayer> layersNow = new();

    /// <summary> For the offline checks: how many layered sounds were asked for since the plugin started. </summary>
    internal int LayersAsked;

    /// <summary> Where the opening in use is, for where its sounds come from; kept for the sound of coming out. </summary>
    private System.Numerics.Vector3? soundAt;
    private readonly Sound.RoundMoans moans = new();

    /// <summary> The round of the user's own was heard in the step before: as it ends, what is left of it fades. </summary>
    private bool sounding;

    /// <summary> Which pulses of a climax reached the tip since the last intimate step. </summary>
    private readonly PulseCues pulseCues = new();

    /// <summary> How many sounds were asked for, by kind, for the checks. </summary>
    internal readonly int[] SoundsAsked = new int[Enum.GetValues<Sound.SoundKind>().Length];

    /// <summary> Customize+ says that a character's body is another one now, or was changed: by its place in the object table. Taken up at the start of the next step. </summary>
    private readonly System.Collections.Concurrent.ConcurrentQueue<ushort> reshaped = new();
    private readonly HashSet<ushort> reshapedNow = new();

    internal void OnReshaped(ushort objectIndex, Guid profile) => reshaped.Enqueue(objectIndex);

    /// <summary> How a character is drawn, by what it is made of: its body, its skeleton and the models it wears. Another number once it is drawn anew or wears something else. </summary>
    private static int DrawnOf(GameObject* actor)
    {
        var draw = actor != null ? actor->DrawObject : null;
        if (draw == null || draw->GetObjectType() != ObjectType.CharacterBase)
            return 0;

        var body = (CharacterBase*)draw;
        var hash = new HashCode();
        hash.Add((nint)body);
        hash.Add((nint)body->Skeleton);
        foreach (var slot in body->ModelsSpan)
            hash.Add(slot.Value != null ? (nint)slot.Value->ModelResourceHandle : 0);
        return hash.ToHashCode();
    }

    public Deformer(Plugin plugin)
    {
        this.plugin = plugin;
        engine.Note = FileLog.Write;
        plugin.Configuration.Saved += () => localDirty = true;
        isDrawn = body => SceneOf(body) is { Present: true };
        isLooping = body => SceneOf(body) is { Loops: true };

        foreach (var name in plugin.Configuration.SceneNames ?? [])
        {
            if (!string.IsNullOrWhiteSpace(name) && scene.Count < MaxMembers && Find(name) == null)
                scene.Add(new SceneMember(name));
        }
    }

    /// <summary> True when the last step said where a thing lies in this hand (see <see cref="LinkEngine.Carries"/>). With the gate held. </summary>
    internal bool HoldsThing(HandState hand) => plugin.Configuration.Works && Fault == null && engine.Carries(hand);

    public SceneMember? Find(string name)
    {
        foreach (var member in scene)
        {
            if (string.Equals(member.Name, name, StringComparison.Ordinal))
                return member;
        }

        return null;
    }

    /// <summary> Adds a character, or returns the entry it already has. </summary>
    public SceneMember? Add(IGameObject actor, Origin origin = Origin.ByHand)
    {
        var name = actor.Name.TextValue;
        if (string.IsNullOrWhiteSpace(name))
            return null;

        lock (Gate)
        {
            var member = Find(name);
            if (member == null)
            {
                if (scene.Count >= MaxMembers)
                    return null;

                member = new SceneMember(name) { FromParty = origin == Origin.Party, FromPairs = origin is Origin.Pairs or Origin.Own, FromCompanion = origin == Origin.Companion, FromActor = origin == Origin.Actor };
                scene.Add(member);
                var why = origin switch { Origin.Party => ", from the party", Origin.Pairs => ", through a pair's setup", Origin.Companion => ", your companion", Origin.Actor => ", an actor of a posing tool", Origin.Own => ", your own character", _ => string.Empty };
                FileLog.Write($"scene: added {name} (object #{actor.ObjectIndex}{why})");
            }
            else if (origin == Origin.ByHand)
            {
                member.FromParty = false;
                member.FromPairs = false;
                member.FromActor = false;
            }
            else if (origin == Origin.Companion)
            {
                member.FromCompanion = true;
            }

            if (origin == Origin.ByHand && leftOut.Remove(name))
                LeftOutChanges++;

            member.Slot.Set(actor);
            member.Present = true;
            AssignSetups();
            RememberScene();
            return member;
        }
    }

    public void Remove(SceneMember member, bool byUser = false)
    {
        lock (Gate)
        {
            if (!scene.Remove(member))
                return;

            if (byUser && member.Automatic && !member.MadeHere && leftOut.Add(member.Name))
                LeftOutChanges++;

            if (ReferenceEquals(TestMover, member))
            {
                TestMover = null;
                TestRunning = false;
            }

            FileLog.Write($"scene: removed {member.Name}");
            RememberScene();
        }
    }

    /// <summary> Puts one of the user's summoned companions in the scene, with the setup saved under its name. </summary>
    public SceneMember? AddCompanion(IGameObject actor) => Add(actor, Origin.Companion);

    /// <summary> Takes a companion out of the scene again, when it is dismissed or gone. </summary>
    public void RemoveCompanion(string name)
    {
        lock (Gate)
        {
            if (Find(name) is { FromCompanion: true } member)
                Remove(member);
        }
    }

    /// <summary> Takes an actor of a posing tool out of the scene again. </summary>
    public void RemoveActor(string name)
    {
        lock (Gate)
        {
            if (Find(name) is { FromActor: true } member)
                Remove(member);
        }
    }

    /// <summary> Whether this actor is in an animation now: with that it has a setup, from the same frame on. </summary>
    public void ActorPlays(SceneMember member, bool plays)
    {
        if (member.ActorPlays == plays)
            return;

        member.ActorPlays = plays;
        AssignSetups();
    }

    /// <summary> The emote a character plays right now, read from its animations: for a companion that does what the user's own character does. </summary>
    public EmoteSeen EmoteOf(GameObject* actor) => emotes.Playing(actor);

    private void RememberScene()
    {
        var names = new List<string>();
        foreach (var member in scene)
        {
            if (!member.Automatic)
                names.Add(member.Name);
        }

        var saved = plugin.Configuration.SceneNames;
        if (saved != null && saved.Count == names.Count && saved.TrueForAll(names.Contains))
            return;

        plugin.Configuration.SceneNames = names;
        plugin.Configuration.Save();
    }

    /// <summary> For the offline preview, whose characters are no game objects: gives the skeleton (a Skeleton*) of a scene character, or zero. </summary>
    internal Func<SceneMember, nint>? SkeletonSource = null;

    /// <summary> Reads a scene character's whole skeleton for display. </summary>
    public bool ReadSkeleton(SceneMember member, SkeletonView view)
    {
        lock (Gate)
        {
            if (SkeletonSource != null)
                return view.Refresh((FFXIVClientStructs.FFXIV.Client.Graphics.Render.Skeleton*)SkeletonSource(member));

            return view.Refresh(member.Slot.Resolve(Plugin.ClientState.IsGPosing, out _));
        }
    }

    /// <summary> For the offline preview: the skeleton (a Skeleton*, or zero) of the user's own character while it is not in the scene, and whether it takes no part in anything for adults. </summary>
    internal Func<(nint Skeleton, bool Small)>? OwnSource = null;

    /// <summary> Reads the user's own character's skeleton while it is not in the scene, for Body; false with nobody logged in or no body drawn yet. <paramref name="small"/>: its body takes no part in anything for adults. </summary>
    public bool ReadOwnSkeleton(SkeletonView view, out bool small)
    {
        small = false;
        lock (Gate)
        {
            if (OwnSource != null)
            {
                var (skeleton, drawnSmall) = OwnSource();
                small = skeleton != 0 && drawnSmall;
                return skeleton != 0 && view.Refresh((FFXIVClientStructs.FFXIV.Client.Graphics.Render.Skeleton*)skeleton);
            }

            if (Plugin.ObjectTable.LocalPlayer is not { } local || local.Address == 0)
                return false;

            var actor = (GameObject*)local.Address;
            small = DrawnSmall(actor);
            return view.Refresh(actor);
        }
    }

    /// <summary> Whose body the user's own character is drawn with right now, also while it is in no scene; 0 where that is not known. </summary>
    internal int OwnRace()
    {
        lock (Gate)
            return OwnSource == null && Plugin.ObjectTable?.LocalPlayer is { } local && local.Address != 0 ? RaceOf((GameObject*)local.Address) : 0;
    }

    /// <summary> Every bone name on a scene character, for the pickers. </summary>
    public List<string> BoneNamesOf(SceneMember member)
    {
        lock (Gate)
        {
            var actor = member.Slot.Resolve(Plugin.ClientState.IsGPosing, out _);
            return BoneSlot.ListBoneNames(actor);
        }
    }

    /// <summary> Reads which animations belong to which emotes, once. </summary>
    internal void BuildEmotes() => emotes.Build();

    /// <summary> Every frame on the game's main thread, in its update: plays the game's shut-eyes face on kissers and the faces that animations ask for, and takes both off again. </summary>
    public void KissFaces()
    {
        lock (Gate)
        {
            var now = Environment.TickCount64;
            // Only by kisses the engine worked out a moment ago: switched off, stopped by an error or let go, every face goes.
            var fresh = Fault == null && plugin.Configuration.Works && LastStepAt != 0 && now - LastStepAt < FaceFresh;
            (eyesFace.Shut, eyesFace.Plain) = emotes.Faces;
            faceScene.Clear();
            foreach (var member in scene)
                faceScene.Add(member.Runtime);
            var inGPose = Plugin.ClientState.IsGPosing;
            Looks(inGPose || !fresh);
            eyesFace.Tick(faceScene, fresh, inGPose, now);
            (animFace.Shut, animFace.Plain) = (eyesFace.Shut, eyesFace.Plain);
            if (animFace.Rows == null && faceScene.Exists(AnimFace.Asks))
                animFace.Rows = GameFaces();
            animFace.Tick(faceScene, fresh, inGPose, now);
        }
    }

    /// <summary> The game's own faces by name, out of its list of animations ("facial/pose/smile"). </summary>
    private static Dictionary<string, ushort> GameFaces()
    {
        const string kind = "facial/pose/";
        var rows = new Dictionary<string, ushort>(StringComparer.Ordinal);
        try
        {
            foreach (var row in Plugin.Data.GetExcelSheet<Lumina.Excel.Sheets.ActionTimeline>())
            {
                if (row.RowId is > 0 and <= ushort.MaxValue && row.Key.ToString() is var key && key.StartsWith(kind, StringComparison.Ordinal))
                    rows.TryAdd(key[kind.Length..], (ushort)row.RowId);
            }

            FileLog.Write($"animations: {rows.Count} faces of the game's own to play");
        }
        catch (Exception e)
        {
            FileLog.Write($"animations: the game's faces cannot be read ({e.GetType().Name}), so they play without");
        }

        return rows;
    }

    /// <summary> Whom everybody in an animation of the tab targets, as the game has it: the user, and a pair by what the game says of them. </summary>
    private unsafe void Looks(bool none)
    {
        foreach (var member in scene)
        {
            var who = member.Runtime;
            (who.LookAt, who.LookWho) = (null, null);
            if (none || !who.Animated || !who.IsLocal && who.Kin != Kin.Pair)
                continue;

            var actor = (GameObject*)BodyOf(who, false);
            var target = who.IsLocal ? (GameObject*)(Plugin.Targets.Target?.Address ?? 0)
                : actor != null && actor->IsCharacter() ? GameObjectManager.Instance()->Objects.GetObjectByGameObjectId(((FFXIVClientStructs.FFXIV.Client.Game.Character.Character*)actor)->GetTargetId()) : null;
            if (target == null || actor == null || target == actor)
                continue;

            var eyes = target->Height is > 0.3f and < 4f ? target->Height * 0.93f : 1.5f;
            who.LookAt = (System.Numerics.Vector3)target->Position + new System.Numerics.Vector3(0f, eyes, 0f);
            foreach (var other in scene)
            {
                if (!ReferenceEquals(other, member) && BodyOf(other.Runtime, false) == (nint)target)
                    who.LookWho = other.Runtime;
            }
        }
    }

    /// <summary> Every shut-eyes face it played goes back to plain; on unload from the game's update, never from the render hook. </summary>
    public void DropFaces()
    {
        lock (Gate)
        {
            if (eyesFace.Game != null && !Plugin.Framework.IsFrameworkUnloading)
            {
                eyesFace.DropAll();
                animFace.DropAll();
            }
        }
    }

    /// <summary> The body that stands for a scene character now, 0 for none: on the game's main thread, with the scene's gate held. </summary>
    internal nint BodyOf(Member who, bool inGPose)
    {
        foreach (var member in scene)
        {
            if (ReferenceEquals(member.Runtime, who))
                return (nint)member.Slot.Resolve(inGPose, out _);
        }

        return 0;
    }

    /// <summary> True when a posing tool held this character's pose in the last step: a face played now would not show. </summary>
    internal bool PoseKeptOf(Member who)
    {
        foreach (var member in scene)
        {
            if (ReferenceEquals(member.Runtime, who))
                return member.PoseKept;
        }

        return false;
    }

    /// <summary> Housekeeping about once a second, on the game's main thread: finds scene characters that were away. </summary>
    public void Maintain()
    {
        var now = Environment.TickCount64;
        if (now - lastMaintain < 1000)
            return;

        var inGPose = Plugin.ClientState.IsGPosing;
        string? announce = null;

        emotes.Build();

        lock (Gate)
        {
            lastMaintain = now;

            // No frame comes any more that would let them be heard again.
            if (plugin.RenderHook is { Failure: not null })
                mute.ReleaseAll();

            var localName = Plugin.ObjectTable.LocalPlayer?.Name.TextValue ?? string.Empty;
            if (!string.Equals(localName, LocalName, StringComparison.Ordinal))
            {
                LocalName = localName;
                localDirty = true;
            }

            Pairs.Settle(WhoIsAt, now);
            Links.Settle(WhoIsAt, now);

            byNameGathered = false;
            skin.Begin();
            foreach (var member in scene)
            {
                var actor = member.Slot.Resolve(inGPose, out _);

                if (actor == null && !member.FromCompanion)
                {
                    var found = FindByName(member.Name);
                    if (found != null)
                    {
                        member.Slot.Set(found);
                        actor = member.Slot.Resolve(inGPose, out _);
                        FileLog.Write($"scene: found {member.Name} again (object #{found.ObjectIndex})");
                    }
                }

                member.Present = actor != null && HasCharacterModel(actor);
                if (member.Present)
                    LookAtSkin(member, actor);
            }

            byName.Clear();

            SyncAutomatic();
            AssignSetups();
            announce = TakeLocalChange();
        }

        try
        {
            skin.Launch();
        }
        catch (Exception e)
        {
            FileLog.Write($"skin: could not start measuring ({e.GetType().Name}: {e.Message}); places stay where the guess has them");
        }

        if (announce != null)
            LocalCodeChanged?.Invoke(announce);
    }

    /// <summary> Has the skin reader look at one character that is drawn. </summary>
    private void LookAtSkin(SceneMember member, GameObject* actor)
    {
        try
        {
            skin.Look(member.Runtime, member.Name, actor);
            plugin.Portraits?.See(member.Name, actor, skin.Shown(member.Runtime));
        }
        catch (Exception e)
        {
            if (!skinFaultNoted)
                FileLog.Write($"skin: could not look at {member.Name} ({e.GetType().Name}: {e.Message}); its places stay where the guess has them");
            skinFaultNoted = true;
        }
    }

    private bool skinFaultNoted;

    /// <summary> Adds and removes the characters that are in the scene because of the party or of a pair's setup. </summary>
    private void SyncAutomatic()
    {
        var config = plugin.Configuration;
        wantedByParty.Clear();
        wantedByPairs.Clear();

        partyNames.Clear();
        var everyone = Plugin.Party;
        for (var i = 0; i < everyone.Length; i++)
        {
            if (everyone[i]?.Name.TextValue is { Length: > 0 } partyName)
                partyNames.Add(partyName);
        }

        foreach (var sceneMember in scene)
            sceneMember.InParty = partyNames.Contains(sceneMember.Name);

        // The user's own character comes first, so there is always room for it, with or without anyone close.
        if (LocalName.Length > 0 && config.Works)
        {
            wantedByPairs.Add(LocalName);
            Join(Plugin.ObjectTable.LocalPlayer, LocalName, Origin.Own);
        }

        if (config.PartyMode)
        {
            var party = Plugin.Party;
            for (var i = 0; i < party.Length; i++)
            {
                var partyMember = party[i];
                if (partyMember == null)
                    continue;

                var name = partyMember.Name.TextValue;
                if (string.IsNullOrWhiteSpace(name))
                    continue;

                wantedByParty.Add(name);

                Join(partyMember.GameObject, name, Origin.Party);
            }
        }

        {
            var local = Plugin.ObjectTable.LocalPlayer;
            nearby.Clear();
            foreach (var table in (ReadOnlySpan<PairSetups>)[Links, Pairs])
            {
                foreach (var received in table.All)
                {
                    if (!received.Settled || string.IsNullOrWhiteSpace(received.Name) || (ReferenceEquals(table, Pairs) && Pairing.PairRules.Bars(plugin.Configuration, received.Name))
                        || !wantedByPairs.Add(received.Name))
                        continue;

                    // Real pairs first, however far off: there are only so many places.
                    var actor = Plugin.ObjectTable[received.ObjectIndex];
                    if (actor != null)
                        nearby.Add((local != null ? System.Numerics.Vector3.DistanceSquared(actor.Position, local.Position) + (received.Trust == Trust.Pair ? 0f : 1e6f) : 0f, actor, received.Name));
                }
            }

            nearby.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
            foreach (var (distance, actor, name) in nearby)
            {
                if (distance < 1e6f && scene.Count >= MaxMembers && Find(name) == null && !leftOut.Contains(name) && scene.FindLast(static member => member is { FromPairs: true, FromParty: false, FromCompanion: false, Received.Trust: not Trust.Pair }) is { } light)
                {
                    FileLog.Write($"scene: {light.Name}, a light pair, makes room for {name}");
                    Remove(light);
                }

                Join(actor, name, Origin.Pairs);
            }
        }

        if (leftOut.RemoveWhere(name => !wantedByParty.Contains(name) && !wantedByPairs.Contains(name)) > 0)
            LeftOutChanges++;

        for (var i = scene.Count - 1; i >= 0; i--)
        {
            var member = scene[i];
            if (!member.Automatic)
                continue;

            member.FromParty = wantedByParty.Contains(member.Name);
            member.FromPairs = wantedByPairs.Contains(member.Name);
            if (!member.Automatic)
                Remove(member);
        }
    }

    private void Join(IGameObject? actor, string name, Origin origin)
    {
        if (actor == null || leftOut.Contains(name) || Find(name) != null || scene.Count >= MaxMembers)
            return;

        if (HasCharacterModel((GameObject*)actor.Address))
            Add(actor, origin);
    }

    /// <summary> A character with a model under this name, or null. </summary>
    private IGameObject? FindByName(string name)
    {
        if (!byNameGathered)
        {
            byNameGathered = true;
            byName.Clear();
            foreach (var actor in Plugin.ObjectTable)
            {
                if (!HasCharacterModel((GameObject*)actor.Address) || Cum.CumStandIns.IsStandIn(actor.ObjectIndex))
                    continue;

                var actorName = ActorNames.Of(actor);
                if (!byName.TryGetValue(actorName, out var had) || (had.ObjectIndex >= ActorSlot.GPoseFirst && actor.ObjectIndex < ActorSlot.GPoseFirst))
                    byName[actorName] = actor;
            }
        }

        return byName.TryGetValue(name, out var found) ? found : null;
    }

    /// <summary> Once a GPose, for a character from outside it: which object stands for it there, or that none does, so its body is the one the game no longer shows. </summary>
    private static void SayGPoseCopy(SceneMember member, GameObject* actor, bool inGPose)
    {
        if (!inGPose || member.Slot.ObjectIndex >= ActorSlot.GPoseFirst)
        {
            member.GPoseSaid = false;
            return;
        }

        if (member.GPoseSaid || actor == null)
            return;

        member.GPoseSaid = true;
        FileLog.Write(member.Slot.ResolvedIndex != member.Slot.ObjectIndex
            ? $"scene: in GPose {member.Name} is its copy there (object #{member.Slot.ResolvedIndex})"
            : $"scene: in GPose no copy of {member.Name} was found: Entwine works on its body outside GPose (object #{member.Slot.ObjectIndex}), which the game does not show there");
    }

    private static bool HasCharacterModel(GameObject* actor)
    {
        if (actor == null)
            return false;

        var draw = actor->DrawObject;
        return draw != null && draw->GetObjectType() == ObjectType.CharacterBase;
    }

    /// <summary> True when the game does not draw this character's model just now: hidden, or for the user's own, the camera in first person. </summary>
    private static bool NotDrawn(GameObject* actor, bool local)
    {
        if (actor == null || actor->DrawObject == null || (actor->RenderFlags & VisibilityFlags.Model) != 0)
            return true;
        if (!local)
            return false;

        var cameras = FFXIVClientStructs.FFXIV.Client.Game.Control.CameraManager.Instance();
        if (cameras == null || cameras->ActiveCameraIndex != 0 || cameras->Camera == null)
            return false;

        return cameras->Camera->ControlMode is FFXIVClientStructs.FFXIV.Client.Game.CameraControlMode.FirstPerson
            or FFXIVClientStructs.FFXIV.Client.Game.CameraControlMode.LockonFirstPerson
            or FFXIVClientStructs.FFXIV.Client.Game.CameraControlMode.FirstPersonUnk;
    }

    private readonly FreezeWatch watch = new(FileLog.Write);

    /// <summary> Called just before and just after posing tools put their changes on the bones: what they change on a body is to stay on it when an animation of ours is laid there. Every frame, so it is known in the first one of an animation too. Never waits. </summary>
    public void SeeEdits(bool after)
    {
        if (Fault != null || !System.Threading.Monitor.TryEnter(Gate))
            return;

        try
        {
            var manager = GameObjectManager.Instance();
            foreach (var editor in editors.Values)
                editor.SeeEdits(PoseEditor.FindSkeleton(Lookup(manager, editor)), after);
        }
        finally
        {
            System.Threading.Monitor.Exit(Gate);
        }
    }

    private readonly List<(PoseEditor Editor, nint Body)> lent = new();
    private bool physicsOff;

    /// <summary> An animation of ours is on somebody, or about to be: the game's physics step is to be watched then. </summary>
    public bool Animates => Anims.Shows || Others.Exists(static other => other.Shows);

    /// <summary> Called just before and just after (<paramref name="after"/>) the game moves hair, breasts and clothes. While an animation of ours is laid on a body, that step is lent its pose,
    /// or it would go by what the game plays under it. <paramref name="tools"/>: posing tools change bones in the same step. </summary>
    public void AroundPhysics(bool after, bool tools)
    {
        if (!after)
            Lend();
        var seen = false;
        try
        {
            if (tools)
                SeeEdits(after);
            seen = true;
        }
        finally
        {
            if (after || !seen)
                TakeBack();
        }
    }

    /// <summary> How long the step waits for whoever else has the bodies, in milliseconds: without it hair would stand still for a frame. </summary>
    private const int LendWaits = 2;

    private void Lend()
    {
        lent.Clear();
        if (Fault != null || physicsOff || !System.Threading.Monitor.TryEnter(Gate, LendWaits))
            return;

        try
        {
            var manager = GameObjectManager.Instance();
            foreach (var editor in editors.Values)
            {
                // With nothing laid it only forgets what physics did before.
                var body = editor.Laid ? PoseEditor.FindSkeleton(Lookup(manager, editor)) : null;
                if (editor.Lend(body))
                    lent.Add((editor, (nint)body));
            }
        }
        catch (Exception e)
        {
            PhysicsFailed(e);
        }
        finally
        {
            System.Threading.Monitor.Exit(Gate);
        }
    }

    /// <summary> Whatever was lent is taken back, and waits for nobody: the body would be left in our pose. </summary>
    private void TakeBack()
    {
        foreach (var (editor, body) in lent)
        {
            try
            {
                editor.TakeBack((FFXIVClientStructs.FFXIV.Client.Graphics.Render.Skeleton*)body);
                if (editor.LentFor == LendTold)
                    FileLog.Write($"physics: object #{editor.ObjectIndex} goes by the animation; {editor.Swings.Bones} bones move by it now, the furthest {editor.Swings.Most * 100f:F1} cm");
            }
            catch (Exception e)
            {
                PhysicsFailed(e);
            }
        }

        lent.Clear();
    }

    /// <summary> After this many frames of an animation the log says what physics does on it. </summary>
    private const int LendTold = 120;

    private void PhysicsFailed(Exception e)
    {
        if (physicsOff)
            return;

        physicsOff = true;
        Plugin.Log.Error(e, "Hair and clothes stay stiff on Entwine's animations after an error.");
        FileLog.Write($"ERROR, off until Entwine is loaded again: physics on animations: {e}");
    }

    /// <summary> Called from the render hook. </summary>
    public void Run()
    {
        Shown = null;
        if (Fault != null)
            return;

        var began = Stopwatch.GetTimestamp();
        try
        {
            lock (Gate)
                RunLocked();
            watch.Frame(began, Stopwatch.GetTimestamp());
        }
        catch (Exception e)
        {
            // An error in a part that nothing else needs switches off that one, and the rest goes on from a clean slate.
            var part = engine.SwitchOff() switch
            {
                EnginePart.Kisses => "Kissing",
                EnginePart.Reaching => "Leaning in for things",
                EnginePart.Things => "Hands and feet on things",
                EnginePart.Thrusts => "The jiggle on thrusts and going along with them",
                _ => null,
            };
            if (part != null)
            {
                PartOff = PartOff == null ? part : $"{PartOff}, {part.ToLowerInvariant()}";
                Plugin.Log.Error(e, $"{part} is off in Entwine after an error.");
                FileLog.Write($"ERROR, off until Entwine is loaded again: {part.ToLowerInvariant()}: {e}");
            }
            else
            {
                Fault = $"{e.GetType().Name}: {e.Message}";
                Plugin.Log.Error(e, "Entwine stopped changing bones after an error.");
                FileLog.Write($"ERROR, bone changes stopped: {e}");
            }

            try
            {
                ReleaseAll();
            }
            catch (Exception inner)
            {
                Plugin.Log.Error(inner, "Could not put the bones back after the error.");
            }
        }
    }

    /// <summary> Puts back every bone that still holds what this plugin wrote, and forgets all working state. </summary>
    public void ReleaseAll()
    {
        lock (Gate)
        {
            // First of all: the game has the bones anew every frame, but whoever is silent stays so until told otherwise.
            mute.ReleaseAll();
            var manager = GameObjectManager.Instance();
            foreach (var editor in editors.Values)
            {
                editor.Begin(Lookup(manager, editor));
                editor.End();
            }

            Anims.Drop();
            foreach (var other in Others)
                other.Drop();
            editors.Clear();
            engine.Reset();
            foreach (var member in scene)
            {
                member.Runtime.Editor = null;
                member.Runtime.Plugs.Clear();
                member.Runtime.Sockets.Clear();
                member.Runtime.Hands.Clear();
                foreach (var foot in member.Runtime.Feet)
                    (foot.Act, foot.Asked, foot.Weight, foot.WeightVelocity) = (null, null, 0f, 0f);

                member.Runtime.Spots.Clear();
                member.Runtime.HugWanted = member.Runtime.HugPartner = null;
                member.Runtime.HugWeight = member.Runtime.HugVelocity = 0f;
                member.Runtime.HugIn = member.Runtime.HugInVelocity = member.Runtime.HugOver = member.Runtime.HugOverVelocity = 0f;
                member.Runtime.HugDoubt = member.Runtime.HugAway = 0f;
                member.Runtime.HugHold = 1f;
                member.Runtime.HugHoldVelocity = 0f;
                member.Runtime.HugWhy = null;
                member.Runtime.HugLetGo = false;
                member.Runtime.Emoting = member.Runtime.InEmote = false;
                member.Runtime.Gaze.Reset();

                member.Runtime.Give.Clear();
                member.Runtime.ActTimes.Clear();
                member.Runtime.GrabbedLevel = member.Runtime.PetPulse = member.Runtime.PetPeak = member.Runtime.Sensitive = 0f;
                member.Runtime.GiveMoved = false;
                member.Runtime.Lean = member.Runtime.LeanVelocity = member.Runtime.LeanWanted = member.Runtime.Rock = member.Runtime.RockWanted = member.Runtime.LeanNeck = System.Numerics.Vector3.Zero;
                member.Runtime.ResetKiss();
                member.Runtime.ResetStance();
                member.Runtime.ResetAlong();
                member.Runtime.LeanLow = member.Runtime.LeanLowWanted = 0f;
                member.EmoteTimeline = member.EmoteWaitedOut = 0;
                member.LoopName = string.Empty;
                member.LoopHold.Reset();
                member.EmoteSeconds = 0f;

                member.Runtime.Climax = default;
                member.Address = 0;
                member.Looping = member.LoopEnded = member.LoopModeWas = false;
                member.EndedLoop = string.Empty;
                member.Moves.Reset();
                member.Moving = member.Walks = member.Runtime.Animated = member.Runtime.Laid = member.Runtime.Everyday = member.Runtime.Waits = member.Runtime.Still = false;
                member.Runtime.Strides = 0f;
                member.Runtime.NotDrawn();
            }

            plugin.Intimate?.Released();
            plugin.Tools?.Released();
            marks.Clear();

            foreach (var told in toldHolds)
                Released?.Invoke(told.Serial, told.Right);
            toldHolds.Clear();
            LastStepAt = 0;
        }
    }

    private void RunLocked()
    {
        var config = plugin.Configuration;

        var now = Stopwatch.GetTimestamp();
        var dt = lastTicks == 0 ? 0f : (float)Math.Clamp((now - lastTicks) / (double)Stopwatch.Frequency, 0.0, 0.1);
        lastTicks = now;

        var manager = GameObjectManager.Instance();
        scratch.Clear();
        foreach (var (index, editor) in editors)
        {
            if (!editor.Begin(Lookup(manager, editor)))
                scratch.Add(index);
            else if (editor.RestoredTotal > 0 && keptPoseNoted.Add(index))
                FileLog.Write($"object #{index}: the pose is kept between frames (a posing tool holds it); writes are undone each frame before they are redone");
        }

        foreach (var index in scratch)
        {
            editors.Remove(index);
            keptPoseNoted.Remove(index);
        }

        var enabled = config.Works;
        used.Clear();
        if (!enabled && !engine.HasWeight && plugin.Tools is not { LineUpShowing: true } && !Anims.Shows && !Others.Exists(static other => other.Shows || other.Asks))
        {
            mute.ReleaseAll();
            StepIntimate(config, false, false, dt);
            plugin.Tools?.Frame(scene, null, string.Empty, false, dt);
            SceneFile.Stopped();
            ChooseWholeSkins(config);
            plugin.Cum?.Step(dt, scene);
            plugin.StandIns?.Render();
            Finish();
            return;
        }

        var inGPose = Plugin.ClientState.IsGPosing;
        stepping.Clear();

        // Only what is under an animation of the tab: every other animation and emote keeps its sounds. Not in a cutscene: a copy the game makes of a character takes over the answer it has then, and would stay silent.
        var silent = enabled && !config.AnimSounds && !Entwine.Anims.AnimService.InCutscene();
        mute.Begin();
        reshapedNow.Clear();
        while (reshaped.TryDequeue(out var index))
            reshapedNow.Add(index);
        foreach (var member in scene)
        {
            var actor = member.Slot.Resolve(inGPose, out _);
            var editor = EditorFor(actor);
            SayGPoseCopy(member, actor, inGPose);
            member.PoseKept = editor != null && editor.RestoredTotal > member.RestoredSeen;
            member.RestoredSeen = editor?.RestoredTotal ?? 0;

            if (editor != null && !used.Add(editor))
                editor = null;

            WatchEmote(member, editor != null ? actor : null, dt);
            member.Address = editor != null ? (nint)actor : 0;

            member.GameTime = inGPose && member.Address != 0 && actor->ObjectKind is ObjectKind.Pc or ObjectKind.BattleNpc ? ((FFXIVClientStructs.FFXIV.Client.Game.Character.Character*)actor)->Timeline.OverallSpeed : 1f;
            if (editor != null)
            {
                member.Runtime.Race = RaceOf(actor);
                SeeFaceRig(member, actor);
                var drawn = DrawnOf(actor);
                if (drawn != member.Drawn || reshapedNow.Contains(actor->ObjectIndex))
                    member.Runtime.Looks++;
                member.Drawn = drawn;
                var small = DrawnSmall(actor);
                if (small != member.Runtime.NoAdult)
                {
                    member.Runtime.NoAdult = small;
                    FileLog.Write(small ? $"scene: {member.Name} takes no part in adult content (the body as it is drawn)" : $"scene: {member.Name} takes part in adult content again");
                    if (LocalName.Length > 0 && member.Name == LocalName)
                    {
                        localDirty = true;
                        lastMaintain = 0;
                    }
                }
            }

            member.Runtime.Editor = editor;
            member.PosedAway = inGPose && editor != null && PosedAway(member, editor);
            member.Runtime.Lift = editor != null && actor != null && float.IsFinite(actor->DrawOffset.Y) ? Math.Clamp(actor->DrawOffset.Y, 0f, LinkEngine.LiftMost) : 0f;
            member.Runtime.Label = member.Name;
            member.Runtime.IsLocal = LocalName.Length > 0 && member.Name == LocalName;
            member.Runtime.Companion = member.MadeHere && !member.Runtime.IsLocal;
            var posed = inGPose && member.Slot.ObjectIndex >= ActorSlot.GPoseFirst;
            member.Runtime.Kin = member.FromCompanion || posed || member.Received != null || member.Source == SetupSource.Pair ? Kin.Pair : member.InParty ? Kin.Party : Kin.Other;
            (member.Runtime.Light, member.Runtime.InParty) = (member.Received is { Trust: not Trust.Pair }, member.InParty);
            (member.Runtime.Stranger, member.Runtime.Apart) = member.Received is { } sent
                ? (sent.Trust == Trust.Stranger || sent.Close <= Pairing.PairClose.Friends, sent.Close == Pairing.PairClose.HandsOff) : (false, false);
            member.Present = editor != null;
            member.Hidden = editor != null && NotDrawn(actor, member.Runtime.IsLocal);
            // Not by Emoting, which says when hands let go and gives up on an emote that lasts; nor by one of the Animations tab, which changes no sizes.
            member.Runtime.InAnimation = member.Looping || member.EmoteTimeline != 0 || member.PoseKept;
            // By the body itself: whoever was in the scene before group pose keeps the place it had there, and only its copy lies among those of group pose.
            member.Runtime.Posed = inGPose && actor != null && actor->ObjectIndex >= ActorSlot.GPoseFirst;
            mute.Step(editor != null ? actor : null, silent && member.Runtime.Animated, dt);
            stepping.Add(member.Runtime);
        }

        mute.End();

        engine.LinkWith = config.LinkWith;
        engine.AllowAdult = config.AdultContent;
        engine.AllowActs = true;
        engine.AllowSelfActs = MaySelf;
        engine.SelfPaced = plugin.Intimate is { State.Solo: true };
        engine.KeepToRealSkin = !config.LegacyTouch;
        engine.Feel = config.TouchFeel;
        engine.KeepsGoing = config.KeepsGoing;
        engine.KeepOwnSize = config.KeepOwnSize;
        engine.MouthFaces = config.AdultContent && config.IntimateMode;
        engine.WantRims = config.AdultContent && config.ShowGuides && config.GuideOpening;
        engine.Zone = Plugin.ClientState.TerritoryType;

        LayAnimation(stepping, dt);
        StepIntimate(config, enabled, true, dt);

        if (plugin.Tools is { } tools)
            tools.Frame(scene, LocalName.Length > 0 ? Find(LocalName) : null, IntimatePartnerName(), enabled, dt);

        var test = new TestMotion
        {
            Active = TestRunning && TestMover != null,
            Mover = TestMover?.Runtime,
            Bone = config.TestBone,
            Amplitude = config.TestAmplitude,
            Period = config.TestPeriod,
        };

        SceneFile.Before(stepping, dt);
        engine.Step(stepping, enabled, config.BlendTime, test, dt, config.HandsEnabled);
        SceneFile.After(skin.Shown, () => new System.Text.Json.Nodes.JsonObject
        {
            ["enabled"] = enabled, ["blendTime"] = config.BlendTime, ["hands"] = config.HandsEnabled, ["linkWith"] = engine.LinkWith.ToString(),
            ["adult"] = engine.AllowAdult, ["acts"] = engine.AllowActs, ["selfActs"] = engine.AllowSelfActs, ["mouthFaces"] = engine.MouthFaces,
        });

        plugin.Tools?.Bake();
        PlaceEffects();
        LastStepAt = Environment.TickCount64;

        for (var i = marks.Count - 1; i >= 0; i--)
        {
            if (LastStepAt - marks[i].At > 500)
                marks.RemoveAt(i);
        }

        foreach (var landed in engine.Landed)
        {
            marks.Add(new Mark(landed.World, landed.Normal, landed.Strength, landed.Actor.Played, LastStepAt));
            if (landed.Kind == ActKind.Tap && Petted.Count < 32)
                Petted.Enqueue(landed.Target.Label);
            if (landed.Kind == ActKind.Slap)
                SlapSound(landed);
        }

        TellActs();
        ChooseWholeSkins(config);

        // Cum, once the bodies are where they end up this frame: its shots and what it holds, then the stand-ins that draw it.
        plugin.Cum?.Step(dt, scene);
        plugin.StandIns?.Render();

        Shoot();
        Finish();
    }

    /// <summary> For a good shot of the two (Interop.ShotCamera): where they are this frame; null while that is off, or the user's own body is not there. </summary>
    public ShotSight? Shown { get; private set; }

    /// <summary> Where the game has whoever is in that shot, also while it does not draw them; zero for nobody. </summary>
    public (nint One, nint Two) ShotOf { get; private set; }

    private readonly ShotBody shotOne = new(), shotTwo = new();

    /// <summary> Further apart than this, in metres, the two are not in one shot: somebody who dances along on the other side of the room. Once they are in it a sway more does not take them out. </summary>
    private const float ShotTogether = 5f, ShotApart = 6f;
    private SceneMember? shotBoth;

    /// <summary> Who else was in the shot last, and whether it showed all of them: kept for the moment between an animation that is over and the shot that goes off with it, or the next one. </summary>
    private SceneMember? shotWith;
    private bool shotWhole;

    /// <summary> A shot from outside looks at where the one is in the other, as the engine has it, or else where their bodies are nearest; an animation for everybody it shows whole. </summary>
    internal void Shoot()
    {
        if (plugin.Shots is { On: true })
            Shown = ShotNow();
        else
            (Shown, shotWith, shotWhole, shotBoth, ShotOf) = (null, null, false, null, default);
    }

    /// <summary> What a shot has to go by right now, with the gate held and the bodies where they are drawn; null while the user's own is not there. </summary>
    private ShotSight? ShotNow()
    {
        if (LocalName.Length == 0 || Find(LocalName) is not { } own)
            return null;

        ShotOf = (own.Address, ShotOf.Two);
        if (own.Hidden)
            return null;

        // Who is in the animation with them, and else who the round is with, which may still be open with somebody else; whoever only dances along on a spot of their own comes after the round.
        var round = plugin.Intimate is { State.Active: true } intimate;
        var partner = round ? SceneOf(plugin.Intimate!.State.Partner as Member) : null;
        var dances = SceneOf(Anims.Two.Other);
        var with = Anims.Together ? Drawn(dances) ?? Drawn(partner) : Drawn(partner) ?? Drawn(dances);
        var goes = Anims.Plays || round && !plugin.Shots.Animated;
        if (goes)
            shotWith = with;
        else
            with = shotWith != null && scene.Contains(shotWith) ? Drawn(shotWith) : null;
        if (ReferenceEquals(with, own))
            with = null;

        shotOne.Take(own.Runtime.Editor);
        shotTwo.Take(with?.Runtime.Editor);
        if (!shotOne.Here)
            return null;

        var both = shotTwo.Here && System.Numerics.Vector3.Distance(shotOne.At[ShotBody.Hips], shotTwo.At[ShotBody.Hips]) < (ReferenceEquals(shotBoth, with) ? ShotApart : ShotTogether);
        shotBoth = both ? with : null;
        ShotOf = (own.Address, shotBoth?.Address ?? 0);
        var (at, into, entered) = (both ? ShotLook.Meets(shotOne, shotTwo) : shotOne.At[ShotBody.Hips], System.Numerics.Vector3.Zero, false);
        foreach (var body in (ReadOnlySpan<SceneMember?>)[own, both ? with : null])
        {
            if (body == null)
                continue;
            foreach (var socket in body.Runtime.Sockets)
            {
                if (socket is { Found: true, Occupant: not null } && float.IsFinite(socket.WorldPos.LengthSquared()))
                    (at, into, entered) = (socket.WorldPos, socket.HasIntoBody ? socket.WorldIntoBody : System.Numerics.Vector3.Zero, true);
            }
        }

        // Not in the moments in which nothing is laid on them: from one animation to the next, and after the last.
        if (own.Runtime.Animated)
            shotWhole = own.Runtime.Everyday && !entered;
        else if (goes && !Anims.Plays)
            shotWhole = false;
        return new ShotSight(shotOne, both ? shotTwo : null, at, into, shotWhole, Anims.Turn, Anims.Plays && Anims.Clock < 0);

        static SceneMember? Drawn(SceneMember? member) => member is { Runtime.Editor.Ready: true } ? member : null;
    }

    /// <summary> The effects of that animation go where the bodies ended up. With the gate held, once everything is in its place. </summary>
    internal void PlaceEffects()
    {
        try
        {
            Anims.Place();
            foreach (var other in Others)
                other.Place();
        }
        catch (Exception e)
        {
            AnimationFailed(e);
        }
    }

    /// <summary> The animation of the Animations tab goes on the bodies it plays on, right after their editors began: whatever looks at them from here on sees it as the game's own. An error in it
    /// ends that alone, with one line in the log, and the rest of Entwine goes on. With the gate held. </summary>
    internal void LayAnimation(IReadOnlyList<Member> members, float dt)
    {
        var own = LocalName.Length > 0 ? Find(LocalName) : null;
        try
        {
            Anims.Rest = own != null && plugin.Tools is { } speeds ? speeds.SpeedOf(own) : 1f;
            Anims.Steps = plugin.Configuration.AnimCarrierWalks;
            Anims.Frame(members, dt, own?.GameTime ?? 1f);
        }
        catch (Exception e)
        {
            AnimationFailed(e);
        }

        foreach (var other in Others)
        {
            try
            {
                other.Steps = plugin.Configuration.AnimCarrierWalks;
                other.Frame(members, dt, other.World, other: true);
            }
            catch (Exception e)
            {
                // Only what those two play ends.
                OtherFailed(other, e);
            }
        }

        for (var i = 0; i < members.Count; i++)
        {
            // What the game plays under it is not seen, so no emote has the hands.
            if (members[i].Animated)
                (members[i].Emoting, members[i].EmoteName) = (false, null);
        }
    }

    /// <summary> In some animations one of the two is only drawn where the other one stands (see Anims.AnimGuest): this is done once Adjust had its say on who is drawn where,
    /// before the engine's step. With the gate held. </summary>
    internal void PlaceAnimation(float dt)
    {
        var guest = Anims.Guest;
        try
        {
            if (guest.Name.Length > 0)
                Anims.Place(Find(guest.Host)?.Runtime, Find(guest.Name)?.Runtime, dt);
        }
        catch (Exception e)
        {
            AnimationFailed(e);
        }

        // The same for what others play: companions among themselves, and two pairs the user watches.
        foreach (var other in Others)
        {
            var theirs = other.Guest;
            if (theirs.Name.Length == 0)
                continue;

            try
            {
                other.Place(Find(theirs.Host)?.Runtime, Find(theirs.Name)?.Runtime, dt);
            }
            catch (Exception e)
            {
                OtherFailed(other, e);
            }
        }
    }

    /// <summary> This one is in something others play together, for which one of the two is drawn at the other's spot. With the gate held. </summary>
    internal bool PlacedForOthers(string name)
    {
        foreach (var other in Others)
        {
            if (other.Guest.Shows && (other.Guest.Name == name || other.Guest.Host == name))
                return true;
        }

        return false;
    }

    /// <summary> Only what those play ends. </summary>
    private static void OtherFailed(Anims.AnimLayer other, Exception e)
    {
        other.Fail($"{e.GetType().Name}: {e.Message}");
        FileLog.Write($"animations: what others play went wrong here and is no longer shown: {e.GetType().Name}: {e.Message}");
    }

    /// <summary> And after the engine's step their bones go there. </summary>
    internal void BakeAnimation()
    {
        try
        {
            Anims.Guest.Bake();
        }
        catch (Exception e)
        {
            AnimationFailed(e);
        }

        foreach (var other in Others)
        {
            try
            {
                other.Guest.Bake();
            }
            catch (Exception e)
            {
                OtherFailed(other, e);
            }
        }
    }

    private void AnimationFailed(Exception e)
    {
        Anims.Fail($"{e.GetType().Name}: {e.Message}");
        FileLog.Write($"ERROR, animations are off until Entwine is loaded again: {e}");
    }

    /// <summary> Chooses which bodies get their whole skin read: for touch on real skin, and where cum may land.
    /// The choice must stay the same from frame to frame, or bodies are measured again. </summary>
    private void ChooseWholeSkins(Configuration config)
    {
        skin.WholeSkinFor.Clear();
        var cum = plugin.Cum is { On: true };

        // Partners as the cum has them (Cum.CumService): both ends of a plug that is in, and the user's partner in intimate mode. Kept while cum is on, so
        // a body is not measured anew with each stroke out and in, and its skin stays for the cum left on it.
        var intimate = plugin.Intimate?.State is { Active: true } state ? state.Partner as Member : null;
        for (var i = 0; i < scene.Count; i++)
        {
            var body = scene[i].Runtime;
            if (!cum)
                body.CumPartner = false;
            else if (Cum.CumConsent.PartnerOf(body, intimate) is { } partner)
                (body.CumPartner, partner.CumPartner) = (true, true);
        }

        if (config.LegacyTouch && !cum)
            return;

        for (var i = 0; i < scene.Count; i++)
        {
            var member = scene[i];
            var body = member.Runtime;
            var adultPair = !body.IsLocal && !member.MadeHere && (member.Received != null || member.Source == SetupSource.Pair) && body.Setup.Adult;
            if (!config.LegacyTouch || Cum.CumConsent.MayEverTake(body.IsLocal, member.MadeHere, adultPair, body.CumPartner, body.NoAdult))
                skin.WholeSkinFor.Add(body);
        }
    }

    /// <summary> Tells the engine whether a scene character plays an emote that is over by itself this frame (Member.Emoting), from the animations it plays (see <see cref="EmoteWatch"/>);
    /// and whether it loops (SceneMember.Looping), with a loop that is over as its mode says at once (SceneMember.LoopEnded). Null while it is not drawn. </summary>
    internal void WatchEmote(SceneMember member, GameObject* actor, float dt)
    {
        var seen = emotes.Playing(actor);
        var runtime = member.Runtime;

        var held = member.LoopHold.Step(seen, dt);
        var loop = held.Kind == EmoteKind.Loop ? held.Name : string.Empty;
        if (!string.Equals(loop, member.LoopName, StringComparison.Ordinal))
        {
            member.LoopName = loop;
            if (loop.Length > 0)
                FileLog.Write($"{member.Name} plays a looping emote ({loop}, animation {held.Timeline} in slot {held.Slot}): hands keep hold");
        }

        WatchLoop(member, actor);

        var once = seen.Kind == EmoteKind.Once ? seen.Timeline : (ushort)0;
        if (once != member.EmoteTimeline)
        {
            member.EmoteTimeline = once;
            member.EmoteSeconds = 0f;
        }
        else if (once != 0)
        {
            member.EmoteSeconds += dt;
        }

        if (member.EmoteWaitedOut != 0 && member.EmoteWaitedOut != once)
            member.EmoteWaitedOut = 0;

        if (once != 0 && member.EmoteWaitedOut == 0 && member.EmoteSeconds > EmoteLongest)
        {
            member.EmoteWaitedOut = once;
            FileLog.Write($"{member.Name}: the emote {seen.Name} (animation {once} in slot {seen.Slot}) still shows after {EmoteLongest:F0} s, longer than such an emote lasts: hands take hold again anyway");
        }

        runtime.Emoting = once != 0 && member.EmoteWaitedOut == 0;
        runtime.EmoteName = runtime.Emoting ? seen.Name : null;
    }

    /// <summary> Intimate mode's service, for whoever has the deformer and not the plugin (pairing). </summary>
    public IntimateService? Intimate => plugin.Intimate;

    /// <summary> Sync and Line up, which pairing hands a partner's presses to and takes the user's from. </summary>
    public PartnerTools? Tools => plugin.Tools;

    /// <summary> Cum, which pairing hands a pair's shots and cleans to and takes the user's from. </summary>
    public Cum.CumService? CumService => plugin.Cum;
    internal Clothes.ClothesService? ClothesService => plugin.Clothes;

    /// <summary> Which of the pairs' companions show here, for the page of what pairs get. </summary>
    public Companions.CompanionService? CompanionService => plugin.Companions;

    private readonly Interop.CharaMute mute = new();

    /// <summary> Whether a character plays a looping animation, which is what the pace of intimate mode slows down or speeds up: a loop its animation shows (held through
    /// the moments it does not, see <see cref="LoopHold"/>) or a loop's mode. A mode that goes from a loop to Normal ends the loop at once, before the held loop lets go. </summary>
    private static void WatchLoop(SceneMember member, GameObject* actor)
    {
        if (actor == null)
        {
            member.Looping = member.LoopEnded = member.LoopModeWas = false;
            return;
        }

        var mode = actor->ObjectKind is ObjectKind.Pc or ObjectKind.BattleNpc or ObjectKind.EventNpc or ObjectKind.Retainer or ObjectKind.Companion
            ? ((FFXIVClientStructs.FFXIV.Client.Game.Character.Character*)actor)->Mode
            : FFXIVClientStructs.FFXIV.Client.Game.Character.CharacterModes.None;
        var loopMode = mode is FFXIVClientStructs.FFXIV.Client.Game.Character.CharacterModes.EmoteLoop or FFXIVClientStructs.FFXIV.Client.Game.Character.CharacterModes.InPositionLoop
                       || (member.FromCompanion && mode == FFXIVClientStructs.FFXIV.Client.Game.Character.CharacterModes.AnimLock);

        if (member.LoopModeWas && !loopMode && mode == FFXIVClientStructs.FFXIV.Client.Game.Character.CharacterModes.Normal)
            (member.LoopEnded, member.EndedLoop) = (true, member.LoopName);
        else if (loopMode || !string.Equals(member.LoopName, member.EndedLoop, StringComparison.Ordinal))
            member.LoopEnded = false;

        member.LoopModeWas = loopMode;
        member.Looping = member.LoopName.Length > 0 || loopMode;
    }

    /// <summary> The scene's entry for a body the engine works on; null for none. </summary>
    private SceneMember? SceneOf(Member? body)
    {
        if (body == null)
            return null;

        foreach (var member in scene)
        {
            if (ReferenceEquals(member.Runtime, body))
                return member;
        }

        return null;
    }

    /// <summary> How long what a companion's steering said holds, in milliseconds: after that it is watched as any character is. </summary>
    private const long SteerFresh = 500;

    /// <summary> Who walks or runs this frame, from where the game has each scene character; a companion Entwine moves, from its steering. </summary>
    private void WatchMoves(float dt)
    {
        var now = Environment.TickCount64;
        foreach (var member in scene)
        {
            member.Place = GamePlaceOf(member);
            if (member.Runtime.Editor is { Ready: true } editor)
                member.Stands = editor.GameRootPosition;
            if (now - System.Threading.Volatile.Read(ref member.SteerSaidAt) < SteerFresh)
            {
                member.Moves.Reset();
                member.Walks = member.SteerWalks;
            }
            else
            {
                member.Walks = member.Moves.Step(member.Place, dt);
            }

            // With an animation laid on it this counts as no walking, also where a carrier takes steps in it.
            member.Moving = member.Walks && !member.Runtime.Animated;
        }
    }

    /// <summary> True while a plug of either body is still in a socket of the other, at any depth, and not on its way out. </summary>
    private static bool Joined(Member? a, Member? b)
    {
        if (a == null || b == null)
            return false;

        // A plug kept out that lies along the other is with it as much as one that is in, also while one of the two is drawn anew.
        foreach (var plug in a.Plugs)
        {
            if ((ReferenceEquals(plug.Target?.Owner, b) && !plug.Leaving) || ReferenceEquals(plug.OutOf?.Owner, b) || (plug.OutAwayFor > 0f && ReferenceEquals(plug.OutLast?.Owner, b)))
                return true;
        }

        foreach (var plug in b.Plugs)
        {
            if ((ReferenceEquals(plug.Target?.Owner, a) && !plug.Leaving) || ReferenceEquals(plug.OutOf?.Owner, a) || (plug.OutAwayFor > 0f && ReferenceEquals(plug.OutLast?.Owner, a)))
                return true;
        }

        return false;
    }

    /// <summary> Each frame, how far cum may go between the user and everybody else here: theirs on the user as the user picked it for them (a pair's companions go by their owner),
    /// and the user's on them as their setup says. Read anew each time, so a change holds at once. </summary>
    private void MarkCum()
    {
        foreach (var member in scene)
        {
            (member.Runtime.CumOnUser, member.Runtime.CumFromUser) = member.Received is { } sent && !member.Runtime.IsLocal
                ? (sent.Whose.Length > 0 && plugin.Pairing is { } pairing ? pairing.CumOf(sent.Whose) : Pairing.PairRules.CumNamed(plugin.Configuration, member.Name), (Pairing.PairCum)sent.Setup.CumUpTo)
                : (Pairing.PairCum.Anywhere, Pairing.PairCum.Anywhere);
        }
    }

    /// <summary> Each frame, what everybody here holds inside, as it was counted last frame: the belly and the openings show it (LinkEngine.SayHolds). </summary>
    private void MarkHeld()
    {
        var cum = plugin.Cum;
        foreach (var member in scene)
        {
            var (vagina, anus) = (cum?.HeldOf(member.Name, 0) ?? default, cum?.HeldOf(member.Name, 1) ?? default);
            LinkEngine.SayHolds(member.Runtime, vagina.Loads, anus.Loads, vagina.Plug, anus.Plug);
        }
    }

    /// <summary> One frame of intimate mode, with the gate held, before the engine's step. </summary>
    internal void StepIntimate(Configuration config, bool enabled, bool stepped, float dt)
    {
        HandOutLinks(enabled && stepped);
        MarkKeptOut(dt);
        MarkCum();
        MarkHeld();
        spoken.Clear();
        var service = plugin.Intimate;
        if (service == null)
            return;

        WatchMoves(dt);
        var switches = enabled && stepped && config.AdultContent && config.IntimateMode;
        // What pairs near do among themselves is seen and heard with adult content on: the switch of intimate mode is for the user's own rounds.
        var watching = enabled && stepped && config.AdultContent;
        WatchedSounds(watching, dt);
        if (!switches && !service.Busy)
        {
            Anims.Coming = default;
            Anims.Pace(false, 1f, dt);
            plugin.Tools?.Held.NoPace();
            DropPicks();
            if (watching && rounds.Count > 0)
            {
                ClearRounds();
                WatchRounds(service.State, service.Clock(), stepped, true, dt);
            }
            else
            {
                DropRounds();
            }

            return;
        }

        var state = service.State;
        var own = stepped && LocalName.Length > 0 ? Find(LocalName) : null;
        var link = own != null ? LinkEngine.IntimateLinkOf(own.Runtime) : default;
        state.Touch = own is { Runtime.NoAdult: false } && switches ? TouchOn(own.Runtime) : default;
        service.WhyNotAlone = switches ? NotAlone(own) : string.Empty;
        service.OwnTakesNoPart = own is { Runtime.NoAdult: true };
        service.OwnSet = own != null && plugin.Tools is { } speeds ? speeds.SpeedOf(own) : 1f;
        // With such a one in the user's or the partner's arms there is no round at all.
        var inArms = switches && (own?.Runtime.KeptOut == KeptOut.With || (state.Partner as Member ?? link.Partner)?.KeptOut == KeptOut.With);
        if (inArms)
            service.WhyNotAlone = KeptOutHere;
        // A friend in one of the user's openings holds a round alone, and has no say in one with somebody.
        handSince = state.Touch.Holds && (state.Solo || state.Touch.Does != SoloHand.Friend) ? 0f : handSince + dt;
        service.HandAt = handSince < HandPauses;
        var seen = IntimateBridge.See(state, own?.Runtime, link, isDrawn, isLooping, switches && !inArms, service.HandAt, service.WhyNotAlone.Length == 0);
        var outside = StandsOutside(state, own, switches && !inArms, service.Clock(), service.Plan.Rising || service.PartnerRisingLeft > 0f);
        if (outside != null)
            seen = seen with { In = true, Partner = outside.Runtime, PartnerHere = isDrawn(outside.Runtime), Loop = true, Allowed = seen.Allowed && outside.Runtime is { NoAdult: false, Setup.Adult: true }, AtOnce = true };
        state.Paused = outside != null && seen.Allowed;

        // A press on Start has it on before this step: it begins in this one all the same.
        var was = state.Active && !state.Fresh;
        var alone = was && state.Solo;
        state.RockWhenStill = config.RockWhenStill;
        state.OwnRests = config.AnimLastThrust;
        state.Ring = service.Plan.Ring;
        if (own != null && !state.Flow.HasClimax)
            state.SoloGives = LinkEngine.GivesAlone(own.Runtime, config.ComesFrom == 1);
        state.Step(seen, outside != null ? Anims.OutGives == LocalName : link.Gives, service.Clock(), dt);
        PaceHands(state, own?.Runtime, dt);

        var showing = state.Active || state.Shown > 0f;
        foreach (var member in scene)
            member.Runtime.Climax = showing && stepped ? IntimateBridge.BodyFor(state, member.Runtime, own?.Runtime) : default;

        state.Sockets = stepped ? IntimateBridge.SocketsOf(state, own?.Runtime) : default;
        // Standing still both can be picked; and the same until it is back at its own pace, or the one just picked would be called out of reach until the first stroke gets there.
        var toPick = state is { Paused: true, Active: true } ? outside?.Runtime
            : stepped && state.Active && Anims.PausedOrStarts && state.Partner is Member inIt && ReferenceEquals(Find(Anims.With)?.Runtime, inIt) ? inIt : null;
        if (toPick != null)
            state.Sockets = state.Gives ? LinkEngine.SocketsToPick(own?.Runtime, toPick) : LinkEngine.SocketsToPick(toPick, own?.Runtime);
        state.BothGive = stepped && state.Active && own != null && state.Partner is Member partner
                         && LinkEngine.GivesInto(own.Runtime, partner) && LinkEngine.GivesInto(partner, own.Runtime);
        // Inside is not everybody's to pick: where the one it would go into said no, the climax ends pulled out.
        var other = state.Partner as Member;
        state.KeepTo(other?.CumOnUser ?? Pairing.PairCum.Anywhere, other?.CumFromUser ?? Pairing.PairCum.Anywhere, service.Clock());
        picksOut = false;
        foreach (var member in scene)
        {
            var (pick, into) = stepped ? IntimateBridge.PickFor(state, member.Runtime, own?.Runtime) : default;
            (member.Runtime.Pick, member.Runtime.PickIn) = (pick, into);
            var (keep, aim) = stepped ? IntimateBridge.KeepOutFor(state, member.Runtime, own?.Runtime, service.Clock()) : default;
            (member.Runtime.KeepOut, member.Runtime.KeepOutAim) = (keep, aim);
            picksOut |= pick != SocketPick.None || keep != null;
        }

        if (state.Active && own != null)
        {
            spoken.Add(own.Runtime);
            if ((other ?? link.Partner) is { } together)
                spoken.Add(together);
        }

        WatchRounds(state, service.Clock(), stepped, watching, dt);

        var (why, tells) = (string.Empty, string.Empty);
        if (was && !state.Active)
        {
            // Ended by something that is not on the menu: a toast says what.
            if (switches && own != null && (inArms || (alone && service.WhyNotAlone.Length > 0)))
                tells = $"Not {(inArms ? KeptOutHere : service.WhyNotAlone)}.";
            why = !enabled || !stepped ? "Entwine is off"
                : !config.AdultContent ? "adult content is off"
                : !config.IntimateMode ? "its switch is off"
                : own == null ? "your character is not in the scene"
                : tells.Length > 0 ? tells
                : !seen.Allowed ? "a body that takes no part in adult content"
                : state.Watch.Why;
        }

        var with = SceneOf(state.ShownPartner as Member);
        service.Stepped(was, PartnerTools.TargetOf(own), PartnerTools.TargetOf(with), with?.Name ?? string.Empty, seen.Loop, why, dt, state.Paused || Joined(own?.Runtime, state.Partner as Member), tells);
        StepSounds(state, own?.Runtime, link, service.Clock(), dt);
    }

    /// <summary> The animation whose first moment a round was begun for already, by its number (<see cref="Anims.AnimLayer.Turn"/>). </summary>
    private int outsideTurn = -1;

    /// <summary> Whether the user's animation stands still, and tells it so: from its first moment until a place is picked, and while Outside is picked.
    /// Gives whom the user is in it with, or null. A climax asked for before a pick ("rising" too) lets it go on. </summary>
    private SceneMember? StandsOutside(IntimateState state, SceneMember? own, bool allowed, long now, bool rising = false)
    {
        if (own == null || !allowed || !Anims.MayPause || Find(Anims.With) is not { } with)
            return null;

        // A new one has its own round, also right after the user left the last.
        if (Anims.Turn != outsideTurn)
        {
            outsideTurn = Anims.Turn;
            if (Anims.Paused)
                state.Return();
        }

        var elsewhere = state is { Active: true, Partner: { } other } && !ReferenceEquals(other, with.Runtime);
        var pick = state.Active && !elsewhere ? state.Socket.Pick : SocketPick.None;
        // Only a climax of the round with this one: one left over from a round alone, or with somebody else, begins nothing here.
        var begun = state is { Active: true, Partner: not null } && !elsewhere && (state.Flow.HasClimax || rising);
        var stands = !elsewhere && (state.Active || !state.Watch.Left) && !state.PartnerGoesOn(now) && !(state.Active && state.Sockets.Mouth && pick != SocketPick.Outside)
                     && (pick == SocketPick.Outside || (pick == SocketPick.None && Anims.Paused && !begun));

        // Only a place picked on this screen has this one say where the two go on from: let go of for anything else, it goes after the clock of the two as it is.
        Anims.Pause(stands, state.PickedHere && pick is SocketPick.Vagina or SocketPick.Anus);
        return stands ? with : null;
    }

    /// <summary> Who of the two is outside while their animation stands still, by name: the giver, or else the other one if only they can go in.
    /// Null where it never stands still: a switch is off, somebody takes no part, or there is nothing to pick. </summary>
    internal string? OutsideOf(string with, string gives)
    {
        var config = plugin.Configuration;
        if (!config.Works || !config.AdultContent || !config.IntimateMode || !config.AnimPauses || plugin.Intimate == null)
            return null;
        if (LocalName.Length == 0 || Find(LocalName) is not { } own || Find(with) is not { } them || own.Runtime.NoAdult || them.Runtime.NoAdult)
            return null;

        var (first, second) = gives == them.Name ? (them, own) : (own, them);
        return LinkEngine.MayPick(first.Runtime, second.Runtime) ? first.Name : LinkEngine.MayPick(second.Runtime, first.Runtime) ? second.Name : null;
    }

    /// <summary> A place is picked between the user and this one already: what the two begin now goes on there, and does not wait for one. With the gate held. </summary>
    internal bool PlacePicked(string with)
        => plugin.Intimate?.State is { Active: true, Socket.Pick: SocketPick.Vagina or SocketPick.Anus } state && Find(with) is { } them && ReferenceEquals(state.Partner, them.Runtime);

    // ---- rounds of others ----

    private readonly Dictionary<(int Index, ulong Id), WatchedRound> rounds = new();
    private readonly List<(int, ulong)> roundsOver = new();

    /// <summary> For the checks: how many rounds of others are shown now. </summary>
    internal int RoundsWatched
    {
        get
        {
            lock (Gate)
                return rounds.Count;
        }
    }

    /// <summary> A pair in sight says this of a round of theirs with somebody else, in a record so many milliseconds old. Only their own body is ever shown by it. </summary>
    internal void HearRound(int index, ulong id, int withIndex, ulong withId, IntimateWire.Says says, in IntimateShared flow, RoundWire.Has has, int ageMilliseconds)
    {
        if (plugin.Intimate is not { } service)
            return;

        lock (Gate)
        {
            var key = (index, id);
            if (!rounds.TryGetValue(key, out var round))
            {
                // Only somebody of the scene: a round of one who is not would take a place and show nothing. Their word comes again every few seconds.
                if ((says & IntimateWire.Says.On) == 0 || rounds.Count >= MaxMembers || PairAt(index, id) == null)
                    return;
                rounds[key] = round = new WatchedRound();
                FileLog.Write($"intimate mode: {NameAt(index, id)}, a pair, is in a round of their own: their body shows it here");
            }

            var now = service.Clock();
            round.Hear(says, flow, has, withIndex, withId, IntimateBridge.Before(now, ageMilliseconds), now);
        }
    }

    private string NameAt(int index, ulong id) => PairAt(index, id)?.Name ?? "somebody";

    /// <summary> A player of the scene by their place in the game's table; never a companion. </summary>
    private SceneMember? PairAt(int index, ulong id) => index >= 0 && MemberAt(index, id) is { FromCompanion: false } member ? member : null;

    /// <summary> Each frame, after the user's own round had its say on every body: whoever is in a round of their own with somebody else shows it, by their own word. Never the user,
    /// nor whoever the user's own round is with, nor a body that takes no part. With the gate held. </summary>
    private void WatchRounds(IntimateState own, long now, bool stepped, bool switches, float dt)
    {
        // By the scene, not by the rounds: a body whose round no longer finds it, as one that came back at another place in the game's table, keeps nothing of it.
        foreach (var member in scene)
            member.Runtime.WatchedShare = 0f;
        if (rounds.Count == 0)
            return;

        roundsOver.Clear();
        foreach (var (key, round) in rounds)
        {
            var who = PairAt(key.Index, key.Id);
            var with = PairAt(round.WithIndex, round.WithId);
            var may = stepped && who is { Runtime: { IsLocal: false, NoAdult: false, Setup.Adult: true } } && !ReferenceEquals(own.ShownPartner, who.Runtime) && !ReferenceEquals(own.Partner, who.Runtime);
            var other = may && with is { Runtime: { NoAdult: false, Setup.Adult: true } } && !ReferenceEquals(with, who) ? with.Runtime : null;
            var gives = (round.Has & RoundWire.Has.Gives) != 0;

            // Nobody is named, so whoever it is with is no pair here: nothing is known of that body and nothing is ever set on it. The giver's own plug still stays out of whatever
            // body it is in on this screen, as it does on their own: that poses the giver's body only. A round alone keeps nothing out.
            Member? beside = null;
            if (may && gives && round.WithIndex < 0 && (round.Has & RoundWire.Has.Alone) == 0)
                beside = LinkedOf(round, who!.Runtime, own);
            else
                round.Linked = null;
            var mouth = gives && (other ?? beside) is { } taker && LinkEngine.SocketsFor(who!.Runtime, taker).Mouth;
            // Handed to the round as not allowed: it fades from the body as the user's own does, is not heard, and comes back softly once that one is gone.
            var shows = !may || RoundMayShow(who!.Runtime, with?.Runtime ?? round.Linked, round);
            if (!round.Step(now, dt, mouth, switches && shows, out var body, out var keepsOut))
            {
                roundsOver.Add(key);
                continue;
            }

            // What is heard of it here, for as long as it is heard of in time and this screen shows it: by their own word alone. Also where there is nothing of its own to hear, the sounds are
            // to be awake for it: their climax comes as cum does (CumService).
            if (may && round.Goes)
                plugin.Sounds?.Watched();
            RoundSounds(round, may && round.Goes ? who!.Runtime : null, other, dt);

            if (!may)
                continue;

            // The other one's own round names them back: only then does this screen touch what the two do together, so that nobody's body goes by somebody else's word.
            WatchedRound? back = null;
            var names = other != null && rounds.TryGetValue((round.WithIndex, round.WithId), out back) && back.WithIndex == key.Index && back.WithId == key.Id;

            // The pace of their own hand, alone; and of their looping animation.
            var member = who!.Runtime;
            var (alone, pace) = ((round.Has & RoundWire.Has.Alone) != 0, 1f + (round.Speed - 1f) * round.Shown);
            member.Climax = IntimateBridge.For(member, body);
            (member.RoundPace, member.Tempo) = (pace, alone ? pace : 1f);
            var (paceAt, share) = (round.Speed, 0f);
            if (alone)
            {
                // From the speed they set for their own emotes, as on their own screen, and only while they say no hand of theirs has the pace.
                paceAt *= plugin.Tools?.SpeedOf(who!) ?? 1f;
                share = round.Shown * round.Loops;
            }
            else if (names && ShowsRound(with!, own))
            {
                // Only where the other one's takes it here too, by that one's own word: paced alone it would run away from the other half of what the two play. As much as the lesser of
                // the two shows, so both take the pace and leave it together.
                share = MathF.Min(round.Shown, back!.Shown);
            }

            (member.WatchedPace, member.WatchedShare) = (paceAt, share);
            if (!gives || !round.Goes)
                continue;

            if (other == null)
            {
                // No socket is picked on a body nobody named: only the giver's own plug stays out of it, aimed as they picked.
                if (keepsOut && beside != null)
                    (member.KeepOut, member.KeepOutAim, picksOut) = (beside, round.Aim, true);
                continue;
            }

            if (round.Pick != SocketPick.None)
                (member.Pick, member.PickIn, picksOut) = (round.Pick, other, true);
            if (keepsOut)
                (member.KeepOut, member.KeepOutAim, picksOut) = (other, round.Aim, true);

            // And where the two play an animation of the tab that this screen shows, it makes its last thrust here as well: said every frame, as on the user's own. It moves both of them.
            if (!names || !back!.Goes)
                continue;
            foreach (var layer in Others)
            {
                var (one, two) = layer.Two;
                if ((ReferenceEquals(one, member) && ReferenceEquals(two, other)) || (ReferenceEquals(one, other) && ReferenceEquals(two, member)))
                {
                    var both = round.Has & back!.Has;
                    layer.TheyRest = (both & RoundWire.Has.Rests) != 0;
                    // Standing still outside until a place is picked: once the first of the two says one was, it goes on here too. Where only one has said yet that it stands still, it stays as it is.
                    if (round.Paused && back.Paused)
                        layer.Pause(true);
                    else if (round.Paused == back.Paused || round.Pick is SocketPick.Vagina or SocketPick.Anus || back.Pick is SocketPick.Vagina or SocketPick.Anus)
                        layer.Pause(false);
                    (layer.LastThrusts, layer.Coming) = ((both & RoundWire.Has.Thrusts) != 0, Entwine.Anims.LastThrust.CueOf(round.Times, (round.Has & RoundWire.Has.Out) != 0, layer.TheyRest));
                }
            }
        }

        foreach (var key in roundsOver)
            rounds.Remove(key);
    }

    /// <summary> For a round of others whose other one is not named: the body the giver's plug is in or lies along, on this screen.
    /// Never the user, their own partner, or a body that takes no part or is gone. </summary>
    private Member? LinkedOf(WatchedRound round, Member giver, IntimateState own)
    {
        if (LinkEngine.IntimateLinkOf(giver) is { In: true, Gives: true, Partner: { } found })
            round.Linked = found;
        else if (round.Linked is { } was && !PlugWith(giver, was))
            round.Linked = null;

        return round.Linked is { IsLocal: false, NoAdult: false, Setup.Adult: true } linked && !ReferenceEquals(linked, giver)
               && !ReferenceEquals(own.Partner, linked) && !ReferenceEquals(own.ShownPartner, linked) && SceneOf(linked) != null
            ? linked
            : null;
    }

    /// <summary> True while a plug of this body is still in a socket of the other at any depth, lies along it, or did until one of the two was drawn anew a moment ago. </summary>
    private static bool PlugWith(Member giver, Member other)
    {
        foreach (var plug in giver.Plugs)
        {
            if (ReferenceEquals(plug.Target?.Owner, other) || ReferenceEquals(plug.OutOf?.Owner, other) || (plug.OutAwayFor > 0f && ReferenceEquals(plug.OutLast?.Owner, other)))
                return true;
        }

        return false;
    }

    /// <summary> A round of somebody else's that shows on their body here: whose, by the scene's name; who it is with, where somebody here is named, else empty; that it is they who give;
    /// that it is a round alone; and where it is on the clock by their own word. </summary>
    internal readonly record struct RoundShown(string Who, string With, bool Gives, bool Alone, IntimateTimes Times);

    /// <summary> For the cum, with the gate held: the rounds of others that are heard and show on their bodies here right now. Never the user's own round, nor a body it is with. </summary>
    internal void RoundsShown(List<RoundShown> into)
    {
        if (rounds.Count == 0 || plugin.Intimate is not { } service)
            return;

        var own = service.State;
        foreach (var (key, round) in rounds)
        {
            if (!round.Goes || PairAt(key.Index, key.Id) is not { } who || !ShowsRound(who, own))
                continue;

            into.Add(new RoundShown(who.Name, PairAt(round.WithIndex, round.WithId)?.Name ?? string.Empty, (round.Has & RoundWire.Has.Gives) != 0, (round.Has & RoundWire.Has.Alone) != 0, round.Times));
        }
    }

    /// <summary> The couples among the pairs near who are in a round with each other and are shown here. Each has to name the other themself.
    /// Never the user or their own partner. Each couple once, after WatchRounds. </summary>
    internal void WatchedCouples(List<WatchedCouple> into)
    {
        into.Clear();
        if (rounds.Count < 2 || plugin.Intimate is not { } service)
            return;

        var own = service.State;
        foreach (var (key, round) in rounds)
        {
            // Nobody named, or the later one of a couple: that couple comes from the earlier one.
            if (!round.Goes || round.WithIndex <= key.Index
                || !rounds.TryGetValue((round.WithIndex, round.WithId), out var back) || !back.Goes || back.WithIndex != key.Index || back.WithId != key.Id)
                continue;

            if (PairAt(key.Index, key.Id) is not { } one || PairAt(round.WithIndex, round.WithId) is not { } two || ReferenceEquals(one, two) || !ShowsRound(one, own) || !ShowsRound(two, own))
                continue;

            into.Add(new WatchedCouple(one, two, (round.Has & RoundWire.Has.InStep) != 0, (back.Has & RoundWire.Has.InStep) != 0, CalmIn(round.Times) && CalmIn(back.Times)));
        }
    }

    /// <summary> A body that may show a round of its own here, as <see cref="WatchRounds"/> has it: not the user's, not whoever the user's own round is with, and one that takes part. </summary>
    private static bool ShowsRound(SceneMember who, IntimateState own)
        => who.Runtime is { IsLocal: false, NoAdult: false, Setup.Adult: true } && !ReferenceEquals(own.ShownPartner, who.Runtime) && !ReferenceEquals(own.Partner, who.Runtime);

    /// <summary> A round of others shows here by the rule the user's own goes by (StepIntimate, NotAlone): none while one that takes no part in anything for adults is in the arms or hands of
    /// either of the two on this screen, or is itself the other one; and none alone while such a one is right beside them. </summary>
    private static bool RoundMayShow(Member who, Member? with, WatchedRound round)
        => who.KeptOut != KeptOut.With && with is not ({ NoAdult: true } or { KeptOut: KeptOut.With })
           && (who.KeptOut == KeptOut.No || (round.Has & RoundWire.Has.Alone) == 0);

    /// <summary> Not the climax, from its press until it is over: as Sync counts it for the user's own round (PartnerTools.InClimax). </summary>
    private static bool CalmIn(IntimateTimes times) => times.Phase == IntimatePhase.After || (times.Phase == IntimatePhase.Flow && !times.Leading);

    /// <summary> With adult content or Entwine off here nothing of anybody's round is shown. With the gate held. </summary>
    private void DropRounds()
    {
        if (rounds.Count == 0)
            return;

        ClearRounds();
        rounds.Clear();
    }

    /// <summary> What the rounds of others put on their bodies is taken off: where the user's own round does not do so each frame. With the gate held. </summary>
    private void ClearRounds()
    {
        foreach (var member in scene)
        {
            if (!member.Runtime.IsLocal && !member.MadeHere)
                (member.Runtime.Climax, member.Runtime.RoundPace, member.Runtime.Tempo, member.Runtime.WatchedShare) = (default, 1f, 1f, 0f);
        }
    }

    /// <summary> How long a hand at the turn of a stroke, all but still, counts as stroking on, in seconds. </summary>
    private const float HandPauses = 0.3f;

    private float handSince = float.MaxValue;

    /// <summary> How much of the pace the user's own hand goes by, eased as a round alone begins and ends. </summary>
    private float tempoShare, tempoVelocity;

    /// <summary> The same for their floating friends, which go by the pace in a round with somebody too. </summary>
    private float roundShare, roundVelocity;

    /// <summary> In a round alone the user's own hand at their own places goes as fast as the pace; nobody else's ever does. </summary>
    private void PaceHands(IntimateState state, Member? own, float dt)
    {
        tempoShare = DeformMath.Ease(tempoShare, state.Solo ? 1f : 0f, ref tempoVelocity, dt, 0.4f);
        roundShare = DeformMath.Ease(roundShare, state.Active ? 1f : 0f, ref roundVelocity, dt, 0.4f);
        foreach (var member in scene)
        {
            var mine = ReferenceEquals(member.Runtime, own);
            member.Runtime.Tempo = mine ? 1f + (state.Speed - 1f) * tempoShare : 1f;
            member.Runtime.RoundPace = mine ? 1f + (state.Speed - 1f) * roundShare : 1f;
            member.Runtime.OwnPlaces = mine && (state.Solo || (state.Active && state.Watch.ByStart));
        }
    }

    /// <summary> The user's hands may be on their own body: as the Touch card has it, or in a round of intimate mode they started themself. </summary>
    public bool MaySelf => plugin.Configuration.ActsOnSelf || (plugin.Intimate is { State: { Active: true, Watch.ByStart: true } } && plugin.Configuration.AdultContent);

    /// <summary> The same for whoever's hands the mouse moves: a companion's as the Touch card has it, never by the user's own round. </summary>
    public bool MaySelfOf(SceneMember member) => member.Runtime.IsLocal ? MaySelf : member.Runtime.Companion && plugin.Configuration.ActsOnSelf;

    /// <summary> What a hand does at the user's own places: theirs, or somebody else's where that does more. </summary>
    private SoloTouch TouchOn(Member own)
    {
        var most = LinkEngine.SoloBy(own, own);
        foreach (var member in scene)
        {
            if (!ReferenceEquals(member.Runtime, own) && LinkEngine.SoloBy(member.Runtime, own) is var theirs && theirs.Does > most.Does)
                most = theirs;
        }

        // With no hand that moves there, a floating friend in one of the user's openings goes on for them, in the pace.
        return !most.Moves && engine.FriendIn(own, out _, out _, out _) ? new SoloTouch(SoloHand.Friend, false, true) : most;
    }

    /// <summary> A floating friend was in one of this body's openings in the last step: which, how deep in metres and how far in as a share. For the friends' own service and the toys, under the gate. </summary>
    internal bool FriendIn(Member member, out SocketState? socket, out float depth, out float share) => engine.FriendIn(member, out socket, out depth, out share);

    /// <summary> The same for this one of them. </summary>
    internal bool FriendIn(Member member, int which, out SocketState? socket, out float depth, out float share) => engine.FriendIn(member, which, out socket, out depth, out share);

    /// <summary> The last step said where this friend goes at this body (see <see cref="FriendState"/>). </summary>
    internal bool FriendAnswered(Member member, int which) => plugin.Configuration.Works && Fault == null && engine.FriendAnswered(member, which);

    /// <summary> The step just done left this floating friend's chain bent into an opening, for its host to pose it by (see FriendState). </summary>
    internal bool FriendShaped(Member member, int which) => plugin.Configuration.Works && Fault == null && engine.FriendShaped(member, which);

    /// <summary> What keeps the user from being in intimate mode alone right now, in words after "Not"; empty for nothing. </summary>
    private string NotAlone(SceneMember? own)
    {
        if (own == null)
            return "while your character is not there";
        if (own.Runtime.NoAdult)
            return "with this body";
        if (Plugin.Condition[ConditionFlag.InCombat])
            return "in a fight";
        return own.Runtime.KeptOut != KeptOut.No ? KeptOutHere : string.Empty;
    }

    private const string KeptOutHere = "while a body that takes no part is with you";

    /// <summary> Marks every body that one which takes no part in anything for adults is near, or with: they touch either way round, or stand on one spot. </summary>
    private void MarkKeptOut(float dt)
    {
        foreach (var member in scene)
        {
            var seen = KeptOut.No;
            foreach (var other in scene)
            {
                if (!other.Runtime.NoAdult || ReferenceEquals(member, other))
                    continue;

                var how = member.Runtime.IsLocal && plugin.Tools?.OnOneSpot(other.Name) == true ? KeptOut.With : LinkEngine.KeptOutBy(other.Runtime, member.Runtime);
                seen = how > seen ? how : seen;
            }

            member.Runtime.SeeKeptOut(seen, dt);
        }
    }

    /// <summary> The floating friend that is heard: the one that was, for as long as it is in, else the first that is. </summary>
    private bool HeardFriend(Member own, out SocketState? socket, out float depth, out float share)
    {
        if (engine.FriendIn(own, friendHeard, out socket, out depth, out share))
            return true;

        for (var which = 0; which < FriendState.Count; which++)
        {
            if (!engine.FriendIn(own, which, out socket, out depth, out share))
                continue;

            friendHeard = which;
            return true;
        }

        return false;
    }

    /// <summary> How near the base of a floating friend comes to the body, 0 to 1, as the skins of two do: only with nearly all of it in. </summary>
    private static float FriendNear(float share) => Math.Clamp((share - 0.6f) / 0.4f, 0f, 1f);

    /// <summary> In a round with somebody a floating friend is heard beside the two, from its own opening. Says how hard its stroke hit this step, 0 for none. </summary>
    private float FriendSounds(IntimateState state, Member own, Sound.SoundService? sounds, bool pulse, float dt)
    {
        if (state.Solo)
        {
            friendDirector.Rest(dt);
            return 0f;
        }

        var voice = state.Gives ? moans.Gives : moans.Takes;
        (friendDirector.WetChoice, friendDirector.Weight, friendDirector.Gags) = (director.WetChoice, director.Weight, plugin.Configuration.GagSounds && !voice.Speaks);
        (friendDirector.PlapPack, friendDirector.MouthPack, friendDirector.CumPack) = (director.PlapPack, director.MouthPack, director.CumPack);
        var inside = HeardFriend(own, out var socket, out var depth, out var share);
        if (inside)
            friendAt = socket!.WorldPos;
        var mouth = socket?.Setup.Template == PartTemplates.Mouth;
        friendLayers.Clear();
        var hard = friendDirector.Step(inside, mouth, depth, share, pulse, dt, friendLayers, near: FriendNear(share));
        var kind = mouth ? Sound.SoundKind.Mouth : Sound.SoundKind.Plap;
        if (hard > 0f)
            SoundsAsked[(int)kind]++;
        if (friendDirector.Hits > 0f && !(mouth ? friendDirector.MouthPack : friendDirector.PlapPack))
            sounds?.Play(kind, friendDirector.Hits, friendAt, round: friendDirector);

        Sound.RoundMoans.HoldForGag(friendLayers, voice);
        foreach (var layer in friendLayers)
        {
            LayersAsked++;
            sounds?.PlayLayer(layer, friendAt, round: friendDirector);
        }

        return hard;
    }

    /// <summary> What two others do who play an animation together and whom the user watches is heard as the user's own round is, from where they are: by the hits their strokes land, in the
    /// opening they are in. The climax and the moans are of a round: where a pair says theirs, <see cref="RoundSounds"/> adds them to this. </summary>
    private void WatchedSounds(bool on, float dt)
    {
        foreach (var other in Others)
        {
            var (one, two) = on ? other.Two : default;
            if (one is not { NoAdult: false } || two is not { NoAdult: false })
            {
                other.Strokes.Rest(dt);
                other.StrokesIn = null;
                (other.StrokesHard, other.StrokesLand) = (0f, false);
                continue;
            }

            var link = LinkEngine.IntimateLinkOf(one);
            if (link.In && !ReferenceEquals(link.Partner, two))
                link = default;

            var (sounds, config) = (plugin.Sounds, plugin.Configuration);
            sounds?.Watched();
            var heard = other.Strokes;
            Sound.MoanBeat? voice = null;
            foreach (var round in rounds.Values)
            {
                if (ReferenceEquals(round.Voice.Of, one) || ReferenceEquals(round.Voice.Of, two))
                    voice = round.Voice.Moans.Takes;
            }

            (heard.WetChoice, heard.Weight, heard.Gags) = (config.SoundWetness, config.SoundWeight, config.GagSounds && voice is not { Speaks: true });
            (heard.PlapPack, heard.MouthPack) = (sounds?.UsesPack(Sound.SoundKind.Plap) == true, sounds?.UsesPack(Sound.SoundKind.Mouth) == true);

            // No pulse comes to it but from a round of the two (RoundSounds): then what was filled drips as it comes out.
            heard.CumPack = sounds?.UsesPack(Sound.SoundKind.Cum) == true;
            var said = LinkEngine.StrokeHeard(link, ref other.StrokesIn);
            if (Waiting(one, two))
                (said, other.StrokesIn) = (default, null);
            if (said.Socket != null)
                other.StrokesAt = said.Socket.WorldPos;
            var mouth = said.Socket?.Setup.Template == PartTemplates.Mouth;
            layersNow.Clear();
            var hard = heard.Step(said.Inside, mouth, said.Depth, said.Share, false, dt, layersNow, said.Told, said.Near);
            (other.StrokesHard, other.StrokesLand) = (hard, heard.Lands);
            if (hard > 0f)
                WatchedHits++;
            if (heard.Hits > 0f && !(mouth ? heard.MouthPack : heard.PlapPack))
                sounds?.Play(mouth ? Sound.SoundKind.Mouth : Sound.SoundKind.Plap, heard.Hits, other.StrokesAt, round: other);

            if (voice != null)
                Sound.RoundMoans.HoldForGag(layersNow, voice);
            foreach (var layer in layersNow)
                sounds?.PlayLayer(layer, other.StrokesAt, round: other);
        }
    }

    /// <summary> For the offline checks: how many strokes of others were heard since the plugin started. </summary>
    internal int WatchedHits;

    /// <summary> For the offline checks: how many pulses of a climax of others had their sound from their round since the plugin started, and how many moans were asked for with rounds of others. </summary>
    internal int WatchedPulses, WatchedMoans;

    /// <summary> The sounds of a round of others, once a frame: the giver's strokes, a gush for each pulse and a moan now and then, or their own hand when alone.
    /// With this screen's own sounds and switches. Nothing while "who" is null. </summary>
    private void RoundSounds(WatchedRound round, Member? who, Member? other, float dt)
    {
        var voice = round.Voice;
        var (alone, gives) = ((round.Has & RoundWire.Has.Alone) != 0, (round.Has & RoundWire.Has.Gives) != 0);

        // With nobody named, as with their companion or with somebody who is no pair here, theirs is the only word there is of it: it is heard from either side.
        var unnamed = !alone && round.WithIndex < 0;

        // With somebody named it is the one who gives who is heard, and the other is a body this screen has too: never the user's own, whose round has its own sounds. Not with a
        // body near that takes no part.
        if (who is not { KeptOut: KeptOut.No } || (alone ? other != null : !unnamed && (!gives || other is not { IsLocal: false, KeptOut: KeptOut.No })))
        {
            Quiet(voice, dt);
            return;
        }

        // The plug that is in between these two, as this screen's own engine has it; with nobody named, whatever is in or along who says it, but never the user's own body.
        var link = other != null || unnamed ? LinkEngine.IntimateLinkOf(who) : default;
        if (unnamed && link.Partner is { } found && (found.NoAdult || found.KeptOut != KeptOut.No))
        {
            Quiet(voice, dt);
            return;
        }

        if (link.In && (unnamed ? link.Partner is not { IsLocal: false } : !ReferenceEquals(link.Partner, other)))
            link = default;

        // Who it is with. With nobody named: the body the plug was with last on this screen, for the sounds only; nothing is ever set on it.
        var mate = unnamed ? link.Partner ?? voice.With : other;

        // Where both of two say it, the two are heard once: by the round that had the word first, for as long as it has it.
        foreach (var theirs in rounds.Values)
        {
            if (ReferenceEquals(theirs.Voice.With, who) && (mate != null ? ReferenceEquals(theirs.Voice.Of, mate) : unnamed))
            {
                Quiet(voice, dt);
                return;
            }
        }

        var (sounds, config) = (plugin.Sounds, plugin.Configuration);
        sounds?.Watched();

        // Where the two play an animation of the tab that this screen shows, their strokes are heard by that already (WatchedSounds): the climax and the voice go with it.
        Entwine.Anims.AnimLayer? laid = null;
        foreach (var lies in Others)
        {
            var (one, two) = lies.Two;
            if (mate != null && ((ReferenceEquals(one, who) && ReferenceEquals(two, mate)) || (ReferenceEquals(one, mate) && ReferenceEquals(two, who))))
                laid = lies;
        }

        var heard = laid?.Strokes ?? voice.Strokes;
        (heard.WetChoice, heard.Weight, heard.Gags) = (config.SoundWetness, config.SoundWeight, config.GagSounds && !voice.Moans.Takes.Speaks);
        (heard.PlapPack, heard.MouthPack, heard.CumPack) = (sounds?.UsesPack(Sound.SoundKind.Plap) == true, sounds?.UsesPack(Sound.SoundKind.Mouth) == true, sounds?.UsesPack(Sound.SoundKind.Cum) == true);

        var said = laid == null ? LinkEngine.StrokeHeard(link, ref voice.In) : default;
        if (Waiting(who, mate))
            (said, voice.In) = (default, null);
        if (laid != null)
        {
            voice.Strokes.Rest(dt);
            voice.In = null;
        }

        if ((said.Socket ?? link.Socket) is { } socket)
            voice.At = socket.WorldPos;
        else if ((alone || unnamed) && LinkEngine.SoloAt(who, gives) is { } from)
            voice.At = from;
        voice.At ??= who.Editor?.RootPosition;
        if (voice.At is not { } at)
        {
            Quiet(voice, dt);
            return;
        }

        layersNow.Clear();
        var times = round.Times;
        var coming = times.Phase is IntimatePhase.Build or IntimatePhase.Climax or IntimatePhase.After || (times.Phase == IntimatePhase.Flow && times.Leading);
        Span<PulseCue> due = stackalloc PulseCue[8];
        var count = voice.Cues.Step(times, due);

        // Alone as with somebody the pulses are heard from the round itself: the cum that shows them, where it is on here and there, plays none of its own for them (RoundHeard).
        for (var k = 0; k < count; k++)
        {
            WatchedPulses++;
            if (!heard.Pulse(Math.Max(due[k].Pulse - 1, 0), due[k].Strength, layersNow))
                sounds?.Play(Sound.SoundKind.Cum, due[k].Strength, at, round: voice.Moans);
        }

        var mouth = said.Socket?.Setup.Template == PartTemplates.Mouth;
        var hard = laid?.StrokesHard ?? heard.Step(said.Inside, mouth, said.Depth, said.Share, count > 0, dt, layersNow, said.Told, said.Near);
        if (laid == null && hard > 0f)
            WatchedHits++;
        if (laid == null && heard.Hits > 0f && !(mouth ? heard.MouthPack : heard.PlapPack))
            sounds?.Play(mouth ? Sound.SoundKind.Mouth : Sound.SoundKind.Plap, heard.Hits, at, round: voice.Moans);

        // Lying outside it slides along the skin; alone their own hand that strokes slides along their own shaft.
        var rubbed = heard.Rub(link is { In: true, Outside: true } ? link.Along : alone && LinkEngine.SoloBy(who, who) is { Does: SoloHand.Strokes, Penis: true } stroke ? stroke.Along : null, dt, layersNow, alone);
        Sound.RoundMoans.HoldForGag(layersNow, voice.Moans.Takes);
        foreach (var layer in layersNow)
            sounds?.PlayLayer(layer, at, round: voice.Moans);

        // Files do not travel: a moan is one of this screen's own, as in the user's own round. Their climax goes by the round: it is laid on the bodies after this.
        // Of somebody who takes with nobody known here it is all there is to go by.
        var (takes, giver) = (alone || !gives ? who : mate, alone ? null : gives ? who : mate);
        var now = NowOf(times, count > 0, heard.WentIn, takes, giver, link, alone) with
        {
            Comes = times.Phase == IntimatePhase.Climax && takes is { Setup.Climax: true }, Lands = alone ? null : laid?.StrokesLand ?? heard.Lands, Busy = alone && LinkEngine.SoloBy(who, who).Moves,
            Fingers = alone && !said.Inside && LinkEngine.SoloBy(who, who).Does == SoloHand.Fingers,
        };
        if (unnamed && mate == null && !gives && (round.Has & RoundWire.Has.Out) == 0 && times.Phase is IntimatePhase.Climax or IntimatePhase.After)
            now = now with { Filled = true };
        WatchedMoans += StepMoans(voice.Moans, alone ? MathF.Max(hard, rubbed) : hard, now, dt, takes, giver, at, watched: true);

        // Alone only through the pulses: a press of Cum afterwards keeps its own sound.
        (voice.Of, voice.With, voice.Pulses) = (who, mate, alone ? times.Phase == IntimatePhase.Climax : coming);
    }

    /// <summary> The voices of a round, once a frame: the one who takes and the one who gives each have their own (Sound.Voices), from their own heads, and speak when there is a reason
    /// (Sound.RoundMoans). Says how many moans there were. "mine": strokes that only "own" feels, as of their floating friend. </summary>
    private int StepMoans(Sound.RoundMoans moans, float hard, in Sound.RoundNow now, float dt, Member? takes, Member? gives, System.Numerics.Vector3? at, bool watched = false, float mine = 0f, Member? own = null)
    {
        var sounds = plugin.Sounds;
        moans.Takes.Own = moans.Gives.Own = sounds?.UsesPack(Sound.SoundKind.Moan) == true;
        Tune(moans.Takes, takes);
        Tune(moans.Gives, gives);
        var (one, two) = VoicesOf(takes, gives);
        sounds?.Need(one);
        sounds?.Need(two);

        // With the user's own files there is one voice for the two, as nothing says whose they are: it goes by what is in either, as a floating friend of the one who gives.
        var both = moans.Takes.Own || sounds == null;
        if (moans.Begin(!both && Filled(own) ? now with { Filled = true } : now, dt))
            sounds?.Hush(moans, 0.4f, voices: true);

        // A body speaks in one round only: the user's own first, as there may be three together.
        var (first, second) = (!watched || takes == null || spoken.Add(takes), gives != null && both && (!watched || spoken.Add(gives)));
        if (!second)
            moans.Gives.Stop();
        if (!first)
            moans.Takes.Stop();

        // What a floating friend does only its own body feels.
        var felt = now.Lands is { } lands ? now with { Lands = lands || (own != null && friendDirector.Lands) } : now;
        var (takesOwn, givesOwn) = (!both || ReferenceEquals(takes, own), ReferenceEquals(gives, own));
        var count = first ? Moan(moans.Takes, moans.StepTakes(takesOwn ? MathF.Max(hard, mine) : hard, takesOwn ? felt : now, dt), one, takes, at, moans, ref TakesSeen) : 0;
        if (second)
            count += Moan(moans.Gives, moans.StepGives(givesOwn ? MathF.Max(hard, mine) : hard, givesOwn ? felt : now, dt), two, gives, at, moans, ref GivesSeen);
        return count;
    }

    /// <summary> A voice goes by how its player set it, and by the face of the animation. </summary>
    private static void Tune(Sound.MoanBeat beat, Member? body)
        => (beat.Ways, beat.Mood) = (body?.Setup.VoiceWays ?? Sound.VoiceWays.Usual, Sound.FaceMood.Of(body?.FaceCue ?? string.Empty));

    /// <summary> A round as its voices go by it. While the animation stands still with nothing begun (Member.Waits) nothing is felt yet. </summary>
    private static Sound.RoundNow NowOf(in IntimateTimes times, bool pulse, bool wentIn, Member? takes, Member? gives, in IntimateLink link, bool alone)
        => new(times, pulse, wentIn)
        {
            Alone = alone, Filled = Filled(takes) && !Waiting(takes, gives), KeptOut = link is { In: true, Outside: true } || gives?.KeepOut != null || Waiting(takes, gives),
            Comes = takes != null && (takes.Climax.Level > 0f || takes.Climax.PulseStrength > 0f),
        };

    private static bool Waiting(Member? one, Member? two) => one is { Waits: true } || two is { Waits: true };

    /// <summary> Whose moans were heard in this step already: emptied as each step begins, also where intimate mode is off and only rounds of others are heard. </summary>
    private readonly HashSet<Member> spoken = new();

    /// <summary> The voices of two together, never the same by themselves: a voice that was picked stays, else that of the user's own character, and the other one has another. </summary>
    internal static (Sound.VoiceKind? Takes, Sound.VoiceKind? Gives) VoicesOf(Member? takes, Member? gives)
    {
        var (one, two) = (VoiceOf(takes), VoiceOf(gives));
        if (one == null || one != two)
            return (one, two);

        // One a pair brought along that is not here counts as none picked.
        var (first, second) = (Sound.Voices.Find(takes!.Setup.Voice) != null, Sound.Voices.Find(gives!.Setup.Voice) != null);
        if (first && second)
            return (one, two);
        var stays = first != second ? first : takes.IsLocal != gives.IsLocal ? takes.IsLocal : string.CompareOrdinal(takes.Label, gives.Label) <= 0;
        return stays ? (one, VoiceOf(gives, one)) : (VoiceOf(takes, two), two);
    }

    /// <summary> True while something is in this body's mouth, whoever's it is and whichever of the two it is: a plug or a floating friend, never a tongue. </summary>
    private static bool MouthFull(Member? body) => Filled(body, mouth: true);

    /// <summary> True while something is in this body at all, or only in its mouth: lying along the outside is not in it. </summary>
    private static bool Filled(Member? body, bool mouth = false)
    {
        foreach (var socket in body?.Sockets ?? [])
        {
            if ((!mouth || socket.Setup.Template == PartTemplates.Mouth) && socket.Enter is { Plug: not null, Light: false } e && IntimateWatch.CountsAsIn(e.Depth, e.Length, e.Strength))
                return true;
        }

        return false;
    }

    /// <summary> One moan of one of the two, if it is due: dull while the mouth is full. </summary>
    private int Moan(Sound.MoanBeat beat, float loud, Sound.VoiceKind? voice, Member? body, System.Numerics.Vector3? at, object round, ref (Sound.VoiceKind? Voice, Sound.SoundLayer? Layer) seen)
    {
        if (loud <= 0f)
            return 0;

        if (body?.Editor is { } editor && BodyFrame.At(editor, "j_kao", out var head))
            at = editor.ToWorld(head);
        var full = MouthFull(body);
        Sound.SoundLayer? layer = voice != null
            ? Sound.SoundRecipes.Moan(voice, beat, full)
            : null;
        seen = (voice, layer);
        beat.Played(plugin.Sounds?.Moan(layer, loud, at, beat.Fits, round, beat.Mouth, full) ?? 0f);
        return 1;
    }

    /// <summary> The voice of a body that takes part in what is for adults: the one its player picked, or one that is always its own. Null for any other body, and where silence is picked. </summary>
    private static Sound.VoiceKind? VoiceOf(Member? body, Sound.VoiceKind? not = null)
        => body is { NoAdult: false, KeptOut: KeptOut.No, Race: > 0 } && !Entwine.Anims.Bodies.TakesNoPart(body.Race)
            ? Sound.Voices.Of(body.Setup.Voice, Entwine.Anims.Bodies.IsFemale(body.Race), body.Label, not)
            : null;

    /// <summary> For the checks: the last moan of whoever takes and of whoever gives; null for both where that body has no voice. </summary>
    internal (Sound.VoiceKind? Voice, Sound.SoundLayer? Layer) TakesSeen, GivesSeen;

    /// <summary> The pulses of the user's own climax land outside just now, and sound like it: a gush beside them needs no sound of its own. </summary>
    internal bool PulsesOutside { get; private set; }

    /// <summary> Nothing of a round of others is heard this frame: what is left of it fades, once. </summary>
    private void Quiet(Sound.RoundVoice voice, float dt)
    {
        if (voice.At != null)
            plugin.Sounds?.Hush(voice.Moans, 0.3f);
        voice.Hush(dt);
    }

    /// <summary> True when the round itself plays the sound of this body's climax, so whatever else shows it, such as the cum, stays silent.
    /// "told": it is the climax of a round with somebody. Alone it counts either way. </summary>
    internal bool RoundHeard(Member body, bool told)
    {
        foreach (var round in rounds.Values)
        {
            var voice = round.Voice;
            if (voice.Pulses && (told || (round.Has & RoundWire.Has.Alone) != 0) && (ReferenceEquals(voice.Of, body) || ReferenceEquals(voice.With, body)))
                return true;
        }

        return false;
    }

    /// <summary> Intimate mode's sounds for this step, while it is on: a plap each time a stroke of the plug that is in reaches its deepest point, a wet one in a mouth, and a gush for each pulse of the climax as it reaches the tip. </summary>
    private void StepSounds(IntimateState state, Member? own, in IntimateLink link, long now, float dt)
    {
        if (!state.Active || own == null)
        {
            director.Rest(dt);
            friendDirector.Rest(dt);
            pulseCues.Reset();
            if (sounding)
                plugin.Sounds?.Hush(moans, 0.3f);
            sounding = false;
            moans.Reset();
            soundSocket = null;

            // It is in and the round is about to begin: the voices are read by then, for the gasp at going in.
            if (own != null && link.In && plugin.Sounds is { } soon)
            {
                var (one, two) = link.Gives ? VoicesOf(link.Partner, own) : VoicesOf(own, link.Partner);
                soon.Need(one);
                soon.Need(two);
            }

            return;
        }

        sounding = true;
        var sounds = plugin.Sounds;
        var config = plugin.Configuration;
        (director.WetChoice, director.Weight, director.Gags) = (config.SoundWetness, config.SoundWeight, config.GagSounds && !moans.Takes.Speaks);
        director.PlapPack = sounds?.UsesPack(Sound.SoundKind.Plap) == true;
        director.MouthPack = sounds?.UsesPack(Sound.SoundKind.Mouth) == true;
        director.CumPack = sounds?.UsesPack(Sound.SoundKind.Cum) == true;
        layersNow.Clear();

        Span<PulseCue> due = stackalloc PulseCue[8];
        var times = state.Times(now);
        var count = pulseCues.Step(times, due);
        for (var k = 0; k < count; k++)
        {
            SoundsAsked[(int)Sound.SoundKind.Cum]++;
            if (!director.Pulse(Math.Max(due[k].Pulse - 1, 0), due[k].Strength, layersNow))
                sounds?.Play(Sound.SoundKind.Cum, due[k].Strength, soundAt, round: moans);
        }

        // The stroke one hears is the one that lands on the body, as hard and at the same moment, however far the hips go along.
        // Without the bodies' answer to strokes it goes by the plug's depth. One that lands as the plug lets go is heard where it landed.
        var said = LinkEngine.StrokeHeard(link, ref soundSocket);
        var socket = said.Socket;

        // Alone, a floating friend in an opening is heard as a plug in it is: by the depth the engine has it at.
        if (state.Solo && !said.Inside && HeardFriend(own, out var friendIn, out var friendDepth, out var friendShare))
            (said, socket) = (new StrokeSaid(friendIn, true, friendDepth, friendShare, null) { Near = FriendNear(friendShare) }, friendIn);
        // Standing still with nothing begun yet: what is in is not heard to go in before it begins.
        var other = state.Partner as Member ?? link.Partner;
        if (Waiting(own, other))
            (said, socket, soundSocket) = (default, null, null);
        PulsesOutside = !said.Inside;
        if (socket != null)
            soundAt = socket.WorldPos;
        else if (state.Solo && LinkEngine.SoloAt(own, state.Gives) is { } from)
            soundAt = from;
        var mouth = socket?.Setup.Template == PartTemplates.Mouth;
        var hard = director.Step(said.Inside, mouth, said.Depth, said.Share, count > 0, dt, layersNow, said.Told, said.Near);
        var kind = mouth ? Sound.SoundKind.Mouth : Sound.SoundKind.Plap;
        if (hard > 0f)
            SoundsAsked[(int)kind]++;
        if (director.Hits > 0f && !(mouth ? director.MouthPack : director.PlapPack))
            sounds?.Play(kind, director.Hits, soundAt, round: moans);

        // Lying outside it slides along the skin; alone a hand that strokes slides along the shaft.
        var rubbed = director.Rub(link is { In: true, Outside: true } ? link.Along : state is { Solo: true, Touch: { Does: SoloHand.Strokes, Penis: true } stroke } ? stroke.Along : null, dt, layersNow, state.Solo);
        Sound.RoundMoans.HoldForGag(layersNow, moans.Takes);
        foreach (var layer in layersNow)
        {
            LayersAsked++;
            plugin.Sounds?.PlayLayer(layer, soundAt, round: moans);
        }

        var (takes, gives) = (state.Solo || !state.Gives ? own : other, state.Solo ? null : state.Gives ? own : other);
        var mine = FriendSounds(state, own, sounds, count > 0, dt);
        SoundsAsked[(int)Sound.SoundKind.Moan] += StepMoans(moans, state.Solo ? MathF.Max(hard, rubbed) : hard,
            NowOf(times, count > 0, director.WentIn, takes, gives, link, state.Solo) with { Lands = state.Solo ? null : director.Lands, Busy = state.Solo && state.Touch.Moves, Fingers = state.Solo && !said.Inside && state.Touch.Does == SoloHand.Fingers }, dt, takes, gives, soundAt, mine: mine, own: own);
    }

    /// <summary> For the preview: where a scene character is in its made-up game. </summary>
    internal Func<SceneMember, System.Numerics.Vector3?>? PlaceSource = null;

    /// <summary> Where a scene character is in the game this frame: its place, the ground it stands on, never where it is drawn (Line up may draw it elsewhere). </summary>
    internal System.Numerics.Vector3 GamePlaceOf(SceneMember? member)
    {
        var none = new System.Numerics.Vector3(float.NaN);
        if (member?.Runtime.Editor is not { } editor)
            return none;
        if (PlaceSource != null)
            return PlaceSource(member) ?? none;

        var actor = Lookup(GameObjectManager.Instance(), editor);
        return actor != null ? (System.Numerics.Vector3)actor->Position : none;
    }

    private readonly ActorSlot bystander = new();

    /// <summary> Where the game has a player who is not in the scene, counted as the line-up counts everybody (PartnerTools.AnchorOf); in group pose their copy there. Null while they are not drawn.
    /// Only read: nothing is ever set on that body. With the gate held. </summary>
    internal LineUpAnchor? BystanderAt(int index, ulong id)
    {
        if (PlaceSource != null || index is < 0 or >= ActorSlot.GPoseFirst)
            return null;

        if (!bystander.IsSet || bystander.ObjectIndex != index || bystander.GameObjectId != id)
            bystander.Set(index, id);
        var actor = bystander.Resolve(Plugin.ClientState.IsGPosing, out _);
        var skeleton = PoseEditor.FindSkeleton(actor);
        return skeleton != null ? LineUpMath.AnchorOf(skeleton->Transform.Position, skeleton->Transform.Rotation, actor->Position.Y) : null;
    }

    /// <summary> True for a copy in group pose that stands somewhere else than its character outside it, or is turned another way, by as much as makes a limb on a thing let go. </summary>
    private static bool PosedAway(SceneMember member, PoseEditor editor)
    {
        var outside = member.Slot.Resolve(inGPose: false, out _);
        if (outside == null)
            return false;

        var (stands, posed) = ((System.Numerics.Vector3)outside->Position, editor.GameRootPosition);
        var turned = WorldPlace.Apart(editor.GameRootRotation, System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitY, outside->Rotation));
        return System.Numerics.Vector2.Distance(new(stands.X, stands.Z), new(posed.X, posed.Z)) > WorldPlace.WalkMost || !(turned <= WorldPlace.TurnMost);
    }

    /// <summary> The ray that meets the game's own surfaces, for a pair's limb on a thing to lie on them here too. </summary>
    public WorldProbe.Ray? SurfaceRay { set => engine.SurfaceRay = value; }

    /// <summary> Who intimate mode is on with, by name as the scene has it; empty while it is off. </summary>
    private string IntimatePartnerName()
        => plugin.Intimate is { State.Active: true } service ? SceneOf(service.State.Partner as Member)?.Name ?? string.Empty : string.Empty;

    private bool linksOut;

    /// <summary> Before intimate mode's step: each body another plugin's animation links to another is told which, and whether the pace may go on for all it holds (see Intimate.AnimHold).
    /// The same for the two of Entwine's own animation, where its name says which opening it is made for. </summary>
    private void HandOutLinks(bool enabled)
    {
        var meant = Anims.Opening.Length > 0 || Others.Exists(static other => other.Opening.Length > 0);
        if (plugin.Tools?.Held is not { } held || (!held.On && !meant && !linksOut))
            return;

        linksOut = meant || held.Links.Count > 0;
        held.Barred = false;
        foreach (var member in scene)
        {
            (member.Runtime.AskIn, member.Runtime.AskAt) = (null, string.Empty);
            held.Barred |= member.Runtime.NoAdult && held.Has(member.Address, member.Slot.ObjectIndex);
        }

        if (!enabled)
            return;

        foreach (var link in held.Links)
        {
            if (At(link.Giver.Address) is { } giver && At(link.Receiver.Address) is { } receiver)
                (giver.Runtime.AskIn, giver.Runtime.AskAt) = (receiver.Runtime, link.Socket);
        }

        if (!meant || !plugin.Configuration.AdultContent)
            return;

        Ask(Anims);
        foreach (var other in Others)
            Ask(other);

        static void Ask(Anims.AnimLayer of)
        {
            if (of.Opening.Length > 0 && of.Playing(of.Gives) is { NoAdult: false } gives && of.Playing(of.Takes) is { NoAdult: false } takes)
                (gives.AskIn, gives.AskAt) = (takes, of.Opening);
        }
    }

    /// <summary> The scene's character drawn at this place in memory; null for none. </summary>
    private SceneMember? At(nint address)
    {
        if (address == 0)
            return null;

        foreach (var member in scene)
        {
            if (member.Address == address)
                return member;
        }

        return null;
    }

    /// <summary> Why another plugin's animation cannot link these two, in words for it to show; empty when it can. With the gate held. </summary>
    internal string WhyNoLink(nint giver, nint receiver, string socket)
    {
        if (!plugin.Configuration.Works)
            return plugin.Configuration.OffWords;
        if (!plugin.Configuration.AdultContent)
            return "Adult content is off in Entwine.";
        if (At(giver) is not { } gives || At(receiver) is not { } takes)
            return "Entwine doesn't have both characters in its scene.";
        if (!gives.Runtime.TakesPart || !takes.Runtime.TakesPart)
            return "One of the two takes no part in adult content.";
        if (!(gives.Runtime.Setup.Plugs ?? []).Exists(plug => plug.Enabled && plug.Template != PartTemplates.Tongue))
            return $"{gives.Name} has no penis on in Entwine.";
        if (!(takes.Runtime.Setup.Sockets ?? []).Exists(there => there.Enabled && (there.Template is { Length: > 0 } made ? made : PartTemplates.Infer(there)) == socket))
            return $"{takes.Name} has the {PartTemplates.Find(socket)?.Label.ToLowerInvariant() ?? "part"} off in Entwine.";
        return string.Empty;
    }

    private bool picksOut;

    /// <summary> Intimate mode is not looked at this frame: no body keeps a socket picked in its menu. </summary>
    private void DropPicks()
    {
        if (!picksOut)
            return;

        picksOut = false;
        foreach (var member in scene)
        {
            (member.Runtime.Pick, member.Runtime.PickIn) = (SocketPick.None, null);
            (member.Runtime.KeepOut, member.Runtime.KeepOutAim) = (null, FinishAim.Auto);
        }
    }

    private void Finish()
    {
        scratch.Clear();
        foreach (var (index, editor) in editors)
        {
            editor.End();
            if (!editor.HasLedger && !used.Contains(editor))
                scratch.Add(index);
        }

        foreach (var index in scratch)
        {
            editors.Remove(index);
            keptPoseNoted.Remove(index);
        }

        foreach (var member in scene)
            member.Runtime.Editor = null;
    }

    /// <summary> Whether the body this character is drawn with right now takes part in what is for adults; null while it has none, as while it is drawn anew. </summary>
    internal static bool? TakesPart(GameObject* actor) => HasCharacterModel(actor) ? !DrawnSmall(actor) : null;

    /// <summary> Whether the user's own body takes no part in anything for adults, also while it is in no scene, as when Entwine is off or waits. </summary>
    public bool OwnTakesNoPart()
    {
        lock (Gate)
        {
            if (LocalName.Length > 0 && Find(LocalName) is { Runtime.NoAdult: true })
                return true;
        }

        // What the scene knows of a body stands still while Entwine is off, so the drawn one is asked too.

        return Plugin.ObjectTable.LocalPlayer is { } player && player.Address != 0 && DrawnSmall((GameObject*)player.Address);
    }

    /// <summary> True for a body drawn as one that takes no part in anything for adults (see <see cref="TakesNoPart"/>). </summary>
    private static bool DrawnSmall(GameObject* actor)
    {
        if (actor == null)
            return false;

        var draw = actor->DrawObject;
        if (draw == null || draw->GetObjectType() != ObjectType.CharacterBase)
            return false;

        var body = (CharacterBase*)draw;
        if (body->GetModelType() != CharacterBase.ModelType.Human)
            return false;

        var human = (Human*)body;
        return TakesNoPart(human->RaceSexId, human->Customize.Data[0], human->Customize.Data[2]);
    }

    /// <summary> Which folder the game takes the faces of a character from: what the skeleton of its face is called says it ("skl_c0801f0002.sklb"). Read once for each skeleton. </summary>
    private static void SeeFaceRig(SceneMember member, GameObject* actor)
    {
        var skeleton = PoseEditor.FindSkeleton(actor);
        var file = skeleton != null && skeleton->PartialSkeletonCount > 1 ? skeleton->PartialSkeletons[1].SkeletonResourceHandle : null;
        if ((nint)file == member.FaceFile && member.FaceOf == member.Runtime.Race)
            return;

        (member.FaceFile, member.FaceOf) = ((nint)file, member.Runtime.Race);
        member.Runtime.FaceRig = file != null ? Entwine.Anims.AnimLibrary.FaceRigOf(SurfaceWork.FilePath(((FFXIVClientStructs.FFXIV.Client.System.Resource.Handle.ResourceHandle*)file)->FileName.AsSpan())) : default;
    }

    /// <summary> Whose body a character is drawn with, by the game's number for it (801 for c0801); 0 for none of a person's. </summary>
    private static int RaceOf(GameObject* actor)
    {
        var draw = actor != null ? actor->DrawObject : null;
        return draw != null && draw->GetObjectType() == ObjectType.CharacterBase && ((CharacterBase*)draw)->GetModelType() == CharacterBase.ModelType.Human ? ((Human*)draw)->RaceSexId : 0;
    }

    /// <summary> Lalafells, and the children of every race: by the body's model code (1101, 1201; those of children end in 04), its race (3) or its body type (4 is young). </summary>
    internal static bool TakesNoPart(int code, byte race, byte type) => code / 100 is 11 or 12 || code % 100 == 4 || race == 3 || type == 4;

    private static GameObject* Lookup(GameObjectManager* manager, PoseEditor editor)
    {
        if (manager == null)
            return null;

        var objects = manager->Objects.IndexSorted;
        if (editor.ObjectIndex < 0 || editor.ObjectIndex >= objects.Length)
            return null;

        var actor = objects[editor.ObjectIndex].Value;
        return actor != null && actor->GetGameObjectId().Id == editor.GameObjectId ? actor : null;
    }

    /// <summary> A pet that landed a moment ago: where, which way the skin faces there, how firm, whether the user's mouse did it (their own hand or a companion's), and when (Environment.TickCount64). </summary>
    internal readonly record struct Mark(System.Numerics.Vector3 World, System.Numerics.Vector3 Normal, float Strength, bool Mine, long At);

    private readonly List<Mark> marks = new();

    /// <summary> What landed lately, newest last; older than half a second is gone. </summary>
    public IReadOnlyList<Mark> Marks => marks;

    private readonly Sound.SoundLayer[] slapLayers = new Sound.SoundLayer[3];

    /// <summary> How many slaps were heard, for the checks. </summary>
    internal int SlapsHeard { get; private set; }

    /// <summary> The smack of a slap, whoever gave it, from where it landed. </summary>
    private void SlapSound(in ActLanded landed)
    {
        SlapsHeard++;
        if (plugin.Sounds is not { } sounds)
            return;

        if (!sounds.UsesPack(Sound.SoundKind.Plap))
        {
            sounds.Play(Sound.SoundKind.Plap, landed.Strength, landed.World);
            return;
        }

        var count = Sound.SoundRecipes.SlapHit(landed.Strength, slapLayers);
        for (var i = 0; i < count; i++)
            sounds.PlayLayer(slapLayers[i], landed.World);
    }

    /// <summary> Whether a hand of the one may take hold of the other's clothes (<see cref="LinkEngine.MayUndress"/>). </summary>
    public bool MayUndress(SceneMember actor, SceneMember target)
    {
        lock (Gate)
            return engine.MayUndress(actor.Runtime, target.Runtime);
    }

    /// <summary> Whether a hand of the one may slap this place on the other (<see cref="LinkEngine.MaySlap"/>). </summary>
    public bool MaySlap(SceneMember actor, SceneMember target, SpotState spot, bool foot) => engine.MaySlap(actor.Runtime, target.Runtime, spot, foot);

    /// <summary> Whom a pet landed on lately, by name, for a companion to react: filled in the render hook, emptied on the game's main thread. </summary>
    public readonly System.Collections.Concurrent.ConcurrentQueue<string> Petted = new();

    /// <summary> Something the user's own hand began: a pet or a hold, on a character in the scene, or on the user's own body (OnSelf). </summary>
    internal readonly record struct LocalAct(int Serial, bool Right, ActKind Kind, int TargetIndex, ulong TargetId, string Place,
        System.Numerics.Vector2 On, float Strength, System.Numerics.Vector2 Way, System.Numerics.Vector3 Pull, bool FromOwnPlayer, bool Watched, int Strokes, bool Foot = false, bool OnSelf = false,
        bool Adult = false);

    /// <summary> What the user's own hands do, for whoever tells the pairs: an act as it begins. </summary>
    public Action<LocalAct>? Acted;

    /// <inheritdoc/>
    public Action<int, bool, string, System.Numerics.Vector2, System.Numerics.Vector3, bool>? Held;

    /// <inheritdoc/>
    public Action<int, bool>? Released;

    /// <summary> A hand or foot of the user's own on a thing, every frame it stays: its serial, right, foot, and the point, facing and way along in its
    /// body's own terms from where the body stands now. Never a place in the world. </summary>
    public Action<int, bool, bool, System.Numerics.Vector3, System.Numerics.Vector3, System.Numerics.Vector3>? HeldThing;

    private readonly List<(bool Right, int Serial)> toldHolds = new();
    private readonly List<(bool Right, int Serial)> nowHolds = new();

    /// <summary> Tells whoever listens what the user's own hands began this frame, and which holds go on or are over. </summary>
    private void TellActs()
    {
        if (Acted == null && Held == null && Released == null && HeldThing == null)
            return;

        foreach (var (hand, act) in engine.Began)
        {
            // A hold on the user's own body is told of below, once pairs may hear of it: it may have begun in a round alone.
            if (Told(hand, act) && !(act.Kind == ActKind.Hold && ReferenceEquals(act.Target, hand.Owner)))
                TellBegan(hand, act);
        }

        nowHolds.Clear();
        foreach (var member in scene)
        {
            if (!member.Runtime.IsLocal)
                continue;

            foreach (var hand in member.Runtime.Limbs)
            {
                // A limb on a thing goes to every pair in sight, in its body's own terms from where the body stands now; never a place in the world. Not from a copy in group pose that
                // was put somewhere else: pairs see the character where it stood.
                if (LinkEngine.ThingForPairs(hand) is { } place)
                {
                    // The same while an animation is laid on it: only a pair it is played with sees that, and the others would have the hand reach for the floor from where the character stands.
                    if (member.PosedAway || member.Runtime.Animated)
                        continue;

                    nowHolds.Add((hand.IsRight, hand.Act!.Serial));
                    if (member.Runtime.Editor is { } editor)
                    {
                        var (point, normal, along) = place.From(editor.GameRootPosition, editor.GameRootRotation);
                        HeldThing?.Invoke(hand.Act.Serial, hand.IsRight, hand.Foot, point, normal, along);
                    }

                    continue;
                }

                if (hand.Act is not { Kind: ActKind.Hold } act || act.Phase == ActPhase.Return || !Told(hand, act))
                    continue;

                if (ReferenceEquals(act.Target, hand.Owner) && !toldHolds.Contains((hand.IsRight, act.Serial)))
                    TellBegan(hand, act);

                nowHolds.Add((hand.IsRight, act.Serial));
                Held?.Invoke(act.Serial, hand.IsRight, act.Spot.Setup.Name, OnFor(hand, act), act.Pull, act.Spot.Adult);
            }
        }

        foreach (var told in toldHolds)
        {
            if (!nowHolds.Contains(told))
                Released?.Invoke(told.Serial, told.Right);
        }

        toldHolds.Clear();
        toldHolds.AddRange(nowHolds);
    }

    /// <summary> Whether pairs are told of this act: also of the user's hands on themself in a round alone, which pairs near see as the user does. </summary>
    private static bool Told(HandState hand, ActRun act) => LinkEngine.ForPairs(hand, act);

    /// <summary> Where on the place the hand is, as pairs are told. At a place of the user's own that is closed to others and that they once moved it is counted from where every Entwine has that place:
    /// that it was moved did not come with their setup. </summary>
    private static System.Numerics.Vector2 OnFor(HandState hand, ActRun act)
    {
        var (spot, setup) = (act.Spot, act.Spot.Setup);
        if (!ReferenceEquals(act.Target, hand.Owner) || setup.IsOffered() || setup.Offset == System.Numerics.Vector3.Zero)
            return act.On;

        LinkEngine.SkinFrame(spot, out var across, out var along);
        var moved = System.Numerics.Vector3.Transform(setup.Offset, spot.FrameRot) * spot.Scale;
        return act.On + new System.Numerics.Vector2(System.Numerics.Vector3.Dot(moved, across), System.Numerics.Vector3.Dot(moved, along));
    }

    /// <summary> A hand or foot that holds or pets something now, for the page of what pairs get. "Kept" says why pairs are not told of it, or why a pair's does not show here.
    /// "Closed": at a place of the user's that others may not touch. </summary>
    internal readonly record struct LimbNow(bool Holds, bool OnThing, bool OnSelf, bool OnUser, int TargetIndex, ulong TargetId, bool Adult, bool Closed, bool Shows, string Kept);

    /// <summary> Why pairs are not told of a hand of the user's. </summary>
    internal const string KeptAlone = "Only on your screen.", KeptPosed = "Kept to yourself while your copy in GPose stands elsewhere.",
        KeptAnimated = "Kept to yourself while an animation moves you.", KeptStranger = "It is on somebody you are not paired with.", KeptTheirs = "Whoever you touch keeps it to themself.";

    /// <summary> What the user's own hands and feet are at (<paramref name="index"/> below 0), or those of the pair at this place in the object table. Only looks, by the same rules as <see cref="TellActs"/>. </summary>
    public void LimbsNow(int index, ulong id, List<LimbNow> into)
    {
        lock (Gate)
        {
            foreach (var member in scene)
            {
                if (index < 0 ? !member.Runtime.IsLocal : !member.Slot.IsSet || member.Slot.ObjectIndex != index || member.Slot.GameObjectId != id)
                    continue;

                foreach (var hand in member.Runtime.Limbs)
                {
                    if (hand.Act is { Phase: not ActPhase.Return } act)
                    {
                        var target = act.World == null ? scene.Find(other => ReferenceEquals(other.Runtime, act.Target)) : null;
                        var self = act.World == null && ReferenceEquals(act.Target, member.Runtime);
                        var kept = index >= 0 ? string.Empty
                            : act.World != null ? member.PosedAway ? KeptPosed : member.Runtime.Animated ? KeptAnimated : string.Empty
                            : self ? Told(hand, act) ? string.Empty : KeptAlone
                            : target?.Source != SetupSource.Pair ? KeptStranger : !target.Runtime.Setup.Watched ? KeptTheirs : string.Empty;
                        into.Add(new LimbNow(act.Kind == ActKind.Hold, act.World != null, self, act.Target.IsLocal, target?.Slot.ObjectIndex ?? -1, target?.Slot.GameObjectId ?? 0,
                            act.World == null && act.Spot.Adult, self && !act.Spot.Setup.IsOffered(), true, kept));
                    }
                    else if (index >= 0 && hand.Asked is { } asked)
                    {
                        // One that was there and came off says why it ended, one that never was why it does not begin.
                        var why = hand.ActSerial == asked.Serial ? hand.EndedSerial == asked.Serial ? hand.Ended : null : hand.RefusedSerial == asked.Serial ? hand.Refused : null;
                        into.Add(new LimbNow(asked.Kind == ActKind.Hold, asked.World != null, asked.World == null && ReferenceEquals(asked.Target, member.Runtime), asked.Target.IsLocal, -1, 0,
                            asked.World == null && asked.Spot.Adult, false, false, why ?? string.Empty));
                    }
                }
            }
        }
    }

    /// <summary> What became of a pet of a pair's that was asked for here: whether it was played, and if it was turned down, why. </summary>
    public (bool Played, string Why) PetNow(int index, ulong id, bool right, bool foot, int serial)
    {
        lock (Gate)
        {
            if (MemberAt(index, id) is not { } member || HandOf(member, right, foot) is not { } hand)
                return (false, string.Empty);

            return (hand.ActSerial == serial, hand.ActSerial != serial && hand.RefusedSerial == serial ? hand.Refused ?? string.Empty : string.Empty);
        }
    }

    /// <summary> What the setup of the pair at this place says of what their screen shows: adult content, null while their setup is not here, or their body is one that takes no part (that says it is off
    /// either way); cum, which goes with intimate mode; that their body, or the user's own, takes no part in anything for adults. </summary>
    public (bool? Adult, bool Cum, bool NoPart) PairShows(int index, ulong id)
    {
        lock (Gate)
        {
            var setup = Links.Find(index, id, string.Empty)?.Setup;
            var noAdult = MemberAt(index, id)?.Runtime.NoAdult;
            return (setup == null || (!setup.Adult && noAdult != false) ? null : setup.Adult, setup?.Cum != null, noAdult == true || scene.Exists(static member => member.Runtime is { IsLocal: true, NoAdult: true }));
        }
    }

    /// <summary> Whether a pair's body is in the scene, so that it is known whether it takes part in anything for adults. </summary>
    public bool PairBodyKnown(int index, ulong id)
    {
        lock (Gate)
            return MemberAt(index, id) is { Present: true };
    }

    private void TellBegan(HandState hand, ActRun act)
    {
        foreach (var target in scene)
        {
            if (!ReferenceEquals(target.Runtime, act.Target) || !target.Slot.IsSet)
                continue;

            Acted?.Invoke(new LocalAct(act.Serial, hand.IsRight, act.Kind, target.Slot.ObjectIndex, target.Slot.GameObjectId, act.Spot.Setup.Name, OnFor(hand, act), act.Strength, act.Way, act.Pull,
                target.Source == SetupSource.Pair, target.Runtime.Setup.Watched, act.Strokes, hand.Foot, ReferenceEquals(act.Target, hand.Owner), act.Spot.Adult || act.Kind == ActKind.Slap));
            return;
        }
    }

    private static Dictionary<uint, (string Template, string Name)>? readyMade;

    /// <summary> The ready-made place with this tag, by its template and its name; null for one a player made or named themself. </summary>
    private static (string Template, string Name)? ReadyMade(uint tag)
    {
        if (readyMade == null)
        {
            var made = new Dictionary<uint, (string, string)>();
            foreach (var template in PartTemplates.Spots)
            {
                foreach (var spot in PartTemplates.NewSpots(template.Id))
                    made.TryAdd(Pairing.PairCrypto.PlaceTag(spot.Name), (template.Id, spot.Name));
            }

            readyMade = made;
        }

        return readyMade.TryGetValue(tag, out var found) ? found : null;
    }

    /// <summary> What a pair's plugin says that pair's hand does: a pet, a hold that begins or goes on, or one that is over. </summary>
    public bool AskFrom(int actorIndex, ulong actorId, bool rightHand, bool toMe, int targetIndex, ulong targetId, uint place, ActKind kind, int serial,
        System.Numerics.Vector2 on, float strength, System.Numerics.Vector2 way, System.Numerics.Vector3 pull, bool ended, int strokes, out string why, bool foot = false)
    {
        why = string.Empty;
        lock (Gate)
        {
            var actor = MemberAt(actorIndex, actorId);
            if (actor == null || actor.Runtime.IsLocal || Links.Find(actorIndex, actorId, actor.Name) == null)
            {
                why = actor == null ? "their character is not in the scene" : "their setup did not come through pairing";
                return false;
            }

            if (ended)
            {
                LetGo(actor, rightHand, serial, foot);
                return true;
            }

            var target = toMe ? (LocalName.Length > 0 ? Find(LocalName) : null) : MemberAt(targetIndex, targetId);
            // Their own hand on their own body is as good as any: their Entwine let it.
            if (target == null)
            {
                why = toMe ? "your own character is not in the scene" : "the one it is done to is not in the scene";
                return false;
            }

            if (!toMe && (target.Runtime.IsLocal || target.Source != SetupSource.Pair || !target.Runtime.Setup.Watched))
            {
                why = "the one it is done to does not let pairs see it";
                return false;
            }

            if (toMe && target.Source != SetupSource.Mine)
            {
                why = "your own character does not use your own setup";
                return false;
            }

            var onSelf = ReferenceEquals(target, actor);
            if (onSelf && foot)
            {
                why = "no foot goes on its own body";
                return false;
            }

            string? name = null;
            foreach (var spot in target.Runtime.Spots)
            {
                if (Pairing.PairCrypto.PlaceTag(spot.Setup.Name) == place)
                    name = spot.Setup.Name;
            }

            // Their own hand at a place that is open to nobody else: that did not come with their setup, and every Entwine has the ready-made ones.
            if (name == null && onSelf && ReadyMade(place) is { } own && actor.Runtime.HasTold(own.Template, own.Name))
                name = own.Name;
            if (name == null)
            {
                why = "no such place here; the two setups may not be the same yet";
                return false;
            }

            static float Tame(float value, float most) => float.IsFinite(value) ? Math.Clamp(value, -most, most) : 0f;
            pull = new System.Numerics.Vector3(Tame(pull.X, Gesture.PullMost), Tame(pull.Y, Gesture.PullMost), Tame(pull.Z, Gesture.PullMost));
            on = new System.Numerics.Vector2(Tame(on.X, LinkEngine.OnMost), Tame(on.Y, LinkEngine.OnMost));
            way = new System.Numerics.Vector2(Tame(way.X, 1f), Tame(way.Y, 1f));
            strength = float.IsFinite(strength) ? Math.Clamp(strength, 0f, 1f) : 0f;
            strokes = Math.Clamp(strokes, 0, LinkEngine.PetStrokesMost);

            // Let go of here while it is still there on their own screen: they were not drawn for a moment, it was out of reach in a quick drag, adult content was off for a while. It goes back.
            if (kind == ActKind.Hold && onSelf && HandOf(actor, rightHand, foot) is { Act: null, FreeFor: >= LinkEngine.GoesBackAfter } free && free.ActSerial == serial)
                free.ActSerial = int.MinValue;

            if (kind == ActKind.Hold && HandOf(actor, rightHand, foot)?.Asked is { Kind: ActKind.Hold } going && going.Serial == serial && ReferenceEquals(going.Target, target.Runtime))
            {
                HoldOn(actor, rightHand, serial, on, pull, name, foot);
                actor.Runtime.ToldEnds();
                return true;
            }

            var asked = AskAct(actor, rightHand, target, name, kind, serial, on, strength, way, pull, strokes, foot, told: true);
            actor.Runtime.ToldEnds();
            if (asked)
                return true;

            why = "their character has no such hand here";
            return false;
        }
    }

    /// <summary> Works out the skin of a character in the scene as far as another one's hand may be on it, to take hold or to pet, from the places as the engine last read them. </summary>
    public void BuildSkin(SceneMember actor, SceneMember target, bool hold, SkinMap into) => engine.BuildSkin(actor.Runtime, target.Runtime, hold, into);

    /// <summary> Names the body whose real skin the marks on screen ask about after the next step, or none. </summary>
    public void MarkSkinOf(SceneMember? body) => engine.MarkBody = body?.Runtime;

    /// <summary> Moves a point of a place onto the body's real skin as the last step left it, and turns its facing to the skin's; false with no skin to ask. </summary>
    public bool MarkOnSkin(Member target, SpotState? spot, HandState hand, System.Numerics.Vector3 point, ref System.Numerics.Vector3 normal, out System.Numerics.Vector3 onSkin)
        => engine.MarkOnSkin(target, spot, hand, point, ref normal, out onSkin);

    /// <summary> Moves the points of a mark's edge onto that skin, each as far as <paramref name="most"/> metres at the most. </summary>
    public void MarkEdge(Member target, SpotState? spot, HandState hand, Span<System.Numerics.Vector3> points, float most)
        => engine.MarkEdge(target, spot, hand, points, most);

    /// <summary> Ends whatever other players' plugins asked of their characters' hands, as when pairing or grabbing is switched off: with nobody left to say so, nothing goes on. </summary>
    public void ForgetRemoteActs()
    {
        lock (Gate)
        {
            foreach (var member in scene)
            {
                if (!member.Runtime.Played)
                    LetGoAll(member);
            }
        }
    }

    /// <summary> The scene character that is this one in the game's memory, if it is in the scene. </summary>
    private SceneMember? MemberAt(int objectIndex, ulong gameObjectId)
    {
        foreach (var member in scene)
        {
            if (member.Slot.IsSet && member.Slot.ObjectIndex == objectIndex && member.Slot.GameObjectId == gameObjectId)
                return member;
        }

        return null;
    }

    /// <summary> Asks one of a character's two hands for a pet or a hold on a place of another character in the scene, by the place's name; on its own body where it may, or where its player's own Entwine
    /// says so (<paramref name="told"/>). </summary>
    public bool AskAct(SceneMember actor, bool rightHand, SceneMember target, string place, ActKind kind, int serial,
        System.Numerics.Vector2 on, float strength, System.Numerics.Vector2 way, System.Numerics.Vector3 pull, int strokes = 0, bool foot = false, bool told = false)
    {
        lock (Gate)
        {
            if (!scene.Contains(actor) || !scene.Contains(target) || (ReferenceEquals(actor, target) && !told && !MaySelfOf(actor)))
                return false;

            var hand = HandOf(actor, rightHand, foot);
            SpotState? spot = null;
            foreach (var candidate in target.Runtime.Spots)
            {
                if (string.Equals(candidate.Setup.Name, place, StringComparison.Ordinal))
                    spot = candidate;
            }

            if (hand == null || spot == null)
                return false;

            hand.Asked = new ActAsk { Serial = serial, Kind = ActKinds.Played(kind), Target = target.Runtime, Spot = spot, On = on, Strength = strength, Way = way, Pull = pull, Strokes = strokes };
            return true;
        }
    }

    /// <summary> Says a hold is still wanted, where on the skin the hand is to be now, and where it pulls. </summary>
    public void HoldOn(SceneMember actor, bool rightHand, int serial, System.Numerics.Vector2 on, System.Numerics.Vector3 pull, string? place = null, bool foot = false)
    {
        lock (Gate)
        {
            if (HandOf(actor, rightHand, foot)?.Asked is not { Kind: ActKind.Hold, World: null } ask || ask.Serial != serial)
                return;

            ask.Quiet = 0f;
            if (place != null && !string.Equals(ask.Spot.Setup.Name, place, StringComparison.Ordinal))
            {
                SpotState? moved = null;
                foreach (var candidate in ask.Target.Spots)
                {
                    if (string.Equals(candidate.Setup.Name, place, StringComparison.Ordinal))
                        moved = candidate;
                }

                if (moved == null)
                    return;

                ask.Spot = moved;
            }

            (ask.On, ask.Pull) = (on, pull);
        }
    }

    /// <summary> Asks a hand or foot of the user's own, or of a companion of theirs, to be put on a thing in the world, or to stay there: the place as the mouse found it, or as a hold that stays kept it. </summary>
    public bool AskThing(SceneMember actor, bool rightHand, bool foot, int serial, WorldPlace place)
    {
        lock (Gate)
        {
            if (!scene.Contains(actor) || !actor.Runtime.Played || !place.IsFinite || HandOf(actor, rightHand, foot) is not { } hand)
                return false;

            // One that stays is asked for every frame: the same ask goes on.
            if (hand.Asked is { Kind: ActKind.Hold, World: not null, Told: null } ask && ask.Serial == serial)
                (ask.Quiet, ask.World) = (0f, place);
            else
                hand.Asked = new ActAsk { Serial = serial, Kind = ActKind.Hold, Target = engine.Things, Spot = engine.Thing, World = place, Strength = 1f };
            return true;
        }
    }

    /// <summary> Says a hold on a thing is still wanted, and where on the thing the limb is to be now. </summary>
    public void HoldOnThing(SceneMember actor, bool rightHand, bool foot, int serial, WorldPlace place)
    {
        lock (Gate)
        {
            if (HandOf(actor, rightHand, foot)?.Asked is { Kind: ActKind.Hold, World: not null } ask && ask.Serial == serial && place.IsFinite)
                (ask.Quiet, ask.World) = (0f, place);
        }
    }

    /// <summary> What a pair's plugin says that pair's hand or foot is on a thing, said anew every frame: where, in their body's own terms, put in the world
    /// from where their character stands as this screen has it. <paramref name="ended"/>: the engine let go of this serial, so a new one may try again. </summary>
    public bool ThingFrom(int actorIndex, ulong actorId, bool rightHand, bool foot, int serial, System.Numerics.Vector3 point, System.Numerics.Vector3 normal,
        System.Numerics.Vector3 along, out bool ended, out string why)
    {
        (ended, why) = (false, string.Empty);
        lock (Gate)
        {
            var actor = MemberAt(actorIndex, actorId);
            if (actor == null || actor.Runtime.IsLocal || Links.Find(actorIndex, actorId, actor.Name) == null)
            {
                why = actor == null ? "their character is not in the scene" : "their setup did not come through pairing";
                return false;
            }

            if (actor.PosedAway)
            {
                why = "their copy in GPose stands somewhere else";
                return false;
            }

            if (HandOf(actor, rightHand, foot) is not { } hand)
            {
                why = "their character has no such hand here";
                return false;
            }

            if (LinkEngine.ThingWaits(hand, serial))
                return true;

            // Let go here (not drawn, an emote): this serial is never begun again, so whoever asks tries a new one.
            ended = hand.ActSerial == serial && hand.Act == null;
            var told = (point, normal, along);

            // The same word again, as nearly always: nothing to work out.
            if (!ended && hand.Asked is { Kind: ActKind.Hold, Told: { } before } same && same.Serial == serial && before == told)
            {
                same.Quiet = 0f;
                return true;
            }

            var near = WorldPlace.FromOwn(System.Numerics.Vector3.Zero, System.Numerics.Quaternion.Identity, point, normal, along);
            if (ended || !near.IsFinite)
            {
                why = ended ? string.Empty : "the place is no number";
                return ended;
            }

            // Put in the world by the engine in its step, from where their body stands then.
            if (hand.Asked is { Kind: ActKind.Hold, Told: not null } ask && ask.Serial == serial)
            {
                (ask.Quiet, ask.Told) = (0f, told);
                return true;
            }

            var next = new ActAsk { Serial = serial, Kind = ActKind.Hold, Target = engine.Things, Spot = engine.Thing, Told = told, World = near, Strength = 1f };
            if (hand.Asked is { Kind: ActKind.Hold, Told: { } word } last && word == told)
                next.HeardAs(last);
            hand.Asked = next;
            return true;
        }
    }

    /// <summary> A pair's hand or foot on a thing is over: their plugin no longer says so, or they are out of sight. </summary>
    public void ThingOver(int actorIndex, ulong actorId, bool rightHand, bool foot, int serial)
    {
        lock (Gate)
        {
            if (MemberAt(actorIndex, actorId) is { } actor && !actor.Runtime.IsLocal)
                LetGo(actor, rightHand, serial, foot);
        }
    }

    /// <summary> Ends a hold: the hand lets go and comes back. </summary>
    public void LetGo(SceneMember actor, bool rightHand, int? serial = null, bool foot = false)
    {
        lock (Gate)
        {
            if (HandOf(actor, rightHand, foot) is { Asked: { } ask } hand && (serial == null || ask.Serial == serial))
                hand.Asked = null;
        }
    }

    /// <summary> Ends everything a character's hands are asked for, as when what asked for it is switched off. </summary>
    public void LetGoAll(SceneMember actor)
    {
        lock (Gate)
        {
            foreach (var hand in actor.Runtime.Limbs)
                hand.Asked = null;
        }
    }

    /// <summary> One of the game's own two hands of a scene character, or one of its feet, if it has it. </summary>
    private static HandState? HandOf(SceneMember actor, bool rightHand, bool foot = false)
    {
        foreach (var hand in foot ? actor.Runtime.Feet : actor.Runtime.Hands)
        {
            if ((foot ? hand.Foot : hand.Standard) && hand.IsRight == rightHand)
                return hand;
        }

        return null;
    }

    private PoseEditor? EditorFor(GameObject* actor)
    {
        if (actor == null)
            return null;

        int index = actor->ObjectIndex;
        var id = actor->GetGameObjectId().Id;
        if (editors.TryGetValue(index, out var existing) && existing.GameObjectId == id)
            return existing.Ready ? existing : null;

        var skeleton = PoseEditor.FindSkeleton(actor);
        if (skeleton == null)
            return null;

        var editor = new PoseEditor(index, id);
        editors[index] = editor;
        return editor.Begin(skeleton) ? editor : null;
    }
}
