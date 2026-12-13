using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Entwine.Pairing;

/// <summary> The mailbox side of auto-pairing with the people a sync plugin syncs the user with. </summary>
internal sealed class AutoPairs
{
    /// <summary> How often the marks and promises of the players watched are looked into while one of them is wanted. </summary>
    public static TimeSpan LookEvery { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary> How often while nobody is wanted: only to notice that somebody would like to pair again. </summary>
    public static TimeSpan LookIdleEvery { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary> How often a mark is written again. </summary>
    public static TimeSpan MarkEvery { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary> How long the mailbox is left alone after it could not be reached. </summary>
    public static TimeSpan RetryAfter { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary> At most this many players are watched, the nearest first: two addresses each, well under the mailbox's 64 per read. </summary>
    public const int MaxWatched = 24;

    /// <summary> What a mark says: this side would like to be auto-paired. </summary>
    internal static readonly byte[] On = [1];

    internal static readonly byte[] Off = [0];

    private const long LongAgo = long.MinValue / 2;

    private readonly IMailbox mailbox;
    private readonly Func<long> ticks;
    private readonly object gate = new();

    private string me = string.Empty;
    private byte[] device = [];
    private string[] watched = [];
    private readonly HashSet<string> wanting = new(StringComparer.Ordinal);

    private readonly Dictionary<(string Me, string Them), long> marked = new();

    private readonly Dictionary<string, bool> theirMark = new(StringComparer.Ordinal);
    private readonly Dictionary<string, byte[]> theirPromise = new(StringComparer.Ordinal);

    private long lookedAt = LongAgo;
    private long failedAt = LongAgo;

    public AutoPairs(IMailbox mailbox, Func<long>? ticks = null)
    {
        this.mailbox = mailbox;
        this.ticks = ticks ?? (() => Environment.TickCount64);
    }

    /// <summary> Which of two characters starts the pairing: the one whose name comes first. </summary>
    public static bool Asks(string mine, string theirs) => string.CompareOrdinal(mine, theirs) < 0;

    /// <summary> Tells it how things are right now. </summary>
    public void Update(string identity, byte[] deviceSecret, IReadOnlyList<string> watch, IReadOnlyCollection<string> want)
    {
        lock (gate)
        {
            identity ??= string.Empty;

            if (identity.Length > 0 && me.Length > 0 && !string.Equals(identity, me, StringComparison.Ordinal))
            {
                theirMark.Clear();
                theirPromise.Clear();
            }

            me = identity;
            device = deviceSecret ?? [];
            var count = Math.Min(watch.Count, MaxWatched);
            if (watched.Length != count)
                watched = new string[count];
            for (var i = 0; i < count; i++)
                watched[i] = watch[i];

            wanting.Clear();
            foreach (var who in want)
            {
                if (Array.IndexOf(watched, who) >= 0)
                    wanting.Add(who);
            }

            List<string>? gone = null;
            foreach (var who in theirMark.Keys)
            {
                if (Array.IndexOf(watched, who) < 0)
                    (gone ??= []).Add(who);
            }

            foreach (var who in gone ?? [])
            {
                theirMark.Remove(who);
                theirPromise.Remove(who);
            }
        }
    }

    /// <summary> Whether this player's mark is up: null before it was looked at. </summary>
    public bool? TheirMark(string identity)
    {
        lock (gate)
            return theirMark.TryGetValue(identity, out var up) ? up : null;
    }

    /// <summary> True when a promise of this player waits at the place the two meet: they started pairing. </summary>
    public bool TheirPromise(string identity)
    {
        lock (gate)
            return theirPromise.ContainsKey(identity);
    }

    /// <summary> The promise of this player that waits at the place the two meet, or null. </summary>
    public byte[]? PromiseOf(string identity)
    {
        lock (gate)
            return theirPromise.TryGetValue(identity, out var promise) ? promise : null;
    }

    /// <summary> How many marks of this side are up right now. </summary>
    public int MarksUp
    {
        get
        {
            lock (gate)
                return marked.Count;
        }
    }

    /// <summary> One round with the mailbox: keep the marks as they should be, and look around when that is due. </summary>
    public async Task StepAsync(CancellationToken cancel)
    {
        await MarkAsync(cancel).ConfigureAwait(false);
        await LookAsync(cancel).ConfigureAwait(false);
    }

    /// <summary> The last round, when auto-pairing or pairing goes off: every mark is taken back, also right after a failure. </summary>
    public Task FinishAsync(CancellationToken cancel)
    {
        lock (gate)
        {
            failedAt = LongAgo;
            wanting.Clear();
            watched = [];
            theirMark.Clear();
            theirPromise.Clear();
        }

        return MarkAsync(cancel);
    }

    private bool Resting(long now) => now - failedAt < (long)RetryAfter.TotalMilliseconds;

    private async Task MarkAsync(CancellationToken cancel)
    {
        List<(string Me, string Them, bool Up)> writes;
        byte[] secret;
        lock (gate)
        {
            var now = ticks();
            if (device.Length == 0 || Resting(now))
                return;

            secret = device;
            writes = [];

            foreach (var key in marked.Keys)
            {
                if (key.Me != me || !wanting.Contains(key.Them))
                    writes.Add((key.Me, key.Them, false));
            }

            if (me.Length > 0)
            {
                foreach (var who in wanting)
                {
                    if (!marked.TryGetValue((me, who), out var at) || now - at >= (long)MarkEvery.TotalMilliseconds)
                        writes.Add((me, who, true));
                }
            }
        }

        foreach (var (mine, theirs, up) in writes)
        {
            var address = PairCrypto.AutoMark(mine, theirs).Mine;
            var result = await mailbox.PutAsync(MailKind.Meet, address, up ? On : Off, PairCrypto.WriteToken(secret, address), cancel).ConfigureAwait(false);
            lock (gate)
            {
                if (result == PutResult.Unreachable)
                {
                    failedAt = ticks();
                    return;
                }

                if (up)
                    marked[(mine, theirs)] = ticks();
                else
                    marked.Remove((mine, theirs));
            }
        }
    }

    private async Task LookAsync(CancellationToken cancel)
    {
        string identity;
        string[] who;
        lock (gate)
        {
            var now = ticks();
            var every = wanting.Count > 0 ? LookEvery : LookIdleEvery;
            if (me.Length == 0 || watched.Length == 0 || now - lookedAt < (long)every.TotalMilliseconds || Resting(now))
                return;

            lookedAt = now;
            identity = me;
            who = [.. watched];
        }

        var addresses = new List<string>(who.Length * 2);
        var markAt = new string[who.Length];
        var promiseAt = new string[who.Length];
        for (var i = 0; i < who.Length; i++)
        {
            addresses.Add(markAt[i] = PairCrypto.AutoMark(identity, who[i]).Theirs);
            addresses.Add(promiseAt[i] = PairCrypto.Meet(identity, who[i]).PromiseTheirs);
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

            for (var i = 0; i < who.Length; i++)
            {
                if (Array.IndexOf(watched, who[i]) < 0)
                    continue;

                theirMark[who[i]] = read.Found.TryGetValue(markAt[i], out var mark) && mark.Data is { Length: 1 } && mark.Data[0] == On[0];
                if (read.Found.TryGetValue(promiseAt[i], out var promise) && promise.Data is { Length: PairCrypto.PromiseLength })
                    theirPromise[who[i]] = promise.Data;
                else
                    theirPromise.Remove(who[i]);
            }
        }
    }
}
