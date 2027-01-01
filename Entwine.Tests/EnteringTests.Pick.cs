using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Windows;

namespace Entwine.Tests;

/// <summary> The socket picked in intimate mode's menu, on the made-up skeletons. </summary>
internal static partial class EnteringTests
{
    /// <summary> A body bent forward at the hips by this many degrees, its legs left standing: on all fours, as seen from behind. </summary>
    private static FakeCharacter Bent(FakeCharacter body, float degrees)
    {
        var pivot = body.Rest("j_kosi").Pos;
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, degrees * MathF.PI / 180f);
        foreach (var partial in body.Partials)
        {
            foreach (var bone in partial.Bones)
            {
                if (bone.Name is "n_root" || bone.Name.StartsWith("j_asi_", StringComparison.Ordinal) || bone.Name.StartsWith("iv_asi_", StringComparison.Ordinal) || bone.Name.StartsWith("iv_daitai", StringComparison.Ordinal))
                    continue;

                bone.Pos = pivot + Vector3.Transform(bone.Pos - pivot, turn);
                bone.Rot = Quaternion.Normalize(turn * bone.Rot);
            }
        }

        body.ResetPose();
        return body;
    }

    /// <summary> Where to put a body bent forward 80 degrees so its two openings are this far in front of the plug's base, the anus 4 cm above its line and the vagina 4 cm below. </summary>
    private static Vector3 BehindAt(float distance) => new(0f, -0.044f, 0.05f + distance + 0.09f);

    /// <summary> Moves the bent body, which faces the way the plug points, to a distance smoothly, starting and stopping gently. </summary>
    private static void GlideBehind(World world, FakeCharacter body, float from, float to, float seconds, float fps)
    {
        var frames = Math.Max(1, (int)(seconds * fps));
        for (var k = 1; k <= frames; k++)
        {
            body.Place(BehindAt(from + (to - from) * DeformMath.SmoothStep(0f, 1f, k / (float)frames)), 0f, 1f);
            world.Frame(1f / fps);
        }
    }

    private static readonly string[] PlugBones = ["iv_ochinko_a", "iv_ochinko_b", "iv_ochinko_c", "iv_ochinko_d", "iv_ochinko_e", "iv_ochinko_f"];

    public static void RunPick(T t)
    {
        foreach (var fps in new[] { 30f, 60f, 144f })
            GoesOverAndStays(t, fps);
        OutOfReachMovesNothing(t);
        NeverWithoutAdultOrForATongue(t);
        AskedByAnAnimation(t);
        WhatTheMenuIsTold(t);
        PickAtTheEdge(t);
        PickGoesAway(t);
        PickBackAfterAway(t);
    }

    /// <summary> Going over to the picked anus, Brio steps away until the plug is out, and comes back: the plug goes straight into the anus, never into the vagina first. </summary>
    private static void PickBackAfterAway(T t)
    {
        var detours = new List<string>();
        var runs = 0;
        foreach (var fps in new[] { 30f, 60f, 144f })
        {
            for (var moment = 0; moment < 8; moment++)
            {
                var dt = 1f / fps;
                var (world, a, b, plugBody, body) = BentScene(fps);
                using var ownedPlug = plugBody;
                using var ownedBody = body;
                var plug = a.Plugs[0];
                var (vagina, anus) = (b.Sockets[0], b.Sockets[1]);
                (a.Pick, a.PickIn) = (SocketPick.Anus, b);
                world.Run((int)((0.05f + moment / 2 * 0.1f) * fps), dt);
                var changing = plug.Changing || plug.SwapTo != null || plug.SwapFrom != null;

                body.Place(BehindAt(0.54f), 0f, 1f);
                for (var k = 0; k < (int)(3f * fps) && plug.Target != null; k++)
                    world.Frame(dt);
                var wasOut = plug.Target == null;

                var seen = new List<string>();
                var last = plug.Target;
                void Note()
                {
                    if (ReferenceEquals(plug.Target, last))
                        return;

                    last = plug.Target;
                    seen.Add(ReferenceEquals(last, vagina) ? "vagina" : ReferenceEquals(last, anus) ? "anus" : "none");
                }

                var glides = moment % 2 == 0 ? (int)(0.4f * fps) : (int)(0.2f * fps);
                if (moment % 2 == 1)
                {
                    body.Place(BehindAt(0.04f) + new Vector3(0f, 0.10f, 0f), 0f, 1f);
                    for (var k = 0; k < (int)(0.1f * fps); k++)
                    {
                        world.Frame(dt);
                        Note();
                    }
                }

                for (var k = 1; k <= glides; k++)
                {
                    var along = DeformMath.SmoothStep(0f, 1f, k / (float)glides);
                    body.Place(moment % 2 == 0 ? BehindAt(0.54f - 0.5f * along) : BehindAt(0.04f) + new Vector3(0f, 0.10f * (1f - along), 0f), 0f, 1f);
                    world.Frame(dt);
                    Note();
                }

                for (var k = 0; k < (int)(3f * fps); k++)
                {
                    world.Frame(dt);
                    Note();
                }

                runs++;
                if (!wasOut || !changing || !ReferenceEquals(plug.Target, anus) || plug.Weight < 0.98f || seen.Contains("vagina"))
                    detours.Add($"{fps:F0} fps, run {moment}{(changing ? string.Empty : ", not going over yet")}{(wasOut ? string.Empty : ", never out")}: {string.Join(" -> ", seen)}");
            }
        }

        t.Check($"pick: going over to the anus, Brio steps away until the plug is out and comes back, {runs} times at 30, 60 and 144 fps: straight into the anus each time ({(detours.Count == 0 ? "no detour" : string.Join("; ", detours))})",
            detours.Count == 0);
    }

    /// <summary> Aria's plug and Brio bent over in front of it, the plug settled in the vagina. </summary>
    internal static (World World, Member A, Member B, FakeCharacter PlugBody, FakeCharacter Body) BentScene(float fps)
    {
        var plugBody = PlugBody(Vector3.Zero, 0f);
        var body = Bent(Body(BehindAt(0.04f), 0f), 80f);
        var (world, a, b) = Scene(plugBody, body);
        world.Run((int)(2f * fps), 1f / fps);
        return (world, a, b, plugBody, body);
    }

    private static void GoesOverAndStays(T t, float fps)
    {
        var dt = 1f / fps;
        var (world, a, b, plugBody, body) = BentScene(fps);
        using var ownedPlug = plugBody;
        using var ownedBody = body;
        var plug = a.Plugs[0];
        var (vagina, anus) = (b.Sockets[0], b.Sockets[1]);
        t.Check($"pick at {fps:F0} fps: bent over in front of the plug, both openings in reach, the plug goes into the vagina by itself ({plug.Depth * 100f:F1} cm in)",
            ReferenceEquals(plug.Target, vagina) && plug.Weight > 0.99f && plug.Depth > 0.05f && LinkEngine.SocketsFor(a, b) is { Both: true, In: SocketPick.Vagina, VaginaInReach: true, AnusInReach: true });

        a.Pick = SocketPick.Anus;
        a.PickIn = b;
        var steps = new Steps(plugBody, PlugBones.Skip(1).Select(n => (n, 0)).ToArray());
        steps.Sample();
        var handOvers = new List<(int Frame, float WeightBefore)>();
        var (lastTarget, lastWeight) = (plug.Target, plug.Weight);
        var openAtTake = float.NaN;
        var fromAnimation = float.NaN;
        var lastOff = PlugBones.Max(n => SceneKit.Off(plugBody, n).Length());
        var frames = 0;
        var tookFor = float.NaN;
        var least = plug.Weight;
        while (frames < (int)(4f * fps))
        {
            world.Frame(dt);
            frames++;
            steps.Sample();
            if (!ReferenceEquals(plug.Target, lastTarget))
            {
                handOvers.Add((frames, lastWeight));
                openAtTake = anus.Enter.Open;
                fromAnimation = lastOff;
            }

            lastOff = PlugBones.Max(n => SceneKit.Off(plugBody, n).Length());
            if (float.IsNaN(tookFor))
                least = MathF.Min(least, plug.Weight);

            (lastTarget, lastWeight) = (plug.Target, plug.Weight);
            if (float.IsNaN(tookFor) && ReferenceEquals(plug.Target, anus) && plug.Weight > 0.98f && !plug.Changing && plug.SwapFrom == null)
                tookFor = frames * dt;
        }

        // Where nothing strokes it waits a moment and glides over in the vagina and anus at once; it never lets go of either on the way.
        t.Check($"pick at {fps:F0} fps: the anus picked, the plug glides over to it and is all there in {tookFor:F2} s: it changes socket once, with {(handOvers.Count > 0 ? handOvers[0].WeightBefore * 100f : -1f):F2} % of its strength as it does",
            ReferenceEquals(plug.Target, anus) && plug.Weight > 0.98f && handOvers.Count == 1 && handOvers[0].WeightBefore > 0.98f
            && tookFor > LinkEngine.SwapStill + LinkEngine.SwapQuickest && tookFor < LinkEngine.SwapStill + LinkEngine.SwapLongest + 0.1f);
        t.Check($"pick at {fps:F0} fps: the vagina's opening closes as usual and the anus's opens ({vagina.Enter.Open:F2} and {anus.Enter.Open:F2} after; the anus {openAtTake:F2} open as the plug began to glide there)",
            vagina.Enter.Open < 0.06f && anus.Enter.Open > 0.6f && openAtTake < 0.05f);
        t.Check($"pick at {fps:F0} fps: smoothly, no jump: a bone of the plug goes at most {steps.Most / dt:F2} m/s ({steps.Most * 1000f:F1} mm a frame), and its pace changes by at most {steps.MostKick / (dt * dt):F1} m/s each second ({steps.MostKick * 1000f:F2} mm a frame, {steps.KickWhere})",
            steps.Most / dt < 0.45f && steps.MostKick / (dt * dt) < 6f);
        t.Check($"pick at {fps:F0} fps: it never flaps back to how the animation has it on the way: its strength stays at {least * 100f:F1} % or more (the frame before it went over it was {fromAnimation * 1000f:F1} mm from there, as it is in the vagina)",
            least > 0.98f && fromAnimation > 0.01f);

        GlideBehind(world, body, 0.04f, 0.40f, 0.6f, fps);
        world.Run((int)(1.5f * fps), dt);
        var outNow = plug.Target == null;
        GlideBehind(world, body, 0.40f, 0.04f, 0.8f, fps);
        world.Run((int)(2.5f * fps), dt);
        t.Check($"pick at {fps:F0} fps: out and back, it goes into the anus again ({(outNow ? "it was out" : "it never came out")}, now in {plug.Target?.Setup.Name ?? "nothing"})",
            outNow && ReferenceEquals(plug.Target, anus) && plug.Weight > 0.98f);

        world.Away.Add(body);
        world.Run((int)(0.45f * fps), dt);
        world.Away.Remove(body);
        world.Run((int)(1.5f * fps), dt);
        t.Check($"pick at {fps:F0} fps: Brio drawn anew for 0.45 s: still in the anus", ReferenceEquals(plug.Target, anus) && plug.Weight > 0.98f);

        (a.Pick, a.PickIn) = (SocketPick.None, null);
        world.Run((int)(1f * fps), dt);
        var stayed = ReferenceEquals(plug.Target, anus);
        GlideBehind(world, body, 0.04f, 0.40f, 0.6f, fps);
        world.Run((int)(1.5f * fps), dt);
        GlideBehind(world, body, 0.40f, 0.04f, 0.8f, fps);
        world.Run((int)(2.5f * fps), dt);
        t.Check($"pick at {fps:F0} fps: the pick taken away, it stays in the anus, and back in after slipping out it is in the nearer one as ever ({plug.Target?.Setup.Name ?? "nothing"})",
            stayed && ReferenceEquals(plug.Target, vagina) && !plug.Changing);
    }

    private static void OutOfReachMovesNothing(T t)
    {
        float[] Run(bool pick, out Member a, out Member b, out bool changing)
        {
            using var plugBody = PlugBody(Vector3.Zero, 0f);
            using var body = Body(At(0.06f), 180f);
            (var world, a, b) = Scene(plugBody, body);
            world.Run(120);
            if (pick)
                (a.Pick, a.PickIn) = (SocketPick.Anus, b);
            var bones = new List<float>();
            changing = false;
            for (var k = 0; k < 120; k++)
            {
                world.Frame();
                changing |= a.Plugs[0].Changing;
                foreach (var name in PlugBones)
                {
                    var at = plugBody.WorldNow(name);
                    bones.AddRange([at.X, at.Y, at.Z]);
                }
            }

            return bones.ToArray();
        }

        var without = Run(false, out _, out _, out _);
        var with = Run(true, out var a, out var b, out var changing);
        var most = without.Zip(with, (x, y) => MathF.Abs(x - y)).Max();
        t.Check($"pick: the anus picked while it is out of reach: nothing moves (the plug {most * 1000f:F3} mm from where it is without the pick, still in the vagina), and the menu is told it is out of reach",
            most < 1e-6f && !changing && ReferenceEquals(a.Plugs[0].Target, b.Sockets[0]) && LinkEngine.SocketsFor(a, b) is { Both: true, In: SocketPick.Vagina, VaginaInReach: true, AnusInReach: false });
    }

    /// <summary> Another plugin's animation says which opening it is made for (Entwine.Anim.Link): the plug goes there as for a pick, and a pick in the menu goes over it. </summary>
    private static void AskedByAnAnimation(T t)
    {
        var (world, a, b, plugBody, body) = BentScene(60f);
        using var ownedPlug = plugBody;
        using var ownedBody = body;
        var plug = a.Plugs[0];
        var (vagina, anus) = (b.Sockets[0], b.Sockets[1]);
        var before = ReferenceEquals(plug.Target, vagina);
        (a.AskIn, a.AskAt) = (b, PartTemplates.Anus);
        world.Run(180);
        var over = ReferenceEquals(plug.Target, anus) && plug.Weight > 0.98f;
        (a.Pick, a.PickIn) = (SocketPick.Vagina, b);
        world.Run(180);
        var menu = ReferenceEquals(plug.Target, vagina) && plug.Weight > 0.98f;
        (a.Pick, a.PickIn) = (SocketPick.None, null);
        world.Run(180);
        var back = ReferenceEquals(plug.Target, anus) && plug.Weight > 0.98f;
        t.Check($"asked by an animation: from the vagina ({before}) the plug goes over to the anus it is made for ({over}), a pick in the menu goes over that ({menu}), and without one it is the animation's again ({back})",
            before && over && menu && back);

        (a.AskIn, a.AskAt) = (b, PartTemplates.Mouth);
        world.Run(180);
        t.Check($"asked by an animation for the mouth, which is far off: the plug stays in what it is in ({plug.Target?.Setup.Name ?? "nothing"})", ReferenceEquals(plug.Target, anus));

        b.NoAdult = true;
        (a.AskIn, a.AskAt) = (b, PartTemplates.Anus);
        world.Run(180);
        t.Check("asked by an animation with a body that takes no part in adult content: the plug lets go and takes nothing", plug.Target == null || plug.Weight == 0f);
    }

    private static void NeverWithoutAdultOrForATongue(T t)
    {
        {
            using var plugBody = PlugBody(Vector3.Zero, 0f);
            using var body = Bent(Body(BehindAt(0.04f), 0f), 80f);
            var (world, a, b) = Scene(plugBody, body);
            world.Engine.AllowAdult = false;
            (a.Pick, a.PickIn) = (SocketPick.Anus, b);
            var untouched = true;
            for (var k = 0; k < 240; k++)
            {
                world.Frame();
                untouched &= plugBody.PoseIsUntouched(out _) && body.PoseIsUntouched(out _);
            }

            t.Check("pick: with adult content off, nothing at all is moved, picked or not", untouched && a.Plugs[0].Weight == 0f && LinkEngine.SocketsFor(a, b).In == SocketPick.None);
        }

        {
            using var tongueBody = FakeCharacter.WithPlug(Vector3.Zero, 0f);
            using var body = Body(new Vector3(0, 0, 0.21f), 180f);
            var (world, a, b) = Scene(tongueBody, body, setup => PartTemplates.Set(setup, PartTemplates.Mouth, true));
            PartTemplates.Set(a.Setup, PartTemplates.Plug, false);
            PartTemplates.Set(a.Setup, PartTemplates.Tongue, true);
            world.Run(180);
            var tongue = a.Plugs.First(p => p.Setup.Template == PartTemplates.Tongue);
            var mouth = tongue.Target;
            (a.Pick, a.PickIn) = (SocketPick.Anus, b);
            world.Run(180);
            t.Check("pick: a tongue never goes by a pick: it stays in the mouth", mouth != null && ReferenceEquals(tongue.Target, mouth) && !tongue.Changing);
        }
    }

    private static void WhatTheMenuIsTold(T t)
    {
        var (world, a, b, plugBody, body) = BentScene(60f);
        using var ownedPlug = plugBody;
        using var ownedBody = body;
        b.Setup.Sockets![0].Name = "Front opening";
        var named = LinkEngine.SocketsFor(a, b);

        b.Setup.Sockets![1].Enabled = false;
        world.Run(10);
        var one = LinkEngine.SocketsFor(a, b);
        b.Setup.Sockets![1].Enabled = true;
        world.Run(10);

        b.NoAdult = true;
        var small = LinkEngine.SocketsFor(a, b);
        b.NoAdult = false;

        t.Check($"pick: the menu is told the sockets by their own names (\"{named.Vagina}\", \"{named.Anus}\"), and nothing with one of the two off or a body without adult content",
            named is { Vagina: "Front opening", Anus: "Anus", In: SocketPick.Vagina } && !one.Both && small == default && LinkEngine.SocketsFor(b, a) == default);

        var plug = a.Plugs[0];
        var template = plug.Setup.Template;
        plug.Setup.Template = string.Empty;
        var inferred = LinkEngine.SocketsFor(a, b);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var k = 0; k < 200; k++)
            inferred = LinkEngine.SocketsFor(a, b);
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        plug.Setup.Template = template;
        t.Check($"pick: with the plug told from its bones, asking for the menu's sockets 200 times allocates {bytes} bytes", inferred.In == SocketPick.Vagina && bytes == 0);
        world.Run(1);
    }

    /// <summary> What one press for the anus at the edge of reach came to. </summary>
    private sealed record EdgeRun(PickResult Press, bool StartedInVagina, float OverAfter, int Changes, bool StayedOn, SocketPick PickAtEnd, bool InAnusAtEnd, int LineChanges, float Kick, float Speed);

    /// <summary> Brio bent over and raised so far that his anus is in the plug's reach for only part of each stroke of Aria's hips. </summary>
    private static EdgeRun PlayEdge(float fps, float raise, float stroke, float hertz)
    {
        var dt = 1f / fps;
        using var c = new Couple(ownGives: true, taker: Bent(Body(BehindAt(0.04f) + new Vector3(0f, raise, 0f), 0f), 80f));
        var time = 0f;
        var view = new IntimateView();
        void Frame()
        {
            time += dt;
            c.Giver.Place(new Vector3(0f, 0f, -stroke * 0.5f * (1f - MathF.Cos(2f * MathF.PI * hertz * time))), 0f, 1f);
            c.Frame(dt);
            JoinHost(c);
        }

        for (var k = 0; k < (int)(5f * fps); k++)
            Frame();
        var plug = c.A.Plugs[0];
        var (vagina, anus) = (c.B.Sockets.First(s => s.Setup.Template == PartTemplates.Vagina), c.B.Sockets.First(s => s.Setup.Template == PartTemplates.Anus));
        var started = c.State.Active && ReferenceEquals(plug.Target, vagina);

        var press = PickResult.NotNow;
        for (var k = 0; k < (int)(3f * fps) && press != PickResult.Taken; k++)
        {
            Frame();
            press = c.State.Pick(SocketPick.Anus, c.Micros);
        }

        var steps = new Steps(c.Giver, PlugBones.Skip(1).Select(n => (n, 0)).ToArray());
        var (changes, lineChanges, overAfter, stayedOn) = (0, 0, float.NaN, true);
        var (lastTarget, lastLine) = (plug.Target, string.Empty);
        var stroked = 0f;
        for (var k = 0; k < (int)(20f * fps); k++)
        {
            Frame();
            stroked += dt;
            steps.Sample();
            stayedOn &= c.State.Active;
            if (!ReferenceEquals(plug.Target, lastTarget))
                (changes, lastTarget) = (changes + 1, plug.Target);
            if (float.IsNaN(overAfter) && ReferenceEquals(plug.Target, anus) && !plug.Changing)
                overAfter = stroked;

            IntimateBridge.Fill(view, c.State, "Brio Two", false, c.Micros);
            if (!string.Equals(view.SocketNote, lastLine, StringComparison.Ordinal))
                (lineChanges, lastLine) = (lineChanges + 1, view.SocketNote);
        }

        return new EdgeRun(press, started, overAfter, changes, stayedOn, c.State.Socket.Pick, ReferenceEquals(plug.Target, anus), lineChanges, steps.MostKick / (dt * dt), steps.Most / dt);
    }

    private static void PickAtTheEdge(T t)
    {
        foreach (var (fps, raise, stroke) in new[] { (30f, 0.055f, 0.04f), (60f, 0.055f, 0.04f), (144f, 0.055f, 0.04f), (60f, 0.07f, 0.06f) })
        {
            var run = PlayEdge(fps, raise, stroke, 1.2f);
            var at = $"pick at the edge, {fps:F0} fps, raised {raise * 100f:F1} cm, {stroke * 100f:F0} cm strokes";
            t.Check($"{at}: the press is taken ({run.Press}), the plug goes over to the anus in {run.OverAfter:F2} s and stays: {run.Changes} socket change in 20 s, still picked ({run.PickAtEnd}), intimate mode on all the time",
                run.StartedInVagina && run.Press == PickResult.Taken && run.OverAfter < 3f && run.Changes == 1 && run.InAnusAtEnd && run.PickAtEnd == SocketPick.Anus && run.StayedOn);
            t.Check($"{at}: the menu's line never says it is out of reach ({run.LineChanges} changes), and the plug never jumps (pace changes by at most {run.Kick:F1} m/s each second)",
                run.LineChanges == 0 && run.Kick < 6f);
        }

        var rows = new List<string>();
        var (kinds, taken, over, stuck, moved) = (0, 0, 0, 0, 0);
        foreach (var hertz in new[] { 0.5f, 0.8f, 1.2f, 2.0f })
        foreach (var stroke in new[] { 0.02f, 0.04f, 0.06f })
        foreach (var raise in new[] { 0.045f, 0.05f, 0.055f, 0.06f, 0.065f, 0.07f, 0.08f })
        {
            kinds++;
            var (pressable, end, changing, changes) = Sweep(raise, stroke, hertz);
            if (pressable)
            {
                taken++;
                if (end && changes == 1)
                    over++;
                else
                    rows.Add($"{hertz:F1} Hz {stroke * 100f:F0} cm raised {raise * 100f:F1}: {changes} changes, end in anus {end}");
            }
            else if (changes > 0 && !end)
            {
                moved++;
                rows.Add($"{hertz:F1} Hz {stroke * 100f:F0} cm raised {raise * 100f:F1} (not pressable): {changes} changes, end in anus {end}");
            }

            if (changing > 4f)
            {
                stuck++;
                rows.Add($"{hertz:F1} Hz {stroke * 100f:F0} cm raised {raise * 100f:F1}: going over for {changing:F1} s on end");
            }
        }

        t.Check($"pick at the edge, {kinds} kinds of strokes: the menu takes the press in {taken}, and in {over} of them the plug ends in the anus after one change; none goes over for more than 4 s on end ({stuck}), none ends between the two ({moved})"
                + (rows.Count > 0 ? $": {string.Join("; ", rows)}" : string.Empty),
            taken >= 20 && over == taken && stuck == 0 && moved == 0);
    }

    /// <summary> Gliding over to the anus, Brio's body goes up for 2 s and comes back: the plug goes on with the glide, or turns back where the anus holds it much worse. </summary>
    private static void PickGoesAway(T t)
    {
        // As far as the anus still has it in reach: further up both openings go out of reach together, and the plug comes out as from any socket that does.
        const float Rise = 0.06f;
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
            var changes = new List<string>();
            var last = plug.Target;
            var (time, along, least) = (0f, 0f, plug.Weight);
            void Step(float raise)
            {
                body.Place(BehindAt(0.04f) + new Vector3(0f, raise, 0f), 0f, 1f);
                world.Frame(dt);
                time += dt;
                steps.Sample();
                along = MathF.Max(along, b.Along.Length());
                least = MathF.Min(least, plug.Weight);
                if (ReferenceEquals(plug.Target, last))
                    return;

                last = plug.Target;
                changes.Add($"{time:F2} s into {plug.Target?.Setup.Name ?? "nothing"}");
            }

            for (var k = 0; k < (int)(0.4f * fps); k++)
                Step(0f);
            var (gliding, share) = (ReferenceEquals(plug.SwapFrom, vagina), plug.SwapShare);
            for (var k = 1; k <= (int)(0.5f * fps); k++)
                Step(Rise * DeformMath.SmoothStep(0f, 1f, k / (0.5f * fps)));
            for (var k = 0; k < (int)(2f * fps); k++)
                Step(Rise);
            var away = (In: plug.Target, plug.Weight, Menu: LinkEngine.SocketsFor(a, b));
            var awayChanges = changes.Count;
            for (var k = 1; k <= (int)(0.5f * fps); k++)
                Step(Rise * (1f - DeformMath.SmoothStep(0f, 1f, k / (0.5f * fps))));
            for (var k = 0; k < (int)(3f * fps); k++)
                Step(0f);

            // Coming back down onto the plug is a stroke as any other, and the hips go along with it: its pace changes a little more than by the glide alone.
            // While the body is away the plug is in whichever of the two holds it better: the vagina, with the glide turned back, or still the anus.
            var turned = changes.Count == 3 && changes[0].EndsWith("Anus", StringComparison.Ordinal) && changes[1].EndsWith("Vagina", StringComparison.Ordinal) && changes[2].EndsWith("Anus", StringComparison.Ordinal);
            var stayed = changes.Count == 1 && changes[0].EndsWith("Anus", StringComparison.Ordinal);
            var awayRight = ReferenceEquals(away.In, vagina) ? turned && awayChanges == 2 && away.Menu is { AnusInReach: false, In: SocketPick.Vagina }
                : stayed && ReferenceEquals(away.In, anus) && away.Menu.In == SocketPick.Anus;
            t.Check($"pick at {fps:F0} fps: the body goes up {Rise * 100f:F0} cm while the plug glides to the anus ({share * 100f:F0} % of the way): meanwhile it is in the {away.In?.Setup.Name ?? "nothing"} ({away.Weight:F2}, {awayChanges} changes by then), "
                    + $"whichever holds it; once back it is in the anus ({string.Join(", ", changes)}), its strength never under {least * 100f:F0} %; "
                    + $"its pace changes by at most {steps.MostKick / (dt * dt):F1} m/s each second ({steps.KickWhere}), the hips of the body it is in going {along * 1000f:F1} mm along as it comes back",
                gliding && awayRight && away.Weight > 0.9f && ReferenceEquals(plug.Target, anus) && plug.Weight > 0.98f && least > 0.75f && steps.MostKick / (dt * dt) < 9f
                && along > 0.002f && along < LinkEngine.AlongMost + 1e-4f);
        }
    }

    /// <summary> One kind of strokes, on the engine alone at 60 fps: the pick set as the menu would once it takes it. </summary>
    private static (bool Pressable, bool InAnus, float LongestChange, int Changes) Sweep(float raise, float stroke, float hertz)
    {
        const float fps = 60f, dt = 1f / fps;
        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = Bent(Body(BehindAt(0.04f) + new Vector3(0f, raise, 0f), 0f), 80f);
        var (world, a, b) = Scene(plugBody, body);
        var time = 0f;
        void Thrust()
        {
            time += dt;
            plugBody.Place(new Vector3(0f, 0f, -stroke * 0.5f * (1f - MathF.Cos(2f * MathF.PI * hertz * time))), 0f, 1f);
            world.Frame(dt);
        }

        for (var k = 0; k < (int)(3f * fps); k++)
            Thrust();

        var plug = a.Plugs[0];
        var anus = b.Sockets[1];
        var pressable = false;
        for (var k = 0; k < (int)(2f * fps) && !pressable; k++)
        {
            Thrust();
            pressable = LinkEngine.SocketsFor(a, b) is { AnusInReach: true } || ReferenceEquals(plug.Target, anus);
        }

        if (pressable)
            (a.Pick, a.PickIn) = (SocketPick.Anus, b);
        var (changes, last, changing, longest) = (0, plug.Target, 0f, 0f);
        for (var k = 0; k < (int)(15f * fps); k++)
        {
            Thrust();
            if (!ReferenceEquals(plug.Target, last))
                (changes, last) = (changes + 1, plug.Target);
            changing = plug.Changing || plug.SwapTo != null || plug.SwapFrom != null ? changing + dt : 0f;
            longest = MathF.Max(longest, changing);
        }

        return (pressable, ReferenceEquals(plug.Target, anus), longest, changes);
    }

    public static void ProbePick()
    {
        if (Environment.GetEnvironmentVariable("ENTWINE_SWAP_AWAY") is { Length: > 0 } away && away.Split(',') is [var f, var r, var s])
        {
            ProbeSwapAway(float.Parse(f, System.Globalization.CultureInfo.InvariantCulture), float.Parse(r, System.Globalization.CultureInfo.InvariantCulture), float.Parse(s, System.Globalization.CultureInfo.InvariantCulture));
            return;
        }

        foreach (var fps in new[] { 30f, 144f })
        {
            var (world, a, b, plugBody, body) = BentScene(fps);
            using var ownedPlug = plugBody;
            using var ownedBody = body;
            var plug = a.Plugs[0];
            (a.Pick, a.PickIn) = (SocketPick.Anus, b);
            var last = Vector3.Zero;
            var lastStep = Vector3.Zero;
            var rows = new List<(float Kick, string Row)>();
            for (var k = 0; k < (int)(2f * fps); k++)
            {
                world.Frame(1f / fps);
                var off = SceneKit.Off(plugBody, "iv_ochinko_d");
                var step = off - last;
                var kick = k > 1 ? (step - lastStep).Length() : 0f;
                rows.Add((kick, $"   {k,4} {k / fps:F3}s: {plug.Target?.Setup.Name,-7} w {plug.Weight:F3} free {plug.FreeShown} touching {plug.Touching} step {step.Length() * 1000f:F2} mm kick {kick * 1000f:F2} mm changing {plug.Changing} inside {Inside(body, Chain(plugBody)) * 100f:F1}"));
                (last, lastStep) = (off, step);
            }

            foreach (var note in world.Notes.Where(n => n.Contains("glides", StringComparison.Ordinal) || n.Contains("out and in", StringComparison.Ordinal) || n.Contains("breaks", StringComparison.Ordinal)))
                Console.WriteLine($"   note: {note}");
            Console.WriteLine($"{fps} fps, the largest kicks:");
            foreach (var row in rows.OrderByDescending(r => r.Kick).Take(6))
                Console.WriteLine(row.Row);
            Console.WriteLine("all:");
            for (var k = 0; k < rows.Count; k += Math.Max(1, (int)(fps / 30f)))
                Console.WriteLine(rows[k].Row);
        }
    }
}
