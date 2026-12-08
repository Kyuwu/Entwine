using System;
using System.Collections.Generic;
using System.Diagnostics;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Intimate;

/// <summary>
/// Between the flow of intimate mode (Deform.IntimateState) and whoever stands round it: the menu's view is filled
/// from the state and its buttons press the state; what the engine saw of the user's own body becomes what the state
/// is stepped with; and the two bodies are handed what they show. No game types and nothing of ImGui, so every rule
/// in here runs in the offline checks as it runs in the game.
/// </summary>
internal static class IntimateBridge
{
    /// <summary> The one line the menu shows while the pace has no animation to work on: neither of the two plays one that loops. </summary>
    public const string NoLoopNote = "No looping animation to slow.";

    /// <summary>
    /// The one line the menu shows while an animation loops but its speed cannot be set: the game's speed function
    /// was not found, or the speed does not hold. The pace then moves Entwine's own motion only, and the line says so.
    /// </summary>
    public const string NoSpeedNote = "The pace moves only Entwine's own motion.";

    /// <summary> The menu's one line for what the pace cannot do right now; empty while it sets the speed of a looping animation. </summary>
    /// <param name="loops"> One of the two plays a looping animation. </param>
    /// <param name="speedWorks"> Somebody sets the animations' speed, and it works. </param>
    public static string NoteFor(bool on, bool loops, bool speedWorks)
        => !on ? string.Empty : !loops ? NoLoopNote : !speedWorks ? NoSpeedNote : string.Empty;

    // ---- the one clock ----

    /// <summary>
    /// The one clock of intimate mode: microseconds that only ever go up, as fine as the frame's own time is measured.
    /// Every moment the state is handed (a step, a press, what the partner said) is on this clock.
    /// </summary>
    public static long Now()
    {
        var ticks = Stopwatch.GetTimestamp();
        var frequency = Stopwatch.Frequency;
        return ticks / frequency * 1_000_000L + ticks % frequency * 1_000_000L / frequency;
    }

    /// <summary> A moment this many milliseconds before another, on the one clock: when the partner wrote what the mailbox says is this old. </summary>
    public static long Before(long now, int milliseconds) => now - Math.Max(milliseconds, 0) * 1000L;

    // ---- the menu ----

    /// <summary>
    /// Fills the menu's view from the state as it is at this moment. Which buttons do something comes from the flow
    /// itself (<see cref="IntimateState.May"/>), at the same moment a press would be judged at. Call with the state's
    /// lock held (Deformer.Gate). <see cref="IntimateView.Note"/> and the pin are left alone.
    /// </summary>
    /// <param name="partner"> Who the user is with, by name. </param>
    /// <param name="inStep"> The partner's screen follows: see <see cref="IntimateState.InStep"/>. </param>
    public static void Fill(IntimateView view, IntimateState state, string partner, bool inStep, long now)
    {
        view.Active = state.Active;
        if (!state.Active)
        {
            // Off: the menu does not draw. Its buttons are deaf all the same.
            view.MaySlower = view.MayFaster = view.MayClimax = view.MayAgain = false;
            view.InStep = false;
            return;
        }

        var times = state.Times(now);
        view.Partner = partner;
        view.InStep = inStep;
        view.Stage = StageOf(times);
        view.Pace = state.Flow.Step;
        view.PaceLabel = view.Stage switch
        {
            IntimateStage.BuildUp => IntimatePace.Rising,
            IntimateStage.Climax => IntimatePace.Together,
            IntimateStage.After => IntimatePace.Resting,
            _ => IntimatePace.Labels[IntimatePace.Clamp(state.Flow.Step)],
        };
        view.StageTime = times.StageTime;
        view.StageLength = times.StageLength;
        view.AgainIn = times.AgainIn;
        view.ClimaxIn = times.ClimaxIn;
        view.MaySlower = state.May(IntimateButton.Slower, now);
        view.MayFaster = state.May(IntimateButton.Faster, now);
        view.MayClimax = state.May(IntimateButton.Climax, now);
        view.MayAgain = state.May(IntimateButton.Again, now);
        view.LastBy = state.LastBy switch
        {
            IntimateWho.Me => IntimateBy.You,
            IntimateWho.Partner => IntimateBy.Them,
            _ => IntimateBy.Nobody,
        };
        view.LastMove = state.LastDid switch
        {
            IntimateDid.Slower => IntimateMove.Slower,
            IntimateDid.Faster => IntimateMove.Faster,
            IntimateDid.Climax => IntimateMove.Climax,
            IntimateDid.HeldBack => IntimateMove.HeldBack,
            IntimateDid.Again => IntimateMove.Again,
            _ => IntimateMove.None,
        };
    }

    /// <summary> The menu's stage for a moment of the flow: the short lead after the press counts as the build-up it leads into. </summary>
    public static IntimateStage StageOf(in IntimateTimes times) => times.Phase switch
    {
        IntimatePhase.Build => IntimateStage.BuildUp,
        IntimatePhase.Flow when times.Leading => IntimateStage.BuildUp,
        IntimatePhase.Climax => IntimateStage.Climax,
        IntimatePhase.After => IntimateStage.After,
        _ => IntimateStage.Going,
    };

    /// <summary>
    /// Gives the view's four buttons their work: each presses the state once, with the state's lock held
    /// (Deformer.Gate) and at the clock's moment. <paramref name="pressed"/> hears of each press that changed anything,
    /// after the lock is let go.
    /// </summary>
    public static void Wire(IntimateView view, IntimateState state, object gate, Func<long> clock, Action<IntimateButton>? pressed = null)
    {
        void Press(IntimateButton button)
        {
            bool took;
            lock (gate)
                took = state.Press(button, clock());

            if (took)
                pressed?.Invoke(button);
        }

        view.Slower = () => Press(IntimateButton.Slower);
        view.Faster = () => Press(IntimateButton.Faster);
        view.Climax = () => Press(IntimateButton.Climax);
        view.Again = () => Press(IntimateButton.Again);
    }

    // ---- what the engine saw ----

    /// <summary>
    /// What the state is stepped with this frame, from what the engine's last step left of the user's own body.
    /// </summary>
    /// <param name="own"> The user's own body; null while it is not in the scene. </param>
    /// <param name="link"> <see cref="LinkEngine.IntimateLinkOf"/> of that body; nothing while there is none. </param>
    /// <param name="drawn"> Whether a body is drawn this frame. </param>
    /// <param name="loops"> Whether a body plays a looping animation this frame. </param>
    /// <param name="switches"> Entwine is on, adult content is on, and the "Intimate mode" switch is on. </param>
    public static IntimateSeen See(IntimateState state, Member? own, in IntimateLink link, Func<Member, bool> drawn, Func<Member, bool> loops, bool switches)
    {
        // While it is on, the partner is whoever it is on with; before, whoever a plug is in with.
        var partner = state.Active ? state.Partner as Member : link.Partner;
        var here = partner != null && drawn(partner);
        var loop = (own != null && loops(own)) || (partner != null && loops(partner));

        // A body that takes no part in anything for adults never does in this either, whichever of the two it is.
        var allowed = switches && own is { NoAdult: false } && !(partner?.NoAdult ?? false) && !(link.Partner?.NoAdult ?? false);
        return new IntimateSeen(own != null && link.In, own != null ? link.Partner : null, here, loop, allowed);
    }

    /// <summary>
    /// Hands every body what it is to show of the climax this frame: the user's own and the partner's what the state
    /// says, and every other body nothing. A body whose setup takes no part in the climax keeps only what the pace
    /// does to it; one that does not make the climax's face shows none.
    /// </summary>
    public static void Bodies(IntimateState state, IReadOnlyList<Member> members, Member? own)
    {
        foreach (var member in members)
            member.Climax = BodyFor(state, member, own);
    }

    /// <summary> What one body is to show this frame: see <see cref="Bodies"/>. Nothing at all once intimate mode has faded out. </summary>
    public static ClimaxBody BodyFor(IntimateState state, Member member, Member? own)
    {
        if (!state.Active && state.Shown <= 0f)
            return default;

        if (own != null && ReferenceEquals(member, own))
            return For(member, state.BodyOf(own: true));

        return state.ShownPartner is Member partner && ReferenceEquals(member, partner) ? For(member, state.BodyOf(own: false)) : default;
    }

    private static ClimaxBody For(Member member, ClimaxBody body)
    {
        if (!member.Setup.Climax)
            return new ClimaxBody { Gives = body.Gives, Rock = body.Rock, Rate = body.Rate, Shown = body.Shown };

        if (!member.Setup.ClimaxFace)
            body.Face = 0f;
        return body;
    }

    /// <summary> Takes the climax off every body again, as when intimate mode has faded out. </summary>
    public static void Clear(IReadOnlyList<Member> members)
    {
        foreach (var member in members)
            member.Climax = default;
    }
}
