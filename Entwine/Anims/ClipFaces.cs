using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace Entwine.Anims;

/// <summary> A face an animation asks for: from when to when, in its own seconds, and which of the game's faces ("smile"). </summary>
internal readonly record struct FaceCue(float At, float Until, string Name);

/// <summary> The same by the name its movement has in a file ("cfxf_smile"): a face, or what the lips do ("cfxl_..."), which goes on top of one.
/// <paramref name="Start"/>: how far into its own movement it begins, in seconds. </summary>
internal readonly record struct FacePlay(float At, float Until, float Start, string Name)
{
    public bool Lips => Name.StartsWith("cfxl_", StringComparison.Ordinal);
}

/// <summary> All the faces an animation file asks for, and the file of a mod that most of them are in, by its place behind "animation/f0002/"; empty for none. </summary>
internal sealed record FaceAsk(string Library, IReadOnlyList<FacePlay> Plays);

/// <summary> The faces an animation file asks for. They are not in its movement: the timeline behind it names one of the game's own ("cfxf_smile"), as the game's own emotes do. </summary>
internal static class ClipFaces
{
    /// <summary> Timelines count in thirtieths of a second. </summary>
    private const float PerSecond = 30f;

    /// <summary> No emote changes its face more often than this. </summary>
    private const int MostCues = 64;

    private const int Head = 12, PartHead = 8, FaceSize = 40, StartAt = 24, NameAt = 32, MostText = 96;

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

    /// <summary> The faces in the timeline of one of a file's movements, in the order they come. Whatever does not add up is no face: a file without one plays as well.
    /// <paramref name="ends"/>: when the movement is over, in seconds, and with it the faces that have no end of their own. </summary>
    public static IReadOnlyList<FaceCue> Read(ReadOnlySpan<byte> file, Range timelines, int entry, float ends = float.MaxValue)
    {
        List<FaceCue>? cues = null;
        var timeline = Timeline(file, timelines, entry);
        for (var at = First; Part(timeline, ref at, out var part);)
        {
            if (part.Length < FaceSize || !part[..4].SequenceEqual("C010"u8) || NameOf(timeline, at - part.Length) is not { } name || (cues ??= []).Count >= MostCues)
                continue;

            if (When(part, ends, out var from, out var until))
                cues.Add(new FaceCue(from, until, name));
        }

        cues?.Sort(static (a, b) => a.At.CompareTo(b.At));
        return cues ?? (IReadOnlyList<FaceCue>)[];
    }

    /// <summary> From when to when a face is asked for. One that lasts -1 stays until the movement is over, its last moment too. </summary>
    private static bool When(ReadOnlySpan<byte> part, float ends, out float from, out float until)
    {
        from = BinaryPrimitives.ReadInt16LittleEndian(part[10..]) / PerSecond;
        var lasts = BinaryPrimitives.ReadInt32LittleEndian(part[12..]);

        // One frame past the end: who waits at the end of the movement is at that very moment, and a pose of one frame is all at 0.
        var last = ends + 1f / PerSecond;
        until = lasts == -1 ? last : MathF.Min(from + lasts / PerSecond, last);
        return from >= 0f && (from < ends || from == 0f) && lasts is > 0 or -1 && until > from;
    }

    /// <summary> The same faces and what the lips do, each by its own name, with the file they are in. Null for a movement without any. </summary>
    public static FaceAsk? Ask(ReadOnlySpan<byte> file, Range timelines, int entry, float ends = float.MaxValue)
    {
        var (plays, library) = (new List<FacePlay>(), string.Empty);
        var timeline = Timeline(file, timelines, entry);
        for (var at = First; Part(timeline, ref at, out var part);)
        {
            var begins = at - part.Length;
            if (part.Length >= PartHead + 4 && part[..4].SequenceEqual("TMPP"u8))
                library = Text(timeline, begins, PartHead)?.ToLowerInvariant() ?? string.Empty;
            if (part.Length < FaceSize || !part[..4].SequenceEqual("C010"u8) || plays.Count >= MostCues || Text(timeline, begins, NameAt) is not { Length: > 5 } name
                || !name.StartsWith("cfxf_", StringComparison.Ordinal) && !name.StartsWith("cfxl_", StringComparison.Ordinal) || !When(part, ends, out var from, out var until))
                continue;

            var start = BinaryPrimitives.ReadSingleLittleEndian(part[StartAt..]) / PerSecond;
            plays.Add(new FacePlay(from, until, start is >= 0f and < ClipFile.LongestSeconds ? start : 0f, name));
        }

        plays.Sort(static (a, b) => a.At.CompareTo(b.At));
        return plays.Count > 0 ? new FaceAsk(library, plays) : null;
    }

    /// <summary> A word a part points at, counted from behind its head; null for one that could be no name of a file or of a movement. </summary>
    private static string? Text(ReadOnlySpan<byte> timeline, int part, int pointer)
    {
        var at = (long)part + PartHead + BinaryPrimitives.ReadInt32LittleEndian(timeline[(part + pointer)..]);
        if (at < Head || at >= timeline.Length)
            return null;

        var text = timeline[(int)at..];
        var end = text[..Math.Min(text.Length, MostText)].IndexOf((byte)0);
        if (end < 1)
            return null;
        foreach (var letter in text[..end])
        {
            if (!char.IsAsciiLetterOrDigit((char)letter) && letter is not ((byte)'_' or (byte)'-' or (byte)'/'))
                return null;
        }

        return System.Text.Encoding.ASCII.GetString(text[..end]);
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
        if (Text(timeline, part, NameAt) is not { Length: >= 4 and < 48 } text)
            return null;

        var skip = text.StartsWith("cfxf_", StringComparison.Ordinal) ? 5 : text.StartsWith("xf_", StringComparison.Ordinal) ? 3 : 0;
        if (skip == 0 || text.Length == skip)
            return null;
        foreach (var letter in text)
        {
            if (!char.IsAsciiLetterLower(letter) && !char.IsAsciiDigit(letter) && letter != '_')
                return null;
        }

        return string.Intern(text[skip..]);
    }
}
