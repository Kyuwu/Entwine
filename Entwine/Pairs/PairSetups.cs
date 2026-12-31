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

/// <summary> How far a setup that arrived is gone by. </summary>
internal enum Trust
{
    /// <summary> A pair's: all of it. </summary>
    Pair,

    /// <summary> A light pair's, with adult content on with everyone on both sides: all of it, but it is no pair where only pairs count. </summary>
    Light,

    /// <summary> Any other light pair's: only what is for everyone. </summary>
    Stranger,
}

/// <summary> One setup that arrived for another player's character. </summary>
internal sealed class ReceivedSetup
{
    public int ObjectIndex;

    /// <summary> Which character it belongs to. </summary>
    public ulong GameObjectId;

    public string Name = string.Empty;
    public CharacterSetup Setup = new();
    public string Code = string.Empty;

    /// <summary> How far it is gone by. </summary>
    public Trust Trust;

    /// <summary> How close the user lets whoever sent it come. </summary>
    public Pairing.PairClose Close = Pairing.PairClose.All;

    /// <summary> Who sent it, as pairs are named: the owner's for a companion's. Empty for one another plugin handed over. </summary>
    public string Whose = string.Empty;

    /// <summary> When it arrived, in milliseconds of <see cref="Environment.TickCount64"/>. </summary>
    public long ReceivedAt;

    /// <summary> When it last arrived different from what was held before: the moment worth a word in the window. </summary>
    public long ChangedAt;

    public bool Settled => GameObjectId != 0;
}

/// <summary> The setups other players sent for their own characters. </summary>
internal sealed class PairSetups
{
    public const int MaxEntries = 64;
    public const int MaxObjectIndex = 1023;

    /// <summary> How long a setup may wait for its character to show up at the index before it is dropped. </summary>
    public const long WaitForCharacterMs = 5000;

    private const int GPoseFirst = 200;

    private readonly Dictionary<int, ReceivedSetup> byIndex = new();
    private readonly List<int> scratch = new();

    /// <summary> Goes up with every change, so a reader can tell cheaply whether to look again. </summary>
    public int Version { get; private set; }

    public int Count => byIndex.Count;

    public IEnumerable<ReceivedSetup> All => byIndex.Values;

    /// <summary> Takes a setup for the character at an index. What the user does not let them do ("close") is cut out of it here, as theirs may be an Entwine that does not know of it. </summary>
    public bool Set(int objectIndex, string? code, long now, out string problem, Trust trust = Trust.Pair, Pairing.PairClose close = Pairing.PairClose.All, string whose = "")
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

        // Theirs could be a changed Entwine that sends more than it should.
        if (trust == Trust.Stranger)
            setup = ShareCode.ForStrangers(setup);
        setup = ShareCode.CutFor(setup, close);

        if (byIndex.TryGetValue(objectIndex, out var entry))
        {
            if (!string.Equals(entry.Code, code, StringComparison.Ordinal) || entry.Trust != trust || entry.Close != close)
            {
                entry.Setup = setup;
                entry.Code = code;
                (entry.Trust, entry.Close) = (trust, close);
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

            entry = new ReceivedSetup { ObjectIndex = objectIndex, Setup = setup, Code = code, Trust = trust, Close = close, ChangedAt = now };
            byIndex[objectIndex] = entry;
        }

        entry.GameObjectId = 0;
        entry.Name = string.Empty;
        entry.Whose = whose;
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

    /// <summary> Ties each setup to the character at its index and drops the ones whose character has gone. </summary>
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
