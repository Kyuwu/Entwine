using System;
using System.Collections.Generic;

namespace Entwine.Pairing;

/// <summary> Why somebody is kept away. The numbers are saved. </summary>
public enum KeptWhy
{
    /// <summary> Kept away before the reason was saved, up to 1.10.0. </summary>
    Before = 0,

    /// <summary> The user removed the pair. </summary>
    Removed = 1,

    /// <summary> The user said no to pairing with somebody their sync plugin syncs them with. </summary>
    SaidNo = 2,

    /// <summary> That question got no answer in time. </summary>
    RanOut = 3,

    /// <summary> The user sent away somebody they met through Everyone. </summary>
    SentAway = 4,
}

/// <summary> Somebody the user keeps away, with their world and the reason. </summary>
public sealed class KeptOne
{
    public string Identity { get; set; } = string.Empty;
    public string World { get; set; } = string.Empty;
    public KeptWhy Why { get; set; }
}

/// <summary> The one list of who is kept away: Entwine asks nobody on it by itself, and makes no pair with them without a question. They may still ask the user, and the user them. </summary>
internal sealed partial class PairService
{
    /// <summary> True for somebody on that list. </summary>
    public bool IsKeptAway(string identity) => (config.AutoPairSkip ?? []).Contains(identity) || (config.EveryoneSkip ?? []).Contains(identity);

    /// <summary> Everybody on it, the latest first. </summary>
    public List<KeptOne> KeptAway
    {
        get
        {
            var all = new List<KeptOne>();
            foreach (var identity in config.AutoPairSkip ?? [])
                all.Add((config.KeptFor ?? []).Find(one => one.Identity == identity) ?? new KeptOne { Identity = identity });
            all.Reverse();
            return all;
        }
    }

    /// <summary> Keeps somebody away until the user lets them back. Both lists hold them, as an older Entwine goes by the one for its question and by the other for Everyone. </summary>
    public void KeepAway(string identity, KeptWhy why)
    {
        if (Keep(identity, why, WorldOf(identity)))
            config.SaveNow();
        lastTick = 0;
    }

    /// <summary> Puts them on the lists without saving. False when they are on them already. </summary>
    private bool Keep(string identity, KeptWhy why, string world)
    {
        strangers?.Forget(identity);
        if (IsKeptAway(identity))
            return false;

        FileLog.Write($"pairing: {NameOf(identity)} is kept away ({why})");
        config.KeptFor = [.. (config.KeptFor ?? []).FindAll(one => one.Identity != identity), new KeptOne { Identity = identity, World = world, Why = why }];
        config.AutoPairSkip = [.. config.AutoPairSkip ?? [], identity];
        config.EveryoneSkip = [.. config.EveryoneSkip ?? [], identity];
        return true;
    }

    /// <summary> Lets one of them back, or everybody. </summary>
    public void LetBack(string? identity = null)
    {
        var kept = identity == null ? Math.Max((config.AutoPairSkip ?? []).Count, (config.EveryoneSkip ?? []).Count) : IsKeptAway(identity) ? 1 : 0;
        if (kept == 0)
            return;

        FileLog.Write(identity == null ? $"pairing: {Windows.Words.Count(kept, "player")} kept away let back" : $"pairing: {NameOf(identity)} is not kept away any more");
        config.AutoPairSkip = [.. (config.AutoPairSkip ?? []).FindAll(Stays)];
        config.EveryoneSkip = [.. (config.EveryoneSkip ?? []).FindAll(Stays)];
        config.KeptFor = [.. (config.KeptFor ?? []).FindAll(one => Stays(one.Identity))];
        config.SaveNow();
        lastTick = 0;

        bool Stays(string who) => identity != null && who != identity;
    }

    /// <summary> Takes back that a pair was removed: they are a pair again as they were, with what they share. False once there is another with the same player, or no room. </summary>
    public bool PutBack(PairLink link)
    {
        var links = config.Links ?? [];
        if (links.Exists(old => old.Identity == link.Identity && old.Mine == link.Mine) || !HasRoom(link.Mine, link.Identity, out _))
            return false;

        config.Links = [.. links, link];
        FileLog.Write($"pairing: {link.Name} is a pair again, the user took back that they were removed");
        LetBack(link.Identity);
        config.SaveNow();
        lastTick = 0;
        return true;
    }

    /// <summary> The world of somebody the service knows of, empty for anybody else. </summary>
    private string WorldOf(string identity)
        => LinkOf(identity)?.World is { Length: > 0 } world ? world : near.TryGetValue(identity, out var seen) || here.TryGetValue(identity, out seen) || autoSeen.TryGetValue(identity, out seen) ? seen.WorldName : string.Empty;
}
