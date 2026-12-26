using System.Threading.Tasks;
using Entwine.Deform;

namespace Entwine.Anims;

/// <summary>
/// One for the user alone, a dance or a pose: it plays on them where they stand or sit, whoever is picked on top, and nobody has to say yes. In a dance a companion that is picked and out does the
/// same on its own spot, by the same clock. Nobody is summoned or put anywhere for it, and pairs see nothing of it and are told nothing. It ends as all others do.
/// </summary>
internal sealed partial class AnimService
{
    private const string NotThisBody = "Not for your body.";

    /// <summary> What the user should know with a pair picked, before the click. </summary>
    internal const string OnlyYou = "Only you see it.", AllSee = "Your pairs near you see it too.";

    /// <summary> How long it may take to see how a companion that is to dance along is made, in milliseconds: after that the user dances without it. </summary>
    private const long AlongWithin = 1000;

    /// <summary> Why the user cannot play anything on their own right now, whoever is picked; empty when they can. </summary>
    private string aloneNot = string.Empty;

    private string WhyNotAlone(AnimTile tile)
    {
        if (aloneNot.Length > 0)
            return aloneNot;
        if (unreadable.Contains(tile))
            return NotReadable;
        if (!fits.TryGetValue(tile, out var why))
            fits[tile] = why = me.Race != 0 && library?.FilesFor(tile, [me.Race]).Files is [not null] ? string.Empty : NotThisBody;
        return why;
    }

    /// <summary> One for the user alone was clicked: what goes on with a pair ends first, as with any other click. Who dances along with them, empty for nobody. </summary>
    private string ForMeAlone(AnimTile tile)
    {
        var along = tile.Kind.Folder == AnimFolder.Dances && with.Joins == AnimJoins.AtOnce && MayDance(with.Name) ? with.Name : string.Empty;
        if (round is { Pair.Length: > 0 })
            TakeBack("one for you alone was chosen");
        EndDuo("one for you alone was chosen");
        return along;
    }

    /// <summary> This companion is out and drawn, and nothing else has its body. </summary>
    private bool MayDance(string name)
    {
        if (Companion(name) is not { } config || plugin.Companions.View(config) is not { Out: true, Drawn: true, Unseen: false })
            return false;

        lock (deformer.Gate)
            return deformer.Find(name) is { Present: true } them && AnimLayer.TakesPart(them.Runtime) && !IsHeld(them);
    }

    /// <summary> Whom it is played on, the user first. </summary>
    private string[] Who(Round now) => (now.With.Length > 0 ? now.With : now.Along) is { Length: > 0 } other ? [deformer.LocalName, other] : [deformer.LocalName];

    /// <summary> Every frame: a companion that cannot dance along any more is let go of, and the user goes on. One that is only drawn anew is back in it by itself. </summary>
    private void KeepAlong(Round now)
    {
        if (now.Along.Length == 0)
        {
            JoinIn(now);
            return;
        }

        lock (deformer.Gate)
        {
            var them = deformer.Find(now.Along) is { Present: true } here ? here : null;
            var why = them != null && !AnimLayer.TakesPart(them.Runtime) ? "its body takes no part"
                : them != null && IsHeld(them) ? "another plugin plays an animation on it"
                : now.Bodies == null && (them == null || !now.Plays && Time() - now.Since > AlongWithin) ? "it is not drawn" : string.Empty;
            // The user walks on in it and it stands where it was: it comes after them.
            if (why.Length == 0 && Config.AnimWalks && them != null && deformer.Find(deformer.LocalName) is { } own && System.Numerics.Vector3.Distance(own.Place, them.Place) > AlongMost)
            {
                now.CannotAlong = now.Along;
                why = "you walked off";
            }

            if (why.Length > 0)
                LetAlong(now, why);
        }
    }

    /// <summary> A companion that is picked, or is out, only in the middle of a dance dances along from there on. Not one that only stands on top because a pair went from there, and not before whoever
    /// danced along until now is out of it: the user would stop for that. </summary>
    private void JoinIn(Round now)
    {
        if (now is not { Plays: true, Work: null, Bodies: not null, Tile: { Solo: true, Kind.Folder: AnimFolder.Dances } } || with.Joins != AnimJoins.AtOnce || with.Name != now.OnTop || with.Name == now.CannotAlong || !MayDance(with.Name))
            return;

        lock (deformer.Gate)
        {
            if (!layer.FreeFor([deformer.LocalName, with.Name], string.Empty))
                return;
            now.Along = with.Name;
            (now.Bodies, now.Work) = (null, null);
            layer.Ask();
        }

        FileLog.Write($"animations: {now.Along} dances along in {Called(now.Tile)} from here on");
    }

    /// <summary> And so far off the user may be, in metres, where they go on while they walk. </summary>
    private const float AlongMost = 8f;

    /// <summary> Nobody dances along any more. With the gate held. </summary>
    private void LetAlong(Round now, string why)
    {
        if (now.Along.Length == 0)
            return;

        FileLog.Write($"animations: {now.Along} dances along no more in {Called(now.Tile)}: {why}");
        layer.Leave(now.Along);
        now.Along = string.Empty;

        // Being made to measure for one too many: once more, for the user alone.
        if (now.Bodies != null && now.Work == null)
            return;
        (now.Bodies, now.Work) = (null, null);
        layer.Ask();
    }

    /// <summary> Somebody else was picked. One for the user alone goes on, for it has nothing to do with them; only a companion that danced along stops. False for any other. </summary>
    private bool GoesOnAlone(AnimPerson person)
    {
        if (round is not { Tile.Solo: true } now || before is { Tile.Solo: false })
            return false;

        lock (deformer.Gate)
            LetAlong(now, "somebody else was picked");
        now.OnTop = person.Name;
        return true;
    }

    /// <summary> Every frame, with what is on the bodies: a companion that dances along stays on its spot for as long as that goes on, and one that was with the user in the one before goes back to its own. </summary>
    private void AskAlong()
    {
        if ((before ?? round) is not { Plays: true } shown)
            return;

        if (shown.Tile.Solo)
            plugin.Companions.AskWithYou(string.Empty);
        plugin.Companions.AskStay(shown.Along);
    }

    /// <summary> On a worker: the file that fits each body best, made to measure for that one alone. Without one for the companion the user dances by themself. </summary>
    private Opened OpenAlone(AnimLibrary from, AnimTile tile, AnimBody[] bodies)
    {
        var (made, whys) = (new FittedMotion?[bodies.Length], new string[bodies.Length]);
        Parallel.For(0, bodies.Length, b => made[b] = AnimCast.Open(from, tile, [bodies[b]], [0], BodyOf, out whys[b]) is [var one] ? one : null);
        if (made[0] is not { } mine)
            return new Opened(0, bodies, null, string.Empty, whys[0]);
        if (made is [_, null])
            FileLog.Write($"animations: the companion cannot dance along in {Called(tile)}: {whys[1]}");
        return new Opened(0, bodies, made is [_, { } theirs] ? [mine, theirs] : [mine], string.Empty, string.Empty);
    }
}
