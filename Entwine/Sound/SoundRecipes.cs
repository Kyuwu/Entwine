using System;

namespace Entwine.Sound;

/// <summary> One sound of a mix: which category it is drawn from, how loud, how bright (strength) and how fast it plays. </summary>
internal readonly record struct SoundLayer(string Pool, float Gain, float Strength, float Rate)
{
    /// <summary> Going in, or coming out all the way: nothing of the strokes cuts it short. </summary>
    public bool Apart { get; init; }

    /// <summary> Where in the recording it begins, in seconds. </summary>
    public float From { get; init; }

    /// <summary> A moan right after another: the performance goes on from that one. </summary>
    public bool GoesOn { get; init; }

    /// <summary> How long there is to the next thrust, in seconds: a moan is to be over by then, or where a voice has none that short, by the one after it. 0 where nothing waits for it. </summary>
    public float Room { get; init; }

    /// <summary> A second moan to one thrust: only where there are enough short ones to choose from. </summary>
    public bool Extra { get; init; }

    /// <summary> Said with a full mouth. </summary>
    public bool Muffled { get; init; }
}

/// <summary> Which of the user's switches and volumes a category goes by. </summary>
internal enum SoundGroup
{
    Thrust,
    Slide,
    Mouth,
    Gag,
    Climax,
    Voice,
}

/// <summary> Which sounds make up a moment: a hit is a body sound with weight under it when hard, a slide goes with each way of a stroke, a mouth has its own, and so has each pulse of a climax by where it lands. </summary>
internal static class SoundRecipes
{
    public const string Soft = "thrust.soft", Wet = "thrust.wet", Hard = "thrust.hard", Dry = "thrust.dry", Sticky = "thrust.sticky", Low = "thrust.low", Slap = "slap";
    public const string SlideSlow = "slide.slow", SlideFast = "slide.fast", Enter = "enter";
    public const string MouthSoft = "mouth.soft", MouthWet = "mouth.wet", MouthHard = "mouth.hard", MouthDeep = "mouth.deep", MouthGag = "mouth.gag";
    public const string MouthIn = "mouth.in", MouthOut = "mouth.out", MouthSwallow = "mouth.swallow";
    public const string CumInside = "cum.inside", CumFirst = "cum.first", CumLow = "cum.low", CumOutside = "cum.outside", CumThroat = "cum.throat", CumDrip = "cum.drip";

    /// <summary> Every category a recipe can name; those of the voices are <see cref="Voices.Pools"/>. </summary>
    public static readonly string[] All =
    [
        Soft, Wet, Hard, Dry, Sticky, Low, Slap, SlideSlow, SlideFast, Enter,
        MouthSoft, MouthWet, MouthHard, MouthDeep, MouthGag, MouthIn, MouthOut, MouthSwallow,
        CumInside, CumFirst, CumLow, CumOutside, CumThroat, CumDrip,
    ];

    /// <summary> Which of the user's switches and volumes a category goes by. </summary>
    public static SoundGroup GroupOf(string pool)
        => pool == MouthGag ? SoundGroup.Gag
            : pool == Slap || pool.StartsWith("thrust", StringComparison.Ordinal) ? SoundGroup.Thrust
            : pool.StartsWith("mouth", StringComparison.Ordinal) ? SoundGroup.Mouth
            : pool.StartsWith("cum", StringComparison.Ordinal) ? SoundGroup.Climax
            : pool.StartsWith(Voices.Prefix, StringComparison.Ordinal) ? SoundGroup.Voice
            : SoundGroup.Slide;

    /// <summary> Which sounds of a round a category makes room for, and which for it. </summary>
    public static SoundLane LaneOf(in SoundLayer layer) => layer.Apart ? SoundLane.Entry : LaneOf(layer.Pool);

    private static SoundLane LaneOf(string pool)
        => pool == Low ? SoundLane.Weight
            : pool is SlideSlow or SlideFast or Enter ? SoundLane.Slide
            : pool == MouthDeep ? SoundLane.Throat
            : pool is MouthSoft or MouthWet or MouthHard or MouthIn or MouthOut || pool.StartsWith("thrust", StringComparison.Ordinal) ? SoundLane.Hit
            : pool == CumLow ? SoundLane.PulseWeight
            : pool is CumFirst or CumInside or CumOutside or CumThroat or MouthSwallow ? SoundLane.Pulse
            : pool == MouthGag || pool.StartsWith(Voices.Prefix, StringComparison.Ordinal) ? SoundLane.Voice
            : SoundLane.None;

    /// <summary> From how deep in a mouth, as a share of the plug, the wet layer from inside joins; and from how deep a gag may come. </summary>
    public const float DeepFrom = 0.62f, GagFrom = 0.85f;

    /// <summary> A stroke in a mouth: hard from 0 to 1, how deep as a share of the plug, and whether a gag comes with it. Says how many layers. </summary>
    public static int MouthHit(float hard, float share, bool gag, Span<SoundLayer> into)
    {
        hard = Math.Clamp(hard, 0f, 1f);
        share = Math.Clamp(share, 0f, 1f);
        var count = 0;
        into[count++] = new SoundLayer(hard < SoftBelow ? MouthSoft : hard >= HardFrom ? MouthHard : MouthWet, 1f, hard, 1f);
        if (share >= DeepFrom && into.Length > count)
            into[count++] = new SoundLayer(MouthDeep, 0.35f + 0.45f * (share - DeepFrom) / (1f - DeepFrom), 0.8f, 1f);
        if (gag && into.Length > count)
            into[count++] = new SoundLayer(MouthGag, 0.75f, 0.9f, 1f);
        return count;
    }

    /// <summary> Going into a mouth, and the pop when it leaves one. </summary>
    public static SoundLayer MouthEntry(bool goingIn) => new(goingIn ? MouthIn : MouthOut, goingIn ? 0.6f : 0.5f, 0.85f, 1f) { Apart = true };

    /// <summary> Where a pulse of a climax lands. </summary>
    public const int Inside = 0, InMouth = 1, Outside = 2;

    /// <summary> One pulse of a climax: which one (0 is the first and biggest), how strong from 0 to 1, and where it lands. Says how many layers. </summary>
    public static int Pulse(int index, float strength, int where, Span<SoundLayer> into)
    {
        strength = Math.Clamp(strength, 0f, 1f);
        var gain = 0.55f + 0.45f * strength;
        var count = 0;
        if (where == InMouth)
        {
            into[count++] = index == 0 ? new SoundLayer(CumThroat, gain, 0.9f, 1f) : new SoundLayer(MouthSwallow, 0.5f + 0.4f * strength, 0.85f, 1f);
            return count;
        }

        if (where == Outside)
        {
            into[count++] = new SoundLayer(CumOutside, gain, 0.9f, 1f);
            return count;
        }

        into[count++] = new SoundLayer(index == 0 ? CumFirst : CumInside, gain, 0.6f + 0.4f * strength, 1f);
        if (strength >= 0.55f && into.Length > count)
            into[count++] = new SoundLayer(CumLow, 0.35f + 0.45f * (strength - 0.55f) / 0.45f, 1f, 1f);
        return count;
    }

    /// <summary> One gush from a pussy: which pulse of a climax (0 is a small spurt on the way to one, 1 the first and biggest) and how strong, 0 to 1. Says how many layers.
    /// Recorded wet sounds, played quicker so they are thinner, and soft: the climax's own pulse sounds with them. </summary>
    public static int Squirt(int index, float strength, Span<SoundLayer> into)
    {
        strength = Math.Clamp(strength, 0f, 1f);

        // A spurt on the way is a drip or two. A gush is what lands outside; the first is the fullest, each one after a little softer and thinner.
        into[0] = index <= 0
            ? new SoundLayer(CumDrip, 0.2f + 0.12f * strength, 0.7f, 1.3f)
            : new SoundLayer(CumOutside, (0.3f + 0.2f * strength) * MathF.Max(0.6f, 1f - 0.08f * (index - 1)), 0.85f, index == 1 ? 1.12f : 1.18f + 0.03f * Math.Min(index - 2, 4));
        return 1;
    }

    /// <summary> Drips, when it comes out after a climax inside. </summary>
    public static SoundLayer Drip() => new(CumDrip, 0.6f, 0.85f, 1f);

    /// <summary> Up to how worked up a voice is calm, and from where it is wild. </summary>
    public const float CalmBelow = 0.36f, WildFrom = 0.68f;

    /// <summary> How far one run of moans is from the next in pitch, to either side, as a share: so the same piece of a performance is never quite the same, and always the same person. </summary>
    public const float RunSpread = 0.025f;

    /// <summary> The moan that is due now, as its voice says it. "full": of somebody with something in their mouth. </summary>
    public static SoundLayer Moan(VoiceKind voice, MoanBeat beat, bool full)
        => Moan(voice, beat.Heat, beat.Tone, full, beat.Coming, beat.Over, closed: beat.Tone < 0.5f && beat.Room is 0f or > 0.6f) with { GoesOn = beat.GoesOn, Room = beat.Room, Extra = beat.Extra };

    /// <summary> One moan of a voice: how worked up it is, how this run is said (both 0 to 1), whether the mouth is full, and whether it is the climax or after it. </summary>
    public static SoundLayer Moan(VoiceKind voice, float heat, float tone, bool full = false, bool coming = false, bool over = false, bool closed = true)
    {
        heat = Math.Clamp(heat, 0f, 1f);
        var stage = full && closed ? VoiceStage.Mouth : coming ? VoiceStage.Peak : over ? VoiceStage.After : heat < CalmBelow ? VoiceStage.Soft : heat < WildFrom ? VoiceStage.Full : VoiceStage.High;
        var rate = 1f + RunSpread * (2f * Math.Clamp(tone, 0f, 1f) - 1f);
        return new SoundLayer(Voices.Pool(voice, stage), (0.32f + 0.5f * heat) * (full ? MouthLoud : 1f), 1f, full ? 0.98f * rate : rate) { Muffled = full };
    }

    /// <summary> How loud a voice is with a full mouth beside one without. </summary>
    private const float MouthLoud = 0.8f;

    /// <summary> Up to where a scene counts as dry, and from where as soaked. </summary>
    public const float DryBelow = 0.30f, SoakedFrom = 0.72f;

    /// <summary> Up to how hard a hit is a soft one, and from how hard a hard one with weight under it. </summary>
    public const float SoftBelow = 0.38f, HardFrom = 0.72f;

    /// <summary> How wet a scene sounds by the user's choice: as it builds by itself (0), or always dry (1), wet (2) or sloppy (3). </summary>
    public static float Wetness(float built, int choice) => choice switch
    {
        1 => 0.10f,
        2 => 0.50f,
        3 => 0.92f,
        _ => Math.Clamp(built, 0f, 1f),
    };

    /// <summary> How hard a hit sounds by the user's choice of weight: softer (0), as it is (1) or heavier (2). </summary>
    public static float Weighted(float hard, int weight) => weight switch
    {
        0 => Math.Clamp(hard * 0.7f, 0f, HardFrom - 0.01f),
        2 => Math.Clamp(0.12f + hard * 1.15f, 0f, 1f),
        _ => Math.Clamp(hard, 0f, 1f),
    };

    /// <summary> The hit at the bottom of a stroke: hard from 0 to 1, wet from 0 to 1, and a number from 0 to 1 that blurs the borders so a scene does not switch sets all at once. Says how many layers. </summary>
    public static int Hit(float hard, float wet, float chance, Span<SoundLayer> into)
    {
        hard = Math.Clamp(hard, 0f, 1f);
        var felt = Math.Clamp(wet + (Math.Clamp(chance, 0f, 1f) - 0.5f) * 0.16f, 0f, 1f);
        var pool = felt < DryBelow ? Dry
            : hard < SoftBelow ? Soft
            : felt >= SoakedFrom && (hard < HardFrom || chance <= 0.5f) ? Sticky
            : hard >= HardFrom ? Hard
            : Wet;

        var count = 0;
        into[count++] = new SoundLayer(pool, 1f, hard, 1f);
        if (hard >= HardFrom && into.Length > count)
        {
            var weight = (hard - HardFrom) / (1f - HardFrom);
            into[count++] = new SoundLayer(Low, 0.45f + 0.45f * weight, 1f, 1f);
        }

        return count;
    }

    /// <summary> A hand that slaps: hard from 0 to 1. A hard one has weight under it. Says how many layers. </summary>
    public static int SlapHit(float hard, Span<SoundLayer> into)
    {
        hard = float.IsFinite(hard) ? Math.Clamp(hard, 0f, 1f) : 0f;
        var count = 0;
        into[count++] = new SoundLayer(Slap, 0.5f + 0.5f * hard, hard, 1f);
        if (hard >= HardFrom && into.Length > count)
            into[count++] = new SoundLayer(Low, 0.4f * (hard - HardFrom) / (1f - HardFrom) + 0.15f, 1f, 1f);
        return count;
    }

    /// <summary> The slide for one way of a stroke: +1 in, -1 out; fast from 0 to 1. The way in sounds a little lower than the way out, and a quick stroke plays its slide quicker. </summary>
    public static SoundLayer Slide(int way, float fast, float wet)
    {
        fast = Math.Clamp(fast, 0f, 1f);
        var rate = (way > 0 ? 0.94f : 1.06f) * (1f + 0.22f * fast);
        var gain = (0.30f + 0.25f * fast) * (0.55f + 0.45f * Math.Clamp(wet, 0f, 1f));
        return new SoundLayer(fast >= 0.5f ? SlideFast : SlideSlow, gain, 0.55f + 0.45f * fast, rate);
    }

    /// <summary> How much quicker than a stroke's slide the slide of coming out plays. </summary>
    public const float LeaveRate = 1.16f;

    /// <summary> Going in for the first time, and coming out all the way: that is a quick wet slide, like a stroke's on the way out but a little quicker. </summary>
    public static SoundLayer Entry(bool goingIn, float wet)
        => goingIn
            ? new SoundLayer(Enter, 0.55f + 0.25f * Math.Clamp(wet, 0f, 1f), 0.8f, 1f) { Apart = true }
            : new SoundLayer(SlideFast, 0.40f + 0.25f * Math.Clamp(wet, 0f, 1f), 0.85f, LeaveRate) { Apart = true };
}
