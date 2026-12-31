using System.Numerics;
using Entwine.Pairing;

namespace Entwine.Cum;

/// <summary> One body, with what decides whether cum may land on it. "Partner" is who it is with (0 for nobody), "Adult" a pair's adult setting, "NoAdult" a body that takes no part (a Lalafell).
/// "OnUser" is how far theirs may go on the user, as the user picked; "FromUser" how far the user's may go on them, as they picked. </summary>
internal readonly record struct CumWho(ulong Key, ulong Partner, Vector3 At, bool Local, bool Companion, bool Pair, bool Adult, bool NoAdult,
    PairCum OnUser = PairCum.Anywhere, PairCum FromUser = PairCum.Anywhere);

/// <summary> Who cum may land on: never a body that takes no part in adult content, never a stranger. </summary>
internal static class CumConsent
{
    /// <summary> How near the shooter others who agreed have to be, in metres. </summary>
    public const float Near = 4f;

    /// <summary> Whether this shooter's cum may land on this body: their own, their partner's, the user's companions,
    /// and nearby the user and pairs with adult content on. </summary>
    public static bool Takes(in CumWho body, in CumWho shooter)
    {
        if (body.NoAdult || shooter.NoAdult || body.Key == 0 || shooter.Key == 0)
            return false;

        // A pair who has adult content off, also while they still count as somebody's partner.
        if (body.Pair && !body.Adult)
            return false;

        if (body.Key == shooter.Key)
            return true;

        // Whoever it goes on said nowhere: also from the one they are with.
        if (UpTo(body, shooter) == PairCum.Nowhere)
            return false;

        if ((shooter.Partner != 0 && shooter.Partner == body.Key) || (body.Partner != 0 && body.Partner == shooter.Key))
            return true;

        if (body.Companion)
            return true;

        var agreed = body.Local || (body.Pair && body.Adult);
        return agreed && Vector3.DistanceSquared(body.At, shooter.At) <= Near * Near;
    }

    /// <summary> How far this shooter's cum may go on this body, as the one whose body it is picked. Anywhere between two others, as what they picked for each other is not known here,
    /// and between the user and their own companions. </summary>
    public static PairCum UpTo(in CumWho body, in CumWho shooter)
        => body.Key == shooter.Key ? PairCum.Anywhere : UpTo(body.Local, body.FromUser, shooter.Local || shooter.Companion, shooter.OnUser);

    /// <summary> The same for two bodies of the scene. </summary>
    public static PairCum UpTo(Deform.Member body, Deform.Member shooter)
        => ReferenceEquals(body, shooter) ? PairCum.Anywhere : UpTo(body.IsLocal, body.CumFromUser, shooter.IsLocal || shooter.Companion, shooter.CumOnUser);

    private static PairCum UpTo(bool onUser, PairCum fromUser, bool byUser, PairCum toUser) => onUser ? toUser : byUser ? fromUser : PairCum.Anywhere;

    /// <summary> Whether this giver's cum may fill an opening of this body, the mouth too: never of one that takes no part, and only where whoever has it lets it in. </summary>
    public static bool Fills(in CumWho body, in CumWho giver)
        => !body.NoAdult && !giver.NoAdult && !(body.Pair && !body.Adult) && UpTo(body, giver) >= PairCum.Inside;

    /// <summary> Whether cum may ever land on this body, whoever shoots; only these get their real skin read.
    /// That is the user, companions, partners and adult pairs, never a Lalafell. </summary>
    public static bool MayEverTake(bool local, bool companion, bool adultPair, bool partner, bool noAdult)
        => !noAdult && (local || companion || adultPair || partner);

    /// <summary> Who this body is with: whoever has a plug in with it (the deepest one counts),
    /// or else the user's partner in intimate mode. Null for nobody. </summary>
    public static Deform.Member? PartnerOf(Deform.Member body, Deform.Member? intimate)
    {
        var link = Deform.LinkEngine.IntimateLinkOf(body);
        return link.In ? link.Partner : body.IsLocal ? intimate : null;
    }
}
