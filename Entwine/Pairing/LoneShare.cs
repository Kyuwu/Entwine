using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Entwine.Pairing;

/// <summary> What a pair in sight plays alone right now, whole and read. </summary>
internal sealed record LoneHeard(AnimPal Pal, ushort Number, LoneParcel Parcel, AnimBeat Beat);

/// <summary> The seam between what goes over the mailbox and what is laid on bodies, for what somebody plays alone. On the game's main thread. </summary>
internal interface ILonePairs
{
    /// <summary> There is a pair in sight who would see it. </summary>
    bool AnySees { get; }

    /// <summary> Every frame: what the user plays alone that their pairs may see, how far it is and how fast it goes; null for nothing. </summary>
    void Plays(LoneParcel? parcel, double clock, float speed);

    /// <summary> What the pairs in sight play alone. </summary>
    IReadOnlyCollection<LoneHeard> Heard { get; }
}

/// <summary>
/// What the user plays alone goes to every pair in sight, and what they play comes here. Nobody is asked, as it only ever moves the body of whoever plays it. The movement lies in boxes of its own for
/// each pair, and the live box says that it is there and how far it is: once that says nothing of it any more, it is over. Called on the game's thread, but for <see cref="RoundAsync"/>.
/// </summary>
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

    /// <summary> Its boxes lie behind those of an animation for two. </summary>
    private const int FirstBox = AnimParcel.MostBoxes;

    private sealed class Peer
    {
        public AnimPal Pal;
        public PairLink Link = null!;
        public byte[] Secret = [];
        public bool Sees;

        // To them: what lies in their boxes, in how many there may be something, and what is said of it.
        public LoneParcel? Laid;
        public int Full, Failed;
        public LoneParcel? FailedAt;
        public long TriedAt;
        public bool Puts;
        public LoneSaid? Told;

        // From them.
        public LoneSaid? Said;
        public long HeardAt, FetchedAt = long.MinValue / 2;
        public bool Reads;
        public int Tries;
        public uint GotMark;
        public LoneParcel? Got;
    }

    private readonly Func<long> ticks = ticks ?? (() => Environment.TickCount64);
    private readonly object gate = new();
    private readonly Dictionary<string, Peer> peers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, LoneHeard> heard = new(StringComparer.Ordinal);
    private string me = string.Empty;
    private byte[] device = [];
    private LoneParcel? plays;
    private ushort number;
    private long since;
    private AnimBeat beat;

    public bool AnySees
    {
        get
        {
            lock (gate)
                return peers.Values.Any(static peer => peer.Sees);
        }
    }

    public IReadOnlyCollection<LoneHeard> Heard => heard.Values;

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

    /// <summary> Every look around: who the user is, and which of their pairs in sight know of this, the nearest first. </summary>
    public void See(string identity, byte[] key, IReadOnlyList<(AnimPal Pal, PairLink Link)> pals)
    {
        lock (gate)
        {
            if (identity != me)
            {
                foreach (var peer in peers.Values)
                    Leaves(peer);
                peers.Clear();
                heard.Clear();
                (plays, number) = (null, 0);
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
                (peer.Pal, peer.Link, peer.Secret, peer.Sees) = (pal, link, secret, true);
            }

            foreach (var gone in peers.Where(static p => p.Value is { Sees: false, Full: 0, Puts: false, Told: null }).Select(static p => p.Key).ToArray())
                peers.Remove(gone);
        }
    }

    public void Plays(LoneParcel? parcel, double clock, float speed)
    {
        lock (gate)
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
    }

    /// <summary> What this pair's live box is to say of it; null for nothing. <paramref name="news"/>: at once, not with the next one. </summary>
    public LoneSaid? Says(string identity, out bool news)
    {
        lock (gate)
        {
            news = false;
            if (!peers.TryGetValue(identity, out var peer))
                return null;

            LoneSaid? said = plays != null && peer.Sees && ReferenceEquals(peer.Laid, plays) ? new LoneSaid(number, (byte)plays.Boxes, plays.Mark, beat) : null;
            news = said?.Number != peer.Told?.Number || said is { } next && peer.Told is { } last && (MathF.Abs(next.Beat.Speed - last.Beat.Speed) > 0.05f
                || Math.Abs(last.Beat.Where(ticks()) - beat.Where(ticks())) > 0.5);
            if (news || said == null)
                peer.Told = said;
            return said;
        }
    }

    /// <summary> What the user plays alone lies there for this pair. </summary>
    public bool Goes(string identity)
    {
        lock (gate)
            return plays != null && peers.TryGetValue(identity, out var peer) && peer.Sees && ReferenceEquals(peer.Laid, plays);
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
            foreach (var (identity, peer) in peers)
            {
                if (peer.Said != null && (!peer.Sees || now - peer.HeardAt > (long)Silent.TotalMilliseconds))
                    peer.Said = null;
                if (peer.Said == null)
                    (peer.Got, peer.GotMark) = (null, 0);
                if (peer is { Said: { } said, Got: { } parcel } && peer.GotMark == said.Mark)
                    heard[identity] = new LoneHeard(peer.Pal, said.Number, parcel, said.Beat);
            }
        }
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
    }

    private (Peer Peer, LoneParcel? Parcel, int Clears, string Mine, byte[] Device)? NextPut()
    {
        lock (gate)
        {
            if (me.Length == 0 || device.Length == 0)
                return null;

            var stays = plays != null && ticks() - since >= (long)StaysFor.TotalMilliseconds;
            foreach (var peer in peers.Values)
            {
                var wants = stays && peer.Sees ? plays : null;
                if (peer.Puts || ReferenceEquals(peer.Laid, wants) && (wants != null || peer.Full == 0) || peer.Failed > 0 && ReferenceEquals(peer.FailedAt, wants)
                    && (peer.Failed >= MostPuts || ticks() - peer.TriedAt < (long)RetryEvery.TotalMilliseconds))
                    continue;

                // The one before stays there until the next one is known: whoever clicks on would else have the boxes emptied in between.
                if (wants == null && plays != null && peer.Sees)
                    continue;
                peer.Puts = true;
                return (peer, wants, peer.Full, me, device);
            }

            return null;
        }
    }

    private async Task PutAsync(IMailbox mailbox, Peer peer, LoneParcel? parcel, int clears, string mine, byte[] key, CancellationToken cancel)
    {
        var (boxes, bytes) = (parcel?.Boxes ?? 0, parcel?.Bytes ?? []);
        var (fine, never) = (true, false);
        try
        {
            lock (gate)
                (peer.Laid, peer.Full) = (null, Math.Max(boxes, clears));
            for (var i = 0; fine && i < Math.Max(boxes, clears); i++)
            {
                var address = PairCrypto.AnimAddress(peer.Secret, mine, FirstBox + i);
                var from = i * AnimParcel.BoxBytes;
                var piece = i < boxes ? bytes.AsSpan(from, Math.Min(AnimParcel.BoxBytes, bytes.Length - from)).ToArray() : [];
                var put = await mailbox.PutAsync(MailKind.Box, address, PairCrypto.SealAnim(peer.Secret, mine, address, piece), PairCrypto.WriteToken(key, address), cancel).ConfigureAwait(false);
                (fine, never) = (put == PutResult.Stored, put is PutResult.NotYours or PutResult.Refused);
            }
        }
        finally
        {
            lock (gate)
            {
                peer.Puts = false;
                if (fine)
                    (peer.Laid, peer.Full, peer.Failed, peer.FailedAt) = (parcel, boxes, 0, null);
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

                (peer.Reads, peer.FetchedAt, peer.Tries) = (true, now, peer.Tries + 1);
                return (peer, said);
            }

            return null;
        }
    }

    private async Task ReadAsync(IMailbox mailbox, Peer peer, LoneSaid said, CancellationToken cancel)
    {
        LoneParcel? parcel = null;
        var whole = false;
        try
        {
            var addresses = new string[said.Boxes];
            for (var i = 0; i < addresses.Length; i++)
                addresses[i] = PairCrypto.AnimAddress(peer.Secret, peer.Pal.Identity, FirstBox + i);

            var read = await mailbox.ReadAsync(MailKind.Box, addresses, null, cancel).ConfigureAwait(false);
            var bytes = new List<byte>(LoneParcel.MostBytes);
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
            parcel = LoneParcel.Read(all);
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
            public bool Busy;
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
            left.All.Add(new LoneRest.Boxes { Secret = peer.Secret, Mine = me, Device = device, Full = peer.Full });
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
                    var address = PairCrypto.AnimAddress(one.Secret, one.Mine, FirstBox + one.From);
                    if (await mailbox.PutAsync(MailKind.Box, address, PairCrypto.SealAnim(one.Secret, one.Mine, address, []), PairCrypto.WriteToken(one.Device, address), cancel).ConfigureAwait(false) == PutResult.Unreachable)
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
