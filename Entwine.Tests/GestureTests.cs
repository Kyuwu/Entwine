using System;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> What a press of the mouse comes to, and how a movement on the screen is one on the skin. </summary>
internal static class GestureTests
{
    private static Vector2 Screen(Vector3 world) => new(500f + world.X * 1000f, 400f - world.Y * 1000f);

    public static void Run(T t)
    {
        var click = Gesture.Quick(0.15f);
        var quick = Gesture.Quick(0.03f);
        t.Check("gesture: a press let go quickly is a pet of the usual strokes, gentle", click == (ActKind.Tap, LinkEngine.PetMost, 0) && LinkEngine.PetMost <= 0.25f);
        t.Check("gesture: one let go at once is a short pat", quick == (ActKind.Tap, LinkEngine.PetMost, 1));
        var pets = true;
        for (var held = 0f; held < Gesture.TapWithin; held += 0.005f)
            pets &= Gesture.Quick(held).Kind == ActKind.Tap && Gesture.Quick(held).Strength <= LinkEngine.PetMost;
        t.Check("gesture: every quick press is a pet, never anything rougher, nonsense too", pets && Gesture.Quick(float.NaN).Kind == ActKind.Tap && Gesture.Quick(float.NaN).Strokes == 0);

        var middle = new Vector3(0.1f, 1.2f, 0f);
        const float step = 0.05f;
        var at = Screen(middle);
        var acrossAt = Screen(middle + Vector3.UnitX * step);
        var alongAt = Screen(middle + Vector3.UnitY * step);
        var on = Gesture.OnSkin(at, acrossAt, alongAt, step, new Vector2(30f, -20f));
        t.Check($"gesture: thirty pixels right and twenty up on the screen is 3 cm across and 2 cm along the skin ({on.X * 100f:F1}, {on.Y * 100f:F1})",
            MathF.Abs(on.X - 0.03f) < 1e-5f && MathF.Abs(on.Y - 0.02f) < 1e-5f);

        var turned = Vector3.Normalize(new Vector3(1f, 0f, 1f));
        var slanted = Gesture.OnSkin(at, Screen(middle + turned * step), alongAt, step, new Vector2(30f, 0f));
        t.Check($"gesture: on skin turned half away, the same pixels are further across it ({slanted.X * 100f:F1} cm)", slanted.X > 0.04f && MathF.Abs(slanted.Y) < 1e-5f);

        var edge = Gesture.OnSkin(at, Screen(middle + Vector3.UnitZ * step), alongAt, step, new Vector2(30f, -20f));
        t.Check("gesture: skin seen edge-on gives no answer rather than a wild one", edge == Vector2.Zero);
    }
}
