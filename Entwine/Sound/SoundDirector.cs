using System;
using System.Collections.Generic;

namespace Entwine.Sound;

/// <summary> Turns what a plug does in an opening into the sounds for it: a slide for each way of a stroke, a hit at the bottom, going in and coming out, a mouth's own sounds, and each pulse of a climax by where it lands. All picked by how fast, how hard, how deep and how wet. </summary>
internal sealed class SoundDirector
{
    /// <summary> How close together two gags may be, in seconds, and how many of the deep hard strokes get one. </summary>
    public const float GagsApart = 1.6f, GagShare = 0.6f;

    private readonly StrokeBeat strokes = new();
    private readonly SlideBeat slides = new();
    private readonly EntryBeat entries = new();
    private readonly Wetness wetness = new();
    private readonly SoundLayer[] layers = new SoundLayer[3];
    private bool isIn, isMouth, wasMouth, filled;
    private float sinceGag = GagsApart;
    private uint random = 0x2545F491u;

    /// <summary> How wet the scene has become by itself, from 0 to 1. </summary>
    public float Wet => wetness.Level;

    /// <summary> The user's choice of how wet it sounds (see <see cref="SoundRecipes.Wetness"/>) and how heavy (see <see cref="SoundRecipes.Weighted"/>). </summary>
    public int WetChoice, Weight = 1;

    /// <summary> Which kinds play in layers from the pack: where one does not, only its strokes are told and its sound plays the way it did. </summary>
    public bool PlapPack = true, MouthPack = true, CumPack = true;

    /// <summary> Gags when it is very deep in a mouth. </summary>
    public bool Gags;

    private float Felt => SoundRecipes.Wetness(wetness.Level, WetChoice);

    /// <summary> While nothing is going on: the strokes are forgotten, and the scene dries. </summary>
    public void Rest(float dt)
    {
        strokes.Reset();
        slides.Reset();
        entries.Step(false, dt);
        wetness.Step(false, 0f, false, dt);
        (isIn, sinceGag) = (false, GagsApart);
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

    /// <summary> Once a frame. Says how hard a stroke hit this frame (0 for none), and adds the sounds for the frame to the list. Share is how deep the plug is, as a share of its length. </summary>
    public float Step(bool inside, bool mouth, float depth, float share, bool pulse, float dt, List<SoundLayer> into)
    {
        var entry = entries.Step(inside, dt);
        if (inside)
            wasMouth = mouth;
        (isIn, isMouth) = (inside, inside && mouth);
        if (entry != 0 && wasMouth && MouthPack)
        {
            into.Add(SoundRecipes.MouthEntry(entry > 0));
        }
        else if (entry != 0 && !wasMouth && PlapPack)
        {
            into.Add(SoundRecipes.Entry(entry > 0, Felt));
        }

        if (entry < 0 && !wasMouth && filled)
        {
            filled = false;
            if (CumPack)
                into.Add(SoundRecipes.Drip());
        }

        var hard = 0f;
        sinceGag += MathF.Max(dt, 0f);
        if (inside)
        {
            hard = strokes.Step(depth, dt);
            var way = slides.Step(depth, dt, out var fast);
            if (!mouth && PlapPack)
            {
                if (way != 0)
                    into.Add(SoundRecipes.Slide(way, fast, Felt));

                if (hard > 0f)
                    Add(SoundRecipes.Hit(SoundRecipes.Weighted(hard, Weight), Felt, Chance(), layers), into);
            }
            else if (mouth && MouthPack && hard > 0f)
            {
                var gag = Gags && share >= SoundRecipes.GagFrom && hard >= 0.45f && sinceGag >= GagsApart && Chance() < GagShare;
                if (gag)
                    sinceGag = 0f;
                Add(SoundRecipes.MouthHit(hard, share, gag, layers), into);
            }
        }
        else
        {
            strokes.Reset();
            slides.Reset();
        }

        wetness.Step(inside, hard, pulse, dt);
        return hard;
    }

    private void Add(int count, List<SoundLayer> into)
    {
        for (var i = 0; i < count; i++)
            into.Add(layers[i]);
    }

    private float Chance()
    {
        random ^= random << 13;
        random ^= random >> 17;
        random ^= random << 5;
        return (random >> 8 & 0xFFFF) / 65535f;
    }
}
