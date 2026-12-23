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

/// <summary> Which animations (ActionTimeline rows) belong to an emote that is over by itself, and which to one that loops; and which of the two a character's animation slots show. </summary>
internal sealed class EmoteSorter
{
    /// <summary> Emotes that loop with nothing in the sheets to say so: their animation looks just like a pet's there, yet the game plays it until the character moves. </summary>
    public static readonly string[] LoopsUnmarked = ["emote/dance", "emote/doze"];

    public readonly FrozenDictionary<ushort, string> Once, Loops;

    /// <summary> The keys of the faces of /shuteyes and /straightface: names of files, the same in every language. </summary>
    public const string ShutEyesKey = "facial/pose/bow", StraightFaceKey = "facial/pose/base";

    /// <summary> The animations of those two faces (see <see cref="ShutEyesFace"/>), 0 where the sheet has none. </summary>
    public ushort ShutEyesTimeline { get; private init; }
    public ushort StraightFaceTimeline { get; private init; }

    private EmoteSorter(FrozenDictionary<ushort, string> once, FrozenDictionary<ushort, string> loops)
    {
        Once = once;
        Loops = loops;
    }

    /// <summary> Sorts every animation an emote plays into "over by itself" and "loops". </summary>
    public static EmoteSorter Sort(IEnumerable<EmoteRow> rows)
    {
        var once = new Dictionary<ushort, string>();
        var loops = new Dictionary<ushort, string>();
        ushort shut = 0, plain = 0;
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
                // The faces of /shuteyes and /straightface, by the name of their file, which no language changes.
                if (shut == 0 && key == ShutEyesKey)
                    shut = id;
                else if (plain == 0 && key == StraightFaceKey)
                    plain = id;

                if (id == 0 || key.StartsWith("facial/", StringComparison.Ordinal))
                    continue;

                (looping ? loops : once).TryAdd(id, name);
            }
        }

        foreach (var id in loops.Keys)
            once.Remove(id);

        return new EmoteSorter(once.ToFrozenDictionary(), loops.ToFrozenDictionary()) { ShutEyesTimeline = shut, StraightFaceTimeline = plain };
    }

    /// <summary> The emote a character's animation slots show: one that is over by itself before a loop, as with a pet while seated; otherwise a loop; otherwise none. </summary>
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

/// <summary> A looping emote or pose as a character keeps it, through the moments its animation slots stop showing it. </summary>
internal sealed class LoopHold
{
    /// <summary> How long a loop may not show before it counts as over, in seconds. </summary>
    public const float HoldSeconds = 0.75f;

    private EmoteSeen held;
    private float missing;

    /// <summary> What the character plays this frame, as far as anything that copies it goes. </summary>
    public EmoteSeen Step(EmoteSeen seen, float dt)
    {
        if (seen.Kind == EmoteKind.Loop)
        {
            held = seen;
            missing = 0f;
            return seen;
        }

        if (held.Kind != EmoteKind.Loop || seen.Kind == EmoteKind.Once)
            return seen;

        missing += float.IsFinite(dt) ? MathF.Max(dt, 0f) : 0f;
        if (missing >= HoldSeconds)
        {
            held = default;
            return seen;
        }

        return held;
    }

    public void Reset()
    {
        held = default;
        missing = 0f;
    }
}
