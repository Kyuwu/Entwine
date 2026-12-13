using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.Havok.Animation.Rig;
using FFXIVClientStructs.Havok.Common.Base.Math.QsTransform;
using ObjectType = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType;

namespace Entwine.Deform;

internal readonly record struct BoneRef(int Partial, int Index)
{
    public static readonly BoneRef None = new(-1, -1);

    public bool Valid => Partial >= 0 && Index >= 0;
}

/// <summary> Reads and writes the model-space pose of one character for one frame. </summary>
/// <summary> A body's model space as it stood when it was read. </summary>
internal readonly record struct ModelSpace(Vector3 Root, Quaternion Back, Vector3 Scale, float WorldPerModel)
{
    public Vector3 ToModel(Vector3 world) => Vector3.Transform(world - Root, Back) / Scale;
}

internal sealed unsafe class PoseEditor
{
    private const int LivePose = 0;
    private const int MaxPartials = 32;

    private const int MaxCachedNames = 1024;

    public int ObjectIndex { get; }
    public ulong GameObjectId { get; }

    private struct Entry
    {
        public hkQsTransformf Original;
        public hkQsTransformf Written;
        public nint Pose;
        public int Partial, Index;
    }

    private Skeleton* skel;
    private readonly hkaPose*[] poses = new hkaPose*[MaxPartials];
    private int partialCount;

    private Entry[] ledger = new Entry[64];
    private int ledgerCount;
    private readonly int[]?[] ledgerSlots = new int[MaxPartials][];
    private nint ledgerSkeleton;

    private void ClearLedger()
    {
        for (var k = 0; k < ledgerCount; k++)
            ledgerSlots[ledger[k].Partial]![ledger[k].Index] = 0;
        ledgerCount = 0;
    }

    /// <summary> Which entry a bone has, counted from 1, or 0 when it was not written. </summary>
    private int SlotOf(BoneRef bone)
    {
        var slots = ledgerSlots[bone.Partial];
        return slots != null && bone.Index < slots.Length ? slots[bone.Index] : 0;
    }

    /// <summary> The entry for a bone about to be written for the first time since the frame began: what it holds now is what is put back. </summary>
    private int NewSlot(hkaPose* pose, int partial, int index)
    {
        var slots = ledgerSlots[partial];
        if (slots == null || index >= slots.Length)
        {
            var grown = new int[Math.Max(pose->ModelPose.Length, index + 1)];
            slots?.CopyTo(grown, 0);
            ledgerSlots[partial] = slots = grown;
        }

        if (ledgerCount == ledger.Length)
            Array.Resize(ref ledger, ledger.Length * 2);

        ref var entry = ref ledger[ledgerCount];
        entry.Original = pose->ModelPose.Data[index];
        (entry.Pose, entry.Partial, entry.Index) = ((nint)pose, partial, index);
        ledgerSkeleton = (nint)skel;
        return slots[index] = ++ledgerCount;
    }

    private readonly nint[] signature = new nint[MaxPartials + 1];
    private readonly Dictionary<string, BoneRef> nameCache = new();
    private readonly List<(int Partial, int Root, int Anchor)> anchors = new();
    private bool anchorsBuilt;

    /// <summary> One partial skeleton's bones in the order a walk from its roots down meets them, and for every bone where in that order it stands and where all that hangs on it ends. </summary>
    private sealed class Tree
    {
        /// <summary> What each bone hangs on, as the rig said when this was worked out: it holds for as long as the rig still says so. </summary>
        public short[] Parents = [];
        public int[] Order = [], First = [], End = [];
    }

    private readonly Tree?[] trees = new Tree?[MaxPartials];
    private readonly (nint Rig, int Bones)[] treeless = new (nint, int)[MaxPartials];
    private readonly long[] treeSeen = new long[MaxPartials];
    private long frame;

    public PoseEditor(int objectIndex, ulong gameObjectId)
    {
        ObjectIndex = objectIndex;
        GameObjectId = gameObjectId;
    }

    public bool Ready => skel != null;

    public bool HasLedger => ledgerCount > 0;

    public Vector3 RootPosition { get; private set; }
    public Quaternion RootRotation { get; private set; } = Quaternion.Identity;
    public Vector3 RootScale { get; private set; } = Vector3.One;

    /// <summary> Takes this frame's pointers and undoes last frame's writes where the pose was kept. </summary>
    public bool Begin(GameObject* actor) => Begin(FindSkeleton(actor));

    /// <summary> As <see cref="Begin(GameObject*)"/>, for a skeleton that was found some other way. </summary>
    public bool Begin(Skeleton* found)
    {
        skel = null;
        partialCount = 0;
        drawnElsewhere = false;

        if (found != null && (found->PartialSkeletons == null || found->PartialSkeletonCount == 0))
            found = null;

        if (found == null)
        {
            ClearLedger();
            return false;
        }

        var count = Math.Min((int)found->PartialSkeletonCount, MaxPartials);
        var same = signature[0] == (nint)found;
        signature[0] = (nint)found;

        for (var p = 0; p < MaxPartials; p++)
        {
            hkaPose* pose = null;
            if (p < count)
            {
                pose = found->PartialSkeletons[p].GetHavokPose(LivePose);
                if (pose != null && (pose->Skeleton == null || pose->ModelPose.Data == null || pose->ModelInSync == 0))
                    pose = null;
            }

            poses[p] = pose;
            var rig = pose != null ? (nint)pose->Skeleton : 0;
            if (signature[p + 1] != rig)
                same = false;
            signature[p + 1] = rig;
        }

        if (!same)
        {
            nameCache.Clear();
            anchors.Clear();
            anchorsBuilt = false;
        }

        skel = found;
        partialCount = count;
        frame++;
        RootPosition = found->Transform.Position;
        RootRotation = found->Transform.Rotation;
        RootScale = found->Transform.Scale;
        drawnElsewhere = false;
        SettleSpaces();

        RestoreKeptPose();
        return true;
    }

    /// <summary> Drops this frame's pointers. </summary>
    public void End()
    {
        skel = null;
        partialCount = 0;
        drawnElsewhere = false;
    }

    private bool drawnElsewhere;
    private Vector3 gameRootPosition;
    private Quaternion gameRootRotation = Quaternion.Identity;

    /// <summary> True from <see cref="DrawAt"/> until <see cref="BakeDrawnAt"/> in this frame. </summary>
    public bool DrawnElsewhere => drawnElsewhere;

    /// <summary> Where the game has the root this frame, wherever the character is drawn. </summary>
    public Vector3 GameRootPosition => drawnElsewhere ? gameRootPosition : RootPosition;

    public Quaternion GameRootRotation => drawnElsewhere ? gameRootRotation : RootRotation;

    /// <summary> For the rest of this frame the character's root is here, as far as everything that reads or writes this editor in the world is concerned. </summary>
    public bool DrawAt(Vector3 position, Quaternion rotation)
    {
        if (skel == null || !float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z)
            || !float.IsFinite(rotation.X) || !float.IsFinite(rotation.Y) || !float.IsFinite(rotation.Z) || !float.IsFinite(rotation.W))
            return false;

        var length = rotation.LengthSquared();
        if (length < 0.9f || length > 1.1f)
            return false;

        var gamePosition = GameRootPosition;
        if (Vector3.Distance(position, gamePosition) > MaxDrawnAway)
            return false;

        if (!drawnElsewhere)
            (gameRootPosition, gameRootRotation, drawnElsewhere) = (RootPosition, RootRotation, true);

        RootPosition = position;
        RootRotation = Quaternion.Normalize(rotation);
        SettleSpaces();
        DrawnAtCount++;
        return true;
    }

    /// <summary> How many times this editor was drawn somewhere else, ever: for the checks, which make sure the user's own never is. </summary>
    public int DrawnAtCount { get; private set; }

    /// <summary> How far from where the game has it a character may be drawn, in metres. </summary>
    public const float MaxDrawnAway = 6f;

    /// <summary> Writes the move of <see cref="DrawAt"/> into the pose: every bone of every partial skeleton turns and moves as one piece. </summary>
    public void BakeDrawnAt()
    {
        if (!drawnElsewhere || skel == null)
        {
            drawnElsewhere = false;
            return;
        }

        var back = Quaternion.Conjugate(gameRootRotation);
        var turn = Quaternion.Normalize(back * RootRotation);
        var drawnPosition = RootPosition;
        RootPosition = gameRootPosition;
        RootRotation = gameRootRotation;
        drawnElsewhere = false;
        SettleSpaces();
        var move = Vector3.Transform(drawnPosition - gameRootPosition, back) / safeScale;

        for (var p = 0; p < partialCount; p++)
        {
            if (poses[p] != null)
                MoveAll(p, move, turn);
        }
    }

    /// <summary> Turns every bone of one partial skeleton about the model's origin and moves it, as <see cref="MoveStretch"/> does a stretch. </summary>
    private void MoveAll(int partial, Vector3 move, Quaternion turn)
    {
        var pose = poses[partial];
        var data = pose->ModelPose.Data;
        var count = pose->ModelPose.Length;
        var slots = ledgerSlots[partial];
        if (slots == null || slots.Length < count)
        {
            var grown = new int[count];
            slots?.CopyTo(grown, 0);
            ledgerSlots[partial] = slots = grown;
        }

        for (var index = 0; index < count; index++)
        {
            var target = data + index;
            var value = new Xform(
                new Vector3(target->Translation.X, target->Translation.Y, target->Translation.Z),
                new Quaternion(target->Rotation.X, target->Rotation.Y, target->Rotation.Z, target->Rotation.W),
                new Vector3(target->Scale.X, target->Scale.Y, target->Scale.Z));
            if (!value.IsFinite)
                continue;

            value.Pos = move + Vector3.Transform(value.Pos, turn);
            value.Rot = Quaternion.Normalize(turn * value.Rot);
            if (!SaneMoved(value))
                continue;

            var slot = slots[index];
            if (slot == 0)
                slot = NewSlot(pose, partial, index);

            target->Translation.X = value.Pos.X;
            target->Translation.Y = value.Pos.Y;
            target->Translation.Z = value.Pos.Z;
            target->Rotation.X = value.Rot.X;
            target->Rotation.Y = value.Rot.Y;
            target->Rotation.Z = value.Rot.Z;
            target->Rotation.W = value.Rot.W;
            ledger[slot - 1].Written = *target;
        }
    }

    private void RestoreKeptPose()
    {
        if (ledgerCount == 0)
            return;

        if (ledgerSkeleton == (nint)skel)
        {
            for (var k = 0; k < ledgerCount; k++)
            {
                ref var entry = ref ledger[k];
                var partial = entry.Partial;
                var index = entry.Index;
                if (partial >= partialCount)
                    continue;

                var pose = poses[partial];
                if (pose == null || (nint)pose != entry.Pose || index >= pose->ModelPose.Length)
                    continue;

                var current = pose->ModelPose.Data + index;
                var written = entry.Written;
                if (new ReadOnlySpan<byte>(current, sizeof(hkQsTransformf)).SequenceEqual(new ReadOnlySpan<byte>(&written, sizeof(hkQsTransformf))))
                {
                    *current = entry.Original;
                    RestoredTotal++;
                }
            }
        }

        ClearLedger();
    }

    /// <summary> The character's skeleton, or null while it has no model with one (not drawn, or still loading). </summary>
    public static Skeleton* FindSkeleton(GameObject* actor)
    {
        if (actor == null)
            return null;

        var draw = actor->DrawObject;
        if (draw == null || draw->GetObjectType() != ObjectType.CharacterBase)
            return null;

        var found = ((CharacterBase*)draw)->Skeleton;
        if (found == null || found->PartialSkeletons == null || found->PartialSkeletonCount == 0)
            return null;

        return found;
    }

    public BoneRef Find(string name)
    {
        if (skel == null || string.IsNullOrEmpty(name))
            return BoneRef.None;

        if (nameCache.TryGetValue(name, out var cached))
            return cached;

        var found = BoneRef.None;
        for (var p = 0; p < partialCount && !found.Valid; p++)
        {
            var index = FindInPartial(p, name);
            if (index >= 0)
                found = new BoneRef(p, index);
        }

        if (found.Valid || AllPosesLoaded())
        {
            if (nameCache.Count >= MaxCachedNames)
                nameCache.Clear();
            nameCache[name] = found;
        }

        return found;
    }

    private bool AllPosesLoaded()
    {
        for (var p = 0; p < partialCount; p++)
        {
            if (poses[p] == null)
                return false;
        }

        return true;
    }

    private int FindInPartial(int partial, string name)
    {
        var pose = poses[partial];
        if (pose == null)
            return -1;

        var rig = pose->Skeleton;
        if (rig->Bones.Data == null)
            return -1;

        Span<byte> utf8 = stackalloc byte[128];
        if (Encoding.UTF8.GetByteCount(name) >= utf8.Length)
            return -1;

        var length = Encoding.UTF8.GetBytes(name, utf8);

        if (utf8[..length].IndexOf((byte)0) >= 0)
            return -1;

        utf8[length] = 0;

        var count = Math.Min(rig->Bones.Length, pose->ModelPose.Length);
        for (var i = 0; i < count; i++)
        {
            var text = (byte*)((ulong)rig->Bones.Data[i].Name.StringAndFlag & ~1UL);
            if (text == null)
                continue;

            var match = true;
            for (var k = 0; k <= length; k++)
            {
                if (text[k] != utf8[k])
                {
                    match = false;
                    break;
                }
            }

            if (match)
                return i;
        }

        return -1;
    }

    private bool InRange(BoneRef bone)
        => skel != null && bone.Valid && bone.Partial < partialCount && poses[bone.Partial] != null
           && bone.Index < poses[bone.Partial]->ModelPose.Length;

    /// <summary> True when <paramref name="bone"/> hangs somewhere below <paramref name="ancestor"/> in the same partial skeleton. </summary>
    public bool IsDescendant(int partial, int bone, int ancestor)
    {
        if (skel == null || partial >= partialCount || poses[partial] == null)
            return false;

        var parents = poses[partial]->Skeleton->ParentIndices;
        if (parents.Data == null || bone < 0 || bone >= parents.Length)
            return false;

        if (TreeOf(partial) is { } tree)
        {
            if ((uint)ancestor >= (uint)tree.First.Length)
                return false;

            var at = tree.First[bone];
            return at > tree.First[ancestor] && at < tree.End[ancestor];
        }

        var guard = 0;
        for (int k = parents.Data[bone]; k >= 0 && k < parents.Length && guard++ < 512; k = parents.Data[k])
        {
            if (k == ancestor)
                return true;
        }

        return false;
    }

    /// <summary> How far up <see cref="IsDescendant"/> climbs at most, and so how deep a bone may hang for the quick way to say the same. </summary>
    private const int DeepestTree = 512;

    /// <summary> The walk order of a partial skeleton whose pose is there this frame, or null when its rig is no proper tree. </summary>
    private Tree? TreeOf(int partial)
    {
        if (treeSeen[partial] == frame)
            return trees[partial];

        treeSeen[partial] = frame;
        var rig = poses[partial]->Skeleton;
        var parents = rig->ParentIndices;
        var tree = trees[partial];
        if (parents.Data == null || parents.Length <= 0)
            return trees[partial] = null;

        var now = new ReadOnlySpan<short>(parents.Data, parents.Length);
        if (tree != null && now.SequenceEqual(tree.Parents))
            return tree;

        if (tree == null && treeless[partial] == ((nint)rig, parents.Length))
            return null;

        tree = BuildTree(now);
        treeless[partial] = tree == null ? ((nint)rig, parents.Length) : default;
        return trees[partial] = tree;
    }

    private static Tree? BuildTree(ReadOnlySpan<short> parents)
    {
        var n = parents.Length;
        var start = new int[n + 1];
        for (var i = 0; i < n; i++)
        {
            int parent = parents[i];
            if (parent >= 0 && parent < n)
                start[parent + 1]++;
        }

        for (var i = 0; i < n; i++)
            start[i + 1] += start[i];

        var children = new int[start[n]];
        var next = new int[n];
        Array.Copy(start, next, n);
        for (var i = 0; i < n; i++)
        {
            int parent = parents[i];
            if (parent >= 0 && parent < n)
                children[next[parent]++] = i;
        }

        var tree = new Tree { Parents = parents.ToArray(), Order = new int[n], First = new int[n], End = new int[n] };
        var depth = new int[n];
        var stack = new int[n];
        var count = 0;
        for (var root = 0; root < n; root++)
        {
            int above = parents[root];
            if (above >= 0 && above < n)
                continue;

            var top = 0;
            stack[top++] = root;
            while (top > 0)
            {
                var bone = stack[--top];
                if (count >= n)
                    return null;

                tree.First[bone] = count;
                tree.Order[count++] = bone;
                for (var c = start[bone + 1] - 1; c >= start[bone]; c--)
                {
                    var child = children[c];
                    depth[child] = depth[bone] + 1;
                    if (depth[child] > DeepestTree || top >= n)
                        return null;

                    stack[top++] = child;
                }
            }
        }

        if (count != n)
            return null;

        for (var k = n - 1; k >= 0; k--)
        {
            var bone = tree.Order[k];
            tree.End[bone] = Math.Max(tree.End[bone], k + 1);
            int parent = parents[bone];
            if (parent >= 0 && parent < n)
                tree.End[parent] = Math.Max(tree.End[parent], tree.End[bone]);
        }

        return tree;
    }

    /// <summary> The bone this one hangs on, within the same partial skeleton. </summary>
    public BoneRef ParentOf(BoneRef bone)
    {
        if (!InRange(bone))
            return BoneRef.None;

        var parents = poses[bone.Partial]->Skeleton->ParentIndices;
        if (parents.Data == null || bone.Index >= parents.Length)
            return BoneRef.None;

        int parent = parents.Data[bone.Index];
        return parent >= 0 ? new BoneRef(bone.Partial, parent) : BoneRef.None;
    }

    /// <summary> How many bones were put back so far because the game had kept the pose from the frame before. </summary>
    public long RestoredTotal { get; private set; }

    public bool TryGet(BoneRef bone, out Xform value)
    {
        value = default;
        if (!InRange(bone))
            return false;

        var t = poses[bone.Partial]->ModelPose.Data + bone.Index;
        value = new Xform(
            new Vector3(t->Translation.X, t->Translation.Y, t->Translation.Z),
            new Quaternion(t->Rotation.X, t->Rotation.Y, t->Rotation.Z, t->Rotation.W),
            new Vector3(t->Scale.X, t->Scale.Y, t->Scale.Z));
        return value.IsFinite;
    }

    /// <summary> The bone as it was before this plugin first wrote it in this frame, which is the bone as it is now when nothing has written it yet. </summary>
    public bool TryGetUnwritten(BoneRef bone, out Xform value)
    {
        if (!InRange(bone) || SlotOf(bone) is not (> 0 and var slot))
            return TryGet(bone, out value);

        var t = ledger[slot - 1].Original;
        value = new Xform(
            new Vector3(t.Translation.X, t.Translation.Y, t.Translation.Z),
            new Quaternion(t.Rotation.X, t.Rotation.Y, t.Rotation.Z, t.Rotation.W),
            new Vector3(t.Scale.X, t.Scale.Y, t.Scale.Z));
        return value.IsFinite;
    }

    /// <summary> How a bone is turned against the bone it hangs on in the skeleton's own pose at rest, the one its skin was made in. </summary>
    public bool TryGetRestTurn(BoneRef bone, out Quaternion turn)
    {
        turn = Quaternion.Identity;
        if (!InRange(bone))
            return false;

        var rest = poses[bone.Partial]->Skeleton->ReferencePose;
        if (rest.Data == null || bone.Index >= rest.Length)
            return false;

        var r = rest.Data[bone.Index].Rotation;
        var read = new Quaternion(r.X, r.Y, r.Z, r.W);
        var length = read.LengthSquared();
        if (!(length > 0.9f && length < 1.1f))
            return false;

        turn = Quaternion.Normalize(read);
        return true;
    }

    /// <summary> How a bone of the main skeleton is turned in that skeleton's own pose at rest, in model space. </summary>
    public bool TryGetRestModelTurn(BoneRef bone, out Quaternion turn)
    {
        turn = Quaternion.Identity;
        if (!InRange(bone) || bone.Partial != 0)
            return false;

        for (var guard = 0; bone.Valid && guard < 64; guard++)
        {
            if (!TryGetRestTurn(bone, out var own))
                return false;

            turn = own * turn;
            bone = ParentOf(bone);
        }

        turn = Quaternion.Normalize(turn);
        return float.IsFinite(turn.X + turn.Y + turn.Z + turn.W);
    }

    /// <summary> How many partial skeletons this frame's body has; 0 while there is none. </summary>
    public int Partials => skel != null ? partialCount : 0;

    /// <summary> How many bones a partial skeleton has this frame; 0 where it has no pose now. </summary>
    public int BonesIn(int partial)
        => skel != null && partial >= 0 && partial < partialCount && poses[partial] != null ? poses[partial]->ModelPose.Length : 0;

    /// <summary> A bone's name, and the bone of the same partial skeleton it hangs on (-1 for none). </summary>
    public string NameOf(BoneRef bone, out int parent)
    {
        parent = -1;
        if (!InRange(bone))
            return string.Empty;

        var rig = poses[bone.Partial]->Skeleton;
        if (rig->ParentIndices.Data != null && bone.Index < rig->ParentIndices.Length)
            parent = rig->ParentIndices.Data[bone.Index];
        return rig->Bones.Data != null && bone.Index < rig->Bones.Length ? rig->Bones.Data[bone.Index].Name.String ?? string.Empty : string.Empty;
    }

    /// <summary> A bone at rest against the bone it hangs on, as the skeleton's own file has it. </summary>
    public bool TryGetRestLocal(BoneRef bone, out Xform value)
    {
        value = default;
        if (!InRange(bone))
            return false;

        var rest = poses[bone.Partial]->Skeleton->ReferencePose;
        if (rest.Data == null || bone.Index >= rest.Length)
            return false;

        var t = rest.Data + bone.Index;
        value = new Xform(
            new Vector3(t->Translation.X, t->Translation.Y, t->Translation.Z),
            new Quaternion(t->Rotation.X, t->Rotation.Y, t->Rotation.Z, t->Rotation.W),
            new Vector3(t->Scale.X, t->Scale.Y, t->Scale.Z));
        return value.IsFinite;
    }

    /// <summary> Which bone of the main skeleton a partial skeleton hangs on, and which of its own bones stands for that one; -1 for none. </summary>
    public (int Parent, int Bone) HangsOn(int partial)
        => skel != null && partial >= 0 && partial < partialCount
            ? (skel->PartialSkeletons[partial].ConnectedParentBoneIndex, skel->PartialSkeletons[partial].ConnectedBoneIndex)
            : (-1, -1);

    /// <summary> True when <see cref="Set"/> takes this value, on a bone that exists. </summary>
    public static bool CanWrite(in Xform value) => Sane(value);

    /// <summary> Writes one bone and nothing else. </summary>
    public void Set(BoneRef bone, in Xform value)
    {
        if (!InRange(bone) || !Sane(value))
            return;

        var pose = poses[bone.Partial];
        var target = pose->ModelPose.Data + bone.Index;
        var before = *target;

        var after = before; // keeps the unused fourth components as the game had them
        after.Translation.X = value.Pos.X;
        after.Translation.Y = value.Pos.Y;
        after.Translation.Z = value.Pos.Z;
        after.Rotation.X = value.Rot.X;
        after.Rotation.Y = value.Rot.Y;
        after.Rotation.Z = value.Rot.Z;
        after.Rotation.W = value.Rot.W;
        after.Scale.X = value.Scale.X;
        after.Scale.Y = value.Scale.Y;
        after.Scale.Z = value.Scale.Z;

        var slot = SlotOf(bone);
        if (slot == 0)
            slot = NewSlot(pose, bone.Partial, bone.Index);

        ledger[slot - 1].Written = after;
        *target = after;
    }

    /// <summary> Moves everything that hangs below a bone as one rigid piece: each bone turns by <paramref name="turn"/> around <paramref name="oldPivot"/> and lands relative to <paramref name="newPivot"/>. </summary>
    public void MoveSubtree(BoneRef bone, Vector3 oldPivot, Vector3 newPivot, Quaternion turn, bool includeSelf, BoneRef exclude)
    {
        if (!InRange(bone))
            return;

        var hasExclude = exclude.Valid && exclude.Partial == bone.Partial;
        if (TreeOf(bone.Partial) is { } tree && bone.Index < tree.First.Length)
        {
            var from = tree.First[bone.Index];
            var to = tree.End[bone.Index];
            var skipFrom = -1;
            var skipTo = -1;
            if (hasExclude && exclude.Index < tree.First.Length)
                (skipFrom, skipTo) = (tree.First[exclude.Index], tree.End[exclude.Index]);

            MoveStretch(bone.Partial, tree.Order, from + (includeSelf ? 0 : 1), to, skipFrom, skipTo, oldPivot, newPivot, turn);

            if (bone.Partial != 0)
                return;

            BuildAnchors();
            foreach (var (partial, root, anchor) in anchors)
            {
                if ((uint)anchor >= (uint)tree.First.Length)
                    continue;

                var at = tree.First[anchor];
                if (at < from || at >= to || (at >= skipFrom && at < skipTo))
                    continue;

                MoveHung(partial, root, oldPivot, newPivot, turn);
            }

            return;
        }

        var count = poses[bone.Partial]->ModelPose.Length;
        for (var i = 0; i < count; i++)
        {
            var isSelf = i == bone.Index;
            if (isSelf ? !includeSelf : !IsDescendant(bone.Partial, i, bone.Index))
                continue;
            if (hasExclude && (i == exclude.Index || IsDescendant(bone.Partial, i, exclude.Index)))
                continue;

            MoveOne(new BoneRef(bone.Partial, i), oldPivot, newPivot, turn);
        }

        if (bone.Partial != 0)
            return;

        BuildAnchors();
        foreach (var (partial, root, anchor) in anchors)
        {
            if (anchor != bone.Index && !IsDescendant(0, anchor, bone.Index))
                continue;
            if (hasExclude && (anchor == exclude.Index || IsDescendant(0, anchor, exclude.Index)))
                continue;

            MoveHung(partial, root, oldPivot, newPivot, turn);
        }
    }

    /// <summary> Moves one root bone of a face, hair or gear skeleton and all that hangs on it. </summary>
    private void MoveHung(int partial, int root, Vector3 oldPivot, Vector3 newPivot, Quaternion turn)
    {
        if (partial >= partialCount || poses[partial] == null)
            return;

        if (TreeOf(partial) is { } hung && root < hung.First.Length)
        {
            MoveStretch(partial, hung.Order, hung.First[root], hung.End[root], -1, -1, oldPivot, newPivot, turn);
            return;
        }

        var bones = poses[partial]->ModelPose.Length;
        for (var i = 0; i < bones; i++)
        {
            if (i == root || IsDescendant(partial, i, root))
                MoveOne(new BoneRef(partial, i), oldPivot, newPivot, turn);
        }
    }

    /// <summary> Moves the bones of one stretch of a partial skeleton's walk order (see <see cref="Tree"/>), but for a stretch within it that stays put. </summary>
    private void MoveStretch(int partial, int[] order, int from, int to, int skipFrom, int skipTo, Vector3 oldPivot, Vector3 newPivot, Quaternion turn)
    {
        var pose = poses[partial];
        var data = pose->ModelPose.Data;
        var count = pose->ModelPose.Length;
        var slots = ledgerSlots[partial];
        if (slots == null || slots.Length < count)
        {
            var grown = new int[count];
            slots?.CopyTo(grown, 0);
            ledgerSlots[partial] = slots = grown;
        }

        for (var k = from; k < to; k++)
        {
            if (k >= skipFrom && k < skipTo)
            {
                k = skipTo - 1;
                continue;
            }

            var index = order[k];
            if (index >= count)
                continue;

            var target = data + index;
            var value = new Xform(
                new Vector3(target->Translation.X, target->Translation.Y, target->Translation.Z),
                new Quaternion(target->Rotation.X, target->Rotation.Y, target->Rotation.Z, target->Rotation.W),
                new Vector3(target->Scale.X, target->Scale.Y, target->Scale.Z));
            if (!value.IsFinite)
                continue;

            value.Pos = newPivot + Vector3.Transform(value.Pos - oldPivot, turn);
            value.Rot = Quaternion.Normalize(turn * value.Rot);
            if (!SaneMoved(value))
                continue;

            var slot = slots[index];
            if (slot == 0)
                slot = NewSlot(pose, partial, index);

            target->Translation.X = value.Pos.X;
            target->Translation.Y = value.Pos.Y;
            target->Translation.Z = value.Pos.Z;
            target->Rotation.X = value.Rot.X;
            target->Rotation.Y = value.Rot.Y;
            target->Rotation.Z = value.Rot.Z;
            target->Rotation.W = value.Rot.W;
            ledger[slot - 1].Written = *target;
        }
    }

    private void MoveOne(BoneRef bone, Vector3 oldPivot, Vector3 newPivot, Quaternion turn)
    {
        if (!TryGet(bone, out var value))
            return;

        value.Pos = newPivot + Vector3.Transform(value.Pos - oldPivot, turn);
        value.Rot = Quaternion.Normalize(turn * value.Rot);
        Set(bone, value);
    }

    /// <summary> For every other partial skeleton: its root bones and the main-skeleton bone each one hangs on. </summary>
    private void BuildAnchors()
    {
        if (anchorsBuilt)
            return;

        anchorsBuilt = AllPosesLoaded();
        anchors.Clear();
        if (poses[0] == null)
            return;

        for (var p = 1; p < partialCount; p++)
        {
            var pose = poses[p];
            if (pose == null)
                continue;

            var rig = pose->Skeleton;
            var parents = rig->ParentIndices;
            if (parents.Data == null || rig->Bones.Data == null)
                continue;

            var roots = 0;
            for (var i = 0; i < parents.Length; i++)
            {
                if (parents.Data[i] < 0)
                    roots++;
            }

            var partial = skel->PartialSkeletons + p;
            for (var i = 0; i < parents.Length && i < rig->Bones.Length; i++)
            {
                if (parents.Data[i] >= 0)
                    continue;

                int anchor = -1;
                if (roots == 1 && partial->ConnectedParentBoneIndex >= 0)
                    anchor = partial->ConnectedParentBoneIndex;
                else if (rig->Bones.Data[i].Name.String is { Length: > 0 } rootName)
                    anchor = FindInPartial(0, rootName);

                if (anchor >= 0)
                    anchors.Add((p, i, anchor));
            }
        }
    }

    private const float SaneReach = 20f, SaneScale = 50f;

    private static bool Sane(in Xform value)
    {
        if (!value.IsFinite)
            return false;

        if (MathF.Abs(value.Pos.X) > SaneReach || MathF.Abs(value.Pos.Y) > SaneReach || MathF.Abs(value.Pos.Z) > SaneReach)
            return false;

        if (MathF.Abs(value.Scale.X) > SaneScale || MathF.Abs(value.Scale.Y) > SaneScale || MathF.Abs(value.Scale.Z) > SaneScale)
            return false;

        var length = value.Rot.LengthSquared();
        return length > 0.9f && length < 1.1f;
    }

    /// <summary> <see cref="Sane"/> for a bone that was just moved and whose scale was a number when it was read: the same answer with fewer questions. </summary>
    private static bool SaneMoved(in Xform value)
    {
        if (!(MathF.Abs(value.Pos.X) <= SaneReach && MathF.Abs(value.Pos.Y) <= SaneReach && MathF.Abs(value.Pos.Z) <= SaneReach))
            return false;

        if (MathF.Abs(value.Scale.X) > SaneScale || MathF.Abs(value.Scale.Y) > SaneScale || MathF.Abs(value.Scale.Z) > SaneScale)
            return false;

        var length = value.Rot.LengthSquared();
        return length > 0.9f && length < 1.1f;
    }

    public Vector3 ToWorld(Vector3 model) => RootPosition + Vector3.Transform(model * RootScale, RootRotation);

    public Vector3 ToModel(Vector3 world) => Vector3.Transform(world - RootPosition, rootBack) / safeScale;

    public Vector3 DirectionToWorld(Vector3 model) => Vector3.Transform(model, RootRotation);

    public Vector3 DirectionToModel(Vector3 world) => Vector3.Transform(world, rootBack);

    /// <summary> Metres in the world per unit of model space. </summary>
    public float WorldPerModel { get; private set; } = 1f;

    /// <summary> Where the body stands now, for reading points into its model space after this editor is gone. </summary>
    public ModelSpace Space => new(RootPosition, rootBack, safeScale, WorldPerModel);

    private Quaternion rootBack = Quaternion.Identity;
    private Vector3 safeScale = Vector3.One;

    private void SettleSpaces()
    {
        rootBack = Quaternion.Conjugate(RootRotation);
        WorldPerModel = (MathF.Abs(RootScale.X) + MathF.Abs(RootScale.Y) + MathF.Abs(RootScale.Z)) / 3f;
        safeScale = new Vector3(
            MathF.Abs(RootScale.X) > 1e-4f ? RootScale.X : 1f,
            MathF.Abs(RootScale.Y) > 1e-4f ? RootScale.Y : 1f,
            MathF.Abs(RootScale.Z) > 1e-4f ? RootScale.Z : 1f);
    }
}
