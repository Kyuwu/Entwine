using System;
using System.Collections.Generic;
using System.Linq;

namespace Entwine.Anims;

internal static partial class Finder
{
    private const int MostPeople = 6, MostVariants = 128, MostEmotes = 64;

    /// <summary> One person of an animation: the emote, the side as far as it is known, and every piece that can be it. </summary>
    private sealed class Slot
    {
        public required EmoteId Emote;
        public PartSide Side;
        public float SideSure;
        public string Label = "";
        public int Number;
        public required List<Piece> Pieces;

        /// <summary> Somebody plays another pose here than in the first pick, and could as well: never the make that is shown. </summary>
        public bool Choice;
    }

    /// <summary> An animation before it has its name for the list. </summary>
    private sealed class Draft
    {
        public required Scene Scene;
        public required List<AnimVariant> Variants;
        public required float Sure;
        public required string Why;
        public required bool Adult;
        public required string AdultWhy;
        public required bool Doubt, Alone, Crowd;
    }

    private static Draft? Build(Scene scene)
    {
        var words = new SceneWords(scene);
        var sets = Slots(scene, words, out var built, out var why);
        if (sets.Count == 0)
            return null;

        // At another place there can be one more or less: that is not the same animation once more.
        var variants = new List<(AnimVariant Variant, float Good)>();
        foreach (var set in sets.Where(s => s.Count == sets[0].Count))
        {
            SettleSides(set, words);
            var choice = set.Any(s => s.Choice) ? 10f : 0f;
            variants.AddRange(Variants(set, words.ByMouth).Select(v => (v.Variant, v.Good - choice)));
        }

        if (variants.Count == 0)
            return null;

        var (sure, because) = Sureness(scene, words, sets[0], built, why);
        if (sure < Least)
            return null;

        // The best first, the rest as the mod has them; the same files twice are one.
        var best = 0;
        for (var i = 1; i < variants.Count; i++)
            if (variants[i].Good > variants[best].Good)
                best = i;
        var seen = new HashSet<ulong>();
        var made = variants.Skip(best).Take(1).Concat(variants).Where(v => seen.Add(Print(v.Variant))).Select(v => v.Variant).Take(MostVariants).ToList();
        var (adult, adultWhy, doubt) = ForAdults(scene, words);
        var crowd = !words.Many && scene.Pieces.Where(p => p.Emote.Loops).GroupBy(p => (p.Mod, p.Group, p.Option)).Any(o => o.Select(p => p.Emote).Distinct().Count() > made[0].Parts.Count);
        return new Draft { Scene = scene, Variants = made, Sure = sure, Why = because, Adult = adult, AdultWhy = adultWhy, Doubt = doubt, Crowd = crowd, Alone = words.AloneForSure || words.Says(WordKind.Creature) || words.MarkedSolo };
    }

    /// <summary> A number for who plays which files: the same for two makes that are the same thing under two names. </summary>
    internal static ulong Print(AnimVariant variant)
    {
        // FNV-1a: the same on every computer, unlike the hash codes of strings.
        var hash = 14695981039346656037ul;
        foreach (var part in variant.Parts)
        {
            Add(part.Mod);
            foreach (var (race, file) in part.Files)
            {
                hash = (hash ^ (uint)race) * 1099511628211ul;
                Add(file);
            }
        }

        return hash;

        void Add(string text)
        {
            foreach (var c in text)
                hash = (hash ^ char.ToLowerInvariant(c)) * 1099511628211ul;
            hash = (hash ^ '|') * 1099511628211ul;
        }
    }

    // ---- who is in it ----

    /// <summary> How the parts were told apart: what that is worth is up to <see cref="Sureness"/>. </summary>
    private enum Built
    {
        /// <summary> Every part has a word for its side. </summary>
        Named,

        /// <summary> People by number: "Partner 1" and "Partner 2". </summary>
        Numbered,

        /// <summary> A man's and a woman's part on one emote. </summary>
        BySex,

        /// <summary> "Pose 1" and "Pose 2" on one emote. </summary>
        Poses,

        /// <summary> One part has a word for its side, the other is what is left. </summary>
        HalfNamed,

        /// <summary> Two emotes in one option, and nothing that says who is who. </summary>
        Together,

        /// <summary> Two emotes out of different options. </summary>
        Apart,

        /// <summary> Two emotes, each in a group with a name of its own: most of the time two animations for one. </summary>
        Strangers,
    }

    /// <summary>
    /// The people of an animation, as one set of slots for each place it can be played at; the first is the main one. Empty when there are not two.
    /// </summary>
    private static List<List<Slot>> Slots(Scene scene, SceneWords words, out Built built, out string why)
    {
        built = Built.Named;
        why = "each part is named";
        var pieces = Usable(scene, words);
        var emotes = pieces.Select(p => p.Emote).Distinct().ToList();
        if (emotes.Count > MostEmotes)
            return [];

        var loops = scene.Pieces.Where(p => p.Emote.Loops).ToList();
        List<Piece> Of(EmoteId emote, PartSide side) => pieces.Where(p => p.Emote == emote && p.Way == side).ToList();

        // More than two, and an option that has everybody of one side at once: with each part of the other side that has an emote of its own.
        var sets = new List<List<Slot>>();
        if (words.Many)
        {
            foreach (var (side, other) in new[] { (PartSide.Gives, PartSide.Takes), (PartSide.Takes, PartSide.Gives) })
                foreach (var several in pieces.Where(p => p.Way == side).GroupBy(p => (p.Mod, p.Group, p.Option)).Select(o => o.Select(p => p.Emote).Distinct().OrderBy(e => ToldAt(pieces, e)).ToList()).Where(e => e.Count is >= 2 and < MostPeople).DistinctBy(e => string.Join(' ', e.Select(k => k.Key))))
                    foreach (var one in emotes.Where(e => !several.Contains(e) && Of(e, other).Count > 0))
                        sets.Add([.. several.Select(e => One(Of(e, side))), One(Of(one, other))]);
            if (sets.Count > 0)
                return sets;
        }

        // Both sides on one emote: everybody picks an option of their own. On several emotes: the same thing at another place, or further along.
        foreach (var emote in emotes)
            if (Of(emote, PartSide.Gives) is { Count: > 0 } give && Of(emote, PartSide.Takes) is { Count: > 0 } take)
                sets.Add([.. People(give), .. People(take)]);
        if (sets.Count > 0)
        {
            foreach (var set in sets.Where(s => s.Count > 2 && !words.Many).ToArray())
                sets[sets.IndexOf(set)] = [set[0], set.First(s => s.Side != set[0].Side)];
            return sets;
        }

        // A side for each emote.
        var gives = emotes.Where(e => Of(e, PartSide.Gives).Count > 0).OrderBy(e => ToldAt(pieces, e)).ToList();
        var takes = emotes.Where(e => Of(e, PartSide.Takes).Count > 0).OrderBy(e => ToldAt(pieces, e)).ToList();
        if (gives.Count > 0 && takes.Count > 0)
        {
            if (gives.Count + takes.Count is > 2 and <= MostPeople && OnePlace(gives, takes) && AllAtOnce(pieces, words))
                return [[.. gives.Select(e => One(Of(e, PartSide.Gives))), .. takes.Select(e => One(Of(e, PartSide.Takes)))]];

            // As many of the one as of the other: the first with the first, at each place.
            var left = new List<EmoteId>(takes);
            foreach (var give in gives)
            {
                var with = left.FindIndex(t => t.Place == give.Place);
                if (with < 0 && !gives.Any(g => left.Any(t => t.Place == g.Place)))
                    with = left.Count > 0 ? 0 : -1;
                if (with < 0)
                    continue;

                sets.Add([One(Of(give, PartSide.Gives)), One(Of(left[with], PartSide.Takes))]);
                left.RemoveAt(with);
            }

            // An option for one body with another ("Big M x Big M") often has both parts in it and no word for either: they are who plays the same emotes elsewhere.
            foreach (var set in sets)
                foreach (var both in loops.Where(p => p.Side == null && set.Any(s => s.Emote == p.Emote)).GroupBy(p => (p.Mod, p.Group, p.Option)).Where(o => set.TrueForAll(s => o.Any(p => p.Emote == s.Emote))))
                    foreach (var slot in set)
                        slot.Pieces.AddRange(both.Where(p => p.Emote == slot.Emote).Take(1));

            // "Dom: Gsit 3, Sub: Gsit 1, 2": one of them has two to choose from.
            if (gives.Count == 1 && sets.Count == 1)
                sets.AddRange(left.Where(t => t.Place == sets[0][1].Emote.Place).Select(t => new List<Slot> { One(Of(gives[0], PartSide.Gives)), One(Of(t, PartSide.Takes), true) }));
            else if (takes.Count == 1 && sets.Count == 1)
                sets.AddRange(gives.Where(g => g != sets[0][0].Emote && g.Place == sets[0][0].Emote.Place).Select(g => new List<Slot> { One(Of(g, PartSide.Gives), true), One(Of(takes[0], PartSide.Takes)) }));
            return sets;
        }

        // People by number, on one emote or on one each.
        foreach (var emote in emotes)
        {
            var numbered = pieces.Where(p => p.Emote == emote && p.Side is { Side: PartSide.Unknown, Number: > 0 }).GroupBy(p => p.Side!.Value.Number).OrderBy(g => g.Key).ToList();
            if (numbered.Count is >= 2 and <= MostPeople)
                sets.Add([.. numbered.Select(g => One(g.ToList()))]);
        }

        if (sets.Count > 0)
        {
            (built, why) = (Built.Numbered, "the parts are numbered");
            return sets;
        }

        // A man's and a woman's, on the same emote and for the same bodies: so it is not one file for each body.
        foreach (var emote in emotes)
        {
            var him = pieces.Where(p => p.Emote == emote && SexOf(p) == WordKind.Male).ToList();
            var her = pieces.Where(p => p.Emote == emote && SexOf(p) == WordKind.Female).ToList();
            if (him.Count > 0 && her.Count > 0 && (words.Deed || words.Two) && (him[0].Files.Keys.Any(her[0].Files.ContainsKey) || !him[0].O.Has(WordKind.Race | WordKind.Size)))
                sets.Add([BySex(him, PartSide.Gives, "M"), BySex(her, PartSide.Takes, "F")]);
        }

        if (sets.Count > 0)
        {
            (built, why) = (Built.BySex, "a man's and a woman's part");
            return sets;
        }

        // "Pose 1" and "Pose 2" on one emote, of something two do.
        foreach (var emote in emotes.Where(_ => words.Deed || words.Two || scene.Halves))
        {
            // An option that has two emotes of its own is no part of anything: its number only tells one make from another.
            var poses = pieces.Where(p => p.Emote == emote && PoseNumber(p.O) > 0 && !pieces.Any(q => q != p && q.With(p))).GroupBy(p => PoseNumber(p.O)).OrderBy(g => g.Key).ToList();
            if (poses.Count == (words.Many ? 3 : 2))
                sets.Add([.. poses.Select(g => One(g.ToList()))]);
        }

        if (sets.Count > 0)
        {
            (built, why) = (Built.Poses, "two numbered poses on one emote");
            return sets;
        }

        return Unnamed(pieces, emotes, words, ref built, ref why);
    }

    /// <summary> The number of an option that is called "Pose 2" and nothing more, or has that between brackets behind its name; 0 for any other. </summary>
    private static int PoseNumber(Phrase option)
    {
        for (var i = 0; i + 1 < option.Tokens.Count; i++)
        {
            var (word, number) = (option.Tokens[i], option.Tokens[i + 1]);
            var alone = option.Tokens.Count == 2 || i > 0 && word.Depth == 1 && number.Depth == 1 && !option.IsLabel(i + 1) && option.Tokens[i - 1].Depth != 1 && (i + 2 == option.Tokens.Count || option.Tokens[i + 2].Depth != 1);
            if (alone && word.Text is "pose" or "position" or "part" or "animation" or "anim" && number.Is(WordKind.Number) && number.Text.Length <= 2)
                return int.Parse(number.Text, System.Globalization.CultureInfo.InvariantCulture);
        }

        return 0;
    }

    /// <summary> Where in its option's name an emote is spoken of: people name the main one first. </summary>
    private static int ToldAt(List<Piece> pieces, EmoteId emote)
        => pieces.First(p => p.Emote == emote).O.Mentions.FirstOrDefault(m => m.Means(emote))?.First ?? int.MaxValue;

    /// <summary> Nothing says who is who: the emotes at one place belong together. </summary>
    private static List<List<Slot>> Unnamed(List<Piece> pieces, List<EmoteId> emotes, SceneWords words, ref Built built, ref string why)
    {
        // One file on two emotes is one person, who can pick where.
        var sets = new List<List<Slot>>();
        var seen = new HashSet<(ModRead, int, int, string)>();
        emotes = emotes.Where(e => pieces.Where(p => p.Emote == e).Select(p => seen.Add((p.Mod, p.Group, p.Option, string.Join('|', p.Files.Values).ToLowerInvariant()))).ToList().TrueForAll(fresh => fresh)).ToList();
        if (emotes.Count < 2)
            return sets;

        Slot Any(EmoteId emote)
        {
            var own = pieces.Where(p => p.Emote == emote).ToList();
            var slot = One(own.Where(p => p.Way != PartSide.Unknown).ToList() is { Count: > 0 } sided ? sided : own);
            slot.Pieces = own;
            return slot;
        }

        // Three and more can be at two places at once: "Gsit 1/2, Hum". Only out of one option, or it is the same thing somewhere else.
        var whole = words.Many && emotes.Count is > 2 and <= MostPeople && pieces.GroupBy(p => (p.Mod, p.Group, p.Option)).Any(o => emotes.TrueForAll(e => o.Any(p => p.Emote == e)));
        foreach (var place in emotes.GroupBy(e => whole ? default : e.Place))
        {
            var here = place.ToList();
            if (here.Count < 2)
                continue;

            // Four and more, with no word for so many: two by two, as far as they are pairs.
            if (here.Count > (words.Many ? MostPeople : 3))
                sets.Add(here.Take(2).Select(Any).ToList());
            else
                sets.Add(here.Select(Any).ToList());
        }

        if (sets.Count == 0)
            sets.Add(emotes.Take(words.Many ? MostPeople : 2).Select(Any).ToList());

        var first = sets[0];
        var together = pieces.GroupBy(p => (p.Mod, p.Group, p.Option)).Any(o => first.All(s => o.Any(p => p.Emote == s.Emote)));
        var groups = first.Select(s => s.Pieces.Select(p => p.Group).ToHashSet()).ToList();

        // All on one side: a name that speaks of one of the two, and the other is somewhere else.
        if (first.All(s => s.Side != PartSide.Unknown))
        {
            foreach (var slot in first)
                (slot.Side, slot.SideSure, slot.Label) = (PartSide.Unknown, 0f, "");
        }

        if (first.All(s => s.Number > 0) && first.Select(s => s.Number).Distinct().Count() == first.Count)
        {
            (built, why) = (Built.Numbered, "the parts are numbered");
            return sets;
        }

        var names = first.Select(s => s.Pieces.Select(p => KeyOf(p.G)).Distinct().ToList()).ToList();
        built = first.Any(s => s.Side != PartSide.Unknown) ? Built.HalfNamed
            : together ? Built.Together
            : !groups[0].Overlaps(groups[1]) ? names.All(n => n is [{ Length: > 0 }]) && names[0][0] != names[1][0] ? Built.Strangers : Built.Apart
            : Built.Apart;
        why = built switch
        {
            Built.HalfNamed => "one part is named, the other is what is left",
            Built.Together => $"{first.Count} emotes at once",
            Built.Strangers => $"{first.Count} emotes, each with a name of its own",
            _ => $"{first.Count} emotes in options of their own",
        };
        return sets;
    }

    /// <summary> The files a scene can be made of: those that keep going, and of these only the ones its names speak of where they speak of enough. </summary>
    private static List<Piece> Usable(Scene scene, SceneWords words)
    {
        var loops = scene.Pieces.Where(p => p.Emote.Loops).ToList();
        var two = loops.Select(p => (p.Emote, p.Way, p.Side?.Number ?? 0, p.Way == PartSide.Unknown ? SexOf(p) : 0, PoseNumber(p.O))).Distinct().Count() >= 2;
        if (!two)
        {
            // Two emotes that are over by themselves, only where both have a side: a hug out of "comfort" and "sulk".
            var sided = scene.Pieces.Where(p => p.Way != PartSide.Unknown).ToList();
            return sided.Select(p => p.Way).Distinct().Count() == 2 ? sided : [];
        }

        // A way of standing about is for one, unless words say otherwise.
        var staying = loops.Where(p => p.Emote.Place != AnimPlace.Stand).ToList();
        if (staying.Count < loops.Count && staying.Select(p => p.Emote).Distinct().Count() >= 2)
            loops = staying;

        var named = loops.Where(p => p.Side != null || words.Names(p)).ToList();
        return named.Select(p => p.Emote).Distinct().Count() >= 2 ? named : loops;
    }

    private static bool OnePlace(List<EmoteId> a, List<EmoteId> b) => a.Concat(b).Select(e => e.Place).Distinct().Count() == 1;

    /// <summary> True when more than two play at once: the names say so, or the parts of one side differ by what they do ("Top Oral", "Top Vaginal"; "Dom 1", "Dom 2"). </summary>
    private static bool AllAtOnce(List<Piece> pieces, SceneWords words)
    {
        if (words.Many || pieces.Any(p => p.O.Played.Any(s => s.People > 1 && s.People == s.Emotes.Count)))
            return true;

        foreach (var side in pieces.Where(p => p.Way != PartSide.Unknown).GroupBy(p => p.Way))
        {
            var emotes = side.GroupBy(p => p.Emote).ToList();
            if (emotes.Count < 2)
                continue;

            // The numbers behind the side, or a deed for each emote that the others do not have.
            if (emotes.Select(e => e.First().Side!.Value.Number).Where(n => n > 0).Distinct().Count() == emotes.Count)
                return true;
            var deeds = emotes.Select(e => e.SelectMany(p => p.O.Tokens.Concat(p.G.Tokens)).Where(t => t.Is(WordKind.Act)).Select(t => t.Text).ToHashSet(StringComparer.Ordinal)).ToList();
            if (deeds.All(d => d.Count > 0) && !deeds.Any(a => deeds.Any(b => a != b && a.Overlaps(b))))
                return true;
        }

        return false;
    }

    private static IEnumerable<Slot> People(List<Piece> side)
    {
        var numbers = side.GroupBy(p => p.Side!.Value.Number).OrderBy(g => g.Key).ToList();
        return numbers.Count is >= 2 and <= 3 && numbers.All(g => g.Key > 0) ? numbers.Select(g => One(g.ToList())) : [One(side)];
    }

    private static Slot One(List<Piece> pieces, bool choice = false)
    {
        var side = pieces.Select(p => p.Side).FirstOrDefault(s => s != null);
        return new Slot { Emote = pieces[0].Emote, Side = side?.Side ?? PartSide.Unknown, SideSure = side is { Side: not PartSide.Unknown } known ? known.Sure : 0f, Label = side?.Label ?? "", Number = side?.Number ?? 0, Pieces = pieces, Choice = choice };
    }

    private static Slot BySex(List<Piece> pieces, PartSide side, string label)
        => new() { Emote = pieces[0].Emote, Side = side, SideSure = 0.6f, Label = label, Pieces = pieces };

    // ---- who does what ----

    /// <summary> Fills in the sides the words left open, and lowers how sure they are where the words can be meant both ways. </summary>
    private static void SettleSides(List<Slot> slots, SceneWords words)
    {
        foreach (var slot in slots)
        {
            // The one on top of a rider is the rider.
            var top = Words.Of(slot.Label.ToLowerInvariant()) is var kind && (kind & (WordKind.Top | WordKind.Bottom)) != 0 && !IsRank(slot.Label);
            if (top && words.Rides)
                (slot.Side, slot.SideSure) = (slot.Side == PartSide.Gives ? PartSide.Takes : PartSide.Gives, 0.6f);
            else if (words.ByMouth && !top && (kind & (WordKind.Gives | WordKind.Takes)) != 0)
                slot.SideSure = Math.Min(slot.SideSure, 0.5f);
        }

        if (slots.Count != 2)
        {
            // One is named, and the others are all on the other side of it.
            var known = slots.Where(s => s.Side != PartSide.Unknown).ToList();
            if (known.Count > 0 && known.Count < slots.Count && known.All(s => s.Side == known[0].Side))
                foreach (var slot in slots.Where(s => s.Side == PartSide.Unknown))
                    (slot.Side, slot.SideSure) = (Other(known[0].Side), 0.4f);
            return;
        }

        var (a, b) = (slots[0], slots[1]);
        if (a.Side == PartSide.Unknown && b.Side == PartSide.Unknown)
            ByBodies(a, b);

        // "Male" on one emote and "Female" on the other.
        if (a.Side == PartSide.Unknown && b.Side == PartSide.Unknown && OfOneSex(a) is var his and not WordKind.None && OfOneSex(b) is var hers and not WordKind.None && his != hers)
            foreach (var slot in slots)
                (slot.Side, slot.SideSure, slot.Label) = OfOneSex(slot) == WordKind.Male ? (PartSide.Gives, 0.5f, "M") : (PartSide.Takes, 0.5f, "F");

        // Nothing at all: of two poses at one place the first leads a little more often (44 of 70 where the names tell).
        if (a.Side == PartSide.Unknown && b.Side == PartSide.Unknown && a.Number == 0 && a.Emote.Place == b.Emote.Place && a.Emote.Number != b.Emote.Number)
        {
            (a.Side, b.Side) = a.Emote.Number < b.Emote.Number ? (PartSide.Gives, PartSide.Takes) : (PartSide.Takes, PartSide.Gives);
            (a.SideSure, b.SideSure) = (0.2f, 0.2f);
        }
        if (a.Side == PartSide.Unknown && b.Side != PartSide.Unknown)
            (a.Side, a.SideSure) = (Other(b.Side), b.SideSure * 0.8f);
        else if (b.Side == PartSide.Unknown && a.Side != PartSide.Unknown)
            (b.Side, b.SideSure) = (Other(a.Side), a.SideSure * 0.8f);
    }

    private static WordKind OfOneSex(Slot slot) => slot.Pieces.Select(SexOf).Distinct().ToList() is [var one] ? one : WordKind.None;

    /// <summary> "Dom" and "sub" say who leads, wherever they lie. </summary>
    private static bool IsRank(string label) => label.StartsWith("dom", StringComparison.OrdinalIgnoreCase) || label.StartsWith("sub", StringComparison.OrdinalIgnoreCase);

    private static PartSide Other(PartSide side) => side switch { PartSide.Gives => PartSide.Takes, PartSide.Takes => PartSide.Gives, _ => side };

    /// <summary> "M Big x F Tall": the first of the two gives, by custom; which files are whose shows from the bodies they are for. </summary>
    private static void ByBodies(Slot a, Slot b)
    {
        var (votes, count) = (0, 0);
        foreach (var one in a.Pieces)
        {
            if (b.Pieces.FirstOrDefault(one.With) is not { } two)
                continue;

            var match = one.O.Match.Count == 2 ? one.O.Match : one.G.Match;
            if (match.Count == 2)
            {
                var straight = Share(match[0], one) + Share(match[1], two);
                var crossed = Share(match[0], two) + Share(match[1], one);
                votes += Math.Sign(straight - crossed);
                count += straight != crossed ? 1 : 0;
            }
        }

        if (votes == 0)
        {
            // Only a man's file here and only a woman's there.
            votes = His(a) && Hers(b) ? 1 : His(b) && Hers(a) ? -1 : 0;
            if (votes == 0)
                return;

            (a.Side, b.Side) = votes > 0 ? (PartSide.Gives, PartSide.Takes) : (PartSide.Takes, PartSide.Gives);
            (a.SideSure, b.SideSure) = (0.4f, 0.4f);
            return;
        }

        (a.Side, b.Side) = votes > 0 ? (PartSide.Gives, PartSide.Takes) : (PartSide.Takes, PartSide.Gives);
        a.SideSure = b.SideSure = 0.5f + 0.2f * Math.Abs(votes) / Math.Max(1, count);
    }

    /// <summary> Files for men only, on an emote women have a file of their own for; and files for women only. </summary>
    private static bool His(Slot slot) => !EmoteNames.SameForAll(slot.Emote) && slot.Pieces.All(p => p.Files.Keys.All(r => !Bodies.IsFemale(r)));

    private static bool Hers(Slot slot) => slot.Pieces.All(p => p.Files.Keys.All(Bodies.IsFemale));

    private static float Share(BodyWord body, Piece piece) => (float)piece.Files.Keys.Count(body.Fits) / piece.Files.Count;

    // ---- the makes of it ----

    /// <summary> Every make the options give, each with a mark for how good a first pick it is. </summary>
    private static IEnumerable<(AnimVariant Variant, float Good)> Variants(List<Slot> slots, bool byMouth)
    {
        // Whoever has the most to choose from leads, and the others take what goes with it.
        var lead = 0;
        for (var i = 1; i < slots.Count; i++)
            if (slots[i].Pieces.Count > slots[lead].Pieces.Count)
                lead = i;

        if (slots.Count == 2)
            ReadBothWays(slots, byMouth);

        var count = 0;
        var used = new HashSet<Piece>();
        var more = new List<Piece[]>();
        var clash = new List<Piece[]>();
        foreach (var (at, first) in slots.Select((s, i) => (s, i)).OrderBy(s => s.i != lead).SelectMany(s => s.s.Pieces.Select(p => (s.i, p))))
        {
            // Then whatever nobody took yet, so that every file of the mod is in some make.
            if (at != lead && used.Contains(first))
                continue;
            if (++count > MostVariants * 2)
                yield break;

            var picked = new Piece[slots.Count];
            for (var i = 0; i < slots.Count; i++)
                picked[i] = i == at ? first : slots[i].Pieces.FirstOrDefault(first.With) ?? slots[i].Pieces.MaxBy(p => Goes(first, p))!;

            // One for other bodies than anybody here is goes last: names can be meant in more ways than these, so it is not left out.
            if (picked.Where((_, i) => i != at).All(p => !p.With(first) && Fit(first, p) < 0f))
            {
                clash.Add(picked);
                continue;
            }

            used.UnionWith(picked);
            yield return Made(picked, first);

            // The others that go with it just as well: another body of the partner, another pose of the hands. They come after the first pick of each.
            var there = 1 - at;
            if (slots.Count != 2 || picked[there].With(first) || more.Count >= MostVariants)
                continue;

            var like = Alike(first, picked[there]);
            foreach (var other in slots[there].Pieces)
                if (other != picked[there] && Alike(first, other) == like && more.Count < MostVariants)
                    more.Add(at == 0 ? [first, other] : [other, first]);
        }

        foreach (var picked in more)
            yield return Made(picked, picked[lead]);
        foreach (var picked in clash)
            yield return Made(picked, picked[lead]) is var (variant, good) ? (variant, good - 5f) : default;

        (AnimVariant, float) Made(Piece[] picked, Piece first)
        {
            var parts = new AnimPart[slots.Count];
            for (var i = 0; i < slots.Count; i++)
                parts[i] = new AnimPart(picked[i].Mod.Files.Folder, picked[i].Path, slots[i].Emote, picked[i].Files, slots[i].Side, slots[i].SideSure, slots[i].Label) { Starts = picked[i].Starts ?? new Dictionary<int, string>(), MadeFor = MadeFor(picked[i], slots[i], slots) };
            return (new AnimVariant(first.O.Text.Trim(), parts), Good(picked));
        }
    }

    /// <summary> Settles how "Tall x Standard" is meant on the one who takes: the way that has a partner for more of them, and otherwise whoever goes in first, as is the custom: of something done with the mouth that is the one who takes. </summary>
    private static void ReadBothWays(List<Slot> slots, bool byMouth)
    {
        foreach (var (slot, partner) in new[] { (slots[0], slots[1]), (slots[1], slots[0]) })
        {
            var open = slot.Pieces.Where(p => p.BothWays).Take(64).ToList();
            if (open.Count == 0)
                continue;

            float Fitting(bool self)
            {
                var sum = 0f;
                foreach (var piece in open)
                {
                    piece.SelfFirst = self;
                    sum += partner.Pieces.Take(64).Max(p => Fit(piece, p));
                }

                return sum;
            }

            var own = Fitting(true) - Fitting(false) is var better && better == 0f ? byMouth : better > 0f;
            foreach (var piece in slot.Pieces.Where(p => p.BothWays).ToList())
                piece.SelfFirst = own;
        }
    }

    /// <summary> What has to be the same for two pieces to go equally well with a third: how the bodies fit, and the sort, name and words they share. </summary>
    private static (float Fit, bool Twin, int Sorts, int Missing, int Names) Alike(Piece one, Piece other)
    {
        var sorts = Shared(one.Sorts, other.Sorts);
        return (Fit(one, other), Twin(one, other), sorts, one.Sorts.Count + other.Sorts.Count - 2 * sorts > 0 ? 1 : 0, Shared(one.Names, other.Names));
    }

    private static int Shared(List<string> a, List<string> b)
    {
        if (a.Count == 0 || b.Count == 0)
            return 0;

        var (left, same) = (new List<string>(b), 0);
        foreach (var word in a)
            same += left.Remove(word) ? 1 : 0;
        return same;
    }

    private static bool Twin(Piece one, Piece other) => one.Group != other.Group && one.Called.Length > 0 && one.Called == other.Called;

    /// <summary> The bodies a part is made for. Of "A x B" with both in one option, A gives. </summary>
    private static int MadeFor(Piece piece, Slot slot, List<Slot> slots)
    {
        var (own, other) = piece.Meant;
        return piece.O.Match.Count == 2 && piece.Side == null ? slots.Count == 2 && slot.Side != PartSide.Unknown && slot.SideSure >= 0.4f ? slot.Side == PartSide.Gives ? own : other : 0 : own;
    }

    /// <summary> How well two pieces out of different options go together: made for each other's bodies, and for the same pace and sound. </summary>
    private static float Goes(Piece one, Piece other)
    {
        var size = Math.Max(one.Marks.Count, other.Marks.Count);

        // The very same name in the other group says it all.
        return Fit(one, other) + (Twin(one, other) ? 10f : 0f) + (size == 0 ? 0f : 4f * Shared(one.Marks, other.Marks) / size) + (other.OnAtFirst ? 0.1f : 0f);
    }

    /// <summary> Whether each is made for a body the other one is for: 2 for each yes, -2 for each no. </summary>
    private static float Fit(Piece one, Piece other)
    {
        var fits = 0f;
        foreach (var (asked, has) in new[] { (one.Meant.Other, other.Meant.Own), (other.Meant.Other, one.Meant.Own) })
            fits += asked == 0 || has == 0 ? 0f : (asked & has) != 0 ? 2f : -2f;
        return fits;
    }

    /// <summary> How good a first pick these are: plain, for ordinary bodies, not halfway or at the end, and with a file for many bodies. </summary>
    private static float Good(Piece[] picked)
    {
        var good = 0f;
        foreach (var piece in picked)
        {
            foreach (var phrase in new[] { piece.O, piece.G })
            {
                var own = 0f;
                foreach (var token in phrase.Tokens)
                    own += token.Text == "default" ? 1.5f : token.Is(WordKind.Rare) ? -1.5f : token.Is(WordKind.Usual) ? 0.5f : token.Is(WordKind.Size) && token.Text is not ("size" or "scale" or "difference") ? -0.3f
                        : token.Kind == WordKind.None ? -0.1f : 0f;
                good += Math.Clamp(own, -3f, 2f);
            }

            good += (piece.OnAtFirst ? 0.8f : 0f) + (piece.Group < 0 ? -0.5f : 0f) + 1.5f * piece.Files.Count / Bodies.All.Length;
        }

        return good / picked.Length;
    }
}
