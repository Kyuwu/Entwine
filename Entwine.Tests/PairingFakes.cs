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
            return Task.FromResult(PutResult.Stored);
        }
    }

    public Task<MailRead?> ReadAsync(MailKind kind, IReadOnlyList<string> addresses, IReadOnlyDictionary<string, string>? have, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        if (!Reachable)
            return Task.FromResult<MailRead?>(null);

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

        return Task.FromResult<MailRead?>(read);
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
