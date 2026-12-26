using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Entwine.Tests;

/// <summary> "What's new": the list of versions that is built into the plugin. </summary>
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
        WithoutAdultContent(t);
        ThePeople(t);
    }

    /// <summary> Words that only belong in what adult content shows. </summary>
    private static readonly Regex AdultWords = new(
        @"\b(cum|penis|vagina|anus|plugs?|sockets?|climax|intimate|moans?|toys?|nsfw|sex|crotch|balls|build-up|bulges?|mouth|strap|gags?|thrust|ahegao|squirts?|pussy|givers?|receivers?)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary> With adult content off the window shows the plain tagline and only the sections not marked adult, and says how many points it hid. </summary>
    private static void WithoutAdultContent(T t)
    {
        var all = Changelog.Versions;
        var adultSections = all.Sum(version => (version.Sections ?? []).Count(section => section.Adult));
        t.Check($"changelog, adult off: the built-in file marks its adult sections ({adultSections} of {all.Sum(version => (version.Sections ?? []).Count)})", adultSections > 0);

        foreach (var version in all)
        {
            var name = $"changelog {version.Number}, adult off";
            var tagline = version.TaglineFor(false);
            var shown = (version.Sections ?? []).Where(section => !section.Adult).SelectMany(section => section.Items.Append(section.Title)).Append(tagline).Append(version.Message ?? string.Empty).ToList();
            var slips = shown.Where(text => AdultWords.IsMatch(text)).Select(text => AdultWords.Match(text).Value).Distinct().ToList();
            t.Check($"{name}: nothing it shows is for adults only{(slips.Count == 0 ? string.Empty : $" (it says {string.Join(", ", slips)}: mark that section \"adult\": true, or give the version a \"safeTagline\")")}", slips.Count == 0);
            t.Check($"{name}: it counts the points it hides ({version.AdultCount()})",
                version.AdultCount() == (version.Sections ?? []).Where(section => section.Adult).Sum(section => section.Items.Count));

            var safe = version.SafeTagline ?? string.Empty;
            if (safe.Length == 0)
                continue;

            t.Check($"{name}: its plain tagline fits on one line ({safe.Length} letters, at most {LongestTagline})", safe.Length <= LongestTagline && safe == safe.Trim() && !safe.Contains('\n'));
            t.Check($"{name}: its plain tagline is plain letters and differs from the tagline", safe.All(letter => letter is >= ' ' and <= '~') && safe != version.Tagline);
            t.Check($"{name}: with adult content on, the full tagline shows", version.TaglineFor(true) == version.Tagline);
        }

        var read = Changelog.Parse("""
            { "versions": [
                { "number": "0.2.0.0", "date": "March 1st 2027", "tagline": "Cum and hugs", "safeTagline": "Hugs",
                  "sections": [ { "title": "Hugs", "items": [ "a" ] }, { "title": "Cum", "adult": true, "items": [ "b", "c" ] } ] },
                { "number": "0.1.0.0", "date": "March 1st 2027", "tagline": "Hugs", "sections": [ { "title": "Hugs", "items": [ "a" ] } ] } ] }
            """);
        t.Check("changelog: an adult section and a plain tagline are read; without them nothing is hidden",
            read.Count == 2 && read[0].Sections![1].Adult && !read[0].Sections![0].Adult && read[0].AdultCount() == 2
            && read[0].TaglineFor(false) == "Hugs" && read[0].TaglineFor(true) == "Cum and hugs"
            && read[1].AdultCount() == 0 && read[1].SafeTagline == null && read[1].TaglineFor(false) == "Hugs");
    }

    /// <summary> The Contributors tab: the list built into the plugin, and what is kept of a list that is not clean. </summary>
    private static void ThePeople(T t)
    {
        var built = Contributors.Groups;
        t.Check($"contributors: the built-in list loads and has people in it ({built.Sum(group => group.People.Count)} in {built.Count} groups)", built.Count > 0 && built.All(group => group.People.Count > 0));
        t.Check("contributors: everyone has a name, and says what is theirs", built.All(group => group.People.All(person => person.Name.Trim().Length > 0 && person.For.Trim().Length > 0)));
        t.Check("contributors: every link is https or left out", built.All(group => group.People.All(person => person.Link.Length == 0 || person.Link.StartsWith("https://", StringComparison.Ordinal))));
        t.Check("contributors: nobody is thanked twice in one group", built.All(group => group.People.Select(person => person.Name).Distinct().Count() == group.People.Count));

        var odd = Contributors.Parse("""
            { "groups": [
                { "title": "Sounds", "people": [
                    { "name": "A", "for": "x", "link": "http://plain.example" },
                    { "name": "B", "for": "x", "link": "javascript:alert(1)" },
                    { "name": "C", "for": "x", "link": "file:///c:/windows/system32/calc.exe" },
                    { "name": "D", "for": "x", "link": "https://fine.example/d" },
                    { "name": " ", "for": "x" } ] },
                { "title": "", "people": [ { "name": "E" } ] },
                { "title": "Empty", "people": [] } ] }
            """);
        t.Check("contributors: a link that is not https is dropped, the person stays",
            odd.Count == 1 && odd[0].People.Count == 4 && odd[0].People.Take(3).All(person => person.Link.Length == 0) && odd[0].People[3].Link == "https://fine.example/d");
        t.Check("contributors: a nameless person, a nameless group and an empty group are left out", odd.Count == 1 && odd[0].People.All(person => person.Name != " "));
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

            var words = string.Concat(sections.SelectMany(section => section.Items.Append(section.Title))) + message + tagline + version.Date;
            t.Check($"{name}: only plain letters and signs", words.All(letter => letter is >= ' ' and <= '~'));

            var lost = sections.Where(section => section.Picture != null && Changelog.PictureSize(section.Picture) == null).Select(section => section.Picture).ToList();
            t.Check($"{name}: every picture it names is in Entwine/Pictures ({(lost.Count == 0 ? "all there" : "not there: " + string.Join(", ", lost))})", lost.Count == 0);
        }

        // Everybody downloads them with the plugin: small, and none that nothing shows.
        const string before = "Entwine.Pictures.";
        var assembly = typeof(Changelog).Assembly;
        var files = assembly.GetManifestResourceNames().Where(file => file.StartsWith(before, StringComparison.Ordinal)).ToList();
        var named = all.SelectMany(version => version.Sections ?? []).Where(section => section.Picture != null).Select(section => Changelog.PictureResource(section.Picture!)).ToHashSet(StringComparer.Ordinal);
        var size = files.Sum(file => { using var stream = assembly.GetManifestResourceStream(file)!; return stream.Length; });
        t.Check($"changelog: the pictures are all shown somewhere ({files.Count}) and light together ({size / 1024} KB, at most 600)", files.All(named.Contains) && size <= 600 * 1024);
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

        t.Check("changelog: updated by one version: due, one is new", Changelog.Due(all, "0.3.1.0", "0.4.0.0", adult: true) && Changelog.Unseen(all, "0.3.1.0") == 1);
        t.Check("changelog: skipped two versions: due, three are new", Changelog.Due(all, "0.2.0.0", "0.4.0.0", adult: true) && Changelog.Unseen(all, "0.2.0.0") == 3);
        t.Check("changelog: last looked at a version that is not in the list: the ones after it are new", Changelog.Unseen(all, "0.3.0.5") == 2);

        t.Check("changelog: seen already: not due", !Changelog.Due(all, "0.4.0.0", "0.4.0.0", adult: true));
        t.Check("changelog: an older version put back: not due", !Changelog.Due(all, "0.4.0.0", "0.3.1.0", adult: true));

        t.Check("changelog: last seen not known: due, the newest is new", Changelog.Due(all, "", "0.4.0.0", adult: true) && Changelog.Unseen(all, "") == 1 && Changelog.Unseen(all, null) == 1);

        t.Check("changelog: a newer plugin than the list knows of, all of it seen: not due", !Changelog.Due(all, "0.4.0.0", "0.5.0.0", adult: true));
        t.Check("changelog: an empty list: not due", !Changelog.Due([], "", "0.4.0.0", adult: true) && Changelog.Unseen([], "0.1.0.0") == 0);
        t.Check("changelog: the running version not known: not due", !Changelog.Due(all, "0.3.0.0", "", adult: true));

        var adultOnly = Changelog.Parse("""
            { "versions": [
                { "number": "0.6.0.0", "date": "March 5th 2027", "tagline": "Cum", "sections": [ { "title": "Cum", "adult": true, "items": [ "a" ] } ] },
                { "number": "0.5.0.0", "date": "March 4th 2027", "tagline": "Hugs", "sections": [ { "title": "Hugs", "items": [ "a" ] }, { "title": "Cum", "adult": true, "items": [ "b" ] } ] },
                { "number": "0.4.1.0", "date": "March 3rd 2027", "tagline": "Fix", "message": "One thing." },
                { "number": "0.4.0.0", "date": "March 3rd 2027", "tagline": "Four", "sections": [ { "title": "A", "items": [ "a" ] } ] } ] }
            """);
        t.Check("changelog, adult off: only an adult version is new: not due, with adult content on it is",
            !Changelog.Due(adultOnly, "0.5.0.0", "0.6.0.0", adult: false) && Changelog.Due(adultOnly, "0.5.0.0", "0.6.0.0", adult: true));
        t.Check("changelog, adult off: an adult version and one with something plain are new: due",
            Changelog.Due(adultOnly, "0.4.1.0", "0.6.0.0", adult: false) && Changelog.Due(adultOnly, "0.4.0.0", "0.6.0.0", adult: false));
        t.Check("changelog, adult off: a version with a message counts", Changelog.Due(adultOnly, "0.4.0.0", "0.4.1.0", adult: false));
        t.Check("changelog, adult off: last seen not known and the newest is only for adults: not due", !Changelog.Due(adultOnly, "", "0.6.0.0", adult: false));
    }
}
