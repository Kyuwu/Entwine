using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Numerics;
using System.Text;

namespace Entwine.Deform;

/// <summary> What a model file (.mdl, versions 5 and 6) says about where its skin is. </summary>
internal sealed class MdlGeometry
{
    public const uint Version5 = 0x01000005;
    public const uint Version6 = 0x01000006;

    /// <summary> No bone: an influence that carries nothing. </summary>
    public const ushort NoBone = ushort.MaxValue;

    /// <summary> One switchable part of a mesh: a run of its triangles, shown while all its attributes are on. </summary>
    public readonly record struct Part(int Start, int Count, uint AttributeMask);

    public sealed class Mesh
    {
        public Vector3[] Positions = [];

        /// <summary> How many bones can carry one vertex: 4 or 8, or 0 for a mesh no bone carries. </summary>
        public int Influences;

        /// <summary> For every vertex, <see cref="Influences"/> entries: which of the model's bones (<see cref="MdlGeometry.Bones"/>), or <see cref="NoBone"/>. </summary>
        public ushort[] BoneOf = [];

        /// <summary> For every vertex, <see cref="Influences"/> entries: how much of it that bone carries, 0 to 255. </summary>
        public byte[] Weights = [];

        /// <summary> Triangles, three entries each, counted in this mesh's own vertices. </summary>
        public ushort[] Indices = [];

        /// <summary> The mesh's switchable parts. </summary>
        public Part[] Parts = [];

        /// <summary> Only read for drawing it: which way each vertex faces, where it is on the textures, and which of the model's materials it is made of. </summary>
        public Vector3[] Normals = [];
        public Vector2[] Uvs = [];
        public int Material;
    }

    public uint Version;
    public string[] Bones = [];
    public string[] Attributes = [];
    public Mesh[] Meshes = [];

    /// <summary> How many vertices the meshes have together. </summary>
    public int VertexCount
    {
        get
        {
            var count = 0;
            foreach (var mesh in Meshes)
                count += mesh.Positions.Length;
            return count;
        }
    }

    /// <summary> Reads a model file; with "looks" also what it takes to draw it. </summary>
    public static MdlGeometry? Parse(byte[]? data, out string why, bool looks = false)
    {
        if (data == null || data.Length < 68)
        {
            why = "not a model file (too short)";
            return null;
        }

        try
        {
            return Read(data, out why, looks);
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or IndexOutOfRangeException or ArgumentException or OverflowException)
        {
            why = "the file is cut short or damaged";
            return null;
        }
    }

    private const byte UsagePosition = 0, UsageBlendWeights = 1, UsageBlendIndices = 2, UsageNormal = 3, UsageUv = 4;

    private readonly record struct Element(byte Stream, byte Offset, byte Type, byte Usage, byte UsageIndex);

    private ref struct Reader
    {
        private readonly ReadOnlySpan<byte> data;
        public int Pos;

        public Reader(ReadOnlySpan<byte> data)
        {
            this.data = data;
            Pos = 0;
        }

        public byte U8() => data[Pos++];

        public ushort U16()
        {
            var value = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(Pos, 2));
            Pos += 2;
            return value;
        }

        public uint U32()
        {
            var value = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(Pos, 4));
            Pos += 4;
            return value;
        }

        public float F32()
        {
            var value = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(Pos, 4));
            Pos += 4;
            return value;
        }

        public void Skip(int bytes)
        {
            if (bytes < 0 || Pos + (long)bytes > data.Length)
                throw new ArgumentOutOfRangeException(nameof(bytes));
            Pos += bytes;
        }
    }

    private struct RawMesh
    {
        public int Material, VertexCount, IndexCount, SubMeshIndex, SubMeshCount, BoneTableIndex, StartIndex;
        public uint Offset0, Offset1, Offset2;
        public byte Stride0, Stride1, Stride2;

        public readonly uint Offset(int stream) => stream == 0 ? Offset0 : stream == 1 ? Offset1 : Offset2;
        public readonly byte Stride(int stream) => stream == 0 ? Stride0 : stream == 1 ? Stride1 : Stride2;
    }

    private static MdlGeometry? Read(byte[] d, out string why, bool looks)
    {
        why = string.Empty;
        var r = new Reader(d);
        var version = r.U32();
        if (version != Version5 && version != Version6)
        {
            why = $"a model file of a kind not known (version {version:X8})";
            return null;
        }

        r.U32(); // stack size
        r.U32(); // runtime size
        int declarationCount = r.U16();
        r.U16(); // material count
        var vertexOffset = r.U32();
        r.U32();
        r.U32();
        var indexOffset = r.U32();
        r.U32();
        r.U32();
        r.Skip(24); // vertex and index buffer sizes
        r.Skip(4); // level-of-detail count, index streaming, edge geometry, padding

        var declarations = new Element[declarationCount][];
        for (var i = 0; i < declarationCount; i++)
        {
            var elements = new List<Element>(8);
            var ended = false;
            for (var j = 0; j < 17; j++)
            {
                var element = new Element(d[r.Pos], d[r.Pos + 1], d[r.Pos + 2], d[r.Pos + 3], d[r.Pos + 4]);
                r.Skip(8);
                ended |= element.Stream == 255;
                if (!ended)
                    elements.Add(element);
            }

            declarations[i] = elements.ToArray();
        }

        r.U16();
        r.U16();
        var stringSize = (int)r.U32();
        var strings = r.Pos;
        r.Skip(stringSize);
        string Text(uint offset)
        {
            if (offset >= stringSize)
                throw new ArgumentOutOfRangeException(nameof(offset));

            var start = strings + (int)offset;
            var end = start;
            while (end < strings + stringSize && d[end] != 0)
                end++;
            return Encoding.UTF8.GetString(d, start, end - start);
        }

        r.F32(); // radius
        int meshCount = r.U16(), attributeCount = r.U16(), submeshCount = r.U16(), materialCount = r.U16();
        int boneCount = r.U16(), boneTableCount = r.U16();
        r.U16();
        r.U16();
        r.U16(); // shapes, shape meshes, shape values
        r.U8();
        r.U8(); // level-of-detail count, flags
        int elementIdCount = r.U16();
        int terrainShadowMeshCount = r.U8();
        var flags2 = r.U8();
        r.F32();
        r.F32(); // clip-out distances
        r.U16();
        int terrainShadowSubmeshCount = r.U16();
        r.Skip(4);
        r.U16(); // bone table array total (version 6)
        r.U16();
        r.U16();
        r.Skip(6);
        r.Skip(elementIdCount * 32);

        var levels = r.Pos;
        int firstMesh = r.U16(), levelMeshes = r.U16();
        r.Pos = levels;
        r.Skip(3 * 60);
        if ((flags2 & 0x10) != 0)
            r.Skip(3 * 40);

        var raw = new RawMesh[meshCount];
        for (var i = 0; i < meshCount; i++)
        {
            ref var mesh = ref raw[i];
            mesh.VertexCount = r.U16();
            r.U16();
            mesh.IndexCount = checked((int)r.U32());
            mesh.Material = r.U16();
            mesh.SubMeshIndex = r.U16();
            mesh.SubMeshCount = r.U16();
            mesh.BoneTableIndex = r.U16();
            mesh.StartIndex = checked((int)r.U32());
            mesh.Offset0 = r.U32();
            mesh.Offset1 = r.U32();
            mesh.Offset2 = r.U32();
            mesh.Stride0 = r.U8();
            mesh.Stride1 = r.U8();
            mesh.Stride2 = r.U8();
            r.U8();
        }

        var attributes = new string[attributeCount];
        for (var i = 0; i < attributeCount; i++)
            attributes[i] = Text(r.U32());
        r.Skip(terrainShadowMeshCount * 20);

        var partStart = new uint[submeshCount];
        var partCount = new uint[submeshCount];
        var partMask = new uint[submeshCount];
        for (var i = 0; i < submeshCount; i++)
        {
            partStart[i] = r.U32();
            partCount[i] = r.U32();
            partMask[i] = r.U32();
            r.U16();
            r.U16();
        }

        r.Skip(terrainShadowSubmeshCount * 12);
        r.Skip(materialCount * 4);
        var bones = new string[boneCount];
        for (var i = 0; i < boneCount; i++)
            bones[i] = Text(r.U32());

        var tables = new ushort[boneTableCount][];
        if (version >= Version6)
        {
            var section = r.Pos;
            for (var t = 0; t < boneTableCount; t++)
            {
                int offset = r.U16(), count = r.U16();

                var at = section + 4 * t + offset * 4;
                var table = new ushort[count];
                for (var k = 0; k < count; k++)
                    table[k] = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(at + 2 * k, 2));
                tables[t] = table;
            }
        }
        else
        {
            for (var t = 0; t < boneTableCount; t++)
            {
                var start = r.Pos;
                r.Skip(128);
                int count = r.U8();
                r.Skip(3);
                if (count > 64)
                {
                    why = "a bone table longer than such a file can have";
                    return null;
                }

                var table = new ushort[count];
                for (var k = 0; k < count; k++)
                    table[k] = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(start + 2 * k, 2));
                tables[t] = table;
            }
        }

        if (firstMesh + levelMeshes > meshCount)
        {
            why = "its most detailed meshes are not all there";
            return null;
        }

        var meshes = new Mesh[levelMeshes];
        Span<float> scratch = stackalloc float[4];
        for (var li = 0; li < levelMeshes; li++)
        {
            var mi = firstMesh + li;
            var me = raw[mi];
            if (mi >= declarations.Length)
            {
                why = "a mesh without a vertex layout";
                return null;
            }

            var elements = declarations[mi];
            var count = me.VertexCount;

            Element? Find(byte usage)
            {
                foreach (var element in elements)
                {
                    if (element.Usage == usage && element.UsageIndex == 0)
                        return element;
                }

                return null;
            }

            ReadOnlySpan<byte> Stream(in Element element, int size)
            {
                if (element.Stream > 2 || me.Stride(element.Stream) == 0 || element.Offset + size > me.Stride(element.Stream))
                    throw new ArgumentOutOfRangeException(nameof(element));

                var start = (long)vertexOffset + me.Offset(element.Stream);
                var length = (long)count * me.Stride(element.Stream);
                if (start + length > d.Length)
                    throw new ArgumentOutOfRangeException(nameof(element));

                return d.AsSpan((int)start, (int)length);
            }

            if (Find(UsagePosition) is not { } position || Components(position.Type) < 3)
            {
                why = "a mesh without positions that can be read";
                return null;
            }

            var positions = new Vector3[count];
            {
                var stream = Stream(position, ElementSize(position.Type));
                int stride = me.Stride(position.Stream);
                for (var v = 0; v < count; v++)
                {
                    Decode(stream[(v * stride + position.Offset)..], position.Type, scratch);
                    positions[v] = new Vector3(scratch[0], scratch[1], scratch[2]);
                }
            }

            var influences = 0;
            ushort[] boneOf = [];
            byte[] weights = [];
            if (Find(UsageBlendWeights) is { } weight && Find(UsageBlendIndices) is { } index)
            {
                var (weightCount, indexCount) = (BlendCount(weight.Type), BlendCount(index.Type));
                if (weightCount <= 0 || weightCount != indexCount || me.BoneTableIndex >= tables.Length)
                {
                    why = "a mesh whose bone weights cannot be read";
                    return null;
                }

                var table = tables[me.BoneTableIndex];
                influences = weightCount;
                boneOf = new ushort[count * influences];
                weights = new byte[count * influences];
                var weightStream = Stream(weight, influences);
                var indexStream = Stream(index, influences);
                int weightStride = me.Stride(weight.Stream), indexStride = me.Stride(index.Stream);
                for (var v = 0; v < count; v++)
                {
                    for (var k = 0; k < influences; k++)
                    {
                        var amount = weightStream[v * weightStride + weight.Offset + k];
                        var slot = indexStream[v * indexStride + index.Offset + k];

                        var bone = slot < table.Length && table[slot] < boneCount ? table[slot] : NoBone;
                        if (amount == 0 || bone == NoBone)
                            (amount, bone) = (0, NoBone);

                        weights[v * influences + k] = amount;
                        boneOf[v * influences + k] = bone;
                    }
                }
            }

            var indexStart = (long)indexOffset + (long)me.StartIndex * 2;
            if (me.IndexCount < 0 || indexStart + (long)me.IndexCount * 2 > d.Length)
            {
                why = "triangles that run past the end of the file";
                return null;
            }

            var indices = new ushort[me.IndexCount];
            for (var k = 0; k < indices.Length; k++)
            {
                var value = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan((int)indexStart + 2 * k, 2));
                if (value >= count)
                {
                    why = "a triangle that names a vertex the mesh does not have";
                    return null;
                }

                indices[k] = value;
            }

            if (me.SubMeshIndex + me.SubMeshCount > submeshCount)
            {
                why = "a mesh whose parts are not all there";
                return null;
            }

            var parts = new Part[me.SubMeshCount];
            for (var k = 0; k < parts.Length; k++)
            {
                var si = me.SubMeshIndex + k;
                var start = (long)partStart[si] - me.StartIndex;
                if (start < 0 || start + partCount[si] > me.IndexCount)
                {
                    why = "a part that lies outside its mesh";
                    return null;
                }

                parts[k] = new Part((int)start, (int)partCount[si], partMask[si]);
            }

            meshes[li] = new Mesh { Positions = positions, Influences = influences, BoneOf = boneOf, Weights = weights, Indices = indices, Parts = parts, Material = me.Material };
            if (!looks)
                continue;

            var (normals, uvs) = (new Vector3[count], new Vector2[count]);
            if (Find(UsageNormal) is { } normal)
            {
                var stream = Stream(normal, ElementSize(normal.Type));
                for (var v = 0; v < count; v++)
                {
                    Decode(stream[(v * me.Stride(normal.Stream) + normal.Offset)..], normal.Type, scratch);
                    normals[v] = new Vector3(scratch[0], scratch[1], scratch[2]);
                }
            }

            if (Find(UsageUv) is { } uv)
            {
                var stream = Stream(uv, ElementSize(uv.Type));
                for (var v = 0; v < count; v++)
                {
                    Decode(stream[(v * me.Stride(uv.Stream) + uv.Offset)..], uv.Type, scratch);
                    uvs[v] = new Vector2(scratch[0], scratch[1]);
                }
            }

            (meshes[li].Normals, meshes[li].Uvs) = (normals, uvs);
        }

        return new MdlGeometry { Version = version, Bones = bones, Attributes = attributes, Meshes = meshes };
    }

    private static int ElementSize(byte type) => type switch
    {
        0 => 4, 1 => 8, 2 => 12, 3 => 16,
        5 => 4, 6 => 4, 7 => 8, 8 => 4, 9 => 4, 10 => 8,
        13 => 4, 14 => 8, 16 => 4, 17 => 8,
        _ => 1 << 20,
    };

    private static int Components(byte type) => type switch
    {
        0 => 1, 1 => 2, 2 => 3, 3 => 4,
        5 => 4, 6 => 2, 7 => 4, 8 => 4, 9 => 2, 10 => 4,
        13 => 2, 14 => 4, 16 => 2, 17 => 4,
        _ => 0,
    };

    private static int BlendCount(byte type) => type switch
    {
        5 => 4,
        8 => 4,
        17 => 8,
        _ => -1,
    };

    private static void Decode(ReadOnlySpan<byte> s, byte type, Span<float> into)
    {
        into.Clear();
        switch (type)
        {
            case 0:
            case 1:
            case 2:
            case 3:
                for (var i = 0; i <= type; i++)
                    into[i] = BinaryPrimitives.ReadSingleLittleEndian(s.Slice(4 * i, 4));
                break;
            case 5:
                for (var i = 0; i < 4; i++)
                    into[i] = s[i];
                break;
            case 8:
                for (var i = 0; i < 4; i++)
                    into[i] = s[i] / 255f;
                break;
            case 6:
            case 7:
                for (var i = 0; i < (type == 6 ? 2 : 4); i++)
                    into[i] = BinaryPrimitives.ReadInt16LittleEndian(s.Slice(2 * i, 2));
                break;
            case 9:
            case 10:
                for (var i = 0; i < (type == 9 ? 2 : 4); i++)
                    into[i] = BinaryPrimitives.ReadInt16LittleEndian(s.Slice(2 * i, 2)) / 32767f;
                break;
            case 13:
            case 14:
                for (var i = 0; i < (type == 13 ? 2 : 4); i++)
                    into[i] = (float)BinaryPrimitives.ReadHalfLittleEndian(s.Slice(2 * i, 2));
                break;
            case 16:
            case 17:
                for (var i = 0; i < (type == 16 ? 2 : 4); i++)
                    into[i] = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(2 * i, 2));
                break;
        }
    }
}
