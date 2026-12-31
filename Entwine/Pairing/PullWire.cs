using System;
using System.Buffers.Binary;
using Entwine.Clothes;

namespace Entwine.Pairing;

/// <summary> Whether a pair may take the user's clothes off. </summary>
public enum PairClothes
{
    Ask,
    Always,
    Never,
}

/// <summary> What the one who wears the clothes says to a pull. Why not is never told. </summary>
internal enum PullAnswer : byte
{
    None = 0,

    /// <summary> They are asked. </summary>
    Heard = 1,

    /// <summary> It came off, or is on again. </summary>
    Done = 2,
    No = 3,
}

/// <summary> A pull at a pair's clothes and an answer to one of theirs, each with the number it goes by; 0 for none of it. </summary>
internal readonly record struct PullSaid(byte Number, Piece Piece, bool Off, int MsAgo, byte Answers, PullAnswer Answer);

/// <summary> Reads and writes a pull in a pair's live box (kind 28, since 1.11.0). Bytes 0 to 3 stay 0, so an Entwine from before skips it. </summary>
internal static class PullWire
{
    public const byte Kind = 28, Version = 1;
    public const int Bytes = 30;

    /// <summary> For so long, in milliseconds, it is said, and counts when it is read: a pull is one moment, never made up for later. </summary>
    public const int Fresh = 4_000;

    private const byte PieceBits = 3, OnFlag = 4;

    public static void Write(Span<byte> record, in PullSaid said)
    {
        record[..Bytes].Clear();
        (record[4], record[5], record[6]) = (Kind, Version, said.Number);
        if (said.Number != 0)
            record[7] = (byte)((byte)said.Piece | (said.Off ? 0 : OnFlag));
        BinaryPrimitives.WriteUInt16LittleEndian(record[8..], (ushort)Math.Clamp(said.MsAgo, 0, ushort.MaxValue));
        (record[10], record[11]) = (said.Answers, (byte)said.Answer);
    }

    /// <summary> False for any other record, one of a later version, and one with something in it that no Entwine writes. </summary>
    public static bool TryRead(ReadOnlySpan<byte> record, out PullSaid said)
    {
        said = default;
        if (record.Length < Bytes || BinaryPrimitives.ReadUInt32LittleEndian(record) != 0 || record[4] != Kind || record[5] != Version)
            return false;

        var (number, what, answers, answer) = (record[6], record[7], record[10], record[11]);
        var piece = (Piece)(what & PieceBits);
        if (number != 0 && (what > (OnFlag | PieceBits) || piece is not (Piece.Top or Piece.Bottom)) || number == 0 && what != 0 || answer > (byte)PullAnswer.No || (answers == 0) != (answer == 0))
            return false;

        said = new PullSaid(number, number == 0 ? default : piece, number != 0 && (what & OnFlag) == 0, BinaryPrimitives.ReadUInt16LittleEndian(record[8..]), answers, (PullAnswer)answer);
        return true;
    }
}
