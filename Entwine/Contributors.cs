using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Entwine;

/// <summary> Someone whose work is in Entwine, as the "What's new" window thanks them. </summary>
internal sealed class Contributor
{
    public string Name { get; set; } = string.Empty;

    /// <summary> What of theirs is used, in a few words. </summary>
    public string For { get; set; } = string.Empty;

    /// <summary> Where to find them; empty for none. Only https links are kept. </summary>
    public string Link { get; set; } = string.Empty;
}

/// <summary> Contributors of one kind, such as sounds. </summary>
internal sealed class ContributorGroup
{
    public string Title { get; set; } = string.Empty;
    public List<Contributor> People { get; set; } = [];
}

/// <summary> The people whose work is in Entwine, for the Contributors tab of the "What's new" window. </summary>
internal static class Contributors
{
    /// <summary> The name the file has inside the plugin. </summary>
    public const string Resource = "Entwine.contributors.json";

    private sealed class ContributorFile
    {
        public List<ContributorGroup>? Groups { get; set; }
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static IReadOnlyList<ContributorGroup>? groups;

    /// <summary> Every group that has someone in it. </summary>
    public static IReadOnlyList<ContributorGroup> Groups => groups ??= Load();

    private static IReadOnlyList<ContributorGroup> Load()
    {
        try
        {
            using var stream = typeof(Contributors).Assembly.GetManifestResourceStream(Resource);
            if (stream == null)
                return [];

            using var reader = new StreamReader(stream, Encoding.UTF8);
            return Parse(reader.ReadToEnd());
        }
        catch (Exception)
        {
            return [];
        }
    }

    /// <summary> Reads the file's text: groups without a title or without people are left out, and so is a link that is not https. </summary>
    public static List<ContributorGroup> Parse(string json)
    {
        var read = JsonSerializer.Deserialize<ContributorFile>(json, Options)?.Groups ?? [];
        read.RemoveAll(group => group == null || string.IsNullOrWhiteSpace(group.Title));
        foreach (var group in read)
        {
            group.People ??= [];
            group.People.RemoveAll(person => person == null || string.IsNullOrWhiteSpace(person.Name));
            foreach (var person in group.People)
            {
                person.For ??= string.Empty;
                person.Link = SafeLink(person.Link);
            }
        }

        read.RemoveAll(group => group.People.Count == 0);
        return read;
    }

    /// <summary> A link as it may be opened: an https address, or nothing. </summary>
    public static string SafeLink(string? link)
        => Uri.TryCreate(link?.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri.AbsoluteUri : string.Empty;
}
