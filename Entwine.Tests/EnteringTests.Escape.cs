using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Seen in the game, with a companion standing in the user for a thrusting animation: "pp still escapes the body
/// sometimes". Two things did it. Every redraw of either body (Penumbra's "Redraw All" redraws everybody) dropped the
/// link at once; the plug then had to wait to take the socket again, which a quick thrust never let it do, and
/// meanwhile it was pushed along the outside of the very body it had been in. And the animation moving the chain
/// itself: with its first bone near the entrance the plug counted as in all the way, and then ran on from its first
/// bone the way the chain points, under the entrance and out of the body, a few times a second. Now a plug keeps its
/// socket through a redraw of either body, takes the same socket again at once, goes in through the opening whatever
/// the animation does with its first bone, and is never pushed out of a body it is in or is about to go into.
/// </summary>
internal static partial class EnteringTests
{
    private static void RunEscape(T t)
    {
        KeptThroughRedraws(t);
        RedrawsDuringAThrust(t);
        AnimatedChainStaysIn(t);
        NeverJumps(t);
        TakenWhereTheAnimationHasIt(t);
        RealPullOutsStillLetGo(t);
        FoldsAgainstTheBodyItLeft(t);
    }

    /// <summary> Sets the animated chain: its first bone so far before the socket's entrance along the plug's line (negative: past it), so far below it, pitched up by so many degrees. </summary>
    private static void PoseThrust(FakeCharacter plugBody, float gap, float below, float pitchUp, float spacing = 0.025f)
    {
        // The front socket of a body at At(0.06) is at z 0.11, at the plug's height.
        var first = new Vector3(0f, 0.85f - below, 0.11f - gap);
        var way = Vector3.Transform(Vector3.UnitZ, Quaternion.CreateFromYawPitchRoll(0f, -pitchUp * MathF.PI / 180f, 0f));
        plugBody.Rest("iv_ochinko_a").Pos = first;
        for (var i = 1; i < 6; i++)
            plugBody.Rest($"iv_ochinko_{(char)('a' + i)}").Pos = first + way * (spacing * i);
    }

    /// <summary> One thrust as an animation plays it: so many times a second, the first bone between gap ± amplitude, pitched by pitch ± its amplitude, in step. </summary>
    private readonly record struct ThrustMove(float Gap, float Amplitude, float Below, float Pitch, float PitchAmplitude, float Hz = 3.2f)
    {
        public void At(FakeCharacter plugBody, float seconds)
        {
            var phase = MathF.Sin(2f * MathF.PI * Hz * seconds);
            PoseThrust(plugBody, Gap + Amplitude * phase, Below, Pitch + PitchAmplitude * phase);
        }
    }

    /// <summary>
    /// What shows of a plug in its socket, frame by frame, measured against the socket's entrance: a plane through the
    /// socket's spot, square to the way into the body. A plug in the socket goes through that plane within the
    /// opening, and its tip is on the body's side of it.
    /// </summary>
    private sealed class EscapeWatch
    {
        private readonly World world;
        private readonly Member a, b;
        private readonly int socketIndex;
        private readonly FakeCharacter plugBody;
        private readonly int fromNote;
        private float lastNear = -1f, lastDepth = -1f;

        /// <summary> How far from the socket's spot the chain may go through the entrance, in metres: within the opening (1.2 cm), or beside it by no more than that again, where the plug's joints bend no further. </summary>
        public const float WideMost = 0.025f;

        /// <summary> How close to its first bone a chain going in beside the opening is still taken to go in where the animation has its first bone up against the body, in metres. </summary>
        public const float AtBase = 0.02f;

        public int Frames, Linked, InFrames, TipOut, Beside, Wide, Limited, BackOut, NearFlips, Touching, TouchingLinked;
        public float WorstTipOut, WorstWide, WorstNearStep, WorstDepthStep, LeastWeight = 1f;
        public string WorstWhere = string.Empty;

        public EscapeWatch(World world, Member a, Member b, FakeCharacter plugBody, int socketIndex = 0)
        {
            this.world = world;
            (this.a, this.b, this.socketIndex) = (a, b, socketIndex);
            this.plugBody = plugBody;
            fromNote = world.Notes.Count;
        }

        public int Drops => world.Notes.Skip(fromNote).Count(n => n.Contains("let go of", StringComparison.Ordinal));
        public int Takes => world.Notes.Skip(fromNote).Count(n => n.Contains("\" -> ", StringComparison.Ordinal));
        public int TouchNotes => world.Notes.Skip(fromNote).Count(n => n.Contains("comes up against a body", StringComparison.Ordinal));

        public void Sample(int frame, float seconds = 0f)
        {
            var plug = a.Plugs[0];
            var socket = b.Sockets[socketIndex];
            Frames++;
            var linked = ReferenceEquals(plug.Target, socket);
            if (plug.Touching)
            {
                Touching++;
                if (linked)
                    TouchingLinked++;
            }

            if (!linked)
            {
                lastNear = lastDepth = -1f;
                return;
            }

            Linked++;
            LeastWeight = MathF.Min(LeastWeight, plug.Weight);
            if (plug.Solved)
            {
                var near = plug.Solver.Near;
                if (lastNear >= 0f)
                {
                    WorstNearStep = MathF.Max(WorstNearStep, MathF.Abs(near - lastNear));
                    if ((near < 0.5f) != (lastNear < 0.5f))
                        NearFlips++;
                }

                if (lastDepth >= 0f)
                    WorstDepthStep = MathF.Max(WorstDepthStep, MathF.Abs(plug.DepthFraction - lastDepth));
                (lastNear, lastDepth) = (near, plug.DepthFraction);
            }

            // What shows: nothing of a body that is not drawn.
            if (world.Away.Contains(plugBody) || plug.Weight < 0.5f || plug.Depth < 0.01f || !socket.HasIntoBody)
                return;

            InFrames++;
            var points = Chain(plugBody);
            var into = socket.WorldIntoBody;
            var at = socket.WorldPos;
            var s = points.Select(p => Vector3.Dot(p - at, into)).ToArray();

            // The tip on the body's side of the entrance.
            if (-s[^1] > 0.005f)
            {
                TipOut++;
                if (-s[^1] > WorstTipOut)
                    (WorstTipOut, WorstWhere) = (-s[^1], $"tip {-s[^1] * 100f:F1} cm outside at frame {frame} ({seconds:F2} s)");
            }

            // Through the opening: where it goes from outside to inside, within the opening of the spot. A first bone
            // inside already has nothing to go through.
            if (s[0] > 0f)
                return;

            var crossed = -1;
            for (var i = 0; i + 1 < points.Length; i++)
            {
                if (s[i] <= 0f && s[i + 1] > 0f)
                {
                    crossed = i;
                    break;
                }
            }

            var wide = float.MaxValue;
            var fromBase = float.MaxValue;
            if (crossed >= 0)
            {
                var f = s[crossed] / (s[crossed] - s[crossed + 1]);
                var crossing = Vector3.Lerp(points[crossed], points[crossed + 1], f);
                wide = Vector3.Distance(crossing, at);
                fromBase = Vector3.Distance(crossing, points[0]);
                for (var j = crossed + 2; j < points.Length; j++)
                {
                    if (s[j] < -0.005f)
                    {
                        BackOut++;
                        break;
                    }
                }
            }

            // Within the opening, or no more than its width beside it; or right at its own first bone, where the
            // animation has that up against the body beside the opening. Where the animation has the first bone so far
            // off that the plug's joints cannot turn it into the opening at all, it still goes into the body, as far
            // as they turn (counted apart, and checked by the tip and by nothing coming back out).
            if (wide > 0.015f)
                Beside++;
            if (plug.BendLimited)
                Limited++;
            if (wide > WideMost && fromBase > AtBase && !plug.BendLimited)
                Wide++;
            if (wide > WorstWide)
            {
                WorstWide = wide;
                if (WorstTipOut <= 0f)
                    WorstWhere = $"through the entrance {(wide < 1f ? $"{wide * 100f:F1} cm" : "nowhere")} from its spot at frame {frame} ({seconds:F2} s)";
            }
        }

        public string Story => $"linked {Linked}/{Frames}, in {InFrames}, drops {Drops}, takes {Takes}, least weight {LeastWeight:F2}; tip out {TipOut} (worst {WorstTipOut * 100f:F1} cm), "
                               + $"through the entrance beside the opening {Beside}, wide of it {Wide} (worst {(WorstWide < 1f ? $"{WorstWide * 100f:F1} cm" : "nowhere")}; bend limited {Limited}), back out {BackOut}; "
                               + $"in all the way: steps up to {WorstNearStep:F2}, past half {NearFlips} times; depth steps up to {WorstDepthStep:F2}; pushed along a body {Touching} frames ({TouchingLinked} linked); {WorstWhere}";
    }

    /// <summary>
    /// Both bodies made anew one after the other, overlapping, as Penumbra's "Redraw All" does to everybody: the plug
    /// keeps its socket, stays as it was in it, and is in it at full strength again the first frame both are back.
    /// </summary>
    private static void KeptThroughRedraws(T t)
    {
        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = Body(At(0.06f), 180f);
        var (world, a, b) = Scene(plugBody, body);
        world.Run(180);
        var plug = a.Plugs[0];
        var socket = b.Sockets[0];
        t.Check("redraw: in its socket to begin with", ReferenceEquals(plug.Target, socket) && plug.Weight == 1f && plug.DepthFraction > 0.3f);

        var from = world.Notes.Count;
        var shape = Chain(plugBody);
        var open = socket.Enter.Open;
        var depth = plug.DepthFraction;

        // The plug's body first, for 25 frames; ten frames in, the socket's body as well, for 22.
        var kept = true;
        var asWas = 0f;
        for (var k = 0; k < 32; k++)
        {
            if (k == 0)
                world.Away.Add(plugBody);
            if (k == 10)
                world.Away.Add(body);
            if (k == 25)
                world.Away.Remove(plugBody);
            world.Frame();
            kept &= ReferenceEquals(plug.Target, socket) && plug.Weight == 1f;

            // Its own body back and the other's not yet: it stays in the socket as it was last seen.
            if (k >= 25)
                asWas = MathF.Max(asWas, Chain(plugBody).Zip(shape, Vector3.Distance).Max());
        }

        world.Away.Remove(body);
        world.Frame();
        var back = ReferenceEquals(plug.Target, socket) && plug.Weight == 1f && plug.Solved;
        var backShape = Chain(plugBody).Zip(shape, Vector3.Distance).Max();
        var notes = world.Notes.Skip(from).ToList();
        t.Check($"redraw: through both bodies made anew it keeps its socket, at full strength ({notes.Count(n => n.Contains("let go of"))} let go, {notes.Count(n => n.Contains("\" -> "))} taken anew)",
            kept && notes.All(n => !n.Contains("let go of") && !n.Contains("\" -> ")));
        t.Check($"redraw: its own body back first, it is in the socket as it was ({asWas * 1000f:F2} mm off at the most), and so the first frame both are back ({backShape * 1000f:F2} mm)",
            asWas < 0.001f && back && backShape < 0.001f);
        t.Check($"redraw: as far in as before ({depth:F2}, now {plug.DepthFraction:F2}), the opening still open ({open:F2}, now {socket.Enter.Open:F2}), and the log says it stayed in",
            MathF.Abs(plug.DepthFraction - depth) < 0.02f && socket.Enter.Open > open * 0.9f && notes.Any(n => n.Contains("stays in")) && notes.Any(n => n.Contains("is still in")));

        // Not drawn for longer than a redraw takes: it lets go once that has lasted, as smoothly as it takes hold (its own
        // body is still drawn), and says why; back, it takes it again.
        world.Away.Add(body);
        var heldFor = 0;
        var before = Chain(plugBody);
        var leaving = 0f;
        for (var k = 0; k < 120; k++)
        {
            world.Frame();
            if (ReferenceEquals(plug.Target, socket))
                heldFor = k + 1;
            var now = Chain(plugBody);
            leaving = MathF.Max(leaving, now.Zip(before, Vector3.Distance).Max());
            before = now;
        }

        t.Check($"away for long: it lets go after {heldFor / 60f:F2} s, and says why", heldFor is >= 60 and <= 90 && plug.Target == null
                                                                                      && world.Notes.Any(n => n.Contains("let go of") && n.Contains("not drawn for")));
        var untouched = new[] { "iv_ochinko_a" }.Concat(ChainBones).All(n => Vector3.Distance(plugBody.WorldNow(n), SceneKit.Animated(plugBody, n)) < 1e-4f);
        world.Away.Remove(body);
        var taking = 0f;
        for (var k = 0; k < 60; k++)
        {
            world.Frame();
            var now = Chain(plugBody);
            taking = MathF.Max(taking, now.Zip(before, Vector3.Distance).Max());
            before = now;
        }

        t.Check($"away for long: it lets go as smoothly as it takes hold, out of the socket as it was last seen, and is then as the animation has it ({leaving * 100f:F2} cm in a frame at the most, taking hold {taking * 100f:F2} cm)",
            leaving <= 1.2f * taking && leaving < 0.02f && untouched);
        t.Check("away for long: back, it is in its socket again", ReferenceEquals(plug.Target, socket) && plug.Weight == 1f);
    }

    /// <summary>
    /// The user's evening: a thrusting animation, and a redraw of both bodies every eleven seconds. The plug never
    /// lets go, and never shows outside the body.
    /// </summary>
    private static void RedrawsDuringAThrust(T t)
    {
        foreach (var (name, move) in new[]
                 {
                     ("on the socket's line", new ThrustMove(0.03f, 0.04f, 0f, 0f, 0f)),
                     ("from 2 cm below, pitched up and down", new ThrustMove(0.03f, 0.04f, 0.02f, 10f, 10f)),
                 })
        {
            using var plugBody = PlugBody(Vector3.Zero, 0f);
            using var body = Body(At(0.06f), 180f);
            var (world, a, b) = Scene(plugBody, body);
            move.At(plugBody, 0f);
            world.Run(180);
            var watch = new EscapeWatch(world, a, b, plugBody);
            for (var k = 0; k < 35 * 60; k++)
            {
                var seconds = k / 60f;
                move.At(plugBody, seconds);

                // Every 11 s: the plug's body away for 17 frames, the socket's body for 21, the second starting 4 frames later.
                var since = k % 660;
                if (k >= 660 && since == 0)
                    world.Away.Add(plugBody);
                if (k >= 660 && since == 4)
                    world.Away.Add(body);
                if (since == 17)
                    world.Away.Remove(plugBody);
                if (since == 25)
                    world.Away.Remove(body);
                world.Frame();
                watch.Sample(k, seconds);
            }

            t.Check($"thrust and redraws, {name}: it never lets go and never shows outside the body ({watch.Story})",
                watch.Drops == 0 && watch.Takes == 0 && watch.Linked == watch.Frames && watch.TipOut == 0 && watch.Wide == 0 && watch.BackOut == 0 && watch.TouchingLinked == 0);
        }
    }

    /// <summary>
    /// The animation moves the chain about while it is in: its first bone up to the entrance and away again, from
    /// below, pitched up and down. The plug goes in through the opening every frame, its tip inside, and the way it
    /// arrives follows smoothly instead of swinging with every thrust.
    /// </summary>
    private static void AnimatedChainStaysIn(T t)
    {
        foreach (var (name, move) in new[]
                 {
                     ("on the socket's line", new ThrustMove(0.04f, 0.04f, 0f, 0f, 0f)),
                     ("2 cm below its line", new ThrustMove(0.04f, 0.04f, 0.02f, 0f, 0f)),
                     ("3 cm below, pitched up 15 degrees", new ThrustMove(0.04f, 0.04f, 0.03f, 15f, 0f)),
                     ("1 cm below, pitched 10 degrees either way", new ThrustMove(0.03f, 0.035f, 0.01f, 0f, 10f)),
                     ("3 cm below, its first bone 7 cm before to 3 cm past, pitched 10 degrees either way", new ThrustMove(0.02f, 0.05f, 0.03f, 10f, 10f)),
                 })
        {
            using var plugBody = PlugBody(Vector3.Zero, 0f);
            using var body = Body(At(0.06f), 180f);
            var (world, a, b) = Scene(plugBody, body);
            move.At(plugBody, 0f);
            world.Run(180);
            var watch = new EscapeWatch(world, a, b, plugBody);
            for (var k = 0; k < 600; k++)
            {
                move.At(plugBody, k / 60f);
                world.Frame();
                watch.Sample(k, k / 60f);
            }

            t.Check($"thrust, {name}: in through the opening every frame, its tip inside ({watch.Story})",
                watch.Drops == 0 && watch.Linked == watch.Frames && watch.TipOut == 0 && watch.Wide == 0 && watch.BackOut == 0);
        }
    }

    /// <summary>
    /// The chain never jumps from one frame to the next, however the animation moves it: what the engine does to it
    /// changes as smoothly as the animation, at any frame rate. A jump is what does not get smaller as frames come
    /// quicker: at 144 frames a second the most it changes in a frame is well under what it is at 60. Seen once the
    /// way in followed "in all the way" with a lag (the tip popped 12 cm in one frame), and where it goes in was
    /// thrown out to the side by a chain running almost along the entrance (5 to 6 cm).
    /// </summary>
    private static void NeverJumps(T t)
    {
        foreach (var (name, move) in new[]
                 {
                     ("on the socket's line", new ThrustMove(0.04f, 0.04f, 0f, 0f, 0f)),
                     ("1 cm above, pitched 5 degrees down", new ThrustMove(0.04f, 0.04f, -0.01f, -5f, 0f)),
                     ("2 cm above, pitched 10 degrees down", new ThrustMove(0.04f, 0.04f, -0.02f, -10f, 0f)),
                     ("2 cm below its line", new ThrustMove(0.04f, 0.04f, 0.02f, 0f, 0f)),
                     ("3 cm below, its first bone 7 cm before to 3 cm past, pitched 10 degrees either way", new ThrustMove(0.02f, 0.05f, 0.03f, 10f, 10f)),
                     ("its first bone 0.5 cm short, pitching 20 degrees either way", new ThrustMove(0.005f, 0f, 0f, 0f, 20f, 3f)),
                     ("its first bone 0.5 cm short and 2 cm below, pitching 20 degrees either way", new ThrustMove(0.005f, 0f, 0.02f, 0f, 20f, 3f)),
                 })
        {
            var (at60, watch) = MostInAFrame(move, 60f);
            var (at144, _) = MostInAFrame(move, 144f);
            t.Check($"no jumps, {name}: the most it changes in a frame is {at60 * 100f:F2} cm at 60 frames a second and {at144 * 100f:F2} cm at 144: it moves as smoothly as the animation",
                at60 <= 0.04f && at144 <= MathF.Max(0.6f * at60, 0.008f));
            t.Check($"no jumps, {name}: in through the opening every frame, its tip inside ({watch.Story})",
                watch.Drops == 0 && watch.Linked == watch.Frames && watch.TipOut == 0 && watch.Wide == 0 && watch.BackOut == 0);
        }
    }

    /// <summary> Plays a thrust at a frame rate, linked from the start, and measures the most the engine's change to the chain (from where the animation has it) changes in one frame, in metres. </summary>
    private static (float Most, EscapeWatch Watch) MostInAFrame(ThrustMove move, float fps)
    {
        var dt = 1f / fps;
        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = Body(At(0.06f), 180f);
        var (world, a, b) = Scene(plugBody, body);
        move.At(plugBody, 0f);
        world.Run((int)(3f * fps), dt);
        var watch = new EscapeWatch(world, a, b, plugBody);
        var names = new[] { "iv_ochinko_a" }.Concat(ChainBones).ToArray();
        Vector3[]? before = null;
        var most = 0f;
        for (var k = 0; k < (int)(5f * fps); k++)
        {
            move.At(plugBody, k * dt);
            world.Frame(dt);
            watch.Sample(k, k * dt);
            var change = names.Select(n => plugBody.WorldNow(n) - SceneKit.Animated(plugBody, n)).ToArray();
            if (before != null)
                most = MathF.Max(most, change.Zip(before, Vector3.Distance).Max());
            before = change;
        }

        return (most, watch);
    }

    /// <summary>
    /// The animation has the chain go in already, in step with the other body, its first bone at the entrance or past
    /// it: the plug takes that socket within half a second, is not pushed along the body meanwhile, and does not go
    /// for another socket further on instead.
    /// </summary>
    private static void TakenWhereTheAnimationHasIt(T t)
    {
        foreach (var (name, move, onlyFront) in new[]
                 {
                     ("in step, its first bone 1 cm before to 3 cm past", new ThrustMove(-0.01f, 0.02f, 0f, 0f, 0f), false),
                     ("held still 1 cm past", new ThrustMove(-0.01f, 0f, 0f, 0f, 0f), false),
                     ("in step from 2 cm below, pitched up 20, the front socket only", new ThrustMove(-0.01f, 0.02f, 0.02f, 20f, 0f), true),
                 })
        {
            using var plugBody = PlugBody(Vector3.Zero, 0f);
            using var body = Body(At(0.06f), 180f);
            var (world, a, b) = Scene(plugBody, body, onlyFront ? setup => setup.Sockets = setup.Sockets!.Where(x => x.Template == PartTemplates.Vagina).ToList() : null);
            var watch = new EscapeWatch(world, a, b, plugBody);
            var takenAt = -1;
            var other = 0;
            for (var k = 0; k < 300; k++)
            {
                move.At(plugBody, k / 60f);
                world.Frame();
                watch.Sample(k, k / 60f);
                if (takenAt < 0 && ReferenceEquals(a.Plugs[0].Target, b.Sockets[0]))
                    takenAt = k;
                if (a.Plugs[0].Target != null && !ReferenceEquals(a.Plugs[0].Target, b.Sockets[0]))
                    other++;
            }

            t.Check($"in step, {name}: the socket the animation has it in is taken within half a second (at frame {takenAt}), no other ({other} frames), and the body is no obstacle meanwhile ({watch.Touching} frames pushed along it, {watch.TouchNotes} times told)",
                takenAt is >= 0 and <= 30 && other == 0 && watch.Touching == 0 && watch.TouchNotes == 0 && watch.Drops == 0);
            t.Check($"in step, {name}: then in through the opening, its tip inside ({watch.Story})", watch.TipOut == 0 && watch.Wide == 0 && watch.BackOut == 0);
        }
    }

    /// <summary> A real pulling out still lets go: the bodies walk apart. And one walking past is still not taken. </summary>
    private static void RealPullOutsStillLetGo(T t)
    {
        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = Body(At(0.06f), 180f);
        var (world, a, b) = Scene(plugBody, body);
        world.Run(180);
        var plug = a.Plugs[0];
        t.Check("pulling out: in to begin with", ReferenceEquals(plug.Target, b.Sockets[0]) && plug.Weight == 1f);
        var from = world.Notes.Count;
        Glide(world, body, At, 0.06f, 0.8f, 1f);
        world.Run(150);
        t.Check($"pulling out: walked apart, it lets go and stays out ({world.Notes.Skip(from).Count(n => n.Contains("let go of"))} let go, {world.Notes.Skip(from).Count(n => n.Contains("\" -> "))} taken again)",
            plug.Target == null && plug.Weight == 0f && world.Notes.Skip(from).Count(n => n.Contains("let go of")) == 1 && world.Notes.Skip(from).All(n => !n.Contains("\" -> ")));

        // Somebody walking past at an ordinary pace, in reach for a moment: not taken.
        using var plugBody2 = PlugBody(Vector3.Zero, 0f);
        using var passer = Body(new Vector3(-0.7f, 0.05f, 0.14f), 180f);
        var (world2, a2, _) = Scene(plugBody2, passer);
        var taken = false;
        for (var k = 0; k <= 60; k++)
        {
            passer.Place(new Vector3(-0.7f + 1.4f * k / 60f, 0.05f, 0.14f), 180f, 1f);
            world2.Frame();
            taken |= a2.Plugs[0].Target != null;
        }

        world2.Run(30);
        t.Check("walking past: somebody passing close at a walk is not taken", !taken && a2.Plugs[0].Target == null);
    }

    /// <summary>
    /// Pulled out for real, and a moment later the same body is pressed against the plug elsewhere: it turned round and
    /// backed into it, or came back a little lower. The free plug folds against it as against anybody, the body it just
    /// left included: only a socket it is about to take, or could take, makes a body no obstacle.
    /// </summary>
    private static void FoldsAgainstTheBodyItLeft(T t)
    {
        foreach (var (name, heading) in new[] { ("backs into it", 0f), ("comes back lower, facing it", 180f) })
        {
            foreach (var after in new[] { 0.2f, 1f })
            {
                using var plugBody = PlugBody(Vector3.Zero, 0f);
                using var body = Body(At(0.06f), 180f);
                var (world, a, b) = Scene(plugBody, body, setup => setup.Sockets = setup.Sockets!.Where(x => x.Template == PartTemplates.Vagina).ToList());
                world.Run(180);
                var plug = a.Plugs[0];
                var linked = ReferenceEquals(plug.Target, b.Sockets[0]);
                Glide(world, body, At, 0.06f, 0.5f, 0.3f);
                for (var k = 0; k < 120 && plug.Target != null; k++)
                    world.Frame();
                var letGo = plug.Target == null;

                world.Run((int)(after * 60f));
                var frames = 24;
                for (var k = 0; k <= frames; k++)
                {
                    body.Place(BackAt(0.30f + (0.07f - 0.30f) * DeformMath.SmoothStep(0f, 1f, k / (float)frames)), heading, 1f);
                    world.Frame();
                }

                var inside = 0f;
                var touching = 0;
                for (var k = 0; k < 90; k++)
                {
                    world.Frame();
                    inside = MathF.Max(inside, Inside(body, Chain(plugBody), 0.015f));
                    if (plug.Touching)
                        touching++;
                }

                t.Check($"after pulling out, the same body {name} {after:0.0} s later: the plug folds against it ({inside * 1000f:F1} mm into it at the most, against it {touching} of 90 frames)",
                    linked && letGo && inside < 0.025f && touching >= 80 && plug.Target == null);
            }
        }
    }
}
