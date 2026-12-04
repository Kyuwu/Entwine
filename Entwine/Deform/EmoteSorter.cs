using System;
using System.Collections.Frozen;
using System.Collections.Generic;

namespace Entwine.Deform;

/// <summary> What a character's animation shows of emotes this frame. </summary>
internal enum EmoteKind
{
    /// <summary> No emote, or nothing could be read. </summary>
    None,

    /// <summary> An emote that is over by itself: a pet, a wave, a cheer. </summary>
    Once,

    /// <summary> One that loops until the character moves: a dance, sitting, a changed pose. </summary>
    Loop,
}

/// <summary> An emote seen on a character: what kind, its name, and the animation (ActionTimeline row) that showed it, in which slot. </summary>
internal readonly record struct EmoteSeen(EmoteKind Kind, string Name, ushort Timeline, int Slot);

/// <summary> One row of the game's Emote sheet, as far as sorting it goes: its name, its emote mode, and the animations it plays. </summary>
internal readonly record struct EmoteRow(uint Id, string Name, uint Mode, (ushort Id, string Key, bool Pause)[] Animations);

/// <summary>
/// Which animations (ActionTimeline rows) belong to an emote that is over by itself, and which to one that loops; and
/// which of the two a character's animation slots show. Knows nothing about the game itself, so the offline checks run
/// it as it is; <see cref="EmoteWatch"/> hands it the sheet and the slots.
/// </summary>
internal sealed class EmoteSorter
{
    /// <summary>
    /// Emotes that loop with nothing in the sheets to say so: their animation looks just like a pet's there, yet the
    /// game plays it until the character moves.
    /// </summary>
    public static readonly string[] LoopsUnmarked = ["emote/dance", "emote/doze"];

    public readonly FrozenDictionary<ushort, string> Once, Loops;

    private EmoteSorter(FrozenDictionary<ushort, string> once, FrozenDictionary<ushort, string> loops)
    {
        Once = once;
        Loops = loops;
    }

    /// <summary>
    /// Sorts every animation an emote plays into "over by itself" and "loops". An emote loops when it has an emote mode
    /// (sitting, the bought dances and the other loops all have one), when one of its animations is marked to hold its
    /// last frame (Pause, which every looping animation has) or is named as a loop, or when it is one of
    /// <see cref="LoopsUnmarked"/>. Faces (facial/...) are no emote here: they leave the arms alone. An animation that
    /// both kinds of emote share counts as a loop, so a loop never makes hands let go.
    /// </summary>
    public static EmoteSorter Sort(IEnumerable<EmoteRow> rows)
    {
        var once = new Dictionary<ushort, string>();
        var loops = new Dictionary<ushort, string>();
        foreach (var row in rows)
        {
            if (row.Animations.Length == 0)
                continue;

            var looping = row.Mode != 0;
            foreach (var (_, key, pause) in row.Animations)
                looping |= pause || key.EndsWith("_loop", StringComparison.Ordinal) || Array.IndexOf(LoopsUnmarked, key) >= 0;

            var name = row.Name.Length > 0 ? row.Name : $"emote #{row.Id}";
            foreach (var (id, key, _) in row.Animations)
            {
                if (id == 0 || key.StartsWith("facial/", StringComparison.Ordinal))
                    continue;

                (looping ? loops : once).TryAdd(id, name);
            }
        }

        foreach (var id in loops.Keys)
            once.Remove(id);

        return new EmoteSorter(once.ToFrozenDictionary(), loops.ToFrozenDictionary());
    }

    /// <summary>
    /// The emote a character's animation slots show: one that is over by itself before a loop, as with a pet while
    /// seated; otherwise a loop; otherwise none.
    /// </summary>
    public EmoteSeen Read(ReadOnlySpan<ushort> slots)
    {
        var loop = default(EmoteSeen);
        for (var slot = 0; slot < slots.Length; slot++)
        {
            var id = slots[slot];
            if (id == 0)
                continue;

            if (Once.TryGetValue(id, out var name))
                return new EmoteSeen(EmoteKind.Once, name, id, slot);

            if (loop.Kind == EmoteKind.None && Loops.TryGetValue(id, out name))
                loop = new EmoteSeen(EmoteKind.Loop, name, id, slot);
        }

        return loop;
    }
}
