using System;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> What playing fingers do by themselves at one moment: where the tips are in their rub (metres, up the body and across), how hard they press,
/// how far the two are curled and how fast, how far the hand has drawn back, and how it rocks. </summary>
internal readonly record struct FingerMove(Vector2 Rub, float Press, float Curl, float CurlSpeed, float Draw, float Rock);

/// <summary> The fingers' own small moves: never the same twice, never a jump, and the same for the same number and feel. Pure arithmetic. </summary>
internal static class FingerFlow
{
    /// <summary> The rub's oval: half as long and half as wide as it gets, in metres, and how many times a second it goes round. </summary>
    public const float RubLong = 0.0045f, RubShort = 0.003f, RubHertz = 1.3f;

    /// <summary> How many times a second two fingers that are in curl and let go. </summary>
    public const float CurlHertz = 1.05f;

    public static FingerMove At(float clock, int seed, float slower)
    {
        if (!float.IsFinite(clock))
            clock = 0f;

        slower = Math.Clamp(float.IsFinite(slower) ? slower : 1f, 0.5f, 2f);
        var p = (uint)seed * 2654435761u;
        float Phase(int k) => ((p >> (k * 5)) & 31u) * (MathF.Tau / 32f);
        float Slow(float a, float b, int k) => 0.6f * MathF.Sin(a * clock + Phase(k)) + 0.4f * MathF.Sin(b * clock + Phase(k + 1));

        // The oval goes round at a tempo that drifts; its width swells, thins to a line and comes back the other way round; it tilts a little.
        var round = MathF.Tau * RubHertz / slower * clock + 0.9f * MathF.Sin(0.8f * clock + Phase(0));
        var length = RubLong * (1f + 0.2f * Slow(0.71f, 0.29f, 1));
        var width = RubShort * Math.Clamp(1.7f * Slow(0.37f, 0.17f, 2), -1f, 1f);
        var (sin, cos) = MathF.SinCos(0.45f * Slow(0.43f, 0.19f, 3));
        var (x, y) = (length * MathF.Cos(round), width * MathF.Sin(round));
        var rub = new Vector2(x * cos - y * sin, x * sin + y * cos);

        // Two fingers in: they curl and let go, the hand drawing back a little after them.
        var rate = MathF.Tau * CurlHertz / slower + 0.7f * 0.55f * MathF.Cos(0.55f * clock + Phase(4));
        var turn = MathF.Tau * CurlHertz / slower * clock + 0.7f * MathF.Sin(0.55f * clock + Phase(4));
        var size = 0.85f + 0.15f * Slow(0.31f, 0.13f, 5);
        return new FingerMove(rub, 0.5f + 0.5f * Slow(1.9f, 0.83f, 0), size * (0.5f - 0.5f * MathF.Cos(turn)), MathF.Abs(size * 0.5f * MathF.Sin(turn) * rate),
            size * (0.5f - 0.5f * MathF.Cos(turn - 0.6f)), MathF.Cos(turn - 0.5f));
    }
}
