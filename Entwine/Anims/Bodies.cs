using System;
using System.Collections.Generic;

namespace Entwine.Anims;

/// <summary> A body as a mod names it: its races (none: any), its sex, and its size where that is said. </summary>
internal readonly record struct BodyWord(int Races, WordKind Kind)
{
    /// <summary> True for the body of a race code, as far as the word tells. </summary>
    public bool Fits(int race)
    {
        if ((Kind & Words.Sex) is WordKind.Male && Bodies.IsFemale(race) || (Kind & Words.Sex) is WordKind.Female && !Bodies.IsFemale(race))
            return false;
        return Races == 0 || (Races >> Bodies.Tribe(race) & 1) != 0;
    }
}

/// <summary> The bodies of the game by their code (801 is a Miqo'te woman), and how mods write them: "Miqo F", "MRoeHroth", "FTall". </summary>
internal static class Bodies
{
    /// <summary> Every body a player can have, by code. </summary>
    public static readonly int[] All = [101, 201, 301, 401, 501, 601, 701, 801, 901, 1001, 1101, 1201, 1301, 1401, 1501, 1601, 1701, 1801];

    /// <summary> The races in the order of their codes, two by two: 0 Midlander, 1 Highlander, 2 Elezen, 3 Miqo'te, 4 Roegadyn, 5 Lalafell, 6 Au Ra, 7 Hrothgar, 8 Viera. </summary>
    public static int Tribe(int race) => (race / 100 - 1) / 2;

    public static bool IsFemale(int race) => race / 100 % 2 == 0;

    /// <summary> Lalafells (1101, 1201) and the children of every race, whose codes end in 04; what ends in anything but 01 is no body of a player anyway. They stay out of the animations altogether: nothing made for them is read, and nothing is given to them. </summary>
    public static bool TakesNoPart(int race) => race / 100 is 11 or 12 || race % 100 != 1;

    /// <summary> The bodies of about one height, as mods sort them: most, the tall ones, and the big men. As bits, in the order of <see cref="All"/>. </summary>
    private const int Most = 1 << 0 | 1 << 1 | 1 << 2 | 1 << 3 | 1 << 6 | 1 << 7 | 1 << 12 | 1 << 13 | 1 << 16 | 1 << 17, TallOnes = 1 << 4 | 1 << 5 | 1 << 9 | 1 << 15, BigOnes = 1 << 8 | 1 << 14,
        Women = 0b10_1010_1010_1010_1010;

    /// <summary> The bit a body has in <see cref="Of"/>, 0 for none a player can have. </summary>
    public static int Bit(int race) => Array.IndexOf(All, race) is var at and >= 0 ? 1 << at : 0;

    /// <summary>
    /// The bodies some words of a name are about ("Standard M", "Tall F (Elezen/Roe/Hroth)"), a bit each; 0 when they are about none.
    /// <paramref name="sorted"/>: the mod speaks of "standard" bodies too, so "tall" are only those who are taller.
    /// </summary>
    public static int Of(IEnumerable<Token> words, bool sorted)
    {
        var (races, sizes, sexes) = (0, 0, WordKind.None);
        foreach (var word in words)
        {
            TryRead(word.Text, out var body);
            races |= body.Races;
            sexes |= (word.Kind | body.Kind) & Words.Sex;
            if (((word.Kind | body.Kind) & WordKind.Size) == 0)
                continue;
            if (word.Text.Contains("standar", StringComparison.Ordinal) || word.Text == "std")
                sizes |= Most;
            if (word.Text.Contains("tall", StringComparison.Ordinal))
                sizes |= sorted ? TallOnes : Most | TallOnes;
            if (word.Text.Contains("big", StringComparison.Ordinal) && !word.Text.Contains("bigg", StringComparison.Ordinal))
                sizes |= BigOnes | (sexes == WordKind.Male ? 0 : 1 << 9 | 1 << 15);
        }

        var made = 0;
        if (races != 0)
            for (var i = 0; i < All.Length; i++)
                made |= (races >> Tribe(All[i]) & 1) << i;
        else
            made = sizes != 0 ? sizes : sexes != 0 ? (1 << All.Length) - 1 : 0;
        return sexes switch { WordKind.Male => made & ~Women, WordKind.Female => made & Women, _ => made };
    }

    /// <summary> The words inside a word, longest first where one begins with another. </summary>
    private static readonly (string Word, int Races, WordKind Kind)[] Stems =
    [
        ("midlander", 1 << 0, WordKind.Race), ("highlander", 1 << 1, WordKind.Race), ("hyur", 3, WordKind.Race), ("elezen", 1 << 2, WordKind.Race), ("elez", 1 << 2, WordKind.Race),
        ("miqote", 1 << 3, WordKind.Race), ("miqo", 1 << 3, WordKind.Race), ("miq", 1 << 3, WordKind.Race), ("roegadyn", 1 << 4, WordKind.Race), ("roe", 1 << 4, WordKind.Race),
        ("hrothgar", 1 << 7, WordKind.Race), ("hroth", 1 << 7, WordKind.Race), ("lalafell", 1 << 5, WordKind.Race), ("lala", 1 << 5, WordKind.Race), ("aura", 1 << 6, WordKind.Race),
        ("viera", 1 << 8, WordKind.Race), ("mid", 1 << 0, WordKind.Race), ("high", 1 << 1, WordKind.Race), ("standard", 0, WordKind.Size | WordKind.Usual), ("standart", 0, WordKind.Size | WordKind.Usual), ("tall", 0, WordKind.Size),
        ("big", 0, WordKind.Size), ("small", 0, WordKind.Size),
    ];

    /// <summary> The letters for its sex, before or behind it. </summary>
    private static readonly (string Sign, WordKind Sex)[] Sexes = [("female", WordKind.Female), ("fem", WordKind.Female), ("male", WordKind.Male), ("f", WordKind.Female), ("m", WordKind.Male)];

    /// <summary> Reads a word that is a body and nothing else, with or without the letter for its sex. </summary>
    public static bool TryRead(string word, out BodyWord body)
    {
        body = default;
        if (word.Length < 3)
            return false;

        if (Whole(word, WordKind.None, out body))
            return true;
        foreach (var (sign, sex) in Sexes)
        {
            if (word.StartsWith(sign, StringComparison.Ordinal) && Whole(word.AsSpan(sign.Length), sex, out body) || word.EndsWith(sign, StringComparison.Ordinal) && Whole(word.AsSpan(0, word.Length - sign.Length), sex, out body))
                return true;
        }

        return false;
    }

    private static bool Whole(ReadOnlySpan<char> word, WordKind sex, out BodyWord body)
    {
        var (races, kind, at) = (0, WordKind.None, 0);
        while (at < word.Length)
        {
            var found = false;
            foreach (var stem in Stems)
            {
                if (!word[at..].StartsWith(stem.Word, StringComparison.Ordinal))
                    continue;

                (races, kind, at, found) = (races | stem.Races, kind | stem.Kind, at + stem.Word.Length, true);
                break;
            }

            if (!found)
            {
                if (at > 0 && at == word.Length - 1 && word[at] == 's')
                    break;
                body = default;
                return false;
            }
        }

        body = new BodyWord(races, kind | sex);
        return kind != WordKind.None;
    }

    /// <summary> The bodies whose files another body plays when a mod has none of its own, nearest first. A guess for where the game's own table (papLoadTable) is not at hand. </summary>
    public static IEnumerable<int> Nearest(int race)
    {
        yield return race;
        if (IsFemale(race))
        {
            // The women share the Miqo'te's file for most emotes, and some the Midlander's.
            foreach (var other in new[] { 801, 201, 1801, 1401, 401, 601, 1001, 1601 })
                if (other != race)
                    yield return other;
            yield return 101;
        }
        else
        {
            if (race == 1501)
                yield return 901;
            if (race == 901)
                yield return 1501;
            foreach (var other in new[] { 101, 301, 1701, 701, 1301, 501, 901, 801 })
                if (other != race)
                    yield return other;
        }
    }
}
