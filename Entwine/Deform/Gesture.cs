using System;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> What a press of the mouse on a place comes to: a pet or a hold; and how a movement of the mouse on the screen is one along the skin. </summary>
internal static class Gesture
{
    /// <summary> Let go sooner than this many seconds after pressing, it was a pet; held longer, it is a hold. </summary>
    public const float TapWithin = 0.2f;

    /// <summary> Let go sooner than this, a click is a short pat instead of a pet: quicker than a click usually is, so it takes meaning it. </summary>
    public const float PatWithin = 0.07f;

    /// <summary> How far the mouse has to travel during a click, in pixels, for a pet to stroke that way rather than the way that part of the body is stroked by itself. </summary>
    public const float WayFrom = 4f;

    /// <summary> How far a hold pulls at the most, in metres. </summary>
    public const float PullMost = 0.25f;

    /// <summary> A press let go quickly, after <paramref name="held"/> seconds: always a pet, however far or fast the mouse went meanwhile. </summary>
    public static (ActKind Kind, float Strength, int Strokes) Quick(float held)
        => (ActKind.Tap, LinkEngine.PetMost, float.IsFinite(held) && held < PatWithin ? 1 : 0);

    /// <summary> How far the mouse has to travel during a click, in pixels, for a slap to swing that way rather than across the body as a hand swings by itself. </summary>
    public const float SwingFrom = 14f;

    /// <summary> How hard a slap is, 0 to 1, by how the user's hands go about things. </summary>
    public static float SlapOf(TouchFeel feel) => feel switch { TouchFeel.Gentle => 0.4f, TouchFeel.Firm => 1f, _ => 0.7f };

    /// <summary> A movement on the screen as one along the skin of a place: so much across, so much along (see LinkEngine.SkinFrame). </summary>
    public static Vector2 OnSkin(Vector2 middle, Vector2 acrossAt, Vector2 alongAt, float step, Vector2 moved)
    {
        if (!(step > 0f))
            return Vector2.Zero;

        var a = (acrossAt - middle) / step;
        var b = (alongAt - middle) / step;
        var det = a.X * b.Y - a.Y * b.X;
        var size = a.Length() * b.Length();
        if (!float.IsFinite(det) || MathF.Abs(det) < size * 0.05f || size < 1e-6f)
            return Vector2.Zero;

        var on = new Vector2((moved.X * b.Y - moved.Y * b.X) / det, (a.X * moved.Y - a.Y * moved.X) / det);
        return float.IsFinite(on.X + on.Y) ? on : Vector2.Zero;
    }
}
