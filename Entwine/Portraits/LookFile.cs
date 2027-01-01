using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Entwine.Anims;
using Entwine.Cum;

namespace Entwine.Portraits;

/// <summary> A small copy of a texture, as the graphics card has it: its kind (DXGI_FORMAT), its size, and its bytes for that size and each half of it. </summary>
internal sealed record KeptPicture(int Format, int Wide, int High, byte[][] Sizes)
{
    /// <summary> No larger than this each way, with every half of it: for one of four bytes a point that came without any smaller ones. </summary>
    public KeptPicture Smaller(int most)
    {
        var (wide, high, from) = (Wide, High, Sizes[0]);
        var sizes = new System.Collections.Generic.List<byte[]>();
        while (Math.Max(wide, high) > 1)
        {
            if (Math.Max(wide, high) <= most)
                sizes.Add(from);
            var (half, tall) = (Math.Max(1, wide / 2), Math.Max(1, high / 2));
            var into = new byte[4 * half * tall];
            for (var y = 0; y < tall; y++)
            {
                for (var x = 0; x < half; x++)
                {
                    for (var c = 0; c < 4; c++)
                    {
                        var (x0, y0) = (Math.Min(2 * x, wide - 1), Math.Min(2 * y, high - 1));
                        var (x1, y1) = (Math.Min(x0 + 1, wide - 1), Math.Min(y0 + 1, high - 1));
                        into[4 * (y * half + x) + c] = (byte)((from[4 * (y0 * wide + x0) + c] + from[4 * (y0 * wide + x1) + c] + from[4 * (y1 * wide + x0) + c] + from[4 * (y1 * wide + x1) + c] + 2) / 4);
                    }
                }
            }

            (wide, high, from) = (half, tall, into);
        }

        sizes.Add(from);
        var first = sizes.Count - 1;
        return new KeptPicture(Format, Math.Max(1, Wide >> Halved(first)), Math.Max(1, High >> Halved(first)), [.. sizes]);

        // How often the first of those kept is half of the whole.
        int Halved(int kept) => System.Numerics.BitOperations.Log2((uint)Math.Max(Wide, High)) - kept;
    }
}

/// <summary> How a part was painted; "Pictures" are places in the look's own, -1 for none: normal, mask, index, diffuse, and the table of colours. </summary>
internal sealed record KeptPaint(PaintKind Kind, Vector3 Tint, bool Shaded, int TableRows, int[] Pictures)
{
    public const int Views = 5;
}

/// <summary> Somebody's whole look in one file, for when they are not there: their body, their shape and small copies of their textures. It needs no mod, as those of an MCDF are gone once its
/// companion is. Only the user and their own companions are kept, never a pair. </summary>
internal sealed class LookFile
{
    private static ReadOnlySpan<byte> Mark => "EWLOOK01"u8;

    /// <summary> More than this no list in a file can have: it is damaged. As much as the largest texture that is kept. </summary>
    private const int Most = 1 << 25;

    /// <summary> Another one for another outfit. </summary>
    public ulong Of { get; init; }
    public required AnimBody Body { get; init; }
    public required BodyShape Shape { get; init; }
    public required BodyColours Colours { get; init; }
    public required KeptPaint?[] Paints { get; init; }
    public required KeptPicture[] Pictures { get; init; }

    public static string PathOf(string folder, string name) => Path.Combine(folder, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(name)).AsSpan(0, 12)) + ".ewl");

    /// <summary> Which look this is: by what it is and not by when, so the same outfit on another day is not written again.
    /// The body goes in by steps too small to see, as it is never measured twice the same. </summary>
    public static ulong Sum(in AnimBody body, BodyShape shape, in BodyColours colours, IReadOnlyList<KeptPicture> pictures)
    {
        using var sum = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Steps(float value, float step) => sum.AppendData(BitConverter.GetBytes((int)MathF.Round(value / step)));
        void AllSteps(Vector3[] values, float step)
        {
            foreach (var value in values)
            {
                Steps(value.X, step);
                Steps(value.Y, step);
                Steps(value.Z, step);
            }
        }

        sum.AppendData(MemoryMarshal.AsBytes(shape.Order.AsSpan()));
        sum.AppendData(MemoryMarshal.AsBytes(new ReadOnlySpan<BodyColours>([colours])));
        sum.AppendData(BitConverter.GetBytes(body.Bones.Model));
        sum.AppendData(BitConverter.GetBytes(body.Bones.Print));
        Steps(body.Size, 0.01f);
        if (body.Build is { } build)
        {
            AllSteps(build.Sizes, 0.02f);
            AllSteps(build.Shifts, 0.002f);
        }

        foreach (var picture in pictures)
            sum.AppendData(picture.Sizes[0]);
        return Math.Max(BitConverter.ToUInt64(sum.GetHashAndReset()), 1);
    }

    /// <summary> Deletes somebody's file, or keeps it under the name they have "now"; what was there under that one goes as well. </summary>
    public static void Forget(string folder, string name, string? now)
    {
        try
        {
            var old = PathOf(folder, name);
            if (now == null)
            {
                File.Delete(old);
                return;
            }

            File.Delete(PathOf(folder, now));
            if (File.Exists(old))
                File.Move(old, PathOf(folder, now));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // It stays: at the worst a file too many.
        }
    }

    /// <summary> Which look a file has, without reading it; 0 for none. </summary>
    public static ulong OfFile(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            Span<byte> head = stackalloc byte[16];
            file.ReadExactly(head);
            return head[..8].SequenceEqual(Mark) ? BitConverter.ToUInt64(head[8..]) : 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    /// <summary> Written beside its place first, so that nobody finds half a file. </summary>
    public void Write(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var beside = path + ".part";
        using (var file = File.Create(beside))
        {
            file.Write(Mark);
            file.Write(BitConverter.GetBytes(Of));
            using var small = new DeflateStream(file, CompressionLevel.Fastest);
            using var to = new BinaryWriter(new BufferedStream(small, 1 << 16), Encoding.UTF8);
            Put(to);
        }

        File.Move(beside, path, true);
    }

    /// <summary> Null for a file that is not there, or is none. </summary>
    public static LookFile? Read(string path)
    {
        var of = OfFile(path);
        if (of == 0)
            return null;

        try
        {
            using var file = File.OpenRead(path);
            file.Position = 16;
            using var whole = new DeflateStream(file, CompressionMode.Decompress);
            using var from = new BinaryReader(new BufferedStream(whole, 1 << 16), Encoding.UTF8);
            return Take(from, of);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or OverflowException or FormatException or IndexOutOfRangeException)
        {
            return null;
        }
    }

    private void Put(BinaryWriter to)
    {
        to.Write(Body.Bones.Model);
        to.Write(Body.Size);
        Names(to, Body.Bones.Names);
        Raw<int>(to, Body.Bones.Parents);
        Raw<QsTransform>(to, Body.Bones.Rest);
        to.Write(Body.Build != null);
        if (Body.Build is { } build)
        {
            Raw<Vector3>(to, build.Sizes);
            Raw<Vector3>(to, build.Shifts);
        }

        Raw<BodyColours>(to, [Colours]);
        Raw<BodyCorner>(to, Shape.Corners);
        Raw<int>(to, Shape.Order);
        Names(to, Shape.Bones);
        Raw<bool>(to, Shape.OnHead);
        foreach (var above in Shape.Above)
            Names(to, above);
        to.Write(Shape.Parts.Length);
        for (var p = 0; p < Shape.Parts.Length; p++)
        {
            Raw<int>(to, [Shape.Parts[p].First, Shape.Parts[p].Count]);
            to.Write(Paints[p] != null);
            if (Paints[p] is not { } paint)
                continue;
            to.Write((int)paint.Kind);
            Raw<Vector3>(to, [paint.Tint]);
            to.Write(paint.Shaded);
            to.Write(paint.TableRows);
            Raw<int>(to, paint.Pictures);
        }

        to.Write(Pictures.Length);
        foreach (var picture in Pictures)
        {
            Raw<int>(to, [picture.Format, picture.Wide, picture.High, picture.Sizes.Length]);
            foreach (var size in picture.Sizes)
                Raw<byte>(to, size);
        }
    }

    private static LookFile Take(BinaryReader from, ulong of)
    {
        var (model, large) = (from.ReadInt32(), from.ReadSingle());
        var bones = new ClipBody { Model = model, Names = Names(from), Parents = Raw<int>(from), Rest = Raw<QsTransform>(from) };
        var build = from.ReadBoolean() ? new BodyBuild(Raw<Vector3>(from), Raw<Vector3>(from)) : null;
        if (bones.Parents.Length != bones.Names.Length || bones.Rest.Length != bones.Names.Length || !(large is > 0.05f and < 20f))
            throw new InvalidDataException("a look without a body");
        for (var i = 0; i < bones.Parents.Length; i++)
        {
            if (bones.Parents[i] >= i || bones.Parents[i] < -1)
                throw new InvalidDataException("a look whose bones hang on nothing");
        }

        var colours = Raw<BodyColours>(from);
        var (corners, order, names, onHead) = (Raw<BodyCorner>(from), Raw<int>(from), Names(from), Raw<bool>(from));
        var above = new string[names.Length][];
        for (var b = 0; b < above.Length; b++)
            above[b] = Names(from);
        var parts = new BodyPart[Count(from, 4096)];
        var paints = new KeptPaint?[parts.Length];
        for (var p = 0; p < parts.Length; p++)
        {
            var run = Raw<int>(from);
            parts[p] = new BodyPart(run[0], run[1], 0, 0, string.Empty);
            if (run[0] < 0 || run[1] < 0 || (long)run[0] + run[1] > order.Length)
                throw new InvalidDataException("a look whose parts are not all there");
            if (from.ReadBoolean())
                paints[p] = new KeptPaint((PaintKind)from.ReadInt32(), Raw<Vector3>(from)[0], from.ReadBoolean(), from.ReadInt32(), Raw<int>(from));
        }

        var pictures = new KeptPicture[Count(from, 4096)];
        for (var i = 0; i < pictures.Length; i++)
        {
            var head = Raw<int>(from);
            var sizes = new byte[head.Length == 4 && head[3] is > 0 and < 16 ? head[3] : throw new InvalidDataException("a look with a damaged picture")][];
            for (var k = 0; k < sizes.Length; k++)
                sizes[k] = Raw<byte>(from);
            pictures[i] = new KeptPicture(head[0], head[1], head[2], sizes);
        }

        // What goes to the graphics card names only what is there.
        foreach (var corner in order)
        {
            if ((uint)corner >= (uint)corners.Length)
                throw new InvalidDataException("a look with a triangle of nothing");
        }

        foreach (ref readonly var corner in corners.AsSpan())
        {
            if (Math.Max(Math.Max(corner.Bone0, corner.Bone1), Math.Max(corner.Bone2, corner.Bone3)) >= names.Length)
                throw new InvalidDataException("a look that hangs on no bone");
        }

        foreach (var paint in paints)
        {
            if (paint != null && (paint.Pictures.Length != KeptPaint.Views || Array.Exists(paint.Pictures, at => at >= pictures.Length)))
                throw new InvalidDataException("a look painted with nothing");
        }

        if (colours.Length != 1 || names.Length > BodyShape.MostBones || onHead.Length != names.Length)
            throw new InvalidDataException("a look that does not fit together");
        return new LookFile
        {
            Of = of, Body = new AnimBody(bones, large, true) { Build = build }, Colours = colours[0], Paints = paints, Pictures = pictures,
            Shape = new BodyShape { Corners = corners, Order = order, Parts = parts, Bones = names, OnHead = onHead, Above = above },
        };
    }

    private static int Count(BinaryReader from, int most) => from.ReadInt32() is >= 0 and var count && count <= most ? count : throw new InvalidDataException("a look with too much in it");

    private static void Raw<T>(BinaryWriter to, ReadOnlySpan<T> values) where T : unmanaged
    {
        to.Write(values.Length);
        to.Write(MemoryMarshal.AsBytes(values));
    }

    private static T[] Raw<T>(BinaryReader from) where T : unmanaged
    {
        var values = new T[Count(from, Most)];
        from.BaseStream.ReadExactly(MemoryMarshal.AsBytes(values.AsSpan()));
        return values;
    }

    private static void Names(BinaryWriter to, string[] names)
    {
        to.Write(names.Length);
        foreach (var name in names)
            to.Write(name);
    }

    private static string[] Names(BinaryReader from)
    {
        var names = new string[Count(from, 65536)];
        for (var i = 0; i < names.Length; i++)
            names[i] = from.ReadString();
        return names;
    }
}
