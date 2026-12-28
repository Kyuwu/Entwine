using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Tests;

internal static partial class AnimsPlayTests
{
    /// <summary> After a climax the two rest (<see cref="LastThrust.Rests"/>): held where the last thrust ended for as long as they like, never quite still, and out of it slowly. </summary>
    private static void Rests(T t)
    {
        const float Dt = ThrustRun.Dt;
        var most = 0.10f;

        // Five minutes of it, at the pace a round has then, and time standing still for a while in the middle.
        var run = new ThrustRun();
        run.Until(0.25);
        run.Climaxes(Climax.ClimaxFor);
        var restedInIt = run.Thrust.Rests;
        run.Pace = Climax.AfterSpeed;
        var (least, travels, low, high, all, rests) = (float.MaxValue, 0.0, double.MaxValue, double.MinValue, true, true);
        var landed = run.Lands;
        run.TakeJolt();
        for (var since = Climax.ClimaxFor; since < 300f; since += Dt)
        {
            var was = run.Clock;
            all &= run.Frame(new StrokeCue(On: true, Since: since));
            rests &= run.Thrust is { Rests: true, Rested: true, Holding: true };
            least = MathF.Min(least, run.Depth);
            travels += Math.Abs(run.Clock - was);
            (low, high) = (Math.Min(low, run.Clock), Math.Max(high, run.Clock));
        }

        var (restJolt, heldAt) = (run.TakeJolt(), run.Clock);
        t.Check($"rest: after the climax it stays where the last thrust ended, for five minutes and more: never under {least * 100f:F1} cm of {most * 100f:F0}, on within {(high - low) * 1000.0:F0} ms of the animation, with no jolt ({restJolt:F1} a second); and never quite still ({travels:F1} s of it gone there and back in all)",
            all && rests && !restedInIt && least > most - 0.012f && high - low < 0.12 && travels > 1.5 && restJolt < 4.0 && run.Lands == landed);

        Rocks(t);

        // They go on: slowly, forward, at the pace of a round begun again, and no faster than that.
        run.Pace = IntimatePace.Of(IntimatePace.Again);
        var lag = run.Thrust.Lags(run.Pace);
        var (freed, back, fastest, half) = (-1f, 0.0, 0.0, -1f);
        var goneIn = new double[4];
        for (var s = 0f; s < 6f; s += Dt)
        {
            var was = run.Clock;
            if (!run.Frame(default) && freed < 0f)
                freed = s;
            var pace = (run.Clock - was) / Dt;
            (back, fastest) = (Math.Min(back, pace), Math.Max(fastest, pace));
            if (half < 0f && pace > 0.5 * run.Pace)
                half = s;
            if (s < goneIn.Length)
                goneIn[(int)s] += run.Clock - was;
        }

        var fellBehind = 6.0 * run.Pace - (run.Clock - heldAt);
        t.Check($"rest: when the two go on the animation begins again slowly: {string.Join(", ", goneIn.Select(g => $"{g * 1000.0:F0}"))} ms of it in the first seconds, half its pace after {half:F1} s and all of it after {freed:F1} s, never back and never faster than it is to go ({fastest / run.Pace:F2} of that), with no jolt ({run.TakeJolt():F1} a second)",
            freed is > 2.3f and < 2.7f && half is > 1f and < 1.6f && back > -0.03 && fastest <= 1.001 * run.Pace && goneIn[0] < 0.25 * run.Pace && goneIn[1] < goneIn[2] && !run.Thrust.On);
        t.Check($"rest: how far it falls behind by that is known before, for the clock two screens share ({lag * 1000.0:F0} ms, and it was {fellBehind * 1000.0:F0})", lag > 0.5 && Math.Abs(lag - fellBehind) < 0.03 && run.Thrust.Lags(1f) == 0.0);

        // Said halfway through the letting go as well: what is still to come of it.
        var midway = new ThrustRun();
        midway.Until(0.25);
        midway.Climaxes(Climax.ClimaxFor + 3f);
        midway.Pace = 0.6f;
        for (var s = 0f; s < 1f; s += Dt)
            midway.Frame(default);
        var (lagThen, clockThen) = (midway.Thrust.Lags(0.6f), midway.Clock);
        for (var s = 0f; s < 4f; s += Dt)
            midway.Frame(default);
        var fell = 4.0 * 0.6 - (midway.Clock - clockThen);
        t.Check($"rest: and a second into that as well ({lagThen * 1000.0:F0} ms to come, {fell * 1000.0:F0} came)", lagThen > 0.1 && Math.Abs(lagThen - fell) < 0.03);

        // The other end picked while they rest: it goes there slowly, and stays there; and back in the same way.
        var picks = new ThrustRun();
        picks.Until(0.25);
        picks.Climaxes(Climax.ClimaxFor);
        picks.Pace = Climax.AfterSpeed;
        var time = Climax.ClimaxFor;
        (float Depth, double Fastest, float Took) Rest(float seconds, bool pullOut)
        {
            var (quickest, there) = (0.0, -1f);
            for (var s = 0f; s < seconds; s += Dt, time += Dt)
            {
                var was = picks.Clock;
                picks.Frame(new StrokeCue(On: true, Since: time, PullOut: pullOut));
                quickest = Math.Max(quickest, Math.Abs(picks.Clock - was) / Dt);
                if (there < 0f && (pullOut ? picks.Depth < 0.03f : picks.Depth > 0.088f))
                    there = s;
            }

            return (picks.Depth, quickest, there);
        }

        Rest(5f, false);
        var (goesOut, goesIn) = (Rest(5f, true), Rest(5f, false));
        t.Check($"rest: with Pull out picked meanwhile it goes out in {goesOut.Took:F1} s, no faster than {goesOut.Fastest:F2} of time, and rests there ({goesOut.Depth * 100f:F1} cm); taken back it goes in again in {goesIn.Took:F1} s ({goesIn.Depth * 100f:F1} cm, {goesIn.Fastest:F2})",
            goesOut is { Depth: < 0.03f, Took: > 0.4f and < 3f, Fastest: < 0.75 } && goesIn is { Depth: > 0.085f, Took: > 0.4f and < 3f, Fastest: < 0.75 } && picks.Thrust.Rests);

        // Nothing in for a while, as where one of them is drawn anew: they rest on.
        var gone = new ThrustRun();
        gone.Until(0.25);
        gone.Climaxes(Climax.ClimaxFor + 1f);
        gone.Deep = _ => float.NaN;
        var stayed = true;
        for (var s = 0f; s < 5f; s += Dt)
            stayed &= gone.Frame(new StrokeCue(On: true, Since: Climax.ClimaxFor + 1f + s));
        t.Check("rest: somebody who is drawn anew meanwhile, with nothing in for five seconds, is still at rest after it", stayed && gone.Thrust.Rests);

        // Nothing was known of its strokes at the climax, or this screen only sees them now: it comes to rest by itself, at its own pace, if it may.
        var joins = new List<string>();
        var ok = true;
        foreach (var (pace, period) in new[] { (Climax.AfterSpeed, 0.8), (1f, 0.8), (Climax.AfterSpeed, 1.4), (0.3f, 0.3), (0.3f, 2.4) })
        {
            var comes = new ThrustRun { Pace = pace, Deep = c => DeepAt(c, period) };
            comes.Thrust.MayJoin = true;
            var (took, at, deep, forward) = (-1f, -1f, float.MaxValue, 0.0);
            for (var s = 0f; s < 60f; s += Dt)
            {
                var has = comes.Frame(new StrokeCue(On: true, Since: Climax.ClimaxFor + 2f + s));
                took = has && took < 0f ? s : took;
                // How fast it went there: once it rests it goes in and back a little, which is no way anywhere.
                if (comes.Thrust.Rests && at < 0f)
                    (at, forward) = (s, comes.Forward);
                if (at >= 0f && s > at + 1f)
                    deep = MathF.Min(deep, comes.Depth);
            }

            var strokes = took * pace / period;
            ok &= took > 0f && at > took && strokes < 6.0 && deep > most - 0.014f && comes is { Lands: 0, Back: < 0.02 } && forward <= 1.3 * pace * Dt && comes.Jolt < 6.0;
            joins.Add($"{period:F1} s at {pace:F1}: after {strokes:F1} strokes, {deep * 100f:F1} cm, at {forward / Dt / pace:F2} of its pace at the most, back {comes.Back / Dt:F2}, {comes.Jolt:F1} a second");
        }

        var may = new ThrustRun();
        for (var s = 0f; s < 20f; s += Dt)
            may.Frame(new StrokeCue(On: true, Since: Climax.ClimaxFor + s));
        t.Check($"rest: where there was no last thrust it comes to rest at a deep end by itself, no faster than it goes and with no hit told ({string.Join("; ", joins)}); and only where it may", ok && !may.Thrust.On);

        // On its way to that rest they go on: it lets go as from any last thrust that is called off.
        var off = new ThrustRun { Pace = Climax.AfterSpeed };
        off.Thrust.MayJoin = true;
        for (var s = 0f; !off.Thrust.On && s < 60f; s += Dt)
            off.Frame(new StrokeCue(On: true, Since: Climax.ClimaxFor + s));
        for (var s = 0f; s < 0.5f; s += Dt)
            off.Frame(new StrokeCue(On: true, Since: Climax.ClimaxFor + 20f + s));
        var (onItsWay, letGo) = (off.Thrust is { On: true, Rested: false }, -1f);
        for (var s = 0f; s < 3f; s += Dt)
            letGo = !off.Frame(default) && letGo < 0f ? s : letGo;
        t.Check($"rest: and called off on the way there it goes on within {letGo:F2} s", onItsWay && letGo is > 0.5f and < 1.2f && off.Jolt < 6.0);
    }

    /// <summary> While they rest the animation goes on a little (<see cref="LastThrust.Rocks"/>): in all the way and back, slowly, by no more than it eased back between the pulses
    /// of the climax, no two alike; the same on two screens; and never further back than that, whatever the strokes are like and however it came to rest. </summary>
    private static void Rocks(T t)
    {
        const float Dt = ThrustRun.Dt;

        // What a rest shows of it, on strokes of 8 cm in 0.8 s and from the third second on: every time it is in all the way again after it was back by a millimetre and more.
        static (int Count, float Least, float Most, float Shortest, float Longest, float Quickest, float Top) Seen(ThrustRun run, float seconds, float from = float.NaN)
        {
            from = float.IsNaN(from) ? Climax.ClimaxFor : from;
            var depths = new List<float>();
            for (var since = from; since < from + seconds; since += Dt)
            {
                run.Frame(new StrokeCue(On: true, Since: since));
                depths.Add(run.Depth);
            }

            var (first, top) = ((int)(3f / Dt), 0f);
            for (var i = first; i < depths.Count; i++)
                top = MathF.Max(top, depths[i]);
            var (count, least, most, shortest, longest, quickest) = (0, float.MaxValue, 0f, float.MaxValue, 0f, 0f);
            var (lowest, inAt) = (float.MaxValue, -1);
            for (var i = first; i < depths.Count; i++)
            {
                quickest = MathF.Max(quickest, MathF.Abs(depths[i] - depths[i - 1]) / Dt);
                lowest = MathF.Min(lowest, depths[i]);
                if (!(depths[i] > top - 0.0005f) || !(lowest < top - 0.001f))
                    continue;
                if (inAt >= 0)
                {
                    var took = (i - inAt) * Dt;
                    (count, least, most, shortest, longest) = (count + 1, MathF.Min(least, top - lowest), MathF.Max(most, top - lowest), MathF.Min(shortest, took), MathF.Max(longest, took));
                }

                (lowest, inAt) = (float.MaxValue, i);
            }

            return (count, least, most, shortest, longest, quickest, top);
        }

        var run = new ThrustRun();
        run.Until(0.25);
        run.Climaxes(Climax.ClimaxFor);
        run.Pace = Climax.AfterSpeed;
        var rest = Seen(run, 180f);
        t.Check(FormattableString.Invariant($"rest: and it goes on a little there: in three minutes it is in all the way and back {rest.Count} times, back by {rest.Least * 1000f:F1} to {rest.Most * 1000f:F1} mm of a stroke of 80, one taking {rest.Shortest:F1} to {rest.Longest:F1} s, at {rest.Quickest * 100f:F1} cm a second at the most"),
            rest is { Count: > 50 and < 100, Least: > 0.003f, Most: > 0.008f and < 0.0125f, Shortest: > 1.4f, Longest: < 3.6f, Quickest: < 0.04f } && rest.Longest - rest.Shortest > 0.4f && rest.Most - rest.Least > 0.002f && run.Thrust.Rests);

        // The same on a screen that came to its rest another way, a moment later and on another stroke: by the round's time, which both have.
        var (one, other) = (new ThrustRun(), new ThrustRun());
        one.Until(0.25);
        other.Until(0.6, 4.3f);
        one.Climaxes(Climax.ClimaxFor);
        other.Climaxes(Climax.ClimaxFor);
        (one.Pace, other.Pace) = (Climax.AfterSpeed, Climax.AfterSpeed);
        var apart = 0f;
        for (var since = Climax.ClimaxFor; since < Climax.ClimaxFor + 60f; since += Dt)
        {
            one.Frame(new StrokeCue(On: true, Since: since));
            other.Frame(new StrokeCue(On: true, Since: since));
            if (since > Climax.ClimaxFor + 3f)
                apart = MathF.Max(apart, MathF.Abs(one.Depth - other.Depth));
        }

        t.Check(FormattableString.Invariant($"rest: two screens that came to it on another stroke each show the same of it, {apart * 1000f:F1} mm apart at the most"), apart < 0.002f && one.Thrust.Rests && other.Thrust.Rests);

        // Whatever the strokes are like: short ones, slow ones, ones that are in all at once at the end, and ones that are deep for most of their time. Never further back than between
        // the pulses, and where there is something to show, it shows.
        var (ok, says) = (true, new List<string>());
        foreach (var (name, period, inFor, shallow, sharp) in new[] { ("short", 0.5, 0.5, 0.07f, 1.0), ("slow", 2.4, 0.5, 0.02f, 1.0), ("in all at once", 0.9, 0.5, 0.02f, 3.0), ("deep for long", 1.0, 0.5, 0.02f, 0.35), ("quick in, slow out", 0.8, 0.25, 0.03f, 1.0) })
        {
            float Deep(double clock)
            {
                var part = clock / period - Math.Floor(clock / period);
                var share = part < inFor ? part / inFor : 1.0 - (part - inFor) / (1.0 - inFor);
                return shallow + (0.10f - shallow) * (float)Math.Pow(0.5 - 0.5 * Math.Cos(Math.PI * share), sharp);
            }

            var shaped = new ThrustRun { Deep = Deep };
            for (var s = 0f; s < 12f; s += Dt)
                shaped.Frame(default);
            shaped.Climaxes(Climax.ClimaxFor);
            shaped.Pace = Climax.AfterSpeed;
            var seen = Seen(shaped, 60f);
            var press = Math.Clamp(0.12f * (0.10f - shallow), 0.005f, 0.012f);
            ok &= shaped.Thrust.Rests && seen.Count > 12 && seen.Most < press + 0.0015f && seen.Most > 0.4f * press && seen.Top > 0.097f;
            says.Add(FormattableString.Invariant($"{name}: {seen.Count} times, back by {seen.Least * 1000f:F1} to {seen.Most * 1000f:F1} mm, {press * 1000f:F0} between the pulses"));
        }

        t.Check($"rest: whatever the strokes are like, it goes back no further than between the pulses of the climax, and far enough to show ({string.Join("; ", says)})", ok);

        // Where nothing was seen of how the plug came in, how far back that is on the animation's clock is a guess: it sees by the plug that it is too far, and goes less far from there on.
        var blind = new ThrustRun { Pace = Climax.AfterSpeed, Deep = c => DeepAt(c, 1.4) };
        blind.Thrust.MayJoin = true;
        var rested = -1f;
        for (var s = 0f; s < 40f && rested < 0f; s += Dt)
        {
            blind.Frame(new StrokeCue(On: true, Since: Climax.ClimaxFor + 2f + s));
            rested = blind.Thrust.Rests ? s : rested;
        }

        // A plug that reads as far out for a frame or two, every few seconds, as where somebody is drawn anew: it goes on as before, and does not give the movement up for it.
        var dips = new ThrustRun();
        dips.Until(0.25);
        dips.Climaxes(Climax.ClimaxFor);
        dips.Pace = Climax.AfterSpeed;
        var (frame, real) = (0, dips.Deep);
        dips.Deep = c => frame % 400 is 0 or 1 ? real(c) - 0.03f : real(c);
        var (steady, dipped) = (true, new List<float>());
        for (var since = Climax.ClimaxFor; since < Climax.ClimaxFor + 180f; since += Dt, frame++)
        {
            steady &= dips.Frame(new StrokeCue(On: true, Since: since));
            dipped.Add(real(dips.Clock));
        }

        var (third, lastThird) = (dipped.Count / 3, 0f);
        for (var i = 2 * third; i < dipped.Count; i++)
            lastThird = MathF.Max(lastThird, 0.10f - dipped[i]);
        t.Check(FormattableString.Invariant($"rest: a plug that reads as elsewhere for two frames now and then does not end it: in the third minute it still goes back by {lastThird * 1000f:F1} mm"),
            steady && lastThird is > 0.006f and < 0.0125f && dips.Thrust.Rests);

        var late = Seen(blind, 60f, Climax.ClimaxFor + 2f + rested);
        t.Check(FormattableString.Invariant($"rest: come to rest with no last thrust before it, it does the same ({late.Count} times in a minute, back by {late.Least * 1000f:F1} to {late.Most * 1000f:F1} mm)"),
            rested > 0f && late is { Count: > 12, Most: < 0.0135f and > 0.004f } && blind.Thrust.Rests);
    }

    /// <summary> However it came to the rest: the other end picked before the climax and taken back in it, time that stood still on the way there or through all of the next round. </summary>
    private static void RestsHowever(T t)
    {
        const float Dt = ThrustRun.Dt;
        var most = 0.10f;

        // The other end picked before the climax, and taken back while they rest, sooner or later: in deep, slowly, and there it stays. Also with nothing to be seen of the depth for a while.
        var (ok, says) = (true, new List<string>());
        foreach (var (rested, blind, period) in new[] { (0.5f, 0f, 0.8), (6f, 0f, 0.8), (60f, 1f, 0.8), (6f, 0.5f, 2.2) })
        {
            var run = new ThrustRun { Deep = c => DeepAt(c, period) };
            for (var s = 0f; s < 12f; s += Dt)
                run.Frame(default);
            run.Climaxes(Climax.ClimaxFor, pullOut: true);
            run.Pace = Climax.AfterSpeed;
            var since = Climax.ClimaxFor;
            for (var s = 0f; s < rested; s += Dt)
                run.Frame(new StrokeCue(On: true, Since: since += Dt, PullOut: true));
            var (out1, there, quickest, stays) = (run.Depth, -1f, 0.0, float.MaxValue);
            for (var s = 0f; s < 14f; s += Dt)
            {
                var was = run.Clock;
                var deep = run.Deep;
                run.Deep = s < blind ? _ => float.NaN : c => DeepAt(c, period);
                run.Frame(new StrokeCue(On: true, Since: since += Dt));
                quickest = Math.Max(quickest, Math.Abs(run.Clock - was) / Dt);
                var depth = DeepAt(run.Clock, period);
                there = depth > most - 0.004f && there < 0f ? s : there;
                stays = there >= 0f && s > there + 1f ? MathF.Min(stays, depth) : stays;
            }

            ok &= out1 < 0.035f && there is > 0.2f and < 6f && stays > most - 0.014f && quickest < 0.8 && run.Thrust.Rests;
            says.Add($"after {rested:F0} s in {there:F1} s, never under {stays * 100f:F1} cm then, at {quickest:F2} of time at the most");
        }

        t.Check($"rest: Pull out picked before the climax and taken back while they rest, it goes in deep and stays there ({string.Join("; ", says)})", ok);

        // Time stands still on the way to the climax, or in it, and goes on in the rest: it gets there all the same, or goes on and tries once more.
        (ok, says) = (true, []);
        foreach (var (stops, period) in new[] { (1.5f, 0.8), (0.9f, 0.8), (0.4f, 0.8), (1.4f, 2.0), (-0.1f, 0.8) })
        {
            var run = new ThrustRun { Deep = c => DeepAt(c, period) };
            run.Thrust.MayJoin = true;
            for (var s = 0f; s < 12f; s += Dt)
                run.Frame(default);
            for (var till = 4f; till > stops; till -= Dt)
                run.Frame(till > 0f ? new StrokeCue(true, till) : new StrokeCue(On: true, Since: -till));
            for (var s = 0f; s < 0.5f; s += Dt)
                run.Frame(new StrokeCue(On: true, Since: Climax.ClimaxFor + s), 0f);
            run.Pace = Climax.AfterSpeed;
            var (there, stays, since) = (-1f, float.MaxValue, Climax.ClimaxFor + 1f);
            for (var s = 0f; s < 45f; s += Dt)
            {
                run.Frame(new StrokeCue(On: true, Since: since += Dt));
                there = run.Thrust.Rests && there < 0f ? s : there;
                stays = there >= 0f && s > there + 1f ? MathF.Min(stays, run.Depth) : stays;
            }

            ok &= there >= 0f && stays > most - 0.014f && run.Thrust.Rests;
            says.Add($"{stops:F1} s before: at rest after {there:F1} s, never under {stays * 100f:F1} cm then");
        }

        t.Check($"rest: where time stood still from before the climax until they rest, they rest deep all the same ({string.Join("; ", says)})", ok);

        // They rest, time stands still, and meanwhile the round goes on into its next climax: that is no rest.
        var next = new ThrustRun();
        next.Until(0.25);
        next.Climaxes(Climax.ClimaxFor + 2f);
        var before = next.Thrust.Rests;
        for (var s = 0f; s < 0.5f; s += Dt)
            next.Frame(new StrokeCue(On: true, Since: Climax.ClimaxFor + 2f + s), 0f);
        next.Frame(new StrokeCue(On: true, Since: 1f));
        var inIt = next.Thrust is { On: true, Rests: false, Rested: false };
        for (var since = 1f; since < Climax.ClimaxFor + 1f; since += Dt)
            next.Frame(new StrokeCue(On: true, Since: since));
        t.Check("rest: another climax that began while time stood still is none, and after it they rest again", before && inIt && next.Thrust.Rests);

        // Where it cannot be deep it does not go on trying: twice, and then the animation goes on as it is.
        var shallow = new ThrustRun { Pace = Climax.AfterSpeed };
        shallow.Thrust.MayJoin = true;
        var (tries, was2) = (0, false);
        for (var s = 0f; s < 120f; s += Dt)
        {
            shallow.Deep = shallow.Thrust.On ? _ => 0.02f : c => DeepAt(c);
            var has = shallow.Frame(new StrokeCue(On: true, Since: Climax.ClimaxFor + s));
            tries += has && !was2 ? 1 : 0;
            was2 = has;
        }

        t.Check($"rest: where nothing is deep any more once it is held it tries {tries} times in all and then lets the animation go on", tries is 1 or 2 && !shallow.Thrust.On);
    }

    /// <summary> And on the layer: slow motion, the parts changed by the clock of two, and a partner whose screen does not rest. </summary>
    private static void RestsHoweverOnLayer(T t)
    {
        const float Dt = 1f / 60f;
        var way = Vector3.Normalize(new Vector3(0.6f, 0f, 0.8f));
        static float Comes(ThrustTwo two, float rest)
        {
            for (var s = 0f; s < 5f; s += Dt)
                two.Frame();
            for (var till = 4f; till > 0.5f * Dt; till -= Dt)
                two.Frame(new StrokeCue(true, till));
            var since = 0f;
            for (; since < Climax.ClimaxFor + rest; since += Dt)
                two.Frame(new StrokeCue(On: true, Since: since));
            return since;
        }

        // Slower than any pace it reckons with, for a while: they rest on.
        using var slow = new ThrustTwo(way);
        var since = Comes(slow, 3f);
        var rests = true;
        slow.Two.Layer.Shared = 0.15f;
        for (var s = 0f; s < 6f; s += Dt)
        {
            slow.Frame(new StrokeCue(On: true, Since: since += Dt));
            rests &= slow.Two.Layer.Rests && slow.Two.Members.All(m => m.Spent);
        }

        // The same all through the end of a climax: it lets go then, and comes to rest once they do.
        using var through = new ThrustTwo(way);
        for (var s = 0f; s < 5f; s += Dt)
            through.Frame();
        for (var till = 4f; till > 0.5f * Dt; till -= Dt)
            through.Frame(new StrokeCue(true, till));
        for (var s = 0f; s < Climax.ClimaxFor + 60f; s += Dt)
        {
            through.Two.Layer.Shared = s < 3f ? 1f : s < Climax.ClimaxFor + 2f ? 0.12f : 0.3f;
            through.Frame(new StrokeCue(On: true, Since: s));
        }

        t.Check("rest, layer: in slow motion they rest on, and where that went on through the end of the climax they come to rest after it", rests && through.Two.Layer.Rests);

        // The parts changed while they rest, by the clock of two that ran on meanwhile, wherever that is by then.
        var (came, of) = (0, 0);
        for (var off = -4.0; off <= 4.0; off += 1.0)
        {
            using var swaps = new ThrustTwo(way);
            since = Comes(swaps, 4f);
            swaps.Two.Begin(goesOn: true);
            var now = 1000.0;
            var beat = new AnimBeat((long)now, swaps.Two.Layer.Clock + off, Climax.AfterSpeed);
            for (var s = 0f; s < 40f; s += Dt, now += 1000.0 * Dt)
            {
                var layer = swaps.Two.Layer;
                layer.Shared = MathF.Max(0f, layer.Thrusts || layer.ToRest ? beat.Speed : beat.Toward(layer.Soon, (long)now, layer.Round));
                swaps.Frame(new StrokeCue(On: true, Since: since += Dt));
            }

            (came, of) = (came + (swaps.Two.Layer.Rests ? 1 : 0), of + 1);
        }

        t.Check($"rest, layer: the parts changed meanwhile, they come to rest again wherever the clock of the two is by then ({came} of {of})", came == of);

        // One of the two screens does not rest for a moment, or its word comes late: once both do, this one comes to rest all the same. Not one that began after the climax.
        var late = new List<bool>();
        foreach (var (without, anew) in new[] { (0.5f, false), (8f, false), (0.5f, true) })
        {
            using var waits = new ThrustTwo(way);
            since = Comes(waits, 3f);
            if (anew)
                waits.Two.Begin();
            for (var s = 0f; s < 50f; s += Dt)
            {
                var times = new IntimateTimes(IntimatePhase.After, false, 3f + s, 0f, 0f, 0f);
                waits.Two.Layer.Afterwards = true;
                waits.Frame(LastThrust.CueOf(times, false, rests: s >= without));
            }

            late.Add(waits.Two.Layer.Rests);
        }

        t.Check($"rest, layer: where the other screen does not rest for a while, or its word comes late, this one comes to rest once both do ({string.Join(", ", late)}: the last is another animation, begun meanwhile)", late is [true, true, false]);

        // What each screen says of it to the other: read back as it was said, nothing in what an older one says, and nothing an older one would read.
        Span<byte> record = stackalloc byte[IntimateWire.Bytes];
        var flow = new IntimateShared(7, 3, true, -9000, Mine: true, KnowsFinish: true, SaysRock: true, Rocks: true);
        IntimateWire.Write(record, IntimateWire.Says.On, flow with { Rests = true }, default);
        var read = IntimateWire.TryRead(record, out _, out var heard, out _) && heard is { Rests: true, SaysRock: true, Rocks: true, Rev: 7 };
        IntimateWire.Write(record, IntimateWire.Says.On, flow, default);
        var none = IntimateWire.TryRead(record, out _, out heard, out _) && !heard.Rests && record[8] == 0;
        RoundWire.Write(record, IntimateWire.Says.On, flow with { Rests = true }, RoundWire.Has.Gives | RoundWire.Has.Rests, 0x01020304);
        var round = RoundWire.TryRead(record, out _, out heard, out var has, out var with) && !heard.Rests && has == (RoundWire.Has.Gives | RoundWire.Has.Rests) && with == 0x01020304;
        t.Check("rest: that a screen rests is said to the partner and to whoever watches, and one from before says nothing of it", read && none && round);
    }

    /// <summary> How somebody breathes who is worn out (<see cref="Breather"/>): no two breaths alike, each part of the body in its own time, soft at every frame rate, and never over. </summary>
    private static void Breathes(T t)
    {
        const float Dt = 1f / 60f;
        // When each breath was at its highest and how high, by the chest; and when the shoulders and the head were at theirs.
        static List<(float At, float Top, float Shoulders, float Head)> Tops(uint seed, float seconds, float dt)
        {
            var breath = Breather.Begin(seed);
            var tops = new List<(float At, float Top, float Shoulders, float Head)>();
            var (number, chest, shoulders, head) = (0, (At: 0f, Top: 0f), (At: 0f, Top: 0f), (At: 0f, Top: 0f));
            for (var s = 0f; s < seconds; s += dt)
            {
                breath.Step(dt);
                if (breath.Breaths != number)
                {
                    tops.Add((chest.At, chest.Top, shoulders.At - chest.At, head.At - chest.At));
                    (number, chest, shoulders, head) = (breath.Breaths, (s, 0f), (s, 0f), (s, 0f));
                }

                chest = breath.Chest > chest.Top ? (s, breath.Chest) : chest;
                shoulders = breath.Shoulders > shoulders.Top ? (s, breath.Shoulders) : shoulders;
                head = breath.Head > head.Top ? (s, breath.Head) : head;
            }

            return tops;
        }

        static float Spread(IEnumerable<float> of)
        {
            var all = of.ToArray();
            var mean = all.Average();
            return MathF.Sqrt(all.Average(v => (v - mean) * (v - mean))) / mean;
        }

        var (ok, says) = (true, new List<string>());
        for (var seed = 0u; seed < 12; seed++)
        {
            var tops = Tops(seed, 240f, Dt);
            var calm = tops.Where(b => b.At > 60f).ToArray();
            var (gaps, first) = (calm.Zip(calm.Skip(1), (a, b) => b.At - a.At).ToArray(), tops.Count(b => b.At < 10f));
            var (longer, deeper) = (Spread(gaps), Spread(calm.Select(b => b.Top)));
            var (shoulders, head) = (calm.Average(b => b.Shoulders), calm.Average(b => b.Head));
            ok &= first is >= 6 and <= 13 && calm.Length is > 55 and < 100 && longer is > 0.12f and < 0.5f && deeper is > 0.07f and < 0.4f && calm.All(b => b.Top is > 0.12f and < 1f) && shoulders > 0.03f && head > shoulders;
            if (seed < 3)
                says.Add($"{first} in the first ten seconds, {calm.Length} in the last three minutes, their length {longer * 100f:F0} % and their depth {deeper * 100f:F0} % apart, the shoulders {shoulders * 1000f:F0} and the head {head * 1000f:F0} ms after the chest");
        }

        t.Check($"worn out: no breath is like the one before it, it calms down and never stops, and the shoulders and the head come after the chest ({string.Join("; ", says)})", ok);

        // Another one is another way to breathe, and the same one the same again, at any frame rate.
        var (one, again, other) = (Tops(3, 30f, Dt), Tops(3, 30f, Dt), Tops(4, 30f, Dt));
        var rates = new[] { 30f, 144f }.Select(fps => Tops(3, 30f, 1f / fps)).ToArray();
        var off = rates.Max(r => r.Zip(one, (a, b) => MathF.Max(MathF.Abs(a.At - b.At), MathF.Abs(a.Top - b.Top))).Max());
        var apart = one.Zip(other, (a, b) => MathF.Abs(a.At - b.At)).Max();
        t.Check($"worn out: the same at 30 and 144 frames a second as at 60 (within {off:F3}), and two never breathe alike ({apart:F1} s apart at the most)", one.SequenceEqual(again) && off < 0.12f && apart > 0.4f && rates.All(r => Math.Abs(r.Count - one.Count) <= 1));

        // Nothing in it is sudden: how fast each part goes, and how fast that changes, for a part that goes all the way in a breath.
        var (fastest, sudden, least, most) = (0f, 0f, float.MaxValue, float.MinValue);
        for (var seed = 0u; seed < 12; seed++)
        {
            var breath = Breather.Begin(seed);
            var (was, speed) = (new float[4], new float[4]);
            for (var s = 0f; s < 60f; s += Dt)
            {
                breath.Step(Dt);
                float[] now = [breath.Chest, breath.Shoulders, breath.Head, breath.Leans];
                for (var i = 0; i < 4; i++)
                {
                    var pace = (now[i] - was[i]) / Dt;
                    if (s > 0.1f)
                        (fastest, sudden) = (MathF.Max(fastest, MathF.Abs(pace)), MathF.Max(sudden, MathF.Abs(pace - speed[i]) / Dt));
                    (was[i], speed[i]) = (now[i], pace);
                }

                (least, most) = (MathF.Min(least, breath.Chest), MathF.Max(most, breath.Chest));
            }
        }

        var held = Breather.Begin(5);
        held.Step(0.5f);
        var stood = held.Chest;
        held.Step(0f);
        held.Step(float.NaN);
        t.Check($"worn out: nothing in it is sudden ({fastest:F1} of a breath a second at the most, changing by {sudden:F0}), it stays between {least:F2} and {most:F2}, and where time stands still so does the breath", fastest < 5f && sudden < 90f && least > -0.02f && most < 1.1f && held.Chest == stood);
    }

    /// <summary> What the layer makes of it: who is worn out and for how long, an animation begun meanwhile, whoever comes by later, and two screens that go on together. </summary>
    private static void RestsOnLayer(T t)
    {
        const float Dt = 1f / 60f;
        var way = Vector3.Normalize(new Vector3(0.6f, 0f, 0.8f));

        // One round after another up to the rest, and out of it again.
        static float Comes(ThrustTwo two, float rest, Action? each = null)
        {
            for (var s = 0f; s < 5f; s += Dt)
                two.Frame();
            for (var till = 4f; till > 0.5f * Dt; till -= Dt)
                two.Frame(new StrokeCue(true, till));
            var since = 0f;
            for (; since < Climax.ClimaxFor + rest; since += Dt)
            {
                two.Frame(new StrokeCue(On: true, Since: since));
                if (since >= Climax.ClimaxFor + Dt)
                    each?.Invoke();
            }

            return since;
        }

        using var two = new ThrustTwo(way);
        var spent = true;
        var before = false;
        for (var s = 0f; s < 5f; s += Dt)
        {
            two.Frame();
            before |= two.Two.Members.Any(m => m.Spent);
        }

        Comes(two, 10f, () => spent &= two.Two.Members.All(m => m is { Spent: true, SpentTime: 1f }) && two.Two.Layer.Rests);
        var deep = DeepAt(two.Two.Layer.Clock);
        two.Frame();
        two.Frame();
        // What was last said of a climax counts for a few frames.
        for (var k = 0; k < 4; k++)
            two.Frame();
        var over = two.Two.Members.All(m => !m.Spent) && two.Two.Layer is { Rests: false, Rested: true, Thrusts: true };
        for (var s = 0f; s < 3f; s += Dt)
            two.Frame();
        t.Check($"rest, layer: both are worn out for as long as it is held ({deep * 100f:F1} cm deep), not before and not once they go on; and it is told as a rest until the animation goes at its pace again",
            !before && spent && deep > 0.088f && over && two.Two.Layer is { Rested: false, Thrusts: false });

        // Switched off the animation goes on slowly after the climax, as it always did, and nobody is worn out.
        using var without = new ThrustTwo(way);
        without.Two.Layer.LastThrusts = false;
        var (any, clockWas) = (false, 0.0);
        Comes(without, 6f, () => any |= without.Two.Members.Any(m => m.Spent) || without.Two.Layer.Thrusts);
        clockWas = without.Two.Layer.Clock;
        without.Frame(new StrokeCue(On: true, Since: 60f));
        t.Check("rest, layer: with the last thrust switched off the animation goes on, and nobody is worn out", !any && without.Two.Layer.Clock > clockWas);

        // Another animation begun while they rest is another one: it plays. The parts of the same one changed: it comes to rest again.
        using var begins = new ThrustTwo(way);
        var since = Comes(begins, 4f);
        begins.Two.Begin();
        var plays = true;
        for (var s = 0f; s < 20f; s += Dt)
        {
            begins.Frame(new StrokeCue(On: true, Since: since += Dt));
            plays &= !begins.Two.Layer.Thrusts && begins.Two.Members.All(m => !m.Spent);
        }

        using var swaps = new ThrustTwo(way);
        since = Comes(swaps, 4f);
        swaps.Two.Begin(goesOn: true);
        var letsGo = !swaps.Two.Layer.Thrusts;
        for (var s = 0f; s < 20f; s += Dt)
            swaps.Frame(new StrokeCue(On: true, Since: since += Dt));
        t.Check("rest, layer: another animation begun meanwhile plays on; the same one with the parts changed comes to rest again", plays && letsGo && swaps.Two.Layer.Rests && swaps.Two.Members.All(m => m.Spent));

        // Whoever comes by while two pairs rest sees them come to rest, if their screens say that they do.
        var seen = new List<bool>();
        foreach (var says in new[] { true, false })
        {
            using var watched = new ThrustTwo(way);
            watched.Two.Layer.TheyRest = says;
            for (var s = 0f; s < 20f; s += Dt)
                watched.Frame(LastThrust.CueOf(new IntimateTimes(IntimatePhase.After, false, 30f + s, 0f, 0f, 0f), false, says));
            seen.Add(watched.Two.Layer.Rests);
        }

        t.Check("rest, layer: who comes by while two rest sees them come to rest as well, and slowly go on where their own screens do that", seen is [true, false]);

        // Two screens: each holds its own, the one who presses sets the clock of both, and the other one hears of it a moment later. The numbers are those of AnimService.PlayDuo.
        var says2 = new List<string>();
        var together = true;
        foreach (var (late, off) in new[] { (0.1f, 0.0), (0.4f, 0.03), (0.4f, 0.8) })
        {
            using var here = new ThrustTwo(way);
            using var there = new ThrustTwo(way);
            for (var s = 0.0; s < off; s += Dt)
                there.Frame();
            (here.Two.Layer.Shared, there.Two.Layer.Shared) = (1f, 1f);
            Comes(here, 8f);
            Comes(there, 8f);
            var pace = IntimatePace.Of(IntimatePace.Again);
            here.Two.Layer.Pace(true, pace, 1f, pace);
            var now = 1000.0;
            var beat = new AnimBeat((long)now, here.Two.Layer.GoesOnAt, pace);
            var (fastest, slowest) = (0.0, double.MaxValue);
            var apart = 0.0;
            var round = here.Two.Layer.Round;
            for (var s = 0f; s < 12f; s += Dt, now += 1000.0 * Dt)
            {
                foreach (var (two2, heard) in new[] { (here, 0f), (there, late) })
                {
                    var layer = two2.Two.Layer;
                    var was = layer.Clock;
                    layer.Shared = MathF.Max(0f, layer.Thrusts ? beat.Speed : beat.Toward(layer.Soon, (long)now, round));
                    // The cue ages by itself in a few frames: who has not heard yet is still at rest.
                    two2.Frame(s < heard ? new StrokeCue(On: true, Since: Climax.ClimaxFor + 9f + s) : default(StrokeCue));
                    var ran = (layer.Clock - was) / Dt;
                    if (s > 4f)
                        slowest = Math.Min(slowest, ran);
                    fastest = Math.Max(fastest, ran);
                }

                apart = Math.Abs(here.Two.Layer.Clock - there.Two.Layer.Clock);
            }

            var onBeat = Math.Abs(beat.Where((long)now) - here.Two.Layer.Clock);
            together &= fastest <= pace + AnimBeat.CatchUp + 0.02 && apart < 0.05 && onBeat < 0.05 && slowest > 0.4 * pace;
            says2.Add($"heard {late:F1} s late and {off:F2} s off: at {fastest / pace:F2} of the pace at the most, {apart * 1000.0:F0} ms apart and {onBeat * 1000.0:F0} ms off the clock of both after 12 s");
        }

        t.Check($"rest, two screens: they begin again slowly on both, nobody hurries, and they are together ({string.Join("; ", says2)})", together);
    }
}
