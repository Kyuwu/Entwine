using System;
using System.Buffers.Binary;
using System.Numerics;

namespace Entwine.Pairing;

/// <summary> A hand or foot on a thing as pairs are told of it: which limb (value 1 right, value 2 foot), the number of its placing, and where, in the
/// body's own terms from where its root stands now, in metres: the point, the way the thing faces and the way along. Never a place in the world or a zone. </summary>
internal readonly record struct ThingSaid(byte Limb, uint Serial, Vector3 Point, Vector3 Normal, Vector3 Along)
{
    public bool Right => (Limb & ThingWire.RightBit) != 0;
    public bool Foot => (Limb & ThingWire.FootBit) != 0;
}

/// <summary> A pair's hand or foot on a thing, as it came in. </summary>
internal readonly record struct ThingIn(string From, ThingSaid Said);

/// <summary> Reads and writes the record of a limb kept on a thing (kind 20) in a pair's live box. Bytes 0 to 3 and 23 to 29 stay 0, so plugins
/// from before skip it and never take it for a pet. </summary>
internal static class ThingWire
{
    /// <summary> The record's kind and version; a later version is not read. </summary>
    public const byte Kind = 20, Version = 1;

    /// <summary> Which limb, in byte 6. </summary>
    public const byte RightBit = 1, FootBit = 2;

    public const int Bytes = 30;

    /// <summary> Millimetres on the wire; a place further than this from its body's root is not believed, in metres: Line up draws a body up to 6 m off. </summary>
    private const float PerMetre = 1000f;
    public const float FarMost = 8f;

    /// <summary> How far a place moves, in metres, or turns (a cosine, about 2 degrees) before pairs are told again. </summary>
    private const float MoveLeast = 0.003f, TurnLeast = 0.9994f;

    public static byte LimbOf(bool right, bool foot) => (byte)((right ? RightBit : 0) | (foot ? FootBit : 0));

    /// <summary> True for a place a limb could have: every number a number, within reach of its body, facing some way. </summary>
    public static bool Fits(in ThingSaid thing)
        => Finite(thing.Point) && Finite(thing.Normal) && Finite(thing.Along) && thing.Point.Length() <= FarMost && thing.Normal.LengthSquared() > 0.25f;

    /// <summary> True when a place moved or turned enough since it was last told for pairs to be told again; a way along that comes or goes counts. </summary>
    public static bool Moved(in ThingSaid was, in ThingSaid now)
    {
        if (Vector3.Distance(was.Point, now.Point) >= MoveLeast || Vector3.Dot(was.Normal, now.Normal) < TurnLeast)
            return true;

        var (before, after) = (was.Along != Vector3.Zero, now.Along != Vector3.Zero);
        return before != after || (before && Vector3.Dot(was.Along, now.Along) < TurnLeast);
    }

    public static void Write(Span<byte> record, in ThingSaid thing)
    {
        record[..Bytes].Clear();
        record[4] = Kind;
        record[5] = Version;
        record[6] = (byte)(thing.Limb & (RightBit | FootBit));
        BinaryPrimitives.WriteUInt32LittleEndian(record[7..], Math.Max(thing.Serial, 1u));
        BinaryPrimitives.WriteInt16LittleEndian(record[11..], Short(thing.Point.X));
        BinaryPrimitives.WriteInt16LittleEndian(record[13..], Short(thing.Point.Y));
        BinaryPrimitives.WriteInt16LittleEndian(record[15..], Short(thing.Point.Z));
        WriteWay(record[17..], thing.Normal);
        WriteWay(record[20..], thing.Along);
    }

    /// <summary> The limb on a thing in a record; false for any other record, one from a later version, and one no limb could have. </summary>
    public static bool TryRead(ReadOnlySpan<byte> record, out ThingSaid thing)
    {
        thing = default;
        if (record.Length < Bytes || BinaryPrimitives.ReadUInt32LittleEndian(record) != 0 || record[4] != Kind || record[5] != Version)
            return false;

        var serial = BinaryPrimitives.ReadUInt32LittleEndian(record[7..]);
        var point = new Vector3(BinaryPrimitives.ReadInt16LittleEndian(record[11..]), BinaryPrimitives.ReadInt16LittleEndian(record[13..]), BinaryPrimitives.ReadInt16LittleEndian(record[15..])) / PerMetre;
        var normal = ReadWay(record[17..]);
        if (serial == 0 || point.Length() > FarMost || normal.LengthSquared() < 0.25f)
            return false;

        // The way along as it lies in the surface; one that says too little is none, and the limb finds its own.
        normal = Vector3.Normalize(normal);
        var along = ReadWay(record[20..]);
        along -= normal * Vector3.Dot(along, normal);
        along = along.LengthSquared() > 0.04f ? Vector3.Normalize(along) : Vector3.Zero;
        thing = new ThingSaid((byte)(record[6] & (RightBit | FootBit)), serial, point, normal, along);
        return true;
    }

    private static void WriteWay(Span<byte> at, Vector3 way)
    {
        var unit = Finite(way) && way.LengthSquared() > 1e-8f ? Vector3.Normalize(way) : Vector3.Zero;
        (at[0], at[1], at[2]) = (Signed(unit.X), Signed(unit.Y), Signed(unit.Z));
    }

    private static Vector3 ReadWay(ReadOnlySpan<byte> at) => new Vector3((sbyte)at[0], (sbyte)at[1], (sbyte)at[2]) / 127f;

    private static byte Signed(float value) => (byte)(sbyte)Math.Clamp((int)MathF.Round(value * 127f), -127, 127);

    private static short Short(float value)
        => float.IsFinite(value) ? (short)Math.Clamp((int)MathF.Round(value * PerMetre), short.MinValue, short.MaxValue) : (short)0;

    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}

/// <summary> A pair's hand or foot on a thing as this screen shows it: whose character, which placing of theirs, and the engine's serial for it,
/// with when a let-go one is asked again. Where it goes is the engine's to put and ease (see LinkEngine.ToldPlace). </summary>
internal sealed class ThingFollow
{
    /// <summary> How long after the engine let go of one (not drawn, an emote) it is asked again with a new serial, in milliseconds. </summary>
    public const long RetryEvery = 1000;

    public readonly byte Limb;
    public readonly uint Heard;
    public readonly int ActorIndex;
    public readonly ulong ActorId;
    public int Serial;
    public long RetryAt;

    public ThingFollow(in ThingSaid said, int serial, int actorIndex, ulong actorId)
        => (Limb, Heard, Serial, ActorIndex, ActorId) = (said.Limb, said.Serial, serial, actorIndex, actorId);

    public bool Right => (Limb & ThingWire.RightBit) != 0;
    public bool Foot => (Limb & ThingWire.FootBit) != 0;
}
