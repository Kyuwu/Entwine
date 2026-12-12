using System;
using System.Collections.Generic;
using System.Linq;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// The moments each pulse of a climax reaches the tip (PulseCues), on the real flow of intimate mode with a made-up
/// clock: six of them at the six times, each once, at any frame rate and through a hitch, and none once the climax
/// is called off or intimate mode is cut. The climax sound plays on them.
/// </summary>
internal static class CueTests
{
    public static void Run(T t)
    {
        Times(t);
        foreach (var fps in new[] { 30f, 60f, 144f })
            OnTime(t, fps);
        Hitches(t);
        Cut(t);
        JoinedLate(t);
        SecondRound(t);
    }

    private readonly record struct Heard(PulseCue Cue, float At, int WithOthers);

    /// <summary> A couple in intimate mode, the press of "Climax", and every cue with when it came, in seconds after the press. </summary>
    private sealed class Listener
    {
        public readonly IntimateRun Run;
        public readonly PulseCues Cues = new();
        public readonly List<Heard> Heard = new();
        public long PressedAt;
        public int Room = 8;

        public Listener(float fps = 60f)
        {
            Run = new IntimateRun { Fps = fps }.Begin();
            Listen();
        }

        public float Since => (Run.Micros - PressedAt) / 1_000_000f;

        public void Press()
        {
            Run.Press(IntimateButton.Climax);
            PressedAt = Run.Micros;
        }

        public void Listen()
        {
            Span<PulseCue> due = stackalloc PulseCue[Room];
            var count = Cues.Step(Run.State.Times(Run.Micros), due);
            for (var k = 0; k < count; k++)
                Heard.Add(new Heard(due[k], Since, count));
        }

        public void Frame()
        {
            Run.Frame();
            Listen();
        }

        public void Play(float seconds)
        {
            var until = Run.Micros + (long)Math.Round(seconds * 1_000_000.0);
            while (Run.Micros < until)
                Frame();
        }

        /// <summary> The clock jumps on without a frame in between, as when the game hangs for a moment. </summary>
        public void Hitch(float seconds)
        {
            Run.Micros += (long)Math.Round(seconds * 1_000_000.0);
            Frame();
        }

        /// <summary> True when exactly the pulses from <paramref name="first"/> to the sixth came, in order, each no earlier than its time and at most this much after. </summary>
        public bool AllCame(float lateMost, out float worst, int first = 1)
        {
            worst = 0f;
            if (Heard.Count != Climax.Pulses - first + 1)
                return false;

            for (var k = 0; k < Heard.Count; k++)
            {
                var (cue, at, _) = Heard[k];
                var pulse = first + k;
                if (cue.Pulse != pulse || cue.Strength != Climax.PulseStrengths[pulse - 1] || cue.AfterPress != PulseCues.AfterPress[pulse - 1])
                    return false;

                var late = at - cue.AfterPress;
                worst = MathF.Max(worst, late);
                if (late < -1e-4f || late > lateMost)
                    return false;
            }

            return true;
        }
    }

    private static void Times(T t)
    {
        var after = string.Join(", ", PulseCues.AfterPress.Select(s => s.ToString("F2")));
        var six = PulseCues.IntoClimax.Length == Climax.Pulses && PulseCues.AfterPress.Length == Climax.Pulses;
        var made = six;
        for (var k = 0; made && k < Climax.Pulses; k++)
        {
            made &= PulseCues.IntoClimax[k] == Climax.PulseAt[k] + Climax.TipAt
                    && PulseCues.AfterPress[k] == Climax.Lead + Climax.BuildFor + Climax.PulseAt[k] + Climax.TipAt
                    && (k == 0 || PulseCues.IntoClimax[k] > PulseCues.IntoClimax[k - 1]);
        }

        t.Check($"cues: six, one per pulse, as its swelling is at the tip: {after} s after the press", made);
        t.Check($"cues: at that moment the swelling is exactly at the tip ({Climax.WaveAt(Climax.TipAt):F3} along the plug), and all six are inside the climax (the last {PulseCues.IntoClimax[^1]:F2} s into its {Climax.ClimaxFor:F2} s)",
            MathF.Abs(Climax.WaveAt(Climax.TipAt) - 1f) < 1e-5f && PulseCues.IntoClimax[0] > 0f && PulseCues.IntoClimax[^1] < Climax.ClimaxFor);
    }

    private static void OnTime(T t, float fps)
    {
        var listener = new Listener(fps);
        listener.Play(2f);
        var before = listener.Heard.Count;
        listener.Press();
        listener.Play(Climax.Lead + Climax.BuildFor + Climax.ClimaxFor + Climax.AgainAfter + 6f);
        var came = listener.AllCame(1f / fps + 1e-3f, out var worst);
        t.Check($"cues at {fps:F0} fps: none before the press, then exactly six, each once, in order, with its strength, within one frame of its time (latest {worst * 1000f:F1} ms after)",
            before == 0 && came && listener.Heard.All(h => h.WithOthers == 1));
    }

    private static void Hitches(T t)
    {
        // Half a second without a frame, at every quarter of a second from the press to well after the climax.
        var runs = 0;
        var bad = 0;
        var latest = 0f;
        for (var at = 0.1f; at < 16f; at += 0.25f)
        {
            var listener = new Listener();
            listener.Press();
            listener.Play(at);
            listener.Hitch(0.5f);
            listener.Play(18f - at);
            runs++;
            if (!listener.AllCame(0.5f + 1f / 60f + 1e-3f, out var worst))
                bad++;
            latest = MathF.Max(latest, worst);
        }

        t.Check($"cues: with a 0.5 s hitch anywhere ({runs} places), still exactly six, each once, none early and none later than the hitch (latest {latest:F3} s after)", bad == 0);

        // A hitch over two pulses: both come at once, in order.
        var two = new Listener();
        two.Press();
        two.Play(PulseCues.AfterPress[0] - 0.1f);
        two.Hitch(1f);
        var together = two.Heard.Count == 2 && two.Heard[0] is { Cue.Pulse: 1, WithOthers: 2 } && two.Heard[1] is { Cue.Pulse: 2, WithOthers: 2 };
        two.Play(8f);
        t.Check("cues: a hitch over two pulses gives both in the same frame, in order, and the other four after as usual", together && two.AllCame(1f + 1f / 60f, out _));

        // From the build-up straight to afterwards: all six at once.
        var all = new Listener();
        all.Press();
        all.Play(3f);
        all.Hitch(12f);
        var atOnce = all.Heard.Count == 6 && all.Heard.All(h => h.WithOthers == 6);
        all.Play(5f);
        t.Check("cues: a hitch from the build-up to after the climax gives all six at once, each once", atOnce && all.Heard.Select(h => h.Cue.Pulse).SequenceEqual(new[] { 1, 2, 3, 4, 5, 6 }));

        // Room for two at a time: the rest comes with the next calls, none lost and none twice.
        var narrow = new Listener { Room = 2 };
        narrow.Press();
        narrow.Play(3f);
        narrow.Hitch(12f);
        narrow.Frame();
        narrow.Frame();
        narrow.Play(3f);
        t.Check("cues: with room for two at a time, six come two by two over three frames", narrow.Heard.Count == 6 && narrow.Heard.All(h => h.WithOthers == 2)
            && narrow.Heard.Select(h => h.Cue.Pulse).SequenceEqual(new[] { 1, 2, 3, 4, 5, 6 }));
    }

    private static void Cut(T t)
    {
        // Intimate mode is switched off after the second pulse: nothing more.
        var cut = new Listener();
        cut.Press();
        cut.Play(PulseCues.AfterPress[1] + 0.2f);
        cut.Run.Allowed = false;
        cut.Play(20f);
        t.Check($"cues: none after intimate mode is cut ({cut.Heard.Count} came, the two before the cut)", cut.Heard.Count == 2 && !cut.Run.State.Active);

        // The user leaves in the build-up... which the flow does not allow to end it; the switch does.
        var left = new Listener();
        left.Press();
        left.Play(3f);
        lock (left.Run.Gate)
            left.Run.State.Leave();
        left.Play(20f);
        t.Check("cues: none after the user left", left.Heard.Count == 0);

        // Held back in the build-up: no cue. Pressed again: six, counted from the new press.
        var held = new Listener();
        held.Press();
        held.Play(4f);
        held.Run.Press(IntimateButton.Slower);
        held.Play(12f);
        var none = held.Heard.Count == 0 && !held.Run.State.Flow.HasClimax;
        held.Press();
        held.Play(20f);
        t.Check("cues: a climax held back in its build-up gives none; pressed again, six at their times after the new press", none && held.AllCame(1f / 60f + 1e-3f, out _));
    }

    private static void JoinedLate(T t)
    {
        // Somebody who only starts to listen 9 s after the press (after the second pulse, before the third) gets the four still to come.
        var run = new IntimateRun().Begin();
        run.Press(IntimateButton.Climax);
        var pressedAt = run.Micros;
        run.Wait(9f);
        var cues = new PulseCues();
        var heard = new List<(int Pulse, float At)>();
        Span<PulseCue> due = stackalloc PulseCue[8];
        for (var k = 0; k < 60 * 12; k++)
        {
            run.Frame();
            var count = cues.Step(run.State.Times(run.Micros), due);
            for (var j = 0; j < count; j++)
                heard.Add((due[j].Pulse, (run.Micros - pressedAt) / 1_000_000f));
        }

        var onTime = heard.All(h => h.At >= PulseCues.AfterPress[h.Pulse - 1] - 1e-4f && h.At <= PulseCues.AfterPress[h.Pulse - 1] + 1f / 60f + 1e-3f);
        t.Check($"cues: listening from 9 s after the press, only the pulses still to come are told ({string.Join(", ", heard.Select(h => h.Pulse))}), on time", heard.Select(h => h.Pulse).SequenceEqual(new[] { 3, 4, 5, 6 }) && onTime);

        // First heard of afterwards: nothing.
        var after = new IntimateRun().Begin();
        after.Press(IntimateButton.Climax);
        after.Wait(14.5f);
        var lateCues = new PulseCues();
        var any = 0;
        for (var k = 0; k < 600; k++)
        {
            after.Frame();
            any += lateCues.Step(after.State.Times(after.Micros), due);
        }

        t.Check("cues: listening only from after the climax, nothing is told", any == 0);

        // Reset in the middle: what is past is past.
        var reset = new Listener();
        reset.Press();
        reset.Play(PulseCues.AfterPress[2] + 0.1f);
        reset.Cues.Reset();
        reset.Play(10f);
        t.Check("cues: after a reset in the middle, the pulses already told are not told again", reset.Heard.Select(h => h.Cue.Pulse).SequenceEqual(new[] { 1, 2, 3, 4, 5, 6 }));
    }

    private static void SecondRound(T t)
    {
        var listener = new Listener();
        listener.Press();
        listener.Play(Climax.Lead + Climax.BuildFor + Climax.ClimaxFor + Climax.AgainAfter + 0.5f);
        var first = listener.AllCame(1f / 60f + 1e-3f, out _);
        listener.Run.Press(IntimateButton.Again);
        listener.Play(Climax.RestAfterAgain + 0.5f);
        var between = listener.Heard.Count == 6;
        listener.Heard.Clear();
        listener.Press();
        listener.Play(20f);
        t.Check("cues: after Again, a second climax gives six more at the same times after its own press", first && between && listener.AllCame(1f / 60f + 1e-3f, out _));

        // And a third that this screen only hears of 9 s after the partner pressed (its build-up began 8.4 s ago):
        // the four pulses still to come, on time. What was counted in the climax before does not carry over.
        listener.Play(Climax.AgainAfter);
        listener.Run.Press(IntimateButton.Again);
        listener.Play(Climax.RestAfterAgain + 0.5f);
        listener.Heard.Clear();
        bool took;
        lock (listener.Run.Gate)
        {
            var flow = listener.Run.State.Flow;
            var theirs = new IntimateShared((ushort)(flow.Rev + 1), (byte)flow.Step, true, -8400, true);
            took = listener.Run.State.Hear(IntimateWire.Says.On, theirs, listener.Run.Micros, true, listener.Run.Micros);
        }

        listener.PressedAt = listener.Run.Micros - 9_000_000;
        listener.Play(8f);
        t.Check($"cues: a later climax heard of 9 s after the partner's press gives the pulses still to come ({string.Join(", ", listener.Heard.Select(h => h.Cue.Pulse))}), on time",
            took && listener.AllCame(1f / 60f + 1e-3f, out _, first: 3));
    }
}
