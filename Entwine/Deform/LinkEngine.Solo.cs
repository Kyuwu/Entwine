using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> What a hand does at somebody's own private places: nothing, resting there, stroking, or two fingers playing: rubbing in front or in.
/// Or no hand at all: the user's floating friend is in one of their openings, which only they see. </summary>
internal enum SoloHand : byte
{
    None,
    Rests,
    Strokes,
    Fingers,
    Friend,
}

/// <summary> What goes on at a body's own places right now. Penis: at that, else at the other side. Own: by the body's own hand; and which of its two. Along: how far up the shaft it is, in metres. Pet: it is a pet, no hold. </summary>
internal readonly record struct SoloTouch(SoloHand Does, bool Penis, bool Own, bool Right = true, float Along = 0f, bool Pet = false)
{
    /// <summary> It goes on: a hand strokes, fingers play, or the floating friend goes in and out. </summary>
    public bool Moves => Does is SoloHand.Strokes or SoloHand.Fingers or SoloHand.Friend;

    /// <summary> The user's own held hand is at it: no pet, which is over by itself. </summary>
    public bool Holds => Moves && Own && !Pet;
}

/// <summary> Whether one that takes no part in anything for adults is there: no, right beside this body, or with it. </summary>
internal enum KeptOut : byte
{
    No,
    Near,
    With,
}

internal sealed partial class Member
{
    /// <summary> Set by the host each frame: a body that takes no part in anything for adults (<see cref="NoAdult"/>) is near this one, or with it. </summary>
    public KeptOut KeptOut;

    /// <summary> How long it still counts after that body was seen near or with this one last, in seconds: at the edge of a reach nothing comes and goes. </summary>
    private const float KeptOutLasts = 1f;

    private float keptOutSince;

    /// <summary> Takes what was seen this frame: more counts at once, less only once it has been less for a moment. </summary>
    public void SeeKeptOut(KeptOut now, float dt)
    {
        keptOutSince = now >= KeptOut ? 0f : keptOutSince + dt;
        if (now > KeptOut || keptOutSince >= KeptOutLasts)
            (KeptOut, keptOutSince) = (now, 0f);
    }

    /// <summary> This body may take part in what is for adults now: it is not kept out of it, and has none in its arms or hands that is. </summary>
    public bool TakesPart => !NoAdult && KeptOut != KeptOut.With;

    /// <summary> How fast this body's own hand goes at its own places, stroking on by itself or playing with its fingers: 1 as it was shown, the pace's speed in a round alone. </summary>
    public float Tempo = 1f;

    /// <summary> The user is in a round alone: their own hands may go to their own private places, also to those closed to others. Those are there then, and for nobody else. </summary>
    public bool OwnPlaces;

    private readonly List<SpotSetup> spotsWithOwn = [];
    private SpotSetup[]? closedPlaces;

    /// <summary> Every ready-made place, closed: for a pair's body while its player's own hand is on it. At home that hand goes over all of its body, and how close others may get only says which places
    /// come with the setup. Made here, as every Entwine has them, and the same ones for every body: nothing is ever changed on them. </summary>
    private static readonly SpotSetup[] everyPlace = EveryPlace();
    private bool telling;

    private static SpotSetup[] EveryPlace()
    {
        var places = new List<SpotSetup>();
        foreach (var template in PartTemplates.Spots)
            places.AddRange(PartTemplates.NewSpots(template.Id));
        foreach (var place in places)
            (place.Enabled, place.Grab, place.Pet) = (false, false, false);
        return [.. places];
    }

    /// <summary> The places of this body now: the setup's, with <see cref="OwnPlaces"/> the private ones it does not have, and with a pair's own hand on themself (<see cref="HasTold"/>) every other ready-made one;
    /// both open to no other hand. </summary>
    private List<SpotSetup>? SpotsNow()
    {
        var alone = !NoAdult && (OwnPlaces || HandAtClosed());
        var told = !Played && (telling || HandOnItself());
        if (!alone && !told)
            return Setup.Spots;

        spotsWithOwn.Clear();
        if (Setup.Spots is { } spots)
            spotsWithOwn.AddRange(spots);
        if (alone)
        {
            closedPlaces ??= [.. PartTemplates.NewSpots(PartTemplates.Shaft), .. PartTemplates.NewSpots(PartTemplates.Crotch)];
            foreach (var closed in closedPlaces)
            {
                (closed.Enabled, closed.Grab, closed.Pet) = (false, false, false);
                if (!Has(Setup.Spots, closed.Template))
                    spotsWithOwn.Add(closed);
            }
        }

        if (told)
            AddOthers(spotsWithOwn);
        return spotsWithOwn;
    }

    /// <summary> Every ready-made place that did not come with the setup and that a hand may be told to be on. </summary>
    private void AddOthers(List<SpotSetup> into)
    {
        foreach (var place in everyPlace)
        {
            if (MayHave(place.Template) && !HasNamed(Setup.Spots, place.Name))
                into.Add(place);
        }
    }

    /// <summary> Not one for adults on a body that takes no part, or whose own player has none of it on. </summary>
    private bool MayHave(string template) => !PartTemplates.IsAdult(template) || (!NoAdult && Setup.Adult);

    /// <summary> True for one of the places that are there only for the round alone. </summary>
    public bool IsClosed(SpotSetup spot) => closedPlaces != null && Array.IndexOf(closedPlaces, spot) >= 0;

    /// <summary> True for one of the places that are there only for a pair's own hand on themself. </summary>
    public static bool IsTold(SpotSetup spot) => !spot.IsOffered() && Array.IndexOf(everyPlace, spot) >= 0;

    /// <summary> The places whose skin is read: this body's own, and for a pair's every other ready-made one as well, before a hand of theirs is ever there. Read only then, the hand would go to where the
    /// guess has the place, off by a hand's width at a chest, and the body be read anew with every such hold. </summary>
    public List<SpotSetup> PlacesToRead()
    {
        var places = new List<SpotSetup>();
        foreach (var spot in Spots)
        {
            if (!IsTold(spot.Setup))
                places.Add(spot.Setup);
        }

        if (OthersToRead > 0)
            AddOthers(places);
        return places;
    }

    /// <summary> Which places are read besides this body's own: none where its player's own hand is never told of, as that is no pair's; a pair's everyday ones; or those for adults as well. </summary>
    public int OthersToRead => Played || Kin != Kin.Pair ? 0 : MayHave(PartTemplates.Chest) ? 2 : 1;

    /// <summary> This pair's own hand goes to this ready-made place of their body, by its name: it is there now, also where it did not come with their setup. False for a name no ready-made place has, and
    /// for one for adults on a body that takes no part or whose player has none of it on. </summary>
    public bool HasTold(string template, string name)
    {
        if (!HasNamed(Setup.Spots, name) && (Played || !MayHave(template) || !Array.Exists(everyPlace, place => place.Name == name)))
            return false;

        // Also one of a setup that came this very moment.
        telling = true;
        Sync();
        return true;
    }

    /// <summary> The hand that was asked for that place has it from here on, or there was none: the places stay for as long as a hand is there. </summary>
    public void ToldEnds() => telling = false;

    /// <summary> One of the body's own hands is asked to be on it, is there, or is on its way back from a place that would go with it. </summary>
    private bool HandOnItself()
    {
        foreach (var hand in Hands)
        {
            if ((hand.Asked is { World: null } asked && ReferenceEquals(asked.Target, this))
                || (hand.Act is { World: null } act && ReferenceEquals(act.Target, this) && (act.Phase != ActPhase.Return || IsTold(act.Spot.Setup))))
                return true;
        }

        return false;
    }

    private static bool HasNamed(List<SpotSetup>? spots, string name)
    {
        foreach (var spot in spots ?? [])
        {
            if (spot.Name == name)
                return true;
        }

        return false;
    }

    /// <summary> One of the body's own hands is still on its way back from such a place: it stays until then, or the arm would jump. </summary>
    private bool HandAtClosed()
    {
        foreach (var hand in Hands)
        {
            if (closedPlaces != null && hand.Act is { World: null } act && ReferenceEquals(act.Target, this) && IsClosed(act.Spot.Setup))
                return true;
        }

        return false;
    }

    private static bool Has(List<SpotSetup>? spots, string template)
    {
        if (spots == null)
            return false;

        foreach (var spot in spots)
        {
            if (spot.Template == template)
                return true;
        }

        return false;
    }
}

internal sealed partial class LinkEngine
{
    /// <summary> Which side a body's climax takes in a round alone: its penis's; the other side's without one or with none shown, or where that is picked, if it is there. </summary>
    public static bool GivesAlone(Member own, bool otherPicked)
    {
        var penis = false;
        foreach (var plug in own.Plugs)
            penis |= plug.Found && plug.Setup.Enabled && plug.Setup.Template is PartTemplates.Plug or PartTemplates.SoftPlug;
        if (penis && !otherPicked && !NoneShown(own))
            return true;

        foreach (var socket in own.Sockets)
        {
            if (socket.Found && socket.Setup.Enabled && PickOf(socket) == SocketPick.Vagina)
                return false;
        }

        return penis;
    }

    /// <summary> The body has the bones of a penis, and its models were measured to show none. </summary>
    public static bool NoneShown(Member own)
    {
        var none = false;
        foreach (var plug in own.Plugs)
        {
            if (!plug.Found || !plug.Setup.Enabled || !(plug.Setup.Template is PartTemplates.Plug or PartTemplates.SoftPlug))
                continue;
            if (!Undrawn(plug))
                return false;
            none = true;
        }

        return none;
    }

    /// <summary> Where a climax alone comes from on a body, in the world: the tip of its penis, or its opening; none where that is not found. </summary>
    public static Vector3? SoloAt(Member own, bool penis)
    {
        if (penis)
        {
            foreach (var plug in own.Plugs)
            {
                if (plug.Found && plug.Count > 0 && plug.Setup.Enabled && plug.Setup.Template is PartTemplates.Plug or PartTemplates.SoftPlug && own.Editor is { Ready: true } editor
                    && editor.TryGet(plug.Chain[plug.Count - 1], out var tip))
                    return editor.ToWorld(tip.Pos);
            }

            return null;
        }

        foreach (var socket in own.Sockets)
        {
            if (socket.Found && socket.Setup.Enabled && PickOf(socket) == SocketPick.Vagina)
                return socket.WorldPos;
        }

        return null;
    }

    /// <summary> True while two bodies hug, kiss, hold hands or touch, or are about to: either way round. </summary>
    public static bool AreTogether(Member a, Member b) => Holds(a, b) || Holds(b, a);

    /// <summary> How near a body that takes no part in anything for adults may stand to one that is at it alone, in metres: a companion that follows keeps 1.15 off and counts as with it. </summary>
    public const float KeptOutRoom = 1.3f;

    /// <summary> How a body that takes no part in anything for adults is with another: they hug, kiss, hold or touch, either way round; or it stands right there, itself or its character; or not at all. </summary>
    public static KeptOut KeptOutBy(Member other, Member body)
        => AreTogether(other, body) ? KeptOut.With
            : other.Editor is { } one && body.Editor is { } two && MathF.Min(Vector3.Distance(one.RootPosition, two.RootPosition), Vector3.Distance(one.StandsAt, two.StandsAt)) < KeptOutRoom ? KeptOut.Near : KeptOut.No;

    /// <summary> A body that takes no part in anything for adults from this step on, as after a redraw: nothing is in it or along it any more, its own is as the animation has it, and no hand
    /// is on a place for adults, its own nor another's. All else lets go softly; this is over in the very frame. </summary>
    private void OutAtOnce(List<Member> members)
    {
        foreach (var member in members)
        {
            // What such a hand has pressed in or pulled along does not swing back on it either.
            if (member.NoAdult && !member.WasNoAdult)
                member.Give.Clear();
            member.WasNoAdult = member.NoAdult;
            foreach (var hand in member.Limbs)
            {
                if ((hand.Act?.Spot ?? hand.Spot ?? hand.PinOwner) is not { Adult: true } spot || !member.NoAdult && !spot.Owner.NoAdult)
                    continue;

                if (hand.Act is { } act)
                    EndAct(hand, act, "adults only");
                (hand.Act, hand.Spot, hand.PinOwner) = (null, null, null);
                (hand.Weight, hand.WeightVelocity, hand.FingerStep, hand.FingerShare) = (0f, 0f, -10, 0f);
            }

            foreach (var plug in member.Plugs)
            {
                if (!member.NoAdult && plug.Target is not { Owner.NoAdult: true } && plug.OutLast is not { Owner.NoAdult: true })
                    continue;

                Take(plug, null);
                ComeOff(plug);
            }
        }
    }

    private static bool Holds(Member body, Member other)
    {
        if (ReferenceEquals(body.HugPartner, other) || ReferenceEquals(body.HugWanted, other) || ReferenceEquals(body.KissPartner, other) || ReferenceEquals(body.KissWanted, other))
            return true;

        foreach (var limb in body.Limbs)
        {
            if (ReferenceEquals(limb.Partner?.Owner, other) || ReferenceEquals(limb.Wanted?.Owner, other) || ReferenceEquals(limb.Spot?.Owner, other) || ReferenceEquals(limb.WantedSpot?.Owner, other)
                || ReferenceEquals(limb.Act?.Target, other) || ReferenceEquals(limb.Asked?.Target, other))
                return true;
        }

        return false;
    }

    /// <summary> The user is in a round alone: their hand on themself goes on by itself and follows the pace. </summary>
    public bool SelfPaced;

    /// <summary> How fast a hand's own strokes, or its fingers, go: the pace for a body's hand on itself, else as they were shown. </summary>
    private static float TempoOf(HandState hand, ActRun act) => ReferenceEquals(act.Target, hand.Owner) ? Math.Clamp(hand.Owner.Tempo, 0f, 3f) : 1f;

    /// <summary> How fast a hand goes along a shaft to count as stroking it, in metres a second. </summary>
    private const float SoloStrokes = 0.02f;

    /// <summary> What a hand between the legs does whose fingers play there: they play, rubbing in front as much as in. A hold asked for above the clitoris rubs it and has
    /// no finger in at all, and that is the hand at it, going by itself and by the pace, as much as two fingers in are. It only rests where its fingertips have not got
    /// there for a while, so the body does not feel them. </summary>
    internal static SoloHand FingersPlay(ActRun act) => act.FingerShortSaid ? SoloHand.Rests : SoloHand.Fingers;

    /// <summary> What one body's hands do at another's private places (or its own) after the last step: the one that does the most. Fingers in a mouth are none of it. </summary>
    public static SoloTouch SoloBy(Member by, Member own)
    {
        var most = default(SoloTouch);
        foreach (var hand in by.Hands)
        {
            if (hand.Act is not { World: null, Phase: ActPhase.Held or ActPhase.Stroke, FromShare: <= 0.5f } act || !ReferenceEquals(act.Target, own))
                continue;

            var (does, penis) = (SoloHand.None, act.Spot.IsShaft);
            if (penis)
                does = act.Phase == ActPhase.Stroke || act.Keeps.Weight > 0.5f || act.ShaftMate is { Keeps.Weight: > 0.5f } || MathF.Abs(act.ShaftHoldVelocity) > SoloStrokes ? SoloHand.Strokes : SoloHand.Rests;
            else if (act is { Fingering: true, FingerMouth: false })
                does = FingersPlay(act);

            var pet = act.Kind != ActKind.Hold;
            if (does > most.Does || (does == most.Does && most.Pet && !pet))
                most = new SoloTouch(does, penis, ReferenceEquals(by, own), hand.IsRight, penis ? act.ShaftS : 0f, pet);
        }

        return most;
    }
}
