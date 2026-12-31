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

    /// <summary> There is a secret. </summary>
    Compare,

    Failed,
}

/// <summary> One attempt of two characters to pair, from pressing the button to the three words. </summary>
internal sealed class PairingSession
{
    private static readonly byte[] Gone = [0];
    private static readonly byte[] Agreed = [1];

    /// <summary> What a side leaves in its promise box to say no to a request: the other side's attempt then ends at once instead of waiting its three minutes. </summary>
    internal static readonly byte[] Declined = [2];

    /// <summary> How long to wait for the other side to press Pair. </summary>
    public static TimeSpan Patience { get; set; } = TimeSpan.FromMinutes(3);

    /// <summary> How long the words stay up for the two people to compare them. </summary>
    public static TimeSpan CompareTime { get; set; } = TimeSpan.FromMinutes(10);

    public static TimeSpan Pause { get; set; } = TimeSpan.FromSeconds(1.5);

    /// <summary> How often this side writes its promise again. </summary>
    public static TimeSpan KeepEvery { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary> How long the keys have to cross once the other side's promise is in, however late it came. </summary>
    private static readonly TimeSpan KeysWithin = TimeSpan.FromSeconds(30);

    private readonly IMailbox mailbox;
    private readonly byte[] deviceSecret;
    private readonly MeetAddresses meet;
    private readonly object gate = new();

    private PairingStage stage = PairingStage.Starting;
    private string problem = string.Empty;
    private string[] words = [];
    private byte[]? secret;
    private byte[]? promiseOfTheirs;
    private volatile bool confirmed;
    private volatile bool theyAgreed;

    /// <summary> How long a side keeps its boxes up once the keys have crossed, before it says yes and leaves. </summary>
    public static TimeSpan SettleTime => TimeSpan.FromMilliseconds(Math.Max(1000, Pause.TotalMilliseconds * 2.5 + 500));

    public string Mine { get; }
    public string Theirs { get; }

    /// <summary> The other character's name as the user knows it, for the window. </summary>
    public string TheirName { get; }

    public string TheirWorld { get; }

    /// <summary> When the attempt began, in Environment.TickCount64: the other side has <see cref="Patience"/> from then on. </summary>
    public long StartedAt { get; } = Environment.TickCount64;

    /// <summary> Started from an auto-pair toast: a failure goes quietly, and the pair it makes is an auto-pair. </summary>
    public bool Auto { get; init; }

    /// <summary> The user said yes on the auto-pair toast, on either side. </summary>
    public bool Accepted { get; init; }

    /// <summary> For the checks: this attempt's key is Entwine's own whatever this computer's system can do, as under Wine. </summary>
    public bool OwnKeys { get; init; }

    /// <summary> True once this attempt's key is made, when it is Entwine's own. </summary>
    public bool UsedOwnKeys { get; private set; }

    private volatile string step = "making the key";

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

    /// <summary> The other side's promise once it is fixed; null before. </summary>
    public byte[]? TheirPromise
    {
        get
        {
            lock (gate)
                return promiseOfTheirs;
        }
    }

    /// <summary> True once the other side said yes and left, after this side had its key. </summary>
    public bool TheyAgreed => theyAgreed;

    /// <summary> The user said the words match. </summary>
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

    /// <summary> Runs the attempt until it has failed or is cancelled. </summary>
    public async Task RunAsync(CancellationToken cancel)
    {
        try
        {
            await ExchangeAsync(cancel).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
        }
        catch (Exception e) when (e is CryptographicException or FormatException or ArgumentException)
        {
            Failed(e);
            Set(PairingStage.Failed, "What came back from the Entwine server made no sense. Ask again.");
        }
        catch (Exception e)
        {
            Failed(e);
            Set(PairingStage.Failed, $"Something unexpected went wrong ({e.GetType().Name}). Ask again.");
        }
        finally
        {
            await LeaveAsync().ConfigureAwait(false);
        }
    }

    /// <summary> Says in the log what stopped the attempt and where: the user's window only says that it stopped. </summary>
    private void Failed(Exception e) => PairLog.Write($"pairing: with {TheirName} it went wrong while {step}: {PairLog.Describe(e)}");

    private async Task ExchangeAsync(CancellationToken cancel)
    {
        using var key = PairKey.Make(OwnKeys);
        if (key == null)
        {
            Set(PairingStage.Failed, "Pairing cannot work on this computer: no key exchange works on it.");
            return;
        }

        UsedOwnKeys = key.Own;
        var publicKey = key.PublicKey;
        var nonce = RandomNumberGenerator.GetBytes(PairCrypto.NonceLength);
        var promise = PairCrypto.Promise(publicKey, nonce);

        var deadline = Environment.TickCount64 + (long)Patience.TotalMilliseconds;

        step = "leaving the promise";
        if (!await PutAsync(meet.KeyMine, Gone, deadline, cancel).ConfigureAwait(false)
            || !await PutAsync(meet.PromiseMine, promise, deadline, cancel).ConfigureAwait(false))
            return;

        var kept = Environment.TickCount64;
        step = "waiting for their promise";
        Set(PairingStage.WaitingForThem);
        byte[]? theirPromise = null;
        var shown = false;

        while (true)
        {
            cancel.ThrowIfCancellationRequested();
            var now = Environment.TickCount64;
            if (now > deadline)
            {
                Set(PairingStage.Failed, shown ? "It took too long. Ask again."
                    : theirPromise == null ? $"No answer from {TheirName}. Maybe pairing is off for them, or they let nobody ask."
                    : "The Entwine server took too long. Ask again.");
                return;
            }

            if (now - kept > (long)KeepEvery.TotalMilliseconds)
            {
                kept = now;
                await mailbox.PutAsync(MailKind.Meet, meet.PromiseMine, promise, Token(meet.PromiseMine), cancel).ConfigureAwait(false);
            }

            var read = theyAgreed ? null : await mailbox.ReadAsync(MailKind.Meet, [meet.PromiseTheirs, meet.KeyTheirs], null, cancel).ConfigureAwait(false);
            if (read != null)
            {
                read.Found.TryGetValue(meet.PromiseTheirs, out var promiseBox);
                read.Found.TryGetValue(meet.KeyTheirs, out var keyBox);
                var promiseNow = promiseBox.Data is { Length: PairCrypto.PromiseLength } ? promiseBox.Data : null;

                if (theirPromise == null && promiseBox.Data is { Length: 1 } answer && answer[0] == Declined[0])
                {
                    Set(PairingStage.Failed, $"{TheirName} said no. If that was a slip, they can ask you.");
                    return;
                }

                if (theirPromise != null && (promiseNow == null || !CryptographicOperations.FixedTimeEquals(promiseNow, theirPromise)))
                {
                    if (shown && promiseBox.Data is { Length: 1 } mark && mark[0] == Agreed[0])
                    {
                        theyAgreed = true;
                    }
                    else
                    {
                        Set(PairingStage.Failed, "They cancelled or started again. Ask them again.");
                        return;
                    }
                }

                if (theirPromise == null && promiseNow != null)
                {
                    theirPromise = promiseNow;
                    lock (gate)
                        promiseOfTheirs = promiseNow;
                    deadline = Math.Max(deadline, Environment.TickCount64 + (long)KeysWithin.TotalMilliseconds);
                    step = "swapping the keys";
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

                    if (!PairCrypto.CanAgree(theirPublic, publicKey))
                    {
                        Set(PairingStage.Failed, "The key that arrived is not one to pair with. Somebody may be interfering; do not pair right now.");
                        return;
                    }

                    step = "agreeing on the secret";
                    var (agreed, compare) = PairCrypto.Agree(key, publicKey, nonce, theirPublic, theirNonce, Mine, Theirs);
                    lock (gate)
                    {
                        secret = agreed;
                        words = compare;
                        stage = PairingStage.Compare;
                        problem = string.Empty;
                    }

                    shown = true;
                    step = "keeping the words up";
                    deadline = Environment.TickCount64 + (long)CompareTime.TotalMilliseconds;
                }
            }

            await Task.Delay(Pause, cancel).ConfigureAwait(false);
        }
    }

    /// <summary> Writes a meeting box, trying again while the mailbox cannot be reached. </summary>
    private async Task<bool> PutAsync(string address, byte[] data, long deadline, CancellationToken cancel)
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
                    Set(PairingStage.Failed, "The Entwine server did not take it. It may be full. Try again in a little while.");
                    return false;
            }

            if (Environment.TickCount64 > deadline)
            {
                Set(PairingStage.Failed, "The Entwine server cannot be reached.");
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
        }
    }
}
