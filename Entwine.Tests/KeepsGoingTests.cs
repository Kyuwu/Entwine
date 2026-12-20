using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> A held hand that goes on by itself (HoldRhythm): it takes over the rhythm it was shown, without a jump, and gives the hand back at once. </summary>
internal static class KeepsGoingTests
{
    private const float Fps = 60f, Low = 0.02f, High = 0.16f;

    /// <summary> Shows it a hand moved to and fro round a spot, then held still; every frame's place of the hand comes back. </summary>
    private static List<float> Play(ref HoldRhythm keeps, Func<float, float> asked, float seconds, bool on = true, List<float>? asks = null)
    {
        var places = new List<float>();
        for (var frame = 0; frame < seconds * Fps; frame++)
        {
            var at = asked(frame / Fps);
            keeps.Show(at, 1f / Fps, on);
            keeps.Step(1f / Fps);
            places.Add(keeps.Around(at, Low, High));
            asks?.Add(at);
        }

        return places;
    }

    /// <summary> To and fro by the mouse: <paramref name="length"/> metres every <paramref name="period"/> seconds round a spot, for a while, then still where it is. </summary>
    private static Func<float, float> Shown(float spot, float length, float period, float until)
        => time => spot + 0.5f * length * MathF.Sin(MathF.Tau * MathF.Min(time, until) / period);

    /// <summary> How long one stroke up and down takes in a run of places, by where it crosses its middle going up. </summary>
    private static float PeriodOf(List<float> places)
    {
        var middle = (places.Max() + places.Min()) * 0.5f;
        var ups = Enumerable.Range(1, places.Count - 1).Where(i => places[i - 1] < middle && places[i] >= middle).ToList();
        return ups.Count >= 2 ? (ups[^1] - ups[0]) / (float)(ups.Count - 1) / Fps : 0f;
    }

    public static void Run(T t)
    {
        foreach (var (length, period) in new[] { (0.06f, 0.8f), (0.03f, 0.5f), (0.09f, 1.5f) })
        {
            var keeps = default(HoldRhythm);
            var shown = Play(ref keeps, Shown(0.09f, length, period, period * 3f), period * 3f);
            var wait = Play(ref keeps, _ => 0.09f, HoldRhythm.StillFor + 0.1f);
            var took = keeps.Going;
            var own = Play(ref keeps, _ => 0.09f, 6f);
            var settled = own.Skip(60).ToList();
            var (reach, time) = (settled.Max() - settled.Min(), PeriodOf(settled));
            t.Check($"keeps going, shown {length * 100f:F0} cm every {period:F1} s: it takes over {HoldRhythm.StillFor:F1} s after the mouse stands still, in that rhythm ({reach * 100f:F1} cm every {time:F2} s)",
                took && MathF.Abs(reach - length) < length * 0.2f + 0.004f && MathF.Abs(time - period) < period * 0.15f);

            var all = shown.Concat(wait).Concat(own).ToList();
            var jump = Enumerable.Range(1, all.Count - 1).Max(i => MathF.Abs(all[i] - all[i - 1]));
            var fastest = MathF.PI * length / period / Fps;
            t.Check($"keeps going, shown {length * 100f:F0} cm every {period:F1} s: no jump as it takes over ({jump * 1000f:F1} mm in a frame at the most; the shown strokes' own fastest {fastest * 1000f:F1})", jump < fastest * 1.6f + 0.0005f);

            var asks = new List<float>();
            var back = Play(ref keeps, time => 0.09f + 0.05f * MathF.Min(time, 0.5f), 0.6f, asks: asks);
            var after = (int)(0.25f * Fps);
            var off = Enumerable.Range(after, back.Count - after).Max(i => MathF.Abs(back[i] - asks[i]));
            var step = Enumerable.Range(1, back.Count - 1).Max(i => MathF.Abs(back[i] - back[i - 1]));
            t.Check($"keeps going, shown {length * 100f:F0} cm every {period:F1} s: moved again, the hand is where it is asked within a quarter second ({off * 1000f:F2} mm off after that) without a jump ({step * 1000f:F1} mm in a frame)",
                !keeps.Going && off < 0.0005f && step < 0.006f);
        }

        {
            var keeps = default(HoldRhythm);
            Play(ref keeps, time => 0.05f + 0.04f * MathF.Min(time, 1f), 1.6f);
            var own = Play(ref keeps, _ => 0.09f, 6f);
            t.Check($"keeps going: slid there once and showed no rhythm, the hand holds still ({(own.Max() - own.Min()) * 1000f:F2} mm)", !keeps.Going && own.Max() - own.Min() < 1e-5f && keeps.Said() == Vector3.Zero);
        }

        {
            // Pressed, a wait, then up once and down once: the way down has no turn after it, and the wait is no part of the way up.
            var keeps = default(HoldRhythm);
            float OnceEach(float time) => 0.05f + 0.03f * (1f - MathF.Cos(MathF.Tau * Math.Clamp(time - 2f, 0f, 0.8f) / 0.8f));
            Play(ref keeps, OnceEach, 2.8f);
            Play(ref keeps, _ => 0.05f, HoldRhythm.StillFor + 0.1f);
            t.Check($"keeps going: after a wait, one to and fro is enough, in the rhythm it showed ({keeps.Length * 100f:F1} cm every {keeps.Period:F2} s; shown 6.0 cm every 0.80 s)",
                keeps.Going && MathF.Abs(keeps.Period - 0.8f) < 0.2f && MathF.Abs(keeps.Length - 0.06f) < 0.012f);
        }

        {
            var keeps = default(HoldRhythm);
            Play(ref keeps, time => 0.05f + 0.04f * Math.Clamp(time - 2f, 0f, 1f), 3.6f);
            t.Check("keeps going: after a wait, slid there once, the hand still holds still", !keeps.Going);
        }

        {
            // Slid into place, a rest, then down and up once: the rest is no part of the way down, and the slide does not slow the rhythm.
            var keeps = default(HoldRhythm);
            float Placed(float time) => time < 1.5f ? 0.05f + 0.04f * MathF.Min(time, 1f) : 0.06f + 0.03f * MathF.Cos(MathF.Tau * MathF.Min(time - 1.5f, 0.8f) / 0.8f);
            Play(ref keeps, Placed, 2.3f);
            Play(ref keeps, _ => 0.09f, HoldRhythm.StillFor + 0.1f);
            t.Check($"keeps going: slid into place, rested, then stroked down and up once: it goes on in the stroke's own rhythm ({keeps.Length * 100f:F1} cm every {keeps.Period:F2} s; shown 6.0 cm every 0.80 s)",
                keeps.Going && MathF.Abs(keeps.Period - 0.8f) < 0.2f && MathF.Abs(keeps.Length - 0.06f) < 0.012f);
        }

        {
            // Slid there, a little too far, and settled back a centimetre: that slip back is no stroke.
            var keeps = default(HoldRhythm);
            Play(ref keeps, time => time < 1f ? 0.05f + 0.05f * time : 0.10f - 0.01f * MathF.Min((time - 1f) / 0.2f, 1f), 1.2f);
            var own = Play(ref keeps, _ => 0.09f, 3f);
            t.Check($"keeps going: slid there and settled back a centimetre, the hand holds still ({(own.Max() - own.Min()) * 1000f:F2} mm)", !keeps.Going && own.Max() - own.Min() < 1e-5f);
        }

        {
            // Slow strokes with a rest at each end: the rests are no part of the rhythm, and it still goes on.
            var keeps = default(HoldRhythm);
            float Rests(float time)
            {
                var (lap, at) = ((int)(time / 1.2f), time % 1.2f);
                var along = 0.5f - 0.5f * MathF.Cos(MathF.PI * MathF.Min(at / 0.6f, 1f));
                return 0.05f + 0.06f * (lap % 2 == 0 ? along : 1f - along);
            }

            Play(ref keeps, Rests, 4.8f);
            t.Check($"keeps going: slow strokes with a rest at each end, it goes on in the time the strokes took, without the rests ({keeps.Length * 100f:F1} cm every {keeps.Period:F2} s; shown 6.0 cm, 0.6 s a way)",
                keeps.Going && MathF.Abs(keeps.Period - 1.2f) < 0.3f && MathF.Abs(keeps.Length - 0.06f) < 0.012f);
        }

        {
            var keeps = default(HoldRhythm);
            Play(ref keeps, Shown(0.07f, 0.06f, 0.8f, 2.4f), 2.4f);
            Play(ref keeps, _ => 0.07f, 6f);
            var period = keeps.Period;
            Play(ref keeps, time => 0.07f + 0.04f * MathF.Min(time, 1f), 1.6f);
            t.Check($"keeps going: slid once to another spot after it went by itself for a while, it strokes on there in the rhythm it had ({keeps.Period:F2} s, was {period:F2})",
                keeps.Going && period > 0f && keeps.Period == period);
        }

        {
            // A stroke as long as the stretch: its two ends are worked out apart and can round past each other.
            var keeps = default(HoldRhythm);
            Play(ref keeps, Shown(0.09f, 0.09f, 1.5f, 4.5f), 4.5f);
            Play(ref keeps, _ => 0.09f, 3f);
            var (low, high) = (16106125f / (1 << 28), 8455718f / (1 << 26));
            var (threw, worst) = (false, 0f);
            try
            {
                for (var i = 0; i < 4000; i++)
                {
                    var (from, to) = (low + i * 1e-6f, high + i * 1.7e-6f);
                    var at = keeps.Around(0.09f, from, to);
                    worst = MathF.Max(worst, MathF.Max(from - at, at - to));
                }
            }
            catch (ArgumentException)
            {
                threw = true;
            }

            t.Check($"keeps going: a stroke as long as its stretch stays on it whatever the two ends round to ({worst * 1000f:F3} mm past an end at the most over 4000 stretches)", keeps.Going && !threw && worst < 1e-5f);
        }

        {
            var keeps = default(HoldRhythm);
            var held = Play(ref keeps, _ => 0.09f, 5f);
            t.Check($"keeps going: a hand only put somewhere holds still ({(held.Max() - held.Min()) * 1000f:F2} mm)", !keeps.Going && held.Max() - held.Min() < 1e-5f);

            keeps = default;
            Play(ref keeps, Shown(0.09f, 0.06f, 0.8f, 2.4f), 2.4f, on: false);
            var off = Play(ref keeps, _ => 0.09f, 5f, on: false);
            t.Check($"keeps going: switched off, the hand stays where the mouse is ({(off.Max() - off.Min()) * 1000f:F2} mm)", !keeps.Going && off.Max() - off.Min() < 1e-5f && keeps.Said() == Vector3.Zero);
        }

        {
            var keeps = default(HoldRhythm);
            Play(ref keeps, Shown(0.15f, 0.06f, 0.8f, 2.4f), 2.4f);
            var own = Play(ref keeps, _ => 0.15f, 6f).Skip(60).ToList();
            t.Check($"keeps going: near the end of its stretch it stays on it ({own.Min() * 100f:F1} to {own.Max() * 100f:F1} cm of {Low * 100f:F0} to {High * 100f:F0}) and still goes all the way ({(own.Max() - own.Min()) * 100f:F1} cm)",
                own.Min() >= Low - 1e-5f && own.Max() <= High + 1e-5f && own.Max() - own.Min() > 0.045f);
        }

        {
            var keeps = default(HoldRhythm);
            Play(ref keeps, Shown(0.09f, 0.06f, 0.8f, 2.4f), 2.4f);
            Play(ref keeps, _ => 0.09f, 1f);
            var said = keeps.Said();
            var theirs = default(HoldRhythm);
            var places = new List<float>();
            for (var frame = 0; frame < 6 * Fps; frame++)
            {
                theirs.Hear(said);
                theirs.Step(1f / Fps);
                places.Add(theirs.Around(0.09f, Low, High));
            }

            var seen = places.Skip(60).ToList();
            t.Check($"keeps going: a pair's screen is told the rhythm and strokes by itself ({(seen.Max() - seen.Min()) * 100f:F1} cm every {PeriodOf(seen):F2} s for {keeps.Length * 100f:F1} every {keeps.Period:F2}); the three numbers fit ({said.Length():F2} of 0.25)",
                theirs.Going && MathF.Abs(seen.Max() - seen.Min() - keeps.Length) < 0.012f && MathF.Abs(PeriodOf(seen) - keeps.Period) < 0.1f && said.Length() < 0.25f);

            var old = default(HoldRhythm);
            var heard = false;
            foreach (var pull in new[] { Vector3.Zero, new Vector3(0.05f, 0.02f, 0f), new Vector3(0.1f, 0.2f, 0f), new Vector3(-0.1f, 0.04f, 0.03f), new Vector3(float.NaN, 0f, 0f) })
            {
                old.Hear(pull);
                heard |= old.Going;
            }

            theirs.Hear(Vector3.Zero);
            for (var frame = 0; frame < 0.25f * Fps; frame++)
                theirs.Step(1f / Fps);
            t.Check($"keeps going: a pull from an older version is no rhythm, and told it stopped the hand is back within a quarter second ({MathF.Abs(theirs.Around(0.09f, Low, High) - 0.09f) * 1000f:F2} mm off)",
                !heard && MathF.Abs(theirs.Around(0.09f, Low, High) - 0.09f) < 1e-5f);
        }
    }
}
