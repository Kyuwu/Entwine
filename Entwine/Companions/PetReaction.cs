using System;
using System.Collections.Generic;

namespace Entwine.Companions;

/// <summary> What a companion does when somebody pets it. </summary>
public enum CompanionReaction
{
    /// <summary> Nothing of its own. </summary>
    Off,

    /// <summary> Its head leans into the hand. </summary>
    Lean,

    /// <summary> Its head leans into the hand, and now and then it plays a small happy emote after. </summary>
    LeanAndEmote,
}

/// <summary>
/// When a petted companion plays its happy emote: a moment after a pet landed, once the hand is about done, and only
/// now and then (the first pet always, after that one pet in <see cref="OneIn"/>, never twice within
/// <see cref="RestMs"/>). The lean itself is the link engine's (Member.LeansIntoPets). Plain arithmetic on times in
/// milliseconds, with the dice thrown outside, so the offline checks run it.
/// </summary>
internal sealed class PetReaction
{
    /// <summary> How long after a pet landed the emote comes: about when a pet's strokes are over. </summary>
    public const long AfterMs = 1300;

    /// <summary> Never two emotes within this long. </summary>
    public const long RestMs = 10_000;

    /// <summary> After the first, one pet in this many gets an emote. </summary>
    public const int OneIn = 2;

    /// <summary> The emotes it may play, by their names in the game; whichever the game has. Each is over by itself. </summary>
    public static readonly string[] Happy = ["Blush", "Joy", "Beam", "Dote", "Laugh", "Happy"];

    private long dueAt;
    private long lastAt = long.MinValue / 2;
    private bool first = true;

    /// <summary> An emote is waiting to be played. </summary>
    public bool Waiting => dueAt != 0;

    /// <summary> A pet landed on the companion. <paramref name="roll"/> is a throw of the dice, 0 up to <see cref="OneIn"/>. True when an emote will follow. </summary>
    public bool Petted(CompanionReaction choice, long now, int roll)
    {
        if (choice != CompanionReaction.LeanAndEmote || dueAt != 0 || now - lastAt < RestMs)
            return false;

        if (!first && roll % OneIn != 0)
            return false;

        first = false;
        dueAt = now + AfterMs;
        return true;
    }

    /// <summary> True once, when the emote is due. <paramref name="free"/>: it may play one now (not sitting, not in another emote); otherwise it waits a little, then is dropped. </summary>
    public bool Due(long now, bool free)
    {
        if (dueAt == 0 || now < dueAt)
            return false;

        if (!free)
        {
            if (now - dueAt > 2000)
                dueAt = 0;
            return false;
        }

        dueAt = 0;
        lastAt = now;
        return true;
    }

    public void Reset()
    {
        dueAt = 0;
        lastAt = long.MinValue / 2;
        first = true;
    }

    /// <summary> The happy emotes the game has, in the order of <see cref="Happy"/>; only ones that are over by themselves. </summary>
    public static List<EmoteChoice> Choices(EmoteBook book)
    {
        var found = new List<EmoteChoice>();
        foreach (var name in Happy)
        {
            foreach (var emote in book.Choices)
            {
                if (!emote.Loops && string.Equals(emote.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    found.Add(emote);
                    break;
                }
            }
        }

        return found;
    }

    /// <summary> One of them, by a throw of the dice; null when the game has none. </summary>
    public static EmoteChoice? Pick(EmoteBook book, int roll)
    {
        var choices = Choices(book);
        return choices.Count == 0 ? null : choices[(int)((uint)roll % (uint)choices.Count)];
    }
}
