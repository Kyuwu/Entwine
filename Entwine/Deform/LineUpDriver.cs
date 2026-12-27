using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> What the line-up asks of a companion this frame: stand here, facing this way (radians), this far on its way from where it stood; and the offset from its owner as set, for their pairs. </summary>
internal readonly record struct CompanionLineUp(Vector3 Spot, float Facing, float Weight, LineUpOffset Offset = default);

/// <summary> Draws partners lined up, once a frame in the render hook, with the deformer's gate held. </summary>
internal sealed class LineUpDriver
{
    private readonly List<PoseEditor> drawn = new();

    /// <summary> Why it does nothing any more, in words for the log; null while it works. </summary>
    public string? Failure { get; private set; }

    public bool Works => Failure == null;

    /// <summary> What the last <see cref="Place"/> did, for the log and the checks: drawn somewhere else this frame, and how far from where the game has it. </summary>
    public bool DrewThisFrame { get; private set; }

    public float DrawnAway { get; private set; }

    /// <summary> Both of the two were drawn at the last <see cref="Place"/>, so the line-up can show: for the button. </summary>
    public bool Ready { get; private set; }

    /// <summary> After the editors began, before the engine's step, once for each partner whose line-up there is. </summary>
    /// <param name="home"> For a companion, which really stands where it is put: where it stood against the user before; null for where it is. </param>
    public bool Place(LineUpState state, PoseEditor? own, Vector3 ownPlace, PoseEditor? partner, Vector3 partnerPlace, bool companion, bool gone, float dt, out CompanionLineUp? ask, bool holdOut = false,
        LineUpOffset? home = null)
    {
        ask = null;
        DrewThisFrame = false;
        DrawnAway = 0f;

        if (!Works)
        {
            Ready = false;
            state.Stop();
            return false;
        }

        if (companion)
            return PlaceCompanion(state, own, ownPlace, partner, partnerPlace, gone, dt, holdOut, home, out ask);

        var self = state.MoveSelf;
        var bothMoved = (state.Still != LineUpOffset.Zero || state.StillShown != LineUpOffset.Zero);
        var ready = own is { Ready: true } && partner is { Ready: true } && !ReferenceEquals(own, partner) && !drawn.Contains(self ? own : partner)
                    && !(bothMoved && drawn.Contains(self ? partner : own)) && Finite(ownPlace) && Finite(partnerPlace);
        Ready = ready;
        LineUpAnchor user = default, them = default;
        if (ready)
        {
            user = LineUpMath.AnchorOf(own!.GameRootPosition, own.GameRootRotation, ownPlace.Y);
            them = LineUpMath.AnchorOf(partner!.GameRootPosition, partner.GameRootRotation, partnerPlace.Y);
            state.See(LineUpMath.Between(user, them));
        }

        var ended = state.Step(new LineUpSeen(ready, ownPlace, partnerPlace, true, gone), dt, holdOut && ready);
        if (!state.Showing || !ready)
            return ended;

        try
        {
            var shown = state.Shown;

            // The one who does not move may stand somewhere else too, from when that one was moved; the other goes by where they are drawn.
            var (mover, moverAt, other, otherAt) = self ? (own!, user, partner!, them) : (partner!, them, own!, user);
            if ((state.StillShown != LineUpOffset.Zero && !Draw(other, otherAt, otherAt, state.StillShown, state.Weight))
                || !Draw(mover, moverAt, LineUpMath.Moved(otherAt, state.StillShown), shown, state.Weight))
            {
                state.EndBy("too far to draw");
                return true;
            }

            DrewThisFrame = true;
            DrawnAway = Vector3.Distance(mover.RootPosition, mover.GameRootPosition);
        }
        catch (Exception e)
        {
            Fail($"{e.GetType().Name}: {e.Message}", state);
        }

        return ended;
    }

    /// <summary> The same with a companion: it is asked to stand where it is put, and the user's own body is only drawn where they moved it. That goes by where the companion stood before, so it lasts while the
    /// companion is drawn anew, or gone, until the line-up ends of that. </summary>
    private bool PlaceCompanion(LineUpState state, PoseEditor? own, Vector3 ownPlace, PoseEditor? partner, Vector3 partnerPlace, bool gone, float dt, bool holdOut, LineUpOffset? home, out CompanionLineUp? ask)
    {
        ask = null;
        var here = own is { Ready: true } && Finite(ownPlace);
        var ready = here && partner is { Ready: true } && !ReferenceEquals(own, partner) && !drawn.Contains(partner) && Finite(partnerPlace);
        Ready = ready;
        LineUpAnchor user = default;
        LineUpOffset? real = null;
        if (here)
        {
            user = LineUpMath.AnchorOf(own!.GameRootPosition, own.GameRootRotation, ownPlace.Y);
            real = home ?? (ready ? LineUpMath.Between(user, LineUpMath.AnchorOf(partner!.GameRootPosition, partner.GameRootRotation, partnerPlace.Y)) : null);
        }

        if (real is { } seen)
            state.See(seen);

        // Too far apart is said by where it stood: where it is put is the user's to say.
        var stood = ready && home != null ? LineUpMath.CompanionSpot(user, real!.Value).Position : partnerPlace;
        var ended = state.Step(new LineUpSeen(ready, ownPlace, stood, false, gone), dt, holdOut && ready);
        if (!state.Showing || real is not { } from)
            return ended;

        try
        {
            var (me, them) = state.Spots(from, shown: true);
            if (ready)
            {
                var (spot, facing) = LineUpMath.CompanionSpot(user, them);
                ask = new CompanionLineUp(spot, facing, state.Weight, state.Spots(from).Them);
            }

            // Not when somebody else's line-up has the user this frame: then the companion alone is where it was put.
            if (LineUpState.AtHome(me) || drawn.Contains(own!))
                return ended;
            if (!Draw(own!, user, user, me, state.Weight))
            {
                ask = null;
                state.EndBy("too far to draw");
                return true;
            }

            DrewThisFrame = true;
            DrawnAway = Vector3.Distance(own!.RootPosition, own.GameRootPosition);
        }
        catch (Exception e)
        {
            Fail($"{e.GetType().Name}: {e.Message}", state);
        }

        return ended;
    }

    /// <summary> Draws one of the two at an offset from a place, so far on the way there; false when that is too far off. </summary>
    private bool Draw(PoseEditor body, in LineUpAnchor bodyAt, in LineUpAnchor from, in LineUpOffset offset, float weight)
    {
        var (root, rootTurn) = (body.GameRootPosition, body.GameRootRotation);
        var (to, toTurn) = LineUpMath.Target(from, offset, bodyAt, root, rootTurn);
        var (at, turn) = LineUpMath.Blend(root, rootTurn, to, toTurn, weight);
        if (!body.DrawAt(at, turn))
            return false;

        drawn.Add(body);
        return true;
    }

    /// <summary> Draws somebody the user only watches where their own Entwine says they are drawn with somebody else: at an offset from where the game has them, in their own frame, so far on the way
    /// there. Never one who is drawn elsewhere already this frame, as the user's own line-up goes first. False when it did not. It is baked with the others (<see cref="Bake"/>). </summary>
    public bool DrawWatched(PoseEditor body, in LineUpAnchor at, in LineUpOffset own, float weight)
        => Works && body.Ready && !body.DrawnElsewhere && !drawn.Contains(body) && Draw(body, at, at, own, weight);

    /// <summary> After the engine's step, before the editors end: the partners' bones are moved to where they are drawn. </summary>
    public void Bake()
    {
        if (drawn.Count == 0)
            return;

        try
        {
            foreach (var editor in drawn)
                editor.BakeDrawnAt();
        }
        catch (Exception e)
        {
            Failure ??= $"{e.GetType().Name}: {e.Message}";
        }
        finally
        {
            drawn.Clear();
        }
    }

    /// <summary> Nothing drawn anywhere else any more, and nothing will be: the reason goes to the log. </summary>
    public void Fail(string why, LineUpState? state = null)
    {
        Failure ??= why;
        drawn.Clear();
        state?.Stop();
    }

    /// <summary> Nothing is to be baked this frame (the line-ups all stopped before the step). </summary>
    public void Drop() => drawn.Clear();

    /// <summary> True while the user's own hands, hug or plugs, or a plug in one of the user's own openings, still have weight. </summary>
    public static bool LinksWeigh(Member? own)
    {
        if (own == null)
            return false;
        if (own.HugWeight > 0f)
            return true;

        foreach (var plug in own.Plugs)
        {
            if (plug.Weight > 0f)
                return true;
        }

        foreach (var socket in own.Sockets)
        {
            if (socket.Weight > 0f)
                return true;
        }

        foreach (var hand in own.Hands)
        {
            if (hand.Weight > 0f)
                return true;
        }

        return false;
    }

    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
