using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Entwine.Companions;
using Entwine.Deform;

namespace Entwine.Anims;

/// <summary> Animations the user's companions, and the actors of a posing tool, play without the user: two of them together, or one alone. Several go on at once, and beside the user's own.
/// Each has a layer of its own, as what two pairs play together has (<see cref="Watched"/>). </summary>
internal sealed partial class AnimService
{
    /// <summary> One of these, from the click until nothing of it is left on the bodies. </summary>
    private sealed class Run
    {
        /// <summary> Who it is played on: the one stays where they stand, the other (empty for nobody) is drawn there too. </summary>
        public required string One, Other;

        /// <summary> What is chosen for them, and which part the one has in it. </summary>
        public required AnimTile Tile;
        public required int Mine;

        /// <summary> What is on the bodies now, null for nothing yet; and the part of the one in that. </summary>
        public AnimTile? On;
        public int OnMine;

        public AnimBody[]? Bodies;
        public Task<Opened>? Work;
        public TileChoice? Choice;

        /// <summary> It has to be opened: for the first time, for other parts or bodies, or because its mod was set otherwise (<see cref="Again"/>). </summary>
        public bool Needs, Again;

        /// <summary> The settings have news of it, to be written once nobody waits. </summary>
        public bool News;

        public readonly AnimLayer Layer = new() { Log = FileLog.Write };
        public readonly AnimSounds Sounds = new() { Most = 8 };
        public readonly AnimEffects Effects = new();
        public readonly AnimEnds Ends = new();
        public IEffectOut? Out;
        public long Since, OverAt;

        /// <summary> Whether the one has the giver's part, and for which tile and part that was looked at. </summary>
        public (AnimTile? Tile, int Mine, bool Gives) GivesOf;

        /// <summary> Said of each of the two in the list of people. </summary>
        public required string NoteOne, NoteOther;

        public bool Plays => On != null;
        public bool Goes => OverAt == 0;
        public string[] Who => Other.Length > 0 ? [One, Other] : [One];
        public bool Has(string name) => name.Length > 0 && (One == name || Other == name);
        public bool Of(string one, string other) => One == one && Other == other || Other.Length > 0 && One == other && Other == one;
    }

    private readonly List<Run> runs = new();
    private readonly List<string> standing = new();

    private const string BesideYou = "With you now", PlaysAlone = "Plays alone", NoRoom = "No more companions can be out at once.", FarApart = "These two are too far from each other.";

    // ---- who is in one ----

    /// <summary> What this companion plays without the user; null for nothing. </summary>
    private Run? RunOf(string name)
    {
        foreach (var run in runs)
        {
            if (run.Goes && run.Has(name))
                return run;
        }

        return null;
    }

    /// <summary> This companion is in one without the user, if only on the way back out of it. </summary>
    private bool InRun(string name)
    {
        foreach (var run in runs)
        {
            if (run.Has(name))
                return true;
        }

        return false;
    }

    /// <summary> A companion the user's own animation has now, or waits for. </summary>
    private bool WithUser(string name)
        => name.Length > 0 && (round is { Pair.Length: 0 } now && (now.With == name || now.Along == name) || before is { } still && (still.With == name || still.Along == name));

    public string Busy(AnimPerson person)
        => person.Joins is AnimJoins.SaysYes or AnimJoins.Alone ? string.Empty
            : RunOf(person.Name) is { } run ? run.One == person.Name ? run.NoteOne : run.NoteOther
            : WithUser(person.Name) ? BesideYou : string.Empty;

    private readonly List<AnimBeside> besides = new();

    public IReadOnlyList<AnimBeside> Besides => BesidesBut(null);

    /// <summary> Every one of these that goes on, but this one. </summary>
    private List<AnimBeside> BesidesBut(Run? shown)
    {
        besides.Clear();
        foreach (var run in runs)
        {
            if (run.Goes && !ReferenceEquals(run, shown) && (!run.Tile.Adult || Config.AdultContent))
                besides.Add(new AnimBeside(run.One, run.Other, run.Tile.Name, GivesIn(run), !run.Plays && !AllOut(run)));
        }

        return besides;
    }

    /// <summary> The one has the giver's part in what the two play. Looked at again only when they are to play another one, or change parts. </summary>
    private bool GivesIn(Run run)
    {
        if (!ReferenceEquals(run.GivesOf.Tile, run.Tile) || run.GivesOf.Mine != run.Mine)
            run.GivesOf = (run.Tile, run.Mine, AnimParts.Gives(run.Tile, run.Mine, SideFor(run.One), SideFor(run.Other)));
        return run.GivesOf.Gives;
    }

    /// <summary> What companions played last without the user, for each two of them or for one alone; the oldest goes first. Until Entwine is loaded again. </summary>
    private readonly List<(string One, string Other, AnimLast Last, long At)> theirLasts = new();
    private const int MostTheirLasts = 8;

    private void KeepTheirs(Run run, string why)
    {
        if (run.On is not { } tile)
            return;

        theirLasts.RemoveAll(kept => run.Of(kept.One, kept.Other));
        if (theirLasts.Count >= MostTheirLasts)
            theirLasts.RemoveAt(0);

        // Where the reason is that one of them went, it names that one.
        var with = run.Other.Length > 0 ? new AnimPerson(run.Other, AnimJoins.AtOnce, Actor: IsActor(run.Other)) : AnimPerson.Nobody;
        var gone = run.Other.Length == 0 || !IsOut(run.One) ? run.One : run.Other;
        theirLasts.Add((run.One, run.Other, new AnimLast(AnimPicture.Of(tile), with, AnimWhy.Words(why, ActorRules.First(gone)), run.OnMine, GivesIn(run)), Time()));
    }

    public int Running
    {
        get
        {
            var count = 0;
            foreach (var run in runs)
                count += run.Goes ? 1 : 0;
            return count;
        }
    }

    public void StopRunning() => EndRuns("all of them were stopped by hand");

    // ---- begin and end ----

    /// <summary> These companions play this from now on. Whatever else one of them is in ends; what the two play already goes on until the new one is ready. </summary>
    private void Start(AnimTile tile, string one, string other, int mine)
    {
        FreeOfUser(one);
        FreeOfUser(other);
        Run? same = null;
        foreach (var run in runs)
        {
            if (!run.Goes)
                continue;
            if (run.Of(one, other))
                same = run;
            else if (run.Has(one) || run.Has(other))
                Over(run, "one of them plays something else");
        }

        if (same != null)
        {
            (same.Tile, same.Mine) = (tile, same.One == one ? mine : 1 - mine);
            (same.Work, same.Needs, same.Again, same.Since) = (null, true, false, Time());
        }
        else
        {
            var run = new Run
            {
                One = one, Other = other, Tile = tile, Mine = mine, Since = Time(), Needs = true,
                NoteOne = other.Length > 0 ? $"With {ActorRules.First(other)}" : PlaysAlone, NoteOther = $"With {ActorRules.First(one)}",
            };
            run.Ends.Choose();
            runs.Add(run);
        }

        FileLog.Write($"animations: {Called(tile)} is chosen for {one}{(other.Length > 0 ? $" and {other}" : " alone")}, without you; {one} is {(mine == 0 ? "the first" : "the second")}");
        Summon(one);
        Summon(other);
    }

    private void Summon(string name)
    {
        if (Companion(name) is { } config && plugin.Companions.View(config) is { Out: false, ComingBack: false })
            plugin.Companions.AskSummon(config);
    }

    /// <summary> The user's own animation lets go of this companion: one for two ends, and in a dance only the companion stops. </summary>
    private void FreeOfUser(string name)
    {
        if (!WithUser(name) || round is not { } now)
            return;

        if (now.With != name && before?.With != name && now.Along == name)
        {
            lock (deformer.Gate)
                LetAlong(now, "it plays something else");
            now.CannotAlong = name;
            return;
        }

        // Only waited for: what the user plays by themself or with somebody else goes on without it.
        if (before is { Plays: true } still && still.With != name && still.Along != name)
        {
            BackTo(still);
            return;
        }

        End("the companion plays something else");
    }

    /// <summary> It ends: softly, or <paramref name="atOnce"/> where nothing of it may be seen any longer. </summary>
    private void Over(Run run, string why, bool atOnce = false)
    {
        if (run.Goes)
        {
            FileLog.Write($"animations: {Called(run.Tile)} of {string.Join(" and ", run.Who)} is over: {why}");
            KeepTheirs(run, why);
            run.OverAt = Time();
        }

        (run.Work, run.Needs) = (null, false);
        lock (deformer.Gate)
        {
            if (atOnce)
                run.Layer.Drop();
            else
                run.Layer.Stop();
        }
    }

    private void EndRuns(string why)
    {
        foreach (var run in runs)
        {
            if (run.Goes)
                Over(run, why);
        }
    }

    /// <summary> The user wants this companion for themself: whatever it plays without them ends. </summary>
    private void EndRunOf(string name)
    {
        if (RunOf(name) is { } run)
            Over(run, "you play with one of them now");
    }

    /// <summary> The bodies are gone, or Entwine is: all of them end at once. </summary>
    private void LeaveRuns(string why)
    {
        foreach (var run in runs)
        {
            Over(run, why, atOnce: true);
            LetGo(run);
        }

        runs.Clear();
        theirSorry = null;
        plugin.Companions?.AskStand([]);
    }

    private void LetGo(Run run)
    {
        lock (deformer.Gate)
        {
            run.Layer.Drop();
            deformer.Others.Remove(run.Layer);
        }

        run.Effects.Tick(run.Layer, deformer.Gate, run.Out, false, 0f);
        run.Sounds.Tick(run.Layer, deformer.Gate, SoundOut, true, 0f, run.Effects);
        if (run.Out is { } way)
            effectShare?.Drop(way);
        run.Out = null;
    }

    // ---- every frame ----

    private void TickRuns(long now, float dt)
    {
        if (theirSorry is { } said && now - said.At > SaidFor)
            theirSorry = null;
        if (runs.Count == 0)
            return;

        standing.Clear();
        for (var i = runs.Count - 1; i >= 0; i--)
        {
            var run = runs[i];
            if (Goes(run, now, dt))
                continue;
            LetGo(run);
            runs.RemoveAt(i);
        }

        // Whoever is in one stays on their spot, however far the user goes, until they are out of it.
        foreach (var run in runs)
        {
            if (run.Goes && !(run.Plays || AllOut(run)))
                continue;
            standing.Add(run.One);
            if (run.Other.Length > 0)
                standing.Add(run.Other);
        }

        plugin.Companions?.AskStand(standing);
    }

    /// <summary> One of them, for one frame. False once nothing of it is left. </summary>
    private bool Goes(Run run, long now, float dt)
    {
        var (layer, looked) = (run.Layer, false);
        lock (deformer.Gate)
        {
            if (!deformer.Others.Contains(layer))
                deformer.Others.Add(layer);

            var one = deformer.Find(run.One);
            var other = run.Other.Length > 0 ? deformer.Find(run.Other) : null;
            if (run.Goes)
            {
                var sees = SeesOf(run, one, other, now);
                var adult = run.Tile.Adult || run.On is { Adult: true };
                if (run.Ends.Why(sees, dt, run.Plays, adult) is { Length: > 0 } why)
                {
                    // Nobody would know why nothing comes of the click.
                    if (why == AnimEnds.NotCome)
                        Sorry(run, NoteOf(run.One) is { Length: > 0 } first ? first : NoteOf(run.Other) is { Length: > 0 } second ? second : "They could not come.", now);
                    else if (sees.NoPart)
                        Sorry(run, NotTheseBodies, now);
                    Over(run, why, atOnce: adult && !sees.Adult || sees.NoPart || !sees.On);
                }
                else if (layer.Guest.TooFar)
                {
                    Sorry(run, FarApart, now);
                    Over(run, "the one cannot be drawn so far from where they are");
                }
                else
                {
                    looked = LookAt(run);
                }
            }

            // As fast as the one is set to move, and in group pose as fast as time goes there.
            layer.Rest = one != null && plugin.Tools is { } speeds ? speeds.SpeedOf(one) : 1f;
            layer.World = one?.GameTime ?? 1f;
            layer.Pace(false, 1f, dt);
        }

        // Penumbra is asked without the gate: the game's drawing waits for that.
        if (looked && library is { } from)
        {
            OpenFor(run, from);
            lock (deformer.Gate)
                Finish(run, now);
        }

        if (run.News)
        {
            run.News = false;
            Config.Save();
        }

        run.Effects.Tick(layer, deformer.Gate, run.Out ??= effectShare?.Take(), Config.AdultContent, dt, Config.AnimEffects);
        run.Sounds.Tick(layer, deformer.Gate, SoundOut, !Config.AnimSounds, dt, run.Effects);
        return run.Goes || layer.Shows && now - run.OverAt < WatchedLeaves;
    }

    private string NoteOf(string name) => Companion(name) is { } config ? plugin.Companions.View(config).Note : string.Empty;

    /// <summary> What is seen of the companions in one. What the user does ends nothing of it. With the gate held. </summary>
    private AnimSees SeesOf(Run run, SceneMember? one, SceneMember? other, long now)
    {
        var two = run.Other.Length > 0;
        var (first, second) = (ViewOf(run.One), ViewOf(run.Other));
        var asked = now - run.Since < OnItsWay;
        return new AnimSees
        {
            On = Config.Works, Adult = Config.AdultContent, MayWalk = true,
            Broke = deformer.Fault != null || run.Layer.Failure != null ? "Entwine stopped after an error" : run.Plays && !run.Layer.Plays ? "another animation has one of them" : string.Empty,
            Cutscene = InCutscene(), Posing = Plugin.ClientState.IsGPosing,
            Held = one != null && IsHeld(one) || other != null && IsHeld(other),
            NoPart = TakesNoPart(one) || TakesNoPart(other),
            OtherHere = one is { Present: true } && (!two || other is { Present: true }),
            OtherOut = asked || (first.Out || first.ComingBack) && (!two || second.Out || second.ComingBack),
            OtherComes = first.ComingBack || !first.Drawn || two && (second.ComingBack || !second.Drawn),
        };
    }

    /// <summary> Everybody it is played on is out and drawn. </summary>
    private bool AllOut(Run run) => IsOut(run.One) && (run.Other.Length == 0 || IsOut(run.Other));

    private bool IsOut(string name) => ViewOf(name) is { Out: true, Drawn: true, Unseen: false } && deformer.Find(name) is { Present: true };

    /// <summary> The first step, as for the user's own: everybody is there, and it was seen how they are made. With the gate held. </summary>
    private bool LookAt(Run run)
    {
        var layer = run.Layer;
        if (!AllOut(run))
            return false;

        // Drawn anew as another body: made to measure for that one, from where it is.
        if (run.Plays && run.Work == null && layer.Another)
            run.Bodies = null;
        if (run.Bodies != null)
            return true;

        if (!layer.Asks)
            layer.Ask(run.Who);
        run.Bodies = layer.TakeSeen();
        if (run.Bodies == null)
            return false;

        (run.Work, run.Needs) = (null, true);
        // Only now is it known what they are, and with that who takes which part.
        if (!run.Plays)
            run.Mine = PartOf(run.Tile, run.One, run.Other);
        return true;
    }

    /// <summary> The second: its files are opened for these bodies on a worker. </summary>
    private void OpenFor(Run run, AnimLibrary from)
    {
        FollowPicks(run, from);
        if (!run.Needs || run.Bodies is not { } bodies)
            return;

        run.Needs = false;
        var (tile, mine) = (run.Tile, run.Mine);
        LearnPicks(from, tile, now: true);
        run.Work = Task.Run(() => Open(from, tile, mine, bodies) with { Choice = ChoiceIn(from, tile, mine, bodies) });
    }

    /// <summary> And the last: it begins. With the gate held. </summary>
    private void Finish(Run run, long now)
    {
        var (one, other) = (deformer.Find(run.One), run.Other.Length > 0 ? deformer.Find(run.Other) : null);
        if (run.Work is not { IsCompleted: true } work || one == null)
            return;

        // They begin once they stand, and once nothing else of an animation is on them any more.
        if (!run.Plays && (one.Walks || other is { Walks: true } || ShownElsewhere(run.Who, run.Layer)))
            return;
        if (!run.Plays && other != null && WhyNotNear(one, other).Length > 0)
        {
            Sorry(run, FarApart, now);
            Over(run, "the two stand too far from each other");
            return;
        }

        run.Work = null;
        var made = work.IsCompletedSuccessfully ? work.Result : new Opened(run.Mine, run.Bodies!, null, string.Empty, work.Exception != null ? Kind(work.Exception) : "it was called off");
        if (made.Cast is { } cast)
            Begin(run, made, cast);
        else
            CannotPlay(run, made, now);
    }

    /// <summary> With the gate held. </summary>
    private void Begin(Run run, Opened made, IReadOnlyList<FittedMotion> cast)
    {
        var (layer, tile, who) = (run.Layer, run.Tile, run.Who);
        var (two, goesOn) = (who.Length == 2 && cast.Count == 2, run.On?.Id == tile.Id);
        var (again, dances) = (goesOn && run.Again, tile.Solo);
        var gives = (made.Mine == 0) == (tile.Anim.Parts[0].Side != PartSide.Takes);

        // Set apart as the user last left the two in this one, when they played it themself.
        layer.Begin(cast, who, made.Bodies, goesOn && !(again && dances), at: again && dances ? 0.0 : null, spots: new AnimSpots(made.Mine, false, two ? ApartIn(tile) : default));
        if (again && !dances)
            layer.SoundsAnew();
        layer.Meant(two ? made.Opening : string.Empty, gives ? run.One : run.Other, gives ? run.Other : run.One);
        if (two)
            layer.Guest.Begin(run.One, run.Other, layer.OnFeet(run.Other));

        if (!run.Plays)
            run.Ends.Begin(new AnimSees { MayWalk = true });
        (run.On, run.OnMine, run.Choice, run.Again) = (tile, made.Mine, made.Choice, false);
        if (goesOn)
            return;

        run.News = KeepLately(tile);
        FileLog.Write($"animations: {Called(tile)} plays on {string.Join(" and ", who)}; {Running} without you at once");
        SayFaces(cast);
    }

    /// <summary> What is on the bodies goes on, if there is anything; else it is over, and the tab says so. </summary>
    private void CannotPlay(Run run, Opened made, long now)
    {
        FileLog.Write($"animations: {Called(run.Tile)} cannot be played by {string.Join(" and ", run.Who)}: {made.Why}");
        Sorry(run, NotReadable, now);

        // Only this way round there is none: that is forgotten, or these two would be refused it each time.
        var same = run.On?.Id == run.Tile.Id;
        if (!run.Tile.Solo && !(same && run.Mine == run.OnMine))
        {
            swapped.Remove((run.One, run.Other, run.Tile.Id));
            swapped.Remove((run.Other, run.One, run.Tile.Id));
            if (same)
                swapped[(run.One, run.Other, run.Tile.Id)] = run.OnMine;
            leadFits.Remove(run.Tile);
        }

        // Laid for a body that one of them no longer has, it cannot go on either.
        if (run.On is { } on && !run.Layer.Another)
            (run.Tile, run.Mine, run.Again) = (on, run.OnMine, false);
        else
            Over(run, "it cannot be played");
    }

    /// <summary> Something else was picked in its mod while it plays, so it is opened anew. </summary>
    private void FollowPicks(Run run, AnimLibrary from)
    {
        if (run is not { Plays: true, Work: null, Needs: false, Choice: { } was })
            return;

        if (PickedAnew(from, run.Tile, was) is not { } choice)
            return;

        run.Choice = choice;
        if (choice.Print != was.Print)
            (run.Again, run.Needs) = (true, true);
    }
}
