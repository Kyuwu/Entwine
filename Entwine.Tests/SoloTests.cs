using System;
using System.Collections.Generic;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Windows;
using static Entwine.Deform.IntimateButton;

namespace Entwine.Tests;

/// <summary> Intimate mode with nobody in it: how it starts and ends, how it goes over to a partner and back without a jump, what the menu says, and the ring that fills. </summary>
internal static class SoloTests
{
    private static readonly SoloTouch Strokes = new(SoloHand.Strokes, true, true), Rests = new(SoloHand.Rests, true, true);

    public static void Run(T t)
    {
        foreach (var fps in new[] { 30f, 60f, 144f })
        {
            Starts(t, fps);
            ByTheHand(t, fps);
            Kept(t, fps);
            GoesOver(t, fps);
            DuringAClimax(t, fps);
        }

        TheMenu(t);
        TheRing(t);
        Resting(t);
        StartAgain(t);
        HandsTime(t);
        TwoAtOnce(t);
    }

    private static IntimateRun Off(float fps) => new() { Fps = fps, In = false };

    /// <summary> A round alone, started from the menu. </summary>
    private static IntimateRun Alone(float fps = 60f)
    {
        var run = Off(fps);
        run.Frame();
        run.State.Begin();
        run.Frame();
        return run;
    }

    private static string F(float value) => value.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);

    private static void Starts(T t, float fps)
    {
        var run = Off(fps);
        run.Frame();
        var was = run.State.Active;
        var began = run.State.Begin();
        run.Frame();
        var solo = run.State is { Active: true, Solo: true, Partner: null, ShownPartner: null } && run.State.Watch.ByStart && run.View is { Active: true, Solo: true, Pace: 3 };
        var twice = run.State.Begin();
        var says = run.State.Says;
        run.Wait(600f);
        t.Check($"solo at {fps:F0} fps: Start has it on in the next frame, alone ({solo}), another press does nothing, nobody is told ({says}), and it is still on ten minutes later",
            !was && began && solo && !twice && says == IntimateWire.Says.None && run.State.Solo && run.State.Shown > 0.999f);

        run.State.Leave();
        run.Frame();
        var off = !run.State.Active;
        run.Wait(5f);
        t.Check($"solo at {fps:F0} fps: the cross ends it at once, and it stays off with nobody there", off && !run.State.Active && run.State.Shown == 0f);

        var small = Off(fps);
        small.MayAlone = false;
        small.Frame();
        var refused = !small.State.Begin();
        small.Frame();
        var stays = !small.State.Active;
        var held = Alone(fps);
        held.Wait(1f);
        held.MayAlone = false;
        held.Frame();
        t.Check($"solo at {fps:F0} fps: it does not start where something keeps the user from it ({refused}), and ends in the frame something does ({held.State.Watch.Why})", refused && stays && !held.State.Active);
    }

    private static void ByTheHand(T t, float fps)
    {
        var frame = 1.5f / fps;
        var rest = Off(fps);
        rest.Touch = Rests;
        rest.Wait(60f);
        var brush = Off(fps);
        for (var k = 0; k < 20; k++)
        {
            brush.Touch = Strokes;
            brush.Wait(1f);
            brush.Touch = default;
            brush.Wait(1f);
        }

        var run = Off(fps);
        run.Touch = Strokes;
        var after = run.Until(() => run.State.Active, 10f);
        var solo = run.State.Solo && !run.State.Watch.ByStart;
        run.Wait(30f);
        run.Touch = default;
        var ended = run.Until(() => !run.State.Active, 20f);
        t.Check($"solo by the hand at {fps:F0} fps: a hand at rest or a brush now and then never starts it; stroking does after {F(after)} s, and it ends {F(ended)} s after the hand is off",
            !rest.State.Active && !brush.State.Active && solo && MathF.Abs(after - IntimateWatch.HandStarts) < 2f * frame && MathF.Abs(ended - IntimateWatch.EndAfter) < 2f * frame);

        var come = Off(fps);
        come.Touch = Strokes;
        come.Until(() => come.State.Active, 10f);
        come.To(IntimatePhase.Climax);
        come.Touch = default;
        come.To(IntimatePhase.After);
        var late = come.Until(() => !come.State.Active, 30f);
        t.Check($"solo by the hand at {fps:F0} fps: off in the climax it plays through, and ends {F(late)} s after it", MathF.Abs(late - IntimateWatch.EndAfterClimax) < 3f * frame);

        var left = Off(fps);
        left.Touch = Strokes;
        left.Until(() => left.State.Active, 10f);
        left.State.Leave();
        left.Wait(20f);
        var staysOff = !left.State.Active;
        left.Touch = default;
        left.Wait(IntimateWatch.LeftFor + 0.2f);
        left.Touch = Strokes;
        var again = left.Until(() => left.State.Active, 10f);
        t.Check($"solo by the hand at {fps:F0} fps: after the cross it stays off with the hand still at it, and begins {F(again)} s after a new start", staysOff && MathF.Abs(again - IntimateWatch.HandStarts) < 2f * frame);
    }

    private static void Kept(T t, float fps)
    {
        var redraw = Alone(fps);
        redraw.OwnHere = false;
        redraw.Wait(0.45f);
        redraw.OwnHere = true;
        redraw.Wait(1f);
        var gone = Alone(fps);
        gone.OwnHere = false;
        var ended = gone.Until(() => !gone.State.Active, 10f);
        var switched = Alone(fps);
        switched.Allowed = false;
        switched.Frame();
        t.Check($"solo at {fps:F0} fps: a redraw does not end it, not being drawn for {F(ended)} s does, a switch off ends it in that frame",
            redraw.State.Solo && MathF.Abs(ended - IntimateWatch.GoneAfter) < 3f / fps && !switched.State.Active);
    }

    /// <summary> The most a number changes in a second, watched frame by frame. </summary>
    private sealed class Steady(Func<float> of)
    {
        private float last = of();
        public float Most { get; private set; }

        public void Look(float fps)
        {
            var now = of();
            (Most, last) = (MathF.Max(Most, MathF.Abs(now - last) * fps), now);
        }
    }

    private static void GoesOver(T t, float fps)
    {
        var run = Alone(fps);
        run.Press(Faster).Press(Faster);
        run.Wait(4f);
        var fast = run.State.Speed;
        var (own, theirs, shown) = (new Steady(() => run.State.Speed), new Steady(() => run.State.PartnerSpeed), new Steady(() => run.State.PartnerShown));
        void Go(float seconds)
        {
            for (var k = 0; k < (int)(seconds * fps); k++)
            {
                run.Frame();
                own.Look(fps);
                theirs.Look(fps);
                shown.Look(fps);
            }
        }

        run.In = true;
        var joins = 0f;
        while (run.State.Partner == null && joins < 5f)
        {
            Go(1f / fps + 1e-4f);
            joins += 1f / fps;
        }

        var fresh = run.State is { Solo: false, Active: true, Flow: { Rev: 0, Step: IntimatePace.Start } } && ReferenceEquals(run.State.Partner, run.Partner) && run.State.Says == IntimateWire.Says.On;
        Go(4f);
        var normal = run.State.Speed;
        run.In = false;
        var leaves = 0f;
        while (run.State.Partner != null && leaves < 20f)
        {
            Go(1f / fps + 1e-4f);
            leaves += 1f / fps;
        }

        var back = run.State.Solo && ReferenceEquals(run.State.ShownPartner, run.Partner) && run.State.Says == IntimateWire.Says.None;
        Go(2f);
        t.Check($"solo at {fps:F0} fps: something in for {F(joins)} s makes it a round with them, at Normal and with nothing pressed ({fresh}); out for {F(leaves)} s it is alone again ({back}), and they have faded out ({run.State.PartnerShown:F2})",
            MathF.Abs(joins - IntimateWatch.StartAfter) < 3f / fps && fresh && MathF.Abs(leaves - IntimateWatch.EndAfter) < 3f / fps && back && run.State.Solo && run.State.ShownPartner == null && run.State.PartnerShown == 0f);
        t.Check($"solo at {fps:F0} fps: no speed jumps as it goes over and back (the user's from {F(fast)} to {F(normal)}, {F(own.Most)} a second at the most; theirs {F(theirs.Most)}; how much they show {F(shown.Most)})",
            fast > 1.6f && MathF.Abs(normal - 1f) < 0.01f && own.Most < 2.5f && theirs.Most < 2.5f && shown.Most < 6f);

        var hand = Off(fps);
        hand.In = true;
        hand.Until(() => hand.State.Active, 5f);
        hand.Wait(2f);
        (hand.In, hand.Touch) = (false, Strokes);
        hand.Until(() => hand.State.Partner == null || !hand.State.Active, 20f);
        var goesOn = hand.State.Solo;
        var plain = Off(fps);
        plain.In = true;
        plain.Until(() => plain.State.Active, 5f);
        plain.In = false;
        plain.Until(() => plain.State.Partner == null, 20f);
        t.Check($"solo at {fps:F0} fps: a round that began by itself ends when they go ({!plain.State.Active}), but goes on alone while the user's own hand is at it ({goesOn})", goesOn && !plain.State.Active);
    }

    private static void DuringAClimax(T t, float fps)
    {
        var run = Alone(fps);
        run.Press(IntimateButton.Climax);
        run.Wait(1f);
        run.In = true;
        var waits = true;
        while (run.State.Now.Phase != IntimatePhase.After && run.State.Solo)
            run.Frame();
        waits &= run.State.Now.Phase == IntimatePhase.After;
        var level = new Steady(() => run.State.BodyOf(own: true).Level);
        var joined = -1f;
        for (var k = 0; k < (int)(8f * fps); k++)
        {
            run.Frame();
            level.Look(fps);
            if (joined < 0f && run.State.Partner != null)
                joined = k / fps;
        }

        t.Check($"solo at {fps:F0} fps: somebody who goes in during the climax is in it only once that is over ({waits}, {F(joined)} s after), and what is left of it goes on without a jump ({F(level.Most)} a second at the most)",
            waits && joined is >= 0f and < 0.2f && level.Most < 2f);
    }

    private static void TheMenu(T t)
    {
        var run = Alone();
        run.OwnLoop = false;
        run.Frame();
        var nothing = (run.View.Moves, IntimateView.SoloIdle(run.View.Moves));
        run.OwnLoop = true;
        run.Frame();
        var emote = run.View.Moves;
        run.Touch = Strokes;
        run.Frame();
        var right = run.View.Moves;
        run.Touch = Strokes with { Right = false };
        run.Frame();
        var left = run.View.Moves;
        t.Check($"solo, the menu: it says what the pace moves ({nothing.Item2} {IntimateView.SoloIdle(emote)} {IntimateView.SoloIdle(right)} {IntimateView.SoloIdle(left)})",
            nothing.Moves == SoloMoves.Nothing && emote == SoloMoves.Emote && right == SoloMoves.RightHand && left == SoloMoves.LeftHand);

        run.To(IntimatePhase.Climax);
        t.Check($"solo, the menu: no partner, no role, no rows for two, and \"{run.View.PaceLabel}\" in the climax",
            run.View is { Solo: true, Partner: "", RoleLine: "", InStep: false, ShowSockets: false, ShowFinish: false, PaceLabel: IntimatePace.Coming });
    }

    private static void TheRing(T t)
    {
        const float dt = 1f / 60f;
        static PlanSees Sees(float drive, bool climax = false, bool had = false, bool solo = true) => new(true, climax, 3, 6, !climax, !climax, solo, drive, had);
        static float Fill(ClimaxPlan plan, float drive, Func<bool> until, float most = 2000f, float timer = 0f)
        {
            var took = 0f;
            while (took < most && !until())
            {
                plan.Tick(Sees(drive), dt, 6f, timer);
                took += dt;
            }

            return took;
        }

        var plan = new ClimaxPlan();
        var stroked = Fill(plan, 1f, () => plan.Ring >= 1f);
        var pressed = false;
        for (var k = 0; k < 6000; k++)
            pressed |= plan.Tick(Sees(1f), dt, 6f, 0f) != PlanPress.None;
        var waits = plan.Ring >= 1f && !pressed;
        plan.Tick(Sees(1f, climax: true), dt, 6f, 0f);
        plan.Tick(Sees(1f), dt, 6f, 0f);
        var heldBack = plan.Ring;
        var empties = Fill(plan, 0f, () => plan.Ring <= 0f);
        Fill(plan, 1f, () => plan.Ring > 0.5f);
        plan.Tick(Sees(1f, climax: true), dt, 6f, 0f);
        plan.Tick(Sees(1f, climax: true, had: true), dt, 6f, 0f);
        plan.Tick(Sees(1f), dt, 6f, 0f);
        t.Check($"ring: full after {stroked:F0} s of stroking at Normal, then it waits; held back it keeps {heldBack * 100f:F0} %, with nothing going on that is gone in {empties:F0} s, and after a climax it begins anew ({plan.Ring:F2})",
            MathF.Abs(stroked - ClimaxPlan.RingFills) < 1f && waits && MathF.Abs(heldBack - ClimaxPlan.RingHeldBack) < 0.01f && MathF.Abs(empties - ClimaxPlan.RingEmpties * ClimaxPlan.RingHeldBack) < 1f && plan.Ring < 0.01f);

        var fast = new ClimaxPlan();
        var quick = Fill(fast, ClimaxPlan.RingDrive(Strokes, true, IntimatePace.Of(6)), () => fast.Ring >= 1f);
        var emote = new ClimaxPlan();
        var looped = Fill(emote, ClimaxPlan.RingDrive(default, true, 1f), () => emote.Ring >= 1f);
        var rests = new ClimaxPlan();
        var resting = Fill(rests, ClimaxPlan.RingDrive(Rests, false, 1f), () => rests.Ring >= 1f);
        t.Check($"ring: at the fastest pace full after {quick:F0} s, by an emote alone after {looped:F0} s, by a hand that only rests there after {resting:F0} s", MathF.Abs(quick - 75f) < 1f && MathF.Abs(looped - 150f / 0.7f) < 2f && MathF.Abs(resting - 450f) < 3f);

        var timed = new ClimaxPlan();
        var press = PlanPress.None;
        var at = 0f;
        while (press == PlanPress.None && at < 200f)
        {
            press = timed.Tick(Sees(1f), dt, 6f, 1f);
            at += dt;
        }

        var with = new ClimaxPlan();
        for (var k = 0; k < 600; k++)
            with.Tick(Sees(1f, solo: false), dt, 6f, 0f);
        t.Check($"ring: with Climax by itself after a minute it fills in that minute and presses Climax ({press} after {at:F0} s); with somebody in it there is no ring ({with.Ring:F2})", press == PlanPress.Climax && MathF.Abs(at - 60f) < 1f && with.Ring == 0f);
    }

    /// <summary> Resting stays resting as somebody comes in or goes: where Again was, no ready Climax turns up. And only a round that had somebody in it waits for them to be out. </summary>
    private static void Resting(T t)
    {
        foreach (var comes in new[] { true, false })
        {
            var run = Alone();
            if (!comes)
            {
                run.In = true;
                run.Until(() => run.State.Partner != null, 5f);
            }

            run.Press(IntimateButton.Climax);
            run.Until(() => run.State.Now.Phase == IntimatePhase.After && run.View.MayAgain, 30f);
            var again = run.View.MayAgain;
            run.In = comes;
            run.Until(() => run.State.Solo != comes, 30f);
            run.Wait(0.2f);
            var dim = run.View is { MayClimax: false, MayAgain: false, Stage: IntimateStage.Going };
            run.Wait(Deform.Climax.RestAfterAgain + 0.2f);
            t.Check($"solo: resting, with Again ready ({again}), somebody {(comes ? "comes in" : "goes")}: Climax is there but rests ({dim}), and is ready ten seconds later ({run.View.MayClimax})", again && dim && run.View.MayClimax);
        }

        var alone = Alone();
        alone.State.Leave();
        alone.Frame();
        var two = Alone();
        two.In = true;
        two.Until(() => two.State.Partner != null, 5f);
        two.State.Leave();
        two.Frame();
        t.Check($"solo: left alone, nothing is said of pulling out ({alone.State.Watch.LeftSomebody}); left with somebody in it, it is ({two.State.Watch.LeftSomebody})",
            alone.State.Watch is { Left: true, LeftSomebody: false } && two.State.Watch is { Left: true, LeftSomebody: true });
    }

    /// <summary> Start again, pressed for a round left with somebody still in, is that round again: alone for the moment it takes to have them in it, then a round with them
    /// as any other, over by itself once they are out. However they are in: without a break, with strokes that count as out for a part of each, two by turns, with a
    /// climax pressed in that moment, or out for the blink of an eye as it is pressed. It waits for them as long as a round with them usually bears them out, and goes by who
    /// is in, not by whom the watcher holds for the join. A round the user began themself is their own again, and so is one begun again that nobody came into for
    /// longer than that. Left once more before it has them in it, it is still that round. And a Leave with no round on leaves nothing over from a round long ago,
    /// but for somebody who is going in right then. </summary>
    private static void StartAgain(T t)
    {
        const float fps = 60f;

        // A round with somebody that began by itself, ended with the cross while they are still in.
        IntimateRun LeftWithThemIn()
        {
            var run = Off(fps);
            run.In = true;
            run.Until(() => run.State.Active, 5f);
            run.Wait(2f);
            run.State.Leave();
            run.Frame();
            return run;
        }

        // Out for good: how long until the round is over by itself, or NaN where it goes on.
        float Ends(IntimateRun run)
        {
            run.In = false;
            return run.Until(() => !run.State.Active, 30f);
        }

        var plain = LeftWithThemIn();
        var offered = plain.State.Watch is { Left: true, LeftSomebody: true } && !plain.State.Active;
        var began = plain.State.Begin();
        plain.Frame();
        var alone = plain.State.Solo;
        var took = plain.Until(() => plain.State.Partner != null, 5f);
        var theirs = !plain.State.Watch.ByStart;
        plain.Wait(2f);
        var ended = Ends(plain);
        t.Check($"start again: for a round left with somebody still in ({offered}) it is on at once, alone ({began && alone}) for {F(took)} s, then that round again and none of the user's own ({theirs}): over by itself {F(ended)} s after they are out",
            offered && began && alone && MathF.Abs(took - IntimateWatch.StartAfter) < 0.1f && theirs && MathF.Abs(ended - IntimateWatch.EndAfter) < 0.1f);

        // Strokes in which the plug counts as out for a part of each: in for 33 frames, out for 15, pressed on the first frame out.
        var broken = LeftWithThemIn();
        broken.State.Begin();
        var afterBroken = 0f;
        for (var k = 0; k < 600 && broken.State.Partner == null; k++)
        {
            broken.In = k % 48 >= 15;
            broken.Frame();
            afterBroken += 1f / fps;
        }

        var brokenTheirs = broken.State.Partner != null && !broken.State.Watch.ByStart;
        var brokenEnded = Ends(broken);

        // Two in, now one and now the other the deeper one.
        var turns = LeftWithThemIn();
        var (one, two) = (turns.Partner, new object());
        turns.State.Begin();
        var afterTurns = 0f;
        for (var k = 0; k < 600 && turns.State.Partner == null; k++)
        {
            turns.Partner = k / 18 % 2 == 0 ? one : two;
            turns.Frame();
            afterTurns += 1f / fps;
        }

        var turnsTheirs = turns.State.Partner != null && !turns.State.Watch.ByStart;
        var turnsEnded = Ends(turns);

        // Climax pressed half a second after: whoever is in is in it only once that is over.
        var climax = LeftWithThemIn();
        climax.State.Begin();
        climax.Wait(0.5f);
        climax.Press(IntimateButton.Climax);
        var afterClimax = climax.Until(() => climax.State.Partner != null, 60f);
        var climaxTheirs = climax.State.Partner != null && !climax.State.Watch.ByStart;

        // Out for half a second as it is pressed, as between two strokes.
        var blink = LeftWithThemIn();
        blink.In = false;
        blink.Wait(0.2f);
        blink.State.Begin();
        blink.Wait(0.3f);
        blink.In = true;
        blink.Until(() => blink.State.Partner != null, 5f);
        var blinkTheirs = blink.State.Partner != null && !blink.State.Watch.ByStart;
        t.Check($"start again: that round again however they are in: with strokes that count as out for a part of each ({brokenTheirs}, taken in after {F(afterBroken)} s, over {F(brokenEnded)} s after they are out), "
                + $"two by turns ({turnsTheirs}, after {F(afterTurns)} s, over after {F(turnsEnded)} s), with Climax pressed in that moment ({climaxTheirs}, taken in {F(afterClimax)} s later), and out for half a second as it is pressed ({blinkTheirs})",
            brokenTheirs && afterBroken > IntimateWatch.StartAfter + IntimateWatch.GapMost && MathF.Abs(brokenEnded - IntimateWatch.EndAfter) < 0.1f
            && turnsTheirs && afterTurns > IntimateWatch.StartAfter + IntimateWatch.GapMost && MathF.Abs(turnsEnded - IntimateWatch.EndAfter) < 0.1f
            && climaxTheirs && afterClimax > 3f && blinkTheirs);

        // A round the user began themself, with somebody who came in later: left with the cross and begun again, it is the user's own as it was.
        var own = Alone(fps);
        own.Wait(3f);
        own.In = true;
        own.Until(() => own.State.Partner != null, 5f);
        own.Wait(2f);
        own.State.Leave();
        own.Frame();
        var ownOffered = own.State.Watch is { Left: true, LeftSomebody: true };
        own.State.Begin();
        own.Until(() => own.State.Partner != null, 5f);
        var ownStays = own.State.Partner != null && own.State.Watch.ByStart;
        own.In = false;
        own.Wait(60f);
        var ownGoesOn = own.State.Solo;

        // A round alone ended with the cross, and somebody in a moment after that.
        var later = Alone(fps);
        later.Wait(3f);
        later.State.Leave();
        later.Frame();
        later.In = true;
        later.Wait(1f);
        var laterOffered = later.State.Watch is { Left: true, LeftSomebody: true };
        later.State.Begin();
        later.Until(() => later.State.Partner != null, 5f);
        var laterStays = later.State.Partner != null && later.State.Watch.ByStart;

        // Left with somebody in who is out a second later: begun again with nobody in, and nobody for longer than a round with them bears. Whoever comes in after that
        // comes later.
        var gone = LeftWithThemIn();
        gone.In = false;
        gone.Wait(1f);
        var goneOffered = gone.State.Watch is { Left: true, LeftSomebody: true };
        gone.State.Begin();
        gone.Wait(IntimateWatch.EndAfter + 1f);
        gone.In = true;
        gone.Until(() => gone.State.Partner != null, 5f);
        var goneStays = gone.State.Partner != null && gone.State.Watch.ByStart;
        gone.In = false;
        gone.Wait(60f);
        var goneGoesOn = gone.State.Solo;
        t.Check($"start again: a round the user began themself is their own again ({ownOffered}, {ownStays}) and goes on alone once they are out ({ownGoesOn}); so is one left alone that somebody came into after ({laterOffered}, {laterStays}), "
                + $"and one begun again that nobody came into for {F(IntimateWatch.EndAfter + 1f)} s ({goneOffered}, {goneStays}, goes on alone {goneGoesOn})",
            ownOffered && ownStays && ownGoesOn && laterOffered && laterStays && goneOffered && goneStays && goneGoesOn);

        // Long after a round with somebody was left: the Leave key with no round on, then Start, and somebody in a moment later.
        var stale = LeftWithThemIn();
        stale.In = false;
        stale.Wait(5f);
        var over = !stale.State.Watch.Left && !stale.State.Active;
        stale.State.Leave();
        stale.Frame();
        var nothing = stale.State.Watch is { Left: true, LeftSomebody: false };
        var staleBegan = stale.State.Begin();
        stale.Wait(0.4f);
        stale.In = true;
        stale.Until(() => stale.State.Partner != null, 5f);
        var staleStays = stale.State.Partner != null && stale.State.Watch.ByStart;
        t.Check($"start again: a Leave with no round on ({over}) leaves nothing over from the round before ({nothing}): Start is a plain Start ({staleBegan}), and with somebody in a moment later the round is the user's own ({staleStays})",
            over && nothing && staleBegan && staleStays);

        // Two by turns and a moment of nobody in, as between two strokes: one for 12 frames, the other the deeper one for 30, nobody for 7, then one for good. The watcher
        // gives up whom it held for the join there, with nobody in for hardly more than a tenth of a second in all: the join then takes its whole time anew.
        var mixed = LeftWithThemIn();
        var (first, second) = (mixed.Partner, new object());
        mixed.State.Begin();
        var mixedAnew = 0;
        for (var k = 0; k < 600 && mixed.State.Partner == null; k++)
        {
            (mixed.In, mixed.Partner) = (k is < 42 or >= 49, k is >= 12 and < 42 ? second : first);
            mixed.Frame();
            if (k >= 49)
                mixedAnew++;
        }

        var mixedTheirs = mixed.State.Partner != null && !mixed.State.Watch.ByStart;
        var mixedEnded = Ends(mixed);

        // Slow strokes, in for 1.9 s and out for 1.1 s of each, as a round with them bears: pressed 0.9 s before one ends, so the next one is the first that is long enough.
        var slow = LeftWithThemIn();
        for (var k = 0; k < 60; k++)
            slow.Frame();
        slow.State.Begin();
        var afterSlow = 0f;
        for (var k = 60; k < 900 && slow.State.Partner == null; k++)
        {
            slow.In = k % 180 < 114;
            slow.Frame();
            afterSlow += 1f / fps;
        }

        var slowTheirs = slow.State.Partner != null && !slow.State.Watch.ByStart;

        // Out already for a second as it is pressed, and in again half a second before a round with them would be over.
        var back = LeftWithThemIn();
        back.In = false;
        back.Wait(1f);
        back.State.Begin();
        back.Wait(IntimateWatch.EndAfter - 0.5f);
        back.In = true;
        back.Until(() => back.State.Partner != null, 5f);
        var backTheirs = back.State.Partner != null && !back.State.Watch.ByStart;
        var backEnded = Ends(back);

        // Climax pressed in that moment, and out for 8 s while it goes on: a round with them does not count that either.
        var comes = LeftWithThemIn();
        comes.State.Begin();
        comes.Wait(0.5f);
        comes.Press(IntimateButton.Climax);
        comes.Wait(2f);
        comes.In = false;
        comes.Wait(8f);
        comes.In = true;
        comes.Until(() => comes.State.Partner != null, 60f);
        var comesTheirs = comes.State.Partner != null && !comes.State.Watch.ByStart;

        // In for half a second, then out for half a second longer than a round with them bears, then in: that comes later.
        var lost = LeftWithThemIn();
        lost.State.Begin();
        lost.Wait(0.5f);
        lost.In = false;
        lost.Wait(IntimateWatch.EndAfter + 0.5f);
        lost.In = true;
        lost.Until(() => lost.State.Partner != null, 5f);
        var lostStays = lost.State.Partner != null && lost.State.Watch.ByStart;
        t.Check($"start again: it goes by who is in and waits as long as a round with them usually bears it: two by turns with a moment of nobody in ({mixedTheirs}, taken in {mixedAnew} frames after that, "
                + $"over {F(mixedEnded)} s after they are out), slow strokes that are out for 1.1 s of each ({slowTheirs}, taken in after {F(afterSlow)} s), "
                + $"out already and in again {F(IntimateWatch.EndAfter - 0.5f)} s after ({backTheirs}, over after {F(backEnded)} s), "
                + $"out for 8 s of a climax pressed in that moment ({comesTheirs}); in for half a second and then out for {F(IntimateWatch.EndAfter + 0.5f)} s, it is the user's own ({lostStays})",
            mixedTheirs && mixedAnew >= 72 && MathF.Abs(mixedEnded - IntimateWatch.EndAfter) < 0.1f && slowTheirs && afterSlow > 2f && backTheirs && MathF.Abs(backEnded - IntimateWatch.EndAfter) < 0.1f
            && comesTheirs && lostStays);

        // Left once more half a second after, before it has them in it, and begun again.
        var twice = LeftWithThemIn();
        twice.State.Begin();
        twice.Wait(0.5f);
        twice.State.Leave();
        twice.Frame();
        var twiceOffered = twice.State.Watch is { Left: true, LeftSomebody: true };
        twice.State.Begin();
        twice.Until(() => twice.State.Partner != null, 5f);
        var twiceTheirs = twice.State.Partner != null && !twice.State.Watch.ByStart;
        var twiceEnded = Ends(twice);

        // The same in the moment they are out between two strokes: nobody is held for the join then, and it is a round left with them in all the same.
        var between = LeftWithThemIn();
        between.In = false;
        between.Wait(0.1f);
        between.State.Begin();
        between.Wait(0.1f);
        between.State.Leave();
        between.Frame();
        var betweenOffered = between.State.Watch is { Left: true, LeftSomebody: true };
        between.State.Begin();
        between.Wait(0.1f);
        between.In = true;
        between.Until(() => between.State.Partner != null, 5f);
        var betweenTheirs = between.State.Partner != null && !between.State.Watch.ByStart;

        // Begun again with them out already, and left three seconds after with nobody in since: that is a round left with nobody in, and the tab offers a plain Start.
        var empty = LeftWithThemIn();
        empty.In = false;
        empty.Wait(0.1f);
        empty.State.Begin();
        empty.Wait(3f);
        empty.State.Leave();
        var emptyNobody = empty.State.Watch is { Left: true, LeftSomebody: false };

        // The same with Climax pressed in that moment: a climax holds the round for them, but nobody is in it for that.
        var hollow = LeftWithThemIn();
        hollow.In = false;
        hollow.Wait(0.1f);
        hollow.State.Begin();
        hollow.Wait(0.1f);
        hollow.Press(IntimateButton.Climax);
        hollow.Wait(3f);
        hollow.State.Leave();
        var hollowNobody = hollow.State.Watch is { Left: true, LeftSomebody: false };

        // No round on yet, somebody going in for half a second, and the Leave key: that is left with them in, and Start again is the round of the two.
        var going = Off(fps);
        going.Wait(1f);
        going.In = true;
        going.Wait(0.5f);
        var none = !going.State.Active;
        going.State.Leave();
        var goingOffered = going.State.Watch is { Left: true, LeftSomebody: true };
        going.Frame();
        going.State.Begin();
        going.Until(() => going.State.Partner != null, 5f);
        var goingTheirs = going.State.Partner != null && !going.State.Watch.ByStart;
        var goingEnded = Ends(going);
        t.Check($"start again: left once more before it has them in it, it is still that round ({twiceOffered}, {twiceTheirs}, over {F(twiceEnded)} s after they are out), also in the moment they are out between two strokes "
                + $"({betweenOffered}, {betweenTheirs}), but left with nobody in for 3 s it is a round left with nobody in ({emptyNobody}), in a climax too ({hollowNobody}); and a Leave with no round on ({none}) while somebody is going in is a round left with them in, at once ({goingOffered}): begun again it is the round of the two ({goingTheirs}, over after {F(goingEnded)} s)",
            twiceOffered && twiceTheirs && MathF.Abs(twiceEnded - IntimateWatch.EndAfter) < 0.1f && betweenOffered && betweenTheirs && emptyNobody && hollowNobody
            && none && goingOffered && goingTheirs && MathF.Abs(goingEnded - IntimateWatch.EndAfter) < 0.1f);
    }

    /// <summary> The time a hand may be off begins anew with Again, a fight is not followed by the same round, and a pet begins none. </summary>
    private static void HandsTime(T t)
    {
        IntimateRun ByHand()
        {
            var run = Off(60f);
            run.Touch = Strokes;
            run.Until(() => run.State.Active, 6f);
            return run;
        }

        var again = ByHand();
        again.Press(IntimateButton.Climax);
        again.Until(() => again.State.Now.Phase == IntimatePhase.After, 30f);
        again.Touch = default;
        again.Wait(8f);
        again.Press(IntimateButton.Again);
        again.Wait(4f);
        var goesOn = again.State.Active;
        again.Wait(4f);
        t.Check($"solo: begun by the hand, off for 8 s after the climax, then Again: there are six more seconds to put it back ({goesOn}), then it is over ({!again.State.Active})", goesOn && !again.State.Active);

        var fight = ByHand();
        fight.MayAlone = false;
        fight.Wait(1f);
        var ended = !fight.State.Active;
        fight.MayAlone = true;
        fight.Wait(8f);
        var stays = !fight.State.Active;
        fight.Touch = default;
        fight.Wait(4f);
        fight.Touch = Strokes;
        fight.Wait(4f);
        t.Check($"solo: a fight ends it ({ended}), the hand that is still there does not begin it again ({stays}); taken off and put back it does ({fight.State.Active})", ended && stays && fight.State.Active);

        var pet = Off(60f);
        pet.Touch = Strokes with { Pet = true };
        pet.Wait(8f);
        t.Check($"solo: a pet, however long, begins no round ({!pet.State.Active})", !pet.State.Active);
    }

    /// <summary> Two are in at once, now one and now the other deeper: it becomes a round with one of them all the same. And after the cross a hand that was off for three seconds begins anew. </summary>
    private static void TwoAtOnce(T t)
    {
        var run = Alone();
        var (one, two) = (run.Partner, new object());
        run.In = true;
        var after = 0f;
        for (var k = 0; k < 600 && run.State.Partner == null; k++)
        {
            run.Partner = k / 18 % 2 == 0 ? one : two;
            run.Frame();
            after += 1f / 60f;
        }

        t.Check($"solo: two are in, taking turns at being the deeper one: it goes over to one of them after {F(after)} s", run.State.Partner != null && after < 4f);

        foreach (var away in new[] { 2f, 4f })
        {
            var hand = Off(60f);
            hand.Touch = Strokes;
            hand.Until(() => hand.State.Active, 6f);
            hand.State.Leave();
            hand.Touch = default;
            hand.Wait(away);
            hand.Touch = Strokes;
            hand.Wait(5f);
            t.Check($"solo: ended with the cross, the hand off for {away:F0} s and back: it {(away > 3f ? "begins" : "does not begin")} again by itself ({hand.State.Active})", hand.State.Active == away > 3f);
        }
    }
}
