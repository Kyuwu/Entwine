namespace Entwine.Companions;

/// <summary> The rules of a companion being the game's target. The game's server never heard of a companion, so while one is targeted it is to be told of nobody. </summary>
internal static class CompanionTargets
{
    /// <summary> The game's own id for "nobody". </summary>
    public const ulong Nobody = 0xE0000000;

    /// <summary> The kind of id the game gives a character that is only on this computer; its number is the place in the object list. </summary>
    private const uint LocalKind = 2;

    /// <summary> The id the game knows the character at that place in its object list by, for one made here. </summary>
    public static ulong IdOf(int objectIndex) => ((ulong)LocalKind << 32) | (uint)objectIndex;

    /// <summary> Whether a companion can be targeted now: the user wants it, every guard stands, and there is no fight, duty or the like for it to get in the way of. </summary>
    public static bool Allowed(bool wanted, bool guarded, bool fighting, bool inDuty, bool pvp, bool away) => wanted && guarded && !fighting && !inDuty && !pvp && !away;
}
