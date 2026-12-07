using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Entwine.Companions;

namespace Entwine.Pairing;

/// <summary>
/// A companion's exact look as Glamourer has it, as it goes into a look box: Glamourer's own text for a state (its
/// base64 of a compressed design, as Glamourer.GetStateBase64 gives it and Glamourer.ApplyState takes it), behind a
/// prefix, with the two characters of base64 that the box's JSON would spell out long swapped for two that it does
/// not, so a look of up to <see cref="MostText"/> characters always fits a box. Knows nothing of the game.
/// </summary>
internal static class LookBox
{
    public const string Prefix = "ENTL1:";

    /// <summary> The longest look that goes into a box, in characters: with the prefix, the lock and the longest name it stays under the 4096 bytes a box may hold. </summary>
    public const int MostText = 3900;

    /// <summary> The most a box may hold, in bytes: the mailbox's own limit for a setup box. </summary>
    public const int MostBytes = 4096;

    /// <summary> A short fingerprint of a look, so a pair can tell which look a box holds without the look itself travelling twice. Never 0. </summary>
    public static ulong Hash(string state)
    {
        var hash = BinaryPrimitives.ReadUInt64LittleEndian(SHA256.HashData(Encoding.UTF8.GetBytes(state ?? string.Empty)));
        return hash == 0 ? 1 : hash;
    }

    /// <summary> True when this look goes into a box. </summary>
    public static bool Fits(string? state) => !string.IsNullOrEmpty(state) && state.Length <= MostText;

    /// <summary> What goes into the box for a look. </summary>
    public static string ToBox(string state) => Prefix + state.Replace('+', '-').Replace('/', '_');

    /// <summary> The look a box holds; false for anything else (junk, a newer kind of box, too long). </summary>
    public static bool TryFromBox(string? text, out string state)
    {
        state = string.Empty;
        if (string.IsNullOrEmpty(text) || !text.StartsWith(Prefix, StringComparison.Ordinal) || text.Length > Prefix.Length + MostText)
            return false;

        var body = text.AsSpan(Prefix.Length);
        foreach (var c in body)
        {
            if (!(c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_' or '='))
                return false;
        }

        state = body.ToString().Replace('-', '+').Replace('_', '/');
        return state.Length > 0;
    }
}

/// <summary> How a pair's look box stands, as far as one look the pair's companion box asked for goes. </summary>
internal enum LookWait
{
    /// <summary> Being fetched. </summary>
    Waiting,

    /// <summary> Here: <see cref="LookSync.LookOf"/> has it. </summary>
    Here,

    /// <summary> The box never held it while it was looked for: its owner's Entwine could not write it. </summary>
    GaveUp,
}

/// <summary>
/// The look boxes: a companion's exact look as Glamourer has it on its owner's screen, which is too big for the
/// companion box, in boxes of its own, one for each companion that can be out (<see cref="CompanionShare.LookSlots"/>),
/// per pair and side, beside the companion box and locked the same way.
///
/// Going out: each look goes to the pairs in sight whose box does not hold it yet, once, when it changed (or when that
/// pair first comes into sight this session); never while nothing changed, never to a pair the user shares nothing
/// with. Coming in: a look is fetched only once the pair's companion box names it (by its fingerprint) for a companion
/// shown here, read once with no waiting, and again every <see cref="RetryEvery"/> while the box does not hold that
/// look yet, for at most <see cref="GiveUpAfter"/>. So a look costs one write per pair and one read per change.
/// Knows nothing of the game: it is told who the user is, their looks, who is in sight and which looks are wanted.
/// </summary>
internal sealed class LookSync
{
    public static TimeSpan RetryEvery { get; set; } = TimeSpan.FromSeconds(1.5);

    public static TimeSpan GiveUpAfter { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary> How long to leave a box alone after the mailbox could not be reached or said no to it. </summary>
    public static TimeSpan PutRetryAfter { get; set; } = TimeSpan.FromSeconds(20);

    public const int Slots = CompanionShare.LookSlots;

    private sealed class Want
    {
        public ulong Hash;
        public long Since;
        public long TriedAt = long.MinValue / 2;
        public bool GaveUp;
    }

    private readonly IMailbox mailbox;
    private readonly Func<long> ticks;
    private readonly Func<long> wallClock;
    private readonly object gate = new();

    private string myIdentity = string.Empty;
    private string[] mine = new string[Slots];
    private byte[] deviceSecret = [];
    private List<PairLink> links = [];
    private HashSet<string> sight = new(StringComparer.Ordinal);

    // What each pair's look box holds of this session, by the pair's secret as saved (pairing anew is a new start).
    private readonly Dictionary<(string Pair, int Slot), (string Secret, string Text)> published = new();
    private readonly Dictionary<(string Pair, int Slot), long> putFailedAt = new();

    private readonly Dictionary<(string Owner, int Slot), Want> wants = new();
    private readonly Dictionary<(string Owner, int Slot), (ulong Hash, string State, long Time)> got = new();

    /// <summary> How many look boxes were written and how many reads were asked, since it began: for the checks. </summary>
    public int Writes { get; private set; }

    public int Reads { get; private set; }

    /// <summary> A look that could not go out, in words for the log, once each; empty for none. </summary>
    public string Problem { get; private set; } = string.Empty;

    public LookSync(IMailbox mailbox, Func<long>? ticks = null, Func<long>? wallClock = null)
    {
        this.mailbox = mailbox;
        this.ticks = ticks ?? (() => Environment.TickCount64);
        this.wallClock = wallClock ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    }

    /// <summary> Tells it how things are right now. Cheap; call as often as you like. </summary>
    /// <param name="looks"> The user's own companions' looks by slot, each as it goes into a box (<see cref="LookBox.ToBox"/>), empty for none. </param>
    /// <param name="wanted"> The looks the pairs' companion boxes name for companions shown here: whose, which slot, which look. </param>
    public void Update(string identity, IReadOnlyList<string> looks, IReadOnlyList<PairLink> pairs, byte[] device, IEnumerable<string> inSight,
        IEnumerable<(string Owner, int Slot, ulong Hash)> wanted)
    {
        lock (gate)
        {
            if (myIdentity.Length > 0 && identity.Length > 0 && !string.Equals(myIdentity, identity, StringComparison.Ordinal))
            {
                // Another character: what is known belongs to the one before.
                published.Clear();
                got.Clear();
                wants.Clear();
            }

            if (identity.Length > 0)
                myIdentity = identity;

            var next = new string[Slots];
            for (var i = 0; i < Slots; i++)
                next[i] = i < looks.Count ? looks[i] ?? string.Empty : string.Empty;
            mine = next;
            deviceSecret = device;
            links = new List<PairLink>(pairs);
            sight = new HashSet<string>(inSight, StringComparer.Ordinal);

            var now = ticks();
            var seen = new HashSet<(string, int)>();
            foreach (var (owner, slot, hash) in wanted)
            {
                if (slot < 0 || slot >= Slots || hash == 0 || !seen.Add((owner, slot)))
                    continue;

                if (!wants.TryGetValue((owner, slot), out var want) || want.Hash != hash)
                    wants[(owner, slot)] = new Want { Hash = hash, Since = now };
            }

            foreach (var key in new List<(string, int)>(wants.Keys))
            {
                if (!seen.Contains(key))
                    wants.Remove(key);
            }

            if (got.Count > 4 * Slots)
            {
                foreach (var key in new List<(string, int)>(got.Keys))
                {
                    if (!wants.ContainsKey(key))
                        got.Remove(key);
                }
            }
        }
    }

    /// <summary> The look a pair's look box holds, Glamourer's own text, when it is the one asked for; null while it is not here. </summary>
    public string? LookOf(string owner, int slot, ulong hash)
    {
        lock (gate)
            return got.TryGetValue((owner, slot), out var have) && have.Hash == hash ? have.State : null;
    }

    public LookWait StateOf(string owner, int slot, ulong hash)
    {
        lock (gate)
        {
            if (got.TryGetValue((owner, slot), out var have) && have.Hash == hash)
                return LookWait.Here;

            return wants.TryGetValue((owner, slot), out var want) && want.Hash == hash && want.GaveUp ? LookWait.GaveUp : LookWait.Waiting;
        }
    }

    /// <summary> Writes each look into the boxes of the pairs in sight that do not hold it yet. </summary>
    public async Task PublishAsync(CancellationToken cancel)
    {
        string identity;
        string[] looks;
        byte[] device;
        List<PairLink> pairs;
        HashSet<string> seen;
        lock (gate)
            (identity, looks, device, pairs, seen) = (myIdentity, mine, deviceSecret, links, sight);

        if (identity.Length == 0 || device.Length == 0)
            return;

        foreach (var link in pairs)
        {
            var secret = link.SecretBytes();
            if (secret == null || !link.IsFor(identity) || !link.Share || !seen.Contains(link.Identity))
                continue;

            for (var slot = 0; slot < Slots; slot++)
            {
                var text = looks[slot];
                if (text.Length == 0)
                    continue;

                var key = (link.Identity, slot);
                var now = ticks();
                lock (gate)
                {
                    if (published.TryGetValue(key, out var has) && has.Secret == link.Secret && has.Text == text)
                        continue;
                    if (putFailedAt.TryGetValue(key, out var failed) && now - failed < (long)PutRetryAfter.TotalMilliseconds)
                        continue;
                }

                var address = PairCrypto.LookAddress(secret, identity, slot);
                var blob = PairCrypto.Seal(secret, identity, address, new BoxContent(wallClock(), identity, text));
                if (blob.Length > LookBox.MostBytes)
                {
                    lock (gate)
                    {
                        putFailedAt[key] = now;
                        Problem = $"an exact look is too big for a box ({blob.Length} bytes)";
                    }

                    continue;
                }

                var result = await mailbox.PutAsync(MailKind.Box, address, blob, PairCrypto.WriteToken(device, address), cancel).ConfigureAwait(false);
                lock (gate)
                {
                    Writes++;
                    if (result == PutResult.Stored)
                    {
                        published[key] = (link.Secret, text);
                        putFailedAt.Remove(key);
                    }
                    else
                    {
                        putFailedAt[key] = now;
                        Problem = result switch
                        {
                            PutResult.NotYours => "a look box is held by another computer; pair again",
                            PutResult.Refused => "the mailbox refused an exact look",
                            _ => "the mailbox could not be reached for an exact look",
                        };
                    }
                }

                if (result == PutResult.Unreachable)
                    return;
            }
        }
    }

    /// <summary> Reads the looks that are wanted and not here yet, all in one question, without waiting. </summary>
    public async Task FetchAsync(CancellationToken cancel)
    {
        var asked = new List<((string Owner, int Slot) Key, byte[] Secret, string Address)>();
        var now = ticks();
        lock (gate)
        {
            if (myIdentity.Length == 0)
                return;

            foreach (var (key, want) in wants)
            {
                if (want.GaveUp || (got.TryGetValue(key, out var have) && have.Hash == want.Hash) || now - want.TriedAt < (long)RetryEvery.TotalMilliseconds)
                    continue;

                if (now - want.Since > (long)GiveUpAfter.TotalMilliseconds)
                {
                    want.GaveUp = true;
                    continue;
                }

                var link = links.Find(l => l.Identity == key.Owner && l.IsFor(myIdentity));
                if (link?.SecretBytes() is not { } secret)
                    continue;

                want.TriedAt = now;
                asked.Add((key, secret, PairCrypto.LookAddress(secret, key.Owner, key.Slot)));
            }
        }

        if (asked.Count == 0)
            return;

        var addresses = new List<string>(asked.Count);
        foreach (var ask in asked)
            addresses.Add(ask.Address);

        var read = await mailbox.ReadAsync(MailKind.Box, addresses, null, cancel).ConfigureAwait(false);
        lock (gate)
        {
            Reads++;
            if (read == null)
                return;

            foreach (var (key, secret, address) in asked)
            {
                if (!read.Found.TryGetValue(address, out var box))
                    continue;

                if (!PairCrypto.TryOpen(secret, key.Owner, address, box.Data, out var content) || content.From != key.Owner || !LookBox.TryFromBox(content.Setup, out var state))
                    continue;

                // An older box than one already seen is somebody playing an old one back.
                if (got.TryGetValue(key, out var had) && content.Time < had.Time)
                    continue;

                got[key] = (LookBox.Hash(state), state, content.Time);
            }
        }
    }
}
