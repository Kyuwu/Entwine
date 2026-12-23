using System;
using System.Linq;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Windows;

namespace Entwine.Tests;

/// <summary> Outside, and how the climax ends (inside or pulled out, and where aimed), on the real state and bridge without bodies (Tests.IntimateRun). </summary>
internal static class FinishTests
{
    /// <summary> A penis in the vagina of a body with both, the two facing each other. </summary>
    private static readonly PickSockets Facing = new("Vagina", "Anus", SocketPick.Vagina, true, true, Side: 1, Finishes: true);

    public static void Run(T t)
    {
        Outside(t);
        TheFinishRow(t);
        WhenItComesOut(t);
        TheAim(t);
        WhatTheEngineIsHanded(t);
        ThePartnerPicks(t);
        APartnerOnOneSeven(t);
        OnTheWire(t);
        OffAndOver(t);
    }

    private static IntimateRun Begun(PickSockets sockets, bool gives = true, bool paired = true, bool before18 = false)
        => new IntimateRun { Sockets = sockets, Gives = gives, Paired = paired, PartnerBefore18 = before18 }.Begin();

    private static void Outside(T t)
    {
        var run = Begun(Facing);
        var before = run.State.KeepsOut(run.Micros);
        run.State.Dirty = false;
        run.PickSocket(SocketPick.Outside);
        var said = run.State.Share(run.Micros);
        t.Check("outside: the third pill pressed: picked at once, lit, the partner has news, and from then on the plug is kept out",
            !before && run.Picks.SequenceEqual([(SocketPick.Outside, PickResult.Taken)]) && run.View is { SocketPicked: 2, SocketNote.Length: 0 } && run.State.Dirty
            && said is { Socket: SocketPick.Outside, SocketRev: 1 } && run.State.KeepsOut(run.Micros));

        var lies = run.Until(() => run.View.SocketIn == 2, 3f);
        run.Wait(20f);
        t.Check($"outside: it lies outside {lies:F1} s later, and the mode and the row stay as they are for as long as it does",
            lies is > 0.3f and < 0.6f && run.State.Active && run.View is { ShowSockets: true, MayPickSocket: true, SocketIn: 2, SocketUsed: "Outside" });

        run.PickSocket(SocketPick.Anus);
        var back = run.Until(() => run.View.SocketIn == 1, 3f);
        t.Check($"outside: the anus pressed: no longer kept out, and in the anus {back:F1} s later",
            !run.State.KeepsOut(run.Micros) && back > 0f && run.State.Socket is { Pick: SocketPick.Anus, Rev: 2 });

        var mouth = Begun(Facing);
        mouth.PickSocket(SocketPick.Outside);
        mouth.Sockets = new PickSockets("Vagina", "Anus", SocketPick.None, false, false, Elsewhere: true, Mouth: true, Finishes: true);
        mouth.Frame();
        t.Check("outside: over at the mouth, where the row does not show, Outside holds nothing out: nobody is stuck with a pick they cannot undo",
            mouth.State.Socket.Pick == SocketPick.Outside && !mouth.State.KeepsOut(mouth.Micros) && !mouth.View.ShowSockets);
    }

    private static void TheFinishRow(T t)
    {
        var run = Begun(Facing);
        t.Check("finish: with a penis in, both see the row; it begins at Inside and can be pressed",
            run.View is { ShowFinish: true, MayFinish: true, PullOut: false, Aim: 0 } && Begun(Facing, gives: false).View is { ShowFinish: true, MayFinish: true, PullOut: false });

        var toy = Begun(Facing with { Finishes = false });
        toy.PickFinish(true);
        t.Check("finish: with something else in (a tail, a toy) there is no such row, and a press does nothing",
            toy.View is { ShowFinish: false, MayFinish: false } && toy.Finishes.Count == 0 && !toy.State.Socket.Out);

        run.State.Dirty = false;
        run.PickFinish(true);
        var said = run.State.Share(run.Micros);
        t.Check("finish: Pull out pressed: picked, lit, the partner has news; it changes nothing yet: still in",
            run.Finishes.SequenceEqual([(true, FinishAim.Auto)]) && run.View is { PullOut: true, Aim: 0 } && run.State.Dirty && said is { PullOut: true, Aim: FinishAim.Auto, SocketRev: 1 }
            && !run.State.KeepsOut(run.Micros) && run.State.Socket.Pick == SocketPick.None);

        run.State.Dirty = false;
        run.PickFinish(true);
        t.Check("finish: pressed again: nothing new", run.Finishes.Count == 1 && !run.State.Dirty && run.State.Socket.Rev == 1);

        run.PickFinish(false);
        t.Check("finish: Inside pressed: back to inside, its number one higher", run.State.Socket is { Out: false, Rev: 2 } && !run.View.PullOut && run.Finishes.Count == 2);
    }

    private static void WhenItComesOut(T t)
    {
        var run = Begun(Facing);
        run.PickFinish(true);
        run.Wait(3f);
        var going = run.State.KeepsOut(run.Micros) || run.View.SocketIn != 0;
        run.Press(IntimateButton.Climax);
        var atPress = run.State.KeepsOut(run.Micros);
        var outAt = run.Until(() => run.State.KeepsOut(run.Micros), 30f);
        var phaseThen = run.State.Now.Phase;
        var climaxAt = run.Until(() => run.State.Now.Phase == IntimatePhase.Climax, 5f);
        var lyingByThen = run.View.SocketIn;
        var (throughout, pressed) = (true, false);
        while (true)
        {
            run.Frame();
            if (run.State.Now.Phase != IntimatePhase.Climax)
                break;

            if (!pressed)
                (pressed, _) = (true, run.PickFinish(false));
            throughout &= run.State.KeepsOut(run.Micros) && run.View is { ShowFinish: true, MayFinish: false, PullOut: true };
        }

        t.Check($"finish, pulled out: going at a pace it is in as ever; it comes out {climaxAt:F2} s before the climax ({phaseThen}, {outAt:F1} s after the press), lies outside by the first pulse, and stays out through the climax",
            !going && !atPress && MathF.Abs(climaxAt - IntimateState.PullOutLead) < 0.05f && phaseThen != IntimatePhase.Climax && lyingByThen == 2 && throughout);

        var restingOut = run.State.Now.Phase == IntimatePhase.After && run.State.KeepsOut(run.Micros) && run.View is { SocketIn: 2, MayFinish: true };
        run.PickFinish(false);
        var backIn = run.Until(() => run.View.SocketIn == 0, 3f);
        t.Check($"finish, pulled out: during the climax the row shows but a press does nothing; resting after it, it is still out, and Inside pressed then puts it back in ({backIn:F1} s)",
            pressed && restingOut && run.Finishes.SequenceEqual([(true, FinishAim.Auto), (false, FinishAim.Auto)]) && !run.State.Socket.Out && backIn > 0f && !run.State.KeepsOut(run.Micros));

        var again = Begun(Facing);
        again.PickFinish(true);
        again.To(IntimatePhase.After);
        var resting = again.State.KeepsOut(again.Micros) && again.View.SocketIn == 2;
        again.Wait(Climax.AgainAfter + 0.2f);
        again.Press(IntimateButton.Again);
        var inAgain = again.Until(() => again.View.SocketIn == 0, 3f);
        t.Check($"finish, pulled out: out for the whole rest; with Again it goes back in ({inAgain:F1} s), and the pick is kept for the next climax",
            resting && !again.State.KeepsOut(again.Micros) && inAgain > 0f && again.State.Socket.Out);

        var inside = Begun(Facing);
        var ever = false;
        inside.Press(IntimateButton.Climax);
        while (inside.State.Now.Phase != IntimatePhase.After)
        {
            inside.Frame();
            ever |= inside.State.KeepsOut(inside.Micros);
        }

        t.Check("finish, inside: nothing is ever kept out, from the press of Climax to the rest after it", !ever && inside.View.SocketIn == 0);
    }

    private static void TheAim(T t)
    {
        var run = Begun(Facing);
        run.PickFinish(true).PickAim(FinishAim.Belly);
        var said = run.State.Share(run.Micros);
        t.Check("aim: the belly picked: kept with the pull-out under the same number, and the partner has news",
            run.State.Socket is { Out: true, Aim: FinishAim.Belly, Rev: 2 } && run.View.Aim == 3 && said is { PullOut: true, Aim: FinishAim.Belly }
            && run.Finishes.SequenceEqual([(true, FinishAim.Auto), (true, FinishAim.Belly)]));

        t.Check("aim: facing each other the face, the chest and the belly are in reach, the back is not; straight ahead always is",
            run.View.AimReach.SequenceEqual([true, true, true, true, false]));

        run.Sockets = run.Sockets with { Side = -1 };
        run.Frame();
        t.Check("aim: from behind only the back is in reach; the belly stays picked, shown as out of reach",
            run.View.AimReach.SequenceEqual([true, false, false, false, true]) && run.View.Aim == 3);

        run.Sockets = new PickSockets(string.Empty, string.Empty, SocketPick.None, false, false, Elsewhere: true, Mouth: true, Finishes: true);
        run.Frame();
        t.Check("aim: from a mouth the face and the chest are in reach, and the Finish row shows without the row of sockets",
            run.View.AimReach.SequenceEqual([true, true, true, false, false]) && run.View is { ShowFinish: true, ShowSockets: false });

        t.Check("aim: the same rule for the engine: in reach by the side the plug lies on",
            LinkEngine.AimInReach(FinishAim.Face, 1, false) && !LinkEngine.AimInReach(FinishAim.Face, -1, false) && LinkEngine.AimInReach(FinishAim.Back, -1, false)
            && !LinkEngine.AimInReach(FinishAim.Back, 1, false) && !LinkEngine.AimInReach(FinishAim.Belly, 1, true) && LinkEngine.AimInReach(FinishAim.Auto, 0, false));
    }

    private static void WhatTheEngineIsHanded(T t)
    {
        var aria = new Member(CharacterSetup.CreateDefault("Aria Vale"), "Aria Vale");
        var mira = new Member(CharacterSetup.CreateDefault("Mira Sol"), "Mira Sol");
        var brio = new Member(CharacterSetup.CreateDefault("Brio Two"), "Brio Two");

        var mine = new IntimateRun { Partner = mira, Sockets = Facing }.Begin();
        var none = IntimateBridge.KeepOutFor(mine.State, aria, aria, mine.Micros);
        mine.PickSocket(SocketPick.Outside);
        t.Check("handed: on the giver's screen her own body is kept out of her partner's; nobody else of anything; nothing before the pick",
            none == default && IntimateBridge.KeepOutFor(mine.State, aria, aria, mine.Micros) == (mira, FinishAim.Auto) && IntimateBridge.KeepOutFor(mine.State, mira, aria, mine.Micros) == default
            && IntimateBridge.KeepOutFor(mine.State, brio, aria, mine.Micros) == default && IntimateBridge.PickFor(mine.State, aria, aria) == (SocketPick.Outside, mira));

        var theirs = new IntimateRun { Partner = aria, Sockets = Facing, Gives = false }.Begin();
        theirs.PartnerFinishes(true, FinishAim.Chest);
        theirs.To(IntimatePhase.Climax);
        t.Check("handed: on the screen of the one entered, at the climax the partner's body is kept out of the user's own, aimed where the partner picked",
            IntimateBridge.KeepOutFor(theirs.State, aria, mira, theirs.Micros) == (mira, FinishAim.Chest) && IntimateBridge.KeepOutFor(theirs.State, mira, mira, theirs.Micros) == default);

        mine.In = false;
        mine.Until(() => !mine.State.Active, 10f);
        t.Check("handed: the mode over, nobody is kept out", IntimateBridge.KeepOutFor(mine.State, aria, aria, mine.Micros) == default);
    }

    private static void ThePartnerPicks(T t)
    {
        var run = Begun(Facing);
        run.PartnerFinishes(true, FinishAim.Face);
        var note = run.View.SocketNote;
        t.Check($"partner: they pick pull out, on the face: it counts here too, and the menu says so (\"{note}\")",
            run.State.Socket is { Out: true, Aim: FinishAim.Face } && run.View is { PullOut: true, Aim: 1, SocketNoteFresh: true } && note == "Mira picked pull out, on the face.");

        var gone = run.Until(() => run.View.SocketNote.Length == 0, 10f);
        t.Check($"partner: it says so for {gone:F1} s, then the usual line again", MathF.Abs(gone - IntimateState.PartnerPickShowsFor) < 0.1f);

        run.PickFinish(false);
        var held = run.View.PullOutHeld;
        t.Check($"partner: the user presses inside after it: it stays a pull-out, as that is the partner's to take back (\"{held}\"), and nothing went out for it",
            run.State.Socket is { Out: true, OutMine: false, OutTheirs: true, Aim: FinishAim.Face } && run.View.PullOut && held == "Mira picked pull out. Only they can take that back." && run.Finishes.Count == 0);

        // Both want it, then one of the two does not any more: it stays till the other one takes theirs back as well.
        run.PickAim(FinishAim.Belly);
        run.State.PickFinish(true, FinishAim.Belly, run.Micros);
        run.PartnerFinishes(false, FinishAim.Belly);
        var still = run.State.Socket is { Out: true, OutMine: true, OutTheirs: false } && run.View is { PullOut: true, PullOutHeld.Length: 0 };
        var said = run.View.SocketNote;
        run.PickFinish(false);
        t.Check($"partner: they take theirs back (\"{said}\"), the user's own word still holds ({still}); that taken back too, it ends inside",
            still && said == "Mira picked inside." && run.State.Socket is { Out: false } && !run.View.PullOut);

        t.Check("partner: the line by what was picked",
            IntimateBridge.FinishNote("Mira Sol", false, FinishAim.Face) == "Mira picked inside." && IntimateBridge.FinishNote("Mira Sol", true, FinishAim.Auto) == "Mira picked pull out."
            && IntimateBridge.FinishNote(string.Empty, true, FinishAim.Back) == "They picked pull out, on the back.");
    }

    private static void APartnerOnOneSeven(T t)
    {
        var run = Begun(Facing, before18: true);
        run.PickFinish(true);
        run.Wait(1f);
        t.Check("a partner on 1.7: a pull-out counts on this screen, and the menu says it shows only here",
            run.State.Socket.Out && run.View is { InStep: true, PullOut: true, FinishHereOnly: true, SocketsHereOnly: false });

        run.PickSocket(SocketPick.Outside);
        var said = run.State.Share(run.Micros);
        t.Check("a partner on 1.7: Outside goes out as \"none picked\" under its number, so their count keeps step with this one",
            run.State.Socket is { Pick: SocketPick.Outside, Rev: 2 } && said is { Socket: SocketPick.None, SocketRev: 2 });

        run.State.Hear(IntimateWire.Says.On, said with { KnowsSync = true, KnowsLineUp = true, PullOut = false, Aim = FinishAim.Auto }, run.Micros, true, run.Micros);
        run.Wait(2f);
        t.Check("a partner on 1.7: what they say back of it, even where their word wins a tie, undoes nothing: still Outside, still pulled out",
            run.State.Socket is { Pick: SocketPick.Outside, Out: true, Rev: 2 } && run.View.SocketIn == 2);

        run.PartnerPicks(SocketPick.Anus);
        t.Check("a partner on 1.7: a pick they make after it counts here, and leaves the finish as it was",
            run.State.Socket is { Pick: SocketPick.Anus, Out: true, Rev: 3 });

        var early = new IntimateRun { Sockets = Facing, Paired = false }.Begin();
        early.PickSocket(SocketPick.Outside);
        var masked = early.State.Share(early.Micros).Socket;
        early.State.Hear(IntimateWire.Says.On, early.State.Share(early.Micros) with { KnowsSync = true, KnowsLineUp = true, KnowsFinish = true, PullOut = false }, early.Micros, false, early.Micros);
        t.Check("a partner on 1.8 whose first word comes after the pick: it went out as none, and is said anew as a newer pick the moment they are known",
            masked == SocketPick.None && early.State.Share(early.Micros) is { Socket: SocketPick.Outside, SocketRev: 2 } && early.State.PartnerKnowsFinish);
    }

    private static void OnTheWire(T t)
    {
        var flow = new IntimateShared(41, 2, true, -1200, true) with { KnowsFinish = true };
        var picked = flow with { PullOut = true, Aim = FinishAim.Back };
        var (plain, with) = (new byte[IntimateWire.Bytes], new byte[IntimateWire.Bytes]);
        IntimateWire.Write(plain, IntimateWire.Says.On, flow, new IntimateWire.Loop(77, 312));
        IntimateWire.Write(with, IntimateWire.Says.On, picked, new IntimateWire.Loop(77, 312));
        var differ = Enumerable.Range(0, IntimateWire.Bytes).Where(i => plain[i] != with[i]).ToArray();
        t.Check($"the bytes: the finish goes in byte {string.Join(", ", differ)} of the same 30-byte record, and comes back as written; that it is known in bit 64 of byte 5, never bit 32",
            differ.SequenceEqual([28]) && (plain[5] & 64) != 0 && (plain[5] & 32) == 0 && (with[5] & 32) == 0
            && IntimateWire.TryRead(with, out var says, out var read, out var loop) && says == IntimateWire.Says.On && read == picked && loop == new IntimateWire.Loop(77, 312));

        var outside = flow with { Socket = SocketPick.Outside, SocketRev = 9 };
        var bytes = new byte[IntimateWire.Bytes];
        IntimateWire.Write(bytes, IntimateWire.Says.On, outside, new IntimateWire.Loop(77, 312));
        var known = IntimateWire.TryRead(bytes, out _, out var asWritten, out _) && asWritten == outside;
        bytes[5] &= 0xBF;
        t.Check("the bytes: Outside comes back as written; from a record that does not say it knows the finish, it and byte 28 are taken as nothing",
            known && IntimateWire.TryRead(bytes, out _, out var unknown, out _) && unknown is { Socket: SocketPick.None, SocketRev: 0, KnowsFinish: false, PullOut: false, Aim: FinishAim.Auto });

        with[28] = (byte)(1 | (7 << 1));
        t.Check("the bytes: an aim this plugin does not know is taken as straight ahead, and the pull-out still counts",
            IntimateWire.TryRead(with, out _, out var odd, out _) && odd is { PullOut: true, Aim: FinishAim.Auto });

        var old = new byte[IntimateWire.Bytes];
        IntimateWire.Write(old, IntimateWire.Says.On, picked with { KnowsFinish = false }, new IntimateWire.Loop(77, 312));
        t.Check("the bytes: a record written without knowing the finish has byte 28 as zero, as before 1.8", old[28] == 0 && (old[5] & 64) == 0);

        var pick = new IntimatePick();
        pick.SetFinish(true, FinishAim.Chest);
        var fromOld = pick.Merge(SocketPick.Anus, 2, false);
        var keeps = pick is { Pick: SocketPick.Anus, Out: true, Aim: FinishAim.Chest, Rev: 2 };
        var fromNew = pick.Merge(SocketPick.Anus, 3, false, knowsFinish: true, pullOut: false, aim: FinishAim.Auto);
        var never = pick.Merge(SocketPick.Outside, 4, false, knowsFinish: true, pullOut: true, aim: (FinishAim)9);
        var mineStays = pick is { Pick: SocketPick.Anus, Out: true, OutMine: true, OutTheirs: false, Aim: FinishAim.Auto, Rev: 3 };
        var late = pick.Merge(SocketPick.Vagina, 1, false, knowsFinish: true, pullOut: true, aim: FinishAim.Auto);
        t.Check("the numbers: a pick from a partner who knows no finish leaves this screen's finish alone; one who knows it brings their aim and never undoes the user's own pull-out; an aim nobody knows is not taken; whether they want one counts whatever its number",
            fromOld && keeps && fromNew && mineStays && !never && late && pick is { Pick: SocketPick.Anus, OutTheirs: true, Rev: 3 });
    }

    private static void OffAndOver(T t)
    {
        var run = Begun(Facing);
        run.State.BeginFinish(true, FinishAim.Chest);
        var begun = run.State.Socket is { Out: true, Aim: FinishAim.Chest, Rev: 1 } && run.State.Dirty;
        run.PickFinish(false);
        run.State.BeginFinish(true, FinishAim.Face);
        t.Check("over: a round begins with the finish picked last; once anything is picked in the round, that no longer changes it",
            begun && run.State.Socket is { Out: false, Aim: FinishAim.Chest, Rev: 2 });

        run.PickFinish(true);
        run.In = false;
        run.Until(() => !run.State.Active, 10f);
        var ended = (run.State.Socket.Out, run.State.Socket.Aim, run.State.KeepsOut(run.Micros));
        run.Begin();
        t.Check("over: the mode over, the finish is forgotten and nobody is kept out; it is not there when the mode begins again",
            ended == (false, FinishAim.Auto, false) && run.State.Active && run.State.Socket is { Out: false, Rev: 0 } && !run.View.PullOut);

        var off = new IntimateRun { Sockets = Facing, Allowed = false };
        off.Wait(3f);
        off.PickFinish(true);
        t.Check("over: with adult content or the mode off nothing shows and a press does nothing",
            off.View is { Active: false, ShowFinish: false, MayFinish: false } && off.Finishes.Count == 0 && !off.State.Socket.Out);
    }
}
