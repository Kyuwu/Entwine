using System;
using System.Collections.Generic;
using Entwine.Deform;

namespace Entwine.Intimate;

/// <summary> Adjust and Line up of others: a pair near says where their own body is drawn with somebody else (<see cref="SpotSaid"/>), and it is drawn there on this screen too. Each word moves the
/// body of whoever said it and nobody else's, and the user's own body is never moved by it. </summary>
internal sealed partial class PartnerTools
{
    private readonly Dictionary<(int Index, ulong Id), WatchedSpot> spots = new();
    private readonly List<(int Index, ulong Id)> spotsOver = new();
    private bool spotsFailed;

    /// <summary> For the checks: how many pairs say right now where they are drawn with somebody else. </summary>
    internal int SpotsWatched
    {
        get
        {
            lock (gate)
                return spots.Count;
        }
    }

    /// <summary> For pairing, on the game's main thread, every frame: where Adjust draws the user's own body with somebody, for the pairs near who are not in it, and who that somebody is by their place
    /// in the game's object table. False while the user's own body is drawn where the game has it: whoever only stays has nothing to say, and nobody speaks for the other one. With a companion there is no
    /// such somebody (<paramref name="companion"/>): pairs have that one against where the game has the user (SharedCompanion.LineUp), and so the user's own body is said against that as well. </summary>
    public bool TryShareSpot(out int withIndex, out ulong withId, out bool companion, out SpotSaid said)
    {
        (withIndex, withId, companion, said) = (-1, 0UL, false, default);
        lock (gate)
        {
            var now = Clock();
            foreach (var (name, line) in lineUps)
            {
                var state = line.State;

                // One of the two who is drawn anew is away for a moment: said on for as long as the line-up itself waits for them, or everybody who watches would see the user hop back and forth.
                if (!state.On || now - line.ShownAt > (long)(LineUpState.GoneEnd * 1_000_000f) || (!state.MoveSelf && state.Still == LineUpOffset.Zero))
                    continue;

                if (line.Companion)
                {
                    var me = state.Spots(line.Home).Me;
                    if (LineUpState.AtHome(me))
                        continue;

                    (companion, said) = (true, new SpotSaid(true, false, me.Clamped().Quantized()));
                    return true;
                }

                foreach (var (seat, index, id, isCompanion) in seated)
                {
                    if (seat != name || isCompanion)
                        continue;

                    (withIndex, withId) = (index, id);
                    said = new SpotSaid(true, state.MoveSelf, (state.MoveSelf ? state.Rows : state.Still).Clamped().Quantized());
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary> For pairing, on the game's main thread: the pair at this place in the game's object table says this of where their own body is drawn with somebody else, in a record so many
    /// milliseconds old. Only their own body is ever drawn by it. </summary>
    public void HearSpot(int index, ulong id, int withIndex, ulong withId, in SpotSaid said, int ageMilliseconds)
    {
        if (!plugin.Configuration.Works)
            return;

        lock (gate)
        {
            if (spotsFailed || !lineUpDriver.Works)
                return;

            var key = (index, id);
            if (!spots.TryGetValue(key, out var spot))
            {
                // Only somebody of the scene, and not while this screen shows nothing of it anyway.
                if (!said.On || !plugin.Configuration.AdultContent || spots.Count >= Deformer.MaxMembers
                    || SeatedAt(index, id, out var companion) is not { } name || companion || IsOwn(name))
                    return;

                spots[key] = spot = new WatchedSpot();
                FileLog.Write($"line-up: {name}, a pair, says where their own body is drawn: it is drawn there here too");
            }

            var now = Clock();
            spot.Hear(said, withIndex, withId, IntimateBridge.Before(now, ageMilliseconds), now);
        }
    }

    /// <summary> Once a frame in the render hook with the gate held, after the user's own line-ups had their say and before the engine's step: every pair who says so is drawn where their own screen
    /// has them. An error in it ends this alone for the session, with one line in the log. </summary>
    private void FrameSpots(IReadOnlyList<SceneMember> scene, SceneMember? own, bool live, float dt)
    {
        if (spots.Count == 0)
            return;

        if (spotsFailed || !lineUpDriver.Works)
        {
            spots.Clear();
            return;
        }

        try
        {
            // As for the rounds of others: with Entwine and adult content on, whatever the switch of intimate mode says.
            var watching = live && plugin.Configuration.AdultContent;
            var now = Clock();
            spotsOver.Clear();

            // Whoever stays first: whoever moves goes by where the other one is drawn.
            for (var pass = 0; pass < 2; pass++)
            {
                foreach (var (key, spot) in spots)
                {
                    if (spot.Moves == (pass == 1) && !StepSpot(scene, own, key, spot, watching, now, dt))
                        spotsOver.Add(key);
                }
            }

            foreach (var key in spotsOver)
                spots.Remove(key);
        }
        catch (Exception e)
        {
            spotsFailed = true;
            spots.Clear();
            FileLog.Write($"line-up: where pairs are drawn with others is no longer shown this session ({e.GetType().Name}: {e.Message})");
        }
    }

    /// <summary> One pair for one frame. False once nothing of it is left. </summary>
    private bool StepSpot(IReadOnlyList<SceneMember> scene, SceneMember? own, (int Index, ulong Id) key, WatchedSpot spot, bool watching, long now, float dt)
    {
        spot.Drew = false;
        var who = PlayerAt(scene, own, key.Index, key.Id);
        var mine = who != null && lineUps.TryGetValue(who.Name, out var line) && (line.State.On || line.State.Showing);

        // While they are drawn with the user, their Entwine tells the user nothing of the others, not even that it is over: what was said until now counts no more, only a word said after this does.
        if (mine)
            spot.Walked(now);

        // Whoever is not drawn, whom an animation places, or whom the user's own Adjust or round has, is left to that: at once, with nothing to ease.
        if (who == null || who.Runtime.Editor is not { Ready: true, DrawnElsewhere: false } editor || placedNames.Contains(who.Name)
            || string.Equals(who.Name, intimate, StringComparison.Ordinal) || mine)
        {
            spot.Lost();
            return spot.Step(now, dt, false, null);
        }

        var at = AnchorOf(who, editor);
        spot.Faces(at.Yaw);
        var walks = who.Walks;

        // In group pose a copy the user put somewhere else with a posing tool stays there: against the other one it would be pulled back wherever it is put. Whoever stays goes along with the tool anyway,
        // as they are drawn against their own place.
        var wanted = watching && !(spot.Moves && who.PosedAway);
        spots.TryGetValue((spot.WithIndex, spot.WithId), out var other);

        LineUpOffset? target = null;
        if (!spot.Moves)
        {
            // Whoever stays says where their own body is against where the game has it: that needs nobody else.
            target = spot.Said;
        }
        else if (PlayerAt(scene, own, spot.WithIndex, spot.WithId) is { } partner && !ReferenceEquals(partner, who) && partner.Runtime.Editor is { Ready: true } theirs
                 && !placedNames.Contains(partner.Name))
        {
            walks |= partner.Walks;

            // Both say they move, for the moment in which that is swapped: each stays as drawn, which is where the swap leaves them.
            var both = other is { On: true, Moves: true } && other.WithIndex == key.Index && other.WithId == key.Id;
            if (!both)
            {
                // The other one's spot is where this screen draws them: where the game has them, or that moved by their own word.
                var spotAt = AnchorOf(partner, theirs);
                // Only by what they say as the one who stays in this very line-up: where another one has them says nothing here, as on the two's own screens.
                if (other is { Drew: true, Moves: false } && other.WithIndex == key.Index && other.WithId == key.Id)
                    spotAt = LineUpMath.Moved(spotAt, other.Shown);
                target = LineUpMath.Between(at, LineUpMath.Moved(spotAt, spot.Said));
            }
        }
        else if (PlayerAt(scene, own, spot.WithIndex, spot.WithId) == null && plugin.Deformer.BystanderAt(spot.WithIndex, spot.WithId) is { } place)
        {
            // In sight and not in the scene, as one who is no pair of the user's: this screen draws them where the game has them, and that is all it takes.
            walks |= spot.WithMoves.Step(place.Spot, dt);
            target = LineUpMath.Between(at, LineUpMath.Moved(place, spot.Said));
        }
        else
        {
            // Nobody here to be drawn against: back to where the game has them.
            wanted = false;
        }

        if (walks)
            spot.Walked(now);

        // Further than anybody can be drawn from where the game has them: not at all, rather than part of the way.
        if (target is { } there && !(there.Local.Length() <= PoseEditor.MaxDrawnAway))
            wanted = false;

        if (!spot.Step(now, dt, wanted && !walks, target))
            return false;
        if (!spot.Showing)
            return true;

        if (lineUpDriver.DrawWatched(editor, at, spot.Shown, spot.Weight))
            spot.Drew = true;
        else
            spot.Lost();
        return true;
    }

    /// <summary> A player of the scene by their place in the game's object table: never the user, never a companion. </summary>
    private static SceneMember? PlayerAt(IReadOnlyList<SceneMember> scene, SceneMember? own, int index, ulong id)
    {
        if (index < 0)
            return null;

        for (var i = 0; i < scene.Count; i++)
        {
            var member = scene[i];
            if (member.Slot.IsSet && member.Slot.ObjectIndex == index && member.Slot.GameObjectId == id && !member.FromCompanion && !member.Runtime.IsLocal && !ReferenceEquals(member, own))
                return member;
        }

        return null;
    }
}
