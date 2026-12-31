using System;

namespace Entwine.Pairing;

/// <summary> How close somebody may get to the user: each step allows what the one before does, and more. </summary>
public enum PairClose
{
    /// <summary> No touch, no hug, no kiss. </summary>
    HandsOff,

    /// <summary> Hugs, and hands on the head, shoulders, arms and back. </summary>
    Friends,

    /// <summary> Everything but what is for adults. </summary>
    Everyday,

    /// <summary> Everything the user has on. </summary>
    All,
}

/// <summary> Which animations of somebody's play with the user, and whether they are asked first. </summary>
public enum PairPlays
{
    Never,
    Ask,

    /// <summary> Everyday ones start by themselves; what is for adults is asked. </summary>
    Everyday,

    Always,
}

/// <summary> How far somebody's cum may go on the user: each step adds to the one before. </summary>
public enum PairCum
{
    Nowhere,
    Body,
    Inside,

    /// <summary> On the face too. </summary>
    Anywhere,
}

/// <summary> What the user picked for one person, or for everyone without choices of their own (<see cref="Identity"/> empty). Kept by name, so it outlives the pair. </summary>
[Serializable]
public class PairRule
{
    /// <summary> Who it is for, written as in <see cref="PairLink.Identity"/>. </summary>
    public string Identity { get; set; } = string.Empty;

    /// <summary> The user's own character it counts for; empty for all of them. </summary>
    public string Mine { get; set; } = string.Empty;

    /// <summary> The choices below are this person's own. Off: they go by those for everyone else, and only the pause is theirs. </summary>
    public bool Own { get; set; }

    public PairClose Close { get; set; } = PairClose.All;

    /// <summary> They can't start an animation with the user. A yes without asking is no part of this: it stands on the pair itself (PairLink.Yes). </summary>
    public bool NoPlays { get; set; }

    public PairCum Cum { get; set; } = PairCum.Anywhere;

    /// <summary> Paused until this moment, in milliseconds since 1970; 0 is not paused, and <see cref="Forever"/> until the user resumes. </summary>
    public long PausedUntil { get; set; }

    public const long Forever = -1;

    internal PairRule Copy() => (PairRule)MemberwiseClone();

    internal bool PausedAt(long now) => PausedUntil == Forever || PausedUntil > now;

    /// <summary> Says nothing that is not so anyway, and need not be kept. </summary>
    internal bool Empty => Identity.Length > 0 ? !Own && PausedUntil == 0 : Close == PairClose.All && !NoPlays && Cum == PairCum.Anywhere;

    /// <summary> Puts right what a file may have wrong; false for one that is of no use. </summary>
    internal bool Sanitize()
    {
        (Identity, Mine) = (Identity ?? string.Empty, Mine ?? string.Empty);

        // What can't be read is taken for the least, never for more than the user picked.
        if (!Enum.IsDefined(Close))
            Close = PairClose.HandsOff;
        if (!Enum.IsDefined(Cum))
            Cum = PairCum.Nowhere;
        if (PausedUntil < Forever)
            PausedUntil = Forever;
        return !Empty;
    }
}
