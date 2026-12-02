using System.Security.Cryptography;
using System.Text;

namespace Entwine.Relay;

/// <summary> The two sorts of box: one to meet at for a few minutes while pairing, one that holds a setup. </summary>
public enum BoxKind
{
    Meet,
    Box,
}

public enum PutOutcome
{
    Stored,

    /// <summary> Somebody else wrote this box first; only they may write it again until it runs out. </summary>
    NotYours,

    TooLarge,
    Full,
    Invalid,
}

/// <summary> How much one sort of box may hold, for how long, and how many of them there may be. </summary>
public sealed record BoxLimits(int MaxBytes, TimeSpan Lifetime, int MaxEntries);

/// <summary>
/// Everything the mailbox knows, which is very little: under each address a few bytes it cannot read, a mark of
/// who may replace them, and when they run out. Whoever writes a box first is the only one who can write it again,
/// so nobody can put words in somebody else's box. Nothing here knows a name, a character or an account.
/// </summary>
public sealed class MailboxStore
{
    public static readonly BoxLimits DefaultMeet = new(256, TimeSpan.FromMinutes(3), 20_000);
    public static readonly BoxLimits DefaultBox = new(4096, TimeSpan.FromDays(30), 50_000);

    private sealed class Entry
    {
        public required byte[] Data;
        public required byte[] Owner;
        public required DateTimeOffset Expires;
        public required string Tag;
    }

    private readonly Dictionary<string, Entry> meet = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Entry> box = new(StringComparer.Ordinal);
    private readonly object gate = new();
    private readonly Func<DateTimeOffset> clock;
    private readonly BoxLimits meetLimits;
    private readonly BoxLimits boxLimits;

    public MailboxStore(Func<DateTimeOffset>? clock = null, BoxLimits? meetLimits = null, BoxLimits? boxLimits = null)
    {
        this.clock = clock ?? (() => DateTimeOffset.UtcNow);
        this.meetLimits = meetLimits ?? DefaultMeet;
        this.boxLimits = boxLimits ?? DefaultBox;
    }

    private Dictionary<string, Entry> Boxes(BoxKind kind) => kind == BoxKind.Meet ? meet : box;

    public BoxLimits Limits(BoxKind kind) => kind == BoxKind.Meet ? meetLimits : boxLimits;

    public int Count(BoxKind kind)
    {
        lock (gate)
            return Boxes(kind).Count;
    }

    /// <summary> An address is 32 lowercase hex digits: half of a hash, which is all a client ever shows of what it stands for. </summary>
    public static bool IsAddress(string? id)
    {
        if (id is not { Length: 32 })
            return false;

        foreach (var c in id)
        {
            if (c is not ((>= '0' and <= '9') or (>= 'a' and <= 'f')))
                return false;
        }

        return true;
    }

    public static bool IsToken(string? token) => token is { Length: >= 16 and <= 128 };

    private static byte[] Mark(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    private static string TagOf(ReadOnlySpan<byte> data) => Convert.ToHexStringLower(SHA256.HashData(data)[..8]);

    /// <summary> Writes a box. The token is the writer's own secret for this box; the first one used owns the box. </summary>
    public PutOutcome Put(BoxKind kind, string id, ReadOnlySpan<byte> data, string token, out string tag)
    {
        tag = string.Empty;
        var limits = Limits(kind);
        if (!IsAddress(id) || !IsToken(token) || data.Length == 0)
            return PutOutcome.Invalid;
        if (data.Length > limits.MaxBytes)
            return PutOutcome.TooLarge;

        var owner = Mark(token);
        var now = clock();
        lock (gate)
        {
            var boxes = Boxes(kind);
            if (boxes.TryGetValue(id, out var existing) && existing.Expires > now)
            {
                if (!CryptographicOperations.FixedTimeEquals(existing.Owner, owner))
                    return PutOutcome.NotYours;
            }
            else if (boxes.Count >= limits.MaxEntries)
            {
                SweepLocked(boxes, now);
                if (boxes.Count >= limits.MaxEntries)
                    return PutOutcome.Full;
            }

            tag = TagOf(data);
            boxes[id] = new Entry { Data = data.ToArray(), Owner = owner, Expires = now + limits.Lifetime, Tag = tag };
            return PutOutcome.Stored;
        }
    }

    public bool TryGet(BoxKind kind, string id, out byte[] data, out string tag)
    {
        data = [];
        tag = string.Empty;
        if (!IsAddress(id))
            return false;

        var now = clock();
        lock (gate)
        {
            if (!Boxes(kind).TryGetValue(id, out var entry) || entry.Expires <= now)
                return false;

            data = entry.Data;
            tag = entry.Tag;
            return true;
        }
    }

    /// <summary> Throws away what has run out. Returns how many boxes went. </summary>
    public int Sweep()
    {
        var now = clock();
        lock (gate)
            return SweepLocked(meet, now) + SweepLocked(box, now);
    }

    private static int SweepLocked(Dictionary<string, Entry> boxes, DateTimeOffset now)
    {
        List<string>? gone = null;
        foreach (var (id, entry) in boxes)
        {
            if (entry.Expires <= now)
                (gone ??= []).Add(id);
        }

        if (gone == null)
            return 0;

        foreach (var id in gone)
            boxes.Remove(id);
        return gone.Count;
    }

    // ---- keeping the setup boxes across a restart ----

    private const uint FileMark = 0x31584245; // "EBX1"

    /// <summary> Writes the setup boxes to a file. Meeting boxes are not kept: they last minutes. </summary>
    public void Save(string path)
    {
        var temporary = path + ".new";
        lock (gate)
        {
            using var file = File.Create(temporary);
            using var writer = new BinaryWriter(file, Encoding.ASCII);
            writer.Write(FileMark);
            writer.Write(box.Count);
            foreach (var (id, entry) in box)
            {
                writer.Write(Encoding.ASCII.GetBytes(id));
                writer.Write(entry.Expires.ToUnixTimeSeconds());
                writer.Write(entry.Owner);
                writer.Write(entry.Data.Length);
                writer.Write(entry.Data);
            }
        }

        File.Move(temporary, path, overwrite: true);
    }

    /// <summary> Reads the boxes a <see cref="Save"/> left. A file that cannot be read is ignored: clients fill the boxes again by themselves. </summary>
    public int Load(string path)
    {
        if (!File.Exists(path))
            return 0;

        try
        {
            using var file = File.OpenRead(path);
            using var reader = new BinaryReader(file, Encoding.ASCII);
            if (reader.ReadUInt32() != FileMark)
                return 0;

            var count = reader.ReadInt32();
            var now = clock();
            var loaded = 0;
            lock (gate)
            {
                for (var i = 0; i < count && box.Count < boxLimits.MaxEntries; i++)
                {
                    var id = Encoding.ASCII.GetString(reader.ReadBytes(32));
                    var expires = DateTimeOffset.FromUnixTimeSeconds(reader.ReadInt64());
                    var owner = reader.ReadBytes(32);
                    var length = reader.ReadInt32();
                    if (length <= 0 || length > boxLimits.MaxBytes || owner.Length != 32)
                        break;

                    var data = reader.ReadBytes(length);
                    if (data.Length != length || !IsAddress(id) || expires <= now)
                        continue;

                    box[id] = new Entry { Data = data, Owner = owner, Expires = expires, Tag = TagOf(data) };
                    loaded++;
                }
            }

            return loaded;
        }
        catch (Exception e) when (e is IOException or EndOfStreamException or ArgumentException)
        {
            return 0;
        }
    }
}
