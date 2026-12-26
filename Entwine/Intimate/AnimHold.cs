using System;
using System.Collections.Generic;
using Entwine.Deform;

namespace Entwine.Intimate;

/// <summary> One character another plugin animates: its place in the object table, and where it was in memory when that plugin last said so. </summary>
internal readonly record struct HeldActor(int Index, nint Address);

/// <summary> Whose plug another plugin's animation means for which body, and the ready-made socket there (see <see cref="PartTemplates"/>). </summary>
internal readonly record struct HeldLink(HeldActor Giver, HeldActor Receiver, string Socket);

/// <summary> Characters another plugin plays an animation on (Entwine.Anim.Hold). That plugin keeps their time and their place, so Sync, Line up and set speeds leave
/// them alone; the pace of intimate mode too, unless that plugin's clock follows it. No game access; every call is made with the deformer's gate held, but for <see cref="Speed"/>. </summary>
internal sealed class AnimHold
{
    /// <summary> How long a hold lasts without being asked for again, in milliseconds: a plugin that crashed or was unloaded holds nobody for longer. </summary>
    public const long LastsFor = 2000;

    /// <summary> The most characters held at once. </summary>
    public const int MostActors = 16;

    /// <summary> What the menu and the tools say while they leave a character alone. </summary>
    public const string Words = "Another plugin plays this animation.";

    private readonly List<HeldActor> actors = new();
    private readonly List<HeldLink> links = new();
    private long until = long.MinValue;
    private float share, shareVelocity;
    private volatile float speed = 1f;

    /// <summary> Somebody is held. </summary>
    public bool On => actors.Count > 0;

    /// <summary> The other plugin's clock goes at <see cref="Speed"/>, so the pace may go on. </summary>
    public bool Follows { get; private set; }

    /// <summary> One of them takes no part in anything for adults: the pace stays off all of them. Written by the deformer. </summary>
    public bool Barred { get; set; }

    /// <summary> How fast the held animation goes this frame, 1 for the game's own: what the held characters are played at, and what the other plugin's clock is to go by. </summary>
    public float Speed => speed;

    public IReadOnlyList<HeldLink> Links => links;

    /// <summary> Holds these characters and no others from now, for <see cref="LastsFor"/>. Nobody ends it. True when who is held, or whether it follows, changed. </summary>
    public bool Hold(ReadOnlySpan<HeldActor> who, bool follows, long now)
    {
        var count = Math.Min(who.Length, MostActors);
        if (count == 0)
            return Stop();

        var changed = !On || Follows != follows || actors.Count != count;
        for (var i = 0; i < count && !changed; i++)
            changed = actors[i].Index != who[i].Index;

        actors.Clear();
        for (var i = 0; i < count; i++)
            actors.Add(who[i]);
        (Follows, until) = (follows, now + LastsFor);
        if (!follows)
            NoPace();

        // A link goes with either of its two; one drawn anew somewhere else in memory is still the same place in the table.
        for (var i = links.Count - 1; i >= 0; i--)
        {
            if (Find(links[i].Giver.Index) is { } giver && Find(links[i].Receiver.Index) is { } receiver)
                links[i] = links[i] with { Giver = giver, Receiver = receiver };
            else
                links.RemoveAt(i);
        }

        return changed;
    }

    /// <summary> Lets go of everybody. True when somebody was held. </summary>
    public bool Stop()
    {
        var was = On;
        actors.Clear();
        links.Clear();
        (Follows, until) = (false, long.MinValue);
        NoPace();
        return was;
    }

    /// <summary> Lets go once nobody has asked for it in a while. True when it did. </summary>
    public bool RunOut(long now) => On && now >= until && Stop();

    /// <summary> The held character at a place in the object table; null for one that is not held. </summary>
    public HeldActor? Find(int index)
    {
        foreach (var actor in actors)
        {
            if (actor.Index == index)
                return actor;
        }

        return null;
    }

    /// <summary> True for a held character: by where it is in memory, as a copy in group pose has another place in the table than who it is of; by its place while it is not drawn. </summary>
    public bool Has(nint address, int index)
    {
        foreach (var actor in actors)
        {
            if (address != 0 ? actor.Address == address : index >= 0 && actor.Index == index)
                return true;
        }

        return false;
    }

    public bool Has(in PaceTarget target) => Has(target.Character, target.ObjectIndex);

    /// <summary> The ready-made socket another plugin's number for a spot means, and why Entwine has none for it: 0 vagina, 1 anus, 2 mouth; 3 and 4 the hands and 5 the breasts have no opening. </summary>
    public static (string? Socket, string Why) SocketOf(int spot) => spot switch
    {
        0 => (PartTemplates.Vagina, string.Empty),
        1 => (PartTemplates.Anus, string.Empty),
        2 => (PartTemplates.Mouth, string.Empty),
        3 or 4 => (null, "Entwine doesn't take a penis in a hand by itself yet."),
        5 => (null, "Entwine doesn't take a penis between the breasts yet."),
        _ => (null, "Entwine doesn't know that spot."),
    };

    /// <summary> Links two held characters; the one who gives has one place at a time, so an earlier link of theirs goes. Why not, or empty. </summary>
    public string Link(int giver, int receiver, string socket)
    {
        if (giver == receiver)
            return "Nobody can be linked with themselves.";
        if (Find(giver) is not { } gives || Find(receiver) is not { } takes)
            return "Hold both characters first.";

        links.RemoveAll(link => link.Giver.Index == giver);
        links.Add(new HeldLink(gives, takes, socket));
        return string.Empty;
    }

    /// <summary> One frame of the held animation's speed: the pace while it is on, eased back to 1 as it lets go. </summary>
    public float Pace(bool paced, float pace, float dt)
    {
        if (!On || !Follows)
        {
            NoPace();
            return 1f;
        }

        share = Math.Clamp(DeformMath.Ease(share, paced && !Barred ? 1f : 0f, ref shareVelocity, dt, PaceModel.EaseFor), 0f, 1f);
        return speed = 1f + (PaceModel.Clamp(pace) - 1f) * share;
    }

    /// <summary> Nothing sets a pace: the held animation goes at the game's own speed at once. </summary>
    public void NoPace()
    {
        (share, shareVelocity) = (0f, 0f);
        speed = 1f;
    }

    /// <summary> One of intimate mode's two as the speed writer is to have it. Held, it plays at <see cref="Speed"/> whatever loop the game says it is in, or is left alone. </summary>
    public PaceAsk Ask(in PaceTarget target, in PaceTarget otherwise, float otherSpeed)
        => !Has(target) ? new PaceAsk(otherwise, otherSpeed) : Follows ? new PaceAsk(Playing(target), speed) : new PaceAsk(target with { Loops = false }, 1f);

    /// <summary> A character as whoever decides on the pace sees it: a held one plays for as long as it is held. </summary>
    public PaceTarget Seen(in PaceTarget target) => Has(target) ? Playing(target) : target;

    private static PaceTarget Playing(in PaceTarget target) => target with { Loops = true, OneOff = false, Moving = false, Ended = false };
}
