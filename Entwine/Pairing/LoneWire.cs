using System;
using System.Buffers.Binary;
using Entwine.Deform;

namespace Entwine.Pairing;

/// <summary> What the user plays alone, as their pairs' live boxes say it: which one it is, counted up with each; in how many boxes it lies and how those are known; and how far it is. </summary>
internal readonly record struct LoneSaid(ushort Number, byte Boxes, uint Mark, AnimBeat Beat);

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

        said = new LoneSaid(number, boxes, BinaryPrimitives.ReadUInt32LittleEndian(record[9..]), new AnimBeat(written, clock / 1000.0, speed));
        return true;
    }
}
