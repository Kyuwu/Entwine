using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Entwine.Tests;

/// <summary>
/// "What's new": the list of versions that is built into the plugin. These checks are what keeps a release from
/// going out without its entry: the newest entry has to be the version the plugin is built as, and every entry has
/// to be whole. And the rules for when the window shows itself, and what it marks as new.
/// </summary>
internal static class ChangelogTests
{
    private static readonly string[] Months =
        ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];

    /// <summary> A tagline has to fit on one line beside the number and the date, with a label after it. </summary>
    private const int LongestTagline = 42;

    public static void Run(T t)
    {
        TheFile(t);
        WhenItShows(t);
    }

    /// <summary> The plugin's version, read from its project file, which is built into the tests as it is. </summary>
    private static string ProjectVersion()
    {
        using var stream = typeof(ChangelogTests).Assembly.GetManifestResourceStream("Entwine.csproj");
        if (stream == null)
            return string.Empty;

        using var reader = new StreamReader(stream);
        var match = Regex.Match(reader.ReadToEnd(), @"<Version>\s*([^<\s]+)\s*</Version>");
        return match.Success ? match.Groups[1].Value : string.Empty;
    }

    private static string Ordinal(int day) => day switch
    {
        11 or 12 or 13 => "th",
        _ when day % 10 == 1 => "st",
        _ when day % 10 == 2 => "nd",
        _ when day % 10 == 3 => "rd",
        _ => "th",
    };

    /// <summary> A date as the window shows it, "December 6th 2026", as a day; null when it is not written that way or is no real day. </summary>
    private static DateTime? ReadDate(string text)
    {
        var match = Regex.Match(text, @"^([A-Z][a-z]+) ([1-9][0-9]?)(st|nd|rd|th) ([0-9]{4})$");
        if (!match.Success)
            return null;

        var month = Array.IndexOf(Months, match.Groups[1].Value) + 1;
        var day = int.Parse(match.Groups[2].Value);
        var year = int.Parse(match.Groups[4].Value);
        if (month == 0 || day > DateTime.DaysInMonth(year, month) || match.Groups[3].Value != Ordinal(day))
            return null;

        return new DateTime(year, month, day);
    }

    private static void TheFile(T t)
    {
        var all = Changelog.Versions;
        t.Check($"changelog: the file is built in and can be read ({Changelog.Problem ?? "no problem"})", Changelog.Problem == null && all.Count > 0);
        if (all.Count == 0)
            return;

        // The one that fails at a release that forgot its entry.
        var project = ProjectVersion();
        t.Check("changelog: the plugin's project file says which version it is", Changelog.TryNumber(project, out _));
        t.Check($"changelog: the newest entry ({all[0].Number}) is the version in Entwine.csproj ({project}). Add the release at the top of Entwine/changelog.json",
            all[0].Number == project);

        var seen = new HashSet<string>(StringComparer.Ordinal);
        DateTime? dayAbove = null;
        for (var i = 0; i < all.Count; i++)
        {
            var version = all[i];
            var name = $"changelog {version.Number}";
            var isNumber = Changelog.TryNumber(version.Number, out var number);
            t.Check($"{name}: its number is four numbers with dots between", isNumber && number.Revision >= 0 && number.ToString() == version.Number);
            t.Check($"{name}: it is in the list once", seen.Add(version.Number));
            if (i > 0)
                t.Check($"{name}: it is older than the one above it ({all[i - 1].Number})", Changelog.IsNewer(all[i - 1].Number, version.Number));

            var day = ReadDate(version.Date);
            t.Check($"{name}: its date reads like \"December 6th 2026\" (it says \"{version.Date}\")", day != null);
            if (day != null && dayAbove != null)
                t.Check($"{name}: it did not come out after the version above it", day <= dayAbove);
            dayAbove = day ?? dayAbove;

            var tagline = version.Tagline ?? string.Empty;
            t.Check($"{name}: it has a tagline", tagline.Trim().Length > 0);
            t.Check($"{name}: its tagline fits on one line ({tagline.Length} letters, at most {LongestTagline})", tagline.Length <= LongestTagline && tagline == tagline.Trim() && !tagline.Contains('\n'));

            var sections = version.Sections ?? [];
            var items = sections.Sum(section => section.Items.Count);
            var message = version.Message ?? string.Empty;
            t.Check($"{name}: it says at least one thing", items > 0 || message.Trim().Length > 0);
            t.Check($"{name}: it has sections or one message, not both", !(items > 0 && message.Length > 0));
            t.Check($"{name}: every section has a title and something under it", sections.All(section => section.Title.Trim().Length > 0 && section.Items.Count > 0));
            t.Check($"{name}: no point is empty", sections.All(section => section.Items.All(item => !string.IsNullOrWhiteSpace(item))));

            // Dalamud's font has these letters for certain; a curly quote or a long dash may show as a box.
            var words = string.Concat(sections.SelectMany(section => section.Items.Append(section.Title))) + message + tagline + version.Date;
            t.Check($"{name}: only plain letters and signs", words.All(letter => letter is >= ' ' and <= '~'));
        }
    }

    private static void WhenItShows(T t)
    {
        var all = Changelog.Parse("""
            {
              // Comments and a comma too many do no harm.
              "versions": [
                { "number": "0.4.0.0", "date": "March 3rd 2027", "tagline": "Four", "sections": [ { "title": "A", "items": [ "a", "b" ] } ] },
                { "number": "0.3.1.0", "date": "March 2nd 2027", "tagline": "Three one", "message": "One thing." },
                { "number": "0.3.0.0", "date": "March 1st 2027", "tagline": "Three", "message": "One thing." },
                { "number": "0.2.0.0", "date": "March 1st 2027", "tagline": "Two", "message": "One thing." },
                { "date": "March 1st 2027", "tagline": "No number" },
              ],
            }
            """);

        t.Check("changelog: an entry without a number is left out", all.Count == 4);
        t.Check("changelog: sections and their points are read", all[0].Sections is { Count: 1 } && all[0].Sections![0].Items.Count == 2 && all[0].Sections![0].Title == "A");
        t.Check("changelog: a message is read, and an entry with one has an empty list of sections", all[1].Message == "One thing." && all[1].Sections is { Count: 0 });

        t.Check("changelog: 0.10 is newer than 0.9", Changelog.IsNewer("0.10.0.0", "0.9.0.0") && !Changelog.IsNewer("0.9.0.0", "0.10.0.0"));
        t.Check("changelog: a version is not newer than itself", !Changelog.IsNewer("0.4.0.0", "0.4.0.0"));
        t.Check("changelog: something that is no version is neither newer nor older", !Changelog.IsNewer("", "0.4.0.0") && !Changelog.IsNewer("0.4.0.0", "") && !Changelog.IsNewer("0.4.0.0", null));

        // After an update: shown, with everything since the last look counted as new.
        t.Check("changelog: updated by one version: due, one is new", Changelog.Due(all, "0.3.1.0", "0.4.0.0") && Changelog.Unseen(all, "0.3.1.0") == 1);
        t.Check("changelog: skipped two versions: due, three are new", Changelog.Due(all, "0.2.0.0", "0.4.0.0") && Changelog.Unseen(all, "0.2.0.0") == 3);
        t.Check("changelog: last looked at a version that is not in the list: the ones after it are new", Changelog.Unseen(all, "0.3.0.5") == 2);

        // Seen already, a first start (which remembers the running version at once), or an older version put back.
        t.Check("changelog: seen already: not due", !Changelog.Due(all, "0.4.0.0", "0.4.0.0"));
        t.Check("changelog: an older version put back: not due", !Changelog.Due(all, "0.4.0.0", "0.3.1.0"));

        // Settings from before the window existed do not say what was seen: shown once, with only the newest as new.
        t.Check("changelog: last seen not known: due, the newest is new", Changelog.Due(all, "", "0.4.0.0") && Changelog.Unseen(all, "") == 1 && Changelog.Unseen(all, null) == 1);

        // Nothing to show is never a reason to open.
        t.Check("changelog: a newer plugin than the list knows of, all of it seen: not due", !Changelog.Due(all, "0.4.0.0", "0.5.0.0"));
        t.Check("changelog: an empty list: not due", !Changelog.Due([], "", "0.4.0.0") && Changelog.Unseen([], "0.1.0.0") == 0);
        t.Check("changelog: the running version not known: not due", !Changelog.Due(all, "0.3.0.0", ""));
    }
}
