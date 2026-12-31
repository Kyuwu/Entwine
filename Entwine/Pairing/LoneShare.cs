using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Entwine.Deform;

namespace Entwine.Pairing;

/// <summary> What a pair in sight plays alone right now, whole and read. </summary>
/// <param name="Everyday"> From somebody of whom nothing for adults is shown, whatever the user has on. </param>
internal sealed record LoneHeard(AnimPal Pal, ushort Number, LoneParcel Parcel, AnimBeat Beat, bool MayWalk = false, bool Everyday = false);

/// <summary> What two pairs in sight play together, as both of them say. It is played at the Host's spot, and the Guest is only drawn there.
/// "HostPart" is the host's movement, 0 or 1. "Off" is how far the host was moved by hand. </summary>
internal sealed record DuoHeard(AnimPal Host, AnimPal Guest, uint Couple, int HostPart, AnimParcel Parcel, AnimBeat Beat, LineUpOffset Apart, bool MayWalk = false, LineUpOffset Off = default);

/// <summary> The seam between what goes over the mailbox and what is laid on bodies, for what somebody plays alone. On the game's main thread. </summary>
internal interface ILonePairs
{
    /// <summary> There is a pair in sight who would see it. </summary>
    bool AnySees { get; }

    /// <summary> The same for one that is for adults or not: a stranger who is only near gets none for adults (stage Everyone). </summary>
    bool AnySeesOf(bool adult) => AnySees;

    /// <summary> Every frame: what the user plays alone that their pairs may see, how far it is and how fast it goes; null for nothing. </summary>
    void Plays(LoneParcel? parcel, double clock, float speed);

    /// <summary> What the user plays goes on while they walk, and so it does for whoever sees it. </summary>
    bool MayWalk { set; }

    /// <summary> There is a pair in sight, other than this one, who would see what the user plays with them. </summary>
    bool AnySeesWith(string partner);

    /// <summary> In place of <see cref="Plays"/>, every frame: what the user plays with a pair, which the others may see. The number is the one the two have for it. </summary>
    void PlaysWith(string partner, ushort number, AnimParcel parcel, bool second, bool here, in LineUpOffset apart, double clock, float speed, in LineUpOffset host = default);

    /// <summary> What the pairs in sight play alone. </summary>
    IReadOnlyCollection<LoneHeard> Heard { get; }

    /// <summary> What two of them play together: only where both say so, as each only ever speaks for their own body. </summary>
    IReadOnlyCollection<DuoHeard> HeardOfTwo { get; }

    /// <summary> Two pairs in sight still say that they are in this one, if not the same of it yet, as when they change parts. </summary>
    bool StillOn(uint couple);
}

/// <summary> Sends what the user plays alone to every pair in sight, and shows what they play here, each only on their own body.
/// It is over once the live box no longer says it. What two play goes the same way, and shows only to who hears it of both. </summary>
internal sealed class LoneShare(Func<long>? ticks = null) : ILonePairs
{
    /// <summary> Whoever clicks through dances sends the one they stay with: it goes out once it has been on for so long. And the least time between two looks for a pair's. </summary>
    public static TimeSpan StaysFor { get; set; } = TimeSpan.FromSeconds(0.7);
    public static TimeSpan FetchEvery { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary> After a try the mailbox did not take, the next one waits this long: it asks for that itself when it is busy. </summary>
    public static TimeSpan RetryEvery { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary> Nothing heard of a pair for this long: it is over on this screen. </summary>
    public static TimeSpan Silent { get; set; } = TimeSpan.FromSeconds(9);

    /// <summary> So many pairs get it, and so many are heard, the nearest first; so often a pair's is looked for, and so often a box of the user's is tried. </summary>
    private const int MostPairs = 8, MostTries = 5, MostPuts = 24;

    /// <summary> How the two are set apart is told no more often than this, in milliseconds. </summary>
    private const long ApartEvery = 1000;

    private sealed class Peer
    {
        public AnimPal Pal;
        public PairLink Link = null!;
        public byte[] Secret = [];
        public bool Sees, SeesTwo, SeesLong;

        /// <summary> A light pair with whom nothing for adults goes either way. </summary>
        public bool Everyday;
        public long LaidAt;

        // To them: what lies in their boxes, in how many there may be something, and what is said of it.
        public IShownParcel? Laid;
        public int Full, Failed;
        public IShownParcel? FailedAt;

        /// <summary> How many boxes of that one the mailbox took before it failed: the next try goes on from there. </summary>
        public int Stored;
        public long TriedAt;
        public bool Puts;
        public LoneSaid? Told;
        public long ToldAt;

        // From them.
        public LoneSaid? Said;
        public long HeardAt, FetchedAt = long.MinValue / 2;
        public bool Reads;
        public int Tries;
        public uint GotMark;
        public IShownParcel? Got;
    }

    private readonly Func<long> ticks = ticks ?? (() => Environment.TickCount64);
    private readonly object gate = new();
    private readonly Dictionary<string, Peer> peers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, LoneHeard> heard = new(StringComparer.Ordinal);
    private string me = string.Empty;
    private byte[] device = [];
    private readonly List<DuoHeard> heardOfTwo = new();

    /// <summary> What two play whose halves are both here, opened; null for what cannot be. </summary>
    private readonly Dictionary<(uint Couple, uint Here, uint Comes), AnimParcel?> opened = new();
    private bool opens;
    private IShownParcel? plays;

    /// <summary> What is said of it when it is played with somebody, and who that is: they have it from the user already. </summary>
    private DuoSaid? duo;
    private string partner = string.Empty;
    private ushort duoNumber;
    private ushort number;
    private long since;
    private AnimBeat beat;

    public bool AnySeesOf(bool adult)
    {
        lock (gate)
            return peers.Values.Any(peer => peer.Sees && !(adult && peer.Everyday));
    }

    public bool AnySees
    {
        get
        {
            lock (gate)
                return peers.Values.Any(static peer => peer.Sees);
        }
    }

    private bool mayWalk;
    public bool MayWalk
    {
        set
        {
            lock (gate)
                mayWalk = value;
        }
    }

    public bool AnySeesWith(string with)
    {
        lock (gate)
            return peers.TryGetValue(with, out _) && peers.Any(peer => peer.Key != with && peer.Value is { Sees: true, SeesTwo: true });
    }

    /// <summary> What the user has the pairs see is played with one of them. </summary>
    public bool WithSomebody
    {
        get
        {
            lock (gate)
                return plays != null && duo != null;
        }
    }

    /// <summary> What the user plays with somebody takes more boxes than this one's Entwine reads. With the gate held. </summary>
    private bool TooLong(Peer peer) => duo != null && !peer.SeesLong && plays is { Boxes: > CoupleParcel.UsualBoxes };

    /// <summary> The same for whoever asks from outside. </summary>
    public bool TooLongFor(string identity)
    {
        lock (gate)
            return peers.TryGetValue(identity, out var peer) && TooLong(peer);
    }

    /// <summary> This one gets what the user plays now. With the gate held. </summary>
    private bool Gets(string identity, Peer peer) => peer.Sees && (duo == null || peer.SeesTwo && identity != partner && !TooLong(peer)) && !(peer.Everyday && plays is not LoneParcel { Adult: false });

    public IReadOnlyCollection<LoneHeard> Heard => heard.Values;
    public IReadOnlyCollection<DuoHeard> HeardOfTwo => heardOfTwo;

    public bool StillOn(uint couple)
    {
        lock (gate)
            return peers.Values.Count(peer => peer is { Sees: true, Everyday: false, Said.Duo: { } two } && two.Couple == couple) > 1;
    }

    /// <summary> Everybody who was a pair in sight and still has something to be told or taken away. </summary>
    public List<string> Known
    {
        get
        {
            lock (gate)
                return [.. peers.Keys];
        }
    }

    /// <summary> This pair is one of those who get it now. </summary>
    public bool Has(string identity)
    {
        lock (gate)
            return peers.TryGetValue(identity, out var peer) && peer.Sees;
    }

    /// <summary> Every look around: who the user is, and which of their pairs in sight know of this, the nearest first.
    /// "two": those who also know of what two play together, "longs": also of a long one. "everyday": those with whom nothing for adults goes either way. </summary>
    public void See(string identity, byte[] key, IReadOnlyList<(AnimPal Pal, PairLink Link)> pals, IReadOnlySet<string>? two = null, IReadOnlySet<string>? everyday = null, IReadOnlySet<string>? longs = null)
    {
        lock (gate)
        {
            if (identity != me)
            {
                foreach (var peer in peers.Values)
                    Leaves(peer);
                peers.Clear();
                heard.Clear();
                heardOfTwo.Clear();
                (plays, number, duo, partner) = (null, 0, null, string.Empty);
            }

            (me, device) = (identity, key);
            foreach (var peer in peers.Values)
                peer.Sees = false;
            foreach (var (pal, link) in pals.Take(MostPairs))
            {
                if (link.SecretBytes() is not { } secret)
                    continue;
                if (peers.TryGetValue(pal.Identity, out var peer) && peer.Link.Secret != link.Secret)
                {
                    Leaves(peer);
                    peer = null;
                }

                if (peer == null)
                    peers[pal.Identity] = peer = new Peer { Full = left.Takes(secret, me) };
                (peer.Pal, peer.Link, peer.Secret, peer.Sees, peer.SeesTwo, peer.Everyday) = (pal, link, secret, true, two?.Contains(pal.Identity) == true, everyday?.Contains(pal.Identity) == true);
                peer.SeesLong = longs?.Contains(pal.Identity) == true;
            }

            foreach (var gone in peers.Where(static p => p.Value is { Sees: false, Full: 0, Puts: false, Told: null }).Select(static p => p.Key).ToArray())
                peers.Remove(gone);
        }
    }

    public void Plays(LoneParcel? parcel, double clock, float speed)
    {
        lock (gate)
        {
            (duo, partner) = (null, string.Empty);
            Now(parcel, clock, speed);
        }
    }

    public void PlaysWith(string with, ushort theirNumber, AnimParcel parcel, bool second, bool here, in LineUpOffset apart, double clock, float speed, in LineUpOffset host = default)
    {
        lock (gate)
        {
            // Without what the two share there is nothing that would bring them together for whoever watches.
            if (!peers.TryGetValue(with, out var other) || other.Secret.Length == 0)
            {
                (duo, partner) = (null, string.Empty);
                Now(null, clock, speed);
                return;
            }

            // Locked once for all who get it.
            var same = duo is { } was && partner == with && duoNumber == theirNumber && was.Here == here && plays is CoupleParcel { Of: { } of } && ReferenceEquals(of, parcel);
            var couple = same ? duo!.Value.Couple : PairCrypto.AnimCouple(other.Secret, theirNumber, parcel.Bytes);
            var locked = same ? plays : CoupleParcel.Make(parcel, other.Secret, theirNumber, here, couple);
            (duo, partner, duoNumber) = (new DuoSaid(couple, second, here, apart, host), with, theirNumber);
            Now(locked, clock, speed);
        }
    }

    /// <summary> With the gate held. </summary>
    private void Now(IShownParcel? parcel, double clock, float speed)
    {
        if (!ReferenceEquals(parcel, plays))
        {
            (plays, since) = (parcel, ticks());

            // 0 is none.
            if (parcel != null)
                number = number == ushort.MaxValue ? (ushort)1 : (ushort)(number + 1);
        }

        beat = new AnimBeat(ticks(), clock, speed);
    }

    /// <summary> What this pair's live box is to say of it; null for nothing. <paramref name="news"/>: at once, not with the next one. </summary>
    public LoneSaid? Says(string identity, out bool news)
    {
        lock (gate)
        {
            news = false;
            if (!peers.TryGetValue(identity, out var peer))
                return null;

            LoneSaid? said = plays != null && Gets(identity, peer) && ReferenceEquals(peer.Laid, plays) ? new LoneSaid(number, (byte)plays.Boxes, plays.Mark, beat, duo, mayWalk) : null;
            // An arrow of Adjust that is held would be a box for each step: that goes out once a second, and from the one who is watched for it.
            var (duoNow, duoTold) = (said?.Duo, peer.Told?.Duo);
            var moved = duoNow is { Here: true } a && duoTold is { } b && (a.Apart != b.Apart || a.Host != b.Host) && ticks() - peer.ToldAt >= ApartEvery;
            news = said?.Number != peer.Told?.Number || moved || (duoNow is { } c ? c with { Apart = default, Host = default } : null) != (duoTold is { } d ? d with { Apart = default, Host = default } : (DuoSaid?)null) || said?.MayWalk != peer.Told?.MayWalk || said is { } next && peer.Told is { } last && (MathF.Abs(next.Beat.Speed - last.Beat.Speed) > 0.05f
                || Math.Abs(last.Beat.Where(ticks()) - beat.Where(ticks())) > 0.5);
            if (news || said == null)
                (peer.Told, peer.ToldAt) = (said, ticks());
            return said;
        }
    }

    /// <summary> What the user plays alone lies there for this pair. </summary>
    public bool Goes(string identity)
    {
        lock (gate)
            return plays != null && peers.TryGetValue(identity, out var peer) && Gets(identity, peer) && ReferenceEquals(peer.Laid, plays);
    }

    /// <summary> A newer live box of a pair's was read: what it says of this, null for nothing. </summary>
    public void Hear(string from, in LoneSaid? said)
    {
        lock (gate)
        {
            if (!peers.TryGetValue(from, out var peer) || !peer.Sees)
                return;

            if (said?.Mark != peer.Said?.Mark)
                peer.Tries = 0;
            (peer.Said, peer.HeardAt) = (said, ticks());
        }
    }

    /// <summary> Every frame: what is heard of whom, after all that was read. </summary>
    public void Step()
    {
        lock (gate)
        {
            var now = ticks();
            heard.Clear();
            heardOfTwo.Clear();
            foreach (var (identity, peer) in peers)
            {
                if (peer.Said != null && (!peer.Sees || now - peer.HeardAt > (long)Silent.TotalMilliseconds))
                    peer.Said = null;
                if (peer.Said == null)
                    (peer.Got, peer.GotMark) = (null, 0);
                if (peer is { Said: { Duo: null } said, Got: LoneParcel parcel } && peer.GotMark == said.Mark && !(peer.Everyday && parcel.Adult))
                    heard[identity] = new LoneHeard(peer.Pal, said.Number, parcel, said.Beat, said.MayWalk, peer.Everyday);
            }

            // From the one where it is played, so each two once.
            foreach (var host in peers.Values)
            {
                if (host is { Sees: true, Everyday: false, Said: { Duo: { Here: true } two } told } && OtherOf(host) is { } guest && ReferenceEquals(OtherOf(guest), host) && Whole(host) is { } half && Whole(guest) is { } rest
                    && opened.TryGetValue((two.Couple, half.Mark, rest.Mark), out var open) && open is { } both)
                    heardOfTwo.Add(new DuoHeard(host.Pal, guest.Pal, two.Couple, two.Second ? 1 : 0, both, told.Beat, two.Apart, told.MayWalk && guest.Said is { MayWalk: true }, two.Host));
            }

            foreach (var key in opened.Keys)
            {
                if (!peers.Values.Any(peer => peer.Said?.Duo?.Couple == key.Couple))
                    opened.Remove(key);
            }
        }
    }

    private static CoupleParcel? Whole(Peer peer) => peer is { Said: { } said, Got: CoupleParcel parcel } && peer.GotMark == said.Mark ? parcel : null;

    /// <summary> Who says of themself that they play with this one: the same couple, the other movement, and one of the two is where it is played. Null for nobody, and where more than one
    /// does, as then one of them is lying. With the gate held. </summary>
    private Peer? OtherOf(Peer peer)
    {
        if (peer.Said is not { Duo: { } mine })
            return null;

        Peer? found = null;
        foreach (var other in peers.Values)
        {
            if (ReferenceEquals(other, peer) || other is not { Sees: true, Everyday: false, Said.Duo: { } theirs } || theirs.Couple != mine.Couple || theirs.Second == mine.Second || theirs.Here == mine.Here)
                continue;
            if (found != null)
                return null;
            found = other;
        }

        return found;
    }

    // ---- with the mailbox, off the game's thread ----

    /// <summary> One round: what is new goes into the boxes of whoever sees it, what is over is taken out, and what pairs say they have there is read. One pair at a time. </summary>
    public async Task RoundAsync(IMailbox mailbox, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        await EmptyAsync(left, mailbox, false, cancel).ConfigureAwait(false);
        while (NextPut() is { } put)
            await PutAsync(mailbox, put.Peer, put.Parcel, put.Clears, put.Mine, put.Device, cancel).ConfigureAwait(false);
        while (NextRead() is { } read)
            await ReadAsync(mailbox, read.Peer, read.Said, cancel).ConfigureAwait(false);
        OpenTwo();
    }

    private (Peer Peer, IShownParcel? Parcel, int Clears, string Mine, byte[] Device)? NextPut()
    {
        lock (gate)
        {
            if (me.Length == 0 || device.Length == 0)
                return null;

            var stays = plays != null && ticks() - since >= (long)StaysFor.TotalMilliseconds;
            foreach (var (identity, peer) in peers)
            {
                var gets = Gets(identity, peer);
                var wants = stays && gets ? plays : null;

                // A light pair's boxes are brief ones: what goes on for longer is laid there again.
                var due = peer.Link.Light && wants != null && ticks() - peer.LaidAt >= (long)PairSync.LightEvery.TotalMilliseconds;
                if (peer.Puts || ReferenceEquals(peer.Laid, wants) && !due && (wants != null || peer.Full == 0) || peer.Failed > 0 && ReferenceEquals(peer.FailedAt, wants)
                    && (peer.Failed >= MostPuts || ticks() - peer.TriedAt < (long)RetryEvery.TotalMilliseconds))
                    continue;

                // The one before stays there until the next one is known: whoever clicks on would else have the boxes emptied in between.
                if (wants == null && plays != null && gets)
                    continue;
                peer.Puts = true;
                return (peer, wants, peer.Full, me, device);
            }

            return null;
        }
    }

    private async Task PutAsync(IMailbox mailbox, Peer peer, IShownParcel? parcel, int clears, string mine, byte[] key, CancellationToken cancel)
    {
        var (boxes, bytes) = (parcel?.Boxes ?? 0, parcel?.Bytes ?? []);
        var (fine, never) = (true, false);
        var stored = 0;
        try
        {
            lock (gate)
            {
                stored = peer.Failed > 0 && ReferenceEquals(peer.FailedAt, parcel) ? peer.Stored : 0;
                (peer.Laid, peer.Full) = (ReferenceEquals(peer.Laid, parcel) ? parcel : null, Math.Max(boxes, clears));
            }

            for (var i = stored; fine && i < Math.Max(boxes, clears); i++)
            {
                var address = PairCrypto.AnimAddress(peer.Secret, mine, LoneParcel.Slot(i));
                var from = i * AnimParcel.BoxBytes;
                var piece = i < boxes ? bytes.AsSpan(from, Math.Min(AnimParcel.BoxBytes, bytes.Length - from)).ToArray() : [];
                var put = await mailbox.PutAsync(peer.Link.Light ? MailKind.Brief : MailKind.Box, address, PairCrypto.SealAnim(peer.Secret, mine, address, piece), PairCrypto.WriteToken(key, address), cancel).ConfigureAwait(false);
                (fine, never) = (put == PutResult.Stored, put is PutResult.NotYours or PutResult.Refused);
                stored = fine ? i + 1 : stored;
            }
        }
        finally
        {
            lock (gate)
            {
                (peer.Puts, peer.Stored) = (false, fine ? 0 : stored);
                if (fine)
                    (peer.Laid, peer.LaidAt, peer.Full, peer.Failed, peer.FailedAt) = (parcel, ticks(), boxes, 0, null);
                else
                    (peer.Failed, peer.FailedAt, peer.TriedAt) = (never ? MostPuts : ReferenceEquals(peer.FailedAt, parcel) ? peer.Failed + 1 : 1, parcel, ticks());
            }
        }
    }

    private (Peer Peer, LoneSaid Said)? NextRead()
    {
        lock (gate)
        {
            var now = ticks();
            foreach (var peer in peers.Values)
            {
                if (peer.Reads || peer.Said is not { } said || peer.GotMark == said.Mark || peer.Tries >= MostTries || now - peer.FetchedAt < (long)FetchEvery.TotalMilliseconds)
                    continue;

                // What two play is only looked for once both say so.
                if (said.Duo != null && OtherOf(peer) == null)
                    continue;

                (peer.Reads, peer.FetchedAt, peer.Tries) = (true, now, peer.Tries + 1);
                return (peer, said);
            }

            return null;
        }
    }

    /// <summary> Where the halves of two are both here, what they play is opened: once, and off the game's thread, as it goes through whole movements. </summary>
    private void OpenTwo()
    {
        lock (gate)
        {
            if (opens)
                return;
            opens = true;
        }

        try
        {
            while (NextOpen() is { } next)
            {
                AnimParcel? parcel = null;
                try
                {
                    parcel = CoupleParcel.Open(next.Here, next.Comes, next.Couple);
                }
                catch (Exception e)
                {
                    PairLog.Fault("what two pairs play could not be read", e);
                }

                lock (gate)
                    opened[(next.Couple, next.Here.Mark, next.Comes.Mark)] = parcel;
            }
        }
        finally
        {
            lock (gate)
                opens = false;
        }
    }

    private (uint Couple, CoupleParcel Here, CoupleParcel Comes)? NextOpen()
    {
        lock (gate)
        {
            foreach (var host in peers.Values)
            {
                if (host is { Sees: true, Said.Duo: { Here: true } two } && OtherOf(host) is { } guest && ReferenceEquals(OtherOf(guest), host) && Whole(host) is { } here && Whole(guest) is { } comes && !opened.ContainsKey((two.Couple, here.Mark, comes.Mark)))
                    return (two.Couple, here, comes);
            }

            return null;
        }
    }

    private async Task ReadAsync(IMailbox mailbox, Peer peer, LoneSaid said, CancellationToken cancel)
    {
        IShownParcel? parcel = null;
        var whole = false;
        try
        {
            var addresses = new string[said.Boxes];
            for (var i = 0; i < addresses.Length; i++)
                addresses[i] = PairCrypto.AnimAddress(peer.Secret, peer.Pal.Identity, LoneParcel.Slot(i));

            var read = await mailbox.ReadAsync(MailKind.Box, addresses, null, cancel).ConfigureAwait(false);
            var bytes = new List<byte>(said.Boxes * AnimParcel.BoxBytes);
            foreach (var address in addresses)
            {
                if (read == null)
                {
                    // No answer says nothing of the box: that was no try.
                    lock (gate)
                        peer.Tries = Math.Max(peer.Tries - 1, 0);
                    return;
                }

                if (!read.Found.TryGetValue(address, out var box) || !PairCrypto.TryOpenAnim(peer.Secret, peer.Pal.Identity, address, box.Data, out var piece))
                    return;
                bytes.AddRange(piece);
            }

            // Pieces of two different ones, while the next is being put there, are none yet.
            var all = bytes.ToArray();
            if (AnimParcel.MarkOf(all) != said.Mark)
                return;
            whole = true;
            parcel = said.Duo != null ? CoupleParcel.Read(all) : LoneParcel.Read(all);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Whatever goes wrong in reading what somebody else sent, it is no animation.
            PairLog.Fault("what a pair plays alone could not be read", e);
        }
        finally
        {
            lock (gate)
            {
                peer.Reads = false;

                // One that is none is not asked for again: it stays that.
                if (whole)
                    (peer.Got, peer.GotMark) = (parcel, said.Mark);
            }
        }
    }

    /// <summary> Boxes of the user's that something still lies in and that no pair here answers for any more: another character logged in, or a pair is gone. All in one mailbox. </summary>
    internal sealed class LoneRest
    {
        internal sealed class Boxes
        {
            public byte[] Secret = [], Device = [];
            public string Mine = string.Empty;
            public int From, Full, Tries;
            public long TriedAt;
            public bool Busy, Light;
        }

        internal readonly List<Boxes> All = new();

        /// <summary> The same pair is there again: their boxes are looked after there from now on. How many there may be something in. </summary>
        internal int Takes(byte[] secret, string mine)
        {
            var full = 0;
            foreach (var one in All)
                full = one.Mine == mine && one.Secret.AsSpan().SequenceEqual(secret) ? Math.Max(full, one.Full) : full;
            All.RemoveAll(one => one.Mine == mine && one.Secret.AsSpan().SequenceEqual(secret));
            return full;
        }
    }

    private LoneRest left = new();

    /// <summary> With the gate held. </summary>
    private void Leaves(Peer peer)
    {
        if (peer.Full > 0 && me.Length > 0 && device.Length > 0)
            left.All.Add(new LoneRest.Boxes { Secret = peer.Secret, Mine = me, Device = device, Full = peer.Full, Light = peer.Link.Light });
    }

    /// <summary> This mailbox is left: what still has to be emptied in it, for whoever does the last of it there. The next one begins with nothing. </summary>
    public LoneRest HandOver()
    {
        lock (gate)
        {
            var rest = left;
            left = new LoneRest();
            return rest;
        }
    }

    /// <summary> The last of it, as pairing goes off: tried a few times more, as long as there is time. </summary>
    public async Task FinishAsync(LoneRest rest, IMailbox mailbox, CancellationToken cancel)
    {
        for (var tries = 0; tries < 4; tries++)
        {
            await EmptyAsync(rest, mailbox, true, cancel).ConfigureAwait(false);
            lock (gate)
            {
                if (rest.All.Count == 0)
                    return;
            }

            await Task.Delay(1500, cancel).ConfigureAwait(false);
        }
    }

    /// <summary> Whatever nobody is to have any more is taken out of its boxes. One the mailbox did not take now is kept for the next time. </summary>
    private async Task EmptyAsync(LoneRest rest, IMailbox mailbox, bool last, CancellationToken cancel)
    {
        while (true)
        {
            LoneRest.Boxes? one;
            lock (gate)
            {
                rest.All.RemoveAll(static boxes => boxes.Tries >= MostPuts);
                one = rest.All.Find(boxes => !boxes.Busy && (last || boxes.Tries == 0 || ticks() - boxes.TriedAt >= (long)RetryEvery.TotalMilliseconds));
                if (one == null)
                    return;
                one.Busy = true;
            }

            var done = false;
            try
            {
                while (one.From < one.Full)
                {
                    var address = PairCrypto.AnimAddress(one.Secret, one.Mine, LoneParcel.Slot(one.From));
                    if (await mailbox.PutAsync(one.Light ? MailKind.Brief : MailKind.Box, address, PairCrypto.SealAnim(one.Secret, one.Mine, address, []), PairCrypto.WriteToken(one.Device, address), cancel).ConfigureAwait(false) == PutResult.Unreachable)
                        return;
                    one.From++;
                }

                done = true;
            }
            finally
            {
                lock (gate)
                {
                    (one.Busy, one.Tries, one.TriedAt) = (false, one.Tries + 1, ticks());
                    if (done)
                        rest.All.Remove(one);
                }
            }
        }
    }
}
