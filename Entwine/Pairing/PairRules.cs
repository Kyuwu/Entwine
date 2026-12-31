using System;
using System.Collections.Generic;

namespace Entwine.Pairing;

/// <summary> The user's choices for each pair: read by everything that sends to them or takes something from them. The lists are never changed in place, as other threads read them. </summary>
internal static class PairRules
{
    /// <summary> The usual choices: what every pair may do that nothing was picked for. </summary>
    private static readonly PairRule Usual = new();

    /// <summary> For the checks: the clock pauses go by, in milliseconds since 1970. </summary>
    internal static Func<long> Now { get; set; } = static () => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    private static PairRule? Find(Configuration config, string mine, string identity)
    {
        PairRule? found = null;
        foreach (var rule in config.PairRules ?? [])
        {
            if (!string.Equals(rule.Identity, identity, StringComparison.Ordinal))
                continue;
            if (string.Equals(rule.Mine, mine, StringComparison.Ordinal))
                return rule;
            if (rule.Mine.Length == 0 || mine.Length == 0)
                found ??= rule;
        }

        return found;
    }

    /// <summary> What counts for everyone without choices of their own. </summary>
    public static PairRule ForRest(Configuration config) => Find(config, string.Empty, string.Empty) ?? Usual;

    /// <summary> What counts for this person: their own choices, or else everyone's. Old choices for somebody who is no pair any more only count as far as everyone's allow too. </summary>
    public static PairRule For(Configuration config, string mine, string identity)
        => Find(config, mine, identity) is not { Own: true } own ? ForRest(config) : IsLinked(config, mine, identity) ? own : Lesser(own, ForRest(config));

    private static bool IsLinked(Configuration config, string mine, string identity)
    {
        foreach (var link in config.Links ?? [])
        {
            if (link.Identity == identity && (mine.Length == 0 || link.IsFor(mine)))
                return true;
        }

        return false;
    }

    /// <summary> What both allow; the first one itself where it allows no more than the other. </summary>
    private static PairRule Lesser(PairRule own, PairRule other)
    {
        if (own.Close <= other.Close && own.Cum <= other.Cum && (own.NoPlays || !other.NoPlays))
            return own;

        var both = own.Copy();
        (both.Close, both.Cum, both.NoPlays) = ((PairClose)Math.Min((int)own.Close, (int)other.Close), (PairCum)Math.Min((int)own.Cum, (int)other.Cum), own.NoPlays || other.NoPlays);
        return both;
    }

    /// <summary> Somebody who was no pair becomes one: a no from before stays, and what was allowed then counts only as far as everyone's choices allow now. </summary>
    public static void PairedAnew(Configuration config, string mine, string identity)
    {
        if (!IsOwn(config, mine, identity))
            return;

        var rest = ForRest(config);
        Change(config, mine, identity, rule =>
        {
            var both = Lesser(rule, rest);
            (rule.Close, rule.Cum, rule.NoPlays) = (both.Close, both.Cum, both.NoPlays);
        });
    }

    /// <summary> The least that was picked for anybody: what goes out by a road that can't tell people apart. With somebody paused that is nothing to touch at all. </summary>
    public static (PairClose Close, PairCum Cum) Least(Configuration config)
    {
        var rest = ForRest(config);
        var (close, cum) = (rest.Close, rest.Cum);
        foreach (var rule in config.PairRules ?? [])
        {
            if (rule.PausedAt(Now()))
                close = PairClose.HandsOff;
            if (rule.Own)
                (close, cum) = ((PairClose)Math.Min((int)close, (int)rule.Close), (PairCum)Math.Min((int)cum, (int)rule.Cum));
        }

        return (close, cum);
    }

    /// <summary> True when the user picked something for this person alone. </summary>
    public static bool IsOwn(Configuration config, string mine, string identity) => Find(config, mine, identity) is { Own: true };

    /// <summary> When this person's pause is over: 0 while there is none, <see cref="PairRule.Forever"/> for one without an end. </summary>
    public static long PausedUntil(Configuration config, string mine, string identity)
        => Find(config, mine, identity) is { } rule && rule.PausedAt(Now()) ? rule.PausedUntil : 0;

    public static bool Paused(Configuration config, string mine, string identity) => PausedUntil(config, mine, identity) != 0;

    /// <summary> True when a setup another plugin hands over for a character of this name is not used: the user paused them, or lets them less close than that road can say. </summary>
    public static bool Bars(Configuration config, string name) => ForRest(config).Close < PairClose.All || Limited(config, name);

    /// <summary> True for a character of this name whom the user paused, or lets less close by choices of their own. </summary>
    public static bool Limited(Configuration config, string name)
    {
        foreach (var rule in config.PairRules ?? [])
        {
            if (rule.Identity.Length > name.Length && rule.Identity[name.Length] == '@' && rule.Identity.StartsWith(name, StringComparison.Ordinal)
                && (rule.PausedAt(Now()) || rule is { Own: true, Close: < PairClose.All }))
                return true;
        }

        return false;
    }

    /// <summary> How far the cum of a character of this name may go on the user, for one only another plugin tells of: with more of that name the least of what was picked for them. </summary>
    public static PairCum CumNamed(Configuration config, string name)
    {
        PairRule? least = null;
        foreach (var rule in config.PairRules ?? [])
        {
            if (rule.Own && rule.Identity.Length > name.Length && rule.Identity[name.Length] == '@' && rule.Identity.StartsWith(name, StringComparison.Ordinal)
                && (least == null || CumOf(rule) < CumOf(least)))
                least = rule;
        }

        return CumOf(least ?? ForRest(config));
    }

    /// <summary> How far cum may go by these choices: nowhere with somebody with whom nothing for adults happens. </summary>
    public static PairCum CumOf(PairRule rule) => rule.Close == PairClose.All ? rule.Cum : PairCum.Nowhere;

    /// <summary> Which of a pair's animations play, as far as the user picked. Nothing starts by itself for somebody who may not touch the user. </summary>
    public static PairPlays Plays(Configuration config, PairLink link)
    {
        var rule = For(config, link.Mine, link.Identity);
        if (rule.NoPlays)
            return PairPlays.Never;
        if (link.Light || rule.Close == PairClose.HandsOff || link.Yes <= PairPlays.Ask || !Enum.IsDefined(link.Yes))
            return PairPlays.Ask;
        return rule.Close < PairClose.All ? PairPlays.Everyday : link.Yes;
    }

    /// <summary> Changes what is picked for a person, or with an empty identity for everyone else. "own": theirs alone from now on, starting from what counted for them so far. </summary>
    public static void Change(Configuration config, string mine, string identity, Action<PairRule> change, bool own = true)
    {
        var had = Find(config, mine, identity);
        var next = had?.Copy() ?? new PairRule { Identity = identity, Mine = identity.Length > 0 ? mine : string.Empty };
        if (own && identity.Length > 0 && !next.Own)
        {
            var rest = ForRest(config);
            (next.Own, next.Close, next.NoPlays, next.Cum) = (true, rest.Close, rest.NoPlays, rest.Cum);
        }

        change(next);
        var rules = new List<PairRule>(config.PairRules ?? []);
        if (had != null)
            rules.Remove(had);
        if (!next.Empty)
            rules.Add(next);
        config.PairRules = rules;
    }
}
