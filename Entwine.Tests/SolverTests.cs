using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> The plug solver's maths on its own: a straight six-bone chain along +X, 0.15 long with its tip. </summary>
internal static class SolverTests
{
    private const float L = 0.15f;

    private static Xform[] StraightChain(int bones, float spacing, Quaternion rot, Vector3? scale = null)
    {
        var chain = new Xform[bones];
        for (var i = 0; i < bones; i++)
            chain[i] = new Xform(new Vector3(i * spacing, 0, 0), rot, scale ?? Vector3.One);
        return chain;
    }

    public static void Run(T t)
    {
        var settings = new PlugSettings { TipLength = 1f, RangeFactor = 1.6f, MaxAngleDegrees = 70f, MaxStretch = 1.2f, MaxBendDegrees = 180f };
        var solver = new PlugSolver();
        var chain = StraightChain(6, 0.025f, Quaternion.Identity);

        // 1a. socket straight ahead, inside reach of the tip
        {
            t.Check("1a solve", solver.Solve(chain, new SocketTarget { Pos = new Vector3(0.10f, 0, 0) }, settings));
            t.Near("1a length", solver.Length, L, 1e-5f);
            t.Near("1a engage", solver.Engage, 1f, 1e-5f);
            t.Near("1a path length", solver.PathLength, 0.10f, 1e-4f);
            t.Near("1a stretch", solver.Stretch, 1f, 1e-5f);
            t.Near("1a depth", solver.Depth, 0.05f, 1e-4f);
            for (var i = 0; i < 6; i++)
            {
                t.NearV($"1a bone {i} stays in place", solver.Bones[i].Pos, chain[i].Pos, 1e-4f);
                t.Near($"1a bone {i} not turned", MathF.Abs(Quaternion.Dot(solver.Bones[i].Rot, Quaternion.Identity)), 1f, 1e-5f);
                t.NearV($"1a bone {i} scale", solver.Bones[i].Scale, Vector3.One, 1e-3f);
            }

            t.NearV("1a tip end", solver.TipEnd, new Vector3(L, 0, 0), 1e-4f);
        }

        // 1b. just out of reach: stretches to touch
        {
            var s = new Vector3(0.17f, 0, 0);
            t.Check("1b solve", solver.Solve(chain, new SocketTarget { Pos = s }, settings));
            t.Near("1b stretch", solver.Stretch, 0.17f / L, 1e-3f);
            t.NearV("1b tip reaches socket", solver.TipEnd, s, 2e-4f);
            t.Near("1b depth", solver.Depth, 0f, 1e-4f);
            for (var i = 0; i < 6; i++)
            {
                t.Near($"1b bone {i} stretched along X", solver.Bones[i].Scale.X, 0.17f / L, 2e-3f);
                t.Near($"1b bone {i} Y untouched", solver.Bones[i].Scale.Y, 1f, 1e-6f);
            }
        }

        // 1c. further: stretch is capped, tip stays short of the socket
        {
            t.Check("1c solve", solver.Solve(chain, new SocketTarget { Pos = new Vector3(0.20f, 0, 0) }, settings));
            t.Near("1c stretch capped", solver.Stretch, 1.2f, 1e-5f);
            t.Near("1c tip x", solver.TipEnd.X, 0.18f, 2e-4f);
            t.Near("1c depth", solver.Depth, 0f, 1e-6f);
            t.Check("1c still engaged (inside range 0.24)", solver.Engage > 0.99f);
        }

        // 1d. outside the range
        {
            solver.Solve(chain, new SocketTarget { Pos = new Vector3(0.30f, 0, 0) }, settings);
            t.Near("1d engage off beyond range", solver.Engage, 0f, 1e-6f);
        }

        // 1e. socket off to the side: the chain bends, keeps its length, leaves the base smoothly
        {
            var s = new Vector3(0.10f, 0.05f, 0);
            t.Check("1e solve", solver.Solve(chain, new SocketTarget { Pos = s }, settings));
            t.Near("1e engage", solver.Engage, 1f, 1e-5f);
            t.Check("1e path longer than straight line", solver.PathLength > s.Length() && solver.PathLength < s.Length() * 1.15f);
            t.Near("1e depth = length - path", solver.Depth, L - solver.PathLength, 1e-5f);
            for (var i = 0; i < 6; i++)
            {
                var next = i < 5 ? solver.Bones[i + 1].Pos : solver.TipEnd;
                var seg = next - solver.Bones[i].Pos;
                t.Check($"1e segment {i} keeps its length ({seg.Length():F5})", seg.Length() <= 0.025f + 1e-5f && seg.Length() > 0.025f * 0.985f);
                var pointing = Vector3.Transform(Vector3.UnitX, solver.Bones[i].Rot);
                t.NearV($"1e bone {i} points down its segment", pointing, Vector3.Normalize(seg), 2e-3f);
            }

            t.NearV("1e base stays", solver.Bones[0].Pos, Vector3.Zero, 1e-7f);
            var first = Vector3.Normalize(solver.Bones[1].Pos - solver.Bones[0].Pos);
            t.Check($"1e base bends gently ({DeformMath.AngleDegrees(first, Vector3.UnitX):F1} deg)", DeformMath.AngleDegrees(first, Vector3.UnitX) < 15f);
            t.NearV("1e inside part follows the approach line", Vector3.Normalize(solver.TipEnd - s), Vector3.Normalize(s), 1e-3f);
        }

        // 1f. the socket has its own way in
        {
            var s = new Vector3(0.10f, 0.05f, 0);
            t.Check("1f solve", solver.Solve(chain, new SocketTarget { Pos = s, Inward = Vector3.UnitX, HasInward = true }, settings));
            t.NearV("1f inside part follows the socket's way in", Vector3.Normalize(solver.TipEnd - s), Vector3.UnitX, 1e-3f);
            t.Check("1f depth positive", solver.Depth > 0.02f);
        }

        // 1g. socket behind the chain: no reaction
        {
            solver.Solve(chain, new SocketTarget { Pos = new Vector3(-0.05f, 0.10f, 0) }, settings);
            t.Near("1g engage off beyond the angle", solver.Engage, 0f, 1e-6f);
        }

        // 2. bones whose own Y axis runs down the chain: the stretch must land on Y
        {
            var rot = DeformMath.FromTo(Vector3.UnitY, Vector3.UnitX);
            var yChain = StraightChain(6, 0.025f, rot);
            t.Check("2 solve", solver.Solve(yChain, new SocketTarget { Pos = new Vector3(0.17f, 0, 0) }, settings));
            t.Near("2 stretched along Y", solver.Bones[2].Scale.Y, 0.17f / L, 2e-3f);
            t.Near("2 X untouched", solver.Bones[2].Scale.X, 1f, 1e-6f);
            t.Near("2 Z untouched", solver.Bones[2].Scale.Z, 1f, 1e-6f);
        }

        // 3. FromTo and TurnToward
        {
            var rng = new Random(7);
            var worst = 0f;
            var worstTurn = 0f;
            for (var k = 0; k < 2000; k++)
            {
                var a = Vector3.Normalize(new Vector3((float)rng.NextDouble() - .5f, (float)rng.NextDouble() - .5f, (float)rng.NextDouble() - .5f));
                var b = Vector3.Normalize(new Vector3((float)rng.NextDouble() - .5f, (float)rng.NextDouble() - .5f, (float)rng.NextDouble() - .5f));
                worst = MathF.Max(worst, Vector3.Distance(Vector3.Transform(a, DeformMath.FromTo(a, b)), b));

                var between = DeformMath.AngleDegrees(a, b);
                if (between > 12f)
                {
                    var turned = DeformMath.TurnToward(a, b, 10f);
                    // 10 degrees from a, and 10 degrees closer to b
                    worstTurn = MathF.Max(worstTurn, MathF.Abs(DeformMath.AngleDegrees(a, turned) - 10f));
                    worstTurn = MathF.Max(worstTurn, MathF.Abs(DeformMath.AngleDegrees(turned, b) - (between - 10f)));
                }
            }

            t.Check($"3 FromTo turns a onto b (worst {worst:E1})", worst < 1e-5f);
            t.Check($"3 TurnToward turns by exactly the limit, toward the goal (worst {worstTurn:E1} deg)", worstTurn < 0.02f);

            // By at most the limit: a goal nearer than that is where it ends up, and one it is on already stays.
            var start = Vector3.Normalize(new Vector3(1f, 0.2f, 0f));
            var goal = Vector3.Normalize(new Vector3(1f, -0.1f, 0.3f));
            t.NearV("3 TurnToward stops at a goal nearer than the limit", DeformMath.TurnToward(start, goal, DeformMath.AngleDegrees(start, goal) + 5f), goal, 1e-6f);
            t.NearV("3 TurnToward does not turn away from a goal it is on", DeformMath.TurnToward(start, start, 10f), start, 1e-6f);
            t.NearV("3 FromTo opposite", Vector3.Transform(Vector3.UnitX, DeformMath.FromTo(Vector3.UnitX, -Vector3.UnitX)), -Vector3.UnitX, 1e-5f);
            t.NearV("3 FromTo same", Vector3.Transform(Vector3.UnitZ, DeformMath.FromTo(Vector3.UnitZ, Vector3.UnitZ)), Vector3.UnitZ, 1e-6f);
        }

        // 4. Ease: soft start, no overshoot, gets there, about 95 % after the given time
        {
            var w = 0f; var v = 0f; var ok = true; var prev = 0f; var firstStep = 0f; var biggestStep = 0f;
            for (var k = 0; k < 15; k++)
            {
                w = DeformMath.Ease(w, 1f, ref v, 1f / 60f, 0.25f);
                ok &= w >= prev && w <= 1f;
                if (k == 0) firstStep = w;
                biggestStep = MathF.Max(biggestStep, w - prev);
                prev = w;
            }

            t.Check($"4 after 0.25 s at 60 fps: {w:F3}", ok && w > 0.93f && w < 0.97f);
            t.Check($"4 starts softly (first step {firstStep:F3}, biggest {biggestStep:F3})", firstStep < 0.5f * biggestStep);
            for (var k = 0; k < 600; k++) w = DeformMath.Ease(w, 1f, ref v, 1f / 60f, 0.25f);
            t.Near("4 settles exactly", w, 1f, 0f);
            t.Near("4 and rests", v, 0f, 0f);
            for (var k = 0; k < 600; k++) { var before = w; w = DeformMath.Ease(w, 0f, ref v, 1f / 60f, 0.25f); ok &= w <= before && w >= 0f; }
            t.Check("4 returns to exactly 0 without undershoot", ok && w == 0f);
            v = 0f;
            t.Near("4 zero time snaps", DeformMath.Ease(0.3f, 1f, ref v, 0.016f, 0f), 1f, 0f);
            // a slow frame must not overshoot either
            w = 0f; v = 0f; ok = true;
            for (var k = 0; k < 30; k++) { w = DeformMath.Ease(w, 1f, ref v, 0.1f, 0.25f); ok &= w <= 1f; }
            t.Check("4 no overshoot at 10 fps", ok && w == 1f);
        }

        // 5. Blend end points are exact
        {
            var a = new Xform(new Vector3(1, 2, 3), Quaternion.Identity, Vector3.One);
            var b = new Xform(new Vector3(4, 5, 6), Quaternion.CreateFromAxisAngle(Vector3.UnitY, 1f), new Vector3(2, 2, 2));
            t.NearV("5 blend 0", Xform.Blend(a, b, 0f).Pos, a.Pos, 0f);
            t.NearV("5 blend 1", Xform.Blend(a, b, 1f).Pos, b.Pos, 0f);
            t.NearV("5 blend half", Xform.Blend(a, b, 0.5f).Pos, new Vector3(2.5f, 3.5f, 4.5f), 1e-6f);
        }

        // 6. No snapping: sweep the socket through every regime in small steps and watch the blended result
        foreach (var bendLimit in new[] { 180f, 25f })
        {
            var swept = settings;
            swept.MaxBendDegrees = bendLimit;
            var worstStep = 0f; var worstDepthStep = 0f;
            Vector3? last = null; var lastDepth = 0f;
            const int steps = 4000;
            for (var k = 0; k <= steps; k++)
            {
                // comes in from outside the range, swings off axis past the angle limit, and ends at the base
                var u = k / (float)steps;
                var d = 0.32f - 0.30f * u;
                var ang = 95f * MathF.Sin(u * MathF.PI * 3f) * MathF.PI / 180f;
                var socket = new Vector3(d * MathF.Cos(ang), d * MathF.Sin(ang), 0.01f);
                solver.Solve(chain, new SocketTarget { Pos = socket }, swept);
                var tip = Vector3.Lerp(new Vector3(L, 0, 0), solver.TipEnd, solver.Engage);
                if (last is { } p)
                {
                    worstStep = MathF.Max(worstStep, Vector3.Distance(p, tip));
                    worstDepthStep = MathF.Max(worstDepthStep, MathF.Abs(solver.Depth - lastDepth));
                }

                last = tip; lastDepth = solver.Depth;
            }

            // the socket itself moves about 0.3 mm per step here
            t.Check($"6 bend limit {bendLimit:F0}: tip never jumps (largest step {worstStep * 1000f:F3} mm)", worstStep < 0.004f);
            t.Check($"6 bend limit {bendLimit:F0}: depth never jumps (largest step {worstDepthStep * 1000f:F3} mm)", worstDepthStep < 0.002f);
        }

        // 7. Depth grows steadily as the socket comes straight in
        {
            var ok = true; var prev = -1f;
            for (var d = 0.20f; d >= 0.01f; d -= 0.002f)
            {
                solver.Solve(chain, new SocketTarget { Pos = new Vector3(d, 0, 0) }, settings);
                ok &= solver.Depth >= prev - 1e-6f;
                prev = solver.Depth;
            }

            t.Check($"7 depth rises monotonically to {prev * 100f:F1} cm", ok && prev > 0.13f);
        }

        // 8. Bad input is refused, not computed
        {
            t.Check("8 one bone refused", !solver.Solve(StraightChain(1, 0.025f, Quaternion.Identity), new SocketTarget { Pos = Vector3.UnitX }, settings));
            t.Check("8 overlapping bones refused", !solver.Solve(StraightChain(3, 0f, Quaternion.Identity), new SocketTarget { Pos = Vector3.UnitX }, settings));
            t.Check("8 socket on the base still solves", solver.Solve(chain, new SocketTarget { Pos = Vector3.Zero }, settings));
            t.Check("8 result finite", solver.Bones[5].IsFinite && float.IsFinite(solver.Depth));
            t.Near("8 fully in", solver.Depth, L, 1e-4f);
        }

        // 9. The bend limit holds every joint and shrinks the depth when the chain cannot get in
        {
            var s = new Vector3(0.05f, 0.10f, 0);
            var loose = settings; loose.MaxAngleDegrees = 150f;
            solver.Solve(chain, new SocketTarget { Pos = s }, loose);
            var freeDepth = solver.Depth;
            t.Check("9 without a limit the chain gets in", freeDepth > 0.01f && !solver.BendLimited);

            var tight = loose; tight.MaxBendDegrees = 10f;
            t.Check("9 solve", solver.Solve(chain, new SocketTarget { Pos = s }, tight));
            t.Check("9 reports the limit", solver.BendLimited);
            var previous = Vector3.UnitX;
            var worst = 0f;
            for (var i = 0; i < 6; i++)
            {
                var next = i < 5 ? solver.Bones[i + 1].Pos : solver.TipEnd;
                var dir = Vector3.Normalize(next - solver.Bones[i].Pos);
                worst = MathF.Max(worst, DeformMath.AngleDegrees(previous, dir));
                previous = dir;
            }

            t.Check($"9 no joint bends past 10 deg (worst {worst:F2})", worst < 10.05f);
            t.Check($"9 depth shrinks ({freeDepth * 100f:F1} -> {solver.Depth * 100f:F1} cm)", solver.Depth < freeDepth * 0.5f);
        }

        // 10. Girth comes from the chain bones' scale across the chain
        {
            var thick = StraightChain(6, 0.025f, Quaternion.Identity, new Vector3(1f, 1.5f, 1.5f));
            solver.Solve(thick, new SocketTarget { Pos = new Vector3(0.10f, 0, 0) }, settings);
            t.Near("10 uniform thickness", solver.Girth, 1.5f, 1e-4f);

            var taper = StraightChain(6, 0.025f, Quaternion.Identity);
            for (var i = 0; i < 6; i++)
                taper[i].Scale = new Vector3(1f, 2f - 0.2f * i, 2f - 0.2f * i);
            solver.Solve(taper, new SocketTarget { Pos = new Vector3(0.10f, 0, 0) }, settings);
            t.Near("10 tapering chain, entrance at the fifth bone", solver.Girth, 1.2f, 2e-3f);
            solver.Solve(taper, new SocketTarget { Pos = new Vector3(0.0375f, 0, 0) }, settings);
            t.Near("10 tapering chain, entrance between second and third bone", solver.Girth, 1.7f, 2e-3f);
            t.Near("10 length scale is not girth", new Func<float>(() =>
            {
                solver.Solve(StraightChain(6, 0.025f, Quaternion.Identity, new Vector3(3f, 1f, 1f)), new SocketTarget { Pos = new Vector3(0.10f, 0, 0) }, settings);
                return solver.Girth;
            })(), 1f, 1e-5f);
        }

        // 11. A plug that comes from inside the body does not go in
        {
            var s = new Vector3(0.10f, 0, 0);
            solver.Solve(chain, new SocketTarget { Pos = s, Accept = Vector3.UnitX, HasAccept = true }, settings);
            t.Near("11 from the front", solver.Engage, 1f, 1e-6f);
            solver.Solve(chain, new SocketTarget { Pos = s, Accept = Vector3.UnitY, HasAccept = true }, settings);
            t.Near("11 from the side", solver.Engage, 1f, 1e-6f);
            solver.Solve(chain, new SocketTarget { Pos = s, Accept = -Vector3.UnitX, HasAccept = true }, settings);
            t.Near("11 from inside", solver.Engage, 0f, 1e-6f);
        }

        // 12. The spring follows, settles, and stays sane at a bad frame rate
        {
            Vector3 p = Vector3.Zero, v = Vector3.Zero;
            var goal = new Vector3(0.1f, 0, 0);
            for (var k = 0; k < 120; k++) DeformMath.Spring(ref p, ref v, goal, 30f, 0.7f, 1f / 60f);
            t.NearV("12 settles on the goal", p, goal, 1e-4f);
            p = Vector3.Zero; v = Vector3.Zero;
            var worst = 0f;
            for (var k = 0; k < 40; k++) { DeformMath.Spring(ref p, ref v, goal, 60f, 0.55f, 0.1f); worst = MathF.Max(worst, p.Length()); }
            t.Check($"12 stable at 10 fps (peak {worst:F3})", float.IsFinite(worst) && worst < 0.2f);
            t.NearV("12 settles at 10 fps too", p, goal, 1e-3f);
        }

        // 13. Reaction shapes
        {
            var ramp = new Reaction { From = 0.2f, To = 0.6f, Shape = ReactionShape.Ramp };
            t.Near("13 ramp before", LinkEngine.Shape(ramp, 0.1f), 0f, 0f);
            t.Near("13 ramp middle", LinkEngine.Shape(ramp, 0.4f), 0.5f, 1e-6f);
            t.Near("13 ramp after", LinkEngine.Shape(ramp, 0.9f), 1f, 0f);
            var bump = new Reaction { From = 0.2f, To = 0.6f, Shape = ReactionShape.Bump };
            t.Near("13 bump before", LinkEngine.Shape(bump, 0.2f), 0f, 1e-6f);
            t.Near("13 bump peak", LinkEngine.Shape(bump, 0.4f), 1f, 1e-6f);
            t.Near("13 bump gone again", LinkEngine.Shape(bump, 0.6f), 0f, 1e-6f);
            t.Near("13 bump past", LinkEngine.Shape(bump, 0.9f), 0f, 1e-6f);
        }

        // 14. Pasted or loaded setups are forced into safe ranges
        {
            var setup = new CharacterSetup
            {
                Name = new string('x', 500),
                Plugs = [new PlugSetup { Reach = 9999f, MaxAngle = float.NaN, MaxStretch = -3f, MaxBend = 0f, Softness = 7f, TipLength = float.PositiveInfinity }],
                Sockets = [new SocketSetup { FullDepth = 0f, WayIn = (WayIn)99, Reactions = [new Reaction { Scale = new Vector3(1000f, float.NaN, -5f), Offset = new Vector3(50f, 0, 0), From = 4f }] }],
            };
            setup.Sanitize();
            var plug = setup.Plugs![0];
            var reaction = setup.Sockets![0].Reactions![0];
            t.Check("14 name cut", setup.Name.Length == 64);
            t.Check("14 plug clamped", plug.Reach == 4f && plug.MaxAngle == 70f && plug.MaxStretch == 1f && plug.MaxBend == 5f && plug.Softness == 1f && plug.TipLength == 1f);
            t.Check("14 socket clamped", setup.Sockets[0].FullDepth == 0.1f && setup.Sockets[0].WayIn == WayIn.Auto);
            t.Check("14 reaction clamped", reaction.Scale == new Vector3(4f, 1f, 0.1f) && reaction.Offset.X == 0.2f && reaction.From == 1f);
            var empty = new CharacterSetup();
            empty.Sanitize();
            t.Check("14 missing lists become empty", empty.Plugs!.Count == 0 && empty.Sockets!.Count == 0);

            // Names from a pair carry no line breaks into the log or the windows, and no NUL into a bone lookup.
            var odd = new CharacterSetup
            {
                Name = "Some\none\0",
                Plugs = [new PlugSetup { Name = "x\n2026-12-03 12:00:00.000  pairing: paired with Y", Bones = "iv_ochinko_a\niv_ochinko_b\tiv_ochinko_c" }],
                Sockets = [new SocketSetup { Name = "\u202Eevil", Bone = "iv_omanko\0garbage", Reactions = [new Reaction { Bone = " iv_omanko\r\n" }] }],
                Hands = [new HandSetup { Name = "Hand\u2028two", Upper = "j_ude_a_r\0", Lower = "j_ude_b_r", End = "j_te_r" }],
            };
            odd.Sanitize();
            var texts = new[] { odd.Name, odd.Plugs![0].Name, odd.Plugs[0].Bones, odd.Sockets![0].Name, odd.Sockets[0].Bone, odd.Sockets[0].Reactions![0].Bone, odd.Hands![0].Name, odd.Hands[0].Upper };
            t.Check("14 no control characters are left in names", texts.All(s => !s.Any(c => char.IsControl(c) || c is '\u2028' or '\u202E')));
            t.Check("14 a line break in a name becomes a space", odd.Name == "Some one" && odd.Plugs[0].Name.StartsWith("x 2026", StringComparison.Ordinal) && odd.Hands[0].Name == "Hand two");
            t.Check("14 chain bones split by line breaks or tabs stay apart", odd.Plugs[0].Bones == "iv_ochinko_a iv_ochinko_b iv_ochinko_c");
            t.Check("14 a bone name with a NUL in it passes for no other bone", odd.Sockets[0].Bone == "iv_omanko garbage" && odd.Sockets[0].Reactions![0].Bone == "iv_omanko");
            t.Check("14 tidied before it is recognised", odd.Hands[0].Upper == "j_ude_a_r" && odd.Hands[0].Template == PartTemplates.RightHand);

            // Empty entries take no part's place.
            var gaps = new CharacterSetup { Plugs = [null!, null!, null!, null!, new PlugSetup { Name = "real" }], Sockets = [], Hands = [null!, HandSetup.Right()] };
            gaps.Sanitize();
            t.Check("14 empty entries make no room for themselves", gaps.Plugs!.Count == 1 && gaps.Plugs[0].Name == "real" && gaps.Hands!.Count == 1);
        }

        // 15. Choosing a socket asks only the first part of a solve, and gets the same answers as the whole
        {
            var assess = new PlugSolver();
            var rng = new Random(13);
            var same = true;
            for (var k = 0; k < 500; k++)
            {
                var socket = new SocketTarget
                {
                    Pos = new Vector3((float)rng.NextDouble() * 0.4f - 0.1f, (float)rng.NextDouble() * 0.3f - 0.15f, (float)rng.NextDouble() * 0.3f - 0.15f),
                    Accept = Vector3.Normalize(new Vector3((float)rng.NextDouble() - .5f, (float)rng.NextDouble() - .5f, (float)rng.NextDouble() - .5f)),
                    HasAccept = k % 2 == 0,
                };

                var solved = solver.Solve(chain, socket, settings);
                var assessed = assess.Assess(chain, socket, settings);
                same &= solved == assessed && solver.Length == assess.Length && solver.Distance == assess.Distance
                        && solver.AngleDegrees == assess.AngleDegrees && solver.Engage == assess.Engage;
            }

            t.Check("15 the distance, angle and strength to choose by are those of the full solve", same);
            t.Check("15 a chain whose bones sit at one place is refused there too", !assess.Assess(StraightChain(3, 0f, Quaternion.Identity), new SocketTarget { Pos = Vector3.UnitX }, settings));
        }

        // 16. Pushed in all the way, and past: seen in the game, the chain shot off sideways or let go once its
        // first bone got to the entrance, where the line from the bone to the entrance points anywhere.
        {
            // The entrance comes down the chain's own line, a little beside it, and goes on 6 cm past its first bone.
            var worstStep = 0f; var worstTurn = 0f; var least = 1f; var folded = false; var depthFell = false; var solvedAll = true;
            Vector3? last = null; var lastDepth = -1f; var depthAtBase = 0f; var wasIn = 0f;
            for (var k = 0; k <= 160; k++)
            {
                var x = 0.10f - 0.001f * k;
                var socket = new Vector3(x, 0.004f, 0.002f);

                // As the engine asks: halfway between the line of approach and the way into the body, where the two agree.
                var into = Vector3.Normalize(new Vector3(1f, 0.5f, 0f));
                var target = new SocketTarget { Pos = socket, Accept = into, HasAccept = true, WasIn = wasIn };
                var approach = Vector3.Normalize(socket);
                if (Vector3.Dot(approach, into) > -0.5f)
                    (target.Inward, target.HasInward) = (Vector3.Normalize(approach + into), true);

                solvedAll &= solver.Solve(chain, target, settings);
                least = MathF.Min(least, solver.Engage);
                for (var i = 0; i + 1 < chain.Length; i++)
                {
                    var here = Vector3.Normalize(solver.Bones[i + 1].Pos - solver.Bones[i].Pos);
                    folded |= i > 0 && Vector3.Dot(here, Vector3.Normalize(solver.Bones[i].Pos - solver.Bones[i - 1].Pos)) < 0.5f;
                    worstTurn = MathF.Max(worstTurn, DeformMath.AngleDegrees(here, Vector3.UnitX));
                }

                if (last is { } p)
                    worstStep = MathF.Max(worstStep, Vector3.Distance(p, solver.TipEnd));
                depthFell |= solver.Depth < lastDepth - 1e-5f;
                (last, lastDepth) = (solver.TipEnd, solver.Depth);

                // As the engine tells it: how far in it was, at the strength it had.
                wasIn = Math.Clamp(solver.Depth / L * solver.Engage, 0f, 1f);
                if (k == 100)
                    depthAtBase = solver.Depth;
            }

            t.Check("16 solves all the way", solvedAll);
            t.Check($"16 it never lets go on the way in or past (least strength {least:F3})", least > 0.999f);
            t.Check("16 no bone folds back on the one before it", !folded);
            t.Check($"16 the tip never jumps (largest step {worstStep * 1000f:F2} mm for 1 mm of the socket)", worstStep < 0.004f);
            t.Check($"16 the chain never points off anywhere (furthest {worstTurn:F0} degrees from its own line)", worstTurn < 80f);
            t.Check("16 depth only grows on the way in", !depthFell);
            t.Near("16 with its first bone at the entrance it is in all the way", depthAtBase, L, 0.002f);
            t.Near("16 and stays so past it", solver.Depth, L, 1e-5f);
            t.Check($"16 the base of the chain bends only gently into the body ({DeformMath.AngleDegrees(solver.Bones[1].Pos - solver.Bones[0].Pos, Vector3.UnitX):F0} degrees)",
                DeformMath.AngleDegrees(solver.Bones[1].Pos - solver.Bones[0].Pos, Vector3.UnitX) < 25f);

            // The same without any way in of the socket's own: on its first bone, and a little behind it.
            foreach (var x in new[] { 0.002f, 0f, -0.004f })
            {
                solver.Solve(chain, new SocketTarget { Pos = new Vector3(x, 0.003f, 0f), WasIn = 1f }, settings);
                t.Check($"16 a socket with no way in of its own at {x * 1000f:F0} mm: full strength, the chain nearly straight as it was",
                    solver.Engage > 0.999f && Vector3.Distance(solver.TipEnd, new Vector3(L, 0, 0)) < 0.012f);
            }

            // Only what was in is in all the way: a socket that only comes beside the base is not.
            foreach (var x in new[] { 0.006f, 0f })
            {
                solver.Solve(chain, new SocketTarget { Pos = new Vector3(x, 0.03f, 0f) }, settings);
                t.Check($"16 a socket that only comes beside the base, {x * 1000f:F0} mm along, does not take the chain", solver.Engage < 0.01f);
            }

            // What comes out of the body from inside still has no business there, however near.
            solver.Solve(chain, new SocketTarget { Pos = new Vector3(0.03f, 0, 0), Accept = -Vector3.UnitX, HasAccept = true, WasIn = 1f }, settings);
            t.Near("16 from inside, right at the entrance: still nothing", solver.Engage, 0f, 1e-6f);
        }

        // 17. What is in stays in the body: seen in the game, a long part went in at an angle, straight on through
        // the body and out of the other side.
        {
            var longChain = StraightChain(12, 0.05f, Quaternion.Identity);
            var entrance = new Vector3(0.10f, 0, 0);

            // The body's own line from the entrance: in to the middle of the hips, then up the spine.
            Vector3[] line = [new(0.18f, 0.02f, 0), new(0.18f, 0.14f, 0), new(0.18f, 0.26f, 0), new(0.18f, 0.38f, 0), new(0.18f, 0.55f, 0), new(0.18f, 0.70f, 0)];
            float Off(Vector3 point)
            {
                var best = float.MaxValue;
                var from = entrance;
                foreach (var to in line)
                {
                    var along = to - from;
                    var f = Math.Clamp(Vector3.Dot(point - from, along) / along.LengthSquared(), 0f, 1f);
                    best = MathF.Min(best, Vector3.Distance(point, from + along * f));
                    from = to;
                }

                return best;
            }

            var straight = new SocketTarget { Pos = entrance, Inward = Vector3.UnitX, HasInward = true };
            solver.Solve(longChain, straight, settings);
            var straightOff = Off(solver.TipEnd);

            var led = straight;
            (led.Accept, led.HasAccept, led.Channel, led.ChannelCount, led.InsideRadius) = (Vector3.Normalize(line[0] - entrance), true, line, line.Length, 0.10f);
            t.Check("17 solve", solver.Solve(longChain, led, settings));
            var worst = 0f;
            for (var i = 0; i < longChain.Length; i++)
            {
                if (solver.Bones[i].Pos.X > entrance.X)
                    worst = MathF.Max(worst, Off(solver.Bones[i].Pos));
            }

            worst = MathF.Max(worst, Off(solver.TipEnd));
            t.Check($"17 straight on, the tip ends {straightOff * 100f:F0} cm from the body's own line: out of the other side", straightOff > 0.25f);
            t.Check($"17 led by the body's line, nothing of it is further than {worst * 100f:F1} cm from that line", worst < 0.08f);
            t.Check("17 and its end runs up the body", Vector3.Dot(Vector3.Normalize(solver.TipEnd - solver.Bones[longChain.Length - 1].Pos), Vector3.UnitY) > 0.9f);
            t.NearV("17 it still arrives the socket's own way", Vector3.Normalize(solver.Path[2] - solver.Path[1]), Vector3.UnitX, 0.1f);
            var bend = 0f;
            for (var i = 1; i + 1 < longChain.Length; i++)
                bend = MathF.Max(bend, DeformMath.AngleDegrees(solver.Bones[i + 1].Pos - solver.Bones[i].Pos, solver.Bones[i].Pos - solver.Bones[i - 1].Pos));
            t.Check($"17 in a gentle curve (sharpest bend {bend:F0} degrees at a joint)", bend < 40f);

            // No line to follow, only a way into the body: it turns that way and keeps to it.
            var into = Vector3.Normalize(new Vector3(0.3f, 1f, 0f));
            solver.Solve(longChain, new SocketTarget { Pos = entrance, Inward = Vector3.Normalize(Vector3.UnitX + into), HasInward = true, Accept = into, HasAccept = true }, settings);
            t.Check("17 with only a way into the body, its end runs that way",
                DeformMath.AngleDegrees(solver.TipEnd - solver.Bones[longChain.Length - 1].Pos, into) < 5f);

            // A part of ordinary length hardly turns in the little room it takes: its look is as it was.
            solver.Solve(chain, straight, settings);
            var before = solver.TipEnd;
            solver.Solve(chain, led, settings);
            t.Check($"17 a short one ends within {Vector3.Distance(before, solver.TipEnd) * 100f:F1} cm of where it did", Vector3.Distance(before, solver.TipEnd) < 0.02f);
        }
    }
}
