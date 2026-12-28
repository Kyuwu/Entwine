using System;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Windows;

internal sealed partial class ActInput
{
    /// <summary> How far beside a shaft's outline on screen the mouse may be and still be on it, in pixels. </summary>
    private const float ShaftCatch = 6f;

    /// <summary> Where the mouse is on a shaft as it shows: how far along from the base. </summary>
    private readonly record struct ShaftHit(float S, float Miss, float Pixels, Vector3 World, Vector2 At, Vector2 AcrossAt, Vector2 AlongAt, float Scale);

    /// <summary> Every shaft of a body under the mouse, for the probe: one beats what was found before where the mouse is closer to it. </summary>
    private void ProbeShafts(Body body, SkinMap map, Vector2 mouse, float yield, ref Hit best, ref Hit cover)
    {
        for (var node = 0; node < map.Count; node++)
        {
            var spot = map.Nodes[node].Spot;
            if (!spot.IsShaft || ShaftUnder(spot, mouse) is not { } under)
                continue;

            var score = under.Miss - under.Pixels - 4f + yield;
            if (body.Own && (!cover.Found || score < cover.Score))
                cover = new Hit { Found = true, Body = body, Spot = spot, World = under.World, Score = score };
            if (best.Found && score >= best.Score)
                continue;

            var inReach = Reach(body, spot, under.World, 1f);
            if (body.Own && !inReach)
                continue;

            inReach = inReach && (body.Own || Reach(body, spot, LinkEngine.ShaftAt(spot, MathF.Min(spot.ShaftOutside, spot.ShaftLength) * 0.5f).At, 1f));

            best = new Hit
            {
                Found = true, Body = body, Spot = spot, Twin = null, On = new Vector2(0f, under.S - spot.ShaftLength * 0.5f), World = under.World,
                At = under.At, AcrossAt = under.AcrossAt, AlongAt = under.AlongAt, Scale = under.Scale, InReach = inReach, Score = score,
            };
        }
    }

    /// <summary> The point of a shaft nearest the mouse as it shows on screen, on the part outside any socket. </summary>
    private static ShaftHit? ShaftUnder(SpotState spot, Vector2 mouse, bool anywhere = false)
    {
        var n = spot.ShaftCount;
        if (n < 2 || !spot.Found)
            return null;

        Span<Vector2> screen = stackalloc Vector2[SpotState.ShaftMost];
        for (var i = 0; i < n; i++)
        {
            if (!Shows(spot.ShaftWorld[i], out screen[i]))
                return null;
        }

        var (closest, s) = (float.MaxValue, 0f);
        for (var i = 0; i + 1 < n; i++)
        {
            var (a, b) = (screen[i], screen[i + 1]);
            var ab = b - a;
            var length = ab.LengthSquared();
            var t = length > 1e-6f ? Math.Clamp(Vector2.Dot(mouse - a, ab) / length, 0f, 1f) : 0f;
            var d = Vector2.Distance(mouse, a + ab * t);
            if (d < closest)
                (closest, s) = (d, spot.ShaftAt[i] + (spot.ShaftAt[i + 1] - spot.ShaftAt[i]) * t);
        }

        s = Math.Clamp(s, 0f, MathF.Min(spot.ShaftOutside, spot.ShaftLength));
        var here = LinkEngine.ShaftAt(spot, s);
        var side = spot.WorldOut - here.Way * Vector3.Dot(spot.WorldOut, here.Way);
        side = side.LengthSquared() > 1e-8f ? Vector3.Normalize(side) : spot.WorldOut;
        var world = here.At + side * here.Radius;
        if (!Shows(here.At, out var middle) || !Shows(world, out var at))
            return null;

        var across = Vector3.Cross(here.Way, side);
        if (!Plugin.GameGui.WorldToScreen(world + across * Small, out var acrossAt, out _) || !Plugin.GameGui.WorldToScreen(world + here.Way * Small, out var alongAt, out _))
            return null;

        // As thick as it shows from here, which is what its outline is drawn by: the side the palm goes to may face the camera, and is no measure of that.
        var scale = MathF.Max(Vector2.Distance(acrossAt, at), Vector2.Distance(alongAt, at)) / Small;
        var pixels = here.Radius * scale;
        var miss = Vector2.Distance(mouse, middle);
        if (!anywhere && miss > pixels + ShaftCatch)
            return null;

        return new ShaftHit(s, miss, pixels, world, at, acrossAt, alongAt, scale);
    }

    /// <summary> Both hands for a shaft, one behind the other: where both get to it. </summary>
    private bool TwoOnShaft(Press started, in Hit over)
    {
        if (!over.Spot.IsShaft || rightHand == null || leftHand == null || !Gets(rightHand, over.Body, over.Spot, over.World, 1f, both: true)
            || !Gets(leftHand, over.Body, over.Spot, over.World, 1f, both: true))
            return false;

        started.Hands.Add(new Doing(true, ++serial, false));
        started.Hands.Add(new Doing(false, ++serial, false));
        return true;
    }

    /// <summary> A hand held on a shaft goes along it with the mouse, as far as the part outside goes. </summary>
    private bool MoveShaftHold(Body body, Vector2 mouse)
    {
        var spot = press!.HoldSpot;
        if (ShaftUnder(spot, mouse, anywhere: true) is not { } under)
            return true;

        if (under.Miss > under.Pixels + HopFrom * 2f && press.Hands.Count == 1 && Probe(hold: true, mouse, body) is { Found: true } other
            && !ReferenceEquals(other.Spot, spot) && body.Hold.IndexOf(other.Spot) >= 0)
        {
            (press.HoldSpot, press.HoldOn, press.Pull, press.Place) = (other.Spot, other.On, Vector3.Zero, other.Spot.Setup.Name);
            (handAt, handShown) = (other.At, true);
            return true;
        }

        (press.HoldOn, press.Pull, press.Place) = (new Vector2(0f, under.S - spot.ShaftLength * 0.5f), Vector3.Zero, spot.Setup.Name);
        (handAt, handShown) = (under.At, true);
        return true;
    }
}
