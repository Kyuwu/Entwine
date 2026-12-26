using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace Entwine.Anims;

/// <summary> A face an animation asks for: from when to when, in its own seconds, and which of the game's faces ("smile"). </summary>
internal readonly record struct FaceCue(float At, float Until, string Name);

/// <summary> The faces an animation file asks for. They are not in its movement: the timeline behind it names one of the game's own ("cfxf_smile"), as the game's own emotes do. </summary>
internal static class ClipFaces
{
    /// <summary> Timelines count in thirtieths of a second. </summary>
    private const float PerSecond = 30f;

    /// <summary> No emote changes its face more often than this. </summary>
    private const int MostCues = 64;

    private const int Head = 12, PartHead = 8, FaceSize = 40, NameAt = 32;

    /// <summary> Where the first part of a timeline is. </summary>
    public const int First = Head;

    /// <summary> The timeline of one of a file's movements, by its place in the file; empty where that does not add up. </summary>
    public static ReadOnlySpan<byte> Timeline(ReadOnlySpan<byte> file, Range timelines, int entry)
    {
        var all = file[timelines];
        for (var i = 0; i < entry; i++)
        {
            if (!Starts(all, out var skip))
                return default;
            all = all[skip..];
        }

        return Starts(all, out var size) ? all[..size] : default;
    }

    /// <summary> The part of a timeline at this place, which goes on to the next one; false after the last. The names come behind the parts, and are no part by their first letters. </summary>
    public static bool Part(ReadOnlySpan<byte> timeline, ref int at, out ReadOnlySpan<byte> part)
    {
        part = default;
        if (at + PartHead > timeline.Length || timeline[at] is not ((byte)'T' or (byte)'C'))
            return false;
        var size = BinaryPrimitives.ReadInt32LittleEndian(timeline[(at + 4)..]);
        if (size < PartHead || size > timeline.Length - at)
            return false;
        part = timeline.Slice(at, size);
        at += size;
        return true;
    }

    /// <summary> The faces in the timeline of one of a file's movements, in the order they come. Whatever does not add up is no face: a file without one plays as well. </summary>
    public static IReadOnlyList<FaceCue> Read(ReadOnlySpan<byte> file, Range timelines, int entry)
    {
        List<FaceCue>? cues = null;
        var timeline = Timeline(file, timelines, entry);
        for (var at = First; Part(timeline, ref at, out var part);)
        {
            if (part.Length < FaceSize || !part[..4].SequenceEqual("C010"u8) || NameOf(timeline, at - part.Length) is not { } name || (cues ??= []).Count >= MostCues)
                continue;

            var from = BinaryPrimitives.ReadInt16LittleEndian(part[10..]) / PerSecond;
            var lasts = BinaryPrimitives.ReadInt32LittleEndian(part[12..]) / PerSecond;
            if (from >= 0f && lasts > 0f)
                cues.Add(new FaceCue(from, from + lasts, name));
        }

        cues?.Sort(static (a, b) => a.At.CompareTo(b.At));
        return cues ?? (IReadOnlyList<FaceCue>)[];
    }

    /// <summary> The face at this moment, the one that began last; empty for none. </summary>
    public static string At(IReadOnlyList<FaceCue> cues, float time)
    {
        for (var i = cues.Count - 1; i >= 0; i--)
        {
            if (time >= cues[i].At && time < cues[i].Until)
                return cues[i].Name;
        }

        return string.Empty;
    }

    /// <summary> A timeline begins here, and how long it is. </summary>
    private static bool Starts(ReadOnlySpan<byte> bytes, out int size)
    {
        size = 0;
        if (bytes.Length < Head || !bytes[..4].SequenceEqual("TMLB"u8))
            return false;
        size = BinaryPrimitives.ReadInt32LittleEndian(bytes[4..]);
        return size >= Head && size <= bytes.Length;
    }

    /// <summary> The game's name of a face, without what every one of them begins with; null for the movement of a body, which is asked for in the same way. </summary>
    private static string? NameOf(ReadOnlySpan<byte> timeline, int part)
    {
        var at = (long)part + PartHead + BinaryPrimitives.ReadInt32LittleEndian(timeline[(part + NameAt)..]);
        if (at < Head || at >= timeline.Length)
            return null;

        var text = timeline[(int)at..];
        var end = text[..Math.Min(text.Length, 48)].IndexOf((byte)0);
        if (end < 4)
            return null;

        text = text[..end];
        var skip = text.StartsWith("cfxf_"u8) ? 5 : text.StartsWith("xf_"u8) ? 3 : 0;
        if (skip == 0 || end == skip)
            return null;
        foreach (var letter in text)
        {
            if (letter is not ((>= (byte)'a' and <= (byte)'z') or (>= (byte)'0' and <= (byte)'9') or (byte)'_'))
                return null;
        }

        return string.Intern(System.Text.Encoding.ASCII.GetString(text[skip..]));
    }
}
