using System.Security.Cryptography;
using System.Text;

namespace Entwine.Relay;

/// <summary>
/// The three sorts of box: one to meet at for a few minutes while pairing, one that holds a setup, and one that
/// says what somebody's hands are doing right now, which lasts seconds and is never written to disk.
/// </summary>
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

    /// <summary> The writer has made as many new boxes as it may for a while. Writing its own boxes again still goes. </summary>
    TooMany,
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

    /// <summary> A live box is small and gone seconds after it was last written: what it says is only true for a moment. </summary>
    public static readonly BoxLimits DefaultLive = new(512, TimeSpan.FromSeconds(20), 20_000);

    private const int AddressLength = 32;

    private sealed class Entry
    {
        public required byte[] Data;
        public required byte[] Owner;
        public required DateTimeOffset Expires;
        public required string Tag;
    }

    private readonly Dictionary<string, Entry> meet = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Entry> box = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Entry> live = new(StringComparer.Ordinal);
    private readonly object gate = new();
    private readonly Func<DateTimeOffset> clock;
    private readonly BoxLimits meetLimits;
    private readonly BoxLimits boxLimits;
    private readonly BoxLimits liveLimits;

    // When a full sort of box was last searched for room, by kind.
    private readonly DateTimeOffset[] lookedForRoom = new DateTimeOffset[Enum.GetValues<BoxKind>().Length];

    // Writes to setup boxes so far, and how many of them the file on disk has seen.
    private long changes;
    private long savedChanges;
    private readonly object saveGate = new();

    public MailboxStore(Func<DateTimeOffset>? clock = null, BoxLimits? meetLimits = null, BoxLimits? boxLimits = null, BoxLimits? liveLimits = null)
    {
        this.clock = clock ?? (() => DateTimeOffset.UtcNow);
        this.meetLimits = meetLimits ?? DefaultMeet;
        this.boxLimits = boxLimits ?? DefaultBox;
        this.liveLimits = liveLimits ?? DefaultLive;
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

    public int Count(BoxKind kind)
    {
        lock (gate)
            return Boxes(kind).Count;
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

    /// <summary>
    /// Writes a box. The token is the writer's own secret for this box; the first one used owns the box. Before a
    /// box is made that is not there yet, <paramref name="mayMake"/> is asked, and it can say no.
    /// </summary>
    public PutOutcome Put(BoxKind kind, string id, ReadOnlySpan<byte> data, string token, out string tag, Func<bool>? mayMake = null)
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
            else
            {
                if (boxes.Count >= limits.MaxEntries)
                {
                    // Full is full, once what has run out is thrown away. Finding that means looking at every box,
                    // so a full mailbox looks at most once a second, however many writes it turns away meanwhile.
                    var last = lookedForRoom[(int)kind];
                    if (now - last >= TimeSpan.FromSeconds(1) || now < last)
                    {
                        lookedForRoom[(int)kind] = now;
                        SweepLocked(boxes, now);
                    }

                    if (boxes.Count >= limits.MaxEntries)
                        return PutOutcome.Full;
                }

                if (mayMake != null && !mayMake())
                    return PutOutcome.TooMany;
            }

            tag = TagOf(data);
            boxes[id] = new Entry { Data = data.ToArray(), Owner = owner, Expires = now + limits.Lifetime, Tag = tag };
            if (kind == BoxKind.Box)
                changes++;

            // Whoever is waiting for this box hears of it now. They go on by themselves, off this thread.
            if (watches.TryGetValue((kind, id), out var waiting))
            {
                foreach (var watch in waiting)
                    watch.Signal.TrySetResult();
            }

            return PutOutcome.Stored;
        }
    }

    public bool TryGet(BoxKind kind, string id, out byte[] data, out string tag) => TryGet(kind, id, out data, out tag, out _);

    /// <summary>
    /// Reads a box, and says how long ago it was last written. For a live box that is what tells a reader whether
    /// what it says is still going on: the mailbox's clock is the one clock two players share.
    /// </summary>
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
            var written = entry.Expires - Limits(kind).Lifetime;
            age = now > written ? now - written : TimeSpan.Zero;
            return true;
        }
    }

    /// <summary> Throws away what has run out. Returns how many boxes went. </summary>
    public int Sweep()
    {
        var now = clock();
        lock (gate)
            return SweepLocked(meet, now) + SweepLocked(box, now) + SweepLocked(live, now);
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

    // ---- waiting for a box to be written ----

    /// <summary> How many readers may wait at once, all callers together. Past it a reader is simply answered at once. </summary>
    public const int MaxWatches = 4000;

    /// <summary> One reader waiting for any of a few boxes to be written. Dispose it when the wait is over, however it ended. </summary>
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

    /// <summary>
    /// Starts watching some boxes. Begin the watch first and look into the boxes after: a box written in between
    /// is then never missed. Null when there is nothing to watch or too many are waiting already.
    /// </summary>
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

    // ---- keeping the setup boxes across a restart ----

    private const uint FileMark = 0x31584245; // "EBX1"

    /// <summary>
    /// Writes the setup boxes to a file, unless nothing was written to them since the last time. Meeting boxes are
    /// not kept: they last minutes. Live boxes are never kept: they last seconds, and are nobody's business later.
    /// </summary>
    public void Save(string path)
    {
        // One save at a time. The boxes are held still only while they are counted, not while they go to disk;
        // a box is never changed in place, only replaced, so the ones counted can be written at leisure.
        lock (saveGate)
        {
            KeyValuePair<string, Entry>[] boxes;
            long upTo;
            lock (gate)
            {
                upTo = changes;
                if (upTo == savedChanges)
                    return;

                boxes = box.ToArray();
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

                // On the disk before it takes the old file's place, so a power cut leaves one or the other whole.
                writer.Flush();
                file.Flush(flushToDisk: true);
            }

            File.Move(temporary, path, overwrite: true);
            savedChanges = upTo;
        }
    }

    /// <summary> Reads the boxes a <see cref="Save"/> left, and returns how many it took. </summary>
    public int Load(string path) => Load(path, out _);

    /// <summary>
    /// Reads the boxes a <see cref="Save"/> left, and returns how many it took. A file, or the part of one, that
    /// cannot be read is left out, and <paramref name="problem"/> says why: clients fill the boxes again by themselves.
    /// </summary>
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
            // What was read before the trouble stays; the rest is left out.
            problem = e.Message;
            return loaded;
        }
    }
}
