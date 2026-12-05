using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary>
/// A mailbox that lives in memory, with the same rule as the real one: whoever writes a box first is the only
/// one who may write it again. It can also be made to go silent, to say no, or to meddle with what passes through it.
/// With <see cref="Online"/> set it also counts who is online, as a newer mailbox does; left null it is an older one.
/// </summary>
internal sealed class MemoryMailbox : IMailbox, IOnlineCount, ILiveMail
{
    /// <summary> True: it carries live boxes, as a newer mailbox does. Left false it is an older one, which is never asked for any. </summary>
    public bool Live { get; set; }

    public bool CarriesLive => Live;

    /// <summary>
    /// The mailbox's own clock, in milliseconds, for live boxes: with one, a read says how long ago each live box was
    /// written, and one not written for <see cref="LiveLasts"/> is gone, as on the real mailbox.
    /// </summary>
    public Func<long>? Clock { get; set; }

    public static readonly TimeSpan LiveLasts = TimeSpan.FromSeconds(20);

    /// <summary> Lets a test lie about how old a live box is, as a mailbox that plays an old one back would: gets the true age, returns the one told. </summary>
    public Func<string, int, int>? AgeTold;

    /// <summary> How many writes and reads were for live boxes. </summary>
    public int LivePuts, LiveReads;

    private readonly Dictionary<string, long> writtenAt = new(StringComparer.Ordinal);

    /// <summary> How many it says are online, besides those who checked in; null: it does not count, as an older mailbox. </summary>
    public int? Online { get; set; }

    /// <summary> The tokens that checked in and have not checked out, and how often anybody checked in or out. </summary>
    public readonly HashSet<string> CheckedIn = new(StringComparer.Ordinal);
    public int CheckIns;

    public bool CountsOnline => Online != null;

    public Task<int?> OnlineAsync(string token, bool gone, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        if (Online is not { } others || !Reachable)
            return Task.FromResult<int?>(null);

        lock (gate)
        {
            CheckIns++;
            if (gone)
                CheckedIn.Remove(token);
            else
                CheckedIn.Add(token);
            return Task.FromResult<int?>(others + CheckedIn.Count);
        }
    }

    private readonly Dictionary<string, (byte[] Data, string Owner, int Version)> boxes = new(StringComparer.Ordinal);
    private readonly object gate = new();

    public bool Reachable = true;
    public int Puts;
    public int Reads;

    /// <summary> How often it was asked to read, answered or not. </summary>
    public int Asked;

    /// <summary> Lets a test stand in the middle: gets the kind, the address and the stored bytes, returns what the reader is given. </summary>
    public Func<MailKind, string, byte[], byte[]>? OnRead;

    /// <summary> Lets a test answer a write in the mailbox's place: gets the kind and the address, and what it returns is the answer, with nothing stored. Null: as usual. </summary>
    public Func<MailKind, string, PutResult?>? PutAnswer;

    private static string Key(MailKind kind, string address) => $"{kind}/{address}";

    public Task<PutResult> PutAsync(MailKind kind, string address, byte[] data, string token, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        if (!Reachable)
            return Task.FromResult(PutResult.Unreachable);

        lock (gate)
        {
            Puts++;
            if (PutAnswer?.Invoke(kind, address) is { } answer)
                return Task.FromResult(answer);

            var key = Key(kind, address);
            if (boxes.TryGetValue(key, out var existing) && existing.Owner != token)
                return Task.FromResult(PutResult.NotYours);

            boxes[key] = ((byte[])data.Clone(), token, existing.Version + 1);
            if (kind == MailKind.Live)
            {
                LivePuts++;
                writtenAt[key] = Clock?.Invoke() ?? 0;
            }
        }

        Wrote();
        return Task.FromResult(PutResult.Stored);
    }

    /// <summary> Like the real mailbox: a read that asks to be held is kept until one of its boxes is written. Off, it answers at once. </summary>
    public bool Holds;

    /// <summary> How many reads are being held right now. </summary>
    public int Holding;

    /// <summary> The longest hold any read asked for. </summary>
    public TimeSpan LongestHoldAsked;

    private TaskCompletionSource written = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private void Wrote()
    {
        TaskCompletionSource was;
        lock (gate)
        {
            was = written;
            written = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        was.TrySetResult();
    }

    public async Task<MailRead?> ReadAsync(MailKind kind, IReadOnlyList<string> addresses, IReadOnlyDictionary<string, string>? have, CancellationToken cancel, TimeSpan hold = default)
    {
        if (hold > LongestHoldAsked)
            LongestHoldAsked = hold;

        var held = Stopwatch.StartNew();
        while (true)
        {
            Task change;
            lock (gate)
                change = written.Task;

            // What is left of the hold is worked out once: worked out a second time, it could already be below nothing.
            var read = Look(kind, addresses, have, cancel);
            var left = hold - held.Elapsed;
            if (read == null || read.Found.Count > 0 || !Holds || left < TimeSpan.FromMilliseconds(1))
                return read;

            Interlocked.Increment(ref Holding);
            try
            {
                await change.WaitAsync(left, cancel).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                // Nothing was written in time: the next look says so.
            }
            finally
            {
                Interlocked.Decrement(ref Holding);
            }
        }
    }

    private MailRead? Look(MailKind kind, IReadOnlyList<string> addresses, IReadOnlyDictionary<string, string>? have, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        Interlocked.Increment(ref Asked);
        if (!Reachable)
            return null;

        var read = new MailRead();
        lock (gate)
        {
            Reads++;
            if (kind == MailKind.Live)
                LiveReads++;
            foreach (var address in addresses)
            {
                if (!boxes.TryGetValue(Key(kind, address), out var box))
                    continue;

                // A live box says how old it is, and is gone when it was not written for a while.
                if (kind == MailKind.Live && Clock != null)
                {
                    var age = Clock() - (writtenAt.TryGetValue(Key(kind, address), out var at) ? at : 0);
                    if (age > (long)LiveLasts.TotalMilliseconds)
                    {
                        boxes.Remove(Key(kind, address));
                        continue;
                    }

                    read.Ages[address] = AgeTold?.Invoke(address, (int)age) ?? (int)age;
                }

                var tag = box.Version.ToString();
                if (have != null && have.TryGetValue(address, out var known) && known == tag)
                    read.Same.Add(address);
                else
                    read.Found[address] = (tag, OnRead?.Invoke(kind, address, box.Data) ?? box.Data);
            }
        }

        return read;
    }

    /// <summary> What is in a box right now, or null. </summary>
    public byte[]? Peek(MailKind kind, string address)
    {
        lock (gate)
            return boxes.TryGetValue(Key(kind, address), out var box) ? box.Data : null;
    }

    /// <summary> Puts something in a box as somebody else would, whoever held it before. </summary>
    public void Plant(MailKind kind, string address, byte[] data, string owner = "a stranger's token")
    {
        lock (gate)
        {
            boxes.TryGetValue(Key(kind, address), out var existing);
            boxes[Key(kind, address)] = ((byte[])data.Clone(), owner, existing.Version + 1);
            if (kind == MailKind.Live)
            {
                LivePuts++;
                writtenAt[Key(kind, address)] = Clock?.Invoke() ?? 0;
            }
        }

        Wrote();
    }

    public void Remove(MailKind kind, string address)
    {
        lock (gate)
            boxes.Remove(Key(kind, address));
    }
}
