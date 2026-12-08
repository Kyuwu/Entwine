using System;
using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Entwine.Pairing;

/// <summary>
/// AES-256-GCM in plain C# (FIPS 197, SP 800-38D), for a computer whose system cannot do it: under Wine 11 and older
/// .NET's AesGcm needs the host's GnuTLS, and without it every box would stay shut. It gives the very bytes AesGcm
/// gives for a 32-byte key, a 12-byte nonce and a 16-byte tag, so a box locked by one opens with the other.
/// </summary>
/// <remarks>
/// Plain and slow (about 50 µs for a live box), and its S-box is a table, so it is not hardened against somebody who
/// measures the processor's caches from the same computer. Whoever can do that can read the game's memory anyway.
/// </remarks>
internal static class OwnGcm
{
    public const int KeyLength = 32;
    public const int NonceLength = 12;
    public const int TagLength = 16;

    private const int Rounds = 14;

    private static readonly byte[] Sbox = MakeSbox();

    /// <summary> Locks <paramref name="plain"/> into <paramref name="cipher"/> (of the same length) and writes the tag. </summary>
    public static void Encrypt(ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> plain, Span<byte> cipher, Span<byte> tag, ReadOnlySpan<byte> associated)
    {
        CheckSizes(key, nonce, plain.Length, cipher.Length, tag.Length);
        var roundKeys = Expand(key);
        Counter(roundKeys, nonce, plain, cipher);
        Tag(roundKeys, nonce, associated, cipher, tag);
    }

    /// <summary> Opens a box. False, with <paramref name="plain"/> cleared, when the tag does not fit: the wrong key, or something changed on the way. </summary>
    public static bool Decrypt(ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> cipher, ReadOnlySpan<byte> tag, Span<byte> plain, ReadOnlySpan<byte> associated)
    {
        CheckSizes(key, nonce, plain.Length, cipher.Length, tag.Length);
        var roundKeys = Expand(key);
        Span<byte> expected = stackalloc byte[TagLength];
        Tag(roundKeys, nonce, associated, cipher, expected);
        if (!CryptographicOperations.FixedTimeEquals(expected, tag))
        {
            plain.Clear();
            return false;
        }

        Counter(roundKeys, nonce, cipher, plain);
        return true;
    }

    /// <summary>
    /// Checks the arithmetic against known answers: FIPS 197 C.3 for the block cipher, and test cases 14 and 16 of
    /// the GCM specification for the whole.
    /// </summary>
    public static bool SelfCheck()
    {
        var block = new byte[16];
        EncryptBlock(Expand(Convert.FromHexString("000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f")), Convert.FromHexString("00112233445566778899aabbccddeeff"), block);
        if (!block.AsSpan().SequenceEqual(Convert.FromHexString("8ea2b7ca516745bfeafc49904b496089")))
            return false;

        foreach (var (key, nonce, plain, associated, cipher, tag) in Known)
        {
            var (madeCipher, madeTag, opened) = (new byte[plain.Length], new byte[TagLength], new byte[plain.Length]);
            Encrypt(key, nonce, plain, madeCipher, madeTag, associated);
            if (!madeCipher.AsSpan().SequenceEqual(cipher) || !madeTag.AsSpan().SequenceEqual(tag) || !Decrypt(key, nonce, cipher, tag, opened, associated)
                || !opened.AsSpan().SequenceEqual(plain))
                return false;

            madeTag[0] ^= 1;
            if (Decrypt(key, nonce, cipher, madeTag, opened, associated))
                return false;
        }

        return true;
    }

    /// <summary> Known answers for AES-256-GCM (key, nonce, plain, associated data, cipher, tag), from the GCM specification. </summary>
    internal static readonly (byte[] Key, byte[] Nonce, byte[] Plain, byte[] Associated, byte[] Cipher, byte[] Tag)[] Known =
    [
        // Test case 14: all zeros.
        (new byte[32], new byte[12], new byte[16], [], Convert.FromHexString("cea7403d4d606b6e074ec5d3baf39d18"), Convert.FromHexString("d0d1c8a799996bf0265b98b5d48ab919")),

        // Test case 16: a part block at the end, and associated data.
        (Convert.FromHexString("feffe9928665731c6d6a8f9467308308feffe9928665731c6d6a8f9467308308"),
            Convert.FromHexString("cafebabefacedbaddecaf888"),
            Convert.FromHexString("d9313225f88406e5a55909c5aff5269a86a7a9531534f7da2e4c303d8a318a721c3c0c95956809532fcf0e2449a6b525b16aedf5aa0de657ba637b39"),
            Convert.FromHexString("feedfacedeadbeeffeedfacedeadbeefabaddad2"),
            Convert.FromHexString("522dc1f099567d07f47f37a32a84427d643a8cdcbfe5c0c97598a2bd2555d1aa8cb08e48590dbb3da7b08b1056828838c5f61e6393ba7a0abcc9f662"),
            Convert.FromHexString("76fc6ece0f4e1768cddf8853bb2d551b")),
    ];

    private static void CheckSizes(ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, int plain, int cipher, int tag)
    {
        if (key.Length != KeyLength || nonce.Length != NonceLength || tag != TagLength || plain != cipher)
            throw new ArgumentException("AES-256-GCM here takes a 32-byte key, a 12-byte nonce, a 16-byte tag, and as much cipher as plain.");
    }

    // ---- GCM ----

    /// <summary> The counter blocks start at the nonce followed by the number 2 (1 is kept for the tag), and count up in their last four bytes. </summary>
    private static void Counter(byte[] roundKeys, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> input, Span<byte> output)
    {
        Span<byte> counter = stackalloc byte[16];
        Span<byte> stream = stackalloc byte[16];
        nonce.CopyTo(counter);
        var count = 2u;
        for (var at = 0; at < input.Length; at += 16)
        {
            BinaryPrimitives.WriteUInt32BigEndian(counter[12..], count++);
            EncryptBlock(roundKeys, counter, stream);
            var length = Math.Min(16, input.Length - at);
            for (var i = 0; i < length; i++)
                output[at + i] = (byte)(input[at + i] ^ stream[i]);
        }
    }

    /// <summary> The tag: GHASH of the associated data, the cipher and both their lengths in bits, locked with the counter block 1. </summary>
    private static void Tag(byte[] roundKeys, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> associated, ReadOnlySpan<byte> cipher, Span<byte> tag)
    {
        Span<byte> block = stackalloc byte[16];
        EncryptBlock(roundKeys, block, block);
        var (hHigh, hLow) = (BinaryPrimitives.ReadUInt64BigEndian(block), BinaryPrimitives.ReadUInt64BigEndian(block[8..]));

        ulong high = 0, low = 0;
        Absorb(associated, hHigh, hLow, ref high, ref low);
        Absorb(cipher, hHigh, hLow, ref high, ref low);
        high ^= (ulong)associated.Length * 8;
        low ^= (ulong)cipher.Length * 8;
        (high, low) = Times(high, low, hHigh, hLow);

        nonce.CopyTo(block);
        BinaryPrimitives.WriteUInt32BigEndian(block[12..], 1);
        EncryptBlock(roundKeys, block, block);
        BinaryPrimitives.WriteUInt64BigEndian(tag, high ^ BinaryPrimitives.ReadUInt64BigEndian(block));
        BinaryPrimitives.WriteUInt64BigEndian(tag[8..], low ^ BinaryPrimitives.ReadUInt64BigEndian(block[8..]));
    }

    /// <summary> Adds data to the running GHASH, 16 bytes at a time, the last block filled up with zeros. </summary>
    private static void Absorb(ReadOnlySpan<byte> data, ulong hHigh, ulong hLow, ref ulong high, ref ulong low)
    {
        Span<byte> block = stackalloc byte[16];
        for (var at = 0; at < data.Length; at += 16)
        {
            block.Clear();
            data.Slice(at, Math.Min(16, data.Length - at)).CopyTo(block);
            high ^= BinaryPrimitives.ReadUInt64BigEndian(block);
            low ^= BinaryPrimitives.ReadUInt64BigEndian(block[8..]);
            (high, low) = Times(high, low, hHigh, hLow);
        }
    }

    /// <summary>
    /// x × h in GCM's field of 2^128 elements, bit by bit (SP 800-38D algorithm 1), with masks instead of branches.
    /// GCM counts the bits from the left, so the reduction 0xE1 comes in at the top.
    /// </summary>
    private static (ulong High, ulong Low) Times(ulong xHigh, ulong xLow, ulong hHigh, ulong hLow)
    {
        ulong zHigh = 0, zLow = 0, vHigh = hHigh, vLow = hLow;
        for (var i = 0; i < 128; i++)
        {
            var bit = i < 64 ? (xHigh >> (63 - i)) & 1 : (xLow >> (127 - i)) & 1;
            var take = 0 - bit;
            zHigh ^= vHigh & take;
            zLow ^= vLow & take;

            var carry = 0 - (vLow & 1);
            vLow = (vLow >> 1) | (vHigh << 63);
            vHigh = (vHigh >> 1) ^ (0xE100000000000000UL & carry);
        }

        return (zHigh, zLow);
    }

    // ---- AES-256 ----

    /// <summary> The S-box, worked out instead of written down: the inverse in GF(2^8), then the affine step (FIPS 197 5.1.1). </summary>
    private static byte[] MakeSbox()
    {
        var box = new byte[256];
        byte p = 1, q = 1;
        do
        {
            // p runs through every non-zero byte as a power of 3, q through their inverses.
            p = (byte)(p ^ (p << 1) ^ ((p & 0x80) != 0 ? 0x1B : 0));
            q ^= (byte)(q << 1);
            q ^= (byte)(q << 2);
            q ^= (byte)(q << 4);
            if ((q & 0x80) != 0)
                q ^= 0x09;

            box[p] = (byte)(q ^ Rotate(q, 1) ^ Rotate(q, 2) ^ Rotate(q, 3) ^ Rotate(q, 4) ^ 0x63);
        }
        while (p != 1);

        box[0] = 0x63;
        return box;
    }

    private static byte Rotate(byte value, int by) => (byte)((value << by) | (value >> (8 - by)));

    /// <summary> The 15 round keys of AES-256, 240 bytes (FIPS 197 5.2). </summary>
    private static byte[] Expand(ReadOnlySpan<byte> key)
    {
        var words = new byte[16 * (Rounds + 1)];
        key.CopyTo(words);
        byte rcon = 1;
        Span<byte> t = stackalloc byte[4];
        for (var i = 8; i < 4 * (Rounds + 1); i++)
        {
            words.AsSpan(4 * (i - 1), 4).CopyTo(t);
            if (i % 8 == 0)
            {
                (t[0], t[1], t[2], t[3]) = ((byte)(Sbox[t[1]] ^ rcon), Sbox[t[2]], Sbox[t[3]], Sbox[t[0]]);
                rcon = Twice(rcon);
            }
            else if (i % 8 == 4)
            {
                (t[0], t[1], t[2], t[3]) = (Sbox[t[0]], Sbox[t[1]], Sbox[t[2]], Sbox[t[3]]);
            }

            for (var k = 0; k < 4; k++)
                words[4 * i + k] = (byte)(words[4 * (i - 8) + k] ^ t[k]);
        }

        return words;
    }

    private static byte Twice(byte value) => (byte)((value << 1) ^ ((value >> 7) * 0x1B));

    /// <summary> One block through AES-256 (FIPS 197 5.1). The state is the 16 bytes column by column. Input and output may be the same. </summary>
    private static void EncryptBlock(byte[] roundKeys, ReadOnlySpan<byte> input, Span<byte> output)
    {
        Span<byte> s = stackalloc byte[16];
        Span<byte> shifted = stackalloc byte[16];
        for (var i = 0; i < 16; i++)
            s[i] = (byte)(input[i] ^ roundKeys[i]);

        for (var round = 1; round <= Rounds; round++)
        {
            // SubBytes and ShiftRows together: row r moves r columns to the left.
            for (var c = 0; c < 4; c++)
            {
                for (var r = 0; r < 4; r++)
                    shifted[4 * c + r] = Sbox[s[4 * ((c + r) & 3) + r]];
            }

            // MixColumns, in every round but the last.
            for (var c = 0; c < 4; c++)
            {
                var (a0, a1, a2, a3) = (shifted[4 * c], shifted[4 * c + 1], shifted[4 * c + 2], shifted[4 * c + 3]);
                if (round < Rounds)
                {
                    var all = (byte)(a0 ^ a1 ^ a2 ^ a3);
                    s[4 * c] = (byte)(a0 ^ all ^ Twice((byte)(a0 ^ a1)));
                    s[4 * c + 1] = (byte)(a1 ^ all ^ Twice((byte)(a1 ^ a2)));
                    s[4 * c + 2] = (byte)(a2 ^ all ^ Twice((byte)(a2 ^ a3)));
                    s[4 * c + 3] = (byte)(a3 ^ all ^ Twice((byte)(a3 ^ a0)));
                }
                else
                {
                    (s[4 * c], s[4 * c + 1], s[4 * c + 2], s[4 * c + 3]) = (a0, a1, a2, a3);
                }
            }

            for (var i = 0; i < 16; i++)
                s[i] ^= roundKeys[16 * round + i];
        }

        s.CopyTo(output);
    }
}
