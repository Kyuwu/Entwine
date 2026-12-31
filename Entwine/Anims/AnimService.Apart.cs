using System;
using System.Threading.Tasks;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Anims;

/// <summary> How the two are set apart by hand while an animation plays (Adjust, <see cref="AnimApart"/>): kept for each animation, so that it is so from the first moment the next time, and with a pair the
/// same on both screens. </summary>
internal sealed partial class AnimService
{
    /// <summary> It is kept once nobody has moved anybody for this long, in milliseconds. </summary>
    private const long ApartRests = 1000;

    /// <summary> Which one the bodies have now, when it is one of the user's own; how the two were set apart in it when that was last looked at, since when, and whether it is kept so. </summary>
    private AnimTile? apartIn;
    private LineUpOffset apartSeen, ownSeen;
    private long apartSince;
    private bool apartNews;

    /// <summary> And as pairing was told it last, or said it. </summary>
    private LineUpOffset apartSaid, hostSaid;

    /// <summary> How the two are set apart in this one, as it was left the last time. </summary>
    private LineUpOffset ApartIn(AnimTile tile)
        => Config.AnimApart is { Count: > 0 } kept && kept.FindLast(one => tile.Is(one.Id)) is { } last ? last.Offset() : LineUpOffset.Zero;

    /// <summary> And where the user's own body was in it, the last time with a companion. </summary>
    private LineUpOffset OwnIn(AnimTile tile)
        => Config.AnimApart is { Count: > 0 } kept && kept.FindLast(one => tile.Is(one.Id)) is { } last ? last.Me() : LineUpOffset.Zero;

    /// <summary> The bodies have this one from now on, with the two set apart so. Null for one that is not the user's own, or that they play alone: nothing is kept of it. </summary>
    private void WatchApart(AnimTile? tile, in LineUpOffset apart, in LineUpOffset host)
    {
        (apartIn, apartNews, layer.Apart.Stays) = (tile, false, tile != null);

        // Seen from how it was kept: a pair who had it on a moment earlier may have moved somebody already.
        (apartSeen, ownSeen) = (tile != null ? ApartIn(tile) : default, tile != null ? OwnIn(tile) : default);
        (apartSaid, hostSaid) = (AnimApart.Within(apart), AnimApart.Within(host));
    }

    /// <summary> Every frame: keeps what was set a moment ago. <paramref name="atOnce"/>: it is over, or another one takes its place. </summary>
    private void KeepApart(long now, bool atOnce = false)
    {
        if (apartIn is not { } tile)
            return;

        LineUpOffset set, own;
        lock (deformer.Gate)
        {
            set = layer.With.Length > 0 ? layer.Apart.Kept : apartSeen;
            // With a pair only how the two are to each other is kept, not where they were put as a whole: that is about the place, and the next time either may be the host. Where the user was with a companion
            // stays written down.
            own = layer.With.Length > 0 && duo == null ? layer.Apart.Host : ownSeen;
        }

        // On its way to a pair and back it is rounded, and that is no news.
        if (!set.Near(apartSeen) || !own.Near(ownSeen))
            (apartSeen, ownSeen, apartSince, apartNews) = (set, own, now, true);
        if (atOnce)
            apartIn = null;
        if (!apartNews || !atOnce && now - apartSince < ApartRests)
            return;

        apartNews = false;
        var kept = Config.AnimApart ??= [];
        var had = kept.RemoveAll(one => tile.Is(one.Id)) > 0;
        var (none, stays) = (set == LineUpOffset.Zero, own == LineUpOffset.Zero);
        if (none && stays && !had)
            return;

        if (!none || !stays)
        {
            kept.Add(new AnimSetApart
            {
                Id = tile.Id, Ahead = set.Forward, Right = set.Right, Up = set.Up, Turn = set.Turn,
                MeAhead = own.Forward, MeRight = own.Right, MeUp = own.Up, MeTurn = own.Turn,
            });
        }

        AnimSetApart.Tidy(kept);
        Config.Save();
        FileLog.Write($"animations: in {Called(tile)} the second is now {(none ? "as the animation has them" : LineUpMath.Describe(set) + " of where the animation has them")}{(stays ? string.Empty : $", you are {LineUpMath.Describe(own)} of where it has you")}, and that is kept");
    }

    /// <summary> With a pair both screens have the two the same way, as with the pace: whoever set it last counts. With the gate held, while it plays. </summary>
    private void ShareApart(IAnimPairs pairs, Duo on)
    {
        var apart = layer.Apart;
        apart.Shared = pairs.ApartShared;
        if (apart.Kept != apartSaid || apart.Host != hostSaid)
        {
            pairs.SetApart(apart.Kept, apart.Host);
        }
        else if (pairs.Apart != apartSaid || pairs.Host != hostSaid)
        {
            if (MayBeApart(on, pairs.Apart, apartSaid) is not { } may)
                return;
            if (may)
            {
                apart.Follow(pairs.Apart, pairs.Host);
            }
            else
            {
                // Then it is as it was on their screen too.
                FileLog.Write($"animations: {on.With.Name} set the two in {on.Called} so that it shows what is for adults, which you did not allow here, so they are back as they were");
                pairs.SetApart(apart.Kept, apart.Host);
            }
        }

        (apartSaid, hostSaid) = (apart.Kept, apart.Host);
    }

    /// <summary> How a pair would like the two to be, being looked at on a worker. </summary>
    private (Duo On, LineUpOffset At, Task<bool> Shows)? apartLooks;

    /// <summary> Where the user did not allow what is for adults, a pair does not set the two so that it shows that: before the yes they may have stood a step apart. Null while it is looked at.
    /// What shows it as the two are now, <paramref name="now"/>, is the user's own, who chose it. </summary>
    private bool? MayBeApart(Duo on, LineUpOffset theirs, LineUpOffset now)
    {
        var grown = Config.AdultContent && (on.Adult || Pairs is not { } pairs || pairs.GrownWith(on.With.Pair) && !pairs.EverydayOnly);
        if (grown || theirs.Near(now) || on.Bodies is not { } bodies)
            return true;

        if (apartLooks is not { } looks || !ReferenceEquals(looks.On, on) || looks.At != theirs)
        {
            var parcel = on.Duet.Parcel;
            apartLooks = looks = (on, theirs, Task.Run(() => AnimTogether.ShowsAdult(parcel, bodies[0], bodies[1], BodyOf, theirs) && !AnimTogether.ShowsAdult(parcel, bodies[0], bodies[1], BodyOf, now)));
        }

        return looks.Shows.IsCompleted ? looks.Shows is { IsCompletedSuccessfully: true, Result: false } : null;
    }
}
