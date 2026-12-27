using System.Security.Cryptography;
using System.Text;

namespace Entwine.Relay;

/// <summary> The three sorts of box: one to meet at for a few minutes while pairing. </summary>
public enum BoxKind
{
    Meet,
    Box,
    Live,
}

public enum PutOutcome
{
    Stored,

    /// <summary> Somebody else wrote this box first; only they may write it again until it runs out. </summary>
    NotYours,

    TooLarge,
    Full,
    Invalid,

    /// <summary> The writer has made as many new boxes as it may for a while. </summary>
    TooMany,
}

/// <summary> How much one sort of box may hold, for how long, and how many of them there may be. </summary>
public sealed record BoxLimits(int MaxBytes, TimeSpan Lifetime, int MaxEntries);

/// <summary> Everything the mailbox knows, which is very little: under each address a few bytes it cannot read, a mark of who may replace them, and when they run out. </summary>
public sealed class MailboxStore
{
    public static readonly BoxLimits DefaultMeet = new(256, TimeSpan.FromMinutes(3), 20_000);
    public static readonly BoxLimits DefaultBox = new(4096, TimeSpan.FromDays(30), 50_000);

    /// <summary> A live box is small and gone seconds after it was last written: what it says is only true for a moment. </summary>
    public static readonly BoxLimits DefaultLive = new(512, TimeSpan.FromSeconds(20), 20_000);

    /// <summary> Setup boxes that are only wanted for as long as two players are near each other: kept among the others, read in the same way, gone minutes after the last write and never saved to disk. </summary>
    public static readonly BoxLimits DefaultBrief = new(4096, TimeSpan.FromMinutes(10), 40_000);

    private const int AddressLength = 32;

    private sealed class Entry
    {
        public required byte[] Data;
        public required byte[] Owner;
        public required DateTimeOffset Expires;
        public required string Tag;

        /// <summary> Only wanted for a while (<see cref="DefaultBrief"/>). </summary>
        public bool Brief;
    }

    private readonly Dictionary<string, Entry> meet = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Entry> box = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Entry> live = new(StringComparer.Ordinal);
    private readonly object gate = new();
    private readonly Func<DateTimeOffset> clock;
    private readonly BoxLimits meetLimits;
    private readonly BoxLimits boxLimits;
    private readonly BoxLimits liveLimits;
    private readonly BoxLimits briefLimits;

    /// <summary> How many of the setup boxes are brief ones. </summary>
    private int briefs;

    private readonly DateTimeOffset[] lookedForRoom = new DateTimeOffset[Enum.GetValues<BoxKind>().Length];

    private long changes;
    private long savedChanges;
    private readonly object saveGate = new();

    public MailboxStore(Func<DateTimeOffset>? clock = null, BoxLimits? meetLimits = null, BoxLimits? boxLimits = null, BoxLimits? liveLimits = null, BoxLimits? briefLimits = null)
    {
        this.clock = clock ?? (() => DateTimeOffset.UtcNow);
        this.meetLimits = meetLimits ?? DefaultMeet;
        this.boxLimits = boxLimits ?? DefaultBox;
        this.liveLimits = liveLimits ?? DefaultLive;
        this.briefLimits = briefLimits ?? DefaultBrief;
    }

    private Dictionary<string, Entry> Boxes(BoxKind kind) => kind switch
    {
        BoxKind.Meet => meet,
        BoxKind.Live => live,
        _ => box,
    };

    public BoxLimits Limits(BoxKind kind) => kind switch
    {
        BoxKind.Meet => meetLimits,
        BoxKind.Live => liveLimits,
        _ => boxLimits,
    };

    /// <summary> What brief boxes may do. </summary>
    public BoxLimits BriefLimits => briefLimits;

    /// <summary> How many boxes of a kind there are; the brief ones among the setup boxes are left out (<see cref="Briefs"/>). </summary>
    public int Count(BoxKind kind)
    {
        lock (gate)
            return kind == BoxKind.Box ? box.Count - briefs : Boxes(kind).Count;
    }

    /// <summary> How many brief boxes there are. </summary>
    public int Briefs
    {
        get
        {
            lock (gate)
                return briefs;
        }
    }

    /// <summary> How many bytes the boxes of a kind hold together. </summary>
    public long Bytes(BoxKind kind)
    {
        lock (gate)
        {
            long bytes = 0;
            foreach (var entry in Boxes(kind).Values)
                bytes += entry.Data.Length;
            return bytes;
        }
    }

    /// <summary> An address is 32 lowercase hex digits: half of a hash, which is all a client ever shows of what it stands for. </summary>
    public static bool IsAddress(string? id)
    {
        if (id is not { Length: AddressLength })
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

    /// <summary> Writes a box. </summary>
    public PutOutcome Put(BoxKind kind, string id, ReadOnlySpan<byte> data, string token, out string tag, Func<bool>? mayMake = null, bool brief = false)
    {
        tag = string.Empty;
        brief &= kind == BoxKind.Box;
        var limits = brief ? briefLimits : Limits(kind);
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

                // It keeps the sort it was made as: a brief one written again as if it were not would pass by every limit there is for the others.
                if (kind == BoxKind.Box)
                    (brief, limits) = (existing.Brief, existing.Brief ? briefLimits : boxLimits);
            }
            else
            {
                // Brief boxes have room of their own, so that a crowd of strangers cannot take that of real pairs.
                int Used() => brief ? briefs : kind == BoxKind.Box ? boxes.Count - briefs : boxes.Count;
                if (Used() >= limits.MaxEntries)
                {
                    var last = lookedForRoom[(int)kind];
                    if (now - last >= TimeSpan.FromSeconds(1) || now < last)
                    {
                        lookedForRoom[(int)kind] = now;
                        SweepLocked(boxes, now);
                    }

                    if (Used() >= limits.MaxEntries)
                        return PutOutcome.Full;
                }

                if (mayMake != null && !mayMake())
                    return PutOutcome.TooMany;
            }

            tag = TagOf(data);
            var wasBrief = boxes.TryGetValue(id, out var was) && was.Brief;
            briefs += (brief ? 1 : 0) - (wasBrief ? 1 : 0);
            boxes[id] = new Entry { Data = data.ToArray(), Owner = owner, Expires = now + limits.Lifetime, Tag = tag, Brief = brief };

            // Only what goes into the file is a change to it.
            if (kind == BoxKind.Box && !(brief && (was == null || wasBrief)))
                changes++;

            if (watches.TryGetValue((kind, id), out var waiting))
            {
                foreach (var watch in waiting)
                    watch.Signal.TrySetResult();
            }

            return PutOutcome.Stored;
        }
    }

    public bool TryGet(BoxKind kind, string id, out byte[] data, out string tag) => TryGet(kind, id, out data, out tag, out _);

    /// <summary> Reads a box, and says how long ago it was last written. </summary>
    public bool TryGet(BoxKind kind, string id, out byte[] data, out string tag, out TimeSpan age)
    {
        data = [];
        tag = string.Empty;
        age = TimeSpan.Zero;
        if (!IsAddress(id))
            return false;

        var now = clock();
        lock (gate)
        {
            if (!Boxes(kind).TryGetValue(id, out var entry) || entry.Expires <= now)
                return false;

            data = entry.Data;
            tag = entry.Tag;
            var written = entry.Expires - (entry.Brief ? briefLimits : Limits(kind)).Lifetime;
            age = now > written ? now - written : TimeSpan.Zero;
            return true;
        }
    }

    /// <summary> Throws away what has run out. </summary>
    public int Sweep()
    {
        var now = clock();
        lock (gate)
            return SweepLocked(meet, now) + SweepLocked(box, now) + SweepLocked(live, now);
    }

    private int SweepLocked(Dictionary<string, Entry> boxes, DateTimeOffset now)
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
        {
            if (boxes.Remove(id, out var entry) && entry.Brief)
                briefs--;
        }

        return gone.Count;
    }

    /// <summary> How many readers may wait at once, all callers together. </summary>
    public const int MaxWatches = 4000;

    /// <summary> One reader waiting for any of a few boxes to be written. </summary>
    public sealed class Watch : IDisposable
    {
        private readonly MailboxStore store;
        internal readonly BoxKind Kind;
        internal readonly string[] Ids;
        internal readonly TaskCompletionSource Signal = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool Gone;

        internal Watch(MailboxStore store, BoxKind kind, string[] ids)
        {
            this.store = store;
            Kind = kind;
            Ids = ids;
        }

        /// <summary> Ends once one of the boxes has been written since the watch began. </summary>
        public Task Written => Signal.Task;

        public void Dispose() => store.Forget(this);
    }

    private readonly Dictionary<(BoxKind, string), List<Watch>> watches = new();
    private int watchCount;

    /// <summary> How many readers are waiting right now. </summary>
    public int Watching
    {
        get
        {
            lock (gate)
                return watchCount;
        }
    }

    /// <summary> Starts watching some boxes. </summary>
    public Watch? WatchFor(BoxKind kind, IReadOnlyList<string> ids)
    {
        var valid = ids.Where(IsAddress).Distinct(StringComparer.Ordinal).ToArray();
        if (valid.Length == 0)
            return null;

        lock (gate)
        {
            if (watchCount >= MaxWatches)
                return null;

            var watch = new Watch(this, kind, valid);
            foreach (var id in valid)
            {
                if (!watches.TryGetValue((kind, id), out var list))
                    watches[(kind, id)] = list = new List<Watch>(1);
                list.Add(watch);
            }

            watchCount++;
            return watch;
        }
    }

    private void Forget(Watch watch)
    {
        lock (gate)
        {
            if (watch.Gone)
                return;

            watch.Gone = true;
            watchCount--;
            foreach (var id in watch.Ids)
            {
                if (!watches.TryGetValue((watch.Kind, id), out var list))
                    continue;

                list.Remove(watch);
                if (list.Count == 0)
                    watches.Remove((watch.Kind, id));
            }
        }
    }

    private const uint FileMark = 0x31584245; // "EBX1"

    /// <summary> Writes the setup boxes to a file, unless nothing was written to them since the last time. True when it wrote. </summary>
    public bool Save(string path)
    {
        lock (saveGate)
        {
            KeyValuePair<string, Entry>[] boxes;
            long upTo;
            lock (gate)
            {
                upTo = changes;
                if (upTo == savedChanges)
                    return false;

                boxes = box.Where(static pair => !pair.Value.Brief).ToArray();
            }

            var temporary = path + ".new";
            using (var file = File.Create(temporary))
            using (var writer = new BinaryWriter(file, Encoding.ASCII))
            {
                writer.Write(FileMark);
                writer.Write(boxes.Length);
                foreach (var (id, entry) in boxes)
                {
                    writer.Write(Encoding.ASCII.GetBytes(id));
                    writer.Write(entry.Expires.ToUnixTimeSeconds());
                    writer.Write(entry.Owner);
                    writer.Write(entry.Data.Length);
                    writer.Write(entry.Data);
                }

                writer.Flush();
                file.Flush(flushToDisk: true);
            }

            File.Move(temporary, path, overwrite: true);
            savedChanges = upTo;
            return true;
        }
    }

    /// <summary> Reads the boxes a <see cref="Save"/> left, and returns how many it took. </summary>
    public int Load(string path) => Load(path, out _);

    /// <summary> Reads the boxes a <see cref="Save"/> left, and returns how many it took. </summary>
    public int Load(string path, out string? problem)
    {
        problem = null;
        if (!File.Exists(path))
            return 0;

        var loaded = 0;
        try
        {
            using var file = File.OpenRead(path);
            using var reader = new BinaryReader(file, Encoding.ASCII);
            if (reader.ReadUInt32() != FileMark)
            {
                problem = "it is not a box file";
                return 0;
            }

            var count = reader.ReadInt32();
            var now = clock();
            lock (gate)
            {
                for (var i = 0; i < count && box.Count < boxLimits.MaxEntries; i++)
                {
                    var id = Encoding.ASCII.GetString(reader.ReadBytes(AddressLength));
                    var expires = DateTimeOffset.FromUnixTimeSeconds(reader.ReadInt64());
                    var owner = reader.ReadBytes(SHA256.HashSizeInBytes);
                    var length = reader.ReadInt32();
                    if (length <= 0 || length > boxLimits.MaxBytes || owner.Length != SHA256.HashSizeInBytes)
                    {
                        problem = "it is damaged";
                        break;
                    }

                    var data = reader.ReadBytes(length);
                    if (data.Length != length || !IsAddress(id) || expires <= now)
                        continue;

                    box[id] = new Entry { Data = data, Owner = owner, Expires = expires, Tag = TagOf(data) };
                    loaded++;
                }
            }

            return loaded;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            problem = e.Message;
            return loaded;
        }
    }
}
