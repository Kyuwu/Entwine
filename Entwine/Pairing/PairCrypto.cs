using System;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace Entwine.Pairing;

/// <summary> Where two characters meet on the mailbox while they pair: a box each for a promise, and a box each for a key. </summary>
internal readonly record struct MeetAddresses(string PromiseMine, string PromiseTheirs, string KeyMine, string KeyTheirs);

/// <summary> What a setup box holds once it is opened. </summary>
/// <param name="Knock"> Written again only to say "read my live box" (see PairSync.Knock). Plugins from before never read it. </param>
internal readonly record struct BoxContent(long Time, string From, string Setup, bool Knock = false);

/// <summary>
/// The arithmetic behind pairing. Pure: no network, no game.
///
/// Pairing. Each side makes a one-time key pair and first leaves only a promise (a hash of its public key) at
/// the meeting place. Once it holds the other side's promise it leaves the key itself. Because both promises are
/// made before either key is shown, nobody in between can pick a key to suit. The two keys give a secret only the
/// two plugins know, and three words that are the same on both screens exactly when nobody stood in between.
///
/// After that. Each side keeps one box per pair for its own setup. The address of the box and the lock on it
/// both come from the pair's secret, so the mailbox can neither read a box nor tell whose it is.
/// </summary>
internal static class PairCrypto
{
    public const int PublicKeyLength = 91;
    public const int NonceLength = 16;
    public const int PromiseLength = 32;
    public const int SecretLength = 32;

    private const byte BoxVersion = 1;
    private const int GcmNonce = 12;
    private const int GcmTag = 16;

    // The end of every public key: the point itself. What comes before it says what sort of key it is.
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

        // Each piece goes in with its length in front, so two different lists can never read the same. The length is
        // written lowest byte first, as every Windows PC has always written it: both sides must hash the same bytes.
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

    // ---- pairing ----

    public static MeetAddresses Meet(string mine, string theirs)
    {
        var (place, a, b) = Place(mine, theirs);
        return new MeetAddresses(PlaceBox(place, $"promise/{a}"), PlaceBox(place, $"promise/{b}"), PlaceBox(place, $"key/{a}"), PlaceBox(place, $"key/{b}"));
    }

    /// <summary>
    /// Where each side of two characters says it would like to be auto-paired with the other: one more box each at
    /// the place the two meet, so it gives away no more than the meeting place itself does.
    /// </summary>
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

    /// <summary>
    /// Where a character that lets nearby Entwine users find it leaves its mark: a hash of its name and home world.
    /// Anybody who knows both can work it out; that is what makes it findable, and it is all the mark gives away.
    /// </summary>
    public static string Here(string identity)
        => Address(SHA256.HashData(Join(Utf8("entwine/here/v1"), Utf8(identity))));

    public static byte[] Promise(ReadOnlySpan<byte> publicKey, ReadOnlySpan<byte> nonce)
        => SHA256.HashData(Join(Utf8("entwine/promise/v1"), publicKey.ToArray(), nonce.ToArray()));

    /// <summary>
    /// Whether a key the other side showed is one to agree on: of the same sort as this side's own, so that all but
    /// the point at its end reads the same, and not this side's own key played back to it.
    /// </summary>
    public static bool CanAgree(ReadOnlySpan<byte> theirPublic, ReadOnlySpan<byte> myPublic)
        => theirPublic.Length == PublicKeyLength && myPublic.Length == PublicKeyLength
           && theirPublic[..^PointLength].SequenceEqual(myPublic[..^PointLength]) && !theirPublic.SequenceEqual(myPublic);

    /// <summary>
    /// Turns the two one-time keys into the pair's secret and the three words to compare. Both sides get the same
    /// answer; anybody who swapped a key on the way gets two different pairs of answers.
    /// </summary>
    public static (byte[] Secret, string[] Words) Agree(PairKey mine, byte[] myPublic, byte[] myNonce, byte[] theirPublic, byte[] theirNonce,
        string myIdentity, string theirIdentity)
    {
        var shared = mine.Agree(theirPublic);

        // Everything both sides saw, in an order both sides agree on.
        var first = string.CompareOrdinal(myIdentity, theirIdentity) < 0;
        var said = first
            ? Join(Utf8(myIdentity), Utf8(theirIdentity), myPublic, myNonce, theirPublic, theirNonce)
            : Join(Utf8(theirIdentity), Utf8(myIdentity), theirPublic, theirNonce, myPublic, myNonce);
        var master = HKDF.Extract(HashAlgorithmName.SHA256, shared, SHA256.HashData(said));
        CryptographicOperations.ZeroMemory(shared);

        // The words need three bytes (see PairWords.From). They are the same three a longer check would start with.
        var secret = HKDF.Expand(HashAlgorithmName.SHA256, master, SecretLength, Utf8("entwine/pair/v1"));
        var check = HKDF.Expand(HashAlgorithmName.SHA256, master, 3, Utf8("entwine/words/v1"));
        CryptographicOperations.ZeroMemory(master);
        return (secret, PairWords.From(check));
    }

    // ---- setup boxes ----

    /// <summary> The address of the box one side of a pair writes its setup to. </summary>
    public static string BoxAddress(byte[] secret, string sender)
        => Address(HMACSHA256.HashData(secret, Join(Utf8("entwine/box/v1"), Utf8(sender))));

    /// <summary>
    /// The address of the box one side of a pair writes about its companions to: a setup box like the other, under an
    /// address of its own, so an older plugin, which never looks there, is not bothered by it. Locked the same way.
    /// </summary>
    public static string CompanionAddress(byte[] secret, string sender)
        => Address(HMACSHA256.HashData(secret, Join(Utf8("entwine/companions/v1"), Utf8(sender))));

    /// <summary>
    /// The address of one of the look boxes one side of a pair writes its companions' exact looks to, one for each
    /// companion that can be out (<paramref name="slot"/>): setup boxes like the others, each at an address of its own,
    /// locked the same way. An older plugin never looks there.
    /// </summary>
    public static string LookAddress(byte[] secret, string sender, int slot)
        => Address(HMACSHA256.HashData(secret, Join(Utf8($"entwine/companion-look/v1/{slot}"), Utf8(sender))));

    private static byte[] BoxKey(byte[] secret, string sender)
        => HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, 32, Utf8("entwine/boxkey/v1"), Utf8(sender));

    /// <summary> What proves to the mailbox that a later write to a box comes from the one who wrote it first. </summary>
    public static string WriteToken(byte[] deviceSecret, string address)
        => Convert.ToHexStringLower(HMACSHA256.HashData(deviceSecret, Utf8("entwine/write/v1|" + address)));

    public static byte[] Seal(byte[] secret, string sender, string address, BoxContent content)
    {
        var plain = JsonSerializer.SerializeToUtf8Bytes(new SealedContent { V = 1, T = content.Time, From = content.From, Setup = content.Setup, K = content.Knock ? 1 : 0 });
        var blob = new byte[1 + GcmNonce + plain.Length + GcmTag];
        blob[0] = BoxVersion;
        var nonce = blob.AsSpan(1, GcmNonce);
        RandomNumberGenerator.Fill(nonce);

        Lock(BoxKey(secret, sender), nonce, plain, blob.AsSpan(1 + GcmNonce, plain.Length), blob.AsSpan(1 + GcmNonce + plain.Length, GcmTag), Utf8(address));
        return blob;
    }

    /// <summary> Opens a box. False when it was not locked with this pair's secret for this sender, or was changed on the way. </summary>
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

            content = new BoxContent(read.T, read.From, read.Setup, read.K == 1);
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

    /// <summary> Opens a box locked by <see cref="Lock"/> on either side. False when it does not open: the wrong key, or changed on the way. </summary>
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

    // ---- live boxes: what hands are doing right now ----

    private const byte LiveVersion = 1;

    /// <summary> How many bytes a live box says, always: shorter ones are filled up, so the size of a box tells nothing about how much goes on. </summary>
    public const int LiveBytes = 320;

    /// <summary> The address of the box one side of a pair writes what its hands are doing to. Apart from the setup's box, and of another sort. </summary>
    public static string LiveAddress(byte[] secret, string sender)
        => Address(HMACSHA256.HashData(secret, Join(Utf8("entwine/live/v1"), Utf8(sender))));

    private static byte[] LiveKey(byte[] secret, string sender)
        => HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, 32, Utf8("entwine/livekey/v1"), Utf8(sender));

    /// <summary> Locks what a live box says, filled up to <see cref="LiveBytes"/>. Longer than that is cut: whoever writes it keeps within. </summary>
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

    /// <summary> Opens a live box. False when it was not locked with this pair's secret for this sender, is not of the size one has, or was changed on the way. </summary>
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

    /// <summary>
    /// How a live box names a third character somebody's hand is on: a few bytes worked out from that character's
    /// name and world under the pair's own secret, so only the two of the pair can tell who is meant. Never zero,
    /// which stands for "you".
    /// </summary>
    public static uint TargetTag(byte[] secret, string identity)
    {
        var tag = BinaryPrimitives.ReadUInt32LittleEndian(HMACSHA256.HashData(secret, Utf8("entwine/target/v1|" + identity)));
        return tag == 0 ? 1u : tag;
    }

    /// <summary> How a live box names a place on a body: a few bytes of a hash of the place's name. The same on every computer. </summary>
    /// <remarks>
    /// Asked for every place of a body in every frame a pair's hand holds on, so the answers are kept by name. A
    /// name can come from a pair's setup, so only so many are kept; past that the rest are worked out each time.
    /// </remarks>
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

        // 1 on a box written again only as a knock; left out otherwise, so every other box is as it always was.
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public int K { get; set; }
    }
}

/// <summary> The words two people compare after pairing. Short, plain, hard to mix up when typed or said. </summary>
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

    /// <summary>
    /// Three words out of 64: one chance in 262 144 that a stranger's words happen to match. They take 18 bits of the
    /// check: all of its second and third bytes, and the lowest two bits of its first.
    /// </summary>
    public static string[] From(ReadOnlySpan<byte> check)
    {
        var bits = (check[0] << 16) | (check[1] << 8) | check[2];
        return [List[bits & 63], List[(bits >> 6) & 63], List[(bits >> 12) & 63]];
    }
}
