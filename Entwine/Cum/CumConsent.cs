using System.Numerics;

namespace Entwine.Cum;

/// <summary> One body, with what decides whether cum may land on it. "Partner" is who it is with (0 for nobody).
/// "Adult" is a pair's adult setting; "NoAdult" is a body that takes no part, such as a Lalafell. </summary>
internal readonly record struct CumWho(ulong Key, ulong Partner, Vector3 At, bool Local, bool Companion, bool Pair, bool Adult, bool NoAdult);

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

        if ((shooter.Partner != 0 && shooter.Partner == body.Key) || (body.Partner != 0 && body.Partner == shooter.Key))
            return true;

        if (body.Companion)
            return true;

        var agreed = body.Local || (body.Pair && body.Adult);
        return agreed && Vector3.DistanceSquared(body.At, shooter.At) <= Near * Near;
    }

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
