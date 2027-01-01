using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> Going over to a picked socket of the same body by a glide at the far end of a stroke, and breaking into it, on the made-up skeletons. </summary>
internal static partial class EnteringTests
{
    public static void RunSwap(T t)
    {
        foreach (var fps in new[] { 30f, 60f, 144f })
        {
            foreach (var pickAt in new[] { 0f, 0.3f, 0.6f })
                SwapAtFarEnd(t, fps, pickAt);
        }

        SwapWithoutStroke(t);
        SwapSlowStroke(t);
        SwapTurnsBack(t);
        SwapIntoWeaker(t);
        SwapOfOtherDepth(t);
        SwapThereAndBackAndThere(t);
        SwapOutWhileTight(t);
        SwapThenNotAllowed(t);
        MouthAgainWhilePicked(t);
        BreaksIn(t);
    }

    /// <summary> For "pickprobe": the glide with Brio going up out of reach of the anus on the way, frame by frame. </summary>
    internal static void ProbeSwapAway(float fps, float rise, float riseFor)
    {
        var dt = 1f / fps;
        var (world, a, b, plugBody, body) = BentScene(fps);
        using var ownedPlug = plugBody;
        using var ownedBody = body;
        var plug = a.Plugs[0];
        (a.Pick, a.PickIn) = (SocketPick.Anus, b);
        var (time, began) = (0f, float.NaN);
        var steps = new Steps(plugBody, PlugBones.Skip(1).Select(n => (n, 0)).ToArray());
        steps.Sample();
        while (time < 5f)
        {
            if (float.IsNaN(began) && plug.SwapFrom != null)
                began = time;
            var up = float.IsNaN(began) ? 0f : time - began < riseFor ? DeformMath.SmoothStep(0f, 1f, (time - began) / riseFor) : time - began < riseFor + 2f ? 1f
                : 1f - DeformMath.SmoothStep(0f, 1f, (time - began - riseFor - 2f) / 0.5f);
            body.Place(BehindAt(0.04f) + new Vector3(0f, rise * up, 0f), 0f, 1f);
            world.Frame(dt);
            time += dt;
            var was = steps.MostKick;
            steps.Sample();
            if ((int)(time * fps) % Math.Max(1, (int)(fps / 15f)) == 0 || steps.MostKick > was)
                Console.WriteLine($"   {time:F3}s up {rise * up * 100f:F1} cm: {plug.Target?.Setup.Name,-7} w {plug.Weight:F3} from {plug.SwapFrom?.Setup.Name ?? "-",-6} share {plug.SwapShare:F2} held {plug.PickHeld} "
                                  + $"near {plug.Nearest?.Setup.Name} engage {plug.Solver.Engage:F2} kick {steps.MostKick / (dt * dt):F1}");
        }

        foreach (var note in world.Notes.Where(n => n.Contains("glides", StringComparison.Ordinal) || n.Contains("->", StringComparison.Ordinal) || n.Contains("let go", StringComparison.Ordinal)))
            Console.WriteLine($"   note: {note}");
    }

    /// <summary> How far back Aria's hips are in her strokes, so long into them at this pace: 0 deepest in, 1 furthest out. </summary>
    private static float Back(float hertz, float time) => 0.5f * (1f - MathF.Cos(2f * MathF.PI * hertz * time));

    /// <summary> What one pick in a stroking scene came to: when and where in the stroke (1 furthest out) the glide began, and how long it took; then how smooth it was, in metres and
    /// shares of an opening a second, against the strokes alone, and where it ended. </summary>
    private sealed record SwapRun(bool InVagina, float Waited, float Back, bool GoingOut, float GlideFor, int Changes, float Least, float Most, float Kick, float StrokeMost, float StrokeKick,
        float OpenPace, bool InAnus, string Notes, float Began = 0f);

    /// <summary> Aria's plug in Brio's vagina, her hips stroking; the anus picked at this point of a stroke (0 deepest in, 0.5 furthest out). </summary>
    private static SwapRun Stroking(float fps, float hertz, float stroke, float pickAt, float settle = 4f)
    {
        var dt = 1f / fps;
        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = Bent(Body(BehindAt(0.04f), 0f), 80f);
        var (world, a, b) = Scene(plugBody, body);
        var time = 0f;
        void Thrust()
        {
            time += dt;
            plugBody.Place(new Vector3(0f, 0f, -stroke * Back(hertz, time)), 0f, 1f);
            world.Frame(dt);
        }

        for (var k = 0; k < (int)(settle * fps); k++)
            Thrust();
        var plug = a.Plugs[0];
        var (vagina, anus) = (b.Sockets[0], b.Sockets[1]);
        var inVagina = ReferenceEquals(plug.Target, vagina) && plug.Weight > 0.95f;

        // The strokes alone, for how fast they go and how suddenly they turn.
        var alone = new Steps(plugBody, PlugBones.Skip(1).Select(n => (n, 0)).ToArray());
        for (var k = 0; k < (int)(2f * fps); k++)
        {
            Thrust();
            alone.Sample();
        }

        // On to that point of a stroke: the first frame at or just past it.
        while (!((time * hertz) % 1f >= pickAt && (time * hertz) % 1f < pickAt + 1.5f * dt * hertz))
            Thrust();

        (a.Pick, a.PickIn) = (SocketPick.Anus, b);
        var steps = new Steps(plugBody, PlugBones.Skip(1).Select(n => (n, 0)).ToArray());
        steps.Sample();
        var (picked, began, ended, back, goingOut) = (time, float.NaN, float.NaN, float.NaN, false);
        var (changes, last, least, openPace) = (0, plug.Target, plug.Weight, 0f);
        var (wasVagina, wasAnus) = (vagina.Enter.Open, anus.Enter.Open);
        while (time - picked < 6f)
        {
            Thrust();
            steps.Sample();
            least = MathF.Min(least, plug.Weight);
            openPace = MathF.Max(openPace, MathF.Max(MathF.Abs(vagina.Enter.Open - wasVagina), MathF.Abs(anus.Enter.Open - wasAnus)) / dt);
            (wasVagina, wasAnus) = (vagina.Enter.Open, anus.Enter.Open);
            if (!ReferenceEquals(plug.Target, last))
                (changes, last) = (changes + 1, plug.Target);
            if (float.IsNaN(began) && plug.SwapFrom != null)
                (began, back, goingOut) = (time - dt, Back(hertz, time - dt), MathF.Sin(2f * MathF.PI * hertz * (time - dt)) > 0f);
            if (!float.IsNaN(began) && float.IsNaN(ended) && plug.SwapFrom == null)
                ended = time;
        }

        var notes = string.Join(" | ", world.Notes.Where(n => n.Contains("glides", StringComparison.Ordinal) || n.Contains("out and in", StringComparison.Ordinal)));
        return new SwapRun(inVagina, began - picked, back, goingOut, ended - began, changes, least, steps.Most / dt, steps.MostKick / (dt * dt), alone.Most / dt, alone.MostKick / (dt * dt),
            openPace, ReferenceEquals(plug.Target, anus) && plug.Weight > 0.95f, notes, began);
    }

    /// <summary> Picked at any point of a stroke, the plug waits for the far end of one and glides over there: it never lets go, nothing of it jumps, and the openings ease. </summary>
    private static void SwapAtFarEnd(T t, float fps, float pickAt)
    {
        const float hertz = 0.8f, stroke = 0.04f;
        var run = Stroking(fps, hertz, stroke, pickAt);
        var at = $"glide at {fps:F0} fps, picked {(pickAt < 0.1f ? "deepest in" : pickAt < 0.45f ? "on the way out" : "on the way in")}";
        // The glide begins on the way out near the far end and lasts about a third of a stroke: halfway through it the hips are about as far out as they get.
        var middle = Back(hertz, run.Began + 0.5f * run.GlideFor);
        t.Check($"{at}: it waits {run.Waited:F2} s for the far end of a stroke ({1f / hertz:F2} s a stroke) and glides there: it begins {run.Back * 100f:F0} % of the way out, {(run.GoingOut ? "going out" : "turning in")}, "
                + $"and is halfway over {middle * 100f:F0} % of the way out ({run.Notes})",
            run.InVagina && run.Waited >= 0f && run.Waited <= 1f / hertz + 0.1f && run.Back >= 0.5f && middle >= 0.85f);
        t.Check($"{at}: over in {run.GlideFor:F2} s, into the anus with one change of socket ({run.Changes}), its strength never under {run.Least * 100f:F1} %",
            run.InAnus && run.Changes == 1 && run.Least > 0.95f && run.GlideFor >= LinkEngine.SwapQuickest - 1f / fps && run.GlideFor <= LinkEngine.SwapLongest + 2f / fps);
        t.Check($"{at}: nothing jumps: a bone goes at most {run.Most:F2} m/s (the strokes alone {run.StrokeMost:F2}), its pace changes by at most {run.Kick:F1} m/s each second (alone {run.StrokeKick:F1}), "
                + $"an opening changes by at most {run.OpenPace:F2} of its full opening a second",
            run.Most < 0.45f && run.Kick < 6f && run.OpenPace < 4f);
    }

    /// <summary> Where nothing strokes, it glides over after a moment, slowly; a very slow stroke is not waited for longer than <see cref="LinkEngine.SwapWaitMost"/>. </summary>
    private static void SwapWithoutStroke(T t)
    {
        foreach (var fps in new[] { 30f, 144f })
        {
            var dt = 1f / fps;
            var (world, a, b, plugBody, body) = BentScene(fps);
            using var ownedPlug = plugBody;
            using var ownedBody = body;
            var plug = a.Plugs[0];
            (a.Pick, a.PickIn) = (SocketPick.Anus, b);
            var steps = new Steps(plugBody, PlugBones.Skip(1).Select(n => (n, 0)).ToArray());
            steps.Sample();
            var (began, ended, time) = (float.NaN, float.NaN, 0f);
            while (time < 3f)
            {
                world.Frame(dt);
                time += dt;
                steps.Sample();
                if (float.IsNaN(began) && plug.SwapFrom != null)
                    began = time - dt;
                if (!float.IsNaN(began) && float.IsNaN(ended) && plug.SwapFrom == null)
                    ended = time;
            }

            var said = world.Notes.Any(n => n.Contains("where nothing strokes", StringComparison.Ordinal));
            t.Check($"glide at {fps:F0} fps with nothing stroking: it begins {began:F2} s after the pick and takes {ended - began:F2} s, as the log says ({said}); nothing jumps: "
                    + $"at most {steps.Most / dt:F2} m/s, its pace changing by at most {steps.MostKick / (dt * dt):F1} m/s each second",
                began >= LinkEngine.SwapStill - 2f * dt && began <= LinkEngine.SwapStill + 2f * dt && ended - began >= LinkEngine.SwapStillFor - dt && ended - began <= LinkEngine.SwapLongest + 2f * dt
                && said && ReferenceEquals(plug.Target, b.Sockets[1]) && steps.Most / dt < 0.45f && steps.MostKick / (dt * dt) < 6f);
        }
    }

    /// <summary> A stroke so slow that its far end is further off than <see cref="LinkEngine.SwapWaitMost"/>: it goes over in time all the same. </summary>
    private static void SwapSlowStroke(T t)
    {
        const float hertz = 0.1f;
        var run = Stroking(60f, hertz, 0.03f, 0.02f, settle: 12f);
        t.Check($"glide in strokes of {1f / hertz:F0} s each, picked deepest in: it waits {run.Waited:F2} s, no longer than {LinkEngine.SwapWaitMost:F1} s, and is over in {run.GlideFor:F2} s, into the anus",
            run.InVagina && run.Waited <= LinkEngine.SwapWaitMost + 0.05f && run.InAnus && run.Changes == 1 && run.Least > 0.95f && run.Kick < 6f);
    }

    /// <summary> Halfway over, the vagina is picked again: the glide turns back where it is, without a jump, and ends in the vagina. </summary>
    private static void SwapTurnsBack(T t)
    {
        foreach (var fps in new[] { 30f, 144f })
        {
            var dt = 1f / fps;
            var (world, a, b, plugBody, body) = BentScene(fps);
            using var ownedPlug = plugBody;
            using var ownedBody = body;
            var plug = a.Plugs[0];
            var (vagina, anus) = (b.Sockets[0], b.Sockets[1]);
            (a.Pick, a.PickIn) = (SocketPick.Anus, b);
            var steps = new Steps(plugBody, PlugBones.Skip(1).Select(n => (n, 0)).ToArray());
            steps.Sample();
            var (changes, last, least, time, share) = (0, plug.Target, plug.Weight, 0f, float.NaN);
            while (time < 3f)
            {
                if (float.IsNaN(share) && plug.SwapFrom != null && plug.SwapShare >= 0.5f)
                    (share, a.Pick) = (plug.SwapShare, SocketPick.Vagina);
                world.Frame(dt);
                time += dt;
                steps.Sample();
                least = MathF.Min(least, plug.Weight);
                if (!ReferenceEquals(plug.Target, last))
                    (changes, last) = (changes + 1, plug.Target);
            }

            t.Check($"glide at {fps:F0} fps: the vagina picked again {share * 100f:F0} % of the way over, it glides back and is in the vagina ({plug.Target?.Setup.Name}, {changes} changes), its strength never under "
                    + $"{least * 100f:F1} %; nothing jumps: at most {steps.Most / dt:F2} m/s, its pace changing by at most {steps.MostKick / (dt * dt):F1} m/s each second ({steps.KickWhere})",
                ReferenceEquals(plug.Target, vagina) && plug.SwapFrom == null && !plug.Changing && changes == 2 && least > 0.98f && steps.Most / dt < 0.45f && steps.MostKick / (dt * dt) < 6f
                && vagina.Enter.Open > 0.6f && !ReferenceEquals(plug.BreakIn, anus));
        }
    }

    /// <summary> The picked anus holds the plug clearly less strongly than the vagina, all the time: the glide turns back once at the most, and the next one goes over. </summary>
    private static void SwapIntoWeaker(T t)
    {
        foreach (var fps in new[] { 30f, 144f })
        {
            var dt = 1f / fps;
            using var plugBody = PlugBody(Vector3.Zero, 0f);
            using var body = Bent(Body(BehindAt(0.02f) + new Vector3(0f, 0.02f, 0f), 0f), 100f);
            var (world, a, b) = Scene(plugBody, body);
            world.Frame(dt);
            var (plug, vagina, anus) = (a.Plugs[0], b.Sockets[0], b.Sockets[1]);
            (a.Pick, a.PickIn) = (SocketPick.Vagina, b);
            world.Run((int)(3f * fps), dt);
            var (began, strong) = (ReferenceEquals(plug.Target, vagina), plug.Weight);
            a.Pick = SocketPick.Anus;
            var steps = new Steps(plugBody, PlugBones.Skip(1).Select(n => (n, 0)).ToArray());
            steps.Sample();
            for (var k = 0; k < (int)(8f * fps); k++)
            {
                world.Frame(dt);
                steps.Sample();
            }

            var glides = world.Notes.Count(n => n.Contains("glides", StringComparison.Ordinal));
            t.Check($"glide at {fps:F0} fps into an anus that holds the plug less ({plug.Weight:F2} against {strong:F2}): it turns back once at the most ({glides} glides in 8 s) and is in the anus "
                    + $"({plug.Target?.Setup.Name}, gliding out of {plug.SwapFrom?.Setup.Name ?? "none"}); nothing jumps: its pace changes by at most {steps.MostKick / (dt * dt):F1} m/s each second",
                began && strong > 0.95f && plug.Weight is > 0.5f and < 0.8f && glides <= 2 && ReferenceEquals(plug.Target, anus) && plug.SwapFrom == null && steps.MostKick / (dt * dt) < 6f);
        }
    }

    /// <summary> Nothing strokes, and the plug is deeper in the one socket than in the other: gliding over is no stroke, so the next pick goes over as soon as the first. </summary>
    private static void SwapOfOtherDepth(T t)
    {
        foreach (var fps in new[] { 30f, 144f })
        {
            var dt = 1f / fps;
            using var plugBody = PlugBody(Vector3.Zero, 0f);
            using var body = Bent(Body(BehindAt(0.04f), 0f), 60f);
            var (world, a, b) = Scene(plugBody, body);
            world.Frame(dt);
            var (plug, vagina, anus) = (a.Plugs[0], b.Sockets[0], b.Sockets[1]);
            foreach (var (pick, from, to) in new[] { (SocketPick.Vagina, anus, vagina), (SocketPick.Anus, vagina, anus) })
            {
                (a.Pick, a.PickIn) = (pick == SocketPick.Anus ? SocketPick.Vagina : SocketPick.Anus, b);
                world.Run((int)(6f * fps), dt);
                var (ready, was) = (ReferenceEquals(plug.Target, from) && plug.SwapFrom == null, plug.Solver.Depth);
                a.Pick = pick;
                for (var k = 0; k < (int)(2f * fps) && plug.SwapFrom == null; k++)
                    world.Frame(dt);
                var (deeper, fast) = (plug.Solver.Depth - was, plug.StrokeFast);
                for (var k = 0; k < (int)(2f * fps) && plug.SwapFrom != null; k++)
                {
                    world.Frame(dt);
                    fast = MathF.Max(fast, plug.StrokeFast);
                }

                var over = ReferenceEquals(plug.Target, to) && plug.SwapFrom == null;
                a.Pick = pick == SocketPick.Anus ? SocketPick.Vagina : SocketPick.Anus;
                var waited = 0f;
                for (; waited < 4f && plug.SwapFrom == null; waited += dt)
                    world.Frame(dt);
                t.Check($"glide at {fps:F0} fps into the {to.Setup.Name}, {deeper * 100f:F1} cm deeper there: no stroke comes of it (at most {fast:F3} m/s), and picked back at once it glides after {waited:F2} s",
                    ready && over && MathF.Abs(deeper) > 0.005f && fast < 0.05f && waited <= LinkEngine.SwapStill + 2f * dt);
            }
        }
    }

    /// <summary> The anus picked, then the vagina, then the anus again, all in one glide: it still breaks in there, and the plug's thickness never jumps where the glide turns. </summary>
    private static void SwapThereAndBackAndThere(T t)
    {
        foreach (var fps in new[] { 30f, 144f })
        {
            var dt = 1f / fps;
            var (world, a, b, plugBody, body) = BentScene(fps);
            using var ownedPlug = plugBody;
            using var ownedBody = body;
            var (plug, anus) = (a.Plugs[0], b.Sockets[1]);
            (a.Pick, a.PickIn) = (SocketPick.Anus, b);
            var thick = Enumerable.Repeat(1f, plug.Count).ToArray();
            var (time, turns, jump, at, tight) = (0f, 0, 0f, 0f, float.NaN);
            var broke = false;
            while (time < 5f)
            {
                // Turned back well on its way over, and there again a moment later.
                if (turns == 0 && plug.SwapFrom != null && LinkEngine.Glided(plug) >= 0.6f)
                    (turns, a.Pick) = (1, SocketPick.Vagina);
                else if (turns == 1 && ReferenceEquals(plug.SwapFrom, anus) && plug.SwapShare >= 0.3f)
                    (turns, a.Pick) = (2, SocketPick.Anus);
                world.Frame(dt);
                time += dt;
                if (Thinner(plug, thick) / dt is var pace && pace > jump)
                    (jump, at) = (pace, time);

                if (float.IsNaN(tight) && turns == 2 && plug.SwapFrom == null)
                    tight = LinkEngine.Tightness(plug, anus);
                broke |= plug.BreakGave;
            }

            t.Check($"glide at {fps:F0} fps, anus, vagina and anus picked in one glide: it comes into the anus tight ({tight:F2}) and breaks in ({broke}); its thickness changes by at most {jump:F2} of itself a second (at {at:F2} s)",
                turns == 2 && ReferenceEquals(plug.Target, anus) && tight > 0.05f && broke && plug.BreakIn == null && jump < 1f);
        }
    }

    /// <summary> How much the plug's thickness changed anywhere along it since this was last asked, as a share of itself; what it is now is kept for the next time. </summary>
    private static float Thinner(PlugState plug, float[] thick)
    {
        var most = 0f;
        for (var i = 0; i < plug.Count; i++)
        {
            var now = plug.ThinnedNow ? plug.Thinned[i] : 1f;
            most = MathF.Max(most, MathF.Abs(now - thick[i]));
            thick[i] = now;
        }

        return most;
    }

    /// <summary> The anus picked, and the vagina as soon as the plug is over in it: it glides out of the anus while that is still tight, and its thickness never jumps. </summary>
    private static void SwapOutWhileTight(T t)
    {
        foreach (var fps in new[] { 30f, 144f })
        {
            const float hertz = 2f, stroke = 0.015f;
            var dt = 1f / fps;
            var (world, a, b, plugBody, body) = BentScene(fps);
            using var ownedPlug = plugBody;
            using var ownedBody = body;
            var (plug, vagina, anus) = (a.Plugs[0], b.Sockets[0], b.Sockets[1]);
            var time = 0f;
            void Thrust()
            {
                time += dt;
                plugBody.Place(new Vector3(0f, 0f, -stroke * Back(hertz, time)), 0f, 1f);
                world.Frame(dt);
            }

            while (time < 2f)
                Thrust();
            (a.Pick, a.PickIn) = (SocketPick.Anus, b);
            var thick = new float[plug.Count];
            Thinner(plug, thick);
            var (jump, at, left, step) = (0f, 0f, float.NaN, float.NaN);
            var until = time + 6f;
            while (time < until)
            {
                if (a.Pick == SocketPick.Anus && ReferenceEquals(plug.Target, anus) && plug.SwapFrom == null)
                    a.Pick = SocketPick.Vagina;
                var was = ReferenceEquals(plug.BreakIn, anus) ? plug.BreakLeft : 0f;
                Thrust();
                var changed = Thinner(plug, thick);
                if (changed / dt > jump)
                    (jump, at) = (changed / dt, time);
                if (float.IsNaN(left) && ReferenceEquals(plug.SwapFrom, anus))
                    (left, step) = (was, changed);
            }

            t.Check($"glide at {fps:F0} fps, {hertz:F0} strokes of {stroke * 100f:F1} cm a second, out of the anus while {left * 100f:F0} % of its tightness is left: the plug's thickness changes by {step * 100f:F1} % as the glide begins "
                    + $"and by at most {jump:F2} of itself a second (at {at:F2} s); it ends in the vagina ({plug.Target?.Setup.Name}), with {plug.WasTightLeft * 100f:F0} % of the anus's tightness still kept",
                left > 0.1f && step < 0.02f && jump < 1f && ReferenceEquals(plug.Target, vagina) && plug.SwapFrom == null && plug.WasTight == null && plug.WasTightLeft == 0f);
        }
    }

    /// <summary> In the middle of a glide outside is picked, the pair is set apart, that body begins to take no part, or its openings are switched off: the plug's strength goes
    /// from that frame on, without a jump, and it ends outside or in none. </summary>
    private static void SwapThenNotAllowed(T t)
    {
        foreach (var fps in new[] { 30f, 144f })
        {
            foreach (var how in new[] { "outside picked", "set apart", "with one that takes no part", "both openings switched off" })
            {
                var dt = 1f / fps;
                var (world, a, b, plugBody, body) = BentScene(fps);
                using var ownedPlug = plugBody;
                using var ownedBody = body;
                var plug = a.Plugs[0];
                a.IsLocal = how == "set apart";
                (a.Pick, a.PickIn) = (SocketPick.Anus, b);
                for (var k = 0; k < (int)(2f * fps) && plug.SwapShare < 0.4f; k++)
                    world.Frame(dt);
                var (gliding, before) = (plug.SwapFrom != null, plug.Weight);
                var outside = how == "outside picked";
                if (outside)
                    a.KeepOut = b;
                else if (how == "set apart")
                    b.Apart = true;
                else if (how == "with one that takes no part")
                    b.KeptOut = KeptOut.With;
                else
                    b.Sockets[0].Setup.Enabled = b.Sockets[1].Setup.Enabled = false;
                var steps = new Steps(plugBody, PlugBones.Skip(1).Select(n => (n, 0)).ToArray());
                steps.Sample();
                var (last, falls, drop, still, halfOver) = (before, true, 0f, 0, float.NaN);
                for (var k = 0; k < (int)(3f * fps); k++)
                {
                    world.Frame(dt);
                    steps.Sample();
                    if (last > 0.02f)
                        falls &= plug.Weight < last;
                    if (plug.SwapFrom != null)
                        still++;
                    drop = MathF.Max(drop, (last - plug.Weight) / dt);
                    if (float.IsNaN(halfOver) && plug.Weight < 0.5f * before)
                        halfOver = (k + 1) * dt;
                    last = plug.Weight;
                }

                t.Check($"glide at {fps:F0} fps, {how} halfway over: its strength ({before:F2}) falls from that frame on ({falls}), by at most {drop:F1} of itself a second, to half in {halfOver:F2} s, a bone going at most {steps.Most / dt:F2} m/s; "
                        + $"it is out in the end ({plug.Target?.Setup.Name ?? "in none"}, {plug.OutWeight:F2} outside), the glide done after {still} frames more",
                    gliding && before > 0.95f && falls && halfOver < 0.4f && drop < 10f && plug.Target == null && plug.SwapFrom == null && (!outside || (steps.Most / dt < 1f && plug.OutWeight > 0.9f)));
            }
        }
    }

    /// <summary> An opening picked earlier still stands while the plug is in a mouth: let go of by the mouth, the plug is in it again at once as it comes back. </summary>
    private static void MouthAgainWhilePicked(T t)
    {
        const float fps = 60f, dt = 1f / fps;
        var took = new float[2];
        for (var run = 0; run < 2; run++)
        {
            var (world, a, b, plugBody, face) = MouthScene();
            using var ownedPlug = plugBody;
            using var ownedFace = face;
            world.Frame(dt);
            var (plug, mouth) = (a.Plugs[0], MouthOf(b));
            if (run == 1)
                (a.Pick, a.PickIn) = (SocketPick.Anus, b);
            face.Place(FaceMouthAt(0.09f), 180f, 1f);
            world.Run((int)(2f * fps), dt);
            var wasIn = ReferenceEquals(plug.Target, mouth) && plug.Weight > 0.9f;
            face.Place(FaceMouthAt(1f), 180f, 1f);
            for (var k = 0; k < (int)(1.5f * fps) && plug.Target != null; k++)
                world.Frame(dt);
            var letGo = plug.Target == null;
            face.Place(FaceMouthAt(0.09f), 180f, 1f);
            var frames = 0;
            for (; frames < 60 && plug.Target == null; frames++)
                world.Frame(dt);
            took[run] = wasIn && letGo && ReferenceEquals(plug.Target, mouth) ? frames * dt : float.NaN;
        }

        t.Check($"a mouth let the plug go and comes back: taken again after {took[0]:F2} s with nothing picked, and after {took[1]:F2} s with the anus picked before", took[0] < 0.05f && took[1] < 0.05f);
    }

    /// <summary> Glided into, the anus is tight at first: it opens less and the plug is squeezed where it passes its edge, and it gives way soon after, to open as far as for a plug
    /// that went in by itself. </summary>
    private static void BreaksIn(T t)
    {
        const float fps = 60f, dt = 1f / fps;

        // The same plug in the anus by itself, picked from the start: how far that one opens, and how thick the plug is there.
        float usualOpen, usualThin;
        {
            using var plugBody = PlugBody(Vector3.Zero, 0f);
            using var body = Bent(Body(BehindAt(0.04f), 0f), 80f);
            var (world, a, b) = Scene(plugBody, body);
            (a.Pick, a.PickIn) = (SocketPick.Anus, b);
            world.Run((int)(4f * fps), dt);
            (usualOpen, usualThin) = (b.Sockets[1].Enter.Open, a.Plugs[0].Solver.Thin);
        }

        var (scene, giver, taker, ownPlug, ownBody) = BentScene(fps);
        using var ownedPlug = ownPlug;
        using var ownedBody = ownBody;
        var plug = giver.Plugs[0];
        var anus = taker.Sockets[1];
        (giver.Pick, giver.PickIn) = (SocketPick.Anus, taker);
        var (time, over, openOver, thinOver, tightest, gave) = (0f, float.NaN, float.NaN, float.NaN, 1f, float.NaN);
        while (time < 4f)
        {
            scene.Frame(dt);
            time += dt;
            if (ReferenceEquals(plug.Target, anus) && plug.SwapFrom != null)
                tightest = MathF.Min(tightest, plug.Solver.Thin);
            if (float.IsNaN(over) && ReferenceEquals(plug.Target, anus) && plug.SwapFrom == null && plug.Weight > 0.95f)
                (over, openOver, thinOver) = (time, anus.Enter.Open, plug.Solver.Thin);
            if (float.IsNaN(gave) && plug.BreakGave)
                gave = time;
        }

        var said = scene.Notes.FirstOrDefault(n => n.Contains("breaks into", StringComparison.Ordinal)) ?? "nothing";
        t.Check($"break-in: as it is over in the anus ({over:F2} s after the pick) that opens {openOver:F2} against {usualOpen:F2} for a plug in it by itself, and the plug is squeezed to "
                + $"{MathF.Min(tightest, thinOver) * 100f:F0} % of its thickness at the most (by itself {usualThin * 100f:F0} %)",
            !float.IsNaN(over) && openOver < 0.92f * usualOpen && MathF.Min(tightest, thinOver) < usualThin - 0.04f);
        t.Check($"break-in: it gives way {gave:F2} s after the pick ({said}), and by {time:F0} s the anus is open {anus.Enter.Open:F2}, the plug as thick as by itself "
                + $"({plug.Solver.Thin * 100f:F0} %), the break-in over ({plug.BreakIn == null})",
            !float.IsNaN(gave) && plug.BreakIn == null && MathF.Abs(anus.Enter.Open - usualOpen) < 0.03f && plug.Solver.Thin >= usualThin - 0.01f && said != "nothing");
    }
}
