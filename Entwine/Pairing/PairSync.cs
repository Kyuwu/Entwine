using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Entwine.Pairing;

/// <summary> One character the user paired with. Saved with the settings; the secret never leaves this computer. </summary>
[Serializable]
public class PairLink
{
    /// <summary> The other character: its name, an @, and the number of its home world. </summary>
    public string Identity { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
    public string World { get; set; } = string.Empty;

    /// <summary> The user's own character that made this pair, written the same way. The pair only counts while that character is logged in. </summary>
    public string Mine { get; set; } = string.Empty;

    /// <summary> True when this pair belongs to the character that is logged in. </summary>
    public bool IsFor(string identity) => Mine.Length == 0 || string.Equals(Mine, identity, StringComparison.Ordinal);

    /// <summary> What the two plugins agreed on when they paired, as base64. Both sides hold the same one. </summary>
    public string Secret { get; set; } = string.Empty;

    /// <summary> Hand this pair the user's setup. Off: they get an empty one, and stop using what they had. </summary>
    public bool Share { get; set; } = true;

    /// <summary> When the pair was made, in seconds since 1970. </summary>
    public long Created { get; set; }

    /// <summary>
    /// Made by auto-pairing with somebody a sync plugin syncs the user with, not by asking. Shown apart from the
    /// other pairs, and removed when auto-pairing is switched off.
    /// </summary>
    public bool Auto { get; set; }

    /// <summary> The secret as bytes, or null when the saved text is not one. </summary>
    public byte[]? SecretBytes()
    {
        try
        {
            var bytes = Convert.FromBase64String(Secret ?? string.Empty);
            return bytes.Length == PairCrypto.SecretLength ? bytes : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}

/// <summary> How things stand with one pair, for the window. </summary>
internal readonly record struct PairStatus(bool Published, long PublishedAt, string? Received, long ReceivedAt, string Problem)
{
    /// <summary> Nothing sent, nothing received, nothing wrong. </summary>
    public static readonly PairStatus Nothing = new(false, 0, null, 0, string.Empty);
}

/// <summary> What went on with the mailbox lately, for a word of feedback in the window. </summary>
/// <param name="Sending"> Pairs in sight whose box does not hold the user's setup as it is now. </param>
/// <param name="SentAt"> When a changed setup last reached the box of a pair in sight; zero for never. </param>
/// <param name="SentTo"> That pair. </param>
/// <param name="SentAfter"> How many milliseconds after the setup last changed it was in that box. </param>
/// <param name="GotAt"> When a pair's setup last came in changed; zero for never. </param>
/// <param name="GotFrom"> That pair. </param>
internal readonly record struct SyncActivity(int Sending, long SentAt, string SentTo, long SentAfter, long GotAt, string GotFrom)
{
    public static readonly SyncActivity Nothing = new(0, 0, string.Empty, 0, 0, string.Empty);
}

/// <summary>
/// Keeps the setups of the user and their pairs in step through the mailbox. For every pair it writes the user's
/// setup into that pair's box when it changes, and while a pair's character is nearby it asks the mailbox for
/// theirs and has it hold the question until theirs changes, so a change is there within a moment.
/// It holds what came back; whoever hosts it puts that on the characters.
/// Knows nothing of the game: it is told who the user is, what their setup is, and who is nearby.
/// </summary>
internal sealed class PairSync
{
    /// <summary>
    /// How long a nearby pair's box is left alone after it was asked about. A mailbox that holds the question
    /// takes longer than this to say "nothing new", so it is asked again right away; one that cannot hold is
    /// asked this often instead.
    /// </summary>
    public static TimeSpan FetchEvery { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary> How long the mailbox is asked to hold a question about boxes in which nothing is new. Zero: do not ask it to. </summary>
    public static TimeSpan HoldFor { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary> How long the mailbox is left alone after it did not answer a question. </summary>
    public static TimeSpan FetchRetryAfter { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// A changed setup goes to the pairs in sight once it has stood still this long, so a slider being dragged
    /// is not sent at every step...
    /// </summary>
    public static TimeSpan SettleFor { get; set; } = TimeSpan.FromMilliseconds(250);

    /// <summary> ...and after this long at the latest while it keeps changing, so they see it move. </summary>
    public static TimeSpan SettleAtMost { get; set; } = TimeSpan.FromSeconds(1.5);

    /// <summary> Pairs who are not in sight are in no hurry: theirs goes out once the setup has stood still this long. </summary>
    public static TimeSpan AwaySettleFor { get; set; } = TimeSpan.FromSeconds(8);

    /// <summary> The pause between two boxes written for pairs who are not in sight, so many pairs do not make a burst. </summary>
    public static TimeSpan AwayGap { get; set; } = TimeSpan.FromMilliseconds(700);

    /// <summary> How often the user's own boxes are written again although nothing changed, so they do not run out. </summary>
    public static TimeSpan RepublishEvery { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary> How long to leave the mailbox alone after it could not be reached or said no to a box. </summary>
    public static TimeSpan RetryAfter { get; set; } = TimeSpan.FromSeconds(20);

    private const long LongAgo = long.MinValue / 2;

    private sealed class State
    {
        // The pair's secret as it is saved. Pairing again gives a new one, and with it new boxes: a new start.
        public required string LinkSecret;

        // The user's setup, going out.
        public string? Published;
        public long PublishedAt;
        public long TriedAt = LongAgo;
        public bool Pending;
        public long PendingSince;

        // The secret it was locked with and the character it was written as, kept for the last word after the pair is removed.
        public byte[]? Secret;
        public string PublishedAs = string.Empty;

        // Sync and Line up: this box is to be written again as a knock, and when their screen last knocked on theirs.
        public bool KnockWanted;
        public long KnockedAt = LongAgo;

        // Their setup, coming in.
        public string? Tag;
        public string? Received;
        public long ReceivedTime;
        public long ReceivedAt;
        public long FetchedAt = LongAgo;
        public bool WasNearby;
        public string Problem = string.Empty;
    }

    private readonly IMailbox mailbox;
    private readonly Func<long> ticks;
    private readonly Func<long> wallClock;
    private readonly Func<byte[], string, string> addressOf;
    private readonly object gate = new();
    private readonly Dictionary<string, State> states = new(StringComparer.Ordinal);

    /// <summary> Writes only to the boxes of pairs in sight; the others get what is new once they are in sight again. </summary>
    public bool SightOnly { get; init; }

    /// <summary>
    /// Never writes "nothing" to a box that was not written with something in this session: a user who never has
    /// anything to say costs the mailbox nothing. What was said before a restart is left to run stale on its own.
    /// </summary>
    public bool SkipEmpty { get; init; }

    // Boxes of removed pairs that still have to be emptied: the pair's secret, and the character they were written as.
    private const int MaxGoodbyes = 64;
    private readonly List<(byte[] Secret, string Sender)> goodbyes = new();
    private long goodbyeTriedAt = LongAgo;

    // The character that was logged in last; stays through the moments in which nobody is.
    private string character = string.Empty;

    // What the host said last.
    private string myIdentity = string.Empty;
    private string myCode = string.Empty;
    private long codeChangedAt = LongAgo;
    private byte[] deviceSecret = [];
    private List<PairLink> links = [];
    private HashSet<string> nearby = new(StringComparer.Ordinal);
    private HashSet<string> sight = new(StringComparer.Ordinal);
    private int shape;

    // The question the mailbox is holding right now, and for whom it was asked.
    private CancellationTokenSource? holding;
    private int holdingShape;

    private long awayPutAt = LongAgo;
    private long fetchFailedAt = LongAgo;
    private bool news;
    private long sentAt;
    private string sentTo = string.Empty;
    private long sentAfter;
    private long gotAt;
    private string gotFrom = string.Empty;

    /// <summary> True after the mailbox answered, false after it did not, null before the first try. </summary>
    public bool? Reachable { get; private set; }

    /// <param name="ticks"> Milliseconds that only ever go up, for "how long ago". </param>
    /// <param name="wallClock"> Milliseconds since 1970, written into each box so an old one cannot pass for a new one. </param>
    /// <param name="address"> Where a pair's box is, from the pair's secret and the one who writes it. Left out: the setup box. </param>
    public PairSync(IMailbox mailbox, Func<long>? ticks = null, Func<long>? wallClock = null, Func<byte[], string, string>? address = null)
    {
        this.mailbox = mailbox;
        this.ticks = ticks ?? (() => Environment.TickCount64);
        this.wallClock = wallClock ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        addressOf = address ?? PairCrypto.BoxAddress;
    }

    /// <summary> Tells it how things are right now. Cheap; call as often as you like. </summary>
    /// <param name="nearbyIdentities"> The pairs in sight whose setups are wanted. Their boxes are asked about. </param>
    /// <param name="inSight"> The pairs in sight, wanted or not: a change goes to them first. Left out, the same as the ones before. </param>
    public void Update(string identity, string code, IReadOnlyList<PairLink> pairs, byte[] device, IEnumerable<string> nearbyIdentities, IEnumerable<string>? inSight = null)
    {
        lock (gate)
        {
            code ??= string.Empty;
            if (!string.Equals(myCode, code, StringComparison.Ordinal))
                codeChangedAt = ticks();

            myIdentity = identity ?? string.Empty;
            myCode = code;
            deviceSecret = device;
            links = new List<PairLink>(pairs);
            nearby = new HashSet<string>(nearbyIdentities, StringComparer.Ordinal);
            sight = inSight == null ? nearby : new HashSet<string>(inSight, StringComparer.Ordinal);

            // Who is asked about, boiled down to a number: when it changes, a question the mailbox is still
            // holding was asked for the wrong people and is asked anew.
            var who = nearby.Count;
            foreach (var near in nearby)
                who ^= near.GetHashCode();
            foreach (var link in links)
                who = unchecked(who + (link.Secret ?? string.Empty).GetHashCode() * 31);
            shape = HashCode.Combine(who, myIdentity);
            if (holding != null && holdingShape != shape)
            {
                _ = holding.CancelAsync();
                holding = null;
            }

            // Between two areas nobody is logged in for a moment; that changes nothing. Another character
            // logging in does: what is known belongs to the one before.
            if (myIdentity.Length > 0)
            {
                if (character.Length > 0 && !string.Equals(character, myIdentity, StringComparison.Ordinal))
                    states.Clear();
                character = myIdentity;
            }

            if (character.Length == 0)
                return;

            // A pair that was removed, or made anew, is forgotten at once. If they were handed a setup, the box
            // it went to gets an empty one as a last word, so nobody goes on using what was in it.
            List<string>? gone = null;
            foreach (var (known, state) in states)
            {
                if (links.Exists(link => link.Identity == known && link.IsFor(character) && string.Equals(link.Secret, state.LinkSecret, StringComparison.Ordinal)))
                    continue;

                (gone ??= []).Add(known);
                if (state.Secret != null && !string.IsNullOrEmpty(state.Published) && state.PublishedAs.Length > 0 && goodbyes.Count < MaxGoodbyes)
                    goodbyes.Add((state.Secret, state.PublishedAs));
            }

            foreach (var known in gone ?? [])
                states.Remove(known);
        }
    }

    /// <summary> How many last words are still waiting to be written. </summary>
    public int GoodbyesWaiting
    {
        get
        {
            lock (gate)
                return goodbyes.Count;
        }
    }

    /// <summary> What this pair's own player sent: a setup, empty for "I share nothing", or null when nothing is known. </summary>
    public string? ReceivedOf(string identity)
    {
        lock (gate)
            return states.TryGetValue(identity, out var state) ? state.Received : null;
    }

    public PairStatus StatusOf(string identity)
    {
        lock (gate)
        {
            return states.TryGetValue(identity, out var state)
                ? new PairStatus(state.Published != null, state.PublishedAt, state.Received, state.ReceivedAt, state.Problem)
                : PairStatus.Nothing;
        }
    }

    /// <summary> True once after a pair's setup came in changed, or went away: the moment to put it on the characters. </summary>
    public bool TakeNews()
    {
        lock (gate)
        {
            var was = news;
            news = false;
            return was;
        }
    }

    /// <summary> What went out and came in lately. </summary>
    public SyncActivity Activity
    {
        get
        {
            lock (gate)
            {
                var sending = 0;
                foreach (var link in links)
                {
                    if (character.Length == 0 || !link.IsFor(character) || !sight.Contains(link.Identity) || link.SecretBytes() == null)
                        continue;

                    var wanted = link.Share ? myCode : string.Empty;
                    if (!states.TryGetValue(link.Identity, out var state))
                        sending++;
                    else if (state.Published != wanted && !state.Problem.StartsWith("Your box", StringComparison.Ordinal))
                        sending++;
                }

                return new SyncActivity(sending, sentAt, sentTo, sentAfter, gotAt, gotFrom);
            }
        }
    }

    /// <summary> One round with the mailbox: write what has to be written, ask about what is due. </summary>
    public async Task StepAsync(CancellationToken cancel)
    {
        await PublishAsync(cancel).ConfigureAwait(false);
        await FetchAsync(cancel).ConfigureAwait(false);
    }

    /// <summary> Writes what has to be written: last words to removed pairs, and the user's setup where a box does not hold it yet. </summary>
    public async Task PublishAsync(CancellationToken cancel)
    {
        string identity, code;
        byte[] device;
        List<PairLink> pairs;
        HashSet<string> seen;
        long changedAt;
        lock (gate)
        {
            identity = myIdentity;
            code = myCode;
            device = deviceSecret;
            pairs = links;
            seen = sight;
            changedAt = codeChangedAt;
        }

        if (device.Length == 0)
            return;

        var now = ticks();

        // ---- last words to pairs that were removed ----
        (byte[] Secret, string Sender)[] leaving = [];
        lock (gate)
        {
            if (goodbyes.Count > 0 && now - goodbyeTriedAt >= (long)RetryAfter.TotalMilliseconds)
            {
                leaving = goodbyes.ToArray();
                goodbyeTriedAt = now;
            }
        }

        foreach (var goodbye in leaving)
        {
            var address = addressOf(goodbye.Secret, goodbye.Sender);
            var blob = PairCrypto.Seal(goodbye.Secret, goodbye.Sender, address, new BoxContent(wallClock(), goodbye.Sender, string.Empty));
            var result = await mailbox.PutAsync(MailKind.Box, address, blob, PairCrypto.WriteToken(device, address), cancel).ConfigureAwait(false);
            lock (gate)
            {
                Reachable = result != PutResult.Unreachable;

                // Anything but "could not be reached" is final: written, or not this computer's box to write.
                if (result != PutResult.Unreachable)
                    goodbyes.Remove(goodbye);
            }

            if (result == PutResult.Unreachable)
                break;
        }

        lock (gate)
        {
            if (goodbyes.Count == 0)
                goodbyeTriedAt = LongAgo;
        }

        if (identity.Length == 0)
            return;

        // ---- the user's setup, going out ----
        foreach (var link in pairs)
        {
            var secret = link.SecretBytes();
            if (secret == null || !link.IsFor(identity))
                continue;

            var state = StateOf(link);
            if (state == null)
                continue;

            var wanted = link.Share ? code : string.Empty;
            var inSight = seen.Contains(link.Identity);
            if (SightOnly && !inSight)
                continue;

            bool due, changed, knock;
            lock (gate)
            {
                // Nothing to say to a box that holds nothing of this session's: not a word.
                if (SkipEmpty && wanted.Length == 0 && string.IsNullOrEmpty(state.Published))
                {
                    state.Pending = false;
                    continue;
                }

                changed = state.Published != wanted;
                if (!changed)
                {
                    state.Pending = false;
                }
                else if (!state.Pending)
                {
                    state.Pending = true;
                    state.PendingSince = now;
                }

                // A pair in sight gets a change as soon as it has stood still for a moment, or after a little
                // while of it not standing still. The others get it once it has stood still for good.
                var quiet = now - changedAt;
                var settled = inSight
                    ? quiet >= (long)SettleFor.TotalMilliseconds || now - state.PendingSince >= (long)SettleAtMost.TotalMilliseconds
                    : quiet >= (long)AwaySettleFor.TotalMilliseconds;
                var stale = now - state.PublishedAt > (long)RepublishEvery.TotalMilliseconds;
                var spaced = inSight || now - awayPutAt >= (long)AwayGap.TotalMilliseconds;

                // A knock, only for a pair in sight: the box written again at once with the mark, tried again a second
                // later should the mailbox not take it. Before this session's first write the mark rides on that.
                if (state.KnockWanted && !inSight)
                    state.KnockWanted = false;

                var knockNow = state.KnockWanted && state.Published != null && now - state.TriedAt >= 1000;
                due = (((changed && settled) || (!changed && stale)) && spaced && now - state.TriedAt >= (long)RetryAfter.TotalMilliseconds) || knockNow;
                knock = due && state.KnockWanted;
                if (due)
                {
                    state.TriedAt = now;
                    if (!inSight)
                        awayPutAt = now;
                }
            }

            if (!due)
                continue;

            var address = addressOf(secret, identity);
            var blob = PairCrypto.Seal(secret, identity, address, new BoxContent(wallClock(), identity, wanted, knock));
            var result = await mailbox.PutAsync(MailKind.Box, address, blob, PairCrypto.WriteToken(device, address), cancel).ConfigureAwait(false);
            lock (gate)
            {
                Reachable = result != PutResult.Unreachable;
                switch (result)
                {
                    case PutResult.Stored:
                        if (knock)
                        {
                            state.KnockWanted = false;
                            PairLog.To?.Invoke($"pairing: knocked for {link.Name}: their screen reads your live box for a while");
                        }

                        state.Published = wanted;
                        state.PublishedAt = now;
                        state.TriedAt = LongAgo;
                        state.Pending = false;
                        state.Secret = secret;
                        state.PublishedAs = identity;
                        state.Problem = string.Empty;
                        if (changed && inSight)
                        {
                            sentAt = ticks();
                            sentTo = link.Identity;
                            sentAfter = sentAt - changedAt;
                        }

                        break;
                    case PutResult.NotYours:
                        state.Problem = "Your box for this pair is held by another computer. Pair again to get a new one.";
                        break;
                    case PutResult.Refused:
                        state.Problem = "The mailbox did not take your setup.";
                        break;
                }
            }
        }
    }

    /// <summary>
    /// Asks the mailbox about the boxes of the pairs in sight, when that is due. A mailbox that can holds the
    /// question until one of them is written, so this can take as long as <see cref="HoldFor"/>; it ends early
    /// when other people come into sight than it was asked for.
    /// </summary>
    public async Task FetchAsync(CancellationToken cancel)
    {
        string identity;
        byte[] device;
        List<PairLink> pairs;
        HashSet<string> near;
        int asShape;
        lock (gate)
        {
            identity = myIdentity;
            device = deviceSecret;
            pairs = links;
            near = nearby;
            asShape = shape;
        }

        if (device.Length == 0 || identity.Length == 0)
            return;

        var now = ticks();
        var asked = new List<(PairLink Link, byte[] Secret, string Address, State State)>();
        var have = new Dictionary<string, string>(StringComparer.Ordinal);
        var due = false;
        foreach (var link in pairs)
        {
            if (!link.IsFor(identity))
                continue;

            var state = StateOf(link);
            if (state == null)
                continue;

            var isNear = near.Contains(link.Identity);
            var secret = link.SecretBytes();
            lock (gate)
            {
                // Asked when the character shows up, and again every so often while it stays.
                if (isNear && secret != null && (!state.WasNearby || now - state.FetchedAt >= (long)FetchEvery.TotalMilliseconds))
                    due = true;

                state.WasNearby = isNear;
            }

            if (!isNear || secret == null)
                continue;

            // One question covers everybody in sight, so whoever changes something ends the wait.
            var address = addressOf(secret, link.Identity);
            asked.Add((link, secret, address, state));
            lock (gate)
            {
                if (state.Tag != null)
                    have[address] = state.Tag;
            }
        }

        lock (gate)
        {
            if (!due || asked.Count == 0 || now - fetchFailedAt < (long)FetchRetryAfter.TotalMilliseconds)
                return;
        }

        var addresses = new List<string>(asked.Count);
        foreach (var ask in asked)
            addresses.Add(ask.Address);

        var hold = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        lock (gate)
        {
            holding = hold;
            holdingShape = asShape;
        }

        MailRead? read;
        try
        {
            read = await mailbox.ReadAsync(MailKind.Box, addresses, have, hold.Token, HoldFor).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            // Other people are in sight than this was asked for. The next round asks for them.
            lock (gate)
            {
                foreach (var ask in asked)
                    ask.State.FetchedAt = now;
            }

            return;
        }
        finally
        {
            lock (gate)
            {
                if (ReferenceEquals(holding, hold))
                    holding = null;
            }

            hold.Dispose();
        }

        lock (gate)
        {
            Reachable = read != null;
            if (read == null)
            {
                fetchFailedAt = ticks();
                return;
            }

            fetchFailedAt = LongAgo;
            foreach (var (link, secret, address, state) in asked)
            {
                state.FetchedAt = now;
                if (read.Same.Contains(address))
                    continue;

                if (!read.Found.TryGetValue(address, out var box))
                {
                    // Their box is gone: it ran out, or they never wrote one.
                    state.Tag = null;
                    if (state.Received != null)
                        news = true;
                    state.Received = null;
                    continue;
                }

                state.Tag = box.Tag;
                if (!PairCrypto.TryOpen(secret, link.Identity, address, box.Data, out var content) || content.From != link.Identity)
                {
                    state.Problem = "What is in this pair's box could not be opened.";
                    continue;
                }

                // An older box than the one already seen is somebody playing an old one back.
                if (content.Time <= state.ReceivedTime)
                    continue;

                // Written again as a knock while this screen already had their box, or just now by both clocks as
                // this plugin started (one from long ago says nothing): read their live box for a while.
                if (content.Knock && (state.ReceivedTime > 0 || Math.Abs(wallClock() - content.Time) <= (long)KnockFresh.TotalMilliseconds))
                    state.KnockedAt = ticks();

                if (!string.Equals(state.Received, content.Setup, StringComparison.Ordinal))
                {
                    news = true;
                    gotAt = ticks();
                    gotFrom = link.Identity;
                }

                state.ReceivedTime = content.Time;
                state.Received = content.Setup;
                state.ReceivedAt = now;
                if (state.Problem.StartsWith("What is in", StringComparison.Ordinal))
                    state.Problem = string.Empty;
            }
        }
    }

    /// <summary>
    /// Sync and Line up: the user's box for this pair is written again at once, with the setup it has now and a mark
    /// that says "read my live box" (before this session's first write to it, the mark rides on that one). Their
    /// screen already holds a question about this box, so it hears at once, and reads the user's live box for a while
    /// (<see cref="KnockedWithin"/>). Nothing happens for a pair not in sight. One write; plugins from before read it as
    /// the same setup written again.
    /// </summary>
    public void Knock(string identity)
    {
        lock (gate)
        {
            if (states.TryGetValue(identity, out var state))
                state.KnockWanted = true;
        }
    }

    /// <summary> The first box read of a pair's since this plugin started counts as a knock when it is one and was written no longer ago than this. </summary>
    public static TimeSpan KnockFresh { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary> True when this pair's screen knocked (see <see cref="Knock"/>) no longer than this many milliseconds ago. </summary>
    public bool KnockedWithin(string identity, long milliseconds)
    {
        lock (gate)
            return states.TryGetValue(identity, out var state) && ticks() - state.KnockedAt <= milliseconds;
    }

    /// <summary> What is known about a pair, started afresh the first time. Null when the pair was made anew since: the next update sorts that out. </summary>
    private State? StateOf(PairLink link)
    {
        lock (gate)
        {
            if (!states.TryGetValue(link.Identity, out var state))
                states[link.Identity] = state = new State { LinkSecret = link.Secret };
            return string.Equals(state.LinkSecret, link.Secret, StringComparison.Ordinal) ? state : null;
        }
    }
}
