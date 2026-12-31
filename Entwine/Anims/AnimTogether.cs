using System;
using Entwine.Pairing;

namespace Entwine.Anims;

/// <summary> What it takes to play an animation together with a pair, without the game: what the user's own Entwine makes of one that was sent, and the two movements made to measure. The rules of
/// asking and answering, and what goes over the mailbox, are pairing's (<see cref="IAnimPairs"/>). </summary>
internal static partial class AnimTogether
{
    /// <summary> Why one cannot be played with a pair though it could be with a companion: not even its coarsest shape fits into what may be sent. </summary>
    public const string TooLong = "Too long to send.", TooLongForOlder = "Too long for their older Entwine.";

    /// <summary> Whether an animation that was sent is for adults by this Entwine's own rules, whatever the sender says: by its bones, its opening and its title.
    /// When in doubt it is. How the two move in it is judged by Look. </summary>
    private static bool ForAdults(AnimParcel parcel)
    {
        if (parcel.Adult || parcel.Opening.Length > 0 || Moves(parcel.First) || Moves(parcel.Second))
            return true;

        try
        {
            return !OwnAnims.Named(parcel.Title) && !Finder.IsEveryday(parcel.Title);
        }
        catch (Exception)
        {
            return true;
        }

        static bool Moves(BoneMotion motion)
        {
            for (var i = 0; i < motion.Count; i++)
            {
                if (Array.IndexOf(BoneMotion.Known, motion.Bone(i)) is var bone && bone >= BoneMotion.FirstAdult && bone < BoneMotion.FirstHanging)
                    return true;
            }

            return false;
        }
    }

    /// <summary> What the user and the pair do, in this order, made to measure for the two as they are drawn here. Null where one takes no part. For a worker.
    /// "atMine": it is played at the user's spot, so the pair comes to them. "equip" finds its sounds and effects by name. </summary>
    public static FittedMotion[]? Fit(AnimParcel parcel, int mine, bool atMine, AnimBody me, AnimBody them, Func<int, ClipBody?> bodyOf, Action<BoneMotion, int>? equip = null)
    {
        if (!me.TakesPart || !them.TakesPart)
            return null;

        foreach (var (motion, part) in new[] { (parcel.First, 0), (parcel.Second, 1), (parcel.IntoFirst, 0), (parcel.IntoSecond, 1) })
        {
            if (motion is { Sent: not null })
                equip?.Invoke(motion, part);
        }

        mine = mine == 1 ? 1 : 0;
        var roles = new AnimRole[2];
        (roles[mine], roles[1 - mine]) = (Role(mine, me), Role(1 - mine, them));
        return FittedMotion.For(roles, parcel.Opposite, atMine ? mine : 1 - mine) is { } fitted ? [fitted[mine], fitted[1 - mine]] : null;

        // Everyday is what both screens were told, or something could begin on one of the two alone.
        AnimRole Role(int part, AnimBody body)
        {
            var (motion, into) = part == 0 ? (parcel.First, parcel.IntoFirst) : (parcel.Second, parcel.IntoSecond);
            var made = bodyOf(motion.Model);
            return new AnimRole(motion, made, body.Bones, body.Size, !parcel.Adult) { Lead = into != null && made != null ? (into, made) : null };
        }
    }
}
