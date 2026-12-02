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

/// <summary>
/// Keeps the setups of the user and their pairs in step through the mailbox. For every pair it writes the user's
/// setup into that pair's box when it changes, and while a pair's character is nearby it looks into theirs now
/// and then. It holds what came back; whoever hosts it puts that on the characters.
/// Knows nothing of the game: it is told who the user is, what their setup is, and who is nearby.
/// </summary>
internal sealed class PairSync
{
    /// <summary> How often a nearby pair's box is looked into. </summary>
    public static TimeSpan FetchEvery { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary>
    /// How often it is looked into while nothing has come out of it yet, during the first minute a pair is in
    /// sight. Right after pairing the other side may not have written its box yet; this keeps the wait short.
    /// </summary>
    public static TimeSpan FetchEarly { get; set; } = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan EarlyFor = TimeSpan.FromMinutes(1);

    /// <summary> How often the user's own boxes are written again although nothing changed, so they do not run out. </summary>
    public static TimeSpan RepublishEvery { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary> How long to leave the mailbox alone after it could not be reached or said no. </summary>
    public static TimeSpan RetryAfter { get; set; } = TimeSpan.FromSeconds(20);

    private sealed class State
    {
        // The pair's secret as it is saved. Pairing again gives a new one, and with it new boxes: a new start.
        public required string LinkSecret;

        // The user's setup, going out.
        public string? Published;
        public long PublishedAt;
        public long TriedAt = long.MinValue / 2;

        // The secret it was locked with and the character it was written as, kept for the last word after the pair is removed.
        public byte[]? Secret;
        public string PublishedAs = string.Empty;

        // Their setup, coming in.
        public string? Tag;
        public string? Received;
        public long ReceivedTime;
        public long ReceivedAt;
        public long FetchedAt = long.MinValue / 2;
        public bool WasNearby;
        public long NearSince;
        public string Problem = string.Empty;
    }

    private readonly IMailbox mailbox;
    private readonly Func<long> ticks;
    private readonly Func<long> wallClock;
    private readonly object gate = new();
    private readonly Dictionary<string, State> states = new(StringComparer.Ordinal);

    // Boxes of removed pairs that still have to be emptied: the pair's secret, and the character they were written as.
    private const int MaxGoodbyes = 64;
    private readonly List<(byte[] Secret, string Sender)> goodbyes = new();
    private long goodbyeTriedAt = long.MinValue / 2;

    // The character that was logged in last; stays through the moments in which nobody is.
    private string character = string.Empty;

    // What the host said last.
    private string myIdentity = string.Empty;
    private string myCode = string.Empty;
    private byte[] deviceSecret = [];
    private List<PairLink> links = [];
    private HashSet<string> nearby = new(StringComparer.Ordinal);

    /// <summary> True after the mailbox answered, false after it did not, null before the first try. </summary>
    public bool? Reachable { get; private set; }

    /// <param name="ticks"> Milliseconds that only ever go up, for "how long ago". </param>
    /// <param name="wallClock"> Milliseconds since 1970, written into each box so an old one cannot pass for a new one. </param>
    public PairSync(IMailbox mailbox, Func<long>? ticks = null, Func<long>? wallClock = null)
    {
        this.mailbox = mailbox;
        this.ticks = ticks ?? (() => Environment.TickCount64);
        this.wallClock = wallClock ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    }

    /// <summary> Tells it how things are right now. Cheap; call as often as you like. </summary>
    public void Update(string identity, string code, IReadOnlyList<PairLink> pairs, byte[] device, IEnumerable<string> nearbyIdentities)
    {
        lock (gate)
        {
            myIdentity = identity ?? string.Empty;
            myCode = code ?? string.Empty;
            deviceSecret = device;
            links = new List<PairLink>(pairs);
            nearby = new HashSet<string>(nearbyIdentities, StringComparer.Ordinal);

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

    /// <summary> One round with the mailbox: write what has to be written, read what is due. </summary>
    public async Task StepAsync(CancellationToken cancel)
    {
        string identity, code;
        byte[] device;
        List<PairLink> pairs;
        HashSet<string> near;
        lock (gate)
        {
            identity = myIdentity;
            code = myCode;
            device = deviceSecret;
            pairs = links;
            near = nearby;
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
            var address = PairCrypto.BoxAddress(goodbye.Secret, goodbye.Sender);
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
                goodbyeTriedAt = long.MinValue / 2;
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
            bool due;
            lock (gate)
            {
                var changed = state.Published != wanted;
                var stale = now - state.PublishedAt > (long)RepublishEvery.TotalMilliseconds;
                due = (changed || stale) && now - state.TriedAt >= (long)RetryAfter.TotalMilliseconds;
                if (due)
                    state.TriedAt = now;
            }

            if (!due)
                continue;

            var address = PairCrypto.BoxAddress(secret, identity);
            var blob = PairCrypto.Seal(secret, identity, address, new BoxContent(wallClock(), identity, wanted));
            var result = await mailbox.PutAsync(MailKind.Box, address, blob, PairCrypto.WriteToken(device, address), cancel).ConfigureAwait(false);
            lock (gate)
            {
                Reachable = result != PutResult.Unreachable;
                switch (result)
                {
                    case PutResult.Stored:
                        state.Published = wanted;
                        state.PublishedAt = now;
                        state.TriedAt = long.MinValue / 2;
                        state.Secret = secret;
                        state.PublishedAs = identity;
                        state.Problem = string.Empty;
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

        // ---- their setups, coming in ----
        var asked = new List<(PairLink Link, byte[] Secret, string Address, State State)>();
        var have = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var link in pairs)
        {
            if (!link.IsFor(identity))
                continue;

            var state = StateOf(link);
            if (state == null)
                continue;

            var isNear = near.Contains(link.Identity);
            bool due;
            lock (gate)
            {
                // Looked into when the character shows up, and every so often while it stays.
                if (isNear && !state.WasNearby)
                    state.NearSince = now;

                var early = state.Received == null && now - state.NearSince < (long)EarlyFor.TotalMilliseconds;
                var wait = early && FetchEarly < FetchEvery ? FetchEarly : FetchEvery;
                due = isNear && (!state.WasNearby || now - state.FetchedAt >= (long)wait.TotalMilliseconds);
                state.WasNearby = isNear;
            }

            var secret = link.SecretBytes();
            if (!due || secret == null)
                continue;

            var address = PairCrypto.BoxAddress(secret, link.Identity);
            asked.Add((link, secret, address, state));
            lock (gate)
            {
                if (state.Tag != null)
                    have[address] = state.Tag;
            }
        }

        if (asked.Count == 0)
            return;

        var addresses = new List<string>(asked.Count);
        foreach (var ask in asked)
            addresses.Add(ask.Address);

        var read = await mailbox.ReadAsync(MailKind.Box, addresses, have, cancel).ConfigureAwait(false);
        lock (gate)
        {
            Reachable = read != null;
            if (read == null)
                return;

            foreach (var (link, secret, address, state) in asked)
            {
                state.FetchedAt = now;
                if (read.Same.Contains(address))
                    continue;

                if (!read.Found.TryGetValue(address, out var box))
                {
                    // Their box is gone: it ran out, or they never wrote one.
                    state.Tag = null;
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

                state.ReceivedTime = content.Time;
                state.Received = content.Setup;
                state.ReceivedAt = now;
                if (state.Problem.StartsWith("What is in", StringComparison.Ordinal))
                    state.Problem = string.Empty;
            }
        }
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
