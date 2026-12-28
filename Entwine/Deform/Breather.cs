using System;

namespace Entwine.Deform;

/// <summary>
/// The breath of somebody who is worn out, from one moment to the next. A body that breathes is no clock: no breath is as long or as deep as the one before it, now and then there are two short
/// ones in a row or one that is drawn all the way in and let go with a sigh, and it is never let out quite as far. The chest leads, the shoulders come after it, the head sinks and
/// lifts later still, and the whole of the upper body drifts a little meanwhile. Hard and quick at first, calmer after a while, and never gone. Pure arithmetic, nothing new made in a frame.
/// </summary>
internal struct Breather
{
    /// <summary> How many breaths a second at first and once it has calmed down, and how long it takes to get about there, in seconds. </summary>
    public const float FastHertz = 0.9f, SlowHertz = 0.4f, Slows = 16f;

    /// <summary> How deep a breath is once it has calmed down, against the first ones, and how long that takes, in seconds. </summary>
    public const float LeastDeep = 0.55f, Calms = 20f;

    /// <summary> A breath is this much longer or shorter than usual, and this much shallower, as chance has it. </summary>
    private const float LongerBy = 0.2f, ShallowerBy = 0.32f;

    /// <summary> One in so many is a sigh: longer, deeper, and with a rest after it. One in so many is short, with another short one right behind. </summary>
    private const int SighOneIn = 7, ShortOneIn = 6;

    /// <summary> How long after the breath each part comes, in seconds: the mouth is there first, then the chest, the shoulders and the head. </summary>
    private const float MouthAfter = 0.035f, ChestAfter = 0.05f, ShouldersAfter = 0.13f, HeadAfter = 0.24f;

    // The breath that is on: how far it is (0 to 1), how long all of it takes, up to which part of it goes in and by which it is out, from how far it goes in to how far, and what stays in.
    private float part, length, inTill, outBy, from, top, stays;
    private uint chance;
    private bool begun, shortNext;
    private float chestVelocity, shouldersVelocity, headVelocity, mouthVelocity, drift;

    /// <summary> How long it goes on, in seconds, and how many breaths there were. </summary>
    public float For { get; private set; }
    public int Breaths { get; private set; }

    /// <summary> How far each part is drawn in, 0 for let out and about 1 for a first, deep breath. The mouth is open for the way in and lets go with the breath. </summary>
    public float Chest { get; private set; }
    public float Shoulders { get; private set; }
    public float Head { get; private set; }
    public float Mouth { get; private set; }

    /// <summary> How far the upper body has drifted to one side, forward, and round, -1 to 1 each: slowly, and never twice the same way. </summary>
    public readonly float Leans => 0.6f * MathF.Sin(0.53f * drift) + 0.4f * MathF.Sin(1.13f * drift + 1.7f);
    public readonly float Sinks => 0.55f * MathF.Sin(0.41f * drift + 0.6f) + 0.45f * MathF.Sin(0.97f * drift + 2.9f);
    public readonly float Turns => 0.6f * MathF.Sin(0.31f * drift + 4.1f) + 0.4f * MathF.Sin(0.83f * drift + 0.4f);

    /// <summary> The left and the right shoulder do not go up by the same. </summary>
    public readonly float Uneven => 0.22f * MathF.Sin(0.67f * drift + 1.1f);

    public static float Hertz(float seconds) => SlowHertz + (FastHertz - SlowHertz) * MathF.Exp(-MathF.Max(seconds, 0f) / Slows);

    public static float Deep(float seconds) => LeastDeep + (1f - LeastDeep) * MathF.Exp(-MathF.Max(seconds, 0f) / Calms);

    /// <summary> Somebody who begins now. Another <paramref name="seed"/> is another way to breathe, so two never do it alike. </summary>
    public static Breather Begin(uint seed)
    {
        var breather = new Breather { chance = (seed + 1u) * 2654435769u | 1u, begun = true };
        breather.drift = 40f * breather.Any();
        breather.Next();
        // Somewhere on the way in, as nobody waits for this moment to breathe.
        breather.part = 0.15f * breather.Any();
        return breather;
    }

    /// <summary> Time goes on by a frame. </summary>
    public void Step(float dt)
    {
        if (!begun || !(dt > 0f) || !float.IsFinite(dt))
            return;

        dt = MathF.Min(dt, 0.1f);
        For += dt;
        drift += dt;
        part += dt / length;
        if (part >= 1f)
        {
            var over = MathF.Min(part - 1f, 0.5f);
            Breaths++;
            Next();
            part = over;
        }

        // In quickly and softly; out it falls at once and goes on ebbing, as a huff does; then a moment of nothing.
        float now;
        if (part < inTill)
        {
            now = from + (top - from) * DeformMath.SmoothStep(0f, 1f, part / inTill);
        }
        else
        {
            var out1 = Math.Clamp((part - inTill) / (outBy - inTill), 0f, 1f);
            now = stays + (top - stays) * (1f - DeformMath.SmoothStep(0f, 1f, MathF.Pow(out1, 0.72f)));
        }

        var gapes = part < inTill ? MathF.Sin(MathF.PI * 0.5f * part / inTill) : MathF.Max(1f - 1.2f * (part - inTill) / (outBy - inTill), 0f);
        (Chest, Shoulders, Head) = (Follow(Chest, now, ref chestVelocity, dt, ChestAfter), Follow(Shoulders, now, ref shouldersVelocity, dt, ShouldersAfter), Follow(Head, now, ref headVelocity, dt, HeadAfter));
        Mouth = Follow(Mouth, gapes * top, ref mouthVelocity, dt, MouthAfter);
    }

    /// <summary> Goes after the breath as a weight on a spring that does not swing, so long behind it; the same at any frame rate, and with no corner where the breath turns. </summary>
    private static float Follow(float value, float to, ref float velocity, float dt, float after)
    {
        var stiff = 2f / after;
        var (off, left) = (value - to, MathF.Exp(-stiff * dt));
        var gone = (velocity + stiff * off) * dt;
        velocity = (velocity - stiff * gone) * left;
        return to + (off + gone) * left;
    }

    /// <summary> The next breath, as chance has it: from where the last one was let out to. </summary>
    private void Next()
    {
        var (usual, deep) = (1f / Hertz(For), Deep(For));
        from = stays;
        length = usual * (1f + LongerBy * (2f * Any() - 1f));
        top = deep * (1f - ShallowerBy * Any());
        (inTill, outBy) = (0.32f + 0.1f * Any(), 0.84f + 0.1f * Any());
        stays = 0.14f * deep * Any();
        var kind = (int)(Any() * SighOneIn * ShortOneIn);
        if (shortNext || Breaths > 1 && kind % ShortOneIn == 0)
        {
            // Two short ones: the first is hardly let out before the second.
            shortNext = !shortNext;
            (length, top, outBy) = (0.62f * length, 0.72f * top, 0.96f);
            stays = shortNext ? 0.35f * top : stays;
        }
        else if (Breaths > 2 && kind % SighOneIn == 1)
        {
            (length, top, inTill, outBy) = (1.55f * length, MathF.Min(1.2f * deep, 1.1f), 0.36f, 0.78f);
        }
    }

    /// <summary> The next number chance has, 0 to 1: the same row of them for the same seed. </summary>
    private float Any()
    {
        chance ^= chance << 13;
        chance ^= chance >> 17;
        chance ^= chance << 5;
        return (chance & 0xFFFFFF) / 16777216f;
    }
}
