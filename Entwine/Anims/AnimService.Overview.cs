using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Entwine.Pairing;
using Entwine.Windows;

namespace Entwine.Anims;

/// <summary> What the Overview tab shows of all this: what the user plays or just played, with whom, what a pair asks, and which of the others play one together. Only read there; nothing here lays or
/// sends anything but by <see cref="Again"/> and <see cref="Answer"/>, which do what a click on the tile or on the toast does. </summary>
internal sealed partial class AnimService
{
    // ---- what plays ----

    private AnimPicture? pictured;

    public AnimPicture? Shown
    {
        get
        {
            if (round is { } own)
                return PictureOf(own.Tile);
            return (coming ?? duo) is not { } both ? null : both.Tile is { } tile ? PictureOf(tile) : PictureOf(both.Duet.Parcel, both.Adult);
        }
    }

    private AnimPicture PictureOf(AnimTile tile) => ReferenceEquals(pictured?.Tile, tile) ? pictured! : pictured = AnimPicture.Of(tile);

    private AnimPicture PictureOf(AnimParcel parcel, bool adult) => ReferenceEquals(pictured?.Parcel, parcel) && pictured!.Adult == adult ? pictured : pictured = AnimPicture.Of(parcel, adult);

    private AnimPicture? stillPictured;

    public AnimPicture? Still
    {
        get
        {
            if (StillOwn is { } own)
                return ReferenceEquals(stillPictured?.Tile, own.Tile) ? stillPictured : stillPictured = AnimPicture.Of(own.Tile);
            if (round is not { Pair.Length: > 0 } || (coming ?? duo) is not { } both)
                return null;
            if (both.Tile is { } tile)
                return ReferenceEquals(stillPictured?.Tile, tile) ? stillPictured : stillPictured = AnimPicture.Of(tile);
            return ReferenceEquals(stillPictured?.Parcel, both.Duet.Parcel) && stillPictured!.Adult == both.Adult ? stillPictured : stillPictured = AnimPicture.Of(both.Duet.Parcel, both.Adult);
        }
    }

    /// <summary> What the user plays, while the companion for the next one is still on its way; null for nothing. </summary>
    private Round? StillOwn => round is { Plays: false } next && before is { Plays: true } own && !AllThere(next) ? own : null;

    public (int Mine, bool Gives) PartIn(AnimPicture shown)
        => shown.Tile is { } tile ? (Mine(tile), Gives(tile)) : ((coming ?? duo)?.Duet.Mine ?? 0, Gives(null));

    /// <summary> The figures of what pairs sent, by the mark of it: the last few. </summary>
    private readonly List<(uint Mark, Task<IReadOnlyList<PreviewClip>?> Clips)> sentClips = new();

    public IReadOnlyList<PreviewClip>? Preview(AnimPicture picture)
    {
        if (picture.Tile is { } tile)
            return Preview(tile);
        if (picture.Parcel is not { } parcel)
            return null;

        var at = sentClips.Count - 1;
        while (at >= 0 && sentClips[at].Mark != parcel.Mark)
            at--;
        if (at < 0)
        {
            KnowBodies(parcel.First.Model, parcel.Second.Model);
            if (sentClips.Count >= KeptMarks)
                sentClips.RemoveAt(0);
            sentClips.Add((parcel.Mark, Task.Run(() => ClipsOf(parcel))));
            return null;
        }

        return sentClips[at].Clips is { IsCompletedSuccessfully: true } done ? done.Result : null;
    }

    private IReadOnlyList<PreviewClip>? ClipsOf(AnimParcel parcel)
        => LoneJudge.Preview(parcel.First, BodyOf) is { } one && LoneJudge.Preview(parcel.Second, BodyOf) is { } two ? [one, two] : null;

    // ---- what played ----

    private AnimLast? last;
    private long lastAt = long.MinValue / 2;

    public AnimLast? Last => last is { Picture.Adult: true } && !Config.AdultContent ? null : last;
    public float LastAgo => (Time() - lastAt) / 1000f;

    /// <summary> One that played is over. Called before it is forgotten. </summary>
    private void KeepLast(AnimPicture picture, AnimPerson person, string why)
    {
        var (mine, gives) = picture.Tile is { } tile ? (Mine(tile), Gives(tile)) : PartIn(picture);
        (last, lastAt) = (new AnimLast(picture, picture.Solo ? AnimPerson.Nobody : person, AnimWhy.Words(why, person.First), mine, gives), Time());
    }

    /// <summary> The one the user plays by themself or with a companion. </summary>
    private void KeepLast(Round over, string why)
        => KeepLast(AnimPicture.Of(over.Tile), over.With.Length > 0 ? new AnimPerson(over.With, AnimJoins.AtOnce, Actor: IsActor(over.With)) : AnimPerson.Nobody, why);

    /// <summary> And the one with a pair. </summary>
    private void KeepLast(Duo over, string why)
        => KeepLast(over.Tile is { } tile ? AnimPicture.Of(tile) : AnimPicture.Of(over.Duet.Parcel, over.Adult), over.With, why);

    private const string TheyChose = "They chose that one. Pick it from your own animations.";
    private long againSeen = long.MinValue / 2;

    public string WhyNotAgain
    {
        get
        {
            if (Last is not { } over)
                return NotThere;
            if (over.Picture.Tile is not { } tile)
                return TheyChose;

            // With the tab closed nobody looks at the two: that is done here, a few times a second.
            if (Time() - againSeen > ClosedAfter)
            {
                againSeen = Time();
                See();
            }

            if (tile.Solo || with.Name == over.With.Name && with.Pair == over.With.Pair)
                return WhyNot(tile);
            return PersonOf(over.With) is { } person ? WhyNotWith(person) : NotThere;
        }
    }

    public void Again()
    {
        if (Last is not { Picture.Tile: { } tile } over)
            return;

        if (!tile.Solo && (with.Name != over.With.Name || with.Pair != over.With.Pair))
        {
            if (PersonOf(over.With) is not { } person)
            {
                sorry = (tile, NotThere, Time());
                return;
            }

            Pick(person);
        }

        Play(tile);
        if (round == null && WhyNot(tile) is { Length: > 0 } not)
            sorry = (tile, not, Time());
    }

    public string Refused => round == null && (coming ?? duo) == null && sorry is { } said && (last == null || said.At > lastAt) ? said.Why : string.Empty;

    // ---- what a pair asks ----

    private AnimAsk? asking;
    private AnimQuestion? askingOf;
    private string askNot = string.Empty;

    public AnimAsk? Asks
    {
        get
        {
            // One that begins by itself asks nothing.
            if (shown is not { Starts: false } question)
                return null;

            if (asking == null || !ReferenceEquals(askingOf, question) || asking.Picture.Adult != shownAdult || asking.Not != askNot)
            {
                var parcel = question.Parcel;
                var mine = 1 - parcel.AskerPlays;
                var gives = shownAdult && !parcel.Unsaid ? (mine == 0) == parcel.FirstGives : AnimParts.Gives(me, other, alike: false);
                (asking, askingOf) = (new AnimAsk(AnimPicture.Of(parcel, shownAdult), new AnimPerson(question.Pal.Name, AnimJoins.SaysYes, question.Pal.Identity), mine, gives, askNot), question);
            }

            return asking;
        }
    }

    public float AskLeft => shown == null ? 0f : (float)Math.Max(0.0, (shownAt + AnimSession.AskedFor - DateTime.UtcNow).TotalSeconds);

    public void Answer(bool yes)
    {
        if (shown is not { Starts: false } question)
            return;

        // The toast asks the same and goes with it; where something is in the way, it comes back and says what.
        plugin.Toasts.Dismiss(ToastId);
        Answer(question, yes);
    }

    // ---- the others ----

    private readonly List<AnimCouple> couples = new();

    public IReadOnlyList<AnimCouple> Couples
    {
        get
        {
            couples.Clear();
            foreach (var one in watched.Values)
            {
                if (one.Plays >= 0 && one.OverAt == 0)
                    couples.Add(new AnimCouple(one.Host, one.Guest, one.Heard.Parcel.Title));
            }

            // And the user's companions among themselves.
            foreach (var run in runs)
            {
                if (run is { Goes: true, On: { } on, Other.Length: > 0 })
                    couples.Add(new AnimCouple(run.One, run.Other, on.Name));
            }

            return couples;
        }
    }

    public AnimPerson? PersonOf(string name)
    {
        if (name.Length == 0)
            return null;
        if (Companion(name) is { } config)
            return new AnimPerson(name, plugin.Companions.View(config) is { Out: true } or { ComingBack: true } ? AnimJoins.AtOnce : AnimJoins.Summoned);
        if (IsActor(name))
            return new AnimPerson(name, AnimJoins.AtOnce, Actor: true);

        if (Pairs?.Pals is { } pals)
        {
            for (var i = 0; i < pals.Count; i++)
            {
                if (pals[i].Name == name)
                    return new AnimPerson(name, AnimJoins.SaysYes, pals[i].Identity);
            }
        }

        return null;
    }

    /// <summary> The same one, as they are to be picked now; null when they are not there. </summary>
    private AnimPerson? PersonOf(AnimPerson was)
        => was.Joins != AnimJoins.SaysYes ? PersonOf(was.Name) is { Joins: not AnimJoins.SaysYes } companion ? companion : null
            : PalOf(was.Pair) is { } pal ? new AnimPerson(pal.Name, AnimJoins.SaysYes, pal.Identity) : null;
}
