using System;
using System.Linq;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Windows;

namespace Entwine.Tests;

/// <summary> Picking a socket in intimate mode's menu, on the real state and bridge without bodies (Tests.IntimateRun). </summary>
internal static class PickTests
{
    private static readonly PickSockets BothInReach = new("Vagina", "Anus", SocketPick.Vagina, true, true);

    public static void Run(T t)
    {
        WhoSeesTheRow(t);
        APick(t);
        OutOfReach(t);
        NotDuringTheClimax(t);
        OffAndOver(t);
        WhatTheEngineIsHanded(t);
        OnTheWire(t);
        AnOlderPartner(t);
    }

    /// <summary> A partner on Entwine 0.20.1, from before socket picks: the pace is shared, a pick is not, and the menu says so. </summary>
    private static void AnOlderPartner(T t)
    {
        var older = new IntimateRun { Sockets = BothInReach, PartnerOld = true }.Begin();
        older.PickSocket(SocketPick.Anus);
        older.Wait(2f);
        t.Check($"sockets, an older partner: their screen follows the pace ({older.View.InStep}) but not a pick: the menu says it is only on this screen, and the pick still counts here ({older.State.Socket.Pick})",
            older.View is { InStep: true, ShowSockets: true, SocketsHereOnly: true, SocketPicked: 1 } && older.State.Socket.Pick == SocketPick.Anus);

        var newer = Begun(BothInReach);
        var alone = Begun(BothInReach, paired: false);
        var taker = new IntimateRun { Sockets = BothInReach, PartnerOld = true, Gives = false }.Begin();
        t.Check("sockets, an older partner: with a partner on 1.0 and with nobody's screen following (the header says it already) nothing more is said; the one entered, with a giver from before picks, gets the row and the same line",
            newer.View is { InStep: true, SocketsHereOnly: false } && alone.View is { InStep: false, SocketsHereOnly: false } && taker.View is { ShowSockets: true, SocketsHereOnly: true });
    }

    private static IntimateRun Begun(PickSockets sockets, bool gives = true, bool paired = true)
        => new IntimateRun { Sockets = sockets, Gives = gives, Paired = paired }.Begin();

    private static void WhoSeesTheRow(T t)
    {
        var giver = Begun(BothInReach);
        t.Check("sockets: the one whose plug is in sees the row, the two by their names, the one in use lit, and can press it",
            giver.View is { ShowSockets: true, SocketIn: 0, SocketPicked: -1, MayPickSocket: true, SocketUsed: "Vagina", SocketNote.Length: 0 }
            && giver.View.SocketNames.SequenceEqual(["Vagina", "Anus", "Outside"]) && giver.View.SocketReach.All(r => r));

        var taker = Begun(BothInReach with { In = SocketPick.Anus }, gives: false);
        var takerRow = taker.View is { ShowSockets: true, MayPickSocket: true, SocketIn: 1, SocketUsed: "Anus" };
        taker.PickSocket(SocketPick.Vagina);
        t.Check($"sockets: the one entered sees the row too, with the one in use lit (\"{taker.View.SocketUsed}\"), and can pick: the pick counts as theirs",
            takerRow && taker.State.Socket is { Pick: SocketPick.Vagina, Rev: 1 } && taker.Picks.Count == 1 && taker.Picks[0] == (SocketPick.Vagina, PickResult.Taken)
            && taker.View.SocketPicked == 0 && taker.View.SocketNote.Length == 0);

        var one = Begun(new PickSockets("Vagina", string.Empty, SocketPick.Vagina, true, false));
        var takerOne = Begun(new PickSockets("Vagina", string.Empty, SocketPick.Vagina, true, false), gives: false);
        t.Check("sockets: a body entered with only one of the two: the row has that one and Outside, and the one it lacks has no pill and cannot be picked",
            one.View is { ShowSockets: true, MayPickSocket: true, SocketIn: 0 } && one.View.SocketNames.SequenceEqual(["Vagina", string.Empty, "Outside"])
            && takerOne.View.SocketUsed == "Vagina" && one.State.Pick(SocketPick.Anus, one.Micros) == PickResult.NotNow && one.State.Socket.Rev == 0);

        var none = Begun(new PickSockets(string.Empty, string.Empty, SocketPick.None, false, false, Mouth: true, Elsewhere: true, Finishes: true));
        t.Check("sockets: a body entered by the mouth, with neither of the two: no row, and Outside cannot be picked",
            none.View is { ShowSockets: false, MayPickSocket: false } && none.State.Pick(SocketPick.Outside, none.Micros) == PickResult.NotNow);

        var renamed = Begun(new PickSockets("Front opening", "Back opening", SocketPick.Anus, true, true));
        t.Check("sockets: a socket the other body's owner renamed is shown by that name", renamed.View.SocketNames.SequenceEqual(["Front opening", "Back opening", "Outside"]) && renamed.View.SocketIn == 1);
    }

    private static void APick(T t)
    {
        var run = Begun(BothInReach);
        var rev = run.State.Flow.Rev;
        run.State.Dirty = false;
        run.PickSocket(SocketPick.Anus);
        var said = run.State.Share(run.Micros);
        t.Check("sockets: the anus pressed: picked at once, lit, the partner has news, and the pace's own number is untouched",
            run.Picks.SequenceEqual([(SocketPick.Anus, PickResult.Taken)]) && run.View is { SocketPicked: 1, SocketIn: 0, SocketNote.Length: 0 } && run.State.Dirty
            && said is { Socket: SocketPick.Anus, SocketRev: 1 } && run.State.Flow.Rev == rev && run.Reached.Count == 0);

        run.State.Dirty = false;
        run.PickSocket(SocketPick.Anus);
        t.Check("sockets: pressed again: nothing new", run.Picks.Count == 1 && !run.State.Dirty && run.State.Socket.Rev == 1);

        var over = run.Until(() => run.View.SocketIn == 1, 3f);
        run.PickSocket(SocketPick.Vagina);
        t.Check($"sockets: in the anus {over:F1} s later; the vagina pressed: picked, its number one higher",
            over is > 1f and < 1.5f && run.State.Socket is { Pick: SocketPick.Vagina, Rev: 2 } && run.View.SocketPicked == 0 && run.Picks.Count == 2);

        var alone = Begun(BothInReach, paired: false);
        alone.PickSocket(SocketPick.Anus);
        t.Check("sockets: with a companion or nobody's screen following, a pick works the same on this screen", alone.State.Socket.Pick == SocketPick.Anus && !alone.View.InStep);
    }

    private static void OutOfReach(T t)
    {
        var run = Begun(BothInReach with { AnusInReach = false });
        run.State.Dirty = false;
        run.PickSocket(SocketPick.Anus);
        var said = run.View.SocketNote;
        var fresh = run.View.SocketNoteFresh;
        t.Check($"sockets: the anus pressed while out of reach: nothing is picked and the partner is told nothing, and the menu says \"{said}\"",
            run.Picks.SequenceEqual([(SocketPick.Anus, PickResult.OutOfReach)]) && run.State.Socket is { Pick: SocketPick.None, Rev: 0 } && !run.State.Dirty
            && said == "Anus is out of reach. Try another emote, or Line up." && fresh && run.View.SocketPicked == -1 && run.View.SocketIn == 0);

        var gone = run.Until(() => run.View.SocketNote.Length == 0, 10f);
        t.Check($"sockets: it says so for {gone:F1} s, then the usual line again", MathF.Abs(gone - IntimateState.OutOfReachFor) < 0.05f);

        var later = Begun(BothInReach);
        later.PickSocket(SocketPick.Anus);
        later.Sockets = later.Sockets with { AnusInReach = false };
        later.Wait(5f);
        t.Check($"sockets: picked, then out of reach before it got there: still picked, still in the vagina, and the menu says so as long as that lasts (\"{later.View.SocketNote}\")",
            later.View is { SocketPicked: 1, SocketIn: 0, SocketNote: "Anus is out of reach. Try another emote, or Line up.", SocketNoteFresh: false });
        later.Sockets = later.Sockets with { AnusInReach = true };
        var back = later.Until(() => later.View.SocketIn == 1, 3f);
        t.Check($"sockets: back in reach, the plug goes over by itself ({back:F1} s) and the line is gone", back > 0f && later.View.SocketNote.Length == 0);
    }

    private static void NotDuringTheClimax(T t)
    {
        var run = Begun(BothInReach);
        run.Press(IntimateButton.Climax);
        var lead = run.View.MayPickSocket;
        run.PickSocket(SocketPick.Anus);
        var duringLead = run.State.Socket.Pick;
        run.To(IntimatePhase.Climax);
        var climax = run.View is { ShowSockets: true, MayPickSocket: false } && run.State.Pick(SocketPick.Anus, run.Micros) == PickResult.NotNow;
        run.To(IntimatePhase.After);
        var after = run.View.MayPickSocket;
        run.PickSocket(SocketPick.Anus);
        t.Check("sockets: from the press of Climax to its end the row shows but does nothing; resting after it, a pick works again",
            !lead && duringLead == SocketPick.None && climax && after && run.State.Socket.Pick == SocketPick.Anus && run.Picks.Count == 1);
    }

    private static void OffAndOver(T t)
    {
        var off = new IntimateRun { Sockets = BothInReach, Allowed = false };
        off.Wait(3f);
        off.PickSocket(SocketPick.Anus);
        t.Check("sockets: with adult content or the mode off nothing shows and a press does nothing",
            off.View is { Active: false, ShowSockets: false, MayPickSocket: false, SocketUsed.Length: 0 } && off.State.Socket.Pick == SocketPick.None && off.Picks.Count == 0);

        var run = Begun(BothInReach);
        run.PickSocket(SocketPick.Anus);
        run.In = false;
        run.Until(() => !run.State.Active, 10f);
        var ended = run.State.Socket.Pick;
        run.Begin();
        t.Check("sockets: the mode over, the pick is forgotten, and it is not there when the mode begins again",
            ended == SocketPick.None && run.State.Active && run.State.Socket is { Pick: SocketPick.None, Rev: 0 } && run.View.SocketPicked == -1);

        var middle = Begun(BothInReach);
        middle.PickSocket(SocketPick.Anus);
        middle.Allowed = false;
        middle.Frame();
        t.Check("sockets: the switch going off in the middle: the pick is gone within the frame", middle.State.Socket.Pick == SocketPick.None && !middle.View.ShowSockets);
    }

    private static void WhatTheEngineIsHanded(T t)
    {
        var aria = new Member(CharacterSetup.CreateDefault("Aria Vale"), "Aria Vale");
        var mira = new Member(CharacterSetup.CreateDefault("Mira Sol"), "Mira Sol");
        var brio = new Member(CharacterSetup.CreateDefault("Brio Two"), "Brio Two");

        var mine = new IntimateRun { Partner = mira, Sockets = BothInReach }.Begin();
        var none = IntimateBridge.PickFor(mine.State, aria, aria);
        mine.PickSocket(SocketPick.Anus);
        t.Check("sockets: on the giver's screen her own body is handed the pick, in her partner; nobody else anything; nothing before a pick",
            none == default && IntimateBridge.PickFor(mine.State, aria, aria) == (SocketPick.Anus, mira) && IntimateBridge.PickFor(mine.State, mira, aria) == default
            && IntimateBridge.PickFor(mine.State, brio, aria) == default);

        var theirs = new IntimateRun { Partner = aria, Sockets = BothInReach, Gives = false }.Begin();
        theirs.State.Hear(IntimateWire.Says.On, theirs.State.Share(theirs.Micros) with { Socket = SocketPick.Anus, SocketRev = 1 }, theirs.Micros, true, theirs.Micros);
        t.Check("sockets: on the screen of the one entered the partner's body is handed what the partner picked, in the user's own",
            theirs.State.Socket.Pick == SocketPick.Anus && IntimateBridge.PickFor(theirs.State, aria, mira) == (SocketPick.Anus, mira) && IntimateBridge.PickFor(theirs.State, mira, mira) == default);

        mine.In = false;
        mine.Until(() => !mine.State.Active, 10f);
        t.Check("sockets: the mode over, nobody is handed a pick", IntimateBridge.PickFor(mine.State, aria, aria) == default && IntimateBridge.SocketsOf(mine.State, aria) == default);
    }

    private static void OnTheWire(T t)
    {
        var flow = new IntimateShared(41, 2, true, -1200, true);
        var picked = flow with { Socket = SocketPick.Anus, SocketRev = 65535 };
        var (plain, with) = (new byte[IntimateWire.Bytes], new byte[IntimateWire.Bytes]);
        IntimateWire.Write(plain, IntimateWire.Says.On, flow, new IntimateWire.Loop(77, 312));
        IntimateWire.Write(with, IntimateWire.Says.On, picked, new IntimateWire.Loop(77, 312));
        var differ = Enumerable.Range(0, IntimateWire.Bytes).Where(i => plain[i] != with[i]).ToArray();
        t.Check($"sockets, the bytes: the pick and its number go in bytes {string.Join(", ", differ)} of the same 30-byte record, which nothing read before, and come back as written",
            differ.All(i => i is >= 23 and <= 25) && differ.Length == 3
            && IntimateWire.TryRead(with, out var says, out var read, out var loop) && says == IntimateWire.Says.On && read == picked && loop == new IntimateWire.Loop(77, 312));

        with[23] = 4;
        t.Check("sockets, the bytes: a pick this plugin does not know is taken as none, and the flow still counts",
            IntimateWire.TryRead(with, out _, out var later, out _) && later == flow);

        var pick = new IntimatePick();
        var first = pick.Merge(SocketPick.Anus, 3, false);
        var older = pick.Merge(SocketPick.Vagina, 2, true);
        var never = pick.Merge(SocketPick.Vagina, 0, true);
        var tieLoses = pick.Merge(SocketPick.Vagina, 3, false);
        var tieWins = pick.Merge(SocketPick.Vagina, 3, true);
        pick.Set(SocketPick.Anus);
        var round = new IntimatePick();
        round.Merge(SocketPick.Anus, 65535, false);
        round.Set(SocketPick.Vagina);
        t.Check("sockets, the numbers: a newer pick counts, an older one or one never made does not; of two with the same number the agreed one; counting round past 65535 skips 0",
            first && !older && !never && !tieLoses && tieWins && pick is { Pick: SocketPick.Anus, Rev: 4 } && round is { Pick: SocketPick.Vagina, Rev: 1 }
            && !round.Merge(SocketPick.Anus, 65535, true));
    }
}
