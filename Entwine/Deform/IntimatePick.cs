namespace Entwine.Deform;

// Which socket the plug that is in goes into, as the one whose plug it is picked it in intimate mode's menu: kept on
// each screen with a number of its own, one higher with each pick, and shared with a pair's screen beside the flow
// (IntimateWire). Apart from the flow's number, so a pick never changes how a screen from before picks were known
// takes the flow. The engine is handed the pick each frame (LinkEngine.Choice.cs).

/// <summary> What a press on the menu's row of sockets came to. </summary>
internal enum PickResult
{
    /// <summary> Picked: the plug goes over to it, or stays in it if it is in it already. </summary>
    Taken,

    /// <summary> It was picked already. </summary>
    Same,

    /// <summary> It is not in the plug's reach: nothing changes, and the menu says so for a moment. </summary>
    OutOfReach,

    /// <summary> Nothing can be picked right now: the mode is off, the user's plug is not the one in, the body entered does not have both, the plug is in its mouth, or the climax is under way. </summary>
    NotNow,
}

/// <summary> The pick of one couple on one screen, and its number: of two picks the higher number counts, counting round past 65535. </summary>
internal sealed class IntimatePick
{
    /// <summary> Picked: none, the vagina or the anus. </summary>
    public SocketPick Pick { get; private set; }

    /// <summary> The number of the last pick, the user's own or the partner's: 0 while nothing was ever picked. </summary>
    public ushort Rev { get; private set; }

    /// <summary> Nothing picked, as when intimate mode begins or ends. </summary>
    public void Reset() => (Pick, Rev) = (SocketPick.None, 0);

    /// <summary> The user picked. </summary>
    public void Set(SocketPick pick)
    {
        Pick = pick;
        Rev = (ushort)(Rev + 1);
        if (Rev == 0)
            Rev = 1;
    }

    /// <summary> What the partner's screen says it picked. True when that changed the pick here. </summary>
    /// <param name="theirsWinsTies"> The partner's pick counts when both made one with the same number: true on exactly one of the two screens. </param>
    public bool Merge(SocketPick pick, ushort rev, bool theirsWinsTies)
    {
        // Never picked there, or a pick this plugin does not know: nothing to take.
        if (rev == 0 || pick > SocketPick.Anus)
            return false;

        var take = rev != Rev ? IntimateFlow.Newer(rev, Rev) : theirsWinsTies && pick != Pick;
        if (!take)
            return false;

        var changed = pick != Pick;
        (Pick, Rev) = (pick, rev);
        return changed;
    }
}
