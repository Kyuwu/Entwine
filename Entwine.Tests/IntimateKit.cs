using System;
using System.Collections.Generic;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Windows;

namespace Entwine.Tests;

/// <summary>
/// Intimate mode of one couple on a made-up clock, without bodies and without the game: the real state, the real
/// bridge and the menu's view, wired as the plugin wires them. Each frame the state is told what the engine would
/// have seen (<see cref="In"/>, <see cref="Here"/>, <see cref="Loop"/>, <see cref="Allowed"/>) and the view is
/// filled. For the offline checks, and for the preview's pictures of the menu.
/// </summary>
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

    /// <summary> The partner is a pair whose screen has intimate mode too, and says so every frame; false for a companion or an older Entwine. </summary>
    public bool Paired = true;

    /// <summary> The partner's Entwine is from before socket picks (0.20.1): their records say they know neither Sync nor Line up. </summary>
    public bool PartnerOld;

    /// <summary> What the partner's screen says of the flow, with the knows bits their Entwine writes. </summary>
    private IntimateShared FromPartner(IntimateShared flow)
        => PartnerOld ? flow with { KnowsSync = false, KnowsLineUp = false, Socket = SocketPick.None, SocketRev = 0 } : flow with { KnowsSync = true, KnowsLineUp = true };

    public float Fps = 60f;

    /// <summary>
    /// What the engine would say of the body entered and the plug in it: none by default, which is a body without both
    /// sockets. With both, a pick that is in reach has the plug in it <see cref="ChangeFor"/> seconds later, as the
    /// engine takes about that long to go over.
    /// </summary>
    public PickSockets Sockets;
    public float ChangeFor = 1.2f;
    private float changing;

    /// <summary> Every press on the row of sockets that was taken or was out of reach: what the bridge reports. </summary>
    public readonly List<(SocketPick Pick, PickResult Result)> Picks = new();

    /// <summary> Every press that changed the flow, in order: what the bridge's buttons report. </summary>
    public readonly List<IntimateButton> Reached = new();

    // The partner's own flow, to make what their screen says after a press of theirs.
    private readonly IntimateFlow theirs = new();

    public IntimateRun() => IntimateBridge.Wire(View, State, Gate, () => Micros, Reached.Add, (pick, result) => Picks.Add((pick, result)));

    public float Seconds => Micros / 1_000_000f;

    /// <summary> One frame: the clock goes on, the state is stepped, the partner's screen says "on", the view is filled. </summary>
    public void Frame()
    {
        var dt = 1f / Fps;
        Micros += (long)Math.Round(1_000_000.0 / Fps);
        lock (Gate)
        {
            State.Step(new IntimateSeen(In, In ? Partner : null, Here, Loop, Allowed), Gives, Micros, dt);
            FollowPick(dt);
            if (Paired && State.Active)
                State.Hear(IntimateWire.Says.On, FromPartner(State.Share(Micros)), Micros, false, Micros);
            Fill();
        }
    }

    /// <summary> As the engine does with a pick: over to it once it has had the time, while it is in reach. The host hands the state what the engine says. </summary>
    private void FollowPick(float dt)
    {
        var pick = State.Active ? State.Socket.Pick : SocketPick.None;
        changing = pick != SocketPick.None && Sockets.Both && Sockets.In != pick && Sockets.InReach(pick) ? changing + dt : 0f;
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

    /// <summary> Fills the view from the state as it is at this moment of the clock. </summary>
    public void Fill() => IntimateBridge.Fill(View, State, PartnerName, State.InStep(Micros), Micros);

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

    /// <summary> The partner presses a button on their screen, and this screen hears of it at once. True when their screen took the press. </summary>
    public bool PartnerPress(IntimateButton button)
    {
        lock (Gate)
        {
            // Their screen is where this one is, then they press.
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
