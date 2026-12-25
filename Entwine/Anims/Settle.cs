using System;
using System.Collections.Generic;
using System.Linq;

namespace Entwine.Anims;

/// <summary>
/// Lets the clips say what a mod's names cannot: whether these files are people of one animation, how many, who gives, and whether it is for adults. Names come first where they are plain.
/// </summary>
internal static class Settle
{
    /// <summary> A find whose names are as plain as this is only doubted by its clips, not thrown out: "Top" and "Bottom", "Dom" and "Sub". </summary>
    private const float Plain = 0.88f;

    /// <summary>
    /// Whether it is for adults, by every file of every make there is of it: one that moves what an everyday animation leaves alone is enough, and so is one that moves a bone nobody can name
    /// here, as on a body without a skeleton mod: that can be anything, whatever its name says. The other way it goes only for a name that is an everyday one but for a word that is not known:
    /// when nothing in any of its files moves a bone that could be for adults, and every bone they move is known.
    /// </summary>
    public static FoundAnim Adults(FoundAnim found, IReadOnlyCollection<ClipFacts> clips)
    {
        if (clips.Any(c => c.Lewd))
            return found.Adult && !found.Doubt ? found : found with { Adult = true, Doubt = false, AdultWhy = "its clips move what an everyday one leaves alone" };
        if (!found.Adult && clips.Any(c => c is { Why: null, Seen: false }))
            return found with { Adult = true, AdultWhy = "its clips move bones that this body does not have, and those can be anything" };
        return found is { Adult: true, Doubt: true } && clips.Count > 0 && clips.All(c => c is { Why: null, Seen: true }) ? found with { Adult = false, Doubt = false, AdultWhy = "its name is an everyday one, and its clips leave alone what one for adults moves" } : found;
    }

    /// <summary>
    /// What a find is once its clips were looked at. <paramref name="clips"/> are those of the make that is shown, one for each part, and <paramref name="fit"/> tells how two of them are to
    /// each other. In every make the same person has to stand at the same place (<see cref="Makes.Order"/>).
    /// </summary>
    public static FoundAnim With(FoundAnim found, IReadOnlyList<ClipFacts> clips, Func<int, int, PairFit> fit)
    {
        var count = clips.Count;
        var fits = new PairFit[count, count];
        for (var i = 0; i < count; i++)
            for (var j = i + 1; j < count; j++)
                fits[i, j] = fit(i, j);

        // Several poses for one of them: whoever lies in somebody before is that one once more.
        var people = new List<int>();
        var same = new int[count];
        for (var i = 0; i < count; i++)
        {
            same[i] = people.FindIndex(p => fits[p, i].SamePerson(count > 2));
            if (same[i] >= 0)
                continue;
            same[i] = people.Count;
            people.Add(i);
        }

        var (sure, why) = (found.Sure, found.Why);
        var plain = sure >= Plain;
        if (people.Count == 1)
            return found with { Sure = Round(sure * (plain ? 0.6f : 0.35f)), Why = $"{why}; its clips are the same person" };
        if (people.Count < count)
        {
            found = Fewer(found, people, same);
            (sure, why) = (MathF.Max(sure, 0.4f), $"{why}; {count} poses for {people.Count}");
        }

        var inTime = people.TrueForAll(p => PairFit.InTime(clips[people[0]].Seconds, clips[p].Seconds));
        var touch = people.TrueForAll(p => people.Exists(q => p != q && Of(p, q).Touch));
        var apart = people.TrueForAll(p => people.TrueForAll(q => p == q || Of(p, q).Trunk >= 0.1f));
        if (!inTime)
            (sure, why) = (sure * (plain ? 0.9f : 0.5f), $"{why}; its clips are not equally long");
        else if (!touch)
            (sure, why) = (sure * (plain ? 0.95f : 0.6f), $"{why}; its people do not meet");
        else if (sure >= FoundAnim.SureEnough)
            (sure, why) = (1f - (1f - sure) * 0.5f, $"{why}; its clips fit together");
        else if (apart && found is { Alone: false, Crowd: false } && OnePlace(found.Parts) && people.TrueForAll(p => MathF.Abs(clips[p].Seconds - clips[people[0]].Seconds) < 0.05f))
            (sure, why) = (0.6f, $"{why}; but its clips fit together");

        found = found with { Sure = Round(sure), Why = why };
        if (people.Count == 2 && found.Adult && inTime)
            found = Sides(found, Of(people[0], people[1]));
        return GiverFirst(AsShown(found));

        PairFit Of(int a, int b) => a < b ? fits[a, b] : fits[b, a];
    }

    /// <summary> Who gives is the first of the two in every make, as far as that is known: so nobody who uses the list has to look. </summary>
    public static FoundAnim GiverFirst(FoundAnim found)
        => found.Parts is not [{ Side: PartSide.Takes }, { Side: PartSide.Gives }] ? found : found with { Variants = [.. found.Variants.Select(v => v with { Parts = [v.Parts[1], v.Parts[0]] })] };

    private static float Round(float sure) => MathF.Round(Math.Clamp(sure, 0f, 1f), 2);

    /// <summary> What sits on the ground and what sits on a chair are not played together; everything else can be. </summary>
    private static bool OnePlace(IReadOnlyList<AnimPart> parts) => parts.Select(p => p.Emote.Place).Where(p => p is AnimPlace.Ground or AnimPlace.Chair or AnimPlace.Bed).Distinct().Count() < 2;

    /// <summary> Fewer people than emotes: each keeps the first of its poses, and the others become makes of their own. </summary>
    private static FoundAnim Fewer(FoundAnim found, List<int> people, int[] same)
    {
        var made = new List<AnimVariant>();
        foreach (var variant in found.Variants)
            made.Add(variant with { Parts = [.. people.Select(p => variant.Parts[p])] });
        foreach (var variant in found.Variants)
            for (var i = 0; i < same.Length; i++)
                if (!people.Contains(i))
                    made.Add(variant with { Parts = [.. people.Select((p, at) => variant.Parts[at == same[i] ? i : p])] });
        return found with { Variants = made };
    }

    /// <summary> Who gives, where the names leave it open or are not plain. A name that says it stays right, but counts for less when the clip shows the opposite. </summary>
    private static FoundAnim Sides(FoundAnim found, PairFit fit)
    {
        var sure = fit.LeadSure;
        var (first, second) = fit.Lead > 0f ? (PartSide.Gives, PartSide.Takes) : (PartSide.Takes, PartSide.Gives);
        var (a, b) = (found.Parts[0], found.Parts[1]);
        var told = MathF.Min(a.SideSure, b.SideSure);
        if (a.Side == first && b.Side == second && told >= sure)
            return found;

        // A name that says it goes first, and the clip makes it more or less certain.
        var open = told < 0.4f || told < 0.65f && sure >= 0.7f || a.Side == b.Side;
        if (open && sure < 0.6f || !open && (a.Side == first || sure < 0.9f))
            return found;
        if (!open)
            (first, second, sure) = (a.Side, b.Side, MathF.Min(told, 0.6f));
        var shown = found.Variants[0];
        return found with { Variants = [shown with { Parts = [a with { Side = first, SideSure = sure }, b with { Side = second, SideSure = sure }] }, .. found.Variants.Skip(1)] };
    }

    /// <summary> Gives everybody in every make the side of the one shown who moves like that: whoever gives there gives in all of them, for it is the same animation. </summary>
    public static FoundAnim AsShown(FoundAnim found)
        => found with { Variants = [.. found.Variants.Select(v => v with { Parts = [.. v.Parts.Select((p, i) => p with { Side = found.Parts[i].Side, SideSure = found.Parts[i].SideSure })] })] };
}
