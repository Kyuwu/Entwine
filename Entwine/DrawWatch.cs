namespace Entwine;

/// <summary> Notices when the game stops drawing the plugin's windows, as it does while its interface is hidden. </summary>
internal sealed class DrawWatch
{
    /// <summary> After this many game frames without a draw, the windows count as hidden. </summary>
    public const int Missed = 3;

    private int since;
    private bool drew;

    /// <summary> False while the game does not draw the plugin's windows. </summary>
    public bool Showing { get; private set; } = true;

    public void Drawn() => (since, Showing, drew) = (0, true, true);

    /// <summary> Once a game frame: true the one time the drawing has just stopped. </summary>
    public bool Tick()
    {
        if (!drew || !Showing || ++since < Missed)
            return false;

        Showing = false;
        return true;
    }
}
