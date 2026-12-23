using System;
using System.Collections.Generic;
using Entwine.Deform;
using Entwine.Intimate;

namespace Entwine.Tests;

/// <summary> 1.1's additions to intimate mode: the longer build-up and the climax by itself (ClimaxPlan), as presses of the buttons there were already. </summary>
internal static class ClimaxPlanTests
{
    public static void Run(T t)
    {
        Short(t);
        foreach (var fps in new[] { 30f, 144f })
            Rising(t, fps);
        HeldBack(t);
        AskedTwice(t);
        Timer(t);
        TimerWithBuildUp(t);
        SomebodyComesOrGoes(t);
        Paces(t);
        Wire(t);
    }

    /// <summary> A made-up flow for the plan: the pace, whether a climax is on, and what the buttons do to them. </summary>
    private sealed class Couple
    {
        public int Step = IntimatePace.Start, Top = IntimatePace.Top;
        public bool HasClimax;
        public double Seconds;
        public readonly List<(PlanPress Press, double At)> Pressed = new();

        public bool Solo;
        public float Drive;

        public PlanSees Sees => new(true, HasClimax, Step, Top, !HasClimax && Step < Top, !HasClimax, Solo, Drive);

        public void Run(ClimaxPlan plan, float seconds, float fps, float build, float timer, Func<bool>? until = null)
        {
            var dt = 1f / fps;
            for (var f = 0; f < (int)(seconds * fps); f++)
            {
                Seconds += dt;
                var press = plan.Tick(Sees, dt, build, timer);
                if (press == PlanPress.Faster)
                    Step++;
                else if (press == PlanPress.Climax)
                    HasClimax = true;
                if (press != PlanPress.None)
                    Pressed.Add((press, Seconds));
                if (until?.Invoke() == true)
                    return;
            }
        }
    }

    private static void Short(T t)
    {
        var plan = new ClimaxPlan();
        var couple = new Couple();
        t.Check("build-up of 6 s, as before 1.1: Climax is pressed at once", !plan.Ask(couple.Sees, Climax.BuildFor) && !plan.Rising);
        t.Check("build-up of 6.3 s: still at once (under half a second more is no ramp)", !plan.Ask(couple.Sees, 6.3f) && !plan.Rising);
    }

    private static void Rising(T t, float fps)
    {
        var plan = new ClimaxPlan();
        var couple = new Couple();
        var took = plan.Ask(couple.Sees, 20f);
        couple.Run(plan, 20f, fps, 20f, 0f, () => couple.HasClimax);

        var fasters = couple.Pressed.FindAll(p => p.Press == PlanPress.Faster);
        var climax = couple.Pressed.Find(p => p.Press == PlanPress.Climax);
        var frame = 1f / fps + 1e-3f;
        var evenly = fasters.Count == 3 && Math.Abs(fasters[0].At - 3.5) < frame && Math.Abs(fasters[1].At - 7.0) < frame && Math.Abs(fasters[2].At - 10.5) < frame;
        t.Check($"build-up of 20 s at {fps:F0} fps, from Normal: Faster at 3.5, 7 and 10.5 s to Fastest, then Climax at 14 s ({string.Join(", ", couple.Pressed.ConvertAll(p => $"{p.Press} {p.At:F2}"))})",
            took && evenly && couple.Step == IntimatePace.Top && climax.Press == PlanPress.Climax && Math.Abs(climax.At - 14.0) < frame && !plan.Rising);
    }

    private static void HeldBack(T t)
    {
        var plan = new ClimaxPlan();
        var couple = new Couple();
        plan.Ask(couple.Sees, 30f);
        couple.Run(plan, 9f, 60f, 30f, 0f);
        var risen = couple.Step;

        couple.Step--;
        couple.Run(plan, 30f, 60f, 30f, 0f);
        t.Check($"the partner holds back while it rises (at {risen}): the plan lets go, no more Faster and no Climax",
            risen > IntimatePace.Start && !plan.Rising && !couple.HasClimax && couple.Step == risen - 1);

        var mine = new ClimaxPlan();
        var other = new Couple();
        mine.Ask(other.Sees, 30f);
        other.Run(mine, 5f, 60f, 30f, 0f);
        mine.Cancel();
        other.Run(mine, 30f, 60f, 30f, 0f);
        t.Check("Slower while it rises (Cancel): no Climax follows", !mine.Rising && !other.HasClimax);
    }

    private static void AskedTwice(T t)
    {
        var plan = new ClimaxPlan();
        var couple = new Couple();
        var first = plan.Ask(couple.Sees, 40f);
        couple.Run(plan, 2f, 60f, 40f, 0f);
        var second = plan.Ask(couple.Sees, 40f);
        t.Check("Climax pressed again while it rises: at once (Ask says press it) and the ramp is over", first && !second && !plan.Rising);
    }

    private static void Timer(T t)
    {
        var plan = new ClimaxPlan();
        var couple = new Couple();
        couple.Run(plan, 119f, 60f, Climax.BuildFor, 2f);
        var before = couple.HasClimax;
        var words = plan.Words(2f);
        couple.Run(plan, 2f, 60f, Climax.BuildFor, 2f, () => couple.HasClimax);
        t.Check($"climax by itself after 2 min: none at 119 s (\"{words}\"), Climax at 120 s ({couple.Seconds:F2} s)",
            !before && words.StartsWith("Climax by itself in 0:0", StringComparison.Ordinal) && couple.HasClimax && Math.Abs(couple.Seconds - 120.0) < 0.05);

        couple.Run(plan, 30f, 60f, Climax.BuildFor, 2f);
        couple.HasClimax = false;
        var again = couple.Seconds;
        couple.Run(plan, 125f, 60f, Climax.BuildFor, 2f, () => couple.HasClimax);
        t.Check($"after Again it counts two minutes anew ({couple.Seconds - again:F2} s)", couple.HasClimax && Math.Abs(couple.Seconds - again - 120.0) < 0.05);

        var off = new ClimaxPlan();
        var still = new Couple();
        still.Run(off, 1900f, 10f, Climax.BuildFor, 0f);
        t.Check("timer at 0: never, and nothing said", !still.HasClimax && off.Words(0f).Length == 0);
    }

    private static void TimerWithBuildUp(T t)
    {
        var plan = new ClimaxPlan();
        var couple = new Couple { Step = 5 };
        couple.Run(plan, 121f, 60f, 15f, 2f);
        var rising = plan.Rising && !couple.HasClimax;
        couple.Run(plan, 20f, 60f, 15f, 2f, () => couple.HasClimax);
        t.Check($"the timer with a build-up of 15 s, from Faster: it rises at 120 s, Fastest, then Climax at 129 s ({couple.Seconds:F2} s)",
            rising && couple.Step == IntimatePace.Top && couple.HasClimax && Math.Abs(couple.Seconds - 129.0) < 0.05);
    }

    private static void Paces(T t)
    {
        t.Check($"seven paces with seven names, the top {IntimatePace.Labels[IntimatePace.Top]} at x{IntimatePace.Speeds[IntimatePace.Top]:F2}",
            IntimatePace.Speeds.Length == 7 && IntimatePace.Labels.Length == 7 && IntimatePace.Top == 6 && IntimatePace.OldTop == 4);

        var old = new[] { 1.0f, 1.15f, 1.35f, 1.6f, 1.6f };
        var same = true;
        for (var i = 0; i <= IntimatePace.OldTop; i++)
            same &= MathF.Abs(Climax.Peak(IntimatePace.Speeds[i]) - old[i]) < 1e-4f;
        t.Check($"the build-up's fastest: as before from the five old paces, and above Faster and Fastest (x{Climax.Peak(1.65f):F2}, x{Climax.Peak(2f):F2})",
            same && Climax.Peak(1.65f) > 1.65f && Climax.Peak(2f) > 2f);

        var flow = new IntimateFlow();
        long now = 1_000_000;
        var steps = 0;
        while (flow.Press(IntimateButton.Faster, now += 100_000))
            steps++;
        t.Check($"alone, Faster goes up to Fastest ({flow.Step})", flow.Step == IntimatePace.Top && steps == IntimatePace.Top - IntimatePace.Start);

        var rev = flow.Rev;
        flow.TopStep = IntimatePace.OldTop;
        t.Check($"a partner with five paces: the pace comes down to Fast as a change of its own ({flow.Step}, change {rev} -> {flow.Rev}), and Faster does nothing there",
            flow.Step == IntimatePace.OldTop && flow.Rev != rev && !flow.May(IntimateButton.Faster, now));

        flow.Reset();
        t.Check("intimate mode anew: all seven paces again", flow.TopStep == IntimatePace.Top);
    }

    private static void Wire(T t)
    {
        var record = new byte[IntimateWire.Bytes];
        IntimateWire.Write(record, IntimateWire.Says.On, new IntimateShared(3, 6, false, 0, KnowsMorePaces: true), default);
        var read = IntimateWire.TryRead(record, out _, out var flow, out _);
        t.Check("the record says the seven paces in bit 4 of byte 5, and Fastest reads back", read && flow.KnowsMorePaces && flow.Step == 6 && (record[5] & 16) != 0);

        IntimateWire.Write(record, IntimateWire.Says.On, new IntimateShared(3, 4, false, 0, RisingIn: 23_450), default);
        IntimateWire.TryRead(record, out _, out var rising, out _);
        IntimateWire.Write(record, IntimateWire.Says.On, new IntimateShared(3, 4, false, 0, RisingIn: 9_000_000), default);
        IntimateWire.TryRead(record, out _, out var long_, out _);
        t.Check($"build-up: a rising build-up travels with the flow, to a tenth of a second ({rising.RisingIn} ms of 23450), never longer than 70 s ({long_.RisingIn} ms), and none is 0",
            rising.RisingIn == 23_500 && long_.RisingIn == 70_000 && flow.RisingIn == 0);
        IntimateWire.Write(record, IntimateWire.Says.On, new IntimateShared(3, 4, false, 0), default);
        IntimateWire.TryRead(record, out _, out flow, out _);
        t.Check("from an Entwine before 1.1 (bit 4 at 0): it does not know them", !flow.KnowsMorePaces && (record[5] & 16) == 0);
    }

    /// <summary> Somebody comes into a round alone, or goes out of one: neither the minutes before it nor a lead-up is taken along. </summary>
    private static void SomebodyComesOrGoes(T t)
    {
        foreach (var comes in new[] { true, false })
        {
            var (plan, couple) = (new ClimaxPlan(), new Couple { Solo = comes, Drive = 0.1f });
            couple.Run(plan, 118f, 60f, Climax.BuildFor, 2f);
            couple.Solo = !comes;
            couple.Run(plan, 100f, 60f, Climax.BuildFor, 2f);
            var pressed = couple.Pressed.Count;
            var (rises, other) = (new ClimaxPlan(), new Couple { Solo = comes, Drive = 0.1f });
            other.Run(rises, 0.5f, 60f, 30f, 0f);
            rises.Ask(other.Sees, 30f);
            other.Run(rises, 3f, 60f, 30f, 0f);
            var rose = rises.Rising;
            other.Solo = !comes;
            other.Run(rises, 40f, 60f, 30f, 0f);
            t.Check($"somebody {(comes ? "comes in" : "goes")} 118 s into 'Climax by itself' at 2 minutes: nothing is pressed in the next 100 s ({pressed} presses); a lead-up of 30 s begun before ({rose}) is over ({rises.Rising}, {other.Pressed.Count} presses)",
                pressed == 0 && rose && !rises.Rising && !other.HasClimax);
        }
    }
}
