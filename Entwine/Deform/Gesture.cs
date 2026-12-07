using System;
using System.Numerics;

namespace Entwine.Deform;

/// <summary>
/// What a press of the mouse on a place comes to: a pet or a hold; and how a movement of the mouse on the screen is
/// one along the skin or in the world. Pure arithmetic: no game, no window.
/// </summary>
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

    /// <summary>
    /// A press let go quickly, after <paramref name="held"/> seconds: always a pet, however far or fast the mouse went
    /// meanwhile. Let go at once (<see cref="PatWithin"/>) it is a short pat of one stroke; otherwise a pet of as many
    /// strokes as one usually has. Where the mouse went decides only which way it strokes.
    /// </summary>
    public static (ActKind Kind, float Strength, int Strokes) Quick(float held)
        => (ActKind.Tap, LinkEngine.PetMost, float.IsFinite(held) && held < PatWithin ? 1 : 0);

    /// <summary>
    /// A movement on the screen as one along the skin of a place: so much across, so much along (see
    /// LinkEngine.SkinFrame). Given where the place's middle shows on screen, and where the points one
    /// <paramref name="step"/> (metres) across and along from it show. Zero where the skin is seen edge-on and the
    /// screen says nothing about one of the two.
    /// </summary>
    public static Vector2 OnSkin(Vector2 middle, Vector2 acrossAt, Vector2 alongAt, float step, Vector2 moved)
    {
        if (!(step > 0f))
            return Vector2.Zero;

        // Pixels for a metre across, and for a metre along; the movement is some of each.
        var a = (acrossAt - middle) / step;
        var b = (alongAt - middle) / step;
        var det = a.X * b.Y - a.Y * b.X;
        var size = a.Length() * b.Length();
        if (!float.IsFinite(det) || MathF.Abs(det) < size * 0.05f || size < 1e-6f)
            return Vector2.Zero;

        var on = new Vector2((moved.X * b.Y - moved.Y * b.X) / det, (a.X * moved.Y - a.Y * moved.X) / det);
        return float.IsFinite(on.X + on.Y) ? on : Vector2.Zero;
    }

    /// <summary>
    /// A movement on the screen as the shortest movement in the world that shows as it: flat to the screen, as a
    /// thing dragged with the mouse goes. Given where a point shows on screen and where the points one
    /// <paramref name="step"/> (metres) along the world's three directions from it show. Never longer than
    /// <paramref name="most"/> metres.
    /// </summary>
    public static Vector3 InWorld(Vector2 at, Vector2 xAt, Vector2 yAt, Vector2 zAt, float step, Vector2 moved, float most = PullMost)
    {
        if (!(step > 0f))
            return Vector3.Zero;

        // Two rows of three: how far a metre along each of the world's directions goes on screen, sideways and down.
        var x = (xAt - at) / step;
        var y = (yAt - at) / step;
        var z = (zAt - at) / step;
        var (r1, r2) = (new Vector3(x.X, y.X, z.X), new Vector3(x.Y, y.Y, z.Y));

        // The shortest answer is made of those two rows: solve the two-by-two for how much of each.
        var (g11, g12, g22) = (Vector3.Dot(r1, r1), Vector3.Dot(r1, r2), Vector3.Dot(r2, r2));
        var det = g11 * g22 - g12 * g12;
        if (!float.IsFinite(det) || det < 1e-6f * g11 * g22 || det <= 0f)
            return Vector3.Zero;

        var world = r1 * ((moved.X * g22 - moved.Y * g12) / det) + r2 * ((moved.Y * g11 - moved.X * g12) / det);
        var length = world.Length();
        if (!float.IsFinite(length))
            return Vector3.Zero;

        return length > most ? world * (most / length) : world;
    }
}
