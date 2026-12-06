using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Entwine;

/// <summary> A titled group of changes within one version. </summary>
internal sealed class ChangelogSection
{
    public string Title { get; set; } = string.Empty;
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

    /// <summary> For a small release: one paragraph instead of sections. </summary>
    public string? Message { get; set; }

    public List<ChangelogSection>? Sections { get; set; }
}

/// <summary>
/// What is new in each version of Entwine, for the "What's new" window. The words live in changelog.json, which is
/// built into the plugin: every release adds its entry at the top of that file, and a test fails when the newest
/// entry is not the version being built.
/// </summary>
internal static class Changelog
{
    /// <summary> The name the file has inside the plugin. </summary>
    public const string Resource = "Entwine.changelog.json";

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

    /// <summary>
    /// The version that is running, as "0.13.0.0". Read from the plugin itself; the preview, which is not the plugin,
    /// says which version its pictures are of.
    /// </summary>
    public static string Running { get; set; } = typeof(Changelog).Assembly.GetName().Version?.ToString() ?? string.Empty;

    /// <summary> Every released version, the newest first. Empty when the file is missing or cannot be read. </summary>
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
            // What is new is never worth a plugin that does not load.
            Problem = e.Message;
            return [];
        }
    }

    /// <summary> Reads the file's text. Entries without a number are left out; nothing else is judged here. </summary>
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

    /// <summary> True when the first version came after the second. False when either is not a version number. </summary>
    public static bool IsNewer(string? number, string? than)
        => TryNumber(number, out var a) && TryNumber(than, out var b) && a > b;

    /// <summary>
    /// How many of the versions, counted from the newest, the user has not seen yet. Somebody whose last seen
    /// version is not known (they used Entwine before it kept track) has not seen the newest one, and that is all
    /// that can be said.
    /// </summary>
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

    /// <summary>
    /// True when the window has something to show by itself: the plugin running now is newer than the one whose
    /// changes the user last looked at, and at least one version in the list is new to them.
    /// </summary>
    public static bool Due(IReadOnlyList<ChangelogVersion> all, string? lastSeen, string? running)
    {
        if (!TryNumber(running, out _))
            return false;

        if (TryNumber(lastSeen, out _) && !IsNewer(running, lastSeen))
            return false;

        return Unseen(all, lastSeen) > 0;
    }
}
