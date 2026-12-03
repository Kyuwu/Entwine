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

/// <summary>
/// Reads and writes the model-space pose of one character for one frame. The only place in the plugin that writes
/// to the game, and all it writes is bone transforms inside hkaPose.ModelPose.
/// </summary>
/// <remarks>
/// The game normally builds every pose anew each frame, so a written bone lasts for one frame. Some setups keep a
/// pose between frames (posing tools that freeze the skeleton). To stay correct there, every write remembers the
/// value it replaced. At the start of the next frame a bone that still holds exactly what was written is put back
/// first, so edits never pile up and a switched-off plugin leaves no trace.
///
/// Pointers are taken fresh in <see cref="Begin"/> and are only used until the frame's work is done.
/// </remarks>
internal sealed unsafe class PoseEditor
{
    private const int LivePose = 0;
    private const int MaxPartials = 32;

    // Far more names than one character's setup ever looks up, which is a few hundred at most.
    private const int MaxCachedNames = 1024;

    public int ObjectIndex { get; }
    public ulong GameObjectId { get; }

    private struct Entry
    {
        public hkQsTransformf Original;
        public hkQsTransformf Written;
        public nint Pose;
    }

    private Skeleton* skel;
    private readonly hkaPose*[] poses = new hkaPose*[MaxPartials];
    private int partialCount;

    // What was written last, to undo it if the pose turns out to have been kept.
    private readonly Dictionary<long, Entry> ledger = new();
    private nint ledgerSkeleton;

    // Lookups that stay valid as long as the skeleton and its Havok rigs are the same objects.
    private readonly nint[] signature = new nint[MaxPartials + 1];
    private readonly Dictionary<string, BoneRef> nameCache = new();
    private readonly List<(int Partial, int Root, int Anchor)> anchors = new();
    private bool anchorsBuilt;

    public PoseEditor(int objectIndex, ulong gameObjectId)
    {
        ObjectIndex = objectIndex;
        GameObjectId = gameObjectId;
    }

    public bool Ready => skel != null;

    public bool HasLedger => ledger.Count > 0;

    public Vector3 RootPosition { get; private set; }
    public Quaternion RootRotation { get; private set; } = Quaternion.Identity;
    public Vector3 RootScale { get; private set; } = Vector3.One;

    /// <summary>
    /// Takes this frame's pointers and undoes last frame's writes where the pose was kept.
    /// With a null actor the editor just forgets everything.
    /// </summary>
    public bool Begin(GameObject* actor) => Begin(FindSkeleton(actor));

    /// <summary> As <see cref="Begin(GameObject*)"/>, for a skeleton that was found some other way. </summary>
    public bool Begin(Skeleton* found)
    {
        skel = null;
        partialCount = 0;

        if (found != null && (found->PartialSkeletons == null || found->PartialSkeletonCount == 0))
            found = null;

        if (found == null)
        {
            // The character or its model is gone; whatever was written went with it.
            ledger.Clear();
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
        RootPosition = found->Transform.Position;
        RootRotation = found->Transform.Rotation;
        RootScale = found->Transform.Scale;

        RestoreKeptPose();
        return true;
    }

    /// <summary> Drops this frame's pointers. Call when the frame's work is done. </summary>
    public void End()
    {
        skel = null;
        partialCount = 0;
    }

    private void RestoreKeptPose()
    {
        if (ledger.Count == 0)
            return;

        if (ledgerSkeleton == (nint)skel)
        {
            foreach (var (key, entry) in ledger)
            {
                var partial = (int)(key >> 32);
                var index = (int)(key & 0xFFFFFFFF);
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

        ledger.Clear();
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

    // ---- lookup ----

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

        // Poses that are still loading are not cached as "missing". The names come from setups that pairs can
        // replace at will, so once far more have piled up than any one setup asks for, the cache starts over.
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

        // No bone's name holds a NUL. One inside the name would let the comparison below run on past the end of
        // the game's own text.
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

        var guard = 0;
        for (int k = parents.Data[bone]; k >= 0 && k < parents.Length && guard++ < 512; k = parents.Data[k])
        {
            if (k == ancestor)
                return true;
        }

        return false;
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

    // ---- read and write ----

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

    /// <summary>
    /// The bone as it was before this plugin first wrote it in this frame, which is the bone as it is now when
    /// nothing has written it yet.
    /// </summary>
    public bool TryGetUnwritten(BoneRef bone, out Xform value)
    {
        if (!InRange(bone) || !ledger.TryGetValue(Key(bone), out var entry))
            return TryGet(bone, out value);

        var t = entry.Original;
        value = new Xform(
            new Vector3(t.Translation.X, t.Translation.Y, t.Translation.Z),
            new Quaternion(t.Rotation.X, t.Rotation.Y, t.Rotation.Z, t.Rotation.W),
            new Vector3(t.Scale.X, t.Scale.Y, t.Scale.Z));
        return value.IsFinite;
    }

    /// <summary> True when <see cref="Set"/> takes this value, on a bone that exists. </summary>
    public static bool CanWrite(in Xform value) => Sane(value);

    private static long Key(BoneRef bone) => ((long)bone.Partial << 32) | (uint)bone.Index;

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

        var key = Key(bone);
        if (ledger.TryGetValue(key, out var entry))
        {
            // Written before in this frame: the first value seen stays the original.
            entry.Written = after;
            ledger[key] = entry;
        }
        else
        {
            ledger[key] = new Entry { Original = before, Written = after, Pose = (nint)pose };
            ledgerSkeleton = (nint)skel;
        }

        *target = after;
    }

    /// <summary>
    /// Moves everything that hangs below a bone as one rigid piece: each bone turns by <paramref name="turn"/> around
    /// <paramref name="oldPivot"/> and lands relative to <paramref name="newPivot"/>.
    /// </summary>
    /// <param name="bone"> The bone whose children move. </param>
    /// <param name="includeSelf"> Also move the bone itself. </param>
    /// <param name="exclude"> A bone below <paramref name="bone"/> that stays put, together with everything below it. </param>
    public void MoveSubtree(BoneRef bone, Vector3 oldPivot, Vector3 newPivot, Quaternion turn, bool includeSelf, BoneRef exclude)
    {
        if (!InRange(bone))
            return;

        var hasExclude = exclude.Valid && exclude.Partial == bone.Partial;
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

        // Face, hair and gear skeletons hang on bones of the main one and have to follow them.
        if (bone.Partial != 0)
            return;

        BuildAnchors();
        foreach (var (partial, root, anchor) in anchors)
        {
            if (anchor != bone.Index && !IsDescendant(0, anchor, bone.Index))
                continue;
            if (hasExclude && (anchor == exclude.Index || IsDescendant(0, anchor, exclude.Index)))
                continue;
            if (partial >= partialCount || poses[partial] == null)
                continue;

            var bones = poses[partial]->ModelPose.Length;
            for (var i = 0; i < bones; i++)
            {
                if (i == root || IsDescendant(partial, i, root))
                    MoveOne(new BoneRef(partial, i), oldPivot, newPivot, turn);
            }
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

                // One root: the game records what it hangs on. Several roots: each matches a main bone by name.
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

    private static bool Sane(in Xform value)
    {
        if (!value.IsFinite)
            return false;

        // A character is a few metres across. Anything far outside that is a mistake, not a pose.
        const float reach = 20f;
        if (MathF.Abs(value.Pos.X) > reach || MathF.Abs(value.Pos.Y) > reach || MathF.Abs(value.Pos.Z) > reach)
            return false;

        const float maxScale = 50f;
        if (MathF.Abs(value.Scale.X) > maxScale || MathF.Abs(value.Scale.Y) > maxScale || MathF.Abs(value.Scale.Z) > maxScale)
            return false;

        var length = value.Rot.LengthSquared();
        return length > 0.9f && length < 1.1f;
    }

    // ---- spaces ----

    public Vector3 ToWorld(Vector3 model) => RootPosition + Vector3.Transform(model * RootScale, RootRotation);

    public Vector3 ToModel(Vector3 world) => Vector3.Transform(world - RootPosition, Quaternion.Conjugate(RootRotation)) / SafeScale;

    public Vector3 DirectionToWorld(Vector3 model) => Vector3.Transform(model, RootRotation);

    public Vector3 DirectionToModel(Vector3 world) => Vector3.Transform(world, Quaternion.Conjugate(RootRotation));

    /// <summary> Metres in the world per unit of model space. </summary>
    public float WorldPerModel => (MathF.Abs(RootScale.X) + MathF.Abs(RootScale.Y) + MathF.Abs(RootScale.Z)) / 3f;

    private Vector3 SafeScale => new(
        MathF.Abs(RootScale.X) > 1e-4f ? RootScale.X : 1f,
        MathF.Abs(RootScale.Y) > 1e-4f ? RootScale.Y : 1f,
        MathF.Abs(RootScale.Z) > 1e-4f ? RootScale.Z : 1f);
}
