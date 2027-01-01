using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Entwine.Sound;

/// <summary> What is known of one recording of a voice, in seconds: how soon it gets going, how long the moan itself lasts before only breath is left, and how much quieter
/// it is through a full mouth, as a factor. </summary>
internal sealed record MoanClip(float Starts, float Ends, float Lost)
{
    private static readonly ConditionalWeakTable<float[], MoanClip> Known = new();

    /// <summary> Measured once for each: for all of a voice off the game's thread, as it is read. </summary>
    public static MoanClip Of(float[] samples) => Known.GetValue(samples, Measure);

    private static MoanClip Measure(float[] samples)
    {
        const int step = SoundVoice.MixRate / 100;
        var levels = new float[samples.Length / step + 1];
        for (var i = 0; i < samples.Length; i++)
            levels[i / step] += samples[i] * samples[i];
        var most = 0f;
        foreach (var level in levels)
            most = MathF.Max(most, level);
        var (starts, ends) = (Math.Max(Array.FindIndex(levels, level => level >= 0.05f * most), 0), Math.Max(Array.FindLastIndex(levels, level => level >= 0.02f * most), 0));
        var seconds = samples.Length / (float)SoundVoice.MixRate;

        var (mouth, open, whole, shut) = (new Muffle(), Muffle.Open(0.5f * (Muffle.Shut + Muffle.Gives)), 1e-9f, 1e-9f);
        foreach (var sample in samples)
        {
            var through = mouth.Step(sample, open);
            (whole, shut) = (whole + sample * sample, shut + through * through);
        }

        return new MoanClip(starts * 0.01f, Math.Clamp(ends * 0.01f + 0.03f, 0.05f, seconds), Math.Clamp(MathF.Sqrt(whole / shut), 0.5f, 6f));
    }
}

/// <summary> Whoever speaks: where they are in the performance of their voice, and the moan they said last. Two with one voice never take the words out of each other's mouth. </summary>
internal sealed class Speaker(uint seed = 0)
{
    public MoanPick Pick { get; } = new(seed != 0 ? seed + 31 : (uint)Random.Shared.Next(1, int.MaxValue));
    public SoundVoice? Last;
}

/// <summary> Which recording of a voice is heard next. Each part of a voice is a performance in its own order: it goes on where it was, and a new run takes it up somewhere else,
/// where it was not heard lately. One for everybody who speaks. </summary>
internal sealed class MoanPick(uint seed)
{
    private sealed class Place
    {
        public int At = -1, Runs;
        public int[] Heard = [];
    }

    private readonly Dictionary<string, Place> places = new(StringComparer.Ordinal);
    private Chances random = new(seed);

    /// <summary> With fewer than so many that are over before the next thrust the same few would be heard again and again. </summary>
    private const int Enough = 8;

    /// <summary> Those that may be heard now, in their order. </summary>
    private readonly List<int> may = [];

    /// <summary> The next one, and how it is to be said; null where none is short enough. "fits": how long it may be at the most, in seconds. </summary>
    public (int Card, SoundLayer Said)? Say(in SoundLayer moan, IReadOnlyList<float[]> clips, float fits)
    {
        if (clips.Count == 0)
            return null;

        if (!places.TryGetValue(moan.Pool, out var place))
            places[moan.Pool] = place = new Place();
        if (place.Heard.Length != clips.Count)
            (place.Heard, place.At) = (new int[clips.Count], -1);

        // Over before the next thrust, or before the one after that one, so each begins on a thrust and none is cut short.
        for (var thrusts = 1; ; thrusts++)
        {
            var most = moan.Room > 0f && thrusts < 8 ? MathF.Min(fits, thrusts * moan.Room) : fits;
            may.Clear();
            for (var i = 0; i < clips.Count; i++)
            {
                if (Lasts(clips[i], moan.Rate) <= most)
                    may.Add(i);
            }

            if (most >= fits || may.Count >= Math.Min(Enough, clips.Count * 2 / 3))
                break;
        }

        if (may.Count == 0 || moan.Extra && may.Count < Math.Min(Enough, clips.Count * 2 / 3))
            return null;

        // A run goes on where that part of the performance was left.
        place.At = place.At < 0 || !moan.GoesOn ? Turn(place, clips.Count) : may.Find(card => card > place.At) is > 0 and var next ? next : may[0];
        place.Heard[place.At] = ++place.Runs;
        return (place.At, moan with { From = From(MoanClip.Of(clips[place.At])) });
    }

    /// <summary> Where a moan begins in its recording, a moment before it is heard; and how long it then lasts at this rate, both in seconds. </summary>
    private static float From(MoanClip clip) => MathF.Max(clip.Starts - 0.06f, 0f);

    public static float Lasts(float[] samples, float rate) => MoanClip.Of(samples) is var clip ? (clip.Ends - From(clip)) / rate : 0f;

    /// <summary> A new run begins where the next few were heard the longest ago, or were not yet; by chance among those that are about as good. </summary>
    private int Turn(Place place, int count)
    {
        var (best, least) = (may[0], float.MaxValue);
        for (var from = 0; from < may.Count; from++)
        {
            var lately = 0f;
            for (var k = 0; k < Math.Min(4, may.Count); k++)
            {
                var heard = place.Heard[may[(from + k) % may.Count]];
                lately = MathF.Max(lately, heard == 0 ? 0f : 1f - (place.Runs - heard) / (float)count);
            }

            var cost = lately + 0.25f * Chance();
            if (cost < least)
                (best, least) = (may[from], cost);
        }

        return best;
    }

    private float Chance() => random.Share();
}
