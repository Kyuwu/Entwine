using System;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// What a press of the mouse comes to, and how a movement on the screen is one on the skin or in the world. A made-up
/// camera looks along -Z at 1000 pixels a metre, with the screen's Y going down as it does.
/// </summary>
internal static class GestureTests
{
    private static Vector2 Screen(Vector3 world) => new(500f + world.X * 1000f, 400f - world.Y * 1000f);

    public static void Run(T t)
    {
        // A click, a small flick, a big one.
        var still = Gesture.Flick(new Vector2(2f, 1f), 30f);
        var small = Gesture.Flick(new Vector2(14f, 0f), 30f);
        var big = Gesture.Flick(new Vector2(0f, 90f), 30f);
        t.Check("gesture: a press let go where it began is a tap", still.Kind == ActKind.Tap && still.Strength <= 0.25f);
        t.Check($"gesture: a flick is a slap, harder the further the mouse went ({small.Strength:F2}, then {big.Strength:F2})",
            small.Kind == ActKind.Slap && big.Kind == ActKind.Slap && small.Strength >= Gesture.LeastSlap && big.Strength > small.Strength + 0.3f && big.Strength <= 1f);

        // The same flick of the wrist is the same slap from near and from far: it is measured in sizes of the place.
        var near = Gesture.Flick(new Vector2(60f, 0f), 40f);
        var far = Gesture.Flick(new Vector2(15f, 0f), 10f);
        t.Near("gesture: the same flick across a place is the same slap whether the camera is near or far", near.Strength, far.Strength, 1e-5f);
        t.Check("gesture: nonsense is a tap, not a slap", Gesture.Flick(new Vector2(float.NaN, 0f), 30f).Kind == ActKind.Tap && Gesture.Flick(new Vector2(float.PositiveInfinity, 0f), 0f).Strength <= 1f);

        // A place whose skin faces the camera: across is the world's X, along its Y.
        var middle = new Vector3(0.1f, 1.2f, 0f);
        const float step = 0.05f;
        var at = Screen(middle);
        var acrossAt = Screen(middle + Vector3.UnitX * step);
        var alongAt = Screen(middle + Vector3.UnitY * step);
        var on = Gesture.OnSkin(at, acrossAt, alongAt, step, new Vector2(30f, -20f));
        t.Check($"gesture: thirty pixels right and twenty up on the screen is 3 cm across and 2 cm along the skin ({on.X * 100f:F1}, {on.Y * 100f:F1})",
            MathF.Abs(on.X - 0.03f) < 1e-5f && MathF.Abs(on.Y - 0.02f) < 1e-5f);

        // Skin turned half away shows narrower: the same pixels are further along it.
        var turned = Vector3.Normalize(new Vector3(1f, 0f, 1f));
        var slanted = Gesture.OnSkin(at, Screen(middle + turned * step), alongAt, step, new Vector2(30f, 0f));
        t.Check($"gesture: on skin turned half away, the same pixels are further across it ({slanted.X * 100f:F1} cm)", slanted.X > 0.04f && MathF.Abs(slanted.Y) < 1e-5f);

        // Seen edge-on, the screen says nothing about across: nothing is made up.
        var edge = Gesture.OnSkin(at, Screen(middle + Vector3.UnitZ * step), alongAt, step, new Vector2(30f, -20f));
        t.Check("gesture: skin seen edge-on gives no answer rather than a wild one", edge == Vector2.Zero);

        // A drag in the world: flat to the screen, as far as the mouse went.
        var world = Gesture.InWorld(at, Screen(middle + Vector3.UnitX * step), Screen(middle + Vector3.UnitY * step), Screen(middle + Vector3.UnitZ * step), step, new Vector2(40f, -60f));
        t.Check($"gesture: a drag is a pull in the world flat to the screen ({world.X * 100f:F1}, {world.Y * 100f:F1}, {world.Z * 100f:F1} cm)",
            MathF.Abs(world.X - 0.04f) < 1e-5f && MathF.Abs(world.Y - 0.06f) < 1e-5f && MathF.Abs(world.Z) < 1e-6f);

        // The same from a camera that looks down at a slant: still what shows as that movement, and never toward or away.
        static Vector2 Slanted(Vector3 w) => new(500f + (w.X * 0.8f + w.Z * 0.6f) * 800f, 400f - (w.Y * 0.9f - w.Z * 0.3f + w.X * 0.1f) * 800f);
        var sAt = Slanted(middle);
        var moved = new Vector2(25f, 35f);
        var pulled = Gesture.InWorld(sAt, Slanted(middle + Vector3.UnitX * step), Slanted(middle + Vector3.UnitY * step), Slanted(middle + Vector3.UnitZ * step), step, moved);
        var shows = Slanted(middle + pulled) - sAt;
        t.Check($"gesture: from any camera, the pull shows on screen as the drag that made it ({shows.X:F1}, {shows.Y:F1} pixels)", Vector2.Distance(shows, moved) < 0.01f);

        var long_ = Gesture.InWorld(at, Screen(middle + Vector3.UnitX * step), Screen(middle + Vector3.UnitY * step), Screen(middle + Vector3.UnitZ * step), step, new Vector2(5000f, 0f));
        t.Near("gesture: a pull is never longer than a body gives room for", long_.Length(), Gesture.PullMost, 1e-5f);
        t.Check("gesture: a camera that shows nothing gives no pull", Gesture.InWorld(at, at, at, at, step, new Vector2(10f, 10f)) == Vector3.Zero);
    }
}
