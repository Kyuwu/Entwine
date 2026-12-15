using System;
using System.Numerics;

namespace Entwine.Fluid;

/// <summary> How one body's cum looks and behaves, as its owner set it: what goes to the partner with the intimate record, so both screens show it the same. </summary>
internal readonly record struct FluidLook(bool Known, bool Shown, byte R, byte G, byte B, byte Amount, byte Thickness, byte Stays, byte Clean)
{
    /// <summary> How finely amount and thickness are sent: 0 to this. </summary>
    public const int Steps = 15;

    /// <summary> How long landed cum stays, by <see cref="Stays"/>, in seconds; the last is "until cleaned". </summary>
    public static readonly float[] StaysFor = [30f, 60f, 120f, 300f, 600f, float.PositiveInfinity];

    public static readonly string[] StaysLabels = ["30 s", "1 min", "2 min", "5 min", "10 min", "Until cleaned"];

    /// <summary> The colour cum has unless its owner picked another: a milky off-white. </summary>
    public static readonly Vector3 UsualColour = new(0.95f, 0.94f, 0.90f);

    /// <summary> What a partner whose Entwine says nothing of cum is shown with: the viewer's own look, as if it were theirs. </summary>
    public static FluidLook Unknown => default;

    public Vector3 Colour => new(R / 255f, G / 255f, B / 255f);

    /// <summary> 0 to 1. </summary>
    public float AmountShare => Math.Clamp(Amount / (float)Steps, 0f, 1f);

    /// <summary> 0 to 1. </summary>
    public float ThicknessShare => Math.Clamp(Thickness / (float)Steps, 0f, 1f);

    /// <summary> Seconds landed cum stays before it fades; infinity until it is cleaned. </summary>
    public float StaysSeconds => StaysFor[Math.Clamp(Stays, 0, StaysFor.Length - 1)];

    /// <summary> A look from the user's settings: colour 0 to 1 each, amount and thickness 0 to 1, how long it stays (a place in <see cref="StaysFor"/>). </summary>
    public static FluidLook Of(Vector3 colour, bool shown, float amount, float thickness, int stays, byte clean)
    {
        static byte Channel(float value) => (byte)Math.Clamp((int)MathF.Round((float.IsFinite(value) ? value : 1f) * 255f), 0, 255);
        static byte Step(float share) => (byte)Math.Clamp((int)MathF.Round((float.IsFinite(share) ? share : 0.5f) * Steps), 0, Steps);
        return new FluidLook(true, shown, Channel(colour.X), Channel(colour.Y), Channel(colour.Z), Step(amount), Step(thickness),
            (byte)Math.Clamp(stays, 0, StaysFor.Length - 1), (byte)(clean & 7));
    }

    // In the intimate record (IntimateWire): bit 5 of byte 5 says the sender knows cum, bit 6 that it shows its own; bytes 8, 9 and 15 its colour; byte 28 the
    // amount (high four bits) and thickness (low four); byte 29 how long it stays (low five bits) and a number that goes up with each "Clean" (high three).
    public const byte KnowsBit = 32, ShownBit = 64;

    /// <summary> Writes the look into an intimate record, whose other bytes are already written. </summary>
    public void WriteInto(Span<byte> record)
    {
        if (!Known)
            return;

        record[5] |= (byte)(KnowsBit | (Shown ? ShownBit : 0));
        (record[8], record[9], record[15]) = (R, G, B);
        record[28] = (byte)((Math.Min(Amount, (byte)Steps) << 4) | Math.Min(Thickness, (byte)Steps));
        record[29] = (byte)((Math.Min(Stays, (byte)31) & 31) | ((Clean & 7) << 5));
    }

    /// <summary> Reads the look out of an intimate record; <see cref="Known"/> is false for one from an Entwine from before cum. </summary>
    public static FluidLook ReadFrom(ReadOnlySpan<byte> record)
    {
        if (record.Length < 30 || (record[5] & KnowsBit) == 0)
            return Unknown;

        var stays = (byte)Math.Min(record[29] & 31, StaysFor.Length - 1);
        return new FluidLook(true, (record[5] & ShownBit) != 0, record[8], record[9], record[15], (byte)(record[28] >> 4), (byte)(record[28] & 15), stays, (byte)(record[29] >> 5));
    }
}
