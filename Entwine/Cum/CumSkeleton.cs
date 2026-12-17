using System;
using System.IO;

namespace Entwine.Cum;

/// <summary>
/// The stand-in's skeleton: the host monster's own bones, unchanged and in their order so its idle still fits, then 256 bones
/// j_cum_000 to j_cum_255, each a child of the host's root bone, resting where the model's own space has nothing (no move, no
/// turn, scale 1): the cum model is made for that. The plugin poses those bones every frame; each piece hangs on one of them.
/// The skeleton's animation layers (the header's hpla part) stay as the host has them, so the cum bones are in no layer.
/// </summary>
internal static class CumSkeleton
{
    public const int Count = 256;
    public const string Prefix = "j_cum_";

    /// <summary>
    /// The cum bones are put in none of the host's animation layers: no animation of the host moves them, and every frame the
    /// plugin writes all 256 anyway. The header with its layers is kept byte for byte.
    /// </summary>
    public const bool InLayers = false;

    /// <summary> j_cum_000 to j_cum_255, made once. </summary>
    public static readonly string[] Names = MakeNames();

    private static string[] MakeNames()
    {
        var names = new string[Count];
        for (var i = 0; i < Count; i++)
            names[i] = $"{Prefix}{i:D3}";
        return names;
    }

    /// <summary> A new .sklb from the host's own: its header and Havok data as they were, with the cum bones added to its skeleton. </summary>
    public static byte[] Build(ReadOnlySpan<byte> hostSklb)
    {
        var sklb = SklbFile.Read(hostSklb);
        var file = HkTagfile.Read(sklb.Havok);
        var host = HavokSkeleton.Read(file);
        foreach (var bone in host.Bones)
            if (bone.Name.StartsWith(Prefix, StringComparison.Ordinal))
                throw new InvalidDataException($"the host skeleton already has a bone {bone.Name}");

        var root = Array.IndexOf(host.Parents, -1);
        if (root < 0)
            throw new InvalidDataException("the host skeleton has no root bone");

        var skeleton = HavokSkeleton.Find(file);
        var hostCount = host.Bones.Length;
        var total = hostCount + Count;

        var (parents, hostParents) = Items<long>(skeleton, "parentIndices");
        var parentItems = new long[total];
        hostParents.CopyTo(parentItems, 0);
        parentItems.AsSpan(hostCount).Fill(root);
        parents.Items = parentItems;
        parents.Count = total;

        var (bones, hostBones) = Items<HkObject>(skeleton, "bones");
        var boneItems = new HkObject[total];
        hostBones.CopyTo(boneItems, 0);
        var template = hostBones[0];
        for (var i = 0; i < Count; i++)
        {
            var bone = new HkObject(template.Class);
            bone.Set("name", Names[i]);
            if (template.Get("lockTranslation") != null)
                bone.Set("lockTranslation", (byte)0);
            boneItems[hostCount + i] = bone;
        }

        bones.Items = boneItems;
        bones.Count = total;

        // Each cum bone rests where the model's own space has nothing: under the root, that is the root's rest undone.
        var rest = host.ModelRest(root).Inverse();
        var (pose, hostPose) = Items<float>(skeleton, "referencePose");
        var poseItems = new float[12 * total];
        hostPose.CopyTo(poseItems, 0);
        for (var i = hostCount; i < total; i++)
        {
            var at = poseItems.AsSpan(12 * i, 12);
            (at[0], at[1], at[2], at[3]) = (Plain(rest.Translation.X), Plain(rest.Translation.Y), Plain(rest.Translation.Z), 0f);
            (at[4], at[5], at[6], at[7]) = (Plain(rest.Rotation.X), Plain(rest.Rotation.Y), Plain(rest.Rotation.Z), Plain(rest.Rotation.W));
            (at[8], at[9], at[10], at[11]) = (Plain(rest.Scale.X), Plain(rest.Scale.Y), Plain(rest.Scale.Z), 1f);
        }

        pose.Items = poseItems;
        pose.Count = total;

        var havok = file.Write();
        var tail = sklb.Havok.AsSpan(file.Length);
        sklb.Havok = new byte[havok.Length + tail.Length];
        havok.CopyTo(sklb.Havok, 0);
        tail.CopyTo(sklb.Havok.AsSpan(havok.Length));
        return sklb.Write();
    }

    /// <summary> Zero without a sign: undoing a root at rest gives -0, which is the same but not the same bytes. </summary>
    private static float Plain(float value) => value == 0f ? 0f : value;

    private static (HkArray Array, T[] Items) Items<T>(HkObject obj, string member) =>
        obj.Get(member) is HkArray { Items: T[] items } array ? (array, items) : throw new InvalidDataException($"the skeleton's {member} is not as expected");
}
