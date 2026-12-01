using System;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game.Object;

namespace Entwine.Bones;

/// <summary> One picked character and the bone tracked on it. </summary>
internal sealed unsafe class ActorSlot
{
    // GPose puts its copies of the characters in this part of the object table.
    private const int GPoseFirst = 200;
    private const int GPoseLast = 448;

    public readonly BoneSlot Bone = new();

    public bool IsSet { get; private set; }
    public int ObjectIndex { get; private set; }
    public ulong GameObjectId { get; private set; }
    public string Name { get; private set; } = string.Empty;

    /// <summary> Index of the object actually read last time; differs from <see cref="ObjectIndex"/> for a GPose copy. </summary>
    public int ResolvedIndex { get; private set; } = -1;

    private int gposeCopyIndex = -1;

    public void Set(IGameObject actor)
    {
        IsSet = true;
        ObjectIndex = actor.ObjectIndex;
        GameObjectId = actor.GameObjectId;
        Name = actor.Name.TextValue;
        gposeCopyIndex = -1;
        ResolvedIndex = -1;
        Bone.Invalidate();
    }

    public void Clear()
    {
        IsSet = false;
        Name = string.Empty;
        gposeCopyIndex = -1;
        ResolvedIndex = -1;
        Bone.Invalidate();
    }

    public BoneSample Read(bool inGPose)
    {
        var actor = Resolve(inGPose, out var status);
        if (actor == null)
            return new BoneSample { Status = status };

        return Bone.Read(actor);
    }

    /// <summary> The picked object as it exists right now, or null. Never keeps a pointer between frames. </summary>
    public GameObject* Resolve(bool inGPose, out BoneStatus status)
    {
        status = BoneStatus.NoCharacter;
        ResolvedIndex = -1;
        if (!IsSet)
            return null;

        var manager = GameObjectManager.Instance();
        if (manager == null)
            return null;

        var objects = manager->Objects.IndexSorted;
        if (ObjectIndex < 0 || ObjectIndex >= objects.Length)
            return null;

        var actor = objects[ObjectIndex].Value;
        if (actor == null || actor->GetGameObjectId().Id != GameObjectId)
        {
            status = BoneStatus.CharacterGone;
            return null;
        }

        ResolvedIndex = ObjectIndex;

        // In GPose the camera shows copies of the characters. A pick made outside GPose follows its copy.
        if (inGPose && ObjectIndex < GPoseFirst)
        {
            var copy = FindGPoseCopy(manager, actor);
            if (copy != null)
            {
                ResolvedIndex = copy->ObjectIndex;
                actor = copy;
            }
        }

        status = BoneStatus.Ok;
        return actor;
    }

    private GameObject* FindGPoseCopy(GameObjectManager* manager, GameObject* original)
    {
        var objects = manager->Objects.IndexSorted;
        var name = original->Name;
        if (name.Length == 0 || name[0] == 0)
            return null;

        if (gposeCopyIndex >= GPoseFirst && gposeCopyIndex < objects.Length)
        {
            var cached = objects[gposeCopyIndex].Value;
            if (cached != null && cached->DrawObject != null && cached->Name.SequenceEqual(name))
                return cached;
        }

        gposeCopyIndex = -1;
        var last = Math.Min(GPoseLast, objects.Length);
        for (var i = GPoseFirst; i < last; i++)
        {
            var candidate = objects[i].Value;
            if (candidate == null || candidate->DrawObject == null || !candidate->Name.SequenceEqual(name))
                continue;

            gposeCopyIndex = i;
            return candidate;
        }

        return null;
    }
}
