using System;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> Which of two sockets a plug goes into, as picked in intimate mode's menu. </summary>
internal enum SocketPick : byte
{
    /// <summary> Nothing picked: the plug goes into whichever socket is nearest, as ever. </summary>
    None = 0,
    Vagina = 1,
    Anus = 2,

    /// <summary> Into neither: the plug stays out and lies along the body, rubbing over it with each stroke. </summary>
    Outside = 3,
}

/// <summary> The two sockets of the body entered, as the plug that is in has them this frame, for intimate mode's menu. Side: which side of it a plug kept out lies over (1 its front, -1 its back).
/// Mouth: the plug is in, or beside, its mouth. Finishes: a penis is with that body. GivesBack: and one of that body's is with whoever gives. </summary>
internal readonly record struct PickSockets(string Vagina, string Anus, SocketPick In, bool VaginaInReach, bool AnusInReach, bool Elsewhere = false,
    int Side = 0, bool Mouth = false, bool Finishes = false, bool GivesBack = false)
{
    public const string OutsideName = "Outside";

    /// <summary> That body has both on. </summary>
    public bool Both => !string.IsNullOrEmpty(Vagina) && !string.IsNullOrEmpty(Anus);

    /// <summary> That body has one of the two on: with Outside there is something to pick. </summary>
    public bool Any => !string.IsNullOrEmpty(Vagina) || !string.IsNullOrEmpty(Anus);

    /// <summary> The menu's row of sockets shows: that body has one of the two, and the plug is not in another of its sockets. </summary>
    public bool Shows => Any && !Elsewhere;

    public string NameOf(SocketPick pick) => (pick == SocketPick.Vagina ? Vagina : pick == SocketPick.Anus ? Anus : pick == SocketPick.Outside ? OutsideName : null) ?? string.Empty;

    public bool InReach(SocketPick pick) => pick == SocketPick.Vagina ? VaginaInReach : pick == SocketPick.Anus ? AnusInReach : pick == SocketPick.Outside;
}

internal sealed partial class Member
{
    /// <summary> The socket this body's plug is to go into, as picked in intimate mode's menu, and the body that socket is on. </summary>
    public SocketPick Pick;
    public Member? PickIn;

    /// <summary> The body and the ready-made socket another plugin's animation is made for (see Intimate.AnimHold): what this body's plug goes for while the menu has no pick. </summary>
    public Member? AskIn;
    public string AskAt = string.Empty;

    /// <summary> Whose body it is drawn with, by the game's number for it (801 for c0801); 0 while that is not known. </summary>
    public int Race;

    /// <summary> Which body and which folder of faces the skeleton of its face is of (801 and 2 for c0801f0002); 0 while that is not known. </summary>
    public (int Model, int Folder) FaceRig;

    /// <summary> An animation moves its face bone by bone (<see cref="Anims.FacePose"/>), or its lips alone; and right now that is a whole face, so none of the game's is played. </summary>
    public bool FaceMoves, FaceMoved;

    /// <summary> Meanwhile it has a face of its own on, from its player or a posing tool: that one wins. </summary>
    public volatile bool OwnFace;
    public int OwnFaceFor;

    /// <summary> An animation of the Animations tab is laid on it this frame (see Anims.AnimLayer): to everything here the game animates it so, as with a looping emote. </summary>
    public bool Animated;

    /// <summary> It is shown in one at all, if only on the way back from it: its hands stay where that has them and take nothing by themselves, neither a hand nor a body nor somebody in a hug.
    /// What the user has them do they still do. </summary>
    public bool Laid;

    /// <summary> That one is an everyday one: none of this body's plugs goes into a socket by itself, only into one that is picked. </summary>
    public bool Everyday;

    /// <summary> That one stands still (Anims.OutHold) and no climax is coming or on: nothing has begun, so what is in is not felt yet. No face for it, no reaction, no toy.
    /// A touch is felt as ever. </summary>
    public bool Waits;

    /// <summary> That one stands still (Anims.OutHold), whatever has begun: nothing strokes now. </summary>
    public bool Still;

    /// <summary> How much its legs walk in that one, 0 to 1, as it carries somebody (Anims.Strides): neither foot holds the hips where they are, nor stands for long. </summary>
    public float Strides;

    /// <summary> How far this body's hips would have to go for a pull-out where the animation is still in, in the world, in metres: back for the giver, on along the way for the taker.
    /// Told every frame while it lasts. Only one of the two draws back (see DrawBack). </summary>
    public Vector3 DrawnWay;

    /// <summary> In that: this one is the one who gives. And the other of the two. </summary>
    public bool DrawnGives;
    public Member? DrawnWith;

    /// <summary> Kept on the one who gives, for as long as it lasts: who of the two draws back. 0 not chosen yet, 1 this one, 2 the other one, 3 neither, 4 the other one by
    /// leaning the head back, out of whose mouth it is. And whether that one's hips may go down for it, as those of somebody who stands or kneels upright may: the knees bend. </summary>
    public byte DrawnBy;
    public bool DrawnDown;

    /// <summary> And by how much of the way that one's hips draw, 0 to 1: as much as its legs carry it. One that hardly stands on them draws next to nothing, not all of it. </summary>
    public float DrawnShare = 1f;

    /// <summary> By how much this body's hips are drawn in this step, in the world, in metres. </summary>
    public Vector3 DrawNow;

    /// <summary> By how much this body's head goes back in this step for a pull-out from its mouth, in the world, in metres: the back leans for it, the hips stay. </summary>
    public Vector3 LeanNow;

    /// <summary> Kept on the one who gives: the pull-out as it was said last, and for how long nobody has said it while this body is not drawn, in seconds. While the game makes
    /// a body anew nobody says it, and it holds as it was for that moment. </summary>
    public Vector3 DrawnKept;
    public Member? DrawnKeptWith;
    public float DrawnAway;

    /// <summary> No pull-out is on for this body. </summary>
    public void NotDrawn() => (DrawnWay, DrawnGives, DrawnWith) = (default, false, null);
}

internal sealed partial class PlugState
{
    /// <summary> The sockets that were in its reach lately, and how long ago each last was, in seconds; none older than <see cref="LinkEngine.PickHold"/>. </summary>
    public readonly (SocketState? Socket, float Ago)[] Lately = new (SocketState?, float)[6];

    /// <summary> It is going over to a picked socket: from when the pick turned it away from the one it had, until it is all the way into the new one. </summary>
    public bool Changing;

    /// <summary> This frame the picked socket wins only because it was in reach a moment ago: the plug may leave the one it is in, but takes the picked one only once it is in reach again. </summary>
    public bool PickHeld;

    private PlugSetup? tongueOf;
    private string? tongueTemplate, tongueBones;
    private bool tongue;

    /// <summary> True for a tongue, by the ready-made part it is or failing that by its bones. </summary>
    public bool IsTongue
    {
        get
        {
            var setup = Setup;
            if (!ReferenceEquals(setup, tongueOf) || !ReferenceEquals(setup.Template, tongueTemplate) || !ReferenceEquals(setup.Bones, tongueBones))
            {
                (tongueOf, tongueTemplate, tongueBones) = (setup, setup.Template, setup.Bones);
                tongue = (setup.Template is { Length: > 0 } made ? made : PartTemplates.Infer(setup)) == PartTemplates.Tongue;
            }

            return tongue;
        }
    }
}

internal sealed partial class LinkEngine
{
    /// <summary> How strongly a plug has to want a socket that it is not in for that one to count as in reach, 0 to 1: as strongly as a plug has to be in to count as in for intimate mode. </summary>
    public const float PickTake = 0.5f, PickKeep = 0.25f;

    /// <summary> Going over to a picked socket, how long each half takes at the least, in seconds: out of the one it was in, and into the new one. </summary>
    public const float PickEase = 0.5f;

    /// <summary> How long a socket still counts as in reach after it last was, in seconds. </summary>
    public const float PickHold = 1.5f;

    /// <summary> Which of the two a socket is: by the ready-made part it is, or failing that by its bone. </summary>
    public static SocketPick PickOf(SocketState socket)
    {
        var setup = socket.Setup;
        var template = setup.Template is { Length: > 0 } made ? made : PartTemplates.Infer(setup);
        return template == PartTemplates.Vagina ? SocketPick.Vagina : template == PartTemplates.Anus ? SocketPick.Anus : SocketPick.None;
    }

    /// <summary> True for the socket this plug's body was handed as picked: in the menu, or failing that by the animation it plays. </summary>
    private static bool IsPicked(PlugState plug, SocketState socket)
    {
        var owner = plug.Owner;
        if (owner.Pick != SocketPick.None)
            return ReferenceEquals(socket.Owner, owner.PickIn) && !IsTongue(plug) && PickOf(socket) == owner.Pick;

        return owner.AskIn != null && ReferenceEquals(socket.Owner, owner.AskIn) && !IsTongue(plug) && TemplateOf(socket) == owner.AskAt;
    }

    private static bool IsTongue(PlugState plug) => plug.IsTongue;

    /// <summary> The plug let go of every socket: nothing it noted while choosing carries over to the next one it takes. </summary>
    private static void ForgetReach(PlugState plug)
    {
        Array.Clear(plug.Lately);
        plug.Changing = plug.PickHeld = false;
    }

    /// <summary> As a plug begins to choose: each socket in its reach lately is a frame longer ago, and one too long ago is forgotten. </summary>
    private static void BeginReach(PlugState plug, float dt)
    {
        plug.PickHeld = false;
        var lately = plug.Lately;
        var step = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) : 0f;
        for (var i = 0; i < lately.Length; i++)
        {
            if (lately[i].Socket == null)
                continue;

            lately[i].Ago += step;
            if (lately[i].Ago > PickHold)
                lately[i] = default;
        }
    }

    /// <summary> While a plug chooses: a socket it would take at this strength (above 0) is noted as in its reach when it counts (see <see cref="PickTake"/>). </summary>
    private static SocketState? NoteReach(PlugState plug, SocketState socket, float engage, SocketState? picked)
    {
        var isPicked = IsPicked(plug, socket);
        var least = ReferenceEquals(socket, plug.Target) || (isPicked && plug.Target == null) ? 0f : isPicked && plug.Changing ? PickKeep : PickTake;
        if (engage < least)
            return picked;

        Saw(plug, socket);
        return picked == null && isPicked ? socket : picked;
    }

    /// <summary> Notes a socket as in reach this frame: in the slot it has, or a free one, or the one longest ago. </summary>
    private static void Saw(PlugState plug, SocketState socket)
    {
        var lately = plug.Lately;
        var slot = 0;
        for (var i = 0; i < lately.Length; i++)
        {
            if (ReferenceEquals(lately[i].Socket, socket))
            {
                lately[i].Ago = 0f;
                return;
            }

            var (have, there) = (lately[slot], lately[i]);
            if (have.Socket != null && (there.Socket == null || there.Ago > have.Ago))
                slot = i;
        }

        lately[slot] = (socket, 0f);
    }

    /// <summary> True while a socket counts as in this plug's reach: it is in it, or it was in reach within <see cref="PickHold"/>. </summary>
    private static bool InReach(PlugState plug, SocketState socket)
    {
        if (ReferenceEquals(plug.Target, socket))
            return true;

        foreach (var (seen, _) in plug.Lately)
        {
            if (ReferenceEquals(seen, socket))
                return true;
        }

        return false;
    }

    /// <summary> The socket the plug goes for this frame, given the one it would go for without a pick (<paramref name="best"/>): the picked one while it is in reach right now. </summary>
    private static SocketState? PickNow(PlugState plug, SocketState? picked, SocketState? best)
    {
        if (picked != null)
            return picked;

        if (best == null || plug.Target is not { } target || !ReferenceEquals(target.Owner, plug.Owner.Pick != SocketPick.None ? plug.Owner.PickIn : plug.Owner.AskIn))
            return best;

        foreach (var (socket, _) in plug.Lately)
        {
            if (socket is { Found: true, Setup.Enabled: true, Owner: { Ready: true, NoAdult: false } } && IsPicked(plug, socket))
            {
                plug.PickHeld = true;
                return socket;
            }
        }

        return best;
    }

    /// <summary> How little strength a plug has to have left in the socket it leaves before it takes another. </summary>
    private static float LetGoAt(PlugState plug) => plug.PickHeld ? -1f : plug.Changing ? 0.002f : 0.02f;

    /// <summary> Just before the plug's strength is eased: whether it is going over to a picked socket, and how long the ease takes. </summary>
    private static float PickBlend(PlugState plug, SocketState? best, float desired, float blendTime)
    {
        if (plug.Target != null && best != null && !ReferenceEquals(best, plug.Target) && IsPicked(plug, best))
            plug.Changing = true;
        else if (plug.Changing && (plug.Target == null || (ReferenceEquals(plug.Target, best) && plug.Weight >= desired - 0.02f)))
            plug.Changing = false;

        return plug.Changing ? MathF.Max(blendTime, PickEase) : blendTime;
    }

    /// <summary> For intimate mode's menu: the two sockets of the body entered, as the plug the other body has in it sees them after the last step. </summary>
    public static PickSockets SocketsFor(Member? giver, Member? taker)
    {
        if (giver == null || taker == null || giver.NoAdult || taker.NoAdult)
            return default;

        var (vagina, anus) = TwoOf(taker);

        // The plug that is with that body: in one of its sockets, or kept out of them and lying along it.
        PlugState? plug = null;
        var with = -1f;
        foreach (var candidate in giver.Plugs)
        {
            if (IsTongue(candidate))
                continue;

            var share = candidate.Target is { } target && ReferenceEquals(target.Owner, taker) ? candidate.Weight
                : candidate.OutOf is { } lain && ReferenceEquals(lain.Owner, taker) ? candidate.OutWeight : -1f;
            if (share >= 0f && share > with)
                (plug, with) = (candidate, share);
        }

        var (vaginaName, anusName) = (vagina != null ? NameOf(vagina, "Vagina") : string.Empty, anus != null ? NameOf(anus, "Anus") : string.Empty);
        if (plug == null)
        {
            // A plug still waiting to take that body's mouth counts as at the mouth: else it is kept out and let go again every moment.
            var waits = false;
            foreach (var candidate in giver.Plugs)
                waits |= !IsTongue(candidate) && candidate.Candidate is { } wanted && ReferenceEquals(wanted.Owner, taker) && TemplateOf(wanted) == PartTemplates.Mouth;

            return vagina == null && anus == null && !waits ? default : new PickSockets(vaginaName, anusName, SocketPick.None, false, false, waits, 0, waits);
        }

        var inside = plug.Target is { } inner && ReferenceEquals(inner.Owner, taker) ? inner : null;
        var beside = plug.OutOf is { } outer && ReferenceEquals(outer.Owner, taker) ? outer : null;
        var outside = beside != null && (inside == null || plug.OutWeight >= OutCounts);
        var near = outside ? beside! : inside ?? beside!;
        var mouth = TemplateOf(near) == PartTemplates.Mouth;
        var into = outside ? SocketPick.Outside : PickOf(near);
        var side = mouth ? 0 : plug.OutSide != 0 ? plug.OutSide : taker.Editor is { } body ? SideFacing(giver, body) : 0;
        return new PickSockets(vaginaName, anusName, into, vagina != null && InReach(plug, vagina), anus != null && InReach(plug, anus),
            mouth || (!outside && into == SocketPick.None), side, mouth, plug.Setup.Template is PartTemplates.Plug or PartTemplates.SoftPlug);
    }

    /// <summary> The two sockets of a body that are on and there. </summary>
    private static (SocketState? Vagina, SocketState? Anus) TwoOf(Member taker)
    {
        SocketState? vagina = null, anus = null;
        foreach (var socket in taker.Sockets)
        {
            if (!socket.Setup.Enabled || !(socket.Found || socket.Kept))
                continue;

            var which = PickOf(socket);
            if (which == SocketPick.Vagina)
                vagina ??= socket;
            else if (which == SocketPick.Anus)
                anus ??= socket;
        }

        return (vagina, anus);
    }

    /// <summary> The same while an animation stands still: both places can be picked, and whether it gets there shows with the first stroke.
    /// Unless it is kept out, no place is lit, as the menu would take a lit one for chosen and not let it be clicked. </summary>
    public static PickSockets SocketsToPick(Member? giver, Member? taker)
    {
        if (giver == null || taker == null || giver.NoAdult || taker.NoAdult || PlugToPick(giver) is not { } plug)
            return default;

        var (vagina, anus) = TwoOf(taker);
        if (vagina == null && anus == null)
            return default;

        var side = plug.OutSide != 0 ? plug.OutSide : taker.Editor is { } body ? SideFacing(giver, body) : 0;
        var into = ReferenceEquals(giver.KeepOut, taker) ? SocketPick.Outside : SocketPick.None;
        return new PickSockets(vagina != null ? NameOf(vagina, "Vagina") : string.Empty, anus != null ? NameOf(anus, "Anus") : string.Empty, into, vagina != null, anus != null,
            Side: side, Finishes: plug.Setup.Template is PartTemplates.Plug or PartTemplates.SoftPlug);
    }

    /// <summary> The plug a place is picked for: one that is on and shown, no tongue. </summary>
    private static PlugState? PlugToPick(Member giver)
    {
        foreach (var plug in giver.Plugs)
        {
            if (plug.Setup.Enabled && plug.Found && !IsTongue(plug) && !(plug.Setup.Template == PartTemplates.Plug && giver.Surface is { ShaftHidden: true }))
                return plug;
        }

        return null;
    }

    /// <summary> True for two of whom this one can go into the other, somewhere that can be picked. It asks for nobody's pose, as SocketsToPick does for the side they are
    /// seen from: the Animations tab asks this from the game's update, where no pose may be read. </summary>
    public static bool MayPick(Member giver, Member taker)
        => giver.Setup.Adult && taker.Setup.Adult && !giver.NoAdult && !taker.NoAdult && PlugToPick(giver) != null && TwoOf(taker) is not (null, null);

    /// <summary> The socket's name as the windows show it, or the ready-made part's for one without. </summary>
    private static string NameOf(SocketState socket, string ready) => socket.Setup.Name is { Length: > 0 } name ? name : ready;
}
