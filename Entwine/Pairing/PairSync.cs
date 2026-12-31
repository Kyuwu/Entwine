using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Entwine.Deform;

namespace Entwine.Pairing;

/// <summary> One character the user paired with. </summary>
[Serializable]
public class PairLink
{
    /// <summary> The other character: its name, an @, and the number of its home world. </summary>
    public string Identity { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
    public string World { get; set; } = string.Empty;

    /// <summary> The user's own character that made this pair, written the same way. </summary>
    public string Mine { get; set; } = string.Empty;

    /// <summary> True when this pair belongs to the character that is logged in. </summary>
    public bool IsFor(string identity) => Mine.Length == 0 || string.Equals(Mine, identity, StringComparison.Ordinal);

    /// <summary> What the two plugins agreed on when they paired, as base64. </summary>
    public string Secret { get; set; } = string.Empty;

    /// <summary> When the pair was made, in seconds since 1970. </summary>
    public long Created { get; set; }

    /// <summary> Made by auto-pairing with somebody a sync plugin syncs the user with, not by asking. </summary>
    public bool Auto { get; set; }

    /// <summary> Which of their animations the user said yes to for good. It stands on the pair and ends with it: pairing anew asks again, as nobody can prove who is there. </summary>
    public PairPlays Yes { get; set; } = PairPlays.Ask;

    /// <summary> Whether they may take the user's clothes off, where the user has that on. It stands on the pair and ends with it, as a yes does. </summary>
    public PairClothes Clothes { get; set; } = PairClothes.Ask;

    /// <summary> The user pressed Stop on one of theirs, before it began or soon after: they ask again until the next yes. </summary>
    public bool AsksAgain { get; set; }

    /// <summary> Made without a question with somebody near who pairs with everyone too (<see cref="Strangers"/>). Never saved, and good for less than a real pair. </summary>
    internal bool Light { get; init; }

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

/// <summary> How the user's box for a pair and theirs stand, for the page of what pairs get. "Any": there is something to say, and "Went": the box holds just that.
/// "SentAt" is when it was written last. "Said" is what theirs says, null for nothing, and "SaidAgo" how long ago, in milliseconds. </summary>
internal readonly record struct BoxStanding(bool Any, bool Went, long SentAt, string? Said, long SaidAgo, string Problem)
{
    public static readonly BoxStanding Nothing = new(false, false, BoxNotes.Never, null, 0, string.Empty);
}

/// <summary> What went on with the mailbox lately, for a word of feedback in the window. </summary>
internal readonly record struct SyncActivity(int Sending, long SentAt, string SentTo, long SentAfter, long GotAt, string GotFrom)
{
    public static readonly SyncActivity Nothing = new(0, 0, string.Empty, 0, 0, string.Empty);
}

/// <summary> Keeps the setups of the user and their pairs in step through the mailbox. </summary>
internal sealed class PairSync
{
    /// <summary> What is said when the server refused the user's box. That is no reason to pair anew: the box of a new pair would be refused just the same. </summary>
    public const string NotTaken = "The Entwine server did not take what you have on.";

    /// <summary> How long a nearby pair's box is left alone after it was asked about. </summary>
    public static TimeSpan FetchEvery { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary> How long the mailbox is asked to hold a question about boxes in which nothing is new. </summary>
    public static TimeSpan HoldFor { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary> How long the mailbox is left alone after it did not answer a question. </summary>
    public static TimeSpan FetchRetryAfter { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary> A changed setup goes to the pairs in sight once it has stood still this long, so a slider being dragged is not sent at every step... </summary>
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
        public required string LinkSecret;

        public string? Published;
        public long PublishedAt;
        public long TriedAt = LongAgo;
        public bool Pending;
        public long PendingSince;

        public byte[]? Secret;
        public string PublishedAs = string.Empty;

        public bool KnockWanted;
        public long KnockedAt = LongAgo;

        public string? Tag;
        public string? Received;
        public ToolsWire.Knows Knows;
        public long ReceivedTime;
        public long ReceivedAt;
        public long FetchedAt = LongAgo;
        public bool WasNearby;

        /// <summary> A light pair's: written to a brief box; and that adult content is on with everyone, as said there and as they said last. </summary>
        public bool Light, PublishedGrown, Grown;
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

    /// <summary> Never writes "nothing" to a box that was not written with something in this session: a user who never has anything to say costs the mailbox nothing. </summary>
    public bool SkipEmpty { get; init; }

    /// <summary> What these boxes say this Entwine knows, for pairs whose live box says nothing yet: in the setup boxes only. </summary>
    public ToolsWire.Knows Knows { get; init; }

    private const int MaxGoodbyes = 64;

    /// <summary> How often a light pair's box is written again: it is a brief one, gone after ten minutes. </summary>
    public static TimeSpan LightEvery { get; set; } = TimeSpan.FromMinutes(4);

    /// <summary> How long the setup has to be the same before light pairs get a new one: they may be many. </summary>
    public static TimeSpan LightSettleFor { get; set; } = TimeSpan.FromSeconds(8);

    /// <summary> What is said to somebody in place of the usual code: to light pairs, and to pairs the user picked something for. </summary>
    private Dictionary<string, (string Code, bool Grown)> ownSays = new(StringComparer.Ordinal);
    private readonly List<(byte[] Secret, string Sender, bool Light)> goodbyes = new();
    private long goodbyeTriedAt = LongAgo;

    /// <summary> The secrets of resting pairs who have their empty last word, or have it waiting. </summary>
    private readonly HashSet<string> restsTold = new(StringComparer.Ordinal), restsNow = new(StringComparer.Ordinal);

    private string character = string.Empty;

    private string myIdentity = string.Empty;
    private string myCode = string.Empty;
    private long codeChangedAt = LongAgo;
    private byte[] deviceSecret = [];
    private List<PairLink> links = [];
    private HashSet<string> nearby = new(StringComparer.Ordinal);
    private HashSet<string> sight = new(StringComparer.Ordinal);
    private int shape;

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

    public PairSync(IMailbox mailbox, Func<long>? ticks = null, Func<long>? wallClock = null, Func<byte[], string, string>? address = null)
    {
        this.mailbox = mailbox;
        this.ticks = ticks ?? (() => Environment.TickCount64);
        this.wallClock = wallClock ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        addressOf = address ?? PairCrypto.BoxAddress;
    }

    /// <summary> Tells it how things are right now. "toPair": what a real pair gets in place of the usual code, null for the usual one.
    /// "resting": pairs that are kept while nothing goes to them. Each gets an empty last word once, also when its box was written before this plugin started. </summary>
    public void Update(string identity, string code, IReadOnlyList<PairLink> pairs, byte[] device, IEnumerable<string> nearbyIdentities, IEnumerable<string>? inSight = null,
        Func<string, (string Code, bool Grown)>? toLight = null, Func<string, string?>? toPair = null, IReadOnlyList<PairLink>? resting = null)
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
            ownSays = new(StringComparer.Ordinal);
            foreach (var link in links)
            {
                if (link.Light && toLight != null)
                    ownSays[link.Identity] = toLight(link.Identity);
                else if (!link.Light && link.IsFor(myIdentity) && toPair?.Invoke(link.Identity) is { } theirs)
                    ownSays[link.Identity] = (theirs, false);
            }

            nearby = new HashSet<string>(nearbyIdentities, StringComparer.Ordinal);
            sight = inSight == null ? nearby : new HashSet<string>(inSight, StringComparer.Ordinal);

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

            if (myIdentity.Length > 0)
            {
                if (character.Length > 0 && !string.Equals(character, myIdentity, StringComparison.Ordinal))
                {
                    states.Clear();
                    restsTold.Clear();
                }

                character = myIdentity;
            }

            if (character.Length == 0)
                return;

            List<string>? gone = null;
            foreach (var (known, state) in states)
            {
                if (links.Exists(link => link.Identity == known && link.IsFor(character) && string.Equals(link.Secret, state.LinkSecret, StringComparison.Ordinal)))
                    continue;

                (gone ??= []).Add(known);
                if (state.Secret != null && !string.IsNullOrEmpty(state.Published) && state.PublishedAs.Length > 0 && goodbyes.Count < MaxGoodbyes)
                    goodbyes.Add((state.Secret, state.PublishedAs, state.Light));
            }

            foreach (var known in gone ?? [])
                states.Remove(known);

            restsNow.Clear();
            foreach (var link in resting ?? [])
            {
                if (!link.IsFor(character) || link.SecretBytes() is not { } secret)
                    continue;

                restsNow.Add(link.Secret);
                if (restsTold.Contains(link.Secret) || goodbyes.Count >= MaxGoodbyes)
                    continue;

                restsTold.Add(link.Secret);
                if (!goodbyes.Exists(goodbye => secret.AsSpan().SequenceEqual(goodbye.Secret)))
                    goodbyes.Add((secret, character, false));
            }

            // One in use again gets its last word anew the next time it rests.
            restsTold.RemoveWhere(secret => !restsNow.Contains(secret));

            // A pair that rested and is back: a last word still waiting for it would come after the setup and empty its box again.
            if (goodbyes.Count > 0)
                goodbyes.RemoveAll(goodbye => links.Exists(link => link.IsFor(goodbye.Sender) && link.SecretBytes() is { } secret && secret.AsSpan().SequenceEqual(goodbye.Secret)));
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

    /// <summary> What a pair's Entwine knows, as the newest box of theirs says; null while none was read. An Entwine from before says nothing. </summary>
    public ToolsWire.Knows? KnowsOf(string identity)
    {
        lock (gate)
            return states.TryGetValue(identity, out var state) && state.Received != null ? state.Knows : null;
    }

    /// <summary> True when a light pair's newest box says that they have adult content on with everyone. </summary>
    public bool GrownOf(string identity)
    {
        lock (gate)
            return states.TryGetValue(identity, out var state) && state is { Grown: true, Received.Length: > 0 };
    }

    /// <param name="secret"> Only of the link with this secret: a light pair and a real one with the same player are two. Null for whichever there is. </param>
    public PairStatus StatusOf(string identity, string? secret = null)
    {
        lock (gate)
        {
            return states.TryGetValue(identity, out var state) && (secret == null || string.Equals(state.LinkSecret, secret, StringComparison.Ordinal))
                ? new PairStatus(state.Published != null, state.PublishedAt, state.Received, state.ReceivedAt, state.Problem)
                : PairStatus.Nothing;
        }
    }

    public BoxStanding StandingOf(string identity)
    {
        lock (gate)
        {
            // What is meant for this one: a light pair is told what was agreed on, a pair what the user picked for them.
            var wanted = ownSays.TryGetValue(identity, out var toThem) ? toThem.Code : myCode;
            if (!states.TryGetValue(identity, out var state))
                return BoxStanding.Nothing with { Any = wanted.Length > 0 };

            // A light pair gets a change once it has settled: until then what they have is what they are meant to have.
            var went = state.Published == wanted
                       || (state is { Light: true, Published: not null, Pending: true } && ticks() - state.PendingSince <= (long)LightSettleFor.TotalMilliseconds);

            var ago = state.Received != null ? Math.Max(ticks() - state.ReceivedAt, wallClock() - state.ReceivedTime) : 0;
            return new BoxStanding(wanted.Length > 0, went, state.Published != null ? state.PublishedAt : BoxNotes.Never, state.Received, ago, state.Problem);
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
                    // Light ones come and go, and hear of a change later: that is no news for the user.
                    if (link.Light || character.Length == 0 || !link.IsFor(character) || !sight.Contains(link.Identity) || link.SecretBytes() == null)
                        continue;

                    var wanted = ownSays.TryGetValue(link.Identity, out var theirs) ? theirs.Code : myCode;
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

    /// <summary> The last round, when pairing goes off: last words are tried also when the mailbox did not take them a moment ago. </summary>
    public Task FinishAsync(CancellationToken cancel)
    {
        lock (gate)
            goodbyeTriedAt = LongAgo;
        return PublishAsync(cancel);
    }

    /// <summary> Writes what has to be written: last words to removed pairs, and the user's setup where a box does not hold it yet. </summary>
    public async Task PublishAsync(CancellationToken cancel)
    {
        string identity, code;
        byte[] device;
        List<PairLink> pairs;
        HashSet<string> seen;
        long changedAt;
        Dictionary<string, (string Code, bool Grown)> says;
        lock (gate)
        {
            identity = myIdentity;
            code = myCode;
            device = deviceSecret;
            pairs = links;

            // Together with who they are: one gone in between would else get what everybody gets.
            says = ownSays;
            seen = sight;
            changedAt = codeChangedAt;
        }

        if (device.Length == 0)
            return;

        var now = ticks();

        (byte[] Secret, string Sender, bool Light)[] leaving = [];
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
            var result = await mailbox.PutAsync(goodbye.Light ? MailKind.Brief : MailKind.Box, address, blob, PairCrypto.WriteToken(device, address), cancel).ConfigureAwait(false);
            lock (gate)
            {
                Reachable = result != PutResult.Unreachable;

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

        foreach (var link in pairs)
        {
            var secret = link.SecretBytes();
            if (secret == null || !link.IsFor(identity))
                continue;

            var state = StateOf(link);
            if (state == null)
                continue;

            // What light pairs get is said for each of them. One of whom nothing is said gets nothing: never what is meant for pairs.
            var own = says.TryGetValue(link.Identity, out var toThem);
            if (link.Light && !own)
                continue;
            if (!own)
                toThem = (code, false);
            var (wanted, grown) = toThem;
            var inSight = seen.Contains(link.Identity);
            if (SightOnly && !inSight)
                continue;

            bool due, changed, knock;
            lock (gate)
            {
                if (SkipEmpty && wanted.Length == 0 && string.IsNullOrEmpty(state.Published))
                {
                    state.Pending = false;
                    continue;
                }

                // Taking the grown-up part back does not wait.
                var takesBack = state is { Published: not null, PublishedGrown: true } && !grown;
                changed = state.Published != wanted || state.PublishedGrown != grown;
                if (!changed)
                {
                    state.Pending = false;
                }
                else if (!state.Pending)
                {
                    state.Pending = true;
                    state.PendingSince = now;
                }

                var quiet = now - changedAt;
                var settled = takesBack || link.Light && (state.Published == null || now - state.PendingSince >= (long)LightSettleFor.TotalMilliseconds) || !link.Light && (inSight
                    ? quiet >= (long)SettleFor.TotalMilliseconds || now - state.PendingSince >= (long)SettleAtMost.TotalMilliseconds
                    : quiet >= (long)AwaySettleFor.TotalMilliseconds);
                var stale = now - state.PublishedAt > (long)(link.Light ? LightEvery : RepublishEvery).TotalMilliseconds;
                var spaced = inSight || now - awayPutAt >= (long)AwayGap.TotalMilliseconds;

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
            var blob = PairCrypto.Seal(secret, identity, address, new BoxContent(wallClock(), identity, wanted, knock, Knows, grown));
            var result = await mailbox.PutAsync(link.Light ? MailKind.Brief : MailKind.Box, address, blob, PairCrypto.WriteToken(device, address), cancel).ConfigureAwait(false);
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

                        (state.Published, state.PublishedGrown, state.Light) = (wanted, grown, link.Light);
                        state.PublishedAt = now;
                        state.TriedAt = LongAgo;
                        state.Pending = false;
                        state.Secret = secret;
                        state.PublishedAs = identity;

                        // What is wrong with the pair's own box is not settled by writing this one, as long as that box lies there (see FetchAsync).
                        if (state.Tag == null || !state.Problem.StartsWith("What is in", StringComparison.Ordinal))
                            state.Problem = string.Empty;
                        if (changed && inSight && !link.Light)
                        {
                            sentAt = ticks();
                            sentTo = link.Identity;
                            sentAfter = sentAt - changedAt;
                        }

                        break;
                    case PutResult.NotYours:
                        state.Problem = "Your box for this pair is held by another computer. Ask them to pair again.";
                        break;
                    case PutResult.Refused:
                        state.Problem = NotTaken;
                        break;
                }
            }
        }
    }

    /// <summary> Asks the mailbox about the boxes of the pairs in sight, when that is due. </summary>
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
                if (isNear && secret != null && (!state.WasNearby || now - state.FetchedAt >= (long)FetchEvery.TotalMilliseconds))
                    due = true;

                state.WasNearby = isNear;
            }

            if (!isNear || secret == null)
                continue;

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
                    state.Tag = null;
                    if (state.Received != null)
                        news = true;
                    state.Received = null;
                    continue;
                }

                state.Tag = box.Tag;
                if (!PairCrypto.TryOpen(secret, link.Identity, address, box.Data, out var content) || content.From != link.Identity)
                {
                    state.Problem = "What is in this pair's box could not be opened. Ask them to pair again.";
                    continue;
                }

                if (content.Time <= state.ReceivedTime)
                    continue;

                if (content.Knock && (state.ReceivedTime > 0 || Math.Abs(wallClock() - content.Time) <= (long)KnockFresh.TotalMilliseconds))
                    state.KnockedAt = ticks();

                if (!string.Equals(state.Received, content.Setup, StringComparison.Ordinal))
                {
                    news = true;
                    if (!link.Light)
                        (gotAt, gotFrom) = (ticks(), link.Identity);
                }

                state.ReceivedTime = content.Time;
                state.Received = content.Setup;
                state.Knows = content.Knows;
                if (state.Grown != content.Grown)
                    news = true;
                state.Grown = content.Grown;
                state.ReceivedAt = now;
                if (state.Problem.StartsWith("What is in", StringComparison.Ordinal))
                    state.Problem = string.Empty;
            }
        }
    }

    /// <summary> Sync and Line up: the user's box for this pair is written again at once. </summary>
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

    /// <summary> What is known about a pair, started afresh the first time. </summary>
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
