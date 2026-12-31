using System;
using System.Collections.Generic;

namespace Entwine.Pairing;

/// <summary> What the user picked for single pairs and for everyone else (<see cref="PairRules"/>), and pausing one. </summary>
internal sealed partial class PairService
{
    /// <summary> How close this one may come. A pair is never let closer than the user's own Body and Touch pages allow: those hold in any case. </summary>
    public PairClose CloseOf(string identity) => PairRules.For(config, Identity, identity).Close;

    /// <summary> How far this one's cum may go on the user, as far as the user picked; nowhere for somebody with whom nothing for adults happens. </summary>
    public PairCum CumOf(string identity) => PairRules.CumOf(PairRules.For(config, Identity, identity));

    /// <summary> True for a pair with whom what is for adults may happen, as far as pairing goes: a real one the user lets that close, or a light one where both want it. </summary>
    private bool GrownWith(string identity) => SharedWith(identity) && CloseOf(identity) == PairClose.All;

    /// <summary> For the checks: a setup is on its way to a pair in sight. </summary>
    internal bool StillSending => sync?.Activity.Sending > 0;

    /// <summary> The user paused this one, for the character logged in. </summary>
    public bool IsPaused(string identity) => PairRules.Paused(config, Identity, identity);

    /// <summary> What a pair gets in place of the usual setup: less of it where the user lets them do less, and what they may do to the user's clothes. Null for the usual one. </summary>
    private string? CodeFor(string identity)
        => (PairRules.For(config, Identity, identity), LooseFor(identity)) is var (rule, loose) && (rule.Close < PairClose.All || rule.Cum < PairCum.Anywhere || loose != Clothes.Loose.None)
            ? deformer.LocalCodeForLinks(rule.Close, rule.Cum, loose) : null;

    /// <summary> How a pair's Entwine keeps what was picked for them: false for one from before it could keep their cum where it may go, null while it is not known. </summary>
    public bool? KeepsCum(string identity)
        => (sync?.KnowsOf(identity), live?.KnowsOf(identity)) is var (setup, box) && (setup ?? box) != null ? ((setup ?? 0) | (box ?? 0)).HasFlag(Deform.ToolsWire.Knows.CumUpTo) : null;

    /// <summary> Changes what is picked for one person, or with an empty identity for everyone else. It holds here at once, and goes to them with the next box. </summary>
    public void Pick(string mine, string identity, Action<PairRule> change)
    {
        KeepOff(() => PairRules.Change(config, mine, identity, change));
        Changed();
    }

    /// <summary> Does a change of what is picked. Whoever is near and may not touch the user any more by it: Adjust with them and an animation of the two are over at once. </summary>
    private void KeepOff(Action change)
    {
        var near = new List<string>();
        foreach (var who in here.Keys)
        {
            if (CloseOf(who) > PairClose.HandsOff)
                near.Add(who);
        }

        change();
        foreach (var who in near)
        {
            if (CloseOf(who) > PairClose.HandsOff)
                continue;

            deformer.Tools?.Part(NameOf(who), "you picked Hands off");
            if (anims.Duet is { } on && on.Pal.Identity == who)
                anims.Stop();
        }
    }

    /// <summary> A pair goes by the choices for everyone else again. A pause stays, and so does a yes. </summary>
    public void PickLikeRest(PairLink link)
    {
        KeepOff(() => PairRules.Change(config, link.Mine, link.Identity, static rule => rule.Own = false, own: false));
        FileLog.Write($"pairing: {link.Name} goes by the choices for everyone else again");
        Changed();
    }

    /// <summary> Which of a pair's animations begin without a question from now on; <see cref="PairPlays.Never"/> for none at all. </summary>
    public void PickPlays(PairLink link, PairPlays plays)
    {
        var never = plays == PairPlays.Never;
        if (PairRules.For(config, link.Mine, link.Identity).NoPlays != never)
            PairRules.Change(config, link.Mine, link.Identity, rule => rule.NoPlays = never);

        // A no takes the yes away: whoever allows them again is asked again.
        SayYes(link, never ? PairPlays.Ask : plays);
        FileLog.Write($"pairing: animations of {link.Name}: {plays}");
        Changed();
    }

    /// <summary> The user's yes to a pair for good, or taken back. </summary>
    private static void SayYes(PairLink link, PairPlays yes) => (link.Yes, link.AsksAgain) = (yes, false);

    /// <summary> Pauses a pair for so long, or with null until the user resumes: nothing goes to them or comes from them, and what is on with them is over at once. On the game's main thread. </summary>
    public void Pause(string mine, string identity, TimeSpan? howLong)
    {
        var until = howLong is { } time ? PairRules.Now() + (long)time.TotalMilliseconds : PairRule.Forever;
        var was = PairRules.Paused(config, mine, identity);
        PairRules.Change(config, mine, identity, rule => rule.PausedUntil = until, own: false);
        FileLog.Write($"pairing: {NameOf(identity)} is paused {(howLong is { } lasts ? $"for {lasts.TotalMinutes:0} minutes" : "until you resume")}");
        if (!was && (mine.Length == 0 || mine == Identity))
            Part(identity);
        Changed();
    }

    /// <summary> Goes on with a paused pair, with everything picked for them as it was. </summary>
    public void Resume(string mine, string identity)
    {
        PairRules.Change(config, mine, identity, static rule => rule.PausedUntil = 0, own: false);
        FileLog.Write($"pairing: {NameOf(identity)} is no longer paused");
        Changed();
    }

    private bool AnyPaused => (config.PairRules ?? []).Exists(static rule => rule.PausedUntil != 0);

    private List<PairRule> pausedHere = [];

    /// <summary> Whom of those near the user paused, for the character played, also one who is no pair any more: as of the last look around. The same list while nothing of it changes. </summary>
    public IReadOnlyList<PairRule> PausedHere => Running ? pausedHere : [];

    private void NotePausedHere(List<Seen>? players)
    {
        List<PairRule>? near = null;
        if (players != null && AnyPaused)
        {
            foreach (var rule in config.PairRules ?? [])
            {
                if ((rule.Mine.Length == 0 || rule.Mine == Identity) && rule.PausedAt(PairRules.Now()) && players.Exists(seen => seen.Identity == rule.Identity))
                    (near ??= []).Add(rule);
            }
        }

        if ((near?.Count ?? 0) != pausedHere.Count || near != null && !near.TrueForAll(rule => pausedHere.Exists(had => had.Identity == rule.Identity)))
            pausedHere = near ?? [];
    }

    /// <summary> The real pair somebody near is, for the character played: null for a light one, one who rests or is paused, and anybody else. </summary>
    public PairLink? RealPair(string identity)
    {
        if (identity.Length == 0)
            return null;
        foreach (var link in config.Links ?? [])
        {
            if (link.Identity == identity && link.IsFor(Identity) && !config.Rests(link))
                return link;
        }

        return null;
    }

    /// <summary> The same for the player at this place in the game's memory, as of the last look around. </summary>
    public PairLink? RealPair(int objectIndex, ulong gameObjectId) => RealPair(Named(objectIndex, gameObjectId));

    /// <summary> Raised on the game's main thread when somebody's pause ran out by itself, with their name. </summary>
    internal Action<string>? PauseOver;

    /// <summary> Every look around: a pause whose time is over is taken off the list. </summary>
    private void PausesTick()
    {
        List<PairRule>? over = null;
        foreach (var rule in config.PairRules ?? [])
        {
            if (rule.PausedUntil != 0 && !rule.PausedAt(PairRules.Now()))
                (over ??= []).Add(rule);
        }

        foreach (var rule in over ?? [])
        {
            PairRules.Change(config, rule.Mine, rule.Identity, static done => done.PausedUntil = 0, own: false);
            FileLog.Write($"pairing: {NameOf(rule.Identity)}'s pause is over");
            if (rule.Mine.Length == 0 || rule.Mine == Identity)
                PauseOver?.Invoke(NameOf(rule.Identity));
        }

        if (over != null)
        {
            config.SaveNow();
            deformer.Refresh();
        }
    }

    /// <summary> Whatever goes on with this one ends here and now: a round, Adjust, their cum. An animation and their hands end by themselves, as they are no pair from now on. </summary>
    private void Part(string identity)
    {
        var name = NameOf(identity);
        if (deformer.Intimate is { } round && round.TryShare(out var said) && said.PartnerIndex >= 0 && Named(said.PartnerIndex, said.PartnerId) == identity)
            round.EndRound(says: false);
        deformer.Tools?.Part(name, "you paused them");
        deformer.CumService?.Part(name);
    }

    private void Changed()
    {
        config.SaveNow();
        deformer.Refresh();
        lastTick = 0;
    }
}
