using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace Entwine.Anims;

/// <summary> One animation of a .pap's table: its name in the timeline, its type, which of the Havok part's bindings it is, and whether it is for a face. </summary>
internal readonly record struct PapEntry(string Name, short Type, short HavokIndex, int Face);

/// <summary> An animation file of the game (.pap): a header, the table of its animations, the Havok part with the movement, then its timelines.
/// Reads nothing but the header and the table; anything that does not add up is an <see cref="InvalidDataException"/>. </summary>
internal sealed class PapFile
{
    private const int HeaderSize = 26, EntrySize = 40, NameSize = 32;
    private const uint KnownVersion = 0x00020001;

    /// <summary> More animations than any file has: the game's own go to some hundreds. </summary>
    public const int MostEntries = 4096;

    /// <summary> The body the movement was made on: 801 for c0801. Read for people only; other kinds count their own models. </summary>
    public short ModelId;

    /// <summary> 0 a person, 1 a monster, 2 a demihuman, 3 a weapon. </summary>
    public byte ModelType;
    public byte Variant;
    public PapEntry[] Entries = [];

    /// <summary> Where the Havok part is in the file. </summary>
    public Range Havok;

    /// <summary> Where the timelines after it are. </summary>
    public Range Timelines;

    public bool IsHuman => ModelType == 0;

    public static bool Looks(ReadOnlySpan<byte> file) => file.Length >= HeaderSize && file[..4].SequenceEqual("pap "u8);

    public static PapFile Read(ReadOnlySpan<byte> file)
    {
        if (!Looks(file))
            throw new InvalidDataException("not an animation file (.pap)");

        var version = BinaryPrimitives.ReadUInt32LittleEndian(file[4..]);
        if (version != KnownVersion)
            throw new InvalidDataException($"animation file (.pap) of version {version:X}, only {KnownVersion:X} is known");

        int count = BinaryPrimitives.ReadInt16LittleEndian(file[8..]);
        long table = BinaryPrimitives.ReadInt32LittleEndian(file[14..]);
        long havok = BinaryPrimitives.ReadInt32LittleEndian(file[18..]);
        long timelines = BinaryPrimitives.ReadInt32LittleEndian(file[22..]);
        if (count is < 1 or > MostEntries)
            throw new InvalidDataException($"animation file (.pap) with {count} animations");
        if (table < HeaderSize || table + (long)count * EntrySize > file.Length)
            throw new InvalidDataException($"animation file (.pap) puts its table of {count} at {table} of {file.Length}");
        if (havok < HeaderSize || havok >= timelines || timelines > file.Length)
            throw new InvalidDataException($"animation file (.pap) puts its movement at {havok} to {timelines} of {file.Length}");

        var entries = new PapEntry[count];
        for (var i = 0; i < count; i++)
        {
            var at = file.Slice((int)table + i * EntrySize, EntrySize);
            var name = at[..NameSize];
            var end = name.IndexOf((byte)0);
            entries[i] = new PapEntry(Encoding.ASCII.GetString(end < 0 ? name : name[..end]), BinaryPrimitives.ReadInt16LittleEndian(at[32..]),
                BinaryPrimitives.ReadInt16LittleEndian(at[34..]), BinaryPrimitives.ReadInt32LittleEndian(at[36..]));
        }

        return new PapFile
        {
            ModelId = BinaryPrimitives.ReadInt16LittleEndian(file[10..]), ModelType = file[12], Variant = file[13], Entries = entries,
            Havok = (int)havok..(int)timelines, Timelines = (int)timelines..file.Length,
        };
    }
}
