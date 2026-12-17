using System;
using System.Numerics;

namespace Entwine.Cum;

/// <summary> How one shooter's cum looks and behaves, as its owner set it: colour, how much, how thick, how long it stays once landed. </summary>
internal readonly struct CumLook
{
    public readonly Vector3 Colour;

    /// <summary> 0 to 1 each. </summary>
    public readonly float Amount, Thickness;

    /// <summary> A place in <see cref="StaysFor"/>. </summary>
    public readonly int Stays;

    public CumLook(Vector3 colour, float amount, float thickness, int stays)
    {
        Colour = float.IsFinite(colour.X + colour.Y + colour.Z) ? Vector3.Clamp(colour, Vector3.Zero, Vector3.One) : UsualColour;
        Amount = float.IsFinite(amount) ? Math.Clamp(amount, 0f, 1f) : UsualAmount;
        Thickness = float.IsFinite(thickness) ? Math.Clamp(thickness, 0f, 1f) : UsualThickness;
        Stays = Math.Clamp(stays, 0, StaysMost);
    }

    /// <summary> The colour cum has unless its owner picked another: a milky off-white. </summary>
    public static readonly Vector3 UsualColour = new(0.95f, 0.94f, 0.90f);

    public const float UsualAmount = 0.6f, UsualThickness = 0.5f;
    public const int UsualStays = 2;

    /// <summary> How long landed cum stays, by <see cref="Stays"/>, in seconds; the last is "until cleaned". </summary>
    public static readonly float[] StaysFor = [30f, 60f, 120f, 300f, 600f, float.PositiveInfinity];

    public static readonly string[] StaysLabels = ["30 s", "1 min", "2 min", "5 min", "10 min", "Until cleaned"];

    /// <summary> The last place in <see cref="StaysFor"/>. </summary>
    public const int StaysMost = 5;

    /// <summary> Cum from a pair who is not the intimate partner stays this long at most, whatever they set. </summary>
    public const float StrangerMost = 300f;

    public static CumLook Usual => new(UsualColour, UsualAmount, UsualThickness, UsualStays);

    /// <summary> Seconds landed cum stays; infinity until it is cleaned. </summary>
    public float Seconds => StaysFor[Math.Clamp(Stays, 0, StaysMost)];

    /// <summary> How much comes out, as a factor: 0.4 to 1.8. </summary>
    public float Much => 0.4f + 1.4f * Amount;

    /// <summary> How thick it is, as a factor: 0.6 to 1.4. </summary>
    public float Thick => 0.6f + 0.8f * Thickness;

    /// <summary> The colour rounded to 5 bits a channel: two looks with the same key are drawn with the same material. </summary>
    public int ColourKey => (Channel(Colour.X) << 10) | (Channel(Colour.Y) << 5) | Channel(Colour.Z);

    private static int Channel(float value) => Math.Clamp((int)MathF.Round(value * 31f), 0, 31);
}
