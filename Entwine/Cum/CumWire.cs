using System;
using System.Buffers.Binary;

namespace Entwine.Cum;

/// <summary> What a cum record says happened last. </summary>
internal enum CumWhat : byte
{
    /// <summary> The Cum button, key or command: six pulses from the sender's tip. </summary>
    Shot = 0,

    /// <summary> Push out: what fills the vagina, or the anus. </summary>
    PushVagina = 1,
    PushAnus = 2,

    /// <summary> The giver's climax began: its pulses go by this seed. </summary>
    ClimaxSeed = 3,

    /// <summary> Push out of a filled mouth: spat. Plugins from before it do not read the record at all (see <see cref="CumWire.TryRead"/>). </summary>
    PushMouth = 4,

    /// <summary> The Cum button, key or command of one who comes from the pussy: six pulses squirted. Plugins from before it do not read the record. </summary>
    Squirt = 5,

    /// <summary> The first pulse of a climax in a round with somebody sets off, for those who only watch: shot, or squirted. Whoever the round is with has its pulses from the round itself.
    /// Plugins from before it do not read the record. </summary>
    Comes = 6,
    ComesSquirting = 7,
}

/// <summary> One cum record sent to a pair: what happened last, when, its seed, and how often they cleaned.
/// Both counters go from 255 back to 1; 0 means nothing yet. </summary>
internal readonly record struct CumNews(byte Serial, int MsAgo, byte Seed, CumWhat What, byte Cleans);

/// <summary> Reads and writes the cum record (kind 19) in a pair's live box; bytes 4 to 11 are used.
/// Older plugins skip kinds they do not know. </summary>
internal static class CumWire
{
    public const byte Kind = 19, Version = 1;

    public const int Bytes = 30;

    /// <summary> A shot heard later than this after it happened is not played, in milliseconds; and a record goes out this long after its last news. </summary>
    public const int Fresh = 3000;

    public static void Write(Span<byte> record, in CumNews news)
    {
        record[..Bytes].Clear();
        record[4] = Kind;
        record[5] = Version;
        record[6] = news.Serial;
        BinaryPrimitives.WriteUInt16LittleEndian(record[7..], (ushort)Math.Clamp(news.MsAgo, 0, ushort.MaxValue));
        record[9] = news.Seed;
        record[10] = (byte)news.What;
        record[11] = news.Cleans;
    }

    /// <summary> The cum record's news; false for any other record, and for one from a later version this one cannot read. </summary>
    public static bool TryRead(ReadOnlySpan<byte> record, out CumNews news)
    {
        news = default;
        if (record.Length < Bytes || BinaryPrimitives.ReadUInt32LittleEndian(record) != 0 || record[4] != Kind || record[5] != Version || record[10] > (byte)CumWhat.ComesSquirting)
            return false;

        news = new CumNews(record[6], BinaryPrimitives.ReadUInt16LittleEndian(record[7..]), record[9], (CumWhat)record[10], record[11]);
        return true;
    }

    /// <summary> The seed of one pulse of a shot or a climax, from the shot's own seed: the same on every screen. </summary>
    public static uint SeedOf(byte seed, int pulse) => seed * 2654435761u + (uint)pulse * 40503u + 1u;

    /// <summary> What a push out of an opening (0 vagina, 1 anus, 2 mouth) is called on the wire. </summary>
    public static CumWhat PushOf(int socket) => socket == 1 ? CumWhat.PushAnus : socket == CumSim.Mouth ? CumWhat.PushMouth : CumWhat.PushVagina;

    /// <summary> The opening a push out on the wire was of; -1 for anything else. </summary>
    public static int SocketOf(CumWhat what) => what switch
    {
        CumWhat.PushVagina => 0,
        CumWhat.PushAnus => 1,
        CumWhat.PushMouth => CumSim.Mouth,
        _ => -1,
    };

    /// <summary> The record to send with a clean. Older plugins cannot read a spit or a squirt, so they would miss the clean too;
    /// either is sent as the climax's seed instead, with the same number. </summary>
    public static CumNews Cleaned(CumNews news, byte climaxSeed)
        => news.What is CumWhat.PushMouth or CumWhat.Squirt or CumWhat.Comes or CumWhat.ComesSquirting ? news with { What = CumWhat.ClimaxSeed, Seed = climaxSeed } : news;

    /// <summary> The number after this one: 1 to 255 and round to 1 again. </summary>
    public static byte Next(byte number) => number >= 255 ? (byte)1 : (byte)(number + 1);
}
