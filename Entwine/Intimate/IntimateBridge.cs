using System;
using System.Collections.Generic;
using System.Diagnostics;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Intimate;

/// <summary> Between the flow of intimate mode (Deform.IntimateState) and whoever stands round it: the menu's view is filled from the state and its buttons press the state. </summary>
internal static class IntimateBridge
{
    /// <summary> The one line the menu shows while the pace has no animation to work on: neither of the two plays one that loops. </summary>
    public const string NoLoopNote = "No looping animation to slow.";

    /// <summary> The one line the menu shows while an animation loops but its speed cannot be set: the game's speed function was not found, or the speed does not hold. </summary>
    public const string NoSpeedNote = "The pace moves only Entwine's own motion.";

    /// <summary> The menu's one line for what the pace cannot do right now; empty while it sets the speed of a looping animation. </summary>
    public static string NoteFor(bool on, bool loops, bool speedWorks)
        => !on ? string.Empty : !loops ? NoLoopNote : !speedWorks ? NoSpeedNote : string.Empty;

    /// <summary> The one clock of intimate mode: microseconds that only ever go up, as fine as the frame's own time is measured. </summary>
    public static long Now()
    {
        var ticks = Stopwatch.GetTimestamp();
        var frequency = Stopwatch.Frequency;
        return ticks / frequency * 1_000_000L + ticks % frequency * 1_000_000L / frequency;
    }

    /// <summary> A moment this many milliseconds before another, on the one clock: when the partner wrote what the mailbox says is this old. </summary>
    public static long Before(long now, int milliseconds) => now - Math.Max(milliseconds, 0) * 1000L;

    /// <summary> Fills the menu's view from the state as it is at this moment. </summary>
    public static void Fill(IntimateView view, IntimateState state, string partner, bool inStep, long now, bool ownLoop = false)
    {
        view.Active = state.Active;
        view.Solo = state.Solo;
        view.Moves = !state.Solo ? SoloMoves.Nothing : state.Touch.Does == SoloHand.Friend ? SoloMoves.Friend
            : state.Touch is { Own: true, Pet: false } touch && (touch.Moves || (touch.Penis && touch.Does == SoloHand.Rests)) ? touch.Right ? SoloMoves.RightHand : SoloMoves.LeftHand
            : ownLoop ? SoloMoves.Emote : SoloMoves.Nothing;
        if (!state.Active)
        {
            view.MaySlower = view.MayFaster = view.MayClimax = view.MayAgain = false;
            view.InStep = false;
            view.ShowSockets = view.MayPickSocket = view.SocketsHereOnly = view.InMouth = false;
            view.ShowFinish = view.MayFinish = view.FinishHereOnly = view.FinishSettled = false;
            view.SocketUsed = view.SocketNote = view.RoleLine = string.Empty;
            view.SocketNoteFresh = false;
            return;
        }

        var times = state.Times(now);
        view.Partner = partner;
        view.InStep = inStep;
        view.RoleLine = state.Solo ? string.Empty : RoleLine(partner, state.BothGive ? Giving.Both : state.Gives ? Giving.Me : Giving.Them);
        view.Stage = StageOf(times);
        view.Pace = state.Flow.Step;
        view.PaceLabel = view.Stage switch
        {
            IntimateStage.BuildUp => IntimatePace.Rising,
            IntimateStage.Climax => state.Solo ? IntimatePace.Coming : IntimatePace.Together,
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
        FillSockets(view, state, partner, now);

        view.SocketsHereOnly = view.ShowSockets && inStep && !state.PartnerTakesPicks;
        view.FinishHereOnly = inStep && !state.PartnerKnowsFinish;
    }

    /// <summary> The menu at rest, once <see cref="Fill"/> saw no round: at no pace, with nobody there. </summary>
    public static void Linger(IntimateView view, bool alone)
    {
        (view.Stage, view.StageTime, view.StageLength, view.AgainIn, view.ClimaxIn) = (IntimateStage.Going, 0f, 0f, 0f, 0f);
        (view.Solo, view.Pace, view.PaceLabel, view.Ring) = (alone, 0, string.Empty, 0f);
        (view.SocketIn, view.SocketPicked, view.PullOut, view.PullOutHeld) = (-1, -1, false, string.Empty);
        (view.Note, view.AutoNote, view.AutoRising) = (string.Empty, string.Empty, false);
    }

    /// <summary> The row of sockets, while the body entered has one of the two: their names and Outside, which the plug is in, which was picked and which are in reach;
    /// the Finish row, while a penis is with it; and for a few seconds what the partner picked. </summary>
    private static void FillSockets(IntimateView view, IntimateState state, string partner, long now)
    {
        var sockets = state.Sockets;
        view.ShowSockets = sockets.Shows;
        view.InMouth = sockets.Mouth;
        view.SocketNames[0] = sockets.NameOf(SocketPick.Vagina);
        view.SocketNames[1] = sockets.NameOf(SocketPick.Anus);
        view.SocketNames[2] = sockets.Shows ? PickSockets.OutsideName : string.Empty;
        view.SocketIn = IndexOf(sockets.In);
        view.SocketPicked = IndexOf(state.Socket.Pick);
        view.SocketReach[0] = sockets.InReach(SocketPick.Vagina);
        view.SocketReach[1] = sockets.InReach(SocketPick.Anus);
        view.SocketReach[2] = sockets.Shows;
        view.MayPickSocket = state.MayPick(now);
        view.SocketNote = state.SocketNote(now);
        view.SocketNoteFresh = view.SocketNote.Length > 0 && state.SocketNoteFresh(now);
        if (!view.SocketNoteFresh && sockets.Shows && state.PartnerPickFresh(now))
            (view.SocketNote, view.SocketNoteFresh) = (PickedNote(partner, sockets.NameOf(state.PartnerPicked)), true);
        view.SocketUsed = sockets.Shows ? sockets.NameOf(sockets.In) : string.Empty;

        view.ShowFinish = sockets.Finishes;
        view.MayFinish = state.MayFinish(now);
        view.PullOut = state.Socket.Out;
        view.FinishSettled = sockets.Finishes && state.Settled;
        view.PullOutHeld = view.FinishSettled ? SettledNote(partner, state.ByMine, inside: true) : sockets.Finishes && state.Socket.OutTheirs ? HeldNote(partner) : string.Empty;
        view.Aim = (int)state.Socket.Aim;
        for (var k = 0; k < view.AimReach.Length; k++)
        {
            var may = state.MayAim((FinishAim)k);
            view.AimReach[k] = may && LinkEngine.AimInReach((FinishAim)k, sockets.Side, sockets.Mouth);
            view.AimNot[k] = may ? string.Empty : SettledNote(partner, state.ByMine, inside: false);
        }

        if (!view.SocketNoteFresh && sockets.Finishes && state.PartnerFinishFresh(now))
            (view.SocketNote, view.SocketNoteFresh) = (FinishNote(partner, state.PartnerSaidOut, state.Socket.Aim), true);
    }

    private static string heldFor = string.Empty, heldText = string.Empty;

    /// <summary> What Inside says while the partner wants a pull-out: that is theirs to take back. </summary>
    internal static string HeldNote(string partner)
    {
        if (ReferenceEquals(partner, heldFor) && heldText.Length > 0)
            return heldText;

        var them = ToolsView.FirstName(partner);
        heldFor = partner;
        heldText = $"{(them.Length > 0 ? them : "They")} picked pull out. Only they can take that back.";
        return heldText;
    }

    private static string settledFor = string.Empty, insideText = string.Empty, thereText = string.Empty;
    private static bool settledMine;

    /// <summary> Why a climax only ends outside, or why a place is none to aim at: whoever it would go into or onto picked that for the other. "mine": the user did. </summary>
    internal static string SettledNote(string partner, bool mine, bool inside)
    {
        if (!ReferenceEquals(partner, settledFor) || settledMine != mine || insideText.Length == 0)
        {
            var them = ToolsView.FirstName(partner);
            (settledFor, settledMine) = (partner, mine);
            (insideText, thereText) = mine ? ("You picked: not inside you.", "You picked: not there.")
                : them.Length > 0 ? ($"{them} doesn't want it inside.", $"{them} doesn't want it there.") : ("They don't want it inside.", "They don't want it there.");
        }

        return inside ? insideText : thereText;
    }

    /// <summary> What the menu calls each aim, by its number. </summary>
    internal static readonly string[] AimNames = ["Ahead", "Face", "Chest", "Belly", "Back"];

    private static string finishFor = string.Empty, finishText = string.Empty;
    private static (bool Out, FinishAim Aim) finishOf;

    /// <summary> What the menu says for a few seconds after the partner picked how the climax ends: "Mira picked pull out, on the belly."; made again only when it changes. </summary>
    internal static string FinishNote(string partner, bool pullOut, FinishAim aim)
    {
        if (ReferenceEquals(partner, finishFor) && finishOf == (pullOut, aim) && finishText.Length > 0)
            return finishText;

        (finishFor, finishOf) = (partner, (pullOut, aim));
        var them = ToolsView.FirstName(partner);
        var who = them.Length > 0 ? them : "They";
        finishText = !pullOut ? $"{who} picked inside."
            : aim == FinishAim.Auto ? $"{who} picked pull out."
            : $"{who} picked pull out, on the {AimNames[(int)aim].ToLowerInvariant()}.";
        return finishText;
    }

    /// <summary> Who gives right now, for the menu's role line. </summary>
    internal enum Giving : byte
    {
        Me,
        Them,
        Both,
    }

    private static string roleFor = string.Empty, roleText = string.Empty;
    private static Giving roleGiving;

    /// <summary> The menu's role line: "Giver: you · Receiver: Mira", "Giver: Mira · Receiver: you" or "Both: Giver and Receiver"; made again only when the partner or who gives changes. </summary>
    internal static string RoleLine(string partner, Giving giving)
    {
        if (partner.Length == 0)
            return string.Empty;
        if (ReferenceEquals(partner, roleFor) && giving == roleGiving && roleText.Length > 0)
            return roleText;

        var them = ToolsView.FirstName(partner);
        (roleFor, roleGiving) = (partner, giving);
        roleText = giving switch
        {
            Giving.Both => "Both: Giver and Receiver",
            Giving.Me => $"Giver: you · Receiver: {them}",
            _ => $"Giver: {them} · Receiver: you",
        };
        return roleText;
    }

    private static string pickedFor = string.Empty, pickedName = string.Empty, pickedText = string.Empty;

    /// <summary> What the menu says for a few seconds after the partner picked: "Mira picked anus."; made again only when either changes. </summary>
    internal static string PickedNote(string partner, string socket)
    {
        if (ReferenceEquals(partner, pickedFor) && ReferenceEquals(socket, pickedName) && pickedText.Length > 0)
            return pickedText;

        (pickedFor, pickedName) = (partner, socket);
        var them = ToolsView.FirstName(partner);
        pickedText = $"{(them.Length > 0 ? them : "They")} picked {socket.ToLowerInvariant()}.";
        return pickedText;
    }

    /// <summary> Where a socket is in the menu's row: 0 for the vagina, 1 for the anus, 2 for outside, -1 for none. </summary>
    public static int IndexOf(SocketPick pick) => pick switch
    {
        SocketPick.Vagina => 0,
        SocketPick.Anus => 1,
        SocketPick.Outside => 2,
        _ => -1,
    };

    /// <summary> The socket at a place in the menu's row. </summary>
    public static SocketPick PickAt(int index) => index switch
    {
        0 => SocketPick.Vagina,
        1 => SocketPick.Anus,
        2 => SocketPick.Outside,
        _ => SocketPick.None,
    };

    /// <summary> The menu's stage for a moment of the flow: the short lead after the press counts as the build-up it leads into. </summary>
    public static IntimateStage StageOf(in IntimateTimes times) => times.Phase switch
    {
        IntimatePhase.Build => IntimateStage.BuildUp,
        IntimatePhase.Flow when times.Leading => IntimateStage.BuildUp,
        IntimatePhase.Climax => IntimateStage.Climax,
        IntimatePhase.After => IntimateStage.After,
        _ => IntimateStage.Going,
    };

    /// <summary> Gives the view's four buttons their work: each presses the state once, with the state's lock held (Deformer.Gate) and at the clock's moment.
    /// "Finished" hears of no place where the rule put it there (IntimatePick.AimRuled): that is not one to keep. </summary>
    public static void Wire(IntimateView view, IntimateState state, object gate, Func<long> clock, Action<IntimateButton>? pressed = null, Action<SocketPick, PickResult>? picked = null,
        Action<bool, FinishAim?>? finished = null)
    {
        void Finish(bool? pullOut, FinishAim? aim)
        {
            bool took;
            (bool Out, FinishAim? Aim) now;
            lock (gate)
            {
                took = state.PickFinish(pullOut ?? state.Socket.OutMine, aim ?? state.Socket.Aim, clock());
                now = (state.Socket.OutMine, state.Socket.AimRuled ? null : state.Socket.Aim);
            }

            if (took)
                finished?.Invoke(now.Out, now.Aim);
        }

        view.PickFinish = pullOut => Finish(pullOut, null);
        view.PickAim = aim => Finish(null, (FinishAim)Math.Clamp(aim, 0, (int)FinishAim.Back));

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
        view.PickSocket = index =>
        {
            var socket = PickAt(index);
            PickResult result;
            lock (gate)
                result = state.Pick(socket, clock());

            if (result is PickResult.Taken or PickResult.OutOfReach)
                picked?.Invoke(socket, result);
        };
    }

    /// <summary> What the state is stepped with this frame, from what the engine's last step left of the user's own body. </summary>
    public static IntimateSeen See(IntimateState state, Member? own, in IntimateLink link, Func<Member, bool> drawn, Func<Member, bool> loops, bool switches, bool handAt = false, bool mayAlone = true)
    {
        // Alone it looks at whoever has something in, as before a round; the pace is then for the user's own loop only.
        var partner = state.Partner as Member ?? link.Partner;
        var here = partner != null && drawn(partner);
        var loop = (own != null && loops(own)) || (partner != null && !state.Solo && loops(partner));

        var allowed = switches && own is { NoAdult: false } && MayBeIn(partner) && MayBeIn(link.Partner);
        return new IntimateSeen(own != null && link.In, own != null ? link.Partner : null, here, loop, allowed, own != null && drawn(own), handAt, mayAlone);
    }

    /// <summary> Nobody, or somebody who takes part: not a body kept out of it, nor a pair who has adult content off. </summary>
    private static bool MayBeIn(Member? partner) => partner is null or { NoAdult: false, Setup.Adult: true };

    /// <summary> Hands every body what it is to show of the climax this frame: the user's own and the partner's what the state says, and every other body nothing. </summary>
    public static void Bodies(IntimateState state, IReadOnlyList<Member> members, Member? own)
    {
        foreach (var member in members)
            member.Climax = BodyFor(state, member, own);
    }

    /// <summary> What one body is to show this frame: see <see cref="Bodies"/>. </summary>
    public static ClimaxBody BodyFor(IntimateState state, Member member, Member? own)
    {
        if (member.NoAdult || (!state.Active && state.Shown <= 0f))
            return default;

        if (own != null && ReferenceEquals(member, own))
            return For(member, state.BodyOf(own: true));

        return state.ShownPartner is Member partner && ReferenceEquals(member, partner) ? For(member, state.BodyOf(own: false)) : default;
    }

    internal static ClimaxBody For(Member member, ClimaxBody body)
    {
        // What the hips do by themselves is no reaction: the rocking, and the small thrusts of the rest, are there whatever the body shows of a climax.
        if (!member.Setup.Climax)
            return new ClimaxBody { Gives = body.Gives, Rock = body.Rock, Rate = body.Rate, Shown = body.Shown, RestFor = body.RestFor };

        if (member.Setup is not { Faces: true, ClimaxFace: true })
            body.Face = 0f;
        return body;
    }

    /// <summary> The socket picked in the menu, for one body this frame: on the body whose plug is in, the pick and the body it goes into. </summary>
    public static (SocketPick Pick, Member? In) PickFor(IntimateState state, Member member, Member? own)
    {
        if (!state.Active || own == null || state.Socket.Pick == SocketPick.None || state.Partner is not Member partner)
            return default;

        var (giver, taker) = state.Gives ? (own, partner) : (partner, own);
        return ReferenceEquals(member, giver) ? (state.Socket.Pick, taker) : default;
    }

    /// <summary> The body one body's penis stays out of this frame, and where its cum is aimed: for the body whose plug is with the other, while Outside is picked or it is pulled out. </summary>
    public static (Member? Out, FinishAim Aim) KeepOutFor(IntimateState state, Member member, Member? own, long now)
    {
        if (own == null || state.Partner is not Member partner || !state.KeepsOut(now))
            return default;

        var (ownOut, theirsOut) = (KeptOutWith(own, partner), KeptOutWith(partner, own));
        if (state.Settled && state.PulledOut(now))
        {
            // By the rule it is whoever may not be inside, the deeper of the two or not. By a pick beside it one of the two as ever, who then stays out as well.
            var picked = state.PickedOut;
            var ownGoes = state.BarsMine || (picked && (ownOut || (!theirsOut && state.Gives)));
            var theirsGo = state.BarsTheirs || (picked && (theirsOut || (!ownOut && !state.Gives)));
            return ownGoes && ReferenceEquals(member, own) ? (partner, state.Socket.Aim) : theirsGo && ReferenceEquals(member, partner) ? (own, state.Socket.Aim) : default;
        }

        // The one already kept out stays the one: where each has a plug for the other, who gives would else change hands every moment.
        var gives = ownOut != theirsOut ? ownOut : state.Gives;
        var (giver, taker) = gives ? (own, partner) : (partner, own);
        return ReferenceEquals(member, giver) ? (taker, state.Socket.Aim) : default;
    }

    /// <summary> True for a body that is kept out of another and still has a plug with it. </summary>
    private static bool KeptOutWith(Member body, Member other) => ReferenceEquals(body.KeepOut, other) && HasWith(body, other, false);

    /// <summary> A plug of one body is in the other, or lies beside its opening; "penis": only one that ends inside or out. </summary>
    private static bool HasWith(Member body, Member other, bool penis)
    {
        foreach (var plug in body.Plugs)
        {
            if ((ReferenceEquals(plug.OutOf?.Owner, other) || ReferenceEquals(plug.Target?.Owner, other)) && (!penis || plug.Setup.Template is PartTemplates.Plug or PartTemplates.SoftPlug))
                return true;
        }

        return false;
    }

    /// <summary> The two sockets of the body entered, as the plug that is in has them after the last step; nothing while intimate mode is not on. </summary>
    public static PickSockets SocketsOf(IntimateState state, Member? own)
    {
        if (!state.Active || own == null || state.Partner is not Member partner)
            return default;

        var (giver, taker) = state.Gives ? (own, partner) : (partner, own);
        return LinkEngine.SocketsFor(giver, taker) with { GivesBack = HasWith(taker, giver, true) };
    }
}
