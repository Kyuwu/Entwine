using System;
using System.Buffers.Binary;
using Entwine.Deform;

namespace Entwine.Pairing;

/// <summary> What the user plays alone, as their pairs' live boxes say it: which one it is, counted up with each; in how many boxes it lies and how those are known; and how far it is. </summary>
/// <param name="Duo"> They play it with somebody (<see cref="DuoWire"/>); null for alone. Then there is no number: the couple's changes with each. </param>
/// <param name="MayWalk"> It goes on while they walk. An Entwine from before does not look at this, and shows it whenever they stand. </param>
internal readonly record struct LoneSaid(ushort Number, byte Boxes, uint Mark, AnimBeat Beat, DuoSaid? Duo = null, bool MayWalk = false);

/// <summary> What one of two who play together says of it to those who only watch. </summary>
/// <param name="Couple"> The same from both of the two and in no other animation, made of what only they share: it brings the two together for whoever hears of both, and tells everybody else nothing of who the other one is. </param>
/// <param name="Second"> The one who says this has the second of the two movements. </param>
/// <param name="Here"> It is played where the one who says this stands. </param>
/// <param name="Apart"> How the two are set apart by hand (<see cref="Anims.AnimApart.Kept"/>). </param>
/// <param name="Host"> Where the one whose spot it is was put (<see cref="Anims.AnimApart.Host"/>); nothing from an Entwine from before 1.10.0. </param>
internal readonly record struct DuoSaid(uint Couple, bool Second, bool Here, LineUpOffset Apart, LineUpOffset Host = default);

/// <summary> Reads and writes that record (kind 22). Bytes 0 to 3 stay 0, so plugins from before skip it. </summary>
internal static class LoneWire
{
    public const byte Kind = 22, Version = 1;
    public const int Bytes = 30;

    private const float PerSpeed = 100f;
    private const int Soonest = -(int)((AnimParcel.LongestLead + 5f) * 1000f), Longest = 24 * 60 * 60 * 1000;

    /// <param name="arrives"> When the mailbox will have it, by this computer's clock. </param>
    public static void Write(Span<byte> record, in LoneSaid said, long arrives)
    {
        record[..Bytes].Clear();
        (record[4], record[5], record[8]) = (Kind, Version, said.Boxes);
        BinaryPrimitives.WriteUInt16LittleEndian(record[6..], said.Number);
        BinaryPrimitives.WriteUInt32LittleEndian(record[9..], said.Mark);
        var clock = said.Beat.Where(arrives) * 1000.0;
        BinaryPrimitives.WriteInt32LittleEndian(record[13..], double.IsFinite(clock) ? (int)Math.Clamp(Math.Round(clock), Soonest, Longest) : 0);
        record[17] = (byte)MathF.Round(PaceModel.Clamp(said.Beat.Speed) * PerSpeed);
        record[18] = said.MayWalk ? (byte)1 : (byte)0;
    }

    /// <summary> False for any other record, one of a later version, and one with a number in it that no Entwine writes. </summary>
    public static bool TryRead(ReadOnlySpan<byte> record, long written, out LoneSaid said)
    {
        said = default;
        if (record.Length < Bytes || record[4] != Kind || record[5] != Version)
            return false;

        var (number, boxes) = (BinaryPrimitives.ReadUInt16LittleEndian(record[6..]), record[8]);
        var (clock, speed) = (BinaryPrimitives.ReadInt32LittleEndian(record[13..]), record[17] / PerSpeed);
        if (number == 0 || boxes is 0 or > LoneParcel.MostBoxes || clock is < Soonest or > Longest || speed is < PaceModel.Least or > PaceModel.Most)
            return false;

        said = new LoneSaid(number, boxes, BinaryPrimitives.ReadUInt32LittleEndian(record[9..]), new AnimBeat(written, clock / 1000.0, speed), MayWalk: (record[18] & 1) != 0);
        return true;
    }
}

/// <summary> Reads and writes what one of two who play together says to those who watch (kind 23). Bytes 0 to 3 stay 0, so plugins from before skip it. How the two are set apart lies as in <see cref="AnimWire"/>. </summary>
internal static class DuoWire
{
    public const byte Kind = 23, Version = 1;
    public const int Bytes = 30;

    private const byte SecondBit = 1, HereBit = 2, WalksBit = 4;
    private const float PerSpeed = 100f;
    private const int Soonest = -(int)((AnimParcel.LongestLead + 5f) * 1000f), Longest = 24 * 60 * 60 * 1000;

    /// <param name="arrives"> When the mailbox will have it, by this computer's clock. </param>
    public static void Write(Span<byte> record, in LoneSaid said, in DuoSaid duo, long arrives)
    {
        record[..Bytes].Clear();
        var bits = AnimWire.Packed(Anims.AnimApart.Within(duo.Apart));
        (record[4], record[5], record[7]) = (Kind, Version, said.Boxes);
        record[6] = (byte)((duo.Second ? SecondBit : 0) | (duo.Here ? HereBit : 0) | (said.MayWalk ? WalksBit : 0) | (byte)((bits & 15) << 4));
        BinaryPrimitives.WriteUInt32LittleEndian(record[8..], duo.Couple);
        BinaryPrimitives.WriteUInt32LittleEndian(record[12..], said.Mark);
        var clock = said.Beat.Where(arrives) * 1000.0;
        BinaryPrimitives.WriteInt32LittleEndian(record[16..], double.IsFinite(clock) ? (int)Math.Clamp(Math.Round(clock), Soonest, Longest) : 0);
        record[20] = (byte)MathF.Round(PaceModel.Clamp(said.Beat.Speed) * PerSpeed);
        BinaryPrimitives.WriteUInt32LittleEndian(record[21..], Coarse(Anims.AnimApart.Within(duo.Host)));
        BinaryPrimitives.WriteUInt32LittleEndian(record[25..], (uint)(bits >> 4));
        record[29] = (byte)(bits >> 36);
    }

    /// <summary> Where the host was put, in what room there is: whole centimetres from the least there may be, ahead and to the right in 8 bits each and up in 7, and whole degrees in 9. The two go along as one piece, so
    /// how they are to each other is as exact as ever. 0 is nothing, as an Entwine from before has it: a metre back and a metre to the left at once is further than anybody goes. </summary>
    private static uint Coarse(in LineUpOffset host)
    {
        if (host == LineUpOffset.Zero)
            return 0;

        var turn = ((int)MathF.Round(host.Turn) % 360 + 360) % 360;
        return (uint)((int)MathF.Round(host.Forward * 100f) + 100) | (uint)((int)MathF.Round(host.Right * 100f) + 100) << 8 | (uint)((int)MathF.Round(host.Up * 100f) + 50) << 16 | (uint)turn << 23;
    }

    /// <summary> False for one that nobody writes. </summary>
    private static bool TryCoarse(uint bits, out LineUpOffset host)
    {
        host = default;
        if (bits == 0)
            return true;

        var (forward, right, up, turn) = ((int)(bits & 255), (int)(bits >> 8 & 255), (int)(bits >> 16 & 127), (int)(bits >> 23));
        host = Anims.AnimApart.Within(new LineUpOffset((forward - 100) / 100f, (right - 100) / 100f, (up - 50) / 100f, turn));
        return forward <= 200 && right <= 200 && up <= 100 && turn < 360;
    }

    /// <summary> False for any other record, one of a later version, and one with a number in it that no Entwine writes. </summary>
    public static bool TryRead(ReadOnlySpan<byte> record, long written, out LoneSaid said)
    {
        said = default;
        if (record.Length < Bytes || BinaryPrimitives.ReadUInt32LittleEndian(record) != 0 || record[4] != Kind || record[5] != Version)
            return false;

        var (boxes, couple) = (record[7], BinaryPrimitives.ReadUInt32LittleEndian(record[8..]));
        var (clock, speed) = (BinaryPrimitives.ReadInt32LittleEndian(record[16..]), record[20] / PerSpeed);
        if (couple == 0 || boxes is 0 or > CoupleParcel.MostBoxes || clock is < Soonest or > Longest || speed is < PaceModel.Least or > PaceModel.Most
            || !AnimWire.TryUnpack((uint)(record[6] >> 4) | (ulong)BinaryPrimitives.ReadUInt32LittleEndian(record[25..]) << 4 | (ulong)record[29] << 36, out var apart)
            || !TryCoarse(BinaryPrimitives.ReadUInt32LittleEndian(record[21..]), out var host))
            return false;

        said = new LoneSaid(0, boxes, BinaryPrimitives.ReadUInt32LittleEndian(record[12..]), new AnimBeat(written, clock / 1000.0, speed),
            new DuoSaid(couple, (record[6] & SecondBit) != 0, (record[6] & HereBit) != 0, apart, host), (record[6] & WalksBit) != 0);
        return true;
    }
}
