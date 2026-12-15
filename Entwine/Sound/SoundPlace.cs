using System;
using System.Numerics;

namespace Entwine.Sound;

/// <summary> Where sounds are heard from: the camera, and which way is to its right. </summary>
internal sealed record Ear(Vector3 At, Vector3 Right);

/// <summary> How a sound from one place reaches the ear: how loud on each side, and how clear (far sounds are duller). </summary>
internal readonly record struct Heard(float Left, float Right, float Clear)
{
    /// <summary> A sound right at the ear: full on both sides. </summary>
    public static readonly Heard Here = new(1f, 1f, 1f);
}

/// <summary> Sounds come from where they happen: quieter and duller the further from the camera, and more to the side they are on. </summary>
internal static class SoundPlace
{
    /// <summary> The nearest and furthest the user can set sounds to carry, in metres, and the distance to begin with. </summary>
    public const float LeastCarries = 5f, MostCarries = 60f, UsualCarries = 30f;

    /// <summary> Up to this share of how far sounds carry they are at full loudness. </summary>
    public const float FullWithin = 0.3f;

    /// <summary> How far to one side a sound goes at the most, 0 to 1: never all of it in one ear. </summary>
    public const float MostToTheSide = 0.75f;

    /// <summary> How loud a sound still is at a distance, 0 to 1. </summary>
    public static float Loudness(float distance, float carries)
    {
        carries = Math.Clamp(carries, LeastCarries, MostCarries);
        var full = carries * FullWithin;
        if (!(distance > full))
            return 1f;

        var share = Math.Clamp(1f - (distance - full) / (carries - full), 0f, 1f);
        return MathF.Pow(share, 1.3f);
    }

    /// <summary> How a sound from a place reaches the ear. Without an ear, or a place, it is heard as if right here. </summary>
    public static Heard From(Vector3? source, Ear? ear, float carries, bool sides)
    {
        if (ear == null || source is not { } at || !float.IsFinite(at.X + at.Y + at.Z))
            return Heard.Here;

        var way = at - ear.At;
        var distance = way.Length();
        var loud = Loudness(distance, carries);
        var clear = 0.45f + 0.55f * loud;
        if (!sides || distance < 0.05f)
            return new Heard(loud, loud, clear);

        var side = Math.Clamp(Vector3.Dot(way / distance, ear.Right), -1f, 1f) * MostToTheSide;
        var angle = (side + 1f) * MathF.PI * 0.25f;
        const float Even = 1.41421356f;
        return new Heard(loud * MathF.Cos(angle) * Even, loud * MathF.Sin(angle) * Even, clear);
    }
}
