using System;
using System.Collections.Generic;
using Entwine.Bones;
using Entwine.Deform;
using Entwine.Intimate;

namespace Entwine.Anims;

/// <summary> Who has the user's place in the Animations tab: the user, or one of their companions. With a companion there, the tab is about what that
/// one plays (<see cref="Run"/>), and the user's own animation goes on beside it. </summary>
internal sealed partial class AnimService
{
    private TheirStage? theirStage;
    private AnimPerson lead = AnimPerson.Nobody, partner = AnimPerson.Nobody;
    private AnimPerson[] leads = [AnimPerson.Nobody], partners = [AnimPerson.Nobody];

    /// <summary> How the two are, and what follows from that for each tile: forgotten as soon as one of them is another. </summary>
    private AnimSide leadSide, partnerSide;
    private (string Lead, string Partner) sidesOf = (string.Empty, string.Empty);
    private long sidesAt = long.MinValue / 2;
    private readonly SkeletonView sideView = new();
    private readonly Dictionary<AnimTile, int> leadParts = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<AnimTile, string> leadFits = new(ReferenceEqualityComparer.Instance);

    /// <summary> Which part the first has in an animation where the user swapped these two. Until Entwine is loaded again. </summary>
    private readonly Dictionary<(string One, string Other, string Tile), int> swapped = new();

    /// <summary> Why these two, and why the first alone, can play nothing right now; empty when they can. </summary>
    private string twoNot = string.Empty, leadNot = string.Empty;

    /// <summary> One that was chosen for companions and came to nothing: for whom, why, and since when that is said. </summary>
    private (Run Of, AnimTile Tile, string Why, long At)? theirSorry;

    public IAnimStage Tab => lead.Name.Length == 0 ? this : theirStage ??= new TheirStage(this);
    public AnimPerson Lead => lead;
    public IReadOnlyList<AnimPerson> Leads => leads;

    public void PickLead(AnimPerson person)
    {
        if (person.Name == lead.Name)
            return;

        var was = lead.Name.Length > 0 ? partner : with;
        (lead, theirSorry) = (person, null);

        // Who it already plays with; else whoever was picked until now keeps their place, as only the first one changes.
        partner = RunOf(person.Name) is { Other.Length: > 0 } run ? Known(run.One == person.Name ? run.Other : run.One)
            : was.Joins is AnimJoins.AtOnce or AnimJoins.Summoned && was.Name != person.Name ? was : Free(person.Name);
        sidesAt = long.MinValue / 2;
        See();
    }

    private readonly List<AnimPerson> listed = new();

    private AnimPerson Known(string name) => Array.Find(leads, person => person.Name == name) is { Name.Length: > 0 } there ? there : AnimPerson.Nobody;

    /// <summary> The likeliest for this one: a companion that is out and in nothing, then any that is out. Nobody is summoned for it unasked, and an actor only the user picks. </summary>
    private AnimPerson Free(string but)
    {
        var best = AnimPerson.Nobody;
        foreach (var person in leads)
        {
            if (person.Actor || person.Joins != AnimJoins.AtOnce || person.Name == but || noPart.Contains(person.Name))
                continue;
            if (Busy(person).Length == 0)
                return person;
            best = best.Name.Length > 0 ? best : person;
        }

        return best;
    }

    /// <summary> As <see cref="See"/>, for a companion in the user's place. With the gate held. </summary>
    private void SeeTheirs()
    {
        // The companions, as they were just gathered: whoever is out comes first.
        listed.Clear();
        listed.Add(AnimPerson.Nobody);
        foreach (var person in people)
        {
            if (person.Joins is AnimJoins.AtOnce or AnimJoins.Summoned)
                listed.Add(person);
        }

        Keep(ref leads);
        if (lead.Name.Length == 0)
            return;

        lead = Known(lead.Name);
        if (lead.Name.Length == 0)
        {
            partner = AnimPerson.Nobody;
            return;
        }

        listed.Clear();
        foreach (var person in leads)
        {
            if (person.Name.Length > 0 && person.Name != lead.Name)
                listed.Add(person);
        }

        listed.Add(AnimPerson.Nobody);
        Keep(ref partners);
        partner = partner.Name != lead.Name ? Known(partner.Name) : AnimPerson.Nobody;

        var (one, other) = (deformer.Find(lead.Name), partner.Name.Length > 0 ? deformer.Find(partner.Name) : null);
        var now = Time();
        if (sidesOf != (lead.Name, partner.Name) || now - sidesAt > LookEvery || (one?.Runtime.Race ?? 0) != leadSide.Race || (other?.Runtime.Race ?? 0) != partnerSide.Race)
        {
            (sidesOf, sidesAt) = ((lead.Name, partner.Name), now);
            var (first, second) = (SideFor(lead.Name), SideFor(partner.Name));
            if (first != leadSide || second != partnerSide)
            {
                (leadSide, partnerSide) = (first, second);
                leadParts.Clear();
                leadFits.Clear();
            }
        }

        leadNot = WhyNotThey(one, null, lead.Joins == AnimJoins.Summoned ? 1 : 0);
        twoNot = WhyNotThey(one, other, (lead.Joins == AnimJoins.Summoned ? 1 : 0) + (partner.Joins == AnimJoins.Summoned ? 1 : 0));

        // The same array stays for as long as the same people are in it.
        void Keep(ref AnimPerson[] kept)
        {
            if (!kept.AsSpan().SequenceEqual(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(listed)))
                kept = [.. listed];
        }
    }

    private AnimSide SideFor(string name) => name.Length == 0 ? SideOf(null, null, sideView) : SideOf(Config.SavedSetup(name), deformer.Find(name), sideView);

    /// <summary> What keeps these companions from playing anything; "comes" of them have to be summoned first. What the user does is no matter here. With the gate held. </summary>
    private string WhyNotThey(SceneMember? one, SceneMember? other, int comes)
    {
        if (!Config.Works)
            return Config.OffWords;
        if (deformer.Fault != null || layer.Failure != null)
            return Stopped;
        if (InCutscene())
            return NoCutscene;
        if (TakesNoPart(one) || TakesNoPart(other))
            return NotTheseBodies;
        if (one != null && IsHeld(one) || other != null && IsHeld(other))
            return AnimHold.Words;
        if (InRound(one) || InRound(other))
            return "One of them is with you in intimate mode.";
        if (comes > plugin.Companions.Room)
            return NoRoom;
        if (deformer.Scene.Count >= Deformer.MaxMembers && (one == null && lead.Actor || other == null && partner.Actor))
            return FullScene;
        return one is { Present: true } && other is { Present: true } && WhyNotNear(one, other).Length > 0 ? FarApart : string.Empty;
    }

    /// <summary> The user's own round of intimate mode is with this one. </summary>
    private bool InRound(SceneMember? member)
        => member != null && plugin.Intimate?.State is { Active: true, Partner: Member of } && ReferenceEquals(member.Runtime, of);

    /// <summary> Which part the one of two companions has: as the user swapped them, or by how the two are. </summary>
    private int PartOf(AnimTile tile, string one, string other)
        => tile.Solo ? 0 : Swapped(tile, one, other) ?? AnimParts.Of(tile, SideFor(one), SideFor(other));

    private int? Swapped(AnimTile tile, string one, string other)
        => swapped.TryGetValue((one, other, tile.Id), out var part) ? part : swapped.TryGetValue((other, one, tile.Id), out var theirs) ? 1 - theirs : null;

    private void Sorry(Run of, string why, long now) => theirSorry = (of, of.Tile, why, now);

    /// <summary> The tab with a companion in the user's place. The list of animations is the same one; who plays them, and what goes on, is theirs. </summary>
    private sealed class TheirStage(AnimService of) : IAnimStage
    {
        private (Run? Run, AnimTile? Tile, AnimState State) wordsFor;
        private string words = string.Empty;

        /// <summary> What the ones who are picked play, or are to play. One for one person is the first one's, whoever else is picked. </summary>
        private Run? Current
        {
            get
            {
                foreach (var run in of.runs)
                {
                    if (run.Goes && (run.Of(of.lead.Name, of.partner.Name) || run.Tile.Solo && run.One == of.lead.Name))
                        return run;
                }

                return null;
            }
        }

        private (Run Of, AnimTile Tile, string Why, long At)? Said
            => of.theirSorry is { } said && said.Of.Has(of.lead.Name) && (said.Tile.Solo || said.Of.Of(of.lead.Name, of.partner.Name)) ? said : null;

        public bool Ready => of.Ready;
        public float Progress => of.Progress;
        public string Problem => of.Problem;
        public IReadOnlyList<AnimTile> Tiles => of.Tiles;
        public IReadOnlyList<AnimTile> Lately => of.Lately;
        public IReadOnlyList<PreviewClip>? Preview(AnimTile tile) => of.Preview(tile);
        public bool Loved(AnimTile tile) => of.Loved(tile);
        public void Love(AnimTile tile, bool loved) => of.Love(tile, loved);
        public string Note(AnimTile tile) => string.Empty;

        public IAnimStage Tab => of.Tab;
        public AnimPerson Lead => of.lead;
        public IReadOnlyList<AnimPerson> Leads => of.leads;
        public void PickLead(AnimPerson person) => of.PickLead(person);
        public string Busy(AnimPerson person) => of.Busy(person);
        public int Running => of.Running;
        public void StopRunning() => of.StopRunning();

        /// <summary> The user's own comes first, as that is where most come back to. </summary>
        public IReadOnlyList<AnimBeside> Besides
        {
            get
            {
                var all = of.BesidesBut(Current);
                if (of.State != AnimState.Nothing && (of.Still ?? of.Shown) is { } own && (!own.Adult || of.Config.AdultContent))
                    all.Insert(0, new AnimBeside(string.Empty, own.Solo ? string.Empty : of.with.Name, own.Title, of.PartIn(own).Gives, of.State == AnimState.Waiting && of.Still == null));
                return all;
            }
        }

        /// <summary> What the two who are picked played last, or the first one alone. </summary>
        private (string One, string Other, AnimLast Last, long At)? Kept
        {
            get
            {
                for (var i = of.theirLasts.Count - 1; i >= 0; i--)
                {
                    var kept = of.theirLasts[i];
                    if ((kept.Last.Picture.Solo ? kept.One == of.lead.Name : Both(kept.One, kept.Other)) && (!kept.Last.Picture.Adult || of.Config.AdultContent))
                        return kept;
                }

                return null;
            }
        }

        private bool Both(string one, string other)
            => one == of.lead.Name && other == of.partner.Name || one == of.partner.Name && other == of.lead.Name;

        public AnimLast? Last => Kept?.Last;
        public float LastAgo => Kept is { } kept ? (of.Time() - kept.At) / 1000f : float.MaxValue;
        public string WhyNotAgain => Last is { Picture.Tile: { } tile } ? WhyNot(tile) : string.Empty;

        public void Again()
        {
            if (Last is { Picture.Tile: { } tile })
                Play(tile);
        }

        public AnimPerson With => of.partner;
        public IReadOnlyList<AnimPerson> People => of.partners;
        public string WhyNotWith(AnimPerson person) => string.Empty;

        public void Pick(AnimPerson person)
        {
            (of.partner, of.theirSorry) = (person, null);
            of.See();
        }

        public AnimTile? Now => Current?.Tile ?? Said?.Tile;
        public AnimState State => Current is not { } run ? AnimState.Nothing : run.Plays || of.AllOut(run) ? AnimState.Playing : AnimState.Waiting;

        public string Words
        {
            get
            {
                if (Current is not { } run)
                    return Said?.Why ?? string.Empty;

                var now = (run, run.Tile, State);
                if (wordsFor != now)
                {
                    wordsFor = now;
                    var late = of.IsOut(run.One) ? run.Other : run.One;
                    words = now.State == AnimState.Waiting ? $"Waiting for {ActorRules.First(late)}" : $"{run.Tile.Name} with {string.Join(" and ", run.Who)}";
                }

                return words;
            }
        }

        public int Mine(AnimTile tile)
        {
            if (tile.Solo)
                return 0;
            if (Current is { } run && run.Tile.Id == tile.Id)
                return run.One == of.lead.Name ? run.Mine : 1 - run.Mine;
            if (of.Swapped(tile, of.lead.Name, of.partner.Name) is { } set)
                return set;
            if (!of.leadParts.TryGetValue(tile, out var part))
                of.leadParts[tile] = part = AnimParts.Of(tile, of.leadSide, of.partnerSide);
            return part;
        }

        public bool Gives(AnimTile? tile) => tile != null ? AnimParts.Gives(tile, Mine(tile), of.leadSide, of.partnerSide) : AnimParts.Gives(of.leadSide, of.partnerSide);

        public string WhyNot(AnimTile tile)
        {
            if ((tile.Solo ? of.leadNot : of.twoNot) is { Length: > 0 } not)
                return not;
            if (!of.leadFits.TryGetValue(tile, out var why))
                of.leadFits[tile] = why = Fits(tile) ? string.Empty : tile.Solo ? "Not for its body." : NotTheseBodies;
            return why;
        }

        /// <summary> There is a file for these bodies. One that is not out yet has any: what it is shows once it is there. </summary>
        private bool Fits(AnimTile tile)
        {
            var (one, other) = (of.leadSide.Race, of.partnerSide.Race);
            if (tile.Solo)
                return one == 0 || of.library?.FilesFor(tile, [one]).Files is [not null];
            return one != 0 ? of.RacesFor(tile, Mine(tile), one, other) != null : other == 0 || of.RacesFor(tile, 1 - Mine(tile), other, 0) != null;
        }

        public void Play(AnimTile tile)
        {
            of.See();
            if (WhyNot(tile).Length > 0 || Current?.Tile.Id == tile.Id || tile.Adult && !of.Config.AdultContent)
                return;

            of.theirSorry = null;
            of.Start(tile, of.lead.Name, tile.Solo ? string.Empty : of.partner.Name, Mine(tile));
        }

        public void Stop()
        {
            if (Current is { } run)
                of.Over(run, "stopped by hand");
        }

        public void Swap()
        {
            if (Current is not { Tile.Solo: false, Other.Length: > 0 } run)
                return;

            run.Mine = 1 - run.Mine;
            (run.Work, run.Needs) = (null, run.Bodies != null);
            of.swapped.Remove((run.Other, run.One, run.Tile.Id));
            of.swapped[(run.One, run.Other, run.Tile.Id)] = run.Mine;
        }

        private (int, int) RacesOf(AnimTile tile)
            => tile.Solo ? (of.leadSide.Race, 0) : Mine(tile) == 0 ? (of.leadSide.Race, of.partnerSide.Race) : (of.partnerSide.Race, of.leadSide.Race);

        public TileChoice? Choices(AnimTile tile) => of.Choices(tile, RacesOf(tile));
        public string Pick(AnimTile tile, AnimSetting setting, AnimOption option) => of.Pick(tile, setting, option, RacesOf(tile));
        public Portraits.BodyScene? Themselves(AnimPicture picture, string who)
            => picture.Tile is { } tile && !of.noPart.Contains(of.lead.Name) ? of.Themselves(picture, of.lead.Name, who, Mine(tile), RacesOf(tile)) : null;
    }
}
