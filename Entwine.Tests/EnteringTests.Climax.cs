using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Entwine.Deform;
using Entwine.Intimate;

namespace Entwine.Tests;

/// <summary> The climax of intimate mode on two bodies, and what comes after it, as checks on the made-up skeletons with the real engine, the real state and the real bridge. </summary>
internal static partial class EnteringTests
{
    public static void RunClimax(T t)
    {
        ClimaxTimeline(t);
        ClimaxCueMoments(t);
        PumpBoneByBone(t);
        BodiesInTheClimax(t);
        FacesByRole(t);
        NothingLeftAfter(t);
        OneStrength(t);
        SameAtEveryFrameRate(t);
        CutShort(t);
        ReactionSwitches(t);
        MouthBusy(t);
        HandsHoldThrough(t);
        HeldBackOnBodies(t);
        AfterwardsAndAgain(t);
        AgainBeginsSlowly(t);
        SecondRound(t);
        TwoScreensAfterAgain(t);
        EndsAfterOut(t);
        PartnerWithoutTheMode(t);
        CumPartners(t);
        PaceMovesTheBodies(t);
        ClimaxSettingsTravel(t);
    }

    private static readonly float[] FrameRates = [30f, 60f, 144f];

    /// <summary> From the press of "Climax" to the start of the climax, of afterwards, and to "Again", in seconds. </summary>
    private static readonly float ToClimax = Climax.Lead + Climax.BuildFor, ToAfter = ToClimax + Climax.ClimaxFor, ToAgain = ToAfter + Climax.AgainAfter;

    /// <summary> The fastest anything watched changed from one frame to the next, as a pace (per second). </summary>
    private sealed class Rates
    {
        private readonly Dictionary<string, Vector3> last = new();
        private readonly Dictionary<string, Quaternion> lastTurn = new();
        private readonly Dictionary<string, (float Most, float At)> most = new();
        public readonly List<string> Names = new();

        private void Keep(string name, float pace, float at)
        {
            if (!most.TryGetValue(name, out var m))
            {
                Names.Add(name);
                m = (0f, 0f);
            }

            most[name] = pace > m.Most ? (pace, at) : m;
        }

        public void Sample(string name, float value, float dt, float at) => Sample(name, new Vector3(value, 0f, 0f), dt, at);

        public void Sample(string name, Vector3 value, float dt, float at)
        {
            Keep(name, last.TryGetValue(name, out var was) ? Vector3.Distance(value, was) / dt : 0f, at);
            last[name] = value;
        }

        /// <summary> A turn, in degrees a second. </summary>
        public void Turn(string name, Quaternion value, float dt, float at)
        {
            Keep(name, lastTurn.TryGetValue(name, out var was) ? Degrees(was, value) / dt : 0f, at);
            lastTurn[name] = value;
        }

        /// <summary> What was seen last of these is forgotten: the next sample of each begins anew, as after a body was not drawn. </summary>
        public void Forget(Func<string, bool> which)
        {
            foreach (var name in last.Keys.Where(which).ToList())
                last.Remove(name);
            foreach (var name in lastTurn.Keys.Where(which).ToList())
                lastTurn.Remove(name);
        }

        public float Of(string name) => most.TryGetValue(name, out var m) ? m.Most : 0f;

        public float At(string name) => most.TryGetValue(name, out var m) ? m.At : 0f;
    }

    /// <summary> How far one turn is from another, in degrees: exact for the smallest turns too, where an arc cosine is not. </summary>
    private static float Degrees(Quaternion a, Quaternion b)
    {
        var d = Quaternion.Conjugate(a) * b;
        return 2f * MathF.Atan2(new Vector3(d.X, d.Y, d.Z).Length(), MathF.Abs(d.W)) * 180f / MathF.PI;
    }

    private const string PlugGirth = "plug girth, bone ", HipsPace = "hips of the one whose plug it is (mm/s)", HeadPace = "head of the one entered (mm/s)",
        ChestPace = "chest of the one entered (deg/s)", OpeningPace = "opening at its edge (mm/s)", BellyPace = "belly's skin (mm/s)", LidPace = "upper lid of the one entered (mm/s)",
        JawPace = "jaw of the one entered (deg/s)", OtherLidPace = "upper lid of the other (mm/s)", SpeedPace = "speed of the animations (x/s)";

    private static bool OfGiver(string name) => name.StartsWith(PlugGirth, StringComparison.Ordinal) || name is HipsPace or OtherLidPace;

    private static bool OfTaker(string name) => name is HeadPace or ChestPace or OpeningPace or BellyPace or LidPace or JawPace;

    /// <summary> One frame's sample of everything a climax moves on the two bodies. </summary>
    private static void Watch(Couple c, Rates rates, float dt, float at)
    {
        if (c.World.Away.Contains(c.Giver))
        {
            rates.Forget(OfGiver);
        }
        else
        {
            for (var i = 0; i < 6; i++)
                rates.Sample($"{PlugGirth}{(char)('a' + i)} (x/s)", c.Girth(i), dt, at);
            rates.Sample(HipsPace, SceneKit.Off(c.Giver, "j_kosi") * 1000f, dt, at);
            rates.Sample(OtherLidPace, FaceMoved(c.Giver, "j_f_mabup_01_l") * 1000f, dt, at);
        }

        if (c.World.Away.Contains(c.Taker))
        {
            rates.Forget(OfTaker);
        }
        else
        {
            rates.Sample(HeadPace, SceneKit.Off(c.Taker, "j_kao") * 1000f, dt, at);
            rates.Turn(ChestPace, c.Taker.Now("j_sebo_b").Rot, dt, at);
            rates.Sample(OpeningPace, c.Opening(), dt, at);
            rates.Sample(BellyPace, c.Belly(), dt, at);
            rates.Sample(LidPace, FaceMoved(c.Taker, "j_f_mabup_01_l") * 1000f, dt, at);
            rates.Sample(JawPace, TurnedAgainst(c.Taker, "j_f_ago", "j_f_face", 1), dt, at);
        }

        rates.Sample(SpeedPace, c.State.Speed, dt, at);
    }

    /// <summary> The pose of a body, bone by bone, to tell later whether anything is left of what was done to it. </summary>
    private static Xform[] PoseOf(FakeCharacter body) => body.Partials.SelectMany((partial, p) => partial.Bones.Select(bone => body.Now(bone.Name, p))).ToArray();

    /// <summary> How far two poses of a body are apart at the most: in metres, in degrees, and in scale. </summary>
    private static (float Metres, float Degrees, float Scale) Apart(Xform[] a, Xform[] b)
    {
        float metres = 0f, degrees = 0f, scale = 0f;
        for (var i = 0; i < a.Length && i < b.Length; i++)
        {
            metres = MathF.Max(metres, Vector3.Distance(a[i].Pos, b[i].Pos));
            degrees = MathF.Max(degrees, Degrees(a[i].Rot, b[i].Rot));
            scale = MathF.Max(scale, (a[i].Scale - b[i].Scale).Length());
        }

        return (metres, degrees, scale);
    }

    private static void ClimaxTimeline(T t)
    {
        t.Check($"climax, timeline: six pulses at {string.Join(", ", Climax.PulseAt.Select(p => F(p)))} s into it",
            Climax.Pulses == 6 && Climax.PulseAt.Zip([0.50f, 1.25f, 2.11f, 3.10f, 4.25f, 5.56f], (a, b) => MathF.Abs(a - b)).All(d => d < 0.006f));
        t.Check($"climax, timeline: their strengths are {string.Join(", ", Climax.PulseStrengths.Select(p => F(p)))}",
            Climax.PulseStrengths.Zip([1.00f, 0.87f, 0.74f, 0.61f, 0.48f, 0.35f], (a, b) => MathF.Abs(a - b)).All(d => d < 1e-5f));
        t.Check($"climax, timeline: each wait is longer than the one before ({string.Join(", ", Climax.PulseAt.Zip(Climax.PulseAt.Skip(1), (a, b) => F(b - a)))} s)",
            Enumerable.Range(1, 4).All(k => Climax.PulseAt[k + 1] - Climax.PulseAt[k] > Climax.PulseAt[k] - Climax.PulseAt[k - 1]));
        t.Check($"climax, timeline: from the press the build-up begins at {F(Climax.Lead)} s, the climax at {F(ToClimax)}, afterwards at {F(ToAfter)}, and \"Again\" shows at {F(ToAgain)}",
            MathF.Abs(Climax.Lead - 0.6f) < 1e-6f && MathF.Abs(ToClimax - 6.6f) < 1e-5f && MathF.Abs(Climax.ClimaxFor - 7.01f) < 0.006f && MathF.Abs(ToAfter - 13.61f) < 0.006f && MathF.Abs(ToAgain - 17.61f) < 0.006f);

        var phases = Climax.At(-0.1f, 1f).Phase == IntimatePhase.Flow && Climax.At(0f, 1f).Phase == IntimatePhase.Build && Climax.At(5.999f, 1f).Phase == IntimatePhase.Build
                     && Climax.At(6f, 1f).Phase == IntimatePhase.Climax && Climax.At(6f + Climax.ClimaxFor - 0.001f, 1f).Phase == IntimatePhase.Climax
                     && Climax.At(6f + Climax.ClimaxFor + 0.001f, 1f).Phase == IntimatePhase.After;
        t.Check("climax, timeline: going, the build-up, the climax and afterwards each where they belong", phases);

        float level = 0f, beat = 0f, face = 0f, press = 0f, speed = 0f;
        var was = Climax.At(-1f, 0.75f);
        for (var ms = -999; ms <= 30_000; ms++)
        {
            var now = Climax.At(ms / 1000f, 0.75f);
            level = MathF.Max(level, MathF.Abs(now.Level - was.Level));
            beat = MathF.Max(beat, MathF.Abs(now.Body - was.Body));
            face = MathF.Max(face, MathF.Abs(now.Face - was.Face));
            press = MathF.Max(press, MathF.Abs(now.Press - was.Press));
            speed = MathF.Max(speed, MathF.Abs(now.Speed - was.Speed));
            was = now;
        }

        t.Check($"climax, timeline: nothing the bodies go by ever steps (the most in a millisecond: level {level:F4}, beat {beat:F4}, face {face:F4}, press {press:F4}, speed {speed:F4})",
            level < 0.005f && beat < 0.009f && face < 0.005f && press < 0.004f && speed < 0.006f);

        var pulses = new List<int>();
        var strengths = new List<float>();
        for (var ms = 0; ms <= 14_000; ms++)
        {
            var now = Climax.At(ms / 1000f, 1f);
            if (now.Pulse >= 0 && (pulses.Count == 0 || pulses[^1] != now.Pulse))
            {
                pulses.Add(now.Pulse);
                strengths.Add(now.PulseStrength);
            }
        }

        t.Check("climax, timeline: played through, the six pulses come once each, in order, each weaker than the one before",
            pulses.SequenceEqual([0, 1, 2, 3, 4, 5]) && strengths.Zip(strengths.Skip(1), (a, b) => a > b).All(x => x));

        var top = Enumerable.Range(0, 800).Max(ms => Climax.Beat(ms / 1000f));
        var steepest = Enumerable.Range(0, 800).Max(ms => MathF.Abs(Climax.Beat((ms + 1) / 1000f) - Climax.Beat(ms / 1000f)) * 1000f);
        t.Check($"climax, timeline: a body's part in a pulse comes in {F(Climax.BeatRise)} s and is over after {F(Climax.BeatFor)} s, before the next pulse ({F(steepest, "F1")} a second at its quickest)",
            MathF.Abs(top - 1f) < 1e-3f && Climax.Beat(0f) == 0f && Climax.Beat(Climax.BeatFor) == 0f && Climax.BeatFor < Climax.FirstGap && steepest < 7.6f);

        var build = Climax.At(Climax.BuildRamp, 1f).Speed;
        var held = Climax.At(6f + 1f, 1f).Speed;
        var after = Climax.At(6f + Climax.ClimaxFor + Climax.AfterEase, 1f).Speed;
        t.Check($"climax, timeline: the speed goes up to x{F(build)} in the build-up, down to x{F(held)} for the pulses, and is x{F(after)} afterwards",
            MathF.Abs(build - 1.6f) < 1e-4f && MathF.Abs(held - Climax.HoldSpeed) < 1e-4f && MathF.Abs(after - Climax.AfterSpeed) < 1e-4f && Climax.AfterSpeed < IntimatePace.Speeds[0]);

        float early = 0f, late = 0f;
        for (var ms = 0; ms < 3000; ms++)
            early = MathF.Max(early, Climax.Breath(ms / 1000f));
        for (var ms = 10_000; ms < 13_000; ms++)
            late = MathF.Max(late, Climax.Breath(ms / 1000f));
        t.Check($"climax, timeline: the breath after is {F(early, "F1")} degrees deep at first, {F(late, "F1")} after ten seconds, and nothing from {Climax.BreathFor:F0} s on",
            early is > 1.8f and <= Climax.BreathTurn && late is > 0.2f and < 0.9f && Climax.Breath(0f) == 0f && Climax.Breath(Climax.BreathFor) == 0f && Climax.Breath(25f) == 0f && Climax.Breath(-1f) == 0f);
    }

    /// <summary> The six moments the climax sound plays: when the swelling of each pulse is at the tip. </summary>
    private static void ClimaxCueMoments(T t)
    {
        var after = Climax.PulseAt.Select(p => ToClimax + p + Climax.TipAt).ToArray();
        t.Check($"climax, cues: the swelling is at the tip {string.Join(", ", after.Select(a => F(a)))} s after the press",
            after.Zip([7.57f, 8.32f, 9.18f, 10.17f, 11.31f, 12.63f], (a, b) => MathF.Abs(a - b)).All(d => d < 0.006f)
            && after.Zip([7.60f, 8.35f, 9.20f, 10.20f, 11.33f, 12.65f], (a, b) => b - a).All(d => d is > 0f and < 0.035f));

        var best = 0f;
        var bestAt = 0f;
        for (var ms = 0; ms <= 600; ms++)
        {
            var girth = Climax.Girth(1f, 1f, ms / 1000f, 1f);
            if (girth > best)
                (best, bestAt) = (girth, ms / 1000f);
        }

        t.Check($"climax, cues: that is when the tip is at its thickest ({F(bestAt, "F3")} s into a pulse, +{(best - 1f) * 100f:F0} %), within the pulse's {F(Climax.PulseFor)} s",
            MathF.Abs(Climax.WaveAt(Climax.TipAt) - 1f) < 1e-5f && MathF.Abs(bestAt - Climax.TipAt) < 0.012f && Climax.TipAt < Climax.PulseFor);

        foreach (var fps in FrameRates)
        {
            var run = new IntimateRun { Fps = fps }.Begin();
            run.Press(IntimateButton.Climax);
            var pressed = run.Micros;
            var seen = new List<float>();
            var lastTau = -1f;
            var lastPulse = -1;
            while (run.State.Now.Phase != IntimatePhase.After && seen.Count < 20)
            {
                run.Frame();
                var now = run.State.Now.Climax;
                if (now.Pulse >= 0 && now.PulseTau >= Climax.TipAt && (now.Pulse != lastPulse || lastTau < Climax.TipAt))
                    seen.Add((run.Micros - pressed) / 1_000_000f);
                (lastPulse, lastTau) = (now.Pulse, now.Pulse >= 0 ? now.PulseTau : -1f);
            }

            t.Check($"climax, cues at {fps:F0} fps: six moments, each within a frame of its time ({string.Join(", ", seen.Select(s => F(s)))})",
                seen.Count == 6 && seen.Zip(after, (a, b) => a - b).All(d => d >= -1e-3f && d < 1.5f / fps));
        }
    }

    private static void PumpBoneByBone(T t)
    {
        const float dt = 1f / 60f;
        using var c = new Couple().Begin(dt);
        var lengthBefore = c.PlugLength();
        c.Press(IntimateButton.Climax);

        c.Until(() => c.State.Now.Phase == IntimatePhase.Climax, dt, 10f);
        var held = Enumerable.Range(0, 6).Select(c.Girth).ToArray();
        t.Check($"climax, plug: by the end of the build-up it is a little thicker all along (+{(held.Min() - 1f) * 100f:F1} to +{(held.Max() - 1f) * 100f:F1} %)",
            held.All(g => g is > 1.02f and < 1.04f));

        var peak = new float[6][];
        var peakAt = new float[6][];
        for (var k = 0; k < 6; k++)
            (peak[k], peakAt[k]) = (new float[6], new float[6]);
        var hangs = Vector3.Distance(c.Giver.Rest("iv_kougan_l").Pos, c.Giver.Rest("iv_ochinko_a").Pos);
        var (drawn, tight) = (new float[6], Enumerable.Repeat(1f, 6).ToArray());
        c.Until(() => c.State.Now.Phase == IntimatePhase.After, dt, 10f, () =>
        {
            var now = c.State.Now.Climax;
            for (var i = 0; i < 6; i++)
            {
                var across = c.Girth(i);
                if (now.Pulse >= 0 && across > peak[now.Pulse][i])
                    (peak[now.Pulse][i], peakAt[now.Pulse][i]) = (across, now.PulseTau);
            }

            if (now.Pulse >= 0)
            {
                var ball = c.Giver.Now("iv_kougan_l");
                drawn[now.Pulse] = MathF.Max(drawn[now.Pulse], (hangs - Vector3.Distance(ball.Pos, c.Giver.Now("iv_ochinko_a").Pos)) * 1000f);
                tight[now.Pulse] = MathF.Min(tight[now.Pulse], MathF.Min(ball.Scale.X, MathF.Min(ball.Scale.Y, ball.Scale.Z)));
            }
        });

        t.Check($"climax, plug: the balls pulse with it: with each pulse they draw up toward the base ({string.Join(", ", drawn.Select(d => F(d, "F1")))} mm) and draw together ({string.Join(", ", tight.Select(g => $"{(1f - g) * 100f:F0}"))} % smaller), each pulse less than the one before",
            drawn[0] is > 7f and < 9.5f && tight[0] is > 0.85f and < 0.89f && Enumerable.Range(1, 5).All(k => drawn[k] < drawn[k - 1] - 0.3f && tight[k] > tight[k - 1] + 0.005f) && tight[5] < 0.97f);

        string Percents(float[] girths) => string.Join("/", girths.Select(g => $"{(g - 1f) * 100f:F0}"));
        t.Check($"climax, plug: with the first pulse each bone swells to +{Percents(peak[0])} % (base to tip)", peak[0].All(g => g is > 1.29f and < 1.335f));
        t.Check($"climax, plug: with the sixth to +{Percents(peak[5])} %", peak[5].All(g => g is > 1.135f and < 1.16f));
        t.Check($"climax, plug: each pulse swells it less than the one before (bone c: +{string.Join(", ", peak.Select(p => $"{(p[2] - 1f) * 100f:F0}"))} %)",
            Enumerable.Range(0, 6).All(i => Enumerable.Range(1, 5).All(k => peak[k][i] < peak[k - 1][i] - 0.02f)));
        t.Check($"climax, plug: the swelling travels from the base to the tip (each bone at its thickest {string.Join(", ", peakAt[0].Select(a => F(a)))} s into the pulse)",
            Enumerable.Range(1, 5).All(i => peakAt[0][i] > peakAt[0][i - 1] + 0.02f) && peakAt[0][0] < 0.2f && peakAt[0][5] > 0.4f && peakAt[0][5] < Climax.TipAt + 0.02f);
        using var with = new Couple(tremble: false);
        using var without = new Couple(tremble: false);
        (with.A.Setup.Reacts, without.A.Setup.Reacts, without.A.Setup.Climax) = (false, false, false);
        with.Begin(dt).Press(IntimateButton.Climax);
        without.Begin(dt).Press(IntimateButton.Climax);
        float apart = 0f, along = 0f, swollen = 0f, length = 0f;
        var finite = true;
        with.Until(() => with.State.Now.Phase == IntimatePhase.After, dt, 20f, () =>
        {
            without.Frame(dt);
            length = MathF.Max(length, MathF.Abs(with.PlugLength() - without.PlugLength()));
            for (var i = 0; i < 6; i++)
            {
                var name = $"iv_ochinko_{(char)('a' + i)}";
                apart = MathF.Max(apart, Vector3.Distance(with.Giver.Now(name).Pos, without.Giver.Now(name).Pos));
                var (wide, long1) = with.Wide(i);
                along = MathF.Max(along, MathF.Abs(long1 - without.Wide(i).Along));
                swollen = MathF.Max(swollen, wide - without.Wide(i).Across);
                finite &= float.IsFinite(wide) && float.IsFinite(long1);
            }
        });
        t.Check($"climax, plug: swelling by {swollen * 100f:F0} %, it is as long as without ({lengthBefore * 100f:F1} cm base to last bone; {length * 1000f:F4} mm apart at the most), "
                + $"no bone is anywhere else ({apart * 1000f:F4} mm) and none grows along it ({along:F6})",
            finite && swollen > 0.29f && length < 1e-5f && apart < 1e-5f && along < 1e-6f);
    }

    private static void BodiesInTheClimax(T t)
    {
        const float dt = 1f / 60f;
        using var c = new Couple().Begin(dt);
        var e = c.B.Sockets[0].Enter;
        c.Run(1f, dt);
        var before = (Hips: c.Hips(), Opening: c.Opening(), Belly: c.Belly(), Bulge: e.Bulge, Arch: Turned(c.Taker, "j_asi_a_l"), Excite: c.B.React.Excite, Depth: c.A.Plugs[0].Depth);
        t.Check($"climax, bodies: in to begin with, intimate mode on ({before.Depth * 100f:F1} cm in, the opening {F(before.Opening, "F1")} mm wider at its edge, the belly out {F(before.Belly, "F1")} mm)",
            c.State.Active && ReferenceEquals(c.State.Partner, c.A) && !c.State.Gives && before.Depth > 0.08f && before.Opening > 10f && before.Belly > 5f && before.Hips == 0f);

        c.Press(IntimateButton.Climax);
        var pressed = c.Seconds;
        var rates = new Rates();
        void Sample() => Watch(c, rates, dt, (float)(c.Seconds - pressed));

        float buildHips = 0f, buildGirth = 0f;
        var buildPulse = false;
        c.Until(() => c.State.Now.Phase == IntimatePhase.Climax, dt, 10f, () =>
        {
            Sample();
            buildHips = MathF.Max(buildHips, MathF.Abs(c.Hips()));
            buildGirth = MathF.Max(buildGirth, c.Girth(2));
            buildPulse |= c.A.Climax.PulseNumber != 0 || c.B.Climax.PulseNumber != 0;
        });
        t.Check($"climax, bodies: through the build-up no pulse comes and no hips push (the thighs {F(Turned(c.Taker, "j_asi_a_l") - before.Arch, "F1")} degrees further, the trembling {F(c.B.React.Excite)} from {F(before.Excite)})",
            !buildPulse && buildHips == 0f && buildGirth < 1.04f && Turned(c.Taker, "j_asi_a_l") > before.Arch + 0.35f && c.B.React.Excite > before.Excite + 0.15f);

        var most = new (float Hips, float Opening, float Belly, float Bulge, float Arch, float Shiver)[6];
        var shivers = 0;
        float lastShiver = 0f, lastShiverTime = 0f, pushedBack = 0f, seen = 0f;
        c.Until(() => c.State.Now.Phase == IntimatePhase.After, dt, 10f, () =>
        {
            Sample();
            var k = c.State.Now.Climax.Pulse;
            if (c.B.React.Shiver > 0f && (lastShiver == 0f || c.B.React.ShiverTime < lastShiverTime))
                shivers++;
            (lastShiver, lastShiverTime) = (c.B.React.Shiver, c.B.React.ShiverTime);
            if (k < 0)
                return;

            // What the hips press in by themselves: the body they press into answers it as it does a stroke, and pushes them a little back.
            (pushedBack, seen) = (MathF.Max(pushedBack, c.PushedBack()), MathF.Max(seen, c.Hips()));
            most[k] = (MathF.Max(most[k].Hips, c.Pressed()), MathF.Max(most[k].Opening, c.Opening()), MathF.Max(most[k].Belly, c.Belly()), MathF.Max(most[k].Bulge, e.Bulge),
                MathF.Max(most[k].Arch, Turned(c.Taker, "j_asi_a_l")), MathF.Max(most[k].Shiver, c.B.React.Shiver));
        });

        t.Check($"climax, bodies: the hips of the one whose plug it is press in and push with each pulse ({string.Join(", ", most.Select(m => F(m.Hips, "F1")))} mm at the most); "
                + $"the body they press into pushes them back a little, {F(pushedBack, "F1")} mm at the most, so {F(seen, "F1")} mm of it is seen",
            most[0].Hips is > 18f and < 21f && Enumerable.Range(1, 5).All(k => most[k].Hips < most[k - 1].Hips) && most[5].Hips > 12f * 0.99f
            && pushedBack is > 0.3f and < LinkEngine.AlongBackMost * 1000f && seen is > 15f and < 19.7f);
        t.Check($"climax, bodies: the opening goes round the swelling as it passes ({string.Join(", ", most.Select(m => F(m.Opening, "F1")))} mm at its edge, {F(before.Opening, "F1")} before)",
            most.All(m => m.Opening > before.Opening + 3f && m.Opening < before.Opening + 12f));
        t.Check($"climax, bodies: the belly swells as it reaches the tip ({string.Join(", ", most.Select(m => F(m.Belly, "F1")))} mm, {F(before.Belly, "F1")} before; bulge at most {F(most.Max(m => m.Bulge))} of {F(before.Bulge)})",
            most.All(m => m.Belly > before.Belly + 4f && m.Bulge > before.Bulge * 1.25f && m.Bulge < before.Bulge * 1.7f));
        t.Check($"climax, bodies: the thighs open further and the body shivers with each pulse ({string.Join(", ", most.Select(m => F(m.Arch - before.Arch, "F1")))} degrees further; {shivers} shivers, the first x{F(most[0].Shiver)})",
            most.All(m => m.Arch > before.Arch + 0.7f && m.Arch < before.Arch + 2.8f) && shivers == 6 && MathF.Abs(most[0].Shiver - LinkEngine.ClimaxShiver) < 0.01f && most[5].Shiver < most[0].Shiver * 0.5f);
        t.Check($"climax, bodies: an excited body trembles more ({F(c.B.React.Excite)} from {F(before.Excite)})", c.B.React.Excite > before.Excite + 0.4f);

        t.Check($"climax, bodies: the head of the one entered goes no faster than {F(rates.Of(HeadPace), "F0")} mm a second, the hips of the other {F(rates.Of(HipsPace), "F0")} mm a second, the chest {F(rates.Of(ChestPace), "F1")} degrees a second",
            rates.Of(HeadPace) is > 20f and < 125f && rates.Of(HipsPace) is > 20f and < 65f && rates.Of(ChestPace) is > 3f and < 25f);

        var afterBegan = c.Seconds;
        float low = 1000f, high = 0f;
        c.Run(3f, dt, () => (low, high) = (MathF.Min(low, Turned(c.Taker, "j_sebo_b")), MathF.Max(high, Turned(c.Taker, "j_sebo_b"))));
        var deep = high - low;
        c.Run(7f, dt);
        (low, high) = (1000f, 0f);
        c.Run(3f, dt, () => (low, high) = (MathF.Min(low, Turned(c.Taker, "j_sebo_b")), MathF.Max(high, Turned(c.Taker, "j_sebo_b"))));
        t.Check($"climax, bodies: afterwards the chest rises and falls with the breath ({F(deep, "F1")} degrees in the first seconds, {F(high - low, "F1")} ten seconds on), the hips back out ({F(c.Hips(), "F1")} mm)",
            deep > 2f && high - low < deep * 0.6f && c.Hips() == 0f && c.State.Now.Phase == IntimatePhase.After && c.Seconds - afterBegan > 12.9);
    }

    private static void FacesByRole(T t)
    {
        const float dt = 1f / 60f;
        (float Lid, float Eye, float Jaw, float OtherLid, float OtherEye, float OtherJaw) Faces(Action<Couple>? setUp)
        {
            using var c = new Couple().Begin(dt);
            setUp?.Invoke(c);
            c.Press(IntimateButton.Climax);
            c.Until(() => c.State.Now.Climax.Pulse == 0 && c.State.Now.Climax.PulseTau >= 0.3f, dt, 12f);
            return (-FaceMoved(c.Taker, "j_f_mabup_01_l").Y * 1000f, TurnedAgainst(c.Taker, "j_f_eye_l", "j_f_face", 1), TurnedAgainst(c.Taker, "j_f_ago", "j_f_face", 1),
                -FaceMoved(c.Giver, "j_f_mabup_01_l").Y * 1000f, TurnedAgainst(c.Giver, "j_f_eye_l", "j_f_face", 1), TurnedAgainst(c.Giver, "j_f_ago", "j_f_face", 1));
        }

        var both = Faces(null);
        t.Check($"climax, faces: the one entered has the eyes rolled up {F(both.Eye, "F1")} degrees under half closed lids ({F(both.Lid, "F1")} mm down) and the mouth open {F(both.Jaw, "F1")} degrees",
            both.Eye > 9f && both.Lid is > 1.5f and < 3.5f && both.Jaw > 10f);
        t.Check($"climax, faces: the other has the eyes shut (lids {F(both.OtherLid, "F1")} mm down, eyes not turned, {F(both.OtherEye, "F1")}) and the mouth a little open ({F(both.OtherJaw, "F1")} degrees)",
            both.OtherLid > 3.3f && both.OtherEye < 0.1f && both.OtherJaw is > 4f and < 8f);

        var without = Faces(c => c.B.Setup.ClimaxFace = false);
        t.Check($"climax, faces: with its \"Climax face\" off the one entered keeps the face it chose (eyes {F(without.Eye, "F1")} degrees, jaw {F(without.Jaw, "F1")}), the other still makes its own (lids {F(without.OtherLid, "F1")} mm)",
            without.Eye < 0.1f && without.Jaw is > 3f and < 5f && without.OtherLid > 3.3f);
        var otherWithout = Faces(c => c.A.Setup.ClimaxFace = false);
        t.Check($"climax, faces: and the other way round (the other's lids {F(otherWithout.OtherLid, "F1")} mm, the one entered {F(otherWithout.Eye, "F1")} degrees)",
            otherWithout.OtherLid < 2.6f && otherWithout.OtherJaw < 4f && otherWithout.Eye > 9f);
    }

    private static void NothingLeftAfter(T t)
    {
        const float dt = 1f / 60f;
        using var c = new Couple(tremble: false).Begin(dt);
        using var twin = new Couple(tremble: false).Begin(dt);
        void Both(float seconds)
        {
            c.Run(seconds, dt);
            twin.Run(seconds, dt);
        }

        Both(3f);
        var same = Apart(PoseOf(c.Taker), PoseOf(twin.Taker));
        var e = c.B.Sockets[0].Enter;
        var bulge = e.Bulge;
        c.Press(IntimateButton.Climax);
        c.Until(() => c.State.Now.Phase == IntimatePhase.After, dt, 20f, () => twin.Frame(dt));
        var fill = e.Fill;
        Both(5f);
        var t5 = Apart(PoseOf(c.Taker), PoseOf(twin.Taker));
        Both(15f + 2f * dt);
        var (g20, t20) = (Apart(PoseOf(c.Giver), PoseOf(twin.Giver)), Apart(PoseOf(c.Taker), PoseOf(twin.Taker)));
        t.Check($"climax, after: five seconds after it the bodies still show it (the one entered {t5.Metres * 1000f:F1} mm and {t5.Degrees:F1} degrees off, the belly fuller by {fill * 100f:F0} % at first)",
            same.Metres == 0f && fill is > 0.2f and < 0.26f && t5.Metres > 0.002f && t5.Degrees > 0.5f);
        t.Check($"climax, after: twenty seconds after it nothing is left on either body: they are as two who had none ({g20.Metres * 1000f:F4} and {t20.Metres * 1000f:F4} mm, {g20.Degrees:F4} and {t20.Degrees:F4} degrees, scale {g20.Scale:F6} and {t20.Scale:F6})",
            g20.Metres < 1e-5f && t20.Metres < 1e-5f && g20.Degrees < 0.002f && t20.Degrees < 0.002f && g20.Scale < 1e-5f && t20.Scale < 1e-5f);
        t.Check($"climax, after: ...nor in what the engine keeps (belly fill {e.Fill:F3}, bulge {F(e.Bulge)} as before {F(bulge)}, the swelling at the opening x{e.PumpShown:F3}, face {c.B.React.Peak:F3})",
            e.Fill == 0f && e.FillTop == 0f && MathF.Abs(e.Bulge - bulge) < 1e-3f && e.PumpShown == 1f && c.B.React.Peak == 0f && c.A.React.Peak == 0f && !c.A.Climax.Shows && !c.B.Climax.Shows
            && c.State.Now.Phase == IntimatePhase.After);
    }

    private static void OneStrength(T t)
    {
        const float dt = 1f / 60f;
        (float Girth, float Hips, float Arch, float Head, float Lid, float Breath) With(float strength, bool face = true)
        {
            using var c = new Couple(tremble: false).Begin(dt);
            (c.A.Setup.ClimaxStrength, c.B.Setup.ClimaxStrength) = (strength, strength);
            (c.A.Setup.ClimaxFace, c.B.Setup.ClimaxFace) = (face, face);
            c.Run(1f, dt);
            var arch = Turned(c.Taker, "j_asi_a_l");
            c.Press(IntimateButton.Climax);
            var rates = new Rates();
            float girth = 0f, hips = 0f, back = 0f, lid = 0f;
            c.Until(() => c.State.Now.Climax.Pulse == 1, dt, 12f, () =>
            {
                rates.Sample(HeadPace, SceneKit.Off(c.Taker, "j_kao") * 1000f, dt, 0f);
                girth = MathF.Max(girth, c.Girth(2));

                // What the hips press in by themselves: how much of it the other body pushes back goes by how far the two skins press into each other, not by the strength.
                hips = MathF.Max(hips, c.Pressed());
                back = MathF.Max(back, Turned(c.Taker, "j_asi_a_l") - arch);
                lid = MathF.Max(lid, -FaceMoved(c.Giver, "j_f_mabup_01_l").Y * 1000f);
            });
            c.Until(() => c.State.Now.Phase == IntimatePhase.After, dt, 12f);
            float low = 1000f, high = 0f;
            c.Run(3f, dt, () => (low, high) = (MathF.Min(low, Turned(c.Taker, "j_sebo_b")), MathF.Max(high, Turned(c.Taker, "j_sebo_b"))));
            return (girth - 1f, hips, back, rates.Of(HeadPace), lid, high - low);
        }

        var usual = With(1f);
        var half = With(0.5f);
        var twice = With(2f);
        var none = With(0f);
        var nothing = With(0f, face: false);
        t.Check($"climax, strength: at half, the swelling ({half.Girth * 100f:F0} of {usual.Girth * 100f:F0} %), the hips ({F(half.Hips, "F1")} of {F(usual.Hips, "F1")} mm) and the thighs ({F(half.Arch, "F1")} of {F(usual.Arch, "F1")} degrees) are half",
            MathF.Abs(half.Girth / usual.Girth - 0.5f) < 0.03f && MathF.Abs(half.Hips / usual.Hips - 0.5f) < 0.03f && MathF.Abs(half.Arch / usual.Arch - 0.5f) < 0.08f);
        t.Check($"climax, strength: ...and the head goes half as fast ({F(half.Head, "F0")} of {F(usual.Head, "F0")} mm a second), the breath after half as deep ({F(half.Breath, "F1")} of {F(usual.Breath, "F1")} degrees)",
            MathF.Abs(half.Head / usual.Head - 0.5f) < 0.1f && MathF.Abs(half.Breath / usual.Breath - 0.5f) < 0.08f);
        // The head goes more than twice as fast: hips that press twice as far in press the two skins more than twice as far into each other, and the body entered goes
        // along with that, its head after it.
        t.Check($"climax, strength: at twice, the most it goes to, twice as much ({twice.Girth * 100f:F0} %, {F(twice.Hips, "F1")} mm), the head {twice.Head / usual.Head:F1} times as fast ({F(twice.Head, "F0")} mm a second), "
                + "as the body goes along with hips that press further in",
            CharacterSetup.MaxClimaxStrength == 2f && twice.Girth / usual.Girth is > 1.7f and < 2.05f && MathF.Abs(twice.Hips / usual.Hips - 2f) < 0.1f && twice.Head / usual.Head is > 1.5f and < 3f);
        t.Check($"climax, strength: at none the bodies keep still and the faces still show (lids {F(none.Lid, "F1")} mm; {none.Girth * 100f:F1} %, {F(none.Hips, "F2")} mm, {F(none.Arch, "F2")} degrees, breath {F(none.Breath, "F2")})",
            none.Girth == 0f && none.Hips == 0f && MathF.Abs(none.Arch) < 0.01f && none.Breath < 0.01f && none.Lid > 3.3f);
        t.Check($"climax, strength: at none and with the face off there is nothing to see at all (lids {F(nothing.Lid, "F1")} mm, as the chosen face has them)", nothing.Girth == 0f && nothing.Hips == 0f && nothing.Lid < 2.6f);
        _ = usual.Lid;
    }

    private static void SameAtEveryFrameRate(T t)
    {
        var all = new List<Rates>();
        var pulses = new List<float[]>();
        var hips = new List<float>();
        var girth = new List<float>();
        var seen = new List<float>();
        foreach (var fps in FrameRates)
        {
            var dt = 1f / fps;
            using var c = new Couple().Begin(dt);
            var rates = new Rates();
            var began = new List<float>();
            var lastPulse = -1;
            var pressed = double.NaN;
            float pushed = 0f, swollen = 0f, shown = 0f;
            void Sample()
            {
                var at = double.IsNaN(pressed) ? 0f : (float)(c.Seconds - pressed) - dt;
                Watch(c, rates, dt, at);
                var pulse = c.State.Now.Climax.Pulse;
                if (pulse != lastPulse && pulse >= 0)
                    began.Add(at);
                lastPulse = pulse;
                // What the hips press in by themselves, and what is seen of it: the body they press into pushes them a little back, on a spring.
                (pushed, shown) = (MathF.Max(pushed, c.Pressed()), MathF.Max(shown, c.Hips()));
                swollen = MathF.Max(swollen, c.Girth(2));
            }

            c.Press(IntimateButton.Slower);
            c.Run(1.5f, dt, Sample);
            c.Press(IntimateButton.Slower);
            c.Run(1.5f, dt, Sample);
            pressed = c.Seconds;
            c.Press(IntimateButton.Climax);
            c.Run(ToAgain + 0.5f, dt, Sample);
            c.Press(IntimateButton.Again);
            c.Run(3f, dt, Sample);
            c.State.Leave();
            c.Run(2f, dt, Sample);
            all.Add(rates);
            pulses.Add(began.ToArray());
            hips.Add(pushed);
            seen.Add(shown);
            girth.Add(swollen);
        }

        var expected = Climax.PulseAt.Select(p => ToClimax + p).ToArray();
        t.Check($"climax, frame rates: the pulses begin at the same times at 30, 60 and 144 fps, within a frame ({string.Join(" / ", pulses.Select(p => string.Join(", ", p.Select(x => F(x)))))})",
            Enumerable.Range(0, 3).All(k => pulses[k].Length == 6 && pulses[k].Zip(expected, (a, b) => a - b).All(d => d > -1e-3f && d < 1.5f / FrameRates[k])));
        t.Check($"climax, frame rates: as far each time (hips {string.Join(", ", hips.Select(h => F(h, "F2")))} mm, {string.Join(", ", seen.Select(h => F(h, "F2")))} of it seen with the other body pushing back, "
                + $"the swelling +{string.Join(", ", girth.Select(g => $"{(g - 1f) * 100f:F1}"))} %)",
            hips.Max() - hips.Min() < 0.15f && seen.Max() - seen.Min() < 0.3f && seen.Min() > 10f && girth.Max() - girth.Min() < 0.012f);

        foreach (var name in all[0].Names)
        {
            var paces = all.Select(r => r.Of(name)).ToArray();
            var direct = name.StartsWith(PlugGirth, StringComparison.Ordinal) || name is HipsPace or SpeedPace or ChestPace;
            var most = Most(name);
            t.Check($"climax, frame rates: {name}: {string.Join(", ", paces.Select(p => F(p)))} at 30, 60 and 144 fps (at {string.Join(", ", all.Select(r => F(r.At(name))))} s after the press)",
                paces.Min() > 0f && paces.Max() <= paces.Min() * (direct ? 1.2f : 1.45f) && paces.Max() < most);
        }
    }

    /// <summary> The fastest each thing may go in a climax that plays through, with room to spare over what it does: a bound for the eye, and what a cut may not go past either. </summary>
    private static float Most(string name) => name switch
    {
        HipsPace => 65f,
        HeadPace => 125f,
        ChestPace => 25f,
        OpeningPace => 130f,
        BellyPace => 85f,
        LidPace => 2f,
        JawPace => 16f,
        OtherLidPace => 5f,
        SpeedPace => 3f,
        _ => 3.5f,
    };

    /// <summary> The fastest each thing may go as a climax is cut short: what a body does anyway when its reactions. </summary>
    private static float MostCut(string name) => name switch
    {
        HipsPace => 150f,
        HeadPace => 900f,
        ChestPace => 120f,
        OpeningPace => 320f,
        BellyPace => 250f,
        LidPace => 20f,
        JawPace => 80f,
        OtherLidPace => 25f,
        SpeedPace => 3f,
        _ => 5f,
    };

    private static void CutShort(T t)
    {
        foreach (var how in new[] { "a one-off emote", "leaving", "adult content off", "the one whose plug it is drawn anew", "the one entered drawn anew" })
        {
            var all = new List<Rates>();
            var ends = new List<string>();
            var good = true;
            foreach (var fps in FrameRates)
            {
                var dt = 1f / fps;
                using var c = new Couple().Begin(dt);
                c.Press(IntimateButton.Climax);

                c.Run(7f + 1f / 3f, dt);
                c.Frame(dt);
                var tau = c.State.Now.Climax.PulseTau;
                good &= c.State.Now.Climax.Pulse == 0 && MathF.Abs(tau - (7f + 1f / 3f - ToClimax - Climax.PulseAt[0])) < 2e-4f;
                var rates = new Rates();
                var at = 0f;
                void Sample()
                {
                    at += dt;
                    Watch(c, rates, dt, at);
                }

                Watch(c, rates, dt, 0f);
                var e = c.B.Sockets[0].Enter;
                switch (how)
                {
                    case "a one-off emote":
                    {
                        c.A.Emoting = c.B.Emoting = true;
                        c.Run(1.5f, dt, Sample);
                        var gone = c.Girth(2) == 1f && c.Hips() == 0f && c.B.React.Peak < 1e-3f && c.A.React.Peak < 1e-3f;
                        c.A.Emoting = c.B.Emoting = false;
                        var back = 0f;
                        c.Run(2f, dt, () =>
                        {
                            Sample();
                            back = MathF.Max(back, c.Girth(2));
                        });
                        good &= gone && back > 1.15f && c.State.Now.Phase == IntimatePhase.Climax;
                        ends.Add($"gone during it {gone}, back after it for the pulses still to come (+{(back - 1f) * 100f:F0} %)");
                        break;
                    }
                    case "leaving":
                    {
                        c.State.Leave();
                        c.Run(2.5f, dt, Sample);
                        var gone = !c.State.Active && c.State.Shown == 0f && c.Girth(2) == 1f && c.Hips() == 0f && !c.A.Climax.Shows && !c.B.Climax.Shows && c.B.React.Peak == 0f;
                        good &= gone && c.State.Speed == 1f;
                        ends.Add($"all of it gone {gone}, speed x{F(c.State.Speed)}");
                        break;
                    }
                    case "adult content off":
                    {
                        c.Allowed = false;
                        c.World.Engine.AllowAdult = false;
                        c.Run(4f, dt, Sample);
                        var untouched = c.Giver.PoseIsUntouched(out _) && c.Taker.PoseIsUntouched(out _);
                        good &= untouched && !c.State.Active && c.State.Shown == 0f;
                        ends.Add($"both bodies as the animation has them {untouched}");
                        break;
                    }
                    default:
                    {
                        var body = how.StartsWith("the one whose", StringComparison.Ordinal) ? c.Giver : c.Taker;
                        c.World.Away.Add(body);
                        c.Run(0.45f, dt, Sample);
                        c.World.Away.Remove(body);
                        var swollen = 0f;
                        var second = false;
                        c.Until(() => c.State.Now.Phase == IntimatePhase.After, dt, 10f, () =>
                        {
                            Sample();
                            if (c.State.Now.Climax.Pulse == 1)
                            {
                                swollen = MathF.Max(swollen, c.Girth(2));
                                second = true;
                            }
                        });
                        good &= c.State.Active && second && swollen > 1.25f && e.Fill < 0.26f && e.Fill > 0.1f;
                        ends.Add($"still on {c.State.Active}, the second pulse on time and +{(swollen - 1f) * 100f:F0} %, belly fill {F(e.Fill)}");
                        break;
                    }
                }

                all.Add(rates);
            }

            t.Check($"climax, cut short by {how}: what follows is as it should be ({ends[1]})", good);

            var worst = string.Empty;
            var worstRatio = 0f;
            var wrong = new List<string>();
            foreach (var name in all[0].Names)
            {
                var paces = all.Select(r => r.Of(name)).ToArray();
                var most = MostCut(name);
                var said = $"{name} {string.Join(", ", paces.Select(p => F(p, "F1")))}";
                if (paces.Max() >= most)
                    wrong.Add(said);
                if (paces.Max() < most * 0.03f)
                    continue;

                var ratio = paces[2] / MathF.Max(paces[1], 1e-6f);
                if (ratio > worstRatio)
                    (worstRatio, worst) = (ratio, said);
                if (ratio >= 1.6f)
                    wrong.Add(said);
            }

            t.Check($"climax, cut short by {how}: nothing jumps (at 144 fps nothing goes more than {F(worstRatio)} times as fast as at 60: {worst}; at 30, 60 and 144 fps hips {string.Join(", ", all.Select(r => F(r.Of(HipsPace), "F0")))} mm/s, "
                    + $"plug {string.Join(", ", all.Select(r => F(r.Of($"{PlugGirth}c (x/s)"), "F1")))} x/s, opening {string.Join(", ", all.Select(r => F(r.Of(OpeningPace), "F0")))} mm/s, "
                    + $"jaw {string.Join(", ", all.Select(r => F(r.Of(JawPace), "F0")))} deg/s{(wrong.Count > 0 ? "; WRONG: " + string.Join("; ", wrong.Distinct()) : string.Empty)})", wrong.Count == 0);
        }
    }

    private static void ReactionSwitches(T t)
    {
        const float dt = 1f / 60f;
        (float Girth, float Hips, float Arch, float Shiver, float Excite, float Opening, float Belly, float Bulge, float Eye, float OtherLid, float Before, float Pressed) Play(Action<Couple> setUp)
        {
            using var c = new Couple();
            setUp(c);
            c.Begin(dt).Run(1f, dt);

            // The thighs by how far they open, whatever else the legs do: a body goes along as the other's hips press in, and its legs give for that. And the hips of the one
            // whose plug it is by what is seen of them, and by what they press in by themselves: the body they press into pushes them a little back.
            var arch = Opened(c.Taker, "j_asi_a_l");
            var (opening, belly, excite) = (c.Opening(), c.Belly(), c.B.React.Excite);
            c.Press(IntimateButton.Climax);
            (float Girth, float Hips, float Arch, float Shiver, float Excite, float Opening, float Belly, float Bulge, float Eye, float OtherLid, float Before, float Pressed) most = default;
            c.Until(() => c.State.Now.Climax.Pulse == 2, dt, 12f, () =>
            {
                if (c.State.Now.Phase != IntimatePhase.Climax)
                    return;

                most = (MathF.Max(most.Girth, c.Girth(2) - 1f), MathF.Max(most.Hips, c.Hips()), MathF.Max(most.Arch, Opened(c.Taker, "j_asi_a_l") - arch), MathF.Max(most.Shiver, c.B.React.Shiver),
                    MathF.Max(most.Excite, c.B.React.Excite - excite), MathF.Max(most.Opening, c.Opening() - opening), MathF.Max(most.Belly, c.Belly() - belly), MathF.Max(most.Bulge, c.B.Sockets[0].Enter.Bulge),
                    MathF.Max(most.Eye, TurnedAgainst(c.Taker, "j_f_eye_l", "j_f_face", 1)), MathF.Max(most.OtherLid, -FaceMoved(c.Giver, "j_f_mabup_01_l").Y * 1000f), opening,
                    MathF.Max(most.Pressed, c.Pressed()));
            });
            return most;
        }

        var all = Play(_ => { });
        t.Check($"climax, switches: everything on: plug +{all.Girth * 100f:F0} %, hips {F(all.Pressed, "F1")} mm ({F(all.Hips, "F1")} of it seen, the rest pushed back), thighs +{F(all.Arch, "F1")} degrees, shiver x{F(all.Shiver)}, "
                + $"trembling +{F(all.Excite)}, opening +{F(all.Opening, "F1")} mm, belly +{F(all.Belly, "F1")} mm",
            all is { Girth: > 0.29f, Pressed: > 18f, Hips: > 10f, Arch: > 0.7f, Shiver: > 0.99f, Excite: > 0.4f, Opening: > 3f, Belly: > 4f, Eye: > 9f, OtherLid: > 3.3f });

        var still = Play(c => c.B.Setup.Reacts = false);
        t.Check($"climax, switches: \"Reacts\" off on the one entered: no thighs opening further ({F(still.Arch, "F2")} degrees) and no shiver ({F(still.Shiver)}); the opening, the belly, the face and the trembling as they were",
            still.Arch < 0.5f && still.Shiver == 0f && still.Opening > 3f && still.Belly > 4f && still.Eye > 9f && still.Excite > 0.4f && still.Girth > 0.29f && still.Pressed > 18f);
        var stillOther = Play(c => c.A.Setup.Reacts = false);
        t.Check($"climax, switches: \"Reacts\" off on the other: its hips keep still ({F(stillOther.Hips, "F2")} mm); its plug swells all the same (+{stillOther.Girth * 100f:F0} %)",
            stillOther.Hips == 0f && stillOther.Girth > 0.29f && stillOther.OtherLid > 3.3f && stillOther.Arch > 0.7f);

        var calm = Play(c => c.B.Setup.Excited = false);
        t.Check($"climax, switches: \"Trembles\" off: no trembling at all (+{F(calm.Excite)}), the rest as it was (thighs +{F(calm.Arch, "F1")})", calm.Excite == 0f && calm.Arch > 0.7f && calm.Opening > 3f);

        var flat = Play(c => c.B.Setup.Sockets![0].Bulge = false);
        t.Check($"climax, switches: \"Bulge\" off: the belly stays flat (bulge {F(flat.Bulge)}; its bone goes {F(flat.Belly, "F2")} mm), the opening still goes round the swelling (+{F(flat.Opening, "F1")} mm)",
            flat.Bulge == 0f && MathF.Abs(flat.Belly) < 1.5f && flat.Opening > 3f);

        var shut = Play(c => c.B.Setup.Sockets![0].AutoOpen = false);
        t.Check($"climax, switches: \"Opens up\" off: the sides of the opening are left where they are ({F(shut.Before, "F2")} mm before, +{F(shut.Opening, "F2")} with a pulse), the belly still swells (+{F(shut.Belly, "F1")} mm)",
            MathF.Abs(shut.Before) < 0.01f && MathF.Abs(shut.Opening) < 0.01f && shut.Belly > 4f);

        var withoutOther = Play(c => c.A.Setup.Climax = false);
        t.Check($"climax, switches: \"Climax\" off on the one whose plug it is: no swelling (+{withoutOther.Girth * 100f:F1} %), no push ({F(withoutOther.Hips, "F2")} mm), its own face ({F(withoutOther.OtherLid, "F1")} mm); "
                + $"the one entered still reacts (thighs +{F(withoutOther.Arch, "F1")} degrees) and makes the face ({F(withoutOther.Eye, "F1")} degrees)",
            withoutOther.Girth == 0f && withoutOther.Hips == 0f && withoutOther.OtherLid < 2.6f && withoutOther.Arch > 0.7f && withoutOther.Eye > 9f && MathF.Abs(withoutOther.Opening) < 0.5f);
        var without = Play(c => c.B.Setup.Climax = false);
        t.Check($"climax, switches: \"Climax\" off on the one entered: no thighs opening further (+{F(without.Arch, "F2")}), no shiver, no face ({F(without.Eye, "F2")} degrees); the plug in it still swells (+{without.Girth * 100f:F0} %) and its opening goes round it (+{F(without.Opening, "F1")} mm)",
            without.Arch < 0.5f && without.Shiver == 0f && without.Eye < 0.1f && without.Excite < 0.1f && without.Girth > 0.29f && without.Pressed > 18f && without.Opening > 3f);

        foreach (var fps in new[] { 60f, 144f })
        {
            var step = 1f / fps;
            using var c = new Couple().Begin(step);
            c.Press(IntimateButton.Climax);
            c.Until(() => c.State.Now.Climax.Pulse == 0 && c.State.Now.Climax.PulseTau >= 0.2f, step, 12f);
            var rates = new Rates();
            Watch(c, rates, step, 0f);
            c.A.Setup.Climax = c.B.Setup.Climax = false;
            c.Run(1.5f, step, () => Watch(c, rates, step, 0f));
            t.Check($"climax, switches at {fps:F0} fps: \"Climax\" switched off in the middle of a pulse: gone a moment later (+{(c.Girth(2) - 1f) * 100f:F1} %, {F(c.Hips(), "F2")} mm), "
                    + $"and never in one frame (plug {F(rates.Of($"{PlugGirth}c (x/s)"), "F1")} x/s, hips {F(rates.Of(HipsPace), "F0")} mm/s, opening {F(rates.Of(OpeningPace), "F0")} mm/s)",
                c.Girth(2) == 1f && c.Hips() == 0f && rates.Of($"{PlugGirth}c (x/s)") < 3.5f * 4.5f && rates.Of(HipsPace) < 65f * 4.5f && rates.Of(OpeningPace) < 130f * 4.5f);
        }
    }

    private static void MouthBusy(T t)
    {
        const float dt = 1f / 60f;
        (float Jaw, float Eye, float Lip, bool On, float Depth) Play(bool face)
        {
            var body = RueBody(MouthAt(0.40f), 180f);
            using var c = new Couple(taker: body) { Where = MouthAt };
            PartTemplates.Set(c.B.Setup, PartTemplates.Mouth, true);
            c.B.Setup.Expression = string.Empty;
            c.B.Setup.ClimaxFace = face;
            c.GlideTo(0.40f, 0.03f, 2f, dt);
            c.Run(2.5f, dt);
            var depth = c.A.Plugs[0].Depth;
            c.Press(IntimateButton.Climax);

            c.Until(() => c.State.Now.Phase == IntimatePhase.Climax && c.State.Now.Climax.Pulse < 0 && c.State.Times(c.Micros).StageTime > Climax.PulseAt[0] + Climax.PulseFor + 0.05f, dt, 12f);
            return (TurnedAgainst(c.Taker, "j_f_ago", "j_f_face", 1), TurnedAgainst(c.Taker, "j_f_eye_l", "j_f_face", 1), FaceOff(c.Taker, "j_f_ulip_01_l") * 1000f, c.State.Active, depth);
        }

        var with = Play(face: true);
        var without = Play(face: false);
        t.Check($"climax, mouth busy: a plug {with.Depth * 100f:F1} cm in a mouth begins intimate mode too", with.On && with.Depth > 0.02f);
        t.Check($"climax, mouth busy: the jaw and the lips stay as the plug has them (jaw {F(with.Jaw, "F2")} degrees, {F(without.Jaw, "F2")} without the climax's face; lip {F(with.Lip, "F2")} and {F(without.Lip, "F2")} mm)",
            with.Jaw > 5f && MathF.Abs(with.Jaw - without.Jaw) < 0.05f && MathF.Abs(with.Lip - without.Lip) < 0.02f);
        t.Check($"climax, mouth busy: the eyes still roll up ({F(with.Eye, "F1")} degrees, {F(without.Eye, "F1")} without)", with.Eye > 9f && without.Eye < 0.1f);
    }

    private static void HandsHoldThrough(T t)
    {
        foreach (var fps in new[] { 60f, 144f })
        {
            var dt = 1f / fps;
            var per = 60f / fps;
            using var c = new Couple(giver: PlugBodyWithFace(Vector3.Zero, 0f, arms: true), hands: true).Begin(dt);
            c.Run(2f, dt);
            var held = c.A.Hands.Concat(c.B.Hands).Where(h => h.Partner != null && h.Weight > 0.95f).ToList();
            var takes = c.World.Notes.Count(n => n.Contains(" takes "));
            var letGo = c.World.Notes.Count(n => n.Contains("lets go"));
            float Gap() => held.Max(h => Vector3.Distance(h.ShownGripWorld, h.Partner?.ShownGripWorld ?? h.ShownGripWorld));
            var gapBefore = held.Count > 0 ? Gap() : 0f;

            var his = new SceneKit.Jumps(c.Giver, SceneKit.Arms);
            var hers = new SceneKit.Jumps(c.Taker, SceneKit.Arms);
            c.Press(IntimateButton.Climax);
            float gap = 0f, weakest = 1f;
            var finite = true;
            c.Run(ToAgain + 0.5f, dt, () =>
            {
                his.Sample();
                hers.Sample();
                if (held.Count == 0)
                    return;

                gap = MathF.Max(gap, Gap());
                weakest = MathF.Min(weakest, held.Min(h => h.Weight));
                finite &= held.All(h => float.IsFinite(h.ShownGripWorld.X + h.ShownGripWorld.Y + h.ShownGripWorld.Z));
            });

            var shift = MathF.Max(his.MaxBeyond().Most, hers.MaxBeyond().Most);
            var kick = MathF.Max(his.MaxKick().Most, hers.MaxKick().Most);
            t.Check($"climax, held hands at {fps:F0} fps: {held.Count} hands hold before it and go on holding all through (no new take, nobody lets go, strength at least {F(weakest)})",
                held.Count >= 2 && weakest > 0.95f && c.World.Notes.Count(n => n.Contains(" takes ")) == takes && c.World.Notes.Count(n => n.Contains("lets go")) == letGo && held.All(h => h.Partner != null));
            t.Check($"climax, held hands at {fps:F0} fps: the hands stay together ({gap * 1000f:F1} mm apart at the most, {gapBefore * 1000f:F1} before), and no joint of an arm leaps "
                    + $"({shift * 100f:F2} cm in a frame at the most, {kick * 100f:F2} cm from one frame's move to the next)",
                finite && gap < gapBefore + 0.004f && shift < 0.04f * per && kick < 0.02f * per);
        }
    }

    private static void HeldBackOnBodies(T t)
    {
        foreach (var fps in FrameRates)
        {
            var dt = 1f / fps;
            using var c = new Couple(tremble: false).Begin(dt);
            using var twin = new Couple(tremble: false).Begin(dt);
            void Both(float seconds, Action? each = null)
            {
                var frames = (int)MathF.Round(seconds / dt);
                for (var k = 0; k < frames; k++)
                {
                    c.Frame(dt);
                    twin.Frame(dt);
                    each?.Invoke();
                }
            }

            c.Press(IntimateButton.Slower);
            Both(3f);
            c.Press(IntimateButton.Climax);
            Both(Climax.Lead + 5f);
            var shown = (Girth: c.Girth(2) - 1f, Eye: TurnedAgainst(c.Taker, "j_f_eye_l", "j_f_face", 1), Speed: c.State.Speed, Level: c.B.Climax.Level);
            var rates = new Rates();
            Watch(c, rates, dt, 0f);
            var held = c.Press(IntimateButton.Slower);
            var pulse = false;
            var at = 0f;
            Both(IntimateState.EbbFor + 2.5f, () =>
            {
                at += dt;
                Watch(c, rates, dt, at);
                pulse |= c.A.Climax.PulseNumber != 0 || c.B.Climax.PulseNumber != 0 || c.State.Now.Climax.Pulse >= 0;
            });
            var (g, k) = (Apart(PoseOf(c.Giver), PoseOf(twin.Giver)), Apart(PoseOf(c.Taker), PoseOf(twin.Taker)));
            t.Check($"climax, held back at {fps:F0} fps: five seconds into the build-up (plug +{shown.Girth * 100f:F1} %, eyes {F(shown.Eye, "F1")} degrees, speed x{F(shown.Speed)}) \"Slower\" calls it off: one step slower, no pulse ever comes",
                held && shown.Girth > 0.02f && shown.Eye > 3f && shown.Speed > 1.2f && shown.Level > 0.4f && !pulse && c.State.Flow is { HasClimax: false, Step: 1 } && c.State.Now.Phase == IntimatePhase.Flow
                && c.State.LastDid == IntimateDid.HeldBack && c.State.Now.MayClimax && MathF.Abs(c.State.Speed - IntimatePace.Speeds[1]) < 0.01f);
            t.Check($"climax, held back at {fps:F0} fps: what the build-up had brought ebbs away, never in one frame (plug {F(rates.Of($"{PlugGirth}c (x/s)"), "F3")} x/s, lid {F(rates.Of(LidPace))} mm/s, jaw {F(rates.Of(JawPace), "F1")} deg/s, "
                    + $"chest {F(rates.Of(ChestPace), "F1")} deg/s, speed {F(rates.Of(SpeedPace))} x/s), and then both bodies are as two who never pressed ({MathF.Max(g.Metres, k.Metres) * 1000f:F4} mm, {MathF.Max(g.Degrees, k.Degrees):F4} degrees)",
                rates.Of($"{PlugGirth}c (x/s)") < 0.08f && rates.Of(LidPace) < 2f && rates.Of(JawPace) < 16f && rates.Of(ChestPace) < 25f && rates.Of(SpeedPace) < 3f
                && g.Metres < 1e-5f && k.Metres < 1e-5f && g.Degrees < 0.002f && k.Degrees < 0.002f && g.Scale < 1e-5f && !c.A.Climax.Shows && !c.B.Climax.Shows);
        }
    }

    private static void AfterwardsAndAgain(T t)
    {
        foreach (var fps in FrameRates)
        {
            var dt = 1f / fps;
            var frame = 1.5f * dt;
            using var c = new Couple().Begin(dt);
            c.Press(IntimateButton.Slower);
            c.Run(2f, dt);
            var picked = c.State.Speed;
            c.Press(IntimateButton.Climax);
            c.Until(() => c.State.Now.Phase == IntimatePhase.After, dt, 20f);
            var afterAt = c.Seconds;
            c.Run(Climax.AfterEase + 0.5f, dt);
            var slow = c.State.Speed;
            var early = c.Press(IntimateButton.Again);
            c.Until(() => c.State.Now.MayAgain, dt, 10f);
            var ready = (float)(c.Seconds - afterAt);
            c.Run(4f, dt);
            var stays = c.State.Speed;
            t.Check($"afterwards at {fps:F0} fps: it stays slow (x{F(slow)} after {Climax.AfterEase + 0.5f:F1} s, x{F(stays)} eight seconds on) until \"Again\", which is ready {F(ready)} s after the climax and not before",
                MathF.Abs(picked - 0.75f) < 0.01f && MathF.Abs(slow - Climax.AfterSpeed) < 0.01f && stays == Climax.AfterSpeed && !early && MathF.Abs(ready - Climax.AgainAfter) < frame
                && c.State.Now.Phase == IntimatePhase.After && c.State.Now is { MaySlower: false, MayFaster: false, MayClimax: false });

            var rates = new Rates();
            Watch(c, rates, dt, 0f);
            var breath = c.B.Climax.Breath;
            var again = c.Press(IntimateButton.Again);
            c.Frame(dt);
            Watch(c, rates, dt, dt);
            var breathNext = c.B.Climax.Breath;
            var at = dt;
            c.Run(IntimatePace.AgainFor - dt, dt, () =>
            {
                at += dt;
                Watch(c, rates, dt, at);
            });
            var back = c.State.Speed;
            c.Run(1f, dt, () => Watch(c, rates, dt, at += dt));
            var slowly = IntimatePace.Of(IntimatePace.Again);
            t.Check($"again at {fps:F0} fps: the round starts over slowly, not at the pace picked before the climax: x{F(back)} two seconds later, x{F(c.State.Speed)} a second after that (picked before: x{F(picked)}), \"Climax\" resting",
                again && slowly < picked - 0.1f && c.State.Now.Phase == IntimatePhase.Flow && MathF.Abs(back - slowly) < 0.03f && MathF.Abs(c.State.Speed - slowly) < 0.005f && c.State.Flow.Step == IntimatePace.Again
                && c.State.Now is { MayClimax: false, MaySlower: true, MayFaster: true, MayAgain: false } && c.State.LastDid == IntimateDid.Again);
            t.Check($"again at {fps:F0} fps: the breath goes on through the press ({F(breath, "F3")} then {F(breathNext, "F3")} degrees) and no body steps (chest {F(rates.Of(ChestPace), "F1")} deg/s, head {F(rates.Of(HeadPace), "F0")} mm/s, "
                    + $"belly {F(rates.Of(BellyPace), "F1")} mm/s, speed {F(rates.Of(SpeedPace))} x/s)",
                breath > 0f && breathNext > 0f && MathF.Abs(breathNext - breath) < 12f * dt && rates.Of(ChestPace) < 25f && rates.Of(HeadPace) < 125f && rates.Of(BellyPace) < 85f && rates.Of(SpeedPace) < 1f);

            var wait = (float)c.Seconds;
            var tooSoon = c.Press(IntimateButton.Climax);
            c.Until(() => c.State.Now.MayClimax, dt, 15f);
            t.Check($"again at {fps:F0} fps: \"Climax\" does something again {F((float)c.Seconds - wait + IntimatePace.AgainFor + 1f)} s after \"Again\"",
                !tooSoon && MathF.Abs((float)c.Seconds - wait + IntimatePace.AgainFor + 1f - Climax.RestAfterAgain) < frame + dt);
        }
    }

    /// <summary> One frame of a round, as far as a second round has to match it. </summary>
    private readonly record struct RoundFrame(IntimatePhase Phase, int Pulse, float Speed, float Girth, float Tip, float Hips, float Opening, float Belly, float Arch, float Eye, float OtherLid, float Toy, string Buttons);

    /// <summary> "Again" begins the new round slowly, whatever the pace was before the climax, for the partner too. </summary>
    private static void AgainBeginsSlowly(T t)
    {
        (int Before, int After, int Partner, bool Pressed) Round(IntimateButton button, int presses)
        {
            var (flow, other) = (new IntimateFlow(), new IntimateFlow());
            long now = 1_000_000;
            for (var i = 0; i < presses; i++)
                flow.Press(button, now);
            var before = flow.Step;
            flow.Press(IntimateButton.Climax, now);
            other.Merge(flow.Share(now), now, true);
            now += (long)((ToAgain + 0.5) * 1_000_000.0);
            var pressed = flow.Press(IntimateButton.Again, now);
            other.Merge(flow.Share(now), now, true);
            return (before, flow.Step, other.Step, pressed);
        }

        var fastest = Round(IntimateButton.Faster, 3);
        var usual = Round(IntimateButton.Faster, 0);
        var slow = Round(IntimateButton.Slower, 2);
        var slowest = Round(IntimateButton.Slower, 3);
        string Name(int step) => IntimatePace.Labels[step];
        t.Check($"again: the new round begins at {Name(IntimatePace.Again)}, not at the pace before the climax: after {Name(fastest.Before)} it is {Name(fastest.After)}, after {Name(usual.Before)} {Name(usual.After)}, after {Name(slow.Before)} {Name(slow.After)}",
            fastest is { Before: IntimatePace.Top, After: IntimatePace.Again, Pressed: true } && usual is { Before: IntimatePace.Start, After: IntimatePace.Again } && slow is { Before: IntimatePace.Again, After: IntimatePace.Again }
            && IntimatePace.Of(IntimatePace.Again) < IntimatePace.Of(IntimatePace.Start));
        t.Check($"again: a pace slower than that stays as it was (after {Name(slowest.Before)} it is {Name(slowest.After)})", slowest is { Before: 0, After: 0, Pressed: true });
        t.Check("again: the partner's screen begins at the same pace", fastest.Partner == fastest.After && usual.Partner == usual.After && slowest.Partner == slowest.After);
    }

    private static void SecondRound(T t)
    {
        foreach (var fps in new[] { 60f, 144f })
        {
            var dt = 1f / fps;
            using var c = new Couple(tremble: false).Begin(dt);

            while (c.State.Flow.Step > IntimatePace.Again)
                c.Press(IntimateButton.Slower);
            c.Run(3f, dt);

            List<RoundFrame> Round()
            {
                var frames = new List<RoundFrame>();
                c.Press(IntimateButton.Climax, earlier: 3000);
                c.Run(ToAgain + 0.5f, dt, () =>
                {
                    var now = c.State.Now;
                    frames.Add(new RoundFrame(now.Phase, now.Climax.Pulse, c.State.Speed, c.Girth(0), c.Girth(5), c.Hips(), c.Opening(), c.Belly(), Turned(c.Taker, "j_asi_a_l"),
                        TurnedAgainst(c.Taker, "j_f_eye_l", "j_f_face", 1), -FaceMoved(c.Giver, "j_f_mabup_01_l").Y * 1000f, c.State.Toy,
                        (now.MaySlower ? "S" : "") + (now.MayFaster ? "F" : "") + (now.MayClimax ? "C" : "") + (now.MayAgain ? "A" : "")));
                });
                c.Press(IntimateButton.Again);
                return frames;
            }

            (int Steps, float Speed, float Girth, float Hips, float Opening, float Belly, float Arch, float Face, float Toy) Compare(List<RoundFrame> one, List<RoundFrame> two)
            {
                (int Steps, float Speed, float Girth, float Hips, float Opening, float Belly, float Arch, float Face, float Toy) d = default;
                for (var i = 0; i < one.Count && i < two.Count; i++)
                {
                    var (a, b) = (one[i], two[i]);
                    if (a.Phase != b.Phase || a.Pulse != b.Pulse || a.Buttons != b.Buttons)
                        d.Steps++;
                    d.Speed = MathF.Max(d.Speed, MathF.Abs(a.Speed - b.Speed));
                    d.Girth = MathF.Max(d.Girth, MathF.Max(MathF.Abs(a.Girth - b.Girth), MathF.Abs(a.Tip - b.Tip)));
                    d.Hips = MathF.Max(d.Hips, MathF.Abs(a.Hips - b.Hips));
                    d.Opening = MathF.Max(d.Opening, MathF.Abs(a.Opening - b.Opening));
                    d.Belly = MathF.Max(d.Belly, MathF.Abs(a.Belly - b.Belly));
                    d.Arch = MathF.Max(d.Arch, MathF.Abs(a.Arch - b.Arch));
                    d.Face = MathF.Max(d.Face, MathF.Max(MathF.Abs(a.Eye - b.Eye), MathF.Abs(a.OtherLid - b.OtherLid)));
                    d.Toy = MathF.Max(d.Toy, MathF.Abs(a.Toy - b.Toy));
                }

                return d;
            }

            var first = Round();

            c.Until(() => c.State.Now.MayClimax, dt, 15f);
            var second = Round();
            var soon = Compare(first, second);
            t.Check($"second round at {fps:F0} fps: the same timeline frame for frame ({first.Count} frames; phases, pulses and live buttons differ in {soon.Steps}; speed {soon.Speed:F4} and toys {soon.Toy:F4} apart at the most)",
                first.Count == second.Count && soon.Steps == 0 && soon.Speed < 0.002f && soon.Toy < 0.002f && first.Any(f => f.Phase == IntimatePhase.Build) && first.Count(f => f.Pulse == 5) > 0 && first[^1].Buttons == "A");
            t.Check($"second round at {fps:F0} fps: and the same on the bodies but for the last of the first one's breath and belly (apart at the most: swelling {soon.Girth:F4}, hips {soon.Hips:F3} mm, opening {soon.Opening:F3} mm, "
                    + $"belly {soon.Belly:F2} mm, thighs {soon.Arch:F2} degrees, faces {soon.Face:F2})",
                soon.Girth < 0.002f && soon.Hips < 0.02f && soon.Opening < 0.05f && soon.Belly < 0.8f && soon.Arch < 0.1f && soon.Face < 0.15f);

            c.Run(Climax.BreathFor, dt);
            var third = Round();
            var later = Compare(second, third);
            c.Run(Climax.BreathFor + Climax.RestAfterAgain, dt);
            var fourth = Round();
            var clean = Compare(third, fourth);
            t.Check($"second round at {fps:F0} fps: begun once nothing is left of the one before, two rounds are the same in everything (swelling {clean.Girth:F5}, hips {clean.Hips:F4} mm, opening {clean.Opening:F4} mm, "
                    + $"belly {clean.Belly:F4} mm, thighs {clean.Arch:F3} degrees, faces {clean.Face:F3}, speed {clean.Speed:F5}; {clean.Steps} frames differ)",
                third.Count == fourth.Count && clean.Steps == 0 && clean.Speed < 1e-4f && clean.Girth < 1e-4f && clean.Hips < 0.005f && clean.Opening < 0.01f && clean.Belly < 0.02f && clean.Arch < 0.03f && clean.Face < 0.15f && later.Steps == 0);
        }
    }

    /// <summary> Two screens of the same couple, each with its own state and its own clock, telling each other as pairing will. </summary>
    private static void TwoScreensAfterAgain(T t)
    {
        foreach (var (delay, unknown) in new[] { (100, 30), (400, 120), (900, 400) })
        {
            var (a, b) = (new IntimateState(), new IntimateState());
            var (partnerOfA, partnerOfB) = (new object(), new object());
            const long offsetB = 7_654_321_000;
            var mail = new List<(int Due, bool ToB, IntimateWire.Says Says, IntimateShared Said, int WrittenAt)>();
            var presses = new List<(int At, char Who, IntimateButton Button)>
            {
                (2_000, 'A', IntimateButton.Slower),
                (4_000, 'B', IntimateButton.Climax),
                (4_000 + (int)(ToAgain * 1000f) + 1500, 'A', IntimateButton.Again),
                (4_000 + (int)(ToAgain * 1000f) + 1500 + 10_000 + delay + 100, 'B', IntimateButton.Climax),
            };
            var took = new List<bool>();
            int phasesApart = 0, lastApart = 0, stepsApart = 0;
            float speedApart = 0f, pulseApart = 0f;
            var until = presses[^1].At + (int)(ToAfter * 1000f) + 2000;
            for (var ms = 0; ms <= until; ms++)
            {
                long nowA = ms * 1000L, nowB = ms * 1000L + offsetB;
                a.Step(new IntimateSeen(true, partnerOfA, true, true, true), true, nowA, 0.001f);
                b.Step(new IntimateSeen(true, partnerOfB, true, true, true), false, nowB, 0.001f);
                var pressed = false;
                foreach (var (at, who, button) in presses)
                {
                    if (at != ms)
                        continue;

                    took.Add(who == 'A' ? a.Press(button, nowA) : b.Press(button, nowB));
                    pressed = true;
                }

                if (a.Active && b.Active && (ms % 1000 == 0 || pressed || a.Dirty || b.Dirty))
                {
                    mail.Add((ms + delay, true, a.Says, a.Share(nowA), ms));
                    mail.Add((ms + delay, false, b.Says, b.Share(nowB), ms));
                    a.Dirty = b.Dirty = false;
                }

                for (var i = 0; i < mail.Count;)
                {
                    if (mail[i].Due > ms)
                    {
                        i++;
                        continue;
                    }

                    var age = ms - mail[i].WrittenAt - unknown;
                    if (mail[i].ToB)
                        b.Hear(mail[i].Says, mail[i].Said, nowB - age * 1000L, theirsWinsTies: true, nowB);
                    else
                        a.Hear(mail[i].Says, mail[i].Said, nowA - age * 1000L, theirsWinsTies: false, nowA);
                    mail.RemoveAt(i);
                }

                if (!a.Active || !b.Active)
                    continue;

                if (a.Now.Phase != b.Now.Phase)
                {
                    phasesApart++;
                    lastApart = ms;
                }

                if (a.Flow.Step != b.Flow.Step)
                    stepsApart++;
                if (ms > presses[^1].At + delay + 1200)
                {
                    speedApart = MathF.Max(speedApart, MathF.Abs(a.Speed - b.Speed));
                    if (a.Flow.HasClimax && b.Flow.HasClimax)
                        pulseApart = MathF.Max(pulseApart, MathF.Abs(a.Flow.ClimaxAt - (b.Flow.ClimaxAt - offsetB)) / 1000f);
                }
            }

            var most = 6 * (delay + 2 * unknown + 40);
            t.Check($"two screens, mailbox {delay} ms ({unknown} ms of it unknown): slower, a climax, \"Again\" by the other and a second climax all go through on both, at the slow pace \"Again\" begins at (pressed {string.Join(",", took)})",
                took.Count == 4 && took.All(x => x) && a.Flow.Rev == 4 && b.Flow.Rev == 4 && a.Flow.Step == IntimatePace.Again && b.Flow.Step == IntimatePace.Again && a.InStep(until * 1000L) && b.InStep(until * 1000L + offsetB)
                && a.LastBy == IntimateWho.Partner && b.LastBy == IntimateWho.Me && a.LastDid == IntimateDid.Climax);
            t.Check($"two screens, mailbox {delay} ms: they are in different parts of it only while a message is on its way ({phasesApart} ms in all, {stepsApart} ms on different paces), "
                    + $"and in the second climax the two are {pulseApart:F0} ms apart at the most (speed x{speedApart:F3})",
                phasesApart < most && stepsApart <= 2 * (delay + 2) && pulseApart <= unknown + 1f && speedApart < 0.02f + 0.004f * unknown && a.Now.Phase == b.Now.Phase && lastApart < until - 1500);
        }
    }

    private static void EndsAfterOut(T t)
    {
        foreach (var fps in FrameRates)
        {
            var dt = 1f / fps;
            var frame = 1.5f * dt;
            using var c = new Couple().Begin(dt);
            c.Press(IntimateButton.Climax);

            c.Until(() => c.State.Now.Climax.Pulse == 2, dt, 15f);
            c.GlideTo(0.04f, 0.40f, 1f, dt);
            var pulses = new HashSet<int>();
            c.Until(() => c.State.Now.Phase == IntimatePhase.After, dt, 10f, () => pulses.Add(c.State.Now.Climax.Pulse));
            var through = c.State.Active && !LinkEngine.IntimateLinkOf(c.B).In && pulses.Contains(5);
            var afterAt = c.Seconds;
            c.Until(() => !c.State.Active, dt, 25f);
            var ended = (float)(c.Seconds - afterAt);
            t.Check($"ends at {fps:F0} fps: out in the middle of the climax, it plays through; then intimate mode ends {F(ended)} s after ({c.State.Watch.Why})",
                through && MathF.Abs(ended - IntimateWatch.EndAfterClimax) < frame + dt && c.State.Watch.Why == "out for a while after the climax");
            c.Run(2f, dt);
            t.Check($"ends at {fps:F0} fps: and both bodies are as the animation has them once it has faded", c.State.Shown == 0f && c.Giver.PoseIsUntouched(out _) && c.Taker.PoseIsUntouched(out _));
        }

        {
            const float dt = 1f / 60f;
            using var c = new Couple().Begin(dt);
            c.Press(IntimateButton.Climax);
            c.Until(() => c.State.Now.MayAgain, dt, 25f);
            c.Press(IntimateButton.Again);
            var began = double.NaN;
            void Out()
            {
                if (double.IsNaN(began) && !LinkEngine.IntimateLinkOf(c.B).In)
                    began = c.Seconds;
            }

            c.GlideTo(0.04f, 0.40f, 1f, dt, Out);
            c.Until(() => !c.State.Active, dt, 25f, Out);
            var ended = (float)(c.Seconds - began);
            t.Check($"ends: out after \"Again\" it ends as ever, {F(ended)} s after ({c.State.Watch.Why})", MathF.Abs(ended - IntimateWatch.EndAfter) < 3f * dt && c.State.Watch.Why == "out for a while");
        }
    }

    private static void PartnerWithoutTheMode(T t)
    {
        const float dt = 1f / 60f;
        foreach (var ownGives in new[] { false, true })
        {
            using var c = new Couple(ownGives).Begin(dt);
            c.Run(1f, dt);
            var arch = Turned(c.Taker, "j_asi_a_l");
            var (opening, excite) = (c.Opening(), c.B.React.Excite);
            var alone = c.State.Active && !c.State.InStep(c.Micros) && ReferenceEquals(c.State.Partner, c.Other) && c.State.Gives == ownGives;
            c.Press(IntimateButton.Climax);
            (float Girth, float Hips, float Arch, float Opening, float Excite, float Eye, float OtherLid) most = default;
            c.Until(() => c.State.Now.Climax.Pulse == 1, dt, 12f, () =>
            {
                most = (MathF.Max(most.Girth, c.Girth(2) - 1f), MathF.Max(most.Hips, c.Pressed()), MathF.Max(most.Arch, Turned(c.Taker, "j_asi_a_l") - arch), MathF.Max(most.Opening, c.Opening() - opening),
                    MathF.Max(most.Excite, c.B.React.Excite - excite), MathF.Max(most.Eye, TurnedAgainst(c.Taker, "j_f_eye_l", "j_f_face", 1)), MathF.Max(most.OtherLid, -FaceMoved(c.Giver, "j_f_mabup_01_l").Y * 1000f));
            });

            t.Check(ownGives
                    ? $"partner without the mode, entered: on this screen their body still shows the climax (face {F(most.Eye, "F1")} degrees, trembling +{F(most.Excite)}, opening +{F(most.Opening, "F1")} mm, thighs +{F(most.Arch, "F1")} degrees), only on this screen"
                    : $"partner without the mode, whose plug it is: on this screen their body still shows the climax (plug +{most.Girth * 100f:F0} %, hips {F(most.Hips, "F1")} mm, eyes shut {F(most.OtherLid, "F1")} mm), only on this screen",
                alone && !c.State.InStep(c.Micros) && c.Other.Climax.Shows
                && (ownGives ? most is { Eye: > 9f, Excite: > 0.3f, Opening: > 3f, Arch: > 0.7f } : most is { Girth: > 0.29f, Hips: > 18f, OtherLid: > 3.3f }));
        }
    }

    /// <summary> Who counts as a body's partner for the cum (and so gets its whole skin read): both ends of a plug that is in, with or without intimate mode. </summary>
    private static void CumPartners(T t)
    {
        const float dt = 1f / 60f;
        using var c = new Couple().Begin(dt);
        var cara = new Member(CharacterSetup.CreateDefault("Cara"), "Cara");
        var inside = LinkEngine.IntimateLinkOf(c.B).In;
        t.Check("cum partners: with the plug in, each end is the other's partner, intimate mode or not",
            inside && ReferenceEquals(Cum.CumConsent.PartnerOf(c.A, null), c.B) && ReferenceEquals(Cum.CumConsent.PartnerOf(c.B, null), c.A)
            && ReferenceEquals(Cum.CumConsent.PartnerOf(c.A, cara), c.B));
        t.Check("cum partners: a body nobody is in with has none; the user's partner in intimate mode counts for the user only",
            Cum.CumConsent.PartnerOf(cara, c.A) == null && !cara.IsLocal);

        cara.IsLocal = true;
        var forUser = Cum.CumConsent.PartnerOf(cara, c.A);
        cara.IsLocal = false;
        t.Check("cum partners: the user with no plug in has their partner in intimate mode", ReferenceEquals(forUser, c.A));

        c.GlideTo(0.04f, 0.40f, 1f, dt);
        c.Run(0.5f, dt);
        t.Check("cum partners: once the plug is out, a body that is not the user has none", !LinkEngine.IntimateLinkOf(c.A).In && Cum.CumConsent.PartnerOf(c.A, null) == null);
    }

    /// <summary> With no looping animation to slow or speed up (or no way to), the pace still sets what Entwine itself moves. </summary>
    private static void PaceMovesTheBodies(T t)
    {
        const float dt = 1f / 60f;

        {
            using var c = new Couple().Begin(dt);
            for (var k = 0; k < 4; k++)
                c.Press(IntimateButton.Slower);
            var rates = new List<float>();
            var measured = new List<float>();
            var amounts = new List<float>();
            for (var step = 0; step < IntimatePace.Speeds.Length; step++)
            {
                if (step > 0)
                    c.Press(IntimateButton.Faster);
                c.Run(3f, dt);
                var began = c.B.React.ExciteTime;
                c.Run(2f, dt);
                rates.Add(c.B.Climax.Rate);
                measured.Add((c.B.React.ExciteTime - began) / 2f);
                amounts.Add(c.B.React.Excite);
            }

            t.Check($"pace, own motion: an excited body trembles and breathes x{string.Join(", ", measured.Select(m => F(m)))} as fast from Slowest to Fast, as much as ever ({F(amounts.Min())} to {F(amounts.Max())})",
                rates.Zip([0.76f, 0.82f, 0.90f, 1.00f, 1.12f], (a, b) => MathF.Abs(a - b)).All(d => d < 0.005f) && measured.Zip(rates, (a, b) => MathF.Abs(a - b)).All(d => d < 0.01f)
                && amounts.Max() - amounts.Min() < 0.02f && c.A.Climax.Rate == c.B.Climax.Rate);

            c.Press(IntimateButton.Climax);
            c.Until(() => c.State.Now.Phase == IntimatePhase.Climax, dt, 10f);
            var fast = c.B.Climax.Rate;
            c.Run(2f, dt);
            t.Check($"pace, own motion: quicker in the build-up (x{F(fast)}), slowest while the two hold still for the pulses (x{F(c.B.Climax.Rate)})", fast is > 1.2f and <= 1.25f && MathF.Abs(c.B.Climax.Rate - 0.7f) < 0.005f);
        }

        {
            using var off = new Couple(tremble: false).Begin(dt, to: 0.075f);
            var moved = 0f;
            off.Run(4f, dt, () => moved = MathF.Max(moved, MathF.Abs(off.Hips())));
            t.Check($"pace, own motion: with \"Rock when still\" off, as it comes, no hips move by themselves ({F(moved, "F2")} mm)", moved == 0f && !off.State.RockWhenStill && off.A.Climax.Rock == 0f);

            using var c = new Couple(tremble: false);
            c.State.RockWhenStill = true;
            c.Begin(dt, to: 0.075f);
            for (var k = 0; k < 4; k++)
                c.Press(IntimateButton.Slower);
            var strokes = new List<float>();
            var reach = new List<float>();
            var fastest = 0f;
            for (var step = 0; step < IntimatePace.Speeds.Length; step++)
            {
                if (step > 0)
                    c.Press(IntimateButton.Faster);
                c.Run(3f, dt);

                float path = 0f, most = 0f, last = c.Hips();
                const float watch = 20f;
                c.Run(watch, dt, () =>
                {
                    var now = c.Hips();
                    path += MathF.Abs(now - last);
                    fastest = MathF.Max(fastest, MathF.Abs(now - last) / dt);
                    most = MathF.Max(most, now);
                    last = now;
                });
                strokes.Add(path / (2f * most) / watch);
                reach.Add(most);
            }

            var expected = IntimatePace.Speeds.Select(s => IntimateState.RockHertz * s).ToArray();
            t.Check($"pace, own motion: switched on, with nothing looping, the hips of the one whose plug it is rock {string.Join(", ", strokes.Select(x => F(x)))} strokes a second from Slowest to Fastest, "
                    + $"{F(reach.Min(), "F0")} mm in each time, {F(fastest, "F0")} mm a second at the quickest",
                strokes.Zip(expected, (a, b) => MathF.Abs(a - b) / b).All(d => d < 0.06f) && reach.All(r => MathF.Abs(r - IntimateState.RockDepth * 1000f) < 1f)
                && fastest < 100f * IntimatePace.Speeds[^1] / 1.30f);

            c.Press(IntimateButton.Climax);
            c.Until(() => c.State.Now.Climax.Pulse == 2, dt, 15f);
            var before = c.A.Climax.Rock;
            c.Run(0.5f, dt);
            var held = MathF.Abs(c.A.Climax.Rock - before) * 1000f / 0.5f;
            c.Until(() => c.State.Now.MayAgain, dt, 15f);
            c.Press(IntimateButton.Again);
            c.Run(4f, dt);
            c.Loop = true;
            c.Run(2.5f, dt);
            t.Check($"pace, own motion: through the pulses the rocking slows to a crawl ({F(held, "F1")} mm a second), and with a looping animation playing there is none ({F(c.A.Climax.Rock * 1000f, "F2")} mm)",
                held < 20f && c.A.Climax.Rock == 0f && c.Hips() == 0f && c.State.Active);
        }
    }

    /// <summary> A setup as Entwine 0.19 reads a code: a few of the settings it knew, and none of the climax's. </summary>
    private sealed class SetupOf019
    {
        public string Name { get; set; } = string.Empty;
        public List<SocketSetup>? Sockets { get; set; }
        public bool Reacts { get; set; } = true;
        public float ReactStrength { get; set; } = 1f;
        public string Expression { get; set; } = string.Empty;
        public bool Excited { get; set; }
        public float ExcitedStrength { get; set; } = 1f;
    }

    private static byte[] JsonOf(string code)
    {
        using var input = new DeflateStream(new MemoryStream(Convert.FromBase64String(code["ENT1:".Length..])), CompressionMode.Decompress);
        using var json = new MemoryStream();
        input.CopyTo(json);
        return json.ToArray();
    }

    private static void ClimaxSettingsTravel(T t)
    {
        var mine = CharacterSetup.CreateDefault("Me");
        t.Check("climax, settings: a new setup takes part, makes the face, at the usual strength", mine is { Climax: true, ClimaxFace: true, ClimaxStrength: 1f });

        mine.Climax = false;
        mine.ClimaxFace = false;
        mine.ClimaxStrength = 0.6f;
        mine.Expression = "bliss";
        mine.Excited = true;
        var code = ShareCode.EncodeForPairs(mine);
        var ok = ShareCode.TryDecode(code, out var sent, out _);
        t.Check("climax, settings: a pair gets all three", ok && sent is { Climax: false, ClimaxFace: false } && MathF.Abs(sent.ClimaxStrength - 0.6f) < 1e-6f);

        ok = ShareCode.TryDecode(ShareCode.Encode(mine), out var copied, out _);
        t.Check("climax, settings: and so does a code copied by hand", ok && copied is { Climax: false, ClimaxFace: false } && MathF.Abs(copied.ClimaxStrength - 0.6f) < 1e-6f);

        ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(mine, adult: false), out var everyday, out _);
        var plain = ShareCode.EncodeForPairs(CharacterSetup.CreateDefault("Me"), adult: false);
        t.Check("climax, settings: with adult content off nothing of them goes out: the code is as a new setup's", ok && everyday is { Climax: true, ClimaxFace: true, ClimaxStrength: 1f }
                                                                                                                && SameSettings(ShareCode.EncodeForPairs(mine, adult: false), plain));

        var old = Strip(ShareCode.EncodeForPairs(mine), "Climax", "ClimaxFace", "ClimaxStrength");
        ok = ShareCode.TryDecode(old, out var before, out _);
        t.Check("climax, settings: a setup from before the mode takes part, with the face, at the usual strength",
            ok && !Encoding.UTF8.GetString(JsonOf(old)).Contains("Climax", StringComparison.Ordinal) && before is { Climax: true, ClimaxFace: true, ClimaxStrength: 1f, Excited: true, Expression: "bliss" });

        var json = JsonOf(code);
        SetupOf019? read = null;
        string? problem = null;
        try
        {
            read = JsonSerializer.Deserialize<SetupOf019>(json, new JsonSerializerOptions { IncludeFields = true });
        }
        catch (JsonException e)
        {
            problem = e.Message;
        }

        t.Check($"climax, settings: Entwine 0.19 skips the three and reads the rest ({problem ?? "no complaint"})",
            Encoding.UTF8.GetString(json).Contains("\"ClimaxStrength\"", StringComparison.Ordinal) && read is { Reacts: true, Excited: true, Expression: "bliss" } && read.Sockets is { Count: 2 });

        var odd = new CharacterSetup { ClimaxStrength = float.NaN };
        odd.Sanitize();
        var (big, small) = (new CharacterSetup { ClimaxStrength = 9f }, new CharacterSetup { ClimaxStrength = -1f });
        big.Sanitize();
        small.Sanitize();
        t.Check("climax, settings: a strength that makes no sense is put right", odd.ClimaxStrength == 1f && big.ClimaxStrength == CharacterSetup.MaxClimaxStrength && small.ClimaxStrength == 0f);

        const float dt = 1f / 60f;
        using var c = new Couple(ownGives: true).Begin(dt);
        c.B.Kin = Kin.Pair;
        ShareCode.TryDecode(ShareCode.EncodeForPairs(c.B.Setup), out var theirs, out _);
        theirs.Climax = false;
        ShareCode.TryDecode(ShareCode.EncodeForPairs(theirs), out theirs, out _);
        c.B.Setup = theirs;
        c.Run(1f, dt);

        // By how far the thighs open, whatever else the legs do: its body still goes along as the user's hips press in, and its legs give for that.
        var arch = Opened(c.Taker, "j_asi_a_l");
        c.Press(IntimateButton.Climax);
        float eye = 0f, further = 0f, girth = 0f;
        c.Until(() => c.State.Now.Climax.Pulse == 1, dt, 12f, () =>
        {
            eye = MathF.Max(eye, TurnedAgainst(c.Taker, "j_f_eye_l", "j_f_face", 1));
            further = MathF.Max(further, Opened(c.Taker, "j_asi_a_l") - arch);
            girth = MathF.Max(girth, c.Girth(2) - 1f);
        });
        t.Check($"climax, settings: a pair set to take no part shows none of it on this screen (eyes {F(eye, "F2")} degrees, thighs +{F(further, "F2")}), while the user's own plug swells (+{girth * 100f:F0} %)",
            c.State.Active && eye < 0.1f && further < 0.5f && girth > 0.29f);
    }

    /// <summary> Two codes say the same of the climax's three settings. </summary>
    private static bool SameSettings(string a, string b)
    {
        using var first = JsonDocument.Parse(JsonOf(a));
        using var second = JsonDocument.Parse(JsonOf(b));
        static string Of(JsonElement root, string name) => root.TryGetProperty(name, out var value) ? value.GetRawText() : "left out";
        return new[] { "Climax", "ClimaxFace", "ClimaxStrength" }.All(name => Of(first.RootElement, name) == Of(second.RootElement, name));
    }
}
