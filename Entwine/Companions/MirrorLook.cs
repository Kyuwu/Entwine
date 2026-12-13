using System;

namespace Entwine.Companions;

/// <summary> What lending a pair's companion its owner's collection came to: lent, worth asking again in a moment, which collection, and what happened in words for the log. </summary>
internal readonly record struct Lend(bool Done, bool Again, Guid Collection, string Words, bool Claimed = false);

/// <summary> For a pair's companion that is a copy of its owner: lending it the collection the user's sync plugin made for its owner's character. </summary>
internal static class MirrorLend
{
    /// <summary> What is said when Penumbra could not be asked at all. </summary>
    public static string Missing(string who, string owner) => $"Penumbra is not there, so {who} has no mods from {owner}";

    public static Lend Decide(string who, string owner, int objectIndex, int ownerIndex, bool lentBefore,
        Func<int, (bool Valid, bool Individual, (Guid Id, string Name) Collection)> collectionFor, Func<Guid, int, bool, int> assign)
    {
        var (valid, individual, (id, name)) = collectionFor(ownerIndex);
        if (!valid || id == Guid.Empty)
            return new Lend(false, true, Guid.Empty, $"Penumbra does not see {owner} yet, so {who} has no mods for now; trying again");

        if (individual)
        {
            return new Lend(false, false, Guid.Empty,
                $"your Penumbra gives {owner} the collection \"{name}\" by name, which hides your sync plugin's, so {who} has no mods");
        }

        var forced = false;
        var code = assign(id, objectIndex, false);
        if (code == 6)
        {
            var (known, _, (now, _)) = collectionFor(objectIndex);
            if (known && now == id)
                return new Lend(true, false, id, $"{who} already wears {owner}'s mods (collection \"{name}\")");

            if (lentBefore)
            {
                forced = true;
                code = assign(id, objectIndex, true);
            }
        }

        var lend = code switch
        {
            0 => new Lend(true, false, id, forced
                ? $"{who} wears {owner}'s new mods (collection \"{name}\")"
                : $"{who} wears {owner}'s mods (collection \"{name}\")"),
            2 => new Lend(false, false, Guid.Empty, $"{owner} uses your own collection \"{name}\" here, not a sync plugin's, so {who} has no mods"),
            6 => new Lend(false, false, Guid.Empty, $"your Penumbra has a collection set for the name {who}, so it keeps that one and has no mods from {owner}", Claimed: true),
            11 => new Lend(false, true, Guid.Empty, $"Penumbra cannot tell who {who} is yet; trying again"),
            18 => new Lend(false, false, Guid.Empty, $"Penumbra could not replace the collection Entwine lent {who} before, so it keeps the old mods"),
            255 => new Lend(false, false, Guid.Empty, $"Penumbra lists another collection under the name {who}, so it has no mods from {owner}"),
            _ => new Lend(false, true, Guid.Empty, $"Penumbra did not lend {who} {owner}'s collection (answer {code}); trying again"),
        };

        if (!lend.Done)
            return lend;

        var (asked, _, (back, backName)) = collectionFor(objectIndex);
        return asked && back != id ? lend with { Words = lend.Words + $", but Penumbra still names \"{backName}\" for it" } : lend;
    }
}

/// <summary> A pair's companion's exact look through Glamourer, in plain words: put on, refused, or not there to ask. </summary>
internal static class ExactLookWords
{
    /// <summary> Glamourer's answers (GlamourerApiEc), in a few words each. </summary>
    public static string Meaning(int code) => code switch
    {
        0 => "done",
        1 => "nothing to do",
        2 => "it does not see the character",
        3 => "not a person's body",
        4 => "no such design any more",
        5 => "something in it cannot be worn",
        6 => "its look is locked under somebody else's key",
        7 or 8 => "it could not read the look",
        _ => "an error of its own",
    };

    public static string Missing(string who) => $"Glamourer is not there, so {who} keeps its plain look";

    public static string After(string who, string owner, int code, string lockNote = "")
        => code == 0
            ? $"{who} wears its exact Glamourer look, as on {owner}'s screen"
            : $"Glamourer refused the exact look for {who} (answer {code}: {Meaning(code)}){lockNote}; it keeps its plain look";

    public static string NotRead(int code) => $"Glamourer gave no look (answer {code}: {Meaning(code)})";
}
