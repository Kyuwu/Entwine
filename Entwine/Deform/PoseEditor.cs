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

/// <summary> One bone of the main skeleton as an animation has it: how it is turned and where it is against the bone it hangs on, and its size, which nothing below it takes over. </summary>
internal struct LaidBone
{
    public int Index;
    public Quaternion Turn;
    public Vector3 At, Size;
}

/// <summary> A body's model space as it stood when it was read. </summary>
internal readonly record struct ModelSpace(Vector3 Root, Quaternion Back, Vector3 Scale, float WorldPerModel)
{
    public Vector3 ToModel(Vector3 world) => Vector3.Transform(world - Root, Back) / Scale;

    public Vector3 ToWorld(Vector3 model) => Root + Vector3.Transform(model * Scale, Quaternion.Conjugate(Back));
}

/// <summary> Reads and writes the model-space pose of one character for one frame. </summary>
internal sealed unsafe partial class PoseEditor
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

    /// <summary> The bones an animation of Entwine's own was laid on this frame, as it left them: the first entries of the ledger, in the same order. </summary>
    private hkQsTransformf[] laid = [];
    private int laidCount;

    private void ClearLedger()
    {
        for (var k = 0; k < ledgerCount; k++)
            ledgerSlots[ledger[k].Partial]![ledger[k].Index] = 0;
        ledgerCount = laidCount = 0;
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

    /// <summary> Counts up each time the character has other skeletons than the frame before: places of bones found until then say nothing any more. </summary>
    public int Rigs { get; private set; }

    public bool HasLedger => ledgerCount > 0;

    public Vector3 RootPosition { get; private set; }

    /// <summary> How the root is turned to all that works on this body: as its character, unless an animation has turned the body on its place (see <see cref="FaceAsBody"/>). </summary>
    public Quaternion RootRotation { get; private set; } = Quaternion.Identity;

    /// <summary> How the character itself is turned, wherever it is drawn: what walks and turns goes by this. </summary>
    public Quaternion CharacterRotation { get; private set; } = Quaternion.Identity;
    public Vector3 RootScale { get; private set; } = Vector3.One;

    /// <summary> Takes this frame's pointers and undoes last frame's writes where the pose was kept. </summary>
    public bool Begin(GameObject* actor) => Begin(FindSkeleton(actor));

    /// <summary> As <see cref="Begin(GameObject*)"/>, for a skeleton that was found some other way. </summary>
    public bool Begin(Skeleton* found)
    {
        skel = null;
        partialCount = 0;
        drawnElsewhere = facesAsBody = false;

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
            Rigs++;
        }

        skel = found;
        partialCount = count;
        frame++;
        RootPosition = found->Transform.Position;
        CharacterRotation = found->Transform.Rotation;
        RootScale = found->Transform.Scale;
        drawnElsewhere = false;
        SettleSpaces();

        TakeEdits();
        RestoreKeptPose();
        return true;
    }

    /// <summary> Drops this frame's pointers. </summary>
    public void End()
    {
        skel = null;
        partialCount = 0;
        drawnElsewhere = facesAsBody = false;
    }

    /// <summary> The body's own model space against its character's: how it is turned there about the up axis, now and as a number of quarter turns it goes to, both to the left. </summary>
    private bool facesAsBody;
    private Quaternion inside = Quaternion.Identity, insideBack = Quaternion.Identity;
    private Quaternion facedLast = Quaternion.Identity;
    private float insideTurn, insideSpeed;
    private int quarters, facedRigs = -1;

    /// <summary> Bodies in animations stand as their character does, give or take 30 degrees, or a quarter or a half turn from it. In degrees: one up to this far from its character, or from its character's back, counts as
    /// standing so, any other as a quarter turned; and whatever one counts as it stays until it is this much further from that. </summary>
    private const float FacesWithin = 60f, FacesStays = 10f;

    /// <summary> How long it takes to follow a body that turns on its place, in seconds: about as long as the game takes to go from one animation to another. </summary>
    private const float FacesTime = 0.3f;

    /// <summary> An animation may turn a body right round on the place of its character: its chest is then where the character has its back, a quarter of those in mods are so. From here until the
    /// frame ends model space is that of the body and not of its character: it has the body face along +Z, as one that stands as its character does, and no bone moves in the world by it. So all that
    /// goes by a body's front, back and sides, or keeps something against its model space, need not ask how it is turned. Nothing changes for a body that stands as its character does.
    /// Says how that space has turned against the character since the last frame, the other way round: so turned, what was kept in it is where it was. Not at all, but for the moment it follows. </summary>
    public Quaternion FaceAsBody(float dt)
    {
        if (skel == null || facesAsBody || MathF.Abs(RootScale.X - RootScale.Z) > 1e-4f * WorldPerModel)
            return Quaternion.Identity;

        // How it would stand with the least tipping over from upright: said of one that lies as well, on its back or its belly.
        var body = BodyFrame.Of(this);
        var (cos, sin, sure) = (body.Side.X + body.Front.Z, body.Front.X - body.Side.Z, 1f + body.Up.Y);
        if (sure > 0.2f && float.IsFinite(cos + sin))
        {
            var turn = MathF.Atan2(sin, cos) / DeformMath.RadiansPerDegree;
            var off = MathF.Abs(MathF.IEEERemainder(turn - 90f * quarters, 360f));
            if (off > (quarters % 2 == 0 ? FacesWithin : 90f - FacesWithin) + FacesStays)
                quarters = MathF.Abs(turn) <= FacesWithin ? 0 : MathF.Abs(turn) >= 180f - FacesWithin ? 2 : turn > 0f ? 1 : 3;
        }

        // Followed softly, or whatever goes by it would jump: slow at both ends, for a body may turn far slower than this follows. One seen for the first time is as it is, and so is one whose character
        // was put the other way round in the same moment: in the world it faces as it did.
        var stays = Quaternion.Identity;
        var goal = quarters * 90f * DeformMath.RadiansPerDegree;
        if (insideTurn != goal)
        {
            var left = MathF.IEEERemainder(goal - insideTurn, MathF.Tau);
            if (facedRigs != Rigs || TurnedFrom(goal) < TurnedFrom(insideTurn))
            {
                (insideTurn, insideSpeed) = (goal, 0f);
            }
            else
            {
                var (was, to) = (insideTurn, insideTurn + left);
                insideTurn = DeformMath.Ease(insideTurn, to, ref insideSpeed, dt, dt < FacesTime ? FacesTime : 0f);
                stays = Quaternion.CreateFromAxisAngle(Vector3.UnitY, was - insideTurn);
                if (insideTurn == to)
                    insideTurn = goal;
            }
        }

        facedRigs = Rigs;
        if (insideTurn != 0f)
        {
            // A half turn to the bit: then all it does is change signs.
            inside = insideTurn == goal && quarters == 2 ? new Quaternion(0f, 1f, 0f, 0f) : Quaternion.CreateFromAxisAngle(Vector3.UnitY, insideTurn);
            insideBack = Quaternion.Conjugate(inside);
            facesAsBody = true;
            SettleSpaces();
        }

        facedLast = RootRotation;
        return stays;
    }

    /// <summary> How far the body's own space would be turned from where it was in the world the last time, with this turn inside its character: 0 for not at all, 1 for a half turn. </summary>
    private float TurnedFrom(float turn) => 1f - MathF.Abs(Quaternion.Dot(facedLast, CharacterRotation * Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn)));

    /// <summary> A bone as the pose in memory has it, in its character's model space, whatever <see cref="FaceAsBody"/> did. </summary>
    public bool TryGetAsGame(BoneRef bone, out Xform value)
    {
        if (!TryGet(bone, out value))
            return false;
        if (facesAsBody)
            (value.Pos, value.Rot) = (Vector3.Transform(value.Pos, inside), inside * value.Rot);
        return true;
    }

    private bool drawnElsewhere;
    private Vector3 gameRootPosition;
    private Quaternion gameRootRotation = Quaternion.Identity;

    /// <summary> True from <see cref="DrawAt"/> until <see cref="BakeDrawnAt"/> in this frame. </summary>
    public bool DrawnElsewhere => drawnElsewhere;

    /// <summary> Where the game has the root this frame, wherever the character is drawn. </summary>
    public Vector3 GameRootPosition => drawnElsewhere ? gameRootPosition : RootPosition;

    public Quaternion GameRootRotation => drawnElsewhere ? gameRootRotation : CharacterRotation;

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
            (gameRootPosition, gameRootRotation, drawnElsewhere) = (RootPosition, CharacterRotation, true);

        RootPosition = position;
        CharacterRotation = Quaternion.Normalize(rotation);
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
        var turn = Quaternion.Normalize(back * CharacterRotation);
        var drawnPosition = RootPosition;
        RootPosition = gameRootPosition;
        CharacterRotation = gameRootRotation;
        drawnElsewhere = false;
        SettleSpaces();
        var move = Vector3.Transform(drawnPosition - gameRootPosition, back) / safeScale;
        if (facesAsBody)
            (move, turn) = (Vector3.Transform(move, insideBack), insideBack * turn * inside);

        for (var p = 0; p < partialCount; p++)
        {
            if (poses[p] == null)
                continue;

            var count = poses[p]->ModelPose.Length;
            if (inTurn.Length < count)
                inTurn = [.. System.Linq.Enumerable.Range(0, count)];
            MoveStretch(p, inTurn, 0, count, -1, -1, Vector3.Zero, move, turn);
        }
    }

    /// <summary> Every bone in turn, for a move of whole skeletons by <see cref="MoveStretch"/>. </summary>
    private int[] inTurn = [];

    private void RestoreKeptPose()
    {
        if (ledgerCount == 0)
            return;

        if (ledgerSkeleton == (nint)skel)
        {
            var held = LaidIsHeld();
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
                if (held && k < laidCount || new ReadOnlySpan<byte>(current, sizeof(hkQsTransformf)).SequenceEqual(new ReadOnlySpan<byte>(&written, sizeof(hkQsTransformf))))
                {
                    *current = entry.Original;
                    RestoredTotal++;
                }
            }
        }

        ClearLedger();
    }

    /// <summary> True while a posing tool holds the pose that an animation was laid on. Then all of it goes back, also what the tool moved since: the game's pose is somewhere else altogether, and
    /// a hand that stayed would be metres from its arm. Told by how the bones are turned against those they hang on, for a tool that moves the chest moves all that hangs on it: the pose is held
    /// when most that the animation has otherwise than the game are as the animation has them. </summary>
    private bool LaidIsHeld()
    {
        if (laidCount == 0 || poses[0] == null || TreeOf(0) is not { } tree)
            return false;

        var data = poses[0]->ModelPose.Data;
        var count = Math.Min(poses[0]->ModelPose.Length, tree.Parents.Length);
        var (held, anew) = (0, 0);
        for (var k = 0; k < laidCount; k++)
        {
            ref var entry = ref ledger[k];
            if (entry.Partial != 0 || entry.Index >= count || tree.Parents[entry.Index] is not (>= 0 and var above) || above >= count || SlotOf(new BoneRef(0, above)) is not (> 0 and var slot))
                continue;

            ref var on = ref ledger[slot - 1];
            var written = Against(on.Written, entry.Written);
            if (MathF.Abs(Quaternion.Dot(written, Against(on.Original, entry.Original))) > 0.9999f)
                continue;

            if (MathF.Abs(Quaternion.Dot(written, Against(data[above], data[entry.Index]))) > 0.99999f)
                held++;
            else
                anew++;
        }

        return held > anew;

        static Quaternion Against(in hkQsTransformf on, in hkQsTransformf bone)
            => Quaternion.Conjugate(new Quaternion(on.Rotation.X, on.Rotation.Y, on.Rotation.Z, on.Rotation.W)) * new Quaternion(bone.Rotation.X, bone.Rotation.Y, bone.Rotation.Z, bone.Rotation.W);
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
        if (facesAsBody)
            (value.Pos, value.Rot) = (Vector3.Transform(value.Pos, insideBack), insideBack * value.Rot);
        return value.IsFinite;
    }

    /// <summary> The bone as the animation has it: as it was before this plugin first wrote it in this frame, which is the bone as it is now when nothing has written it yet.
    /// An animation <see cref="Lay">laid</see> on the body counts as the animation, whatever the game plays under it. </summary>
    public bool TryGetUnwritten(BoneRef bone, out Xform value)
    {
        if (!InRange(bone) || SlotOf(bone) is not (> 0 and var slot))
            return TryGet(bone, out value);

        var t = slot <= laidCount ? laid[slot - 1] : ledger[slot - 1].Original;
        value = new Xform(
            new Vector3(t.Translation.X, t.Translation.Y, t.Translation.Z),
            new Quaternion(t.Rotation.X, t.Rotation.Y, t.Rotation.Z, t.Rotation.W),
            new Vector3(t.Scale.X, t.Scale.Y, t.Scale.Z));
        if (facesAsBody)
            (value.Pos, value.Rot) = (Vector3.Transform(value.Pos, insideBack), insideBack * value.Rot);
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
        var (pos, rot) = facesAsBody ? (Vector3.Transform(value.Pos, inside), inside * value.Rot) : (value.Pos, value.Rot);
        after.Translation.X = pos.X;
        after.Translation.Y = pos.Y;
        after.Translation.Z = pos.Z;
        after.Rotation.X = rot.X;
        after.Rotation.Y = rot.Y;
        after.Rotation.Z = rot.Z;
        after.Rotation.W = rot.W;
        after.Scale.X = value.Scale.X;
        after.Scale.Y = value.Scale.Y;
        after.Scale.Z = value.Scale.Z;

        var slot = SlotOf(bone);
        if (slot == 0)
            slot = NewSlot(pose, bone.Partial, bone.Index);

        ledger[slot - 1].Written = after;
        *target = after;
    }

    /// <summary> A bone against the bone it hangs on, as the two are now: how it is turned, how far off it is, and its own size. </summary>
    public bool TryGetLocal(BoneRef bone, out Xform value)
    {
        if (!TryGet(bone, out value))
            return false;
        if (ParentOf(bone) is not { Valid: true } above)
            return true;
        if (!TryGet(above, out var on))
            return false;

        var back = Quaternion.Conjugate(on.Rot);
        value.Pos = Vector3.Transform(value.Pos - on.Pos, back);
        value.Rot = Quaternion.Normalize(back * value.Rot);
        return value.IsFinite;
    }

    /// <summary> An animation was laid on the body this frame: what the game plays under it is not seen. </summary>
    public bool Laid => laidCount > 0;

    /// <summary> For <see cref="Lay"/>: which of the bones it was given a bone of the main skeleton is, counted from 1; and for each bone the one that carries it, how that one was turned
    /// on the way, and where it was and is. </summary>
    private int[] laidAs = [], carriers = [];
    private Quaternion[] carryTurn = [];
    private Vector3[] carryFrom = [], carryTo = [];

    /// <summary> Lays an animation of Entwine's own on the body, before anything else is written in this frame: the bones given take the turn and the place they are given against the bone
    /// they hang on, and all that hangs on them goes along as it hung in the game's pose: the other bones of the main skeleton, the face, hair and gear. From then on the laid pose
    /// is what the animation has (<see cref="TryGetUnwritten"/>); the ledger puts the game's own back. False, with nothing changed, when the body cannot take it now. </summary>
    public bool Lay(ReadOnlySpan<LaidBone> bones)
    {
        if (skel == null || ledgerCount > 0 || bones.IsEmpty || poses[0] == null || TreeOf(0) is not { } tree)
            return false;

        var pose = poses[0];
        var count = Math.Min(pose->ModelPose.Length, tree.Order.Length);
        if (laidAs.Length < count)
        {
            (laidAs, carriers) = (new int[count], new int[count]);
            (carryTurn, carryFrom, carryTo) = (new Quaternion[count], new Vector3[count], new Vector3[count]);
        }

        for (var k = 0; k < bones.Length; k++)
        {
            if ((uint)bones[k].Index < (uint)count)
                laidAs[bones[k].Index] = k + 1;
        }

        // Down from the roots: a bone meets the one it hangs on where that has gone already.
        for (var k = 0; k < tree.Order.Length; k++)
        {
            var index = tree.Order[k];
            if (index >= count)
                continue;

            int above = tree.Parents[index];
            var carrier = above >= 0 && above < count ? carriers[above] : -1;
            carriers[index] = carrier;
            var given = laidAs[index];
            if (given == 0 && carrier < 0)
                continue;

            var bone = new BoneRef(0, index);
            if (!TryGet(bone, out var was))
                continue;

            var now = was;
            if (given > 0)
            {
                ref readonly var laying = ref bones[given - 1];
                var on = above >= 0 && above < count && TryGet(new BoneRef(0, above), out var parent) ? parent : new Xform(Vector3.Zero, Quaternion.Identity, Vector3.One);
                now = new Xform(on.Pos + Vector3.Transform(laying.At, on.Rot), Quaternion.Normalize(on.Rot * laying.Turn), laying.Size);
                if (Sane(now))
                    (carriers[index], carryTurn[index], carryFrom[index], carryTo[index]) = (index, Quaternion.Normalize(now.Rot * Quaternion.Conjugate(was.Rot)), was.Pos, now.Pos);
                else
                    given = 0;
            }

            if (given == 0)
            {
                if (carrier < 0)
                    continue;
                now.Pos = carryTo[carrier] + Vector3.Transform(was.Pos - carryFrom[carrier], carryTurn[carrier]);
                now.Rot = Quaternion.Normalize(carryTurn[carrier] * was.Rot);
            }

            Set(bone, now);
        }

        for (var k = 0; k < bones.Length; k++)
        {
            if ((uint)bones[k].Index < (uint)count)
                laidAs[bones[k].Index] = 0;
        }

        BuildAnchors();
        foreach (var (partial, root, anchor) in anchors)
        {
            if ((uint)anchor < (uint)count && carriers[anchor] is >= 0 and var carrier)
                MoveHung(partial, root, carryFrom[carrier], carryTo[carrier], carryTurn[carrier]);
        }

        if (laid.Length < ledgerCount)
            laid = new hkQsTransformf[ledger.Length];
        for (var k = 0; k < ledgerCount; k++)
            laid[k] = ledger[k].Written;
        laidCount = ledgerCount;
        return laidCount > 0;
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

        if (facesAsBody)
            (oldPivot, newPivot, turn) = (Vector3.Transform(oldPivot, inside), Vector3.Transform(newPivot, inside), inside * turn * insideBack);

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

    /// <summary> Where the body itself stands, the ground below its hips: an animation may have it a good way from the place of its character. </summary>
    public Vector3 StandsAt => BodyFrame.At(this, "j_kosi", out var hips) ? ToWorld(hips with { Y = 0f }) : RootPosition;

    /// <summary> Where the body stands now, for reading points into its model space after this editor is gone. </summary>
    public ModelSpace Space => new(RootPosition, rootBack, safeScale, WorldPerModel);

    private Quaternion rootBack = Quaternion.Identity;
    private Vector3 safeScale = Vector3.One;

    private void SettleSpaces()
    {
        RootRotation = facesAsBody ? CharacterRotation * inside : CharacterRotation;
        rootBack = Quaternion.Conjugate(RootRotation);
        WorldPerModel = (MathF.Abs(RootScale.X) + MathF.Abs(RootScale.Y) + MathF.Abs(RootScale.Z)) / 3f;
        safeScale = new Vector3(
            MathF.Abs(RootScale.X) > 1e-4f ? RootScale.X : 1f,
            MathF.Abs(RootScale.Y) > 1e-4f ? RootScale.Y : 1f,
            MathF.Abs(RootScale.Z) > 1e-4f ? RootScale.Z : 1f);
    }
}
