using System;
using System.Buffers.Binary;

namespace Entwine.Deform;

/// <summary>
/// The bytes Sync and Line up add to a pair's live box beside intimate mode's record (see Intimate\ToolsSeam.cs for
/// when each goes): the box's last three bytes, which say what the sender's Entwine knows, and the record of a Sync
/// press outside intimate mode (kind 18). Line up has its own record, kind 17 (LineUpWire). Plugins from before skip
/// both kinds and never read the last three bytes.
/// <code>
/// box bytes 317-319 (after the 17 of its own and room for ten records of 30)
///   317        bit 0 knows Sync, bit 1 knows Line up; bits 2-7 stay 0
///   318-319    0
/// press record, kind 18 (the same places as the press in intimate mode's record)
///   bytes 0-3    0 (where a pet's number goes)
///   byte  4      18
///   byte  5      bit 2 knows Sync, bit 3 knows Line up; the rest 0
///   bytes 6-7    ms since the press, 0 to 65535 (aged at write)
///   byte  14     press number: 1 to 255 (0 for none)
///   the rest     0
/// </code>
/// </summary>
internal static class ToolsWire
{
    /// <summary> The kind of the line-up's record (LineUpWire), and of a Sync press outside intimate mode. Anything above 2 is skipped by plugins that do not know it. </summary>
    public const byte LineUpKind = 17, PressKind = 18;

    public const int Bytes = 30;

    /// <summary> Where the box's last three bytes begin: after its own 17 and ten records. </summary>
    public const int TailAt = 17 + 10 * 30, TailBytes = 3;

    /// <summary> What the sender's Entwine knows. </summary>
    [Flags]
    public enum Knows : byte
    {
        None = 0,
        Sync = 1,
        LineUp = 2,
    }

    /// <summary> What this plugin knows: both. </summary>
    public const Knows ThisBuild = Knows.Sync | Knows.LineUp;

    /// <summary> How old a press may be when it is heard and still acted on, in milliseconds: older ones are logged and do nothing. </summary>
    public const int PressFresh = 3000;

    /// <summary> Writes the box's last three bytes. The box is the whole plain box, at least <see cref="TailAt"/> + 3 bytes long. </summary>
    public static void WriteTail(Span<byte> box, Knows knows)
    {
        box[TailAt] = (byte)(knows & ThisBuild);
        box[TailAt + 1] = box[TailAt + 2] = 0;
    }

    /// <summary> What the box's last three bytes say; nothing from a box too short to have them, and from a plugin from before (they are 0 there). </summary>
    public static Knows ReadTail(ReadOnlySpan<byte> box) => box.Length >= TailAt + TailBytes ? (Knows)box[TailAt] & ThisBuild : Knows.None;

    /// <summary> The press record (kind 18): a press of Sync this many milliseconds ago. </summary>
    public static void WritePress(Span<byte> record, byte number, int msAgo, Knows knows)
    {
        record[..Bytes].Clear();
        record[4] = PressKind;
        record[5] = (byte)((byte)(knows & ThisBuild) << 2);
        BinaryPrimitives.WriteUInt16LittleEndian(record[6..], (ushort)Math.Clamp(msAgo, 0, ushort.MaxValue));
        record[14] = number;
    }

    /// <summary>
    /// The Sync press in a record: from the press record (kind 18), or from intimate mode's record (kind 16) when that
    /// reads as a flow. False for any other record, and for one with a pet's number in it.
    /// </summary>
    public static bool TryReadPress(ReadOnlySpan<byte> record, out byte number, out int msAgo, out Knows knows)
    {
        (number, msAgo, knows) = (0, 0, Knows.None);
        if (record.Length < Bytes || BinaryPrimitives.ReadUInt32LittleEndian(record) != 0)
            return false;

        if (record[4] == IntimateWire.Kind)
        {
            if (!IntimateWire.TryRead(record, out _, out var flow, out _))
                return false;

            (number, msAgo) = (flow.SyncNumber, flow.SyncAgo);
            knows = (flow.KnowsSync ? Knows.Sync : 0) | (flow.KnowsLineUp ? Knows.LineUp : 0);
            return true;
        }

        if (record[4] != PressKind)
            return false;

        number = record[14];
        msAgo = BinaryPrimitives.ReadUInt16LittleEndian(record[6..]);
        knows = (Knows)(record[5] >> 2) & ThisBuild;
        return true;
    }

    /// <summary> The number of the next press: 1 to 255 and round to 1 again; 0 is never a press. </summary>
    public static byte Next(byte number) => number >= 255 ? (byte)1 : (byte)(number + 1);

    /// <summary> True when one press number comes after another, counting round past 255. 0 (no press) never does. </summary>
    public static bool Newer(byte a, byte b) => a != 0 && a != b && (b == 0 || (byte)(a - b) < 128);
}
