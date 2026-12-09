using System;

namespace Entwine.Deform;

// Which of two sockets a plug goes into, picked in intimate mode's menu by the one whose plug it is. The host hands
// that body the pick every frame (Member.Pick); while the picked socket is in reach the plug prefers it over the
// nearest one and over the one it has. It changes over as a plug always changes sockets: out of the one it is in
// first, as far as the animation has it (that opening closes as usual), then into the picked one (which opens), each
// way taking at least PickEase. A socket counts as in reach while it was within PickHold, so a thrust that takes it out
// of reach for part of each stroke does not turn the plug back halfway. Every screen does the same with the pick it
// has, so a pair's screen moves the plug alike. With no pick, or adult content off, nothing here changes anything.

/// <summary> Which of two sockets a plug goes into, as picked in intimate mode's menu. The numbers go over the wire: never change them. </summary>
internal enum SocketPick : byte
{
    /// <summary> Nothing picked: the plug goes into whichever socket is nearest, as ever. </summary>
    None = 0,
    Vagina = 1,
    Anus = 2,
}

/// <summary> The two sockets of the body entered, as the plug that is in has them this frame: what intimate mode's menu shows and goes by. </summary>
/// <param name="Vagina"> Its name as the windows show it; empty when that body has none on. </param>
/// <param name="In"> Which of the two the plug is in; none while it is in neither. </param>
/// <param name="VaginaInReach"> The plug is in it, or it is close enough and in line enough for the plug to go over to it. </param>
/// <param name="Elsewhere"> The plug is in another socket of that body, such as its mouth: there is nothing to pick until it is out of that one. </param>
internal readonly record struct PickSockets(string Vagina, string Anus, SocketPick In, bool VaginaInReach, bool AnusInReach, bool Elsewhere = false)
{
    /// <summary> That body has both on: only then is there anything to pick. </summary>
    public bool Both => !string.IsNullOrEmpty(Vagina) && !string.IsNullOrEmpty(Anus);

    /// <summary> The menu's row of sockets shows: that body has both, and the plug is not in another of its sockets. </summary>
    public bool Shows => Both && !Elsewhere;

    public string NameOf(SocketPick pick) => (pick == SocketPick.Vagina ? Vagina : pick == SocketPick.Anus ? Anus : null) ?? string.Empty;

    public bool InReach(SocketPick pick) => pick == SocketPick.Vagina ? VaginaInReach : pick == SocketPick.Anus && AnusInReach;
}

internal sealed partial class Member
{
    /// <summary>
    /// The socket this body's plug is to go into, as picked in intimate mode's menu, and the body that socket is on.
    /// Set by the host every frame for the one whose plug is in; none on every other body, and none unless it is set.
    /// </summary>
    public SocketPick Pick;
    public Member? PickIn;
}

internal sealed partial class PlugState
{
    /// <summary>
    /// The sockets that were in its reach lately, and how long ago each last was, in seconds; none older than
    /// <see cref="LinkEngine.PickHold"/>. A thrust takes a socket in and out of reach a few times a second, so a socket
    /// counts as in reach as long as it was within that time, not only on the frames it is.
    /// </summary>
    public readonly (SocketState? Socket, float Ago)[] Lately = new (SocketState?, float)[6];

    /// <summary> It is going over to a picked socket: from when the pick turned it away from the one it had, until it is all the way into the new one. </summary>
    public bool Changing;

    /// <summary> This frame the picked socket wins only because it was in reach a moment ago: the plug may leave the one it is in, but takes the picked one only once it is in reach again. </summary>
    public bool PickHeld;

    // Whether it is a tongue, worked out once for the setup as it is: telling it from its bones takes string work.
    private PlugSetup? tongueOf;
    private string? tongueTemplate, tongueBones;
    private bool tongue;

    /// <summary> True for a tongue, by the ready-made part it is or failing that by its bones. A tongue never goes by a pick. </summary>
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
    /// <summary>
    /// How strongly a plug has to want a socket that it is not in for that one to count as in reach, 0 to 1: as
    /// strongly as a plug has to be in to count as in for intimate mode; the picked one a little less once the plug is
    /// going over to it.
    /// </summary>
    public const float PickTake = 0.5f, PickKeep = 0.25f;

    /// <summary> Going over to a picked socket, how long each half takes at the least, in seconds: out of the one it was in, and into the new one. </summary>
    public const float PickEase = 0.5f;

    /// <summary>
    /// How long a socket still counts as in reach after it last was, in seconds: longer than the part of a slow thrust
    /// that takes it out of reach, so going over to a picked socket is neither turned back nor let go of mid-stroke.
    /// </summary>
    public const float PickHold = 1.5f;

    /// <summary> Which of the two a socket is: by the ready-made part it is, or failing that by its bone. </summary>
    public static SocketPick PickOf(SocketState socket)
    {
        var setup = socket.Setup;
        var template = setup.Template is { Length: > 0 } made ? made : PartTemplates.Infer(setup);
        return template == PartTemplates.Vagina ? SocketPick.Vagina : template == PartTemplates.Anus ? SocketPick.Anus : SocketPick.None;
    }

    /// <summary> True for the socket this plug's body was handed as picked. A tongue never goes by a pick. </summary>
    private static bool IsPicked(PlugState plug, SocketState socket)
    {
        var owner = plug.Owner;
        return owner.Pick != SocketPick.None && ReferenceEquals(socket.Owner, owner.PickIn) && !IsTongue(plug) && PickOf(socket) == owner.Pick;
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

    /// <summary>
    /// While a plug chooses: a socket it would take at this strength (above 0) is noted as in its reach when it counts
    /// (see <see cref="PickTake"/>), and handed back if it is the picked one; otherwise what was handed back so far.
    /// </summary>
    private static SocketState? NoteReach(PlugState plug, SocketState socket, float engage, SocketState? picked)
    {
        // The one it is in counts as long as it is in reach at all; the picked one it is going over to a little sooner,
        // and with the plug in nothing, as soon as it is in reach at all, as any socket then is.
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

    /// <summary>
    /// The socket the plug goes for this frame, given the one it would go for without a pick (<paramref name="best"/>):
    /// the picked one while it is in reach right now; or, while the plug is in a socket of that body (going over to the
    /// picked one, or in it) and another socket would win, the picked one as long as it was in reach within
    /// <see cref="PickHold"/>. A thrust that takes it out of reach for part of each stroke so neither turns the plug back
    /// nor hands it to the other socket. With nothing in reach at all the plug lets go as ever.
    /// </summary>
    private static SocketState? PickNow(PlugState plug, SocketState? picked, SocketState? best)
    {
        if (picked != null)
            return picked;

        if (best == null || plug.Target is not { } target || !ReferenceEquals(target.Owner, plug.Owner.PickIn))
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

    /// <summary>
    /// How little strength a plug has to have left in the socket it leaves before it takes another: a fiftieth as
    /// ever, a five-hundredth going over to a picked socket, so the moment it takes the new one does not step; and
    /// never while the picked one is out of reach this frame (see <see cref="PlugState.PickHeld"/>), so a socket that
    /// has gone away is not taken.
    /// </summary>
    private static float LetGoAt(PlugState plug) => plug.PickHeld ? -1f : plug.Changing ? 0.002f : 0.02f;

    /// <summary>
    /// Just before the plug's strength is eased: whether it is going over to a picked socket, and how long the ease
    /// takes. Going over, each half takes at least <see cref="PickEase"/>, whatever the user's blend time.
    /// </summary>
    private static float PickBlend(PlugState plug, SocketState? best, float desired, float blendTime)
    {
        if (plug.Target != null && best != null && !ReferenceEquals(best, plug.Target) && IsPicked(plug, best))
            plug.Changing = true;
        else if (plug.Changing && (plug.Target == null || (ReferenceEquals(plug.Target, best) && plug.Weight >= desired - 0.02f)))
            plug.Changing = false;

        return plug.Changing ? MathF.Max(blendTime, PickEase) : blendTime;
    }

    /// <summary>
    /// For intimate mode's menu: the two sockets of the body entered, as the plug the other body has in it sees them
    /// after the last step. Nothing for a body that takes no part in adult content.
    /// </summary>
    public static PickSockets SocketsFor(Member? giver, Member? taker)
    {
        if (giver == null || taker == null || giver.NoAdult || taker.NoAdult)
            return default;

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

        if (vagina == null || anus == null)
            return default;

        // The plug of the other body that is in this one: the strongest, if there are several. A tongue does not count.
        PlugState? plug = null;
        foreach (var candidate in giver.Plugs)
        {
            if (candidate.Target is { } target && ReferenceEquals(target.Owner, taker) && !IsTongue(candidate) && (plug == null || candidate.Weight > plug.Weight))
                plug = candidate;
        }

        var (vaginaName, anusName) = (NameOf(vagina, "Vagina"), NameOf(anus, "Anus"));
        if (plug == null)
            return new PickSockets(vaginaName, anusName, SocketPick.None, false, false);

        // In its mouth, or any socket that is neither of the two, the row has nothing to offer; a pick made before stays for when it is out.
        var into = PickOf(plug.Target!);
        return new PickSockets(vaginaName, anusName, into, InReach(plug, vagina), InReach(plug, anus), into == SocketPick.None);
    }

    /// <summary> The socket's name as the windows show it, or the ready-made part's for one without. </summary>
    private static string NameOf(SocketState socket, string ready) => socket.Setup.Name is { Length: > 0 } name ? name : ready;

}
