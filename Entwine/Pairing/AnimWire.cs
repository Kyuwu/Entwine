using System;
using System.Buffers.Binary;
using Entwine.Anims;
using Entwine.Deform;

namespace Entwine.Pairing;

/// <summary> What a screen says to a pair's question for an animation. A yes is none of these: it is playing it (<see cref="AnimShared.Plays"/>). </summary>
internal enum AnimReply : byte
{
    None,

    /// <summary> Heard: it is being fetched, looked at, or the user is asked. </summary>
    Heard,
    No,
    RanOut,
    Cannot,

    /// <summary> They asked too often in a row: the user is not asked again for a while. </summary>
    Later,
}

/// <summary> What one screen tells a pair about the animation they play or may play, all of it each time, so a lost record does no harm. Plays, Asks and Answers are numbers, 0 for none.
/// A new Turn means that who sent it Leads: the other goes by their clock, pace and parts. Apart and Host are Adjust's, null from an older Entwine. </summary>
internal readonly record struct AnimShared(ushort Plays, ushort Asks = 0, byte Boxes = 0, uint Mark = 0, ushort Answers = 0, AnimReply Reply = AnimReply.None, byte Turn = 0, bool Leads = false,
    bool Swapped = false, AnimBeat Beat = default, bool Here = false, LineUpOffset? Apart = null, LineUpOffset? Host = null)
{
    /// <summary> Whose question or animation counts where the two screens have different ones: the later number, counting round past 65535; for one and the same, and where neither is later, the name
    /// decides as everywhere else. Both screens come to the same. </summary>
    public static bool Wins(ushort theirs, ushort mine, bool theirsWinsTies)
        => (ushort)(theirs - mine) is var off && off is 0 or 0x8000 ? theirsWinsTies : off < 0x8000;

    /// <summary> The same for the number of a change of the pace or the parts. </summary>
    public static bool Later(byte theirs, byte mine, bool theirsWinsTies)
        => (byte)(theirs - mine) is var off && off is 0 or 0x80 ? theirsWinsTies : off < 0x80;
}

/// <summary> A newer live box of a pair was read. "Said" is what it says of an animation, null when nothing is on there.
/// "Written" is when the mailbox got it, and "Run" which run of their plugin wrote it, as each counts anew. </summary>
internal readonly record struct AnimIn(string From, AnimShared? Said, long Written, uint Run, bool TheirsWinsTies);

/// <summary> Reads and writes the record of an animation two pairs play (kind 21) in a live box. Bytes 0 to 3 stay 0, so plugins from before skip it and never take it for a pet: what a pet has in the last bytes
/// is only read with a number there. How the two are set apart fills the last five and the upper half of byte 6, which the first builds that play together never look at. </summary>
internal static class AnimWire
{
    /// <summary> The record's kind and version; a later version is not read. </summary>
    public const byte Kind = 21, Version = 1;

    public const int Bytes = 30;

    private const byte LeadsBit = 1, SwappedBit = 2, HereBit = 4, ApartBit = 8;

    /// <summary> How the two are set apart, one behind the other from the lowest bit: ahead and to the right in 11 bits each and up in 10, in millimetres from the least there may be, and the turn in 12, in tenths of
    /// a degree. </summary>
    private const int AcrossBits = 11, UpBits = 10, TurnBits = 12, PerMetre = 1000, PerDegree = 10, Across = (int)(AnimApart.Most * PerMetre), Up = (int)(AnimApart.MostUp * PerMetre), Round = 360 * PerDegree;

    /// <summary> The furthest ahead one can be said to begin, and the longest one can have run, in milliseconds. </summary>
    private const int Soonest = -(int)((AnimParcel.LongestLead + 5f) * 1000f), Longest = 24 * 60 * 60 * 1000;

    /// <summary> A pace in hundredths. </summary>
    private const float PerSpeed = 100f;

    /// <param name="arrives"> When the mailbox will have it, by this computer's clock: the clock in it is as it will be then. </param>
    public static void Write(Span<byte> record, in AnimShared said, long arrives)
    {
        record[..Bytes].Clear();
        record[4] = Kind;
        record[5] = Version;
        record[6] = (byte)((said.Leads ? LeadsBit : 0) | (said.Swapped ? SwappedBit : 0) | (said.Here ? HereBit : 0));
        record[7] = (byte)said.Reply;
        BinaryPrimitives.WriteUInt16LittleEndian(record[8..], said.Plays);
        BinaryPrimitives.WriteUInt16LittleEndian(record[10..], said.Asks);
        BinaryPrimitives.WriteUInt16LittleEndian(record[12..], said.Answers);
        record[14] = said.Boxes;
        record[15] = said.Turn;
        BinaryPrimitives.WriteUInt32LittleEndian(record[16..], said.Mark);
        record[20] = (byte)MathF.Round(PaceModel.Clamp(said.Beat.Speed) * PerSpeed);
        var clock = said.Plays != 0 ? said.Beat.Where(arrives) * 1000.0 : 0.0;
        BinaryPrimitives.WriteInt32LittleEndian(record[21..], double.IsFinite(clock) ? (int)Math.Clamp(Math.Round(clock), Soonest, Longest) : 0);
        if (said.Apart is not { } apart)
            return;

        var bits = Packed(AnimApart.Within(apart));
        record[6] |= (byte)(ApartBit | (byte)((bits & 15) << 4));
        BinaryPrimitives.WriteUInt32LittleEndian(record[25..], (uint)(bits >> 4));
        record[29] = (byte)(bits >> 36);
    }

    /// <summary> In how many bits. </summary>
    internal const int PackedBits = 2 * AcrossBits + UpBits + TurnBits;

    internal static ulong Packed(in LineUpOffset apart)
    {
        var turn = ((int)MathF.Round(apart.Turn * PerDegree) % Round + Round) % Round;
        return Steps(apart.Forward, Across) | Steps(apart.Right, Across) << AcrossBits | Steps(apart.Up, Up) << (2 * AcrossBits) | (ulong)turn << (2 * AcrossBits + UpBits);

        static ulong Steps(float metres, int most) => (ulong)(Math.Clamp((int)MathF.Round(metres * PerMetre), -most, most) + most);
    }

    /// <summary> False for one that nobody writes. </summary>
    internal static bool TryUnpack(ulong bits, out LineUpOffset apart)
    {
        var (forward, right, up, turn) = (Next(ref bits, AcrossBits), Next(ref bits, AcrossBits), Next(ref bits, UpBits), Next(ref bits, TurnBits));
        apart = AnimApart.Within(new LineUpOffset((forward - Across) / (float)PerMetre, (right - Across) / (float)PerMetre, (up - Up) / (float)PerMetre, turn / (float)PerDegree));
        return forward <= 2 * Across && right <= 2 * Across && up <= 2 * Up && turn < Round;

        static int Next(ref ulong from, int count)
        {
            var value = (int)(from & ((1UL << count) - 1));
            from >>= count;
            return value;
        }
    }

    /// <summary> Reads one; false for any other record, one of a later version, and one with a number in it that no Entwine writes. </summary>
    /// <param name="written"> When the mailbox got it, by this computer's clock. </param>
    public static bool TryRead(ReadOnlySpan<byte> record, long written, out AnimShared said)
    {
        said = default;
        if (record.Length < Bytes || BinaryPrimitives.ReadUInt32LittleEndian(record) != 0 || record[4] != Kind || record[5] != Version)
            return false;

        var (plays, asks, answers) = (BinaryPrimitives.ReadUInt16LittleEndian(record[8..]), BinaryPrimitives.ReadUInt16LittleEndian(record[10..]), BinaryPrimitives.ReadUInt16LittleEndian(record[12..]));
        var (reply, boxes) = ((AnimReply)record[7], record[14]);
        var (speed, clock) = (record[20] / PerSpeed, BinaryPrimitives.ReadInt32LittleEndian(record[21..]));
        if (reply > AnimReply.Later || boxes > AnimParcel.MostBoxes || boxes == 0 != (asks == 0) || speed is < PaceModel.Least or > PaceModel.Most || clock is < Soonest or > Longest)
            return false;

        LineUpOffset? apart = null;
        if ((record[6] & ApartBit) != 0)
        {
            if (!TryUnpack((uint)(record[6] >> 4) | (ulong)BinaryPrimitives.ReadUInt32LittleEndian(record[25..]) << 4 | (ulong)record[29] << 36, out var set))
                return false;
            apart = set;
        }

        said = new AnimShared(plays, asks, boxes, BinaryPrimitives.ReadUInt32LittleEndian(record[16..]), answers, answers != 0 ? reply : AnimReply.None, record[15], (record[6] & LeadsBit) != 0,
            (record[6] & SwappedBit) != 0, new AnimBeat(written, clock / 1000.0, speed), (record[6] & HereBit) != 0, apart);
        return true;
    }
}

/// <summary> Reads and writes where the one whose spot it is was put in an animation two pairs play (kind 26), beside the record of that: it is in the box only while they were put anywhere, and an Entwine that knows
/// of it (<see cref="ToolsWire.Knows.Movers"/>) and has none in there has them where the animation does. Bytes 0 to 3 stay 0, so plugins from before skip it. </summary>
internal static class HostWire
{
    public const byte Kind = 26, Version = 1;
    public const int Bytes = 30;

    /// <param name="number"> Which animation it is about (<see cref="AnimShared.Plays"/>). </param>
    public static void Write(Span<byte> record, ushort number, in LineUpOffset host)
    {
        record[..Bytes].Clear();
        (record[4], record[5]) = (Kind, Version);
        BinaryPrimitives.WriteUInt16LittleEndian(record[6..], number);
        BinaryPrimitives.WriteUInt64LittleEndian(record[8..], AnimWire.Packed(AnimApart.Within(host)));
    }

    /// <summary> False for any other record, one of a later version, and one with a number in it that no Entwine writes. </summary>
    public static bool TryRead(ReadOnlySpan<byte> record, out ushort number, out LineUpOffset host)
    {
        (number, host) = (0, default);
        if (record.Length < Bytes || BinaryPrimitives.ReadUInt32LittleEndian(record) != 0 || record[4] != Kind || record[5] != Version)
            return false;

        number = BinaryPrimitives.ReadUInt16LittleEndian(record[6..]);
        var bits = BinaryPrimitives.ReadUInt64LittleEndian(record[8..]);
        return number != 0 && bits >> AnimWire.PackedBits == 0 && AnimWire.TryUnpack(bits, out host);
    }
}
