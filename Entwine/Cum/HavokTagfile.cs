using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Entwine.Cum;

/// <summary> One class layout of a tagfile: its own members after those of its parent. </summary>
internal sealed class HkClass
{
    public required string Name;
    public int Version;
    public HkClass? Parent;
    public readonly List<HkMember> Members = new();

    private HkMember[]? all;

    /// <summary> Every member, the parent's first, in the order the file writes them. </summary>
    public HkMember[] All
    {
        get
        {
            if (all != null)
                return all;

            var list = new List<HkMember>();
            for (var c = this; c != null; c = c.Parent)
                list.InsertRange(0, c.Members);
            return all = list.ToArray();
        }
    }

    public int IndexOf(string member)
    {
        var members = All;
        for (var i = 0; i < members.Length; i++)
            if (members[i].Name == member)
                return i;
        return -1;
    }
}

/// <summary> A member's name and type. Type is a basic kind (<see cref="HkTagfile.Byte"/> and on) with the array and tuple flags. </summary>
internal sealed record HkMember(string Name, int Type, int Tuple, string? ClassName)
{
    public int Kind => Type & HkTagfile.KindMask;
    public bool IsArray => (Type & HkTagfile.ArrayFlag) != 0;
    public bool IsTuple => (Type & HkTagfile.TupleFlag) != 0;
}

/// <summary> A reference to an object by its number in the file (1 is the first object, 0 is none). </summary>
internal readonly record struct HkRef(int Index);

/// <summary> An object or struct: one value per member of its class, and whether the file has it. </summary>
internal sealed class HkObject
{
    public readonly HkClass Class;
    public readonly object?[] Values;
    public readonly bool[] Has;

    /// <summary> How the file tags a top-level object (3 or 4); structs have none. </summary>
    public int Tag;

    public HkObject(HkClass type)
    {
        Class = type;
        Values = new object?[type.All.Length];
        Has = new bool[type.All.Length];
    }

    public object? Get(string member)
    {
        var at = Class.IndexOf(member);
        return at >= 0 && Has[at] ? Values[at] : null;
    }

    public void Set(string member, object? value)
    {
        var at = Class.IndexOf(member);
        if (at < 0)
            throw new InvalidDataException($"{Class.Name} has no member {member}");
        Values[at] = value;
        Has[at] = true;
    }
}

/// <summary> An array in a Havok file. The type of "Items" depends on the kind:
/// byte[], long[], float[], HkRef[], HkObject[], string[] or object[] (tuples). </summary>
internal sealed class HkArray
{
    public int Count;
    public Array Items = Array.Empty<object>();

    /// <summary> A long array of bytes or floats of a file read with <see cref="HkTagfile.ReadShared"/>: its bytes where they lie in the file, and no items. </summary>
    public ReadOnlyMemory<byte> Raw;

    /// <summary> The width the file gives int arrays (4 or 8); kept so the file writes back the same. Int members of an array of structs are written as 4. </summary>
    public int IntWidth = 4;
}

/// <summary> Reads and writes Havok's binary tagfile, the format inside the game's skeletons (.sklb) and animations (.pap): version 3, and
/// version 5 as the tools of 2014 write it, which most animation mods have. Reading a file and writing it back gives the same bytes. </summary>
internal sealed class HkTagfile
{
    public const int Void = 0, Byte = 1, Int = 2, Real = 3, Vec4 = 4, Vec8 = 5, Vec12 = 6, Vec16 = 7, Object = 8, Struct = 9, CString = 10;
    // A tuple is an array of a known length, written as one but without the count. No skeleton of the game has one, some animations do.
    public const int KindMask = 0xF, ArrayFlag = 0x10, TupleFlag = 0x20;

    private const int TagFileInfo = 1, TagMetadata = 2, TagObject = 3, TagObjectRemember = 4, TagFileEnd = 7;
    private const int MaxDepth = 64;

    /// <summary> Members of one class with those of its parents: the game's skeleton classes have a dozen at most. </summary>
    private const int MaxMembers = 1024;

    public static ReadOnlySpan<byte> Magic => [0x1E, 0x0D, 0xB0, 0xCA, 0xCE, 0xFA, 0x11, 0xD0];

    public int Version;

    /// <summary> Only in version 5: which Havok wrote the file ("hk_2014.1.0-r1"), and the two numbers and the list after it. </summary>
    public string? Sdk;
    public ushort MaxPredicate;
    public ushort[] Predicates = [];

    /// <summary> Classes by number, 1 first (Classes[0] is class 1). </summary>
    public readonly List<HkClass> Classes = new();

    /// <summary> Objects by number, 1 first (Objects[0] is object 1). </summary>
    public readonly List<HkObject> Objects = new();

    /// <summary> The order of the file's records: a class as its number, an object as minus its number. </summary>
    public readonly List<int> Order = new();

    /// <summary> How many bytes the tagfile took, up to and with its end mark. </summary>
    public int Length;

    /// <summary> About how much memory it takes beside its arrays of bytes and floats, which are as large as they are in the file. </summary>
    public long Memory;

    public HkClass? ClassNamed(string name)
    {
        foreach (var c in Classes)
            if (c.Name == name)
                return c;
        return null;
    }

    public HkObject? Resolve(HkRef reference) => reference.Index >= 1 && reference.Index <= Objects.Count ? Objects[reference.Index - 1] : null;

    public static int VecLength(int kind) => kind switch { Vec4 => 4, Vec8 => 8, Vec12 => 12, Vec16 => 16, _ => 0 };

    // ---- reading ----

    public static HkTagfile Read(ReadOnlySpan<byte> data)
    {
        var reader = new Reader(data, default);
        return reader.ReadFile();
    }

    /// <summary> Reads a file without copying its long arrays of bytes and floats: those stay where they are (<see cref="HkArray.Raw"/>), so the bytes must stay as they
    /// are for as long as the file is used. For animations, which are almost all one such array. Such a file is not for writing back. </summary>
    public static HkTagfile ReadShared(ReadOnlyMemory<byte> data)
    {
        var reader = new Reader(data.Span, data);
        return reader.ReadFile();
    }

    private ref struct Reader
    {
        /// <summary> Arrays of fewer bytes than this are copied, also from a shared file. </summary>
        private const int LeastShared = 1024;

        private readonly ReadOnlySpan<byte> data;
        private readonly ReadOnlyMemory<byte> shared;
        private int at;
        private readonly List<string?> strings = ["", null];
        private readonly HkTagfile file = new();
        private readonly Dictionary<string, HkClass> byName = new(StringComparer.Ordinal);

        /// <summary> Classes in one file: the game's have some dozens. A parent is looked through for each, so very many would take very long. </summary>
        private const int MaxClasses = 4096;

        /// <summary> About what one object, struct or tuple takes in memory before it holds anything, and what a value of it takes. </summary>
        private const int EachObject = 100, EachValue = 32;

        /// <summary> The most memory a file is read into beside its arrays of numbers, however large it is. The largest skeleton on this computer takes 1.5 MB, and an animation hardly any. </summary>
        private const long MostMemory = 32L << 20;

        public Reader(ReadOnlySpan<byte> data, ReadOnlyMemory<byte> shared)
        {
            this.data = data;
            this.shared = shared;
        }

        private static InvalidDataException Bad(string what) => new($"not a readable Havok tagfile: {what}");

        public HkTagfile ReadFile()
        {
            if (data.Length < 8 || !data[..8].SequenceEqual(Magic))
                throw Bad("no tagfile magic");
            at = 8;

            while (true)
            {
                var tag = ReadInt();
                switch (tag)
                {
                    case TagFileInfo:
                        file.Version = ReadInt();
                        if (file.Version is not (3 or 5))
                            throw Bad($"version {file.Version}, only 3 and 5 are known");
                        if (file.Version == 5)
                            ReadWriter();
                        break;
                    case TagMetadata:
                        ReadClass();
                        break;
                    case TagObject or TagObjectRemember:
                    {
                        var type = ClassAt(ReadInt());
                        var obj = ReadBody(type, 0);
                        obj.Tag = tag;
                        file.Objects.Add(obj);
                        file.Order.Add(-file.Objects.Count);
                        break;
                    }
                    case TagFileEnd:
                        file.Length = at;
                        CheckRefs();
                        return file;
                    default:
                        throw Bad($"unknown record {tag} at {at}");
                }
            }
        }

        /// <summary> What version 5 has after its number: who wrote it and a list of what it wants of who reads it, both of which are only kept. </summary>
        private void ReadWriter()
        {
            file.Sdk = ReadString();
            Need(4);
            file.MaxPredicate = BinaryPrimitives.ReadUInt16LittleEndian(data[at..]);
            int count = BinaryPrimitives.ReadUInt16LittleEndian(data[(at + 2)..]);
            at += 4;
            Need(2L * count);
            file.Predicates = new ushort[count];
            for (var i = 0; i < count; i++)
                file.Predicates[i] = BinaryPrimitives.ReadUInt16LittleEndian(data[(at + 2 * i)..]);
            at += 2 * count;
        }

        private void CheckRefs()
        {
            foreach (var obj in file.Objects)
                CheckRefs(obj);
        }

        private void CheckRefs(HkObject obj)
        {
            for (var i = 0; i < obj.Values.Length; i++)
                if (obj.Has[i])
                    CheckValue(obj.Values[i]);
        }

        private void CheckValue(object? value)
        {
            switch (value)
            {
                case HkRef r when r.Index < 0 || r.Index > file.Objects.Count:
                    throw Bad($"reference to object {r.Index} of {file.Objects.Count}");
                case HkObject o:
                    CheckRefs(o);
                    break;
                case HkArray a:
                    CheckValue(a.Items);
                    break;
                case HkRef[] refs:
                    foreach (var r in refs)
                        CheckValue(r);
                    break;
                case HkObject[] structs:
                    foreach (var s in structs)
                        CheckRefs(s);
                    break;
                case object?[] items:
                    foreach (var item in items)
                        CheckValue(item);
                    break;
            }
        }

        private HkClass ClassAt(int index)
        {
            if (index < 1 || index > file.Classes.Count)
                throw Bad($"class {index} of {file.Classes.Count}");
            return file.Classes[index - 1];
        }

        private HkClass ClassNamed(string? name) =>
            name != null && byName.TryGetValue(name, out var c) ? c : throw Bad($"class {name ?? "(none)"} is used before it is described");

        private void ReadClass()
        {
            var name = ReadString() ?? throw Bad("a class without a name");
            var type = new HkClass { Name = name, Version = ReadInt() };
            var parent = ReadInt();
            if (parent != 0)
                type.Parent = ClassAt(parent);

            var count = ReadCount(0);
            var inherited = type.Parent?.All.Length ?? 0;
            if (count > MaxMembers || inherited + count > MaxMembers)
                throw Bad($"class {name} has {inherited + count} members, more than {MaxMembers}");

            for (var i = 0; i < count; i++)
            {
                var member = ReadString() ?? throw Bad("a member without a name");
                var kind = ReadInt();
                if ((kind & KindMask) > CString || (kind & ~(KindMask | ArrayFlag | TupleFlag)) != 0)
                    throw Bad($"member {name}.{member} has unknown type {kind}");

                var tuple = (kind & TupleFlag) != 0 ? ReadCount(1) : 0;
                var className = (kind & KindMask) is Object or Struct ? ReadString() : null;
                type.Members.Add(new HkMember(member, kind, tuple, className));
            }

            if (file.Classes.Count == MaxClasses)
                throw Bad($"more than {MaxClasses} classes");
            file.Classes.Add(type);
            byName[name] = type;
            file.Order.Add(file.Classes.Count);
        }

        private HkObject ReadBody(HkClass type, int depth)
        {
            if (depth > MaxDepth)
                throw Bad("structs nested too deep");

            Made(1, type.All.Length);
            var obj = new HkObject(type);
            var members = type.All;
            Span<bool> has = members.Length <= 256 ? stackalloc bool[members.Length] : new bool[members.Length];
            ReadMask(has);
            for (var i = 0; i < members.Length; i++)
            {
                if (!has[i])
                    continue;
                if (members[i].Kind == Void)
                    throw Bad($"{type.Name}.{members[i].Name} has no type but has a value");
                obj.Values[i] = ReadValue(members[i], depth);
                obj.Has[i] = true;
            }

            return obj;
        }

        private void ReadMask(scoped Span<bool> has)
        {
            var bytes = (has.Length + 7) / 8;
            Need(bytes);
            for (var i = 0; i < has.Length; i++)
                has[i] = (data[at + (i >> 3)] & (1 << (i & 7))) != 0;
            at += bytes;
        }

        private object? ReadValue(HkMember member, int depth)
        {
            if (member.IsArray)
            {
                var count = ReadCount(0);
                return ReadItems(member, count, depth);
            }

            return member.IsTuple ? ReadTuple(member, depth) : ReadOne(member, depth);
        }

        private HkArray ReadTuple(HkMember member, int depth) => ReadItems(member with { Type = member.Kind, Tuple = 0 }, member.Tuple, depth);

        private object? ReadOne(HkMember member, int depth)
        {
            switch (member.Kind)
            {
                case Byte:
                    Need(1);
                    return data[at++];
                case Int:
                    return ReadLong();
                case Real:
                    return ReadFloat();
                case Vec4 or Vec8 or Vec12 or Vec16:
                {
                    var floats = new float[VecLength(member.Kind)];
                    ReadFloats(floats);
                    return floats;
                }
                case Object:
                    return new HkRef(ReadInt());
                case Struct:
                    return ReadBody(ClassNamed(member.ClassName), depth + 1);
                case CString:
                    return ReadString();
                default:
                    throw Bad($"type {member.Type}");
            }
        }

        /// <summary> The items of an array, or one column of an array of structs. </summary>
        private HkArray ReadItems(HkMember member, int count, int depth, bool column = false)
        {
            var array = new HkArray { Count = count };
            if (member.IsTuple)
            {
                Made(count, 1);
                var tuples = new object?[count];
                for (var i = 0; i < count; i++)
                    tuples[i] = ReadTuple(member, depth);

                array.Items = tuples;
                return array;
            }

            switch (member.Kind)
            {
                case Byte:
                {
                    Need(count);
                    if (!column && Shares(count))
                        array.Raw = shared.Slice(at, count);
                    else
                        array.Items = data.Slice(at, count).ToArray();
                    at += count;
                    break;
                }
                case Int:
                {
                    array.IntWidth = ReadInt();
                    if (array.IntWidth is not (4 or 8))
                        throw Bad($"int array of width {array.IntWidth}");
                    Takes(8L * count);
                    var ints = new long[count];
                    for (var i = 0; i < count; i++)
                        ints[i] = ReadLong();
                    array.Items = ints;
                    break;
                }
                case Real or Vec4 or Vec8 or Vec12 or Vec16:
                {
                    var width = Math.Max(VecLength(member.Kind), 1);
                    Need(4L * width * count);
                    if (!column && Shares(4 * width * count))
                    {
                        array.Raw = shared.Slice(at, 4 * width * count);
                        at += 4 * width * count;
                        break;
                    }

                    var floats = new float[width * count];
                    ReadFloats(floats);
                    array.Items = floats;
                    break;
                }
                case Object:
                {
                    var refs = new HkRef[count];
                    for (var i = 0; i < count; i++)
                        refs[i] = new HkRef(ReadInt());
                    array.Items = refs;
                    break;
                }
                case Struct:
                    array.Items = ReadStructs(ClassNamed(member.ClassName), count, depth + 1);
                    break;
                case CString:
                {
                    Takes(8L * count);
                    var texts = new string?[count];
                    for (var i = 0; i < count; i++)
                        texts[i] = ReadString();
                    array.Items = texts;
                    break;
                }
                default:
                    throw Bad($"array of type {member.Type}");
            }

            return array;
        }

        /// <summary> An array of structs is written member by member: which members any of them has, then each such member for all of them. </summary>
        private HkObject[] ReadStructs(HkClass type, int count, int depth)
        {
            if (depth > MaxDepth)
                throw Bad("structs nested too deep");

            Made(count, type.All.Length);
            var structs = new HkObject[count];
            for (var i = 0; i < count; i++)
                structs[i] = new HkObject(type);

            var members = type.All;
            var has = new bool[members.Length];
            ReadMask(has);
            for (var m = 0; m < members.Length; m++)
            {
                if (!has[m])
                    continue;
                if (members[m].Kind == Void)
                    throw Bad($"{type.Name}.{members[m].Name} has no type but has values");

                if (members[m].IsArray)
                {
                    for (var i = 0; i < count; i++)
                        SetColumn(structs[i], m, ReadValue(members[m], depth));
                    continue;
                }

                var column = ReadItems(members[m], count, depth, column: true);
                for (var i = 0; i < count; i++)
                    SetColumn(structs[i], m, ItemAt(column, members[m].Kind, i));
            }

            return structs;
        }

        private static void SetColumn(HkObject obj, int member, object? value)
        {
            obj.Values[member] = value;
            obj.Has[member] = true;
        }

        private readonly bool Shares(int bytes) => bytes >= LeastShared && !shared.IsEmpty;

        private static object? ItemAt(HkArray column, int kind, int i)
        {
            switch (column.Items)
            {
                case byte[] b: return b[i];
                case long[] l: return l[i];
                case HkRef[] r: return r[i];
                case HkObject[] o: return o[i];
                case string?[] s: return s[i];
                case object?[] t: return t[i];
                case float[] f:
                    var n = VecLength(kind);
                    return n == 0 ? f[i] : f.AsSpan(i * n, n).ToArray();
                default: return null;
            }
        }

        /// <summary> Counts what is made in bytes of memory, before it is made: an object without values takes hardly a byte in the file, so a broken file could ask for very many. </summary>
        private readonly void Made(int count, int values) => Takes(count * (EachObject + (long)EachValue * values));

        private readonly void Takes(long bytes)
        {
            file.Memory += bytes;
            if (file.Memory > Math.Min(16L * data.Length + (1 << 20), MostMemory))
                throw Bad("more objects than the file could hold");
        }

        private void Need(long bytes)
        {
            if (bytes < 0 || at > data.Length - bytes)
                throw Bad($"ends early at {at}");
        }

        /// <summary> A count that cannot be more than the bytes left (each item takes at least one byte, except where noted by the caller). </summary>
        private int ReadCount(int least)
        {
            var count = ReadInt();
            if (count < least || count > data.Length - at)
                throw Bad($"count {count} at {at}");
            return count;
        }

        private int ReadInt()
        {
            var value = ReadLong();
            if (value is < int.MinValue or > int.MaxValue)
                throw Bad($"number too big at {at}");
            return (int)value;
        }

        private long ReadLong()
        {
            Need(1);
            int b = data[at++];
            var negative = (b & 1) != 0;
            var value = (ulong)((b & 0x7F) >> 1);
            var shift = 6;
            while ((b & 0x80) != 0)
            {
                if (shift > 62)
                    throw Bad($"number too long at {at}");
                Need(1);
                b = data[at++];
                value |= (ulong)(b & 0x7F) << shift;
                shift += 7;
            }

            return negative ? -(long)value : (long)value;
        }

        private float ReadFloat()
        {
            Need(4);
            var value = BinaryPrimitives.ReadSingleLittleEndian(data[at..]);
            at += 4;
            return value;
        }

        private void ReadFloats(Span<float> into)
        {
            Need(into.Length * 4L);
            // The game runs on little-endian computers only, as the file is.
            data.Slice(at, into.Length * 4).CopyTo(MemoryMarshal.AsBytes(into));
            at += into.Length * 4;
        }

        private string? ReadString()
        {
            // A long, so that the place of a string written before (minus its number) cannot overflow.
            var length = ReadLong();
            if (length <= 0)
            {
                if (-length >= strings.Count)
                    throw Bad($"string {-length} of {strings.Count}");
                return strings[(int)-length];
            }

            if (length > int.MaxValue)
                throw Bad($"string of {length} bytes at {at}");

            Need(length);
            var text = Encoding.UTF8.GetString(data.Slice(at, (int)length));
            at += (int)length;
            strings.Add(text);
            return text;
        }
    }

    // ---- writing ----

    public byte[] Write()
    {
        var writer = new Writer(this);
        return writer.Run();
    }

    private sealed class Writer
    {
        private readonly HkTagfile file;
        private readonly MemoryStream output = new();
        private readonly Dictionary<string, int> strings = new(StringComparer.Ordinal) { [""] = 0 };
        private readonly Dictionary<HkClass, int> classes = new();

        public Writer(HkTagfile file) => this.file = file;

        public byte[] Run()
        {
            output.Write(Magic);
            WriteInt(TagFileInfo);
            WriteInt(file.Version);
            if (file.Version == 5)
                WriteWriter();
            for (var i = 0; i < file.Classes.Count; i++)
                classes[file.Classes[i]] = i + 1;

            foreach (var item in file.Order)
            {
                if (item > 0)
                {
                    WriteClass(file.Classes[item - 1]);
                    continue;
                }

                var obj = file.Objects[-item - 1];
                WriteInt(obj.Tag is TagObject ? TagObject : TagObjectRemember);
                WriteInt(classes.TryGetValue(obj.Class, out var index) ? index : throw new InvalidDataException($"class {obj.Class.Name} is not in the file"));
                WriteBody(obj);
            }

            WriteInt(TagFileEnd);
            return output.ToArray();
        }

        private void WriteWriter()
        {
            WriteString(file.Sdk);
            WriteShort(file.MaxPredicate);
            WriteShort((ushort)file.Predicates.Length);
            foreach (var predicate in file.Predicates)
                WriteShort(predicate);
        }

        private void WriteShort(ushort value)
        {
            output.WriteByte((byte)value);
            output.WriteByte((byte)(value >> 8));
        }

        private void WriteClass(HkClass type)
        {
            WriteInt(TagMetadata);
            WriteString(type.Name);
            WriteInt(type.Version);
            WriteInt(type.Parent != null ? classes[type.Parent] : 0);
            WriteInt(type.Members.Count);
            foreach (var member in type.Members)
            {
                WriteString(member.Name);
                WriteInt(member.Type);
                if (member.IsTuple)
                    WriteInt(member.Tuple);
                if (member.Kind is Object or Struct)
                    WriteString(member.ClassName);
            }
        }

        private void WriteBody(HkObject obj)
        {
            WriteMask(obj.Has);
            var members = obj.Class.All;
            for (var i = 0; i < members.Length; i++)
                if (obj.Has[i])
                    WriteValue(members[i], obj.Values[i]);
        }

        private void WriteMask(ReadOnlySpan<bool> has)
        {
            for (var i = 0; i < has.Length; i += 8)
            {
                var b = 0;
                for (var k = 0; k < 8 && i + k < has.Length; k++)
                    if (has[i + k])
                        b |= 1 << k;
                output.WriteByte((byte)b);
            }
        }

        private void WriteValue(HkMember member, object? value)
        {
            if (member.IsArray)
            {
                var array = value as HkArray ?? new HkArray();
                WriteInt(array.Count);
                WriteItems(member, array);
                return;
            }

            if (member.IsTuple)
            {
                var items = value as HkArray ?? new HkArray();
                WriteItems(member with { Type = member.Kind, Tuple = 0 }, new HkArray { Count = member.Tuple, Items = items.Items, IntWidth = items.IntWidth });
                return;
            }

            WriteOne(member, value);
        }

        private void WriteOne(HkMember member, object? value)
        {
            switch (member.Kind)
            {
                case Byte:
                    output.WriteByte(value is byte b ? b : (byte)0);
                    break;
                case Int:
                    WriteLong(value is long l ? l : 0);
                    break;
                case Real:
                    WriteFloat(value is float f ? f : 0f);
                    break;
                case Vec4 or Vec8 or Vec12 or Vec16:
                {
                    var floats = value as float[];
                    for (var i = 0; i < VecLength(member.Kind); i++)
                        WriteFloat(floats != null && i < floats.Length ? floats[i] : 0f);
                    break;
                }
                case Object:
                    WriteInt(value is HkRef r ? r.Index : 0);
                    break;
                case Struct:
                    WriteBody(value as HkObject ?? new HkObject(ClassOf(member)));
                    break;
                case CString:
                    WriteString(value as string);
                    break;
            }
        }

        private void WriteItems(HkMember member, HkArray array)
        {
            var count = array.Count;
            if (!array.Raw.IsEmpty)
                throw new InvalidDataException($"{member.Name} was left in the file it came from");
            if (member.IsTuple)
            {
                for (var i = 0; i < count; i++)
                    WriteValue(member with { Type = member.Type & ~ArrayFlag }, Item(array, i));
                return;
            }

            switch (member.Kind)
            {
                case Byte:
                    for (var i = 0; i < count; i++)
                        output.WriteByte(Item(array, i) is byte b ? b : (byte)0);
                    break;
                case Int:
                    WriteInt(array.IntWidth);
                    for (var i = 0; i < count; i++)
                        WriteLong(Item(array, i) is long l ? l : 0);
                    break;
                case Real or Vec4 or Vec8 or Vec12 or Vec16:
                {
                    var floats = array.Items as float[] ?? [];
                    var length = count * Math.Max(VecLength(member.Kind), 1);
                    for (var i = 0; i < length; i++)
                        WriteFloat(i < floats.Length ? floats[i] : 0f);
                    break;
                }
                case Object:
                    for (var i = 0; i < count; i++)
                        WriteInt(Item(array, i) is HkRef r ? r.Index : 0);
                    break;
                case Struct:
                    WriteStructs(ClassOf(member), array.Items as HkObject[] ?? [], count);
                    break;
                case CString:
                    for (var i = 0; i < count; i++)
                        WriteString(Item(array, i) as string);
                    break;
            }
        }

        private static object? Item(HkArray array, int i) =>
            array.Items is { } items && i < items.Length ? items.GetValue(i) : null;

        private void WriteStructs(HkClass type, HkObject[] structs, int count)
        {
            var members = type.All;
            var has = new bool[members.Length];
            for (var i = 0; i < count && i < structs.Length; i++)
                for (var m = 0; m < members.Length; m++)
                    has[m] |= structs[i].Has[m];
            WriteMask(has);

            for (var m = 0; m < members.Length; m++)
            {
                if (!has[m])
                    continue;

                var member = members[m];
                if (member.IsArray)
                {
                    for (var i = 0; i < count; i++)
                        WriteValue(member, i < structs.Length ? structs[i].Values[m] : null);
                    continue;
                }

                WriteItems(member, Column(member, structs, m, count));
            }
        }

        /// <summary> One member of every struct, as the array the file writes for it. </summary>
        private HkArray Column(HkMember member, HkObject[] structs, int m, int count)
        {
            object? At(int i) => i < structs.Length && structs[i].Has[m] ? structs[i].Values[m] : null;

            var column = new HkArray { Count = count };
            if (!member.IsTuple && member.Kind is Real or Vec4 or Vec8 or Vec12 or Vec16)
            {
                var n = Math.Max(VecLength(member.Kind), 1);
                var floats = new float[count * n];
                for (var i = 0; i < count; i++)
                {
                    if (At(i) is float f)
                        floats[i] = f;
                    else if (At(i) is float[] v)
                        v.AsSpan(0, Math.Min(v.Length, n)).CopyTo(floats.AsSpan(i * n));
                }

                column.Items = floats;
            }
            else if (!member.IsTuple && member.Kind == Struct)
            {
                var type = ClassOf(member);
                var items = new HkObject[count];
                for (var i = 0; i < count; i++)
                    items[i] = At(i) as HkObject ?? new HkObject(type);
                column.Items = items;
            }
            else
            {
                var items = new object?[count];
                for (var i = 0; i < count; i++)
                    items[i] = At(i);
                column.Items = items;
            }

            return column;
        }

        private HkClass ClassOf(HkMember member) =>
            (member.ClassName != null ? file.ClassNamed(member.ClassName) : null) ?? throw new InvalidDataException($"class {member.ClassName} is not in the file");

        private void WriteInt(int value) => WriteLong(value);

        private void WriteLong(long value)
        {
            var negative = value < 0;
            var rest = negative ? (ulong)(-value) : (ulong)value;
            var b = (int)((rest & 0x3F) << 1) | (negative ? 1 : 0);
            rest >>= 6;
            while (rest != 0)
            {
                output.WriteByte((byte)(b | 0x80));
                b = (int)(rest & 0x7F);
                rest >>= 7;
            }

            output.WriteByte((byte)b);
        }

        private void WriteFloat(float value)
        {
            Span<byte> bytes = stackalloc byte[4];
            BinaryPrimitives.WriteSingleLittleEndian(bytes, value);
            output.Write(bytes);
        }

        private void WriteString(string? text)
        {
            if (text == null)
            {
                WriteInt(-1);
                return;
            }

            if (strings.TryGetValue(text, out var index))
            {
                WriteInt(-index);
                return;
            }

            var bytes = Encoding.UTF8.GetBytes(text);
            WriteInt(bytes.Length);
            output.Write(bytes);
            strings[text] = strings.Count + 1;
        }
    }
}
