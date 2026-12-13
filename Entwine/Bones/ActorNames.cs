using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;

namespace Entwine.Bones;

/// <summary> The names of the players in the game's list of characters, read once per player instead of at every look. </summary>
internal static class ActorNames
{
    private readonly record struct Known(ulong Id, nint Address, string Name);

    private static readonly Known[] Players = new Known[ActorSlot.GPoseFirst];

    /// <summary> How often a player's name was read from the game rather than remembered. </summary>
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
