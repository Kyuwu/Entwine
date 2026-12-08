using System;
using System.Numerics;
using System.Security.Cryptography;

namespace Entwine.Pairing;

/// <summary>
/// The P-256 key exchange (the NIST curve, also called secp256r1) in plain C#, for a computer whose system cannot do
/// it: under Wine, which Linux players run the game in, .NET's ECDiffieHellman cannot even make a key. It gives the
/// very bytes Windows gives: the same 91-byte public keys and the same 32-byte shared value, so either side of a pair
/// can use either.
/// </summary>
/// <remarks>
/// BigInteger does not take the same time for every number, so the time a step takes could in theory say something
/// about a key. That is fine for these keys: each is made for one attempt to pair, used for one agreement and then
/// dropped, and nothing outside the computer sees more of it than the finished public key.
/// </remarks>
internal static class P256
{
    // The curve y² = x³ - 3x + B over the numbers modulo P, its starting point G and the order N of G (SEC 2, FIPS 186-4 D.1.2.3).
    private static readonly BigInteger P = Number(Convert.FromHexString("ffffffff00000001000000000000000000000000ffffffffffffffffffffffff"));
    private static readonly BigInteger B = Number(Convert.FromHexString("5ac635d8aa3a93e7b3ebbd55769886bc651d06b0cc53b0f63bce3c3e27d2604b"));
    private static readonly BigInteger N = Number(Convert.FromHexString("ffffffff00000000ffffffffffffffffbce6faada7179e84f3b9cac2fc632551"));
    private static readonly Point G = new(
        Number(Convert.FromHexString("6b17d1f2e12c4247f8bce6e563a440f277037d812deb33a0f4a13945d898c296")),
        Number(Convert.FromHexString("4fe342e2fe1a7f9b8ee7eb4a7c0f9e162bce33576b315ececbb6406837bf51f5")),
        BigInteger.One);

    /// <summary>
    /// What every P-256 public key starts with as .NET writes it (ExportSubjectPublicKeyInfo): "an EC key on the curve
    /// P-256", then 04 for a point given by both its coordinates. X and Y follow, 32 bytes each.
    /// </summary>
    private static readonly byte[] KeyStart = Convert.FromHexString("3059301306072a8648ce3d020106082a8648ce3d030107034200" + "04");

    public const int KeyLength = 91;
    public const int ScalarLength = 32;

    /// <summary> A point in Jacobian coordinates: x = X/Z², y = Y/Z³. Z = 0 is the point at infinity. </summary>
    private readonly record struct Point(BigInteger X, BigInteger Y, BigInteger Z);

    private static readonly Point Infinity = new(BigInteger.One, BigInteger.One, BigInteger.Zero);

    /// <summary> A new private key: 32 bytes, big-endian, a number from 1 to N-1. </summary>
    public static byte[] NewScalar()
    {
        // Drawn again until it lands in range. N is so close to 2^256 that a second draw is needed about once in 2^32.
        var scalar = new byte[ScalarLength];
        while (true)
        {
            RandomNumberGenerator.Fill(scalar);
            var value = Number(scalar);
            if (!value.IsZero && value < N)
                return scalar;
        }
    }

    /// <summary> The public key of a private one, in the 91 bytes Windows writes. </summary>
    public static byte[] PublicKey(ReadOnlySpan<byte> scalar)
    {
        var (x, y) = Affine(Multiply(scalar, G));
        return Encode(x, y);
    }

    /// <summary>
    /// The shared value with the other side's public key: the x of the shared point, 32 bytes big-endian, as
    /// ECDiffieHellman.DeriveRawSecretAgreement gives it. Throws a CryptographicException for a key that is no point
    /// on the curve.
    /// </summary>
    public static byte[] Agree(ReadOnlySpan<byte> scalar, ReadOnlySpan<byte> theirKey)
    {
        var (x, y) = Read(theirKey);
        var shared = Multiply(scalar, new Point(x, y, BigInteger.One));

        // Cannot happen for a point on the curve and a scalar below N, as every point but infinity has order N.
        if (shared.Z.IsZero)
            throw new CryptographicException("The key exchange came to no point.");

        return Bytes(Affine(shared).X);
    }

    /// <summary>
    /// Reads a public key in exactly the form Windows writes, and checks that its point is on the curve (SEC 1 3.2.2,
    /// SP 800-56A 5.6.2.3.4: both coordinates below P, and y² = x³ - 3x + B). This form cannot name the point at
    /// infinity, and the curve has no other small points to fear. Anything else throws a CryptographicException.
    /// </summary>
    public static (BigInteger X, BigInteger Y) Read(ReadOnlySpan<byte> key)
    {
        if (key.Length != KeyLength || !key[..KeyStart.Length].SequenceEqual(KeyStart))
            throw new CryptographicException("This is not a P-256 public key in the form pairing uses.");

        var x = Number(key.Slice(KeyStart.Length, 32));
        var y = Number(key.Slice(KeyStart.Length + 32, 32));
        if (x >= P || y >= P || Mod(y * y) != Mod(x * x * x - 3 * x + B))
            throw new CryptographicException("The point of this key is not on the curve.");

        return (x, y);
    }

    /// <summary> A point as the 91 bytes of a public key. </summary>
    public static byte[] Encode(BigInteger x, BigInteger y)
    {
        var key = new byte[KeyLength];
        KeyStart.CopyTo(key, 0);
        Bytes(x).CopyTo(key, KeyStart.Length);
        Bytes(y).CopyTo(key, KeyStart.Length + 32);
        return key;
    }

    /// <summary>
    /// Checks the arithmetic against the example of RFC 5903 section 8.1: both public keys from their private keys,
    /// and the shared value both ways. Cheap enough to run once before the first key is made.
    /// </summary>
    public static bool SelfCheck()
    {
        try
        {
            var i = Convert.FromHexString("c88f01f510d9ac3f70a292daa2316de544e9aab8afe84049c62a9c57862d1433");
            var r = Convert.FromHexString("c6ef9c5d78ae012a011164acb397ce2088685d8f06bf9be0b283ab46476bee53");
            var gi = Convert.FromHexString("dad0b65394221cf9b051e1feca5787d098dfe637fc90b9ef945d0c3772581180" + "5271a0461cdb8252d61f1c456fa3e59ab1f45b33accf5f58389e0577b8990bb3");
            var gr = Convert.FromHexString("d12dfb5289c8d4f81208b70270398c342296970a0bccb74c736fc7554494bf63" + "56fbf3ca366cc23e8157854c13c58d6aac23f046ada30f8353e74f33039872ab");
            var gir = Convert.FromHexString("d6840f6b42f6edafd13116e0e12565202fef8e9ece7dce03812464d04b9442de");
            var (keyI, keyR) = (PublicKey(i), PublicKey(r));
            return keyI.AsSpan(KeyStart.Length).SequenceEqual(gi) && keyR.AsSpan(KeyStart.Length).SequenceEqual(gr)
                   && Agree(i, keyR).AsSpan().SequenceEqual(gir) && Agree(r, keyI).AsSpan().SequenceEqual(gir);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    // ---- the arithmetic ----

    private static BigInteger Number(ReadOnlySpan<byte> bigEndian) => new(bigEndian, isUnsigned: true, isBigEndian: true);

    /// <summary> A number below P as 32 bytes, big-endian, with zeros in front where it is shorter. </summary>
    private static byte[] Bytes(BigInteger value)
    {
        var bytes = new byte[32];
        var length = value.GetByteCount(isUnsigned: true);
        value.TryWriteBytes(bytes.AsSpan(32 - length), out _, isUnsigned: true, isBigEndian: true);
        return bytes;
    }

    private static BigInteger Mod(BigInteger value)
    {
        var rest = BigInteger.Remainder(value, P);
        return rest.Sign < 0 ? rest + P : rest;
    }

    private static BigInteger ScalarOf(ReadOnlySpan<byte> scalar)
    {
        var value = scalar.Length == ScalarLength ? Number(scalar) : BigInteger.Zero;
        if (value.IsZero || value >= N)
            throw new CryptographicException("This is not a P-256 private key.");
        return value;
    }

    /// <summary>
    /// scalar × point, by the Montgomery ladder: the same 256 steps of one addition and one doubling whatever the
    /// scalar is, with no early end.
    /// </summary>
    private static Point Multiply(ReadOnlySpan<byte> scalar, Point point)
    {
        ScalarOf(scalar);
        var (low, high) = (Infinity, point);
        for (var i = 0; i < 256; i++)
        {
            // Always high - low = point.
            if ((scalar[i >> 3] >> (7 - (i & 7)) & 1) == 0)
                (low, high) = (Double(low), Add(low, high));
            else
                (low, high) = (Add(low, high), Double(high));
        }

        return low;
    }

    /// <summary> 2 × q, for a curve with a = -3 ("dbl-2001-b"). Gives infinity for infinity and for a point with y = 0. </summary>
    private static Point Double(Point q)
    {
        if (q.Z.IsZero || q.Y.IsZero)
            return Infinity;

        var delta = Mod(q.Z * q.Z);
        var gamma = Mod(q.Y * q.Y);
        var beta = Mod(q.X * gamma);
        var alpha = Mod(3 * (q.X - delta) * (q.X + delta));
        var x = Mod(alpha * alpha - 8 * beta);
        var z = Mod((q.Y + q.Z) * (q.Y + q.Z) - gamma - delta);
        var y = Mod(alpha * (4 * beta - x) - 8 * gamma * gamma);
        return new Point(x, y, z);
    }

    /// <summary> a + b ("add-2007-bl"), with the cases the formula does not cover: infinity, the same point, and opposite points. </summary>
    private static Point Add(Point a, Point b)
    {
        if (a.Z.IsZero)
            return b;
        if (b.Z.IsZero)
            return a;

        var z1z1 = Mod(a.Z * a.Z);
        var z2z2 = Mod(b.Z * b.Z);
        var u1 = Mod(a.X * z2z2);
        var u2 = Mod(b.X * z1z1);
        var s1 = Mod(a.Y * b.Z * z2z2);
        var s2 = Mod(b.Y * a.Z * z1z1);
        var h = Mod(u2 - u1);
        var r = Mod(2 * (s2 - s1));
        if (h.IsZero)
            return r.IsZero ? Double(a) : Infinity;

        var i = Mod(4 * h * h);
        var j = Mod(h * i);
        var v = Mod(u1 * i);
        var x = Mod(r * r - j - 2 * v);
        var y = Mod(r * (v - x) - 2 * s1 * j);
        var z = Mod(((a.Z + b.Z) * (a.Z + b.Z) - z1z1 - z2z2) * h);
        return new Point(x, y, z);
    }

    /// <summary> The plain coordinates of a point that is not infinity. 1/Z comes from Fermat: Z^(P-2). </summary>
    private static (BigInteger X, BigInteger Y) Affine(Point q)
    {
        var inverse = BigInteger.ModPow(q.Z, P - 2, P);
        var inverse2 = Mod(inverse * inverse);
        return (Mod(q.X * inverse2), Mod(q.Y * inverse2 * inverse));
    }
}
