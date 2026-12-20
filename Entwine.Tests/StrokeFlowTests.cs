using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> The rhythm of a stroking hand by itself (StrokeFlow): varied, smooth, and the same on every screen and at every frame rate. </summary>
internal static class StrokeFlowTests
{
    private const float Range = 0.1f;

    /// <summary> One rhythm run to its end: where the hand was each frame, and when it turned. </summary>
    private static (List<float> Along, List<float> Turns, StrokeFlow End, float Fastest, float Jolt) Run(int seed, float fps, int halves, TouchFeel feel = TouchFeel.Natural, float range = Range, Func<float, int>? halvesAt = null)
    {
        var flow = default(StrokeFlow);
        flow.Begin(seed);
        var (along, turns) = (new List<float>(), new List<float>());
        var (fastest, jolt, speedWas, half) = (0f, 0f, 0f, 0);
        var dt = 1f / fps;
        for (var frame = 1; frame < fps * 120 && !flow.Ended; frame++)
        {
            flow.Step(dt, halvesAt?.Invoke(frame * dt) ?? halves, StrokeFlow.PeriodOf(feel), range);
            along.Add(flow.Along);
            fastest = MathF.Max(fastest, MathF.Abs(flow.Speed) * range);
            jolt = MathF.Max(jolt, MathF.Abs(flow.Speed - speedWas) * range);
            speedWas = flow.Speed;
            if (flow.Half != half && !flow.Ending)
                turns.Add(frame * dt);
            half = flow.Half;
        }

        return (along, turns, flow, fastest, jolt);
    }

    /// <summary> The fingers' own moves (FingerFlow): an oval that changes and turns round the other way, a curl that comes and goes, never a jump. </summary>
    private static void FingersToo(T t)
    {
        var (jump, widest, longest, turnsLeft, turnsRight, curlLow, curlHigh, pressLow, pressHigh) = (0f, 0f, 0f, 0, 0, 1f, 0f, 1f, 0f);
        var was = FingerFlow.At(0f, 5, 1f);
        for (var frame = 1; frame <= 60 * 120; frame++)
        {
            var now = FingerFlow.At(frame / 60f, 5, 1f);
            jump = MathF.Max(jump, Vector2.Distance(now.Rub, was.Rub));
            (longest, widest) = (MathF.Max(longest, MathF.Abs(now.Rub.X)), MathF.Max(widest, MathF.Abs(now.Rub.Y)));
            var round = was.Rub.X * now.Rub.Y - was.Rub.Y * now.Rub.X;
            (turnsLeft, turnsRight) = (turnsLeft + (round > 1e-9f ? 1 : 0), turnsRight + (round < -1e-9f ? 1 : 0));
            (curlLow, curlHigh) = (MathF.Min(curlLow, now.Curl), MathF.Max(curlHigh, now.Curl));
            (pressLow, pressHigh) = (MathF.Min(pressLow, now.Press), MathF.Max(pressHigh, now.Press));
            was = now;
        }

        t.Check($"fingers: the rub is an oval up to {longest * 1000f:F1} by {widest * 1000f:F1} mm that goes round both ways in two minutes ({turnsLeft * 100 / (turnsLeft + turnsRight)} % one way), never jumping ({jump * 1000f:F2} mm a frame)",
            longest is > 0.004f and < 0.0065f && widest is > 0.002f and < 0.005f && turnsLeft > 600 && turnsRight > 600 && jump < 0.0012f);
        t.Check($"fingers: the curl comes and goes ({curlLow:F2} to {curlHigh:F2}) and the pressure too ({pressLow:F2} to {pressHigh:F2}); the same number is the same on every screen",
            curlLow < 0.05f && curlHigh is > 0.8f and <= 1f && pressLow < 0.2f && pressHigh > 0.8f && FingerFlow.At(3.3f, 5, 1f) == FingerFlow.At(3.3f, 5, 1f) && FingerFlow.At(3.3f, 5, 1f) != FingerFlow.At(3.3f, 6, 1f));
    }

    public static void Run(T t)
    {
        FingersToo(t);
        var (along, _, end, fastest, jolt) = Run(7, 60f, 40);
        var turns = Run(7, 480f, 40).Turns;
        var periods = Enumerable.Range(0, turns.Count / 2 - 2).Select(i => turns[2 * i + 3] - turns[2 * i + 1]).ToList();
        var ratios = periods.Zip(periods.Skip(1), (a, b) => MathF.Max(a, b) / MathF.Min(a, b)).ToList();
        var alike = ratios.Count(ratio => ratio < 1.005f);
        t.Check($"rhythm: 20 strokes take {periods.Min():F2} to {periods.Max():F2} s each; {alike} of {ratios.Count} are as long as the one before to within half a percent, and none is more than a fifth from it ({ratios.Max():F2})",
            periods.Count >= 16 && alike <= 4 && ratios.Max() < 1.2f && periods.Max() / periods.Min() > 1.15f);

        var step = along.Zip(along.Skip(1), (a, b) => MathF.Abs(b - a)).Max() * Range;
        t.Check($"rhythm: smooth: {step * 1000f:F1} mm in a frame at the most, the speed changing by {jolt * 100f:F1} cm/s in a frame at the most; never faster than {StrokeFlow.Fastest} m/s ({fastest:F2})",
            step < 0.01f && jolt < 0.12f && fastest <= StrokeFlow.Fastest * 1.01f && along.All(a => a is >= 0f and <= 1f));
        t.Check($"rhythm: it ends by gliding on a little, away from where it last turned (at {end.Along:F2})", end is { Ended: true, Ending: true, Speed: 0f, Along: > 0.2f and < 0.6f });

        foreach (var feel in Enum.GetValues<TouchFeel>())
        {
            var run = Run(3, 60f, 6, feel);
            var first = run.Turns[1];
            t.Check($"rhythm, {feel}: a click's three strokes take {run.Along.Count / 60f:F2} s, the first {first:F2} s, up to {run.Fastest:F2} m/s",
                MathF.Abs(first / StrokeFlow.PeriodOf(feel) - 1f) < 0.16f && run.Fastest <= StrokeFlow.Fastest * 1.01f && run.Along.Max() > 0.85f);
        }

        var (short1, long1) = (Run(3, 60f, 6, range: 0.05f), Run(3, 60f, 6, TouchFeel.Firm, range: 0.25f));
        t.Check($"rhythm: on a long one a quick hand takes its time rather than go faster ({long1.Fastest:F2} m/s over 25 cm, {long1.Along.Count / 60f:F1} s; {short1.Fastest:F2} over 5 cm)",
            long1.Fastest <= StrokeFlow.Fastest * 1.01f && long1.Along.Count > short1.Along.Count);

        var worst = 0f;
        foreach (var seed in new[] { 1, 2, 3, 99, 2500 })
        {
            var (slow, usual, quick) = (Run(seed, 30f, 12), Run(seed, 60f, 12), Run(seed, 144f, 12));
            for (var k = 1; k < usual.Along.Count / 2; k++)
            {
                var at = k / 30f;
                if ((int)(at * 144f) < quick.Along.Count && k * 2 - 1 < usual.Along.Count && k - 1 < slow.Along.Count)
                    worst = MathF.Max(worst, MathF.Max(MathF.Abs(slow.Along[k - 1] - usual.Along[k * 2 - 1]), MathF.Abs(usual.Along[k * 2 - 1] - quick.Along[(int)MathF.Round(at * 144f) - 1])));
            }
        }

        t.Check($"rhythm: the same at 30, 60 and 144 frames a second: {worst * Range * 1000f:F1} mm apart at the most", worst * Range < 0.004f);

        var same = Enumerable.Range(1, 30).All(seed => Enumerable.Range(0, 40).All(c => StrokeFlow.CycleOf(seed, c) == StrokeFlow.CycleOf(seed, c)));
        var differ = Enumerable.Range(1, 30).Select(seed => StrokeFlow.CycleOf(seed, 2).High).Distinct().Count();
        var moods = Enumerable.Range(1, 30).Count(seed => Enumerable.Range(0, 40).Any(c => StrokeFlow.CycleOf(seed, c).Tip > 0.99f));
        var early = Enumerable.Range(1, 200).All(seed => Enumerable.Range(0, 4).All(c => StrokeFlow.CycleOf(seed, c) is { Tip: 0f, Low: < 0.11f, High: > 0.86f }));
        t.Check($"rhythm: the same seed gives the same strokes, another seed others ({differ} of 30 differ); a click's own strokes are as usual, and of 30 that go on {moods} get to short ones near the tip",
            same && differ > 25 && early && moods is > 5 and < 30);

        var grown = Run(5, 60f, 6, halvesAt: time => time < 2.2f ? 6 : 10);
        t.Check($"rhythm: asked for more in the middle of its last stroke, it goes on without a jump ({grown.Jolt * 100f:F1} cm/s in a frame at the most, {grown.Turns.Count} turns)",
            grown.Turns.Count >= 9 && grown.Jolt < 0.12f);

        var flow = default(StrokeFlow);
        flow.Begin(4);
        var (trailed, loosest, tightest, led) = (true, 0f, 1f, 0);
        for (var frame = 0; frame < 300 && !flow.Ending; frame++)
        {
            flow.Step(1f / 60f, 20, 0.95f, Range);
            if (frame > 20 && MathF.Abs(flow.Speed) > 0.5f)
            {
                trailed &= MathF.Abs(flow.Speed) < 2f || MathF.Sign(flow.Trail) == MathF.Sign(flow.Speed);
                led += MathF.Sign(flow.Lead - flow.Along) == MathF.Sign(flow.Speed) ? 1 : -1;
                (loosest, tightest) = flow.Speed < 0f ? (MathF.Max(loosest, flow.Loose), tightest) : (loosest, MathF.Min(tightest, flow.Loose));
            }
        }

        t.Check($"rhythm: the body is ahead of the hand and the wrist behind it; the grip lets go on the way down ({loosest:F2}) and is back on the way up ({tightest:F2})",
            trailed && led > 100 && loosest > 0.6f && tightest < 0.15f);

        var bad = default(StrokeFlow);
        bad.Begin(1);
        bad.Step(float.NaN, 6, 0.95f, Range);
        bad.Step(1f / 60f, 0, float.NaN, float.NaN);
        bad.Step(5f, 6, 0.95f, Range);
        t.Check("rhythm: numbers that are none, or a long hitch, leave it sound", float.IsFinite(bad.Along + bad.Speed + bad.Trail + bad.Loose + bad.Roll) && bad.Along is >= 0f and <= 1f);
    }
}
