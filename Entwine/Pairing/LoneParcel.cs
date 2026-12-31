using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Entwine.Anims;

namespace Entwine.Pairing;

/// <summary> What lies in the boxes for those who only watch: one for one, or one for two. </summary>
internal interface IShownParcel
{
    byte[] Bytes { get; }
    int Boxes { get; }
    uint Mark { get; }
}

/// <summary> An animation for two as one of them gives it to those who watch: their half of the key, and the whole of it locked with both halves. </summary>
internal sealed class CoupleParcel : IShownParcel
{
    /// <summary> The most it takes, in bytes and in boxes: the lock and the half come on top of the animation. </summary>
    public const int MostBytes = PairCrypto.CoupleHalf + PairCrypto.AnimLock + AnimParcel.MostBytes, MostBoxes = AnimParcel.MostBoxes + 1;

    /// <summary> An Entwine from before 1.11.0 reads no more boxes than this. </summary>
    public const int UsualBoxes = AnimParcel.UsualBoxes + 1;

    /// <summary> What is in it, for whoever made it; null on the other side. </summary>
    public AnimParcel? Of { get; private init; }
    public byte[] Bytes { get; private init; } = [];
    public int Boxes => (Bytes.Length + AnimParcel.BoxBytes - 1) / AnimParcel.BoxBytes;
    public uint Mark { get; private init; }

    public static CoupleParcel Make(AnimParcel of, byte[] secret, ushort number, bool here, uint couple)
    {
        var (host, guest) = (PairCrypto.AnimHalf(secret, number, of.Bytes, true), PairCrypto.AnimHalf(secret, number, of.Bytes, false));
        return Read([.. here ? host : guest, .. PairCrypto.SealCouple(host, guest, couple, of.Bytes)], of);
    }

    /// <summary> Any bytes: whether they are something is seen as they are opened. </summary>
    public static CoupleParcel Read(byte[] bytes, AnimParcel? of = null) => new() { Of = of, Bytes = bytes, Mark = AnimParcel.MarkOf(bytes) };

    /// <summary> Opens it with the halves of both; null when they do not go together or the two did not put the very same there: each only says what they themself play, and an <see cref="InvalidDataException"/> when what is in it is no animation. For a worker. </summary>
    public static AnimParcel? Open(CoupleParcel here, CoupleParcel comes, uint couple)
    {
        const int half = PairCrypto.CoupleHalf;
        if (here.Bytes.Length <= half || comes.Bytes.Length <= half)
            return null;
        var (one, two) = (here.Bytes[..half], comes.Bytes[..half]);
        return PairCrypto.TryOpenCouple(one, two, couple, here.Bytes[half..], out var bytes) && PairCrypto.TryOpenCouple(one, two, couple, comes.Bytes[half..], out var same) && bytes.AsSpan().SequenceEqual(same)
            ? AnimParcel.Read(bytes) : null;
    }
}

/// <summary> An animation for one, as the pairs who see it get it: its movement, the way into it and what comes with them, but never its title or mod.
/// Bytes: version, bits (1 for adults), two lengths of two bytes, the movement, the way in, then AnimExtras. Only for the sender's body. </summary>
internal sealed class LoneParcel : IShownParcel
{
    private const byte Version = 1, AdultBit = 1;
    private const int Head = 6;

    /// <summary> It lies in so many boxes at the most: more than one for two, as a dance goes on for the whole song. </summary>
    public const int MostBoxes = 6, MostBytes = MostBoxes * AnimParcel.BoxBytes;

    /// <summary> Which of the addresses a box of this or of a <see cref="CoupleParcel"/> lies at: never one of an <see cref="AnimParcel"/>. </summary>
    public static int Slot(int box) => box < MostBoxes ? AnimParcel.UsualBoxes + box : AnimParcel.MostBoxes + box;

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
