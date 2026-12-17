using System;
using System.IO;
using System.Numerics;

namespace Entwine.Cum;

/// <summary> One bone of a Havok skeleton. </summary>
internal readonly record struct HkBone(string Name, bool LockTranslation);

/// <summary> A rest pose of one bone, relative to its parent: hkQsTransform, translation, rotation and scale (w of each as the file has it). </summary>
internal readonly record struct QsTransform(Vector4 Translation, Quaternion Rotation, Vector4 Scale)
{
    public static readonly QsTransform Identity = new(Vector4.Zero, Quaternion.Identity, Vector4.One);

    private Vector3 Move => new(Translation.X, Translation.Y, Translation.Z);

    private Vector3 Size => new(Scale.X, Scale.Y, Scale.Z);

    /// <summary> This one, then <paramref name="child"/> in its space: how Havok puts a bone's rest on its parent's. </summary>
    public QsTransform Then(QsTransform child)
    {
        var move = Move + Vector3.Transform(Size * child.Move, Rotation);
        var size = Size * child.Size;
        return new QsTransform(new Vector4(move, 0f), Quaternion.Normalize(Rotation * child.Rotation), new Vector4(size, 1f));
    }

    /// <summary> The transform that undoes this one: <c>Then(Inverse())</c> is no move, no turn and scale 1 (exact for an even scale). </summary>
    public QsTransform Inverse()
    {
        var turn = Quaternion.Conjugate(Quaternion.Normalize(Rotation));
        var size = Vector3.One / Size;
        var move = -(size * Vector3.Transform(Move, turn));
        return new QsTransform(new Vector4(move, 0f), turn, new Vector4(size, 1f));
    }
}

/// <summary>
/// The skeleton of a tagfile, read out: hkRootLevelContainer, its hkaAnimationContainer, and that one's first hkaSkeleton.
/// The arrays are copies; <see cref="CumSkeleton"/> edits the objects themselves.
/// </summary>
internal sealed class HavokSkeleton
{
    public string? Name;
    public int[] Parents = [];
    public HkBone[] Bones = [];
    public QsTransform[] ReferencePose = [];
    public float[] ReferenceFloats = [];
    public string?[] FloatSlots = [];
    public int LocalFrames;

    /// <summary> The root container's named variants (name, class name). </summary>
    public (string? Name, string? ClassName)[] Variants = [];

    /// <summary> How many skeletons and animations the animation container holds. </summary>
    public int Skeletons, Animations;

    /// <summary> The hkaSkeleton object of a tagfile: by the container's first skeleton, else the first one in the file. </summary>
    public static HkObject Find(HkTagfile file)
    {
        foreach (var obj in file.Objects)
        {
            if (obj.Class.Name != "hkRootLevelContainer" || obj.Get("namedVariants") is not HkArray { Items: HkObject[] variants })
                continue;

            foreach (var variant in variants)
            {
                if (variant.Get("variant") is not HkRef at || file.Resolve(at) is not { } container || container.Class.Name != "hkaAnimationContainer")
                    continue;
                if (container.Get("skeletons") is HkArray { Count: > 0, Items: HkRef[] skeletons } && file.Resolve(skeletons[0]) is { } skeleton
                    && skeleton.Class.Name == "hkaSkeleton")
                    return skeleton;
            }
        }

        foreach (var obj in file.Objects)
            if (obj.Class.Name == "hkaSkeleton")
                return obj;

        throw new InvalidDataException("the Havok data holds no skeleton (hkaSkeleton)");
    }

    public static HavokSkeleton Read(HkTagfile file)
    {
        var skeleton = Find(file);
        var read = new HavokSkeleton { Name = skeleton.Get("name") as string };

        var parents = Ints(skeleton, "parentIndices");
        read.Parents = new int[parents.Length];
        for (var i = 0; i < parents.Length; i++)
            read.Parents[i] = (int)parents[i];

        var bones = skeleton.Get("bones") is HkArray { Items: HkObject[] b } ? b : [];
        read.Bones = new HkBone[bones.Length];
        for (var i = 0; i < bones.Length; i++)
            read.Bones[i] = new HkBone(bones[i].Get("name") as string ?? "", bones[i].Get("lockTranslation") is byte and not 0);

        var pose = Floats(skeleton, "referencePose");
        read.ReferencePose = new QsTransform[pose.Length / 12];
        for (var i = 0; i < read.ReferencePose.Length; i++)
        {
            var f = pose.AsSpan(12 * i, 12);
            read.ReferencePose[i] = new QsTransform(new Vector4(f[0], f[1], f[2], f[3]), new Quaternion(f[4], f[5], f[6], f[7]), new Vector4(f[8], f[9], f[10], f[11]));
        }

        read.ReferenceFloats = Floats(skeleton, "referenceFloats");
        read.FloatSlots = skeleton.Get("floatSlots") is HkArray { Items: string?[] slots } ? slots : [];
        read.LocalFrames = skeleton.Get("localFrames") is HkArray frames ? frames.Count : 0;

        foreach (var obj in file.Objects)
        {
            if (obj.Class.Name == "hkRootLevelContainer" && obj.Get("namedVariants") is HkArray { Items: HkObject[] variants })
            {
                read.Variants = new (string?, string?)[variants.Length];
                for (var i = 0; i < variants.Length; i++)
                    read.Variants[i] = (variants[i].Get("name") as string, variants[i].Get("className") as string);
            }
            else if (obj.Class.Name == "hkaAnimationContainer")
            {
                read.Skeletons = obj.Get("skeletons") is HkArray s ? s.Count : 0;
                read.Animations = obj.Get("animations") is HkArray a ? a.Count : 0;
            }
        }

        if (read.Bones.Length != read.Parents.Length || read.ReferencePose.Length != read.Parents.Length)
            throw new InvalidDataException($"the skeleton has {read.Bones.Length} bones, {read.Parents.Length} parents and {read.ReferencePose.Length} rest poses");

        for (var i = 0; i < read.Parents.Length; i++)
            if (read.Parents[i] < -1 || read.Parents[i] >= i)
                throw new InvalidDataException($"bone {i} has parent {read.Parents[i]}");

        return read;
    }

    /// <summary> A bone's rest in the model's own space: the rests of its parents and its own, one on the other. </summary>
    public QsTransform ModelRest(int bone)
    {
        var rest = ReferencePose[bone];
        for (var parent = Parents[bone]; parent >= 0; parent = Parents[parent])
            rest = ReferencePose[parent].Then(rest);
        return rest;
    }

    public int IndexOf(string bone)
    {
        for (var i = 0; i < Bones.Length; i++)
            if (Bones[i].Name == bone)
                return i;
        return -1;
    }

    private static long[] Ints(HkObject obj, string member) => obj.Get(member) is HkArray { Items: long[] ints } ? ints : [];

    private static float[] Floats(HkObject obj, string member) => obj.Get(member) is HkArray { Items: float[] floats } ? floats : [];
}
