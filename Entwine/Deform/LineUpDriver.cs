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

    /// <summary> How many bodies are drawn somewhere else this frame. </summary>
    public int DrawnCount => drawn.Count;

    /// <summary> After the editors began, before the engine's step, once for each partner whose line-up there is. </summary>
    public bool Place(LineUpState state, PoseEditor? own, Vector3 ownPlace, PoseEditor? partner, Vector3 partnerPlace, bool companion, bool gone, float dt, out CompanionLineUp? ask, bool holdOut = false)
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

        var self = state.MoveSelf && !companion;
        var ready = own is { Ready: true } && partner is { Ready: true } && !ReferenceEquals(own, partner) && !drawn.Contains(self ? own : partner)
                    && Finite(ownPlace) && Finite(partnerPlace);
        Ready = ready;
        var ended = state.Step(new LineUpSeen(ready, ownPlace, partnerPlace, !companion, gone), dt, holdOut && ready);
        if (!state.Showing || !ready)
            return ended;

        try
        {
            var user = LineUpMath.AnchorOf(own!.GameRootPosition, own.GameRootRotation, ownPlace.Y);
            if (companion)
            {
                var (spot, facing) = LineUpMath.CompanionSpot(user, state.Shown);
                ask = new CompanionLineUp(spot, facing, state.Weight, state.View);
                return ended;
            }

            var mover = self ? own : partner!;
            var anchor = self ? LineUpMath.AnchorOf(partner!.GameRootPosition, partner.GameRootRotation, partnerPlace.Y) : user;
            var offset = self ? state.Shown.Inverse() : state.Shown;
            var from = mover.GameRootPosition;
            var fromTurn = mover.GameRootRotation;
            var them = LineUpMath.AnchorOf(from, fromTurn, self ? ownPlace.Y : partnerPlace.Y);
            var (to, toTurn) = LineUpMath.Target(anchor, offset, them, from, fromTurn);
            var (at, turn) = LineUpMath.Blend(from, fromTurn, to, toTurn, state.Weight);

            if (!mover.DrawAt(at, turn))
            {
                state.EndBy("too far to draw");
                return true;
            }

            drawn.Add(mover);
            DrewThisFrame = true;
            DrawnAway = Vector3.Distance(at, from);
        }
        catch (Exception e)
        {
            Fail($"{e.GetType().Name}: {e.Message}", state);
        }

        return ended;
    }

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
