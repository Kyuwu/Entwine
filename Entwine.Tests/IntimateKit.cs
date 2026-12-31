using System;
using System.Collections.Generic;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Pairing;
using Entwine.Windows;

namespace Entwine.Tests;

/// <summary> Intimate mode of one couple on a made-up clock, without bodies and without the game: the real state, the real bridge and the menu's view, wired as the plugin wires them. </summary>
internal sealed class IntimateRun
{
    public readonly IntimateState State = new();
    public readonly IntimateView View = new();

    /// <summary> Stands in for Deformer.Gate. </summary>
    public readonly object Gate = new();

    /// <summary> Stands in for the partner's body. </summary>
    public object Partner = new();
    public string PartnerName = "Mira Sol";

    /// <summary> The made-up clock, in microseconds. </summary>
    public long Micros = 5_000_000;

    /// <summary> What the engine would see: a plug is in, the partner is drawn, one of the two loops, and it is allowed. </summary>
    public bool In = true, Here = true, Loop = true, Allowed = true;

    /// <summary> The user's own plug is the one that is in. </summary>
    public bool Gives = true;

    /// <summary> The user is drawn; what a hand does at their own places; and nothing keeps them from a round alone. </summary>
    public bool OwnHere = true, MayAlone = true;
    public SoloTouch Touch;

    /// <summary> The user's own looping animation plays. </summary>
    public bool OwnLoop = true;

    /// <summary> The partner is a pair whose screen has intimate mode too, and says so every frame; false for a companion or an older Entwine. </summary>
    public bool Paired = true;

    /// <summary> The partner's Entwine is from before socket picks (0.20.1): their records say they know neither Sync nor Line up. </summary>
    public bool PartnerOld;

    /// <summary> An animation of the tab stands still outside with the two in it, as the engine would say (Deformer.StandsOutside); and whether the partner's screen says the same, null for as this one does. </summary>
    public bool StandsOut;
    public bool? PartnerStands;

    /// <summary> What the partner's screen says of the flow, with the knows bits their Entwine writes. </summary>
    private IntimateShared FromPartner(IntimateShared flow)
        => PartnerOld ? flow with { KnowsSync = false, KnowsLineUp = false, Socket = SocketPick.None, SocketRev = 0, Paused = false }
            : flow with { KnowsSync = true, KnowsLineUp = true, KnowsFinish = !PartnerBefore18, PullOut = !PartnerBefore18 && partnerWantsOut, Aim = PartnerBefore18 ? FinishAim.Auto : flow.Aim,
                Paused = PartnerStands ?? flow.Paused };

    /// <summary> The partner asked for a pull-out themselves: their screen says that of them, never what the user asked for. </summary>
    private bool partnerWantsOut;

    /// <summary> The partner's Entwine is 1.7: it shares picks, but knows neither Outside nor how the climax ends. </summary>
    public bool PartnerBefore18;

    public float Fps = 60f;

    /// <summary> What the engine would say of the body entered and the plug in it: none by default, which is a body without both sockets. </summary>
    public PickSockets Sockets;
    public float ChangeFor = 1.2f;
    private float changing;

    /// <summary> How far the partner's cum may go on the user, and the user's on the partner, as the engine would hand it over. </summary>
    public PairCum OnMe = PairCum.Anywhere, OnThem = PairCum.Anywhere;

    /// <summary> Every press on the row of sockets that was taken or was out of reach: what the bridge reports. </summary>
    public readonly List<(SocketPick Pick, PickResult Result)> Picks = new();

    /// <summary> Every press that changed the flow, in order: what the bridge's buttons report. </summary>
    public readonly List<IntimateButton> Reached = new();

    private readonly IntimateFlow theirs = new();

    /// <summary> Every pick of how the climax ends that was taken: what the bridge reports, a place only where one was pressed. </summary>
    public readonly List<(bool PullOut, FinishAim? Aim)> Finishes = new();

    public IntimateRun() => IntimateBridge.Wire(View, State, Gate, () => Micros, Reached.Add, (pick, result) => Picks.Add((pick, result)), (pullOut, aim) => Finishes.Add((pullOut, aim)));

    /// <summary> How long the engine takes to lay a plug outside, and to take it back in, in this kit. </summary>
    public float OutFor = 0.4f;
    private float outing;
    private SocketPick wasIn;

    public float Seconds => Micros / 1_000_000f;

    /// <summary> One frame: the clock goes on, the state is stepped, the partner's screen says "on", the view is filled. </summary>
    public void Frame()
    {
        var dt = 1f / Fps;
        Micros += (long)Math.Round(1_000_000.0 / Fps);
        lock (Gate)
        {
            State.Touch = Touch;
            var seen = new IntimateSeen(In, In ? Partner : null, Here, Loop, Allowed, OwnHere, Touch.Holds, MayAlone);
            if (StandsOut)
                seen = seen with { In = true, Partner = Partner, PartnerHere = Here, Loop = true, AtOnce = true };
            State.Paused = StandsOut && seen.Allowed;
            State.Step(seen, Gives, Micros, dt);
            FollowPick(dt);
            State.KeepTo(OnMe, OnThem, Micros);
            if (Paired && State.Partner != null)
                State.Hear(IntimateWire.Says.On, FromPartner(State.Share(Micros)), Micros, false, Micros);
            Fill();
        }
    }

    /// <summary> As the engine does with a pick: over to it once it has had the time, while it is in reach. </summary>
    private void FollowPick(float dt)
    {
        var pick = State.Active ? State.Socket.Pick : SocketPick.None;

        // Kept out (Outside picked, or pulled out) the plug lies outside a little later; let back in, it returns to where it was or to the one picked.
        var keptOut = State.Active && State.KeepsOut(Micros);
        var lies = Sockets.In == SocketPick.Outside;
        outing = keptOut != lies && Sockets.In != SocketPick.None ? outing + dt : 0f;
        if (outing >= OutFor)
        {
            if (keptOut)
                (wasIn, Sockets) = (Sockets.In, Sockets with { In = SocketPick.Outside });
            else
                Sockets = Sockets with { In = pick is SocketPick.Vagina or SocketPick.Anus && Sockets.InReach(pick) ? pick : wasIn };
            outing = 0f;
        }

        changing = pick is SocketPick.Vagina or SocketPick.Anus && Sockets.Both && Sockets.In is SocketPick.Vagina or SocketPick.Anus && Sockets.In != pick && Sockets.InReach(pick) ? changing + dt : 0f;
        if (changing >= ChangeFor)
            (Sockets, changing) = (Sockets with { In = pick }, 0f);
        State.Sockets = State.Active ? Sockets : default;
    }

    /// <summary> The user presses one of the two sockets of the menu's row, through the view as the window does. </summary>
    public IntimateRun PickSocket(SocketPick pick)
    {
        View.PickSocket?.Invoke(IntimateBridge.IndexOf(pick));
        lock (Gate)
            Fill();
        return this;
    }

    /// <summary> The user presses Inside or Pull out on the menu's Finish row, through the view as the window does. </summary>
    public IntimateRun PickFinish(bool pullOut)
    {
        View.PickFinish?.Invoke(pullOut);
        lock (Gate)
            Fill();
        return this;
    }

    /// <summary> The user picks where a pull-out is aimed, through the view as the window does. </summary>
    public IntimateRun PickAim(FinishAim aim)
    {
        View.PickAim?.Invoke((int)aim);
        lock (Gate)
            Fill();
        return this;
    }

    /// <summary> The partner's screen picks how the climax ends: its record comes with it and a number past this screen's. </summary>
    public IntimateRun PartnerFinishes(bool pullOut, FinishAim aim)
    {
        partnerWantsOut = pullOut;
        lock (Gate)
        {
            var share = State.Share(Micros) with { SocketRev = (ushort)(State.Socket.Rev + 1), KnowsSync = true, KnowsLineUp = true, KnowsFinish = true, PullOut = pullOut, Aim = aim };
            State.Hear(IntimateWire.Says.On, share, Micros, false, Micros);
            Fill();
        }

        return this;
    }

    /// <summary> The partner's screen picks a socket: its record comes with the pick and a number past this screen's. </summary>
    public IntimateRun PartnerPicks(SocketPick pick)
    {
        lock (Gate)
        {
            var share = State.Share(Micros) with { Socket = pick, SocketRev = (ushort)(State.Socket.Rev + 1), KnowsSync = true, KnowsLineUp = true, KnowsFinish = !PartnerBefore18, PullOut = partnerWantsOut };
            State.Hear(IntimateWire.Says.On, share, Micros, false, Micros);
            Fill();
        }

        return this;
    }

    /// <summary> Fills the view from the state as it is at this moment of the clock. </summary>
    public void Fill() => IntimateBridge.Fill(View, State, State.Solo ? string.Empty : PartnerName, State.InStep(Micros), Micros, OwnLoop);

    public IntimateRun Wait(float seconds)
    {
        var until = Micros + (long)Math.Round(seconds * 1_000_000.0);
        while (Micros < until)
            Frame();
        return this;
    }

    /// <summary> Goes on until something is so, for at most this long; how long it took in seconds, or NaN when it never was. </summary>
    public float Until(Func<bool> so, float most = 40f)
    {
        var began = Micros;
        var until = Micros + (long)Math.Round(most * 1_000_000.0);
        while (Micros < until)
        {
            Frame();
            if (so())
                return (Micros - began) / 1_000_000f;
        }

        return float.NaN;
    }

    /// <summary> A plug goes in and stays until intimate mode is on. </summary>
    public IntimateRun Begin()
    {
        In = true;
        Until(() => State.Active, 5f);
        return this;
    }

    /// <summary> The user presses a button of the menu, through the view as the window does. </summary>
    public IntimateRun Press(IntimateButton button)
    {
        (button switch
        {
            IntimateButton.Slower => View.Slower,
            IntimateButton.Faster => View.Faster,
            IntimateButton.Climax => View.Climax,
            _ => View.Again,
        })?.Invoke();
        lock (Gate)
            Fill();
        return this;
    }

    /// <summary> The partner presses a button on their screen, and this screen hears of it at once. </summary>
    public bool PartnerPress(IntimateButton button)
    {
        lock (Gate)
        {
            theirs.Merge(State.Share(Micros) with { Mine = false }, Micros, true);
            if (!theirs.Press(button, Micros))
                return false;

            State.Hear(IntimateWire.Says.On, FromPartner(theirs.Share(Micros)), Micros, true, Micros);
            Fill();
            return true;
        }
    }

    /// <summary> From going at a pace to the first frame of a phase, pressing what it takes: Climax for the build-up and beyond. </summary>
    public IntimateRun To(IntimatePhase phase)
    {
        if (phase is IntimatePhase.Build or IntimatePhase.Climax or IntimatePhase.After && !State.Flow.HasClimax)
            Press(IntimateButton.Climax);
        Until(() => State.Now.Phase == phase, 30f);
        return this;
    }
}
