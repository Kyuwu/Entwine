using System.Collections.Generic;
using System.Numerics;
using System.Text;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.Havok.Animation.Rig;
using ObjectType = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType;

namespace Entwine.Bones;

/// <summary>
/// One named bone on a character. Read-only: nothing in here writes to the game.
/// </summary>
/// <remarks>
/// The path is GameObject.DrawObject (a CharacterBase) -> Skeleton -> PartialSkeletons[i] -> hkaPose 0 -> ModelPose[bone].
/// Model space becomes world space through Skeleton.Transform, the draw object's world transform as the skeleton holds it.
/// </remarks>
internal sealed unsafe class BoneSlot
{
    // The pose every posing plugin treats as the live one.
    private const int LivePose = 0;

    // Frames to wait before searching the same skeleton again for a name it does not have.
    private const int RetryFrames = 30;

    private string name = string.Empty;
    private byte[] nameUtf8 = [0];

    // Where the bone was last found. Checked again on every read, never trusted blindly.
    private nint skeleton;
    private nint havokSkeleton;
    private int partial = -1;
    private int index = -1;
    private int retryIn;

    public string Name
    {
        get => name;
        set
        {
            value ??= string.Empty;
            if (value == name)
                return;

            name = value;
            nameUtf8 = Encoding.UTF8.GetBytes(value + '\0');
            Invalidate();
        }
    }

    public void Invalidate()
    {
        skeleton = 0;
        partial = -1;
        retryIn = 0;
    }

    public BoneSample Read(GameObject* actor)
    {
        var sample = default(BoneSample);

        var skel = GetSkeleton(actor, out sample.Status);
        if (skel == null)
            return sample;

        if (nameUtf8.Length <= 1 || !Locate(skel))
        {
            sample.Status = BoneStatus.BoneNotFound;
            return sample;
        }

        var pose = skel->PartialSkeletons[partial].GetHavokPose(LivePose);
        var bone = pose->ModelPose.Data[index];

        var modelPosition = new Vector3(bone.Translation.X, bone.Translation.Y, bone.Translation.Z);
        var modelRotation = new Quaternion(bone.Rotation.X, bone.Rotation.Y, bone.Rotation.Z, bone.Rotation.W);
        var modelScale = new Vector3(bone.Scale.X, bone.Scale.Y, bone.Scale.Z);

        Vector3 rootPosition = skel->Transform.Position;
        Quaternion rootRotation = skel->Transform.Rotation;
        Vector3 rootScale = skel->Transform.Scale;

        var position = rootPosition + Vector3.Transform(modelPosition * rootScale, rootRotation);
        var rotation = rootRotation * modelRotation;

        if (!IsFinite(position) || !IsFinite(rotation) || rotation.LengthSquared() < 1e-8f)
        {
            sample.Status = BoneStatus.PoseNotReady;
            return sample;
        }

        sample.Status = BoneStatus.Ok;
        sample.Position = position;
        sample.Rotation = Quaternion.Normalize(rotation);
        sample.Scale = modelScale * rootScale;
        sample.ModelPosition = modelPosition;
        sample.Partial = partial;
        sample.Index = index;
        return sample;
    }

    /// <summary> Every bone name on the character, for the picker. </summary>
    public static List<string> ListBoneNames(GameObject* actor)
    {
        var names = new List<string>();
        var skel = GetSkeleton(actor, out _);
        if (skel == null)
            return names;

        var seen = new HashSet<string>();
        for (var p = 0; p < skel->PartialSkeletonCount; p++)
        {
            var pose = skel->PartialSkeletons[p].GetHavokPose(LivePose);
            if (pose == null || pose->Skeleton == null || pose->Skeleton->Bones.Data == null)
                continue;

            var bones = pose->Skeleton->Bones;
            for (var i = 0; i < bones.Length; i++)
            {
                var boneName = bones.Data[i].Name.String;
                if (!string.IsNullOrEmpty(boneName) && seen.Add(boneName))
                    names.Add(boneName);
            }
        }

        return names;
    }

    private static Skeleton* GetSkeleton(GameObject* actor, out BoneStatus status)
    {
        if (actor == null)
        {
            status = BoneStatus.NoCharacter;
            return null;
        }

        var draw = actor->DrawObject;
        if (draw == null)
        {
            status = BoneStatus.NoModel;
            return null;
        }

        if (draw->GetObjectType() != ObjectType.CharacterBase)
        {
            status = BoneStatus.NotACharacterModel;
            return null;
        }

        var skel = ((CharacterBase*)draw)->Skeleton;
        if (skel == null || skel->PartialSkeletons == null || skel->PartialSkeletonCount == 0)
        {
            status = BoneStatus.NoSkeleton;
            return null;
        }

        status = BoneStatus.Ok;
        return skel;
    }

    private bool Locate(Skeleton* skel)
    {
        if ((nint)skel == skeleton && partial >= 0 && partial < skel->PartialSkeletonCount)
        {
            var pose = skel->PartialSkeletons[partial].GetHavokPose(LivePose);
            if (pose != null
                && (nint)pose->Skeleton == havokSkeleton
                && pose->ModelPose.Data != null
                && index < pose->ModelPose.Length
                && NameMatches(pose->Skeleton, index))
                return true;
        }

        // A skeleton searched recently without success is left alone for a few frames.
        if ((nint)skel == skeleton && partial < 0 && retryIn > 0)
        {
            retryIn--;
            return false;
        }

        skeleton = (nint)skel;
        partial = -1;

        for (var p = 0; p < skel->PartialSkeletonCount; p++)
        {
            var pose = skel->PartialSkeletons[p].GetHavokPose(LivePose);
            if (pose == null || pose->Skeleton == null || pose->ModelPose.Data == null)
                continue;

            var havok = pose->Skeleton;
            if (havok->Bones.Data == null)
                continue;

            var count = System.Math.Min(havok->Bones.Length, pose->ModelPose.Length);
            for (var i = 0; i < count; i++)
            {
                if (!NameMatches(havok, i))
                    continue;

                havokSkeleton = (nint)havok;
                partial = p;
                index = i;
                return true;
            }
        }

        retryIn = RetryFrames;
        return false;
    }

    private bool NameMatches(hkaSkeleton* havok, int boneIndex)
    {
        if (havok == null || havok->Bones.Data == null || boneIndex < 0 || boneIndex >= havok->Bones.Length)
            return false;

        // hkStringPtr keeps a flag in the lowest bit of the pointer.
        var text = (byte*)((ulong)havok->Bones.Data[boneIndex].Name.StringAndFlag & ~1UL);
        if (text == null)
            return false;

        // nameUtf8 ends with a zero, so the comparison stops at the end of the shorter string.
        for (var k = 0; k < nameUtf8.Length; k++)
        {
            if (text[k] != nameUtf8[k])
                return false;
        }

        return true;
    }

    private static bool IsFinite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    private static bool IsFinite(Quaternion q) => float.IsFinite(q.X) && float.IsFinite(q.Y) && float.IsFinite(q.Z) && float.IsFinite(q.W);
}
