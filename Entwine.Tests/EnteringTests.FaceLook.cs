using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> Draws the faces a character can keep on, on the real face of a saved scene: from the front and from a side, one tile a face. </summary>
internal static partial class EnteringTests
{
    /// <summary> How far the tongue is under the skin of the lower lip and chin: of the tongue's points, how many have that skin right above them, and the deepest. </summary>
    private static string TongueInLip(List<Drawn> models, Vector3[][] placed, SavedBody body, Vector3 up, Vector3 front)
    {
        var names = new string[body.Total];
        foreach (var (name, at) in body.At)
            names[at] = name;

        float Share(Drawn drawn, int v, Func<string, bool> which)
        {
            var sum = 0f;
            for (var k = 0; k < drawn.Influences; k++)
            {
                var (bone, share) = (drawn.Bone[v * drawn.Influences + k], drawn.Share[v * drawn.Influences + k]);
                if (share > 0f && bone >= 0 && names[bone] != null && which(names[bone]))
                    sum += share;
            }

            return sum;
        }

        static bool Tongue(string bone) => bone.Contains("bero", StringComparison.Ordinal);
        static bool Lower(string bone) => bone is "j_f_ago" || bone.StartsWith("j_f_dlip", StringComparison.Ordinal) || bone.StartsWith("j_f_dslip", StringComparison.Ordinal) || bone.StartsWith("j_f_dmlip", StringComparison.Ordinal);

        var (points, skin, other) = (new List<Vector3>(), new List<Vector3>(), new List<Vector3>());
        for (var m = 0; m < models.Count; m++)
        {
            var drawn = models[m];
            var (tongue, lower) = (new float[drawn.At.Length], new float[drawn.At.Length]);
            for (var v = 0; v < drawn.At.Length; v++)
            {
                (tongue[v], lower[v]) = (Share(drawn, v, Tongue), Share(drawn, v, Lower));
                if (tongue[v] >= 0.5f)
                    points.Add(placed[m][v]);
            }

            for (var i = 0; i + 2 < drawn.Corners.Length; i += 3)
            {
                var (a, b, c) = (drawn.Corners[i], drawn.Corners[i + 1], drawn.Corners[i + 2]);
                if (tongue[a] + tongue[b] + tongue[c] > 0.3f)
                    continue;
                if (lower[a] + lower[b] + lower[c] < 1.5f)
                    continue;

                var into = drawn.Lip[a] + drawn.Lip[b] + drawn.Lip[c] > 0.6f && drawn.Inside[a] + drawn.Inside[b] + drawn.Inside[c] < 1.5f ? skin : other;
                into.Add(placed[m][a]);
                into.Add(placed[m][b]);
                into.Add(placed[m][c]);
            }
        }

        (int Count, float Deepest) Under(List<Vector3> triangles)
        {
            var (count, deepest) = (0, 0f);
            foreach (var point in points)
            {
                var nearest = float.MaxValue;
                for (var i = 0; i + 2 < triangles.Count; i += 3)
                {
                    var (e1, e2) = (triangles[i + 1] - triangles[i], triangles[i + 2] - triangles[i]);
                    var h = Vector3.Cross(up, e2);
                    var det = Vector3.Dot(e1, h);
                    if (MathF.Abs(det) < 1e-12f)
                        continue;
                    var s = point - triangles[i];
                    var u = Vector3.Dot(s, h) / det;
                    var q = Vector3.Cross(s, e1);
                    var w = Vector3.Dot(up, q) / det;
                    var t = Vector3.Dot(e2, q) / det;
                    if (u >= 0f && w >= 0f && u + w <= 1f && t > 0f && t < 0.02f)
                        nearest = MathF.Min(nearest, t);
                }

                if (nearest < float.MaxValue)
                {
                    count++;
                    deepest = MathF.Max(deepest, nearest);
                }
            }

            return (count, deepest);
        }

        if (points.Count == 0)
            return "no tongue in this face model";

        var (lip, rest) = (Under(skin), Under(other));
        var furthest = points.Max(p => Vector3.Dot(p, front)) - (skin.Count > 0 ? skin.Max(p => Vector3.Dot(p, front)) : 0f);
        return $"tongue, {points.Count} points: {lip.Count} under the lower lip (deepest {lip.Deepest * 1000f:F1} mm), {rest.Count} under the rest of the lower mouth (deepest {rest.Deepest * 1000f:F1} mm), tip {furthest * 1000f:F1} mm past the lip's front";
    }

    public static void DrawFaces(string folder, string into, string who, string which, float strength)
    {
        var scene = ReadScene(folder);
        if (scene.Frames.Count == 0)
            return;

        var index = who.Length > 0 ? scene.Bodies.FindIndex(b => b.Label.Contains(who, StringComparison.OrdinalIgnoreCase)) : scene.Bodies.FindIndex(b => b.Local);
        if (index < 0)
            index = 0;
        var body = scene.Bodies[index];
        var file = body.Table != null && File.Exists(body.Table) ? body.Table : Path.Combine(scene.Folder, "human.pbd");
        var table = File.Exists(file) ? RaceDeform.Parse(File.ReadAllBytes(file), out _) : null;
        var said = new List<string>();
        var models = ModelsOf(scene, body, BindOf(body), table, name => name.Contains("_fac", StringComparison.OrdinalIgnoreCase), new HashSet<string>(), said);
        foreach (var line in said)
            Console.WriteLine(line);

        var frame = scene.Frames.FirstOrDefault(f => f.Present[index]);
        if (frame == null || models.Count == 0)
        {
            Console.WriteLine($"{body.Label}: no face to draw");
            return;
        }

        var asked = which.Length > 0 ? which.Split(',') : null;
        var faces = new List<(string Label, string Id, Expression? Tried)> { ("as the game has it", string.Empty, null) };
        foreach (var expression in Expressions.All)
        {
            if (asked == null || asked.Contains(expression.Id))
                faces.Add(($"{expression.Label} ({expression.Id})", expression.Id, null));
        }

        // ENTWINE_FACE_TRY: other moves to try for a face, as "id|bone=x,y,z,turn|bone=...;id|...", in millimetres and degrees.
        var tries = (Environment.GetEnvironmentVariable("ENTWINE_FACE_TRY") ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (var n = 0; n < tries.Length; n++)
        {
            var parts = tries[n].Split('|');
            var basis = Array.Find(Expressions.All, e => e.Id == parts[0]);
            if (basis == null)
                continue;

            var moves = basis.Moves.ToList();
            foreach (var part in parts.Skip(1))
            {
                var (bone, numbers) = (part[..part.IndexOf('=')], part[(part.IndexOf('=') + 1)..].Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray());
                moves.RemoveAll(m => m.Bone == bone);
                if (numbers.Length >= 3 && numbers.Any(v => v != 0f))
                    moves.Add(new FaceMove(bone, new Vector3(numbers[0], numbers[1], numbers[2]) / 1000f, numbers.Length > 3 ? numbers[3] : 0f));
            }

            faces.Add(($"{basis.Id} try {n + 1}", basis.Id, basis with { Moves = moves.ToArray() }));
        }

        var cell = int.TryParse(Environment.GetEnvironmentVariable("ENTWINE_LOOK_CELL"), out var cellAsked) ? Math.Clamp(cellAsked, 160, 900) : 300;
        var across = faces.Count <= 4 ? 2 : 3;
        const int top = 22;
        // ENTWINE_LOOK_MOUTH=1 draws the mouth alone, close up, from the front and from the side.
        var mouth = Environment.GetEnvironmentVariable("ENTWINE_LOOK_MOUTH") == "1";
        (float Turn, float Nod)[] views = mouth ? [(0f, -8f), (78f, 0f)] : [(0f, 0f), (48f, 6f)];
        var (width, height) = (cell * views.Length * across, (cell + top) * ((faces.Count + across - 1) / across));
        var rgb = new byte[width * height * 3];
        var depth = new float[width * height];
        Array.Fill(rgb, (byte)20);
        Array.Fill(depth, float.MinValue);
        var png = typeof(HandPicture).GetMethod("Png", BindingFlags.NonPublic | BindingFlags.Static)!;
        var text = typeof(HandPicture).GetMethod("Text", BindingFlags.NonPublic | BindingFlags.Static)!;
        Vector3[] tints = [new(236f, 190f, 170f), new(70f, 110f, 190f), new(70f, 50f, 45f), new(90f, 60f, 50f), new(120f, 90f, 80f)];
        var scale = cell / (mouth ? 0.062f : 0.135f);
        var scratch = new Matrix4x4[body.Total];
        var headAt = body.At.TryGetValue("j_kao", out var found) ? found : 0;
        var (saved, savedStrength) = (body.Setup.HeldFace, body.Setup.HeldFaceStrength);

        for (var f = 0; f < faces.Count; f++)
        {
            using var fake = FakeOf(body);
            var slot = faces[f].Tried != null ? Array.FindIndex(Expressions.All, e => e.Id == faces[f].Id) : -1;
            var kept = slot >= 0 ? Expressions.All[slot] : null;
            if (slot >= 0)
                Expressions.All[slot] = faces[f].Tried!;
            var world = new World { Reactions = true };
            (body.Setup.HeldFace, body.Setup.HeldFaceStrength) = (faces[f].Id, strength);
            var member = world.Add(fake, body.Label, body.Setup);
            (member.IsLocal, member.Kin, member.NoAdult) = (body.Local, body.Kin, body.NoAdult);
            for (var k = 0; k < 120; k++)
            {
                Pose(fake, body, frame.Root[index], frame.Before[index]);
                world.Frame(1f / 60f);
            }

            if (slot >= 0)
                Expressions.All[slot] = kept!;
            var bones = NowOf(fake, body);
            var (corners, colours) = (new List<Vector3>(), new List<Vector3>());
            var placed = new Vector3[models.Count][];
            for (var m = 0; m < models.Count; m++)
            {
                var drawn = models[m];
                var at = Skinned(drawn, body, frame.Root[index], bones, scratch);
                placed[m] = at;
                foreach (var corner in drawn.Corners)
                {
                    corners.Add(at[corner]);
                    var tint = tints[Math.Min(m, tints.Length - 1)];
                    colours.Add(m > 0 ? tint : Vector3.Lerp(Vector3.Lerp(tint, new Vector3(214f, 96f, 120f), Math.Clamp(drawn.Lip[corner] * 1.2f, 0f, 1f)), new Vector3(110f, 30f, 44f), Math.Clamp(drawn.Inside[corner] * 1.5f, 0f, 1f)));
                }
            }

            var turned = Quaternion.Normalize(frame.Root[index].Rot * frame.Before[index][headAt].Rot * Quaternion.Conjugate(body.RestModel[headAt].Rot));
            var (up, front) = (Vector3.Transform(Vector3.UnitY, turned), Vector3.Transform(Vector3.UnitZ, turned));
            Console.WriteLine($"  {faces[f].Label}: {TongueInLip(models, placed, body, up, front)}");
            var side = Vector3.Cross(up, front);
            var centre = Vector3.Transform(frame.Before[index][headAt].Pos, MatrixOf(frame.Root[index])) + (mouth ? up * -0.012f + front * 0.07f : up * 0.018f + front * 0.045f);
            var (tileX, tileY) = (f % across * cell * views.Length, f / across * (cell + top));
            for (var w = 0; w < views.Length; w++)
            {
                var (cx, cy) = (tileX + w * cell, tileY + top);
                var (turn, nod) = (views[w].Turn * MathF.PI / 180f, views[w].Nod * MathF.PI / 180f);
                var toEye = Vector3.Normalize(front * (MathF.Cos(turn) * MathF.Cos(nod)) + side * (MathF.Sin(turn) * MathF.Cos(nod)) + up * MathF.Sin(nod));
                var right = Vector3.Normalize(Vector3.Cross(up, toEye));
                var above = Vector3.Cross(toEye, right);
                Vector3 Seen(Vector3 p)
                {
                    var d = p - centre;
                    return new Vector3(cx + cell / 2 + Vector3.Dot(d, right) * scale, cy + cell / 2 - Vector3.Dot(d, above) * scale, Vector3.Dot(d, toEye));
                }

                for (var i = 0; i + 2 < corners.Count; i += 3)
                {
                    var (p, q, r) = (Seen(corners[i]), Seen(corners[i + 1]), Seen(corners[i + 2]));
                    var normal = Vector3.Cross(corners[i + 1] - corners[i], corners[i + 2] - corners[i]);
                    var area = (q.X - p.X) * (r.Y - p.Y) - (r.X - p.X) * (q.Y - p.Y);
                    if (normal.LengthSquared() < 1e-20f || MathF.Abs(area) < 1e-6f)
                        continue;

                    var lit = 0.35f + 0.65f * MathF.Abs(Vector3.Dot(Vector3.Normalize(normal), Vector3.Normalize(toEye * 0.9f + above * 0.35f + right * 0.25f)));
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
                            var c = (colours[i] * wp + colours[i + 1] * wq + colours[i + 2] * wr) * lit;
                            (rgb[(y * width + x) * 3], rgb[(y * width + x) * 3 + 1], rgb[(y * width + x) * 3 + 2]) = ((byte)Math.Clamp(c.X, 0f, 255f), (byte)Math.Clamp(c.Y, 0f, 255f), (byte)Math.Clamp(c.Z, 0f, 255f));
                        }
                    }
                }
            }

            text.Invoke(null, [rgb, width, tileX + 6, tileY + 6, faces[f].Label.ToUpperInvariant(), ((byte)230, (byte)230, (byte)230)]);
        }

        (body.Setup.HeldFace, body.Setup.HeldFaceStrength) = (saved, savedStrength);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(into))!);
        File.WriteAllBytes(into, (byte[])png.Invoke(null, [width, height, rgb])!);
        Console.WriteLine($"{body.Label}: {faces.Count} faces at {strength * 100f:F0} % drawn to {into}");
    }
}
