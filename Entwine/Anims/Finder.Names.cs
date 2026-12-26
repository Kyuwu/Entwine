using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Entwine.Anims;

internal static partial class Finder
{
    /// <summary> The most letters a tile's name should have. </summary>
    private const int NameLength = 24;

    /// <summary> A mod with more animations than this is a pack: its name says nothing about any one of them. </summary>
    private const int Few = 12;

    /// <summary> A find with its id, its name, and what it can be known by in another mod; and the version of its mod. </summary>
    private static (FoundAnim Anim, int[] Version)? Finish(Draft draft, HashSet<string> makers)
    {
        var (scene, files) = (draft.Scene, draft.Scene.Mod.Files);
        var (mod, key, people) = (KnownAs(scene.Mod.Name), scene.Pack ? KnownAs(scene.Title!) : scene.Key, draft.Variants[0].Parts.Count);

        // For three it is another one than for two, whatever they are called.
        var id = Id($"{Words.Squeeze(files.Author)}|{mod}|{key}|{people}");

        // A pack of other people's animations has the same words for one as its own mod has, and who made it, or else the emotes tell. Words that do not say what happens tell nothing.
        var words = string.Join(' ', (scene.Pack ? key : key.Length > 0 ? $"{mod}/{key}" : mod).Split(' ').SkipWhile(makers.Contains));
        var signs = new List<string> { id };
        if (words.Split(' ', '/').Any(w => Words.Of(w) is var kind && (kind == WordKind.None && w.Length > 2 || (kind & (WordKind.Act | WordKind.Everyday | WordKind.Lewd | WordKind.Two)) != 0)))
        {
            signs.AddRange(MakersOf(scene).Select(m => $"{words}|{people}|{m}"));
            if (words.Contains(' '))
                signs.Add($"{words}|{people}|{string.Join(' ', draft.Variants[0].Parts.Select(p => p.Emote.Key).Order(StringComparer.Ordinal))}");
        }

        var name = NameOf(draft, makers);
        return (new FoundAnim
        {
            Id = id, Signs = signs, Mod = files.Folder, ModName = files.Name, Author = files.Author, Maker = MakerOf(scene), Name = name, Title = name, Pack = scene.Pack || scene.Mod.Scenes > Few, Alone = draft.Alone, Crowd = draft.Crowd,
            Sure = MathF.Round(draft.Sure, 2), Why = draft.Why, Adult = draft.Adult, AdultWhy = draft.AdultWhy, Doubt = draft.Doubt, Variants = draft.Variants,
            Told = draft.Variants[0].Parts is [var a, var b] && a.Side != b.Side && a.Side != PartSide.Unknown && b.Side != PartSide.Unknown ? MathF.Min(a.SideSure, b.SideSure) : 0f,
        }, VersionOf(scene.Mod.Name));
    }

    /// <summary> The surest, then a mod of its own, then the newest, then the first. Two of one mod with the same words keep an id each: the first the one of those words, the next with what its option is called. </summary>
    private static List<FoundAnim> Ordered(IEnumerable<(FoundAnim Anim, int[] Version)> made)
    {
        var taken = new HashSet<string>(StringComparer.Ordinal);
        var all = made.Select(m =>
        {
            var id = m.Anim.Id;
            for (var n = 0; !taken.Add(id); n++)
                id = Id($"{m.Anim.Id}|{Words.Squeeze(m.Anim.Variants[0].Note)}|{n}");
            return (Anim: m.Anim with { Id = id }, m.Version);
        }).ToList();
        return all.OrderByDescending(m => m.Anim.Sure).ThenBy(m => m.Anim.Pack).ThenByDescending(m => m.Version, ByVersion.Instance).Select(m => m.Anim).ToList();
    }

    /// <summary> Puts the same animation out of several mods together, by its words alone. </summary>
    private static List<FoundAnim> Together(List<FoundAnim> all)
    {
        var kept = new List<FoundAnim>();
        var known = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var anim in all)
        {
            var same = anim.Signs;
            var at = same.Where(known.ContainsKey).Select(s => known[s]).FirstOrDefault(-1);
            var fresh = at < 0;
            if (fresh)
            {
                at = kept.Count;
                kept.Add(anim);
            }

            foreach (var sign in same)
                known.TryAdd(sign, at);
            if (fresh)
                continue;

            var into = kept[at];
            var seen = into.Variants.Select(Print).ToHashSet();
            kept[at] = into with
            {
                // A tile is for adults when any of what is under it is.
                Adult = into.Adult || anim.Adult,
                AdultWhy = into.Adult || !anim.Adult ? into.AdultWhy : anim.AdultWhy,
                Variants = [.. into.Variants, .. anim.Variants.Where(v => seen.Add(Print(v))).Take(Math.Max(0, MostVariants - into.Variants.Count))],
                SameIds = anim.Id == into.Id || into.SameIds.Contains(anim.Id) ? into.SameIds : [.. into.SameIds, anim.Id],
                AlsoIn = anim.Mod == into.Mod || into.AlsoIn.Contains(anim.Mod) ? into.AlsoIn : [.. into.AlsoIn, anim.Mod],
            };
        }

        return kept;
    }

    /// <summary> The first mark in its name that is no emote and no word known here, or else the first word of the mod's author. </summary>
    private static string MakerOf(Scene scene)
    {
        var name = scene.Pack ? scene.Title! : scene.Mod.Name;
        for (var i = 0; i < name.Tokens.Count; i++)
        {
            if (name.Tokens[i] is not { Depth: 2, Kind: WordKind.None, Text.Length: >= 3 } first || name.IsLabel(i) || first.Start == 0 || name.Text[first.Start - 1] is not ('[' or '{'))
                continue;

            var end = name.Text.IndexOfAny([']', '}', '+', ',', '/'], first.Start);
            return Cased(name.Text[first.Start..(end < 0 ? first.End : end)].Trim());
        }

        return Cased(Words.Plain(scene.Mod.Files.Author).Split([' ', ',', '|', '/', '['], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(w => w.Any(char.IsLetter)) ?? "").Trim('.', ':', ']', '&');
    }

    /// <summary> Who made an animation, by the marks in its name and the mod's author, in their first letters: "[Auth]" is Authorine. </summary>
    private static IEnumerable<string> MakersOf(Scene scene)
    {
        var name = scene.Pack ? scene.Title! : scene.Mod.Name;
        return name.Tokens.Where((t, i) => t.Depth == 2 && t.Kind == WordKind.None && !name.IsLabel(i)).Select(t => t.Text)
            .Concat(scene.Pack ? [] : new Phrase(scene.Mod.Files.Author).Tokens.Take(1).Select(t => t.Text)).Where(m => m.Length >= 4).Select(m => m[..4]).Distinct();
    }

    /// <summary> The names of everybody who made one of the mods, as far as they are no ordinary words. </summary>
    private static HashSet<string> Makers(IReadOnlyList<ModFiles> mods)
        => mods.Select(m => new Phrase(m.Author).Tokens.FirstOrDefault()).Where(t => t.Text is { Length: >= 4 } && t.Kind == WordKind.None).Select(t => t.Text).ToHashSet(StringComparer.Ordinal);

    internal static string Id(string words) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(words)).AsSpan(0, 8));

    /// <summary> Gives every one a name that is there once: a word for its place, then who made it, then a number. </summary>
    public static List<FoundAnim> Named(IEnumerable<FoundAnim> anims)
    {
        var sorted = anims.OrderByDescending(a => a.Sure >= FoundAnim.SureEnough).ThenBy(a => a.Title, StringComparer.OrdinalIgnoreCase).ThenBy(a => a.Id, StringComparer.Ordinal).ToList();
        var taken = new HashSet<string>(StringComparer.Ordinal);
        var covers = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < sorted.Count; i++)
        {
            var anim = sorted[i];
            var name = OnlyName(anim, taken);

            // Counted by the word: several kinds of emotes have the same one.
            var word = PlaceWord(anim.Place);
            var number = covers[word] = covers.GetValueOrDefault(word) + 1;
            sorted[i] = anim with { Name = name, Cover = string.Create(CultureInfo.InvariantCulture, $"{Cased(word)} {number}") };
        }

        return sorted;
    }

    /// <summary> The name of one that no other has, which is taken from then on. </summary>
    private static string OnlyName(FoundAnim anim, HashSet<string> taken)
    {
        var name = anim.Title;
        if (taken.Add(Words.Squeeze(name)))
            return name;

        var tries = new[] { anim.Place is AnimPlace.Ground or AnimPlace.Chair or AnimPlace.Bed ? $"{name} ({PlaceWord(anim.Place)})" : name, anim.Maker.Length is > 1 and < 15 ? $"{name} ({anim.Maker})" : name };
        var other = tries.FirstOrDefault(t => t.Length <= NameLength + 8 && taken.Add(Words.Squeeze(t)));
        for (var n = 2; other == null; n++)
            if (taken.Add(Words.Squeeze($"{name} {n}")))
                other = $"{name} {n}";
        return other;
    }

    private static string PlaceWord(AnimPlace place) => place switch
    {
        AnimPlace.Ground => "floor",
        AnimPlace.Chair => "chair",
        AnimPlace.Bed => "bed",
        _ => "emote",
    };

    // ---- a short name ----

    /// <summary> Words about the mod and not about what happens in it: left out of a name wherever they stand. </summary>
    private static readonly HashSet<string> NotInNames = new(StringComparer.Ordinal)
    {
        "animation", "animations", "anim", "anims", "emote", "emotes", "ivcs", "nsfw", "sfw", "wol", "xiv", "ffxiv", "mod", "mods", "modpack", "yab", "yas", "bibo", "sfx", "vfx", "pack", "megapack", "sound",
        "sounds", "compatible", "skeleton", "option", "options", "replacement", "toggle", "toggles",
    };

    private static string NameOf(Draft draft, HashSet<string> makers)
    {
        // A name of nothing but signs and small words is none.
        var name = Called(draft.Scene, makers);
        return Words.Squeeze(name).Length > 0 ? name : string.Join(" + ", draft.Variants[0].Parts.Take(2).Select(p => EmoteNames.Name(p.Emote)).Distinct());
    }

    private static string Called(Scene scene, HashSet<string> makers)
    {
        var mod = Clean(scene.Mod.Name, scene, false, makers);
        if (scene.Title is not { } title)
            return Shorten(mod);

        var own = Clean(title, scene, scene.Pieces.Any(p => p.O == title) && !scene.Pack, makers);
        if (own.Length == 0)
            return Shorten(scene.Pack ? title.Text.Trim() : mod);

        // "On Bed" is no name; and one bare word ("Kiss") says too little among a thousand mods, unless the mod's name says no more. The name of a pack says nothing about either.
        var few = !scene.Pack && scene.Mod.Scenes <= Few;
        if (few && mod.Length > 0 && !Tells(own))
            return Shorten(mod);
        if (few && !own.Contains(' ') && mod.Length > 0 && mod.Length + own.Length < NameLength + 4 && !mod.Contains(own, StringComparison.OrdinalIgnoreCase))
            return $"{mod} {own}";
        return Shorten(own);
    }

    /// <summary> True when a name has a word that is about more than where, how large and how fast. </summary>
    internal static bool Tells(string name)
        => new Phrase(name).Tokens.Any(t => t.Kind == WordKind.None && t.Text.Length > 2 || t.Is(WordKind.Act | WordKind.Everyday | WordKind.Lewd | WordKind.Two | WordKind.Many));

    /// <summary> The words of a name that say what the animation is, as they were written: no version, body, emote, author's mark or number in a pack. </summary>
    private static string Clean(Phrase name, Scene scene, bool option, HashSet<string> makers)
    {
        for (var depth = 0; depth < 3; depth++)
        {
            var keep = Kept(name, scene, option, depth, makers);
            if (keep.Count > 0)
                return Written(name, keep);
        }

        return option ? "" : Written(name, Enumerable.Range(0, name.Tokens.Count).ToList());
    }

    private static List<int> Kept(Phrase name, Scene scene, bool option, int depth, HashSet<string> makers)
    {
        var tokens = name.Tokens;
        var keep = Enumerable.Repeat(false, tokens.Count).ToArray();
        var marks = tokens.Where(t => t.Depth == 2 && t.Text.Length >= 3).Select(t => t.Text).Append(Words.Squeeze(scene.Mod.Files.Author)).Where(m => m.Length >= 3).ToList();
        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (token.Depth != depth || name.IsLabel(i) || token.Is(WordKind.Version) || NotInNames.Contains(token.Text))
                continue;

            // The author's name, or the mark before it once more: "[Auth] Authorine ...".
            if (token.Kind == WordKind.None && marks.Any(m => token.Text.StartsWith(m, StringComparison.Ordinal) || token.Text.Length >= 4 && m.StartsWith(token.Text, StringComparison.Ordinal)))
                continue;
            // A number in front counts something in a list, but for "3some" and "3-way".
            if (token.Is(WordKind.Number) && (i == 0 || !keep[i - 1]) && !(i + 1 < tokens.Count && tokens[i + 1].Start - token.End <= 1 && tokens[i + 1].Text is "some" or "sum" or "way"))
                continue;
            if (option && token.Is(Words.Side | WordKind.Who | WordKind.Off | WordKind.Sound | WordKind.Pace) && !token.Is(WordKind.Act))
                continue;
            keep[i] = true;
        }

        // Somebody's name at the front.
        for (var i = 0; i < tokens.Count && !keep.Take(i).Any(k => k); i++)
            if (keep[i] && makers.Contains(tokens[i].Text) && keep.Count(k => k) > 1)
                keep[i] = false;

        DropBodies(tokens, keep);
        if (option)
            DropRuns(tokens, keep, t => t.Is(WordKind.Size | WordKind.Stage | WordKind.Usual | WordKind.Look | WordKind.Rare | WordKind.Tool) && !t.Is(WordKind.Act | WordKind.Everyday));

        // "... with climax", "... loop".
        for (var i = tokens.Count - 1; i > 0; i--)
        {
            if (!keep[i])
                continue;
            if (tokens[i].Kind == WordKind.Number && keep[i - 1] && tokens[i - 1].Is(WordKind.Stage))
                keep[i--] = false;
            if (!tokens[i].Is(WordKind.Stage | WordKind.Join | WordKind.Tool) || tokens[i].Is(WordKind.Act | WordKind.Everyday) || tokens[i].Text is "me" or "you" or "it"
                || tokens[i].Text is "in" or "on" && (i + 1 == tokens.Count || !name.IsLabel(i + 1)))
                break;
            keep[i] = false;
        }

        // What is left hanging at the front: "N&S ...", "x ...".
        for (var i = 0; i < tokens.Count; i++)
        {
            if (!keep[i])
                continue;
            if (tokens[i].Text is not ("n" or "s" or "x" or "and" or "of" or "for" or "with" or "or" or "by"))
                break;
            keep[i] = false;
        }

        var kept = Enumerable.Range(0, tokens.Count).Where(i => keep[i]).ToList();
        return kept.Any(i => !tokens[i].Is(WordKind.Join | WordKind.Number)) ? kept : [];
    }

    /// <summary> Takes out who it is for ("Standard &amp; Tall Races", "M Roe"), but not a word like "big" that stands alone. </summary>
    private static void DropBodies(IReadOnlyList<Token> tokens, bool[] keep)
    {
        for (var i = 0; i < tokens.Count; i++)
        {
            var (to, body, size) = (i, false, 0);
            while (to < tokens.Count && (tokens[to].Is(WordKind.Size | WordKind.Race | Words.Sex) && !tokens[to].Is(WordKind.Act) || to > i && tokens[to].Text is "x" or "and" or "or" or "to" or "with" or "for" && to + 1 < tokens.Count
                       && tokens[to + 1].Is(WordKind.Size | WordKind.Race | Words.Sex)))
            {
                body |= tokens[to].Is(WordKind.Race) || tokens[to].Is(Words.Sex) && tokens[to].Text.Length == 1 || tokens[to].Text is "standard";
                size += tokens[to].Is(WordKind.Size) ? 1 : 0;
                to++;
            }

            if (body || size > 1)
                for (var k = i; k < to; k++)
                    keep[k] = false;
            i = Math.Max(i, to);
        }
    }

    /// <summary> Takes words out as long as something is left. </summary>
    private static void DropRuns(IReadOnlyList<Token> tokens, bool[] keep, Func<Token, bool> drop)
    {
        if (!tokens.Where((t, i) => keep[i] && !drop(t) && !t.Is(WordKind.Join | WordKind.Number)).Any())
            return;

        for (var i = 0; i < tokens.Count; i++)
            if (keep[i] && drop(tokens[i]))
            {
                keep[i] = false;
                if (i + 1 < tokens.Count && tokens[i + 1].Is(WordKind.Number))
                    keep[i + 1] = false;
            }
    }

    /// <summary> The kept words with the signs between them where they stood side by side. </summary>
    private static string Written(Phrase name, List<int> keep)
    {
        var made = new StringBuilder();
        for (var n = 0; n < keep.Count; n++)
        {
            var token = name.Tokens[keep[n]];
            if (n > 0)
            {
                var between = keep[n - 1] == keep[n] - 1 ? name.Text[name.Tokens[keep[n - 1]].End..token.Start] : " ";
                made.Append(between.Length <= 3 && between.All(c => " -&'/,+.!?".Contains(c)) ? between : " ");
            }

            var word = name.Text[token.Start..token.End];
            var shout = word.Length > 3 && word.All(c => !char.IsLower(c)) && word.Any(char.IsLetter);
            made.Append(shout || char.IsLower(word[0]) && (n == 0 || !token.Is(WordKind.Join) && (made.Length == 0 || made[^1] != '\'')) ? Cased(shout ? word.ToLowerInvariant() : word) : word);
        }

        return made.ToString().Normalize(NormalizationForm.FormC).Trim(' ', '-', '&', ',', '/', '+', '.');
    }

    private static string Cased(string word) => word.Length == 0 ? word : char.ToUpperInvariant(word[0]) + word[1..];

    /// <summary> Makes a name fit a tile: first without the words that say least, then without those in the middle, for the last one often says what it is. </summary>
    private static string Shorten(string name)
    {
        // The first of a list is enough.
        if (name.Length > NameLength + 2 && name.IndexOfAny([',', '+', '/']) is var list and >= 8)
            name = name[..list].TrimEnd();
        if (name.Length <= NameLength + 2)
            return name;

        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        int Length() => words.Sum(w => w.Length) + words.Count - 1;
        foreach (var least in new[] { "style", "position", "pose", "the", "a", "an", "your", "his", "her", "very", "and", "&", "-", "with", "of", "for", "from", "on" })
        {
            for (var i = words.Count - 2; i > 0 && Length() > NameLength; i--)
                if (words[i].Equals(least, StringComparison.OrdinalIgnoreCase))
                    words.RemoveAt(i);
        }

        // The last word stays when it tells what happens.
        var tells = (Words.Of(Words.Squeeze(words[^1])) & (WordKind.Act | WordKind.Everyday)) != 0;
        while (words.Count > 2 && Length() > NameLength)
            words.RemoveAt(tells ? words.Count - 2 : words.Count - 1);
        while (words.Count > 1 && (Words.Of(Words.Squeeze(words[^1])) & WordKind.Join) != 0 || words.Count > 1 && Words.Squeeze(words[^1]).Length == 0)
            words.RemoveAt(words.Count - 1);

        var made = string.Join(' ', words);
        return made.Length <= NameLength + 6 ? made : made[..NameLength].TrimEnd() + "\u2026";
    }

    // ---- newest first ----

    /// <summary> The numbers of a version in a name, "V2.7.0" as 2, 7, 0; none for a name without one. </summary>
    private static int[] VersionOf(Phrase name)
        => name.Tokens.Where(t => t.Is(WordKind.Version) && t.Text.Length < 6 && char.IsAsciiDigit(t.Text[0])).Select(t => int.Parse(t.Text, CultureInfo.InvariantCulture)).ToArray();

    private sealed class ByVersion : IComparer<int[]>
    {
        public static readonly ByVersion Instance = new();

        public int Compare(int[]? x, int[]? y)
        {
            var (a, b) = (x ?? [], y ?? []);
            for (var i = 0; i < Math.Max(a.Length, b.Length); i++)
                if ((i < a.Length ? a[i] : 0).CompareTo(i < b.Length ? b[i] : 0) is var order and not 0)
                    return order;
            return 0;
        }
    }
}
