namespace Entwine.Deform;

/// <summary> What a press on the menu's row of sockets came to. </summary>
internal enum PickResult
{
    /// <summary> Picked: the plug goes over to it, or stays in it if it is in it already. </summary>
    Taken,

    /// <summary> It was picked already. </summary>
    Same,

    /// <summary> It is not in the plug's reach: nothing changes, and the menu says so for a moment. </summary>
    OutOfReach,

    /// <summary> Nothing can be picked right now: the mode is off, the user's plug is not the one in. </summary>
    NotNow,
}

/// <summary> The picks of one couple on one screen, and their number: of two picks the higher number counts, counting round past 65535. </summary>
internal sealed class IntimatePick
{
    /// <summary> Picked: none, the vagina, the anus, or outside. </summary>
    public SocketPick Pick { get; private set; }

    /// <summary> How the climax ends: inside, or pulled out as soon as either of the two wants that. Each takes back only their own word, so nobody's "pull out" is undone by the other. </summary>
    public bool Out => OutMine || OutTheirs || Ruled;
    public bool OutMine { get; private set; }
    public bool OutTheirs { get; private set; }

    /// <summary> Whoever it would go into wants none inside (IntimateState.KeepTo): pulled out for as long as that holds, whatever either of the two picks. </summary>
    public bool Ruled { get; set; }

    /// <summary> Where a pull-out is aimed: here the newer pick counts. </summary>
    public FinishAim Aim { get; private set; }

    /// <summary> Nobody picked that place: the rule put it there instead of one that may not be (IntimateState.KeepTo). </summary>
    public bool AimRuled { get; private set; }

    /// <summary> The number of the last pick, the user's own or the partner's: 0 while nothing was ever picked. </summary>
    public ushort Rev { get; private set; }

    /// <summary> Nothing picked, as when intimate mode begins or ends. </summary>
    public void Reset() => (Pick, OutMine, OutTheirs, Ruled, Aim, AimRuled, Rev) = (SocketPick.None, false, false, false, FinishAim.Auto, false, 0);

    /// <summary> The user picked. </summary>
    public void Set(SocketPick pick)
    {
        Pick = pick;
        Count();
    }

    /// <summary> The user picked how the climax ends; "ruled": the place is the rule's. </summary>
    public void SetFinish(bool pullOut, FinishAim aim, bool ruled = false)
    {
        (OutMine, AimRuled, Aim) = (pullOut, ruled || (AimRuled && aim == Aim), aim);
        Count();
    }

    private void Count()
    {
        Rev = (ushort)(Rev + 1);
        if (Rev == 0)
            Rev = 1;
    }

    /// <summary> What the partner's screen says was picked, and whether they want a pull-out: that goes by their last word alone. One from before 1.8 knows no finish: this screen's stays. </summary>
    public bool Merge(SocketPick pick, ushort rev, bool theirsWinsTies, bool knowsFinish = false, bool pullOut = false, FinishAim aim = FinishAim.Auto)
    {
        if (rev == 0 || pick > SocketPick.Outside || aim > FinishAim.Back)
            return false;

        var turned = knowsFinish && pullOut != OutTheirs;
        if (knowsFinish)
            OutTheirs = pullOut;
        else
            aim = Aim;

        var same = pick == Pick && aim == Aim;
        var take = rev != Rev ? IntimateFlow.Newer(rev, Rev) : theirsWinsTies && !same;
        if (!take)
            return turned;

        (Pick, AimRuled, Aim, Rev) = (pick, AimRuled && aim == Aim, aim, rev);
        return !same || turned;
    }
}
