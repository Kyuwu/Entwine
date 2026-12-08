using System;
using System.Collections.Generic;
using System.Linq;
using Entwine.Deform;
using Entwine.Intimate;

namespace Entwine.Tests;

/// <summary>
/// What is left on the two bodies when a climax goes before it is over: the partner's word that they held back comes
/// in the middle of a pulse, a newer climax takes the place of the one that was on, the same climax is heard to have
/// begun a moment earlier, or a switch goes off after a climax with the belly still fuller. Whatever goes, it goes as
/// a body moves by itself, never in one frame; and what a switch takes away is gone with it, never left for later.
/// On the real engine at 30, 60 and 144 frames a second. Run with the word "mode".
/// </summary>
internal static partial class EnteringTests
{
    public static void RunTails(T t)
    {
        foreach (var ownGives in new[] { true, false })
            LetGoMidPulse(t, "the partner's hold-back heard", ownGives, c =>
            {
                var flow = c.State.Flow;
                return c.State.Hear(IntimateWire.Says.On, new IntimateShared((ushort)(flow.Rev + 1), (byte)Math.Max(flow.Step - 1, 0), false, 0), c.Micros, true, c.Micros);
            });

        LetGoMidPulse(t, "a newer climax heard", true, c =>
        {
            var flow = c.State.Flow;
            return c.State.Hear(IntimateWire.Says.On, new IntimateShared((ushort)(flow.Rev + 2), (byte)Math.Max(flow.Step - 1, 0), true, 500, true), c.Micros, true, c.Micros);
        });

        foreach (var earlier in new[] { 40, 100, 300 })
            LetGoMidPulse(t, $"the same climax heard {earlier} ms earlier", false, c =>
            {
                // No news for anybody else: the flow only says when it began, and the bodies catch up with it.
                var flow = c.State.Flow;
                c.State.Hear(IntimateWire.Says.On, new IntimateShared(flow.Rev, (byte)flow.Step, true, (int)((flow.ClimaxAt - c.Micros) / 1000) - earlier, true), c.Micros, true, c.Micros);
                return flow.ShownAt - flow.ClimaxAt >= (earlier - 1) * 1000L;
            }, partnerPressed: true);

        foreach (var how in new[] { "intimate mode's switch off", "adult content off", "the entered body's \"Climax\" off", "the other body's \"Climax\" off", "a one-off emote of the one entered" })
            FillGoesWithTheSwitch(t, how);
    }

    /// <summary>
    /// A quarter of a second into the first pulse, the swelling on its way and the hips pushing, the climax goes from
    /// under the bodies by what <paramref name="cut"/> hears. Everything a climax moves is watched for two and a half
    /// seconds: nothing may go faster than a body does when its climax is cut short anyway, and nothing may go more
    /// than 1.6 times as fast at 144 frames a second as at 60 (a jump in one frame would be 2.4).
    /// </summary>
    private static void LetGoMidPulse(T t, string what, bool ownGives, Func<Couple, bool> cut, bool partnerPressed = false)
    {
        var all = new List<Rates>();
        var cuts = new List<string>();
        var took = true;
        foreach (var fps in FrameRates)
        {
            var dt = 1f / fps;
            using var c = new Couple(ownGives).Begin(dt);
            if (partnerPressed)
            {
                var flow = c.State.Flow;
                took &= c.State.Hear(IntimateWire.Says.On, new IntimateShared((ushort)(flow.Rev + 1), (byte)flow.Step, true, 600, true), c.Micros, true, c.Micros);
            }
            else
            {
                c.Press(IntimateButton.Climax);
            }

            // A sixth of a second is a whole number of frames at 30, 60 and 144: the same moment at each.
            c.Run(7f + 1f / 3f, dt);
            c.Frame(dt);
            var rates = new Rates();
            Watch(c, rates, dt, 0f);
            var before = (Girth: c.Girth(1), Hips: c.Hips(), Pulse: c.State.Now.Climax.Pulse);
            took &= before.Pulse == 0 && cut(c);
            c.Frame(dt);
            Watch(c, rates, dt, dt);
            cuts.Add($"{fps:F0} fps: bone b +{F((before.Girth - 1f) * 100f, "F1")} % -> +{F((c.Girth(1) - 1f) * 100f, "F1")} %, hips {F(before.Hips, "F1")} -> {F(c.Hips(), "F1")} mm in the frame");
            var at = dt;
            c.Run(2.5f, dt, () =>
            {
                at += dt;
                Watch(c, rates, dt, at);
            });
            all.Add(rates);
        }

        var wrong = new List<string>();
        var (worst, worstRatio) = (string.Empty, 0f);
        foreach (var name in all[0].Names)
        {
            var paces = all.Select(r => r.Of(name)).ToArray();
            var said = $"{name} {string.Join(", ", paces.Select(p => F(p, "F1")))}";
            // The speed of the animations eases to a newer climax's own as it does to any pace.
            var most = name == SpeedPace ? 4f : MostCut(name);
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

        t.Check($"climax let go of in the middle of a pulse, {what} (own body {(ownGives ? "gives" : "is entered")}): nothing jumps (at 144 fps nothing more than {F(worstRatio)} times as fast as at 60: {worst}; {cuts[1]})"
                + (wrong.Count > 0 ? "; TOO FAST: " + string.Join(" | ", wrong) : string.Empty),
            took && wrong.Count == 0);
    }

    /// <summary>
    /// After a climax, with the plug still in and the belly still fuller from it, something takes the climax away:
    /// the fuller belly goes with it, as everything else does, and is gone, not kept for when it comes back. The bulge
    /// is then what it is for a couple that never had a climax.
    /// </summary>
    private static void FillGoesWithTheSwitch(T t, string how)
    {
        var good = true;
        var notes = new List<string>();
        var paces = new List<float>();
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

            c.Press(IntimateButton.Climax);
            Both(Climax.Lead + Climax.BuildFor + Climax.ClimaxFor + 0.5f);
            var e = c.B.Sockets[0].Enter;
            var full = e.Fill * e.FillShown;
            var phase = c.State.Now.Phase;

            switch (how)
            {
                case "intimate mode's switch off":
                    c.Allowed = twin.Allowed = false;
                    break;
                case "adult content off":
                    c.Allowed = twin.Allowed = false;
                    c.World.Engine.AllowAdult = twin.World.Engine.AllowAdult = false;
                    break;
                case "the entered body's \"Climax\" off":
                    c.B.Setup.Climax = twin.B.Setup.Climax = false;
                    break;
                case "the other body's \"Climax\" off":
                    c.A.Setup.Climax = twin.A.Setup.Climax = false;
                    break;
                default:
                    c.B.Emoting = twin.B.Emoting = true;
                    break;
            }

            // How fast the fuller belly goes, as a share of the whole a second; and when it is gone.
            var (steepest, last, gone, step) = (0f, full, float.NaN, 0f);
            Both(2.5f, () =>
            {
                step += dt;
                var shown = e.Fill * e.FillShown;
                steepest = MathF.Max(steepest, MathF.Abs(shown - last) / MathF.Max(full, 1e-6f) / dt);
                last = shown;
                if (float.IsNaN(gone) && e.Fill == 0f && e.FillTop == 0f && e.FillShown == 0f)
                    gone = step;
            });

            var bulge = c.B.Sockets[0].Enter.Bulge;
            var plain = twin.B.Sockets[0].Enter.Bulge;

            // And when it comes back within the twenty seconds the belly would have stayed fuller: nothing of it is there.
            if (how.Contains("Climax", StringComparison.Ordinal))
                (c.A.Setup.Climax, c.B.Setup.Climax, twin.A.Setup.Climax, twin.B.Setup.Climax) = (true, true, true, true);
            else
                (c.Allowed, twin.Allowed, c.World.Engine.AllowAdult, twin.World.Engine.AllowAdult, c.B.Emoting, twin.B.Emoting) = (true, true, true, true, false, false);
            Both(1f);
            var back = e.Fill == 0f && e.FillTop == 0f;

            // Where the plug's own climax goes as well, the bulge is a plain one again; where only the one entered
            // takes no more part, the plug still swells a little as its climax settles, and the bulge with it.
            var plugToo = !how.StartsWith("the entered", StringComparison.Ordinal) && !how.StartsWith("a one-off", StringComparison.Ordinal);
            paces.Add(steepest);
            good &= phase == IntimatePhase.After && full > 0.1f && gone <= 1.5f && steepest < 8f && (!plugToo || MathF.Abs(bulge - plain) <= 0.01f * MathF.Max(plain, 0.1f)) && back;
            notes.Add($"{fps:F0} fps: belly fuller by {full * 100f:F0} %, gone after {F(gone)} s, at most {F(steepest)} of it a second, bulge {F(bulge, "F3")} against {F(plain, "F3")}, not back after: {back}");
        }

        // Eased, not cut: about as fast at 144 frames a second as at 60 (in one frame it would be 2.4 times).
        good &= paces[2] / MathF.Max(paces[1], 1e-6f) < 1.3f;
        t.Check($"climax, the fuller belly after it goes with {how} ({notes[1]}; at 30, 60, 144 fps at most {string.Join(", ", paces.Select(p => F(p)))} of it a second)", good);
    }
}
