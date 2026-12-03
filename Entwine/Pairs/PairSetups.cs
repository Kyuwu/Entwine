using System;
using System.Collections.Generic;
using Entwine.Deform;

namespace Entwine.Pairs;

/// <summary> Where the setup a character is using right now came from. </summary>
internal enum SetupSource
{
    /// <summary> No setup at all: the character takes no part. </summary>
    None,

    /// <summary> The user's own character, set up by the user. </summary>
    Mine,

    /// <summary> Sent by the character's own player, through a sync plugin. </summary>
    Pair,

    /// <summary> Set up by hand on this computer for somebody else's character. </summary>
    Debug,
}

/// <summary> One setup that arrived for another player's character. </summary>
internal sealed class ReceivedSetup
{
    public int ObjectIndex;

    /// <summary> Which character it belongs to. Zero until the object at that index has been looked at. </summary>
    public ulong GameObjectId;

    public string Name = string.Empty;
    public CharacterSetup Setup = new();
    public string Code = string.Empty;

    /// <summary> When it arrived, in milliseconds of <see cref="Environment.TickCount64"/>. </summary>
    public long ReceivedAt;

    /// <summary> When it last arrived different from what was held before: the moment worth a word in the window. </summary>
    public long ChangedAt;

    public bool Settled => GameObjectId != 0;
}

/// <summary>
/// The setups other players sent for their own characters. A sync plugin hands them over by object table index;
/// each one is then tied to the character that sits at that index, so it can never end up on whoever takes the
/// index over later. Nothing here is saved: when the character goes, its setup goes.
/// </summary>
internal sealed class PairSetups
{
    public const int MaxEntries = 64;
    public const int MaxObjectIndex = 1023;

    /// <summary> How long a setup may wait for its character to show up at the index before it is dropped. </summary>
    public const long WaitForCharacterMs = 5000;

    // GPose shows copies of the characters from this index on; a copy carries its original's name.
    private const int GPoseFirst = 200;

    private readonly Dictionary<int, ReceivedSetup> byIndex = new();
    private readonly List<int> scratch = new();

    /// <summary> Goes up with every change, so a reader can tell cheaply whether to look again. </summary>
    public int Version { get; private set; }

    public int Count => byIndex.Count;

    public IEnumerable<ReceivedSetup> All => byIndex.Values;

    /// <summary>
    /// Takes a setup for the character at an index. An empty code takes the setup away again. A code that cannot
    /// be read also takes it away: what the other side sent last is then unknown, and nothing is safer than stale.
    /// </summary>
    public bool Set(int objectIndex, string? code, long now, out string problem)
    {
        problem = string.Empty;
        if (objectIndex < 0 || objectIndex > MaxObjectIndex)
        {
            problem = "That is not a character's place in the object table.";
            return false;
        }

        code = (code ?? string.Empty).Trim();
        if (code.Length == 0)
        {
            Clear(objectIndex);
            return true;
        }

        if (!ShareCode.TryDecode(code, out var setup, out problem))
        {
            Clear(objectIndex);
            return false;
        }

        if (byIndex.TryGetValue(objectIndex, out var entry))
        {
            // The same code again keeps the same setup object, so links in progress carry on undisturbed.
            if (!string.Equals(entry.Code, code, StringComparison.Ordinal))
            {
                entry.Setup = setup;
                entry.Code = code;
                entry.ChangedAt = now;
            }
        }
        else
        {
            if (byIndex.Count >= MaxEntries)
            {
                problem = "Too many setups are held already.";
                return false;
            }

            entry = new ReceivedSetup { ObjectIndex = objectIndex, Setup = setup, Code = code, ChangedAt = now };
            byIndex[objectIndex] = entry;
        }

        // Who sits at the index is looked up afresh: the sender may mean a new character there.
        entry.GameObjectId = 0;
        entry.Name = string.Empty;
        entry.ReceivedAt = now;
        Version++;
        return true;
    }

    public bool Clear(int objectIndex)
    {
        if (!byIndex.Remove(objectIndex))
            return false;

        Version++;
        return true;
    }

    /// <summary> True while exactly this code is held for the index. </summary>
    public bool Holds(int objectIndex, string code)
        => byIndex.TryGetValue(objectIndex, out var entry) && string.Equals(entry.Code, code, StringComparison.Ordinal);

    public void ClearAll()
    {
        if (byIndex.Count == 0)
            return;

        byIndex.Clear();
        Version++;
    }

    /// <summary>
    /// Ties each setup to the character at its index and drops the ones whose character has gone.
    /// <paramref name="lookup"/> tells who is at an index right now, or null when nobody is.
    /// </summary>
    public void Settle(Func<int, (ulong Id, string Name)?> lookup, long now)
    {
        if (byIndex.Count == 0)
            return;

        scratch.Clear();
        foreach (var (index, entry) in byIndex)
        {
            var here = lookup(index);
            if (!entry.Settled)
            {
                if (here is { Id: not 0 } found)
                {
                    entry.GameObjectId = found.Id;
                    entry.Name = found.Name ?? string.Empty;
                    Version++;
                }
                else if (now - entry.ReceivedAt > WaitForCharacterMs)
                {
                    scratch.Add(index);
                }
            }
            else if (here == null || here.Value.Id != entry.GameObjectId)
            {
                scratch.Add(index);
            }
        }

        foreach (var index in scratch)
            byIndex.Remove(index);

        if (scratch.Count > 0)
            Version++;
    }

    /// <summary> The setup sent for exactly this character, or null. </summary>
    public ReceivedSetup? Find(int objectIndex, ulong gameObjectId, string name)
    {
        if (gameObjectId != 0 && byIndex.TryGetValue(objectIndex, out var entry) && entry.GameObjectId == gameObjectId)
            return entry;

        // A character picked while in GPose is a copy with its own index; its original is found by name.
        if (objectIndex >= GPoseFirst && !string.IsNullOrEmpty(name))
        {
            foreach (var candidate in byIndex.Values)
            {
                if (candidate.Settled && string.Equals(candidate.Name, name, StringComparison.Ordinal))
                    return candidate;
            }
        }

        return null;
    }
}
