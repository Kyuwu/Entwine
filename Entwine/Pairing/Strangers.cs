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

    /// <summary> How often in a row a light pair is made anew with the same player, and how long until once more: each time costs a last word and a box, and a mark that comes and goes or has a new key all
    /// the time would use up what the mailbox allows the user. </summary>
    private const double MostMakes = 3;

    public static TimeSpan MakeAgainAfter { get; set; } = TimeSpan.FromMinutes(1);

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

        /// <summary> A real pair here still, which they ended (<see cref="NearbyPlayer.Ended"/>); and that they left a setup for the user as for somebody who is no pair of theirs, so it is over there for sure. </summary>
        public bool Ended, Proven;

        /// <summary> A light pair to go by. </summary>
        public bool Counts => Link != null && (!Ended || Proven);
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

    /// <summary> Who of the players nearby was looked up since they came near: of the others nobody knows yet whether they are on it too. </summary>
    private readonly HashSet<string> looked = new(StringComparer.Ordinal);

    /// <summary> How many of those are left for each player, and as of when. Apart from <see cref="known"/>, or a mark taken back in between would begin it anew. </summary>
    private readonly Dictionary<string, (double Left, long At)> makes = new(StringComparer.Ordinal);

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
            {
                known.Clear();
                makes.Clear();
                looked.Clear();
            }

            (on, me, device, myId) = (switchedOn, identity, deviceSecret ?? [], id);
            var now = ticks();
            var count = On ? Math.Min(playersNearby.Count, MaxNearby) : 0;
            if (nearby.Length != count)
                nearby = new NearbyPlayer[count];
            for (var i = 0; i < count; i++)
            {
                nearby[i] = playersNearby[i];
                if (known.TryGetValue(nearby[i].Identity, out var one))
                    (one.NearAt, one.Ended) = (now, nearby[i].Ended);
            }

            looked.RemoveWhere(who => !Array.Exists(nearby, player => player.Identity == who));
            List<string>? gone = null;
            foreach (var (who, one) in known)
            {
                if (now - Math.Min(one.NearAt, one.MarkedAt) > (long)KeptFor.TotalMilliseconds)
                    (gone ??= []).Add(who);
            }

            foreach (var who in gone ?? [])
                known.Remove(who);

            foreach (var (who, made) in makes)
            {
                if (now - made.At > MostMakes * MakeAgainAfter.TotalMilliseconds)
                    makes.Remove(who);
            }
        }
    }

    /// <summary> This player is on it too, or is near and was not looked up yet: nobody is to ask the user about them. </summary>
    public bool Comes(string identity)
    {
        lock (gate)
            return On && (known.TryGetValue(identity, out var one) ? one.Link != null : Array.Exists(nearby, player => player.Identity == identity) && !looked.Contains(identity));
    }

    /// <summary> Lets somebody go at once: kept away by the user, or a real pair now. </summary>
    public void Forget(string identity)
    {
        lock (gate)
        {
            known.Remove(identity);
            makes.Remove(identity);
        }
    }

    /// <summary> Takes one of the times a player has left; false for none. With the gate held. </summary>
    private bool MayMake(string who, long now)
    {
        var left = makes.TryGetValue(who, out var had) ? Math.Min(MostMakes, had.Left + (now - had.At) / MakeAgainAfter.TotalMilliseconds) : MostMakes;
        makes[who] = (left < 1 ? left : left - 1, now);
        return left >= 1;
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
                    if (links.Count < Most && known.TryGetValue(player.Identity, out var one) && one is { Counts: true, Link: { } link })
                        links.Add(link);
                }

                foreach (var (who, one) in known)
                {
                    if (links.Count < Most && !near.Contains(who) && one is { Counts: true, Link: { } link })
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
        if (await LookAsync(cancel).ConfigureAwait(false))
            await ProveAsync(cancel).ConfigureAwait(false);
    }

    /// <summary> Somebody who is a real pair here still, and ended it, becomes a light one once a setup of theirs lies where only those get one who are no pair of theirs. An empty last word alone says too little: it
    /// also comes from one who only switched something off, and that is a pair as ever. </summary>
    private async Task ProveAsync(CancellationToken cancel)
    {
        List<(string Who, byte[] Secret, string Address)>? asks = null;
        lock (gate)
        {
            if (!On)
                return;

            foreach (var (who, one) in known)
            {
                if (one is { Ended: true, Proven: false, Link: { } link } && link.SecretBytes() is { } secret)
                    (asks ??= []).Add((who, secret, PairCrypto.BoxAddress(secret, who)));
            }
        }

        if (asks == null)
            return;

        var read = await mailbox.ReadAsync(MailKind.Box, asks.ConvertAll(static ask => ask.Address), null, cancel).ConfigureAwait(false);
        lock (gate)
        {
            foreach (var (who, secret, address) in asks)
            {
                if (read != null && read.Found.TryGetValue(address, out var box) && PairCrypto.TryOpen(secret, who, address, box.Data, out var said) && said.Setup.Length > 0
                    && known.TryGetValue(who, out var one) && one.Link?.SecretBytes() is { } now && now.AsSpan().SequenceEqual(secret))
                    one.Proven = true;
            }
        }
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

    /// <summary> False when it was not the time for it, or the mailbox did not answer. </summary>
    private async Task<bool> LookAsync(CancellationToken cancel)
    {
        string identity;
        ulong here;
        NearbyPlayer[] who;
        PairKey? mine;
        lock (gate)
        {
            var now = ticks();
            if (!On || nearby.Length == 0 || now - lookedAt < (long)LookEvery.TotalMilliseconds || Resting(now))
                return false;

            lookedAt = now;
            (identity, here) = (me, myId);
            who = [.. nearby];
            mine = KeyFor(me);
        }

        if (mine == null || here == 0)
            return false;

        var addresses = Array.ConvertAll(who, static player => PairCrypto.Open(player.Identity));
        var read = await mailbox.ReadAsync(MailKind.Meet, addresses, null, cancel).ConfigureAwait(false);
        lock (gate)
        {
            if (read == null)
            {
                failedAt = ticks();
                return false;
            }
        }

        for (var i = 0; i < who.Length; i++)
        {
            cancel.ThrowIfCancellationRequested();
            var there = read.Found.TryGetValue(addresses[i], out var box);
            var theirs = there && box.Data is { Length: 1 + PairCrypto.PublicKeyLength } data && data[0] == MarkVersion ? data[1..] : null;
            var theirId = who[i].Id;
            if (theirId == 0)
                continue;

            var anew = false;
            lock (gate)
            {
                if (theirs != null)
                    anew = known.GetValueOrDefault(who[i].Identity) is not { } had || !had.Key.AsSpan().SequenceEqual(theirs) || had.MyId != here || had.TheirId != theirId;

                // What there is with them stays as it is until they may have another one.
                if (anew && !MayMake(who[i].Identity, ticks()))
                    continue;
            }

            // The same key between the same two is the same secret; working one out takes a while, so that is not done with the gate held.
            var secret = anew ? SecretWith(mine, theirs!, identity, who[i].Identity, here, theirId) : null;

            lock (gate)
            {
                if (!On || identity != me)
                    return false;

                var now = ticks();
                looked.Add(who[i].Identity);
                if (theirs == null)
                {
                    // They took it back: that is a goodbye. One that is only missing may be the mailbox's doing, and is waited for.
                    if (there)
                        known.Remove(who[i].Identity);
                    continue;
                }

                if (!known.TryGetValue(who[i].Identity, out var one))
                    known[who[i].Identity] = one = new Known { NearAt = now, Ended = who[i].Ended };
                one.MarkedAt = now;
                if (!anew)
                    continue;

                (one.Key, one.MyId, one.TheirId, one.Name, one.World, one.Proven) = (theirs, here, theirId, who[i].Name, who[i].WorldName, false);
                one.Link = secret == null ? null : new PairLink { Identity = who[i].Identity, Name = who[i].Name, World = who[i].WorldName, Mine = identity, Secret = secret, Light = true };
            }
        }

        return true;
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
