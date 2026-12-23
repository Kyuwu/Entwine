using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> The saved-scene run of the body's answer to strokes, drawn: the real bodies from the side, as the animation has them and with the answer, frame by frame. </summary>
internal static partial class EnteringTests
{
    /// <summary> "strokes-saved FOLDER draw=INTO [from=SECONDS] [for=SECONDS] [every=N]": a picture for every so many frames of a stretch of the run, as INTO\WORD-000.png and on.
    /// The two bodies of the first plug that strokes, from the side: left as the animation has them, right with the answer to strokes, and over that in white lines where
    /// the animation alone has them; above the two whole, below their hips from near. The eye stays where it is, so all that moves in a row of pictures is the bodies. </summary>
    private sealed unsafe class StrokesDrawn(SavedTogether stage, string into, string word, int from, int until, int every)
    {
        private const int Cell = 380, Top = 14;
        private static readonly Vector3[] Tones = [new(236f, 190f, 170f), new(150f, 160f, 215f), new(170f, 210f, 170f), new(215f, 200f, 140f)];

        private readonly List<Drawn>[] models = stage.All.Select(one => KissModels(stage.Scene, one.Body)).ToArray();
        private bool placed;
        private Vector3 toEye, right, above, whole, close;
        private float wholeScale, closeScale;

        /// <summary> The two that are drawn: the body that takes the strokes and the one whose plug it is. </summary>
        private int[] pair = [];

        public int Written { get; private set; }

        private static Xform RootNow(FakeCharacter body)
        {
            var t = body.Skel->Transform;
            return new Xform(new Vector3(t.Position.X, t.Position.Y, t.Position.Z), new Quaternion(t.Rotation.X, t.Rotation.Y, t.Rotation.Z, t.Rotation.W), new Vector3(t.Scale.X, t.Scale.Y, t.Scale.Z));
        }

        /// <summary> Where the eye stands for the whole row: to the side of the line between the first two bodies' hips, far enough for all of them, and near at those hips. </summary>
        private void Place(SavedTogether stage, SavedTogether plain)
        {
            placed = true;
            pair = Enumerable.Range(0, Math.Min(stage.All.Count, 2)).ToArray();
            for (var b = 0; b < stage.All.Count; b++)
            {
                if (stage.All[b].Member.Sockets.FirstOrDefault(s => s.Enter is { PoseSeen: true, Plug: not null }) is { } socket
                    && stage.All.FindIndex(one => ReferenceEquals(one.Member, socket.Enter.Plug!.Owner)) is >= 0 and var giver && giver != b)
                {
                    pair = [b, giver];
                    break;
                }
            }

            var hips = pair.Select(b => plain.All[b].Fake.WorldNow("j_kosi", 0)).ToArray();
            var way = hips.Length > 1 ? hips[1] - hips[0] : Vector3.UnitZ;
            way.Y = 0f;
            way = way.LengthSquared() > 1e-8f ? Vector3.Normalize(way) : Vector3.UnitZ;
            toEye = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, way));
            right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, toEye));
            above = Vector3.Cross(toEye, right);

            var (low, high) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
            foreach (var fake in pair.Select(b => plain.All[b].Fake))
            {
                foreach (var bone in fake.Partials[0].Bones)
                {
                    var at = fake.WorldNow(bone.Name, 0);
                    var seen = new Vector2(Vector3.Dot(at, right), Vector3.Dot(at, above));
                    (low, high) = (Vector2.Min(low, seen), Vector2.Max(high, seen));
                }
            }

            var middle = (low + high) * 0.5f;
            whole = right * middle.X + above * middle.Y;
            wholeScale = (Cell - 24) / MathF.Max(MathF.Max(high.X - low.X, high.Y - low.Y) * 1.12f, 0.5f);
            var between = hips.Aggregate(Vector3.Zero, (sum, at) => sum + at) / Math.Max(hips.Length, 1);
            close = right * Vector3.Dot(between, right) + above * Vector3.Dot(between, above);
            closeScale = Cell / 0.8f;
        }

        public void Frame(int k, SavedTogether stage, SavedTogether plain)
        {
            if (k < from || k >= until || (k - from) % Math.Max(every, 1) != 0)
                return;
            if (!placed)
                Place(stage, plain);

            var (width, height) = (2 * Cell, 2 * (Cell + Top));
            var rgb = new byte[width * height * 3];
            for (var i = 0; i < rgb.Length; i += 3)
                (rgb[i], rgb[i + 1], rgb[i + 2]) = (24, 24, 28);
            var depth = new float[width * height];
            Array.Fill(depth, float.NegativeInfinity);

            // Which body the animation alone has at each place of the right half: its edges are drawn over the bodies there.
            var alone = new int[width * height];
            var aloneDepth = new float[width * height];
            Array.Fill(aloneDepth, float.NegativeInfinity);

            for (var run = 0; run < 2; run++)
            {
                var shown = run == 0 ? plain : stage;
                for (var n = 0; n < pair.Length; n++)
                {
                    var b = pair[n];
                    var (body, fake, _) = shown.All[b];
                    var (root, bones) = (RootNow(fake), NowOf(fake, body));
                    var scratch = new Matrix4x4[bones.Length];
                    foreach (var drawn in models[b])
                    {
                        var at = Skinned(drawn, body, root, bones, scratch);
                        Paint(at, drawn.Corners, Tones[n % Tones.Length], run * Cell, Top, whole, wholeScale, rgb, null, 0, depth, width);
                        Paint(at, drawn.Corners, Tones[n % Tones.Length], run * Cell, Cell + 2 * Top, close, closeScale, rgb, null, 0, depth, width);
                        if (run == 0)
                        {
                            Paint(at, drawn.Corners, default, Cell, Top, whole, wholeScale, null, alone, n + 1, aloneDepth, width);
                            Paint(at, drawn.Corners, default, Cell, Cell + 2 * Top, close, closeScale, null, alone, n + 1, aloneDepth, width);
                        }
                    }
                }
            }

            for (var y = 0; y + 1 < height; y++)
            {
                for (var x = Cell + 1; x + 1 < width; x++)
                {
                    var here = alone[y * width + x];
                    if (here == alone[y * width + x + 1] && here == alone[(y + 1) * width + x])
                        continue;

                    var o = (y * width + x) * 3;
                    (rgb[o], rgb[o + 1], rgb[o + 2]) = (250, 250, 250);
                }
            }

            // A line between the two halves, so a body that goes along is seen against something that does not.
            for (var y = 0; y < height; y++)
            {
                var o = (y * width + Cell) * 3;
                (rgb[o], rgb[o + 1], rgb[o + 2]) = (70, 70, 78);
            }

            HandPicture.Text(rgb, width, 8, 3, "WITHOUT THE ANSWER TO STROKES", (230, 230, 230));
            HandPicture.Text(rgb, width, Cell + 8, 3, "WITH THE ANSWER TO STROKES - WHITE LINE: WITHOUT IT", (230, 230, 230));
            HandPicture.Text(rgb, width, 8, Cell + Top + 3, "THE HIPS FROM NEAR", (170, 170, 170));
            Directory.CreateDirectory(into);
            File.WriteAllBytes(Path.Combine(into, $"{word}-{Written++:000}.png"), HandPicture.Png(width, height, rgb));
        }

        private void Paint(Vector3[] at, int[] corners, Vector3 tone, int cx, int cy, Vector3 middle, float scale, byte[]? rgb, int[]? ids, int id, float[] depth, int width)
            => PaintMesh(at, corners, tone, cx, cy, Cell, middle, scale, right, above, toEye, rgb, ids, id, depth, width);
    }

    /// <summary> One mesh into one square of a picture, seen along an eye's own axes and lit from a little above; or, with <paramref name="ids"/>, only whose it is at each place. </summary>
    private static void PaintMesh(Vector3[] at, int[] corners, Vector3 tone, int cx, int cy, int cell, Vector3 middle, float scale, Vector3 right, Vector3 above, Vector3 toEye,
        byte[]? rgb, int[]? ids, int id, float[] depth, int width)
    {
        Vector3 Seen(Vector3 p) => new(cx + cell / 2 + (Vector3.Dot(p, right) - Vector3.Dot(middle, right)) * scale, cy + cell / 2 - (Vector3.Dot(p, above) - Vector3.Dot(middle, above)) * scale, Vector3.Dot(p, toEye));
        var light = Vector3.Normalize(toEye * 0.9f + above * 0.45f + right * 0.2f);
        for (var i = 0; i + 2 < corners.Length; i += 3)
        {
            var (a, b, c) = (at[corners[i]], at[corners[i + 1]], at[corners[i + 2]]);
            var (p, q, r) = (Seen(a), Seen(b), Seen(c));
            var normal = Vector3.Cross(b - a, c - a);
            var area = (q.X - p.X) * (r.Y - p.Y) - (r.X - p.X) * (q.Y - p.Y);
            if (normal.LengthSquared() < 1e-20f || MathF.Abs(area) < 1e-6f || !float.IsFinite(area))
                continue;

            var colour = tone * (0.3f + 0.7f * MathF.Abs(Vector3.Dot(Vector3.Normalize(normal), light)));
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
                    if (ids != null)
                        ids[y * width + x] = id;
                    if (rgb == null)
                        continue;

                    var o = (y * width + x) * 3;
                    (rgb[o], rgb[o + 1], rgb[o + 2]) = ((byte)Math.Clamp(colour.X, 0f, 255f), (byte)Math.Clamp(colour.Y, 0f, 255f), (byte)Math.Clamp(colour.Z, 0f, 255f));
                }
            }
        }
    }

    /// <summary> "scene-after FOLDER [draw=INTO] [every=N]": what a saved scene has of this plugin's own work in the game. For each body how far its hips, shoulders, head,
    /// hands and feet were from where the animation had them, how still each stayed in the world, and how far it was bent: so a hand that was put on a thing, and a body
    /// that leant to it, are told from the poses alone. With "draw=INTO" the user's own body and the one nearest it are drawn from the side for every so many frames: left
    /// as the animation had them, right as they were seen. No name is printed. </summary>
    public static void SavedBeforeAfter(string folder, string? into, int every)
    {
        var scene = ReadScene(folder);
        var word = Path.GetFileName(folder.TrimEnd('\\', '/'));
        Console.WriteLine(FormattableString.Invariant($"== {word}: {scene.Frames.Count} frames over {scene.Frames.Sum(f => f.Dt):F1} s, as the animation had the bodies and as they were seen =="));
        string[] watched = ["j_kosi", "j_sebo_c", "j_kao", "j_te_l", "j_te_r", "j_asi_d_l", "j_asi_d_r"];
        for (var b = 0; b < scene.Bodies.Count; b++)
        {
            var body = scene.Bodies[b];
            var frames = scene.Frames.Where(f => f.Present[b]).ToList();
            if (frames.Count == 0)
                continue;

            Vector3 At(SavedFrame f, Xform[] bones, string bone) => Vector3.Transform(bones[body.At[bone]].Pos, MatrixOf(f.Root[b]));
            static Vector3 Mean(Vector3[] all) => all.Aggregate(Vector3.Zero, (sum, v) => sum + v) / all.Length;
            var parts = new List<string>();
            foreach (var bone in watched.Where(body.At.ContainsKey))
            {
                var before = frames.Select(f => At(f, f.Before[b], bone)).ToArray();
                var after = frames.Select(f => At(f, f.After[b], bone)).ToArray();
                var moved = before.Zip(after, Vector3.Distance).ToArray();
                var (meanBefore, meanAfter) = (Mean(before), Mean(after));
                var off = meanAfter - meanBefore;
                parts.Add(FormattableString.Invariant($"{bone} {moved.Average() * 100f:F1} cm from the animation ({off.X * 100f:+0.0;-0.0} / {off.Y * 100f:+0.0;-0.0} / {off.Z * 100f:+0.0;-0.0}; {moved.Max() * 100f:F1} at the most), within {after.Max(v => Vector3.Distance(v, meanAfter)) * 100f:F1} cm of one place as seen and {before.Max(v => Vector3.Distance(v, meanBefore)) * 100f:F1} by the animation"));
            }

            float Bent(SavedFrame f, Xform[] bones) => body.At.ContainsKey("j_kubi") && body.At.ContainsKey("j_kosi") ? DeformMath.AngleDegrees(At(f, bones, "j_kubi") - At(f, bones, "j_kosi"), Vector3.UnitY) : float.NaN;
            Console.WriteLine(FormattableString.Invariant($"  Body{b + 1}{(body.Local ? " (the user's own)" : string.Empty)}: bent {frames.Average(f => Bent(f, f.Before[b])):F0} degrees by the animation and {frames.Average(f => Bent(f, f.After[b])):F0} as seen (at the most {frames.Max(f => Bent(f, f.Before[b])):F0} and {frames.Max(f => Bent(f, f.After[b])):F0})"));
            foreach (var part in parts)
                Console.WriteLine("      " + part);
        }

        if (into == null)
            return;

        // The user's own body and the one whose hips are nearest it.
        var own = Math.Max(scene.Bodies.FindIndex(body => body.Local), 0);
        var first = scene.Frames.First(f => f.Present[own]);
        Vector3 Hips(int b) => Vector3.Transform(first.Before[b][scene.Bodies[b].At["j_kosi"]].Pos, MatrixOf(first.Root[b]));
        var near = Enumerable.Range(0, scene.Bodies.Count).Where(b => b != own && first.Present[b]).OrderBy(b => Vector3.Distance(Hips(b), Hips(own))).DefaultIfEmpty(own).First();
        var pair = near == own ? new[] { own } : [own, near];
        var models = pair.Select(b => KissModels(scene, scene.Bodies[b])).ToArray();

        var way = pair.Length > 1 ? Hips(pair[1]) - Hips(pair[0]) : Vector3.UnitZ;
        way.Y = 0f;
        way = way.LengthSquared() > 1e-8f ? Vector3.Normalize(way) : Vector3.UnitZ;
        var toEye = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, way));
        var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, toEye));
        var above = Vector3.Cross(toEye, right);
        var (low, high) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
        foreach (var b in pair)
        {
            foreach (var bones in new[] { first.Before[b], first.After[b] })
            {
                foreach (var bone in bones)
                {
                    var at = Vector3.Transform(bone.Pos, MatrixOf(first.Root[b]));
                    var seen = new Vector2(Vector3.Dot(at, right), Vector3.Dot(at, above));
                    (low, high) = (Vector2.Min(low, seen), Vector2.Max(high, seen));
                }
            }
        }

        const int cell = 460, top = 14;
        Vector3[] tones = [new(236f, 190f, 170f), new(150f, 160f, 215f)];
        var middle = right * ((low.X + high.X) * 0.5f) + above * ((low.Y + high.Y) * 0.5f);
        var scale = (cell - 24) / MathF.Max(MathF.Max(high.X - low.X, high.Y - low.Y) * 1.1f, 0.5f);
        Directory.CreateDirectory(into);
        var written = 0;
        for (var k = 0; k < scene.Frames.Count; k += Math.Max(every, 1))
        {
            var frame = scene.Frames[k];
            if (pair.Any(b => !frame.Present[b]))
                continue;

            var (width, height) = (2 * cell, cell + top);
            var rgb = new byte[width * height * 3];
            for (var i = 0; i < rgb.Length; i += 3)
                (rgb[i], rgb[i + 1], rgb[i + 2]) = (24, 24, 28);
            var depth = new float[width * height];
            Array.Fill(depth, float.NegativeInfinity);
            for (var side = 0; side < 2; side++)
            {
                for (var n = 0; n < pair.Length; n++)
                {
                    var b = pair[n];
                    var bones = side == 0 ? frame.Before[b] : frame.After[b];
                    var scratch = new Matrix4x4[bones.Length];
                    foreach (var drawn in models[n])
                        PaintMesh(Skinned(drawn, scene.Bodies[b], frame.Root[b], bones, scratch), drawn.Corners, tones[n % tones.Length], side * cell, top, cell, middle, scale, right, above, toEye, rgb, null, 0, depth, width);
                }
            }

            for (var y = 0; y < height; y++)
            {
                var o = (y * width + cell) * 3;
                (rgb[o], rgb[o + 1], rgb[o + 2]) = (70, 70, 78);
            }

            HandPicture.Text(rgb, width, 8, 3, "AS THE ANIMATION HAD IT", (230, 230, 230));
            HandPicture.Text(rgb, width, cell + 8, 3, "AS IT WAS SEEN IN THE GAME", (230, 230, 230));
            File.WriteAllBytes(Path.Combine(into, $"after-{word}-{written++:000}.png"), HandPicture.Png(width, height, rgb));
        }

        Console.WriteLine($"  drawn: {written} pictures as {Path.Combine(into, $"after-{word}")}-000.png and on, one for every {every} saved frames");
    }
}
