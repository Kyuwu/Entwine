using System;
using Entwine.Pairing;

namespace Entwine.Anims;

/// <summary> What it takes to play an animation together with a pair, without the game: what the user's own Entwine makes of one that was sent, and the two movements made to measure. The rules of
/// asking and answering, and what goes over the mailbox, are pairing's (<see cref="IAnimPairs"/>). </summary>
internal static partial class AnimTogether
{
    /// <summary> Why one cannot be played with a pair though it could be with a companion: not even its coarsest shape fits into what may be sent. </summary>
    public const string TooLong = "Too long to send.";

    /// <summary>
    /// Whether one that was sent is for adults by the user's own rules, whatever the sender says of it: also when a movement has a bone that only bodies for adult things have, when it is made for an
    /// opening, and when its title is not an everyday one. One that cannot be judged is. Only what is written on it: how the two move in it says <see cref="Look"/>.
    /// </summary>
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

    /// <summary> What the user does and what the pair does, in this order, made to measure for the two as they are drawn on this screen. Null where one of them has no part in animations. Goes through whole
    /// movements: for a worker. </summary>
    /// <param name="mine"> Which of the two movements the user has, 0 or 1. </param>
    /// <param name="atMine"> It is played where the user stands: that one stays where the movement has them and the other comes to them, so both screens have the two the same way. </param>
    /// <param name="bodyOf"> The bones of a body by its model, as this screen has them. </param>
    /// <param name="equip"> Finds the sounds and effects that came with a movement by name, with which of the two it is; null for none. </param>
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
