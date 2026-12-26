using System;
using System.Collections.Generic;
using System.Linq;

namespace Entwine.Anims;

internal static partial class Finder
{
    /// <summary> What the names round a scene tell: those of its option or group, its mod, and the lines the mod is described with. </summary>
    private sealed class SceneWords
    {
        /// <summary> The names it goes by itself: an option out of a pack is not called what the pack is called. </summary>
        public readonly List<Phrase> Titles = [];

        private readonly WordKind said;
        private readonly List<Phrase> near;
        private readonly IReadOnlyList<Phrase> lines;

        /// <summary> Three or more; something for two; and something two do with each other. </summary>
        public readonly bool Many, Two, Deed;

        /// <summary> What one does alone for sure; and a name that is a list ("Curl up, Belly rubs"). </summary>
        public readonly bool AloneForSure, Lists;

        /// <summary> Somebody rides somebody; and something done with the mouth, where who "gives" is the other way round. </summary>
        public readonly bool Rides, ByMouth;

        public SceneWords(Scene scene)
        {
            var mod = scene.Mod;
            if (scene.Title is { } title)
                Titles.Add(title);
            if (!scene.Pack)
                Titles.Add(mod.Name);

            foreach (var token in Titles.SelectMany(t => t.Open))
                said |= token.Kind;
            near = [.. Titles, .. scene.Pieces.Select(p => p.G).Distinct()];
            lines = scene.Pack ? [] : mod.Lines;
            Two = Says(WordKind.Two);
            AloneForSure = Titles.Append(scene.Pack ? scene.Pieces[0].G : Phrase.Empty).Any(t => t.Tokens.Any(w => Words.AloneForSure(w.Text)) || IsLapDance(t.Tokens));
            Lists = scene.Pack && Titles[0].Tokens.Zip(Titles[0].Tokens.Skip(1)).Any(w => w.First.Depth == 0 && w.Second.Depth == 0 && Titles[0].Text.AsSpan(w.First.End, w.Second.Start - w.First.End).IndexOfAny(',', '+') >= 0);
            Deed = Says(WordKind.Act);
            Many = near.Any(IsMany) || !scene.Pack && scene.Pieces.Any(p => p.O.Match.Count > 2);
            Rides = Titles.Any(t => t.Tokens.Any(w => w.Text.StartsWith("rid", StringComparison.Ordinal) || w.Text.StartsWith("cowgirl", StringComparison.Ordinal) || w.Text.StartsWith("cowboy", StringComparison.Ordinal)));
            ByMouth = near.Concat(scene.Pieces.Select(p => p.O)).Any(t => t.Tokens.Any(w => w.Text is "bj" or "bjs" or "blowjob" or "blowjobs" or "oral" or "cunnilingus" or "cunninlingus" or "rimming" or "eating"
                || w.Text.StartsWith("lick", StringComparison.Ordinal) || w.Text.StartsWith("suck", StringComparison.Ordinal)));
        }

        /// <summary> True when one of its names has such a word, outside the notes between brackets. </summary>
        public bool Says(WordKind kind) => (said & kind) != 0;

        /// <summary> "[Solo]" in front of a name. </summary>
        public bool MarkedSolo => Titles.Any(t => t.Tokens.Any(w => w.Depth == 2 && w.Text == "solo"));

        public bool Described(WordKind kind) => lines.Any(l => l.Has(kind));

        /// <summary> True when a name says that a piece's emote is one of those it is played with. </summary>
        public bool Names(Piece piece) => piece.O.Names(piece.Emote) || near.Any(n => n.Names(piece.Emote)) || lines.Any(l => l.Names(piece.Emote));

        private static bool IsMany(Phrase phrase)
        {
            if (phrase.Has(WordKind.Many) || phrase.Match.Count > 2)
                return true;

            // "3some", "4 people", "3P", and "3+ poses".
            for (var i = 0; i + 1 < phrase.Tokens.Count; i++)
                if (phrase.Tokens[i] is { Text: "3" or "4" or "5" } number && (phrase.Text[number.End] == '+' || phrase.Tokens[i + 1].Text is "some" or "p" or "people" or "person" or "persons" or "way" or "players" or "actors"))
                    return true;
            return false;
        }
    }

    /// <summary> The first word for adults in a name, or null. Between brackets "dom" and "sub" are only the names of the parts, of a hug as well. </summary>
    private static string? LewdIn(Phrase phrase, Func<bool> counts)
    {
        for (var i = 0; i < phrase.Tokens.Count; i++)
        {
            var token = phrase.Tokens[i];
            if (token.Is(WordKind.Lewd) && !(token.Depth > 0 && token.Text is "dom" or "sub" or "fdom" or "mdom" or "fsub" or "msub"))
                return token.Text;
            if (NumberForAdults(phrase.Text, phrase.Tokens, i) is { } number && !(i == 0 && number == "69" && counts()))
                return number;
        }

        return IsLapDance(phrase.Tokens) ? "a dance on a lap or a pole" : null;
    }

    /// <summary>
    /// The first word for adults in what a mod says in sentences, or null. There "wet" and "rough" are of every day as often as not (<see cref="WordKind.InNames"/>): one such word alone tells
    /// nothing, two different ones do. "Dom" and "sub" are one, for that is how the parts of a hug are told as well; and so are the parts of a body, which only clip most of the time.
    /// </summary>
    /// <param name="places"> The places of files and no sentences: the same words, but their numbers only count them. </param>
    private static string? LewdIn(IEnumerable<string> texts, bool places = false)
    {
        string? hint = null;
        foreach (var text in texts)
        {
            if (text.Length == 0)
                continue;

            var plain = Words.Plain(text);
            var tokens = Phrase.Split(plain, int.MaxValue);
            for (var i = 0; i < tokens.Count; i++)
            {
                if (!places && NumberForAdults(plain, tokens, i) is { } number)
                    return number;

                // "Please enable IVCS", for a cuddle too: whether a clip needs those bones for more than toes, it shows itself (ClipFacts.Lewd).
                if (!tokens[i].Is(WordKind.Lewd) || tokens[i].Text is "ivcs" or "yab")
                    continue;
                if (!tokens[i].Is(WordKind.InNames))
                    return tokens[i].Text;

                var word = tokens[i].Is(Words.Side) ? "dom" : tokens[i].Text is "breast" or "breasts" or "booty" or "thicc" or "cheek" or "cheeks" ? "butt" : tokens[i].Text;
                if (hint != null && !hint.StartsWith(word, StringComparison.Ordinal) && !word.StartsWith(hint, StringComparison.Ordinal))
                    return $"{hint}, {word}";
                hint ??= word;
            }

            if (IsLapDance(tokens))
                return "a dance on a lap or a pole";
        }

        return null;
    }

    /// <summary> "R18", "R-18", "18+" and "+18", and "69" where it stands by itself. </summary>
    private static string? NumberForAdults(string text, IReadOnlyList<Token> tokens, int at)
    {
        var token = tokens[at];
        if (token.Kind != WordKind.Number || token.Text is not ("18" or "69"))
            return null;

        var (before, behind) = (token.Start > 0 ? text[token.Start - 1] : ' ', token.End < text.Length ? text[token.End] : ' ');
        if (token.Text == "18")
            return at > 0 && tokens[at - 1] is { Text: "r" } r && (r.End == token.Start || r.End == token.Start - 1 && before == '-') || behind == '+' || before == '+' ? "18+" : null;
        return !char.IsLetterOrDigit(before) && (!char.IsLetterOrDigit(behind) || tokens[at + 1].Text is "ing" or "er" or "s") ? "69" : null;
    }

    /// <summary> No dance for two, and no everyday one. </summary>
    private static bool IsLapDance(IReadOnlyList<Token> tokens)
    {
        for (var i = 0; i + 1 < tokens.Count; i++)
            if (tokens[i].Text is "lap" or "pole" or "strip" && tokens[i + 1].Text.StartsWith("danc", StringComparison.Ordinal))
                return true;
        return false;
    }

    /// <summary> How sure it is that these are people of one animation, and why, in a few words. </summary>
    private static (float Sure, string Why) Sureness(Scene scene, SceneWords words, List<Slot> slots, Built built, string why)
    {
        var from = scene.Pieces.Where(p => p.Way != PartSide.Unknown).Select(p => p.SideFrom).FirstOrDefault() ?? "";
        var sure = 0f;
        switch (built)
        {
            case Built.Named:
                (sure, why) = (from == "the mod's description" ? 0.88f : 0.96f, $"{why} in {from}");
                break;
            case Built.Numbered:
                sure = 0.9f;
                break;
            case Built.BySex:
                sure = 0.78f;
                break;
            case Built.Poses:
                sure = 0.65f;
                break;
            case Built.HalfNamed:
                (sure, why) = (words.Deed || words.Two || words.Many ? 0.88f : 0.75f, $"{why} ({from})");
                break;
            default:
                string because;
                var together = words.Deed || words.Two || words.Many;
                if (slots.Any(s => s.Pieces.Any(p => p.O.Match.Count > 1 || p.G.Match.Count > 1)) || words.Titles.Any(t => t.Match.Count > 1))
                    (sure, because) = (0.92f, "made for one body with another");
                else if (!words.Two && slots.Any(s => s.Emote.Place == AnimPlace.Stand))
                    (sure, because) = (0.15f, "a way of standing");
                else if (together)
                    (sure, because) = (0.86f, "its name is something people do together");
                else if (words.Described(WordKind.Two | Words.Side | WordKind.Act))
                    (sure, because) = (0.78f, "its description speaks of two");
                else if (slots.Any(His) && slots.Any(Hers))
                    (sure, because) = (0.7f, "a man's file on one, a woman's on another");
                else if (words.Says(WordKind.Lewd))
                    (sure, because) = (0.55f, "its name could be for two");
                else
                    (sure, because) = slots[0].Emote.Place switch
                    {
                        AnimPlace.Ground or AnimPlace.Chair or AnimPlace.Bed when slots[0].Emote.Place == slots[1].Emote.Place => (0.55f, "two poses side by side, as such mods are built"),
                        _ => (0.4f, "nothing says it is for two"),
                    };

                why = $"{why}, {because}";
                sure *= built switch { Built.Apart => 0.7f, Built.Strangers => words.Two || words.Described(WordKind.Two) ? 0.7f : 0.3f, _ => 1f };
                if (slots.Count > 2 && !words.Many)
                    (sure, why) = (sure * (slots.Any(Hers) && slots.Any(His) ? 0.8f : 0.55f), $"{why}; it does not say it is for {slots.Count}");
                if (scene.Pieces.Where(p => p.Emote.Loops).GroupBy(p => p.Option).Max(o => o.Select(p => p.Emote).Distinct().Count()) > 3 && !words.Many)
                    (sure, why) = (sure * 0.3f, $"{why}; it has many more");
                if (words.AloneForSure || !words.Two && (words.Says(WordKind.Solo) || slots.Any(s => s.Pieces.All(p => p.O.Has(WordKind.Solo)))))
                    (sure, why) = (sure * (words.Deed && !words.AloneForSure ? 0.6f : 0.4f), $"{why}; it sounds like one for one person");
                if (scene.Silent)
                    (sure, why) = (sure * 0.6f, $"{why}; the others with it say who plays what");
                if (words.Lists && !words.Two)
                    (sure, why) = (sure * 0.45f, $"{why}; it has a name for each");
                break;
        }

        if (words.MarkedSolo)
            (sure, why) = (sure * 0.15f, $"{why}; it is marked as one for one person");
        if (words.Says(WordKind.Creature))
            (sure, why) = (sure * (built == Built.Named ? 0.85f : 0.4f), $"{why}; the other may be no person");
        return (sure, why);
    }

    /// <summary>
    /// For adults unless its own name is plainly an everyday one, and nothing round it says otherwise. Doubt: only because beside a plain "cuddle" stands a word that is not known, which can be
    /// somebody's name as well as anything else. What an animation shows can settle that.
    /// </summary>
    private static (bool Adult, string Why, bool Doubt) ForAdults(Scene scene, SceneWords words)
    {
        // One out of a pack stands for itself, also when it is a group of its own there; otherwise everything the mod has is about this one animation. Where its files lie often says what they were called first.
        var pack = scene.Pack || scene.Mod.Scenes > Few;
        var names = scene.Pieces.SelectMany(p => new[] { p.G, p.O }).Distinct().ToList();
        var lewd = words.Titles.Concat(names).Distinct().Select(n => LewdIn(n, () => scene.Mod.Counts)).FirstOrDefault(w => w != null)
            ?? LewdIn(scene.Pieces.SelectMany(p => p.Said).Distinct(StringComparer.Ordinal))
            ?? LewdIn(scene.Pieces.SelectMany(p => p.Files.Values).Distinct(StringComparer.Ordinal), places: true)
            ?? (pack ? null : scene.Pieces.Select(p => p.Mod).Distinct().Select(m => m.Lewd).FirstOrDefault(w => w != null));
        if (lewd != null)
            return (true, $"\"{lewd}\" is for adults", false);

        // Its own name: the option's where it has one, otherwise the mod's.
        return ByName(words.Titles[0], names);
    }

    /// <summary> Whether an animation is an everyday one by its title alone: for one that a pair sends, of which no more is said. One with a word beside "cuddle" that is not known, as somebody's name,
    /// is as well: how the two move settles that, as the clips do for the user's own (<see cref="Settle.Adults"/>). </summary>
    public static bool IsEveryday(string title)
    {
        var name = new Phrase(title);
        return LewdIn(name, () => false) == null && ByName(name, []) is { Adult: false } or { Doubt: true };
    }

    /// <summary> By what an animation is called, and what the options are that it is made of. </summary>
    private static (bool Adult, string Why, bool Doubt) ByName(Phrase name, List<Phrase> names)
    {
        var open = name.Tokens.Where((t, i) => !name.IsLabel(i) && t.Depth < 2).ToList();

        // "Hug Pound": something two do for adults, whatever stands beside it. Not "hold" and "spoon", which are of every day too.
        if (names.Append(name).SelectMany(n => n.Tokens.Where((t, i) => !n.IsLabel(i))).FirstOrDefault(t => t.Is(WordKind.Act) && !t.Is(WordKind.Mild | WordKind.Everyday | WordKind.Two)) is { Text: not null } act)
            return (true, $"\"{act.Text}\" can be for adults", false);

        var strange = open.FirstOrDefault(t => t.Kind == WordKind.None).Text;
        if (open.FirstOrDefault(t => t.Is(WordKind.Everyday) && !t.Is(WordKind.Mild)) is { Text: not null } plain)
        {
            // Also what its options are called: "Cuddles" with one that says more.
            strange ??= names.SelectMany(n => n.Tokens.Where((t, i) => !n.IsLabel(i) && t is { Depth: < 2, Kind: WordKind.None })).FirstOrDefault().Text;
            return strange == null ? (false, $"\"{plain.Text}\" is an everyday word", false) : (true, $"\"{strange}\" beside \"{plain.Text}\" can be anything", true);
        }

        // "Sleeping" and "Dance" can be the beginning of anything: only with nothing strange beside them, nor a word for one of the two ("Sleeping Bottom"). And a carry has to say which:
        // "Standing Carry" and "Wall Carry" are mostly none of every day.
        if (strange == null && !open.Exists(t => t.Depth == 0 && t.Is(Words.Side)) && open.FirstOrDefault(t => t.Is(WordKind.Everyday) && !t.Text.StartsWith("carr", StringComparison.Ordinal)) is { Text: not null } mild)
            return (false, $"\"{mild.Text}\" is an everyday word, and no other word is strange", false);
        for (var i = 0; strange == null && i + 1 < open.Count; i++)
            if (open[i].Text is "hold" or "holding" && open[i + 1].Text is "hand" or "hands" || open[i].Text is "lap" && open[i + 1].Text is "pillow" or "cat" || open[i].Text is "princess" or "bridal" && open[i + 1].Text.StartsWith("carr", StringComparison.Ordinal))
                return (false, $"\"{open[i].Text} {open[i + 1].Text}\" is an everyday thing", false);
        return (true, "nothing says it is an everyday one", false);
    }
}
