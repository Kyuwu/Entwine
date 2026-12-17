using System;
using System.Buffers.Binary;
using System.IO;

namespace Entwine.Cum;

/// <summary>
/// A game skeleton file (.sklb): a short header ("blks", then "0021" or "0031"), the skeleton's animation layers ("hpla"), then the
/// Havok data. The header says where the Havok data starts and nothing about its length, so a new Havok part only replaces the tail.
/// </summary>
internal sealed class SklbFile
{
    /// <summary> Everything before the Havok data, kept as it is. </summary>
    public byte[] Head = [];

    /// <summary> The Havok data: a tagfile in every skeleton of the game. </summary>
    public byte[] Havok = [];

    public string Version = "";

    /// <summary> The skeleton's id from the header: 1 in the high half and the model number in the low one, for monsters. </summary>
    public uint SkeletonId;

    /// <summary> The animation layers of the header's hpla part: each an id and the bones in it. Read only; the header is written back as it was. </summary>
    public (uint Id, ushort[] Bones)[] Layers = [];

    public static SklbFile Read(ReadOnlySpan<byte> file)
    {
        if (file.Length < 0x10 || !file[..4].SequenceEqual("blks"u8))
            throw new InvalidDataException("not a skeleton file (.sklb): no blks header");

        var version = System.Text.Encoding.ASCII.GetString(file.Slice(4, 4));
        int havokAt, layersAt;
        uint id;
        switch (version)
        {
            case "0021":
                layersAt = BinaryPrimitives.ReadUInt16LittleEndian(file[0x08..]);
                havokAt = BinaryPrimitives.ReadUInt16LittleEndian(file[0x0A..]);
                id = BinaryPrimitives.ReadUInt32LittleEndian(file[0x0C..]);
                break;
            case "0031":
                if (file.Length < 0x18)
                    throw new InvalidDataException("skeleton file (.sklb) ends in its header");
                layersAt = BinaryPrimitives.ReadInt32LittleEndian(file[0x08..]);
                havokAt = BinaryPrimitives.ReadInt32LittleEndian(file[0x0C..]);
                id = BinaryPrimitives.ReadUInt32LittleEndian(file[0x14..]);
                break;
            default:
                throw new InvalidDataException($"skeleton file (.sklb) of version {version}, only 0021 and 0031 are known");
        }

        if (havokAt < 0x10 || havokAt >= file.Length)
            throw new InvalidDataException($"skeleton file (.sklb) puts its Havok data at {havokAt} of {file.Length}");

        var head = file[..havokAt];
        return new SklbFile { Head = head.ToArray(), Havok = file[havokAt..].ToArray(), Version = version, SkeletonId = id, Layers = ReadLayers(head, layersAt) };
    }

    /// <summary> The hpla part (none where the header has none): "hpla", a count, each layer's place from the part's start, then per layer its id, a count and its bones. </summary>
    private static (uint Id, ushort[] Bones)[] ReadLayers(ReadOnlySpan<byte> head, int at)
    {
        if (at < 0x10 || at > head.Length - 6 || !head.Slice(at, 4).SequenceEqual("hpla"u8))
            return [];

        var part = head[at..];
        var count = BinaryPrimitives.ReadUInt16LittleEndian(part[4..]);
        if (6 + 2 * count > part.Length)
            throw new InvalidDataException($"skeleton file (.sklb) has {count} animation layers in {part.Length} bytes");

        var layers = new (uint, ushort[])[count];
        for (var i = 0; i < count; i++)
        {
            int layer = BinaryPrimitives.ReadUInt16LittleEndian(part[(6 + 2 * i)..]);
            if (layer > part.Length - 6)
                throw new InvalidDataException($"skeleton file (.sklb) puts animation layer {i} at {layer} of {part.Length}");

            var bones = new ushort[BinaryPrimitives.ReadUInt16LittleEndian(part[(layer + 4)..])];
            if (layer + 6 + 2 * bones.Length > part.Length)
                throw new InvalidDataException($"skeleton file (.sklb) animation layer {i} runs past the header");

            for (var b = 0; b < bones.Length; b++)
                bones[b] = BinaryPrimitives.ReadUInt16LittleEndian(part[(layer + 6 + 2 * b)..]);
            layers[i] = (BinaryPrimitives.ReadUInt32LittleEndian(part[layer..]), bones);
        }

        return layers;
    }

    public byte[] Write()
    {
        var bytes = new byte[Head.Length + Havok.Length];
        Head.CopyTo(bytes, 0);
        Havok.CopyTo(bytes, Head.Length);
        return bytes;
    }
}
