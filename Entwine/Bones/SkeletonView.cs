using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using ObjectType = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType;

namespace Entwine.Bones;

/// <summary>
/// A whole skeleton read for display: every bone's name, what it hangs on, and where it is in the world right now.
/// Read-only. Used to draw the clickable skeleton and to tell which ready-made parts a body has the bones for.
/// </summary>
internal sealed unsafe class SkeletonView
{
    private const int LivePose = 0;
    private const int MaxPartials = 32;

    // The skeleton and its Havok rigs, as pointers: while they are the same objects the names cannot have changed.
    private readonly nint[] signature = new nint[MaxPartials + 1];
    private readonly int[] firstNode = new int[MaxPartials];

    public BoneTree Tree { get; private set; } = new();

    /// <summary> World position per bone of <see cref="Tree"/>, valid where <see cref="Valid"/> says so. </summary>
    public Vector3[] World { get; private set; } = [];

    public bool[] Valid { get; private set; } = [];

    /// <summary> Every bone name on the body. </summary>
    public HashSet<string> Names { get; } = new(StringComparer.Ordinal);

    /// <summary> True when the last <see cref="Refresh"/> found a different skeleton than the one before. </summary>
    public bool LayoutChanged { get; private set; }

    public bool HasSkeleton { get; private set; }

    /// <summary> Reads the character's bones as they are right now. False when there is no skeleton to read. </summary>
    public bool Refresh(GameObject* actor)
    {
        LayoutChanged = false;
        HasSkeleton = false;

        if (actor == null)
            return false;

        var draw = actor->DrawObject;
        if (draw == null || draw->GetObjectType() != ObjectType.CharacterBase)
            return false;

        return Refresh(((CharacterBase*)draw)->Skeleton);
    }

    /// <summary> Reads a skeleton's bones as they are right now. False when there is nothing to read. </summary>
    public bool Refresh(Skeleton* skeleton)
    {
        LayoutChanged = false;
        HasSkeleton = false;
        if (skeleton == null || skeleton->PartialSkeletons == null || skeleton->PartialSkeletonCount == 0)
            return false;

        var count = Math.Min((int)skeleton->PartialSkeletonCount, MaxPartials);

        var same = signature[0] == (nint)skeleton;
        signature[0] = (nint)skeleton;
        for (var p = 0; p < MaxPartials; p++)
        {
            nint rig = 0;
            if (p < count)
            {
                var pose = skeleton->PartialSkeletons[p].GetHavokPose(LivePose);
                if (pose != null && pose->Skeleton != null && pose->ModelPose.Data != null && pose->Skeleton->Bones.Data != null)
                    rig = (nint)pose->Skeleton;
            }

            if (signature[p + 1] != rig)
                same = false;
            signature[p + 1] = rig;
        }

        if (!same)
        {
            var tree = new BoneTree();
            Names.Clear();
            for (var p = 0; p < count; p++)
            {
                firstNode[p] = tree.Count;
                if (signature[p + 1] == 0)
                    continue;

                var rig = skeleton->PartialSkeletons[p].GetHavokPose(LivePose)->Skeleton;
                var parents = rig->ParentIndices;
                for (var i = 0; i < rig->Bones.Length; i++)
                {
                    var name = rig->Bones.Data[i].Name.String ?? string.Empty;
                    int parent = parents.Data != null && i < parents.Length ? parents.Data[i] : -1;
                    tree.Add(name, p, i, parent >= 0 && parent < i ? firstNode[p] + parent : -1);
                    if (name.Length > 0)
                        Names.Add(name);
                }
            }

            Tree = tree;
            World = new Vector3[tree.Count];
            Valid = new bool[tree.Count];
            LayoutChanged = true;
        }

        Vector3 rootPosition = skeleton->Transform.Position;
        Quaternion rootRotation = skeleton->Transform.Rotation;
        Vector3 rootScale = skeleton->Transform.Scale;

        for (var node = 0; node < Tree.Count; node++)
        {
            var bone = Tree[node];
            Valid[node] = false;
            if (bone.Partial >= count || signature[bone.Partial + 1] == 0)
                continue;

            var pose = skeleton->PartialSkeletons[bone.Partial].GetHavokPose(LivePose);
            if (pose == null || pose->ModelPose.Data == null || bone.Index >= pose->ModelPose.Length)
                continue;

            var t = pose->ModelPose.Data + bone.Index;
            var world = rootPosition + Vector3.Transform(new Vector3(t->Translation.X, t->Translation.Y, t->Translation.Z) * rootScale, rootRotation);
            if (!float.IsFinite(world.X + world.Y + world.Z))
                continue;

            World[node] = world;
            Valid[node] = true;
        }

        HasSkeleton = true;
        return true;
    }

    /// <summary> Every bone name, grouped by partial skeleton, for the event log. </summary>
    public string DescribeBones()
    {
        var text = new StringBuilder();
        var partial = -1;
        for (var node = 0; node < Tree.Count; node++)
        {
            var bone = Tree[node];
            if (bone.Partial != partial)
            {
                partial = bone.Partial;
                text.Append(text.Length > 0 ? " | " : string.Empty).Append("skeleton ").Append(partial).Append(": ");
            }
            else
            {
                text.Append(' ');
            }

            text.Append(bone.Name);
            if (bone.Parent >= 0)
                text.Append('<').Append(Tree[bone.Parent].Name);
        }

        return text.ToString();
    }
}
