using System;
using System.Buffers.Binary;

namespace Entwine.Deform;

/// <summary> The bytes Sync and Line up add to a pair's live box beside intimate mode's record (see Intimate\ToolsSeam.cs for when each goes). </summary>
internal static class ToolsWire
{
    /// <summary> The kind of the line-up's record (LineUpWire), and of a Sync press outside intimate mode. </summary>
    public const byte LineUpKind = 17, PressKind = 18;

    public const int Bytes = 30;

    /// <summary> Where the box's last three bytes begin: after its own 17 and ten records. </summary>
    public const int TailAt = 17 + 10 * 30, TailBytes = 3;

    /// <summary> What the sender's Entwine knows. </summary>
    [Flags]
    public enum Knows : ushort
    {
        None = 0,
        Sync = 1,
        LineUp = 2,

        /// <summary> Plays an animation of the Animations tab together with a pair (AnimWire). Said in the setup box too, as a pair who does nothing writes no live box. </summary>
        Anims = 4,

        /// <summary> Shows what a pair plays alone out of the Animations tab on that pair's body (LoneWire). </summary>
        Lones = 8,

        /// <summary> Shows an animation two pairs play together, on the bodies of both, where it hears of it from both (DuoWire). </summary>
        Duos = 16,

        /// <summary> Shows what a round of somebody else's does to their body: the pace, the climax, what is picked (RoundWire). </summary>
        Rounds = 32,

        /// <summary> An animation for two stands still outside until a place is picked (since 1.10.0), and does so on the sender's screen: the switch for it, adult content and intimate mode are on
        /// there. Only in the live box, which is written anew all the time; the setup box never says it. </summary>
        Pauses = 64,

        /// <summary> In an animation two pairs play either of the two can be moved by hand, also the one whose spot it is (HostWire, since 1.10.0). </summary>
        Movers = 128,

        /// <summary> Plays and shows an animation for two that takes more than the usual three boxes (AnimParcel.UsualBoxes, since 1.11.0). </summary>
        Longs = 256,

        /// <summary> Keeps the player's cum where the setup it got says it may go on that body (CharacterSetup.CumUpTo, since 1.11.0). </summary>
        CumUpTo = 512,
    }

    /// <summary> What this plugin knows: all of it. </summary>
    public const Knows ThisBuild = Knows.Sync | Knows.LineUp | Knows.Anims | Knows.Lones | Knows.Duos | Knows.Rounds | Knows.Pauses | Knows.Movers | Knows.Longs | Knows.CumUpTo;

    /// <summary> What a press says its sender knows: these two only, in the same bits as intimate mode's record has them. </summary>
    private const Knows WithPress = Knows.Sync | Knows.LineUp;

    /// <summary> How old a press may be when it is heard and still acted on, in milliseconds: older ones are logged and do nothing. </summary>
    public const int PressFresh = 3000;

    /// <summary> Writes the box's last three bytes. </summary>
    public static void WriteTail(Span<byte> box, Knows knows)
    {
        var said = (ushort)(knows & ThisBuild);
        (box[TailAt], box[TailAt + 1], box[TailAt + 2]) = ((byte)said, (byte)(said >> 8), 0);
    }

    /// <summary> What the box's last three bytes say; nothing from a box too short to have them, and from a plugin from before (they are 0 there). </summary>
    public static Knows ReadTail(ReadOnlySpan<byte> box) => box.Length >= TailAt + TailBytes ? (Knows)(box[TailAt] | box[TailAt + 1] << 8) & ThisBuild : Knows.None;

    /// <summary> The press record (kind 18): a press of Sync this many milliseconds ago. </summary>
    public static void WritePress(Span<byte> record, byte number, int msAgo, Knows knows)
    {
        record[..Bytes].Clear();
        record[4] = PressKind;
        record[5] = (byte)((byte)(knows & WithPress) << 2);
        BinaryPrimitives.WriteUInt16LittleEndian(record[6..], (ushort)Math.Clamp(msAgo, 0, ushort.MaxValue));
        record[14] = number;
    }

    /// <summary> The Sync press in a record: from the press record (kind 18), or from intimate mode's record (kind 16) when that reads as a flow. </summary>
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
        knows = (Knows)(record[5] >> 2) & WithPress;
        return true;
    }

    /// <summary> The number of the next press: 1 to 255 and round to 1 again; 0 is never a press. </summary>
    public static byte Next(byte number) => number >= 255 ? (byte)1 : (byte)(number + 1);

    /// <summary> True when one press number comes after another, counting round past 255. 0 (no press) never does. </summary>
    public static bool Newer(byte a, byte b) => a != 0 && a != b && (b == 0 || (byte)(a - b) < 128);
}
