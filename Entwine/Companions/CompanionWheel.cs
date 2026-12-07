using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Companions;

/// <summary> What a slice of the emote wheel does. </summary>
internal enum WheelAction
{
    /// <summary> It comes to the user, getting up first if it sits. </summary>
    Come,

    /// <summary> It stays where it is. </summary>
    Stay,

    /// <summary> It plays an emote or a pose. </summary>
    Emote,
}

/// <summary> One slice of the emote wheel. </summary>
internal readonly record struct WheelEntry(WheelAction Action, string Label, EmoteChoice Emote = default);

/// <summary>
/// The emote wheel: a ring of slices round the mouse for one companion, "Come" and "Stay" first, then its pinned
/// emotes and poses (ready-made ones until the user pins any). Which slice the mouse points at goes by the angle
/// from the middle, so a flick toward one picks it. Knows nothing of the game or of drawing, so the offline checks
/// run it; the window is Windows.EmoteWheel.
/// </summary>
internal static class CompanionWheel
{
    /// <summary> As many emotes and poses as one companion's wheel holds, besides Come and Stay. </summary>
    public const int MostPinned = 8;

    /// <summary> The keys that can open the wheel, in the order the settings keep them by. </summary>
    public static readonly string[] KeyNames = ["No key", "Alt+Q", "Alt+E", "Ctrl+Q", "Ctrl+E", "Mouse 4", "Mouse 5"];

    /// <summary> The ready-made emotes, by their names in the game, after the ready-made poses. </summary>
    private static readonly string[] ReadyEmotes = ["Wave", "Dance", "Cheer"];

    /// <summary> A saved list made sensible: no zeros, nothing twice, no more than fits. Null stays null (the ready-made ones). </summary>
    public static List<uint>? Tidy(List<uint>? pinned)
    {
        if (pinned == null)
            return null;

        var kept = new List<uint>();
        foreach (var id in pinned)
        {
            if (id != 0 && !kept.Contains(id) && kept.Count < MostPinned)
                kept.Add(id);
        }

        return kept;
    }

    /// <summary> The ready-made emotes and poses, as far as the game has them: stand, sit on the ground, doze, then wave, dance and cheer. </summary>
    public static List<uint> Defaults(EmoteBook book)
    {
        var ids = new List<uint>();
        foreach (var kind in (ReadOnlySpan<PoseKind>)[PoseKind.Stand, PoseKind.Ground, PoseKind.Sleep])
        {
            foreach (var group in book.Poses)
            {
                if (group.Kind == kind && group.Poses.Count > 0)
                    ids.Add(group.Poses[0].Id);
            }
        }

        foreach (var name in ReadyEmotes)
        {
            foreach (var emote in book.Choices)
            {
                if (string.Equals(emote.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    ids.Add(emote.Id);
                    break;
                }
            }
        }

        return ids;
    }

    /// <summary> What the wheel shows for a companion: Come, Stay, then its emotes and poses that the game has. </summary>
    public static List<WheelEntry> Entries(CompanionConfig config, EmoteBook book)
    {
        var entries = new List<WheelEntry> { new(WheelAction.Come, "Come"), new(WheelAction.Stay, "Stay") };
        foreach (var id in config.Wheel ?? Defaults(book))
        {
            if (book.TryGet(id, out var emote))
                entries.Add(new WheelEntry(WheelAction.Emote, Label(emote), emote));
        }

        return entries;
    }

    /// <summary> True when this emote or pose is on the companion's wheel. </summary>
    public static bool Pinned(CompanionConfig config, EmoteBook book, uint id) => (config.Wheel ?? Defaults(book)).Contains(id);

    /// <summary> Puts an emote on the wheel, or takes it off. False when it could not go on: the wheel is full. </summary>
    public static bool Toggle(CompanionConfig config, EmoteBook book, uint id)
    {
        var list = new List<uint>(config.Wheel ?? Defaults(book));
        if (!list.Remove(id))
        {
            if (list.Count >= MostPinned)
                return false;
            list.Add(id);
        }

        config.Wheel = list;
        return true;
    }

    /// <summary> A short word for a slice: "Ground sit", "Sit 2", "Wave". </summary>
    public static string Label(EmoteChoice emote)
    {
        if (emote.Pose == PoseKind.None)
            return emote.Name;

        var word = emote.Pose switch
        {
            PoseKind.Stand => "Stand",
            PoseKind.Chair => "Sit",
            PoseKind.Ground => "Ground sit",
            _ => "Doze",
        };

        var space = emote.Name.LastIndexOf(' ');
        return space > 0 && int.TryParse(emote.Name.AsSpan(space + 1), out var number) && number > 1 ? $"{word} {number}" : word;
    }

    /// <summary> The angle of the middle of a slice, clockwise from straight up, in radians: the first slice is at the top. </summary>
    public static float AngleOf(int slice, int count) => count <= 0 ? 0f : slice * MathF.Tau / count;

    /// <summary> Where the middle of a slice is, as an offset on screen (y down) at this distance from the middle of the wheel. </summary>
    public static Vector2 OffsetOf(int slice, int count, float radius)
    {
        var angle = AngleOf(slice, count);
        return new Vector2(MathF.Sin(angle), -MathF.Cos(angle)) * radius;
    }

    /// <summary> No slice: the mouse is in the middle of the wheel. </summary>
    public const int Middle = -2;

    /// <summary> No slice: the mouse is far outside the wheel. </summary>
    public const int None = -1;

    /// <summary>
    /// The slice the mouse points at, from its offset to the middle of the wheel on screen (y down): <see cref="Middle"/>
    /// inside <paramref name="inner"/>, the slice by its angle out to twice <paramref name="outer"/> (a flick past the
    /// ring still counts), and <see cref="None"/> beyond.
    /// </summary>
    public static int SliceAt(Vector2 offset, int count, float inner, float outer)
    {
        var distance = offset.Length();
        if (count <= 0 || !float.IsFinite(distance))
            return None;
        if (distance < inner)
            return Middle;
        if (distance > outer * 2f)
            return None;

        var angle = MathF.Atan2(offset.X, -offset.Y);
        if (angle < 0f)
            angle += MathF.Tau;

        var width = MathF.Tau / count;
        return (int)((angle + width * 0.5f) / width) % count;
    }

    /// <summary>
    /// Which companion the wheel is for: the one picked with the eye button, else the one it was last used for if it
    /// is still out, else the first one out. -1 when none is out.
    /// </summary>
    public static int Target(IReadOnlyList<(string Name, bool Picked)> outNow, string? last)
    {
        for (var i = 0; i < outNow.Count; i++)
        {
            if (outNow[i].Picked)
                return i;
        }

        for (var i = 0; i < outNow.Count; i++)
        {
            if (last != null && outNow[i].Name == last)
                return i;
        }

        return outNow.Count > 0 ? 0 : -1;
    }
}
