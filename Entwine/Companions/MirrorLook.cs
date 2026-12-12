using System;

namespace Entwine.Companions;

/// <summary>
/// What lending a pair's companion its owner's collection came to: lent, worth asking again in a moment, which
/// collection, and what happened in words for the log. <paramref name="Claimed"/>: the user's own Penumbra has a
/// collection set for the name it goes by here, so under that name it can never wear its owner's mods.
/// </summary>
internal readonly record struct Lend(bool Done, bool Again, Guid Collection, string Words, bool Claimed = false);

/// <summary>
/// For a pair's companion that is a copy of its owner: lending it the collection the user's sync plugin made for its
/// owner's character, step by step, with every answer of Penumbra's in plain words. Knows nothing of the game: it is
/// handed the two Penumbra calls, so the offline checks run it with answers of their own.
///
/// How Penumbra goes about it (its TemporaryApi.AssignTemporaryCollection, ActorManager.FromObject, CutsceneService
/// and IndividualCollections, read for this): the companion is known by an identifier made from the object at its
/// index; for objects 200 and up, through the "parent" Penumbra noted when the game last copied a character into it.
/// A companion is copied from itself last when it is made (as Brio does), so it is its own parent and goes by its own
/// name and home world. The assignment is to that identifier, not to the object, so it holds through every redraw, and
/// Penumbra forgets what it resolved for the companion whenever a temporary assignment changes. It can be made before
/// the companion is drawn. There is no call to take back one temporary assignment: it goes when its collection goes.
/// Penumbra answers 0 when it took it, 2 when the collection is no temporary one (not a sync plugin's: one of the user's
/// own), 6 when the name has a collection already (temporary, or one of the user's own by name) and it was not forced,
/// 11 when it cannot tell who is at that index, 18 when an earlier temporary one could not be taken away, and 255 when
/// it would not add it (another assignment shows under the same name).
/// </summary>
internal static class MirrorLend
{
    /// <summary> What is said when Penumbra could not be asked at all. </summary>
    public static string Missing(string who, string owner) => $"Penumbra is not there, so {who} has no mods from {owner}";

    /// <param name="collectionFor"> Penumbra.GetCollectionForObject.V5: (object valid, set by the user by name, (collection, its name)). </param>
    /// <param name="assign"> Penumbra.AssignTemporaryCollection.V5: (collection, index, forced) to Penumbra's answer. </param>
    /// <param name="lentBefore"> What Entwine lent this companion, or one shown under its name, before: only then may a lend be forced, over Entwine's own. </param>
    public static Lend Decide(string who, string owner, int objectIndex, int ownerIndex, bool lentBefore,
        Func<int, (bool Valid, bool Individual, (Guid Id, string Name) Collection)> collectionFor, Func<Guid, int, bool, int> assign)
    {
        var (valid, individual, (id, name)) = collectionFor(ownerIndex);
        if (!valid || id == Guid.Empty)
            return new Lend(false, true, Guid.Empty, $"Penumbra does not see {owner} yet, so {who} has no mods for now; trying again");

        // Penumbra then names the user's own collection for the owner, and the sync plugin's stays out of reach.
        if (individual)
        {
            return new Lend(false, false, Guid.Empty,
                $"your Penumbra gives {owner} the collection \"{name}\" by name, which hides your sync plugin's, so {who} has no mods");
        }

        // Never forced at first: whatever Penumbra already has for the companion stays.
        var forced = false;
        var code = assign(id, objectIndex, false);
        if (code == 6)
        {
            // Something is set for the name already: the very collection, which is as good as lent; Entwine's own
            // earlier lend, which is replaced; or the user's own, which stays.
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

        // Asked back, when Penumbra can say: what it now names for the companion is the one that was lent.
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
