using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Entwine.Cum;

namespace Entwine.Anims;

/// <summary> The bones a clip is played on: their names, parents and rest, from a skeleton file or from a body in the game. </summary>
internal sealed class ClipBody
{
    /// <summary> Whose skeleton it is: 801 for c0801, as the animation files have it. </summary>
    public int Model;
    public string[] Names = [];
    public int[] Parents = [];
    public QsTransform[] Rest = [];

    private Dictionary<string, int>? byName;
    private ulong print;

    /// <summary> A number for the bones as they are, never 0: another skeleton for the same body has another one, and what was seen of a clip on the old one says nothing any more. </summary>
    public ulong Print
    {
        get
        {
            if (print != 0)
                return print;

            // Fowler, Noll and Vo's sum.
            var sum = 14695981039346656037ul;
            void Add(ReadOnlySpan<byte> bytes)
            {
                foreach (var b in bytes)
                    sum = (sum ^ b) * 1099511628211ul;
                sum = (sum ^ 0xFF) * 1099511628211ul;
            }

            foreach (var name in Names)
                Add(MemoryMarshal.AsBytes(name.AsSpan()));
            Add(MemoryMarshal.AsBytes(Parents.AsSpan()));
            Add(MemoryMarshal.AsBytes(Rest.AsSpan()));
            return print = Math.Max(sum, 1);
        }
    }

    public int IndexOf(string bone)
    {
        if (byName == null)
        {
            var made = new Dictionary<string, int>(Names.Length, StringComparer.Ordinal);
            for (var i = 0; i < Names.Length; i++)
                made.TryAdd(Names[i], i);
            byName = made;
        }

        return byName.GetValueOrDefault(bone, -1);
    }

    public static ClipBody From(HavokSkeleton skeleton, int model)
    {
        var body = new ClipBody { Model = model, Parents = skeleton.Parents, Rest = skeleton.ReferencePose, Names = new string[skeleton.Bones.Length] };
        for (var i = 0; i < body.Names.Length; i++)
            body.Names[i] = skeleton.Bones[i].Name;
        return body;
    }

    /// <summary> From a skeleton file (.sklb). </summary>
    public static ClipBody Read(ReadOnlySpan<byte> sklb)
    {
        var file = SklbFile.Read(sklb);
        // The high half says what kind of model it is; people have 0 there.
        return From(HavokSkeleton.Read(HkTagfile.Read(file.Havok)), (int)(file.SkeletonId & 0xFFFF));
    }
}
