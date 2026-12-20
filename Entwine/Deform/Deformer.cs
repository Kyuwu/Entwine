using System;
using System.Collections.Generic;
using System.Diagnostics;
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
}

/// <summary> One character in the scene: who it is, where it is right now, and its working state. </summary>
internal sealed class SceneMember
{
    public readonly string Name;
    public readonly ActorSlot Slot = new();
    public readonly Member Runtime;

    /// <summary> Added by party mode, and removed by it when the character leaves the party. </summary>
    public bool FromParty;

    /// <summary> In the user's party right now, however it came into the scene. </summary>
    public bool InParty;

    /// <summary> Added because of a setup a pair sent, and removed when that setup goes. Also set for the user's own character. </summary>
    public bool FromPairs;

    /// <summary> One of the user's own companions (see Companions.CompanionService): a character made on this computer. </summary>
    public bool FromCompanion;

    /// <summary> Added by the plugin rather than by the user. </summary>
    public bool Automatic => FromParty || FromPairs || FromCompanion;

    /// <summary> The character is loaded and has a skeleton right now. </summary>
    public bool Present;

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

    /// <summary> Its loop is over as its mode says (from a loop to Normal), while <see cref="Looping"/> still holds it a moment; and that loop's name, and whether its mode was a loop's last frame. </summary>
    public bool LoopEnded;
    public string EndedLoop = string.Empty;
    public bool LoopModeWas;

    /// <summary> Whether it walks or runs this frame, as where the game has it shows (see <see cref="MoveWatch"/>): an animation speed of Entwine's never slows it then. </summary>
    public readonly MoveWatch Moves = new();
    public bool Moving;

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

    private string CurrentLocalCode() => EncodeLocal();

    private string EncodeLocal()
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
        return ShareCode.EncodeForPairs(setup, plugin.Configuration.AdultContent && !noAdult, plugin.Configuration.IntimateMode, Cum.CumService.Share(plugin.Configuration));
    }

    /// <summary> The setups that came from the people the user paired with in Entwine itself. </summary>
    public PairSetups Links { get; } = new();

    /// <summary> The user's setup as a code for the people they paired with in Entwine itself, or nothing while nobody is logged in. </summary>
    public string LocalCodeForLinks()
    {
        lock (Gate)
            return EncodeLocal();
    }

    /// <summary> Takes the setup one of the user's own pairs sent for the character at this index. </summary>
    public bool ReceiveFromLink(int objectIndex, string? code, out string problem)
    {
        lock (Gate)
        {
            var now = Environment.TickCount64;
            var ok = Links.Set(objectIndex, code, now, out problem);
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
            var received = Links.Find(member.Slot.ObjectIndex, id, member.Name) ?? Pairs.Find(member.Slot.ObjectIndex, id, member.Name);
            member.Received = received;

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
            else if (received != null && !(config.DebugSetups && config.PrefersOwn(member.Name)))
            {
                setup = received.Setup;
                member.Source = SetupSource.Pair;
            }
            else if (config.DebugSetups)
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

    /// <summary> When the engine last worked out a frame, in milliseconds of <see cref="Environment.TickCount64"/>; zero after everything was released. </summary>
    public long LastStepAt { get; private set; }

    /// <summary> True when these two may link as far as the user's choice of who goes: as the engine judged it last frame. </summary>
    public bool MayLink(SceneMember a, SceneMember b) => engine.MayLink(a.Runtime, b.Runtime);

    /// <summary> When each stroke of the plug that is in reaches its deepest point: a plap. </summary>
    private readonly Sound.SoundDirector director = new();
    private readonly List<Sound.SoundLayer> layersNow = new();

    /// <summary> For the offline checks: how many layered sounds were asked for since the plugin started. </summary>
    internal int LayersAsked;

    /// <summary> Where the opening in use is, for where its sounds come from; kept for the sound of coming out. </summary>
    private System.Numerics.Vector3? soundAt;
    private readonly Sound.MoanBeat moans = new();

    /// <summary> Which pulses of a climax reached the tip since the last intimate step. </summary>
    private readonly PulseCues pulseCues = new();

    /// <summary> How many sounds were asked for, by kind, for the checks. </summary>
    internal readonly int[] SoundsAsked = new int[Enum.GetValues<Sound.SoundKind>().Length];

    public Deformer(Plugin plugin)
    {
        this.plugin = plugin;
        engine.Note = FileLog.Write;
        plugin.Configuration.Saved += () => localDirty = true;
        isDrawn = body => SceneOf(body) is { Present: true };
        isLooping = body => SceneOf(body) is { Looping: true };

        foreach (var name in plugin.Configuration.SceneNames ?? [])
        {
            if (!string.IsNullOrWhiteSpace(name) && scene.Count < MaxMembers && Find(name) == null)
                scene.Add(new SceneMember(name));
        }
    }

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

                member = new SceneMember(name) { FromParty = origin == Origin.Party, FromPairs = origin is Origin.Pairs or Origin.Own, FromCompanion = origin == Origin.Companion };
                scene.Add(member);
                var why = origin switch { Origin.Party => ", from the party", Origin.Pairs => ", through a pair's setup", Origin.Companion => ", your companion", Origin.Own => ", your own character", _ => string.Empty };
                FileLog.Write($"scene: added {name} (object #{actor.ObjectIndex}{why})");
            }
            else if (origin == Origin.ByHand)
            {
                member.FromParty = false;
                member.FromPairs = false;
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

            if (byUser && member.Automatic && !member.FromCompanion && leftOut.Add(member.Name))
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

    /// <summary> For the offline preview: the skeleton (a Skeleton*, or zero) of the user's own character while it is not in the scene, and whether it is drawn as a Lalafell. </summary>
    internal Func<(nint Skeleton, bool Small)>? OwnSource = null;

    /// <summary> Reads the user's own character's skeleton while it is not in the scene, for Body; false with nobody logged in or no body drawn yet. <paramref name="small"/>: drawn as a Lalafell. </summary>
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
        if (LocalName.Length > 0 && config.Enabled)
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
                    if (!received.Settled || string.IsNullOrWhiteSpace(received.Name) || !wantedByPairs.Add(received.Name))
                        continue;

                    var actor = Plugin.ObjectTable[received.ObjectIndex];
                    if (actor != null)
                        nearby.Add((local != null ? System.Numerics.Vector3.DistanceSquared(actor.Position, local.Position) : 0f, actor, received.Name));
                }
            }

            nearby.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
            foreach (var (_, actor, name) in nearby)
                Join(actor, name, Origin.Pairs);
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

    /// <summary> Called from the render hook. </summary>
    public void Run()
    {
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
            Fault = $"{e.GetType().Name}: {e.Message}";
            Plugin.Log.Error(e, "Entwine stopped changing bones after an error.");
            FileLog.Write($"ERROR, bone changes stopped: {e}");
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
            var manager = GameObjectManager.Instance();
            foreach (var editor in editors.Values)
            {
                editor.Begin(Lookup(manager, editor));
                editor.End();
            }

            editors.Clear();
            engine.Reset();
            foreach (var member in scene)
            {
                member.Runtime.Editor = null;
                member.Runtime.Plugs.Clear();
                member.Runtime.Sockets.Clear();
                member.Runtime.Hands.Clear();

                member.Runtime.Spots.Clear();
                member.Runtime.HugWanted = member.Runtime.HugPartner = null;
                member.Runtime.HugWeight = member.Runtime.HugVelocity = 0f;
                member.Runtime.HugIn = member.Runtime.HugInVelocity = member.Runtime.HugOver = member.Runtime.HugOverVelocity = 0f;
                member.Runtime.HugDoubt = 0f;
                member.Runtime.HugHold = 1f;
                member.Runtime.HugHoldVelocity = 0f;
                member.Runtime.HugWhy = null;
                member.Runtime.Emoting = member.Runtime.InEmote = false;
                member.Runtime.Gaze.Reset();

                member.Runtime.Give.Clear();
                member.Runtime.ActTimes.Clear();
                member.Runtime.GrabbedLevel = member.Runtime.PetPulse = member.Runtime.PetPeak = member.Runtime.Sensitive = 0f;
                member.Runtime.GiveMoved = false;
                member.Runtime.Lean = member.Runtime.LeanVelocity = member.Runtime.LeanWanted = member.Runtime.Rock = member.Runtime.RockWanted = member.Runtime.LeanNeck = System.Numerics.Vector3.Zero;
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
                member.Moving = false;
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

        var enabled = config.Enabled;
        used.Clear();
        if (!enabled && !engine.HasWeight && plugin.Tools is not { LineUpShowing: true })
        {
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
        foreach (var member in scene)
        {
            var actor = member.Slot.Resolve(inGPose, out _);
            var editor = EditorFor(actor);

            if (editor != null && !used.Add(editor))
                editor = null;

            WatchEmote(member, editor != null ? actor : null, dt);
            member.Address = editor != null ? (nint)actor : 0;

            if (editor != null)
            {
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
            member.Runtime.Label = member.Name;
            member.Runtime.IsLocal = LocalName.Length > 0 && member.Name == LocalName;
            var posed = inGPose && member.Slot.ObjectIndex >= ActorSlot.GPoseFirst;
            member.Runtime.Kin = member.FromCompanion || posed || member.Received != null || member.Source == SetupSource.Pair ? Kin.Pair : member.InParty ? Kin.Party : Kin.Other;
            member.Present = editor != null;
            member.Hidden = editor != null && NotDrawn(actor, member.Runtime.IsLocal);
            stepping.Add(member.Runtime);
        }

        engine.LinkWith = config.LinkWith;
        engine.AllowAdult = config.AdultContent;
        engine.AllowActs = true;
        engine.AllowSelfActs = config.ActsOnSelf;
        engine.KeepToRealSkin = !config.LegacyTouch;
        engine.Feel = config.TouchFeel;
        engine.KeepsGoing = config.KeepsGoing;
        engine.MouthFaces = config.AdultContent && config.IntimateMode;
        engine.WantRims = config.AdultContent && config.ShowGuides && config.GuideOpening;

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
        LastStepAt = Environment.TickCount64;

        for (var i = marks.Count - 1; i >= 0; i--)
        {
            if (LastStepAt - marks[i].At > 500)
                marks.RemoveAt(i);
        }

        foreach (var landed in engine.Landed)
        {
            marks.Add(new Mark(landed.World, landed.Strength, LastStepAt));
            if (landed.Kind == ActKind.Tap && Petted.Count < 32)
                Petted.Enqueue(landed.Target.Label);
        }

        TellActs();
        ChooseWholeSkins(config);

        // Cum, once the bodies are where they end up this frame: its shots and what it holds, then the stand-ins that draw it.
        plugin.Cum?.Step(dt, scene);
        plugin.StandIns?.Render();

        Finish();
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
            var adultPair = !body.IsLocal && !member.FromCompanion && (member.Received != null || member.Source == SetupSource.Pair) && body.Setup.Adult;
            if (!config.LegacyTouch || Cum.CumConsent.MayEverTake(body.IsLocal, member.FromCompanion, adultPair, body.CumPartner, body.NoAdult))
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

    /// <summary> A scene character as whoever sets the animations' speed is told of it. </summary>
    private static PaceTarget TargetOf(SceneMember? member)
        => member == null
            ? PaceTarget.None
            : new PaceTarget(member.Address, member.Slot.IsSet ? member.Slot.ObjectIndex : -1, member.Slot.IsSet ? member.Slot.GameObjectId : 0, member.Looping, member.Runtime.Emoting, member.FromCompanion, member.Moving, member.LoopEnded);

    /// <summary> How long what a companion's steering said holds, in milliseconds: after that it is watched as any character is. </summary>
    private const long SteerFresh = 500;

    /// <summary> Who walks or runs this frame, from where the game has each scene character; a companion Entwine moves, from its steering. </summary>
    private void WatchMoves(float dt)
    {
        var now = Environment.TickCount64;
        foreach (var member in scene)
        {
            if (now - System.Threading.Volatile.Read(ref member.SteerSaidAt) < SteerFresh)
            {
                member.Moves.Reset();
                member.Moving = member.SteerWalks;
            }
            else
            {
                member.Moving = member.Moves.Step(GamePlaceOf(member), dt);
            }
        }
    }

    /// <summary> True while a plug of either body is still in a socket of the other, at any depth, and not on its way out. </summary>
    private static bool Joined(Member? a, Member? b)
    {
        if (a == null || b == null)
            return false;

        foreach (var plug in a.Plugs)
        {
            if (ReferenceEquals(plug.Target?.Owner, b) && !plug.Leaving)
                return true;
        }

        foreach (var plug in b.Plugs)
        {
            if (ReferenceEquals(plug.Target?.Owner, a) && !plug.Leaving)
                return true;
        }

        return false;
    }

    /// <summary> One frame of intimate mode, with the gate held, before the engine's step. </summary>
    internal void StepIntimate(Configuration config, bool enabled, bool stepped, float dt)
    {
        var service = plugin.Intimate;
        if (service == null)
            return;

        WatchMoves(dt);
        var switches = enabled && stepped && config.AdultContent && config.IntimateMode;
        if (!switches && !service.Busy)
        {
            service.Idle(dt);
            DropPicks();
            return;
        }

        var state = service.State;
        var own = stepped && LocalName.Length > 0 ? Find(LocalName) : null;
        var link = own != null ? LinkEngine.IntimateLinkOf(own.Runtime) : default;
        var seen = IntimateBridge.See(state, own?.Runtime, link, isDrawn, isLooping, switches);

        var was = state.Active;
        state.RockWhenStill = config.RockWhenStill;
        state.Step(seen, link.Gives, service.Clock(), dt);

        var showing = state.Active || state.Shown > 0f;
        foreach (var member in scene)
            member.Runtime.Climax = showing && stepped ? IntimateBridge.BodyFor(state, member.Runtime, own?.Runtime) : default;

        state.Sockets = stepped ? IntimateBridge.SocketsOf(state, own?.Runtime) : default;
        state.BothGive = stepped && state.Active && own != null && state.Partner is Member partner
                         && LinkEngine.GivesInto(own.Runtime, partner) && LinkEngine.GivesInto(partner, own.Runtime);
        picksOut = false;
        foreach (var member in scene)
        {
            var (pick, into) = stepped ? IntimateBridge.PickFor(state, member.Runtime, own?.Runtime) : default;
            (member.Runtime.Pick, member.Runtime.PickIn) = (pick, into);
            picksOut |= pick != SocketPick.None;
        }

        var why = string.Empty;
        if (was && !state.Active)
        {
            why = !enabled || !stepped ? "Entwine is off"
                : !config.AdultContent ? "adult content is off"
                : !config.IntimateMode ? "its switch is off"
                : own == null ? "your character is not in the scene"
                : !seen.Allowed ? "a body that takes no part in adult content"
                : state.Watch.Why;
        }

        var with = SceneOf(state.ShownPartner as Member);
        service.Stepped(was, TargetOf(own), TargetOf(with), with?.Name ?? string.Empty, seen.Loop, why, dt, seen.Allowed && seen.In, Joined(own?.Runtime, state.Partner as Member));
        StepSounds(state, own?.Runtime, link, service.Clock(), dt);
    }

    /// <summary> Intimate mode's sounds for this step, while it is on: a plap each time a stroke of the plug that is in reaches its deepest point (as the bodies go. </summary>
    private void StepSounds(IntimateState state, Member? own, in IntimateLink link, long now, float dt)
    {
        if (!state.Active || own == null)
        {
            director.Rest(dt);
            pulseCues.Reset();
            moans.Reset();
            return;
        }

        var sounds = plugin.Sounds;
        var config = plugin.Configuration;
        (director.WetChoice, director.Weight, director.Gags) = (config.SoundWetness, config.SoundWeight, config.GagSounds);
        director.PlapPack = sounds?.UsesPack(Sound.SoundKind.Plap) == true;
        director.MouthPack = sounds?.UsesPack(Sound.SoundKind.Mouth) == true;
        director.CumPack = sounds?.UsesPack(Sound.SoundKind.Cum) == true;
        layersNow.Clear();

        Span<PulseCue> due = stackalloc PulseCue[8];
        var count = pulseCues.Step(state.Times(now), due);
        for (var k = 0; k < count; k++)
        {
            SoundsAsked[(int)Sound.SoundKind.Cum]++;
            if (!director.Pulse(due[k].Pulse, due[k].Strength, layersNow))
                sounds?.Play(Sound.SoundKind.Cum, due[k].Strength, soundAt);
        }

        var socket = link.Socket;
        var inside = link.In && socket != null;
        if (socket != null)
            soundAt = socket.WorldPos;
        var mouth = socket?.Setup.Template == PartTemplates.Mouth;
        var hard = director.Step(inside, mouth, link.Depth, link.Share, count > 0, dt, layersNow);
        if (hard > 0f)
        {
            var kind = mouth ? Sound.SoundKind.Mouth : Sound.SoundKind.Plap;
            SoundsAsked[(int)kind]++;
            if (!(mouth ? director.MouthPack : director.PlapPack))
                sounds?.Play(kind, hard, soundAt);
        }

        foreach (var layer in layersNow)
        {
            LayersAsked++;
            plugin.Sounds?.PlayLayer(layer, soundAt);
        }

        var moan = moans.Step(hard, count > 0, dt);
        if (moan > 0f)
        {
            SoundsAsked[(int)Sound.SoundKind.Moan]++;
            moans.Played(plugin.Sounds?.Play(Sound.SoundKind.Moan, moan, soundAt) ?? 0f, moan);
        }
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

    /// <summary> Who intimate mode is on with, by name as the scene has it; empty while it is off. </summary>
    private string IntimatePartnerName()
        => plugin.Intimate is { State.Active: true } service ? SceneOf(service.State.Partner as Member)?.Name ?? string.Empty : string.Empty;

    private bool picksOut;

    /// <summary> Intimate mode is not looked at this frame: no body keeps a socket picked in its menu. </summary>
    private void DropPicks()
    {
        if (!picksOut)
            return;

        picksOut = false;
        foreach (var member in scene)
            (member.Runtime.Pick, member.Runtime.PickIn) = (SocketPick.None, null);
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

    /// <summary> True for a body drawn as a Lalafell. </summary>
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
        return human->RaceSexId / 100 is 11 or 12 || human->Customize.Data[0] == 3;
    }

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

    /// <summary> A pet that landed a moment ago: where, how firm, and when (Environment.TickCount64). </summary>
    internal readonly record struct Mark(System.Numerics.Vector3 World, float Strength, long At);

    private readonly List<Mark> marks = new();

    /// <summary> What landed lately, newest last; older than half a second is gone. </summary>
    public IReadOnlyList<Mark> Marks => marks;

    /// <summary> Whom a pet landed on lately, by name, for a companion to react: filled in the render hook, emptied on the game's main thread. </summary>
    public readonly System.Collections.Concurrent.ConcurrentQueue<string> Petted = new();

    /// <summary> Something the user's own hand began: a pet or a hold, on a character in the scene. </summary>
    internal readonly record struct LocalAct(int Serial, bool Right, ActKind Kind, int TargetIndex, ulong TargetId, string Place,
        System.Numerics.Vector2 On, float Strength, System.Numerics.Vector2 Way, System.Numerics.Vector3 Pull, bool FromOwnPlayer, bool Watched, int Strokes, bool Foot = false);

    /// <summary> What the user's own hands do, for whoever tells the pairs: an act as it begins. </summary>
    public Action<LocalAct>? Acted;

    /// <inheritdoc/>
    public Action<int, bool, string, System.Numerics.Vector2, System.Numerics.Vector3>? Held;

    /// <inheritdoc/>
    public Action<int, bool>? Released;

    private readonly List<(bool Right, int Serial)> toldHolds = new();
    private readonly List<(bool Right, int Serial)> nowHolds = new();

    /// <summary> Tells whoever listens what the user's own hands began this frame, and which holds go on or are over. </summary>
    private void TellActs()
    {
        if (Acted == null && Held == null && Released == null)
            return;

        foreach (var (hand, act) in engine.Began)
        {
            if (!LinkEngine.ForPairs(hand, act))
                continue;

            SceneMember? target = null;
            foreach (var member in scene)
            {
                if (ReferenceEquals(member.Runtime, act.Target))
                    target = member;
            }

            if (target == null || !target.Slot.IsSet)
                continue;

            Acted?.Invoke(new LocalAct(act.Serial, hand.IsRight, act.Kind, target.Slot.ObjectIndex, target.Slot.GameObjectId, act.Spot.Setup.Name, act.On, act.Strength, act.Way, act.Pull,
                target.Source == SetupSource.Pair, target.Runtime.Setup.Watched, act.Strokes, hand.Foot));
        }

        nowHolds.Clear();
        foreach (var member in scene)
        {
            if (!member.Runtime.IsLocal)
                continue;

            foreach (var hand in member.Runtime.Limbs)
            {
                if (hand.Act is not { Kind: ActKind.Hold } act || act.Phase == ActPhase.Return || !LinkEngine.ForPairs(hand, act))
                    continue;

                nowHolds.Add((hand.IsRight, act.Serial));
                Held?.Invoke(act.Serial, hand.IsRight, act.Spot.Setup.Name, act.On, act.Pull);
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
            if (target == null || ReferenceEquals(target, actor))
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

            string? name = null;
            foreach (var spot in target.Runtime.Spots)
            {
                if (Pairing.PairCrypto.PlaceTag(spot.Setup.Name) == place)
                    name = spot.Setup.Name;
            }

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

            if (kind == ActKind.Hold && HandOf(actor, rightHand, foot)?.Asked is { Kind: ActKind.Hold } going && going.Serial == serial && ReferenceEquals(going.Target, target.Runtime))
            {
                HoldOn(actor, rightHand, serial, on, pull, name, foot);
                return true;
            }

            if (AskAct(actor, rightHand, target, name, kind, serial, on, strength, way, pull, strokes, foot))
                return true;

            why = "their character has no such hand here";
            return false;
        }
    }

    /// <summary> Works out the skin of a character in the scene as far as another one's hand may be on it, to take hold or to pet, from the places as the engine last read them. </summary>
    public void BuildSkin(SceneMember actor, SceneMember target, bool hold, SkinMap into) => engine.BuildSkin(actor.Runtime, target.Runtime, hold, into);

    /// <summary> The same as far as another one's hand may be put on it to rest: its places that are switched on. </summary>
    public void BuildRestSkin(SceneMember actor, SceneMember target, SkinMap into) => engine.BuildRest(actor.Runtime, target.Runtime, into);

    /// <summary> Ends whatever other players' plugins asked of their characters' hands, as when pairing or grabbing is switched off: with nobody left to say so, nothing goes on. </summary>
    public void ForgetRemoteActs()
    {
        lock (Gate)
        {
            foreach (var member in scene)
            {
                if (!member.Runtime.IsLocal)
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

    /// <summary> Asks one of a character's two hands for a pet or a hold on a place of another character in the scene, by the place's name. </summary>
    public bool AskAct(SceneMember actor, bool rightHand, SceneMember target, string place, ActKind kind, int serial,
        System.Numerics.Vector2 on, float strength, System.Numerics.Vector2 way, System.Numerics.Vector3 pull, int strokes = 0, bool foot = false)
    {
        lock (Gate)
        {
            if (!scene.Contains(actor) || !scene.Contains(target) || (ReferenceEquals(actor, target) && !(actor.Runtime.IsLocal && plugin.Configuration.ActsOnSelf)))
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
            if (HandOf(actor, rightHand, foot)?.Asked is not { Kind: ActKind.Hold } ask || ask.Serial != serial)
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
