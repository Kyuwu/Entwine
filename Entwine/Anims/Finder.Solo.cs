using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Entwine.Anims;

/// <summary> Why something may be a dance: nothing says so, the emote it stands in for is one of the game's, or it is called one. </summary>
internal enum DanceBy : byte { Nothing, Emote, Name }

internal static partial class Finder
{
    /// <summary>
    /// What one person can play by themselves, by names alone: the files of one option for one emote. <paramref name="Anim"/> has that one part and no name yet, for what it is called hangs on what else of
    /// its mod there is (<see cref="TitleOf(Lone, bool, bool, bool)"/>). Whether it really is for one, and something to look at, its clip has to say (<see cref="LoneLook"/>).
    /// </summary>
    /// <param name="Option"> The option it is out of: what else is in there is the same thing on another emote, or another one. </param>
    /// <param name="Set"> What it is a make or a pose of: its option in a pack, its group in a mod of many things, otherwise its mod. </param>
    /// <param name="Told"> Its words say that it is for one. </param>
    /// <param name="Good"> How good it is to be the one that is shown. </param>
    internal sealed record Lone(FoundAnim Anim, string Option, string Set, bool Told, DanceBy Dance, float Good)
    {
        /// <summary> What its option, its group and its mod are called; empty for the group and the name of a pack, where these say nothing about any one of them. And everything that has that name. </summary>
        public required string OfOption { get; init; }
        public required string OfGroup { get; init; }
        public required string OfMod { get; init; }
        public required string Family { get; init; }

        public AnimPart Part => Anim.Parts[0];
    }

    /// <summary>
    /// Everything in the mods that may be for one person: what no animation for two has (<paramref name="taken"/>, by a mod's folder and a file in it), and what is no half of one by its words. Every mod
    /// is looked through once more for it, and the animations for two are none of its business.
    /// </summary>
    public static List<Lone> Alone(IReadOnlyList<ModFiles> mods, Func<string, string, bool> taken, CancellationToken stop = default, Action<string>? left = null)
    {
        var sorted = mods.OrderBy(m => m.Folder, StringComparer.OrdinalIgnoreCase).ThenBy(m => m.Folder, StringComparer.Ordinal).ToArray();
        var makers = Makers(mods);
        var made = new List<Lone>[sorted.Length];
        Parallel.For(0, sorted.Length, new ParallelOptions { MaxDegreeOfParallelism = ModFiles.AFew.MaxDegreeOfParallelism, CancellationToken = stop }, i =>
        {
            try
            {
                made[i] = AloneIn(sorted[i], taken, makers);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                made[i] = [];
                left?.Invoke($"a mod whose names cannot be read ({e.GetType().Name} in {e.TargetSite?.Name})");
            }
        });

        // Two with the same words keep an id each, as those for two do.
        var ids = new HashSet<string>(StringComparer.Ordinal);
        return [.. made.SelectMany(m => m).Select(l =>
        {
            var id = l.Anim.Id;
            for (var n = 0; !ids.Add(id); n++)
                id = Id($"{l.Anim.Id}|{Words.Squeeze(l.Anim.Variants[0].Note)}|{n}");
            return l with { Anim = l.Anim with { Id = id } };
        })];
    }

    private static List<Lone> AloneIn(ModFiles mod, Func<string, string, bool> taken, HashSet<string> makers)
    {
        var read = new ModRead(mod);
        if (read.Pieces.Count == 0)
            return [];

        read.Scenes = Scenes(read).Count;
        var packs = read.Pieces.GroupBy(p => p.Group).Where(g => IsPack([.. g])).Select(g => g.Key).ToHashSet();
        var wide = read.Scenes > Few || packs.Count > 1;
        string SetOf(Piece p) => packs.Contains(p.Group) ? $"{p.Group}/{p.Option}" : wide ? $"{p.Group}" : "";
        var used = read.Pieces.Where(p => p.Files.Values.Any(f => taken(mod.Folder, f))).ToHashSet();
        var sets = used.Select(SetOf).ToHashSet(StringComparer.Ordinal);

        // A pack whose options have names of their own is only a list, whatever it is called. Where they are "Idle 1" and "Idle 2", or only emotes, it says what they are.
        var lists = read.Pieces.Where(p => packs.Contains(p.Group) && p.O.Tokens.Where((t, i) => t.Depth < 2 && !p.O.Mentions.Any(m => i >= m.First && i <= m.Last)).Any(SaysWhat)).Select(p => p.Group).ToHashSet();

        var made = new List<Lone>();
        foreach (var option in read.Pieces.GroupBy(p => (p.Group, p.Option)))
        {
            // One of a pack is not called what the pack is called, and neither is a group in a mod of many things. What is left over of something for two is a make or a stage of it.
            var (pieces, first) = (option.ToList(), option.First());
            var (pack, own) = (packs.Contains(first.Group), wide && first.Group >= 0);
            Phrase[] names = pack ? [first.O] : own ? [first.G, first.O] : [read.Name, first.G, first.O];
            if (!ForOne(names, pack ? first.G : Phrase.Empty, out var told) || sets.Contains(SetOf(first)) && !told)
                continue;

            var scene = new Scene { Mod = read, Pieces = pieces, Title = pack ? first.O : own ? first.G : null, Pack = pack || own };
            var (adult, adultWhy, _) = ForAdults(scene, new SceneWords(scene));
            if (!adult && DoubtIn(names) is { } doubt)
                (adult, adultWhy) = (true, doubt);
            var says = names.Any(SaysDance) || !told && SaysDance(first.G);
            var list = lists.Contains(first.Group);
            var (group, whole) = (first.Group < 0 || list ? "" : NameIn(first.G, scene, !own, makers), wide || list ? "" : NameIn(read.Name, scene, false, makers));
            var listed = Listed(first.O, pieces);
            foreach (var piece in pieces.Where(p => !used.Contains(p)))
            {
                var part = new AnimPart(mod.Folder, piece.Path, piece.Emote, piece.Files, PartSide.Unknown, 0f, "") { Starts = piece.Starts ?? new Dictionary<int, string>(), MadeFor = piece.Meant.Own };
                var words = NameIn(listed.GetValueOrDefault(piece.Emote) ?? WithoutEmote(first.O, piece.Emote), scene, !pack, makers);
                var anim = new FoundAnim
                {
                    Id = Id($"{Words.Squeeze(mod.Author)}|{KnownAs(read.Name)}|{(first.Group < 0 ? "" : $"{KnownAs(first.G)}|{KnownAs(first.O)}")}|{piece.Emote.Key}|1"), Mod = mod.Folder, ModName = mod.Name, Author = mod.Author, Maker = MakerOf(scene), Name = "", Pack = pack || wide, Alone = told,
                    Sure = told ? 0.9f : 0.7f, Why = told ? "its words say that it is for one" : "nothing says that it is for two", Adult = adult, AdultWhy = adultWhy, Variants = [new AnimVariant(first.O.Text.Trim(), [part])],
                };
                made.Add(new Lone(anim, $"{mod.Folder}|{first.Group}|{first.Option}", $"{mod.Folder}|{SetOf(first)}", told, says ? DanceBy.Name : IsDance(piece.Emote) && !told ? DanceBy.Emote : DanceBy.Nothing, Good([piece]))
                {
                    OfOption = words, OfGroup = group, OfMod = whole, Family = $"{mod.Folder}|{(list ? $"{first.Group}/{first.Option}" : wide ? $"{first.Group}" : "")}",
                });
            }
        }

        return made;
    }

    // ---- for one, or half of something for two ----

    /// <summary> What is done to somebody who stands there, besides the words that are known for it. </summary>
    private static readonly HashSet<string> ToSomebody = new(StringComparer.Ordinal) { "kabedon" };

    /// <summary> Something two do that one can do as well: "Grind", "Clap", "Make It Bounce". </summary>
    private static readonly HashSet<string> ForOneToo = new(StringComparer.Ordinal) { "grind", "grinding", "clap", "clapping", "bounce", "bouncing", "hold", "thigh", "thighs", "fingering" };

    /// <summary> With one of these "sub" and "dom" are how somebody looks and not whose half it is: a "Subby" idle, but not "[Sub] Idle". </summary>
    private static readonly HashSet<string> Looks = new(StringComparer.Ordinal) { "idle", "idles", "pose", "poses", "stance" };

    private static bool IsLook(Phrase name, SideWord side) => IsRank(side.Label) && name.Tokens[side.At].Depth == 0 && name.Tokens.Any(t => t.Depth == 0 && Looks.Contains(t.Text));

    /// <summary> False when its names say that somebody else belongs to it. <paramref name="round"/>: what the group of a pack is called, which is about all of them. <paramref name="told"/>: they say that nobody does. </summary>
    private static bool ForOne(Phrase[] names, Phrase round, out bool told)
    {
        var words = names.SelectMany(n => n.Tokens.Where((_, i) => !IsOfEmote(n, i))).ToList();
        var self = words.Any(t => t.Depth == 0 && (t.Text != "solo" && Words.AloneForSure(t.Text) || t.Text is "pillow" or "jerking"));
        told = self || words.Concat(round.Tokens).Any(t => t.Text is "solo" or "solos");

        // "Dom-Hum/Sub-Lean", "[Dom&Sub]", "M x F", "Partner 2": whoever is alone in there is one of them. One side only is a half as well, but for what nobody needs another for.
        var sides = names.SelectMany(n => n.Sides.Where(s => s.Side != PartSide.Unknown && !IsLook(n, s))).Select(s => s.Side).Distinct().Count();
        if (sides > (self ? 1 : 0) || names.Any(n => n.Match.Count > 1 || n.Sides.Any(s => s.Side == PartSide.Unknown && s.Number > 0)))
            return false;
        if (told)
            return true;

        // "Step On Me": somebody has to lie there.
        for (var i = 1; i < words.Count; i++)
            if (words[i - 1].Text == "on" && words[i].Text is "me" or "you" or "him" or "her")
                return false;

        // Neither the other one is there nor the monster, and of a 69 only half would be. A dance can be called anything.
        var dance = names.Append(round).Any(SaysDance);
        return !words.Any(t => t.Is(WordKind.Many | WordKind.Two) || t.Is(WordKind.Act) && !dance && !ForOneToo.Contains(t.Text) || ToSomebody.Contains(t.Text) || t is { Kind: WordKind.Number, Text: "69" }) && !round.Tokens.Any(t => t.Is(WordKind.Many | WordKind.Act))
            && !(words.Any(t => t.Is(WordKind.Creature)) && names.Any(n => LewdIn(n, () => false) != null));
    }

    /// <summary> What one emote of several is, between brackets: "(Tease-Hum/Wave-Lean)". It says nothing about the others. </summary>
    private static bool IsOfEmote(Phrase name, int token)
        => name.Tokens[token].Depth == 1 && !name.IsLabel(token) && token + 1 < name.Tokens.Count && name.IsLabel(token + 1) && name.Text.AsSpan(name.Tokens[token].End, name.Tokens[token + 1].Start - name.Tokens[token].End).Trim() is "-" or ":";

    /// <summary>
    /// What makes one for adults that has an everyday name, over what is asked of one for two: a word in any of its names that is not known, as that can be anything ("Slow Dance" with "Bare"), and a lap
    /// or a pole anywhere in them. Null for nothing.
    /// </summary>
    private static string? DoubtIn(Phrase[] names)
    {
        foreach (var word in names.SelectMany(n => n.Tokens.Where((t, i) => t.Depth < 2 && !n.IsLabel(i))))
        {
            if (word.Text is "lap" or "laps" or "pole" or "poles")
                return $"\"{word.Text}\" can be for adults";
            if (word.Kind == WordKind.None)
                return $"\"{word.Text}\" can be anything";
        }

        return null;
    }

    // ---- dances ----

    /// <summary> An emote that is a dance in the game. </summary>
    private static bool IsDance(EmoteId emote) => emote.Key.StartsWith("emote/dance", StringComparison.Ordinal) || emote.Key == "emote_sp/sp44";

    /// <summary> Words that say so, besides "dance" itself. </summary>
    private static readonly HashSet<string> DanceWords = new(StringComparer.Ordinal)
    {
        "waltz", "waltzing", "tango", "ballroom", "twerk", "twerking", "twerks", "samba", "salsa", "disco", "headbang", "headbanger", "headbanging", "choreo", "choreography", "ballet", "vibe", "vibes", "vibecheck", "groove", "boogie", "jive", "juke", "shuffle",
    };

    private static bool SaysDance(Phrase name) => name.Tokens.Where((_, i) => !name.IsLabel(i)).Any(t => t.Text.StartsWith("danc", StringComparison.Ordinal) || t.Text.EndsWith("dance", StringComparison.Ordinal) || DanceWords.Contains(t.Text));

    // ---- names ----

    /// <summary> True for a name that says what it is, and does not only tell one make from another or count: "Smile", "Slower", "Pose 2". </summary>
    internal static bool IsName(string name) => new Phrase(name).Tokens.Any(SaysWhat);

    private static bool SaysWhat(Token word)
    {
        const WordKind empty = Words.Variant | Words.Side | Words.Sex | WordKind.Who | WordKind.Tool | WordKind.Join | WordKind.Number;
        return (!word.Is(empty) || word.Text is "subby" or "submissive" or "dominant") && !Countable.Contains(word.Text) && word.Text.Length > 1;
    }

    /// <summary> True for a name that a hundred others could have: "Idle", "Sitting Pose 3". </summary>
    private static bool IsBare(string name) => new Phrase(name).Tokens.All(t => Countable.Contains(t.Text) || t.Is(WordKind.Number | WordKind.Join) || t.Text is "pose" or "poses");

    /// <summary> Words that say which one it is only with a number behind them: "Dance 8". </summary>
    private static readonly HashSet<string> Countable = new(StringComparer.Ordinal) { "dance", "dances", "idle", "idles", "sit", "sits", "sitting", "chair", "bed", "ground", "stand", "standing", "cpose", "gsit", "set" };

    /// <summary> The words of a name that say what it is. One that is called like an emote of the game it does not stand in for has that in it: "Love Heart Plus [Ball Dance]". </summary>
    private static string NameIn(Phrase name, Scene scene, bool option, HashSet<string> makers)
    {
        var words = Clean(name, scene, option, makers);
        var first = Enumerable.Range(0, name.Tokens.Count).FirstOrDefault(i => name.Tokens[i] is { Depth: 0 } t && !t.Is(WordKind.Number), -1);
        return words.Length > 0 && name.Mentions.FirstOrDefault(m => m.First == first && m is { Loose: false, Key: not null }) is { } like && !scene.Pieces.Exists(p => like.Means(p.Emote))
            ? $"{Written(name, [.. Enumerable.Range(like.First, like.Last - like.First + 1)])} {words}" : words;
    }

    /// <summary> "Hip shake - hum" without the emote at its end. </summary>
    private static Phrase WithoutEmote(Phrase name, EmoteId emote)
        => name.Mentions.LastOrDefault() is { Loose: true, First: > 0 } last && last.Last == name.Tokens.Count - 1 && last.Means(emote) && name.Text[..name.Tokens[last.First].Start].TrimEnd() is var before && before.EndsWith('-') ? new Phrase(before) : name;

    /// <summary> "Sway + Fan + Smoke (Idle 3-4-5)" has a name for each of its emotes, in order, and so has "Nap 1&amp;2, Yawn". Empty where there are not as many names as emotes. </summary>
    private static Dictionary<EmoteId, Phrase> Listed(Phrase name, List<Piece> pieces)
    {
        var made = new Dictionary<EmoteId, Phrase>();
        var open = Enumerable.Range(0, name.Tokens.Count).Where(i => name.Tokens[i].Depth == 0 && !name.IsLabel(i)).ToList();
        var names = new List<string>();
        for (var i = 0; i < open.Count; i++)
        {
            // What stands between brackets in the middle of a name parts nothing.
            var token = name.Tokens[open[i]];
            var between = i == 0 ? "" : name.Text[name.Tokens[open[i - 1]].End..token.Start];
            between = between.AsSpan().IndexOfAny('(', '[', '{') >= 0 ? " " : between;
            var number = token.Kind == WordKind.Number;
            if (i > 0 && !between.Contains(',') && !between.Contains('+') && !(number && between.Contains('&')))
                names[^1] += between + name.Text[token.Start..token.End];
            else if (i > 0 && number)
                names.Add(names[^1].TrimEnd("0123456789".ToCharArray()) + name.Text[token.Start..token.End]);
            else if (i > 0 || !number)
                names.Add(name.Text[token.Start..token.End]);
            else
                names.Add("");
        }

        var emotes = new List<EmoteId>();
        foreach (var mention in name.Mentions.Where(m => !m.Loose))
        {
            var spoken = mention.Numbers.Length == 0 ? pieces.Where(p => mention.Means(p.Emote)).Select(p => p.Emote) : mention.Numbers.Select(n => pieces.Find(p => p.Emote.Place == mention.Place && p.Emote.Number == n)?.Emote ?? new EmoteId(mention.Place, n, ""));
            emotes.AddRange(spoken.Where(e => !emotes.Contains(e)).ToList());
        }

        for (var i = 0; names.Count > 1 && names.Count == emotes.Count && i < names.Count; i++)
            made[emotes[i]] = new Phrase(names[i]);
        return made;
    }

    /// <summary>
    /// What one is called: like its mod, or its group in a mod of many things, or its option in a pack. Where that has <paramref name="several"/>, the words of its option or its group set it apart, if
    /// no other of them has these (<paramref name="option"/>, <paramref name="group"/>).
    /// </summary>
    internal static string TitleOf(Lone lone, bool several, bool option, bool group)
    {
        var whole = lone.OfMod.Length > 0 ? lone.OfMod : lone.OfGroup.Length > 0 ? lone.OfGroup : lone.OfOption;
        foreach (var (words, only) in new[] { (lone.OfOption, option), (lone.OfGroup, group) })
        {
            // "A - Relaxed" of poses that are counted by letters.
            var tokens = new Phrase(words).Tokens;
            var own = tokens.Count > 1 && tokens[0].Text.Length == 1 && !tokens[0].Is(WordKind.Number) ? words[tokens[1].Start..] : words;
            if (!several || !only || own.Length == 0 || whole.Contains(own, StringComparison.OrdinalIgnoreCase))
                continue;

            // "Dance 8" is only good behind the name of its mod.
            if (!own.Contains(whole, StringComparison.OrdinalIgnoreCase) && whole.Length + own.Length < NameLength + 2 && (IsName(own) || tokens.Any(t => t.Is(WordKind.Number)) && tokens.Any(t => Countable.Contains(t.Text))))
                whole = $"{whole} {own}";
            else if (IsName(own))
                whole = own;
            else
                continue;
            break;
        }

        // A size at the end is that of one make, and "Lean Idle F&M Idle" without the bodies has one word twice. "Idle" of somebody: whose.
        var said = Shorten(whole).Trim(' ', ',', '-', '+', '&').Replace("Idle Idle", "Idle", StringComparison.OrdinalIgnoreCase);
        while (said.LastIndexOf(' ') is var last and > 0 && Words.Squeeze(said[last..]) is var end && (end == "mega" || Words.Of(end) is var kind && (kind & WordKind.Size) != 0 && kind != 0))
            said = said[..last].TrimEnd(' ', ',', '-');
        if (Words.Squeeze(said).Length == 0)
            said = EmoteNames.Name(lone.Part.Emote);
        return IsBare(said) && lone.Anim.Maker.Length > 1 && lone.Anim.Maker.Length + said.Length < NameLength ? $"{lone.Anim.Maker} {said}" : said;
    }

    /// <summary>
    /// Gives every one a name that is there once, also among the <paramref name="taken"/> ones of those for two: several of one mod are counted, as its makes are not. And one that says nothing.
    /// </summary>
    internal static List<FoundAnim> NamedAlone(IEnumerable<(FoundAnim Anim, bool Dance)> anims, HashSet<string> taken)
    {
        var (made, dances, others) = (new List<FoundAnim>(), 0, 0);
        var counted = new Dictionary<(string, string), int>();
        foreach (var (anim, dance) in anims.OrderBy(a => Counting(a.Anim.Title), StringComparer.OrdinalIgnoreCase).ThenBy(a => a.Anim.Mod, StringComparer.Ordinal).ThenBy(a => a.Anim.Place).ThenBy(a => a.Anim.Parts[0].Emote.Number).ThenBy(a => a.Anim.Id, StringComparer.Ordinal))
        {
            var nth = counted[(anim.Mod, anim.Title)] = counted.GetValueOrDefault((anim.Mod, anim.Title)) + 1;
            var name = OnlyName(nth == 1 ? anim : anim with { Title = string.Create(CultureInfo.InvariantCulture, $"{anim.Title} {nth}") }, taken);
            made.Add(anim with { Name = name, Cover = string.Create(CultureInfo.InvariantCulture, $"{(dance ? "Dance" : "Solo")} {(dance ? ++dances : ++others)}") });
        }

        return made;
    }

    /// <summary> A name as it is put in order: "Dance 10" behind "Dance 2". </summary>
    private static string Counting(string name) => Regex.Replace(name, "[0-9]+", number => number.Value.PadLeft(6, '0'));
}
