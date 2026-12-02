using System;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Entwine.Pairing;

internal enum PairingStage
{
    /// <summary> Leaving the promise at the meeting place. </summary>
    Starting,

    /// <summary> The promise is there; the other side has not pressed Pair yet. </summary>
    WaitingForThem,

    /// <summary> Both promises are there; the keys are being swapped. </summary>
    Exchanging,

    /// <summary> There is a secret. The two people compare the words. </summary>
    Compare,

    Failed,
}

/// <summary>
/// One attempt of two characters to pair, from pressing the button to the three words. It only ever talks to the
/// mailbox, and it leaves the meeting place clean when it ends.
/// </summary>
internal sealed class PairingSession
{
    // What a side leaves in its boxes when it is done: it walked away, or it said the words matched.
    private static readonly byte[] Gone = [0];
    private static readonly byte[] Agreed = [1];

    /// <summary> How long to wait for the other side to press Pair. </summary>
    public static TimeSpan Patience { get; set; } = TimeSpan.FromMinutes(3);

    /// <summary> How long the words stay up for the two people to compare them. </summary>
    public static TimeSpan CompareTime { get; set; } = TimeSpan.FromMinutes(10);

    public static TimeSpan Pause { get; set; } = TimeSpan.FromSeconds(1.5);

    private readonly IMailbox mailbox;
    private readonly byte[] deviceSecret;
    private readonly MeetAddresses meet;
    private readonly object gate = new();

    private PairingStage stage = PairingStage.Starting;
    private string problem = string.Empty;
    private string[] words = [];
    private byte[]? secret;
    private volatile bool confirmed;

    public string Mine { get; }
    public string Theirs { get; }

    /// <summary> The other character's name as the user knows it, for the window. </summary>
    public string TheirName { get; }

    public string TheirWorld { get; }

    public PairingSession(IMailbox mailbox, byte[] deviceSecret, string mine, string theirs, string theirName, string theirWorld)
    {
        this.mailbox = mailbox;
        this.deviceSecret = deviceSecret;
        Mine = mine;
        Theirs = theirs;
        TheirName = theirName;
        TheirWorld = theirWorld;
        meet = PairCrypto.Meet(mine, theirs);
    }

    public PairingStage Stage
    {
        get
        {
            lock (gate)
                return stage;
        }
    }

    public string Problem
    {
        get
        {
            lock (gate)
                return problem;
        }
    }

    public string[] Words
    {
        get
        {
            lock (gate)
                return words;
        }
    }

    /// <summary> The pair's secret once the words are up; null before. </summary>
    public byte[]? Secret
    {
        get
        {
            lock (gate)
                return secret;
        }
    }

    /// <summary> The user said the words match. Call before cancelling the run, so the other side learns it was a yes. </summary>
    public void Confirm() => confirmed = true;

    private void Set(PairingStage next, string why = "")
    {
        lock (gate)
        {
            stage = next;
            problem = why;
        }
    }

    private string Token(string address) => PairCrypto.WriteToken(deviceSecret, address);

    /// <summary>
    /// Runs the attempt until it has failed or is cancelled. Once the words are up it keeps watching: if the other
    /// side walks away or starts over, these words mean nothing any more.
    /// </summary>
    public async Task RunAsync(CancellationToken cancel)
    {
        try
        {
            await ExchangeAsync(cancel).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Ended by the user, or the plugin is going away.
        }
        catch (Exception e) when (e is CryptographicException or FormatException or ArgumentException)
        {
            Set(PairingStage.Failed, "What came back from the mailbox made no sense. Press Pair again.");
        }
        finally
        {
            await LeaveAsync().ConfigureAwait(false);
        }
    }

    private async Task ExchangeAsync(CancellationToken cancel)
    {
        using var key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var publicKey = key.ExportSubjectPublicKeyInfo();
        var nonce = RandomNumberGenerator.GetBytes(PairCrypto.NonceLength);
        var promise = PairCrypto.Promise(publicKey, nonce);
        var deadline = DateTime.UtcNow + Patience;

        // First the promise, and an empty key box so nothing from an earlier attempt can be taken for this one.
        if (!await PutAsync(meet.KeyMine, Gone, deadline, cancel).ConfigureAwait(false)
            || !await PutAsync(meet.PromiseMine, promise, deadline, cancel).ConfigureAwait(false))
            return;

        Set(PairingStage.WaitingForThem);
        byte[]? theirPromise = null;
        var shown = false;
        var theyAgreed = false;
        var lastKept = DateTime.UtcNow;

        while (true)
        {
            cancel.ThrowIfCancellationRequested();
            if (DateTime.UtcNow > deadline)
            {
                Set(PairingStage.Failed, shown ? "The words were up too long. Press Pair again."
                    : theirPromise == null ? "They did not press Pair in time." : "The mailbox took too long. Press Pair again.");
                return;
            }

            // Meeting boxes run out after a few minutes; while the words are being compared this one is kept alive.
            if (shown && DateTime.UtcNow - lastKept > TimeSpan.FromSeconds(60))
            {
                lastKept = DateTime.UtcNow;
                await mailbox.PutAsync(MailKind.Meet, meet.PromiseMine, promise, Token(meet.PromiseMine), cancel).ConfigureAwait(false);
            }

            var read = theyAgreed ? null : await mailbox.ReadAsync(MailKind.Meet, [meet.PromiseTheirs, meet.KeyTheirs], null, cancel).ConfigureAwait(false);
            if (read != null)
            {
                read.Found.TryGetValue(meet.PromiseTheirs, out var promiseBox);
                read.Found.TryGetValue(meet.KeyTheirs, out var keyBox);
                var promiseNow = promiseBox.Data is { Length: PairCrypto.PromiseLength } ? promiseBox.Data : null;

                if (theirPromise != null && (promiseNow == null || !CryptographicOperations.FixedTimeEquals(promiseNow, theirPromise)))
                {
                    if (shown && promiseBox.Data is { Length: 1 } mark && mark[0] == Agreed[0])
                    {
                        // They compared the words and said yes. The secret stands; there is nothing more to watch.
                        theyAgreed = true;
                    }
                    else
                    {
                        // They left, or started over after this side had already shown its key. Nothing agreed so far counts.
                        Set(PairingStage.Failed, "They cancelled or started again. Press Pair again, both of you.");
                        return;
                    }
                }

                if (theirPromise == null && promiseNow != null)
                {
                    // Their promise is fixed now. Only after this may the key be shown.
                    theirPromise = promiseNow;
                    Set(PairingStage.Exchanging);
                    var mine = new byte[publicKey.Length + nonce.Length];
                    publicKey.CopyTo(mine, 0);
                    nonce.CopyTo(mine, publicKey.Length);
                    if (!await PutAsync(meet.KeyMine, mine, deadline, cancel).ConfigureAwait(false))
                        return;
                }

                if (theirPromise != null && !shown && keyBox.Data is { Length: PairCrypto.PublicKeyLength + PairCrypto.NonceLength } theirs)
                {
                    var theirPublic = theirs[..PairCrypto.PublicKeyLength];
                    var theirNonce = theirs[PairCrypto.PublicKeyLength..];
                    if (!CryptographicOperations.FixedTimeEquals(PairCrypto.Promise(theirPublic, theirNonce), theirPromise))
                    {
                        Set(PairingStage.Failed, "The key that arrived is not the one that was promised. Somebody may be interfering; do not pair right now.");
                        return;
                    }

                    var (agreed, compare) = PairCrypto.Agree(key, publicKey, nonce, theirPublic, theirNonce, Mine, Theirs);
                    lock (gate)
                    {
                        secret = agreed;
                        words = compare;
                        stage = PairingStage.Compare;
                        problem = string.Empty;
                    }

                    shown = true;
                    deadline = DateTime.UtcNow + CompareTime;
                    lastKept = DateTime.UtcNow;
                }
            }

            await Task.Delay(Pause, cancel).ConfigureAwait(false);
        }
    }

    /// <summary> Writes a meeting box, trying again while the mailbox cannot be reached. False when it is over. </summary>
    private async Task<bool> PutAsync(string address, byte[] data, DateTime deadline, CancellationToken cancel)
    {
        while (true)
        {
            switch (await mailbox.PutAsync(MailKind.Meet, address, data, Token(address), cancel).ConfigureAwait(false))
            {
                case PutResult.Stored:
                    return true;
                case PutResult.NotYours:
                    Set(PairingStage.Failed, "Somebody else is pairing under your character's name with this character right now. Wait a few minutes and try again.");
                    return false;
                case PutResult.Refused:
                    Set(PairingStage.Failed, "The mailbox refused. It may be too busy; try again in a little while.");
                    return false;
            }

            if (DateTime.UtcNow > deadline)
            {
                Set(PairingStage.Failed, "The mailbox cannot be reached.");
                return false;
            }

            await Task.Delay(Pause, cancel).ConfigureAwait(false);
        }
    }

    /// <summary> Says goodbye in this side's two meeting boxes, so the other side knows how it ended and a later attempt finds nothing stale. </summary>
    private async Task LeaveAsync()
    {
        using var brief = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            await mailbox.PutAsync(MailKind.Meet, meet.PromiseMine, confirmed ? Agreed : Gone, Token(meet.PromiseMine), brief.Token).ConfigureAwait(false);
            await mailbox.PutAsync(MailKind.Meet, meet.KeyMine, Gone, Token(meet.KeyMine), brief.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The boxes run out by themselves in a few minutes.
        }
    }
}
