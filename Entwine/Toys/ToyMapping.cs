using System;

namespace Entwine.Toys;

/// <summary> What drives a toy: something the user's own character feels. </summary>
public enum ToySource
{
    /// <summary> The strongest of all of them. </summary>
    Everything,

    /// <summary> How deep something is in one of the character's sockets. </summary>
    BeingEntered,

    /// <summary> How deep the character's own plug is in somebody. </summary>
    Entering,

    /// <summary> A hand resting on one of the character's places. </summary>
    Touched,

    /// <summary> Holding hands. </summary>
    Holding,

    /// <summary> Being hugged. </summary>
    Hugged,

    // New ones go at the end: a toy's setting keeps its source by its number.

    /// <summary> Being held: a hand that has taken hold of one of the character's places, firmer the further it pulls. </summary>
    Grabbed,

    /// <summary> Being slapped or patted: a short pulse as it lands, as strong as it was hard. </summary>
    Slapped,
}

/// <summary> How the strength rises with what is felt. </summary>
public enum ToyCurve
{
    /// <summary> Slowly at first, strongly at the end. </summary>
    Gentle,

    /// <summary> Evenly. </summary>
    Even,

    /// <summary> Quickly at first. </summary>
    Strong,
}

/// <summary> How one toy is driven. Kept by the toy's name, so a toy keeps its settings when it comes back. </summary>
[Serializable]
public class ToySetting
{
    public string Name { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public ToySource Source { get; set; } = ToySource.Everything;

    /// <summary> The strength as soon as anything is felt, and at the most, 0 to 1. </summary>
    public float Min { get; set; } = 0.1f;
    public float Max { get; set; } = 0.7f;

    public ToyCurve Curve { get; set; } = ToyCurve.Even;

    /// <summary> Rises with movement as well, not only with how deep: a thrust is felt, holding still less. </summary>
    public bool FollowMovement { get; set; }

    /// <summary> A toy's name as it is kept: trimmed, at most 64 letters. Cleaning it again changes nothing. </summary>
    public static string CleanName(string? name)
    {
        var clean = (name ?? string.Empty).Trim();
        return clean.Length > 64 ? clean[..64].TrimEnd() : clean;
    }

    public void Sanitize()
    {
        Name = CleanName(Name);
        if (!Enum.IsDefined(Source))
            Source = ToySource.Everything;
        if (!Enum.IsDefined(Curve))
            Curve = ToyCurve.Even;
        Min = float.IsFinite(Min) ? Math.Clamp(Min, 0f, 1f) : 0.1f;
        Max = float.IsFinite(Max) ? Math.Clamp(Max, 0f, 1f) : 0.7f;
        if (Max < Min)
            Max = Min;
    }
}

/// <summary>
/// What the user's own character feels this moment, each from 0 to 1, with how fast the two depths change in
/// depth fractions a second.
/// </summary>
public readonly record struct ToyFeel(float BeingEntered, float BeingEnteredSpeed, float Entering, float EnteringSpeed, float Touched, float Holding, float Hugged,
    float Grabbed = 0f, float Slapped = 0f)
{
    public static readonly ToyFeel Nothing = default;
}

/// <summary> Turns what is felt into how strongly a toy runs. Pure arithmetic, no toys and no game. </summary>
public static class ToyMapping
{
    /// <summary> Below this much of anything a toy is still. </summary>
    public const float Threshold = 0.02f;

    /// <summary> The depth speed, in depth fractions a second, that counts as full movement. </summary>
    public const float FullSpeed = 1.5f;

    /// <summary> How strongly a toy with this setting runs for this feel, never above <paramref name="most"/>. </summary>
    public static float Strength(ToySetting setting, in ToyFeel feel, float most)
    {
        if (!setting.Enabled)
            return 0f;

        var value = Felt(setting.Source, feel, setting.FollowMovement);
        if (!float.IsFinite(value) || value < Threshold)
            return 0f;

        value = Math.Clamp(value, 0f, 1f);
        var shaped = setting.Curve switch
        {
            ToyCurve.Gentle => value * value,
            ToyCurve.Strong => MathF.Sqrt(value),
            _ => value,
        };

        var min = Math.Clamp(setting.Min, 0f, 1f);
        var max = Math.Clamp(MathF.Max(setting.Max, min), 0f, 1f);
        var strength = min + (max - min) * shaped;
        return MathF.Min(strength, Math.Clamp(float.IsFinite(most) ? most : 0f, 0f, 1f));
    }

    /// <summary> How much of what a toy follows is felt, 0 to 1. </summary>
    public static float Felt(ToySource source, in ToyFeel feel, bool movement)
    {
        float Depth(float depth, float speed) => movement
            ? MathF.Max(depth * 0.4f, MathF.Min(1f, depth * 0.4f + MathF.Abs(speed) / FullSpeed))
            : depth;

        var entered = Depth(feel.BeingEntered, feel.BeingEnteredSpeed);
        var entering = Depth(feel.Entering, feel.EnteringSpeed);
        return source switch
        {
            ToySource.BeingEntered => entered,
            ToySource.Entering => entering,
            ToySource.Touched => feel.Touched,
            ToySource.Holding => feel.Holding,
            ToySource.Hugged => feel.Hugged,
            ToySource.Grabbed => feel.Grabbed,
            ToySource.Slapped => feel.Slapped,

            // The gentler things count for less, so a held hand does not drown out the rest. A slap counts in full
            // for the moment it lasts, a hand that has taken hold for a little more than one that rests.
            _ => MathF.Max(MathF.Max(MathF.Max(entered, entering), MathF.Max(feel.Slapped, feel.Grabbed * 0.6f)), MathF.Max(feel.Touched * 0.5f, MathF.Max(feel.Holding * 0.25f, feel.Hugged * 0.4f))),
        };
    }
}
