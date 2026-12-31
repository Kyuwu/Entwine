using System;
using System.Collections.Generic;
using Entwine.Companions;
using Entwine.Deform;

namespace Entwine.Pairing;

/// <summary> What pairs close by get right now, for the page of that name under Developer tools: put together from what was really written and read (<see cref="BoxNotes"/>), and only while somebody looks. </summary>
internal sealed partial class PairService
{
    /// <summary> How often the page is made anew, in milliseconds. </summary>
    private const long ReportEvery = 250;

    /// <summary> A pet, a press of Sync and cum are over at once: they stay on the page for this long. </summary>
    private const long EventShown = 20_000;

    /// <summary> What is on and did not arrive is on its way for this long. </summary>
    private const long WayTakes = 2_000;

    /// <summary> A pair's own box is written again every 15 minutes at the least: one who said nothing for longer is not there. </summary>
    private const long SilentAfter = 20 * 60_000;

    /// <summary> As many pairs and names of others as the page has, the nearest ones. </summary>
    private const int MostCards = 8, MostNames = 3;

    private PairReport report = new();
    private long reportAt = BoxNotes.Never;
    private readonly Dictionary<string, PairCard> cards = new(StringComparer.Ordinal);
    private readonly List<Deformer.LimbNow> ownLimbs = new(), theirLimbs = new();

    /// <summary> Why the last hand of a pair's of each sort came to nothing here, as <see cref="NotShown"/> was told. </summary>
    private readonly Dictionary<(string From, BoxParts Part), (string Why, long At)> notShown = new();

    /// <summary> The last pet of a pair's of each sort that was asked for here, and that it was seen being played. </summary>
    private readonly Dictionary<(string From, BoxParts Part), PetHeard> petsHeard = new();

    private readonly record struct PetHeard(int Serial, bool Right, bool Foot, bool Played);

    /// <summary> Whom Adjust is on with, as of when the page was made last; empty for nobody, and <see cref="PairLive.Nobody"/> where it has the user's own body somewhere else with a companion. </summary>
    private string adjustsWith = string.Empty;

    /// <summary> The page as it is now, on the game's main thread. Nothing is asked or written for it. </summary>
    public PairReport Report()
    {
        var now = Environment.TickCount64;
        if (now - reportAt >= ReportEvery)
        {
            reportAt = now;
            MakeReport(now);
        }

        return report;
    }

    private void MakeReport(long now)
    {
        report = new PairReport { Trouble = ReportTrouble() };
        if (!Running || Identity.Length == 0)
            return;

        ownLimbs.Clear();
        deformer.LimbsNow(-1, 0, ownLimbs);
        var near = new List<Seen>(here.Values);
        near.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
        var names = new List<string>();
        for (var i = MostCards; i < near.Count; i++)
            names.Add(near[i].Name);
        if (near.Count > MostCards)
            near.RemoveRange(MostCards, near.Count - MostCards);
        report.More = names.Count > 0 ? $"Further off, so not listed: {PairReport.NamesOf(names, MostNames)}." : string.Empty;

        adjustsWith = string.Empty;
        foreach (var (who, seen) in here)
        {
            if (deformer.Tools is { } tools && tools.TryShareLineUp(seen.ObjectIndex, seen.GameObjectId, out var line, out _) && line.On)
                adjustsWith = who;
        }

        if (adjustsWith.Length == 0 && deformer.Tools is { } own && own.TryShareSpot(out _, out _, out var companion, out _) && companion)
            adjustsWith = PairLive.Nobody;

        // By name, so that nobody changes places as they walk.
        near.Sort(static (a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        foreach (var seen in near)
        {
            if (!cards.TryGetValue(seen.Identity, out var card))
                cards[seen.Identity] = card = new PairCard(seen.Identity);
            FillCard(card, seen, now);
            report.Pairs.Add(card);
        }

        names.Clear();
        foreach (var link in config.Links ?? [])
        {
            if (link.IsFor(Identity) && !config.Rests(link) && !here.ContainsKey(link.Identity))
                names.Add(link.Name);
        }

        report.Away = names.Count > 0 ? $"Not in sight, so they only get your setup: {PairReport.NamesOf(names, MostNames)}." : string.Empty;

        // The nearest are named, those by name too: the line does not change with every step somebody takes in a crowd.
        near.Clear();
        foreach (var seen in lastPlayers)
        {
            if (seen.Distance <= NearEnough && seen.Identity != Identity && !here.ContainsKey(seen.Identity))
                near.Add(seen);
        }

        near.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
        names = near.ConvertAll(static seen => seen.Name);
        names.Sort(0, Math.Min(names.Count, MostNames), StringComparer.OrdinalIgnoreCase);
        report.Strangers = names.Count > 0 ? $"Not paired, so nothing of Entwine goes to them: {PairReport.NamesOf(names, MostNames)}." : string.Empty;
    }

    /// <summary> What keeps everything from everybody. </summary>
    private string ReportTrouble()
        => State switch
        {
            MailboxState.Off => "Pairing is off: nothing goes to anybody.",
            MailboxState.BadAddress => "The server address is wrong: nothing goes to anybody.",
            MailboxState.Unreachable => "The Entwine server does not answer: nothing gets through right now.",
            _ when Identity.Length == 0 => "Log in to a character first.",
            _ when lights.Count == 0 && !(config.Links ?? []).Exists(link => link.IsFor(Identity) && !config.Rests(link)) => "You have no pairs: nothing goes to anybody.",
            _ when !config.Works && config.Enabled => $"Entwine waits while you're {config.Paused}. Your pairs keep your setup and see nothing else.",
            _ when !config.Works => "Entwine is switched off. Your pairs keep your setup and see nothing else.",
            MailboxState.Reachable when live is { Carried: false } => "This server only carries setups and companions.",
            _ => string.Empty,
        };

    /// <summary> Everything about one pair in sight. </summary>
    private void FillCard(PairCard card, in Seen seen, long now)
    {
        var who = seen.Identity;
        var (setup, pets) = (sync!.StandingOf(who), companionSync!.StandingOf(who));
        var look = default(LiveLook);
        live?.Look(who, out look);

        // Since when something is on its way counts only while somebody looks: from before, it would be called stuck at once.
        if (now - card.FilledAt > 4 * ReportEvery)
        {
            foreach (var line in card.Lines)
                line.ToSince = line.FromSince = BoxNotes.Never;
        }

        card.FilledAt = now;
        card.Name = NameOf(who);
        var (heardAgo, sentAt) = (setup.Said == null ? long.MaxValue : setup.SaidAgo, Math.Max(setup.SentAt, Math.Max(pets.SentAt, look.To.At)));
        if (pets.Said != null)
            heardAgo = Math.Min(heardAgo, pets.SaidAgo);
        if (look.From.At != BoxNotes.Never)
            heardAgo = Math.Min(heardAgo, now - look.From.At);
        card.Sent = sentAt == BoxNotes.Never ? "-" : PairReport.Ago(now - sentAt);
        card.Heard = heardAgo == long.MaxValue ? "-" : PairReport.Ago(heardAgo);
        SayStanding(card, setup, look, heardAgo);

        // Either box says what their Entwine knows; an older one says it in the live one only, and nothing of animations.
        var (inSetup, inLive) = (sync.KnowsOf(who), live?.KnowsOf(who));
        var knows = inSetup == null && inLive == null ? (ToolsWire.Knows?)null : (inSetup ?? 0) | (inLive ?? 0);
        card.Older = knows is { } has && !has.HasFlag(ToolsWire.Knows.Anims);
        card.Entwine = knows == null ? "Their Entwine: not heard of yet"
            : !card.Older ? knows.Value.HasFlag(ToolsWire.Knows.Duos) ? "Entwine as new as yours" : "Entwine from before 1.9.1"
            : inLive == ToolsWire.Knows.None ? "Older Entwine: no Sync, Adjust or animations"
            : look.ReadsFar == false ? "Older Entwine: no animations, Adjust only near" : "Older Entwine: no animations together";

        SetupLine(card, setup, seen, now);
        CompanionLine(card, pets, now);
        var shows = deformer.PairShows(seen.ObjectIndex, seen.GameObjectId);
        theirLimbs.Clear();
        deformer.LimbsNow(seen.ObjectIndex, seen.GameObjectId, theirLimbs);
        HandLine(card, PairThing.HandsOnEachOther, BoxParts.OnReader, seen, look, shows.Adult, now);
        HandLine(card, PairThing.HandsOnOthers, BoxParts.OnOthers, seen, look, shows.Adult, now);
        HandLine(card, PairThing.HandsOnSelf, BoxParts.OnSelf, seen, look, shows.Adult, now);
        HandLine(card, PairThing.HandsOnThings, BoxParts.OnThings, seen, look, shows.Adult, now);

        // With adult content off nothing of what is for adults is told here either, whatever came; nor with a body that takes no part in it, as everywhere else.
        var adult = config.AdultContent && !shows.NoPart;
        if (adult)
        {
            IntimateLine(card, seen, look, shows.Adult, now);
            CumLine(card, look, shows, now);
        }
        else
        {
            foreach (var thing in (ReadOnlySpan<PairThing>)[PairThing.Intimate, PairThing.Cum])
                (card[thing].To, card[thing].From) = (PairWay.Quiet, PairWay.Quiet);
        }

        SyncLine(card, look, inLive, shows.Adult, now);
        AnimLine(card, look, now);
        card.SayQuiet(adult);
    }

    private void SayStanding(PairCard card, in BoxStanding setup, in LiveLook look, long heardAgo)
    {
        var first = card.Name.Split(' ')[0];
        (card.Standing, card.Trouble) = setup switch
        {
            { Problem.Length: > 0 } => ("not connected", setup.Problem),
            { Said: null } => ("not heard", $"Nothing from {first} yet: pairing may be off there."),
            { Said.Length: 0 } => ("left", $"{first} switched pairing off or left the pair."),
            _ when look.ClocksApart => ("clocks differ", "Their clock is over a minute off: only setups and companions get through until they have a newer Entwine."),
            _ when heardAgo > SilentAfter => ("silent", $"Nothing from {first} for {PairReport.Ago(heardAgo)}: their game or their pairing may be off."),
            _ when Answer() == false => ("no server", string.Empty),
            _ => ("connected", string.Empty),
        };
        card.Connected = card is { Standing: "connected" };
    }

    // ---- the lines ----

    private static PairWay Went(long ago, string why = "") => new(WayState.Went, PairReport.Ago(ago), why);

    /// <summary> On, and it did not arrive: on its way for a moment, then with why not. </summary>
    private static PairWay Missing(ref long since, long now, string word, string why)
    {
        if (since == BoxNotes.Never)
            since = now;
        return now - since < WayTakes ? new PairWay(WayState.Waits, "...") : new PairWay(WayState.Not, word, why);
    }

    /// <summary> Known not to arrive, from the first moment on. </summary>
    private static PairWay Stays(string word, string why) => new(WayState.Not, word, why);

    private const string NotSentWord = "not sent", NotShownWord = "not shown", InPartWord = "in part", AdultOffThere = "Adult content is off on their side.",
        ClosedOlder = "Their Entwine shows it only where others may touch you.";

    /// <summary> Something of the user's that was over before this pair came into sight: nobody told them, and there was nothing to tell. </summary>
    private bool BeforeTheyCame(string who, long at) => hereSince.TryGetValue(who, out var since) && since > at;

    /// <summary> Why a box for them does not have what is on. </summary>
    private string WhyUnsent(in LiveLook look, BoxParts part)
        => live is { Carried: false } ? "This server does not carry it."
            : Answer() == false || look.Failed ? "The Entwine server did not take it."
            : (look.To.Newest.Left & part) != 0 ? "Too much at once for one box."
            : "It has not gone out yet.";

    /// <summary> What is on here and goes out in their box: there, on its way, or stuck. <paramref name="kept"/>: how old the newest box may be for it to count. </summary>
    private PairWay LastingTo(PairLine line, in LiveLook look, BoxParts part, long now, long kept)
    {
        if (look.To.Has(part) && now - look.To.At <= kept)
        {
            line.ToSince = BoxNotes.Never;
            return look.ClocksApart ? Stays(NotShownWord, "Their clock is over a minute off yours.") : Went(now - look.To.At);
        }

        return Missing(ref line.ToSince, now, NotSentWord, WhyUnsent(look, part));
    }

    private void SetupLine(PairCard card, in BoxStanding setup, in Seen seen, long now)
    {
        var line = card[PairThing.Setup];
        if (setup.Went)
            line.ToSince = BoxNotes.Never;
        line.To = setup.Went ? Went(now - setup.SentAt) : Missing(ref line.ToSince, now, NotSentWord, setup.Problem.Length > 0 ? setup.Problem : "The Entwine server did not take it.");

        // Another character may be at the place in the game's memory by now.
        var unread = applied.TryGetValue(seen.ObjectIndex, out var was) && was.GameObjectId == seen.GameObjectId && !was.Ok;
        line.From = string.IsNullOrEmpty(setup.Said) ? PairWay.Quiet : unread ? Stays("not used", "What they sent cannot be read here.") : Went(setup.SaidAgo);
    }

    private void CompanionLine(PairCard card, in BoxStanding box, long now)
    {
        var line = card[PairThing.Companions];
        if (!box.Any || box.Went)
            line.ToSince = BoxNotes.Never;
        line.To = !box.Any ? PairWay.Quiet : !box.Went ? Missing(ref line.ToSince, now, NotSentWord, "The Entwine server did not take it.")
            : lookSync?.Stuck(card.Identity) == true ? Stays(InPartWord, "The exact look of one did not get there: they see a plain one.") : Went(now - box.SentAt);

        line.From = string.IsNullOrEmpty(box.Said) ? PairWay.Quiet : Went(box.SaidAgo);
        if (line.From.State == WayState.Quiet || deformer.CompanionService is not { } service)
            return;

        foreach (var view in service.PairCompanions())
        {
            if (view.Row.Owner != card.Identity)
                continue;

            if (view.NoMods.Length > 0 && line.From.State == WayState.Went)
                line.From = Stays(InPartWord, $"{view.Row.Original} has no mods here. {view.NoMods}");
            if (view.Row.Status != MirrorStatus.Shown)
                line.From = Stays(NotShownWord, view.Row.Status == MirrorStatus.Hidden ? "You hid one of theirs." : $"{view.Row.Original}: {view.Row.Why}.");
        }
    }

    private static bool Is(in Deformer.LimbNow limb, BoxParts part, bool onReader)
        => part switch
        {
            BoxParts.OnThings => limb.OnThing,
            BoxParts.OnSelf => limb.OnSelf,
            BoxParts.OnReader => !limb.OnThing && !limb.OnSelf && onReader,
            _ => !limb.OnThing && !limb.OnSelf && !onReader,
        };

    /// <summary> One sort of hands and feet: what the user's are at against what was in their box, and what came against what theirs are at on this screen. </summary>
    private void HandLine(PairCard card, PairThing thing, BoxParts part, in Seen seen, in LiveLook look, bool? adultThere, long now)
    {
        var line = card[thing];
        var (on, pets, all, not) = (false, false, 0, 0);
        var why = PairWay.Quiet;
        foreach (var limb in ownLimbs)
        {
            var onThem = limb.TargetIndex == seen.ObjectIndex && limb.TargetId == seen.GameObjectId;
            if (!Is(limb, part, onThem))
                continue;

            // Their own Entwine decides about places for adults, and their setup says how it is set. One from before 1.9 does not have the places that are closed to others.
            all++;
            var stays = limb.Kept.Length > 0 && !(onThem && limb.Kept == Deformer.KeptTheirs) ? Stays(NotSentWord, limb.Kept)
                : limb.Adult && adultThere == false ? Stays(NotShownWord, AdultOffThere)
                : limb.Closed && card.Older ? Stays(NotShownWord, ClosedOlder) : PairWay.Quiet;
            if (stays.State == WayState.Not)
                (not, why) = (not + 1, stays);
            else
                (on, pets) = (on | limb.Holds, pets | !limb.Holds);
        }

        // A limb on a thing is only written again every 3 seconds.
        var lasts = part == BoxParts.OnThings ? 10_000 : 4_000;
        if (not > 0 && not == all)
            line.To = why;
        else if (on)
            line.To = LastingTo(line, look, part, now, lasts);
        else
            line.To = Petted(look.To, part, now) ? Went(now - look.To.When(part)) : pets ? Missing(ref line.ToSince, now, NotSentWord, WhyUnsent(look, part)) : PairWay.Quiet;

        // A pet is said once and goes on by itself, however long.
        if (!on && (!pets || line.To.State == WayState.Went))
            line.ToSince = BoxNotes.Never;

        // Whom else they are paired with nobody says.
        if (line.To.State == WayState.Went && not > 0)
            line.To = Stays(InPartWord, why.Why);
        else if (line.To.State == WayState.Went && all == 0 && adultThere == false && (look.To.Adult & part) != 0)
            line.To = Stays(NotShownWord, AdultOffThere);
        else if (line.To.State == WayState.Went && part == BoxParts.OnOthers)
            line.To = line.To with { Why = "They see it if that one is their pair too." };
        else if (line.To.State == WayState.Went && card.Older && part is BoxParts.OnSelf or BoxParts.OnThings)
            line.To = line.To with { Why = part == BoxParts.OnSelf ? "Their Entwine shows it from 1.8.1 on, where others may touch you." : "Their Entwine shows it from 1.8 on." };

        var newest = look.From.Newest;
        var recent = now - look.From.At <= lasts;
        var holds = recent && ((part == BoxParts.OnThings ? newest.In : newest.Held) & part) != 0;
        var (shows, refused) = (false, string.Empty);
        foreach (var limb in theirLimbs)
        {
            if (!Is(limb, part, limb.OnUser))
                continue;

            shows |= limb.Shows;
            refused = limb.Kept.Length > 0 ? limb.Kept : refused;
        }

        var last = notShown.TryGetValue((card.Identity, part), out var told) && now - told.At <= EventShown ? told : default;
        if (holds && !shows)
        {
            line.From = Missing(ref line.FromSince, now, NotShownWord, WhyNotHere(refused.Length > 0 ? refused : last.Why ?? string.Empty, part));
            return;
        }

        line.FromSince = BoxNotes.Never;
        if (holds)
            line.From = refused.Length > 0 ? Stays(InPartWord, WhyNotHere(refused, part)) : Went(now - look.From.At);
        else if (recent && (newest.Left & part) != 0 && newest.Why == BoxWhy.NotInSight)
            line.From = Stays(NotShownWord, NotInSight);
        else if ((look.From.Late & part) != 0 && now - look.From.LateAt <= EventShown && look.From.LateAt >= look.From.When(part))
            line.From = Stays(NotShownWord, "It took too long to get here.");
        else if (Petted(look.From, part, now))
            line.From = WhyNoPet(card.Identity, part, seen) is { } missed ? Stays(NotShownWord, WhyNotHere(missed, part))
                : last.Why != null && last.At >= look.From.When(part) ? Stays(NotShownWord, WhyNotHere(last.Why, part)) : Went(now - look.From.When(part));
        else
            line.From = PairWay.Quiet;
    }

    /// <summary> Why the last pet of theirs of this sort was not played here, by the engine; null when it was, or nothing is known of it. </summary>
    private string? WhyNoPet(string who, BoxParts part, in Seen seen)
    {
        if (!petsHeard.TryGetValue((who, part), out var pet) || pet.Played)
            return null;

        // Once played it was, whatever that hand is asked for next.
        var (played, why) = deformer.PetNow(seen.ObjectIndex, seen.GameObjectId, pet.Right, pet.Foot, pet.Serial);
        if (played)
            petsHeard[(who, part)] = pet with { Played = true };
        return why.Length > 0 ? why : null;
    }

    /// <summary> The last one of these was a pet, and not long ago. </summary>
    private static bool Petted(in BoxNotes notes, BoxParts part, long now) => (notes.Pets & part) != 0 && now - notes.When(part) <= EventShown;

    /// <summary> The engine's few words for why a hand is not where its player's Entwine has it, as a sentence. </summary>
    private string WhyNotHere(string why, BoxParts part)
        => why switch
        {
            "" => "Their hand does not get there on your screen.",
            "adults only" => config.AdultContent ? "A body here takes no part in that." : "Adult content is off on your side.",
            "switched off" => config.Works ? "That is switched off on your side." : "Entwine is switched off on your side.",
            "out of reach" or "too far for your foot" => "Out of reach on your screen: they may stand a little differently there.",
            "not allowed there" => part == BoxParts.OnReader ? "You don't let others touch you there." : "That place is closed to others.",
            "not somebody to link with" => "You don't play with them (Settings).",
            "the one it is done to is not in sight" => NotInSight,

            // They stand there all right. Which of the two it is stays between that one and whoever holds them.
            "the one it is done to is not in the scene" or "the one it is done to does not let pairs see it" => "It is on somebody who is no pair of yours, or who keeps it to themself.",
            _ => $"On your screen: {why}.",
        };

    private const string NotInSight = "Whoever it is done to is not in sight here.";

    /// <summary> The pace as a word, or the climax while that goes on. </summary>
    private static string PaceWord(in IntimateShared flow)
        => flow.HasClimax && flow.ClimaxIn > -1000f * (Climax.BuildFor + Climax.ClimaxFor) ? "climax" : IntimatePace.Labels[IntimatePace.Clamp(flow.Step)].ToLowerInvariant();

    private void IntimateLine(PairCard card, in Seen seen, in LiveLook look, bool? adultThere, long now)
    {
        var line = card[PairThing.Intimate];
        var on = (look.On & BoxParts.Intimate) != 0;
        if (!on && deformer.Intimate is { State.Active: true } kept && !kept.TryShare(out _, true))
            line.To = Stays(NotSentWord, Deformer.KeptAlone);
        else if (!on)
            line.To = deformer.Intimate is { State.Active: true } round && !(round.TryShare(out var with) && with.PartnerIndex == seen.ObjectIndex && with.PartnerId == seen.GameObjectId)
                ? ((sync?.KnowsOf(card.Identity) ?? 0) | (live?.KnowsOf(card.Identity) ?? 0)).HasFlag(ToolsWire.Knows.Rounds) ? adultThere switch { true => new PairWay(WayState.Went, "watches", "They see what it does to your body."), false => Stays(NotSentWord, AdultOffThere), _ => Stays(NotSentWord, "Their setup is not here yet.") }
                    : sync?.KnowsOf(card.Identity) == null && live?.KnowsOf(card.Identity) == null ? Stays(NotSentWord, "Nothing was heard of their Entwine yet.")
                    : Stays(NotShownWord, "Their Entwine is from before 1.9.2.")
                : PairWay.Quiet;
        else if (adultThere == false)
            line.To = Stays(NotShownWord, AdultOffThere);
        else if ((line.To = LastingTo(line, look, BoxParts.Intimate, now, 4_000)).State == WayState.Went)
            line.To = line.To with { Word = PaceWord(look.FlowTo) };
        if (!on)
            line.ToSince = BoxNotes.Never;

        var theirs = look.From.Has(BoxParts.Intimate) && now - look.From.At <= 4_000;
        if (!theirs || on)
            line.FromSince = BoxNotes.Never;
        line.From = !theirs ? PairWay.Quiet : on ? new PairWay(WayState.Went, PaceWord(look.FlowFrom))
            : Missing(ref line.FromSince, now, NotShownWord, deformer.Intimate is not { Sharing: true } service ? "Intimate mode is off on your side."
                : service.Status.Left ? "You left the round on your screen." : "Your screen does not have the two of you in it.");
    }

    private void CumLine(PairCard card, in LiveLook look, (bool? Adult, bool Cum, bool NoPart) shows, long now)
    {
        var line = card[PairThing.Cum];
        var sent = look.To.When(BoxParts.Cum);
        line.To = now - look.CumAt > EventShown || (sent < look.CumAt && BeforeTheyCame(card.Identity, look.CumAt)) ? PairWay.Quiet
            : sent < look.CumAt ? now - look.CumAt < WayTakes ? new PairWay(WayState.Waits, "...") : Stays(NotSentWord, WhyUnsent(look, BoxParts.Cum))
            : shows.Adult == false ? Stays(NotShownWord, AdultOffThere)
            : Went(now - sent, shows is { Adult: true, Cum: false } && !card.Older ? "Cum or intimate mode is off on their side." : string.Empty);

        var heard = look.From.When(BoxParts.Cum);
        line.From = now - heard > EventShown ? PairWay.Quiet : deformer.CumService is { On: true } ? Went(now - heard) : Stays(NotShownWord, "Cum is off on your side.");
    }

    /// <summary> Adjust with somebody else, for a pair who can only watch: they see each of the two where that one's own screen has them (PairService.SpotTick). </summary>
    private PairWay AdjustWatched(string who, bool? adultThere)
        => sync?.KnowsOf(who) == null && live?.KnowsOf(who) == null ? Stays(NotSentWord, "Nothing was heard of their Entwine yet.")
            : !((sync?.KnowsOf(who) ?? 0) | (live?.KnowsOf(who) ?? 0)).HasFlag(ToolsWire.Knows.Rounds) ? Stays(NotShownWord, "Their Entwine is from before 1.9.2.")
            : adultThere switch
            {
                true => new PairWay(WayState.Went, "watches", "They see where Adjust has you."),
                false => Stays(NotSentWord, config.AdultContent ? AdultOffThere : "Their screen does not show Adjust of others."),
                _ => Stays(NotSentWord, "Their setup is not here yet."),
            };

    private void SyncLine(PairCard card, in LiveLook look, ToolsWire.Knows? knows, bool? adultThere, long now)
    {
        var line = card[PairThing.SyncAdjust];
        var adjusts = (look.On & BoxParts.Adjust) != 0;
        var pressSent = look.To.When(BoxParts.Sync);
        var pressed = now - look.PressedAt <= EventShown && !(pressSent < look.PressedAt && BeforeTheyCame(card.Identity, look.PressedAt));
        var others = !adjusts && !pressed && adjustsWith.Length > 0 && adjustsWith != card.Identity;
        var theirAdjust = look.From.Has(BoxParts.Adjust) && now - look.From.At <= 4_000;
        var theirPress = now - look.From.When(BoxParts.Sync) <= EventShown;

        // In an animation for the two Adjust sets them apart in that, and goes with it: the same for both screens. An Entwine that says nothing of it does not know it.
        var theirAnim = now - look.From.At <= 4_000 ? look.AnimFrom : null;
        var inIt = !adjusts && IsApart(look.AnimTo);
        var theirsInIt = !theirAdjust && look.From.Has(BoxParts.Anim) && IsApart(theirAnim);
        card.Call(PairThing.SyncAdjust, (pressed || theirPress, adjusts || theirAdjust || others || inIt || theirsInIt) switch { (true, false) => "Sync", (false, true) => "Adjust", _ => null });

        PairWay? press = !pressed ? null
            : pressSent < look.PressedAt ? now - look.PressedAt < WayTakes ? new PairWay(WayState.Waits, "...") : Stays(NotSentWord, WhyUnsent(look, BoxParts.Sync))
            : knows is { } a && !a.HasFlag(ToolsWire.Knows.Sync) ? Stays(NotShownWord, "Their Entwine does not know Sync.")
            : Went(now - pressSent);
        PairWay? adjust = others ? AdjustWatched(card.Identity, adultThere)
            : inIt ? theirAnim is { Apart: null } ? Stays(NotShownWord, "Their Entwine does not show Adjust in an animation.") : LastingTo(line, look, BoxParts.Anim, now, 4_000)
            : !adjusts ? null
            : knows is { } b && !b.HasFlag(ToolsWire.Knows.LineUp) ? Stays(NotShownWord, "Their Entwine does not know Adjust.")
            : look is { AdjustFar: true, ReadsFar: false } ? Stays(NotShownWord, "Further apart than their Entwine can show.")
            : LastingTo(line, look, BoxParts.Adjust, now, 4_000);

        // Which of the older ones they have only their own word of it would say.
        if (adjust is { State: WayState.Went } far && card.Older && look is { AdjustFar: true, ReadsFar: null })
            adjust = far with { Why = "Their Entwine shows it this far apart from 1.8.1 on." };
        if (!adjusts && !inIt)
            line.ToSince = BoxNotes.Never;

        // One line for the two: what does not arrive is the one to tell of, and else what lasts.
        line.To = press is { State: WayState.Not } ? press.Value : adjust ?? press ?? PairWay.Quiet;

        if (theirAdjust && !adjusts)
        {
            line.From = Missing(ref line.FromSince, now, NotShownWord, "Adjust is off on your screen.");
            return;
        }

        line.FromSince = BoxNotes.Never;
        line.From = theirAdjust || theirsInIt ? Went(now - look.From.At) : theirPress ? Went(now - look.From.When(BoxParts.Sync)) : PairWay.Quiet;
    }

    /// <summary> The two are set apart by hand in what plays or is asked for. </summary>
    private static bool IsApart(in AnimShared? said) => said is { Apart: { } apart } && !apart.Near(LineUpOffset.Zero) && said is { Plays: not 0 } or { Asks: not 0 };

    /// <summary> What the user plays with somebody else, for a pair who can only watch: that it goes to them, or whose Entwine is in the way. </summary>
    private PairWay Watching(ref long since, string who, in AnimPal partner, long now)
    {
        var first = partner.Name.Split(' ')[0];
        if (!duoPals.Contains(who))
            return Stays(NotSentWord, sync?.KnowsOf(who) == null && live?.KnowsOf(who) == null ? "Nothing was heard of their Entwine yet." : "Their Entwine is from before 1.9.1, so they can't see the two of you.");
        if (!duoPals.Contains(partner.Identity))
            return Stays(NotShownWord, $"{first}'s Entwine is from before 1.9.1. It takes the word of both of you.");
        if (lones.TooLongFor(who))
            return Stays(NotSentWord, "It is a long one, and their Entwine is from before 1.11.");
        if (!lones.Goes(who))
            return Missing(ref since, now, NotSentWord, "It is not in their box yet.");
        since = BoxNotes.Never;
        return new PairWay(WayState.Went, "plays", $"They see it if they are paired with {first} too.");
    }

    private void AnimLine(PairCard card, in LiveLook look, long now)
    {
        var line = card[PairThing.Animation];
        var theirs = look.From.Has(BoxParts.Anim) && now - look.From.At <= 4_000 ? look.AnimFrom ?? default : default;
        var mine = look.AnimTo ?? default;
        if (mine is { Plays: 0, Asks: 0 })
        {
            var with = anims.Duet is { } duet && duet.Pal.Identity != card.Identity ? duet.Pal : default(AnimPal?);
            if (with is { } partner)
                line.To = Watching(ref line.ToSince, card.Identity, partner, now);
            else
                (line.To, line.ToSince) = (PairWay.Quiet, BoxNotes.Never);
        }
        else if ((line.To = LastingTo(line, look, BoxParts.Anim, now, 4_000)).State == WayState.Went)
        {
            line.To = mine.Plays == 0 ? new PairWay(WayState.Went, "asked")
                : theirs.Plays == mine.Plays ? new PairWay(WayState.Went, "plays")
                : Missing(ref line.FromSince, now, NotShownWord, "It does not play on their screen yet.");
        }

        // Since when they are not at the same one: that the box got there is counted by the other. Or, with nothing on here, since when a question of theirs is not before the user.
        var unasked = mine.Plays == 0 && theirs is { Plays: 0, Asks: not 0 } && !(anims.Question is { Show: true } question && question.Pal.Identity == card.Identity);
        if (theirs.Plays == mine.Plays && !unasked)
            line.FromSince = BoxNotes.Never;
        line.From = theirs.Plays != 0 ? new PairWay(WayState.Went, "plays")
            : unasked ? Missing(ref line.FromSince, now, NotShownWord, "Your Entwine does not ask you: it can't play it now, you turned one down a moment ago, or you picked Never for them.")
            : theirs.Asks != 0 ? new PairWay(WayState.Went, "asks") : PairWay.Quiet;

        // Nothing between the two: then what each of them plays alone, or with somebody else.
        var (goes, comes, two) = (lones.Goes(card.Identity), false, lones.Goes(card.Identity) && lones.WithSomebody);
        foreach (var heard in lones.Heard)
            comes |= heard.Pal.Identity == card.Identity;
        foreach (var heard in lones.HeardOfTwo)
            two |= comes |= heard.Host.Identity == card.Identity || heard.Guest.Identity == card.Identity;
        var alone = (goes || comes) && line.To.State == WayState.Quiet && line.From.State == WayState.Quiet;
        if (alone)
            (line.To, line.From) = (goes ? new PairWay(WayState.Went, "plays") : PairWay.Quiet, comes ? new PairWay(WayState.Went, "plays") : PairWay.Quiet);
        var other = anims.Duet is { } on && on.Pal.Identity != card.Identity;
        card.Call(PairThing.Animation, other || alone && two ? "With somebody else" : alone ? "Solo or dance" : null);
    }
}
