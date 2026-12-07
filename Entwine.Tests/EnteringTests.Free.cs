using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Asked for in the game: a plug that is in no socket was stiff as a spear, and went straight through a body it was
/// pushed against. Now it folds up along the body for as long as it is there, springs back after without a jolt,
/// lags a little behind its own body's moves, and a plug in a socket does just as it did.
/// </summary>
internal static partial class EnteringTests
{
    private static readonly string[] ChainBones = ["iv_ochinko_b", "iv_ochinko_c", "iv_ochinko_d", "iv_ochinko_e", "iv_ochinko_f"];

    private static void RunFree(T t)
    {
        FoldsAlongABack(t);
        FoldsOffItsOwnThigh(t);
        LagsBehindItsBody(t);
        InASocketAsBefore(t);
    }

    /// <summary> Where to put a body that stands with its back to the plug, a little lower, so its back is a given distance in front of the plug's base at the plug's height. </summary>
    private static Vector3 BackAt(float distance) => new(0f, -0.2f, 0.05f + distance + 0.11f);

    /// <summary> The plug's points in the world, base to the end of its last bone, and its tip a last piece further on, the way its last bone points. </summary>
    private static Vector3[] Chain(FakeCharacter plugBody)
    {
        var points = new[] { "iv_ochinko_a" }.Concat(ChainBones).Select(b => plugBody.WorldNow(b)).ToList();
        var last = plugBody.Now("iv_ochinko_f");
        var rest = plugBody.Rest("iv_ochinko_f");
        var restWay = rest.Pos - plugBody.Rest("iv_ochinko_e").Pos;
        var way = Vector3.Transform(restWay, Quaternion.Normalize(last.Rot * Quaternion.Conjugate(rest.Rot)));
        points.Add(plugBody.World(last.Pos + way));
        return points.ToArray();
    }

    /// <summary> How far inside a body's trunk the plug's line goes at the most, in metres: its trunk is a stick round its spine, 11 cm thick. </summary>
    private static float Inside(FakeCharacter body, Vector3[] points, float thickness = 0f)
    {
        var a = body.WorldNow("j_kosi");
        var b = body.WorldNow("j_sebo_c");
        var worst = 0f;
        foreach (var p in points)
        {
            var line = b - a;
            var u = Math.Clamp(Vector3.Dot(p - a, line) / line.LengthSquared(), 0f, 1f);
            worst = MathF.Max(worst, 0.11f + thickness - Vector3.Distance(p, a + line * u));
        }

        return worst;
    }

    private static void FoldsAlongABack(T t)
    {
        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = Body(BackAt(0.60f), 0f);
        var (world, a, _) = Scene(plugBody, body, setup => setup.Sockets = []);
        world.Run(30);
        t.Check("free: nothing near, the plug is as the animation has it", plugBody.PoseIsUntouched(out _) && !a.Plugs[0].FreeShown);

        // The other body steps back against the plug, until its back is 7 cm in front of the plug's base: the
        // plug's last 8 cm or so would be inside it.
        var steps = new Steps(plugBody, ChainBones.Select(b => (b, 0)).ToArray());
        Glide(world, body, BackAt, 0.60f, 0.07f, 1.2f, steps.Sample);
        for (var k = 0; k < 60; k++)
        {
            world.Frame();
            steps.Sample();
        }

        var points = Chain(plugBody);
        var animated = new[] { "iv_ochinko_a" }.Concat(ChainBones).Select(n => SceneKit.Animated(plugBody, n)).ToArray();
        var inside = Inside(body, points, 0.015f);
        var wouldBe = Inside(body, animated.Append(animated[^1] + (animated[^1] - animated[^2])).ToArray());
        var bent = DeformMath.AngleDegrees(points[^1] - points[^2], Vector3.UnitZ);
        t.Check($"free: pushed against a back, it does not go in (its skin at most {inside * 1000f:F1} mm inside, where the animation has it {wouldBe * 100f:F1} cm in)",
            wouldBe > 0.05f && inside < 0.004f);
        t.Check($"free: it folds up along the back instead (its tip turned {bent:F0} degrees, lying {(-Inside(body, [points[^1]], 0.015f)) * 1000f:F1} mm off the skin), and the log says so",
            bent > 25f && -Inside(body, [points[^1]], 0.015f) < 0.01f && world.Notes.Count(n => n.Contains("comes up against a body", StringComparison.Ordinal)) == 1);
        // The back comes at up to 11 mm a frame: the plug goes no faster than that, and its pace changes by no more
        // than the back's own as it is first met.
        t.Check($"free: never a jolt on the way: at most {steps.Most * 1000f:F1} mm a frame ({steps.Where}), its pace changing by {steps.MostKick * 1000f:F1} mm ({steps.KickWhere})",
            steps.Most < 0.013f && steps.MostKick < 0.011f);

        // The body stays: so does the fold, still.
        var still = new Steps(plugBody, ChainBones.Select(b => (b, 0)).ToArray());
        for (var k = 0; k < 120; k++)
        {
            world.Frame();
            still.Sample();
        }

        t.Check($"free: while the body stays, the fold stays, still (at most {still.Most * 1000f:F2} mm a frame, {Inside(body, Chain(plugBody), 0.015f) * 1000f:F1} mm in)",
            still.Most < 0.0005f && Inside(body, Chain(plugBody), 0.015f) < 0.004f && a.Plugs[0].Touching);

        // The body steps away: the plug springs back, with a little give and no jolt, and is as the animation has it.
        var back = new Steps(plugBody, ChainBones.Select(b => (b, 0)).ToArray());
        Glide(world, body, BackAt, 0.07f, 0.60f, 0.5f, back.Sample);
        for (var k = 0; k < 90; k++)
        {
            world.Frame();
            back.Sample();
        }

        t.Check($"free: the body gone, it springs back (at most {back.Most * 1000f:F1} mm a frame, its pace changing by {back.MostKick * 1000f:F1} mm), and is as the animation has it, the log saying it is free",
            back.Most < 0.015f && back.MostKick < 0.008f && plugBody.PoseIsUntouched(out _) && world.Notes.Any(n => n.Contains("is free again", StringComparison.Ordinal)));

        // Without adult content nothing of it happens.
        using var plugBody2 = PlugBody(Vector3.Zero, 0f);
        using var body2 = Body(BackAt(0.07f), 0f);
        var (world2, _, _) = Scene(plugBody2, body2, setup => setup.Sockets = []);
        world2.Engine.AllowAdult = false;
        var untouched = true;
        for (var k = 0; k < 60; k++)
        {
            world2.Frame();
            untouched &= plugBody2.PoseIsUntouched(out _);
        }

        t.Check("free: with adult content off, the plug is left as the animation has it", untouched);
    }

    private static void FoldsOffItsOwnThigh(T t)
    {
        using var plugBody = PlugBody(Vector3.Zero, 0f);
        foreach (var bone in ChainBones)
        {
            // The animation has it hang down and to its left, into its own left thigh.
            var i = Array.IndexOf(ChainBones, bone) + 1;
            plugBody.Rest(bone).Pos = new Vector3(0f, 0.85f, 0.05f) + Vector3.Normalize(new Vector3(0.5f, -1f, -0.33f)) * (0.025f * i);
        }

        plugBody.ResetPose();
        var world = new World { Reactions = true };
        var a = world.Add(plugBody, "Aria");
        world.Run(60);
        var thigh = (Top: plugBody.WorldNow("j_asi_a_l"), Knee: plugBody.WorldNow("j_asi_b_l"));
        float InThigh(Vector3[] points)
        {
            var worst = -1f;
            foreach (var p in points.Skip(2))
            {
                var line = thigh.Knee - thigh.Top;
                var u = Math.Clamp(Vector3.Dot(p - thigh.Top, line) / line.LengthSquared(), 0f, 1f);
                var radius = 0.075f * 0.85f * (1f + (0.7f - 1f) * u);
                worst = MathF.Max(worst, radius - Vector3.Distance(p, thigh.Top + line * u));
            }

            return worst;
        }

        var animated = new[] { "iv_ochinko_a" }.Concat(ChainBones).Select(n => SceneKit.Animated(plugBody, n)).ToArray();
        var shown = Chain(plugBody);
        t.Check($"own thigh: hanging into its own thigh in the animation ({InThigh(animated) * 100f:F1} cm in), it lies on it instead ({InThigh(shown) * 1000f:F1} mm)",
            InThigh(animated) > 0.01f && InThigh(shown) < 0.002f && a.Plugs[0].FreeShown);
    }

    private static void LagsBehindItsBody(T t)
    {
        (float Lag, bool Settled) TurnWith(float softness)
        {
            using var plugBody = PlugBody(Vector3.Zero, 0f);
            var world = new World { Reactions = true };
            var a = world.Add(plugBody, "Aria");
            a.Setup.Plugs![0].Softness = softness;
            world.Run(30);
            var most = 0f;

            // The body turns quickly, 90 degrees in a third of a second, and stops.
            for (var k = 1; k <= 20; k++)
            {
                plugBody.Place(Vector3.Zero, 90f * DeformMath.SmoothStep(0f, 1f, k / 20f), 1f);
                world.Frame();
                most = MathF.Max(most, Vector3.Distance(plugBody.WorldNow("iv_ochinko_f"), SceneKit.Animated(plugBody, "iv_ochinko_f")));
            }

            world.Run(90);
            return (most, plugBody.PoseIsUntouched(out _));
        }

        var stiff = TurnWith(0f);
        var usual = TurnWith(0.25f);
        var soft = TurnWith(1f);
        t.Check($"life: a plug lags a little behind its body as it turns, the more the softer it is set ({stiff.Lag * 1000f:F1}, {usual.Lag * 1000f:F1}, {soft.Lag * 1000f:F1} mm), and settles where the animation has it",
            stiff.Lag < usual.Lag && usual.Lag < soft.Lag && usual.Lag > 0.001f && soft.Lag < 0.1f && stiff.Settled && usual.Settled && soft.Settled);
    }

    private static void InASocketAsBefore(T t)
    {
        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = Body(At(0.06f), 180f);
        var (world, a, _) = Scene(plugBody, body);
        world.Run(150);
        var plug = a.Plugs[0];
        var exact = true;
        for (var i = 0; i < plug.Count; i++)
            exact &= Vector3.Distance(plugBody.Now(new[] { "iv_ochinko_a" }.Concat(ChainBones).ElementAt(i)).Pos, plug.Solver.Bones[i].Pos) < 1e-5f;

        t.Check($"in a socket: all the way in, the plug is just where its socket has it, nothing of the free plug on top ({plug.Weight:F2}, {(plug.FreeShown ? "free shown" : "free not shown")})",
            plug.Weight == 1f && !plug.FreeShown && exact && !plug.Touching);
    }
}


