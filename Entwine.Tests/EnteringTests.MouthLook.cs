using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> The scenes "mouth-look" draws: a name, the plug's thickness against the usual, how far the face is from the plug's base, how far the face looks down, and the mouth's "How wide". </summary>
    private static readonly (string Label, float Girth, float Distance, float Tilt, float Fit, float Tip)[] LookScenes =
    [
        ("usual, half in", 1f, 0.09f, 0f, 1f, 0f), ("4.3 cm, half in", 1.2f, 0.09f, 0f, 1f, 0f), ("5 cm, half in", 1.4f, 0.09f, 0f, 1f, 0f),
        ("6 cm, half in", 1.67f, 0.09f, 0f, 1f, 0f), ("6 cm, half in, looking down 28", 1.67f, 0.09f, 28f, 1f, 0f), ("6 cm, deep, looking down 28", 1.67f, 0.06f, 28f, 1f, 0f),
        ("4.3 cm, half in, head tipped back 28 on the neck", 1.2f, 0.09f, 0f, 1f, 28f), ("6 cm, half in, head tipped back 28 on the neck", 1.67f, 0.09f, 0f, 1f, 28f),
    ];

    /// <summary> "mouth-look [folder] [word] [meshes]": the real face's skin and the plug drawn solid, from the front, from a side in front and from the side, for a few plugs. </summary>
    public static void DrawGameMouthLook(string folder, string word, string meshes)
    {
        if (FaceModel() is not { } model)
        {
            Console.WriteLine("no face model: set ENTWINE_FACE_FILE to a face model made for this face");
            return;
        }

        Directory.CreateDirectory(folder);
        var was = onGameFace;
        onGameFace = true;
        try
        {
            var shown = meshes.Length > 0 ? meshes.Split(',').Select(int.Parse).ToArray() : [0];
            (string Name, float Turn, float Nod)[] views = [("front", 0f, 0f), ("from a side in front", 42f, 8f), ("side", 88f, 0f), ("from below", 20f, -35f)];
            const int cell = 380, top = 24;
            var scale = float.TryParse(Environment.GetEnvironmentVariable("ENTWINE_LOOK_SCALE"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var asked) ? asked : 2900f;
            var (width, height) = (cell * views.Length, (cell + top) * LookScenes.Length);
            var rgb = new byte[width * height * 3];
            var depth = new float[width * height];
            Array.Fill(rgb, (byte)20);
            Array.Fill(depth, float.MinValue);
            var png = typeof(HandPicture).GetMethod("Png", BindingFlags.NonPublic | BindingFlags.Static)!;
            var text = typeof(HandPicture).GetMethod("Text", BindingFlags.NonPublic | BindingFlags.Static)!;

            for (var s = 0; s < LookScenes.Length; s++)
            {
                var (label, girth, distance, tilt, fit, tip) = LookScenes[s];
                var (world, a, b, plugBody, face) = SkinScene(girth, distance, null, tilt, fit, tip);
                using var keepPlug = plugBody;
                using var keepFace = face;
                var e = MouthOf(b).Enter;
                var radius = LinkEngine.RadiusAtEntrance(a.Plugs[0], e.MouthAlong >= 0f ? e.MouthAlong : e.Outside, e.Girth);
                var chain = Enumerable.Range(0, a.Plugs[0].Count + 1).Select(i => ModelOf(face, a.Plugs[0].ChainWorld[i])).ToArray();
                LipsCrossing(face, a.Plugs[0], out var crossing);

                var corners = new List<Vector3>();
                var colours = new List<Vector3>();
                foreach (var m in shown)
                {
                    var mesh = model.Meshes[m];
                    var now = SkinNow(face, model, mesh);
                    var tint = new Vector3[now.Length];
                    for (var v = 0; v < now.Length; v++)
                    {
                        float lip = 0f, inside = 0f;
                        for (var k = 0; k < mesh.Influences; k++)
                        {
                            var (bone, weight) = (mesh.BoneOf[v * mesh.Influences + k], mesh.Weights[v * mesh.Influences + k] / 255f);
                            if (weight <= 0f || bone >= model.Bones.Length)
                                continue;
                            if (Array.IndexOf(InsideMouth, model.Bones[bone]) >= 0)
                                inside += weight;
                            else if (model.Bones[bone].Contains("lip", StringComparison.Ordinal))
                                lip += weight;
                        }

                        tint[v] = Vector3.Lerp(Vector3.Lerp(new Vector3(236f, 190f, 170f), new Vector3(214f, 96f, 120f), Math.Clamp(lip * 1.2f, 0f, 1f)), new Vector3(110f, 30f, 44f), Math.Clamp(inside * 1.5f, 0f, 1f));
                    }

                    foreach (var part in mesh.Parts)
                    {
                        if (part.AttributeMask != 0)
                            continue;
                        for (var i = part.Start; i + 2 < part.Start + part.Count && i + 2 < mesh.Indices.Length; i += 3)
                        {
                            for (var k = 0; k < 3; k++)
                            {
                                corners.Add(now[mesh.Indices[i + k]]);
                                colours.Add(tint[mesh.Indices[i + k]]);
                            }
                        }
                    }
                }

                const int round = 28;
                var rings = new Vector3[chain.Length][];
                for (var i = 0; i < chain.Length; i++)
                {
                    var way = Vector3.Normalize(chain[Math.Min(i + 1, chain.Length - 1)] - chain[Math.Max(i - 1, 0)]);
                    var aside = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, way));
                    var up = Vector3.Cross(way, aside);
                    rings[i] = Enumerable.Range(0, round).Select(k => chain[i] + (aside * MathF.Cos(k * MathF.Tau / round) + up * MathF.Sin(k * MathF.Tau / round)) * radius).ToArray();
                }

                var plug = new Vector3(150f, 160f, 215f);
                for (var i = 0; i + 1 < chain.Length; i++)
                {
                    for (var k = 0; k < round; k++)
                    {
                        var (p, q, r, t) = (rings[i][k], rings[i][(k + 1) % round], rings[i + 1][k], rings[i + 1][(k + 1) % round]);
                        corners.AddRange([p, q, r, q, t, r]);
                        colours.AddRange([plug, plug, plug, plug, plug, plug]);
                    }
                }

                var centre = new Vector3(0f, GameMouthLine - 0.012f, 0.075f);
                for (var w = 0; w < views.Length; w++)
                {
                    var (cx, cy) = (w * cell, s * (cell + top) + top);
                    var look = Quaternion.CreateFromAxisAngle(Vector3.UnitX, views[w].Nod * MathF.PI / 180f) * Quaternion.CreateFromAxisAngle(Vector3.UnitY, -views[w].Turn * MathF.PI / 180f);
                    Vector3 Seen(Vector3 p)
                    {
                        var q = Vector3.Transform(p - centre, look);
                        return new Vector3(cx + cell / 2 - q.X * scale, cy + cell / 2 - q.Y * scale, q.Z);
                    }

                    for (var i = 0; i + 2 < corners.Count; i += 3)
                    {
                        var (p, q, r) = (Seen(corners[i]), Seen(corners[i + 1]), Seen(corners[i + 2]));
                        var normal = Vector3.Cross(Vector3.Transform(corners[i + 1] - corners[i], look), Vector3.Transform(corners[i + 2] - corners[i], look));
                        if (normal.LengthSquared() < 1e-20f)
                            continue;
                        normal = Vector3.Normalize(normal);
                        var lit = 0.3f + 0.7f * MathF.Abs(Vector3.Dot(normal, Vector3.Normalize(new Vector3(0.25f, 0.35f, 0.9f))));
                        var area = (q.X - p.X) * (r.Y - p.Y) - (r.X - p.X) * (q.Y - p.Y);
                        if (MathF.Abs(area) < 1e-6f)
                            continue;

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

                text.Invoke(null, [rgb, width, 8, s * (cell + top) + 6, $"{label}  radius {Mm(radius)} mm  jaw {Jaw(face):F0} deg  plug {Mm(crossing.Y - GameMouthLine)} mm off the mouth line".ToUpperInvariant(), ((byte)230, (byte)230, (byte)230)]);
                foreach (var note in world.Notes.Where(n => n.Contains("stands like this", StringComparison.Ordinal) || n.Contains("the head turns", StringComparison.Ordinal)).Distinct())
                    Console.WriteLine("    " + (note.Contains("this: ", StringComparison.Ordinal) ? note[(note.IndexOf("this: ", StringComparison.Ordinal) + 6)..] : note));
                Console.WriteLine($"{label}: radius {Mm(radius)} mm, jaw {Jaw(face):F1} deg, head turned {e.HeadMeets.X * 180f / MathF.PI:F0} up {e.HeadMeets.Y * 180f / MathF.PI:F0} aside, plug {Mm(crossing.Y - GameMouthLine)} mm off the mouth line, corners {Mm(face.Now("j_f_uslip_l", 1).Pos.X)} mm out, "
                                  + $"upper lip {Mm(face.Now("j_f_ulip_02_l", 1).Pos.Y - face.Rest("j_f_ulip_02_l").Pos.Y)} mm up, lower lip {Mm(face.Rest("j_f_dlip_02_l").Pos.Y - face.Now("j_f_dlip_02_l", 1).Pos.Y)} mm down");
            }

            var path = Path.Combine(folder, $"mouth-look-{word}.png");
            File.WriteAllBytes(path, (byte[])png.Invoke(null, [width, height, rgb])!);
            Console.WriteLine(path);
        }
        finally
        {
            onGameFace = was;
        }
    }
}
