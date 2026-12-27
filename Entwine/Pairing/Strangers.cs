using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Entwine.Pairing;

/// <summary> Pairing with everyone near who wants the same, without a question: each leaves a mark with a key under their own name, and two who see each other's mark work out the same secret from it.
/// Such a pair is a light one (<see cref="PairLink.Light"/>): it lives here in memory only, for as long as the two are near each other. </summary>
internal sealed class Strangers
{
    /// <summary> How often the marks of the players nearby are looked into. </summary>
    public static TimeSpan LookEvery { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary> How often the user's own mark is written again. </summary>
    public static TimeSpan MarkEvery { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary> How long the mailbox is left alone after it could not be reached. </summary>
    public static TimeSpan RetryAfter { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary> How long a light pair is kept after the two lost sight of each other, or after their mark was not there any more: longer than it takes everybody to put theirs back after the mailbox began anew. </summary>
    public static TimeSpan KeptFor { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary> A new key for the same player counts only this long after the last one: each makes a new pair with new boxes, and marks that change all the time would use up what the mailbox allows the user. </summary>
    public static TimeSpan KeyEvery { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary> At most this many players are looked up, the nearest first. </summary>
    public const int MaxNearby = 24;

    /// <summary> At most this many light pairs: with as many real ones as fit (<see cref="PairService.MaxLinks"/>) they are what one read of the mailbox takes. </summary>
    public const int Most = 16;

    private const long LongAgo = long.MinValue / 2;
    private const byte MarkVersion = 1;
    private static readonly byte[] NoMark = [0];

    private sealed class Known
    {
        public string Name = string.Empty, World = string.Empty;
        public byte[] Key = [];

        /// <summary> The numbers the game knows the two by, as they went into the secret. </summary>
        public ulong MyId, TheirId;
        public PairLink? Link;
        public long NearAt, MarkedAt;
    }

    private readonly IMailbox mailbox;
    private readonly Func<long> ticks;
    private readonly object gate = new();

    private bool on;
    private string me = string.Empty;
    private ulong myId;
    private byte[] device = [];
    private NearbyPlayer[] nearby = [];
    private readonly Dictionary<string, Known> known = new(StringComparer.Ordinal);

    /// <summary> The last key of somebody's that was taken, and when: kept apart, as taking a mark back and putting one up again would else begin it anew. The same key again is always welcome. </summary>
    private readonly Dictionary<string, (long At, byte[] Key)> keyed = new(StringComparer.Ordinal);

    private PairKey? key;
    private string keyOf = string.Empty;

    private string markedAs = string.Empty;
    private long markedAt = LongAgo, lookedAt = LongAgo, failedAt = LongAgo;

    /// <summary> For the checks: the keys are Entwine's own whatever this computer's system can do, as under Wine. </summary>
    public bool OwnKeys { get; init; }

    /// <summary> Somebody else holds the place of the user's own mark, so nobody finds them. </summary>
    public bool Taken { get; private set; }

    public Strangers(IMailbox mailbox, Func<long>? ticks = null)
    {
        this.mailbox = mailbox;
        this.ticks = ticks ?? (() => Environment.TickCount64);
    }

    private bool On => on && me.Length > 0;

    /// <summary> Tells it how things are right now. </summary>
    /// <param name="playersNearby"> Whoever may be paired with, the nearest first: without the user, their real pairs and those kept away. </param>
    /// <param name="id"> The number the game knows the user's own character by. </param>
    public void Update(string identity, byte[] deviceSecret, IReadOnlyList<NearbyPlayer> playersNearby, bool switchedOn, ulong id)
    {
        lock (gate)
        {
            identity ??= string.Empty;
            if (!switchedOn || (identity.Length > 0 && me.Length > 0 && identity != me))
                known.Clear();

            (on, me, device, myId) = (switchedOn, identity, deviceSecret ?? [], id);
            var now = ticks();
            var count = On ? Math.Min(playersNearby.Count, MaxNearby) : 0;
            if (nearby.Length != count)
                nearby = new NearbyPlayer[count];
            for (var i = 0; i < count; i++)
            {
                nearby[i] = playersNearby[i];
                if (known.TryGetValue(nearby[i].Identity, out var one))
                    one.NearAt = now;
            }

            List<string>? gone = null;
            foreach (var (who, one) in known)
            {
                if (now - Math.Min(one.NearAt, one.MarkedAt) > (long)KeptFor.TotalMilliseconds)
                    (gone ??= []).Add(who);
            }

            foreach (var who in gone ?? [])
                known.Remove(who);

            gone = null;
            foreach (var (who, last) in keyed)
            {
                if (now - last.At > (long)KeptFor.TotalMilliseconds)
                    (gone ??= []).Add(who);
            }

            foreach (var who in gone ?? [])
                keyed.Remove(who);
        }
    }

    /// <summary> Lets somebody go at once: kept away by the user, or a real pair now. </summary>
    public void Forget(string identity)
    {
        lock (gate)
            known.Remove(identity);
    }

    /// <summary> The light pairs there are: those near first, the nearest first, and then those who were near a moment ago. </summary>
    public List<PairLink> Links
    {
        get
        {
            lock (gate)
            {
                var links = new List<PairLink>();
                if (!On)
                    return links;

                var near = new HashSet<string>(StringComparer.Ordinal);
                foreach (var player in nearby)
                {
                    near.Add(player.Identity);
                    if (links.Count < Most && known.TryGetValue(player.Identity, out var one) && one.Link is { } link)
                        links.Add(link);
                }

                foreach (var (who, one) in known)
                {
                    if (links.Count < Most && !near.Contains(who) && one.Link is { } link)
                        links.Add(link);
                }

                return links;
            }
        }
    }

    /// <summary> One round with the mailbox: keep the mark, and look around when that is due. </summary>
    public async Task StepAsync(CancellationToken cancel)
    {
        await MarkAsync(cancel).ConfigureAwait(false);
        await LookAsync(cancel).ConfigureAwait(false);
    }

    /// <summary> The last round: the mark is taken back, also right after a failure. </summary>
    public Task FinishAsync(CancellationToken cancel)
    {
        lock (gate)
        {
            failedAt = LongAgo;
            on = false;
        }

        return MarkAsync(cancel);
    }

    private bool Resting(long now) => now - failedAt < (long)RetryAfter.TotalMilliseconds;

    /// <summary> The key of this character for as long as Entwine runs. With the gate held. </summary>
    private PairKey? KeyFor(string identity)
    {
        if (key != null && keyOf == identity)
            return key;

        key?.Dispose();
        (key, keyOf) = (PairKey.Make(OwnKeys), identity);
        return key;
    }

    private async Task MarkAsync(CancellationToken cancel)
    {
        string identity;
        byte[] secret, say;
        lock (gate)
        {
            var now = ticks();
            if (device.Length == 0 || Resting(now))
                return;

            secret = device;
            if (markedAs.Length > 0 && (!on || (me.Length > 0 && markedAs != me)))
            {
                (identity, say) = (markedAs, NoMark);
            }
            else if (On)
            {
                if (markedAs == me && now - markedAt < (long)MarkEvery.TotalMilliseconds)
                    return;
                if (KeyFor(me) is not { } mine)
                    return;

                (identity, say) = (me, [MarkVersion, .. mine.PublicKey]);
            }
            else
            {
                return;
            }
        }

        var address = PairCrypto.Open(identity);
        var result = await mailbox.PutAsync(MailKind.Meet, address, say, PairCrypto.WriteToken(secret, address), cancel).ConfigureAwait(false);
        lock (gate)
        {
            if (result == PutResult.Unreachable)
            {
                failedAt = ticks();
                return;
            }

            Taken = result == PutResult.NotYours;
            if (ReferenceEquals(say, NoMark))
            {
                if (markedAs == identity)
                    markedAs = string.Empty;
            }
            else
            {
                (markedAs, markedAt) = (identity, ticks());
            }
        }
    }

    private async Task LookAsync(CancellationToken cancel)
    {
        string identity;
        ulong here;
        NearbyPlayer[] who;
        PairKey? mine;
        lock (gate)
        {
            var now = ticks();
            if (!On || nearby.Length == 0 || now - lookedAt < (long)LookEvery.TotalMilliseconds || Resting(now))
                return;

            lookedAt = now;
            (identity, here) = (me, myId);
            who = [.. nearby];
            mine = KeyFor(me);
        }

        if (mine == null || here == 0)
            return;

        var addresses = Array.ConvertAll(who, static player => PairCrypto.Open(player.Identity));
        var read = await mailbox.ReadAsync(MailKind.Meet, addresses, null, cancel).ConfigureAwait(false);
        lock (gate)
        {
            if (read == null)
            {
                failedAt = ticks();
                return;
            }
        }

        for (var i = 0; i < who.Length; i++)
        {
            cancel.ThrowIfCancellationRequested();
            var there = read.Found.TryGetValue(addresses[i], out var box);
            var theirs = there && box.Data is { Length: 1 + PairCrypto.PublicKeyLength } data && data[0] == MarkVersion ? data[1..] : null;
            var theirId = who[i].Id;
            Known? had;
            lock (gate)
            {
                had = known.GetValueOrDefault(who[i].Identity);
                if (theirs != null && had?.Key.AsSpan().SequenceEqual(theirs) != true && keyed.TryGetValue(who[i].Identity, out var last)
                    && !last.Key.AsSpan().SequenceEqual(theirs) && ticks() - last.At < (long)KeyEvery.TotalMilliseconds)
                {
                    // Too soon for another key: the one there is goes on for now, and without one they wait.
                    if (had == null)
                        continue;
                    theirs = had.Key;
                }
            }

            if (theirId == 0)
                continue;

            // The same key between the same two is the same secret; working one out takes a while, so that is not done with the gate held.
            string? secret = null;
            var same = theirs != null && had != null && had.Key.AsSpan().SequenceEqual(theirs) && had.MyId == here && had.TheirId == theirId;
            if (theirs != null && !same)
                secret = SecretWith(mine, theirs, identity, who[i].Identity, here, theirId);

            lock (gate)
            {
                if (!On || identity != me)
                    return;

                var now = ticks();
                if (theirs == null)
                {
                    // They took it back: that is a goodbye. One that is only missing may be the mailbox's doing, and is waited for.
                    if (there)
                        known.Remove(who[i].Identity);
                    continue;
                }

                if (!known.TryGetValue(who[i].Identity, out var one))
                    known[who[i].Identity] = one = new Known { NearAt = now };
                one.MarkedAt = now;
                if (same)
                    continue;

                if (!keyed.TryGetValue(who[i].Identity, out var before) || !before.Key.AsSpan().SequenceEqual(theirs))
                    keyed[who[i].Identity] = (now, theirs);
                (one.Key, one.MyId, one.TheirId, one.Name, one.World) = (theirs, here, theirId, who[i].Name, who[i].WorldName);
                one.Link = secret == null ? null : new PairLink { Identity = who[i].Identity, Name = who[i].Name, World = who[i].WorldName, Mine = identity, Secret = secret, Light = true };
            }
        }
    }

    /// <summary> What two marks come to; null for a key nobody can agree on. </summary>
    private static string? SecretWith(PairKey mine, byte[] theirs, string me, string them, ulong myId, ulong theirId)
    {
        try
        {
            return PairCrypto.CanAgree(theirs, mine.PublicKey) ? Convert.ToBase64String(PairCrypto.OpenSecret(mine, theirs, me, them, myId, theirId)) : null;
        }
        catch (Exception e) when (e is CryptographicException or ArgumentException or FormatException)
        {
            return null;
        }
    }
}
