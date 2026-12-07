using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Numerics;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Entwine.Deform;

namespace Entwine.Pairing;

/// <summary> Something the user's own hand does, as it goes out to pairs: a pet, or a hold as it begins. </summary>
/// <param name="Local"> The number the hand's own ask goes by, to speak of the same hold again. </param>
/// <param name="Target"> Whose body: that character's name and world, as pairs are named. </param>
/// <param name="Watched"> That body's owner lets their other pairs see it; otherwise only they are told. </param>
/// <param name="Strokes"> For a pet: how many times the palm goes across; 1 for a short pat, 0 for as many as a pet usually has. </param>
internal readonly record struct LiveOut(int Local, bool Right, ActKind Kind, string Target, string Place, Vector2 On, float Strength, Vector2 Way, Vector3 Pull, bool Watched, int Strokes = 0);

/// <summary> Something a pair's hand does, as it came in: a pet or a hold, never a slap. For a hold: said again whenever it changes, and once with <paramref name="Ended"/> when it is over. </summary>
/// <param name="From"> The pair whose hand it is. </param>
/// <param name="Target"> Whose body, named as pairs are named; the user's own for "you". </param>
/// <param name="Place"> The place on that body, as <see cref="PairCrypto.PlaceTag"/> of its name. For a hold: the place the hand is on by now, which changes as it moves over the body. </param>
/// <param name="Strokes"> For a pet: how many times the palm goes across; 0 from a plugin that does not say. </param>
internal readonly record struct LiveIn(string From, int Serial, bool Right, ActKind Kind, string Target, uint Place, Vector2 On, float Strength, Vector2 Way, Vector3 Pull, bool Ended, int Strokes = 0);

/// <summary>
/// Tells the user's pairs what their hands are doing right now, and hears the same from them, through live boxes
/// on the mailbox: one small box per pair and direction, locked with the pair's secret, gone seconds after it was
/// last written. A box holds a picture of the moment (the last few pets, each with a number, and the holds
/// that go on), so one written over before it was read loses nothing. Knows nothing of the game: it is told who
/// the user is, who is in sight, and what the user's hands do.
/// </summary>
internal sealed class PairLive
{
    /// <summary> How often a hold that goes on is written again, so the other side knows it still does. </summary>
    public static TimeSpan HoldEvery { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary> The least time between two writes to the box of whoever is being touched: for something new, and for a hold being dragged. </summary>
    public static TimeSpan NewGap { get; set; } = TimeSpan.FromMilliseconds(100);
    public static TimeSpan DragGap { get; set; } = TimeSpan.FromMilliseconds(250);

    /// <summary> The same for a pair who only watches. </summary>
    public static TimeSpan WatcherGap { get; set; } = TimeSpan.FromMilliseconds(500);
    public static TimeSpan WatcherDragGap { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary> How long the mailbox is asked to hold a question about boxes in which nothing is new. </summary>
    public static TimeSpan HoldFor { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary> After an answer with news, the next question waits this long, so several writes are gathered into one answer. </summary>
    public static TimeSpan Gather { get; set; } = TimeSpan.FromMilliseconds(150);

    /// <summary> After a quick answer without news the mailbox is not holding questions: it is asked this often instead. </summary>
    public static TimeSpan AskEvery { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary> How long the mailbox is left alone after it did not answer: the first time, and from the second time on. </summary>
    public static TimeSpan RetryAfter { get; set; } = TimeSpan.FromSeconds(5);
    public static TimeSpan RetryLater { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary> A pet is played only if it happened no longer ago than this, by the mailbox's own clock. </summary>
    public static TimeSpan Fresh { get; set; } = TimeSpan.FromMilliseconds(400);

    /// <summary> A hold is taken up only from a box written no longer ago than this. </summary>
    public static TimeSpan HoldFresh { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary> A hold nothing has been heard of for this long is over. </summary>
    public static TimeSpan HoldGone { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary> A box whose own time is further than this from the time here is not believed. </summary>
    public static TimeSpan ClockSlack { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary> A pet goes out with every write for this long, then is forgotten. </summary>
    private static readonly TimeSpan ShotKept = TimeSpan.FromSeconds(2);

    // The requests this may make: as many at once, and as many a second after, a little under what the mailbox allows.
    private const double BudgetMost = 50, BudgetASecond = 12;

    private const int MaxShots = 8, MaxHolds = 2, RecordBytes = 30, HeaderBytes = 17;
    private const long LongAgo = long.MinValue / 2;

    private sealed class Sent
    {
        public uint Serial;
        public int Local;
        public bool Right;
        public ActKind Kind;
        public string Target = string.Empty;
        public uint Place;
        public Vector2 On, Way;
        public float Strength;
        public Vector3 Pull;
        public bool Watched;
        public int Strokes;
        public long At;
    }

    private sealed class Out
    {
        public required string Identity;
        public required string LinkSecret;
        public required byte[] Secret;
        public required string Address;
        public long WrittenAt = LongAgo, FailedAt = LongAgo;
        public bool Dirty, Urgent, HadHolds;
    }

    private sealed class In
    {
        public required string LinkSecret;
        public required byte[] Secret;
        public required string Address;
        public string? Tag;
        public bool Known;
        public ulong Session;
        public uint Highest;
        public readonly Dictionary<uint, (long SeenAt, LiveIn Last)> Holds = new();
    }

    private readonly IMailbox mailbox;
    private readonly Func<long> ticks;
    private readonly Func<long> wallClock;
    private readonly object gate = new();

    private readonly List<Sent> shots = new();
    private readonly List<Sent> holds = new();
    private readonly Dictionary<string, Out> outs = new(StringComparer.Ordinal);
    private readonly List<Out> farewells = new();
    private readonly Dictionary<string, In> ins = new(StringComparer.Ordinal);
    private readonly List<(long Due, LiveIn Act)> pending = new();
    private readonly List<LiveIn> ready = new();

    private string myIdentity = string.Empty;
    private byte[] deviceSecret = [];
    private List<string> around = [];
    private ulong session = NewSession();
    private uint nextSerial = 1;

    private double tokens = BudgetMost;
    private long budgetAt = LongAgo;
    private long nextReadAt = LongAgo;
    private int readFailures;
    private TaskCompletionSource kick = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <param name="ticks"> Milliseconds that only ever go up, for "how long ago". </param>
    /// <param name="wallClock"> Milliseconds since 1970, written into each box. </param>
    public PairLive(IMailbox mailbox, Func<long>? ticks = null, Func<long>? wallClock = null)
    {
        this.mailbox = mailbox;
        this.ticks = ticks ?? (() => Environment.TickCount64);
        this.wallClock = wallClock ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    }

    private static ulong NewSession() => BinaryPrimitives.ReadUInt64LittleEndian(RandomNumberGenerator.GetBytes(8));

    /// <summary> True when this mailbox carries live boxes at all. One that does not is never asked or written to. </summary>
    public bool Carried => mailbox is ILiveMail { CarriesLive: true };

    /// <summary> Ends when there is something new to write, so whoever writes does not wait for its next round. </summary>
    public Task Kicked
    {
        get
        {
            lock (gate)
                return kick.Task;
        }
    }

    private void Kick()
    {
        var was = kick;
        kick = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        was.TrySetResult();
    }

    /// <summary> Tells it how things are right now. Cheap; call as often as you like. </summary>
    /// <param name="tell"> The pairs in sight who are shared with: they are told what the user's hands do. </param>
    /// <param name="hear"> The pairs in sight whose hands are heard of. </param>
    /// <param name="inSight"> Everybody in sight, pair or not, named as pairs are: who a pair's hand may be on. </param>
    public void Update(string identity, byte[] device, IReadOnlyList<PairLink> tell, IReadOnlyList<PairLink> hear, IEnumerable<string> inSight)
    {
        lock (gate)
        {
            identity ??= string.Empty;
            if (identity.Length > 0 && myIdentity.Length > 0 && !string.Equals(identity, myIdentity, StringComparison.Ordinal))
            {
                // Another character logged in: everything known belongs to the one before.
                shots.Clear();
                holds.Clear();
                outs.Clear();
                farewells.Clear();
                EndAll();
                ins.Clear();
                session = NewSession();
                nextSerial = 1;
            }

            if (identity.Length > 0)
                myIdentity = identity;
            deviceSecret = device;
            around = new List<string>(inSight);
            if (myIdentity.Length == 0)
                return;

            // Who is told. A pair no longer told (out of sight, paused, removed) who was shown a hold gets one last
            // box without it, so the hand lets go on their screen now rather than after a while.
            List<string>? gone = null;
            foreach (var (known, state) in outs)
            {
                if (!Has(tell, known, state.LinkSecret))
                    (gone ??= []).Add(known);
            }

            foreach (var known in gone ?? [])
            {
                if (outs[known].HadHolds && farewells.Count < 16)
                    farewells.Add(outs[known]);
                outs.Remove(known);
            }

            foreach (var link in tell)
            {
                if (outs.ContainsKey(link.Identity) || link.SecretBytes() is not { } secret)
                    continue;

                outs[link.Identity] = new Out { Identity = link.Identity, LinkSecret = link.Secret, Secret = secret, Address = PairCrypto.LiveAddress(secret, myIdentity) };
            }

            // Who is heard. Whatever a pair no longer heard was doing is over.
            gone = null;
            foreach (var (known, state) in ins)
            {
                if (!Has(hear, known, state.LinkSecret))
                    (gone ??= []).Add(known);
            }

            foreach (var known in gone ?? [])
            {
                End(known, ins[known]);
                ins.Remove(known);
            }

            foreach (var link in hear)
            {
                if (ins.ContainsKey(link.Identity) || link.SecretBytes() is not { } secret)
                    continue;

                ins[link.Identity] = new In { LinkSecret = link.Secret, Secret = secret, Address = PairCrypto.LiveAddress(secret, link.Identity) };
            }

            if (farewells.Count > 0)
                Kick();
        }
    }

    private static bool Has(IReadOnlyList<PairLink> links, string identity, string secret)
    {
        foreach (var link in links)
        {
            if (link.Identity == identity && string.Equals(link.Secret, secret, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    // ---- what the user's own hands do ----

    /// <summary> One of the user's hands did this: a pet, or a hold as it begins. </summary>
    public void Did(in LiveOut act)
    {
        lock (gate)
        {
            if (myIdentity.Length == 0 || string.IsNullOrEmpty(act.Target))
                return;

            // Nothing goes out as a slap: anything but a hold is a pet.
            var sent = new Sent
            {
                Serial = nextSerial++, Local = act.Local, Right = act.Right, Kind = ActKinds.Played(act.Kind), Target = act.Target, Place = PairCrypto.PlaceTag(act.Place),
                On = act.On, Way = act.Way, Strength = act.Strength, Pull = act.Pull, Watched = act.Watched, Strokes = act.Strokes, At = ticks(),
            };

            if (sent.Kind == ActKind.Hold)
            {
                var right = act.Right;
                holds.RemoveAll(h => h.Right == right);
                if (holds.Count >= MaxHolds)
                    holds.RemoveAt(0);
                holds.Add(sent);
            }
            else
            {
                if (shots.Count >= MaxShots)
                    shots.RemoveAt(0);
                shots.Add(sent);
            }

            Mark(sent, urgent: true);
            Kick();
        }
    }

    /// <summary> A hold goes on: the hand is here on the skin now, and pulls like this. With a place named, it has moved on to that place of the same body. </summary>
    public void HoldOn(int local, bool right, Vector2 on, Vector3 pull, string? place = null)
    {
        lock (gate)
        {
            foreach (var hold in holds)
            {
                if (hold.Local != local || hold.Right != right)
                    continue;

                var tag = string.IsNullOrEmpty(place) ? hold.Place : PairCrypto.PlaceTag(place);
                if (hold.On == on && hold.Pull == pull && hold.Place == tag)
                    return;

                (hold.On, hold.Pull, hold.Place) = (on, pull, tag);
                Mark(hold, urgent: false);
            }
        }
    }

    /// <summary> A hold is over. </summary>
    public void LetGo(int local, bool right)
    {
        lock (gate)
        {
            var at = holds.FindIndex(h => h.Local == local && h.Right == right);
            if (at < 0)
                return;

            Mark(holds[at], urgent: true);
            holds.RemoveAt(at);
            Kick();
        }
    }

    /// <summary> Every hold of the user's own is over, as when grabbing is switched off. </summary>
    public void LetGoAll()
    {
        lock (gate)
        {
            foreach (var hold in holds)
                Mark(hold, urgent: true);
            if (holds.Count > 0)
                Kick();
            holds.Clear();
        }
    }

    /// <summary> Whoever is to hear of this has news waiting: the one touched, and with the owner's leave the other pairs in sight. </summary>
    private void Mark(Sent sent, bool urgent)
    {
        foreach (var state in outs.Values)
        {
            if (!Concerns(state, sent))
                continue;

            state.Dirty = true;
            state.Urgent |= urgent;
        }
    }

    private static bool Concerns(Out state, Sent sent) => sent.Target == state.Identity || sent.Watched;

    /// <summary> One round of writing: every box that is due, and last words to pairs no longer told. </summary>
    public async Task WriteAsync(CancellationToken cancel)
    {
        if (!Carried)
            return;

        var writes = new List<(Out State, byte[] Blob, string Token, bool Farewell, bool WasUrgent, bool HasHolds)>();
        lock (gate)
        {
            if (myIdentity.Length == 0 || deviceSecret.Length == 0)
                return;

            var now = ticks();
            shots.RemoveAll(s => now - s.At > (long)ShotKept.TotalMilliseconds);
            Refill(now);
            var low = tokens < 15;
            foreach (var state in outs.Values)
            {
                var touched = false;
                var holding = false;
                foreach (var hold in holds)
                {
                    if (!Concerns(state, hold))
                        continue;

                    holding = true;
                    touched |= hold.Target == state.Identity;
                }

                foreach (var shot in shots)
                    touched |= shot.Target == state.Identity;

                // Something new goes soon, a drag a little later, a watcher's box later still; a hold that goes on
                // is said again now and then. With little left to spend, everything waits twice as long.
                var gap = touched ? (state.Urgent ? NewGap : DragGap) : (state.Urgent ? WatcherGap : WatcherDragGap);
                var wait = (long)gap.TotalMilliseconds * (low ? 2 : 1);
                var since = now - state.WrittenAt;
                var due = (state.Dirty && since >= wait) || (holding && since >= (long)HoldEvery.TotalMilliseconds);
                if (!due || now - state.FailedAt < (long)RetryAfter.TotalMilliseconds || (tokens < 5 && !(touched && state.Urgent)))
                    continue;

                writes.Add((state, Seal(state, now), PairCrypto.WriteToken(deviceSecret, state.Address), false, state.Urgent, holding));
                state.Dirty = state.Urgent = false;
            }

            foreach (var state in farewells)
                writes.Add((state, Seal(state, now, nothing: true), PairCrypto.WriteToken(deviceSecret, state.Address), true, true, false));
            farewells.Clear();
        }

        foreach (var (state, blob, token, farewell, wasUrgent, hasHolds) in writes)
        {
            bool may;
            lock (gate)
                may = Take();

            var result = may ? await mailbox.PutAsync(MailKind.Live, state.Address, blob, token, cancel).ConfigureAwait(false) : PutResult.Unreachable;
            lock (gate)
            {
                if (result == PutResult.Stored)
                {
                    state.WrittenAt = ticks();
                    state.HadHolds = hasHolds;
                    state.FailedAt = LongAgo;
                }
                else if (!farewell)
                {
                    // Not there yet: what it was to say is still to be said, a little later.
                    state.Dirty = true;
                    state.Urgent |= wasUrgent;
                    if (may)
                        state.FailedAt = ticks();
                }
            }
        }
    }

    /// <summary> The box for one pair as it stands: what concerns them of the last pets and of the holds that go on. </summary>
    private byte[] Seal(Out state, long now, bool nothing = false)
    {
        Span<byte> plain = stackalloc byte[PairCrypto.LiveBytes];
        plain.Clear();
        BinaryPrimitives.WriteUInt64LittleEndian(plain, session);
        BinaryPrimitives.WriteInt64LittleEndian(plain[8..], wallClock());
        var count = 0;
        if (!nothing)
        {
            foreach (var list in (ReadOnlySpan<List<Sent>>)[shots, holds])
            {
                foreach (var sent in list)
                {
                    if (!Concerns(state, sent) || count >= MaxShots + MaxHolds)
                        continue;

                    var record = plain.Slice(HeaderBytes + count * RecordBytes, RecordBytes);
                    BinaryPrimitives.WriteUInt32LittleEndian(record, sent.Serial);
                    record[4] = (byte)sent.Kind;
                    record[5] = (byte)(sent.Right ? 1 : 0);
                    BinaryPrimitives.WriteUInt32LittleEndian(record[6..], sent.Target == state.Identity ? 0u : PairCrypto.TargetTag(state.Secret, sent.Target));
                    BinaryPrimitives.WriteUInt32LittleEndian(record[10..], sent.Place);
                    BinaryPrimitives.WriteInt16LittleEndian(record[14..], Short(sent.On.X, 100_000f));
                    BinaryPrimitives.WriteInt16LittleEndian(record[16..], Short(sent.On.Y, 100_000f));
                    record[18] = (byte)Math.Clamp((int)MathF.Round((float.IsFinite(sent.Strength) ? sent.Strength : 0f) * 255f), 0, 255);
                    record[19] = (byte)(sbyte)Math.Clamp((int)MathF.Round((float.IsFinite(sent.Way.X) ? sent.Way.X : 0f) * 127f), -127, 127);
                    record[20] = (byte)(sbyte)Math.Clamp((int)MathF.Round((float.IsFinite(sent.Way.Y) ? sent.Way.Y : 0f) * 127f), -127, 127);
                    BinaryPrimitives.WriteInt16LittleEndian(record[21..], Short(sent.Pull.X, 10_000f));
                    BinaryPrimitives.WriteInt16LittleEndian(record[23..], Short(sent.Pull.Y, 10_000f));
                    BinaryPrimitives.WriteInt16LittleEndian(record[25..], Short(sent.Pull.Z, 10_000f));
                    BinaryPrimitives.WriteUInt16LittleEndian(record[27..], (ushort)Math.Clamp(now - sent.At, 0, ushort.MaxValue));

                    // The last byte was left empty by plugins from before pets, which so say "as many strokes as a pet usually has".
                    record[29] = (byte)Math.Clamp(sent.Strokes, 0, byte.MaxValue);
                    count++;
                }
            }
        }

        plain[16] = (byte)count;
        return PairCrypto.SealLive(state.Secret, myIdentity, state.Address, plain);
    }

    private static short Short(float value, float perUnit)
        => float.IsFinite(value) ? (short)Math.Clamp((int)MathF.Round(value * perUnit), short.MinValue, short.MaxValue) : (short)0;

    // ---- what the pairs' hands do ----

    /// <summary>
    /// One question to the mailbox about the live boxes of the pairs heard, held until one of them is written. It
    /// asks again at once only after news or an answer that was held a while; a mailbox that answers quickly with
    /// nothing is asked only now and then, and one that does not answer is left alone for a moment.
    /// </summary>
    public async Task ReadAsync(CancellationToken cancel)
    {
        if (!Carried)
            return;

        var asked = new List<(string Identity, In State)>();
        var addresses = new List<string>();
        var have = new Dictionary<string, string>(StringComparer.Ordinal);
        long began;
        lock (gate)
        {
            began = ticks();
            if (myIdentity.Length == 0 || ins.Count == 0 || began < nextReadAt)
                return;

            Refill(began);
            if (!Take())
                return;

            foreach (var (identity, state) in ins)
            {
                asked.Add((identity, state));
                addresses.Add(state.Address);
                if (state.Tag != null)
                    have[state.Address] = state.Tag;
            }
        }

        var read = await mailbox.ReadAsync(MailKind.Live, addresses, have, cancel, HoldFor).ConfigureAwait(false);
        lock (gate)
        {
            var now = ticks();
            if (read == null)
            {
                readFailures++;
                nextReadAt = now + (long)(readFailures == 1 ? RetryAfter : RetryLater).TotalMilliseconds;
                return;
            }

            readFailures = 0;
            var news = false;
            foreach (var (identity, state) in asked)
            {
                // Forgotten or made anew while the question was out: the answer is for a state that is gone.
                if (!ins.TryGetValue(identity, out var current) || !ReferenceEquals(current, state) || read.Same.Contains(state.Address))
                    continue;

                if (!read.Found.TryGetValue(state.Address, out var box))
                {
                    // Their box ran out: whatever it said went on has stopped.
                    state.Tag = null;
                    news |= End(identity, state);
                    continue;
                }

                state.Tag = box.Tag;
                news = true;
                var age = read.Ages.TryGetValue(state.Address, out var known) ? known : int.MaxValue;
                if (PairCrypto.TryOpenLive(state.Secret, identity, state.Address, box.Data, out var content))
                    Accept(identity, state, content, age, now);
            }

            nextReadAt = now + (long)(news || now - began >= (long)AskEvery.TotalMilliseconds ? Gather : AskEvery).TotalMilliseconds;
        }
    }

    /// <summary>
    /// Takes in one box of a pair's. Only what is new is played, and only while it is fresh by the mailbox's own
    /// clock: a box from an earlier session, an old box played back, or one read late shows no pet that is over, and
    /// at worst a hold for a moment.
    /// </summary>
    private void Accept(string from, In state, ReadOnlySpan<byte> content, int age, long now)
    {
        if (content.Length < HeaderBytes)
            return;

        var theirSession = BinaryPrimitives.ReadUInt64LittleEndian(content);
        var theirTime = BinaryPrimitives.ReadInt64LittleEndian(content[8..]);
        int count = content[16];
        if (Math.Abs(theirTime - wallClock()) > (long)ClockSlack.TotalMilliseconds || HeaderBytes + count * RecordBytes > content.Length)
            return;

        var first = !state.Known || state.Session != theirSession;
        if (first)
        {
            // A plugin started anew counts from one again: nothing of before is carried over.
            End(from, state);
            (state.Known, state.Session, state.Highest) = (true, theirSession, 0);
        }

        var highest = state.Highest;
        var stillHeld = new HashSet<uint>();
        var longest = 0;
        for (var i = 0; i < count; i++)
        {
            // The oldest of the pets that are to be played: the others are timed from it.
            var record = content.Slice(HeaderBytes + i * RecordBytes, RecordBytes);
            var before = BinaryPrimitives.ReadUInt16LittleEndian(record[27..]);
            if (record[4] != (byte)ActKind.Hold && BinaryPrimitives.ReadUInt32LittleEndian(record) > state.Highest && (long)age + before <= (long)Fresh.TotalMilliseconds)
                longest = Math.Max(longest, before);
        }

        for (var i = 0; i < count; i++)
        {
            var record = content.Slice(HeaderBytes + i * RecordBytes, RecordBytes);
            var serial = BinaryPrimitives.ReadUInt32LittleEndian(record);
            if (record[4] > (byte)ActKind.Hold)
                continue;

            // A slap from a plugin from before slapping was taken out is played as a pet, of as many strokes as one usually has.
            var kind = ActKinds.Played((ActKind)record[4]);
            var tag = BinaryPrimitives.ReadUInt32LittleEndian(record[6..]);
            var before = BinaryPrimitives.ReadUInt16LittleEndian(record[27..]);
            var target = tag == 0 ? myIdentity : Named(state, tag);
            var act = new LiveIn(from, unchecked((int)serial), record[5] == 1, kind, target, BinaryPrimitives.ReadUInt32LittleEndian(record[10..]),
                new Vector2(BinaryPrimitives.ReadInt16LittleEndian(record[14..]) / 100_000f, BinaryPrimitives.ReadInt16LittleEndian(record[16..]) / 100_000f),
                record[18] / 255f, new Vector2((sbyte)record[19] / 127f, (sbyte)record[20] / 127f),
                new Vector3(BinaryPrimitives.ReadInt16LittleEndian(record[21..]) / 10_000f, BinaryPrimitives.ReadInt16LittleEndian(record[23..]) / 10_000f, BinaryPrimitives.ReadInt16LittleEndian(record[25..]) / 10_000f),
                false, kind == ActKind.Tap ? record[29] : 0);

            if (kind == ActKind.Hold)
            {
                // One already going goes on; a new one only from a box written just now.
                stillHeld.Add(serial);
                var known = state.Holds.TryGetValue(serial, out var had);
                if (target.Length == 0 || (!known && age > (long)HoldFresh.TotalMilliseconds))
                    continue;

                state.Holds[serial] = (now, act);
                if (!known || had.Last != act)
                    ready.Add(act);
                continue;
            }

            if (serial <= state.Highest)
                continue;

            highest = Math.Max(highest, serial);

            // Not what is over by the mailbox's clock, and not on somebody who is not to be found. A pet in the
            // first box seen of a session is played like any other, as long as it is fresh.
            if (target.Length == 0 || (long)age + before > (long)Fresh.TotalMilliseconds)
                continue;

            // Several in one box keep the time there was between them.
            pending.Add((now + (longest - before), act));
        }

        state.Highest = highest;

        // A hold the newer box no longer has is over.
        List<uint>? over = null;
        foreach (var serial in state.Holds.Keys)
        {
            if (!stillHeld.Contains(serial))
                (over ??= []).Add(serial);
        }

        foreach (var serial in over ?? [])
        {
            ready.Add(state.Holds[serial].Last with { Ended = true });
            state.Holds.Remove(serial);
        }
    }

    /// <summary> Who a box means by a few bytes: one of those in sight, or nobody. </summary>
    private string Named(In state, uint tag)
    {
        foreach (var identity in around)
        {
            if (identity != myIdentity && PairCrypto.TargetTag(state.Secret, identity) == tag)
                return identity;
        }

        return string.Empty;
    }

    /// <summary> Everything a pair was holding is over. True when there was anything. </summary>
    private bool End(string from, In state)
    {
        var any = state.Holds.Count > 0;
        foreach (var (_, hold) in state.Holds)
            ready.Add(hold.Last with { Ended = true });
        state.Holds.Clear();
        pending.RemoveAll(p => p.Act.From == from);
        return any;
    }

    private void EndAll()
    {
        foreach (var (identity, state) in ins)
            End(identity, state);
    }

    /// <summary>
    /// What came in and is due: pets to play, holds that began or changed, and holds that are over, which
    /// includes any nothing was heard of for a while. Call often; it is cheap when nothing is there.
    /// </summary>
    public void Take(List<LiveIn> into)
    {
        lock (gate)
        {
            var now = ticks();
            foreach (var (_, state) in ins)
            {
                List<uint>? silent = null;
                foreach (var (serial, hold) in state.Holds)
                {
                    if (now - hold.SeenAt > (long)HoldGone.TotalMilliseconds)
                        (silent ??= []).Add(serial);
                }

                foreach (var serial in silent ?? [])
                {
                    ready.Add(state.Holds[serial].Last with { Ended = true });
                    state.Holds.Remove(serial);
                }
            }

            into.AddRange(ready);
            ready.Clear();
            for (var i = 0; i < pending.Count;)
            {
                if (pending[i].Due > now)
                {
                    i++;
                    continue;
                }

                into.Add(pending[i].Act);
                pending.RemoveAt(i);
            }
        }
    }

    /// <summary> True while a hold of this pair's goes on, by the boxes read so far. </summary>
    public bool Holding(string from, int serial)
    {
        lock (gate)
            return ins.TryGetValue(from, out var state) && state.Holds.ContainsKey(unchecked((uint)serial));
    }

    // ---- the budget ----

    private void Refill(long now)
    {
        if (budgetAt != LongAgo)
            tokens = Math.Min(BudgetMost, tokens + (now - budgetAt) * (BudgetASecond / 1000.0));
        budgetAt = now;
    }

    private bool Take()
    {
        Refill(ticks());
        if (tokens < 1)
            return false;

        tokens -= 1;
        return true;
    }

    /// <summary> How many requests may still be made at once. For the tests. </summary>
    internal double Budget
    {
        get
        {
            lock (gate)
            {
                Refill(ticks());
                return tokens;
            }
        }
    }
}
