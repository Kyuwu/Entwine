using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Entwine.Deform;
using Entwine.Toys;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Entwine.Tests;

/// <summary>
/// The toy link: how what is felt turns into a strength, and the client against a made-up Intiface Central that
/// answers as the real one does and writes down everything it is sent.
/// </summary>
internal static class ToyTests
{
    public static void Run(T t)
    {
        Mapping(t);
        NoClimaxNoChange(t);
        ClimaxPattern(t);
        ClimaxSides(t);
        ClimaxEnds(t);
        Addresses(t);
        AgainstIntiface(t);
        NobodyThere(t);
    }

    private static void Mapping(T t)
    {
        var setting = new ToySetting { Name = "Toy", Min = 0.2f, Max = 0.8f, Curve = ToyCurve.Even };
        var deep = new ToyFeel(1f, 0f, 0f, 0f, 0f, 0f, 0f);
        var half = new ToyFeel(0.5f, 0f, 0f, 0f, 0f, 0f, 0f);
        t.Check("toys: nothing felt, nothing runs", ToyMapping.Strength(setting, ToyFeel.Nothing, 1f) == 0f);
        t.Check($"toys: halfway in is halfway between start and most ({ToyMapping.Strength(setting, half, 1f):F2})", MathF.Abs(ToyMapping.Strength(setting, half, 1f) - 0.5f) < 1e-4f);
        t.Check("toys: and the ceiling holds whatever the toy's own most", MathF.Abs(ToyMapping.Strength(setting, deep, 0.3f) - 0.3f) < 1e-4f);

        setting.Curve = ToyCurve.Gentle;
        var gentle = ToyMapping.Strength(setting, half, 1f);
        setting.Curve = ToyCurve.Strong;
        var strong = ToyMapping.Strength(setting, half, 1f);
        t.Check($"toys: gently rises slower, quickly faster ({gentle:F2} and {strong:F2} halfway)", gentle < 0.5f && strong > 0.5f);

        setting.Curve = ToyCurve.Even;
        setting.Source = ToySource.Holding;
        t.Check("toys: a toy that follows holding hands ignores the rest", ToyMapping.Strength(setting, deep, 1f) == 0f
            && ToyMapping.Strength(setting, new ToyFeel(0f, 0f, 0f, 0f, 0f, 1f, 0f), 1f) > 0.79f);

        setting.Source = ToySource.Everything;
        var held = ToyMapping.Felt(ToySource.Everything, new ToyFeel(0f, 0f, 0f, 0f, 0f, 1f, 0f), false);
        t.Check($"toys: in everything, a held hand counts for less than being entered ({held:F2})", held < 0.5f && ToyMapping.Felt(ToySource.Everything, deep, false) == 1f);

        var still = ToyMapping.Felt(ToySource.BeingEntered, new ToyFeel(0.5f, 0f, 0f, 0f, 0f, 0f, 0f), true);
        var moving = ToyMapping.Felt(ToySource.BeingEntered, new ToyFeel(0.5f, 1.2f, 0f, 0f, 0f, 0f, 0f), true);
        t.Check($"toys: following movement, a thrust is felt more than holding still ({still:F2} and {moving:F2})", moving > still + 0.3f);

        // The two that came later: a hand that has taken hold, and a pet as it lands.
        var grabbed = new ToyFeel(0f, 0f, 0f, 0f, 0f, 0f, 0f, Grabbed: 0.8f);
        var petted = new ToyFeel(0f, 0f, 0f, 0f, 0f, 0f, 0f, Petted: 0.7f);
        setting.Source = ToySource.Grabbed;
        var followsGrab = ToyMapping.Strength(setting, grabbed, 1f) > 0.6f && ToyMapping.Strength(setting, petted, 1f) == 0f && ToyMapping.Strength(setting, deep, 1f) == 0f;
        setting.Source = ToySource.Petted;
        var followsPet = ToyMapping.Strength(setting, petted, 1f) > 0.55f && ToyMapping.Strength(setting, grabbed, 1f) == 0f;
        t.Check("toys: a toy that follows being held runs for a hold and nothing else, and one that follows pets for a pet alone", followsGrab && followsPet);
        t.Check($"toys: in everything, a pet counts as a resting hand and a hold for a little more ({ToyMapping.Felt(ToySource.Everything, petted, false):F2}, {ToyMapping.Felt(ToySource.Everything, grabbed, false):F2})",
            MathF.Abs(ToyMapping.Felt(ToySource.Everything, petted, false) - 0.35f) < 1e-5f && MathF.Abs(ToyMapping.Felt(ToySource.Everything, grabbed, false) - 0.48f) < 1e-5f);
        t.Check("toys: the sources keep the numbers settings saved them by, the new ones after the old; the one slaps had is the pets' now",
            (int)ToySource.Everything == 0 && (int)ToySource.Hugged == 5 && (int)ToySource.Grabbed == 6 && (int)ToySource.Petted == 7);
        setting.Source = (ToySource)99;
        setting.Sanitize();
        t.Check("toys: a source nobody knows becomes everything", setting.Source == ToySource.Everything);

        setting.Enabled = false;
        t.Check("toys: a toy switched off stays still", ToyMapping.Strength(setting, deep, 1f) == 0f);

        t.Check("toys: a toy's name is cleaned the same way every time, so its settings are found again",
            ToySetting.CleanName("  Lush 3  ") == "Lush 3" && ToySetting.CleanName(ToySetting.CleanName(new string('a', 63) + "  b")) == ToySetting.CleanName(new string('a', 63) + "  b"));

        var hostile = new ToySetting { Min = float.NaN, Max = -4f, Source = (ToySource)99, Curve = (ToyCurve)99, Name = new string('x', 300) };
        hostile.Sanitize();
        t.Check("toys: settings with absurd values are forced into range", hostile.Min == 0.1f && hostile.Max >= hostile.Min && hostile.Source == ToySource.Everything && hostile.Name.Length == 64);
    }

    // ---- the climax of intimate mode ----

    private static bool Same(float a, float b) => BitConverter.SingleToInt32Bits(a) == BitConverter.SingleToInt32Bits(b);

    /// <summary> Without a climax every toy runs exactly as it did before there was one. </summary>
    private static void NoClimaxNoChange(T t)
    {
        var feels = new[]
        {
            ToyFeel.Nothing,
            new ToyFeel(1f, 0f, 0f, 0f, 0f, 0f, 0f),
            new ToyFeel(0.5f, 1.2f, 0.3f, -0.7f, 0f, 0f, 0f),
            new ToyFeel(0f, 0f, 0.8f, 0.4f, 0.6f, 0.2f, 0.9f),
            new ToyFeel(0.01f, 0f, 0.015f, 0f, 0.3f, 1f, 0f, Grabbed: 0.8f, Petted: 0.7f),
            new ToyFeel(float.NaN, 0f, 2f, 0f, 0f, 0f, 0f),
        };
        var ceilings = new[] { 0f, 0.3f, 0.65f, 1f, float.NaN };

        // A climax that is none; one that is there, for a toy that does not follow it; and one on the other side.
        var compared = 0;
        var differ = 0;
        foreach (var source in Enum.GetValues<ToySource>())
        {
            foreach (var curve in Enum.GetValues<ToyCurve>())
            {
                foreach (var movement in new[] { false, true })
                {
                    var setting = new ToySetting { Name = "Toy", Min = 0.15f, Max = 0.75f, Source = source, Curve = curve, FollowMovement = movement };
                    foreach (var feel in feels)
                    {
                        foreach (var most in ceilings)
                        {
                            var plain = ToyMapping.Strength(setting, feel, most);
                            compared += 2;
                            if (!Same(ToyMapping.Strength(setting, feel, ToyClimax.None, most), plain))
                                differ++;
                            if (!Same(ToyMapping.Decide(false, false, 0.3f, setting, feel, ToyClimax.None, most), plain))
                                differ++;

                            // In a climax, a toy that follows something else, or the other side of it, is left as it is.
                            foreach (var gives in new[] { false, true })
                            {
                                if (ToyMapping.FollowsClimax(source, gives))
                                    continue;

                                compared++;
                                if (!Same(ToyMapping.Strength(setting, feel, new ToyClimax(1f, 1f, gives), most), plain))
                                    differ++;
                            }
                        }
                    }
                }
            }
        }

        t.Check($"toys: with no climax every toy runs exactly as before, and so does a toy that does not follow it ({compared} cases compared, {differ} differ)", differ == 0 && compared > 2000);

        // Intimate mode on and going at a pace, no climax: the real state says "none", and nothing changes.
        var run = new IntimateRun { Gives = false }.Begin();
        var ease = new ToyClimaxEase();
        var setting2 = new ToySetting { Name = "Toy", Min = 0.2f, Max = 0.8f };
        var entered = new ToyFeel(0.6f, 0f, 0f, 0f, 0f, 0f, 0f);
        var plain2 = ToyMapping.Strength(setting2, entered, 1f);
        var same = run.State.Active;
        for (var k = 0; k < 600; k++)
        {
            if (k == 200)
                run.Press(IntimateButton.Slower);
            if (k == 400)
                run.Press(IntimateButton.Faster);
            run.Frame();
            var climax = ease.Step(run.State.Toy, run.State.Gives, 1f / 60f);
            same &= climax == ToyClimax.None && Same(ToyMapping.Strength(setting2, entered, climax, 1f), plain2);
        }

        t.Check("toys: in intimate mode at any pace, with no climax, the toys go by what is felt as always", same && run.State.Toy < 0f);
        t.Check("toys: which toys go with the climax: one that follows everything, and the side the user is on",
            ToyMapping.FollowsClimax(ToySource.Everything, true) && ToyMapping.FollowsClimax(ToySource.Everything, false)
            && ToyMapping.FollowsClimax(ToySource.Entering, true) && !ToyMapping.FollowsClimax(ToySource.Entering, false)
            && ToyMapping.FollowsClimax(ToySource.BeingEntered, false) && !ToyMapping.FollowsClimax(ToySource.BeingEntered, true)
            && !ToyMapping.FollowsClimax(ToySource.Holding, true) && !ToyMapping.FollowsClimax(ToySource.Petted, false));
    }

    /// <summary> One look of the toy link at a climax: when (seconds after the press), where the flow was, the pattern, and what a toy ran at with the ceiling at 1 and at a half. </summary>
    private readonly record struct ToyLook(float At, IntimatePhase Phase, float Pattern, float Mix, float Strength, float Capped);

    /// <summary>
    /// The real flow of intimate mode from the press of "Climax" on, looked at as the toy link does: every 4 frames of
    /// 60 (66.7 ms), through the hand-over, for a toy that follows <paramref name="source"/>.
    /// </summary>
    private static List<ToyLook> Follow(IntimateRun run, ToyClimaxEase ease, ToySetting setting, ToyFeel feel, float seconds, long pressedAt)
    {
        var looks = new List<ToyLook>();
        var frames = (int)MathF.Round(seconds * 60f);
        for (var k = 0; k < frames; k++)
        {
            run.Frame();
            if (k % 4 != 3)
                continue;

            var climax = ease.Step(run.State.Toy, run.State.Gives, 4f / 60f);
            looks.Add(new ToyLook((run.Micros - pressedAt) / 1_000_000f, run.State.Now.Phase, run.State.Toy, climax.Mix,
                ToyMapping.Strength(setting, feel, climax, 1f), ToyMapping.Strength(setting, feel, climax, 0.5f)));
        }

        return looks;
    }

    private static void ClimaxPattern(T t)
    {
        // The user is the one entered, 0.6 deep, with a toy that follows everything between 0.2 and 0.8.
        var setting = new ToySetting { Name = "Toy", Min = 0.2f, Max = 0.8f };
        var feel = new ToyFeel(0.6f, 0f, 0f, 0f, 0f, 0f, 0f);
        var felt = ToyMapping.Strength(setting, feel, 1f);
        float Of(float pattern) => 0.2f + 0.6f * pattern;

        var run = new IntimateRun { Gives = false }.Begin();
        var ease = new ToyClimaxEase();
        run.Press(IntimateButton.Climax);
        var pressedAt = run.Micros;
        var build = Climax.Lead;
        var climaxAt = Climax.Lead + Climax.BuildFor;
        var afterAt = climaxAt + Climax.ClimaxFor;
        var looks = Follow(run, ease, setting, feel, afterAt + 12f, pressedAt);

        // The lead: nothing yet.
        var lead = looks.Where(l => l.At < build - 0.01f).ToList();
        t.Check($"toys, climax: through the {Climax.Lead} s after the press the toy still goes by what is felt ({felt:F2})", lead.Count >= 7 && lead.All(l => Same(l.Strength, felt)));

        // The build-up: handed over within 0.4 s, then the pattern through the toy's own range, rising.
        var handed = looks.Where(l => l.At >= build + ToyClimaxEase.MixFor + 0.07f && l.At < climaxAt - 0.01f).ToList();
        var exact = handed.All(l => l.Mix == 1f && MathF.Abs(l.Strength - Of(l.Pattern)) < 1e-5f);
        var early = handed.Where(l => l.At < build + 1.5f).Average(l => l.Pattern);
        var lateOn = handed.Where(l => l.At > climaxAt - 1f).Average(l => l.Pattern);
        var over = looks.Where(l => l.At >= build && l.At < build + ToyClimaxEase.MixFor + 0.07f).ToList();
        var soft = over.All(l => l.Strength <= MathF.Max(felt, Of(l.Pattern)) + 1e-5f && l.Strength >= MathF.Min(felt, Of(l.Pattern)) - 1e-5f) && over.Count >= 5;
        t.Check($"toys, climax: the build-up takes over within {ToyClimaxEase.MixFor} s without a jump, then rises from about 0.35 to about 0.85 of the toy's range (pattern {early:F2} early, {lateOn:F2} in the last second; the toy {Of(early):F2} to {Of(lateOn):F2})",
            exact && soft && MathF.Abs(early - 0.40f) < 0.08f && MathF.Abs(lateOn - 0.83f) < 0.08f && handed.Count > 60);

        // The pulses: full by how strong each is for a quarter of a second, low between.
        var pulses = true;
        var tops = new List<string>();
        for (var k = 0; k < Climax.Pulses; k++)
        {
            var from = climaxAt + Climax.PulseAt[k];
            var during = looks.Where(l => l.At >= from && l.At < from + 0.25f).ToList();
            var until = k + 1 < Climax.Pulses ? climaxAt + Climax.PulseAt[k + 1] : afterAt;
            var between = looks.Where(l => l.At >= from + 0.25f + 0.07f && l.At < until - 0.01f).ToList();
            var top = during.Count > 0 ? during.Max(l => l.Strength) : -1f;
            tops.Add(top.ToString("F2"));
            pulses &= during.Count >= 3 && during.All(l => MathF.Abs(l.Strength - Of(Climax.PulseStrengths[k])) < 1e-5f)
                      && between.Count >= 3 && between.All(l => MathF.Abs(l.Strength - Of(0.35f)) < 1e-5f);
        }

        t.Check($"toys, climax: each of the six pulses runs the toy at the top of its range times the pulse's strength for 0.25 s ({string.Join(", ", tops)}), and at {Of(0.35f):F2} between", pulses);

        // Afterwards: low, fading, still for a while; ten seconds after the climax it goes by what is felt again,
        // handed over as softly as at the start, however long the two rest.
        var after = looks.Where(l => l.At >= afterAt + 0.07f && l.At < afterAt + Climax.ToyAfter).ToList();
        var low = after.All(l => l.Strength <= Of(0.15f) + 1e-5f);
        var firstStill = after.FirstOrDefault(l => l.Strength == 0f).At - afterAt;
        var still = after.Where(l => l.At >= afterAt + firstStill).All(l => l.Strength == 0f);
        var fades = true;
        for (var from = 0f; from + 5f <= 10f; from += 2.5f)
        {
            var a = after.Where(l => l.At >= afterAt + from && l.At < afterAt + from + 2.5f).Max(l => l.Strength);
            var b = after.Where(l => l.At >= afterAt + from + 2.5f && l.At < afterAt + from + 5f).Max(l => l.Strength);
            fades &= b <= a + 1e-5f;
        }

        var handing = looks.Where(l => l.At >= afterAt + Climax.ToyAfter && l.At < afterAt + Climax.ToyAfter + ToyClimaxEase.MixFor + 0.07f).ToList();
        var felt2 = looks.Where(l => l.At >= afterAt + Climax.ToyAfter + ToyClimaxEase.MixFor + 0.07f).ToList();
        var backSoftly = handing.All(l => l.Strength >= -1e-5f && l.Strength <= felt + 1e-5f) && felt2.Count > 20 && felt2.All(l => Same(l.Strength, felt) && l.Phase == IntimatePhase.After);
        t.Check($"toys, climax: afterwards the toy runs low (at most {Of(0.15f):F2}), fades, and is still {firstStill:F1} s after the climax; {Climax.ToyAfter:F0} s after it, still resting, it goes by what is felt again ({felt:F2}) without a jump",
            low && still && fades && firstStill > 3f && firstStill <= 10f && backSoftly);

        // Always inside the toy's own range and under the ceiling.
        var inRange = looks.All(l => l.Strength <= 0.8f + 1e-6f && (l.Strength == 0f || l.Strength >= 0.2f - 1e-6f));
        var capped = looks.All(l => l.Capped <= 0.5f && Same(l.Capped, MathF.Min(l.Strength, 0.5f)));
        var reached = looks.Max(l => l.Strength);
        t.Check($"toys, climax: through all of it the toy stays inside its own range ({looks.Where(l => l.Strength > 0f).Min(l => l.Strength):F2} to {reached:F2} of 0.20 to 0.80), and with the ceiling at 0.5 never above it ({looks.Max(l => l.Capped):F2})",
            inRange && capped && MathF.Abs(reached - 0.8f) < 1e-5f && looks.Count > 380);

        // Again: back to what is felt within the hand-over.
        run.Press(IntimateButton.Again);
        var again = Follow(run, ease, setting, feel, 2f, run.Micros);
        var back = again.Where(l => l.At >= ToyClimaxEase.MixFor + 0.07f).ToList();
        t.Check("toys, climax: after Again the toy is back to what is felt within the hand-over, without a jump past either",
            run.State.Now.Phase == IntimatePhase.Flow && back.Count > 10 && back.All(l => Same(l.Strength, felt)) && again.All(l => l.Strength <= felt + 1e-5f));

        // A toy with the gentle curve: the pattern goes through its range as it is, the curve is for what is felt.
        var gentle = new ToySetting { Name = "Toy", Min = 0.1f, Max = 0.5f, Curve = ToyCurve.Gentle };
        t.Check("toys, climax: the pattern is not bent by the toy's curve, which is for what is felt",
            MathF.Abs(ToyMapping.Strength(gentle, feel, new ToyClimax(1f, 0.5f, false), 1f) - 0.3f) < 1e-6f && MathF.Abs(ToyMapping.Strength(gentle, feel, 1f) - (0.1f + 0.4f * 0.36f)) < 1e-6f);
    }

    private static void ClimaxSides(T t)
    {
        // The user's own plug is in. A toy on "entering" goes with the climax; one on "being entered", or on holding hands, does not.
        var feel = new ToyFeel(0f, 0f, 0.7f, 0f, 0f, 0.5f, 0f);
        var pulse = new ToyClimax(1f, 1f, true);
        var entering = new ToySetting { Name = "A", Min = 0.2f, Max = 0.8f, Source = ToySource.Entering };
        var entered = new ToySetting { Name = "B", Min = 0.2f, Max = 0.8f, Source = ToySource.BeingEntered };
        var holding = new ToySetting { Name = "C", Min = 0.2f, Max = 0.8f, Source = ToySource.Holding };
        var everything = new ToySetting { Name = "D", Min = 0.2f, Max = 0.8f };
        t.Check("toys, climax: with the user's own plug in, a toy on entering and one on everything run at the pulse, one on being entered stays still, one on holding hands goes on as it was",
            MathF.Abs(ToyMapping.Strength(entering, feel, pulse, 1f) - 0.8f) < 1e-6f && MathF.Abs(ToyMapping.Strength(everything, feel, pulse, 1f) - 0.8f) < 1e-6f
            && ToyMapping.Strength(entered, feel, pulse, 1f) == 0f && Same(ToyMapping.Strength(holding, feel, pulse, 1f), ToyMapping.Strength(holding, feel, 1f)));

        var other = pulse with { Gives = false };
        var felt = new ToyFeel(0.7f, 0f, 0f, 0f, 0f, 0f, 0f);
        t.Check("toys, climax: with the user entered, it is the other way round",
            MathF.Abs(ToyMapping.Strength(entered, felt, other, 1f) - 0.8f) < 1e-6f && ToyMapping.Strength(entering, felt, other, 1f) == 0f);

        // A toy switched off stays off; and no number makes it past the range or the ceiling.
        var off = new ToySetting { Name = "E", Enabled = false };
        var wild = new[] { new ToyClimax(float.NaN, 1f, false), new ToyClimax(1f, float.NaN, false), new ToyClimax(7f, 9f, false), new ToyClimax(-3f, -1f, false), new ToyClimax(1f, float.PositiveInfinity, false) };
        var sane = true;
        foreach (var climax in wild)
        {
            foreach (var most in new[] { 0f, 0.4f, 1f, float.NaN, 5f })
            {
                var strength = ToyMapping.Strength(everything, felt, climax, most);
                sane &= float.IsFinite(strength) && strength >= 0f && strength <= 0.8f && strength <= (float.IsFinite(most) ? Math.Clamp(most, 0f, 1f) : 0f) + 1e-6f;
            }
        }

        t.Check("toys, climax: a toy switched off stays still, and no absurd number gets a toy past its range or the ceiling",
            ToyMapping.Strength(off, felt, other, 1f) == 0f && sane && Same(ToyMapping.Strength(everything, felt, wild[0], 1f), ToyMapping.Strength(everything, felt, 1f)));
    }

    private static void ClimaxEnds(T t)
    {
        var setting = new ToySetting { Name = "Toy", Min = 0.2f, Max = 0.8f };
        var feel = new ToyFeel(0.6f, 0f, 0f, 0f, 0f, 0f, 0f);
        var felt = ToyMapping.Strength(setting, feel, 1f);
        var pulse = new ToyClimax(1f, 1f, false);

        // A pause wins over everything: in combat (or any other pause) a toy is still, in the middle of a pulse too.
        t.Check("toys, climax: a pause wins: in combat every toy is still, also in the middle of a pulse and during a try",
            ToyMapping.Decide(true, false, 0.3f, setting, feel, pulse, 1f) == 0f && ToyMapping.Decide(true, true, 0.3f, null, feel, pulse, 1f) == 0f
            && ToyMapping.Decide(true, false, 0.3f, null, ToyFeel.Nothing, ToyClimax.None, 1f) == 0f);
        t.Check("toys, climax: not paused, a try runs at its own strength under the ceiling, and otherwise the toy follows the pulse",
            ToyMapping.Decide(false, true, 0.3f, null, feel, pulse, 1f) == 0.3f && ToyMapping.Decide(false, true, 0.3f, null, feel, pulse, 0.1f) == 0.1f
            && MathF.Abs(ToyMapping.Decide(false, false, 0.3f, setting, feel, pulse, 1f) - 0.8f) < 1e-6f && ToyMapping.Decide(false, false, 0.3f, setting, feel, pulse, 0.25f) == 0.25f
            && ToyMapping.Decide(false, false, 0.3f, null, feel, pulse, 1f) == 0f);

        // Held back in the build-up: back to what is felt, and it stays there.
        var run = new IntimateRun { Gives = false }.Begin();
        var ease = new ToyClimaxEase();
        run.Press(IntimateButton.Climax);
        var looks = Follow(run, ease, setting, feel, 4f, run.Micros);
        var building = looks[^1].Mix == 1f && looks[^1].Pattern > 0.5f;
        run.Press(IntimateButton.Slower);
        var held = Follow(run, ease, setting, feel, 3f, run.Micros);
        var back = held.Where(l => l.At >= ToyClimaxEase.MixFor + 0.07f).ToList();
        t.Check("toys, climax: held back in the build-up, the toy is back to what is felt within the hand-over and stays there",
            building && !run.State.Flow.HasClimax && held.All(l => l.Pattern < 0f) && back.Count > 20 && back.All(l => Same(l.Strength, felt)));

        // Intimate mode cut in the middle of a pulse: the state says "none" within the frame, and the toy link drops the pattern at once.
        var cut = new IntimateRun { Gives = false }.Begin();
        var cutEase = new ToyClimaxEase();
        cut.Press(IntimateButton.Climax);
        Follow(cut, cutEase, setting, feel, Climax.Lead + Climax.BuildFor + Climax.PulseAt[0] + 0.1f, cut.Micros);
        var inPulse = cut.State.Toy == 1f && cutEase.Step(cut.State.Toy, false, 0f).Mix == 1f;
        cut.Allowed = false;
        cut.Frame();
        var none = cut.State.Toy < 0f;
        cutEase.Reset();
        var dropped = cutEase.Step(cut.State.Toy, false, 4f / 60f);
        t.Check("toys, climax: intimate mode switched off in the middle of a pulse: no pattern within the frame, and the toy goes by what is felt at once",
            inPulse && none && dropped == ToyClimax.None && Same(ToyMapping.Strength(setting, feel, dropped, 1f), felt));

        // The hand-over takes the same time whatever the rate the toy link looks at.
        foreach (var looksASecond in new[] { 5f, 15f, 60f })
        {
            var slow = new ToyClimaxEase();
            var steps = 0;
            while (slow.Step(0.5f, false, 1f / looksASecond).Mix < 1f && steps < 1000)
                steps++;
            var took = (steps + 1) / looksASecond;
            t.Check($"toys, climax: at {looksASecond:F0} looks a second the hand-over takes {took:F2} s", took >= ToyClimaxEase.MixFor - 1e-3f && took <= ToyClimaxEase.MixFor + 1f / looksASecond + 1e-3f);
        }
    }

    private static void Addresses(T t)
    {
        t.Check("toys: the address must be on this computer",
            ToyLink.TryParse("ws://127.0.0.1:12345", out _) && ToyLink.TryParse("ws://localhost:12345", out _)
            && !ToyLink.TryParse("ws://example.com:12345", out _) && !ToyLink.TryParse("wss://127.0.0.1:12345", out _)
            && !ToyLink.TryParse("http://127.0.0.1:12345", out _) && !ToyLink.TryParse("ws://192.168.1.5:12345", out _));

        using var link = new ToyLink();
        link.Start("ws://example.com:12345");
        t.Check("toys: and anything else is refused without a connection", link.State == ToyState.Problem && link.Problem.Length > 0);
    }

    private static void AgainstIntiface(T t)
    {
        var retry = ToyLink.RetryAfter;
        ToyLink.RetryAfter = TimeSpan.FromMilliseconds(100);
        using var intiface = FakeIntiface.Start();
        using var link = new ToyLink();
        try
        {
            link.Start(intiface.Address);
            var ready = Until(() => link.State == ToyState.Connected && link.Devices.Count == 1);
            var device = link.Devices.FirstOrDefault();
            t.Check($"toys: finds the toy through Intiface Central ({device?.Name ?? "none"})", ready && device is { Name: "Test Toy", Index: 3 });
            t.Check("toys: drives only its motors that run, not the one that squeezes", device is { Motors: [0], MotorKinds: ["Vibrate"] });
            t.Check("toys: says hello as a version 3 client, asks for the toys and looks for more",
                intiface.Saw("RequestServerInfo", "\"MessageVersion\":3") && intiface.Saw("RequestDeviceList") && intiface.Saw("StartScanning"));

            link.Set(3, 0.5f);
            t.Check("toys: a strength reaches the toy", Until(() => intiface.Count("ScalarCmd") == 1) && intiface.Saw("ScalarCmd", "\"Scalar\":0.5", "\"ActuatorType\":\"Vibrate\"", "\"DeviceIndex\":3"));

            link.Set(3, 0.502f);
            link.Set(3, 0.5f);
            Thread.Sleep(150);
            t.Check($"toys: the same strength again is not sent again ({intiface.Count("ScalarCmd")} sent)", intiface.Count("ScalarCmd") == 1);

            link.Set(3, 0f);
            t.Check("toys: and nothing felt stops it", Until(() => intiface.Count("ScalarCmd") == 2) && intiface.Saw("ScalarCmd", "\"Scalar\":0"));

            link.Set(3, 0.7f);
            Until(() => intiface.Count("ScalarCmd") == 3);
            link.Stop();

            // The fake's own thread notes what came in, so it may note the stop a moment after Stop returned. What
            // counts is the order: the stop came in before the connection closed.
            var stopped = Until(() => intiface.Saw("StopAllDevices"));
            t.Check($"toys: switched off, every toy is stopped before the connection closes ({intiface.Order("StopAllDevices", Closed)})",
                stopped && intiface.Order("StopAllDevices", Closed) < 0 && link.State == ToyState.Off && link.Devices.Count == 0);

            // Intiface Central goes away and comes back: the link finds it again by itself.
            link.Start(intiface.Address);
            Until(() => link.State == ToyState.Connected && link.Devices.Count == 1);
            intiface.DropEveryone();
            var lost = Until(() => link.Devices.Count == 0);
            var back = Until(() => link.State == ToyState.Connected && link.Devices.Count == 1, 3000);
            t.Check("toys: when Intiface Central goes away the toys are forgotten, and found again when it is back", lost && back);
        }
        finally
        {
            link.Stop();
            ToyLink.RetryAfter = retry;
        }
    }

    private static void NobodyThere(T t)
    {
        using var link = new ToyLink();
        link.Start("ws://127.0.0.1:9");
        var said = Until(() => link.State == ToyState.NotRunning, 6000);
        link.Set(0, 1f);
        t.Check($"toys: with nothing listening it says Intiface Central is not running ({link.State})", said && link.Problem.Contains("Intiface"));
        link.Stop();
        t.Check("toys: and switching off is quiet", link.State == ToyState.Off);
    }

    private static bool Until(Func<bool> done, int milliseconds = 2000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(milliseconds);
        while (DateTime.UtcNow < deadline)
        {
            if (done())
                return true;
            Thread.Sleep(10);
        }

        return done();
    }

    /// <summary> A made-up Intiface Central on this computer, with one toy that vibrates and squeezes. </summary>
    /// <summary> What the fake notes when a connection ends, closed or dropped. </summary>
    private const string Closed = "(connection closed)";

    private sealed class FakeIntiface : IDisposable
    {
        private readonly List<string> received = new();
        private readonly List<WebSocket> sockets = new();
        private WebApplication app = null!;

        public string Address { get; private set; } = string.Empty;

        public static FakeIntiface Start()
        {
            var fake = new FakeIntiface();
            var builder = WebApplication.CreateBuilder(["--urls", "http://127.0.0.1:0"]);
            builder.Logging.ClearProviders();
            fake.app = builder.Build();
            fake.app.UseWebSockets();
            fake.app.Map("/", async (HttpContext context) =>
            {
                if (!context.WebSockets.IsWebSocketRequest)
                {
                    context.Response.StatusCode = 400;
                    return;
                }

                using var ws = await context.WebSockets.AcceptWebSocketAsync();
                lock (fake.sockets)
                    fake.sockets.Add(ws);
                await fake.ServeAsync(ws);
            });
            fake.app.StartAsync().Wait();
            fake.Address = fake.app.Urls.First().Replace("http://", "ws://");
            return fake;
        }

        public int Count(string kind)
        {
            lock (received)
                return received.Count(m => m.StartsWith(kind + " ", StringComparison.Ordinal));
        }

        public bool Saw(string kind, params string[] parts)
        {
            lock (received)
                return received.Any(m => m.StartsWith(kind + " ", StringComparison.Ordinal) && parts.All(m.Contains));
        }

        /// <summary> Below 0 when the first of one kind came in before the first of the other, or the other never came; above 0 when after. </summary>
        public int Order(string first, string second)
        {
            lock (received)
            {
                var a = received.FindIndex(m => m.StartsWith(first + " ", StringComparison.Ordinal));
                var b = received.FindIndex(m => m.StartsWith(second + " ", StringComparison.Ordinal));
                return a < 0 ? 1 : b < 0 ? -1 : a.CompareTo(b);
            }
        }

        public void DropEveryone()
        {
            lock (sockets)
            {
                foreach (var ws in sockets)
                    ws.Abort();
                sockets.Clear();
            }
        }

        private async Task ServeAsync(WebSocket ws)
        {
            var buffer = new byte[8192];
            try
            {
                while (ws.State == WebSocketState.Open)
                {
                    var got = await ws.ReceiveAsync(buffer, CancellationToken.None);
                    if (got.MessageType == WebSocketMessageType.Close)
                    {
                        Note(Closed);
                        return;
                    }

                    using var document = JsonDocument.Parse(Encoding.UTF8.GetString(buffer, 0, got.Count));
                    foreach (var item in document.RootElement.EnumerateArray())
                    {
                        foreach (var member in item.EnumerateObject())
                        {
                            lock (received)
                                received.Add(member.Name + " " + member.Value.GetRawText());

                            var id = member.Value.GetProperty("Id").GetInt32();
                            var answer = member.Name switch
                            {
                                "RequestServerInfo" => $"[{{\"ServerInfo\":{{\"Id\":{id},\"ServerName\":\"Fake\",\"MessageVersion\":3,\"MaxPingTime\":0}}}}]",
                                "RequestDeviceList" => $"[{{\"DeviceList\":{{\"Id\":{id},\"Devices\":[{{\"DeviceName\":\"Test Toy\",\"DeviceIndex\":3,\"DeviceMessages\":{{\"ScalarCmd\":[{{\"StepCount\":20,\"FeatureDescriptor\":\"\",\"ActuatorType\":\"Vibrate\"}},{{\"StepCount\":10,\"FeatureDescriptor\":\"\",\"ActuatorType\":\"Constrict\"}}],\"StopDeviceCmd\":{{}}}}}}]}}}}]",
                                _ => $"[{{\"Ok\":{{\"Id\":{id}}}}}]",
                            };
                            await ws.SendAsync(Encoding.UTF8.GetBytes(answer), WebSocketMessageType.Text, true, CancellationToken.None);
                        }
                    }
                }
            }
            catch (Exception)
            {
                // Dropped on purpose, or the test is over.
                Note(Closed);
            }
        }

        private void Note(string kind)
        {
            lock (received)
                received.Add(kind + " {}");
        }

        public void Dispose()
        {
            DropEveryone();
            app.StopAsync().Wait();
            app.DisposeAsync().AsTask().Wait();
        }
    }
}
