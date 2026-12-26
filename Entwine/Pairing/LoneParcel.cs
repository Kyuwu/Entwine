using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Entwine.Anims;

namespace Entwine.Pairing;

/// <summary>
/// An animation for one, as the pairs who see the user play it get it: the movement, the way into it, and which faces, sounds and effects belong to it (<see cref="AnimExtras"/>). Not its title, nor which
/// mod it is from. It is laid on the body of whoever sent it, and on nobody else.
/// <para> Bytes: 0 version; 1 bits: 1 for adults; two bytes, how many the movement has; two, how many the way in has, 0 for none; the movement; the way in; what comes with them. </para>
/// </summary>
internal sealed class LoneParcel
{
    private const byte Version = 1, AdultBit = 1;
    private const int Head = 6;

    /// <summary> It lies in so many boxes at the most: more than one for two, as a dance goes on for the whole song. </summary>
    public const int MostBoxes = 6, MostBytes = MostBoxes * AnimParcel.BoxBytes;

    /// <summary> The longest there is, in seconds. </summary>
    public const float Longest = BoneMotion.LongestHere;

    /// <summary> The sender says it is for adults. The reader looks for itself as well. </summary>
    public bool Adult { get; private init; }
    public BoneMotion Movement { get; private init; } = null!;
    public BoneMotion? Into { get; private init; }
    public byte[] Bytes { get; private init; } = [];
    public int Boxes => (Bytes.Length + AnimParcel.BoxBytes - 1) / AnimParcel.BoxBytes;
    public uint Mark { get; private init; }

    /// <summary> Packs one; null when it is too long to send. <paramref name="size"/>: how many bytes it takes, also then. </summary>
    public static LoneParcel? Make(bool adult, BoneMotion movement, BoneMotion? into, Func<string, bool> inGame, out int size)
    {
        var (one, two, extras) = (movement.Write(), into?.Write() ?? [], AnimExtras.Write(All(movement, into), inGame));
        size = Head + one.Length + two.Length + extras.Length;
        if (size > MostBytes)
            return null;

        var bytes = new byte[size];
        (bytes[0], bytes[1]) = (Version, adult ? AdultBit : (byte)0);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), (ushort)one.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), (ushort)two.Length);
        one.CopyTo(bytes, Head);
        two.CopyTo(bytes, Head + one.Length);
        extras.CopyTo(bytes, Head + one.Length + two.Length);
        return Read(bytes);
    }

    private static BoneMotion[] All(BoneMotion movement, BoneMotion? into) => into != null ? [movement, into] : [movement];

    /// <summary> Reads one that came from somebody else's computer: an <see cref="InvalidDataException"/> for everything that is none. For a worker. </summary>
    public static LoneParcel Read(byte[] bytes)
    {
        if (bytes.Length is < Head or > MostBytes || bytes[0] != Version)
            throw new InvalidDataException("an animation of another version, or none");

        var (one, two) = (BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(2)), BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(4)));
        if (Head + one + two > bytes.Length)
            throw new InvalidDataException("an animation that is cut off");

        var movement = AnimParcel.Movement(bytes.AsMemory(Head, one), Longest);
        var into = two > 0 ? AnimParcel.WayIn(bytes.AsMemory(Head + one, two)) : null;
        if (into != null && into.Model != movement.Model)
            throw new InvalidDataException("a way in that is of another body");
        AnimExtras.Read(bytes.AsSpan(Head + one + two), All(movement, into));
        return new LoneParcel { Adult = (bytes[1] & AdultBit) != 0, Movement = movement, Into = into, Bytes = bytes, Mark = AnimParcel.MarkOf(bytes) };
    }
}
