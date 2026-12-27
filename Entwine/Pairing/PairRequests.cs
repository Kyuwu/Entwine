using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Entwine.Pairing;

/// <summary> A player near the user, as pair requests and being found need to know them. </summary>
/// <param name="Id"> The number the game's server knows them by, the same on every screen they are on; only pairing with everyone needs it. </param>
/// <param name="Ended"> They are a pair of the user's still, and ended it on their side; only for pairing with everyone too. </param>
internal readonly record struct NearbyPlayer(string Identity, string Name, string WorldName, ulong Id = 0, bool Ended = false);

/// <summary> Somebody nearby who asked to pair: their promise waits at the place the two of you meet. </summary>
internal sealed record PairRequest(string Identity, string Name, string WorldName, long Since, bool Auto = false, string Via = "");

/// <summary> Somebody nearby who lets Entwine users find them. </summary>
internal readonly record struct FoundPlayer(string Identity, string Name, string WorldName, bool TakesRequests);

/// <summary> Pair requests, and being found, through the mailbox. </summary>
internal sealed class PairRequests
{
    /// <summary> How often the meeting places and marks of the players nearby are looked into. </summary>
    public static TimeSpan LookEvery { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary> How often the user's own mark is written again. </summary>
    public static TimeSpan MarkEvery { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary> How long the mailbox is left alone after it could not be reached. </summary>
    public static TimeSpan RetryAfter { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary> At most this many players are looked up, the nearest first: two addresses each, well under the mailbox's 64 per read. </summary>
    public const int MaxNearby = 24;

    /// <summary> A request outlasts its asker leaving the players looked up by this long, so a crowd that shifts does not make it flicker. </summary>
    public static TimeSpan NearGrace { get; set; } = TimeSpan.FromSeconds(10);

    private const long LongAgo = long.MinValue / 2;

    private const byte MarkVersion = 1;
    private const byte TakesRequestsFlag = 1;
    private static readonly byte[] NoMark = [0];

    private const int MaxAnswered = 256;

    private readonly IMailbox mailbox;
    private readonly Func<long> ticks;
    private readonly object gate = new();

    private string me = string.Empty;
    private byte[] device = [];
    private bool acceptSwitch;
    private bool findSwitch;
    private NearbyPlayer[] nearby = [];
    private string busyWith = string.Empty;

    private readonly Dictionary<string, (PairRequest Request, byte[] Promise)> requests = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FoundPlayer> found = new(StringComparer.Ordinal);
    private readonly HashSet<string> answered = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> lastNear = new(StringComparer.Ordinal);
    private bool news;

    private string markedAs = string.Empty;
    private byte[]? markSaid;
    private long markedAt = LongAgo;

    private readonly List<(string Me, string Them)> noes = new();

    private long lookedAt = LongAgo;
    private long failedAt = LongAgo;

    public PairRequests(IMailbox mailbox, Func<long>? ticks = null)
    {
        this.mailbox = mailbox;
        this.ticks = ticks ?? (() => Environment.TickCount64);
    }

    private bool TakingRequests => acceptSwitch && me.Length > 0;

    private bool Findable => findSwitch && me.Length > 0;

    /// <summary> Tells it how things are right now. </summary>
    public void Update(string identity, byte[] deviceSecret, IReadOnlyList<NearbyPlayer> playersNearby, bool acceptRequests, bool letFind, string busyWith)
    {
        lock (gate)
        {
            identity ??= string.Empty;

            if (identity.Length > 0 && me.Length > 0 && !string.Equals(identity, me, StringComparison.Ordinal))
            {
                news |= requests.Count > 0;
                requests.Clear();
                found.Clear();
                answered.Clear();
                lastNear.Clear();
            }

            me = identity;
            device = deviceSecret ?? [];
            acceptSwitch = acceptRequests;
            findSwitch = letFind;
            this.busyWith = busyWith ?? string.Empty;

            if (this.busyWith.Length > 0)
                noes.RemoveAll(no => no.Them == this.busyWith);

            var now = ticks();
            var count = Math.Min(playersNearby.Count, MaxNearby);
            if (nearby.Length != count)
                nearby = new NearbyPlayer[count];
            for (var i = 0; i < count; i++)
            {
                nearby[i] = playersNearby[i];
                lastNear[nearby[i].Identity] = now;
            }

            Prune();
        }
    }

    /// <summary> The requests waiting right now, oldest first. </summary>
    public List<PairRequest> Requests
    {
        get
        {
            lock (gate)
            {
                var list = new List<PairRequest>(requests.Count);
                foreach (var (request, _) in requests.Values)
                    list.Add(request);
                list.Sort(static (a, b) => a.Since.CompareTo(b.Since));
                return list;
            }
        }
    }

    /// <summary> The players nearby who let Entwine users find them, nearest first. </summary>
    public List<FoundPlayer> Found
    {
        get
        {
            lock (gate)
            {
                var list = new List<FoundPlayer>(found.Count);
                foreach (var player in nearby)
                {
                    if (found.TryGetValue(player.Identity, out var one))
                        list.Add(one);
                }

                return list;
            }
        }
    }

    /// <summary> True once after a request came or went: the moment to show or hide it. </summary>
    public bool TakeNews()
    {
        lock (gate)
        {
            var was = news;
            news = false;
            return was;
        }
    }

    /// <summary> The user said yes. </summary>
    public bool Accept(string identity) => Settle(identity, sayNo: false);

    /// <summary> The user said no. </summary>
    public bool Decline(string identity) => Settle(identity, sayNo: true);

    /// <summary> The user let the request be, without an answer. </summary>
    public bool Ignore(string identity) => Settle(identity, sayNo: false);

    /// <summary> An attempt with this player ended, and this was their promise in it. </summary>
    public void Settled(string identity, byte[] promise)
    {
        lock (gate)
        {
            Remember(Key(identity, promise));
            if (requests.TryGetValue(identity, out var known) && known.Promise.AsSpan().SequenceEqual(promise))
            {
                requests.Remove(identity);
                news = true;
            }
        }
    }

    private bool Settle(string identity, bool sayNo)
    {
        lock (gate)
        {
            if (!requests.Remove(identity, out var request))
                return false;

            Remember(Key(identity, request.Promise));
            news = true;
            if (sayNo && me.Length > 0 && !noes.Contains((me, identity)))
                noes.Add((me, identity));
            return true;
        }
    }

    private void Remember(string key)
    {
        if (answered.Count >= MaxAnswered)
            answered.Clear();
        answered.Add(key);
    }

    /// <summary> How many noes are still to be said. </summary>
    public int NoesWaiting
    {
        get
        {
            lock (gate)
                return noes.Count;
        }
    }

    private static string Key(string identity, byte[] promise) => identity + "|" + Convert.ToHexString(promise);

    /// <summary> Forgets what no longer holds: requests from players gone for a while, or while requests are off. </summary>
    private void Prune()
    {
        var now = ticks();
        var grace = (long)NearGrace.TotalMilliseconds;
        List<string>? gone = null;
        foreach (var identity in requests.Keys)
        {
            if (!TakingRequests || identity == busyWith || now - lastNear.GetValueOrDefault(identity, LongAgo) > grace)
                (gone ??= []).Add(identity);
        }

        foreach (var identity in gone ?? [])
        {
            requests.Remove(identity);
            news = true;
        }

        gone = null;
        foreach (var identity in found.Keys)
        {
            if (!Findable || !IsNear(identity))
                (gone ??= []).Add(identity);
        }

        foreach (var identity in gone ?? [])
            found.Remove(identity);

        gone = null;
        foreach (var (identity, seen) in lastNear)
        {
            if (now - seen > grace && !requests.ContainsKey(identity))
                (gone ??= []).Add(identity);
        }

        foreach (var identity in gone ?? [])
            lastNear.Remove(identity);
    }

    private bool IsNear(string identity)
    {
        foreach (var player in nearby)
        {
            if (string.Equals(player.Identity, identity, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    /// <summary> One round with the mailbox: say the noes, keep the mark, and look around when that is due. </summary>
    public async Task StepAsync(CancellationToken cancel)
    {
        await SayNoAsync(cancel).ConfigureAwait(false);
        await MarkAsync(cancel).ConfigureAwait(false);
        await LookAsync(cancel).ConfigureAwait(false);
    }

    /// <summary> The last round, when pairing goes off: it also tries when the mailbox failed a moment ago, so the mark is taken back. </summary>
    public Task FinishAsync(CancellationToken cancel)
    {
        lock (gate)
            failedAt = LongAgo;
        return StepAsync(cancel);
    }

    private bool Resting(long now) => now - failedAt < (long)RetryAfter.TotalMilliseconds;

    private async Task SayNoAsync(CancellationToken cancel)
    {
        (string Me, string Them)[] saying;
        byte[] secret;
        lock (gate)
        {
            if (noes.Count == 0 || device.Length == 0 || Resting(ticks()))
                return;

            saying = noes.ToArray();
            secret = device;
        }

        foreach (var no in saying)
        {
            var address = PairCrypto.Meet(no.Me, no.Them).PromiseMine;
            var result = await mailbox.PutAsync(MailKind.Meet, address, PairingSession.Declined, PairCrypto.WriteToken(secret, address), cancel).ConfigureAwait(false);
            lock (gate)
            {
                if (result == PutResult.Unreachable)
                {
                    failedAt = ticks();
                    return;
                }

                noes.Remove(no);
            }
        }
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
            if (markedAs.Length > 0 && (!findSwitch || (me.Length > 0 && markedAs != me)))
            {
                identity = markedAs;
                say = NoMark;
            }
            else if (Findable)
            {
                say = [MarkVersion, acceptSwitch ? TakesRequestsFlag : (byte)0];
                if (markedAs == me && markSaid != null && say.AsSpan().SequenceEqual(markSaid) && now - markedAt < (long)MarkEvery.TotalMilliseconds)
                    return;

                identity = me;
            }
            else
            {
                return;
            }
        }

        var address = PairCrypto.Here(identity);
        var result = await mailbox.PutAsync(MailKind.Meet, address, say, PairCrypto.WriteToken(secret, address), cancel).ConfigureAwait(false);
        lock (gate)
        {
            if (result == PutResult.Unreachable)
            {
                failedAt = ticks();
                return;
            }

            if (ReferenceEquals(say, NoMark))
            {
                if (markedAs == identity)
                {
                    markedAs = string.Empty;
                    markSaid = null;
                }
            }
            else
            {
                markedAs = identity;
                markSaid = say;
                markedAt = ticks();
            }
        }
    }

    private async Task LookAsync(CancellationToken cancel)
    {
        string identity;
        NearbyPlayer[] who;
        bool asking, finding;
        lock (gate)
        {
            var now = ticks();
            asking = TakingRequests;
            finding = Findable;
            if ((!asking && !finding) || nearby.Length == 0 || now - lookedAt < (long)LookEvery.TotalMilliseconds || Resting(now))
                return;

            lookedAt = now;
            identity = me;
            who = [.. nearby];
        }

        var addresses = new List<string>(who.Length * 2);
        var requestAt = new string[who.Length];
        var markAt = new string[who.Length];
        for (var i = 0; i < who.Length; i++)
        {
            if (asking)
                addresses.Add(requestAt[i] = PairCrypto.Meet(identity, who[i].Identity).PromiseTheirs);
            if (finding)
                addresses.Add(markAt[i] = PairCrypto.Here(who[i].Identity));
        }

        var read = await mailbox.ReadAsync(MailKind.Meet, addresses, null, cancel).ConfigureAwait(false);
        lock (gate)
        {
            if (read == null)
            {
                failedAt = ticks();
                return;
            }

            if (!string.Equals(identity, me, StringComparison.Ordinal))
                return;

            var now = ticks();
            for (var i = 0; i < who.Length; i++)
            {
                var player = who[i];
                if (asking)
                    SeeRequest(player, read.Found.TryGetValue(requestAt[i], out var box) ? box.Data : null, now);
                if (finding)
                    SeeMark(player, read.Found.TryGetValue(markAt[i], out var mark) ? mark.Data : null);
            }

            Prune();
        }
    }

    private void SeeRequest(NearbyPlayer player, byte[]? data, long now)
    {
        var promise = data is { Length: PairCrypto.PromiseLength } ? data : null;
        if (promise == null || player.Identity == busyWith || answered.Contains(Key(player.Identity, promise)))
        {
            if (requests.Remove(player.Identity))
                news = true;
            return;
        }

        if (!requests.TryGetValue(player.Identity, out var known) || !known.Promise.AsSpan().SequenceEqual(promise))
        {
            requests[player.Identity] = (new PairRequest(player.Identity, player.Name, player.WorldName, known.Request?.Since ?? now), promise);
            news = true;
        }
    }

    private void SeeMark(NearbyPlayer player, byte[]? data)
    {
        if (data is { Length: >= 2 } && data[0] == MarkVersion)
            found[player.Identity] = new FoundPlayer(player.Identity, player.Name, player.WorldName, (data[1] & TakesRequestsFlag) != 0);
        else
            found.Remove(player.Identity);
    }
}
