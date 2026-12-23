using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Entwine;

/// <summary> A titled group of changes within one version. </summary>
internal sealed class ChangelogSection
{
    public string Title { get; set; } = string.Empty;

    /// <summary> Only for adult content: hidden while it is off. </summary>
    public bool Adult { get; set; }

    /// <summary> A small picture of what is new, shown under the title: the name of a file in Entwine/Pictures, without its ending; empty for none. </summary>
    public string? Picture { get; set; }

    public List<string> Items { get; set; } = [];
}

/// <summary> What one released version brought: either sections of short points, or one message. </summary>
internal sealed class ChangelogVersion
{
    /// <summary> The version as the plugin carries it, such as "0.13.0.0". </summary>
    public string Number { get; set; } = string.Empty;

    /// <summary> The day it came out, as it is shown: "December 6th 2026". </summary>
    public string Date { get; set; } = string.Empty;

    /// <summary> A few words that sum it up, short enough for one line beside the number and the date. </summary>
    public string Tagline { get; set; } = string.Empty;

    /// <summary> The tagline with nothing for adults in it, shown while adult content is off; empty when the tagline is fine as it is. </summary>
    public string? SafeTagline { get; set; }

    /// <summary> For a small release: one paragraph instead of sections. </summary>
    public string? Message { get; set; }

    public List<ChangelogSection>? Sections { get; set; }

    /// <summary> The tagline to show, with or without adult content. </summary>
    public string TaglineFor(bool adult) => adult || string.IsNullOrWhiteSpace(SafeTagline) ? Tagline : SafeTagline;

    /// <summary> True when something of it shows while adult content is off: a message, or a section not marked adult. </summary>
    public bool ShowsWithoutAdult()
    {
        if (!string.IsNullOrWhiteSpace(Message))
            return true;

        foreach (var section in Sections ?? [])
        {
            if (!section.Adult && section.Items.Count > 0)
                return true;
        }

        return false;
    }

    /// <summary> How many points are hidden while adult content is off: those in adult sections. </summary>
    public int AdultCount()
    {
        if (Sections == null)
            return 0;

        var count = 0;
        foreach (var section in Sections)
        {
            if (section.Adult)
                count += section.Items.Count;
        }

        return count;
    }
}

/// <summary> What is new in each version of Entwine, for the "What's new" window. </summary>
internal static class Changelog
{
    /// <summary> The name the file has inside the plugin. </summary>
    public const string Resource = "Entwine.changelog.json";

    /// <summary> How many pixels of a picture go into one of the window's own at its usual size: they are made this much larger, to stay sharp on a scaled up screen. </summary>
    public const float PictureDensity = 1.5f;

    private static readonly Dictionary<string, (int Width, int Height)?> pictureSizes = new(StringComparer.Ordinal);

    /// <summary> The name a picture has inside the plugin. </summary>
    public static string PictureResource(string name) => $"Entwine.Pictures.{name}.png";

    /// <summary> How large a picture is, read from the start of its file alone, so the window knows its room before it is loaded; null where there is no such picture. </summary>
    public static (int Width, int Height)? PictureSize(string? name)
    {
        if (string.IsNullOrEmpty(name))
            return null;
        if (pictureSizes.TryGetValue(name, out var known))
            return known;

        (int, int)? size = null;
        try
        {
            using var stream = typeof(Changelog).Assembly.GetManifestResourceStream(PictureResource(name));
            // A PNG: eight bytes of its own, then the header with the width and the height, the highest byte first.
            Span<byte> start = stackalloc byte[24];
            if (stream != null && stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false) == start.Length && start[1] == 'P' && start[2] == 'N' && start[3] == 'G')
            {
                var (width, height) = (BinaryPrimitives.ReadInt32BigEndian(start[16..]), BinaryPrimitives.ReadInt32BigEndian(start[20..]));
                if (width is > 0 and <= 4096 && height is > 0 and <= 4096)
                    size = (width, height);
            }
        }
        catch (Exception)
        {
            // Then the notes go without it.
        }

        return pictureSizes[name] = size;
    }

    private sealed class ChangelogFile
    {
        public List<ChangelogVersion>? Versions { get; set; }
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static IReadOnlyList<ChangelogVersion>? versions;

    /// <summary> The version that is running, as "0.13.0.0". </summary>
    public static string Running { get; set; } = typeof(Changelog).Assembly.GetName().Version?.ToString() ?? string.Empty;

    /// <summary> Every released version, the newest first. </summary>
    public static IReadOnlyList<ChangelogVersion> Versions => versions ??= Load();

    /// <summary> Why <see cref="Versions"/> is empty, when it is; null when the file was read. </summary>
    public static string? Problem { get; private set; }

    private static IReadOnlyList<ChangelogVersion> Load()
    {
        try
        {
            using var stream = typeof(Changelog).Assembly.GetManifestResourceStream(Resource);
            if (stream == null)
            {
                Problem = "the list of changes is not in the plugin";
                return [];
            }

            using var reader = new StreamReader(stream, Encoding.UTF8);
            return Parse(reader.ReadToEnd());
        }
        catch (Exception e)
        {
            Problem = e.Message;
            return [];
        }
    }

    /// <summary> Reads the file's text. </summary>
    public static List<ChangelogVersion> Parse(string json)
    {
        var read = JsonSerializer.Deserialize<ChangelogFile>(json, Options)?.Versions ?? [];
        read.RemoveAll(version => version == null || string.IsNullOrWhiteSpace(version.Number));
        foreach (var version in read)
        {
            version.Sections ??= [];
            version.Sections.RemoveAll(section => section == null);
            foreach (var section in version.Sections)
                section.Items ??= [];
        }

        return read;
    }

    /// <summary> A version number as something that can be compared; false for anything that is not one. </summary>
    public static bool TryNumber(string? text, out Version number)
    {
        if (Version.TryParse(text, out var parsed))
        {
            number = parsed;
            return true;
        }

        number = new Version(0, 0);
        return false;
    }

    /// <summary> True when the first version came after the second. </summary>
    public static bool IsNewer(string? number, string? than)
        => TryNumber(number, out var a) && TryNumber(than, out var b) && a > b;

    /// <summary> How many of the versions, counted from the newest, the user has not seen yet. </summary>
    public static int Unseen(IReadOnlyList<ChangelogVersion> all, string? lastSeen)
    {
        if (all.Count == 0)
            return 0;

        if (!TryNumber(lastSeen, out _))
            return 1;

        var count = 0;
        foreach (var version in all)
        {
            if (IsNewer(version.Number, lastSeen))
                count++;
        }

        return count;
    }

    /// <summary> True when the What's new window should open by itself: this version is newer than the last one looked at.
    /// Without adult content, only versions with something to show count. </summary>
    public static bool Due(IReadOnlyList<ChangelogVersion> all, string? lastSeen, string? running, bool adult)
    {
        if (!TryNumber(running, out _))
            return false;

        if (TryNumber(lastSeen, out _) && !IsNewer(running, lastSeen))
            return false;

        if (adult)
            return Unseen(all, lastSeen) > 0;

        if (all.Count == 0)
            return false;

        if (!TryNumber(lastSeen, out _))
            return all[0].ShowsWithoutAdult();

        foreach (var version in all)
        {
            if (IsNewer(version.Number, lastSeen) && version.ShowsWithoutAdult())
                return true;
        }

        return false;
    }
}
