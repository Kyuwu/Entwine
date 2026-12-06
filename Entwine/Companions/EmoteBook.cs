using System;
using System.Collections.Generic;
using Entwine.Deform;

namespace Entwine.Companions;

/// <summary> One animation (ActionTimeline row) of an emote, as far as playing it goes. </summary>
internal readonly record struct EmoteAnimation(ushort Id, string Key, bool Pause);

/// <summary>
/// One row of the game's Emote sheet, as far as a companion playing it goes: its name, whether players have a
/// command for it, its emote mode, and its animations in the sheet's own order (the first is the emote itself, the
/// second what leads into a looping one, the rest are for sitting, riding and the like).
/// </summary>
internal readonly record struct EmoteEntry(uint Id, string Name, bool HasCommand, uint Mode, EmoteAnimation[] Animations);

/// <summary> An emote a companion can play: the animation that is the emote, the one that leads into it if any, and whether it loops. </summary>
internal readonly record struct EmoteChoice(uint Id, string Name, ushort Main, ushort Intro, bool Loops);

/// <summary>
/// The emotes a companion can play, by name for the picker and by animation for copying what the user's own
/// character does. Made once from the Emote sheet; knows nothing about the game itself, so the offline checks run it.
/// </summary>
internal sealed class EmoteBook
{
    private readonly Dictionary<uint, EmoteChoice> byId = new();
    private readonly Dictionary<ushort, EmoteChoice> byAnimation = new();

    /// <summary> Every emote players have a command for, by name. </summary>
    public IReadOnlyList<EmoteChoice> Choices { get; }

    private EmoteBook(List<EmoteChoice> choices)
    {
        Choices = choices;
    }

    public static EmoteBook Empty { get; } = new([]);

    /// <summary>
    /// Sorts the sheet out. Only emotes players can use themselves, with a name and an animation, are kept. One
    /// loops by the same signs <see cref="EmoteSorter"/> goes by: an emote mode, an animation that holds its last
    /// frame or is named as a loop, or one of the few that loop with nothing in the sheets to say so.
    /// </summary>
    public static EmoteBook Build(IEnumerable<EmoteEntry> rows)
    {
        var choices = new List<EmoteChoice>();
        var all = new List<(EmoteChoice Choice, EmoteAnimation[] Animations)>();
        foreach (var row in rows)
        {
            if (!row.HasCommand || string.IsNullOrWhiteSpace(row.Name) || row.Animations == null || row.Animations.Length == 0)
                continue;

            var main = row.Animations[0];
            if (main.Id == 0 || main.Key == null || main.Key.StartsWith("facial/", StringComparison.Ordinal))
                continue;

            var loops = row.Mode != 0 || main.Pause || main.Key.EndsWith("_loop", StringComparison.Ordinal)
                        || Array.IndexOf(EmoteSorter.LoopsUnmarked, main.Key) >= 0;
            var intro = loops && row.Animations.Length > 1 ? row.Animations[1].Id : (ushort)0;
            var choice = new EmoteChoice(row.Id, row.Name.Trim(), main.Id, intro, loops);
            choices.Add(choice);
            all.Add((choice, row.Animations));
        }

        choices.Sort(static (a, b) =>
        {
            var byName = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            return byName != 0 ? byName : a.Id.CompareTo(b.Id);
        });

        var book = new EmoteBook(choices);
        foreach (var (choice, animations) in all)
        {
            book.byId.TryAdd(choice.Id, choice);

            // The emote's own animation first, so that where two emotes share one, the one it is the heart of wins.
            book.byAnimation.TryAdd(choice.Main, choice);
        }

        foreach (var (choice, animations) in all)
        {
            foreach (var animation in animations)
            {
                if (animation.Id != 0 && animation.Key != null && !animation.Key.StartsWith("facial/", StringComparison.Ordinal))
                    book.byAnimation.TryAdd(animation.Id, choice);
            }
        }

        return book;
    }

    public bool TryGet(uint id, out EmoteChoice choice) => byId.TryGetValue(id, out choice);

    /// <summary> The emote an animation belongs to: what a character plays, read from its animation slots. </summary>
    public bool ByAnimation(ushort animation, out EmoteChoice choice) => byAnimation.TryGetValue(animation, out choice);
}

/// <summary>
/// Follows what the user's own character plays, for a companion that does what the user does: says once when an
/// emote begins, and once when a looping one is over. An emote that is over by itself needs no end.
/// </summary>
internal sealed class EmoteMirror
{
    // The looping emote being copied, and the one that is over by itself that shows on top of it or alone; 0 for none.
    private uint loop;
    private uint once;

    /// <summary> What to do this frame, given the emote the user's character shows (see <see cref="EmoteSorter.Read"/>). </summary>
    /// <param name="play"> Set to the emote to start, when one began. </param>
    /// <returns> True when the companion's looping emote is to stop. </returns>
    public bool Step(EmoteBook book, EmoteSeen seen, out EmoteChoice? play)
    {
        play = null;
        if (seen.Kind == EmoteKind.None || !book.ByAnimation(seen.Timeline, out var choice))
        {
            // Nothing shows, or something no companion can play: a loop that was copied is over.
            var stop = loop != 0;
            loop = once = 0;
            return stop;
        }

        if (choice.Loops)
        {
            // The lead-in and the loop of one emote are one emote; back in the loop after a wave, nothing begins anew.
            once = 0;
            if (choice.Id == loop)
                return false;

            loop = choice.Id;
            play = choice;
            return false;
        }

        // One that is over by itself, alone or on top of a loop, which goes on underneath.
        if (choice.Id == once)
            return false;

        once = choice.Id;
        play = choice;
        return false;
    }

    public void Reset() => loop = once = 0;
}
