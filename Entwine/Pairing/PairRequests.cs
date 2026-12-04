using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Entwine.Pairing;

/// <summary> A player near the user, as pair requests and being found need to know them. </summary>
internal readonly record struct NearbyPlayer(string Identity, string Name, string WorldName);

/// <summary>
/// Somebody nearby who asked to pair: their promise waits at the place the two of you meet. <paramref name="Auto"/>:
/// a player the user's sync plugin (<paramref name="Via"/>) syncs them with, asking through auto-pair; accepting
/// makes an auto-pair.
/// </summary>
internal sealed record PairRequest(string Identity, string Name, string WorldName, long Since, bool Auto = false, string Via = "");

/// <summary> Somebody nearby who lets Entwine users find them. </summary>
internal readonly record struct FoundPlayer(string Identity, string Name, string WorldName, bool TakesRequests);

/// <summary>
/// Pair requests, and being found, through the mailbox.
///
/// Asking somebody to pair is simply starting to pair with them: a promise then waits at the place the two of
/// them meet. With requests on, this looks into the meeting places of the players near the user every few seconds
/// and tells of every promise waiting there. Saying yes is starting to pair back; saying no leaves a mark in the
/// user's own box there, which ends the other side's attempt at once.
///
/// Being found is a mark under the user's own name, written again every minute while the switch is on, and taken
/// back when it goes off. With it on, this also looks for the marks of the players nearby. Only players who are
/// near are ever looked up, and only under addresses anybody could work out from a name: no secret is involved.
///
/// Knows nothing of the game: it is told who the user is and who is near.
/// </summary>
internal sealed class PairRequests
{
    /// <summary> How often the meeting places and marks of the players nearby are looked into. </summary>
    public static TimeSpan LookEvery { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary> How often the user's own mark is written again. Meeting boxes run out three minutes after their last write. </summary>
    public static TimeSpan MarkEvery { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary> How long the mailbox is left alone after it could not be reached. </summary>
    public static TimeSpan RetryAfter { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary> At most this many players are looked up, the nearest first: two addresses each, well under the mailbox's 64 per read. </summary>
    public const int MaxNearby = 24;

    /// <summary> A request outlasts its asker leaving the players looked up by this long, so a crowd that shifts does not make it flicker. </summary>
    public static TimeSpan NearGrace { get; set; } = TimeSpan.FromSeconds(10);

    private const long LongAgo = long.MinValue / 2;

    // What a mark says: that it is one (version 1), and whether the character takes pair requests. Taking the mark
    // back leaves a single 0 in its place, which is no mark.
    private const byte MarkVersion = 1;
    private const byte TakesRequestsFlag = 1;
    private static readonly byte[] NoMark = [0];

    // Answers remembered so a request is not shown again; past this many, the oldest no longer matter.
    private const int MaxAnswered = 256;

    private readonly IMailbox mailbox;
    private readonly Func<long> ticks;
    private readonly object gate = new();

    // What the host said last.
    private string me = string.Empty;
    private byte[] device = [];
    private bool acceptSwitch;
    private bool findSwitch;
    private NearbyPlayer[] nearby = [];
    private string busyWith = string.Empty;

    // What was found, by identity, and when each player was last among those looked up.
    private readonly Dictionary<string, (PairRequest Request, byte[] Promise)> requests = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FoundPlayer> found = new(StringComparer.Ordinal);
    private readonly HashSet<string> answered = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> lastNear = new(StringComparer.Ordinal);
    private bool news;

    // The user's own mark: the character it was written for, what it said, and when.
    private string markedAs = string.Empty;
    private byte[]? markSaid;
    private long markedAt = LongAgo;

    // Noes still to be said: the user's character, and who asked.
    private readonly List<(string Me, string Them)> noes = new();

    private long lookedAt = LongAgo;
    private long failedAt = LongAgo;

    /// <param name="ticks"> Milliseconds that only ever go up, for "how long ago". </param>
    public PairRequests(IMailbox mailbox, Func<long>? ticks = null)
    {
        this.mailbox = mailbox;
        this.ticks = ticks ?? (() => Environment.TickCount64);
    }

    // Requests are taken, and the user can be found, only while a character is logged in.
    private bool TakingRequests => acceptSwitch && me.Length > 0;

    private bool Findable => findSwitch && me.Length > 0;

    /// <summary> Tells it how things are right now. Cheap; call as often as you like. </summary>
    /// <param name="identity"> The user's character, or empty while nobody is logged in. </param>
    /// <param name="playersNearby"> The players near the user, nearest first, the user left out. Past <see cref="MaxNearby"/> they are not looked up. </param>
    /// <param name="busyWith"> Who the user is pairing with right now: their promise belongs to that attempt and is no request. </param>
    public void Update(string identity, byte[] deviceSecret, IReadOnlyList<NearbyPlayer> playersNearby, bool acceptRequests, bool letFind, string busyWith)
    {
        lock (gate)
        {
            identity ??= string.Empty;

            // Between two areas nobody is logged in for a moment; that changes nothing. Another character does:
            // what was found belongs to the one before.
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

            // Pairing with somebody after all: a no to them still waiting to be said would undo that attempt.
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

    /// <summary> The players nearby who let Entwine users find them, nearest first. Empty while the user cannot be found. </summary>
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

    /// <summary> The user said yes. True when the request was still waiting: then the host starts pairing with them. </summary>
    public bool Accept(string identity) => Settle(identity, sayNo: false);

    /// <summary> The user said no. The other side's attempt ends; the request is not shown again. </summary>
    public bool Decline(string identity) => Settle(identity, sayNo: true);

    /// <summary> The user let the request be, without an answer. It is not shown again; the other side just waits. </summary>
    public bool Ignore(string identity) => Settle(identity, sayNo: false);

    /// <summary>
    /// An attempt with this player ended, and this was their promise in it. It stays up a while after (an older
    /// plugin keeps it while its user compares words), and is no request.
    /// </summary>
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

        // Who has not been near for a while is forgotten, so the list does not grow in a busy place.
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

                // Said, or not this computer's place to say it: either way there is nothing more to do.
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
                // Switched off, or another character now: the mark that is up is taken back first.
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
                // Written, or held by somebody else: either way it is not tried again before its time.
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

            // Another character logged in while the question was out: this answer is about somebody else.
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

            // The switches, or who is near, may have changed meanwhile.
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

        // A promise that is new, or replaces the one asked with before (they asked again), is a request.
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
