using System;
using System.Collections.Generic;

namespace Entwine.Sound;

/// <summary> Turns what a plug does in an opening into the sounds for it: a slide for each way of a stroke, a hit at the bottom, going in and coming out, a mouth's own sounds, and each pulse of a climax by where it lands. All picked by how fast, how hard, how deep and how wet. </summary>
internal sealed class SoundDirector
{
    /// <summary> How close together two gags may be, in seconds, and how many of the deep hard strokes get one. </summary>
    public const float GagsApart = 1.6f, GagShare = 0.6f;

    private readonly StrokeBeat strokes = new();
    private readonly SlideBeat slides = new(), rubs = new();
    private readonly EntryBeat entries = new();
    private readonly Wetness wetness = new();
    private readonly SoundLayer[] layers = new SoundLayer[3];
    private bool isIn, isMouth, wasMouth, filled;
    private float sinceGag = GagsApart;
    private Chances random = new(0x2545F491u);

    /// <summary> The user's choice of how wet it sounds (see <see cref="SoundRecipes.Wetness"/>) and how heavy (see <see cref="SoundRecipes.Weighted"/>). </summary>
    public int WetChoice, Weight = 1;

    /// <summary> Which kinds play in layers from the pack: where one does not, only its strokes are told and its sound plays the way it did. </summary>
    public bool PlapPack = true, MouthPack = true, CumPack = true;

    /// <summary> Gags when it is very deep in a mouth. </summary>
    public bool Gags;

    private float Felt => SoundRecipes.Wetness(wetness.Level, WetChoice);

    /// <summary> How long there is from stroke to stroke, in seconds, from where everything of each has its room, to where only the most of it does. </summary>
    public const float Roomy = 0.95f, Crowded = 0.6f;

    /// <summary> How hard a slow stroke sounds at the most, 0 to 1. An animation lands at full strength at any pace, so it is the pace that tells soft from hard. </summary>
    public const float SlowHit = 0.35f;

    private readonly StrokePace pace = new();
    private readonly PushBeat pushes = new();
    private readonly WayIn wayIn = new();

    /// <summary> How each of the last strokes was: how hard it sounds, how near the skins came, how deep it went and how far it had gone out, for the next one that is like it. </summary>
    private readonly (float Heard, float Near, float Share, StrokeWay Way)[] was = new (float, float, float, StrokeWay)[64];
    private int strokesIn;
    private bool thumped, entering, silently;
    private float nearly = 1f, deepest, sinceDoor = DoorsApart;

    /// <summary> How close together two sounds of going in or out may be, in seconds. </summary>
    private const float DoorsApart = 3f;

    /// <summary> How quickly the strokes follow each other, 0 to 1. </summary>
    public float Pace => pace.Pace;

    /// <summary> How little room the strokes leave, 0 to 1: at a quick pace not every sound of every stroke is played. </summary>
    public float Crowd => Math.Clamp((Roomy - pace.Apart) / (Roomy - Crowded), 0f, 1f);

    /// <summary> A stroke is to be heard from this frame on: it lands, or it is about to. And how hard its hit is, 0 for none: skins that do not meet do not slap. </summary>
    public bool Lands { get; private set; }
    public float Hits { get; private set; }

    /// <summary> It went in this frame, after it was out for a moment. </summary>
    public bool WentIn { get; private set; }

    /// <summary> While nothing is going on: the strokes are forgotten, and the scene dries. </summary>
    public void Rest(float dt)
    {
        strokes.Reset();
        slides.Reset();
        rubs.Reset();
        entries.Step(false, dt);
        wetness.Step(false, 0f, false, dt);
        (isIn, filled, sinceGag, WentIn) = (false, false, GagsApart, false);
        pace.Reset();
        pushes.Reset();
        wayIn.Reset();
        (thumped, Lands, Hits, deepest, silently, strokesIn) = (false, false, 0f, 0f, false, 0);
        (sinceDoor, sinceSlide) = (sinceDoor + MathF.Max(dt, 0f), sinceSlide + MathF.Max(dt, 0f));
    }

    /// <summary> One pulse of a climax, where the plug is now. Adds its sounds when the climax plays from the pack; says whether it did. </summary>
    public bool Pulse(int index, float strength, List<SoundLayer> into)
    {
        if (isIn && !isMouth)
            filled = true;
        if (!CumPack)
            return false;

        var count = SoundRecipes.Pulse(index, strength, !isIn ? SoundRecipes.Outside : isMouth ? SoundRecipes.InMouth : SoundRecipes.Inside, layers);
        for (var i = 0; i < count; i++)
            into.Add(layers[i]);
        return true;
    }

    /// <summary> Once a frame: adds its sounds, and says how hard a stroke is to sound (0 for none), by how hard it landed and how quickly they come. "share": the depth against the plug's length.
    /// "told": how hard a stroke landed on the body; null when nothing tells it, and then the depth does. "near": how near the two skins came, 0 to 1: a slap needs two. </summary>
    public float Step(bool inside, bool mouth, float depth, float share, bool pulse, float dt, List<SoundLayer> into, float? told = null, float near = 1f)
    {
        var entry = entries.Step(inside, dt);
        if (inside)
            wasMouth = mouth;
        (isIn, isMouth, WentIn) = (inside, inside && mouth, entry > 0);
        // Where it slips out with every stroke, going in and out is a slide as any other, and not each time the sound of it.
        sinceDoor += MathF.Max(dt, 0f);
        sinceSlide += MathF.Max(dt, 0f);
        if (entry != 0 && sinceDoor < DoorsApart)
        {
            if (!wasMouth && PlapPack && sinceSlide >= SlidesApart)
            {
                into.Add(SoundRecipes.Slide(entry, 0.5f, Felt));
                sinceSlide = 0f;
            }
        }
        else if (entry != 0 && (wasMouth ? MouthPack : PlapPack))
        {
            into.Add(wasMouth ? SoundRecipes.MouthEntry(entry > 0) : SoundRecipes.Entry(entry > 0, Felt));
            sinceDoor = 0f;
        }

        if (entry < 0 && !wasMouth && filled)
        {
            filled = false;
            if (CumPack)
                into.Add(SoundRecipes.Drip());
        }

        var (hard, sounds) = (0f, 0f);
        (Lands, Hits) = (false, 0f);
        // The first way in is the sound of going in; and what comes out all the way does not rub along the outside at once.
        entering = entry > 0 || (entering && inside);
        if (entry < 0)
            sinceRub = 0f;
        sinceGag += MathF.Max(dt, 0f);
        if (inside)
        {
            if (told is { } landed)
            {
                hard = float.IsFinite(landed) ? Math.Clamp(landed, 0f, 1f) : 0f;
                strokes.Reset();
            }
            else
            {
                hard = strokes.Step(depth, dt);
            }

            pushes.Step(depth, dt);
            wayIn.Step(depth, hard > 0f, dt, MoanBeat.Ahead, Liked().Way);
            deepest = MathF.Max(deepest, float.IsFinite(share) ? share : 0f);
            if (hard > 0f)
            {
                sounds = MathF.Min(hard, SlowHit + (1f - SlowHit) * MathF.Max(Pace, pushes.Land()));
                nearly = Math.Clamp((near - 0.15f) / 0.5f, 0f, 1f);
                was[++strokesIn % was.Length] = (sounds, nearly, deepest, wayIn.Last);
                deepest = 0f;
            }

            // Strokes that come evenly are heard as they land and not a moment after, each as the one it is like.
            Lands = pace.Step(hard > 0f, dt, MoanBeat.Ahead, wayIn.Comes, 0.5f * (sounds + nearly) + MathF.Min(5f * wayIn.Last.Out, 1f));
            var heard = hard > 0f ? was[strokesIn % was.Length] : Lands ? Liked() : default;
            if (Lands)
                Hits = mouth ? heard.Heard : heard.Heard * (heard.Near > 0f ? 0.5f + 0.5f * heard.Near : 0f);

            // Where their order is not known and not all of them slap, none slaps ahead: this one may not. It is heard as it lands, where it does.
            if (Lands && hard <= 0f && !mouth && (!pace.Sure && SomeApart() || Hits <= 0f))
                (Hits, silently) = (0f, true);
            else if (hard > 0f && silently && !Lands && nearly > 0f)
                Hits = heard.Heard * (0.5f + 0.5f * nearly);
            if (hard > 0f)
                silently = false;

            // At a quick pace the hit follows the way in at once: only the way out is heard as a slide, softer, and after every other hit at the most, in turns with the thump.
            slides.OnlyOut = entering || Crowd >= 0.5f;
            var way = slides.Step(depth, dt, out var fast);
            if (way < 0 || hard > 0f)
                entering = false;
            if (!mouth && PlapPack)
            {
                if (way != 0 && (Crowd < 0.5f || ((!thumped || nearly <= 0f) && sinceSlide >= SlidesApart)))
                {
                    var slide = SoundRecipes.Slide(way, fast, Felt);
                    into.Add(slide with { Gain = slide.Gain * (1f - 0.25f * Crowd) });
                    sinceSlide = 0f;
                }

                if (Hits > 0f)
                {
                    var count = SoundRecipes.Hit(SoundRecipes.Weighted(Hits, Weight), Felt, Chance(), layers);

                    thumped = Crowd < 0.5f || !thumped;
                    Add(thumped ? count : 1, into, 0.9f + 0.25f * Pace);
                }
            }
            else if (mouth && MouthPack && Hits > 0f)
            {
                var gag = Gags && heard.Share >= SoundRecipes.GagFrom && Hits >= 0.3f && sinceGag >= GagsApart && Chance() < GagShare;
                if (gag)
                    sinceGag = 0f;
                Add(SoundRecipes.MouthHit(Hits, heard.Share, gag, layers), into, 0.9f + 0.25f * Pace);
            }
        }
        else
        {
            strokes.Reset();
            slides.Reset();
            pushes.Reset();

            // It may be out for a moment in each stroke: the pace goes on, and nothing is foretold meanwhile.
            wayIn.Step(0f, false, dt, MoanBeat.Ahead, default);
            pace.Step(false, dt, comes: false);
        }

        wetness.Step(inside, hard, pulse, dt);
        return sounds;
    }

    /// <summary> How the one was that the next is like. </summary>
    private (float Heard, float Near, float Share, StrokeWay Way) Liked() => was[(strokesIn - pace.Like + was.Length) % was.Length];

    /// <summary> In one of the last strokes the skins did not meet. </summary>
    private bool SomeApart()
    {
        for (var k = 0; k < Math.Min(strokesIn, was.Length); k++)
        {
            if (was[(strokesIn - k) % was.Length].Near <= 0f)
                return true;
        }

        return false;
    }

    /// <summary> How close together two slides may be at a quick pace, in seconds. </summary>
    private const float SlidesApart = 0.8f;
    private float sinceSlide = SlidesApart;

    /// <summary> How loud a slide along the outside is beside one inside. </summary>
    private const float RubLoud = 0.4f;

    /// <summary> How close together two slides along the outside may be, in seconds: a soft sound now and then, not one for each way of a quick animation. Alone there is
    /// nothing else to hear. </summary>
    private const float RubsApart = 0.7f, RubsAlone = 0.45f;
    private float sinceRub = RubsApart;

    /// <summary> Once a frame with how much of the plug lies along the outside of the body, in metres; null while it lies there no more. Adds a soft slide for each way it rubs, never a hit.
    /// Says how hard a stroke counts for the voice, 0 for none: the faster the more. Only one way counts, as of a thrust: the way in, and for a hand the way down. </summary>
    public float Rub(float? along, float dt, List<SoundLayer> into, bool alone = false)
    {
        if (along is not { } lies)
        {
            rubs.Reset();
            return 0f;
        }

        sinceRub += MathF.Max(dt, 0f);
        var way = rubs.Step(lies, dt, out var fast);
        if (way != 0 && PlapPack && sinceRub >= (alone ? RubsAlone : RubsApart))
        {
            sinceRub = 0f;
            var slide = SoundRecipes.Slide(way, fast, Felt);
            into.Add(slide with { Gain = slide.Gain * RubLoud });
        }

        return rubs.Began.Way == (alone ? -1 : 1) ? 0.15f + 0.7f * rubs.Began.Fast : 0f;
    }

    private void Add(int count, List<SoundLayer> into, float louder)
    {
        for (var i = 0; i < count; i++)
            into.Add(layers[i] with { Gain = layers[i].Gain * louder });
    }

    private float Chance() => random.Share();
}
