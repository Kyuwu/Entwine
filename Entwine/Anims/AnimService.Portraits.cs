using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Entwine.Companions;
using Entwine.Portraits;

namespace Entwine.Anims;

/// <summary> The people of the pictures as themselves: whose bodies they have, and the movement made to measure for those, as when it plays. Everything slow is done aside, and only for what is on
/// the screen; until it is there, and for whoever is not, there are the figures of bones. </summary>
internal sealed partial class AnimService
{
    /// <summary> Who is in a picture: by whose looks they are shown, how their bodies are (the other one null for nobody), which part the user has, and the files they play. </summary>
    private readonly record struct Seating(string Me, string Them, AnimBody Mine, AnimBody? Theirs, int Part, string Files)
    {
        /// <summary> Nothing has to be made anew. How a body is made besides its bones is told to the picture at any time. </summary>
        public bool Like(in Seating other)
            => Me == other.Me && Them == other.Them && Part == other.Part && Files == other.Files && Mine.Like(other.Mine) && Theirs.HasValue == other.Theirs.HasValue
                && (Theirs is not { } one || one.Like(other.Theirs!.Value));
    }

    /// <summary> One picture with the two it was made for. </summary>
    private sealed class Sitting
    {
        public Seating For;
        public Task<BodyScene?>? Work;
        public BodyScene? Scene;
        public AnimCast.Pieces? Read;
        public long Asked;

        /// <summary> What is picked in its mod, for which bodies, and the files that come of it. </summary>
        public TileChoice? Choice;
        public (int Mine, int Theirs, int Part) Races;
        public string Files = string.Empty;

        /// <summary> It was not made, as nobody looked at it any more when its turn came. </summary>
        public bool Skipped;
    }

    /// <summary> How many are kept: some screens full, and how many are made at a time. And in milliseconds how long a body is taken to be as it was seen, after which nobody waits for one
    /// that is not drawn, and after which a picture that waits its turn is on no screen any more. </summary>
    private const int MostSittings = 48, SitAtOnce = 3;
    private const long SeatEvery = 700, SeatWaits = 400, Unseen = 400;

    private readonly Dictionary<object, Sitting> sittings = new(ReferenceEqualityComparer.Instance);
    private readonly SemaphoreSlim sitters = new(SitAtOnce);

    /// <summary> Who is asked for, when they were last, and how their body is; null while they are not there. </summary>
    private readonly Dictionary<string, (long Asked, long Seen, AnimBody? Body)> seats = new(StringComparer.Ordinal);
    private string seated = string.Empty;
    private long seatedAt;

    public AnimBody? BodyFor(string name) => name.Length == 0 ? null : SeatOf(name) ?? plugin.Portraits?.BodyOf(name);

    public BodyScene? Themselves(AnimPicture picture, string who)
        => meNoPart != false ? null : Themselves(picture, deformer.LocalName, who, picture.Tile is { } tile ? Mine(tile) : PartIn(picture).Mine, picture.Tile is { } chosen ? RacesOf(chosen) : default);

    /// <summary> The same with somebody of this name in the user's place, and which part they have; "sides" are the bodies its mod's settings are read for. </summary>
    private BodyScene? Themselves(AnimPicture picture, string me, string who, int part, (int, int) sides)
    {
        if (!Config.RealBodies || library is not { } from || me.Length == 0)
            return null;

        // Who is not there is shown as when they were; a companion that never was, but looks like the user, as the user.
        if ((SeatOf(me) ?? plugin.Portraits?.BodyOf(me)) is not { } mine)
            return null;
        var (them, theirs) = (who, (AnimBody?)null);
        if (!picture.Solo && who.Length > 0 && who != me)
            theirs = SeatOf(who) ?? plugin.Portraits?.BodyOf(who);
        if (theirs == null)
        {
            // Nobody looked yet whether they are there: that takes a few frames, and what was shown before stays as long.
            if (!picture.Solo && who.Length > 0 && who != me && seats[who].Seen == 0)
                return sittings.GetValueOrDefault(picture.Key)?.Scene;

            var alike = !picture.Solo && me == deformer.LocalName && Companion(who) is { Look: CompanionLook.Me };
            (them, theirs) = (alike ? me : string.Empty, alike ? mine : null);
        }

        var now = Time();
        if (!sittings.TryGetValue(picture.Key, out var sitting))
        {
            while (sittings.Count >= MostSittings && sittings.MinBy(s => s.Value.Asked) is var oldest && now - oldest.Value.Asked > 1000)
                sittings.Remove(oldest.Key);
            sittings[picture.Key] = sitting = new Sitting();
        }

        sitting.Asked = now;
        if (sitting.Work is { IsCompleted: true } done)
        {
            if (sitting.Skipped)
                sitting.For = default;
            else
                sitting.Scene = done.IsCompletedSuccessfully ? done.Result : null;
            (sitting.Work, sitting.Skipped) = (null, false);
        }

        if (picture.Tile is { } chosen)
            SeeFiles(from, sitting, chosen, sides, (mine.Bones.Model, theirs?.Bones.Model ?? mine.Bones.Model, part));
        var wanted = new Seating(me, them, mine, theirs, part, sitting.Files);
        if (sitting.Work == null && !sitting.For.Like(wanted))
        {
            sitting.For = wanted;
            sitting.Work = Sit(sitting, from, picture, wanted);
        }

        if (sitting.Scene is { } scene && sitting.Work == null)
        {
            scene.People[Math.Min(part, scene.People.Length - 1)].Build = mine.Build;
            if (scene.People.Length == 2 && theirs is { } other)
                scene.People[1 - part].Build = other.Build;
        }

        return sitting.Scene;
    }

    /// <summary> Which files it plays for these bodies: looked at again only when something else is picked in its mod, which is known a moment later than the rest. </summary>
    private void SeeFiles(AnimLibrary from, Sitting sitting, AnimTile tile, (int, int) sides, (int Mine, int Theirs, int Part) races)
    {
        var choice = Choices(tile, sides);
        if (sitting.Files.Length > 0 && ReferenceEquals(choice, sitting.Choice) && races == sitting.Races)
            return;

        (sitting.Choice, sitting.Races) = (choice, races);
        int[] order = tile.People == 1 ? [races.Mine] : races.Part == 0 ? [races.Mine, races.Theirs] : [races.Theirs, races.Mine];
        sitting.Files = "of " + string.Join('|', from.FilesFor(tile, order, choice).Files);
    }

    private async Task<BodyScene?> Sit(Sitting sitting, AnimLibrary from, AnimPicture picture, Seating who)
    {
        await sitters.WaitAsync().ConfigureAwait(false);
        try
        {
            if (Time() - sitting.Asked > Unseen)
            {
                sitting.Skipped = true;
                return null;
            }

            return await Task.Run(() => picture.Tile is { } tile ? SceneOf(sitting, from, tile, who) : SceneOf(picture.Parcel!, who)).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            FileLog.Write($"pictures: one cannot be shown with real bodies: {Kind(e)}");
            return null;
        }
        finally
        {
            sitters.Release();
        }
    }

    /// <summary> One of the user's own list. With nobody else the other part is for a usual body it has a file for, of bones. </summary>
    private BodyScene? SceneOf(Sitting sitting, AnimLibrary from, AnimTile tile, in Seating who)
    {
        var (me, mine, part) = (new Sitter(who.Me, who.Mine), who.Mine, who.Part);
        if (tile.People == 1)
            return Make([me]);

        var others = who.Theirs is { } there ? [there]
            : new[] { mine.Bones.Model }.Concat(tile.Anim.Variants.SelectMany(make => make.Parts[1 - part].Files.Keys)).Distinct().Select(BodyOf).OfType<ClipBody>().Select(bones => new AnimBody(bones, 1f, true));
        foreach (var other in others)
        {
            int[] races = part == 0 ? [mine.Bones.Model, other.Bones.Model] : [other.Bones.Model, mine.Bones.Model];
            if (from.FilesFor(tile, races, sitting.Choice).Files is not [not null, not null])
                continue;
            var them = new Sitter(who.Them, other);
            return Make(part == 0 ? [me, them] : [them, me]);
        }

        return null;

        BodyScene? Make(Sitter[] people)
        {
            sitting.Read = AnimCast.Show(from, tile, Array.ConvertAll(people, one => one.Body.Bones.Model), sitting.Choice, BodyOf, sitting.Read, out _);
            return sitting.Read?.For(Array.ConvertAll(people, one => one.Body), people.Length == 1 ? 0 : part, !tile.Adult) is { } fitted ? BodyScene.Make(fitted, people, tile.Anim.Place) : null;
        }
    }

    /// <summary> One that a pair sent. </summary>
    private BodyScene? SceneOf(Pairing.AnimParcel parcel, in Seating who)
    {
        if ((who.Part == 0 ? BodyOf(parcel.Second.Model) : BodyOf(parcel.First.Model)) is not { } usual)
            return null;

        var (me, them) = (new Sitter(who.Me, who.Mine), new Sitter(who.Them, who.Theirs ?? new AnimBody(usual, 1f, true)));
        Sitter[] two = who.Part == 0 ? [me, them] : [them, me];
        AnimRole[] roles = [new(parcel.First, BodyOf(parcel.First.Model), two[0].Body.Bones, two[0].Body.Size), new(parcel.Second, BodyOf(parcel.Second.Model), two[1].Body.Bones, two[1].Body.Size)];
        return FittedMotion.For(roles, parcel.Opposite, who.Part) is { } fitted ? BodyScene.Make(fitted, two, AnimPlace.Free) : null;
    }

    /// <summary> How somebody's body is, as it was seen last; null while it was not, or is not there. Asked every frame for whom the pictures show. </summary>
    private AnimBody? SeatOf(string name)
    {
        seats.TryGetValue(name, out var seat);
        seats[name] = seat with { Asked = Time() };
        return seat.Body;
    }

    /// <summary> Has the bodies the pictures ask for looked at, one after another: they can change at any time. </summary>
    private void TickPortraits(long now)
    {
        if (seats.Count == 0)
            return;

        lock (deformer.Gate)
        {
            if (seated.Length > 0)
            {
                if (layer.Seats.Take() is [var body])
                    Seated(body.TakesPart ? body : null);
                else if (now - seatedAt > SeatWaits)
                    Seated(null);
                else
                    return;
            }

            foreach (var (name, seat) in seats)
            {
                if (now - seat.Asked > 5000)
                {
                    seats.Remove(name);
                    return;
                }

                if (now - seat.Asked > 1000 || now - seat.Seen < SeatEvery)
                    continue;
                (seated, seatedAt) = (name, now);
                layer.Seats.Ask(name);
                return;
            }
        }

        void Seated(AnimBody? body)
        {
            if (seats.TryGetValue(seated, out var seat))
            {
                // The same bones stay, so that nothing is made anew for them.
                if (body is { } seen && seat.Body is { } known && known.Like(seen))
                    body = known with { Build = known.Build is { } before && seen.Build is { } build && build.Like(before) ? before : seen.Build };
                seats[seated] = seat with { Seen = now, Body = body };
                if (body is { } there)
                    plugin.Portraits?.Knows(seated, there);
            }

            seated = string.Empty;
            layer.Seats.Forget();
        }
    }
}
