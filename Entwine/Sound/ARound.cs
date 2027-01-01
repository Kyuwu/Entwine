using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Sound;

/// <summary> What a made-up round is heard through: the plugin's own mixer (SoundService), or something made up for the checks. </summary>
internal interface IRoundOut
{
    bool On { get; }

    bool UsesPack(SoundKind kind);

    void Need(VoiceKind? voice);

    float Play(SoundKind kind, float strength, Vector3? at = null, float fits = float.MaxValue, object? round = null, bool muffled = false);

    float PlayLayer(in SoundLayer layer, Vector3? at = null, float fits = float.MaxValue, object? round = null, Speaker? speaker = null);

    float Moan(SoundLayer? own, float loud, Vector3? at = null, float fits = float.MaxValue, object? round = null, Speaker? speaker = null, bool full = false);

    void Hush(object round, float within, bool voices = false);
}

/// <summary> Hear it on the Sounds page: about ten seconds of a round nobody is in, from slow to fast, with what is set there. The page keeps it going: out of sight it ends. </summary>
internal sealed class ARound(IRoundOut sounds)
{
    /// <summary> How long it is, in seconds, and how many strokes there are a second as it begins and as it ends. </summary>
    public const float Lasts = 10f, Slowest = 0.6f, Quickest = 3f;

    /// <summary> It goes in after so many seconds, and ends when the page was not drawn for so long. </summary>
    private const float GoesIn = 0.3f, Unseen = 0.4f;

    private readonly List<SoundLayer> layers = [];
    private SoundDirector director = new();
    private RoundMoans moans = new();
    private StrokeBeat lands = new();
    private VoiceProfile profile = new();
    private VoiceKind? voice;
    private float at, turned, unseen;
    private int wet, weight = 1;

    public bool Going { get; private set; }

    public void Start()
    {
        Stop();
        (director, moans, lands) = (new SoundDirector(), new RoundMoans(), new StrokeBeat());
        (Going, at, turned, unseen) = (true, 0f, 0f, 0f);
    }

    public void Stop()
    {
        if (Going)
            sounds.Hush(moans, 0.4f);
        Going = false;
    }

    /// <summary> Once a frame while the page shows: whose voice it is now, null for none, the profile with its numbers, how wet and how heavy. What is changed is heard at once. </summary>
    public void Keep(VoiceKind? of, VoiceProfile with, int wetness, int heavy) => (voice, profile, wet, weight, unseen) = (of, with, wetness, heavy, 0f);

    /// <summary> Once a frame on the game's own thread. "round": a real one goes on, and that one is heard instead. </summary>
    public void Tick(float dt, bool round)
    {
        if (!Going)
            return;

        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.1f) : 0f;
        (at, unseen) = (at + dt, unseen + dt);
        if (round || !sounds.On || unseen > Unseen || at >= Lasts)
        {
            Stop();
            return;
        }

        (director.WetChoice, director.Weight) = (wet, weight);
        (director.PlapPack, moans.Takes.Own, moans.Gives.Own) = (sounds.UsesPack(SoundKind.Plap), sounds.UsesPack(SoundKind.Moan), sounds.UsesPack(SoundKind.Moan));
        sounds.Need(voice);

        // To and fro as an animation does it: each stroke lands as it is at its deepest.
        turned += (Slowest + (Quickest - Slowest) * at / Lasts) * dt;
        var inside = at >= GoesIn;
        var deep = 0.07f + 0.045f * MathF.Sin(2f * MathF.PI * turned);
        layers.Clear();
        var hard = director.Step(inside, false, inside ? deep : 0f, 0.5f, false, dt, layers, lands.Step(deep, dt) > 0f ? 1f : 0f);
        if (director.Hits > 0f && !director.PlapPack)
            sounds.Play(SoundKind.Plap, director.Hits, round: moans);
        foreach (var layer in layers)
            sounds.PlayLayer(layer, round: moans);

        moans.Takes.Ways = new VoiceWays(profile.Much, profile.Intense, profile.ByVibe);
        var now = new RoundNow(new IntimateTimes(IntimatePhase.Flow, false, at, 0f, 0f, 0f), false, director.WentIn) { Filled = inside, Lands = director.Lands };
        moans.Begin(now, dt);
        var beat = moans.Takes;
        if (moans.StepTakes(hard, now, dt) is not (> 0f and var loud))
            return;

        SoundLayer? moan = voice != null ? SoundRecipes.Moan(voice, beat, full: false) : null;
        beat.Played(sounds.Moan(moan, loud, fits: beat.Fits, round: moans, speaker: beat.Mouth));
    }

    /// <summary> For the checks: how many strokes a second there are now, and with which numbers it goes. </summary>
    internal (float Pace, VoiceKind? Voice, VoiceProfile Profile) Now => (Slowest + (Quickest - Slowest) * at / Lasts, voice, profile);
}
