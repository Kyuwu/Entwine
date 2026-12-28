using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Entwine.Anims;

/// <summary>
/// Finds the animations for two or more in Penumbra mods, from the mods' own lists alone: no animation file is opened. A mod says nowhere which of its files belong
/// together, so it is read from how it is built (two emotes in one option, two options on one emote, two groups, two mods) and from its words. Every find says how
/// sure it is and why. The same mods always give the same list, in the same order.
/// </summary>
internal static partial class Finder
{
    /// <summary> What is less sure than this is no find at all. </summary>
    private const float Least = 0.2f;

    /// <summary> No mod has so many files for emotes in options of their own, and no name so many letters that count: what goes on for longer is cut, so that no list can keep this busy. </summary>
    private const int MostPieces = 4000, MostLetters = 160;

    /// <summary> Every animation for two or more in <paramref name="mods"/>, the surest first, with names that are there once. What has the same name in several mods is one. </summary>
    public static List<FoundAnim> Find(IReadOnlyList<ModFiles> mods, CancellationToken stop = default, Action<string>? left = null) => Named(Together(Each(mods, stop, left)));

    /// <summary>
    /// The same, but each as its own mod has it: names alone do not say that two are one, and whoever can open their files looks at those (<see cref="Makes"/>). The names are not made
    /// different here (<see cref="Named"/>). One mod that nobody could foresee is left out, with the kind of error to <paramref name="left"/>, and the others go on. Not which mod: its name may be for adults, and people pass logs on.
    /// </summary>
    public static List<FoundAnim> Each(IReadOnlyList<ModFiles> mods, CancellationToken stop = default, Action<string>? left = null)
    {
        // Each mod for itself, and the finds put together in the order of the folders, whichever was done first.
        var sorted = mods.OrderBy(m => m.Folder, StringComparer.OrdinalIgnoreCase).ThenBy(m => m.Folder, StringComparer.Ordinal).ToArray();
        var made = new (List<Draft> Drafts, Half? Half)[sorted.Length];
        Parallel.For(0, sorted.Length, new ParallelOptions { MaxDegreeOfParallelism = ModFiles.AFew.MaxDegreeOfParallelism, CancellationToken = stop },
            i => made[i] = Try(() => InMod(sorted[i], stop), ([], null)));

        var drafts = made.SelectMany(m => m.Drafts).ToList();
        foreach (var pair in made.Select(m => m.Half).OfType<Half>().GroupBy(h => h.Key, StringComparer.Ordinal))
            if (Try(() => Joined([.. pair]) is { } scene ? Build(scene) : null, null) is { } draft)
                drafts.Add(draft);

        var makers = Try(() => Makers(mods), []);
        return Ordered(drafts.Select(d => Try(() => Finish(d, makers), null)).OfType<(FoundAnim, int[])>());

        T Try<T>(Func<T> act, T otherwise)
        {
            try
            {
                return act();
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                left?.Invoke($"a mod whose names cannot be read ({e.GetType().Name} in {e.TargetSite?.Name})");
                return otherwise;
            }
        }
    }

    /// <summary> The animations of one mod, or the part of one it is when it has none by itself. </summary>
    private static (List<Draft> Drafts, Half? Half) InMod(ModFiles mod, CancellationToken stop)
    {
        var read = new ModRead(mod);
        if (read.Pieces.Count == 0)
            return ([], null);

        var drafts = new List<Draft>();
        var scenes = Scenes(read);
        read.Scenes = scenes.Count;
        foreach (var scene in scenes)
        {
            stop.ThrowIfCancellationRequested();
            if (Build(scene) is { } draft)
                drafts.Add(draft);
        }

        return (drafts, drafts.Count == 0 ? Half.Of(read) : null);
    }

    /// <summary> One file for each body on one emote, from one option: what an animation is put together from. </summary>
    private sealed class Piece
    {
        public required ModRead Mod;
        public required int Group, Option;
        public required Phrase G, O;
        public required EmoteId Emote;
        public required SortedDictionary<int, string> Files;

        /// <summary> The way into it that the same option has. </summary>
        public IReadOnlyDictionary<int, string>? Starts;
        public required bool OnAtFirst;

        /// <summary> The side its words give it, if any, and where that was read. </summary>
        public SideWord? Side;
        public string SideFrom = "";

        public PartSide Way => Side?.Side ?? PartSide.Unknown;

        private List<string>? marks, sorts, names;
        private string? called;

        /// <summary> What tells it from the other makes, and its option's name without signs: kept, for many are held against many. </summary>
        public List<string> Marks => marks ??= [.. G.Marks, .. O.Marks];

        /// <summary> Of these the sorts of a make (size, pace, sound, stage), without its own body; and the words nobody knows, that name a pose or a look. </summary>
        public List<string> Sorts => sorts ??= [.. O.Tokens.Where((t, i) => t.Is(WordKind.Size | WordKind.Pace | WordKind.Sound | WordKind.Stage | WordKind.Look | WordKind.Number) && !t.Is(WordKind.Race | Words.Sex) && !O.IsLabel(i)).Select(t => t.Text)];
        public List<string> Names => names ??= [.. O.Core.Select(t => t.Text)];
        public string Called => called ??= Words.Squeeze(O.Text);

        /// <summary> What its option and its group say about themselves; for a mix of switches, what each of them says. </summary>
        public IEnumerable<string> Said
        {
            get
            {
                if (Group < 0)
                    return [];
                var group = Mod.Files.Groups[Group];
                return Option < group.Options.Count ? [group.Options[Option].Description, group.Description] : group.Options.Select(o => o.Description).Append(group.Description);
            }
        }

        public string Path => Group < 0 ? "" : $"{Mod.Files.Groups[Group].Name.Trim()} > {O.Text.Trim()}";

        private (int Own, int Other)? bodies;

        /// <summary> The bodies it is for, and those its partner's option should be for, by its words; 0 where they do not say. </summary>
        public (int Own, int Other) Meant => bodies ??= ReadBodies() is var (own, other) && own != 0 ? (own | Joined, other) : (own, other);

        /// <summary> The bodies of the options that were made one with this ("Standard F" into "Standard M"): it is for them as well. </summary>
        public int Joined;

        /// <summary>
        /// "Tall x Standard" on the one who takes can be meant both ways: whoever gives first, as is the custom, or itself first. Null as long as nobody has settled which.
        /// </summary>
        public bool? SelfFirst
        {
            get => selfFirst;
            set => (selfFirst, bodies) = (value, null);
        }

        private bool? selfFirst;

        /// <summary> True when <see cref="SelfFirst"/> makes a difference. </summary>
        public bool BothWays
        {
            get
            {
                SelfFirst = null;
                return O.Match.Count == 2 && Way == PartSide.Takes && Meant == (0, 0) && Halves(O) is var two && Bodies.Of(two.First, Mod.Sorted) != Bodies.Of(two.Second, Mod.Sorted);
            }
        }

        private (int Own, int Other) ReadBodies()
        {
            // "Giver (for Hyur)": its own. "Tall M giver: with Standard F", "Standard F for Tall F": the partner's comes behind the small word.
            var own = Bodies.Of(G.Match.Count == 2 ? [] : G.Tokens, Mod.Sorted);
            var halves = Halves(O);
            var (first, second) = (Bodies.Of(halves.First, Mod.Sorted), Bodies.Of(halves.Second, Mod.Sorted));
            if (G.Match.Count == 2 && O.Match.Count != 2 && first == 0 && second == 0)
                return Of(Halves(G), 0);
            if (O.Match.Count == 2)
                return Of(halves, own);

            // "Giving (Tall F)" with "Midlander F" in it: no body is both, so what the group says is about the partner, for all of its options. But an "M" alone can be the size of anything.
            if (first != 0 && own != 0 && second == 0 && G.Match.Count == 0)
            {
                if (!O.Tokens.Any(t => Bodies.TryRead(t.Text, out var word) && (word.Kind & (WordKind.Race | WordKind.Size)) != 0))
                    return ((first & own) != 0 ? first & own : own, 0);
                return (first, Mod.SpeaksOfPartner(this, own) ? own : 0);
            }
            return (first != 0 ? first : own, second);

            // "A x B" is the giver first by custom, but a group for one of the two often puts its own first.
            (int, int) Of((List<Token> First, List<Token> Second) two, int group)
            {
                var (a, b) = (Bodies.Of(two.First, Mod.Sorted), Bodies.Of(two.Second, Mod.Sorted));
                if (a == b || group != 0 && (group & a) != 0 && (group & b) == 0 || group == 0 && Way != PartSide.Takes)
                    return (a, b);
                if (group != 0 && (group & b) != 0 && (group & a) == 0 || !OneSided)
                    return (b, a);

                // "Standard M giver: Standard M x Standard MF": both halves have the group's bodies, but only one has no others.
                if (group != 0 && a != 0 && b != 0 && (a & ~group) == 0 != ((b & ~group) == 0))
                    return (a & ~group) == 0 ? (a, b) : (b, a);
                return SelfFirst switch { true => (a, b), false => (b, a), _ => (0, 0) };
            }
        }

        /// <summary> Its option is one part, by its own name or its group's. </summary>
        private bool OneSided => O.OneSide != null || G.OneSide != null;

        private static (List<Token> First, List<Token> Second) Halves(Phrase phrase)
        {
            var at = 0;
            while (at < phrase.Tokens.Count && phrase.Tokens[at].Text is not ("x" or "with" or "for" or "vs"))
                at++;
            return ([.. phrase.Tokens.Take(at)], [.. phrase.Tokens.Skip(at + 1)]);
        }

        /// <summary> True for a piece of the same option. </summary>
        public bool With(Piece other) => Mod == other.Mod && Group == other.Group && Option == other.Option;
    }

    /// <summary> A mod with its names taken apart and its files sorted by emote. </summary>
    private sealed class ModRead
    {
        public readonly ModFiles Files;
        public readonly Phrase Name;

        /// <summary> The lines of its description, each for itself: one line often tells who plays what. </summary>
        public readonly IReadOnlyList<Phrase> Lines;

        public readonly List<Piece> Pieces = [];

        /// <summary> It sorts bodies into "standard" ones and others. </summary>
        public readonly bool Sorted;

        /// <summary> How many animations it may have. </summary>
        public int Scenes = 1;

        private string? lewd;
        private bool looked;

        /// <summary> The first word for adults anywhere in the mod's names, its tags and what it says about itself; null when there is none. </summary>
        public string? Lewd
        {
            get
            {
                if (looked)
                    return lewd;

                looked = true;
                return lewd = Files.Groups.SelectMany(g => g.Options.Select(o => o.Name).Append(g.Name)).Distinct(StringComparer.Ordinal).Take(400).Select(n => Named(n))
                    .Append(Name).Concat(Files.Tags.Select(Named)).Select(n => LewdIn(n, () => Counts)).FirstOrDefault(w => w != null)
                    ?? LewdIn([Files.Author])
                    ?? LewdIn(Files.Groups.SelectMany(g => g.Options.Select(o => o.Description).Append(g.Description)).Prepend(Files.Description).Distinct(StringComparer.Ordinal).Take(400));
            }
        }

        /// <summary> Its options are counted up past 69, so that this number in front of one says nothing about it. </summary>
        public bool Counts => Files.Groups.SelectMany(g => g.Options.Select(o => o.Name).Append(g.Name)).Any(n => n.TrimStart(' ', '[', '(', '#', '0') is var name && (name.StartsWith("68", StringComparison.Ordinal) || name.StartsWith("70", StringComparison.Ordinal)) && !(name.Length > 2 && char.IsAsciiDigit(name[2])));

        public ModRead(ModFiles files)
        {
            Files = files;
            Name = Named(files.Name);
            Add(-1, -1, Phrase.Empty, files.Default, true);
            for (var g = 0; g < files.Groups.Count; g++)
            {
                var group = files.Groups[g];
                var (options, containers) = (group.Options, group.Containers);
                if (!options.Any(o => o.Files.Count > 0) && !containers.Any(o => o.Files.Count > 0))
                    continue;

                var name = Named(group.Name);
                for (var o = 0; o < options.Count; o++)
                    Add(g, o, name, options[o], group.OnAtFirst(o));
                for (var c = 0; c < containers.Count; c++)
                    Add(g, options.Count + c, name, containers[c], c == 0);
            }

            Sorted = Pieces.Any(p => p.O.Tokens.Concat(p.G.Tokens).Any(t => t.Text is "standard" or "standart" or "std"));
            DropRepeats();
            JoinBodies();
            Lines = Pieces.Count == 0 ? [] : files.Description.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(60)
                .Select(l => new Phrase(l.Length > MostLetters * 2 ? l[..(MostLetters * 2)] : l)).ToArray();
        }

        private static Phrase Named(string name) => new(name.Length > MostLetters ? name[..MostLetters] : name);

        /// <summary> True when some option of a piece's group is for a body that the group's own name leaves out. </summary>
        public bool SpeaksOfPartner(Piece piece, int group)
        {
            if (!partners.TryGetValue(piece.Group, out var known))
                partners[piece.Group] = known = Pieces.Any(p => p.Group == piece.Group && p.O.Match.Count == 0 && p.O.Has(WordKind.Race | WordKind.Size) && Bodies.Of(p.O.Tokens, Sorted) is var own and not 0 && (own & group) == 0);
            return known;
        }

        private readonly Dictionary<int, bool> partners = [];

        /// <summary> Everything of the option a piece is out of. They stand side by side. </summary>
        public IEnumerable<Piece> InOption(Piece piece)
        {
            var at = Pieces.IndexOf(piece);
            while (at > 0 && Pieces[at - 1].With(piece))
                at--;
            for (; at < Pieces.Count && Pieces[at].With(piece); at++)
                yield return Pieces[at];
        }

        private void Add(int g, int o, Phrase group, ModOption option, bool on)
        {
            if (option.Files.Count == 0 || Pieces.Count >= MostPieces)
                return;

            var byEmote = new Dictionary<EmoteId, SortedDictionary<int, string>>();
            var order = new List<EmoteId>();
            Dictionary<EmoteId, SortedDictionary<int, string>>? starts = null;
            foreach (var (game, local) in option.Files)
            {
                if (EmoteNames.TryReadStart(game, out var of, out var into) && !Bodies.TakesNoPart(of))
                {
                    starts ??= [];
                    if (!starts.TryGetValue(into, out var ways))
                        starts[into] = ways = [];
                    ways.TryAdd(of, local);
                    continue;
                }

                if (!EmoteNames.TryRead(game, out var race, out var emote) || Bodies.TakesNoPart(race))
                    continue;
                if (!byEmote.TryGetValue(emote, out var files))
                {
                    byEmote[emote] = files = [];
                    order.Add(emote);
                }

                files.TryAdd(race, local);
            }

            if (order.Count == 0)
                return;

            var words = g < 0 ? Phrase.Empty : Named(option.Name);
            foreach (var emote in order.OrderBy(e => e.Place).ThenBy(e => e.Number).ThenBy(e => e.Key, StringComparer.Ordinal).Take(MostPieces - Pieces.Count))
                Pieces.Add(new Piece { Mod = this, Group = g, Option = o, G = group, O = words, Emote = emote, Files = byEmote[emote], Starts = starts?.GetValueOrDefault(emote), OnAtFirst = on });
        }

        /// <summary> What the mod has without any option is often in its options once more. </summary>
        private void DropRepeats()
        {
            foreach (var start in Pieces.Where(p => p.Group < 0).ToArray())
            {
                var chosen = Pieces.Where(p => p.Group >= 0 && p.Emote == start.Emote).SelectMany(p => p.Files.Values).ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (chosen.Count > 0 && start.Files.Values.All(chosen.Contains))
                    Pieces.Remove(start);
            }
        }

        /// <summary>
        /// Options that are one body each ("M Midlander", "F Midlander") are one piece with a file for each body. Not those of another size: the partner's options
        /// ask for it ("with Tall M").
        /// </summary>
        private void JoinBodies()
        {
            var first = new Dictionary<string, List<Piece>>(StringComparer.Ordinal);
            for (var i = 0; i < Pieces.Count; i++)
            {
                var piece = Pieces[i];
                if (piece.Group < 0 || !piece.O.Has(WordKind.Race | Words.Sex) && !piece.G.Has(WordKind.Race | Words.Sex) || piece.O.Match.Count > 0)
                    continue;

                // "Tall taker x Elezen giver" is two bodies in one option, not one of them.
                if (piece.O.Tokens.Any(t => t.Text is "x" or "vs") && InOption(piece).Count(p => p.Emote.Loops) > 1)
                    continue;

                var key = $"{Bare(piece.G)}|{Bare(piece.O)}|{piece.Emote.Key}";
                if (!first.TryGetValue(key, out var same))
                    first[key] = same = [];
                if (same.FirstOrDefault(s => !s.Files.Keys.Any(piece.Files.ContainsKey) && !SexOnly(s, piece)) is { } into)
                {
                    foreach (var (race, file) in piece.Files)
                        into.Files[race] = file;
                    into.OnAtFirst |= piece.OnAtFirst;
                    into.Joined |= Bodies.Of(into.O.Tokens, Sorted) | Bodies.Of(piece.O.Tokens, Sorted);
                    Pieces.RemoveAt(i--);
                }
                else
                {
                    same.Add(piece);
                }
            }
        }

        /// <summary> "F" and "M", and nothing more: maybe one body each, maybe the two who play. The mod's own name decides. </summary>
        private bool SexOnly(Piece a, Piece b)
            => Name.Has(WordKind.Act | WordKind.Two) && SexOf(a) != SexOf(b) && OnlySex(a) && OnlySex(b);

        private bool OnlySex(Piece piece)
            => SexOf(piece) != 0 && !piece.O.Has(WordKind.Race | WordKind.Size | Words.Side) && !piece.G.Has(WordKind.Race | WordKind.Size | Words.Side) && InOption(piece).Count(p => p.Emote.Loops) == 1;

        private static string Bare(Phrase phrase) => string.Join(' ', phrase.Tokens.Where(t => t.Is(WordKind.Size) || !t.Is(WordKind.Race | Words.Sex | WordKind.Join)).Select(t => t.Text));
    }

    /// <summary> The one sex an option is for by its own name, or by its group's. </summary>
    private static WordKind SexOf(Piece piece) => piece.O.Match.Count > 0 || piece.G.Match.Count > 0 ? WordKind.None : piece.O.Has(Words.Sex) ? Sex(piece.O) : Sex(piece.G);

    /// <summary> The one sex a name speaks of, or none. </summary>
    private static WordKind Sex(Phrase phrase) => (phrase.Kinds & Words.Sex) is var sex and (WordKind.Male or WordKind.Female) ? sex : WordKind.None;

    /// <summary> The pieces of one animation, and what it is called by: the option in a mod full of animations, otherwise the mod, with the words that set it apart in there. </summary>
    private sealed class Scene
    {
        public required ModRead Mod;
        public required List<Piece> Pieces;

        /// <summary> The name it goes by, when that is not the mod's own. </summary>
        public Phrase? Title;

        /// <summary> What sets it apart from the mod's other animations, empty for a mod with only one. </summary>
        public string Key = "";

        /// <summary> One option out of many that have nothing to do with each other. </summary>
        public bool Pack;

        /// <summary> The others in the pack mostly say who plays what, and this one does not. </summary>
        public bool Silent;

        /// <summary> Two options of a pack, a part each. </summary>
        public bool Halves;
    }

    // ---- which pieces belong together ----

    private static List<Scene> Scenes(ModRead mod)
    {
        foreach (var piece in mod.Pieces)
            GiveSide(piece);
        ByVoice(mod.Pieces);

        var scenes = new List<Scene>();
        var rest = new List<Piece>();
        var groups = mod.Pieces.GroupBy(p => p.Group).Select(g => g.ToList()).ToList();
        var packs = groups.Any(IsPack);
        foreach (var pieces in groups)
        {
            if (!IsPack(pieces) && !(packs && IsSmallPack(pieces)))
            {
                rest.AddRange(pieces);
                continue;
            }

            // Mostly an option each; but "[Dom] Name" and "[Sub] Name" are one.
            var options = pieces.Select(p => p.O).Distinct().ToList();
            var tell = options.Count(o => o.Played.Count >= 2) * 5 > options.Count * 2;
            var halves = InTwoOptions(pieces);
            foreach (var option in pieces.GroupBy(p => p.O.OneSide is { Side: not PartSide.Unknown } ? KeyOf(p.O) : halves.TryGetValue(p.Option, out var half) ? $"#{half}" : $"#{p.Option}"))
                if (option.Select(p => p.Option).Distinct().Count() == 1 || halves.ContainsKey(option.First().Option) || Whole(option.ToList()))
                    scenes.Add(new Scene { Mod = mod, Pieces = option.ToList(), Title = option.First().O, Key = KeyOf(option.First().O), Pack = true, Silent = tell && option.All(p => p.Side == null), Halves = halves.ContainsKey(option.First().Option) });
        }

        // Groups that have everything of an animation in them, each with a name of its own.
        var whole = new Dictionary<string, (Phrase Title, List<Piece> Pieces)>(StringComparer.Ordinal);
        var loose = new List<Piece>();
        foreach (var group in rest.GroupBy(p => p.Group))
        {
            var pieces = group.ToList();
            var key = KeyOf(pieces[0].G);
            if (key.Length == 0 || !Whole(pieces))
                loose.AddRange(pieces);
            else if (whole.TryGetValue(key, out var same))
                same.Pieces.AddRange(pieces);
            else
                whole[key] = (pieces[0].G, pieces);
        }

        if (whole.Count >= 2 || whole.Count == 1 && Whole(loose))
        {
            foreach (var (key, (title, pieces)) in whole)
                scenes.AddRange(ByOption(new Scene { Mod = mod, Pieces = pieces, Title = title, Key = key }));
            if (Whole(loose))
                scenes.AddRange(ByOption(new Scene { Mod = mod, Pieces = loose }));
        }
        else if (rest.Count > 0)
        {
            scenes.AddRange(ByOption(new Scene { Mod = mod, Pieces = rest }));
        }

        return scenes;
    }

    /// <summary>
    /// A group whose options have nothing to do with each other: they are for different emotes and none is a part, or each says itself who plays what.
    /// </summary>
    private static bool IsPack(List<Piece> pieces)
    {
        var options = pieces.GroupBy(p => p.Option).Select(o => o.ToList()).ToList();
        if (options.Count < 2)
            return false;

        var tell = options.Count(o => o[0].O.Played.Count >= 2 && o.Count(p => p.Emote.Loops) >= 2);
        if (tell >= 2 || tell == 1 && options.Count <= 3)
            return true;

        var kinds = options.Select(o => string.Join(' ', o.Where(p => p.Emote.Loops).Select(p => p.Emote.Key))).Where(k => k.Length > 0).Distinct(StringComparer.Ordinal).Count();
        var parts = options.Count(o => o[0].O.OneSide != null || Sex(o[0].O) != 0 || o[0].Side != null);
        return kinds >= 3 && parts * 2 < options.Count;
    }

    /// <summary> In a mod that has such groups, also one of a few options that each have everybody in them, on emotes of their own. </summary>
    private static bool IsSmallPack(List<Piece> pieces)
    {
        var options = pieces.Where(p => p.Emote.Loops).GroupBy(p => p.Option).Select(o => o.Select(p => p.Emote.Key).Distinct().ToList()).ToList();
        return options.TrueForAll(o => o.Count >= 2) && options.Select(o => string.Join(' ', o)).Distinct(StringComparer.Ordinal).Count() == options.Count && pieces.TrueForAll(p => p.Group >= 0 && KeyOf(p.O).Length > 0 && p.O.OneSide == null);
    }

    /// <summary>
    /// Two options of a pack that have the same name but for "(pose 1)" and "(pose 2)", or for what one does and what is done to the other ("sitting", "sat on"), at one place:
    /// a part each. Gives both the number of the first of them. Only two: three poses are three to choose from.
    /// </summary>
    private static Dictionary<int, int> InTwoOptions(List<Piece> pieces)
    {
        var made = new Dictionary<int, int>();
        var forTwo = pieces.Where(p => p.Emote.Loops).GroupBy(p => p.Option).Any(o => o.Count() > 1);
        var single = pieces.Where(p => p.Emote.Loops && p.O.OneSide == null).GroupBy(p => p.Option).Where(o => o.Count() == 1).Select(o => o.First()).GroupBy(p => (KeyOf(p.O), p.Emote.Place));
        foreach (var same in single)
        {
            if (same.Key.Item1.Length == 0 || same.ToList() is not [var a, var b] || a.Files.Values.SequenceEqual(b.Files.Values, StringComparer.OrdinalIgnoreCase))
                continue;

            ByVoice([a, b]);
            if (a.Way != PartSide.Unknown && b.Way != PartSide.Unknown && a.Way != b.Way || forTwo && PoseNumber(a.O) is var one and > 0 && PoseNumber(b.O) is var two and > 0 && one != two)
                (made[a.Option], made[b.Option]) = (a.Option, a.Option);
        }

        return made;
    }

    /// <summary> True when the pieces hold two parts or more: both sides, two numbered people, or an option with two emotes. </summary>
    private static bool Whole(List<Piece> pieces)
    {
        var loops = pieces.Where(p => p.Emote.Loops).ToList();
        if (loops.Any(p => p.Way == PartSide.Gives) && loops.Any(p => p.Way == PartSide.Takes))
            return true;
        if (loops.Where(p => p.Way == PartSide.Unknown && p.Side is { Number: > 0 }).Select(p => p.Side!.Value.Number).Distinct().Count() >= 2)
            return true;
        return loops.GroupBy(p => (p.Group, p.Option)).Any(o => o.Select(p => p.Emote).Distinct().Count() >= 2);
    }

    /// <summary> Splits a mod's one group of options where they are different animations by their own words ("Cuddle", "Kiss"), each with every part. </summary>
    private static IEnumerable<Scene> ByOption(Scene scene)
    {
        var whole = By(Deed);

        // Or by all of their words, where every option is one part and each animation has emotes of its own.
        if (whole.Count < 2)
        {
            whole = By(KeyOf);

            // One of them, and what is left is an animation as well: only its two options are not spelled alike.
            if (whole.Count == 1 && scene.Pieces.Except(whole[0].Value).ToList() is { Count: > 0 } left && Whole(left) && KeyOf(TitleOf(left)) is { Length: > 0 } other && other != whole[0].Key)
                whole.Add(new(other, left));
            var emotes = whole.SelectMany(k => k.Value.Select(p => p.Emote).Distinct()).ToList();
            if (emotes.Count != emotes.Distinct().Count() || whole.Any(k => k.Value.Any(p => p.O.OneSide == null)))
                return [scene];
        }

        if (whole.Count < 2)
            return [scene];

        List<KeyValuePair<string, List<Piece>>> By(Func<Phrase, string> name)
        {
            var kept = new Dictionary<string, List<Piece>>(StringComparer.Ordinal);
            foreach (var piece in scene.Pieces)
            {
                var key = name(piece.O);
                if (!kept.TryGetValue(key, out var same))
                    kept[key] = same = [];
                same.Add(piece);
            }

            return kept.Where(k => k.Key.Length > 0 && Whole(k.Value)).ToList();
        }

        return whole.Select(k => new Scene { Mod = scene.Mod, Pieces = k.Value, Title = TitleOf(k.Value), Key = scene.Key.Length > 0 ? $"{scene.Key}/{k.Key}" : k.Key });
    }

    /// <summary> The option with the fewest words that are not about the animation itself: the best name among many makes of one. </summary>
    private static Phrase TitleOf(List<Piece> pieces) => pieces.Select(p => p.O).MinBy(o => o.Tokens.Count)!;

    /// <summary> What two people do in an animation, by its words, and its number where it has one behind them: "cuddle", "choke 2". </summary>
    private static string Deed(Phrase phrase)
    {
        var words = new List<string>();
        for (var i = 0; i < phrase.Tokens.Count; i++)
        {
            var token = phrase.Tokens[i];
            if (phrase.IsLabel(i) || !token.Is(WordKind.Act | WordKind.Everyday) || token.Is(Words.Variant | Words.Side))
                continue;

            words.Add(token.Text);
            if (i + 1 < phrase.Tokens.Count && phrase.Tokens[i + 1].Kind == WordKind.Number && phrase.Tokens[i + 1].Text.Length <= 2 && !phrase.IsLabel(i + 1))
                words.Add(phrase.Tokens[i + 1].Text.TrimStart('0'));
        }

        return string.Join(' ', words);
    }

    /// <summary> The words that name something, as a key: the same for a new version of it, or for another body. </summary>
    private static string KeyOf(Phrase phrase)
    {
        var words = new List<string>();
        var core = phrase.Core.Select(t => t.Start).ToHashSet();
        for (var i = 0; i < phrase.Tokens.Count; i++)
        {
            if (core.Contains(phrase.Tokens[i].Start))
                words.Add(phrase.Tokens[i].Text);
            else if (words.Count > 0 && phrase.Tokens[i].Kind == WordKind.Number && phrase.Tokens[i].Depth == 0 && !phrase.IsLabel(i) && core.Contains(phrase.Tokens[i - 1].Start))
                words.Add(phrase.Tokens[i].Text.TrimStart('0'));
        }

        return string.Join(' ', words);
    }

    /// <summary>
    /// What an animation is called, to know it by. Where the words that name something are one or none, those beside it count too that otherwise only tell one make from another: a "foot job"
    /// is no "hand job", and "Giving Head" is something.
    /// </summary>
    private static string KnownAs(Phrase phrase)
    {
        var key = KeyOf(phrase);
        if (key.Contains(' '))
            return key;

        var drop = WordKind.Join | WordKind.Number | WordKind.Version | WordKind.Tool | (key.Length > 0 ? Words.Variant & ~WordKind.Look | Words.Side | Words.Sex | WordKind.Who : WordKind.None);
        var core = phrase.Core.Select(t => t.Start).ToHashSet();
        var words = phrase.Tokens.Where((t, i) => core.Contains(t.Start) || t.Depth == 0 && !phrase.IsLabel(i) && !t.Is(drop)).Select(t => t.Text).ToList();
        return words.Count > 0 ? string.Join(' ', words) : Words.Squeeze(phrase.Text);
    }

    // ---- sides ----

    /// <summary> Which side a piece is, by the words nearest to it: its option, its group, the mod's name, the lines of its description. </summary>
    private static void GiveSide(Piece piece)
    {
        if (Told(piece.O, piece) is { } own)
            (piece.Side, piece.SideFrom) = (own, "its option");
        else if (piece.O.OneSide is { } side && Alone(piece) && !(side.Side == PartSide.Unknown && piece.G.OneSide is { Side: not PartSide.Unknown }))
            (piece.Side, piece.SideFrom) = (side, "its option");
        else if (Told(piece.G, piece) is { } group)
            (piece.Side, piece.SideFrom) = (group, "its group");
        else if (piece.G.OneSide is { } whole)
            (piece.Side, piece.SideFrom) = (whole, "its group");
        else if (Told(piece.Mod.Name, piece) is { } name)
            (piece.Side, piece.SideFrom) = (name, "the mod's name");
        else
            foreach (var line in piece.Mod.Lines)
                if (Told(line, piece) is { } said)
                {
                    (piece.Side, piece.SideFrom) = (said, "the mod's description");
                    break;
                }
    }

    /// <summary> The side a name gives an emote. A name with one side only and several of the mod's emotes gives it to none of them: "Dom Cowgirl [Gsit 1 2]". </summary>
    private static SideWord? Told(Phrase phrase, Piece piece)
    {
        foreach (var played in phrase.Played)
        {
            if (!Phrase.Speaks(played.Emotes, piece.Emote))
                continue;
            if (phrase.Played.Count == 1 && piece.Mod.Pieces.Exists(p => p.Emote != piece.Emote && p.Emote.Loops && Phrase.Speaks(played.Emotes, p.Emote)))
                return null;
            return played.Side;
        }

        return null;
    }

    /// <summary> Sides out of two options or groups that need each other: one "eats", the other "is eaten". Only for pieces nothing else gave a side. </summary>
    private static void ByVoice(List<Piece> pieces)
    {
        if (pieces.Any(p => p.Side != null || p.Group < 0))
            return;

        var said = pieces.SelectMany(p => p.O.Tokens.Concat(p.G.Tokens).Select(t => (Piece: p, t.Text, Verb: Words.Verb(t.Text)))).Where(s => s.Verb.Does != 0).ToLookup(s => s.Verb.Stem, StringComparer.Ordinal);
        foreach (var verb in said)
            foreach (var one in verb.Take(64))
                if (one.Piece.Side == null && verb.Take(64).Any(two => two.Verb.Does == -one.Verb.Does && !two.Piece.With(one.Piece) && (two.Piece.Emote != one.Piece.Emote || two.Piece.Group == one.Piece.Group)))
                    (one.Piece.Side, one.Piece.SideFrom) = (new SideWord(0, one.Verb.Does > 0 ? PartSide.Gives : PartSide.Takes, 0.75f, one.Text, 0), "its option");
    }

    /// <summary> A side in an option's name is that of its files when they are for one emote, or when another option of the group is the other side. </summary>
    private static bool Alone(Piece piece)
    {
        var own = piece.O.OneSide;
        return piece.Mod.InOption(piece).Count(p => p.Emote.Loops) <= 1 || piece.Mod.Pieces.Any(p => p.Group == piece.Group && p.Option != piece.Option && p.O.OneSide is { } theirs && theirs.Side != own?.Side);
    }

    // ---- two mods, a part each ----

    /// <summary> A mod that is only one part of an animation, by its own name: "Bench cuddle [Top]", or "[M]" and "[F]" of something two do. </summary>
    private sealed record Half(ModRead Mod, SideWord Side, string Key)
    {
        public static Half? Of(ModRead mod)
        {
            var bySex = mod.Name.Match.Count == 0 && mod.Name.Has(WordKind.Act | WordKind.Two) ? Sex(mod.Name) : WordKind.None;
            var said = mod.Name.OneSide ?? bySex switch
            {
                WordKind.Male => new SideWord(0, PartSide.Gives, 0.6f, "M", 0),
                WordKind.Female => new SideWord(0, PartSide.Takes, 0.6f, "F", 0),
                _ => (SideWord?)null,
            };
            if (said is not { } side || KeyOf(mod.Name) is not { Length: > 0 } key || mod.Pieces.Any(p => p.Side is { } own && own.Side != side.Side))
                return null;

            return new Half(mod, side, $"{Words.Squeeze(mod.Files.Author)}|{key}");
        }
    }

    private static Scene? Joined(Half[] halves)
    {
        if (halves.Select(h => (h.Side.Side, h.Side.Number)).Distinct().Count() < 2)
            return null;

        foreach (var half in halves)
            foreach (var piece in half.Mod.Pieces)
                if (piece.Side == null)
                    (piece.Side, piece.SideFrom) = (half.Side, "the mod's name");
        return new Scene { Mod = halves[0].Mod, Pieces = halves.SelectMany(h => h.Mod.Pieces).ToList() };
    }
}
