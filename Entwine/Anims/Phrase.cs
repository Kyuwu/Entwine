using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Entwine.Anims;

/// <summary> One word of a name, where it stood, and what it tells. <paramref name="Depth"/>: 0 in the open, 1 between ( ), 2 between [ ]. </summary>
internal readonly record struct Token(string Text, int Start, int End, int Depth, WordKind Kind)
{
    public bool Is(WordKind kind) => (Kind & kind) != 0;
}

/// <summary> An emote a name speaks of: by its key, or as poses at a place (no numbers: any of them). </summary>
internal sealed record Mention(int First, int Last, string? Key, AnimPlace Place, int[] Numbers, bool Loose)
{
    public bool Means(EmoteId emote) => Key != null ? Key == emote.Key : Place == emote.Place && (Numbers.Length == 0 || Array.IndexOf(Numbers, emote.Number) >= 0);
}

/// <summary> Which part a word gives somebody. <paramref name="Label"/> is the word itself, <paramref name="Number"/> what follows it ("Partner 2"), 0 for none. </summary>
internal readonly record struct SideWord(int At, PartSide Side, float Sure, string Label, int Number);

/// <summary> A side with the emotes a name gives it: "Dom-Sweep/Sub-Confirm", "Top: Sit-ups". <paramref name="People"/>: as many as it counts up, "Dom 1,2". </summary>
internal sealed record SideEmotes(SideWord Side, IReadOnlyList<Mention> Emotes, int People);

/// <summary> A name taken apart: its words and what they tell, the emotes in it, who plays which, and the bodies set against each other ("M Big x F Tall"). </summary>
internal sealed class Phrase
{
    private const int MostWords = 400;

    public static readonly Phrase Empty = new("");

    /// <summary> The name as it was given, but for accents: where the words stand is counted in it. </summary>
    public readonly string Text;
    public readonly IReadOnlyList<Token> Tokens;
    public readonly IReadOnlyList<Mention> Mentions;
    public readonly IReadOnlyList<SideWord> Sides;
    public readonly IReadOnlyList<SideEmotes> Played;

    /// <summary> The bodies of "A x B", in order; empty where nothing is set against anything. </summary>
    public readonly IReadOnlyList<BodyWord> Match;

    /// <summary> Everything its words tell, taken together. </summary>
    public readonly WordKind Kinds;

    private readonly bool[] inMention, inMatch;

    public Phrase(string text)
    {
        Text = Words.Plain(text);
        var tokens = Split(Text, MostWords);
        Tokens = tokens;
        (inMention, inMatch) = (new bool[tokens.Count], new bool[tokens.Count]);
        Mentions = FindMentions();
        foreach (var mention in Mentions)
            for (var i = mention.First; i <= mention.Last; i++)
                inMention[i] |= !mention.Loose;
        Match = FindMatch();
        Sides = FindSides();
        OneSide = FindOneSide();
        Played = FindPlayed();
        for (var i = 0; i < tokens.Count; i++)
            if (!inMention[i])
                Kinds |= tokens[i].Kind;
    }

    public bool Has(WordKind kind) => (Kinds & kind) != 0;

    /// <summary> The words of its name proper: those in the open, or all of them where none stands there. </summary>
    public IEnumerable<Token> Open
    {
        get
        {
            var own = Tokens.Where((t, i) => t.Depth == 0 && !inMention[i]).ToList();
            return own.Count > 0 ? own : Tokens.Where((_, i) => !inMention[i]);
        }
    }

    /// <summary> True for a word that is part of the name of an emote ("Gsit 1") or of the bodies it is made for ("M x F"). </summary>
    public bool IsLabel(int token) => inMention[token] || inMatch[token];

    /// <summary> True when the phrase names this emote. </summary>
    public bool Names(EmoteId emote) => Speaks(Mentions, emote);

    /// <summary> True when one of these is this emote. Without a word more than it takes: it is asked for every file of every mod. </summary>
    public static bool Speaks(IReadOnlyList<Mention> mentions, EmoteId emote)
    {
        for (var i = 0; i < mentions.Count; i++)
            if (mentions[i].Means(emote))
                return true;
        return false;
    }

    /// <summary> The words that say what the animation is: without emotes, bodies, sides and everything that only tells one make of it from another. </summary>
    public IEnumerable<Token> Core
    {
        get
        {
            const WordKind drop = Words.Variant | Words.Side | Words.Sex | WordKind.Who | WordKind.Tool | WordKind.Join | WordKind.Number;
            for (var depth = 0; depth < 2; depth++)
            {
                var any = false;
                for (var i = 0; i < Tokens.Count; i++)
                {
                    if (Tokens[i].Depth != depth || IsLabel(i) || Tokens[i].Is(drop))
                        continue;

                    any = true;
                    yield return Tokens[i];
                }

                // What stands between brackets counts only where nothing stands in the open.
                if (any)
                    yield break;
            }
        }
    }

    /// <summary> The words that only tell one make from another: what two options that belong together have in common. </summary>
    public IEnumerable<string> Marks
    {
        get
        {
            for (var i = 0; i < Tokens.Count; i++)
                if (!inMention[i] && !Tokens[i].Is(Words.Side | WordKind.Join | WordKind.Who))
                    yield return Tokens[i].Text;
        }
    }

    /// <summary> The one side the phrase speaks of, or null when it speaks of none, or of both. </summary>
    public readonly SideWord? OneSide;

    private SideWord? FindOneSide()
    {
        // "Top (Receiver)": what one does says more than where one lies.
        SideWord? best = null;
        var sure = Sides.Count == 0 ? 0f : Sides.Max(s => s.Sure);
        foreach (var side in Sides)
        {
            if (side.Sure < sure)
                continue;
            if (best is { } other && (other.Side != side.Side || other.Number != side.Number && side.Number != 0 && other.Number != 0))
                return null;
            if (best == null || best.Value.Number == 0)
                best = side;
        }

        return best;
    }

    // ---- words ----

    /// <summary> The words of a text without accents (<see cref="Words.Plain"/>), and what each tells: all that is asked of a long one. </summary>
    public static List<Token> Split(string plain, int most)
    {
        var tokens = new List<Token>();

        // "Dom&Sub] [Maker] Name": the first bracket got lost.
        var (round, square) = (0, plain.IndexOfAny(['[', ']']) is var bracket and >= 0 && plain[bracket] == ']' ? 1 : 0);
        var made = plain.Length <= 256 ? stackalloc char[plain.Length] : new char[plain.Length];
        for (var i = 0; i < plain.Length && tokens.Count < most;)
        {
            var c = plain[i];
            if (!char.IsLetterOrDigit(c))
            {
                round = Math.Max(0, round + (c == '(' ? 1 : c == ')' ? -1 : 0));
                square = Math.Max(0, square + (c is '[' or '{' ? 1 : c is ']' or '}' ? -1 : 0));
                i++;
                continue;
            }

            var start = i;
            // Only 0 to 9: a letter's sort of digit out of another script is part of a word, for no number can be made of it.
            var digits = char.IsAsciiDigit(c);
            var letters = 0;
            while (i < plain.Length)
            {
                var d = plain[i];
                if (i > start && !digits && NewWord(plain, start, i))
                    break;
                if (char.IsLetterOrDigit(d) && char.IsAsciiDigit(d) == digits)
                    made[letters++] = char.ToLowerInvariant(d);
                else if (digits || d is not ('\'' or '\u2019' or '`') || i + 1 >= plain.Length || !char.IsLetter(plain[i + 1]))
                    break;
                i++;
            }

            var (word, kind) = digits ? (made[..letters].ToString(), WordKind.Number) : Words.Read(made[..letters]);
            tokens.Add(new Token(word, start, i, square > 0 ? 2 : round > 0 ? 1 : 0, kind));
        }

        // "Au Ra" is two words, and "v1.2", "2.0" and "1_0_2" are one version.
        for (var i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].Text == "au" && i + 1 < tokens.Count && tokens[i + 1].Text == "ra")
                (tokens[i], tokens[i + 1]) = (tokens[i] with { Kind = WordKind.Race }, tokens[i + 1] with { Kind = WordKind.Race });

            var from = tokens[i].Text is "v" or "ver" or "version" or "vol" or "volume" ? i + 1 : i;
            if (from >= tokens.Count || !tokens[from].Is(WordKind.Number))
                continue;

            var to = from;
            while (to + 1 < tokens.Count && tokens[to + 1].Is(WordKind.Number) && tokens[to + 1].Start == tokens[to].End + 1 && plain[tokens[to].End] is '.' or '_' && from > i | plain[tokens[from].End] == '.')
                to++;
            if (from == i && to == from)
                continue;
            for (var k = i; k <= to; k++)
                tokens[k] = tokens[k] with { Kind = WordKind.Version };
            i = to;
        }

        Words.ReadPairs(tokens, plain);
        return tokens;
    }

    /// <summary> "SubCsit", "DTop", "GroundSit", "SubF": a capital begins a word of its own, but not in "MxF" or "XoX". </summary>
    private static bool NewWord(string text, int start, int at)
    {
        if (!char.IsUpper(text[at]) || text[at - 1] == 'x')
            return false;
        if (at + 1 < text.Length && char.IsLower(text[at + 1]))
            return text[at + 1] != 'x' && (char.IsUpper(text[at - 1]) || at - start > 1);
        return char.IsLower(text[at - 1]) && at - start > 2;
    }

    // ---- emotes ----

    private static readonly Dictionary<string, (AnimPlace Place, bool Plain)> Poses = new(StringComparer.Ordinal)
    {
        // Plain: also an ordinary word, that is a pose only with a number behind it.
        ["gsit"] = (AnimPlace.Ground, false), ["groundsit"] = (AnimPlace.Ground, false), ["groundsits"] = (AnimPlace.Ground, false), ["sitground"] = (AnimPlace.Ground, false), ["jpose"] = (AnimPlace.Ground, false),
        ["groundsitting"] = (AnimPlace.Ground, true), ["sitonground"] = (AnimPlace.Ground, false), ["floorsit"] = (AnimPlace.Ground, false), ["groundpose"] = (AnimPlace.Ground, true),
        ["csit"] = (AnimPlace.Chair, false), ["chairsit"] = (AnimPlace.Chair, false), ["chairsits"] = (AnimPlace.Chair, false), ["seatsit"] = (AnimPlace.Chair, false), ["spose"] = (AnimPlace.Chair, false),
        ["benchsit"] = (AnimPlace.Chair, false), ["sit"] = (AnimPlace.Chair, true), ["sitpose"] = (AnimPlace.Chair, true), ["chair"] = (AnimPlace.Chair, true), ["chairsitting"] = (AnimPlace.Chair, true),
        ["sitting"] = (AnimPlace.Chair, true), ["chairpose"] = (AnimPlace.Chair, true),
        ["doze"] = (AnimPlace.Bed, true), ["dozeonbed"] = (AnimPlace.Bed, true), ["bedpose"] = (AnimPlace.Bed, true), ["lpose"] = (AnimPlace.Bed, false), ["beddoze"] = (AnimPlace.Bed, false), ["bed"] = (AnimPlace.Bed, true),
        ["bedsit"] = (AnimPlace.Bed, true), ["sleep"] = (AnimPlace.Bed, true), ["bedsleep"] = (AnimPlace.Bed, true),
        ["idle"] = (AnimPlace.Stand, true), ["idlepose"] = (AnimPlace.Stand, true), ["standingidle"] = (AnimPlace.Stand, true), ["cpose"] = (AnimPlace.Stand, true), ["changepose"] = (AnimPlace.Stand, true),
    };

    private List<Mention> FindMentions()
    {
        var found = new List<Mention>();
        for (var i = 0; i < Tokens.Count;)
        {
            var next = Pose(i, found) is var pose and > 0 ? pose : Dances(i, found) is var dances and > 0 ? dances : Named(i, found);
            i = next > 0 ? next : i + 1;
        }

        return found;
    }

    /// <summary> "Gsit1_2", "/groundsit pose 1", "Chairsit 1-2", "Bed Pose 0": the poses of a place by number. Returns where to go on, 0 for no pose. </summary>
    private int Pose(int at, List<Mention> found)
    {
        Span<char> room = stackalloc char[MostJoined];
        var poses = Poses.GetAlternateLookup<ReadOnlySpan<char>>();
        for (var length = Math.Min(3, Tokens.Count - at); length > 0; length--)
        {
            var word = Joined(at, length, room);
            if (word.Length == 0 || !poses.TryGetValue(word, out var pose))
                continue;

            // The numbers behind it, with "pose" or "cpose" before them or not, and "and" or a sign between them.
            var to = at + length;
            while (to < Tokens.Count && Tokens[to].Text is "pose" or "poses" or "cpose" or "cposes" or "position" or "idle" or "no" or "animation")
                to++;
            var numbers = new List<int>();
            var end = to;
            for (var i = to; i < Tokens.Count; i++)
            {
                if (Tokens[i].Is(WordKind.Number) && Tokens[i].Text.Length <= 2 && Near(i))
                {
                    numbers.Add(int.Parse(Tokens[i].Text, CultureInfo.InvariantCulture));
                    end = i + 1;
                }
                else if (numbers.Count == 0 || Tokens[i].Text is not ("and" or "or" or "pose" or "cpose" or "to"))
                {
                    break;
                }
            }

            if (numbers.Count == 0)
            {
                if (pose.Plain)
                    continue;
                end = at + length;
            }

            found.Add(new Mention(at, end - 1, null, pose.Place, numbers.Distinct().ToArray(), false));
            return end;
        }

        return 0;
    }

    /// <summary> True when a number stands right behind the word before it, not in the next line or behind a full stop. </summary>
    private bool Near(int token) => token > 0 && Tokens[token].Start - Tokens[token - 1].End <= 3 && !Between(token - 1, token, '\n', '.');

    private bool Between(int a, int b, params ReadOnlySpan<char> signs) => Text.AsSpan(Tokens[a].End, Tokens[b].Start - Tokens[a].End).IndexOfAny(signs) >= 0;

    /// <summary> "G,T,Dances" or "Gdance&amp;Tdance": the dances by their first letters. </summary>
    private int Dances(int at, List<Mention> found)
    {
        var to = at;
        while (to < Tokens.Count && Tokens[to].Text.Length == 1 && Tokens[to].Text[0] is 'b' or 'e' or 'g' or 'h' or 'm' or 's' or 't')
            to++;
        if (to == at || to >= Tokens.Count)
            return 0;

        var last = Tokens[to].Text;
        var own = last.Length > 1 && last[1..] is "dance" or "dances" ? last[..1] : "";
        if (own.Length == 0 && last is not ("dance" or "dances"))
            return 0;

        var before = found.Count;
        foreach (var letter in Tokens.Skip(at).Take(to - at).Select(t => t.Text).Append(own))
            if (letter.Length > 0 && EmoteNames.Find(letter + "dance") is { } key)
                found.Add(new Mention(at, to, key, AnimPlace.Free, [], false));
        return found.Count > before ? to + 1 : 0;
    }

    /// <summary> An emote by its name or its command. In the open, a name that is an ordinary word too ("Lean", "Hug") is only maybe one. </summary>
    private int Named(int at, List<Mention> found)
    {
        Span<char> room = stackalloc char[MostJoined];
        for (var length = Math.Min(4, Tokens.Count - at); length > 0; length--)
        {
            var word = Joined(at, length, room);
            if (word.Length < 2 || word.Length > EmoteNames.Longest || EmoteNames.Find(word) is not { } key)
                continue;

            // Short words only as a command or between brackets.
            var command = Tokens[at].Start is var start and > 0 && Text[start - 1] == '/' && (start == 1 || !char.IsLetterOrDigit(Text[start - 2]));
            var loose = !command && Tokens[at].Depth == 0 && length == 1 && !Unlike.Contains(Tokens[at].Text);
            if (!loose || word.Length > 2)
                found.Add(new Mention(at, at + length - 1, key, AnimPlace.Free, [], loose));
            return at + length;
        }

        return 0;
    }

    /// <summary> Names of emotes that are one word and no word of every day. </summary>
    private static readonly HashSet<string> Unlike = new(StringComparer.Ordinal)
    {
        "pushups", "situps", "squats", "beesknees", "beeknees", "bees", "breathcontrol", "bcontrol", "wringhands", "malevolence", "stepdance", "sdance", "harvestdance", "hdance", "balldance", "bdance", "golddance",
        "gdance", "thavdance", "tdance", "yoldance", "flamedance", "bombdance", "sundance", "mogdance", "easterndance", "edance", "mandervilledance", "mdance", "playdead", "pdead", "heeltoe", "goobbuedo",
        "boxstep", "sidestep", "showright", "showleft", "loveheart", "shakedrink", "blowkiss", "imperialsalute", "rrpa", "rrpb", "brpa", "brpb", "yrpa", "yrpb",
    };

    /// <summary> More letters than any name of a pose or an emote has. </summary>
    private const int MostJoined = 64;

    /// <summary> Some words written as one, into <paramref name="room"/>; empty when they do not stand together, or are too long to be the name of anything. </summary>
    private ReadOnlySpan<char> Joined(int at, int length, Span<char> room)
    {
        if (length == 1)
            return Tokens[at].Text;

        for (var i = at + 1; i < at + length; i++)
            if (Tokens[i].Start - Tokens[i - 1].End > 1 || Tokens[i].Depth != Tokens[at].Depth || Between(i - 1, i, '/', ',', '\n', '&', '+', '|', '(', ')', '[', ']'))
                return default;

        var made = 0;
        for (var i = at; i < at + length; i++)
        {
            var word = Tokens[i].Text;
            if (made + word.Length > room.Length)
                return default;
            word.CopyTo(room[made..]);
            made += word.Length;
        }

        return room[..made];
    }

    // ---- bodies ----

    private List<BodyWord> FindMatch()
    {
        var match = new List<BodyWord>();

        // "FxF", "MXFXM", "ffm": a letter for each.
        for (var i = 0; i < Tokens.Count && match.Count == 0; i++)
        {
            var word = Tokens[i].Text;
            var letters = word.Contains('x') ? word.Split('x') : word.Length is 3 or 4 ? word.Select(c => c.ToString()).ToArray() : [];
            if (letters.Length < 2 || !letters.All(l => l is "m" or "f" or "mf" or "fm"))
                continue;

            match.AddRange(letters.Select(l => new BodyWord(0, l switch { "m" => WordKind.Male, "f" => WordKind.Female, _ => WordKind.None })));
            inMatch[i] = true;
        }

        if (match.Count > 0)
            return match;

        // "M Big x F Tall Standard", "FMiqo + FMiqo + FMiqo".
        const WordKind of = WordKind.Size | WordKind.Race | WordKind.Male | WordKind.Female;
        var (now, any, from) = (new BodyWord(0, WordKind.None), false, 0);
        for (var i = 0; i <= Tokens.Count; i++)
        {
            var body = i < Tokens.Count && !inMention[i] && Tokens[i].Is(of) && !Tokens[i].Is(WordKind.Act);

            // "M x F (Big x Small)" are two, told twice.
            if (body && match.Count > 0 && any && Tokens[i].Depth != Tokens[i - 1].Depth)
                body = false;
            if (body && any && i > 0 && Between(i - 1, i, '+') || i < Tokens.Count && any && Tokens[i].Text is "x" or "vs")
            {
                match.Add(now);
                (now, any) = (new BodyWord(0, WordKind.None), false);
                if (!body)
                    continue;
            }

            if (body)
            {
                Bodies.TryRead(Tokens[i].Text, out var word);
                var sexes = (now.Kind | word.Kind | Tokens[i].Kind) & Words.Sex;
                now = new BodyWord(now.Races | word.Races, (now.Kind | word.Kind | Tokens[i].Kind) & ~Words.Sex | sexes);
                if (!any && match.Count == 0)
                    from = i;
                any = true;
            }
            else
            {
                if (match.Count > 0)
                {
                    if (any)
                        match.Add(now);
                    if (match.Count >= 2)
                    {
                        for (var k = from; k < i; k++)
                            inMatch[k] = true;
                        return match;
                    }
                }

                match.Clear();
                (now, any) = (new BodyWord(0, WordKind.None), false);
            }
        }

        match.Clear();
        return match;
    }

    // ---- sides ----

    private List<SideWord> FindSides()
    {
        var sides = new List<SideWord>();
        for (var i = 0; i < Tokens.Count; i++)
        {
            var token = Tokens[i];
            if (inMention[i])
                continue;

            // "DTop", "DBottom": two who lead, one below the other.
            var kind = token.Kind & Words.Side;
            if (kind != 0 && i > 0 && Tokens[i - 1] is { Text: "d" } && Tokens[i - 1].End == token.Start)
                kind = WordKind.Top;

            var number = i + 1 < Tokens.Count && Tokens[i + 1].Is(WordKind.Number) && Tokens[i + 1].Text.Length <= 2 && Tokens[i + 1].Start - token.End <= 2 && !inMention[i + 1]
                ? int.Parse(Tokens[i + 1].Text, CultureInfo.InvariantCulture) : 0;
            var label = Text[token.Start..token.End];
            if (token.Text is "spoon" or "spooner" && i > 0 && Tokens[i - 1].Text is "big" or "little" or "small" or "lil")
                sides.Add(new SideWord(i, Tokens[i - 1].Text == "big" ? PartSide.Gives : PartSide.Takes, 0.9f, Text[Tokens[i - 1].Start..token.End], number));
            else if ((kind & (WordKind.Gives | WordKind.Takes)) != 0)
                sides.Add(new SideWord(i, (kind & WordKind.Gives) != 0 ? PartSide.Gives : PartSide.Takes, 0.95f, label, number));
            else if (kind != 0)
                sides.Add(new SideWord(i, (kind & WordKind.Top) != 0 ? PartSide.Gives : PartSide.Takes, 0.8f, label, number));
            else if (token.Is(WordKind.Who) && (number > 0 || i + 1 < Tokens.Count && Tokens[i + 1].Text is "a" or "b" or "c" && Tokens[i + 1].Start - token.End <= 1))
                sides.Add(new SideWord(i, PartSide.Unknown, 0.5f, label, number > 0 ? number : Tokens[i + 1].Text[0] - 'a' + 1));
            else if (token.Text is "left" or "right" && (Tokens.Count == 1 || i + 1 < Tokens.Count && Tokens[i + 1].Is(WordKind.Who) || i + 1 == Tokens.Count && Tokens[i - 1].Is(WordKind.Who)))
                sides.Add(new SideWord(i, PartSide.Unknown, 0.5f, label, token.Text == "left" ? 1 : 2));
        }

        // "Fucking: Ball Dance - Fucked: Step Dance", "Hugger/Hugged" where neither word is known.
        if (sides.Count == 0)
        {
            for (var a = 0; a < Tokens.Count; a++)
            {
                for (var b = a + 1; b < Tokens.Count && b < a + 12; b++)
                {
                    var does = inMention[a] || inMention[b] ? 0 : Words.DoesTo(Tokens[a].Text, Tokens[b].Text);
                    if (does == 0)
                        continue;

                    sides.Add(new SideWord(a, does > 0 ? PartSide.Gives : PartSide.Takes, 0.75f, Tokens[a].Text, 0));
                    sides.Add(new SideWord(b, does > 0 ? PartSide.Takes : PartSide.Gives, 0.75f, Tokens[b].Text, 0));
                    return sides;
                }
            }
        }

        return sides;
    }

    private List<SideEmotes> FindPlayed()
    {
        var played = new List<SideEmotes>();
        if (Sides.Count == 0 || Mentions.Count == 0)
            return played;

        // "Hum for the giver, Lean for the taker": the emote first. Otherwise the side is first: "Top: Hum, Bottom: Lean".
        var after = Mentions[0].First < Sides[0].At && Sides[^1].At > Mentions[^1].Last;
        var told = 0;
        for (var i = 0; i < Sides.Count; i++)
        {
            var (from, to) = after ? (i == 0 ? -1 : Sides[i - 1].At, Sides[i].At) : (Sides[i].At, i + 1 < Sides.Count ? Sides[i + 1].At : int.MaxValue);
            var own = Mentions.Where(m => m.First > from && m.First < to).ToList();
            if (own.Count == 0)
                continue;

            // "Receiver (Top) (Gsit 1)": two words for one person, and what one does says more than where one lies.
            var best = i;
            for (var k = i - 1; k >= told && !after && Sides[k + 1].At - Sides[k].At == 1; k--)
                if (Sides[k].Sure > Sides[best].Sure)
                    best = k;
                else if (Sides[k].Sure == Sides[best].Sure && Sides[k].Side != Sides[best].Side)
                    best = i;
            told = i + 1;

            var people = 0;
            for (var k = Sides[i].At + 1; k < Tokens.Count && Tokens[k].Kind == WordKind.Number && !inMention[k]; k++)
                people++;
            played.Add(new SideEmotes(Sides[best], own, Math.Max(1, people)));
        }

        return played;
    }
}
