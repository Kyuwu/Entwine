using System;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using Entwine.Deform;

namespace Entwine.Pairing;

/// <summary> Where two characters meet on the mailbox while they pair: a box each for a promise, and a box each for a key. </summary>
internal readonly record struct MeetAddresses(string PromiseMine, string PromiseTheirs, string KeyMine, string KeyTheirs);

/// <summary> What a setup box holds once it is opened. </summary>
/// <param name="Knows"> What the writer's Entwine knows: in a setup box only, and nothing from one before 1.9. </param>
/// <param name="Grown"> The writer has adult content on with everyone: in the setup box of a light pair only. </param>
internal readonly record struct BoxContent(long Time, string From, string Setup, bool Knock = false, ToolsWire.Knows Knows = ToolsWire.Knows.None, bool Grown = false);

/// <summary> The arithmetic behind pairing. </summary>
internal static class PairCrypto
{
    public const int PublicKeyLength = 91;
    public const int NonceLength = 16;
    public const int PromiseLength = 32;
    public const int SecretLength = 32;

    private const byte BoxVersion = 1;
    private const int GcmNonce = 12;
    private const int GcmTag = 16;

    private const int PointLength = 64;

    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    /// <summary> How a character is named in all of this: its name and the number of its home world. </summary>
    public static string Identity(string name, uint world) => $"{name}@{world}";

    /// <summary> A mailbox address: the first half of a hash, as 32 hex digits. </summary>
    public static string Address(ReadOnlySpan<byte> hash) => Convert.ToHexStringLower(hash[..16]);

    private static byte[] Join(params byte[][] parts)
    {
        var length = 0;
        foreach (var part in parts)
            length += part.Length + 4;

        var joined = new byte[length];
        var at = 0;
        foreach (var part in parts)
        {
            BinaryPrimitives.WriteInt32LittleEndian(joined.AsSpan(at), part.Length);
            at += 4;
            part.CopyTo(joined, at);
            at += part.Length;
        }

        return joined;
    }

    public static MeetAddresses Meet(string mine, string theirs)
    {
        var (place, a, b) = Place(mine, theirs);
        return new MeetAddresses(PlaceBox(place, $"promise/{a}"), PlaceBox(place, $"promise/{b}"), PlaceBox(place, $"key/{a}"), PlaceBox(place, $"key/{b}"));
    }

    /// <summary> Where each side of two characters says it would like to be auto-paired with the other. </summary>
    public static (string Mine, string Theirs) AutoMark(string mine, string theirs)
    {
        var (place, a, b) = Place(mine, theirs);
        return (PlaceBox(place, $"auto/{a}"), PlaceBox(place, $"auto/{b}"));
    }

    /// <summary> The meeting place of two characters, and which of the two this side is there. </summary>
    private static (byte[] Place, string Mine, string Theirs) Place(string mine, string theirs)
    {
        var first = string.CompareOrdinal(mine, theirs) < 0;
        var lo = first ? mine : theirs;
        var hi = first ? theirs : mine;
        var place = SHA256.HashData(Join(Utf8("entwine/meet/v1"), Utf8(lo), Utf8(hi)));
        return (place, first ? "first" : "second", first ? "second" : "first");
    }

    private static string PlaceBox(byte[] place, string what) => Address(SHA256.HashData(Join(place, Utf8(what))));

    /// <summary> Where a character that lets nearby Entwine users find it leaves its mark: a hash of its name and home world. </summary>
    public static string Here(string identity)
        => Address(SHA256.HashData(Join(Utf8("entwine/here/v1"), Utf8(identity))));

    /// <summary> Where a character that pairs with everyone leaves its mark, with a key in it: a hash of its name and home world. </summary>
    public static string Open(string identity)
        => Address(SHA256.HashData(Join(Utf8("entwine/open/v1"), Utf8(identity))));

    /// <summary> The secret of two who pair with everyone, out of the keys in their two marks and the numbers the game knows the two by: the same on both sides. Who is behind a mark it cannot tell.
    /// But the numbers are there only for who is, or was, in the same place: a mark left from afar under somebody's name comes to no secret its writer knows, so it does not tell them beside whom one stands. </summary>
    public static byte[] OpenSecret(PairKey mine, byte[] theirPublic, string myIdentity, string theirIdentity, ulong myId, ulong theirId)
    {
        var shared = mine.Agree(theirPublic);
        var first = string.CompareOrdinal(myIdentity, theirIdentity) < 0;
        var said = first
            ? Join(Utf8(myIdentity), Utf8(theirIdentity), mine.PublicKey, theirPublic, Number(myId), Number(theirId))
            : Join(Utf8(theirIdentity), Utf8(myIdentity), theirPublic, mine.PublicKey, Number(theirId), Number(myId));
        var secret = HKDF.DeriveKey(HashAlgorithmName.SHA256, shared, SecretLength, SHA256.HashData(said), Utf8("entwine/open-pair/v1"));
        CryptographicOperations.ZeroMemory(shared);
        return secret;

        static byte[] Number(ulong id)
        {
            var bytes = new byte[8];
            BinaryPrimitives.WriteUInt64LittleEndian(bytes, id);
            return bytes;
        }
    }

    public static byte[] Promise(ReadOnlySpan<byte> publicKey, ReadOnlySpan<byte> nonce)
        => SHA256.HashData(Join(Utf8("entwine/promise/v1"), publicKey.ToArray(), nonce.ToArray()));

    /// <summary> Whether a key the other side showed is one to agree on: of the same sort as this side's own. </summary>
    public static bool CanAgree(ReadOnlySpan<byte> theirPublic, ReadOnlySpan<byte> myPublic)
        => theirPublic.Length == PublicKeyLength && myPublic.Length == PublicKeyLength
           && theirPublic[..^PointLength].SequenceEqual(myPublic[..^PointLength]) && !theirPublic.SequenceEqual(myPublic);

    /// <summary> Turns the two one-time keys into the pair's secret and the three words to compare. </summary>
    public static (byte[] Secret, string[] Words) Agree(PairKey mine, byte[] myPublic, byte[] myNonce, byte[] theirPublic, byte[] theirNonce,
        string myIdentity, string theirIdentity)
    {
        var shared = mine.Agree(theirPublic);

        var first = string.CompareOrdinal(myIdentity, theirIdentity) < 0;
        var said = first
            ? Join(Utf8(myIdentity), Utf8(theirIdentity), myPublic, myNonce, theirPublic, theirNonce)
            : Join(Utf8(theirIdentity), Utf8(myIdentity), theirPublic, theirNonce, myPublic, myNonce);
        var master = HKDF.Extract(HashAlgorithmName.SHA256, shared, SHA256.HashData(said));
        CryptographicOperations.ZeroMemory(shared);

        var secret = HKDF.Expand(HashAlgorithmName.SHA256, master, SecretLength, Utf8("entwine/pair/v1"));
        var check = HKDF.Expand(HashAlgorithmName.SHA256, master, 3, Utf8("entwine/words/v1"));
        CryptographicOperations.ZeroMemory(master);
        return (secret, PairWords.From(check));
    }

    /// <summary> The address of the box one side of a pair writes its setup to. </summary>
    public static string BoxAddress(byte[] secret, string sender)
        => Address(HMACSHA256.HashData(secret, Join(Utf8("entwine/box/v1"), Utf8(sender))));

    /// <summary> The address of the box one side of a pair writes about its companions to. </summary>
    public static string CompanionAddress(byte[] secret, string sender)
        => Address(HMACSHA256.HashData(secret, Join(Utf8("entwine/companions/v1"), Utf8(sender))));

    /// <summary> The address of one of the look boxes one side of a pair writes its companions' exact looks to, one for each companion that can be out (<paramref name="slot"/>). </summary>
    public static string LookAddress(byte[] secret, string sender, int slot)
        => Address(HMACSHA256.HashData(secret, Join(Utf8($"entwine/companion-look/v1/{slot}"), Utf8(sender))));

    private static byte[] BoxKey(byte[] secret, string sender)
        => HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, 32, Utf8("entwine/boxkey/v1"), Utf8(sender));

    /// <summary> What proves to the mailbox that a later write to a box comes from the one who wrote it first. </summary>
    public static string WriteToken(byte[] deviceSecret, string address)
        => Convert.ToHexStringLower(HMACSHA256.HashData(deviceSecret, Utf8("entwine/write/v1|" + address)));

    public static byte[] Seal(byte[] secret, string sender, string address, BoxContent content)
    {
        var plain = JsonSerializer.SerializeToUtf8Bytes(new SealedContent { V = 1, T = content.Time, From = content.From, Setup = content.Setup, K = content.Knock ? 1 : 0, N = (int)content.Knows, A = content.Grown ? 1 : 0 });
        var blob = new byte[1 + GcmNonce + plain.Length + GcmTag];
        blob[0] = BoxVersion;
        var nonce = blob.AsSpan(1, GcmNonce);
        RandomNumberGenerator.Fill(nonce);

        Lock(BoxKey(secret, sender), nonce, plain, blob.AsSpan(1 + GcmNonce, plain.Length), blob.AsSpan(1 + GcmNonce + plain.Length, GcmTag), Utf8(address));
        return blob;
    }

    /// <summary> Opens a box. </summary>
    public static bool TryOpen(byte[] secret, string sender, string address, ReadOnlySpan<byte> blob, out BoxContent content)
    {
        content = default;
        if (blob.Length < 1 + GcmNonce + GcmTag || blob[0] != BoxVersion)
            return false;

        var plain = new byte[blob.Length - 1 - GcmNonce - GcmTag];
        try
        {
            if (!Unlock(BoxKey(secret, sender), blob.Slice(1, GcmNonce), blob.Slice(1 + GcmNonce, plain.Length), blob[^GcmTag..], plain, Utf8(address)))
                return false;

            var read = JsonSerializer.Deserialize<SealedContent>(plain);
            if (read is not { V: 1 } || read.From == null || read.Setup == null)
                return false;

            content = new BoxContent(read.T, read.From, read.Setup, read.K == 1, (ToolsWire.Knows)read.N & ToolsWire.ThisBuild, read.A == 1);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
        catch (CryptographicException e)
        {
            PairLog.Fault("a setup box could not be opened", e);
            return false;
        }
    }

    /// <summary> Locks a box with AES-256-GCM: the system's, or Entwine's own where the system's does not work (see <see cref="SystemCrypto"/>). </summary>
    private static void Lock(byte[] key, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> plain, Span<byte> cipher, Span<byte> tag, ReadOnlySpan<byte> address)
    {
        if (!SystemCrypto.OwnCipher)
        {
            try
            {
                using var aes = new AesGcm(key, GcmTag);
                aes.Encrypt(nonce, plain, cipher, tag, address);
                return;
            }
            catch (Exception e) when (e is CryptographicException or PlatformNotSupportedException)
            {
                SystemCrypto.CipherFailed(e);
                if (!SystemCrypto.OwnCipher)
                    throw;
            }
        }

        OwnGcm.Encrypt(key, nonce, plain, cipher, tag, address);
    }

    /// <summary> Opens a box locked by <see cref="Lock"/> on either side. </summary>
    private static bool Unlock(byte[] key, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> cipher, ReadOnlySpan<byte> tag, Span<byte> plain, ReadOnlySpan<byte> address)
    {
        if (!SystemCrypto.OwnCipher)
        {
            try
            {
                using var aes = new AesGcm(key, GcmTag);
                aes.Decrypt(nonce, cipher, tag, plain, address);
                return true;
            }
            catch (AuthenticationTagMismatchException)
            {
                return false;
            }
            catch (Exception e) when (e is CryptographicException or PlatformNotSupportedException)
            {
                SystemCrypto.CipherFailed(e);
                if (!SystemCrypto.OwnCipher)
                    throw;
            }
        }

        return OwnGcm.Decrypt(key, nonce, cipher, tag, plain, address);
    }

    private const byte LiveVersion = 1;

    /// <summary> How many bytes a live box says, always: shorter ones are filled up, so the size of a box tells nothing about how much goes on. </summary>
    public const int LiveBytes = 320;

    /// <summary> The address of the box one side of a pair writes what its hands are doing to. </summary>
    public static string LiveAddress(byte[] secret, string sender)
        => Address(HMACSHA256.HashData(secret, Join(Utf8("entwine/live/v1"), Utf8(sender))));

    private static byte[] LiveKey(byte[] secret, string sender)
        => HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, 32, Utf8("entwine/livekey/v1"), Utf8(sender));

    /// <summary> Locks what a live box says, filled up to <see cref="LiveBytes"/>. </summary>
    public static byte[] SealLive(byte[] secret, string sender, string address, ReadOnlySpan<byte> content)
    {
        var plain = new byte[LiveBytes];
        content[..Math.Min(content.Length, LiveBytes)].CopyTo(plain);
        var blob = new byte[1 + GcmNonce + plain.Length + GcmTag];
        blob[0] = LiveVersion;
        var nonce = blob.AsSpan(1, GcmNonce);
        RandomNumberGenerator.Fill(nonce);

        Lock(LiveKey(secret, sender), nonce, plain, blob.AsSpan(1 + GcmNonce, plain.Length), blob.AsSpan(1 + GcmNonce + plain.Length, GcmTag), Utf8(address + "|live"));
        return blob;
    }

    /// <summary> Opens a live box. </summary>
    public static bool TryOpenLive(byte[] secret, string sender, string address, ReadOnlySpan<byte> blob, out byte[] content)
    {
        content = [];
        if (blob.Length != 1 + GcmNonce + LiveBytes + GcmTag || blob[0] != LiveVersion)
            return false;

        var plain = new byte[LiveBytes];
        try
        {
            if (!Unlock(LiveKey(secret, sender), blob.Slice(1, GcmNonce), blob.Slice(1 + GcmNonce, plain.Length), blob[^GcmTag..], plain, Utf8(address + "|live")))
                return false;

            content = plain;
            return true;
        }
        catch (CryptographicException e)
        {
            PairLog.Fault("a live box could not be opened", e);
            return false;
        }
    }

    private const byte AnimVersion = 1;

    /// <summary> What the lock of an animation box adds to what is in it, in bytes. </summary>
    public const int AnimLock = 1 + GcmNonce + GcmTag;

    /// <summary> The address of one of the boxes one side of a pair puts an animation in for the other: always the same few (<paramref name="slot"/>), whatever is played. </summary>
    public static string AnimAddress(byte[] secret, string sender, int slot)
        => Address(HMACSHA256.HashData(secret, Join(Utf8($"entwine/anim/v1/{slot}"), Utf8(sender))));

    /// <summary> Which two play together and which of their animations it is, for whoever hears of both: the same from either of the two, and to anybody else a number like any other. Never 0. </summary>
    public static uint AnimCouple(byte[] secret, ushort number, byte[] animation)
        => Math.Max(BinaryPrimitives.ReadUInt32LittleEndian(HMACSHA256.HashData(secret, Join(Utf8($"entwine/anim/couple/v1/{number}"), SHA256.HashData(animation)))), 1u);

    /// <summary> How long the half of a key is that each of two who play together gives to those who watch, in bytes. </summary>
    public const int CoupleHalf = 16;

    /// <summary> The half that is this one's to give, of the key to one animation of two: made of what only the two share, so each of them has both, and of the animation itself, as numbers come
    /// again some day. </summary>
    public static byte[] AnimHalf(byte[] secret, ushort number, byte[] animation, bool here)
        => HMACSHA256.HashData(secret, Join(Utf8($"entwine/anim/couple/v1/{number}/{(here ? "here" : "comes")}"), SHA256.HashData(animation)))[..CoupleHalf];

    /// <summary> Locks an animation of two for whoever has the halves of both: who is paired with one of them alone can read nothing of it. </summary>
    public static byte[] SealCouple(byte[] here, byte[] comes, uint couple, ReadOnlySpan<byte> bytes) => SealAnim([.. here, .. comes], CoupleName, $"{couple:x8}", bytes);

    public static bool TryOpenCouple(byte[] here, byte[] comes, uint couple, byte[] data, out byte[] bytes) => TryOpenAnim([.. here, .. comes], CoupleName, $"{couple:x8}", data, AnimLock + AnimParcel.MostBytes, out bytes);

    private const string CoupleName = "couple";

    private static byte[] AnimKey(byte[] secret, string sender)
        => HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, 32, Utf8("entwine/animkey/v1"), Utf8(sender));

    /// <summary> Locks a piece of an animation as it is; an empty piece is what an emptied box holds. </summary>
    public static byte[] SealAnim(byte[] secret, string sender, string address, ReadOnlySpan<byte> piece)
    {
        var blob = new byte[AnimLock + piece.Length];
        blob[0] = AnimVersion;
        var nonce = blob.AsSpan(1, GcmNonce);
        RandomNumberGenerator.Fill(nonce);

        Lock(AnimKey(secret, sender), nonce, piece, blob.AsSpan(1 + GcmNonce, piece.Length), blob.AsSpan(1 + GcmNonce + piece.Length, GcmTag), Utf8(address + "|anim"));
        return blob;
    }

    /// <summary> Opens a box with a piece of an animation; false for one larger than a box may be, too. </summary>
    public static bool TryOpenAnim(byte[] secret, string sender, string address, ReadOnlySpan<byte> blob, out byte[] piece) => TryOpenAnim(secret, sender, address, blob, LookBox.MostBytes, out piece);

    private static bool TryOpenAnim(byte[] secret, string sender, string address, ReadOnlySpan<byte> blob, int most, out byte[] piece)
    {
        piece = [];
        if (blob.Length < AnimLock || blob.Length > most || blob[0] != AnimVersion)
            return false;

        var plain = new byte[blob.Length - AnimLock];
        try
        {
            if (!Unlock(AnimKey(secret, sender), blob.Slice(1, GcmNonce), blob.Slice(1 + GcmNonce, plain.Length), blob[^GcmTag..], plain, Utf8(address + "|anim")))
                return false;

            piece = plain;
            return true;
        }
        catch (CryptographicException e)
        {
            PairLog.Fault("an animation box could not be opened", e);
            return false;
        }
    }

    /// <summary> How a live box names a third character somebody's hand is on. </summary>
    public static uint TargetTag(byte[] secret, string identity)
    {
        var tag = BinaryPrimitives.ReadUInt32LittleEndian(HMACSHA256.HashData(secret, Utf8("entwine/target/v1|" + identity)));
        return tag == 0 ? 1u : tag;
    }

    /// <summary> How a live box names a place on a body: a few bytes of a hash of the place's name. </summary>
    public static uint PlaceTag(string place)
    {
        if (PlaceTags.TryGetValue(place, out var known))
            return known;

        var tag = BinaryPrimitives.ReadUInt32LittleEndian(SHA256.HashData(Utf8("entwine/place/v1|" + place)));
        if (Volatile.Read(ref placeTagCount) < MaxPlaceTags && PlaceTags.TryAdd(place, tag))
            Interlocked.Increment(ref placeTagCount);
        return tag;
    }

    private const int MaxPlaceTags = 512;
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, uint> PlaceTags = new(StringComparer.Ordinal);
    private static int placeTagCount;

    private sealed class SealedContent
    {
        public int V { get; set; }
        public long T { get; set; }
        public string? From { get; set; }
        public string? Setup { get; set; }

        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public int K { get; set; }

        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public int N { get; set; }

        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public int A { get; set; }
    }
}

/// <summary> The words two people compare after pairing. </summary>
internal static class PairWords
{
    public static readonly string[] List =
    [
        "apple", "river", "moon", "tiger", "piano", "cloud", "lemon", "candle",
        "forest", "silver", "rocket", "garden", "button", "feather", "island", "honey",
        "window", "castle", "pepper", "ribbon", "marble", "lantern", "velvet", "copper",
        "meadow", "pillow", "comet", "saddle", "violet", "harbor", "walnut", "cotton",
        "falcon", "pebble", "mirror", "anchor", "basket", "cherry", "dragon", "ember",
        "fiddle", "glacier", "hammer", "ivory", "jasmine", "kettle", "ladder", "mango",
        "needle", "orchid", "parrot", "quartz", "raven", "sunset", "thimble", "umbrella",
        "valley", "willow", "yarn", "zebra", "bridge", "coral", "daisy", "maple",
    ];

    /// <summary> Three words out of 64: one chance in 262 144 that a stranger's words happen to match. </summary>
    public static string[] From(ReadOnlySpan<byte> check)
    {
        var bits = (check[0] << 16) | (check[1] << 8) | check[2];
        return [List[bits & 63], List[(bits >> 6) & 63], List[(bits >> 12) & 63]];
    }
}
