using System;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Entwine.Anims;
using Entwine.Deform;

namespace Entwine.Pairing;

/// <summary>
/// An animation for two as a pair gets it: its title, the two movements, and what it takes to lay them out. Not which mod it is from, who made it or where it lies.
/// Whoever sends one plays what comes out of its bytes too (<see cref="Make"/> reads them back), so both screens have the very same movements.
/// <para> Bytes: 0 version; 1 bits: 1 for adults, 2 the asker plays the second, 4 the second one gives, 8 no name says who gives; 2 which opening it is made for; 3 and 4 how far apart the two stand opposite each other, in
/// millimetres, 0 for on one spot; 5 how many bytes the title has; the title; two bytes, how many the first movement has, and two for the second; the first movement; the second; then the same of the two
/// ways in, with 0 for one that has none; and what comes with all of these (<see cref="AnimExtras"/>), or nothing. </para>
/// </summary>
internal sealed class AnimParcel
{
    private const byte Version = 2;
    private const byte AdultBit = 1, AskerSecondBit = 2, SecondGivesBit = 4, UnsaidBit = 8;
    private const int Head = 6;

    /// <summary> It lies in so many boxes at the most, each with this much room behind the lock (PairCrypto: a version, 12 bytes of nonce and 16 of tag, in 4096). </summary>
    public const int MostBoxes = 3, BoxBytes = LookBox.MostBytes - 29, MostBytes = MostBoxes * BoxBytes;

    /// <summary> Letters of a title, and the furthest two stand apart, in metres. </summary>
    public const int MostTitle = 60;
    private const float MostApart = 5f;

    /// <summary> And the furthest a movement may shift the hips from their rest, and any other bone, in metres: in the mods it is 3.5 and 0.9 at the most. Who says yes to a pair is not thrown across the room. </summary>
    public const float MostHips = 6f, MostOther = 2f;

    /// <summary> The openings one can be made for, by their number in the bytes: only added to at the end. </summary>
    private static readonly string[] Openings = [string.Empty, PartTemplates.Vagina, PartTemplates.Anus, PartTemplates.Mouth];

    public string Title { get; private init; } = string.Empty;

    /// <summary> The sender says it is for adults. The reader looks for itself as well. </summary>
    public bool Adult { get; private init; }

    /// <summary> The ready-made opening it is made for, empty for none; and whether the first of the two is the one who gives. </summary>
    public string Opening { get; private init; } = string.Empty;
    public bool FirstGives { get; private init; } = true;

    /// <summary> One for adults of which no name says who gives. Then the colours are of the two and stay with them when the parts are swapped, as for whoever chose it. An Entwine from before never says so. </summary>
    public bool Unsaid { get; private init; }

    /// <summary> How far in front of each other the two stand when it is made for spots of their own (<see cref="PairView.Opposite"/>); null for on one spot. </summary>
    public float? Opposite { get; private init; }

    /// <summary> Which of the two movements whoever asks begins with, 0 or 1. </summary>
    public int AskerPlays { get; private init; }

    public BoneMotion First { get; private init; } = null!;
    public BoneMotion Second { get; private init; } = null!;

    /// <summary> The way into each of the two movements, played once before it goes round; null for none. </summary>
    public BoneMotion? IntoFirst { get; private init; }
    public BoneMotion? IntoSecond { get; private init; }

    /// <summary> A way in lasts this long at the most, in seconds; and how long the longer of these two does, 0 without any. The movements begin so long after the ways in on both screens. </summary>
    public const float LongestLead = 15f;
    public float LeadSeconds => MathF.Max(IntoFirst?.Duration ?? 0f, IntoSecond?.Duration ?? 0f);

    /// <summary> The ways in as if they were the movements, for looking at what they show; null without any. </summary>
    public AnimParcel? Leading => IntoFirst == null && IntoSecond == null ? null
        : new AnimParcel { Title = Title, Adult = Adult, Opening = Opening, FirstGives = FirstGives, Unsaid = Unsaid, Opposite = Opposite, AskerPlays = AskerPlays, First = IntoFirst ?? First, Second = IntoSecond ?? Second };

    public byte[] Bytes { get; private init; } = [];

    /// <summary> How many boxes it fills. </summary>
    public int Boxes => (Bytes.Length + BoxBytes - 1) / BoxBytes;

    /// <summary> Says which one it is, so that the record in the live box can tell what has to lie in the others. </summary>
    public uint Mark { get; private init; }

    /// <summary> Packs one; null when it is too long to send. </summary>
    public static AnimParcel? Make(string title, bool adult, string opening, bool firstGives, float? opposite, int askerPlays, BoneMotion first, BoneMotion second)
        => Make(title, adult, opening, firstGives, opposite, askerPlays, first, second, out _);

    /// <param name="size"> How many bytes it takes, also when that is too many. </param>
    public static AnimParcel? Make(string title, bool adult, string opening, bool firstGives, float? opposite, int askerPlays, BoneMotion first, BoneMotion second, out int size, bool unsaid = false,
        BoneMotion? intoFirst = null, BoneMotion? intoSecond = null, Func<string, bool>? inGame = null)
    {
        var (said, one, two) = (Encoding.UTF8.GetBytes(Clean(title)), first.Write(), second.Write());
        var (three, four) = (intoFirst?.Write() ?? [], intoSecond?.Write() ?? []);
        var extras = inGame != null ? AnimExtras.Write(All(first, second, intoFirst, intoSecond), inGame) : [];
        size = Head + said.Length + 8 + one.Length + two.Length + three.Length + four.Length + extras.Length;
        if (size > MostBytes)
            return null;

        var bytes = new byte[size];

        bytes[0] = Version;
        bytes[1] = (byte)((adult ? AdultBit : 0) | (askerPlays == 1 ? AskerSecondBit : 0) | (firstGives ? 0 : SecondGivesBit) | (unsaid ? UnsaidBit : 0));
        bytes[2] = (byte)Math.Max(Array.IndexOf(Openings, opening), 0);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(3), (ushort)Math.Clamp(MathF.Round((opposite ?? 0f) * 1000f), 0f, MostApart * 1000f));
        bytes[5] = (byte)said.Length;
        said.CopyTo(bytes, Head);
        var at = Head + said.Length;
        foreach (var (a, b) in new[] { (one, two), (three, four) })
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(at), (ushort)a.Length);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(at + 2), (ushort)b.Length);
            a.CopyTo(bytes, at + 4);
            b.CopyTo(bytes, at + 4 + a.Length);
            at += 4 + a.Length + b.Length;
        }

        extras.CopyTo(bytes, at);
        return Read(bytes);
    }

    private static BoneMotion[] All(BoneMotion first, BoneMotion second, BoneMotion? intoFirst, BoneMotion? intoSecond) => [.. new[] { first, second, intoFirst, intoSecond }.OfType<BoneMotion>()];

    /// <summary> Reads one that came from somebody else's computer: an <see cref="InvalidDataException"/> for everything that is none. Reads whole movements, so it is for a worker. </summary>
    public static AnimParcel Read(byte[] bytes)
    {
        if (bytes.Length is < Head + 2 or > MostBytes || bytes[0] != Version)
            throw new InvalidDataException("an animation of another version, or none");

        var apart = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(3)) / 1000f;
        var at = Head + bytes[5];
        if (bytes[2] >= Openings.Length || apart > MostApart)
            throw new InvalidDataException("an animation with a number in it that none has");

        var (first, second) = Two(out _, out _);
        var (intoFirst, intoSecond) = Two(out var one, out var two);
        var (into, intoOther) = (one > 0 ? WayIn(intoFirst) : null, two > 0 ? WayIn(intoSecond) : null);
        var (movement, other) = (Movement(first), Movement(second));
        if (into != null && into.Model != movement.Model || intoOther != null && intoOther.Model != other.Model)
            throw new InvalidDataException("a way in that is of another body");
        if (at < bytes.Length)
            AnimExtras.Read(bytes.AsSpan(at), All(movement, other, into, intoOther));

        return new AnimParcel
        {
            Title = Clean(Encoding.UTF8.GetString(bytes, Head, bytes[5])), Adult = (bytes[1] & AdultBit) != 0, Opening = Openings[bytes[2]], FirstGives = (bytes[1] & SecondGivesBit) == 0, Unsaid = (bytes[1] & UnsaidBit) != 0,
            Opposite = apart > 0f ? apart : null, AskerPlays = (bytes[1] & AskerSecondBit) != 0 ? 1 : 0,
            First = movement, Second = other, IntoFirst = into, IntoSecond = intoOther,
            Bytes = bytes, Mark = MarkOf(bytes),
        };

        // Two lengths, and what is so long.
        (Memory<byte> A, Memory<byte> B) Two(out int a, out int b)
        {
            if (at + 4 > bytes.Length)
                throw new InvalidDataException("an animation that is cut off");
            (a, b) = (BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(at)), BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(at + 2)));
            if (at + 4 + a + b > bytes.Length)
                throw new InvalidDataException("an animation that is cut off");
            var both = (bytes.AsMemory(at + 4, a), bytes.AsMemory(at + 4 + a, b));
            at += 4 + a + b;
            return both;
        }
    }

    /// <summary> The <see cref="Mark"/> of some bytes, before anybody tries to read them. </summary>
    public static uint MarkOf(ReadOnlySpan<byte> bytes) => BinaryPrimitives.ReadUInt32LittleEndian(SHA256.HashData(bytes));

    internal static BoneMotion WayIn(Memory<byte> bytes)
    {
        var motion = Movement(bytes);
        return motion.Duration is >= 0.1f and <= LongestLead ? motion : throw new InvalidDataException("a way in that takes too long");
    }

    internal static BoneMotion Movement(Memory<byte> bytes, float longest = BoneMotion.LongestSeconds)
    {
        var motion = BoneMotion.Read(bytes.Span, longest);
        if (motion.Count == 0 || motion.Height is < 0.2f or > 3f || Bodies.Bit(motion.Model) == 0 || Bodies.TakesNoPart(motion.Model))
            throw new InvalidDataException("a movement of a body that has no part in this");
        if (motion.Shifts() is not { Hips: <= MostHips, Other: <= MostOther })
            throw new InvalidDataException("a movement that goes too far");
        return motion;
    }

    /// <summary> A title as it may be shown: letters somebody can read, in one line and not too many. What would turn the line round, or is a sign of the game's own, is left out. </summary>
    internal static string Clean(string title)
    {
        var (kept, count) = (new StringBuilder(), 0);
        foreach (var rune in title.EnumerateRunes())
        {
            var kind = Rune.GetUnicodeCategory(rune);
            var space = Rune.IsWhiteSpace(rune);
            if (!space && kind is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.Surrogate or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned || rune == Rune.ReplacementChar)
                continue;
            if (space && (kept.Length == 0 || kept[^1] == ' '))
                continue;
            if (count++ == MostTitle)
                break;
            kept.Append(space ? " " : rune.ToString());
        }

        return kept.ToString().Trim() is { Length: > 0 } clean ? clean : "an animation";
    }
}
