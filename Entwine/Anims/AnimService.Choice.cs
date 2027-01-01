using System;
using System.Collections.Generic;

namespace Entwine.Anims;

/// <summary> The settings a mod has for its animations. They are Penumbra's own: a change on either side shows on the other within about a second.
/// A dance begins again with its new song; two in an animation go on where they are. </summary>
internal sealed partial class AnimService
{
    /// <summary> How often one mod is asked about, in milliseconds. </summary>
    private const long PicksEvery = 1000;

    /// <summary> Who knows what is picked. The offline checks answer themselves. </summary>
    internal IModPicks Picks { get; set; } = new PenumbraPicks();

    private readonly Dictionary<string, long> pickedAt = new(StringComparer.OrdinalIgnoreCase);

    /// <summary> Asks what is picked in the mod of an animation, unless that was just done. </summary>
    private void LearnPicks(AnimLibrary from, AnimTile tile, bool now = false)
    {
        if (OwnAnims.Is(tile))
            return;

        var (mod, time) = (tile.Anim.Mod, Time());
        if (!now && pickedAt.TryGetValue(mod, out var at) && time - at < PicksEvery)
            return;
        pickedAt[mod] = time;
        if (Picks.Picked(mod, out var picked))
            from.Picked(mod, picked);
    }

    /// <summary> The bodies its parts are for, 0 for one that is not known. </summary>
    private (int, int) RacesOf(AnimTile tile) => tile.Solo ? (me.Race, 0) : Mine(tile) == 0 ? (me.Race, other.Race) : (other.Race, me.Race);

    public TileChoice? Choices(AnimTile tile) => Choices(tile, RacesOf(tile));

    private TileChoice? Choices(AnimTile tile, (int, int) races)
    {
        if (library is not { } from)
            return null;
        LearnPicks(from, tile);
        return from.Choices(tile, races);
    }

    public string Pick(AnimTile tile, AnimSetting setting, AnimOption option) => Pick(tile, setting, option, RacesOf(tile));

    private string Pick(AnimTile tile, AnimSetting setting, AnimOption option, (int, int) races)
    {
        if (library is not { } from || from.Choices(tile, races) is not { } choice)
            return string.Empty;

        // The other switches go back as they are, so they have to be known.
        if (!Picks.Picked(choice.Mod, out var now))
            return "Penumbra did not answer.";
        if (choice.After(setting, option, now) is not var (group, options))
            return string.Empty;

        var why = Picks.Pick(choice.Mod, group, setting.Many, options);
        LearnPicks(from, tile, now: true);
        return why;
    }

    /// <summary> What is picked in its mod now, where that is something else than it was and is known for the same bodies; null for nothing new. </summary>
    private TileChoice? PickedAnew(AnimLibrary from, AnimTile tile, TileChoice was)
    {
        LearnPicks(from, tile);
        return !from.Holds(was) && from.Choices(tile, was.Races) is { } choice && from.Holds(choice) && choice.Races == was.Races ? choice : null;
    }

    /// <summary> Every frame while one plays: something else was picked for it, here or in Penumbra, so it is opened anew. Not before it is known that it makes a difference. </summary>
    private void FollowPicks(Round now)
    {
        if (now is not { Plays: true, Work: null, Bodies: not null, Choice: { } was } || before != null || library is not { } from)
            return;

        if (PickedAnew(from, now.Tile, was) is not { } choice)
            return;

        now.Choice = choice;
        if (choice.Print == was.Print)
            return;
        FileLog.Write($"animations: something else was picked in the mod of {Called(now.Tile)}, so it is opened anew");
        (now.Again, needs) = (true, true);
    }
}
