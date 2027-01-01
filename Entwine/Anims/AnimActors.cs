using System;
using System.Collections.Generic;

namespace Entwine.Anims;

/// <summary> The actors a posing tool has made in group pose: they can be picked for an animation as a companion can. On the game's main thread. </summary>
internal interface IAnimActors
{
    /// <summary> Their names, each of them once; the same list for as long as nobody came or went. Empty outside group pose. </summary>
    IReadOnlyList<string> Names { get; }

    /// <summary> Every frame. It looks anew at a pace of its own, and only asks the tool while somebody wants to know. </summary>
    void Look(bool asked);

    /// <summary> Puts this one in the scene. False while it is not drawn or there is no room. </summary>
    bool Join(string name);
}

/// <summary> Which of the characters a posing tool knows can be picked: those it made, and never another player's. The rules only, without the game. </summary>
internal static class ActorRules
{
    /// <summary> A name as Brio gives one to those it makes: "Brio Two". </summary>
    public static bool IsBrios(string name) => name.StartsWith("Brio ", StringComparison.Ordinal);

    /// <summary> How a name is said for short: the first one, and the whole of one of Brio's. </summary>
    public static string First(string name)
    {
        var cut = IsBrios(name) ? -1 : name.IndexOf(' ', StringComparison.Ordinal);
        return cut > 0 ? name[..cut] : name;
    }

    /// <summary> Whether the user may pick this one: it is in group pose ("posed"), has a body a player can have ("human"), and is no companion, pair's companion or stand-in of Entwine's ("ours").
    /// Nor one of "players", everybody seen in the world since group pose began, the user too: the tool also lists their copies, and nobody else's body is the user's to pick. </summary>
    public static bool MayPlay(string name, bool posed, bool human, bool ours, ICollection<string> players)
        => posed && human && !ours && !string.IsNullOrWhiteSpace(name) && !players.Contains(name);
}
