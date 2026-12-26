using System;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.Havok.Animation.Rig;

namespace Entwine.Deform;

/// <summary> What a posing tool changed on the main skeleton this frame: seen just before and just after it, each bone against the one it hangs on. </summary>
internal sealed unsafe partial class PoseEditor
{
    /// <summary> The game's own mark for a bone whose place in model space has to be worked out anew. </summary>
    private const uint ModelStale = 2;

    /// <summary> Less than this is no change, in radians and in metres. </summary>
    private const float LeastTurn = 0.004f, LeastShift = 0.0005f;

    private Xform[] seenBefore = [], seenAfter = [], seenModel = [];
    private int seenBones;
    private nint seenPose;
    private bool sawBefore, sawAfter;

    /// <summary> What a posing tool changed on this body is known for this frame, if only that it is nothing. </summary>
    public bool KnowsEdits { get; private set; }

    /// <summary> To be called just before posing tools put their changes on the bones, and again (<paramref name="after"/>) right after: reads the pose and writes nothing. </summary>
    public void SeeEdits(Skeleton* found, bool after)
    {
        var pose = found != null && found->PartialSkeletons != null && found->PartialSkeletonCount > 0 ? found->PartialSkeletons[0].GetHavokPose(LivePose) : null;
        if (!after)
        {
            sawAfter = false;
            sawBefore = pose != null && ReadLocals(pose, ref seenBefore, out seenBones);
            seenPose = (nint)pose;
            return;
        }

        sawAfter = sawBefore && pose != null && (nint)pose == seenPose && ReadLocals(pose, ref seenAfter, out var bones) && bones == seenBones;
        sawBefore = false;
    }

    /// <summary> With the frame's own beginning: what was seen belongs to it, once. </summary>
    private void TakeEdits()
    {
        KnowsEdits = sawAfter && poses[0] != null && (nint)poses[0] == seenPose;
        sawAfter = false;
    }

    /// <summary> How a posing tool has this bone otherwise than it was, against the bone it hangs on: turned by so much in its own axes, and so far off. False for a bone it left as it was. </summary>
    public bool TryGetEdit(BoneRef bone, out Quaternion turn, out Vector3 shift)
    {
        (turn, shift) = (Quaternion.Identity, Vector3.Zero);
        if (!KnowsEdits || bone.Partial != 0 || (uint)bone.Index >= (uint)seenBones)
            return false;

        ref readonly var was = ref seenBefore[bone.Index];
        ref readonly var now = ref seenAfter[bone.Index];
        var turned = Quaternion.Normalize(Quaternion.Conjugate(was.Rot) * now.Rot);
        var shifted = now.Pos - was.Pos;
        if (!float.IsFinite(turned.X + turned.Y + turned.Z + turned.W) || !float.IsFinite(shifted.X + shifted.Y + shifted.Z))
            return false;

        var turns = 2f * new Vector3(turned.X, turned.Y, turned.Z).Length() > LeastTurn;
        var shifts = shifted.LengthSquared() > LeastShift * LeastShift;
        if (turns)
            turn = turned.W < 0f ? -turned : turned;
        if (shifts)
            shift = shifted;
        return turns || shifts;
    }

    /// <summary> Every bone against the one it hangs on, from where the pose has it in model space; one that is stale there is worked out from its parent, as the game does when it asks for it. </summary>
    private bool ReadLocals(hkaPose* pose, ref Xform[] into, out int count)
    {
        count = 0;
        var rig = pose->Skeleton;
        if (rig == null || pose->ModelPose.Data == null || rig->ParentIndices.Data == null)
            return false;

        var bones = Math.Min(pose->ModelPose.Length, rig->ParentIndices.Length);
        var stale = pose->ModelInSync == 0;
        if (bones <= 0 || stale && (pose->BoneFlags.Data == null || pose->BoneFlags.Length < bones || pose->LocalPose.Data == null || pose->LocalPose.Length < bones))
            return false;

        if (into.Length < bones)
            into = new Xform[bones];
        if (seenModel.Length < bones)
            seenModel = new Xform[bones];

        for (var i = 0; i < bones; i++)
        {
            int parent = rig->ParentIndices.Data[i];
            // The game's own rigs have every parent before its children.
            if (parent >= i)
                return false;

            var on = parent >= 0 ? seenModel[parent] : new Xform(Vector3.Zero, Quaternion.Identity, Vector3.One);
            var t = stale && (pose->BoneFlags.Data[i] & ModelStale) != 0 ? pose->LocalPose.Data + i : null;
            var local = t != null;
            if (!local)
                t = pose->ModelPose.Data + i;
            var bone = new Xform(new Vector3(t->Translation.X, t->Translation.Y, t->Translation.Z), new Quaternion(t->Rotation.X, t->Rotation.Y, t->Rotation.Z, t->Rotation.W), Vector3.One);
            if (local)
            {
                into[i] = bone;
                seenModel[i] = new Xform(on.Pos + Vector3.Transform(bone.Pos, on.Rot), Quaternion.Normalize(on.Rot * bone.Rot), Vector3.One);
            }
            else
            {
                var back = Quaternion.Conjugate(on.Rot);
                into[i] = new Xform(Vector3.Transform(bone.Pos - on.Pos, back), Quaternion.Normalize(back * bone.Rot), Vector3.One);
                seenModel[i] = bone;
            }
        }

        count = bones;
        return true;
    }
}
