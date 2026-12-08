using System;
using System.Security.Cryptography;

namespace Entwine.Pairing;

/// <summary>
/// The one-time key of one attempt to pair: the system's P-256 key where its key exchange works, Entwine's own
/// (<see cref="P256"/>) where it does not, as under Wine. Both give the very same bytes, so the other side cannot tell
/// which it got and needs nothing new.
/// </summary>
internal sealed class PairKey : IDisposable
{
    private readonly ECDiffieHellman? system;
    private readonly byte[]? scalar;

    private PairKey(ECDiffieHellman? system, byte[]? scalar, byte[] publicKey)
    {
        this.system = system;
        this.scalar = scalar;
        PublicKey = publicKey;
    }

    /// <summary> The 91 bytes the other side gets: the key's SubjectPublicKeyInfo, as Windows writes it. </summary>
    public byte[] PublicKey { get; }

    /// <summary> True for Entwine's own key, false for the system's. </summary>
    public bool Own => scalar != null;

    /// <summary> A new key, made by whoever <see cref="SystemCrypto.Keys"/> says, or by Entwine's own when forced. Null when neither works on this computer. </summary>
    public static PairKey? Make(bool forceOwn = false)
    {
        var source = forceOwn ? CryptoSource.Own : SystemCrypto.Keys;
        if (source == CryptoSource.None)
            return null;

        if (source == CryptoSource.System)
        {
            try
            {
                return MakeSystem();
            }
            catch (Exception e) when (e is CryptographicException or PlatformNotSupportedException or NotSupportedException)
            {
                // No promise is out yet, so this attempt can still change to Entwine's own.
                SystemCrypto.KeysFailed(e);
                if (SystemCrypto.Keys != CryptoSource.Own)
                    throw;
            }
        }

        return MakeOwn();
    }

    public static PairKey MakeOwn()
    {
        var scalar = P256.NewScalar();
        return new PairKey(null, scalar, P256.PublicKey(scalar));
    }

    /// <summary> For the checks: makes the system's keys in place of ECDiffieHellman.Create, to play a system whose key exchange fails as Wine's does. </summary>
    internal static Func<ECDiffieHellman>? SystemMaker { get; set; }

    /// <summary> A new P-256 key of the system's. </summary>
    internal static ECDiffieHellman CreateSystem() => SystemMaker?.Invoke() ?? ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);

    public static PairKey MakeSystem()
    {
        var key = CreateSystem();
        try
        {
            return new PairKey(key, null, key.ExportSubjectPublicKeyInfo());
        }
        catch
        {
            key.Dispose();
            throw;
        }
    }

    /// <summary> For the checks: a system key made elsewhere. It is disposed with this. </summary>
    public static PairKey Of(ECDiffieHellman key) => new(key, null, key.ExportSubjectPublicKeyInfo());

    /// <summary> For the checks: Entwine's own key from a private key given as 32 bytes, big-endian. </summary>
    public static PairKey OfScalar(ReadOnlySpan<byte> scalar) => new(null, scalar.ToArray(), P256.PublicKey(scalar));

    /// <summary>
    /// The 32-byte shared value with the other side's public key: the x of the shared point. Throws a
    /// CryptographicException for a key that is not a P-256 point in the form Windows writes.
    /// </summary>
    public byte[] Agree(byte[] theirPublic)
    {
        if (scalar != null)
            return P256.Agree(scalar, theirPublic);

        // Checked here too, so a bad key ends the same way on every computer, whichever arithmetic it meets.
        P256.Read(theirPublic);
        try
        {
            return SystemAgree(system!, theirPublic);
        }
        catch (Exception e) when (e is CryptographicException or PlatformNotSupportedException or NotSupportedException)
        {
            // The key was a good one, so the fault is the system's: the next attempt uses Entwine's own.
            SystemCrypto.KeysFailed(e);
            throw;
        }
    }

    /// <summary> The shared value of a system key with a public key, by the system alone. </summary>
    internal static byte[] SystemAgree(ECDiffieHellman mine, byte[] theirPublic)
    {
        using var other = ECDiffieHellman.Create();
        other.ImportSubjectPublicKeyInfo(theirPublic, out var read);
        if (read != theirPublic.Length)
            throw new CryptographicException("There is more to the other side's key than the key.");

        using var theirKey = other.PublicKey;
        return mine.DeriveRawSecretAgreement(theirKey);
    }

    public void Dispose()
    {
        system?.Dispose();
        if (scalar != null)
            CryptographicOperations.ZeroMemory(scalar);
    }
}
