using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary>
/// A mailbox that lives in memory, with the same rule as the real one: whoever writes a box first is the only
/// one who may write it again. It can also be made to go silent, or to meddle with what passes through it.
/// </summary>
internal sealed class MemoryMailbox : IMailbox
{
    private readonly Dictionary<string, (byte[] Data, string Owner, int Version)> boxes = new(StringComparer.Ordinal);
    private readonly object gate = new();

    public bool Reachable = true;
    public int Puts;
    public int Reads;

    /// <summary> How often it was asked to read, answered or not. </summary>
    public int Asked;

    /// <summary> Lets a test stand in the middle: gets the kind, the address and the stored bytes, returns what the reader is given. </summary>
    public Func<MailKind, string, byte[], byte[]>? OnRead;

    /// <summary> Lets a test change what is stored when somebody writes. </summary>
    public Func<MailKind, string, byte[], byte[]>? OnPut;

    private static string Key(MailKind kind, string address) => $"{kind}/{address}";

    public Task<PutResult> PutAsync(MailKind kind, string address, byte[] data, string token, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        if (!Reachable)
            return Task.FromResult(PutResult.Unreachable);

        lock (gate)
        {
            Puts++;
            var key = Key(kind, address);
            if (boxes.TryGetValue(key, out var existing) && existing.Owner != token)
                return Task.FromResult(PutResult.NotYours);

            var stored = OnPut?.Invoke(kind, address, data) ?? data;
            boxes[key] = ((byte[])stored.Clone(), token, existing.Version + 1);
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

        var until = DateTime.UtcNow + hold;
        while (true)
        {
            Task change;
            lock (gate)
                change = written.Task;

            var read = Look(kind, addresses, have, cancel);
            if (read == null || read.Found.Count > 0 || !Holds || DateTime.UtcNow >= until)
                return read;

            Interlocked.Increment(ref Holding);
            try
            {
                await change.WaitAsync(until - DateTime.UtcNow, cancel).ConfigureAwait(false);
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
            foreach (var address in addresses)
            {
                if (!boxes.TryGetValue(Key(kind, address), out var box))
                    continue;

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
            boxes[Key(kind, address)] = (data, owner, existing.Version + 1);
        }

        Wrote();
    }

    public void Remove(MailKind kind, string address)
    {
        lock (gate)
            boxes.Remove(Key(kind, address));
    }

    public int Count
    {
        get
        {
            lock (gate)
                return boxes.Count;
        }
    }
}
