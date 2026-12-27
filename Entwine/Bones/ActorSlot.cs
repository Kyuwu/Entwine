using System;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game.Object;

namespace Entwine.Bones;

/// <summary> One picked character and the bone tracked on it. </summary>
internal sealed unsafe class ActorSlot
{
    internal const int GPoseFirst = 200;
    internal const int GPoseEnd = 448;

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

    /// <summary> The same for somebody known only by their place in the game's object table and their id. </summary>
    public void Set(int objectIndex, ulong gameObjectId)
    {
        IsSet = true;
        ObjectIndex = objectIndex;
        GameObjectId = gameObjectId;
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

    /// <summary> The picked object as it exists right now, or null. </summary>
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
            if (cached != null && cached->DrawObject != null && SameName(cached->Name, name))
                return cached;
        }

        gposeCopyIndex = -1;
        var end = Math.Min(GPoseEnd, objects.Length);
        for (var i = GPoseFirst; i < end; i++)
        {
            var candidate = objects[i].Value;
            if (candidate == null || candidate->DrawObject == null || !SameName(candidate->Name, name))
                continue;

            gposeCopyIndex = i;
            return candidate;
        }

        return null;
    }

    /// <summary> Two names in the game's fixed buffers are the same up to where each ends: what lies after the end may differ, as it does after a name was written over a longer one. </summary>
    internal static bool SameName(ReadOnlySpan<byte> one, ReadOnlySpan<byte> other)
    {
        var (a, b) = (one.IndexOf((byte)0), other.IndexOf((byte)0));
        return (a < 0 ? one : one[..a]).SequenceEqual(b < 0 ? other : other[..b]);
    }
}
