using System;
using System.Collections.Generic;
using Entwine.Companions;
using Entwine.Deform;

namespace Entwine.Anims;

/// <summary> The actors of a posing tool in the lists of the Animations tab. They play as companions do, with the user or among themselves, and only on this screen.
/// Entwine moves none of them: whoever is second is only drawn at the spot of the first. </summary>
internal sealed partial class AnimService
{
    private const string FarActor = "Too far from you. Move it closer in Brio.";
    private static readonly string FullScene = $"Only {Deformer.MaxMembers} can take part at once.";

    /// <summary> So many places in the scene are left to others by those who are only shown in the lists. </summary>
    private const int PlacesLeft = 2;

    /// <summary> Who has them; null where there is no game. </summary>
    internal IAnimActors? Actors { get; set; }

    private bool IsActor(string name)
    {
        if (name.Length == 0 || Actors is not { Names: { Count: > 0 } all })
            return false;
        for (var i = 0; i < all.Count; i++)
        {
            if (all[i] == name)
                return true;
        }

        return false;
    }

    /// <summary> An actor stands there from the moment the tool says so; a companion may still have to come. </summary>
    private CompanionView ViewOf(string name)
        => Companion(name) is { } config ? plugin.Companions.View(config) : IsActor(name) ? new CompanionView(true, false, true, default, false, string.Empty) : default;

    private void GatherActors()
    {
        if (Actors is not { Names: { Count: > 0 } all })
            return;
        for (var i = 0; i < all.Count; i++)
        {
            if (!noPart.Contains(all[i]) || deformer.Find(all[i]) == null)
                gathered.Add(new AnimPerson(all[i], AnimJoins.AtOnce, Actor: true));
        }
    }

    /// <summary> This one is in something that was chosen, or still on the way out of it. </summary>
    private bool InPlay(string name) => WithUser(name) || InRun(name) || layer.Has(name);

    /// <summary> Every frame: while the tab is open they are in the scene with nothing of theirs set, for their faces and bodies, and with a setup once they play. Nobody stays
    /// in it for nothing. </summary>
    private void TickActors(bool open)
    {
        if (Actors is not { } tool)
            return;

        // Also while one is picked, or was in what played last: the pick and "Play again" count with the tab shut too.
        tool.Look(open || round != null || runs.Count > 0 || with.Actor || lead.Actor || partner.Actor || last is { With.Actor: true });
        lock (deformer.Gate)
        {
            for (var i = deformer.Scene.Count - 1; i >= 0; i--)
            {
                if (deformer.Scene[i] is not { FromActor: true } member)
                    continue;
                var plays = InPlay(member.Name);
                if (!IsActor(member.Name) || !open && !plays)
                    deformer.RemoveActor(member.Name);
                else
                    deformer.ActorPlays(member, plays);
            }

            foreach (var name in tool.Names)
            {
                if (deformer.Find(name) != null)
                    continue;
                var plays = InPlay(name);
                var wanted = plays || open && (with.Name == name || lead.Name == name || partner.Name == name);
                if (deformer.Scene.Count < (wanted ? Deformer.MaxMembers : Deformer.MaxMembers - PlacesLeft) && (wanted || open) && tool.Join(name) && deformer.Find(name) is { FromActor: true } member)
                    deformer.ActorPlays(member, plays);
            }
        }
    }

    /// <summary> Why this actor cannot play right now; empty for everybody else. With the gate held. </summary>
    private string WhyNotActor(AnimPerson person, SceneMember? own, SceneMember? them)
    {
        if (!person.Actor)
            return string.Empty;
        if (them == null)
            return deformer.Scene.Count >= Deformer.MaxMembers ? FullScene : string.Empty;
        return own != null && them is { Present: true, Runtime.Race: not 0 } && WhyNotNear(own, them).Length > 0 ? FarActor : string.Empty;
    }
}
