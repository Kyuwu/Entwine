using System.Numerics;

namespace Entwine.Deform;

/// <summary> Where holding hands or a hug stands between the user and someone: going on, ready when they come close, or off on one side. </summary>
internal enum TogetherNow
{
    Ready,
    Now,
    OffForMe,
    OffForThem,

    /// <summary> Both have hugs on, but none of the same kind. </summary>
    Differ,
}

/// <summary> The ways of holding somebody that have a switch each. </summary>
[System.Flags]
internal enum HugKinds
{
    None = 0,
    Front = 1,
    Behind = 2,
    Side = 4,
}

/// <summary> The ways somebody had on to hug when one switch took them all off, on Overview or on Touch: that switch brings the same ones back, once. </summary>
internal static class HugMemory
{
    private static readonly System.Collections.Generic.Dictionary<string, HugKinds> were = new(System.StringComparer.Ordinal);

    public static void Switch(CharacterSetup setup, bool on)
    {
        var now = Together.HugsOf(setup);
        var next = HugKinds.None;
        if (on)
            next = were.Remove(setup.Name, out var had) ? had : HugKinds.Front;
        else if (now != HugKinds.None)
            were[setup.Name] = now;
        (setup.Hugs, setup.HugBehind, setup.HugSide) = (next.HasFlag(HugKinds.Front), next.HasFlag(HugKinds.Behind), next.HasFlag(HugKinds.Side));
    }

    /// <summary> One of the ways was picked by itself: what was on before says nothing any more. </summary>
    public static void Forget(CharacterSetup setup) => were.Remove(setup.Name);
}

/// <summary> Why nothing goes in between two characters who are close and both have adult content on; the first reason that is true (see <see cref="Together.WhyNot"/>). </summary>
internal enum WhyNotIn
{
    None,
    TheirAdultOff,
    TheirBody,
    BothGive,
    BothReceive,
    TheyJustTouch,
    MeJustTouch,
    MyPenisHidden,
    TheirPenisHidden,
    NothingForMe,
    NothingGoesIn,
    NotWithThem,
    TurnedAway,
    TooFar,
}

/// <summary> What the user and one other character do together, read from the engine's state: for the person cards on the Overview tab. Needs no game and no window. </summary>
internal static class Together
{
    /// <summary> How close two characters stand before the cards say why nothing goes in. </summary>
    public const float WhyNotWithin = 3f;

    /// <summary> True while a hand of one holds a hand of the other. </summary>
    public static bool Holding(Member me, Member them)
    {
        foreach (var hand in me.Hands)
        {
            if (hand.Found && hand.Partner is { } other && hand.Weight > 0.01f && ReferenceEquals(other.Owner, them))
                return true;
        }

        return false;
    }

    /// <summary> Holding hands between the two: going on, ready, or off on one side. </summary>
    public static TogetherNow HoldHands(Member me, Member them)
        => Holding(me, them) || Holding(them, me) ? TogetherNow.Now
            : !me.Setup.Holding ? TogetherNow.OffForMe
            : !them.Setup.Holding ? TogetherNow.OffForThem
            : TogetherNow.Ready;

    /// <summary> A hug between the two: going on, ready, or off on one side. </summary>
    public static TogetherNow Hug(Member me, Member them)
        => (ReferenceEquals(me.HugPartner, them) && me.HugWeight > 0.01f) || (ReferenceEquals(them.HugPartner, me) && them.HugWeight > 0.01f) ? TogetherNow.Now
            : HugsOf(me.Setup) == HugKinds.None ? TogetherNow.OffForMe
            : HugsOf(them.Setup) == HugKinds.None ? TogetherNow.OffForThem
            : (HugsOf(me.Setup) & HugsOf(them.Setup)) == HugKinds.None ? TogetherNow.Differ
            : TogetherNow.Ready;

    /// <summary> Which hugs a character has on. </summary>
    public static HugKinds HugsOf(CharacterSetup setup)
        => (setup.Hugs ? HugKinds.Front : HugKinds.None) | (setup.HugBehind ? HugKinds.Behind : HugKinds.None) | (setup.HugSide ? HugKinds.Side : HugKinds.None);

    /// <summary> True while a plug is linked to a socket. </summary>
    public static bool IsLinked(PlugState plug) => plug.Found && plug.Target != null && plug.Solved && plug.Weight > 0.01f;

    /// <summary> The plug of one that is in the other right now, the user's first; null when nothing is. <paramref name="mine"/>: the plug is the user's. </summary>
    public static PlugState? Inside(Member me, Member them, out bool mine)
    {
        foreach (var plug in me.Plugs)
        {
            if (IsLinked(plug) && ReferenceEquals(plug.Target!.Owner, them))
            {
                mine = true;
                return plug;
            }
        }

        foreach (var plug in them.Plugs)
        {
            if (IsLinked(plug) && ReferenceEquals(plug.Target!.Owner, me))
            {
                mine = false;
                return plug;
            }
        }

        mine = false;
        return null;
    }

    /// <summary> What a character does, as a card shows it: what a pair sent (worked out from their parts on an older Entwine), or the role of a setup made here. </summary>
    public static PlayRole RoleOf(CharacterSetup setup, bool pair) => pair ? PlayRoles.Effective(PlayRoles.Seen(setup)) : PlayRoles.Effective(setup.Role);

    /// <summary> The role this body can really do now: Both becomes Give or Receive when one side has no part for it.
    /// Mouth and tongue do not count. With no parts at all it stays Both. </summary>
    public static PlayRole Narrowed(PlayRole role, Member body)
    {
        if (PlayRoles.Effective(role) != PlayRole.Both)
            return role;

        bool plug = false, socket = false;
        foreach (var p in body.Plugs)
            plug |= p.Setup.Enabled && p.Found && !PartTemplates.IsOral(p.Setup);
        foreach (var s in body.Sockets)
            socket |= s.Setup.Enabled && s.Found && !PartTemplates.IsOral(s.Setup);

        return plug == socket ? role : plug ? PlayRole.Give : PlayRole.Receive;
    }

    /// <summary> The word on a card's pill for a role. </summary>
    public static string Pill(PlayRole role) => PlayRoles.Effective(role) switch
    {
        PlayRole.Touch => "just touch",
        PlayRole.Give => "giver",
        PlayRole.Receive => "receiver",
        _ => "both",
    };

    /// <summary> A socket that is on and found on this body. </summary>
    public static bool HasSocket(Member body)
    {
        foreach (var socket in body.Sockets)
        {
            if (socket.Setup.Enabled && socket.Found)
                return true;
        }

        return false;
    }

    /// <summary> Anything on and found that goes into others: a plug, the tongue too. </summary>
    public static bool Gives(Member body)
    {
        foreach (var plug in body.Plugs)
        {
            if (plug.Setup.Enabled && plug.Found)
                return true;
        }

        return false;
    }

    /// <summary> The penis is on and its bones are there, but the skin shows none: nothing goes in with it. </summary>
    public static bool PenisHidden(Member body)
    {
        if (body.Surface is not { ShaftHidden: true })
            return false;

        foreach (var plug in body.Plugs)
        {
            if (plug.Setup.Enabled && plug.Setup.Template == PartTemplates.Plug)
                return true;
        }

        return false;
    }

    /// <summary> How far apart the two stand, where they were last drawn; infinite while either has never been drawn. By where the last step left them: a window asks between steps, and no body
    /// has its editor then. </summary>
    public static float Apart(Member me, Member them)
        => me.LastSize > 0f && them.LastSize > 0f ? Vector3.Distance(me.LastRoot, them.LastRoot) : float.PositiveInfinity;

    /// <summary> Why nothing goes in between the user and someone close by: the first reason that is true, or None.
    /// "pair" means they sent their role themselves; "mayLink" is the user's own link setting. </summary>
    public static WhyNotIn WhyNot(Member me, Member them, bool theyAdult, bool pair, bool mayLink, float apart)
    {
        if (!(apart <= WhyNotWithin) || Inside(me, them, out _) != null)
            return WhyNotIn.None;
        if (!theyAdult)
            return WhyNotIn.TheirAdultOff;
        if (them.NoAdult)
            return WhyNotIn.TheirBody;

        var mine = RoleOf(me.Setup, pair: false);
        var theirs = RoleOf(them.Setup, pair);
        if (mine == PlayRole.Give && theirs == PlayRole.Give)
            return WhyNotIn.BothGive;
        if (mine == PlayRole.Receive && theirs == PlayRole.Receive)
            return WhyNotIn.BothReceive;
        if (theirs == PlayRole.Touch)
            return WhyNotIn.TheyJustTouch;
        if (mine == PlayRole.Touch)
            return WhyNotIn.MeJustTouch;

        var iGive = PlayRoles.Gives(mine) && Gives(me);
        var theyGive = PlayRoles.Gives(theirs) && Gives(them);
        var iTake = HasSocket(me);
        var theyTake = HasSocket(them);
        if (PenisHidden(me) && !theyGive && PlayRoles.Receives(theirs))
            return WhyNotIn.MyPenisHidden;
        if (PenisHidden(them) && !iGive && PlayRoles.Receives(mine))
            return WhyNotIn.TheirPenisHidden;
        if (iGive && !theyTake && !(theyGive && iTake))
            return WhyNotIn.NothingForMe;
        if (!iGive && !theyGive)
            return WhyNotIn.NothingGoesIn;
        if (!mayLink)
            return WhyNotIn.NotWithThem;

        // Busy with somebody else: standing apart from this one is no fault.
        if (Busy(me) || Busy(them))
            return WhyNotIn.None;

        return TurnedAway(me, them) || TurnedAway(them, me) ? WhyNotIn.TurnedAway : WhyNotIn.TooFar;
    }

    /// <summary> Something of this body is in somebody, or somebody is in it. </summary>
    public static bool Busy(Member body)
    {
        foreach (var plug in body.Plugs)
        {
            if (IsLinked(plug))
                return true;
        }

        foreach (var socket in body.Sockets)
        {
            if (socket.Occupant != null)
                return true;
        }

        return false;
    }

    /// <summary> A plug of the giver reaches the taker's nearest socket, but points away from it. </summary>
    private static bool TurnedAway(Member giver, Member taker)
    {
        foreach (var plug in giver.Plugs)
        {
            if (plug.Found && plug.Setup.Enabled && plug.Nearest is { } nearest && ReferenceEquals(nearest.Owner, taker)
                && plug.NearestDistance <= plug.ReachWorld && plug.NearestAngle > plug.Setup.MaxAngle * 0.8f)
                return true;
        }

        return false;
    }

    /// <summary> True while one of these reasons has a button that changes the user's own role. </summary>
    public static bool FixedByMyRole(WhyNotIn why) => why is WhyNotIn.BothGive or WhyNotIn.BothReceive or WhyNotIn.MeJustTouch;
}
