using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Companions;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class AnimsPlayTests
{
    /// <summary> A made-up stroke: how deep it is at a moment of an animation that makes one every <paramref name="period"/> of its seconds, going in for <paramref name="inFor"/> of that. Least deep where
    /// a period begins. In metres. </summary>
    private static float DeepAt(double clock, double period = 0.8, double inFor = 0.5, float least = 0.02f, float most = 0.10f)
    {
        var part = clock / period - Math.Floor(clock / period);
        var share = part < inFor ? part / inFor : 1.0 - (part - inFor) / (1.0 - inFor);
        return least + (most - least) * (float)(0.5 - 0.5 * Math.Cos(Math.PI * share));
    }

    /// <summary> An animation's clock with the last thrust on it, as the layer steps the two (<see cref="AnimLayer"/>), and what was seen of it. </summary>
    private sealed class ThrustRun
    {
        public const float Dt = 1f / 60f;
        public readonly LastThrust Thrust = new();
        public Func<double, float> Deep = c => DeepAt(c);

        /// <summary> What the depth does by itself as time goes on, whatever the animation shows: a plug goes on settling. In metres, by the seconds gone. </summary>
        public Func<float, float>? Settles;
        public double Clock;
        public float Pace = 1f, Time;

        /// <summary> How long a frame of it takes, in seconds. </summary>
        public float Step = Dt;

        /// <summary> After how many of its seconds the animation is said to begin again as it was; 0 for never. </summary>
        public double Round;

        /// <summary> The most its pace changed from one frame to the next while the last thrust had the clock, taking it and letting it go included: in the animation's seconds a second, each second.
        /// Since it was last taken (<see cref="TakeJolt"/>): the way there, the climax and the letting go are each held to their own. </summary>
        public double Jolt;

        /// <summary> What <see cref="Climaxes"/> saw of it: on the way there, and in the climax. </summary>
        public double JoltComing, JoltHeld;
        private double paceBefore = double.NaN;
        private bool hadIt;

        /// <summary> How often its way in began; the furthest the clock went back and forward in a frame, in the animation's seconds; and the fastest the depth changed, in metres a second. </summary>
        public int WaysIn;
        public double Back, Forward;
        public float Fastest;

        /// <summary> How often it said that it landed, and how far into the climax that was; before one, less than nothing. </summary>
        public int Lands;
        public float LandedSince = float.NaN;

        public float Depth => Deep(Clock) + (Settles?.Invoke(Time) ?? 0f);

        public double TakeJolt()
        {
            var jolt = Jolt;
            Jolt = 0.0;
            return jolt;
        }

        /// <summary> A frame; true while the last thrust has the clock. </summary>
        public bool Frame(in StrokeCue cue, float dt = float.NaN)
        {
            if (float.IsNaN(dt))
                dt = Step;
            var (was, deep) = (Clock, Depth);
            var moment = Thrust.Step(Clock, deep, cue, Pace, dt, Round);
            Clock = moment ?? Clock + dt * Pace;
            Time += dt;
            // Where time stands still the animation does too: it goes on from rest.
            var pace = dt > 0f ? (Clock - was) / dt : 0.0;
            if (dt > 0f && !double.IsNaN(paceBefore) && (moment != null || hadIt))
                Jolt = Math.Max(Jolt, Math.Abs(pace - paceBefore) / dt);
            (paceBefore, hadIt) = (pace, moment != null);
            WaysIn += Thrust.WayInBegins ? 1 : 0;
            if (Thrust.Lands)
                (Lands, LandedSince) = (Lands + 1, cue.On ? cue.Since : -1f);
            if (moment != null && dt > 0f)
            {
                (Back, Forward) = (Math.Max(Back, was - Clock), Math.Max(Forward, Clock - was));
                Fastest = MathF.Max(Fastest, MathF.Abs(Depth - deep) / dt);
            }

            return moment != null;
        }

        /// <summary> Goes on as it is, with nothing coming, until it is at this part of a stroke of 0.8 s (0: least deep, 0.5: deepest) after at least so many seconds. </summary>
        public void Until(double part, float atLeast = 3f)
        {
            // Within a frame's way of that part, from either side of it.
            var within = Math.Max(0.02, 0.51 * Step * Pace / 0.8);
            for (var (t, frames) = (0f, 0); ; t += Step, frames++)
            {
                var off = Clock / 0.8 - part;
                off -= Math.Round(off);
                if (t >= atLeast && Math.Abs(off) <= within)
                    return;
                if (frames > 200000)
                    throw new InvalidOperationException("the made-up stroke never comes to that part of it");
                Frame(default);
            }
        }

        /// <summary> A climax from well before it to this long into it: how deep as it began and at which moment of the animation, and the least deep it was from a moment into it. </summary>
        public (float AtClimax, float Stays, double At) Climaxes(float into = 2f, bool pullOut = false)
        {
            var stays = float.MaxValue;
            for (var till = 4f; till > 0.5f * Step; till -= Step)
                Frame(new StrokeCue(true, till, PullOut: pullOut));
            JoltComing = TakeJolt();
            var (at, moment) = (Deep(Clock), Clock);
            for (var since = 0f; since < into; since += Step)
            {
                Frame(new StrokeCue(On: true, Since: since, PullOut: pullOut));
                if (since > 0.3f)
                    stays = MathF.Min(stays, Deep(Clock));
            }

            JoltHeld = TakeJolt();
            return (at, stays, moment);
        }
    }

    /// <summary> A movement of the hips that goes round, with sounds at these moments of it. </summary>
    private static BoneMotion Sounding(ClipBody body, float seconds, params float[] at)
    {
        var bones = Enumerable.Range(0, body.Names.Length).Where(i => body.Names[i] is not ("n_root" or "n_throw")).ToArray();
        var hips = body.IndexOf("n_hara");
        var file = ClipFile.Read(AnimsClipFiles.Pap(AnimsClipFiles.Havok(5, AnimsClipFiles.Interleaved(bones, seconds,
            (i, s) => bones[i] != hips ? body.Rest[bones[i]] : AnimsClipFiles.At(V(body.Rest[hips]) + new Vector3(0f, 0f, 0.05f * Sin(s / seconds)), Quaternion.Identity))), ("cbem_test", 0, 0)));
        var clip = file.Clips[0];
        clip.Sounds = [.. at.Select(a => new SoundCue(a, "sound/test/clap.scd", 0, false))];
        return BoneMotion.Make(clip, ClipTracks.Open(clip, body)!, body)!;
    }

    /// <summary> The last thrust of an animation toward a climax (<see cref="LastThrust"/>): a stroke of its own ends in deep just as the climax begins, with no going back first and no stop on the way; it is held
    /// there with each pulse, and goes on again; pulled out it comes to rest where it is least deep. And what a clock that is turned back does to an animation's sounds. </summary>
    private static void LastThrusts(T t)
    {
        const float Dt = ThrustRun.Dt;
        var (least, most) = (0.02f, 0.10f);
        // The fastest the depth changes while the made-up animation goes by itself, in metres a second.
        var own = Enumerable.Range(0, 480).Max(k => MathF.Abs(DeepAt((k + 1) / 600.0) - DeepAt(k / 600.0)) * 600f);

        // Nothing comes: it only watches, and the animation goes at its own pace.
        var run = new ThrustRun();
        var took = false;
        for (var s = 0f; s < 3f; s += Dt)
            took |= run.Frame(default);
        t.Check("last thrust: with no climax coming it leaves the animation alone, and knows its strokes after three of them", !took && run.Thrust is { Ready: true, On: false, Clears: 0f });

        // Staying in.
        var (began, till, first) = (-1f, 4f, 0.0);
        for (; till > 0.5f * Dt; till -= Dt)
        {
            var before = run.Clock;
            if (run.Frame(new StrokeCue(true, till)) && began < 0f)
                (began, first) = (till, run.Clock - before);
        }

        var (atClimax, coming) = (run.Depth, run.TakeJolt());
        t.Check($"last thrust: it takes the clock {began:F2} s before the climax, two strokes before at the soonest, and is deep just as it begins ({atClimax * 100f:F1} cm of {least * 100f:F0} to {most * 100f:F0})",
            began is > 0.7f and < 1.62f && atClimax > most - 0.003f);
        t.Check($"last thrust: on the way there it never goes back ({run.Back / Dt:F2} of time) and is nowhere faster than the animation by more than a fifth (the clock {run.Forward / Dt:F2} of time, the depth {run.Fastest:F2} m/s against {own:F2} by itself); its pace changes by {coming:F1} a second at the most",
            run.WaysIn == 1 && run.Back == 0.0 && run.Forward <= 1.2 * Dt && run.Fastest < 1.25f * own && coming < 6.0);

        var (stays, travels) = (float.MaxValue, 0.0);
        var pressed = new float[Climax.PulseAt.Length];
        for (var since = 0f; since < Climax.ClimaxFor; since += Dt)
        {
            var was = run.Clock;
            var has = run.Frame(new StrokeCue(On: true, Since: since));
            // Away from the pulses: what moves there is what goes on moving in a body that stays put.
            if (since > 0.3f && Climax.PulseAt.All(p => MathF.Abs(since - p) > 0.25f))
                travels += Math.Abs(run.Clock - was);
            took = has;
            if (since > 0.15f)
                stays = MathF.Min(stays, run.Depth);
            for (var k = 0; k < pressed.Length; k++)
            {
                if (MathF.Abs(since - Climax.PulseAt[k]) < 0.06f)
                    pressed[k] = MathF.Max(pressed[k], run.Depth);
            }
        }

        var pulses = run.TakeJolt();
        t.Check($"last thrust: through the climax it stays deep (never under {stays * 100f:F1} cm) and presses in with each of the {pressed.Length} pulses (the least {pressed.Min() * 100f:F2} cm), and between them it goes on moving a little ({travels * 1000.0:F0} ms of the animation gone there in all)",
            took && stays > most - 0.02f && stays < most - 0.005f && pressed.All(p => p > most - 0.002f) && travels > 0.03);
        t.Check($"last thrust: the frame it begins in is a step at the pace it went ({first / Dt:F2} of a frame's time), and it says once that it landed, in the frame the climax begins; the pulses are the quickest of it all (its pace changes by {pulses:F1} a second)",
            first > 0.8 * Dt && first < 1.1 * Dt && run is { Lands: 1, LandedSince: 0f } && pulses is > 6.0 and < 24.0);

        // Over: the animation goes on from there, slowly at first.
        var (letGo, firstStep, at) = (-1f, double.NaN, run.Clock);
        for (var s = 0f; s < 4.5f; s += Dt)
        {
            var has = run.Frame(default);
            if (double.IsNaN(firstStep))
                firstStep = run.Clock - at;
            if (!has && letGo < 0f)
                letGo = s;
        }

        var lets = run.TakeJolt();
        t.Check($"last thrust: after the climax the animation goes on by itself within {letGo:F2} s, from as fast as it went ({firstStep / Dt:F2} of its pace in the first frame) and with no jolt ({lets:F1} a second at the most)",
            letGo is > 0.5f and < 1.2f && Math.Abs(firstStep) < 0.2 * Dt && !run.Thrust.On && run.Thrust.Ready && lets < 3.0);

        // Pulled out: it comes to rest where it is least deep, the two are drawn apart by what is still in, and it does not stand still.
        var outs = new ThrustRun();
        outs.Until(0.5);
        var outsBack = 0.0;
        for (till = 2.4f; till > 0.5f * Dt; till -= Dt)
        {
            outs.Frame(new StrokeCue(true, till, PullOut: true));
            // Until it is there: from then on it sways.
            if (till > 0.25f)
                outsBack = outs.Back;
        }

        var (deepest, clears, outsComing) = (0f, 0f, outs.TakeJolt());
        var (clockLow, clockHigh) = (double.MaxValue, double.MinValue);
        for (var since = 0f; since < Climax.ClimaxFor + 2f; since += Dt)
        {
            outs.Frame(new StrokeCue(On: true, Since: since, PullOut: true));
            (deepest, clears) = (MathF.Max(deepest, outs.Depth), MathF.Max(clears, outs.Thrust.Clears));
            if (since > 0.5f)
                (clockLow, clockHigh) = (Math.Min(clockLow, outs.Clock), Math.Max(clockHigh, outs.Clock));
        }

        var outsHeld = outs.TakeJolt();
        t.Check($"last thrust: pulled out it comes to rest where it is least deep ({deepest * 100f:F1} cm at the most) without going back ({outsBack / Dt:F2}) or a jolt ({outsComing:F1} a second on the way, {outsHeld:F1} in the climax), what is still in is told ({clears * 100f:F1} cm), and it goes on moving ({(clockHigh - clockLow) * 1000.0:F0} ms of the animation)",
            outs.Thrust.On && outs is { WaysIn: 0, Lands: 0 } && deepest < least + 0.01f && outsBack == 0.0 && outsComing < 6.0 && outsHeld < 6.0 && clears is > 0.03f and < 0.05f && clockHigh - clockLow > 0.03);
        // What the plugin hands the engine for it (LastThrust.Draw): how far the hips of each would have to go for it to be out, back along the way in for the one who gives and
        // on along it for the one who takes, whichever way that goes. Who of the two draws, and that nobody sinks into the floor or the seat for it, is the engine's to say
        // (EnteringTests.DrawsBack: "seated, the way 15 degrees down", "down, seated").
        var (steep, flatWay) = (new Vector3(0f, -1f, 0f), new Vector3(0f, 0f, 1f));
        var (givesSteep, takesSteep) = (outs.Thrust.Draw(steep, gives: true), outs.Thrust.Draw(steep, gives: false));
        var (givesLevel, takesLevel) = (outs.Thrust.Draw(flatWay * 2f, gives: true), outs.Thrust.Draw(flatWay, gives: false));
        t.Check($"last thrust: pulled out, each of the two is told how far its hips would go for it to be out: the one who gives back along the way in ({givesLevel.Z * 100f:F1} cm on a level way, {givesSteep.Y * 100f:F1} up on a steep one), the one who takes on along it ({takesLevel.Z * 100f:F1} and {takesSteep.Y * 100f:F1}), by as much as is still in",
            outs.Thrust.Clears > 0.03f && MathF.Abs(givesLevel.Z + outs.Thrust.Clears) < 1e-5f && givesLevel.X == 0f && givesLevel.Y == 0f && MathF.Abs(takesLevel.Z - outs.Thrust.Clears) < 1e-5f
            && MathF.Abs(givesSteep.Y - outs.Thrust.Clears) < 1e-5f && MathF.Abs(takesSteep.Y + outs.Thrust.Clears) < 1e-5f);
        for (var s = 0f; s < 2.5f; s += Dt)
            outs.Frame(default);
        t.Check("last thrust: when the two go on, nobody is told to draw any more and the animation goes on", outs.Thrust is { On: false, Clears: 0f } && outs.Thrust.Draw(Vector3.UnitZ, true) == Vector3.Zero);

        // No stroke that is clear: nothing is done, whatever comes.
        var none = 0;
        // The slow one shows three of its deep ends before anything comes: so it is its slowness alone that makes it none.
        foreach (var deep in new Func<double, float>[] { _ => 0.05f, _ => float.NaN, c => DeepAt(c, least: 0.05f, most: 0.06f), c => DeepAt(c, period: 0.1), c => DeepAt(c, period: 8.3) })
        {
            var flat = new ThrustRun { Deep = deep };
            for (var s = 0f; s < 26f; s += Dt)
                flat.Frame(default);
            var any = false;
            for (till = 3f; till > 0.5f * Dt; till -= Dt)
                any |= flat.Frame(new StrokeCue(true, till));
            for (var since = 0f; since < 2f; since += Dt)
                any |= flat.Frame(new StrokeCue(On: true, Since: since));
            none += any || flat.Thrust.On ? 0 : 1;
        }

        t.Check($"last thrust: where no stroke is clear the animation plays as it is: nothing in, nothing that moves, strokes too small, too quick or too slow ({none} of 5)", none == 5);

        // Little time left, on the way in at a slow pace: straight on to that deep end, as a slower stroke.
        var late = new ThrustRun { Pace = 0.5f };
        late.Until(0.125, 6f);
        for (till = 1.1f; till > 0.5f * Dt; till -= Dt)
            late.Frame(new StrokeCue(true, till));
        t.Check($"last thrust: with little time left and a deep end near it goes straight on to that, slower (the clock {late.Forward / Dt:F2} of time at the most, never back) and is deep as the climax begins ({late.Depth * 100f:F1} cm)",
            late.Thrust.On && late.Back == 0.0 && late.Forward <= 0.55 * Dt && late.Depth > most - 0.003f && late.WaysIn == 1);

        // Little time left and no deep end in reach, but one just behind: back to that, softly.
        var behind = new ThrustRun { Pace = 0.5f };
        behind.Until(0.55, 6f);
        var (fromClock, wentBack) = (behind.Clock, 0.0);
        for (till = 0.7f; till > 0.5f * Dt; till -= Dt)
        {
            behind.Frame(new StrokeCue(true, till));
            wentBack = Math.Max(wentBack, fromClock - behind.Clock);
        }

        t.Check($"last thrust: with none in reach it goes back to the one it has just come from ({wentBack * 1000.0:F0} ms of the animation) with no jolt ({behind.Jolt:F1} a second), and is deep as the climax begins ({behind.Depth * 100f:F1} cm)",
            behind.Thrust.On && wentBack > 0.005 && behind.Depth > most - 0.003f && behind.Jolt < 8.0);

        // Long strokes, and a deep end too near to take all that time over: it is there sooner and waits, never quite still.
        var slow = new ThrustRun { Deep = c => DeepAt(c, period: 3.0) };
        while (slow.Clock < 11.3)
            slow.Frame(default);
        var (slowBegan, waited, waitLow, waitHigh) = (-1f, float.MaxValue, double.MaxValue, double.MinValue);
        for (till = 4f; till > 0.5f * Dt; till -= Dt)
        {
            if (slow.Frame(new StrokeCue(true, till)) && slowBegan < 0f)
                slowBegan = till;
            if (till < 1.3f)
                (waited, waitLow, waitHigh) = (MathF.Min(waited, slow.Depth), Math.Min(waitLow, slow.Clock), Math.Max(waitHigh, slow.Clock));
        }

        slow.Frame(new StrokeCue(On: true, Since: 0f));
        t.Check($"last thrust: with long strokes and a deep end near it takes the clock {slowBegan:F2} s before, is there sooner and stays deep until the climax ({waited * 100f:F1} cm at the least from 1.3 s before), never quite still ({(waitHigh - waitLow) * 1000.0:F0} ms of the animation) and with no jolt ({slow.Jolt:F1} a second); it lands as the climax begins",
            slowBegan is > 2.3f and < 2.42f && waited > most - 0.005f && waitHigh - waitLow > 0.01 && slow.Jolt < 6.0 && slow.Back < 0.2 * Dt && slow is { Lands: 1, LandedSince: 0f });

        // The climax is called off before it began.
        var off = new ThrustRun();
        off.Until(0.25);
        for (till = 2.4f; till > 0.9f; till -= Dt)
            off.Frame(new StrokeCue(true, till));
        var (wasOn, freed, goesBack) = (off.Thrust.On, -1f, false);
        for (var s = 0f; s < 2f; s += Dt)
        {
            var was = off.Clock;
            if (!off.Frame(default) && freed < 0f)
                freed = s;
            goesBack |= off.Clock < was;
        }

        t.Check($"last thrust: a climax that is called off lets the animation go on, forward, within {freed:F2} s and with no jolt ({off.Jolt:F1} a second)", wasOn && freed is > 0.5f and < 1.2f && !goesBack && off.Jolt < 6.0);

        // Time that stands still, as in group pose: it stays where it is.
        var still = new ThrustRun();
        still.Until(0.25);
        for (till = 2.4f; till > 1f; till -= Dt)
            still.Frame(new StrokeCue(true, till));
        var held = still.Clock;
        var stood = true;
        for (var k = 0; k < 30; k++)
            stood &= still.Frame(new StrokeCue(true, 1f), 0f) && still.Clock == held;
        t.Check("last thrust: while time stands still it holds the moment it is at", stood && still.Thrust.On);

        // The climax began meanwhile, before it was there: it goes in from where it stands, little faster than the animation goes by itself, and lands once it is there.
        var (lateFrom, arrives, arriving) = (still.Depth, -1f, 0.0);
        (still.Fastest, still.Forward, still.Back, still.Jolt) = (0f, 0.0, 0.0, 0.0);
        for (var since = 0.3f; since < 1.5f; since += Dt)
        {
            still.Frame(new StrokeCue(On: true, Since: since));
            if (still.Lands > 0 && arrives < 0f)
                (arrives, arriving) = (since - 0.3f, still.TakeJolt());
        }

        t.Check($"last thrust: a climax that began while time stood still is gone into from where it was ({lateFrom * 100f:F1} cm) without a leap: the clock {still.Forward / Dt:F2} of time at the most, the depth {still.Fastest:F2} m/s against {own:F2} by itself, its pace up by {arriving:F1} a second at the most until it landed, after {arrives:F2} s",
            still.Thrust.On && still is { WaysIn: 1, Lands: 1 } && lateFrom < most - 0.03f && still.Depth > most - 0.02f && still.Forward <= 1.3 * Dt && still.Fastest < 1.4f * own && arriving < 24.0 && arrives is > 0.05f and < 0.9f);

        // Time stands still for the two while the round goes on, and then goes on before the climax: what it missed is no leap, and it is not gone back for; it is there a little late.
        var frozen = new ThrustRun();
        frozen.Until(0.25, 5f);
        for (till = 2.4f; till > 1.2f; till -= Dt)
            frozen.Frame(new StrokeCue(true, till));
        (frozen.Forward, frozen.Back) = (0.0, 0.0);
        frozen.TakeJolt();
        for (var k = 0; k < 30; k++, till -= Dt)
            frozen.Frame(new StrokeCue(true, till), 0f);
        for (; till > 0.5f * Dt; till -= Dt)
            frozen.Frame(new StrokeCue(true, till));
        var (frozenAt, frozenFor) = (frozen.Depth, -1f);
        for (var since = 0f; since < 1.2f && frozenFor < 0f; since += Dt)
        {
            frozen.Frame(new StrokeCue(On: true, Since: since));
            if (frozen.Lands > 0)
                frozenFor = since;
        }

        // And in the climax, with a pulse gone by meanwhile.
        var frozenIn = new ThrustRun();
        frozenIn.Until(0.25, 5f);
        for (till = 2.4f; till > 0.5f * Dt; till -= Dt)
            frozenIn.Frame(new StrokeCue(true, till));
        var into = 0f;
        for (; into < Climax.PulseAt[1] - 0.2f; into += Dt)
            frozenIn.Frame(new StrokeCue(On: true, Since: into));
        (frozenIn.Forward, frozenIn.Back) = (0.0, 0.0);
        frozenIn.TakeJolt();
        for (var k = 0; k < 12; k++, into += Dt)
            frozenIn.Frame(new StrokeCue(On: true, Since: into), 0f);
        for (var s = 0f; s < 0.6f; s += Dt, into += Dt)
            frozenIn.Frame(new StrokeCue(On: true, Since: into));
        t.Check($"last thrust: time that stood still for half a second while the round went on is made up for without a leap or a way back (the clock {frozen.Forward / Dt:F2} of time at the most, back {frozen.Back / Dt:F2}; it goes on from rest, its pace changing by {frozen.Jolt:F1} a second at the most), {frozenAt * 100f:F1} cm in as the climax begins and landed {frozenFor:F2} s into it; and in the climax, with a pulse gone by meanwhile, the same ({frozenIn.Forward / Dt:F2}, back {frozenIn.Back / Dt:F2}, {frozenIn.Jolt:F1} a second)",
            frozen.Thrust.On && frozen.Forward <= 1.3 * Dt && frozen.Back <= 0.05 * Dt && frozen.Jolt < 20.0 && frozen is { Lands: 1 } && frozenFor is >= 0f and < 0.8f && frozen.Depth > most - 0.02f
            && frozenIn.Thrust.On && frozenIn.Forward <= 1.3 * Dt && frozenIn.Back <= 1.3 * Dt && frozenIn.Jolt < 24.0);

        // Pull out is asked for while it is on its way in deep, and the other way round: it goes to the other end from where it is and as it goes.
        var turnsOut = new ThrustRun();
        turnsOut.Until(0.25, 5f);
        for (till = 2f; till > 0.5f * Dt; till -= Dt)
            turnsOut.Frame(new StrokeCue(true, till, PullOut: till < 0.9f));
        var deepestOut = 0f;
        for (var since = 0f; since < 1.5f; since += Dt)
        {
            turnsOut.Frame(new StrokeCue(On: true, Since: since, PullOut: true));
            deepestOut = MathF.Max(deepestOut, turnsOut.Depth);
        }

        var turnsIn = new ThrustRun();
        turnsIn.Until(0.25, 5f);
        for (till = 2f; till > 0.5f * Dt; till -= Dt)
            turnsIn.Frame(new StrokeCue(true, till, PullOut: till >= 0.9f));
        var deepIn = turnsIn.Depth;
        turnsIn.Frame(new StrokeCue(On: true, Since: 0f));
        t.Check($"last thrust: Pull out asked for on the way takes it to where it is least deep instead ({deepestOut * 100f:F1} cm at the most in the climax), and taken back to where it is deepest ({deepIn * 100f:F1} cm as it begins, landed); neither with a jolt ({turnsOut.Jolt:F1} and {turnsIn.Jolt:F1} a second)",
            turnsOut.Thrust.On && deepestOut < least + 0.01f && turnsOut.Lands == 0 && turnsOut.Jolt < 15.0 && turnsIn.Thrust.On && deepIn > most - 0.005f && turnsIn.Lands == 1 && turnsIn.Jolt < 15.0);

        // Taken back at any moment before that, on slow strokes and on quick ones: from waiting outside it goes in no faster than ever, and rather late.
        var (rushes, latest, never) = (0.0, 0f, 0);
        foreach (var period in new[] { 0.8, 1.6, 2.4 })
        {
            for (var back = 0.36f; back < 1.6f; back += 0.09f)
            {
                var taken = new ThrustRun { Deep = c => DeepAt(c, period) };
                for (var before = 0; before * Dt < 6.0 * period + 0.3; before++)
                    taken.Frame(default);
                for (var left = 3f; left > 0.5f * Dt; left -= Dt)
                {
                    if (left < back && left + Dt >= back)
                        taken.Forward = 0.0;
                    taken.Frame(new StrokeCue(true, left, PullOut: left >= back));
                }

                for (var since = 0f; since < 1.5f && taken.Lands == 0; since += Dt)
                    taken.Frame(new StrokeCue(On: true, Since: since));
                rushes = Math.Max(rushes, taken.Forward / Dt);
                never += taken.Lands == 1 ? 0 : 1;
                latest = float.IsFinite(taken.LandedSince) ? MathF.Max(latest, taken.LandedSince) : latest;
            }
        }

        t.Check($"last thrust: Pull out taken back at any moment, on strokes of 0.8 to 2.4 s, is gone in from without a rush (the clock {rushes:F2} of time at the most) and lands ({latest:F2} s into the climax at the latest, {never} never)", rushes <= 1.3 && never == 0 && latest < 1.2f);

        // And with no time left to lay a way to the other end: it goes there no faster than the animation goes, and is late.
        (double Step, float Deep, int Lands) Flipped(bool toOut)
        {
            var flip = new ThrustRun();
            flip.Until(0.25, 5f);
            var biggest = 0.0;
            for (var left = 2f; left > 0.5f * Dt; left -= Dt)
            {
                var was = flip.Clock;
                flip.Frame(new StrokeCue(true, left, PullOut: left < 0.3f == toOut));
                if (left < 0.3f)
                    biggest = Math.Max(biggest, Math.Abs(flip.Clock - was));
            }

            for (var since = 0f; since < 1.2f; since += Dt)
            {
                var was = flip.Clock;
                flip.Frame(new StrokeCue(On: true, Since: since, PullOut: toOut));
                biggest = Math.Max(biggest, Math.Abs(flip.Clock - was));
            }

            return (biggest, flip.Depth, flip.Lands);
        }

        var (flippedOut, flippedIn) = (Flipped(true), Flipped(false));
        t.Check($"last thrust: Pull out asked for a third of a second before the climax, or taken back then, is gone to no faster than the animation goes (the clock {flippedOut.Step / Dt:F2} and {flippedIn.Step / Dt:F2} of time at the most), and is there a second into the climax ({flippedOut.Deep * 100f:F1} cm and {flippedIn.Deep * 100f:F1} cm, landed)",
            flippedOut.Step <= 1.3 * Dt && flippedOut.Deep < least + 0.012f && flippedOut.Lands == 0 && flippedIn.Step <= 1.3 * Dt && flippedIn.Deep > most - 0.02f && flippedIn.Lands == 1);

        // Frames that are long, and frames that are short: the same.
        var rates = new List<(float Fps, float At, double Jolt, bool Landed)>();
        foreach (var fps in new[] { 30f, 144f })
        {
            var (rated, dt) = (new ThrustRun(), 1f / fps);
            for (var s = 0f; s < 3f; s += dt)
                rated.Frame(default, dt);
            for (till = 4f; till > 0.5f * dt; till -= dt)
                rated.Frame(new StrokeCue(true, till), dt);
            var (deepAt, jolt) = (rated.Depth, rated.Jolt);
            rated.Frame(new StrokeCue(On: true, Since: 0f), dt);
            rates.Add((fps, deepAt, jolt, rated is { Lands: 1, LandedSince: 0f } && rated.Back == 0.0));
        }

        t.Check($"last thrust: at {string.Join(" and ", rates.Select(r => $"{r.Fps:F0}"))} frames a second it is as deep as the climax begins ({string.Join(" and ", rates.Select(r => $"{r.At * 100f:F1}"))} cm), as smooth ({string.Join(" and ", rates.Select(r => $"{r.Jolt:F1}"))} a second) and lands in that frame",
            rates.All(r => r.At > most - 0.004f && r.Jolt < 6.0 && r.Landed));

        // As a plug really reads on a body. Its deep end dips; held still it goes on settling by more than the least that counts as a turn; all the way in and all the way out it reads the same for a while.
        static float Dips(double c) => DeepAt(c) - 0.012f * MathF.Exp(-MathF.Pow((float)((c / 0.8 - Math.Floor(c / 0.8) - 0.5) / 0.05), 2f));
        var dips = new ThrustRun { Deep = Dips };
        dips.Until(0.5, 5f);
        var dipped = dips.Climaxes();
        var settles = new ThrustRun { Settles = s => 0.007f * MathF.Sin(s * 9f) };
        settles.Until(0.5, 5f);
        var settled = settles.Climaxes();
        t.Check($"last thrust: a deep end that dips is one end and not two strokes ({dipped.AtClimax * 100f:F1} cm as the climax begins, never under {dipped.Stays * 100f:F1}, pace changed by {dips.JoltComing:F1} a second on the way and {dips.JoltHeld:F1} in the climax), and a plug that goes on settling is no turn ({settled.AtClimax * 100f:F1} cm, never under {settled.Stays * 100f:F1}, {settles.JoltComing:F1} and {settles.JoltHeld:F1} a second)",
            dips.Thrust.On && dipped is { AtClimax: > 0.08f, Stays: > 0.075f } && dips.JoltComing < 15.0 && dips.JoltHeld < 24.0 && settles.Thrust.On && settled is { AtClimax: > 0.09f, Stays: > 0.075f } && settles.JoltComing < 15.0 && settles.JoltHeld < 24.0);

        static float Flats(double c) => Math.Clamp(DeepAt(c, least: -0.03f, most: 0.13f), 0f, 0.10f);
        var flats = new ThrustRun { Deep = Flats };
        flats.Until(0.5, 5f);
        var level = flats.Climaxes();
        // How far inside the stretch where it is all the way in the moment is at which it is held: the next that is not, on either side.
        static double Inside(double at, float all)
        {
            var (before, after) = (0.0, 0.0);
            while (before < 0.4 && Flats(at - before) == all)
                before += 0.005;
            while (after < 0.4 && Flats(at + after) == all)
                after += 0.005;
            return Math.Min(before, after);
        }

        var inside = Inside(level.At, 0.10f);
        var flatsOut = new ThrustRun { Deep = Flats };
        flatsOut.Until(0.5, 5f);
        var levelOut = flatsOut.Climaxes(pullOut: true);
        var outsideOf = Inside(levelOut.At, 0f);
        t.Check($"last thrust: where it is all the way in for a while it is held in the middle of that and not at its edge ({inside * 1000.0:F0} ms inside, {level.AtClimax * 100f:F1} cm, never under {level.Stays * 100f:F1}); pulled out, in the middle of where it is out ({outsideOf * 1000.0:F0} ms inside)",
            flats.Thrust.On && level is { AtClimax: 0.10f, Stays: > 0.085f } && inside > 0.08 && flatsOut.Thrust.On && levelOut.AtClimax == 0f && outsideOf > 0.08);

        // Strokes that take turns in how long they are: nowhere to say when the next is deep.
        static float Uneven(double c)
        {
            var part = c - 1.6 * Math.Floor(c / 1.6);
            return part < 0.5 ? DeepAt(part, period: 0.5) : DeepAt(part - 0.5, period: 1.1);
        }

        var uneven = new ThrustRun { Deep = Uneven };
        for (var s = 0f; s < 8f; s += Dt)
            uneven.Frame(default);
        var unevenly = false;
        for (till = 3f; till > 0.5f * Dt; till -= Dt)
            unevenly |= uneven.Frame(new StrokeCue(true, till));
        t.Check("last thrust: strokes that are now short and now long are none it can end on, and the animation plays as it is", !unevenly && !uneven.Thrust.Ready);

        // Strokes that are a little uneven and still known: deep 0.4 s and 1.2 s into each round of 1.8 s, least deep where it begins and 0.7 s in.
        static float Turns(double c)
        {
            var part = c - 1.8 * Math.Floor(c / 1.8);
            return part < 0.4 ? DeepAt(part, period: 0.4, inFor: 1.0) : part < 0.7 ? DeepAt(part - 0.4 + 0.3, period: 0.6, inFor: 0.5) : part < 1.2 ? DeepAt(part - 0.7, period: 0.5, inFor: 1.0) : DeepAt(part - 1.2 + 0.6, period: 1.2, inFor: 0.5);
        }

        var (known, shortest, soon, landings, rough, roughHeld) = (0, float.MaxValue, float.MaxValue, 0, 0.0, 0.0);
        var (exact, onTime, smooth, anyBack) = (float.MaxValue, 0, 0.0, 0.0);
        foreach (var lead in Enumerable.Range(0, 12).Select(k => 4f + 0.15f * k))
        {
            foreach (var round in new[] { 0.0, 1.8 })
            {
                var turns = new ThrustRun { Deep = Turns, Round = round };
                for (var s = 0f; s < 9f; s += Dt)
                    turns.Frame(default);
                var ready = turns.Thrust.Ready;
                for (till = lead; till > 0.5f * Dt; till -= Dt)
                    turns.Frame(new StrokeCue(true, till));
                var (deepAt, jolt, back) = (turns.Thrust.On ? turns.Depth : 0f, turns.TakeJolt(), turns.Back);
                for (var since = 0f; since < 0.5f; since += Dt)
                    turns.Frame(new StrokeCue(On: true, Since: since));
                var deepLater = turns.Thrust.On ? turns.Depth : 0f;
                if (round > 0.0)
                    (exact, onTime, smooth, anyBack) = (MathF.Min(exact, deepAt), onTime + (turns is { Lands: 1, LandedSince: 0f } ? 1 : 0), Math.Max(smooth, jolt), Math.Max(anyBack, back));
                else
                    (known, shortest, soon, landings, rough, roughHeld) = (known + (ready ? 1 : 0), MathF.Min(shortest, deepAt), MathF.Min(soon, deepLater), landings + (turns is { Lands: 1, LandedSince: >= 0f and < 0.3f } ? 1 : 0), Math.Max(rough, jolt), Math.Max(roughHeld, turns.Jolt));
            }
        }

        t.Check($"last thrust: an animation that goes round does the same again, so with strokes that are a little uneven it is deep just as the climax begins all the same ({exact * 100f:F1} cm at the least, of {most * 100f:F0}; landed in that frame in {onTime} of 12), and nothing has to be put right on the way (its pace changes by {smooth:F1} a second at the most, it never goes back: {anyBack / Dt:F2})",
            exact > most - 0.003f && onTime == 12 && smooth < 6.0 && anyBack == 0.0);
        t.Check($"last thrust: where nothing says that it goes round, it goes by how long the strokes take: over half in as the climax begins ({shortest * 100f:F1} cm at the least) and deep half a second on ({soon * 100f:F1} cm), landed once each time; what it puts right is no jolt (its pace changes by {rough:F1} a second at the most on the way and {roughHeld:F1} as it lands)",
            known == 12 && shortest > 0.5f * most && soon > most - 0.02f && landings == 12 && rough < 15.0 && roughHeld < 24.0);

        // A round that is not that of the strokes says nothing: it goes by how long they take.
        var wrong = new ThrustRun { Round = 1.0 };
        for (var s = 0f; s < 6f; s += Dt)
            wrong.Frame(default);
        for (till = 4f; till > 0.5f * Dt; till -= Dt)
            wrong.Frame(new StrokeCue(true, till));
        t.Check($"last thrust: a round after which the strokes are not the same again is not gone by ({wrong.Depth * 100f:F1} cm as the climax begins, its pace changed by {wrong.Jolt:F1} a second at the most)", wrong.Thrust.On && wrong.Depth > most - 0.003f && wrong.Jolt < 6.0);

        // The last stroke is deep much sooner than those before were: it stays where it really is deepest, and not where it was to be. Another stroke from where it is least deep on, so nothing leaps.
        var sooner = new ThrustRun();
        sooner.Until(0.25, 5f);
        var (switched, passed) = (double.NaN, false);
        sooner.Deep = c => double.IsNaN(switched) || c < switched ? DeepAt(c) : DeepAt(c, inFor: 0.15);
        for (till = 4f; till > 0.5f * Dt; till -= Dt)
        {
            sooner.Frame(new StrokeCue(true, till));
            var part = sooner.Clock / 0.8 - Math.Floor(sooner.Clock / 0.8);
            passed |= sooner.Thrust.On && part is > 0.4 and < 0.6;
            if (double.IsNaN(switched) && passed && part < 0.1)
                switched = 0.8 * Math.Floor(sooner.Clock / 0.8);
        }

        var (soonest, soonerComing) = (float.MaxValue, sooner.TakeJolt());
        for (var since = 0f; since < 2f; since += Dt)
        {
            sooner.Frame(new StrokeCue(On: true, Since: since));
            if (since > 0.6f)
                soonest = MathF.Min(soonest, sooner.Depth);
        }

        t.Check($"last thrust: a last stroke that is deep sooner than those before is held where it is deepest (never under {soonest * 100f:F1} cm of {most * 100f:F0}), and it goes back to there with no jolt (its pace changes by {soonerComing:F1} a second at the most on the way, {sooner.Jolt:F1} in the climax)",
            sooner.Thrust.On && !double.IsNaN(switched) && soonest > most - 0.02f && soonerComing < 15.0 && sooner.Jolt < 24.0);

        // Nothing is in any more where it is held: the animation goes on, it does not stand there.
        var slips = new ThrustRun();
        slips.Until(0.5, 5f);
        for (till = 4f; till > 0.5f * Dt; till -= Dt)
            slips.Frame(new StrokeCue(true, till));
        slips.Deep = _ => float.NaN;
        var (slipped, onFor) = (slips.Thrust.On, -1f);
        for (var since = 0f; since < 3f; since += Dt)
        {
            if (!slips.Frame(new StrokeCue(On: true, Since: since)) && onFor < 0f)
                onFor = since;
        }

        var hardly = new ThrustRun();
        hardly.Until(0.5, 5f);
        for (till = 4f; till > 0.5f * Dt; till -= Dt)
            hardly.Frame(new StrokeCue(true, till));
        hardly.Deep = _ => 0.03f;
        var hardlyFor = -1f;
        for (var since = 0f; since < 3f; since += Dt)
        {
            if (!hardly.Frame(new StrokeCue(On: true, Since: since)) && hardlyFor < 0f)
                hardlyFor = since;
        }

        t.Check($"last thrust: held in deep with nothing in any more, the animation goes on after {onFor:F2} s rather than standing there, and so it does with a plug that is hardly in ({hardlyFor:F2} s); neither is said to have landed",
            slipped && onFor is > 0.4f and < 2f && !slips.Thrust.On && slips.Lands == 0 && hardlyFor is > 0.4f and < 2f && !hardly.Thrust.On && hardly.Lands == 0);

        // From the moment it takes the clock the strokes are not what they were taken for: where it meant to come to rest is somewhere on the way. It goes by the deep ends it sees on its way.
        (float AtClimax, float Soon, float Least, double Coming, double Held, ThrustRun Run) Changed(double period, float most = 0.10f, float step = Dt, float top = float.MaxValue)
        {
            var other = new ThrustRun { Step = step };
            other.Until(0.0, 5f);
            var from = other.Clock;
            other.Deep = c => c < from ? DeepAt(c) : MathF.Min(DeepAt(c - from, period, most: most), top);
            for (var left = 1.62f; left > 0.5f * step; left -= step)
                other.Frame(new StrokeCue(true, left));
            var (at, soon, least, coming) = (other.Depth, 0f, float.MaxValue, other.TakeJolt());
            for (var since = 0f; since < 1.4f; since += step)
            {
                other.Frame(new StrokeCue(On: true, Since: since));
                if (since is > 0.5f and < 0.7f)
                    soon = MathF.Max(soon, other.Depth);
                if (since > 0.7f)
                    least = MathF.Min(least, other.Depth);
            }

            return (at, soon, least, coming, other.TakeJolt(), other);
        }

        var longer = Changed(1.2);
        var shorter = Changed(0.5);
        t.Check($"last thrust: strokes that take half as long again from then on have it go on in to the deep end it sees coming ({longer.AtClimax * 100f:F1} cm as the climax begins, {longer.Soon * 100f:F1} soon after, never under {longer.Least * 100f:F1} from then), and strokes that come much quicker have it go back to the one it has just passed ({shorter.AtClimax * 100f:F1}, {shorter.Soon * 100f:F1}, {shorter.Least * 100f:F1}); its pace changes by {longer.Coming:F1} and {shorter.Coming:F1} a second at the most on the way, {longer.Held:F1} and {shorter.Held:F1} in the climax",
            longer.Run.Thrust.On && longer.Soon > most - 0.015f && longer.Least > most - 0.03f && longer.Coming < 15.0 && longer.Held < 24.0 && longer.Run.Lands == 1
            && shorter.Run.Thrust.On && shorter.Soon > most - 0.015f && shorter.Least > most - 0.03f && shorter.Coming < 15.0 && shorter.Held < 24.0 && shorter.Run.Lands == 1);

        // Strokes that do not go as deep any more: where going on would not take it deeper it has landed, and does not wait to be as deep as they went. Also where they are all the
        // way in for a while, less deep than they were.
        var lesser = Changed(0.8, most: 0.07f);
        var capped = Changed(0.8, top: 0.07f);
        t.Check($"last thrust: strokes that no longer go as deep as they did are landed on all the same, as the climax begins ({lesser.AtClimax * 100f:F1} cm of 7, said {lesser.Run.LandedSince:F2} s into it; its pace changes by {lesser.Coming:F1} a second on the way and {lesser.Held:F1} in the climax), and so are strokes that stop short of where they went ({capped.AtClimax * 100f:F1} cm of 7, {capped.Run.LandedSince:F2} s, never under {capped.Least * 100f:F1} from then)",
            lesser.Run.Thrust.On && lesser.AtClimax > 0.065f && lesser.Run is { Lands: 1, LandedSince: >= 0f and < 0.1f } && lesser.Coming < 6.0 && lesser.Held < 24.0
            && capped.Run.Thrust.On && capped.AtClimax > 0.069f && capped.Run is { Lands: 1, LandedSince: >= 0f and < 0.1f } && capped.Least > 0.06f);

        // For a moment on every way in nothing reads as in: that is no end of the strokes, and there is a last one all the same.
        var gaps = new ThrustRun { Deep = c => c / 0.8 - Math.Floor(c / 0.8) is > 0.30 and < 0.36 ? float.NaN : DeepAt(c) };
        for (var s = 0f; s < 5f; s += Dt)
            gaps.Frame(default);
        var gapsKnown = gaps.Thrust.Ready;
        for (till = 4f; till > 0.5f * Dt; till -= Dt)
            gaps.Frame(new StrokeCue(true, till));
        // And nothing for longer than that is an end of them.
        var gone = new ThrustRun { Deep = c => c / 0.8 - Math.Floor(c / 0.8) is > 0.05 and < 0.45 ? float.NaN : DeepAt(c) };
        for (var s = 0f; s < 5f; s += Dt)
            gone.Frame(default);
        t.Check($"last thrust: a plug that reads as out for a moment on every way in still has its strokes known ({gaps.Depth * 100f:F1} cm as the climax begins); one that does for half of every stroke has none",
            gapsKnown && gaps.Thrust.On && gaps.Depth > most - 0.005f && !gone.Thrust.Ready);

        // A long round has many strokes: it is remembered all the same, once it has been seen whole.
        var rounds = new ThrustRun { Round = 20.0 };
        for (var s = 0f; s < 19f; s += Dt)
            rounds.Frame(default);
        for (var s = 0f; s < 3f; s += Dt)
            rounds.Frame(default);
        var byRound = false;
        for (till = 4f; till > 0.5f * Dt; till -= Dt)
            byRound |= rounds.Frame(new StrokeCue(true, till)) && rounds.Thrust.ByRound;
        t.Check($"last thrust: a round of twenty seconds and fifty turns is gone by once it was seen whole ({rounds.Depth * 100f:F1} cm as the climax begins)", byRound && rounds.Depth > most - 0.003f);

        // More turns than it remembers: the oldest are let go of, and it goes by the round, or by how long the strokes take, as before.
        var (many, manyDeep) = (0, float.MaxValue);
        foreach (var round in new[] { 8.0, 0.0 })
        {
            var longRun = new ThrustRun { Round = round };
            for (var s = 0f; s < 130f; s += Dt)
                longRun.Frame(default);
            var by = false;
            for (till = 4f; till > 0.5f * Dt; till -= Dt)
                by |= longRun.Frame(new StrokeCue(true, till)) && longRun.Thrust.ByRound;
            longRun.Frame(new StrokeCue(On: true, Since: 0f));
            (many, manyDeep) = (many + (by == round > 0.0 && longRun is { Lands: 1, LandedSince: 0f } ? 1 : 0), MathF.Min(manyDeep, longRun.Depth));
        }

        t.Check($"last thrust: after more than three hundred turns it still ends on one, by the round and without one ({manyDeep * 100f:F1} cm at the least as the climax begins, landed in that frame)", many == 2 && manyDeep > most - 0.003f);

        // A second climax of the same play: by then its clock is no longer made of whole frames, and the ends of the strokes are reckoned to the last bit.
        var (again, early, firstEarly, againLands, againKnown) = (float.MaxValue, 0f, 0f, 0, 0);
        foreach (var lead in Enumerable.Range(0, 12).Select(k => 4f + 0.07f * k))
        {
            var twice = new ThrustRun();
            // For how long before the climax the animation has been as good as where it is as that begins.
            float Comes()
            {
                var moments = new List<(float Till, double Clock)>();
                for (var left = lead; left > 0.5f * Dt; left -= Dt)
                {
                    twice.Frame(new StrokeCue(true, left));
                    moments.Add((left, twice.Clock));
                }

                var there = moments.FindLastIndex(m => Math.Abs(m.Clock - twice.Clock) > 0.02);
                return there + 1 < moments.Count ? moments[there + 1].Till : 0f;
            }

            for (var s = 0f; s < 3f; s += Dt)
                twice.Frame(default);
            firstEarly = MathF.Max(firstEarly, Comes());
            for (var since = 0f; since < Climax.ClimaxFor; since += Dt)
                twice.Frame(new StrokeCue(On: true, Since: since));
            for (var s = 0f; s < 6f; s += Dt)
                twice.Frame(default);
            againKnown += twice.Thrust is { Ready: true, On: false } ? 1 : 0;
            var landedBefore = twice.Lands;
            early = MathF.Max(early, Comes());
            again = MathF.Min(again, twice.Thrust.On ? twice.Depth : 0f);
            twice.Frame(new StrokeCue(On: true, Since: 0f));
            againLands += twice.Lands - landedBefore;
        }

        t.Check($"last thrust: a second climax of the same play ends as the first did: its strokes are known again ({againKnown} of 12), it is deep as the climax begins ({again * 100f:F1} cm at the least) and at rest there no sooner than the first time ({early:F2} s before at the most, {firstEarly:F2} the first time), landed each time ({againLands})",
            againKnown == 12 && again > most - 0.003f && early < firstEarly + 0.1f && firstEarly < 0.5f && againLands == 12);

        // The first thing it sees lies far below the strokes, as when another pose was shown just before: they are known all the same.
        var below = new ThrustRun { Deep = c => c < 0.3 ? 0.01f + 0.11f * (float)(c / 0.3) : DeepAt(c + 0.1, least: 0.09f, most: 0.12f) };
        var belowAfter = -1f;
        for (var s = 0f; s < 20f; s += Dt)
        {
            below.Frame(default);
            if (belowAfter < 0f && below.Thrust.Ready)
                belowAfter = s;
        }

        for (till = 4f; till > 0.5f * Dt; till -= Dt)
            below.Frame(new StrokeCue(true, till));
        t.Check($"last thrust: strokes of three centimetres that begin from far below them, as after the way in at the start of an animation, are known after {belowAfter:F1} s, and ended on ({below.Depth * 100f:F1} cm of 12 as the climax begins)",
            belowAfter is > 0f and < 14f && below.Thrust.On && below.Depth > 0.118f);

        // Further than a stroke that ends at rest goes without haste: it is not made faster than the animation, it still has some of its pace as it is in deep, or is there late.
        (double Forward, double Past, float AtClimax, float LandedSince, double Coming, double Held, double Kept) Far(double period, double ahead, float from)
        {
            var far = new ThrustRun { Deep = c => DeepAt(c, period) };
            // Deepest half a period into each: so far before the sixth of them when the climax is this near.
            var end = 5.5 * period;
            while (far.Clock < end - ahead - 0.5 * Dt)
                far.Frame(default);
            var (paceIn, paceOn) = (0.0, double.NaN);
            for (var left = from; left > 0.5f * Dt; left -= Dt)
            {
                paceIn = far.Clock;
                far.Frame(new StrokeCue(true, left));
                paceIn = far.Clock - paceIn;
            }

            var (at, coming, past) = (far.Thrust.On ? far.Depth : 0f, far.TakeJolt(), 0.0);
            // As it lands and comes to rest; not the pulses after, which on strokes this slow take more of the animation than a stroke does.
            for (var since = 0f; since < 0.3f; since += Dt)
            {
                var was = far.Clock;
                far.Frame(new StrokeCue(On: true, Since: since));
                paceOn = double.IsNaN(paceOn) ? far.Clock - was : paceOn;
                // How far past its deep end the animation is shown as it comes to rest.
                past = Math.Max(past, far.Clock - end);
            }

            // It goes on as it came in and slows down from there, where without its way to rest it would be braked in the first frame.
            return (far.Forward, past, at, far.LandedSince, coming, far.TakeJolt(), paceOn / Math.Max(paceIn, 1e-9));
        }

        // As far as the animation goes by itself in the time left; a tenth further; and further than it goes without haste.
        var (nearly, whole, beyond, farther) = (Far(0.8, 0.78, 0.8f), Far(2.0, 2.4, 2.4f), Far(2.0, 2.65, 2.4f), Far(3.0, 2.9, 2.4f));
        t.Check($"last thrust: a deep end that is as far as the animation goes by itself in the time left, or a little further, is ended on without haste: the clock {nearly.Forward / Dt:F2}, {whole.Forward / Dt:F2} and {beyond.Forward / Dt:F2} of time at the most, deep as the climax begins ({nearly.AtClimax * 100f:F1}, {whole.AtClimax * 100f:F1} and {beyond.AtClimax * 100f:F1} cm), landed then ({nearly.LandedSince:F2}, {whole.LandedSince:F2}, {beyond.LandedSince:F2} s) and at rest a little past it ({nearly.Past * 1000.0:F0}, {whole.Past * 1000.0:F0} and {beyond.Past * 1000.0:F0} ms of the animation at the most); one further still it is late for rather than hurried ({farther.Forward / Dt:F2} of time, landed {farther.LandedSince:F2} s into the climax). Its pace changes by {new[] { nearly, whole, beyond, farther }.Max(f => f.Coming):F1} a second at the most on the way and {new[] { nearly, whole, beyond, farther }.Max(f => f.Held):F1} as it lands",
            nearly.Forward <= 1.25 * Dt && nearly.AtClimax > most - 0.003f && nearly.LandedSince is >= 0f and < 0.1f && nearly.Past < 0.04
            && whole.Forward <= 1.25 * Dt && whole.AtClimax > most - 0.003f && whole.LandedSince is >= 0f and < 0.1f && whole.Past < 0.04
            && beyond.Forward <= 1.25 * Dt && beyond.AtClimax > most - 0.003f && beyond.LandedSince is >= 0f and < 0.1f && beyond.Past < 0.04
            && farther.Forward <= 1.3 * Dt && farther.LandedSince is > 0.03f and < 0.5f
            // Still going as it is there, it comes to rest a little past it: without that it would be stopped short.
            && beyond.Kept is > 0.9 and < 1.1
            && new[] { nearly, whole, beyond, farther }.All(f => f.Coming < 6.0 && f.Held < 26.0));

        // Pulled out, and the way out is over sooner than it was to be: it stays where it is least deep, and does not go on up the way in.
        var soonOut = new ThrustRun();
        soonOut.Until(0.5, 5f);
        var (turnsAt, valid, lowest, roseBy) = (double.NaN, false, float.MaxValue, 0f);
        soonOut.Deep = c => double.IsNaN(turnsAt) || c < turnsAt ? DeepAt(c) : c < turnsAt + 0.16 ? DeepAt(turnsAt + (c - turnsAt) * 2.5) : DeepAt(c + 0.24);
        for (till = 2.4f; till > 0.5f * Dt; till -= Dt)
        {
            soonOut.Frame(new StrokeCue(true, till, PullOut: true));
            if (double.IsNaN(turnsAt) && soonOut.Thrust.On)
                (turnsAt, valid) = (soonOut.Thrust.Stroke.Least - 0.4, soonOut.Clock < soonOut.Thrust.Stroke.Least - 0.4);
            if (!double.IsNaN(turnsAt) && soonOut.Clock > turnsAt)
            {
                lowest = MathF.Min(lowest, soonOut.Depth);
                roseBy = MathF.Max(roseBy, soonOut.Depth - lowest);
            }
        }

        var (soonOutAt, soonOutComing) = (soonOut.Depth, soonOut.TakeJolt());
        for (var since = 0f; since < 1f; since += Dt)
            soonOut.Frame(new StrokeCue(On: true, Since: since, PullOut: true));
        t.Check($"last thrust: pulled out with a way out that is over sooner than those before, it goes back to where it was least deep ({soonOutAt * 100f:F1} cm as the climax begins; it had come {roseBy * 100f:F1} cm in again before it saw that) with no jolt (its pace changes by {soonOutComing:F1} a second at the most on the way, {soonOut.Jolt:F1} in the climax)",
            valid && soonOut.Thrust.On && soonOutAt < least + 0.01f && roseBy < 0.04f && soonOutComing < 15.0 && soonOut.Jolt < 6.0);

        // A climax that is called off in the middle of a pulse, and said again a moment later: it lets go softly, and what is said while it does changes nothing.
        var dropped = new ThrustRun();
        dropped.Until(0.25, 5f);
        for (till = 2.4f; till > 0.5f * Dt; till -= Dt)
            dropped.Frame(new StrokeCue(true, till));
        for (var since = 0f; since < 0.55f; since += Dt)
            dropped.Frame(new StrokeCue(On: true, Since: since));
        (dropped.Forward, dropped.Back) = (0.0, 0.0);
        dropped.TakeJolt();
        for (var s = 0f; s < 0.3f; s += Dt)
            dropped.Frame(default);
        for (var since = 0.85f; since < 1.85f; since += Dt)
            dropped.Frame(new StrokeCue(On: true, Since: since));
        var droppedOn = dropped.Thrust.On;
        for (var s = 0f; s < 1f; s += Dt)
            dropped.Frame(default);
        t.Check($"last thrust: a climax called off in the middle of a pulse lets the animation go on softly (the clock {dropped.Forward / Dt:F2} of time at the most, back {dropped.Back / Dt:F2}; its pace changes by {dropped.Jolt:F1} a second), and one that is said again while it lets go is left alone",
            !droppedOn && !dropped.Thrust.On && dropped.Forward <= 1.05 * Dt && dropped.Back <= 1.3 * Dt && dropped.Jolt < 12.0 && dropped.Lands == 1);

        // Frames that are long and frames that are short, where something has to be put right on the way; and an animation that goes faster.
        var (ratesOk, ratesSay) = (true, new List<string>());
        foreach (var fps in new[] { 30f, 144f })
        {
            var step = 1f / fps;
            var dipsAt = new ThrustRun { Deep = Dips, Step = step };
            dipsAt.Until(0.5, 5f);
            var dipsHas = dipsAt.Climaxes();
            var (longerAt, shorterAt) = (Changed(1.2, step: step), Changed(0.5, step: step));
            var turnsAt2 = new ThrustRun { Deep = Turns, Step = step };
            for (var s = 0f; s < 9f; s += step)
                turnsAt2.Frame(default);
            var turnsHas = turnsAt2.Climaxes(into: 0.6f);
            ratesOk &= dipsAt.Thrust.On && dipsHas is { AtClimax: > 0.08f, Stays: > 0.075f } && dipsAt.JoltComing < 15.0 && dipsAt.JoltHeld < 24.0
                && longerAt.Run.Lands == 1 && longerAt.Soon > most - 0.015f && longerAt.Least > most - 0.03f && longerAt.Coming < 15.0 && longerAt.Held < 24.0
                && shorterAt.Run.Lands == 1 && shorterAt.Soon > most - 0.015f && shorterAt.Least > most - 0.03f && shorterAt.Coming < 15.0 && shorterAt.Held < 24.0
                && turnsAt2.Lands == 1 && turnsHas.AtClimax > 0.5f * most && turnsHas.Stays > most - 0.03f && turnsAt2.JoltComing < 15.0 && turnsAt2.JoltHeld < 24.0;
            ratesSay.Add($"{fps:F0}: a dip {dipsHas.AtClimax * 100f:F1} cm ({dipsAt.JoltComing:F1}/{dipsAt.JoltHeld:F1}), longer strokes {longerAt.Soon * 100f:F1} ({longerAt.Coming:F1}/{longerAt.Held:F1}), quicker ones {shorterAt.Soon * 100f:F1} ({shorterAt.Coming:F1}/{shorterAt.Held:F1}), uneven ones {turnsHas.Stays * 100f:F1} ({turnsAt2.JoltComing:F1}/{turnsAt2.JoltHeld:F1})");
        }

        var quick = new ThrustRun { Pace = 1.5f };
        for (var s = 0f; s < 3f; s += Dt)
            quick.Frame(default);
        var quickHas = quick.Climaxes();
        var slowed = new ThrustRun();
        for (var s = 0f; s < 3f; s += Dt)
            slowed.Frame(default);
        for (till = 4f; till > 0.5f * Dt; till -= Dt)
        {
            slowed.Pace = till < 1f ? 0.6f : 1f;
            slowed.Frame(new StrokeCue(true, till));
        }

        t.Check($"last thrust: what it puts right on the way it does as well at other frame rates (frames a second: how deep, and the most its pace changes a second on the way and in the climax): {string.Join("; ", ratesSay)}. An animation at one and a half times its pace is ended on as deep ({quickHas.AtClimax * 100f:F1} cm, the clock {quick.Forward / Dt:F2} of time at the most, {quick.JoltComing:F1}/{quick.JoltHeld:F1}), and one whose pace drops on the way still is ({slowed.Depth * 100f:F1} cm, {slowed.Jolt:F1})",
            ratesOk && quick.Thrust.On && quickHas.AtClimax > most - 0.003f && quick.Forward <= 1.2 * 1.5 * Dt && quick.JoltComing < 12.0 && quick.JoltHeld < 24.0 && quick.Lands == 1
            && slowed.Thrust.On && slowed.Depth > most - 0.003f && slowed.Jolt < 6.0);

        // What the round says, as the cue it goes by.
        var build = LastThrust.CueOf(new IntimateTimes(IntimatePhase.Build, false, 2f, 5f, 0f, 3f), false);
        var leads = LastThrust.CueOf(new IntimateTimes(IntimatePhase.Flow, true, 1f, 8f, 0f, 7f), true);
        var flows = LastThrust.CueOf(new IntimateTimes(IntimatePhase.Flow, false, 1f, 8f, 0f, 0f), false);
        var comes = LastThrust.CueOf(new IntimateTimes(IntimatePhase.Climax, false, 1.5f, Climax.ClimaxFor, 0f, 0f), false);
        var after = LastThrust.CueOf(new IntimateTimes(IntimatePhase.After, false, 2f, 0f, 0f, 0f), false);
        var afterOut = LastThrust.CueOf(new IntimateTimes(IntimatePhase.After, false, 2f, 0f, 0f, 0f), true);
        var goesOn = LastThrust.CueOf(new IntimateTimes(IntimatePhase.After, false, 2f, 0f, 0f, 0f), false, rests: false);
        t.Check("last thrust: the round says how near the climax is: in the lead-up and where the pace steps up by itself, then that it is on, until the two go on, pulled out or not; for two whose own screens go on by themselves after it only pulled out",
            build is { Coming: true, Till: 3f, On: false, PullOut: false } && leads is { Coming: true, Till: 7f, PullOut: true } && flows is { Coming: false, On: false }
            && comes is { Coming: false, On: true, Since: 1.5f } && after is { Coming: false, On: true, PullOut: false } && after.Since == Climax.ClimaxFor + 2f && goesOn is { Coming: false, On: false }
            && afterOut is { On: true, PullOut: true } && afterOut.Since == Climax.ClimaxFor + 2f);

        // The sounds of an animation whose clock is turned back: none on the way back, none twice, and all of the way in when that is asked for.
        var body = Person();
        var play = new AnimPlay();
        var due = new List<(int Person, SoundCue Cue)>();
        play.Start([Fit(Sounding(body, 2f, 0.1f, 0.9f, 1.0f, 1.9f), body)]);
        int To(double clock)
        {
            due.Clear();
            var step = clock >= play.Clock ? 0.01 : -0.01;
            while (Math.Abs(clock - play.Clock) > 1e-9)
                play.Go(Math.Abs(clock - play.Clock) <= 0.01 ? clock : play.Clock + step, 0.01f);
            play.TakeSounds(due);
            return due.Count;
        }

        var (forward, onBack, onAgain, past) = (To(4.05), To(3.85), To(4.05), To(4.2));
        t.Check($"last thrust, sounds: as the clock goes on each sounds once ({forward} in two rounds); turned back over the end of a round none does ({onBack}), nor on the way to where it was ({onAgain}); past that they go on ({past})",
            forward == 8 && onBack == 0 && onAgain == 0 && past == 1);
        var quiet = To(3.85);
        play.HearAgain();
        var heardAgain = To(4.2);
        play.HearAgain();
        var later = To(4.95);
        t.Check($"last thrust, sounds: where the clock went back and that way is gone once more, what is on it sounds again ({heardAgain}), and asking the same of a clock that did not go back changes nothing: what comes next sounds once ({later})",
            quiet == 0 && heardAgain == 2 && later == 1);

        LastThrustHits(t);
        LastThrustsOnLayer(t);
        Rests(t);
        RestsOnLayer(t);
        Breathes(t);
        RestsHowever(t);
        RestsHoweverOnLayer(t);
    }

    /// <summary> The hit of the last thrust: it lands, and the hips press on into the climax, so the depth goes on rising. Told as it lands all the same, and once. </summary>
    private static void LastThrustHits(T t)
    {
        const float Dt = ThrustRun.Dt;

        // In over 0.3 s, then pressed on by 12 mm over half a second, and eased as the first pulse is over.
        static float Deep(float s) => s < 0.3f ? 0.02f + 0.08f * DeformMath.SmoothStep(0f, 0.3f, s) : 0.10f + 0.012f * DeformMath.SmoothStep(0.3f, 0.8f, s) - 0.008f * DeformMath.SmoothStep(0.85f, 1.1f, s);
        (float At, float Hard, int After, float AfterHard) Told(bool lands)
        {
            var beat = new Sound.StrokeBeat();
            for (var s = -1f; s < 0f; s += Dt)
                beat.Step(0.02f, Dt);
            var (at, first, after, afterHard) = (-1f, 0f, 0, 0f);
            for (var k = 0; k < 120; k++)
            {
                var s = k * Dt;
                var hard = beat.Step(Deep(s), Dt);
                if (lands && k == 18)
                    hard = MathF.Max(hard, beat.Turn());
                if (hard <= 0f)
                    continue;

                if (at < 0f)
                    (at, first) = (s, hard);
                else
                    (after, afterHard) = (after + 1, MathF.Max(afterHard, hard));
            }

            return (at, first, after, afterHard);
        }

        var (untold, told) = (Told(false), Told(true));
        var fresh = new Sound.StrokeBeat();
        t.Check($"last thrust, hit: by the depth alone it would be told {untold.At - 0.3f:F2} s after it landed; told as it lands it is a hit at once ({told.At - 0.3f:F2} s, {told.Hard:F2} of a full one), and what presses on after is at most a soft one ({told.After}, {told.AfterHard:F2}); a beat that has seen nothing tells none",
            untold.At > 0.7f && told.At is >= 0.3f and < 0.32f && told.Hard > 0.8f && told.After <= 1 && told.AfterHard < 0.3f && fresh.Turn() == 0f);
    }

    /// <summary> The layer with a plug of the user's in the other one, as deep as a made-up stroke has it by the layer's own clock; and nothing else of what steps the bodies. </summary>
    private sealed class ThrustTwo : IDisposable
    {
        public readonly Two Two = new(size: 0.95f, other: 1.08f);
        private readonly PlugState plug;
        private readonly SocketState socket;
        private readonly Vector3 way;

        /// <summary> How often the body whose plug it is was told that its thrust landed, and how far into the climax; and whether the other one ever was. </summary>
        public int Landed;
        public float LandedSince = float.NaN;
        public bool OtherLanded;

        /// <summary> The engine follows the strokes, and says how deep the pose alone has it: the made-up stroke as it is. </summary>
        public bool ByPose;

        /// <summary> The plug itself is deepest sooner than the pose is, and deeper: as where a stroke pushes the two bodies along. </summary>
        public bool Sooner;

        /// <summary> By how much of the animation, in seconds, and by how many metres. </summary>
        public const double SoonerBy = 0.12;
        public const float DeeperBy = 0.015f;

        public ThrustTwo(Vector3 way, bool tongue = false)
        {
            this.way = way;
            Two.Begin();
            plug = new PlugState(Two.Members[0], tongue ? new PlugSetup { Template = PartTemplates.Tongue } : new PlugSetup());
            socket = new SocketState(Two.Members[1], new SocketSetup());
            Two.Members[0].Plugs.Add(plug);
        }

        /// <summary> A frame, with what the round says of a climax where it says anything; true while the last thrust has the clock. Kept out, the plug is in nothing. </summary>
        public bool Frame(StrokeCue? cue = null, bool isIn = true)
        {
            var clock = Two.Layer.Clock;
            (plug.Solved, plug.Weight, plug.Target, plug.Depth, plug.InwardWorld) = (isIn, isIn ? 1f : 0f, isIn ? socket : null, Sooner ? DeepAt(clock + SoonerBy) + DeeperBy : DeepAt(clock), way);
            (socket.Enter.StrokesOf, socket.Enter.PoseSeen, socket.Enter.PoseDepth) = ByPose && isIn ? (plug, true, DeepAt(clock)) : (null, false, 0f);
            if (cue is { } says)
                Two.Layer.Coming = says;
            Two.Frame();
            if (Two.Members[0].ThrustLanded)
                (Landed, LandedSince) = (Landed + 1, Landed > 0 ? LandedSince : cue is { On: true } on ? on.Since : -1f);
            OtherLanded |= Two.Members[1].ThrustLanded;
            // The step that tells the strokes takes it back; there is none here.
            Two.Members[0].ThrustLanded = Two.Members[1].ThrustLanded = false;
            return Two.Layer.Thrusts;
        }

        public void Turn(float yaw)
        {
            for (var i = 0; i < 2; i++)
                Two.Fakes[i].Place(new Vector3(3f, 0.2f, -2f), yaw, i == 0 ? 0.95f : 1.08f);
        }

        public void Dispose() => Two.Dispose();
    }

    /// <summary> What the layer does with it (<see cref="AnimLayer"/>): the clock, who is told, when there is none, and whom it draws away once it is pulled out. </summary>
    private static void LastThrustsOnLayer(T t)
    {
        const float Dt = 1f / 60f;
        var way = Vector3.Normalize(new Vector3(0.6f, 0f, 0.8f));

        // Staying in.
        using var stays = new ThrustTwo(way);
        for (var s = 0f; s < 5f; s += Dt)
            stays.Frame();
        var (took, held) = (false, true);
        for (var till = 4f; till > 0.5f * Dt; till -= Dt)
            took |= stays.Frame(new StrokeCue(true, till));
        var atClimax = DeepAt(stays.Two.Layer.Clock);
        for (var since = 0f; since < 2f; since += Dt)
            held &= stays.Frame(new StrokeCue(On: true, Since: since));
        t.Check($"last thrust, layer: the animation's clock is its own toward a climax: deep as it begins ({atClimax * 100f:F1} cm) and held; the body whose plug it is is told once that it landed, as the climax begins",
            took && held && atClimax > 0.09f && stays is { Landed: 1, LandedSince: 0f, OtherLanded: false });

        // Switched off, or only a tongue in: none. Played with a pair it is made as ever, on this screen's own.
        var (none, withPair) = (0, false);
        foreach (var (off, shared, tongue) in new[] { (true, false, false), (false, true, false), (false, false, true) })
        {
            using var no = new ThrustTwo(way, tongue);
            (no.Two.Layer.LastThrusts, no.Two.Layer.Shared) = (!off, shared ? 1f : null);
            var any = false;
            for (var s = 0f; s < 5f; s += Dt)
                no.Frame();
            for (var till = 4f; till > 0.5f * Dt; till -= Dt)
                any |= no.Frame(new StrokeCue(true, till));
            for (var since = 0f; since < 1f; since += Dt)
                any |= no.Frame(new StrokeCue(On: true, Since: since));
            if (shared)
                withPair = any && no.Landed == 1 && DeepAt(no.Two.Layer.Clock) > 0.09f;
            else
                none += any || no.Landed > 0 ? 0 : 1;
        }

        t.Check($"last thrust, layer: none where it is switched off and where only a tongue is in ({none} of 2), and with a pair it is made as ever, landed once and held deep ({withPair})", none == 2 && withPair);

        // Nothing is said of a climax any more: it lets go by itself.
        using var ages = new ThrustTwo(way);
        for (var s = 0f; s < 5f; s += Dt)
            ages.Frame();
        for (var till = 4f; till > 0.5f; till -= Dt)
            ages.Frame(new StrokeCue(true, till));
        var (wasOn, gone) = (ages.Two.Layer.Thrusts, -1f);
        for (var s = 0f; s < 2f; s += Dt)
        {
            if (!ages.Frame() && gone < 0f)
                gone = s;
        }

        t.Check($"last thrust, layer: when the round stops saying anything of a climax it lets the animation go on, within {gone:F2} s", wasOn && gone is > 0.5f and < 1.2f);

        // Where the engine follows the strokes it is the pose that says how deep, and else the plug itself: each ends where its own is deepest.
        (float Pose, float Plug, int Landed, float Since) Ends(bool byPose, Func<int, float, bool>? says = null)
        {
            using var reads = new ThrustTwo(way) { ByPose = byPose, Sooner = true };
            var frame = 0;
            void Go(StrokeCue? cue, float left)
            {
                reads.ByPose = says?.Invoke(frame++, left) ?? byPose;
                reads.Frame(cue);
            }

            for (var s = 0f; s < 5f; s += Dt)
                Go(null, 9f);
            for (var till = 4f; till > 0.5f * Dt; till -= Dt)
                Go(new StrokeCue(true, till), till);
            var clock = reads.Two.Layer.Clock;
            for (var since = 0f; since < 0.1f; since += Dt)
                Go(new StrokeCue(On: true, Since: since), 0f);
            return (DeepAt(clock), DeepAt(clock + ThrustTwo.SoonerBy), reads.Landed, reads.LandedSince);
        }

        var (byPose, byPlug) = (Ends(true), Ends(false));
        // The reading is the other for a frame or two, now and again: nothing of that is taken for the strokes, and nothing is forgotten.
        var flickers = Ends(true, (frame, _) => frame % 20 > 1);
        // And once it has stayed the other, the strokes are learnt anew by that.
        var becomes = Ends(true, (frame, _) => frame < 60);
        t.Check($"last thrust, layer: where the engine follows the strokes it ends where the pose is deepest ({byPose.Pose * 100f:F1} cm of 10 as the climax begins, the plug itself past its own: {byPose.Plug * 100f:F1}), and else where the plug itself is ({byPlug.Plug * 100f:F1} cm, the pose {byPlug.Pose * 100f:F1}); a reading that is the other for a frame or two now and again changes nothing ({flickers.Pose * 100f:F1} cm), and one that has become the other is gone by from then ({becomes.Plug * 100f:F1} cm). Landed in that frame each time, or the next it could be read in ({byPose.Landed}/{byPose.Since:F2}, {byPlug.Landed}/{byPlug.Since:F2}, {flickers.Landed}/{flickers.Since:F2}, {becomes.Landed}/{becomes.Since:F2})",
            byPose is { Pose: > 0.097f, Plug: < 0.095f, Landed: 1, Since: 0f } && byPlug is { Plug: > 0.097f, Pose: < 0.095f, Landed: 1, Since: 0f }
            && flickers is { Pose: > 0.097f, Landed: 1, Since: >= 0f and < 0.05f } && becomes is { Plug: > 0.097f, Landed: 1, Since: 0f });

        // Switched off in the middle of it: the animation goes on, softly, and nobody is told of a landing. Over to a pair's clock then, it goes on to its end.
        var onWithPair = false;
        var (lets, letsSay) = (0, new List<string>());
        foreach (var toPair in new[] { false, true })
        {
            using var ends = new ThrustTwo(way);
            for (var s = 0f; s < 5f; s += Dt)
                ends.Frame();
            var till = 4f;
            for (; till > 0.8f; till -= Dt)
                ends.Frame(new StrokeCue(true, till));
            var (wasOnThen, freeAfter, biggest, back) = (ends.Two.Layer.Thrusts, -1f, 0.0, 0.0);
            if (toPair)
                ends.Two.Layer.Shared = 1f;
            else
                ends.Two.Layer.LastThrusts = false;
            for (var s = 0f; s < 2.5f; s += Dt, till -= Dt)
            {
                var was = ends.Two.Layer.Clock;
                var has = ends.Frame(till > 0f ? new StrokeCue(true, till) : new StrokeCue(On: true, Since: -till));
                (biggest, back) = (Math.Max(biggest, ends.Two.Layer.Clock - was), Math.Max(back, was - ends.Two.Layer.Clock));
                if (!has && freeAfter < 0f)
                    freeAfter = s;
            }

            if (toPair)
                onWithPair = wasOnThen && freeAfter < 0f && ends.Landed == 1 && biggest <= 1.3 * Dt;
            else
                lets += wasOnThen && freeAfter is > 0.3f and < 1.2f && biggest <= 1.05 * Dt && back == 0.0 && ends.Landed == 0 ? 1 : 0;
            letsSay.Add($"{freeAfter:F2} s, the clock {biggest / Dt:F2} of time at the most");
        }

        t.Check($"last thrust, layer: switched off in the middle of it the animation goes on by itself, forward and no faster than it goes, and nobody is told of a landing; over to a pair's clock it lands all the same ({string.Join("; ", letsSay)}; {onWithPair})", lets == 1 && onWithPair);

        // Pulled out: nobody is moved as a whole. Each of the two is told how far their hips would have to go to be out, along the way in and away from each other, and the engine
        // draws the hips of one of them there. Beside one that is the same but knows no way in.
        using var outs = new ThrustTwo(way);
        using var twin = new ThrustTwo(Vector3.Zero);
        void Both(StrokeCue? cue = null, bool isIn = true)
        {
            outs.Frame(cue, isIn);
            twin.Frame(cue, isIn);
        }

        Vector3 Slid() => outs.Two.Members[1].DrawnWay;
        for (var s = 0f; s < 5f; s += Dt)
            Both();
        // Nothing is said to stand still while the two go on: that is for the pull-out, where what is kept out lies as it has to at once.
        var calm = outs.Two.Members[0].Still || outs.Two.Members[1].Still;
        for (var till = 4f; till > 0.5f * Dt; till -= Dt)
            Both(new StrokeCue(true, till, PullOut: true), isIn: till > 0.8f);
        for (var since = 0f; since < 2f; since += Dt)
            Both(new StrokeCue(On: true, Since: since, PullOut: true), isIn: false);
        var slid = Slid();
        var (user, whole) = (Off(outs.Two.Bones(0), twin.Two.Bones(0)), Off(outs.Two.Bones(1), twin.Two.Bones(1)));
        var (gives, takes) = (outs.Two.Members[0], outs.Two.Members[1]);
        var told = gives.DrawnGives && !takes.DrawnGives && gives.DrawnWith == takes && takes.DrawnWith == gives && Vector3.Distance(gives.DrawnWay, -slid) < 1e-5f
                   && twin.Two.Members[0].DrawnWay == Vector3.Zero && twin.Two.Members[1].DrawnWay == Vector3.Zero && !calm && gives.Still && takes.Still;

        // Both turn on the spot while it is out: the way in is the body's, and turns with it.
        outs.Turn(130f);
        twin.Turn(130f);
        for (var since = 2f; since < 2.5f; since += Dt)
            Both(new StrokeCue(On: true, Since: since, PullOut: true), isIn: false);
        var turned = Slid();
        var quarter = Vector3.Transform(slid, Quaternion.CreateFromAxisAngle(Vector3.UnitY, 90f * MathF.PI / 180f));
        t.Check($"last thrust, layer: pulled out nobody is moved as a whole (the user {user * 1000f:F2} mm, the other one {whole * 1000f:F2} mm off); the one who takes it is told their hips are out {slid.Length() * 100f:F1} cm along the way in ({Vector3.Dot(slid, way) / MathF.Max(slid.Length(), 1e-6f):F3} of it), the one who gives the same the other way, each with whom ({told}); as the two turn on the spot it turns with them ({Vector3.Distance(turned, quarter) * 1000f:F2} mm off)",
            outs.Two.Layer.Thrusts && slid.Length() is > 0.03f and < 0.05f && Vector3.Dot(slid, way) > 0.999f * slid.Length() && whole < 1e-4f && user < 1e-4f && told && Vector3.Distance(turned, quarter) < 2e-3f && outs.Landed == 0);

        // With a pair, on the screen of the one who is only drawn where the other one stands: drawn so, that one turns with how the other faces, whatever their own character
        // does. The other one turns while it is out, and the way in turns with them as the two are drawn; their own character stays as it was.
        using var guest = new ThrustTwo(way);
        guest.Two.Layer.Guest.Begin("1", "0", onFeet: true);
        guest.Two.Places = true;
        for (var s = 0f; s < 5f; s += Dt)
            guest.Frame();
        for (var till = 4f; till > 0.5f * Dt; till -= Dt)
            guest.Frame(new StrokeCue(true, till, PullOut: true), isIn: till > 0.8f);
        for (var since = 0f; since < 2f; since += Dt)
            guest.Frame(new StrokeCue(On: true, Since: since, PullOut: true), isIn: false);
        var guestWas = guest.Two.Members[1].DrawnWay;
        guest.Two.Fakes[1].Place(new Vector3(3f, 0.2f, -2f), 130f, 1.08f);
        for (var since = 2f; since < 2.5f; since += Dt)
            guest.Frame(new StrokeCue(On: true, Since: since, PullOut: true), isIn: false);
        var (guestNow, guestQuarter) = (guest.Two.Members[1].DrawnWay, Vector3.Transform(guestWas, Quaternion.CreateFromAxisAngle(Vector3.UnitY, 90f * MathF.PI / 180f)));
        t.Check($"last thrust, layer: drawn where a pair stands, the user is told the way out as the two are drawn: that one turns 90 degrees while it is out, and the way turns with them ({Vector3.Distance(guestNow, guestQuarter) * 1000f:F2} mm off a quarter turn, {guestWas.Length() * 100f:F1} cm long)",
            guest.Two.Layer.Thrusts && guest.Two.Layer.Guest.Shows && guestWas.Length() > 0.03f && Vector3.Distance(guestNow, guestQuarter) < 2e-3f);

        // The parts are swapped while it is out: it knows nothing of the new ones, and the two are as they would be without it.
        outs.Two.Swap();
        twin.Two.Swap();
        var swapped = false;
        for (var since = 2.5f; since < 4.5f; since += Dt)
        {
            swapped |= outs.Frame(new StrokeCue(On: true, Since: since, PullOut: true), isIn: false);
            twin.Frame(new StrokeCue(On: true, Since: since, PullOut: true), isIn: false);
        }

        t.Check($"last thrust, layer: a swap of the parts ends it, and nobody stays drawn away ({Off(outs.Two.Bones(1), twin.Two.Bones(1)) * 1000f:F2} mm off, told {outs.Two.Members[0].DrawnWay.Length() * 1000f:F2} and {outs.Two.Members[1].DrawnWay.Length() * 1000f:F2} mm)",
            !swapped && Off(outs.Two.Bones(1), twin.Two.Bones(1)) < 1e-3f && outs.Two.Members[0].DrawnWay == Vector3.Zero && outs.Two.Members[1].DrawnWay == Vector3.Zero);

        // The way in goes straight down, and the other one lies underneath: nobody is moved here either. The user, who gives, is told upward, and the one underneath downward, which
        // the engine never does to somebody who lies.
        using var over = new ThrustTwo(-Vector3.UnitY);
        using var overTwin = new ThrustTwo(Vector3.Zero);
        for (var s = 0f; s < 5f; s += Dt)
        {
            over.Frame();
            overTwin.Frame();
        }

        for (var till = 4f; till > 0.5f * Dt; till -= Dt)
        {
            over.Frame(new StrokeCue(true, till, PullOut: true), isIn: till > 0.8f);
            overTwin.Frame(new StrokeCue(true, till, PullOut: true), isIn: till > 0.8f);
        }

        for (var since = 0f; since < 2f; since += Dt)
        {
            over.Frame(new StrokeCue(On: true, Since: since, PullOut: true), isIn: false);
            overTwin.Frame(new StrokeCue(On: true, Since: since, PullOut: true), isIn: false);
        }

        var (lifted, lowered) = (over.Two.Members[0].DrawnWay, over.Two.Members[1].DrawnWay);
        var (above, under) = (Off(over.Two.Bones(0), overTwin.Two.Bones(0)), Off(over.Two.Bones(1), overTwin.Two.Bones(1)));
        t.Check($"last thrust, layer: where the way in goes straight down onto the other one, pulled out the user is told {lifted.Y * 100f:F1} cm up ({MathF.Sqrt(lifted.X * lifted.X + lifted.Z * lifted.Z) * 1000f:F2} mm to the side) and the one underneath {-lowered.Y * 100f:F1} cm down; neither is moved as a whole ({above * 1000f:F2} and {under * 1000f:F2} mm off)",
            over.Two.Layer.Thrusts && lifted.Y is > 0.03f and < 0.05f && MathF.Abs(lifted.X) + MathF.Abs(lifted.Z) < 1e-3f && Vector3.Distance(lowered, -lifted) < 1e-5f && above < 1e-4f && under < 1e-4f);
    }
}
