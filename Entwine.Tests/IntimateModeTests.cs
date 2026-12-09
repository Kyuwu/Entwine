using System;
using System.Collections.Generic;
using System.Linq;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Windows;

namespace Entwine.Tests;

/// <summary>
/// Intimate mode as the plugin wires it, without the game: the menu's view filled from the real state through the
/// bridge and its buttons pressing the state, and when it begins and ends at 30, 60 and 144 frames a second.
/// Bodies come into it only where the engine's own account of "a plug is in" matters
/// (EnteringTests.IntimateStart.cs). Run alone with the word "mode".
/// </summary>
internal static class IntimateModeTests
{
    private const IntimateButton Slower = IntimateButton.Slower, Faster = IntimateButton.Faster, ClimaxButton = IntimateButton.Climax, Again = IntimateButton.Again;

    private static readonly IntimateButton[] Buttons = [Slower, Faster, ClimaxButton, Again];

    public static void Run(T t)
    {
        Names(t);
        ButtonsReachTheFlow(t);
        DeadButtonsMatchTheFlow(t);
        StagesAndTimes(t);
        HeldBack(t);
        Partner(t);
        LateHoldBack(t);
        Overridden(t);
        Retimed(t);
        Replaced(t);
        HeldBackTwice(t);
        ToyHandsBack(t);
        OffIsOff(t);
        Notes(t);
        Codes(t);
        Seen(t);
        Bodies(t);
        foreach (var fps in new[] { 30f, 60f, 144f })
            StartAndEnd(t, fps);
        EnteringTests.RunIntimateStart(t);
    }

    private static string F(float value) => value.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary> Which buttons the view says do something, as one word of letters: S, F, C, A. </summary>
    private static string Live(IntimateView view) => (view.MaySlower ? "S" : "") + (view.MayFaster ? "F" : "") + (view.MayClimax ? "C" : "") + (view.MayAgain ? "A" : "");

    private static bool ViewMay(IntimateView view, IntimateButton button) => button switch
    {
        Slower => view.MaySlower,
        Faster => view.MayFaster,
        ClimaxButton => view.MayClimax,
        _ => view.MayAgain,
    };

    // ---- the menu's one line ----

    /// <summary> What the menu says while the pace cannot set an animation's speed, and when it says nothing. </summary>
    private static void Notes(T t)
    {
        t.Check("mode, the menu's line: none while a looping animation's speed is set, and none while the mode is off",
            IntimateBridge.NoteFor(on: true, loops: true, speedWorks: true).Length == 0 && IntimateBridge.NoteFor(false, false, false).Length == 0 && IntimateBridge.NoteFor(false, true, false).Length == 0);
        t.Check($"mode, the menu's line: nothing loops: \"{IntimateBridge.NoLoopNote}\", whether the speed could be set or not",
            IntimateBridge.NoteFor(true, false, true) == "No looping animation to slow." && IntimateBridge.NoteFor(true, false, false) == IntimateBridge.NoLoopNote);
        t.Check($"mode, the menu's line: an animation loops but its speed cannot be set: \"{IntimateBridge.NoSpeedNote}\"",
            IntimateBridge.NoteFor(true, true, false) == "The pace moves only Entwine's own motion.");
    }

    // ---- the code a setup gives ----

    /// <summary> What a code holds, as the text it was made from. </summary>
    private static string Inside(string code)
    {
        var packed = Convert.FromBase64String(code[(code.IndexOf(':') + 1)..]);
        using var deflate = new System.IO.Compression.DeflateStream(new System.IO.MemoryStream(packed), System.IO.Compression.CompressionMode.Decompress);
        using var text = new System.IO.StreamReader(deflate, System.Text.Encoding.UTF8);
        return text.ReadToEnd();
    }

    /// <summary>
    /// The code a setup gives to pairs and to sync plugins. Nothing of intimate mode is in it unless the user changed
    /// one of the mode's three settings, so everybody else's code is the one from before the mode; and with adult
    /// content or the mode's own switch off nothing of it goes out whatever the settings are.
    /// </summary>
    private static void Codes(T t)
    {
        CharacterSetup Made(bool climax = true, bool face = true, float strength = 1f)
        {
            var setup = CharacterSetup.CreateDefault("Aria Vale");
            (setup.Climax, setup.ClimaxFace, setup.ClimaxStrength) = (climax, face, strength);
            setup.Sanitize();
            return setup;
        }

        var plain = Made();
        var (forPairs, whole) = (Inside(ShareCode.EncodeForPairs(plain)), Inside(ShareCode.Encode(plain)));
        t.Check("mode, codes: a setup that leaves the mode's three settings alone gives a code with nothing of the mode in it, for pairs and to copy",
            !forPairs.Contains("Climax", StringComparison.Ordinal) && !whole.Contains("Climax", StringComparison.Ordinal) && forPairs.Contains("\"Reacts\"", StringComparison.Ordinal));
        t.Check("mode, codes: read back, such a code takes part in the climax as a setup comes",
            ShareCode.TryDecode(ShareCode.EncodeForPairs(plain), out var back, out _) && back is { Climax: true, ClimaxFace: true, ClimaxStrength: 1f });

        var changed = Made(climax: false, strength: 0.5f);
        var carried = Inside(ShareCode.EncodeForPairs(changed));
        t.Check("mode, codes: a setting the user changed is in the code, and is read back",
            carried.Contains("\"Climax\":false", StringComparison.Ordinal) && carried.Contains("\"ClimaxStrength\":0.5", StringComparison.Ordinal)
            && ShareCode.TryDecode(ShareCode.EncodeForPairs(changed), out back, out _) && back is { Climax: false, ClimaxFace: true, ClimaxStrength: 0.5f });
        t.Check("mode, codes: with adult content off the code is the same whatever those settings are, to the byte",
            ShareCode.EncodeForPairs(changed, adult: false) == ShareCode.EncodeForPairs(plain, adult: false) && !Inside(ShareCode.EncodeForPairs(changed, adult: false)).Contains("Climax", StringComparison.Ordinal));
        t.Check("mode, codes: with the mode's own switch off the code is the same whatever those settings are, to the byte",
            ShareCode.EncodeForPairs(changed, adult: true, intimate: false) == ShareCode.EncodeForPairs(plain, adult: true, intimate: false) && ShareCode.EncodeForPairs(changed) != ShareCode.EncodeForPairs(plain)
            && !Inside(ShareCode.EncodeForPairs(changed, adult: true, intimate: false)).Contains("Climax", StringComparison.Ordinal));
    }

    // ---- the menu on the state ----

    private static void Names(T t)
    {
        t.Check("mode, names: the seven paces are Slowest, Slow, Easy, Normal, Fast, Faster, Fastest", IntimatePace.Labels.SequenceEqual(["Slowest", "Slow", "Easy", "Normal", "Fast", "Faster", "Fastest"]));
        t.Check("mode, names: the speeds are x0.40, 0.55, 0.75, 1.00, 1.30, 1.65, 2.00", IntimatePace.Speeds.SequenceEqual([0.40f, 0.55f, 0.75f, 1.00f, 1.30f, 1.65f, 2.00f]));

        var run = new IntimateRun().Begin();
        t.Check($"mode, names: it begins at Normal, the animation as it is (pace {run.View.Pace + 1} \"{run.View.PaceLabel}\", speed x{F(run.State.Speed)})",
            run.View is { Active: true, Stage: IntimateStage.Going, Pace: 3, PaceLabel: "Normal" } && run.State.Speed == 1f && IntimatePace.Start == 3);
        t.Check("mode, names: nobody has pressed anything yet", run.View is { LastBy: IntimateBy.Nobody, LastMove: IntimateMove.None } && run.Reached.Count == 0);

        run.To(IntimatePhase.Build);
        t.Check($"mode, names: during the build-up the pace reads \"{run.View.PaceLabel}\", as the line under it says", run.View is { Stage: IntimateStage.BuildUp, PaceLabel: "Building up", Pace: 3 });
        run.To(IntimatePhase.Climax);
        t.Check($"mode, names: during the climax the pace reads \"{run.View.PaceLabel}\"", run.View is { Stage: IntimateStage.Climax, PaceLabel: "Together", Pace: 3 });
        run.To(IntimatePhase.After);
        t.Check($"mode, names: afterwards it reads \"{run.View.PaceLabel}\"", run.View is { Stage: IntimateStage.After, PaceLabel: "Resting", Pace: 3 });
    }

    private static void ButtonsReachTheFlow(T t)
    {
        var run = new IntimateRun().Begin();
        var flow = run.State.Flow;
        run.State.Dirty = false;

        run.Press(Slower);
        t.Check("mode, buttons: Slower reaches the flow once", run.Reached.SequenceEqual([Slower]) && flow is { Step: 2, Rev: 1 } && run.State.Dirty);
        t.Check("mode, buttons: ...and the view says who and what", run.View is { Pace: 2, PaceLabel: "Easy", LastBy: IntimateBy.You, LastMove: IntimateMove.Slower });

        run.Wait(0.5f).Press(Faster);
        t.Check("mode, buttons: Faster reaches the flow once", run.Reached.SequenceEqual([Slower, Faster]) && flow is { Step: 3, Rev: 2 } && run.View is { Pace: 3, LastMove: IntimateMove.Faster });

        run.Wait(0.5f).Press(ClimaxButton);
        t.Check("mode, buttons: Climax reaches the flow once", run.Reached.SequenceEqual([Slower, Faster, ClimaxButton]) && flow is { HasClimax: true, ClimaxIsMine: true, Rev: 3 }
                                                                && run.View is { Stage: IntimateStage.BuildUp, LastBy: IntimateBy.You, LastMove: IntimateMove.Climax });

        run.Until(() => run.View.MayAgain, 30f);
        run.Press(Again);
        t.Check("mode, buttons: Again reaches the flow once", run.Reached.SequenceEqual([Slower, Faster, ClimaxButton, Again]) && flow is { HasClimax: false, Rev: 4, Step: 3 }
                                                              && run.View is { Stage: IntimateStage.Going, LastMove: IntimateMove.Again, PaceLabel: "Normal" });

        // Pressed while the state's lock is held by somebody else: the press waits, it is never lost or doubled.
        var held = new IntimateRun().Begin();
        var presser = new System.Threading.Thread(() => held.View.Slower?.Invoke());
        lock (held.Gate)
        {
            presser.Start();
            System.Threading.Thread.Sleep(30);
            t.Check("mode, buttons: a press waits for the state's lock", held.Reached.Count == 0 && held.State.Flow.Rev == 0);
        }

        presser.Join(2000);
        t.Check("mode, buttons: ...and goes through once it is free", held.Reached.SequenceEqual([Slower]) && held.State.Flow is { Rev: 1, Step: 2 });
    }

    private static void DeadButtonsMatchTheFlow(T t)
    {
        // A whole round and a half, frame by frame: what the view says of each button is what the flow would do with
        // a press at that very moment.
        var run = new IntimateRun().Begin();
        var differ = 0;
        var frames = 0;
        void Watch(float seconds)
        {
            var until = run.Micros + (long)(seconds * 1_000_000);
            while (run.Micros < until)
            {
                run.Frame();
                frames++;
                foreach (var button in Buttons)
                {
                    if (ViewMay(run.View, button) != run.State.Flow.May(button, run.Micros))
                        differ++;
                }
            }
        }

        Watch(1f);
        run.Press(ClimaxButton);
        Watch(Climax.Lead + Climax.BuildFor + Climax.ClimaxFor + Climax.AgainAfter + 1f);
        run.Press(Again);
        Watch(Climax.RestAfterAgain + 1f);
        run.Press(ClimaxButton);
        Watch(3f);
        run.Press(Slower);
        Watch(1f);
        t.Check($"mode, dead buttons: the view agrees with the flow in every one of {frames} frames of a round", differ == 0 && frames > 1500);

        // And phase by phase: which are live, and that pressing a dead one changes nothing at all.
        void Phase(string name, IntimateRun at, string live)
        {
            at.Fill();
            var said = Live(at.View);
            var (rev, step, climax, reached) = (at.State.Flow.Rev, at.State.Flow.Step, at.State.Flow.ClimaxAt, at.Reached.Count);
            foreach (var button in Buttons)
            {
                if (!ViewMay(at.View, button))
                    at.Press(button);
            }

            var untouched = at.State.Flow.Rev == rev && at.State.Flow.Step == step && at.State.Flow.ClimaxAt == climax && at.Reached.Count == reached;
            t.Check($"mode, dead buttons: {name}: live {(said.Length > 0 ? said : "none")}, the others change nothing", said == live && untouched);
        }

        Phase("going at Normal", new IntimateRun().Begin(), "SFC");

        var slowest = new IntimateRun().Begin();
        for (var k = 0; k < 3; k++)
            slowest.Press(Slower);
        Phase("at the slowest", slowest, "FC");

        var fastest = new IntimateRun().Begin().Press(Faster);
        Phase("at the fastest", fastest, "SC");

        var lead = new IntimateRun().Begin().Press(ClimaxButton).Wait(0.3f);
        Phase("the moment after Climax is pressed", lead, "S");
        Phase("the build-up", new IntimateRun().Begin().To(IntimatePhase.Build).Wait(2f), "S");

        var slowBuild = new IntimateRun().Begin();
        for (var k = 0; k < 3; k++)
            slowBuild.Press(Slower);
        Phase("the build-up from the slowest pace", slowBuild.To(IntimatePhase.Build).Wait(2f), "S");
        Phase("the climax", new IntimateRun().Begin().To(IntimatePhase.Climax).Wait(2f), "");
        Phase("afterwards, before Again is ready", new IntimateRun().Begin().To(IntimatePhase.After).Wait(Climax.AgainAfter - 0.5f), "");
        Phase("afterwards, once it is", new IntimateRun().Begin().To(IntimatePhase.After).Wait(Climax.AgainAfter + 0.1f), "A");

        var again = new IntimateRun().Begin().To(IntimatePhase.After).Wait(Climax.AgainAfter + 0.1f).Press(Again);
        Phase("the ten seconds after Again", again.Wait(Climax.RestAfterAgain - 0.5f), "SF");
        Phase("after those", again.Wait(0.6f), "SFC");
    }

    private static void StagesAndTimes(T t)
    {
        foreach (var fps in new[] { 30f, 60f, 144f })
        {
            var frame = 1.5f / fps;
            var run = new IntimateRun { Fps = fps }.Begin();
            run.Press(ClimaxButton);
            var pressed = run.Micros;
            float Since() => (run.Micros - pressed) / 1_000_000f;

            var lead = run.View is { Stage: IntimateStage.BuildUp } && MathF.Abs(run.View.StageLength - (Climax.Lead + Climax.BuildFor)) < 1e-4f && run.View.StageTime < frame;
            run.Until(() => run.State.Now.Phase == IntimatePhase.Build);
            var build = Since();
            run.Wait(1f);
            var counting = MathF.Abs(run.View.StageTime - Since()) < 1e-3f && run.View.Stage == IntimateStage.BuildUp;
            run.Until(() => run.View.Stage == IntimateStage.Climax);
            var climax = Since();
            var inClimax = MathF.Abs(run.View.StageLength - Climax.ClimaxFor) < 1e-4f && run.View.StageTime < frame;
            run.Until(() => run.View.Stage == IntimateStage.After);
            var after = Since();
            var resting = MathF.Abs(run.View.StageLength - Climax.AgainAfter) < 1e-4f && MathF.Abs(run.View.AgainIn - Climax.AgainAfter) < frame && !run.View.MayAgain;
            run.Until(() => run.View.MayAgain);
            var ready = Since();
            t.Check($"mode, times at {fps:F0} fps: from the press the build-up is at {F(build)} s, the climax at {F(climax)}, afterwards at {F(after)}, Again at {F(ready)}",
                MathF.Abs(build - 0.6f) < frame && MathF.Abs(climax - 6.6f) < frame && MathF.Abs(after - (6.6f + Climax.ClimaxFor)) < frame && MathF.Abs(ready - (6.6f + Climax.ClimaxFor + 4f)) < frame
                && MathF.Abs(Climax.ClimaxFor - 7.01f) < 0.01f);
            t.Check($"mode, times at {fps:F0} fps: the menu's own times follow (one count from the press through the build-up, the climax's length, the wait for Again)", lead && counting && inClimax && resting && run.View.AgainIn == 0f);

            run.Press(Again);
            var againAt = run.Micros;
            var dim = run.View is { Stage: IntimateStage.Going, MayClimax: false } && MathF.Abs(run.View.ClimaxIn - Climax.RestAfterAgain) < frame;
            run.Until(() => run.View.MayClimax);
            var rest = (run.Micros - againAt) / 1_000_000f;
            t.Check($"mode, times at {fps:F0} fps: Climax is dim for {F(rest)} s after Again", dim && MathF.Abs(rest - 10f) < frame && run.View.ClimaxIn == 0f);
        }

        // After Again the pace is the one picked before, and the speed is back there within a few seconds.
        var picked = new IntimateRun().Begin().Press(Slower).Wait(2f);
        var before = picked.State.Speed;
        picked.To(IntimatePhase.After).Wait(Climax.AgainAfter + 0.1f);
        var slow = picked.State.Speed;
        picked.Press(Again).Wait(4f);
        t.Check($"mode, times: afterwards it is slow (x{F(slow)}), and after Again back at the pace picked (x{F(picked.State.Speed)}, \"{picked.View.PaceLabel}\")",
            MathF.Abs(before - 0.75f) < 0.01f && MathF.Abs(slow - Climax.AfterSpeed) < 0.02f && MathF.Abs(picked.State.Speed - 0.75f) < 0.01f && picked.View is { Pace: 2, PaceLabel: "Easy" });
    }

    private static void HeldBack(T t)
    {
        var run = new IntimateRun().Begin().To(IntimatePhase.Build).Wait(3f);
        var fast = run.State.Speed;
        run.Press(Slower);
        t.Check($"mode, held back: Slower during the build-up calls the climax off and goes on one step slower (speed was x{F(fast)})",
            fast > 1.2f && run.State.Flow is { HasClimax: false, Step: 2 } && run.View is { Stage: IntimateStage.Going, Pace: 2, PaceLabel: "Easy", LastBy: IntimateBy.You, LastMove: IntimateMove.HeldBack });
        t.Check("mode, held back: Climax can be pressed again at once", run.View is { MayClimax: true, ClimaxIn: 0f });
        run.Wait(2.5f);
        t.Check($"mode, held back: the speed settles at the slower pace (x{F(run.State.Speed)})", MathF.Abs(run.State.Speed - 0.75f) < 0.01f);

        // No pulse ever came: the bodies showed the build-up only, and show nothing of it a moment later.
        var body = run.State.BodyOf(own: true);
        t.Check("mode, held back: nothing of the climax stays on the bodies", body is { PulseNumber: 0, PulseStrength: 0f, Level: 0f, Face: 0f });

        var early = new IntimateRun().Begin().Press(ClimaxButton).Wait(0.2f).Press(Slower);
        t.Check("mode, held back: also in the moment before the build-up begins", early.State.Flow is { HasClimax: false, Step: 2 } && early.View.Stage == IntimateStage.Going);

        var slowest = new IntimateRun().Begin();
        for (var k = 0; k < 3; k++)
            slowest.Press(Slower);
        slowest.To(IntimatePhase.Build).Wait(1f).Press(Slower);
        t.Check("mode, held back: at the slowest pace it holds back too, and stays the slowest", slowest.State.Flow is { HasClimax: false, Step: 0 } && slowest.View is { Stage: IntimateStage.Going, PaceLabel: "Slowest", LastMove: IntimateMove.HeldBack });

        var late = new IntimateRun().Begin().To(IntimatePhase.Climax).Wait(0.1f).Press(Slower);
        t.Check("mode, held back: once the climax has begun there is no way back", late.State.Flow.HasClimax && late.View.Stage == IntimateStage.Climax && late.Reached.SequenceEqual([ClimaxButton]));
    }

    private static void Partner(T t)
    {
        var run = new IntimateRun().Begin();
        t.Check("mode, partner: a pair who has it too: the same pace on both screens", run.View.InStep && run.State.InStep(run.Micros));

        var took = run.PartnerPress(Slower);
        t.Check("mode, partner: they slow down, and this screen follows and says who", took && run.State.Flow is { Step: 2, Rev: 1 } && run.View is { Pace: 2, LastBy: IntimateBy.Them, LastMove: IntimateMove.Slower } && run.Reached.Count == 0);
        run.Wait(0.5f);
        took = run.PartnerPress(Faster);
        t.Check("mode, partner: they speed up", took && run.View is { Pace: 3, LastBy: IntimateBy.Them, LastMove: IntimateMove.Faster });

        run.Wait(0.5f);
        took = run.PartnerPress(ClimaxButton);
        t.Check("mode, partner: they press Climax: the build-up begins here too, theirs to time", took && run.State.Flow is { HasClimax: true, ClimaxIsMine: false } && run.View is { Stage: IntimateStage.BuildUp, LastBy: IntimateBy.Them, LastMove: IntimateMove.Climax });

        run.Wait(2f);
        took = run.PartnerPress(Slower);
        t.Check("mode, partner: they hold back: no climax here either, one step slower", took && run.State.Flow is { HasClimax: false, Step: 2 } && run.View is { Stage: IntimateStage.Going, LastBy: IntimateBy.Them, LastMove: IntimateMove.HeldBack, MayClimax: true });

        run.Press(ClimaxButton);
        run.Until(() => run.View.MayAgain, 30f);
        took = run.PartnerPress(Again);
        t.Check("mode, partner: they press Again: it goes on here, and Climax rests here as well", took && run.View is { Stage: IntimateStage.Going, LastBy: IntimateBy.Them, LastMove: IntimateMove.Again, MayClimax: false } && run.View.ClimaxIn > 9f);

        // A partner who goes quiet (their plugin off, or out of the mailbox's reach): this screen says so after a moment.
        run.Paired = false;
        var quiet = run.Until(() => !run.View.InStep, 10f);
        t.Check($"mode, partner: {F(quiet)} s after they last said so it reads \"Only on your screen\", and goes on", MathF.Abs(quiet - IntimateState.InStepFor) < 0.05f && run.State.Active);

        // Somebody who never says anything: a companion, or a partner on an older Entwine.
        var alone = new IntimateRun { Paired = false }.Begin().Wait(1f);
        t.Check("mode, partner: a partner who says nothing: only on this screen", alone.View is { Active: true, InStep: false });
        alone.To(IntimatePhase.Climax).Wait(1f);
        var theirs = alone.State.BodyOf(own: false);
        t.Check("mode, partner: ...and their body shows the climax here all the same", theirs.Level > 0.9f && theirs.Face > 0.5f && !theirs.Gives);

        // A partner who says "left": no longer in step, and what they say of the flow is not taken.
        var left = new IntimateRun().Begin();
        left.Paired = false;
        var changed = left.State.Hear(IntimateWire.Says.Left, new IntimateShared(9, 0, false, 0), left.Micros, true, left.Micros);
        t.Check("mode, partner: one who left is not followed", !changed && left.State.Flow is { Step: 3, Rev: 0 } && !left.State.InStep(left.Micros));

        // What a partner says never begins it.
        var off = new IntimateRun { In = false };
        off.Wait(0.5f);
        changed = off.State.Hear(IntimateWire.Says.On, new IntimateShared(3, 1, true, 500, true), off.Micros, true, off.Micros);
        off.Wait(0.5f);
        t.Check("mode, partner: what a partner says never begins it", !changed && !off.State.Active && !off.View.Active && off.State.Flow.Rev == 0);
    }

    /// <summary>
    /// Two screens, one a moment behind the other: the trip through the mailbox, which no clock can tell. The one
    /// behind holds back in the last of its build-up, when on the one ahead the climax has just begun. Both are to
    /// end up the same: no climax, one step slower, Climax to be pressed again at once, and the bodies ebbing.
    /// </summary>
    private static void LateHoldBack(T t)
    {
        foreach (var (trip, before) in new[] { (0.15f, 0.1f), (0.3f, 0.1f), (0.3f, 0.02f), (0.6f, 0.4f) })
        {
            // Both begin in the same frame, so their clocks read the same from here on.
            var ahead = new IntimateRun { Paired = false }.Begin();
            var behind = new IntimateRun { Paired = false, Gives = false }.Begin();
            void Both(float seconds)
            {
                ahead.Wait(seconds);
                behind.Wait(seconds);
            }

            void Hears(IntimateRun who, IntimateShared said)
            {
                // The mailbox says the record is new: what the trip took is not known.
                lock (who.Gate)
                {
                    who.State.Hear(IntimateWire.Says.On, said, who.Micros, ReferenceEquals(who, behind), who.Micros);
                    who.Fill();
                }
            }

            ahead.Press(ClimaxButton);
            var said = ahead.State.Share(ahead.Micros);
            Both(trip);
            Hears(behind, said);

            // The one behind presses Slower this long before its own build-up is over: by then the climax has begun
            // on the one ahead.
            Both(Climax.Lead + Climax.BuildFor - before);
            var builds = behind.View.Stage == IntimateStage.BuildUp && behind.View.MaySlower;
            behind.Press(Slower);
            said = behind.State.Share(behind.Micros);
            Both(trip);
            var was = ahead.State.BodyOf(own: true);
            var heardIn = ahead.State.Times(ahead.Micros).StageTime;
            var inClimax = ahead.State.Now.Phase == IntimatePhase.Climax && heardIn > 0f;
            Hears(ahead, said);

            var at = $"mode, held back late (the partner's screen {trip * 1000f:F0} ms behind, Slower {before * 1000f:F0} ms before its build-up ends";
            t.Check($"{at}; here the climax is {F(heardIn)} s in when it is heard): held back here too, one step slower, and Climax can be pressed at once on both",
                builds && inClimax && was.Level > 0.5f
                && ahead.State.Flow is { HasClimax: false, Step: 2 } && behind.State.Flow is { HasClimax: false, Step: 2 } && ahead.State.Flow.Rev == behind.State.Flow.Rev
                && ahead.View is { Stage: IntimateStage.Going, LastBy: IntimateBy.Them, LastMove: IntimateMove.HeldBack, MayClimax: true, ClimaxIn: 0f }
                && behind.View is { Stage: IntimateStage.Going, LastBy: IntimateBy.You, LastMove: IntimateMove.HeldBack, MayClimax: true, ClimaxIn: 0f });

            // The bodies on the screen ahead: what had come of the climax ebbs away. Nothing goes faster than the
            // climax itself comes in (the hips press in within half a second: 3 of the whole a second at the most);
            // gone in one frame would be 39 or more.
            var (steepest, last) = (0f, ahead.State.BodyOf(own: true));
            var (beatSteepest, tauOff, played, otherPulse) = (0f, 0f, 0, false);
            var frames = (int)MathF.Ceiling((IntimateState.EbbFor + 0.1f) * ahead.Fps);
            for (var k = 0; k < frames; k++)
            {
                Both(1f / ahead.Fps);
                var now = ahead.State.BodyOf(own: true);
                steepest = MathF.Max(steepest, MathF.Max(MathF.Abs(now.Level - last.Level), MathF.Max(MathF.Abs(now.Face - last.Face), MathF.Abs(now.Press - last.Press))) * ahead.Fps);

                // The pulse that was going on plays out: the swelling goes on along the plug frame by frame, what
                // the body does with it comes down as it does in any pulse, and no other pulse comes.
                beatSteepest = MathF.Max(beatSteepest, MathF.Abs(now.Beat - last.Beat) * ahead.Fps);
                if (now.PulseNumber != 0 && now.PulseNumber == last.PulseNumber)
                {
                    tauOff = MathF.Max(tauOff, MathF.Abs(now.PulseTau - last.PulseTau - 1f / ahead.Fps));
                    played++;
                }
                else if (now.PulseNumber != 0)
                {
                    otherPulse = true;
                }

                last = now;
            }

            var theirs = ahead.State.BodyOf(own: false);
            t.Check($"{at}): the bodies here ebb from where they were (level {F(was.Level)}, face {F(was.Face)}) in {F(IntimateState.EbbFor)} s, at most {F(steepest)} of the whole a second, and nothing stays",
                last is { Level: 0f, Face: 0f, Press: 0f, PulseNumber: 0, PulseStrength: 0f, Breath: 0f } && theirs is { Level: 0f, Face: 0f, PulseNumber: 0 } && steepest > 0.2f && steepest < 3.2f);
            t.Check($"{at}): {(was.PulseNumber > 0 ? $"the pulse that was on ({was.PulseNumber}, {F(was.PulseTau)} s in) plays out over {played} frames" : "no pulse had come")}, no other comes, and what the body does with it never goes faster than in a pulse ({F(beatSteepest)} a second)",
                !otherPulse && tauOff < 1e-4f && beatSteepest < 7.6f && (was.PulseNumber == 0 || played > 0.2f * ahead.Fps));

            // And Climax pressed again at once on the screen behind is a climax on both.
            behind.Press(ClimaxButton);
            said = behind.State.Share(behind.Micros);
            Both(trip);
            Hears(ahead, said);
            Both(Climax.Lead + Climax.BuildFor + 1f);
            t.Check($"{at}): Climax pressed again at once is a climax on both screens",
                ahead.State.Now.Phase == IntimatePhase.Climax && behind.State.Now.Phase == IntimatePhase.Climax && ahead.View.LastMove == IntimateMove.Climax);
        }
    }

    /// <summary>
    /// The partner changed the pace before they heard of the Climax pressed here, and their change came later: the
    /// climax is called off on both, and this screen says it as the change of pace it was, as the partner's own does.
    /// </summary>
    private static void Overridden(T t)
    {
        IntimateRun Pressed(params IntimateButton[] theirs)
        {
            var run = new IntimateRun { Paired = false }.Begin();
            run.Press(ClimaxButton);
            var partner = new IntimateFlow();
            partner.Merge(new IntimateShared(0, (byte)IntimatePace.Start, false, 0), run.Micros, true);
            foreach (var button in theirs)
                partner.Press(button, run.Micros);
            lock (run.Gate)
            {
                run.State.Hear(IntimateWire.Says.On, partner.Share(run.Micros), run.Micros, true, run.Micros);
                run.Fill();
            }

            return run;
        }

        // One press of theirs against the Climax here has the same number: the climax counts first, on both screens.
        var one = Pressed(Faster);
        var fasterSlower = Pressed(Faster, Slower);
        var faster = Pressed(Slower, Faster, Faster);
        var slower = Pressed(Faster, Slower, Slower);
        t.Check("mode, partner: one press of theirs against the Climax pressed here, not heard of yet: the climax counts", one.State.Flow.HasClimax && one.View is { LastBy: IntimateBy.You, LastMove: IntimateMove.Climax });
        t.Check($"mode, partner: they pressed Faster and then Slower before they heard of the Climax pressed here: no climax, and it reads \"{fasterSlower.View.LastMove}\" as their screen does, not held back",
            !fasterSlower.State.Flow.HasClimax && fasterSlower.View is { LastBy: IntimateBy.Them, LastMove: IntimateMove.Slower, Pace: 3 });
        t.Check($"mode, partner: ...a step faster in the end: \"{faster.View.LastMove}\"", !faster.State.Flow.HasClimax && faster.View is { LastBy: IntimateBy.Them, LastMove: IntimateMove.Faster, Pace: 4 });
        t.Check($"mode, partner: ...a step slower in the end is what holding back does: \"{slower.View.LastMove}\"", !slower.State.Flow.HasClimax && slower.View is { LastBy: IntimateBy.Them, LastMove: IntimateMove.HeldBack, Pace: 2 });
    }

    /// <summary>
    /// The partner pressed Climax, and a later word of theirs says it began a moment earlier than first heard: the
    /// climax as the bodies show it catches up, a little faster than the clock, and never jumps; at 30, 60 and 144
    /// frames a second the same.
    /// </summary>
    private static void Retimed(T t)
    {
        foreach (var earlier in new[] { 40, 100, 300, 1500 })
        {
            var notes = new List<string>();
            var good = true;
            foreach (var fps in new[] { 30f, 60f, 144f })
            {
                var run = new IntimateRun { Paired = false, Fps = fps }.Begin();
                var partner = new IntimateFlow();
                partner.Merge(run.State.Share(run.Micros), run.Micros, true);
                partner.Press(ClimaxButton, run.Micros);
                lock (run.Gate)
                    run.State.Hear(IntimateWire.Says.On, partner.Share(run.Micros), run.Micros, true, run.Micros);

                // A quarter of a second into the first pulse, the same word heard again, this much earlier.
                run.Wait(Climax.Lead + Climax.BuildFor + Climax.PulseAt[0] + 0.25f);
                var said = partner.Share(run.Micros) with { ClimaxIn = (int)((run.State.Flow.ClimaxAt - run.Micros) / 1000) - earlier };
                var before = run.State.Now.Climax;
                lock (run.Gate)
                    run.State.Hear(IntimateWire.Says.On, said, run.Micros, true, run.Micros);

                // From here the shown climax goes on at most half as fast again as the clock (twice as fast while
                // over a second out), and is where the word says within a second or two.
                var (most, least, last, caught) = (0f, float.MaxValue, before, float.NaN);
                var frames = (int)(3.5f * fps);
                for (var k = 0; k < frames; k++)
                {
                    run.Frame();
                    var now = run.State.Now.Climax;
                    if (now.Pulse >= 0 && now.Pulse == last.Pulse)
                    {
                        var step = (now.PulseTau - last.PulseTau) * fps;
                        (most, least) = (MathF.Max(most, step), MathF.Min(least, step));
                    }

                    if (float.IsNaN(caught) && run.State.Flow.ShownAt == run.State.Flow.ClimaxAt)
                        caught = (k + 1) / fps;
                    last = now;
                }

                var bound = earlier > 1000 ? 1f + 2f * IntimateFlow.CatchUp : 1f + IntimateFlow.CatchUp;
                good &= most <= bound + 0.01f && least >= 0.99f && caught <= earlier / 1000f / IntimateFlow.CatchUp + 0.05f
                        && run.State.Now.Phase == IntimatePhase.Climax && run.State.Times(run.Micros).Phase == IntimatePhase.Climax;
                notes.Add($"{fps:F0} fps x{F(most)} at most, caught up after {F(caught)} s");
            }

            t.Check($"mode, the same climax heard {earlier} ms earlier in the middle of a pulse: the bodies catch up, never jump ({string.Join("; ", notes)})", good);
        }
    }

    /// <summary> A newer climax heard in the middle of a pulse of the one before (the partner held back and pressed again): the pulse that was on plays out, the one before ebbs, the new one begins. </summary>
    private static void Replaced(T t)
    {
        foreach (var fps in new[] { 30f, 60f, 144f })
        {
            var run = new IntimateRun { Paired = false, Fps = fps }.Begin().To(IntimatePhase.Climax);
            run.Wait(Climax.PulseAt[0] + 0.25f);
            var was = run.State.BodyOf(own: true);
            var flow = run.State.Flow;
            lock (run.Gate)
                run.State.Hear(IntimateWire.Says.On, new IntimateShared((ushort)(flow.Rev + 2), (byte)(flow.Step - 1), true, 500, true), run.Micros, true, run.Micros);

            var (steepest, beat, last, played, other) = (0f, 0f, was, 0, false);
            for (var k = 0; k < (int)(1.6f * fps); k++)
            {
                run.Frame();
                var now = run.State.BodyOf(own: true);
                steepest = MathF.Max(steepest, MathF.Max(MathF.Abs(now.Level - last.Level), MathF.Max(MathF.Abs(now.Face - last.Face), MathF.Abs(now.Press - last.Press))) * fps);
                beat = MathF.Max(beat, MathF.Abs(now.Beat - last.Beat) * fps);
                if (now.PulseNumber == was.PulseNumber && now.PulseNumber == last.PulseNumber && now.PulseNumber > 0)
                    played++;
                else if (now.PulseNumber > 0 && now.PulseNumber != last.PulseNumber)
                    other = true;
                last = now;
            }

            t.Check($"mode, a newer climax heard in the middle of pulse {was.PulseNumber} at {fps:F0} fps: that pulse plays out ({played} frames), no other comes yet, nothing drops faster than {F(steepest)} of the whole a second (beat {F(beat)}), and the new climax is on",
                played > 0.2f * fps && !other && steepest < IntimateState.DropMost + 0.01f && beat < 7.6f && run.State.Flow.HasClimax && run.State.Now.Phase == IntimatePhase.Build);
        }
    }

    /// <summary>
    /// Held back late in a build-up, Climax pressed again at once and held back again while the first still ebbs: the
    /// second does not take away what is left of the first in one frame. Nothing goes down faster than
    /// <see cref="IntimateState.DropMost"/> a second, at 30, 60 and 144 frames a second.
    /// </summary>
    private static void HeldBackTwice(T t)
    {
        foreach (var fps in new[] { 30f, 60f, 144f })
        {
            var run = new IntimateRun { Fps = fps }.Begin();
            run.Press(ClimaxButton).Wait(Climax.Lead + 4f);
            var built = run.State.BodyOf(own: true).Level;
            run.Press(Slower).Press(ClimaxButton).Wait(0.3f);
            var (steepest, last) = (0f, run.State.BodyOf(own: true));
            run.Press(Slower);
            for (var k = 0; k < (int)(2f * fps); k++)
            {
                run.Frame();
                var now = run.State.BodyOf(own: true);
                steepest = MathF.Max(steepest, MathF.Max(last.Level - now.Level, MathF.Max(last.Face - now.Face, last.Press - now.Press)) * fps);
                last = now;
            }

            t.Check($"mode, held back twice at {fps:F0} fps: what the first build-up had brought (level {F(built)}) ebbs on through the second, never faster than {F(steepest)} of the whole a second, and nothing stays",
                built > 0.3f && steepest <= IntimateState.DropMost + 0.01f && last is { Level: 0f, Face: 0f, Press: 0f } && !run.State.Flow.HasClimax);
        }
    }

    /// <summary> After a climax that nobody calls Again on, a toy has its own pattern for ten seconds and then goes by what is felt again, however long the two rest. </summary>
    private static void ToyHandsBack(T t)
    {
        var run = new IntimateRun().Begin().To(IntimatePhase.After);
        run.Wait(Climax.ToyAfter - 0.5f);
        var glowing = run.State.Toy;
        run.Wait(0.6f);
        var back = run.State.Toy;
        run.Wait(60f);
        t.Check($"mode, toys: after a climax a toy has the pattern for {Climax.ToyAfter:F0} s ({F(glowing)} at the end of it), then goes by what is felt (pattern {F(back)}, a minute later {F(run.State.Toy)}), resting all the while",
            glowing is >= 0f and < 0.02f && back < 0f && run.State.Toy < 0f && run.State.Now.Phase == IntimatePhase.After && run.State.Active);
    }

    private static void OffIsOff(T t)
    {
        var run = new IntimateRun { In = false };
        run.Wait(1f);
        foreach (var button in Buttons)
            run.Press(button);
        t.Check("mode, off: no menu, no live button, and a press does nothing", !run.View.Active && Live(run.View).Length == 0 && run.Reached.Count == 0 && run.State.Flow.Rev == 0 && run.State.Speed == 1f && run.State.Toy < 0f);
        t.Check("mode, off: nothing for the bodies", !run.State.BodyOf(own: true).Shows && !run.State.BodyOf(own: false).Shows && run.State.Shown == 0f && run.State.ShownPartner == null);

        // Never allowed (adult content off, or the switch): a plug in for as long as it likes begins nothing.
        var never = new IntimateRun { Allowed = false };
        never.Wait(10f);
        t.Check("mode, off: not allowed, it never begins", !never.State.Active && !never.View.Active && never.State.Shown == 0f && !never.State.Dirty);

        // Ended in the middle of a climax by a switch: off at once, faded out within its 0.6 s, speed back at 1.
        var cut = new IntimateRun().Begin().To(IntimatePhase.Climax).Wait(1f);
        cut.Allowed = false;
        cut.Frame();
        var atOnce = !cut.State.Active && !cut.View.Active && Live(cut.View).Length == 0 && cut.State.Toy < 0f;
        cut.Wait(IntimateState.FadeFor);
        var left = cut.State.Shown;
        var faded = IntimateState.FadeFor + cut.Until(() => cut.State.Shown == 0f, 3f);
        t.Check($"mode, off: a switch going off ends it within the frame; {F(IntimateState.FadeFor)} s later {left * 100f:F0} % of it shows, and nothing at all after {F(faded)} s",
            atOnce && left < 0.06f && faded < 1.5f && cut.State.Speed == 1f && !cut.State.BodyOf(own: true).Shows && cut.State.ShownPartner == null);
    }

    // ---- what the engine saw, and what the bodies get ----

    private static void Seen(T t)
    {
        var own = new Member(CharacterSetup.CreateDefault("Brio"), "Brio");
        var other = new Member(CharacterSetup.CreateDefault("Aria"), "Aria");
        var third = new Member(CharacterSetup.CreateDefault("Cleo"), "Cleo");
        var link = new IntimateLink(true, other, false, 0.08f, 0.5f, null);
        var state = new IntimateState();
        var away = new HashSet<Member>();
        var looping = new HashSet<Member>();
        IntimateSeen See(Member? who, in IntimateLink with, bool switches = true) => IntimateBridge.See(state, who, with, body => !away.Contains(body), looping.Contains, switches);

        var seen = See(own, link);
        t.Check("mode, seen: a plug in with somebody drawn, all switches on", seen is { In: true, PartnerHere: true, Loop: false, Allowed: true } && ReferenceEquals(seen.Partner, other));
        t.Check("mode, seen: a switch off: not allowed", !See(own, link, switches: false).Allowed);
        t.Check("mode, seen: the user's own character not in the scene: nothing is in, nothing allowed", See(null, link) is { In: false, Partner: null, Allowed: false });

        looping.Add(other);
        t.Check("mode, seen: a loop of either of the two counts", See(own, link).Loop);
        looping.Clear();
        looping.Add(third);
        t.Check("mode, seen: ...and nobody else's", !See(own, link).Loop);

        own.NoAdult = true;
        t.Check("mode, seen: a body that takes no part in adult content, the user's own: not allowed", !See(own, link).Allowed);
        (own.NoAdult, other.NoAdult) = (false, true);
        t.Check("mode, seen: ...or the partner's", !See(own, link).Allowed);

        // Such a body never begins it, however long a plug is said to be in.
        long micros = 0;
        for (var k = 0; k < 600; k++)
        {
            micros += 16_667;
            state.Step(See(own, link), link.Gives, micros, 1f / 60f);
        }

        t.Check("mode, seen: with such a body it never begins", !state.Active && state.Shown == 0f);

        // Once it is on, "the partner is drawn" is about who it is on with, whoever else a plug may be in with.
        other.NoAdult = false;
        for (var k = 0; k < 120; k++)
        {
            micros += 16_667;
            state.Step(See(own, link), link.Gives, micros, 1f / 60f);
        }

        away.Add(other);
        var elsewhere = See(own, new IntimateLink(true, third, false, 0.08f, 0.5f, null));
        t.Check("mode, seen: while it is on, whether the partner is drawn is about the one it is on with", state.Active && ReferenceEquals(state.Partner, other) && !elsewhere.PartnerHere && ReferenceEquals(elsewhere.Partner, third));
    }

    private static void Bodies(T t)
    {
        var own = new Member(CharacterSetup.CreateDefault("Brio"), "Brio");
        var other = new Member(CharacterSetup.CreateDefault("Aria"), "Aria");
        var third = new Member(CharacterSetup.CreateDefault("Cleo"), "Cleo");
        Member[] all = [own, other, third];
        var run = new IntimateRun { Partner = other, Gives = false, Paired = false };

        run.Wait(0.5f);
        IntimateBridge.Bodies(run.State, all, own);
        t.Check("mode, bodies: before it begins nobody is handed anything", all.All(m => m.Climax.Equals(default(ClimaxBody))));

        run.Begin().To(IntimatePhase.Climax).Wait(0.6f);
        IntimateBridge.Bodies(run.State, all, own);
        t.Check($"mode, bodies: in the climax the two show it (level {F(own.Climax.Level)}, pulse {own.Climax.PulseNumber}), each in its part, and a third body nothing",
            own.Climax is { Level: > 0.9f, PulseNumber: 1, Gives: false } && other.Climax is { Level: > 0.9f, PulseNumber: 1, Gives: true } && own.Climax.Face > 0.5f && third.Climax.Equals(default(ClimaxBody)));

        other.Setup.Climax = false;
        own.Setup.ClimaxFace = false;
        IntimateBridge.Bodies(run.State, all, own);
        t.Check("mode, bodies: a body whose setup takes no part in the climax keeps only what the pace does", other.Climax is { Level: 0f, PulseStrength: 0f, Beat: 0f, Face: 0f, Breath: 0f, Gives: true } && !other.Climax.Shows && other.Climax.Rate > 0f);
        t.Check("mode, bodies: one without the climax's face shows the rest", own.Climax is { Face: 0f, Level: > 0.9f, PulseNumber: 1 });
        (other.Setup.Climax, own.Setup.ClimaxFace) = (true, true);

        // It ends: the two still show it while it fades, on the partner it was on with; then nobody shows anything.
        run.Allowed = false;
        run.Wait(0.2f);
        IntimateBridge.Bodies(run.State, all, own);
        var fading = !run.State.Active && run.State.Shown is > 0f and < 1f && ReferenceEquals(run.State.ShownPartner, other) && other.Climax.Level > 0f && other.Climax.Level < 0.9f;
        run.Wait(1.5f);
        IntimateBridge.Bodies(run.State, all, own);
        t.Check("mode, bodies: as it ends the two fade together, and then every body is as it was", fading && all.All(m => m.Climax.Equals(default(ClimaxBody))));
    }

    // ---- when it begins and ends ----

    private static void StartAndEnd(T t, float fps)
    {
        var frame = 1.5f / fps;
        var at = $"mode, start and end at {fps:F0} fps";
        IntimateRun Fresh(bool loop = false) => new() { Fps = fps, In = false, Loop = loop };
        IntimateRun On(bool loop = false)
        {
            var made = Fresh(loop);
            made.In = true;
            made.Until(() => made.State.Active, 5f);
            return made;
        }

        // Begins 1.2 s after going in.
        var run = Fresh();
        run.Wait(0.5f);
        run.In = true;
        var began = run.Until(() => run.State.Active, 5f);
        t.Check($"{at}: on {F(began)} s after in", MathF.Abs(began - IntimateWatch.StartAfter) < frame && run.View.Active && ReferenceEquals(run.State.Partner, run.Partner));

        // Out for under 0.6 s in between does not start the count over; out for longer does.
        var gap = Fresh();
        gap.In = true;
        gap.Wait(0.8f);
        gap.In = false;
        gap.Wait(0.5f);
        var stillOff = !gap.State.Active;
        gap.In = true;
        var more = gap.Until(() => gap.State.Active, 5f);
        var longGap = Fresh();
        longGap.In = true;
        longGap.Wait(0.8f);
        longGap.In = false;
        longGap.Wait(0.75f);
        longGap.In = true;
        var over = longGap.Until(() => longGap.State.Active, 5f);
        t.Check($"{at}: out for 0.5 s does not start the count over ({F(more)} s more), out for 0.75 s does ({F(over)} s)", stillOff && MathF.Abs(more - 0.4f) < 2f * frame && MathF.Abs(over - IntimateWatch.StartAfter) < frame);

        // A brush now and then never begins it.
        var brush = Fresh();
        var brushed = false;
        for (var k = 0; k < 10; k++)
        {
            brush.In = true;
            brush.Wait(0.5f);
            brush.In = false;
            brush.Wait(1.5f);
            brushed |= brush.State.Active;
        }

        t.Check($"{at}: half a second in every two seconds never begins it", !brushed);

        // Ends 6 s after out; 2.5 s when the loop the two played is over; not sooner while it still plays.
        var plain = On();
        plain.In = false;
        var ended = plain.Until(() => !plain.State.Active);
        t.Check($"{at}: off {F(ended)} s after out ({plain.State.Watch.Why})", MathF.Abs(ended - IntimateWatch.EndAfter) < frame && plain.State.Watch.Why == "out for a while" && !plain.View.Active);

        var looped = On(loop: true);
        looped.Wait(1f);
        (looped.In, looped.Loop) = (false, false);
        ended = looped.Until(() => !looped.State.Active);
        var playing = On(loop: true);
        playing.In = false;
        var whilePlaying = playing.Until(() => !playing.State.Active);
        t.Check($"{at}: off {F(ended)} s after out when the loop is over ({looped.State.Watch.Why}), {F(whilePlaying)} s while it still plays",
            MathF.Abs(ended - IntimateWatch.EndAfterLoop) < frame && looped.State.Watch.Why == "the emote is over" && MathF.Abs(whilePlaying - IntimateWatch.EndAfter) < frame);

        // Back in before that: it goes on, and the count starts over.
        var back = On();
        back.In = false;
        back.Wait(5f);
        back.In = true;
        back.Wait(1f);
        back.In = false;
        back.Wait(5f);
        t.Check($"{at}: back in within the six seconds, it goes on", back.State.Active);

        // Never during the build-up or the climax; 15 s after out once the climax is over.
        var climax = On();
        climax.Press(ClimaxButton);
        climax.In = false;
        var through = true;
        climax.Until(() =>
        {
            through &= climax.State.Active;
            return climax.State.Now.Phase == IntimatePhase.After;
        }, 30f);
        ended = climax.Until(() => !climax.State.Active);
        t.Check($"{at}: out during the build-up and the climax, it stays on; off {F(ended)} s after the climax ({climax.State.Watch.Why})",
            through && MathF.Abs(ended - IntimateWatch.EndAfterClimax) < frame && climax.State.Watch.Why == "out for a while after the climax");

        // The partner not drawn: a redraw of 0.45 s is nothing, gone for 3 s ends it.
        var redraw = On();
        (redraw.In, redraw.Here) = (false, false);
        redraw.Wait(0.45f);
        (redraw.In, redraw.Here) = (true, true);
        redraw.Wait(8f);
        var gone = On();
        (gone.In, gone.Here) = (false, false);
        ended = gone.Until(() => !gone.State.Active);
        t.Check($"{at}: a partner not drawn for 0.45 s is still the partner; gone, it is off after {F(ended)} s ({gone.State.Watch.Why})",
            redraw.State.Active && MathF.Abs(ended - IntimateWatch.GoneAfter) < frame && gone.State.Watch.Why == "the partner is gone");

        // Adult content or the switch off: at once.
        var off = On();
        off.Allowed = false;
        off.Frame();
        var stays = !off.State.Active;
        off.Wait(3f);
        stays &= !off.State.Active;
        off.Allowed = true;
        var again = off.Until(() => off.State.Active, 5f);
        t.Check($"{at}: adult content or the switch off ends it within one frame; back on, it begins again after {F(again)} s", stays && MathF.Abs(again - IntimateWatch.StartAfter) < frame);

        // Leaving: off at once, and with the plug still in it stays off; out for three seconds and in again begins it anew.
        var left = On();
        left.State.Leave();
        left.Frame();
        var offNow = !left.State.Active && left.State.Says == IntimateWire.Says.Left;
        left.Wait(8f);
        var staysOff = !left.State.Active;
        left.In = false;
        left.Wait(IntimateWatch.LeftFor + 0.2f);
        left.In = true;
        again = left.Until(() => left.State.Active, 5f);
        var asked = On();
        asked.State.Leave();
        asked.Wait(2f);
        asked.State.Return();
        var returned = asked.Until(() => asked.State.Active, 5f);
        t.Check($"{at}: leaving ends it at once and it stays off with the plug in; out and in again it begins anew ({F(again)} s); asked back, after {F(returned)} s",
            offNow && staysOff && MathF.Abs(again - IntimateWatch.StartAfter) < frame && MathF.Abs(returned - IntimateWatch.StartAfter) < frame);

        // Each start begins at Normal again, whatever the pace was the time before.
        var twice = On();
        twice.Press(Slower).Press(Slower);
        twice.In = false;
        twice.Until(() => !twice.State.Active);
        twice.Wait(1f);
        twice.In = true;
        twice.Until(() => twice.State.Active, 5f);
        t.Check($"{at}: each time it begins at Normal, with nothing pressed", twice.View is { Pace: 3, PaceLabel: "Normal", LastMove: IntimateMove.None, Stage: IntimateStage.Going } && twice.State.Flow.Rev == 0);
    }
}
