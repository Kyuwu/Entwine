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

    /// <summary> Being petted: a short pulse as a pet or a pat lands. </summary>
    Petted = 7,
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
    float Grabbed = 0f, float Petted = 0f)
{
    public static readonly ToyFeel Nothing = default;
}

/// <summary>
/// The climax of intimate mode as a toy follows it. By default there is none of it, and a toy runs by what is felt
/// exactly as it always did.
/// </summary>
/// <param name="Mix"> How much the toy goes by the climax's own pattern instead of by what is felt, 0 to 1. </param>
/// <param name="Level"> The pattern, 0 to 1: rising through the build-up, full with each pulse by how strong it is, low and fading after. </param>
/// <param name="Gives"> The user's own plug is the one that is in; otherwise the user is the one entered. </param>
public readonly record struct ToyClimax(float Mix, float Level, bool Gives)
{
    public static readonly ToyClimax None = default;
}

/// <summary>
/// Hands the toys over between what is felt and the climax's own pattern, and back, over a moment, so a toy never
/// jumps as one takes over from the other. The pattern itself is passed on as it is: a pulse stays a pulse.
/// </summary>
public sealed class ToyClimaxEase
{
    /// <summary> How long the hand-over takes either way, in seconds. </summary>
    public const float MixFor = 0.4f;

    private float mix, level;
    private bool gives;

    /// <summary> No climax, at once: as when toys pause, or intimate mode is switched off. </summary>
    public void Reset() => mix = level = 0f;

    /// <summary> One look. <paramref name="pattern"/> is the climax's pattern for the toys, 0 to 1, or below 0 while there is none. </summary>
    public ToyClimax Step(float pattern, bool gives, float dt)
    {
        var step = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.5f) / MixFor : 0f;
        if (pattern >= 0f && float.IsFinite(pattern))
        {
            level = MathF.Min(pattern, 1f);
            this.gives = gives;
            mix = MathF.Min(mix + step, 1f);
        }
        else
        {
            // Over, called off or left: back to what is felt, from wherever the pattern was.
            mix = MathF.Max(mix - step, 0f);
        }

        if (mix > 0f)
            return new ToyClimax(mix, level, this.gives);

        level = 0f;
        return ToyClimax.None;
    }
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

    /// <summary>
    /// The same with the climax of intimate mode: a toy that follows what the user's side of it is (everything, or
    /// the plug that is in, or being entered) goes by the climax's pattern for as much as <see cref="ToyClimax.Mix"/>
    /// says. Still inside the toy's own range and never above <paramref name="most"/>. With no climax, or for a toy
    /// that follows anything else, this is <see cref="Strength(ToySetting, in ToyFeel, float)"/> to the last bit.
    /// </summary>
    public static float Strength(ToySetting setting, in ToyFeel feel, in ToyClimax climax, float most)
    {
        var mix = float.IsFinite(climax.Mix) ? Math.Clamp(climax.Mix, 0f, 1f) : 0f;
        if (mix <= 0f || !setting.Enabled || !FollowsClimax(setting.Source, climax.Gives))
            return Strength(setting, feel, most);

        // What is felt, shaped as always; then as much of the pattern as the hand-over says, through the toy's range.
        var felt = Felt(setting.Source, feel, setting.FollowMovement);
        felt = float.IsFinite(felt) && felt >= Threshold ? Math.Clamp(felt, 0f, 1f) : 0f;
        var shaped = setting.Curve switch
        {
            ToyCurve.Gentle => felt * felt,
            ToyCurve.Strong => MathF.Sqrt(felt),
            _ => felt,
        };

        var level = float.IsFinite(climax.Level) ? Math.Clamp(climax.Level, 0f, 1f) : 0f;
        var value = shaped + (level - shaped) * mix;
        if (value < Threshold)
            return 0f;

        var min = Math.Clamp(setting.Min, 0f, 1f);
        var max = Math.Clamp(MathF.Max(setting.Max, min), 0f, 1f);
        var strength = min + (max - min) * MathF.Min(value, 1f);
        return MathF.Min(strength, Math.Clamp(float.IsFinite(most) ? most : 0f, 0f, 1f));
    }

    /// <summary> True for a toy that goes with the climax: one that follows everything, or the side of it the user is on. </summary>
    public static bool FollowsClimax(ToySource source, bool gives)
        => source == ToySource.Everything || source == (gives ? ToySource.Entering : ToySource.BeingEntered);

    /// <summary>
    /// What one toy runs at this moment. A pause wins over everything, the climax included; then a try, to see which
    /// toy is which; then what the toy follows. Nothing runs above <paramref name="most"/>.
    /// </summary>
    /// <param name="setting"> The toy's settings; not needed, and may be null, while paused or trying. </param>
    public static float Decide(bool paused, bool trying, float tryStrength, ToySetting? setting, in ToyFeel feel, in ToyClimax climax, float most)
    {
        if (paused)
            return 0f;

        most = Math.Clamp(float.IsFinite(most) ? most : 0f, 0f, 1f);
        if (trying)
            return MathF.Min(MathF.Max(tryStrength, 0f), most);

        return setting == null ? 0f : Strength(setting, feel, climax, most);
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
            ToySource.Petted => feel.Petted,

            // The gentler things count for less, so a held hand does not drown out the rest. A pet counts as a hand
            // that rests, a hand that has taken hold for a little more.
            _ => MathF.Max(MathF.Max(MathF.Max(entered, entering), MathF.Max(feel.Petted * 0.5f, feel.Grabbed * 0.6f)), MathF.Max(feel.Touched * 0.5f, MathF.Max(feel.Holding * 0.25f, feel.Hugged * 0.4f))),
        };
    }
}
