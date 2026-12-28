using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> The person cards on the Overview tab: holding hands and hugs, what goes in where, and why not, first reason first. </summary>
internal static class TogetherTests
{
    public static void Run(T t)
    {
        HoldAndHug(t);
        Inside(t);
        Pills(t);
        WhyNot(t);
    }

    /// <summary> A character with the ready-made parts, all found on its body, as the engine has them once its skeleton is read. </summary>
    private static Member Body(string name, PlayRole role = PlayRole.Both)
    {
        var setup = CharacterSetup.CreateOpen(name);
        setup.Sanitize();
        PartTemplates.Set(setup, PartTemplates.Plug, true);
        PartTemplates.Set(setup, PartTemplates.Vagina, true);
        PartTemplates.Set(setup, PartTemplates.Anus, true);
        PartTemplates.SetRole(setup, role);
        var member = new Member(setup, name);
        member.Sync();
        foreach (var plug in member.Plugs)
            plug.Found = true;
        foreach (var socket in member.Sockets)
            socket.Found = true;
        foreach (var hand in member.Hands)
            hand.Found = true;
        return member;
    }

    private static void HoldAndHug(T t)
    {
        var me = Body("Aria Vale");
        var them = Body("Mira Sol");
        (me.Setup.Hugs, them.Setup.Hugs) = (true, true);
        t.Check("overview: two close, nothing going on: holding hands and a hug are ready",
            Together.HoldHands(me, them) == TogetherNow.Ready && Together.Hug(me, them) == TogetherNow.Ready);

        me.Setup.Holding = false;
        them.Setup.Hugs = false;
        t.Check("overview: holding hands off on the user's side says so, a hug off on theirs says so",
            Together.HoldHands(me, them) == TogetherNow.OffForMe && Together.Hug(me, them) == TogetherNow.OffForThem);
        (me.Setup.Holding, them.Setup.Holding) = (true, false);
        (me.Setup.Hugs, me.Setup.HugBehind, them.Setup.Hugs, them.Setup.HugBehind) = (false, true, true, false);
        t.Check("overview: hugs on for both, but of another kind each", Together.Hug(me, them) == TogetherNow.Differ);
        them.Setup.HugBehind = true;
        t.Check("overview: only From behind on for the user, and for them too: that counts as hugs on", Together.Hug(me, them) == TogetherNow.Ready);
        me.Setup.HugBehind = false;
        t.Check("overview: every kind of hug off for the user", Together.Hug(me, them) == TogetherNow.OffForMe);
        t.Check("overview: holding hands off on their side", Together.HoldHands(me, them) == TogetherNow.OffForThem);

        them.Setup.Holding = true;
        var mine = me.Hands[0];
        mine.Partner = them.Hands[0];
        mine.Weight = 1f;
        t.Check("overview: a hand of the user's holding one of theirs is now, seen from either side",
            Together.HoldHands(me, them) == TogetherNow.Now && Together.HoldHands(them, me) == TogetherNow.Now && Together.Holding(me, them) && !Together.Holding(them, me));
        mine.Weight = 0f;
        t.Check("overview: a hold faded out is not now", Together.HoldHands(me, them) == TogetherNow.Ready);

        (me.HugPartner, me.HugWeight) = (them, 0.8f);
        t.Check("overview: a hug going on is now, even with hugs off on one side since", Together.Hug(me, them) == TogetherNow.Now && Together.Hug(them, me) == TogetherNow.Now);
    }

    private static void Inside(T t)
    {
        var me = Body("Aria Vale");
        var them = Body("Mira Sol");
        t.Check("overview: nothing linked, nothing inside", Together.Inside(me, them, out _) == null);

        var plug = me.Plugs.Find(p => p.Setup.Template == PartTemplates.Plug)!;
        plug.Target = them.Sockets.Find(s => s.Setup.Template == PartTemplates.Vagina);
        (plug.Solved, plug.Weight) = (true, 1f);
        t.Check("overview: the user's penis in their vagina: inside, the user's", Together.Inside(me, them, out var minePlug) == plug && minePlug);
        t.Check("overview: ...and seen from their card the other way round", Together.Inside(them, me, out var theirs) == plug && !theirs);
        t.Check("overview: with something in there is no why-not", Together.WhyNot(me, them, theyAdult: true, pair: true, mayLink: true, apart: 0.5f) == WhyNotIn.None);
    }

    private static void Pills(T t)
    {
        t.Check("overview: the pill words", Together.Pill(PlayRole.Touch) == "just touch" && Together.Pill(PlayRole.Give) == "giver"
            && Together.Pill(PlayRole.Receive) == "receiver" && Together.Pill(PlayRole.Both) == "both" && Together.Pill(PlayRole.Unset) == "both");

        var old = Body("Mira Sol").Setup;
        old.Role = PlayRole.Unset;
        PartTemplates.Set(old, PartTemplates.Plug, false);
        PartTemplates.ApplyRole(old);
        t.Check("overview: a pair on an older Entwine sends no role: the pill comes from their parts (sockets only: receives)",
            Together.RoleOf(old, pair: true) == PlayRole.Receive);
        old.Adult = false;
        t.Check("overview: a pair with adult content off has no role to show (as Both, but the card shows no pill then)", Together.RoleOf(old, pair: true) == PlayRole.Both);
    }

    private static void WhyNot(T t)
    {
        WhyNotIn Why(Member me, Member them, bool theyAdult = true, bool mayLink = true, float apart = 1f) => Together.WhyNot(me, them, theyAdult, pair: true, mayLink, apart);

        t.Check("why not: further than 3 m away nothing is said", Why(Body("A B"), Body("C D", PlayRole.Give), apart: 3.5f) == WhyNotIn.None);
        t.Check("why not: not drawn (no distance) nothing is said", Why(Body("A B"), Body("C D"), apart: float.PositiveInfinity) == WhyNotIn.None);
        t.Check("why not: their adult content off comes first", Why(Body("A B", PlayRole.Give), Body("C D", PlayRole.Give), theyAdult: false) == WhyNotIn.TheirAdultOff);
        var small = Body("C D", PlayRole.Give);
        small.NoAdult = true;
        t.Check("why not: then a body that takes no part", Why(Body("A B", PlayRole.Give), small) == WhyNotIn.TheirBody);
        t.Check("why not: both only give", Why(Body("A B", PlayRole.Give), Body("C D", PlayRole.Give)) == WhyNotIn.BothGive);
        t.Check("why not: both only receive", Why(Body("A B", PlayRole.Receive), Body("C D", PlayRole.Receive)) == WhyNotIn.BothReceive);
        t.Check("why not: they want only hands", Why(Body("A B", PlayRole.Give), Body("C D", PlayRole.Touch)) == WhyNotIn.TheyJustTouch);
        t.Check("why not: the user wants only hands", Why(Body("A B", PlayRole.Touch), Body("C D", PlayRole.Receive)) == WhyNotIn.MeJustTouch);
        t.Check("why not: only the reasons about the user's own role have Change mine",
            Together.FixedByMyRole(WhyNotIn.BothGive) && Together.FixedByMyRole(WhyNotIn.BothReceive) && Together.FixedByMyRole(WhyNotIn.MeJustTouch)
            && !Together.FixedByMyRole(WhyNotIn.TheyJustTouch) && !Together.FixedByMyRole(WhyNotIn.TooFar));

        var hidden = Body("A B", PlayRole.Give);
        hidden.Surface = new BodySurface { ShaftHidden = true };
        t.Check("why not: the user's penis isn't showing", Why(hidden, Body("C D", PlayRole.Receive)) == WhyNotIn.MyPenisHidden);
        var theirsHidden = Body("C D", PlayRole.Give);
        theirsHidden.Surface = new BodySurface { ShaftHidden = true };
        t.Check("why not: their penis isn't showing", Why(Body("A B", PlayRole.Receive), theirsHidden) == WhyNotIn.TheirPenisHidden);

        var closed = Body("C D", PlayRole.Receive);
        foreach (var socket in closed.Sockets)
            socket.Setup.Enabled = false;
        t.Check("why not: they have nothing on for the user's penis", Why(Body("A B", PlayRole.Give), closed) == WhyNotIn.NothingForMe);
        t.Check("why not: the user's setting keeps them apart", Why(Body("A B", PlayRole.Give), Body("C D", PlayRole.Receive), mayLink: false) == WhyNotIn.NotWithThem);

        static Member NoPlug(string name, PlayRole role)
        {
            var body = Body(name, role);
            foreach (var plug in body.Plugs)
                plug.Found = false;
            return body;
        }

        t.Check("why not: both Both but no penis found on either: nothing goes in, never too far",
            Why(NoPlug("A B", PlayRole.Both), NoPlug("C D", PlayRole.Both)) == WhyNotIn.NothingGoesIn);
        t.Check("why not: Both and Receiver with no penis found: nothing goes in, never too far",
            Why(NoPlug("A B", PlayRole.Both), NoPlug("C D", PlayRole.Receive)) == WhyNotIn.NothingGoesIn
            && Why(NoPlug("A B", PlayRole.Receive), NoPlug("C D", PlayRole.Both)) == WhyNotIn.NothingGoesIn);
        t.Check("why not: nothing goes in has no button", !Together.FixedByMyRole(WhyNotIn.NothingGoesIn));

        var me = Body("A B", PlayRole.Give);
        var them = Body("C D", PlayRole.Receive);
        var plug = me.Plugs.Find(p => p.Setup.Template == PartTemplates.Plug)!;
        (plug.Nearest, plug.NearestDistance, plug.ReachWorld, plug.NearestAngle) = (them.Sockets[0], 0.1f, 0.2f, plug.Setup.MaxAngle);
        t.Check("why not: close enough but pointing away: turned away", Why(me, them) == WhyNotIn.TurnedAway);
        plug.NearestDistance = 0.5f;
        t.Check("why not: out of reach: a bit too far", Why(me, them) == WhyNotIn.TooFar);
        plug.Nearest = null;
        t.Check("why not: nothing else wrong: a bit too far", Why(me, them) == WhyNotIn.TooFar);

        var third = Body("E F", PlayRole.Receive);
        var busyPlug = me.Plugs.Find(p => p.Setup.Template == PartTemplates.Plug)!;
        (busyPlug.Target, busyPlug.Solved, busyPlug.Weight) = (third.Sockets[0], true, 1f);
        t.Check("why not: in somebody else, standing apart from this one is no fault", Why(me, them) == WhyNotIn.None && Together.Busy(me) && !Together.Busy(them));
        t.Check("why not: ...but a reason about roles still shows", Why(me, Body("G H", PlayRole.Give)) == WhyNotIn.BothGive);
    }
}
