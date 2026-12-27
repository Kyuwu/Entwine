using System;
using System.Collections.Generic;
using System.Linq;

namespace Entwine.Pairing;

/// <summary> The stage Everyone: light pairs, made without a question with whoever near is on it too (<see cref="Strangers"/>), and what they are good for. </summary>
internal sealed partial class PairService
{
    /// <summary> True for a light pair, made without a question. </summary>
    public bool IsLight(string identity) => lights.ContainsKey(identity);

    /// <summary> The light pairs near the user, the nearest first, each with whether both have adult content on with everyone. </summary>
    public List<(PairLink Link, bool Grown)> LightsHere
        => [.. lights.Values.Where(link => here.ContainsKey(link.Identity)).OrderBy(link => here[link.Identity].Distance).Select(link => (link, BothGrown(link.Identity)))];

    /// <summary> Somebody in sight as last seen, a pair or a light one; null for anybody else. </summary>
    public Seen? SeenHere(string identity) => here.TryGetValue(identity, out var seen) ? seen : null;

    /// <summary> The user has adult content on with everyone. </summary>
    private bool GrownHere => config.EveryoneAdult && config.AdultContent;

    /// <summary> Both the user and this light pair have adult content on with everyone. </summary>
    private bool BothGrown(string identity) => GrownHere && sync?.GrownOf(identity) == true;

    /// <summary> How far what comes from this one is gone by, their companions included. </summary>
    private Pairs.Trust TrustOf(string identity) => !lights.ContainsKey(identity) ? Pairs.Trust.Pair : BothGrown(identity) ? Pairs.Trust.Light : Pairs.Trust.Stranger;

    /// <summary> True for anybody a setup comes from: a pair, or a light one. </summary>
    private bool LinkedWith(string identity) => lights.ContainsKey(identity) || IsPaired(identity);

    /// <summary> True when the user already has a pair with this player, for the character logged in: a real one that does not rest. </summary>
    public bool IsPaired(string identity)
    {
        foreach (var link in config.Links ?? [])
        {
            if (link.Identity == identity && link.IsFor(Identity) && !config.Rests(link))
                return true;
        }

        return false;
    }

    /// <summary> True while light pairs are made: the stage is Everyone, the mailbox has the boxes for it, and the user is in no duty or fight. </summary>
    public bool EveryoneOn => config.Stage == PairStage.Everyone && EveryoneFits == true && config.Paused.Length == 0;

    /// <summary> Whether the mailbox in use has the brief boxes light pairs need: null before it answered. </summary>
    public bool? EveryoneFits => mailbox is IBriefMail { KeepsBrief: true } ? true : Answer() == true ? false : null;

    /// <summary> Somebody else holds the place where the user's mark for everyone goes. </summary>
    public bool EveryoneTaken => strangers?.Taken == true;

    private readonly List<NearbyPlayer> maybeLights = new();

    /// <summary> Light pairs in sight whose setup did not come, by identity: since when, and 0 once the log was told. </summary>
    private readonly Dictionary<string, long> silentLights = new(StringComparer.Ordinal);

    /// <summary> A mark says that somebody is on Everyone, and then nothing of theirs opens: the log is told once. The two may not come to the same secret, which nobody would see otherwise. </summary>
    private void NoteSilentLights(long now)
    {
        foreach (var gone in new List<string>(silentLights.Keys))
        {
            if (!lights.ContainsKey(gone) || !here.ContainsKey(gone))
                silentLights.Remove(gone);
        }

        foreach (var (who, link) in lights)
        {
            if (!here.ContainsKey(who))
                continue;

            if (sync?.ReceivedOf(who) != null)
            {
                silentLights.Remove(who);
            }
            else if (!silentLights.TryGetValue(who, out var since))
            {
                silentLights[who] = now;
            }
            else if (since != 0 && now - since > 30_000)
            {
                silentLights[who] = 0;
                FileLog.Write($"pairing: {link.Name} is on Everyone, but nothing of theirs came in half a minute");
            }
        }
    }

    /// <summary> The pairs with the light ones behind them, after telling the marks who is near. </summary>
    private List<PairLink> WithLights(List<PairLink> links, List<Seen>? players, Seen? me)
    {
        // One that the other side ended is a pair on the user's list only: there Everyone may go on, once theirs says so too (Strangers.ProveAsync).
        bool Stands(string who) => links.Exists(link => link.Identity == who && link.IsFor(Identity) && StatusOf(link).Received is not { Length: 0 });
        maybeLights.Clear();
        var on = EveryoneOn && Identity.Length > 0;
        if (on && players != null)
        {
            // Who is one already stays it unless somebody is clearly nearer.
            var skip = config.EveryoneSkip ?? [];
            var all = players.Where(seen => seen.Distance <= NearEnough && seen.Identity != Identity && !skip.Contains(seen.Identity) && !Stands(seen.Identity))
                .OrderBy(seen => seen.Distance - (lights.ContainsKey(seen.Identity) ? 5f : 0f));
            foreach (var seen in all)
            {
                if (maybeLights.Count >= Strangers.MaxNearby)
                    break;
                maybeLights.Add(new NearbyPlayer(seen.Identity, seen.Name, seen.WorldName, seen.GameObjectId, links.Exists(link => link.Identity == seen.Identity && link.IsFor(Identity))));
            }
        }

        strangers!.Update(Identity, device, maybeLights, on, me?.GameObjectId ?? 0);
        lights.Clear();
        foreach (var link in strangers.Links)
        {
            // One made a moment ago with somebody who is a real pair by now, or was sent away, is none.
            if (link.Mine == Identity && !(config.EveryoneSkip ?? []).Contains(link.Identity) && !Stands(link.Identity))
                lights.TryAdd(link.Identity, link);
        }

        // One link with each: the ended one waits on the user's list, for as long as the light one lasts.
        aside.Clear();
        if (lights.Count == 0)
            return links;

        var both = new List<PairLink>(links.Count + lights.Count);
        foreach (var link in links)
        {
            if (link.IsFor(Identity) && lights.ContainsKey(link.Identity))
                aside[link.Identity] = link.Secret;
            else
                both.Add(link);
        }

        both.AddRange(lights.Values);
        return both;
    }

    /// <summary> The secrets of real pairs the other side ended, by identity, while Everyone has a light pair with the same player instead. </summary>
    private readonly Dictionary<string, string> aside = new(StringComparer.Ordinal);

    /// <summary> A light pair here of whom nothing came for half a minute: as when they have the user as a pair still, on an Entwine that leaves it at that. </summary>
    public bool IsSilent(string identity) => silentLights.TryGetValue(identity, out var since) && since == 0;

    /// <summary> Keeps somebody away from pairing with everyone, until the user lets them back. </summary>
    public void KeepAwayLight(string identity)
    {
        strangers?.Forget(identity);
        if ((config.EveryoneSkip ?? []).Contains(identity))
            return;

        FileLog.Write($"pairing: {NameOf(identity)} is kept away from pairing with everyone");
        config.EveryoneSkip = new List<string>(config.EveryoneSkip ?? []) { identity };
        config.SaveNow();
        lastTick = 0;
    }

    /// <summary> Whoever was kept away from pairing with everyone may be a light pair again. </summary>
    public void LetBackLights()
    {
        if ((config.EveryoneSkip ?? []).Count == 0)
            return;

        FileLog.Write($"pairing: {Windows.Words.Count(config.EveryoneSkip!.Count, "player")} kept away from pairing with everyone let back");
        config.EveryoneSkip = [];
        config.SaveNow();
        lastTick = 0;
    }

    /// <summary> The link with somebody as of the last look around, a pair's or a light one's. </summary>
    private PairLink? LinkOf(string identity) => lights.GetValueOrDefault(identity) ?? LinkWith(identity);
}
