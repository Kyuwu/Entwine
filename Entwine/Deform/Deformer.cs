using System;
using System.Collections.Generic;
using System.Diagnostics;
using Dalamud.Game.ClientState.Objects.Types;
using Entwine.Bones;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using ObjectType = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType;

namespace Entwine.Deform;

/// <summary> One character in the scene: who it is, where it is right now, and its working state. </summary>
internal sealed class SceneMember
{
    public readonly string Name;
    public readonly ActorSlot Slot = new();
    public readonly Member Runtime;

    /// <summary> Added by party mode, and removed by it when the character leaves the party. </summary>
    public bool FromParty;

    /// <summary> The character is loaded and has a skeleton right now. </summary>
    public bool Present;

    public SceneMember(string name, CharacterSetup setup)
    {
        Name = name;
        Runtime = new Member(setup, name);
    }
}

/// <summary>
/// Connects the link engine to the game: keeps the list of characters in the scene, finds them each frame, and
/// runs the engine inside the render hook, after every other pose edit of the frame.
/// </summary>
internal sealed unsafe class Deformer
{
    public const int MaxMembers = 8;

    private readonly Plugin plugin;
    private readonly LinkEngine engine = new();

    // One editor per character touched, keyed by object table index.
    private readonly Dictionary<int, PoseEditor> editors = new();
    private readonly List<int> scratch = new();
    private readonly List<Member> stepping = new();
    private readonly HashSet<PoseEditor> used = new();
    private readonly HashSet<int> keptPoseNoted = new();

    private readonly List<SceneMember> scene = new();

    // Party members the user took out of the scene by hand. Party mode leaves them out until they are added
    // again by hand, party mode is switched off, or they leave the party.
    private readonly HashSet<string> leftOut = new(StringComparer.Ordinal);
    private long lastTicks;
    private long lastMaintain;

    /// <summary> Guards the scene and everything the engine works on. The window takes it while it draws them. </summary>
    public object Gate { get; } = new();

    public IReadOnlyList<SceneMember> Scene => scene;

    public IReadOnlyCollection<string> LeftOutOfParty => leftOut;

    public void BringBackParty()
    {
        lock (Gate)
        {
            leftOut.Clear();
            lastMaintain = 0;
        }
    }

    /// <summary> Runs the back-and-forth test motion. Not saved: it never starts by itself. </summary>
    public bool TestRunning { get; set; }

    public SceneMember? TestMover { get; set; }

    public string TestStatus => engine.TestStatus;

    /// <summary> Set when the deformer hit an error and switched itself off. </summary>
    public string? Fault { get; private set; }

    public Deformer(Plugin plugin)
    {
        this.plugin = plugin;
        engine.Note = FileLog.Write;

        foreach (var name in plugin.Configuration.SceneNames ?? [])
        {
            if (!string.IsNullOrWhiteSpace(name) && scene.Count < MaxMembers && Find(name) == null)
                scene.Add(new SceneMember(name, plugin.Configuration.SetupFor(name)));
        }
    }

    // ---- the scene ----

    public SceneMember? Find(string name)
    {
        foreach (var member in scene)
        {
            if (string.Equals(member.Name, name, StringComparison.Ordinal))
                return member;
        }

        return null;
    }

    /// <summary> Adds a character, or returns the entry it already has. Null when the scene is full. </summary>
    public SceneMember? Add(IGameObject actor, bool fromParty = false)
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

                member = new SceneMember(name, plugin.Configuration.SetupFor(name)) { FromParty = fromParty };
                scene.Add(member);
                FileLog.Write($"scene: added {name} (object #{actor.ObjectIndex}{(fromParty ? ", from the party" : string.Empty)})");
            }
            else if (!fromParty)
            {
                member.FromParty = false;
            }

            if (!fromParty)
                leftOut.Remove(name);

            member.Slot.Set(actor);
            member.Present = true;
            RememberScene();
            return member;
        }
    }

    /// <param name="byUser"> The user pressed Remove; a party member then stays out instead of being added right back. </param>
    public void Remove(SceneMember member, bool byUser = false)
    {
        lock (Gate)
        {
            if (!scene.Remove(member))
                return;

            if (byUser && member.FromParty)
                leftOut.Add(member.Name);

            if (ReferenceEquals(TestMover, member))
            {
                TestMover = null;
                TestRunning = false;
            }

            FileLog.Write($"scene: removed {member.Name}");
            RememberScene();
        }
    }

    private void RememberScene()
    {
        var names = new List<string>();
        foreach (var member in scene)
        {
            if (!member.FromParty)
                names.Add(member.Name);
        }

        plugin.Configuration.SceneNames = names;
        plugin.Configuration.Save();
    }

    /// <summary> Reads a scene character's whole skeleton for display. False when the character is not here. </summary>
    public bool ReadSkeleton(SceneMember member, SkeletonView view)
    {
        lock (Gate)
            return view.Refresh(member.Slot.Resolve(Plugin.ClientState.IsGPosing, out _));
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

    /// <summary>
    /// Housekeeping about once a second, on the game's main thread: finds scene characters that were away, and
    /// keeps the scene in step with the party when party mode is on.
    /// </summary>
    public void Maintain()
    {
        var now = Environment.TickCount64;
        if (now - lastMaintain < 1000)
            return;

        lastMaintain = now;
        var inGPose = Plugin.ClientState.IsGPosing;

        lock (Gate)
        {
            foreach (var member in scene)
            {
                var actor = member.Slot.Resolve(inGPose, out _);
                if (actor == null)
                {
                    // Gone or never seen this session: look for a character with the remembered name.
                    var found = FindByName(member.Name);
                    if (found != null)
                    {
                        member.Slot.Set(found);
                        actor = member.Slot.Resolve(inGPose, out _);
                        FileLog.Write($"scene: found {member.Name} again (object #{found.ObjectIndex})");
                    }
                }

                member.Present = actor != null && HasCharacterModel(actor);
            }

            SyncParty();
        }
    }

    private void SyncParty()
    {
        var partyMode = plugin.Configuration.PartyMode;
        var party = Plugin.Party;
        var names = new HashSet<string>(StringComparer.Ordinal);

        if (partyMode)
        {
            for (var i = 0; i < party.Length; i++)
            {
                var partyMember = party[i];
                if (partyMember == null)
                    continue;

                var name = partyMember.Name.TextValue;
                if (string.IsNullOrWhiteSpace(name))
                    continue;

                names.Add(name);
                if (leftOut.Contains(name))
                    continue;

                // Only characters that are actually here can be added; the others are picked up when they arrive.
                var actor = partyMember.GameObject;
                if (actor != null && Find(name) == null && scene.Count < MaxMembers && HasCharacterModel((GameObject*)actor.Address))
                    Add(actor, fromParty: true);
            }
        }

        // Someone who left the party, or party mode going off, ends their being left out.
        leftOut.RemoveWhere(name => !names.Contains(name));

        for (var i = scene.Count - 1; i >= 0; i--)
        {
            var member = scene[i];
            if (member.FromParty && !names.Contains(member.Name))
                Remove(member);
        }
    }

    private static IGameObject? FindByName(string name)
    {
        IGameObject? copy = null;
        foreach (var actor in Plugin.ObjectTable)
        {
            if (!HasCharacterModel((GameObject*)actor.Address) || actor.Name.TextValue != name)
                continue;

            // The character itself rather than its GPose copy: the copy is followed automatically while in GPose.
            if (actor.ObjectIndex < 200)
                return actor;

            copy ??= actor;
        }

        return copy;
    }

    private static bool HasCharacterModel(GameObject* actor)
    {
        if (actor == null)
            return false;

        var draw = actor->DrawObject;
        return draw != null && draw->GetObjectType() == ObjectType.CharacterBase;
    }

    // ---- the frame ----

    /// <summary> Called from the render hook. Never lets an error reach the game. </summary>
    public void Run()
    {
        if (Fault != null)
            return;

        try
        {
            lock (Gate)
                RunLocked();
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
            }
        }
    }

    private void RunLocked()
    {
        var config = plugin.Configuration;

        var now = Stopwatch.GetTimestamp();
        var dt = lastTicks == 0 ? 0f : (float)Math.Clamp((now - lastTicks) / (double)Stopwatch.Frequency, 0.0, 0.1);
        lastTicks = now;

        // Start of frame: every character touched before gets its kept pose undone, if it was kept.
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
        if (!enabled && !engine.HasWeight)
        {
            // Fully off: nothing is read or written beyond the undo above.
            Finish();
            return;
        }

        var inGPose = Plugin.ClientState.IsGPosing;
        stepping.Clear();
        foreach (var member in scene)
        {
            var editor = EditorFor(member.Slot.Resolve(inGPose, out _));

            // Two entries that turn out to be the same character share nothing: the second one sits out.
            if (editor != null && !used.Add(editor))
                editor = null;

            member.Runtime.Editor = editor;
            member.Runtime.Label = member.Name;
            member.Present = editor != null;
            stepping.Add(member.Runtime);
        }

        var test = new TestMotion
        {
            Active = TestRunning && TestMover != null,
            Mover = TestMover?.Runtime,
            Bone = config.TestBone,
            Amplitude = config.TestAmplitude,
            Period = config.TestPeriod,
        };

        engine.Step(stepping, enabled, config.BlendTime, test, dt, config.HandsEnabled);
        Finish();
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

    private PoseEditor? EditorFor(GameObject* actor)
    {
        if (actor == null)
            return null;

        int index = actor->ObjectIndex;
        var id = actor->GetGameObjectId().Id;
        if (editors.TryGetValue(index, out var existing) && existing.GameObjectId == id)
            return existing.Ready ? existing : null;

        var editor = new PoseEditor(index, id);
        editors[index] = editor;
        return editor.Begin(actor) ? editor : null;
    }
}
