using System;

namespace Entwine.Anims;

/// <summary> An animation for the user alone, in which a companion can dance along: each does the same on their own spot, by the one clock, and nobody is there for the other. </summary>
internal sealed partial class AnimLayer
{
    /// <summary> Whoever is in it besides the user only dances along where they stand. </summary>
    public bool Along { get; set; }

    /// <summary> Two are in it together, and one of them is put where the other stands for it. Where nobody is, whatever else puts somebody somewhere may go on. </summary>
    public bool Together => play.People > 1 && !Along;

    /// <summary> Whoever dances along does so no more and goes softly back to what the game has them do; the user goes on. </summary>
    public void Leave(string name)
    {
        if (!Along || name.Length == 0)
            return;

        if (Array.IndexOf(names, name, 1) is > 0 and var at)
            play.Leave(at, atOnce: false);

        // It did not even begin yet: then without them.
        if (next is { Count: > 1 } && nextNames[1] == name)
            (next, nextNames) = ([next[0]], nextNames[..1]);
    }

    /// <summary> A body that takes no part, and only danced along: from this very frame on nothing of it is on them, and the user goes on. False where that ends it for all. </summary>
    private bool LetGoOf(int which)
    {
        if (!Along || which == 0)
            return false;

        play.Leave(which, atOnce: true);
        (names[which], on[which]) = (string.Empty, null);
        return true;
    }
}
