using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Entwine.Pairing;

/// <summary>
/// The mailbox side of auto-pairing with the people a sync plugin syncs the user with.
///
/// For every such player nearby whom the user would like to be auto-paired with, a small mark goes up at the place
/// the two of them meet (see <see cref="PairCrypto.AutoMark"/>), written again every minute and taken back when it
/// no longer holds. The same place is looked into for the other side's mark, and for the promise that starts a
/// pairing. Whether to pair is decided elsewhere: only when both marks are up is either user asked, nobody starts
/// before their user accepted, and the pairing itself is the normal keyed handshake. Only players who are near and whom a sync plugin syncs the user with are
/// ever looked up, and only under addresses anybody could work out from the two names.
///
/// Knows nothing of the game: it is told who the user is and whom to look up.
/// </summary>
internal sealed class AutoPairs
{
    /// <summary> How often the marks and promises of the players watched are looked into while one of them is wanted. </summary>
    public static TimeSpan LookEvery { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary> How often while nobody is wanted: only to notice that somebody would like to pair again. </summary>
    public static TimeSpan LookIdleEvery { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary> How often a mark is written again. Meeting boxes run out three minutes after their last write. </summary>
    public static TimeSpan MarkEvery { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary> How long the mailbox is left alone after it could not be reached. </summary>
    public static TimeSpan RetryAfter { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary> At most this many players are watched, the nearest first: two addresses each, well under the mailbox's 64 per read. </summary>
    public const int MaxWatched = 24;

    /// <summary> What a mark says: this side would like to be auto-paired. Taking it back leaves a 0 in its place. </summary>
    internal static readonly byte[] On = [1];

    internal static readonly byte[] Off = [0];

    private const long LongAgo = long.MinValue / 2;

    private readonly IMailbox mailbox;
    private readonly Func<long> ticks;
    private readonly object gate = new();

    // What the host said last.
    private string me = string.Empty;
    private byte[] device = [];
    private string[] watched = [];
    private readonly HashSet<string> wanting = new(StringComparer.Ordinal);

    // The marks that are up: the user's character and the other one, and when each was written.
    private readonly Dictionary<(string Me, string Them), long> marked = new();

    // What was seen of the players watched: whether their mark is up, and whether a promise of theirs waits.
    private readonly Dictionary<string, bool> theirMark = new(StringComparer.Ordinal);
    private readonly Dictionary<string, byte[]> theirPromise = new(StringComparer.Ordinal);

    private long lookedAt = LongAgo;
    private long failedAt = LongAgo;

    /// <param name="ticks"> Milliseconds that only ever go up. </param>
    public AutoPairs(IMailbox mailbox, Func<long>? ticks = null)
    {
        this.mailbox = mailbox;
        this.ticks = ticks ?? (() => Environment.TickCount64);
    }

    /// <summary> Which of two characters starts the pairing: the one whose name comes first. Both sides work it out the same. </summary>
    public static bool Asks(string mine, string theirs) => string.CompareOrdinal(mine, theirs) < 0;

    /// <summary> Tells it how things are right now. Cheap; call as often as you like. </summary>
    /// <param name="identity"> The user's character, or empty while nobody is logged in. </param>
    /// <param name="watch"> The players to look up, nearest first. Past <see cref="MaxWatched"/> they are not. </param>
    /// <param name="want"> Those of them this side would like to be auto-paired with: its mark goes up for them. </param>
    public void Update(string identity, byte[] deviceSecret, IReadOnlyList<string> watch, IReadOnlyCollection<string> want)
    {
        lock (gate)
        {
            identity ??= string.Empty;

            // Another character: what was seen belongs to the one before. Its marks are taken back in the next round.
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

            // What was seen of somebody no longer watched is forgotten: it would be stale when they come back.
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

            // Marks that no longer hold come down first.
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

                // Written, or held by somebody else: either way it is not tried again before its time.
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

            // Another character logged in while the question was out: this answer is about somebody else.
            if (!string.Equals(identity, me, StringComparison.Ordinal))
                return;

            for (var i = 0; i < who.Length; i++)
            {
                // Somebody no longer watched is left out: what is known of them was just forgotten.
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
