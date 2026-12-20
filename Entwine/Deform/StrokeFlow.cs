using System;

namespace Entwine.Deform;

/// <summary> How a stroking hand goes about it: slow and light, as it comes, or quicker and closer. </summary>
public enum TouchFeel
{
    Gentle,
    Natural,
    Firm,
}

/// <summary> One stroke up and down as a rhythm has it: where it turns (0 the base end, 1 the tip end), how fast it goes against usual, and how much the wrist rolls and the hands part near the tip. </summary>
internal readonly record struct StrokeCycle(float Low, float High, float Pace, float Roll, float Tip);

/// <summary> The running rhythm of a hand that strokes back and forth: no two strokes quite the same, never a jump. Pure arithmetic: no game, no window. </summary>
internal struct StrokeFlow
{
    /// <summary> How fast a stroking hand goes at the most, in metres a second. </summary>
    public const float Fastest = 0.54f;

    /// <summary> How much of one stroke up and down is the way up, and how much rounder the turn at the tip is than the one at the base. </summary>
    private const float UpShare = 0.54f, Rounder = 1.25f;

    /// <summary> The fastest a hand gets in one way of a stroke, against going at one speed all the way. </summary>
    private const float Peak = 1.75f;

    /// <summary> The last stroke up and down: how far up it goes and how much longer it takes; and the glide the hand lifts off in: how far, and how long against a whole stroke. </summary>
    private const float LastHigh = 0.78f, LastSlower = 1.15f, Glide = 0.35f, GlideFor = 0.6f;

    /// <summary> How soon the pace follows a change in the middle of a stroke, and how far behind the hand the wrist, the grip and the roll come, in seconds. </summary>
    private const float PaceEase = 0.2f, TrailTime = 0.05f, LateTime = 0.06f, LooseTime = 0.08f;

    /// <summary> How far ahead of the hand the body is, in seconds. </summary>
    private const float LeadTime = 0.07f;

    /// <summary> How long one stroke up and down takes, in seconds. </summary>
    public static float PeriodOf(TouchFeel feel) => feel switch { TouchFeel.Gentle => 1.2f, TouchFeel.Firm => 0.75f, _ => 0.95f };

    /// <summary> How long a pet's strokes take against usual. </summary>
    public static float SlowerBy(TouchFeel feel) => PeriodOf(feel) / PeriodOf(TouchFeel.Natural);

    /// <summary> How much of its grip a hand lets go on the way down. </summary>
    public static float SlackOf(TouchFeel feel) => feel switch { TouchFeel.Gentle => 0.1f, TouchFeel.Firm => 0.02f, _ => 0.06f };

    public bool On;
    public int Seed;

    /// <summary> How many times it has gone one way so far (an even one goes up), and how far through this one it is. </summary>
    public int Half;
    public float Share;

    /// <summary> Where this way began and where it ends. </summary>
    public float From, To;

    /// <summary> Where the hand is, 0 the base end and 1 the tip end, and how fast it goes, in such shares a second. </summary>
    public float Along, Speed;

    /// <summary> Ways a second, just now. </summary>
    public float Rate;

    /// <summary> True from when its strokes are done and it glides on to lift off; and once that is over too. </summary>
    public bool Ending, Ended;

    /// <summary> The speed and the place a moment ago, as the wrist and the roll have them. </summary>
    public float Trail, Late;

    /// <summary> How much of its grip's slack the hand lets go, 0 to 1; how far the wrist is rolled round, 0 to 1; and how much two hands part near the tip, 0 to 1. </summary>
    public float Loose, Roll, TipWeight;

    private float rollWeight;

    /// <summary> Where the body is: a little ahead of the hand. </summary>
    public readonly float Lead => Math.Clamp(Along + Speed * LeadTime, 0f, 1f);

    public void Begin(int seed)
    {
        this = default;
        (On, Seed) = (true, seed);
        To = CycleOf(seed, 0).High;
    }

    /// <summary> Goes on for a moment. <paramref name="halves"/> is how many ways it goes in all, <paramref name="period"/> how long one stroke up and down usually takes, <paramref name="range"/> how far the stretch is in metres. </summary>
    public void Step(float dt, int halves, float period, float range)
    {
        if (!On || !(dt > 0f) || !float.IsFinite(dt))
            return;

        halves = Math.Max(2, halves + (halves & 1));
        period = Math.Clamp(float.IsFinite(period) ? period : 1f, 0.3f, 4f);
        range = Math.Clamp(float.IsFinite(range) ? range : 0.1f, 0f, 1f);
        dt = MathF.Min(dt, 0.25f);
        var left = dt;
        for (var guard = 0; guard < 16 && left > 0f && !Ended; guard++)
        {
            var wanted = RateNow(halves, period, range);
            Rate = Rate > 0f ? Rate + (wanted - Rate) * (1f - MathF.Exp(-left / PaceEase)) : wanted;
            var need = (1f - Share) / Rate;
            if (left < need)
            {
                Share += left * Rate;
                break;
            }

            left -= need;
            Turn(halves);
        }

        if (Ended)
        {
            (Along, Speed) = (To, 0f);
        }
        else
        {
            var up = To >= From;
            var (u, du) = up ? (1f - MathF.Pow(1f - Share, Rounder), Rounder * MathF.Pow(1f - Share, Rounder - 1f)) : (MathF.Pow(Share, Rounder), Rounder * MathF.Pow(Share, Rounder - 1f));
            Along = From + (To - From) * (0.5f - 0.5f * MathF.Cos(MathF.PI * u));
            Speed = (To - From) * 0.5f * MathF.PI * MathF.Sin(MathF.PI * u) * du * Rate;
        }

        var cycle = CycleOf(Seed, Half / 2);
        Trail += (Speed - Trail) * (1f - MathF.Exp(-dt / TrailTime));
        Late += (Along - Late) * (1f - MathF.Exp(-dt / LateTime));
        rollWeight += (cycle.Roll - rollWeight) * (1f - MathF.Exp(-dt / 0.5f));
        TipWeight += ((Ending ? 0f : cycle.Tip) - TipWeight) * (1f - MathF.Exp(-dt / 0.4f));
        Roll = rollWeight * DeformMath.SmoothStep(0.3f, 1f, Late);
        var loose = Ending ? 1f : Math.Clamp(-Trail * period / 2.4f, 0f, 1f);
        Loose += (loose - Loose) * (1f - MathF.Exp(-dt / LooseTime));
    }

    /// <summary> One way is over: the next begins where it ended. </summary>
    private void Turn(int halves)
    {
        (From, Share, Rate) = (To, 0f, 0f);
        if (Ending)
        {
            Ended = true;
            return;
        }

        Half++;
        if (Half >= halves)
        {
            Ending = true;
            To = MathF.Min(1f, From + Glide);
            return;
        }

        var cycle = CycleOf(Seed, Half / 2);
        if ((Half & 1) == 1)
            To = MathF.Min(cycle.Low, From);
        else
            To = Half / 2 == halves / 2 - 1 ? From + (cycle.High - From) * LastHigh : cycle.High;
    }

    /// <summary> How many ways a second it goes just now. </summary>
    private readonly float RateNow(int halves, float period, float range)
    {
        float time;
        if (Ending)
        {
            time = period * GlideFor;
        }
        else
        {
            time = period * ((Half & 1) == 0 ? UpShare : 1f - UpShare) / CycleOf(Seed, Half / 2).Pace;
            if (Half / 2 == halves / 2 - 1)
                time *= LastSlower;
        }

        return 1f / MathF.Max(MathF.Max(time, Peak * MathF.Abs(To - From) * range / Fastest), 0.05f);
    }

    /// <summary> The stroke with this number of a rhythm: the same for the same seed, on every screen. </summary>
    public static StrokeCycle CycleOf(int seed, int cycle)
    {
        var (longer, tip) = Mood(seed, cycle);
        // Slow drift, and a little of each stroke's own on top, so that no two in a row are alike.
        var pace = 1f + 0.1f * Noise(seed, 0, cycle / 4.5f) + 0.035f * Own(seed, 4, cycle);
        var high = 1f - 0.11f * (0.5f + 0.5f * Noise(seed, 1, cycle / 3.5f)) - 0.02f * (0.5f + 0.5f * Own(seed, 5, cycle));
        var low = 0.1f * (0.5f + 0.5f * Noise(seed, 2, cycle / 5.5f));
        var roll = 0.5f + 0.5f * Noise(seed, 3, cycle / 6f);

        // Long and slow: the whole stretch, a third slower.
        pace *= 1f - 0.23f * longer;
        low *= 1f - longer;
        high += (1f - high) * longer;

        // Short ones near the tip, quicker, the wrist rolling round it.
        pace *= 1f + 0.6f * tip;
        low += (0.52f - low) * tip;
        high += (1f - high) * tip;
        roll += (1f - roll) * tip;
        return new StrokeCycle(low, high, pace, roll, tip);
    }

    /// <summary> How much of "long and slow" and of "short near the tip" a stroke has: a mood lasts 8 to 15 strokes and comes in over three; the first few are as usual. </summary>
    private static (float Longer, float Tip) Mood(int seed, int cycle)
    {
        var (start, before) = (0, 0);
        for (var k = 0; k < 64; k++)
        {
            var length = k == 0 ? 4 + Pick(seed, 10, k, 4) : 8 + Pick(seed, 10, k, 8);
            var kind = k == 0 ? 0 : Pick(seed, 11, k, 4) switch { 2 => 1, 3 => 2, _ => 0 };
            if (cycle < start + length)
            {
                var into = k == 0 ? 1f : Math.Clamp((cycle - start + 1) / 3f, 0f, 1f);
                return ((before == 1 ? 1f - into : 0f) + (kind == 1 ? into : 0f), (before == 2 ? 1f - into : 0f) + (kind == 2 ? into : 0f));
            }

            (start, before) = (start + length, kind);
        }

        return (0f, 0f);
    }

    private static uint Hash(int seed, int channel, int k)
    {
        unchecked
        {
            var h = (uint)seed * 374761393u + (uint)channel * 668265263u + (uint)k * 2246822519u;
            h = (h ^ (h >> 13)) * 1274126177u;
            return h ^ (h >> 16);
        }
    }

    private static int Pick(int seed, int channel, int k, int count) => (int)(Hash(seed, channel, k) % (uint)count);

    /// <summary> A number from -1 to 1 that changes slowly along <paramref name="x"/>. </summary>
    private static float Noise(int seed, int channel, float x)
    {
        var k = (int)MathF.Floor(x);
        var f = x - k;
        f = f * f * (3f - 2f * f);
        return Own(seed, channel, k) + (Own(seed, channel, k + 1) - Own(seed, channel, k)) * f;
    }

    /// <summary> A number from -1 to 1 of this stroke's own. </summary>
    private static float Own(int seed, int channel, int k) => (Hash(seed, channel, k) & 0xFFFF) / 32767.5f - 1f;
}
