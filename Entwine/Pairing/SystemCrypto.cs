using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Entwine.Pairing;

/// <summary> Whose arithmetic does a part of pairing: the system's, Entwine's own, or nobody's, when neither works. </summary>
internal enum CryptoSource
{
    System,
    Own,
    None,
}

/// <summary> Whether pairing uses this computer's own key exchange and box lock, or Entwine's (<see cref="P256"/>, <see cref="OwnGcm"/>). </summary>
internal static class SystemCrypto
{
    /// <summary> For the checks: this computer acts as one whose system has neither, as a Linux player's does. </summary>
    public static bool ForceOwn { get; set; }

    private const string KeysName = "P-256 key exchange";
    private const string CipherName = "AES-GCM";

    private static readonly object Gate = new();
    private static CryptoSource? keys;
    private static bool? ownCipher;
    private static bool hashesChecked;

    /// <summary> Who makes the pairing keys. </summary>
    public static CryptoSource Keys
    {
        get
        {
            if (ForceOwn)
                return CryptoSource.Own;

            lock (Gate)
                return keys ??= DecideKeys();
        }
    }

    /// <summary> True when Entwine's own lock is used for the boxes. </summary>
    public static bool OwnCipher
    {
        get
        {
            if (ForceOwn)
                return true;

            lock (Gate)
                return ownCipher ??= DecideCipher();
        }
    }

    /// <summary> For the checks: everything is decided again the next time it is needed, and said again. </summary>
    internal static void Reset()
    {
        lock (Gate)
            (keys, ownCipher, hashesChecked) = (null, null, false);
    }

    /// <summary> The system's key exchange failed in use after all: Entwine's own takes over for the rest of the session. </summary>
    public static void KeysFailed(Exception e)
    {
        lock (Gate)
        {
            if (keys == CryptoSource.System && P256.SelfCheck())
            {
                keys = CryptoSource.Own;
                PairLog.Write($"pairing: this computer's {KeysName} stopped working ({PairLog.Describe(e)}); Entwine's own is used");
            }
        }
    }

    /// <summary> The system's lock failed in use after all: Entwine's own takes over for the rest of the session. </summary>
    public static void CipherFailed(Exception e)
    {
        lock (Gate)
        {
            if (ownCipher == false && OwnGcm.SelfCheck())
            {
                ownCipher = true;
                PairLog.Write($"pairing: this computer's {CipherName} stopped working ({PairLog.Describe(e)}); Entwine's own is used");
            }
        }
    }

    private static CryptoSource DecideKeys()
    {
        CheckHashes();
        var ownWorks = P256.SelfCheck();
        var wine = WineVersion();
        var problem = wine != null ? $"this computer runs {wine}, which has no {KeysName} that .NET can use" : SystemKeysProblem(ownWorks);
        return Choose(KeysName, problem, ownWorks);
    }

    private static bool DecideCipher()
    {
        CheckHashes();
        var ownWorks = OwnGcm.SelfCheck();

        return Choose(CipherName, SystemCipherProblem(ownWorks), ownWorks) == CryptoSource.Own;
    }

    private static CryptoSource Choose(string what, string? problem, bool ownWorks)
    {
        if (problem == null)
        {
            PairLog.Write($"pairing: this computer's {what} works and is used{(ownWorks ? string.Empty : " (Entwine's own failed its check)")}");
            return CryptoSource.System;
        }

        if (ownWorks)
        {
            PairLog.Write($"pairing: {problem}; Entwine's own is used");
            return CryptoSource.Own;
        }

        PairLog.Write($"pairing: {problem}, and Entwine's own failed its check; pairing cannot work on this computer");
        return CryptoSource.None;
    }

    /// <summary> What is wrong with the system's key exchange, or null when nothing is. </summary>
    internal static string? SystemKeysProblem(bool ownWorks)
    {
        try
        {
            using var a = PairKey.CreateSystem();
            using var b = PairKey.CreateSystem();
            var (publicA, publicB) = (a.ExportSubjectPublicKeyInfo(), b.ExportSubjectPublicKeyInfo());
            var shared = PairKey.SystemAgree(a, publicB);
            if (shared.Length != 32 || !shared.AsSpan().SequenceEqual(PairKey.SystemAgree(b, publicA)))
                return $"this computer's {KeysName} gives wrong answers";

            if (ownWorks)
            {
                var own = P256.NewScalar();
                var (x, y) = P256.Read(publicA);
                if (!P256.Encode(x, y).AsSpan().SequenceEqual(publicA)
                    || !P256.Agree(own, publicB).AsSpan().SequenceEqual(PairKey.SystemAgree(b, P256.PublicKey(own))))
                    PairLog.Write($"pairing: Entwine's own {KeysName} does not match this computer's; this computer's is used");
            }

            return null;
        }
        catch (Exception e)
        {
            return $"this computer's {KeysName} does not work ({PairLog.Describe(e)})";
        }
    }

    /// <summary> What is wrong with the system's AES-GCM, or null when nothing is. </summary>
    internal static string? SystemCipherProblem(bool ownWorks)
    {
        try
        {
            foreach (var (key, nonce, plain, associated, cipher, tag) in OwnGcm.Known)
            {
                var (madeCipher, madeTag, opened) = (new byte[plain.Length], new byte[OwnGcm.TagLength], new byte[plain.Length]);
                using var aes = new AesGcm(key, OwnGcm.TagLength);
                aes.Encrypt(nonce, plain, madeCipher, madeTag, associated);
                aes.Decrypt(nonce, cipher, tag, opened, associated);
                if (!madeCipher.AsSpan().SequenceEqual(cipher) || !madeTag.AsSpan().SequenceEqual(tag) || !opened.AsSpan().SequenceEqual(plain))
                    return $"this computer's {CipherName} gives wrong answers";
            }

            if (ownWorks)
            {
                var (key, nonce, plain, associated) = (RandomNumberGenerator.GetBytes(32), RandomNumberGenerator.GetBytes(12), RandomNumberGenerator.GetBytes(100), RandomNumberGenerator.GetBytes(20));
                var (systemCipher, systemTag, ownCipherBytes, ownTag) = (new byte[100], new byte[16], new byte[100], new byte[16]);
                using var aes = new AesGcm(key, OwnGcm.TagLength);
                aes.Encrypt(nonce, plain, systemCipher, systemTag, associated);
                OwnGcm.Encrypt(key, nonce, plain, ownCipherBytes, ownTag, associated);
                if (!systemCipher.AsSpan().SequenceEqual(ownCipherBytes) || !systemTag.AsSpan().SequenceEqual(ownTag))
                    return $"this computer's {CipherName} gives wrong answers";
            }

            return null;
        }
        catch (Exception e)
        {
            return $"this computer's {CipherName} does not work ({PairLog.Describe(e)})";
        }
    }

    /// <summary> Checks the hashes pairing leans on against known answers, once, and says how it went. </summary>
    private static void CheckHashes()
    {
        if (hashesChecked)
            return;

        hashesChecked = true;
        var wrong = new List<string>();
        void Check(string what, Func<bool> right)
        {
            try
            {
                if (!right())
                    wrong.Add($"{what} gives wrong answers");
            }
            catch (Exception e)
            {
                wrong.Add($"{what} does not work ({PairLog.Describe(e)})");
            }
        }

        Check("SHA-256", () => Convert.ToHexStringLower(SHA256.HashData("abc"u8)) == "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");
        Check("HMAC-SHA256", () =>
            Convert.ToHexStringLower(HMACSHA256.HashData(Enumerable(20, 0x0b), "Hi There"u8)) == "b0344c61d8db38535ca8afceaf0bf12b881dc200c9833da726e9376c2e32cff7"
            && Convert.ToHexStringLower(HMACSHA256.HashData("Jefe"u8, "what do ya want for nothing?"u8)) == "5bdcc146bf60754e6a042426089575c75a003f089d2739839dec58b964ec3843");
        Check("HKDF", () =>
        {
            var prk = HKDF.Extract(HashAlgorithmName.SHA256, Enumerable(22, 0x0b), Convert.FromHexString("000102030405060708090a0b0c"));
            var okm = HKDF.Expand(HashAlgorithmName.SHA256, prk, 42, Convert.FromHexString("f0f1f2f3f4f5f6f7f8f9"));
            return Convert.ToHexStringLower(prk) == "077709362c2e32df0ddc3f0dc47bba6390b6c73bb50f9c3122ec844ad7c2b3e5"
                   && Convert.ToHexStringLower(okm) == "3cb25f25faacd57a90434f64d0362f2a2d2d0a90cf1a5a4c5db02d56ecc4c5bf34007208d5b887185865";
        });

        PairLog.Write(wrong.Count == 0
            ? "pairing: this computer's SHA-256, HMAC-SHA256 and HKDF give the right answers"
            : $"pairing: this computer's {string.Join(", ", wrong)}; pairing will not work on it");
    }

    private static byte[] Enumerable(int count, byte value)
    {
        var bytes = new byte[count];
        Array.Fill(bytes, value);
        return bytes;
    }

    /// <summary> "Wine" and its version when the game runs under Wine (Linux, the Steam Deck, a Mac), otherwise null. </summary>
    internal static unsafe string? WineVersion()
    {
        try
        {
            if (!OperatingSystem.IsWindows() || !NativeLibrary.TryLoad("ntdll.dll", out var ntdll))
                return null;

            try
            {
                if (!NativeLibrary.TryGetExport(ntdll, "wine_get_version", out var export))
                    return null;

                var text = ((delegate* unmanaged<IntPtr>)export)();
                var version = text == IntPtr.Zero ? null : Marshal.PtrToStringAnsi(text);
                return string.IsNullOrWhiteSpace(version) ? "Wine" : $"Wine {version}";
            }
            finally
            {
                NativeLibrary.Free(ntdll);
            }
        }
        catch (Exception)
        {
            return null;
        }
    }
}
