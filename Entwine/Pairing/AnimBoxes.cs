using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Entwine.Pairing;

/// <summary> The mailbox boxes an animation for a pair lies in: puts the user's there, empties them again, and fetches a pair's, one at a time each way.
/// Nothing is put there before the user asked for it. </summary>
internal sealed class AnimBoxes(IMailbox mailbox, Func<long>? ticks = null)
{
    /// <summary> The least time between two sets of boxes: who clicks on one after another sends the last one only. </summary>
    public static TimeSpan LayEvery { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary> The least time between two looks into a pair's boxes: for what is not whole yet, and for one question after another, so nobody uses up what the mailbox allows the user. </summary>
    public static TimeSpan FetchEvery { get; set; } = TimeSpan.FromSeconds(0.5);

    /// <summary> A box that could not be emptied is tried again after this, and so many times in all: it runs out by itself in the end. </summary>
    public static TimeSpan EmptyEvery { get; set; } = TimeSpan.FromSeconds(5);
    private const int MostTries = 24;

    private const long LongAgo = long.MinValue / 2;

    /// <summary> The user's animation for a pair, and all it takes to put it there. </summary>
    private sealed record Laying(string LinkSecret, byte[] Secret, string Mine, byte[] Device, AnimParcel Parcel);

    /// <summary> A box of the user's that something was put in. </summary>
    private sealed class Full(byte[] secret, string mine, byte[] device)
    {
        public readonly byte[] Secret = secret, Device = device;
        public readonly string Mine = mine;
        public long TriedAt = LongAgo;
        public int Tries;
    }

    private sealed class Want
    {
        public required string Pair, LinkSecret;
        public required byte[] Secret;
        public required AnimShared Named;
        public bool Here, Taken;
        public AnimParcel? Parcel;
    }

    private readonly Func<long> ticks = ticks ?? (() => Environment.TickCount64);
    private readonly object gate = new();
    private readonly Dictionary<string, Full> full = new(StringComparer.Ordinal);
    private Laying? laying;
    private long laidAt = LongAgo;
    private bool laid, failed;
    private int sent, got;
    private Want? want;
    private long fetchedAt = LongAgo;

    /// <summary> What is to lie in the user's boxes for this pair from now on, in place of what lies there; null empties them, those of a pair from before too. Every frame: the same again is nothing new. </summary>
    /// <param name="identity"> The user's own character. </param>
    public void Lay(PairLink? link, string identity, byte[] device, AnimParcel? parcel)
    {
        lock (gate)
        {
            if (link != null && parcel != null && laying is { } now && ReferenceEquals(now.Parcel, parcel) && now.LinkSecret == link.Secret && now.Mine == identity)
                return;
            if (laying == null && (link == null || parcel == null))
                return;

            (laid, failed, sent) = (false, false, 0);
            laying = link != null && parcel != null && identity.Length > 0 && device.Length > 0 && link.SecretBytes() is { } secret ? new Laying(link.Secret, secret, identity, device, parcel) : null;
        }
    }

    /// <summary> All of that is in the boxes, so the pair can be told; and the mailbox will not take it. One that only did not answer is asked again. </summary>
    public bool Laid
    {
        get
        {
            lock (gate)
                return laid;
        }
    }

    /// <summary> How many bytes of it are there already; and how many are here of what is fetched. </summary>
    public int Sent
    {
        get
        {
            lock (gate)
                return sent;
        }
    }

    public int Got
    {
        get
        {
            lock (gate)
                return got;
        }
    }

    public bool LayFailed
    {
        get
        {
            lock (gate)
                return failed;
        }
    }

    /// <summary> What to fetch out of this pair's boxes: the one the record in their live box named. Null for nothing any more. Every frame: the same again is nothing new. </summary>
    public void Fetch(PairLink? link, in AnimShared named)
    {
        lock (gate)
        {
            if (link == null || named.Boxes is 0 or > AnimParcel.MostBoxes)
            {
                (want, got) = (null, 0);
                return;
            }

            if (want is { } now && now.Pair == link.Identity && now.LinkSecret == link.Secret && now.Named.Asks == named.Asks && now.Named.Boxes == named.Boxes && now.Named.Mark == named.Mark)
                return;
            got = 0;
            want = link.SecretBytes() is { } secret ? new Want { Pair = link.Identity, LinkSecret = link.Secret, Secret = secret, Named = named } : null;
        }
    }

    /// <summary> It is here and was read, once; or it is none (null, and true). False while it is on its way: whoever waits decides for how long. </summary>
    public bool TryTake(out AnimParcel? parcel)
    {
        lock (gate)
        {
            parcel = null;
            if (want is not { Here: true, Taken: false } here)
                return false;

            (here.Taken, parcel) = (true, here.Parcel);
            return true;
        }
    }

    /// <summary> One round with the mailbox: what is to be put or emptied; and what is to be fetched, in one question, without waiting. </summary>
    public async Task PutAsync(CancellationToken cancel)
    {
        Laying? put = null;
        lock (gate)
        {
            var now = ticks();
            if (laying != null && !laid && !failed && now - laidAt >= (long)LayEvery.TotalMilliseconds)
                (put, laidAt, sent) = (laying, now, 0);
        }

        if (put != null)
        {
            var bytes = put.Parcel.Bytes;
            var results = new Task<PutResult>[put.Parcel.Boxes];
            for (var i = 0; i < results.Length; i++)
            {
                var address = PairCrypto.AnimAddress(put.Secret, put.Mine, AnimParcel.Slot(i));
                var from = i * AnimParcel.BoxBytes;
                var many = Math.Min(AnimParcel.BoxBytes, bytes.Length - from);
                var blob = PairCrypto.SealAnim(put.Secret, put.Mine, address, bytes.AsSpan(from, many));

                // Counted as full from here on: one that gives no answer may have got there all the same.
                lock (gate)
                    full[address] = new Full(put.Secret, put.Mine, put.Device);
                results[i] = Counted(mailbox.PutAsync(MailKind.Box, address, blob, PairCrypto.WriteToken(put.Device, address), cancel), many);
            }

            var came = await Task.WhenAll(results).ConfigureAwait(false);
            lock (gate)
            {
                if (ReferenceEquals(laying, put))
                {
                    laid = Array.TrueForAll(came, result => result == PutResult.Stored);
                    failed = Array.Exists(came, result => result is PutResult.NotYours or PutResult.Refused);
                }
            }
        }

        await EmptyAsync(cancel).ConfigureAwait(false);

        async Task<PutResult> Counted(Task<PutResult> goes, int many)
        {
            var result = await goes.ConfigureAwait(false);
            lock (gate)
                sent += result == PutResult.Stored && ReferenceEquals(laying, put) ? many : 0;
            return result;
        }
    }

    /// <summary> Empties every box that holds something nobody is to have any more. </summary>
    private async Task EmptyAsync(CancellationToken cancel)
    {
        var over = new List<(string Address, Full Box)>();
        lock (gate)
        {
            if (full.Count == 0)
                return;

            var now = ticks();
            var kept = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; laying != null && i < laying.Parcel.Boxes; i++)
                kept.Add(PairCrypto.AnimAddress(laying.Secret, laying.Mine, AnimParcel.Slot(i)));
            foreach (var (address, box) in full)
            {
                if (kept.Contains(address) || now - box.TriedAt < (long)EmptyEvery.TotalMilliseconds)
                    continue;

                box.TriedAt = now;
                over.Add((address, box));
            }
        }

        foreach (var (address, box) in over)
        {
            var result = await mailbox.PutAsync(MailKind.Box, address, PairCrypto.SealAnim(box.Secret, box.Mine, address, []), PairCrypto.WriteToken(box.Device, address), cancel).ConfigureAwait(false);
            lock (gate)
            {
                if (result != PutResult.Unreachable || ++box.Tries >= MostTries)
                    full.Remove(address);
            }

            if (result == PutResult.Unreachable)
                return;
        }
    }

    /// <summary> The last round, when pairing goes off: whatever lies anywhere is taken away. </summary>
    public Task FinishAsync(CancellationToken cancel)
    {
        lock (gate)
        {
            (laying, want) = (null, null);
            foreach (var box in full.Values)
                box.TriedAt = LongAgo;
        }

        return EmptyAsync(cancel);
    }

    public async Task FetchAsync(CancellationToken cancel)
    {
        Want asked;
        lock (gate)
        {
            var now = ticks();
            if (want is not { Here: false } due || now - fetchedAt < (long)FetchEvery.TotalMilliseconds)
                return;

            (asked, fetchedAt, got) = (due, now, 0);
        }

        var addresses = new string[asked.Named.Boxes];
        for (var i = 0; i < addresses.Length; i++)
            addresses[i] = PairCrypto.AnimAddress(asked.Secret, asked.Pair, AnimParcel.Slot(i));
        // A long one in several goes, so that the user sees it come.
        var bytes = new List<byte>(asked.Named.Boxes * AnimParcel.BoxBytes);
        foreach (var some in addresses.Chunk(AnimParcel.UsualBoxes))
        {
            var read = await mailbox.ReadAsync(MailKind.Box, some, null, cancel).ConfigureAwait(false);
            if (read == null)
                return;

            foreach (var address in some)
            {
                if (!read.Found.TryGetValue(address, out var box) || !PairCrypto.TryOpenAnim(asked.Secret, asked.Pair, address, box.Data, out var piece))
                    return;
                bytes.AddRange(piece);
            }

            lock (gate)
                got = ReferenceEquals(want, asked) ? bytes.Count : got;
        }

        // Pieces of two different ones, while the next is being put there, are none yet.
        var whole = bytes.ToArray();
        if (AnimParcel.MarkOf(whole) != asked.Named.Mark)
            return;

        AnimParcel? parcel = null;
        try
        {
            parcel = AnimParcel.Read(whole);
        }
        catch (Exception e)
        {
            // Whatever goes wrong in reading what somebody else sent, it is no animation.
            PairLog.Fault("a pair's animation could not be read", e);
        }

        lock (gate)
        {
            if (ReferenceEquals(want, asked))
                (asked.Here, asked.Parcel) = (true, parcel);
        }
    }
}
