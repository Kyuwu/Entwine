using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> Two real bodies of a saved scene stood face to face for a kiss, whatever they did when they were saved. </summary>
    private sealed unsafe class RealKiss : IDisposable
    {
        public World World = null!;
        public FakeCharacter Small = null!, Tall = null!;
        public Member Low = null!, High = null!;
        private SavedScene scene = null!;
        private SavedBody lowBody = null!, highBody = null!;
        private float apart, lowScale, highScale;

        /// <summary> How far down the tall one stands all the time, in metres: as poses that put two hips at one height have it. </summary>
        public float Lowered;

        public static RealKiss Make(string folder, string small, string tall, float apart, float lowScale, float highScale, bool hugs, bool joined)
        {
            var kiss = new RealKiss { scene = ReadScene(folder), apart = apart, lowScale = lowScale, highScale = highScale };
            kiss.lowBody = kiss.scene.Bodies.First(b => b.Label.Contains(small, StringComparison.OrdinalIgnoreCase));
            kiss.highBody = kiss.scene.Bodies.First(b => b.Label.Contains(tall, StringComparison.OrdinalIgnoreCase));
            (kiss.Small, kiss.Tall) = (FakeOf(kiss.lowBody), FakeOf(kiss.highBody));
            kiss.World = new World { HandsEnabled = true, Reactions = true };
            kiss.World.Engine.AllowAdult = true;
            kiss.World.Engine.AllowActs = true;
            kiss.Low = kiss.World.Add(kiss.Small, "Small", kiss.lowBody.Setup);
            kiss.High = kiss.World.Add(kiss.Tall, "Tall", kiss.highBody.Setup);
            (kiss.Low.IsLocal, kiss.High.Kin) = (true, Kin.Pair);
            foreach (var member in new[] { kiss.Low, kiss.High })
            {
                (member.Setup.Kiss, member.Setup.Hugs, member.Setup.Holding, member.Setup.HugBehind, member.Setup.HugSide) = (true, hugs, false, false, false);
                foreach (var hand in member.Setup.Hands ?? [])
                    (hand.Enabled, hand.Touch, hand.PinTo) = (true, false, string.Empty);
                PartTemplates.SetTongueGives(member.Setup, false);
                PartTemplates.SetMouthTakes(member.Setup, false);
                if (!joined)
                    (member.Setup.Plugs, member.Setup.Sockets) = ([], []);
            }

            kiss.Low.Setup.Plugs = [];
            if (joined)
                kiss.High.Setup.Sockets = [];
            kiss.Stand(0f, 0f);
            kiss.World.Run(2);
            kiss.Measure(kiss.Low, kiss.lowBody);
            kiss.Measure(kiss.High, kiss.highBody);
            return kiss;
        }

        /// <summary> Stands the two, the tall one gone forward by so much and down by so much, in metres. </summary>
        public void Stand(float forward, float down)
        {
            (Small.Skel->Transform.Position, Small.Skel->Transform.Rotation, Small.Skel->Transform.Scale) = (Vector3.Zero, Quaternion.Identity, new Vector3(lowScale));
            (Tall.Skel->Transform.Position, Tall.Skel->Transform.Rotation, Tall.Skel->Transform.Scale)
                = (new Vector3(0f, -down - Lowered, apart - forward), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI), new Vector3(highScale));
        }

        private void Measure(Member member, SavedBody body)
        {
            var job = new SurfaceJob { Kind = body.Kind, Bind = BindOf(body), WholeSkin = true };
            foreach (var seen in body.Models)
                job.Models.Add(new SurfaceJob.ModelSeen(seen.Copy != null ? Path.Combine(scene.Folder, seen.Copy) : seen.Path, seen.GamePath.Length > 0 ? seen.GamePath : seen.Path, seen.Attributes));
            foreach (var spot in member.Spots)
            {
                var setup = spot.Setup;
                if (SurfaceRules.For(setup.Template).Kind != SurfaceRules.Kind.None)
                    job.Spots.Add(new SpotSetup { Name = setup.Name, Template = setup.Template, Bone = setup.Bone, Toward = setup.Toward, Along = setup.Along, Out = setup.Out, Depth = setup.Depth, Shift = setup.Shift, Offset = setup.Offset });
            }

            member.Surface = SurfaceWork.Run(job, path => (File.Exists(path) ? MdlGeometry.Parse(File.ReadAllBytes(path), out _) : null, "the file is not there"), TableOf(body), new List<string>());
        }

        private RaceDeform? TableOf(SavedBody body)
        {
            var file = body.Table != null && File.Exists(body.Table) ? body.Table : Path.Combine(scene.Folder, "human.pbd");
            return File.Exists(file) ? RaceDeform.Parse(File.ReadAllBytes(file), out _) : null;
        }

        /// <summary> Where a mouth is in the world by its lip bones, and the ways its face looks and stands up. </summary>
        public static (Vector3 At, Vector3 Front, Vector3 Up) MouthNow(FakeCharacter body)
        {
            var at = Vector3.Zero;
            foreach (var name in new[] { "j_f_ulip_01_l", "j_f_ulip_01_r", "j_f_dlip_01_l", "j_f_dlip_01_r" })
                at += body.WorldNow(name) * 0.25f;
            var head = body.Now("j_kao").Rot;
            var rest = body.Rest("j_kao").Rot;
            var turned = Quaternion.Normalize(new Quaternion(body.Skel->Transform.Rotation.X, body.Skel->Transform.Rotation.Y, body.Skel->Transform.Rotation.Z, body.Skel->Transform.Rotation.W) * head * Quaternion.Conjugate(rest));
            return (at, Vector3.Transform(Vector3.UnitZ, turned), Vector3.Transform(Vector3.UnitY, turned));
        }

        /// <summary> Draws both from the side, wide and close at the lips, hair left out, one row for each moment asked for. </summary>
        public (List<Drawn> Low, List<Drawn> High) Models()
        {
            var said = new List<string>();
            List<Drawn> Of(SavedBody body) => ModelsOf(scene, body, BindOf(body), TableOf(body), name => !new[] { "_hir", "_met", "b0003_top", "_til" }.Any(s => name.Contains(s, StringComparison.OrdinalIgnoreCase)), [], said);
            return (Of(lowBody), Of(highBody));
        }

        public (Xform Root, Xform[] Bones, SavedBody Body)[] Shown()
            => [(RootOf(Small), NowOf(Small, lowBody), lowBody), (RootOf(Tall), NowOf(Tall, highBody), highBody)];

        private static Xform RootOf(FakeCharacter body)
        {
            var t = body.Skel->Transform;
            return new Xform(new Vector3(t.Position.X, t.Position.Y, t.Position.Z), new Quaternion(t.Rotation.X, t.Rotation.Y, t.Rotation.Z, t.Rotation.W), new Vector3(t.Scale.X, t.Scale.Y, t.Scale.Z));
        }

        public void Dispose()
        {
            Small.Dispose();
            Tall.Dispose();
        }
    }

    /// <summary> Draws one moment into a row of a picture: both as stick figures, their faces from the side and at a slant, and a cut through the middle of the lips. </summary>
    private static void DrawKiss(List<Drawn>[] models, (Xform Root, Xform[] Bones, SavedBody Body)[] shown, Vector3 centre, byte[] rgb, float[] depth, int width, int cell, int row)
    {
        var tone = new[] { new Vector3(236f, 190f, 170f), new Vector3(150f, 160f, 215f) };
        (Vector3 ToEye, float Scale, Vector3 At)[] views = [(Vector3.UnitX, cell / 1.1f, centre - Vector3.UnitY * 0.22f), (Vector3.UnitX, cell / 0.34f, centre), (Vector3.Normalize(new Vector3(0.8f, 0.25f, 0.55f)), cell / 0.30f, centre), (Vector3.UnitX, cell / 0.12f, centre)];

        // The wide view is a stick figure of the bones: it is there for how the two stand and bend.
        string[][] sticks = [["j_kosi", "j_sebo_a", "j_sebo_b", "j_sebo_c", "j_kubi", "j_kao"], ["j_sebo_c", "j_ude_a_l", "j_ude_b_l", "j_te_l"], ["j_sebo_c", "j_ude_a_r", "j_ude_b_r", "j_te_r"],
            ["j_kosi", "j_asi_a_l", "j_asi_b_l", "j_asi_c_l", "j_asi_d_l", "j_asi_e_l"], ["j_kosi", "j_asi_a_r", "j_asi_b_r", "j_asi_c_r", "j_asi_d_r", "j_asi_e_r"]];
        for (var b = 0; b < 2; b++)
        {
            var root = MatrixOf(shown[b].Root);
            foreach (var stick in sticks)
            {
                for (var i = 0; i + 1 < stick.Length; i++)
                {
                    var (p, q) = (Vector3.Transform(shown[b].Bones[shown[b].Body.At[stick[i]]].Pos, root) - centre, Vector3.Transform(shown[b].Bones[shown[b].Body.At[stick[i + 1]]].Pos, root) - centre);
                    for (var step = 0; step <= 300; step++)
                    {
                        var at = Vector3.Lerp(p, q, step / 300f);
                        var (x, y) = ((int)(cell / 2 - at.Z * cell / 1.75f), (int)(cell * 0.22f - at.Y * cell / 1.75f) + row * cell);
                        for (var dot = 0; dot < 9; dot++)
                        {
                            var (px, py) = (x + dot % 3, y + dot / 3);
                            if (px < 0 || px >= cell || py < row * cell || py >= (row + 1) * cell)
                                continue;
                            var o = (py * width + px) * 3;
                            (rgb[o], rgb[o + 1], rgb[o + 2]) = ((byte)tone[b].X, (byte)tone[b].Y, (byte)tone[b].Z);
                        }
                    }
                }
            }
        }

        for (var b = 0; b < 2; b++)
        {
            var scratch = new Matrix4x4[shown[b].Bones.Length];
            foreach (var drawn in models[b])
            {
                var at = Skinned(drawn, shown[b].Body, shown[b].Root, shown[b].Bones, scratch);
                for (var w = 1; w < views.Length; w++)
                {
                    var (toEye, scale, middle) = views[w];
                    var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, toEye));
                    var above = Vector3.Cross(toEye, right);
                    var (cx, cy) = (w * cell, row * cell);
                    Vector3 Seen(Vector3 p) => new(cx + cell / 2 + Vector3.Dot(p - middle, right) * scale, cy + cell / 2 - Vector3.Dot(p - middle, above) * scale, Vector3.Dot(p - middle, toEye));
                    for (var i = 0; i + 2 < drawn.Corners.Length; i += 3)
                    {
                        var (i0, i1, i2) = (drawn.Corners[i], drawn.Corners[i + 1], drawn.Corners[i + 2]);

                        // Heads, necks and shoulders: nothing lower is wanted for a kiss.
                        if (MathF.Min(at[i0].Y, MathF.Min(at[i1].Y, at[i2].Y)) < centre.Y - 0.13f)
                            continue;
                        var (p, q, r) = (Seen(at[i0]), Seen(at[i1]), Seen(at[i2]));
                        var normal = Vector3.Cross(at[i1] - at[i0], at[i2] - at[i0]);
                        var area = (q.X - p.X) * (r.Y - p.Y) - (r.X - p.X) * (q.Y - p.Y);
                        if (normal.LengthSquared() < 1e-20f || MathF.Abs(area) < 1e-6f || !float.IsFinite(area))
                            continue;

                        // The last view is cut through the middle of the lips, so one face in the other shows.
                        if (w == 3 && MathF.Max(p.Z, MathF.Max(q.Z, r.Z)) > 0f)
                            continue;
                        normal = Vector3.Normalize(normal);
                        var lit = 0.3f + 0.7f * MathF.Abs(Vector3.Dot(normal, Vector3.Normalize(toEye * 0.9f + above * 0.45f + right * 0.2f)));
                        var colour = Vector3.Lerp(tone[b], new Vector3(224f, 60f, 90f), Math.Clamp((drawn.Lip[i0] + drawn.Lip[i1] + drawn.Lip[i2]) / 3f * 1.2f, 0f, 1f)) * lit;
                        var (x0, x1) = ((int)MathF.Max(cx, MathF.Floor(MathF.Min(p.X, MathF.Min(q.X, r.X)))), (int)MathF.Min(cx + cell - 1, MathF.Ceiling(MathF.Max(p.X, MathF.Max(q.X, r.X)))));
                        var (y0, y1) = ((int)MathF.Max(cy, MathF.Floor(MathF.Min(p.Y, MathF.Min(q.Y, r.Y)))), (int)MathF.Min(cy + cell - 1, MathF.Ceiling(MathF.Max(p.Y, MathF.Max(q.Y, r.Y)))));
                        for (var y = y0; y <= y1; y++)
                        {
                            for (var x = x0; x <= x1; x++)
                            {
                                var (fx, fy) = (x + 0.5f, y + 0.5f);
                                var wp = ((q.X - fx) * (r.Y - fy) - (r.X - fx) * (q.Y - fy)) / area;
                                var wq = ((r.X - fx) * (p.Y - fy) - (p.X - fx) * (r.Y - fy)) / area;
                                var wr = 1f - wp - wq;
                                if (wp < 0f || wq < 0f || wr < 0f)
                                    continue;
                                var z = wp * p.Z + wq * q.Z + wr * r.Z;
                                if (z <= depth[y * width + x])
                                    continue;
                                depth[y * width + x] = z;
                                var o = (y * width + x) * 3;
                                (rgb[o], rgb[o + 1], rgb[o + 2]) = ((byte)Math.Clamp(colour.X, 0f, 255f), (byte)Math.Clamp(colour.Y, 0f, 255f), (byte)Math.Clamp(colour.Z, 0f, 255f));
                            }
                        }
                    }
                }
            }
        }
    }

    /// <summary> How far a body's neck is bent against its upper back, and its head against its neck, in degrees more than the animation has them; and how far its back leans more. </summary>
    private static (float Back, float Neck, float Head) BentMore(SavedBody body, Xform[] before, Xform[] after)
    {
        Quaternion Turn(string bone) => Quaternion.Normalize(after[body.At[bone]].Rot * Quaternion.Conjugate(before[body.At[bone]].Rot));
        static float Pitch(Quaternion q) => 2f * MathF.Atan2(q.X, q.W) * 57.29578f is var a && a > 180f ? a - 360f : 2f * MathF.Atan2(q.X, q.W) * 57.29578f is var b && b < -180f ? b + 360f : 2f * MathF.Atan2(q.X, q.W) * 57.29578f;
        var (back, neck, head) = (Turn("j_sebo_c"), Turn("j_kubi"), Turn("j_kao"));
        return (Pitch(back), Pitch(Quaternion.Normalize(neck * Quaternion.Conjugate(back))), Pitch(Quaternion.Normalize(head * Quaternion.Conjugate(neck))));
    }

    /// <summary> The same kiss worked out from many first guesses: the answer taken, and every other one there is with how forced it is. </summary>
    private static string Answers(in KissBody one, in KissBody two)
    {
        var size = 0.5f * (one.Size + two.Size);
        var plain = KissSolve.Solve(one, two, LinkEngine.KissLips * size, out _);
        var random = new Random(3);
        var found = new List<(float Cost, KissBend One, KissBend Two, float Left)>();
        for (var guess = 0; guess < 300; guess++)
        {
            var start = new float[6];
            for (var i = 0; i < 6; i++)
                start[i] = (random.NextSingle() * 2f - 1f) * 0.8f;
            var (p, q) = KissSolve.From(start, one, two, LinkEngine.KissLips * size, out var left, out var cost);
            if (!found.Exists(f => MathF.Abs(f.One.Lean - p.Lean) + MathF.Abs(f.Two.Lean - q.Lean) + MathF.Abs(f.One.Neck - p.Neck) + MathF.Abs(f.Two.Neck - q.Neck) < 0.06f))
                found.Add((cost, p, q, left));
        }

        static string Say(KissBend a, KissBend b) => FormattableString.Invariant($"{a.Lean * 57.3f:F0}/{a.Neck * 57.3f:F0}/{a.Head * 57.3f:F0} and {b.Lean * 57.3f:F0}/{b.Neck * 57.3f:F0}/{b.Head * 57.3f:F0}");
        return $"taken {Say(plain.One, plain.Two)}; answers: " + string.Join("; ", found.OrderBy(f => f.Cost).Take(5).Select(f => FormattableString.Invariant($"{f.Cost:F1}: {Say(f.One, f.Two)} left {f.Left * 100f:F1}")));
    }

    private static unsafe (KissBody One, KissBody Two)? SeenFor(World world, Member first, Member second, FakeCharacter one, FakeCharacter two)
    {
        one.ResetPose();
        two.ResetPose();
        return world.Engine.KissSeenFor(first, second, world.Editors[0], world.Editors[1], one.Skel, two.Skel);
    }

    /// <summary> Every kiss two real bodies can stand for, as the solver is given it: all pairs of saved bodies in their real poses, at many sizes, distances, turns and sideways
    /// offsets. The bodies' skins are measured once each. </summary>
    private static IEnumerable<(string What, KissBody One, KissBody Two)> RealKisses(IEnumerable<string> folders, int seed, int each, bool close = false)
    {
        var random = new Random(seed);
        float Between(float low, float high) => low + (high - low) * random.NextSingle();
        foreach (var folder in folders)
        {
            var scene = ReadScene(folder);
            for (var a = 0; a < scene.Bodies.Count; a++)
            for (var b = a + 1; b < scene.Bodies.Count; b++)
            {
                using var one = FakeOf(scene.Bodies[a]);
                using var two = FakeOf(scene.Bodies[b]);
                var world = new World { HandsEnabled = true };
                var (first, second) = (world.Add(one, "One", scene.Bodies[a].Setup), world.Add(two, "Two", scene.Bodies[b].Setup));
                foreach (var member in new[] { first, second })
                {
                    (member.Setup.Kiss, member.Setup.Hugs, member.Setup.Holding, member.Setup.HugBehind, member.Setup.HugSide, member.Setup.Plugs, member.Setup.Sockets) = (true, false, false, false, false, [], []);
                    foreach (var hand in member.Setup.Hands ?? [])
                        (hand.Enabled, hand.Touch, hand.PinTo) = (true, false, string.Empty);
                }

                (first.IsLocal, second.Kin) = (true, Kin.Pair);
                world.Frame();
                (first.Surface, second.Surface) = (SkinOf(scene, scene.Bodies[a], first), SkinOf(scene, scene.Bodies[b], second));
                for (var n = 0; n < each; n++)
                {
                    // Their own moment of the saved animation each, or at rest now and then; stood up straight before each other whatever they did there.
                    Xform[] PoseOf(int body)
                    {
                        var frame = scene.Frames[random.Next(scene.Frames.Count)];
                        return frame.Present[body] && random.Next(5) > 0 ? frame.Before[body] : scene.Bodies[body].RestModel;
                    }

                    var (sizeA, sizeB) = close ? (Between(0.95f, 1.2f), Between(1.0f, 1.45f)) : (Between(0.85f, 1.15f), Between(0.85f, 1.3f));
                    var (apart, aside, turnA, turnB, lower) = (close ? Between(0.16f, 0.28f) : Between(0.20f, 0.38f), Between(-0.06f, 0.06f), Between(-20f, 20f), Between(-20f, 20f), random.Next(3) == 0 ? Between(-0.2f, 0.2f) : 0f);
                    Pose(one, scene.Bodies[a], new Xform(Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitY, turnA * DeformMath.RadiansPerDegree), new Vector3(sizeA)), PoseOf(a));
                    Pose(two, scene.Bodies[b], new Xform(new Vector3(aside, lower, apart), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI + turnB * DeformMath.RadiansPerDegree), new Vector3(sizeB)), PoseOf(b));
                    if (SeenFor(world, first, second, one, two) is { } seen)
                        yield return (FormattableString.Invariant($"{Path.GetFileName(folder)[9..]} {scene.Bodies[a].Label[..4]}x{sizeA:F2} {scene.Bodies[b].Label[..4]}x{sizeB:F2} {apart * 100f:F0} cm, {aside * 100f:F0} aside, {turnA:F0}/{turnB:F0} turned, {lower * 100f:F0} up"), seen.One, seen.Two);
                }
            }
        }
    }

    /// <summary> "kiss-guesses FOLDER.. [each=N]": which first guesses find the best answer, over every kiss of real bodies there can be, also the ones that are hardly to be stood for. </summary>
    public static void KissGuesses(string[] folders, int seed, int each)
    {
        var random = new Random(seed + 1);
        float[][] shapes =
        [
            [0.6f, 0.4f, 0.05f, 0f, -0.15f, -0.25f], [0.77f, -0.4f, 0f, -0.37f, -0.35f, -0.05f], [0.5f, -0.4f, 0.2f, -0.37f, -0.2f, 0.1f], [0.8f, -0.4f, 0f, -0.3f, -0.38f, -0.25f],
            [0.77f, -0.4f, 0f, -0.37f, -0.35f, -0.05f], [0.5f, -0.4f, 0.2f, -0.37f, -0.2f, 0.1f], [0.8f, -0.4f, 0f, -0.3f, -0.38f, -0.25f],
        ];
        var found = new int[shapes.Length + 2];
        var (tried, all) = (0, new List<string>());
        foreach (var (what, one, two) in RealKisses(folders, seed, each, close: true))
        {
            var size = 0.5f * (one.Size + two.Size);
            var gap = LinkEngine.KissLips * size;
            var bow = Math.Clamp((one.Mouth.Y - two.Mouth.Y) / (0.3f * size), -1f, 1f);
            var costs = new float[shapes.Length + 1];
            var bends = new (KissBend, KissBend)[shapes.Length + 1];
            var lefts = new float[shapes.Length + 1];
            for (var g = 0; g < shapes.Length; g++)
            {
                var start = new float[6];
                for (var i = 0; i < 3; i++)
                    (start[bow >= 0f ? i : i + 3], start[bow >= 0f ? i + 3 : i]) = (shapes[g][i] * (g == 0 ? MathF.Abs(bow) : 1f), shapes[g][i + 3] * (g == 0 ? MathF.Abs(bow) : 1f));
                bends[g] = KissSolve.From(start, one, two, gap, out lefts[g], out costs[g], g < 4 ? KissSolve.First : KissSolve.All);
            }

            var best = costs[..shapes.Length].Min();
            for (var guess = 0; guess < 40; guess++)
            {
                var start = new float[6];
                for (var i = 0; i < 6; i++)
                    start[i] = (random.NextSingle() * 2f - 1f) * 0.8f;
                var bent = KissSolve.From(start, one, two, gap, out var left, out var cost, guess % 2 == 0 ? KissSolve.First : KissSolve.All);
                if (cost < best)
                    (best, bends[^1], lefts[^1]) = (cost, bent, left);
            }

            var at = Array.IndexOf(costs, best);
            var (p, q) = bends[at < 0 || at == shapes.Length ? shapes.Length : at];
            if ((at < 0 ? lefts[^1] : lefts[at]) > 0.05f * size || KissSolve.Strain(p, q) > 12f)
                continue;
            tried++;
            var any = false;
            for (var g = 0; g < shapes.Length; g++)
            {
                if (costs[g] <= best * 1.05f + 0.5f)
                {
                    found[g]++;
                    any = true;
                }
            }

            found[^1] += costs[0] <= best * 1.05f + 0.5f || costs[6] <= best * 1.05f + 0.5f ? 1 : 0;
            found[^2] += any ? 1 : 0;
            if (!any || costs[0] > best * 1.05f + 0.5f)
                all.Add(FormattableString.Invariant($"{what}: best {best:F1} {p.Lean * 57.3f:F0}/{p.Neck * 57.3f:F0}/{p.Head * 57.3f:F0} and {q.Lean * 57.3f:F0}/{q.Neck * 57.3f:F0}/{q.Head * 57.3f:F0}; guesses {string.Join(" ", costs[..shapes.Length].Select(c => c.ToString("F1", CultureInfo.InvariantCulture)))}"));
        }

        Console.WriteLine($"{tried} kisses: found the best {string.Join(", ", found[..shapes.Length].Select((f, i) => $"guess {i}: {f}"))}; any {found[^2]}; first or last {found[^1]}");
        foreach (var line in all.Take(12))
            Console.WriteLine("  " + line);
    }

    /// <summary> "kiss-proof FOLDER.. [each=N]": whether the solver finds the best answer there is, for every kiss of real bodies there can be, and moves with them smoothly. </summary>
    public static void KissProof(string[] folders, int seed, int each) => KissProven(folders, seed, each, show: true);

    /// <summary> "kiss-walk FOLDER.. [each=N]": two who kiss and drift a few centimetres meanwhile, as an animation or hips that move have them do: how often the answer that goes on
    /// from the last one jumps, and how often it stops beside the best there is; the way it was before next to it. </summary>
    public static void KissWalk(string[] folders, int seed, int each)
    {
        foreach (var closing in new[] { false, true })
        {
            var walked = KissWalked(folders, seed, each, closing);
            Console.WriteLine(FormattableString.Invariant($"{(closing ? "closing in" : "straight on")}: {walked.Walks} walks of 60 steps; {walked.Jumps} jump by more than 4 degrees in a step (the most {walked.Worst:F0}), {walked.Beside} steps stand beside the best answer; {walked.Micros:F0} us a step; {walked.What}"));
        }
    }

    /// <summary> What <see cref="KissWalk"/> finds. Beside the best: more than a tenth more forced than what the same valley comes down to from there. </summary>
    internal static (int Walks, int Jumps, int Beside, float Worst, double Micros, string What) KissWalked(string[] folders, int seed, int each, bool closing = true)
    {
        var random = new Random(seed + 5);
        var (walks, jumps, beside, worst, clock, steps, said) = (0, 0, 0, 0f, 0.0, 0, string.Empty);
        static float Apart(KissBend a, KissBend b) => MathF.Max(MathF.Abs(a.Lean - b.Lean), MathF.Max(MathF.Abs(a.Neck - b.Neck), MathF.Abs(a.Head - b.Head))) * 57.29578f;
        foreach (var (what, one, two) in RealKisses(folders, seed, each))
        {
            var size = 0.5f * (one.Size + two.Size);
            var gap = LinkEngine.KissLips * size;
            var was = KissSolve.Solve(one, two, gap, out var left);
            if (left > LinkEngine.KissLeftBegins * size || KissSolve.Strain(was.One, was.Two) > LinkEngine.KissStrainBegins)
                continue;

            walks++;
            var (by, looks, chest) = (new Vector2(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f) * 0.12f, (random.NextSingle() - 0.5f) * 0.3f, (random.NextSingle() - 0.5f) * 0.03f);
            var jumped = false;
            for (var k = 1; k <= 60; k++)
            {
                var share = 0.5f - 0.5f * MathF.Cos(MathF.PI * k / 30f);
                var there = two;
                var move = by * share;
                (there.A, there.B, there.C, there.Neck, there.Head, there.Mouth, there.Chin) = (two.A + move, two.B + move, two.C + move, two.Neck + move, two.Head + move, two.Mouth + move, two.Chin + move);
                there.Look = two.Look + looks * share;
                for (var i = 0; i < two.Rounds; i++)
                    there.Chest[i] += new Vector3(move.X + chest * share, move.Y, 0f);

                var timed = System.Diagnostics.Stopwatch.GetTimestamp();
                float cost;
                ((KissBend One, KissBend Two) now, var changed) = (default, false);
                if (closing)
                    now = KissSolve.GoOn(one, there, gap, was, 1f / 60f, (k & 7) switch { 0 => 0, 4 => 1, _ => -1 }, out _, out changed);
                else
                    now = KissSolve.From([was.One.Lean, was.One.Neck, was.One.Head, was.Two.Lean, was.Two.Neck, was.Two.Head], one, there, gap, out _, out cost, KissSolve.All);
                clock += System.Diagnostics.Stopwatch.GetElapsedTime(timed).TotalMicroseconds;
                steps++;

                cost = KissSolve.CostOf(now.One, now.Two, one, there, gap);
                KissSolve.From([now.One.Lean, now.One.Neck, now.One.Head, now.Two.Lean, now.Two.Neck, now.Two.Head], one, there, gap, out _, out var down);
                beside += cost > down * 1.1f + 0.5f ? 1 : 0;
                var moved = MathF.Max(Apart(was.One, now.One), Apart(was.Two, now.Two));
                if (moved > 4f && !jumped)
                    (jumps, jumped) = (jumps + 1, true);
                if (moved > worst)
                    (worst, said) = (moved, FormattableString.Invariant($"{what} at step {k}, {(changed ? "another way" : "the same way")}"));
                was = now;
            }
        }

        return (walks, jumps, beside, worst, clock / Math.Max(steps, 1), said);
    }

    /// <summary> What <see cref="KissProof"/> finds: how many kisses could be stood for, in how many a better answer was missed, how many nudges moved the answer more than
    /// 4 degrees, and how far the heads leave the lips at the most, in metres. </summary>
    internal static (int Met, int Missed, int Jumped, float HeadsOff) KissProven(string[] folders, int seed, int each, bool show = false)
    {
        var random = new Random(seed + 1);
        var (tried, missed, jumped, met, worstJump, clock, headsMissed, headsOff) = (0, 0, 0, 0, 0f, 0.0, 0, 0f);
        var bends = new List<(float Back, float Neck, float Nape, float Mismatch, string What)>();
        var said = new List<(float How, string What)>();
        static float Apart(KissBend a, KissBend b) => MathF.Max(MathF.Abs(a.Lean - b.Lean), MathF.Max(MathF.Abs(a.Neck - b.Neck), MathF.Abs(a.Head - b.Head))) * 57.29578f;
        foreach (var (what, one, two) in RealKisses(folders, seed, each))
        {
            var gap = LinkEngine.KissLips * 0.5f * (one.Size + two.Size);
            var timed = System.Diagnostics.Stopwatch.GetTimestamp();
            var (p, q) = KissSolve.Solve(one, two, gap, out var left);
            clock += System.Diagnostics.Stopwatch.GetElapsedTime(timed).TotalMicroseconds;
            var cost = KissSolve.CostOf(p, q, one, two, gap);

            // Is there a better answer? Many first guesses all over the place.
            var (best, bestP, bestQ, bestLeft) = (cost, p, q, left);
            for (var guess = 0; guess < 40; guess++)
            {
                var start = new float[6];
                for (var i = 0; i < 6; i++)
                    start[i] = (random.NextSingle() * 2f - 1f) * 0.8f;
                var (r, s) = KissSolve.From(start, one, two, gap, out var over, out var other, guess % 2 == 0 ? KissSolve.First : KissSolve.All);
                if (other < best)
                    (best, bestP, bestQ, bestLeft) = (other, r, s, over);
            }

            tried++;
            var size = 0.5f * (one.Size + two.Size);
            var stands = left <= LinkEngine.KissLeftBegins * size && KissSolve.Strain(p, q) <= LinkEngine.KissStrainBegins;
            if (!stands)
                continue;

            met++;
            var (bentOne, bentTwo) = (KissSolve.Bent(one, p), KissSolve.Bent(two, q));
            bends.Add((MathF.Max(p.Lean, q.Lean) * 57.3f, MathF.Max(MathF.Abs(p.Neck), MathF.Abs(q.Neck)) * 57.3f, MathF.Max(MathF.Abs(p.Neck + p.Head), MathF.Abs(q.Neck + q.Head)) * 57.3f, MathF.Abs(bentOne.Look + bentTwo.Look) * 57.3f, what));

            // The heads, once the backs are where they were asked to be, or a few degrees short of it: do they finish it, and is theirs the best answer too?
            var (backOne, backTwo) = (KissSolve.Bent(one, new KissBend(p.Lean * 0.9f, 0f, 0f)) with { Bones = 0 }, KissSolve.Bent(two, new KissBend(q.Lean * 0.9f, 0f, 0f)) with { Bones = 0 });
            var (u, v) = KissSolve.Finish(backOne, backTwo, p, q, gap);
            var (doneOne, doneTwo) = (KissSolve.Bent(backOne, u), KissSolve.Bent(backTwo, v));
            headsOff = MathF.Max(headsOff, Vector2.Distance(doneOne.Mouth + new Vector2(gap, 0f), new Vector2(-doneTwo.Mouth.X, doneTwo.Mouth.Y)));
            headsMissed += MathF.Max(MathF.Abs(u.Neck - p.Neck), MathF.Max(MathF.Abs(u.Head - p.Head), MathF.Max(MathF.Abs(v.Neck - q.Neck), MathF.Abs(v.Head - q.Head)))) > 10f * DeformMath.RadiansPerDegree ? 1 : 0;

            if (cost > best * 1.05f + 0.5f)
            {
                missed++;
                said.Add((cost / best, FormattableString.Invariant($"{what}: took {p.Lean * 57.3f:F0}/{p.Neck * 57.3f:F0}/{p.Head * 57.3f:F0} and {q.Lean * 57.3f:F0}/{q.Neck * 57.3f:F0}/{q.Head * 57.3f:F0} ({cost:F0}, left {left * 100f:F1}), better {bestP.Lean * 57.3f:F0}/{bestP.Neck * 57.3f:F0}/{bestP.Head * 57.3f:F0} and {bestQ.Lean * 57.3f:F0}/{bestQ.Neck * 57.3f:F0}/{bestQ.Head * 57.3f:F0} ({best:F0}, left {bestLeft * 100f:F1})")));
            }

            // Two millimetres and a third of a degree further, as breathing does it: the answer goes along, no more.
            for (var nudge = 0; nudge < 4; nudge++)
            {
                KissBody Nudged(KissBody body)
                {
                    var by = new Vector2(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f) * 0.004f;
                    (body.A, body.B, body.C, body.Neck, body.Head, body.Mouth, body.Chin, body.Look) = (body.A + by, body.B + by, body.C + by, body.Neck + by, body.Head + by, body.Mouth + by, body.Chin + by, body.Look + (random.NextSingle() - 0.5f) * 0.012f);
                    for (var i = 0; i < body.Rounds; i++)
                        body.Chest[i] += new Vector3(by, 0f);
                    return body;
                }

                var (r, s) = KissSolve.GoOn(Nudged(one), Nudged(two), gap, (p, q), 1f / 60f, nudge % 2, out _, out _);
                var moved = MathF.Max(Apart(p, r), Apart(q, s));
                worstJump = MathF.Max(worstJump, moved);
                jumped += moved > 4f ? 1 : 0;
                if (moved > 4f)
                    said.Add((moved, FormattableString.Invariant($"{what}: a nudge moves it {moved:F0} degrees, {p.Lean * 57.3f:F0}/{p.Neck * 57.3f:F0}/{p.Head * 57.3f:F0} and {q.Lean * 57.3f:F0}/{q.Neck * 57.3f:F0}/{q.Head * 57.3f:F0} to {r.Lean * 57.3f:F0}/{r.Neck * 57.3f:F0}/{r.Head * 57.3f:F0} and {s.Lean * 57.3f:F0}/{s.Neck * 57.3f:F0}/{s.Head * 57.3f:F0}, left {left * 100f:F1}")));
            }
        }

        if (show)
            Console.WriteLine(FormattableString.Invariant($"{tried} kisses of real bodies: {met} can be stood for; a better answer was missed in {missed}; a nudge moved it by more than 4 degrees in {jumped} of {met * 4} (at most {worstJump:F1}); the heads go more than 10 degrees beside theirs in {headsMissed} and leave the lips {headsOff * 1000f:F1} mm off at the most; {clock / Math.Max(tried, 1):F0} us each"));
        float At(Func<(float Back, float Neck, float Nape, float Mismatch, string What), float> of, float share) => bends.Select(of).OrderBy(x => x).ElementAtOrDefault((int)(share * (bends.Count - 1)));
        if (show)
            Console.WriteLine(FormattableString.Invariant($"  the most bent back: {At(b => b.Back, 0.5f):F0} degrees usually, {At(b => b.Back, 0.95f):F0} in the hardest of twenty, {At(b => b.Back, 1f):F0} at the most; neck {At(b => b.Neck, 0.5f):F0}, {At(b => b.Neck, 0.95f):F0}, {At(b => b.Neck, 1f):F0}; neck and head together {At(b => b.Nape, 0.5f):F0}, {At(b => b.Nape, 0.95f):F0}, {At(b => b.Nape, 1f):F0}; faces look past each other {At(b => b.Mismatch, 0.5f):F0}, {At(b => b.Mismatch, 0.95f):F0}, {At(b => b.Mismatch, 1f):F0}"));
        foreach (var (_, line) in said.OrderByDescending(s => s.How).Take(show ? 14 : 0))
            Console.WriteLine("  " + line);
        return (met, missed, jumped, headsOff);
    }

    /// <summary> "kiss-replay FOLDER": the kiss of a saved scene, frame by frame: what the game's build did, and what this one makes of the same animation. </summary>
    public static void KissReplay(string folder, bool show, bool ways = false, bool inputs = false, string? into = null)
    {
        var scene = ReadScene(folder);
        var fakes = scene.Bodies.Take(2).Select(FakeOf).ToArray();
        var world = new World { Reactions = true, HandsEnabled = true };
        world.Engine.AllowAdult = true;
        world.Engine.AllowActs = true;
        var members = new Member[2];
        for (var b = 0; b < 2; b++)
        {
            members[b] = world.Add(fakes[b], scene.Bodies[b].Label, scene.Bodies[b].Setup);
            (members[b].IsLocal, members[b].Kin, members[b].NoAdult) = (scene.Bodies[b].Local, scene.Bodies[b].Kin, scene.Bodies[b].NoAdult);
            Console.WriteLine($"{scene.Bodies[b].Label}: kiss {members[b].Setup.Kiss}, hugs {members[b].Setup.Hugs}, lean over {members[b].Setup.LeanOver}, plugs {members[b].Setup.Plugs?.Count(p => p.Enabled)}, sockets {members[b].Setup.Sockets?.Count(s => s.Enabled)}");
        }

        void Play(int k, float dt)
        {
            for (var b = 0; b < 2; b++)
                Pose(fakes[b], scene.Bodies[b], scene.Frames[k].Root[b], scene.Frames[k].Before[b]);
            world.Frame(dt);
        }

        Play(0, 1f / 60f);
        for (var b = 0; b < 2; b++)
            members[b].Surface = SkinOf(scene, scene.Bodies[b], members[b]);
        for (var k = 0; k < 240; k++)
            Play(0, 1f / 60f);

        const int cell = 520;
        var (width, height) = (cell * 4, cell * 3);
        var (rgb, depth) = (new byte[width * height * 3], new float[width * height]);
        Array.Fill(rgb, (byte)24);
        Array.Fill(depth, float.MinValue);
        var worst = 0f;
        for (var k = 0; k < scene.Frames.Count; k++)
        {
            Play(k, Math.Clamp(scene.Frames[k].Dt, 1f / 240f, 0.1f));
            var gap = Vector3.Distance(RealKiss.MouthNow(fakes[0]).At, RealKiss.MouthNow(fakes[1]).At);
            worst = MathF.Max(worst, gap);
            if (into != null && (k == 0 || k == scene.Frames.Count / 2 || k == scene.Frames.Count - 1))
            {
                // Turned so that the one goes toward the other along the picture.
                var centre = 0.5f * (RealKiss.MouthNow(fakes[0]).At + RealKiss.MouthNow(fakes[1]).At);
                var way = fakes[1].WorldNow("j_kubi") - fakes[0].WorldNow("j_kubi");
                var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.Atan2(way.X, way.Z));
                Xform Turned(Xform root) => new(Vector3.Transform(root.Pos - centre, turn), Quaternion.Normalize(turn * root.Rot), root.Scale);
                DrawKiss([KissModels(scene, scene.Bodies[0]), KissModels(scene, scene.Bodies[1])], [(Turned(scene.Frames[k].Root[0]), NowOf(fakes[0], scene.Bodies[0]), scene.Bodies[0]), (Turned(scene.Frames[k].Root[1]), NowOf(fakes[1], scene.Bodies[1]), scene.Bodies[1])],
                    Vector3.Zero, rgb, depth, width, cell, k == 0 ? 0 : k == scene.Frames.Count - 1 ? 2 : 1);
            }

            if (!show || k % 3 != 0)
                continue;
            var line = FormattableString.Invariant($"{k,3} ");
            for (var b = 0; b < 2; b++)
            {
                var (game, now) = (BentMore(scene.Bodies[b], scene.Frames[k].Before[b], scene.Frames[k].After[b]), BentMore(scene.Bodies[b], scene.Frames[k].Before[b], NowOf(fakes[b], scene.Bodies[b])));
                line += FormattableString.Invariant($"| {scene.Bodies[b].Label[..5]} game {game.Back,4:F0}/{game.Neck,4:F0}/{game.Head,4:F0} now {now.Back,4:F0}/{now.Neck,4:F0}/{now.Head,4:F0} asked {members[b].KissBends.Lean * 57.3f,4:F0}/{members[b].KissBends.Neck * 57.3f,4:F0}/{members[b].KissBends.Head * 57.3f,4:F0} leans {members[b].Lean.Length() * 57.3f,3:F0} ");
            }

            if (ways)
            {
                var (one, two) = world.Engine.KissSeen;
                static string Rounds(KissBody b) => string.Join(" ", Enumerable.Range(0, b.Rounds).Select(i => FormattableString.Invariant($"{b.Chest[i].X * 100f:F1},{b.Chest[i].Y * 100f:F1}")));
                static string Points(KissBody b) => FormattableString.Invariant($"mouth {b.Mouth.X * 100f:F1},{b.Mouth.Y * 100f:F1} neck {b.Neck.X * 100f:F1},{b.Neck.Y * 100f:F1} back {b.A.X * 100f:F1},{b.A.Y * 100f:F1} look {b.Look * 57.3f:F0} bones {b.Bones}");
                Console.WriteLine(inputs ? $"{k,3} {Points(one)} | {Rounds(one)} || {Points(two)} | {Rounds(two)}" : $"{k,3} {Answers(one, two)}");
                continue;
            }

            Console.WriteLine(line + FormattableString.Invariant($"| lips {gap * 100f:F1} kiss {members[0].KissWeight:F2} hug {members[0].HugWeight:F2} left {members[0].KissLeft * 100f:F1} up {members[0].KissUp * 100f:F1} {members[1].KissUp * 100f:F1}"));
        }

        Console.WriteLine(FormattableString.Invariant($"lips at most {worst * 100f:F1} cm apart"));
        if (into != null)
        {
            Directory.CreateDirectory(into);
            var file = Path.Combine(into, $"kiss-replay-{Path.GetFileName(folder)}.png");
            File.WriteAllBytes(file, (byte[])typeof(HandPicture).GetMethod("Png", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [width, height, rgb])!);
            Console.WriteLine(file);
        }

        foreach (var fake in fakes)
            fake.Dispose();
    }

    /// <summary> A saved body's skin as the plugin measures it from the models it shows. </summary>
    private static BodySurface? SkinOf(SavedScene scene, SavedBody body, Member member)
    {
        var job = new SurfaceJob { Kind = body.Kind, Bind = BindOf(body), WholeSkin = true };
        foreach (var seen in body.Models)
            job.Models.Add(new SurfaceJob.ModelSeen(seen.Copy != null ? Path.Combine(scene.Folder, seen.Copy) : seen.Path, seen.GamePath.Length > 0 ? seen.GamePath : seen.Path, seen.Attributes));
        foreach (var spot in member.Spots)
        {
            var setup = spot.Setup;
            if (SurfaceRules.For(setup.Template).Kind != SurfaceRules.Kind.None)
                job.Spots.Add(new SpotSetup { Name = setup.Name, Template = setup.Template, Bone = setup.Bone, Toward = setup.Toward, Along = setup.Along, Out = setup.Out, Depth = setup.Depth, Shift = setup.Shift, Offset = setup.Offset });
        }

        var file = body.Table != null && File.Exists(body.Table) ? body.Table : Path.Combine(scene.Folder, "human.pbd");
        return SurfaceWork.Run(job, path => (File.Exists(path) ? MdlGeometry.Parse(File.ReadAllBytes(path), out _) : null, "the file is not there"),
            File.Exists(file) ? RaceDeform.Parse(File.ReadAllBytes(file), out _) : null, new List<string>());
    }

    /// <summary> "kiss-look FOLDER INTO WORD": the kiss of a saved scene as the game had it, drawn at three moments, from the bones the plugin left. </summary>
    public static void KissLook(string folder, string into, string word)
    {
        var scene = ReadScene(folder);
        var said = new List<string>();
        var models = scene.Bodies.Take(2).Select(body => ModelsOf(scene, body, BindOf(body), RaceDeform.Parse(File.ReadAllBytes(body.Table != null && File.Exists(body.Table) ? body.Table : Path.Combine(folder, "human.pbd")), out _),
            name => !new[] { "_hir", "_met", "b0003_top", "_til" }.Any(s => name.Contains(s, StringComparison.OrdinalIgnoreCase)), [], said)).ToArray();
        const int cell = 520;
        var (width, height) = (cell * 4, cell * 3);
        var (rgb, depth) = (new byte[width * height * 3], new float[width * height]);
        Array.Fill(rgb, (byte)24);
        Array.Fill(depth, float.MinValue);
        for (var row = 0; row < 3; row++)
        {
            var frame = scene.Frames[row * (scene.Frames.Count - 1) / 2];
            Vector3 World(int b, string bone) => Vector3.Transform(frame.After[b][scene.Bodies[b].At[bone]].Pos, MatrixOf(frame.Root[b]));
            Vector3 Mouth(int b) => (World(b, "j_f_ulip_01_l") + World(b, "j_f_ulip_01_r") + World(b, "j_f_dlip_01_l") + World(b, "j_f_dlip_01_r")) * 0.25f;

            // Turned so that the one goes toward the other along the picture.
            var centre = 0.5f * (Mouth(0) + Mouth(1));
            var way = World(1, "j_kubi") - World(0, "j_kubi");
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.Atan2(way.X, way.Z));
            Xform Turned(Xform root) => new(Vector3.Transform(root.Pos - centre, turn), Quaternion.Normalize(turn * root.Rot), root.Scale);
            DrawKiss([models[0], models[1]], [(Turned(frame.Root[0]), frame.After[0], scene.Bodies[0]), (Turned(frame.Root[1]), frame.After[1], scene.Bodies[1])], Vector3.Zero, rgb, depth, width, cell, row);
        }

        Directory.CreateDirectory(into);
        var file = Path.Combine(into, $"kiss-{word}.png");
        File.WriteAllBytes(file, (byte[])typeof(HandPicture).GetMethod("Png", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [width, height, rgb])!);
        Console.WriteLine(file);
    }

    /// <summary> "kiss-saved FOLDER INTO WORD [small=..] [tall=..] [apart=..] [scale=..] [low=..] [hug] [joined] [thrust=cm]": two real bodies of a saved scene kiss, measured over ten seconds and drawn. </summary>
    public static void KissOnSavedScene(string folder, string into, string word, string[] args)
    {
        string Text(string name, string otherwise) => args.FirstOrDefault(a => a.StartsWith(name + "=", StringComparison.Ordinal)) is { } said ? said[(name.Length + 1)..] : otherwise;
        float Number(string name, float otherwise) => float.TryParse(Text(name, string.Empty), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : otherwise;
        var draw = !args.Contains("nodraw");
        using var kiss = RealKiss.Make(folder, Text("small", "Chocola"), Text("tall", "Chocowo"), Number("apart", 0.30f), Number("low", 1f), Number("scale", 1.1f), args.Contains("hug"), args.Contains("joined"));
        if (args.Contains("hips"))
            kiss.Lowered = kiss.Tall.WorldNow("j_kosi").Y - kiss.Small.WorldNow("j_kosi").Y;
        kiss.Stand(0f, 0f);
        kiss.World.Run(1);
        var thrust = Number("thrust", 0f) / 100f;
        var (low, high) = (kiss.Low, kiss.High);
        var (mouthLow, mouthHigh) = (RealKiss.MouthNow(kiss.Small), RealKiss.MouthNow(kiss.Tall));
        Console.WriteLine(FormattableString.Invariant($"{word}: mouths at rest {(mouthHigh.At.Y - mouthLow.At.Y) * 100f:F1} cm apart in height, {(mouthHigh.At.Z - mouthLow.At.Z) * 100f:F1} along; skins {low.Surface?.WholeSkin?.Count} and {high.Surface?.WholeSkin?.Count} points"));
        int[] moments = args.Contains("one") ? [500] : [500, 515, 530];
        const int cell = 520;
        var (width, height) = (cell * 4, cell * moments.Length);
        var (rgb, depth) = (new byte[width * height * 3], new float[width * height]);
        Array.Fill(rgb, (byte)24);
        Array.Fill(depth, float.MinValue);
        var models = draw ? kiss.Models() : default;
        var (least, most, sum, n, jump, was) = (float.MaxValue, 0f, 0f, 0, 0f, Vector3.Zero);
        var (lowTip, highTip, up, down) = (0f, 0f, 0f, 0f);
        for (var k = 0; k < 600; k++)
        {
            var wave = MathF.Sin(k / 60f * MathF.Tau * 1.2f);
            kiss.Stand(thrust * wave, thrust * 0.3f * wave);
            kiss.World.Frame();
            var (a, b) = (RealKiss.MouthNow(kiss.Small), RealKiss.MouthNow(kiss.Tall));
            if (k >= 300)
            {
                var gap = Vector3.Distance(a.At, b.At);
                (least, most, sum, n) = (MathF.Min(least, gap), MathF.Max(most, gap), sum + gap, n + 1);
                jump = k > 300 ? MathF.Max(jump, Vector3.Distance(b.At - a.At, was)) : 0f;
                was = b.At - a.At;
                (lowTip, highTip, up, down) = (MathF.Asin(a.Front.Y) * 57.3f, MathF.Asin(b.Front.Y) * 57.3f, low.KissUp, high.KissUp);
            }

            if (args.Contains("ways") && k >= 400 && k < 450 && k % 5 == 0)
            {
                // The same question from many first guesses: is there one answer, or more, and how forced is each?
                var (one, two) = kiss.World.Engine.KissSeen;
                var size = 0.5f * (one.Size + two.Size);
                var plain = KissSolve.Solve(one, two, LinkEngine.KissLips * size, out _);
                var random = new Random(3);
                var found = new List<(float Cost, KissBend One, KissBend Two, float Left)>();
                for (var guess = 0; guess < 200; guess++)
                {
                    var start = new float[6];
                    for (var i = 0; i < 6; i++)
                        start[i] = (random.NextSingle() * 2f - 1f) * 0.7f;
                    var (p, q) = KissSolve.From(start, one, two, LinkEngine.KissLips * size, out var left, out var cost);
                    if (!found.Exists(f => MathF.Abs(f.One.Lean - p.Lean) + MathF.Abs(f.Two.Lean - q.Lean) + MathF.Abs(f.One.Neck - p.Neck) + MathF.Abs(f.Two.Neck - q.Neck) < 0.06f))
                        found.Add((cost, p, q, left));
                }

                var clock = System.Diagnostics.Stopwatch.StartNew();
                for (var guess = 0; guess < 1000; guess++)
                    KissSolve.Solve(one, two, LinkEngine.KissLips * size, out _);
                Console.WriteLine(FormattableString.Invariant($"  {clock.Elapsed.TotalMilliseconds:F1} us a time"));
                Console.WriteLine(FormattableString.Invariant($"  frame {k}, taken: {plain.One.Lean * 57.3f:F0}/{plain.One.Neck * 57.3f:F0}/{plain.One.Head * 57.3f:F0} and {plain.Two.Lean * 57.3f:F0}/{plain.Two.Neck * 57.3f:F0}/{plain.Two.Head * 57.3f:F0}; answers: ")
                    + string.Join("; ", found.OrderBy(f => f.Cost).Take(5).Select(f => FormattableString.Invariant($"{f.Cost:F1}: {f.One.Lean * 57.3f:F0}/{f.One.Neck * 57.3f:F0}/{f.One.Head * 57.3f:F0} and {f.Two.Lean * 57.3f:F0}/{f.Two.Neck * 57.3f:F0}/{f.Two.Head * 57.3f:F0} left {f.Left * 100f:F1}"))));
            }

            var at = Array.IndexOf(moments, k);
            if (at < 0)
                continue;
            var off = b.At - a.At;
            Console.WriteLine(FormattableString.Invariant($"  frame {k}: lips {off.Length() * 100f:F1} cm apart (the tall one's {off.Y * 100f:+0.0;-0.0} up, {off.Z * 100f:+0.0;-0.0} on, {off.X * 100f:+0.0;-0.0} aside); small looks {MathF.Asin(a.Front.Y) * 57.3f:F0} degrees up, tall {MathF.Asin(b.Front.Y) * 57.3f:F0}; backs {low.Lean.Length() * 57.3f:F0} and {high.Lean.Length() * 57.3f:F0}; toes {low.KissUp * 100f:F1}, knees {high.KissUp * 100f:F1}; shown {low.KissShown:F2}, hug {low.HugWeight:F2}, joined {LinkEngine.HipsJoined(low):F2}; asked: small back {low.KissBends.Lean * 57.3f:F0} neck {low.KissBends.Neck * 57.3f:F0} head {low.KissBends.Head * 57.3f:F0}, tall back {high.KissBends.Lean * 57.3f:F0} neck {high.KissBends.Neck * 57.3f:F0} head {high.KissBends.Head * 57.3f:F0}, left {low.KissLeft * 100f:F1} cm; rounds {high.KissRoundCount}"));
            if (draw)
                DrawKiss([models.Low, models.High], kiss.Shown(), 0.5f * (a.At + b.At), rgb, depth, width, cell, at);
        }

        Console.WriteLine(FormattableString.Invariant($"  over five seconds: lips {least * 100f:F1} to {most * 100f:F1} cm apart, {sum / Math.Max(n, 1) * 100f:F1} on average; against each other {jump * 1000f:F1} mm a frame at the most"));
        foreach (var note in kiss.World.Notes.Where(note => note.Contains("kiss", StringComparison.OrdinalIgnoreCase)).Distinct().Take(6))
            Console.WriteLine("  " + note);
        if (!draw)
            return;
        Directory.CreateDirectory(into);
        var file = Path.Combine(into, $"kiss-{word}.png");
        File.WriteAllBytes(file, (byte[])typeof(HandPicture).GetMethod("Png", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [width, height, rgb])!);
        Console.WriteLine("  " + file);
    }
}
