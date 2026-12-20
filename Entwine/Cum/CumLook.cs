using System;
using System.Numerics;

namespace Entwine.Cum;

/// <summary> How one shooter's cum looks and behaves, as its owner set it: colour, how much, how thick, how see-through, how long it stays once landed. </summary>
internal readonly struct CumLook
{
    public readonly Vector3 Colour;

    /// <summary> 0 to 1 each. </summary>
    public readonly float Amount, Thickness, SeeThrough;

    /// <summary> A place in <see cref="StaysFor"/>. </summary>
    public readonly int Stays;

    /// <summary> Squirt: clear all over, with none of cum's milky clouds, and drawn with files of its own. </summary>
    public readonly bool Water;

    public CumLook(Vector3 colour, float amount, float thickness, int stays, float seeThrough = UsualSeeThrough, bool water = false)
    {
        Water = water;
        Colour = float.IsFinite(colour.X + colour.Y + colour.Z) ? Vector3.Clamp(colour, Vector3.Zero, Vector3.One) : UsualColour;
        Amount = float.IsFinite(amount) ? Math.Clamp(amount, 0f, 1f) : UsualAmount;
        Thickness = float.IsFinite(thickness) ? Math.Clamp(thickness, 0f, 1f) : UsualThickness;
        SeeThrough = float.IsFinite(seeThrough) ? Math.Clamp(seeThrough, 0f, 1f) : UsualSeeThrough;
        Stays = Math.Clamp(stays, 0, StaysMost);
    }

    /// <summary> The colour cum has unless its owner picked another: a milky off-white. </summary>
    public static readonly Vector3 UsualColour = new(0.95f, 0.94f, 0.90f);

    public const float UsualAmount = 0.6f, UsualThickness = 0.5f, UsualSeeThrough = 0.5f;
    public const int UsualStays = 2;

    /// <summary> How long landed cum stays, by <see cref="Stays"/>, in seconds; the last is "until cleaned". </summary>
    public static readonly float[] StaysFor = [30f, 60f, 120f, 300f, 600f, float.PositiveInfinity];

    public static readonly string[] StaysLabels = ["30 s", "1 min", "2 min", "5 min", "10 min", "Until cleaned"];

    /// <summary> The last place in <see cref="StaysFor"/>. </summary>
    public const int StaysMost = 5;

    /// <summary> Cum from a pair who is not the intimate partner stays this long at most, whatever they set. </summary>
    public const float StrangerMost = 300f;

    public static CumLook Usual => new(UsualColour, UsualAmount, UsualThickness, UsualStays);

    /// <summary> Squirt unless its owner set another: nearly clear with a cool tint, and gone sooner than cum. </summary>
    public static readonly Vector3 SquirtColour = new(0.92f, 0.95f, 0.98f);

    public const float SquirtSeeThrough = 0.9f;
    public const int SquirtStays = 1;

    /// <summary> A squirt's look: thin as water, whatever else its owner set. </summary>
    public static CumLook Squirt(Vector3 colour, float amount, int stays, float seeThrough) => new(colour, amount, 0f, stays, seeThrough, water: true);

    public static CumLook UsualSquirt => Squirt(SquirtColour, UsualAmount, SquirtStays, SquirtSeeThrough);

    /// <summary> Seconds landed cum stays; infinity until it is cleaned. </summary>
    public float Seconds => StaysFor[Math.Clamp(Stays, 0, StaysMost)];

    /// <summary> How much comes out, as a factor: 0.25 to 2.8. </summary>
    public float Much => Between(0.25f, UsualMuch, 2.8f, UsualAmount, Amount);

    /// <summary> <see cref="Much"/> at the usual amount. </summary>
    public const float UsualMuch = 1.24f;

    /// <summary> How thick it is, as a factor: 0.35 to 1.8. </summary>
    public float Thick => Between(0.35f, 1f, 1.8f, UsualThickness, Thickness);

    /// <summary> See-through in steps of 5 in a hundred: each step has a texture of its own. </summary>
    public const int SeeThroughSteps = 20;

    /// <summary> The first step of water: its steps come after cum's, each with a texture of its own too. </summary>
    public const int WaterStep = SeeThroughSteps + 1;

    public int SeeThroughStep => (Water ? WaterStep : 0) + (int)MathF.Round(SeeThrough * SeeThroughSteps);

    /// <summary> How solid the clear parts and the milky clouds are at a step, from 0 (see-through) to 1.
    /// Water has no clouds, and is fainter than cum's clear parts: it lies on skin layer over layer. </summary>
    public static (float Clear, float Milk) Solid(int step)
    {
        if (step >= WaterStep)
        {
            var wet = Between(1f, 0.3f, 0.05f, UsualSeeThrough, Math.Clamp(step - WaterStep, 0, SeeThroughSteps) / (float)SeeThroughSteps);
            return (wet, wet);
        }

        var share = Math.Clamp(step, 0, SeeThroughSteps) / (float)SeeThroughSteps;
        return (Between(1f, 0.35f, 0.08f, UsualSeeThrough, share), Between(1f, 0.75f, 0.3f, UsualSeeThrough, share));
    }

    /// <summary> A slider's value: least at 0, usual at its usual place and most at 1, evenly in between. </summary>
    private static float Between(float least, float usual, float most, float usualAt, float at)
        => at < usualAt ? least + (usual - least) * at / usualAt : usual + (most - usual) * (at - usualAt) / (1f - usualAt);

    /// <summary> The colour rounded to 5 bits a channel, and the see-through step: two looks with the same key are drawn with the same files. </summary>
    public int Key => (SeeThroughStep << 15) | (Channel(Colour.X) << 10) | (Channel(Colour.Y) << 5) | Channel(Colour.Z);

    private static int Channel(float value) => Math.Clamp((int)MathF.Round(value * 31f), 0, 31);
}
