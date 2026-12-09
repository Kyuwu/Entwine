using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> What the line-up asks of a companion this frame: stand here, facing this way (radians), this far on its way from where it stood. </summary>
internal readonly record struct CompanionLineUp(Vector3 Spot, float Facing, float Weight);

/// <summary>
/// Draws partners lined up, once a frame in the render hook, with the deformer's gate held. For a player (paired or
/// not, with Entwine or without) it moves only how the partner is drawn on this screen: the partner's bone editor is
/// told where the root is drawn before the engine's step (so every hand and plug solves against the body where it
/// shows), and after the step every bone of the partner is turned and moved to match (<see cref="PoseEditor.BakeDrawnAt"/>).
/// That is the only thing written, the same bone writes Entwine always makes, undone by the game itself the next
/// frame. Nobody's place in the game is written, not the partner's and never the user's own. For a companion of the
/// user's own, its place is asked of the companion service instead, which already puts it where it belongs.
/// No game types in here: the deformer reads the places from the game and hands them in, so the offline checks run
/// this as the plugin does. Several partners may be lined up at once, each with its own state.
/// </summary>
internal sealed class LineUpDriver
{
    // The editors told where they are drawn this frame, to be baked after the engine's step.
    private readonly List<PoseEditor> drawn = new();

    /// <summary> Why it does nothing any more, in words for the log; null while it works. Once set, it stays until the plugin starts again. </summary>
    public string? Failure { get; private set; }

    public bool Works => Failure == null;

    /// <summary> What the last <see cref="Place"/> did, for the log and the checks: drawn somewhere else this frame, and how far from where the game has it. </summary>
    public bool DrewThisFrame { get; private set; }

    public float DrawnAway { get; private set; }

    /// <summary> Both of the two were drawn at the last <see cref="Place"/>, so the line-up can show: for the button. </summary>
    public bool Ready { get; private set; }

    /// <summary> How many bodies are drawn somewhere else this frame. </summary>
    public int DrawnCount => drawn.Count;

    /// <summary>
    /// After the editors began, before the engine's step, once for each partner whose line-up there is. Steps the
    /// line-up's state (its rules of when it ends by itself, its easing) and, while it shows, tells the partner's
    /// editor where the partner is drawn, or says where a companion is to stand.
    /// </summary>
    /// <param name="own"> The user's own editor this frame; null while not drawn. Never drawn anywhere else. </param>
    /// <param name="ownPlace"> The user's own place in the game: the ground the user stands on. </param>
    /// <param name="partner"> The partner's editor this frame; null while not drawn. </param>
    /// <param name="partnerPlace"> The partner's place in the game, never where they are drawn. </param>
    /// <param name="companion"> The partner is a companion of the user's own. </param>
    /// <param name="gone"> The partner is not in the scene at all. </param>
    /// <param name="ask"> For a companion: where it is to stand this frame; null for none. </param>
    /// <param name="holdOut"> A line-up that is off waits where it is instead of easing out (see <see cref="LineUpState.Step"/>). </param>
    /// <returns> True on the frame the line-up ended by itself (the partner is to be told). </returns>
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

        // The user's own body is never drawn anywhere else, whatever it is handed in as.
        var ready = own is { Ready: true } && partner is { Ready: true } && !ReferenceEquals(own, partner) && !drawn.Contains(partner)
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
                ask = new CompanionLineUp(spot, facing, state.Weight);
                return ended;
            }

            var from = partner!.GameRootPosition;
            var fromTurn = partner.GameRootRotation;
            var them = LineUpMath.AnchorOf(from, fromTurn, partnerPlace.Y);
            var (to, toTurn) = LineUpMath.Target(user, state.Shown, them, from, fromTurn);
            var (at, turn) = LineUpMath.Blend(from, fromTurn, to, toTurn, state.Weight);

            // Refused: no number, or further from where the game has the partner than any line-up goes. It ends.
            if (!partner.DrawAt(at, turn))
            {
                state.EndBy("too far to draw");
                return true;
            }

            drawn.Add(partner);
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

    /// <summary>
    /// True while the user's own hands, hug or plugs, or a plug in one of the user's own openings, still have weight:
    /// they reach for the partner where the partner is drawn, so a line-up of a switched-off Entwine waits on the
    /// user's spot until they have eased out. As the engine's last step left them.
    /// </summary>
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
