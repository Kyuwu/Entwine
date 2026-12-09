using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Entwine switched off while lined up, on the real engine: the line-up ends, waits on the user's spot while the
/// user's hands and plug ease out, then eases out as after a press (PartnerTools.FrameLineUp). Nothing on
/// the user's body moves more in a frame than when the partner really stands there, and the partner's drawn body
/// glides back instead of jumping. A companion that the line-up stops asking part of the way eases back by itself.
/// </summary>
internal static unsafe partial class LineUpTests
{
    /// <summary> How the switch-off goes: the partner really stands on the spot (no line-up), the line-up stops at once, or it waits and eases out. </summary>
    private enum OffWay
    {
        Beside,
        AtOnce,
        Eased,
    }

    private static void SwitchedOff(T t)
    {
        foreach (var fps in new[] { 30f, 60f, 144f })
        {
            var beside = HandsSwitchedOff(fps, OffWay.Beside);
            var atOnce = HandsSwitchedOff(fps, OffWay.AtOnce);
            var eased = HandsSwitchedOff(fps, OffWay.Eased);
            var rootMost = RootStepMost(eased.Away, fps);
            t.Check(FormattableString.Invariant($"line-up switched off @{fps:F0} fps, holding hands with a partner whose real place is {eased.Away:F2} m off: the user's wrist moves at most {eased.Wrist * 1000f:F1} mm in a frame ({beside.Wrist * 1000f:F1} with the partner really there, {atOnce.Wrist * 1000f:F1} stopped at once), the partner's drawn root {eased.Root * 100f:F1} cm (at most {rootMost * 100f:F1}; {atOnce.Root * 100f:F1} at once), gone after {eased.Gone:F2} s"),
                eased.Held && beside.Held && eased.Wrist <= 3f * beside.Wrist + 0.002f && eased.Root <= rootMost && eased.Gone is > 0f and < LineUpState.OffHoldMost + LineUpState.EaseTime + 0.2f);

            var plugBeside = PlugSwitchedOff(fps, OffWay.Beside);
            var plugAtOnce = PlugSwitchedOff(fps, OffWay.AtOnce);
            var plugEased = PlugSwitchedOff(fps, OffWay.Eased);
            var plugRootMost = RootStepMost(plugEased.Away, fps);
            t.Check(FormattableString.Invariant($"line-up switched off @{fps:F0} fps with the plug {plugEased.Depth * 100f:F1} cm in: the plug's bones move at most {plugEased.Plug * 1000f:F1} mm in a frame ({plugBeside.Plug * 1000f:F1} with the partner really there, {plugAtOnce.Plug * 1000f:F1} stopped at once), the partner's drawn root {plugEased.Root * 100f:F1} cm (at most {plugRootMost * 100f:F1}; {plugAtOnce.Root * 100f:F1} at once)"),
                plugEased.In && plugBeside.In && plugEased.Plug <= 3f * plugBeside.Plug + 0.002f && plugEased.Root <= plugRootMost && !plugEased.Showing);
        }
    }

    /// <summary> The most a drawn root may move in a frame while the line-up eases out over a distance: the steepest part of its ease, and a millimetre. </summary>
    private static float RootStepMost(float away, float fps) => 1.6f * away / LineUpState.EaseTime / fps + 0.001f;

    /// <summary> The switch-off as PartnerTools does it in the plugin, or the other two ways, on one frame's line-up. </summary>
    private static void PlaceOnSwitchOff(World world, LineUpState state, LineUpDriver driver, OffWay way, ref float offFor, Vector3 partnerPlace, float dt)
    {
        if (way == OffWay.Beside)
            return;

        var holdOut = false;
        if (!world.Enabled)
        {
            if (way == OffWay.AtOnce)
            {
                state.Stop("Entwine is off");
            }
            else
            {
                state.EndBy("Entwine is off");
                offFor += dt;
                holdOut = offFor < LineUpState.OffHoldMost && LineUpDriver.LinksWeigh(world.Members[0]);
            }
        }

        driver.Place(state, world.Editors[0], Vector3.Zero, world.Editors[1], partnerPlace, false, false, dt, out _, holdOut);
    }

    private static (bool Held, float Wrist, float Root, float Away, float Gone) HandsSwitchedOff(float fps, OffWay way)
    {
        var dt = 1f / fps;

        // Lined up 60 cm to the user's right; the partner's real place 1.6 m off and turned. Beside: really there.
        var place = way == OffWay.Beside ? new Vector3(-0.6f, 0f, 0f) : new Vector3(-1.5f, 0f, -0.6f);
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(place, way == OffWay.Beside ? 0f : 40f);
        var world = new World { HandsEnabled = true, PlainHands = true };
        var own = world.Add(one, "Aria");
        world.Add(two, "Brio");
        var state = new LineUpState();
        var driver = new LineUpDriver();
        for (var k = 0; k < 6; k++)
            state.Nudge(LineUpAxis.Right, 1, true);
        state.Toggle();
        var offFor = 0f;
        world.BeforeStep = () => PlaceOnSwitchOff(world, state, driver, way, ref offFor, place, dt);
        world.AfterStep = driver.Bake;

        world.Run((int)(3f * fps), dt);
        var held = own.Hands.Any(h => h.Partner != null && h.Weight > 0.5f);
        var drawnAt = two.WorldNow("n_root");
        var away = LineUpMath.Across(drawnAt, place);
        Vector3 lastWrist = one.WorldNow("j_te_r"), lastRoot = drawnAt;
        float wrist = 0f, root = 0f, gone = -1f;
        world.Enabled = false;
        for (var f = 0; f < (int)(4f * fps); f++)
        {
            world.Frame(dt);
            var w = one.WorldNow("j_te_r");
            var r = two.WorldNow("n_root");
            wrist = MathF.Max(wrist, Vector3.Distance(w, lastWrist));
            root = MathF.Max(root, Vector3.Distance(r, lastRoot));
            (lastWrist, lastRoot) = (w, r);
            if (gone < 0f && way != OffWay.Beside && !state.Showing)
                gone = (f + 1) * dt;
        }

        return (held, wrist, root, away, gone);
    }

    private static (bool In, float Depth, float Plug, float Root, float Away, bool Showing) PlugSwitchedOff(float fps, OffWay way)
    {
        var dt = 1f / fps;

        // Lined up face to face 14 cm ahead; the partner's real place 1.8 m off and turned. Beside: really there.
        var place = new Vector3(1.4f, 0f, 1.1f);
        using var plugBody = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var socketBody = way == OffWay.Beside ? FakeCharacter.WithSockets(new Vector3(0f, 0.05f, 0.14f), 180f) : FakeCharacter.WithSockets(new Vector3(1.4f, 0.05f, 1.1f), 37f);
        var world = new World { Reactions = true };
        var own = world.Add(plugBody, "Aria");
        world.Add(socketBody, "Brio");
        var state = new LineUpState();
        var driver = new LineUpDriver();
        for (var k = 0; k < 4; k++)
            state.Nudge(LineUpAxis.Forward, 1, false);
        state.Nudge(LineUpAxis.Forward, 1, true);
        for (var k = 0; k < 12; k++)
            state.Nudge(LineUpAxis.Turn, 1, true);
        state.Toggle();
        var offFor = 0f;
        world.BeforeStep = () => PlaceOnSwitchOff(world, state, driver, way, ref offFor, place, dt);
        world.AfterStep = driver.Bake;

        world.Run((int)(3f * fps), dt);
        var link = LinkEngine.IntimateLinkOf(own);
        string[] bones = ["iv_ochinko_b", "iv_ochinko_c", "iv_ochinko_d", "iv_ochinko_e", "iv_ochinko_f"];
        var last = bones.Select(b => plugBody.WorldNow(b)).ToArray();
        var lastRoot = socketBody.WorldNow("n_root");
        var away = LineUpMath.Across(lastRoot, place);
        float plug = 0f, root = 0f;
        world.Enabled = false;
        for (var f = 0; f < (int)(4f * fps); f++)
        {
            world.Frame(dt);
            for (var i = 0; i < bones.Length; i++)
            {
                var w = plugBody.WorldNow(bones[i]);
                plug = MathF.Max(plug, Vector3.Distance(w, last[i]));
                last[i] = w;
            }

            var r = socketBody.WorldNow("n_root");
            root = MathF.Max(root, Vector3.Distance(r, lastRoot));
            lastRoot = r;
        }

        return (link.In, link.Depth, plug, root, away, state.Showing);
    }

    /// <summary> A companion Line up stops asking at once while it stands on the user's spot: it eases back by itself, as the line-up eases out after a press. </summary>
    private static void CompanionStopped(T t)
    {
        var from = new Vector3(1.2f, 0f, 0.9f);
        var spot = Vector3.Zero;
        foreach (var fps in new[] { 30f, 60f, 144f })
        {
            var dt = 1f / fps;

            // After a press: the line-up's own ease-out, as the companion is asked to follow it.
            var pressed = new LineUpState();
            pressed.Toggle();
            for (var f = 0; f < (int)fps; f++)
                pressed.Step(new LineUpSeen(true, Vector3.Zero, from, false), dt);
            pressed.Toggle();
            var pressWorst = 0f;
            var at = LineUpMath.CompanionStep(from, 0f, spot, MathF.PI, pressed.Weight).Position;
            while (pressed.Showing)
            {
                pressed.Step(new LineUpSeen(true, Vector3.Zero, from, false), dt);
                var next = LineUpMath.CompanionStep(from, 0f, spot, MathF.PI, pressed.Weight).Position;
                pressWorst = MathF.Max(pressWorst, Vector3.Distance(next, at));
                at = next;
            }

            // Stopped at once from all the way there: by itself, frame by frame.
            var weight = 1f;
            var worst = 0f;
            var frames = 0;
            at = spot;
            while (weight > 0f && frames < 1000)
            {
                weight = LineUpMath.CompanionBack(weight, dt);
                var next = LineUpMath.CompanionStep(from, 0f, spot, MathF.PI, weight).Position;
                worst = MathF.Max(worst, Vector3.Distance(next, at));
                at = next;
                frames++;
            }

            t.Check(FormattableString.Invariant($"line-up @{fps:F0} fps: a companion no longer asked from its spot eases back by itself in {frames * dt:F2} s, at most {worst * 100f:F1} cm a frame (a press's ease-out: {pressWorst * 100f:F1} cm; stopped at once it jumped {Vector3.Distance(from, spot) * 100f:F0} cm)"),
                worst <= pressWorst * 1.05f + 0.001f && frames * dt <= LineUpState.EaseTime + 2f * dt && at == from);
        }

        t.Check("line-up: a companion with nothing left to ease is simply back", LineUpMath.CompanionBack(0f, 0.016f) == 0f && LineUpMath.CompanionBack(float.NaN, 0.016f) == 0f
                                                                               && MathF.Abs(LineUpMath.CompanionBack(0.5f, 0f) - 0.5f) < 1e-4f);
    }
}
