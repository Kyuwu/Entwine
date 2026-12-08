using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;

namespace Entwine.Bones;

/// <summary>
/// The names of the players in the game's list of characters, read once per player instead of at every look.
/// Reading a name from the game makes new text every time, and the upkeep that looks for scene characters who are
/// away goes through the whole list once a second.
/// </summary>
/// <remarks>
/// Kept by place in the list, together with what tells that the same player is still there (the game's own number
/// for them and where they are in memory); a name is read again the moment either differs, and while it is still
/// empty. Only players are kept: other characters share numbers, so theirs are read every time, as before. Only
/// ever used on the game's main thread.
/// </remarks>
internal static class ActorNames
{
    private readonly record struct Known(ulong Id, nint Address, string Name);

    private static readonly Known[] Players = new Known[ActorSlot.GPoseFirst];

    /// <summary> How often a player's name was read from the game rather than remembered. For the offline checks. </summary>
    internal static int Read;

    public static string Of(IGameObject actor)
    {
        var index = (int)actor.ObjectIndex;
        if (actor is not IPlayerCharacter || (uint)index >= (uint)Players.Length)
            return actor.Name.TextValue;

        ref var had = ref Players[index];
        var (id, address) = (actor.GameObjectId, actor.Address);
        if (had.Id == id && had.Address == address && had.Name is { Length: > 0 })
            return had.Name;

        Read++;
        var name = actor.Name.TextValue;
        had = new Known(id, address, name);
        return name;
    }
}
