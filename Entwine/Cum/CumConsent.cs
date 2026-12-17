using System.Numerics;

namespace Entwine.Cum;

/// <summary>
/// One body as the rule of who cum may land on sees it. <paramref name="Key"/>: the scene key; <paramref name="Partner"/>: the key of the one it is in
/// intimate mode or inside with (0 for none); <paramref name="Local"/>: the user's own; <paramref name="Companion"/>: one of the user's companions;
/// <paramref name="Pair"/>: a pair's character, <paramref name="Adult"/> when their setup says adult content is on; <paramref name="NoAdult"/>: drawn as a
/// body that takes no part in adult content (a Lalafell).
/// </summary>
internal readonly record struct CumWho(ulong Key, ulong Partner, Vector3 At, bool Local, bool Companion, bool Pair, bool Adult, bool NoAdult);

/// <summary> Who cum may land on: never a body that takes no part in adult content, never a stranger. </summary>
internal static class CumConsent
{
    /// <summary> How near the shooter others who agreed have to be, in metres. </summary>
    public const float Near = 4f;

    /// <summary>
    /// Whether cum from <paramref name="shooter"/> may land on <paramref name="body"/>: the shooter's own body, the one they are with, the user's own
    /// companions, and within <see cref="Near"/> the user and pairs whose setup is adult.
    /// </summary>
    public static bool Takes(in CumWho body, in CumWho shooter)
    {
        if (body.NoAdult || shooter.NoAdult || body.Key == 0 || shooter.Key == 0)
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

    /// <summary>
    /// Whether cum may ever land on a body, whoever shoots, for which bodies get their real skin read while cum is on: the user's own, their companions,
    /// pairs whose setup is adult, and partners (see <see cref="PartnerOf"/>); never a Lalafell. Anyone else gets a rough skin of capsules at the most.
    /// </summary>
    public static bool MayEverTake(bool local, bool companion, bool adultPair, bool partner, bool noAdult)
        => !noAdult && (local || companion || adultPair || partner);

    /// <summary>
    /// The one a body is with, for cum: whoever a plug is in with it (the deepest, either way round), else for the user their partner in intimate mode
    /// (<paramref name="intimate"/>, null for none). Null for nobody.
    /// </summary>
    public static Deform.Member? PartnerOf(Deform.Member body, Deform.Member? intimate)
    {
        var link = Deform.LinkEngine.IntimateLinkOf(body);
        return link.In ? link.Partner : body.IsLocal ? intimate : null;
    }
}
