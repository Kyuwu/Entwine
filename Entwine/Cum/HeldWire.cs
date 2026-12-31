using System;
using System.Buffers.Binary;

namespace Entwine.Cum;

/// <summary> Reads and writes what the user's own body holds, in a pair's live box (kind 27). Bytes 0 to 3 stay 0, so plugins from before skip it.
/// It says nothing of who it is from, or of anybody else. </summary>
internal static class HeldWire
{
    public const byte Kind = 27, Version = 1;
    public const int Bytes = 30;

    /// <summary> Four bytes for each opening, from here: what it does and the plug, how much, how much there was as a push began, and how long ago that is. </summary>
    private const int PartsAt = 7, PartBytes = 4;

    private const byte PlugFlag = 8, DoesBits = 7;
    private const float PerLoad = 50f, PerSecond = 20f;

    public static void Write(Span<byte> record, in HeldSaid said)
    {
        record[..Bytes].Clear();
        (record[4], record[5], record[6]) = (Kind, Version, (byte)Math.Clamp(said.Speed, 0, CumHeld.DripFor.Length - 1));
        Write(record[PartsAt..], said.Vagina);
        Write(record[(PartsAt + PartBytes)..], said.Anus);
    }

    private static void Write(Span<byte> part, in HeldPart said)
    {
        part[0] = (byte)((byte)said.Is | (said.Plug ? PlugFlag : 0));
        (part[1], part[2], part[3]) = (Byte(said.Loads, PerLoad, CumHeld.Room), Byte(said.Began, PerLoad, CumHeld.Room), Byte(said.For, PerSecond, CumHeld.PushMost));
    }

    private static byte Byte(float value, float per, float most) => float.IsFinite(value) ? (byte)MathF.Round(Math.Clamp(value, 0f, most) * per) : (byte)0;

    /// <summary> False for any other record, one of a later version, and one with a number in it that no Entwine writes. </summary>
    public static bool TryRead(ReadOnlySpan<byte> record, out HeldSaid said)
    {
        said = default;
        if (record.Length < Bytes || BinaryPrimitives.ReadUInt32LittleEndian(record) != 0 || record[4] != Kind || record[5] != Version || record[6] >= CumHeld.DripFor.Length
            || !TryRead(record[PartsAt..], out HeldPart vagina) || !TryRead(record[(PartsAt + PartBytes)..], out HeldPart anus))
            return false;

        said = new HeldSaid(vagina, anus, record[6]);
        return true;
    }

    private static bool TryRead(ReadOnlySpan<byte> part, out HeldPart said)
    {
        said = default;
        if (part[0] > (PlugFlag | DoesBits) || (part[0] & DoesBits) > (byte)HeldIs.Waits || MathF.Max(part[1], part[2]) > CumHeld.Room * PerLoad || part[3] > CumHeld.PushMost * PerSecond)
            return false;

        said = new HeldPart((HeldIs)(part[0] & DoesBits), part[1] / PerLoad, (part[0] & PlugFlag) != 0, part[2] / PerLoad, part[3] / PerSecond);
        return true;
    }
}
