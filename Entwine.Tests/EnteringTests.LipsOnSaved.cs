using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> "lips-saved FOLDER...": where the lips of the real faces in saved scenes meet by their own skin, against their lip bones and the tip of the tongue, at rest. </summary>
    public static void LipsOnSaved(IEnumerable<string> folders)
    {
        var seen = new HashSet<string>();
        foreach (var folder in folders)
        {
            var scene = ReadScene(folder);
            foreach (var body in scene.Bodies)
            {
                foreach (var model in body.Models.Where(m => m.GamePath.EndsWith("_fac.mdl", StringComparison.Ordinal) || m.Path.EndsWith("_fac.mdl", StringComparison.Ordinal)))
                {
                    var bytes = model.Copy != null && File.Exists(Path.Combine(scene.Folder, model.Copy)) ? File.ReadAllBytes(Path.Combine(scene.Folder, model.Copy))
                        : File.Exists(model.Path) ? File.ReadAllBytes(model.Path) : GameInstall.Read(model.GamePath.Length > 0 ? model.GamePath : model.Path);
                    if (!seen.Add(body.Label + model.Path) || MdlGeometry.Parse(bytes, out var why) is not { } mdl)
                        continue;

                    Console.WriteLine($"{body.Label}: {Path.GetFileName(model.Path)}, {mdl.VertexCount} vertices");
                    var (upperLow, lowerHigh) = (new Vector3(0f, float.MaxValue, 0f), new Vector3(0f, float.MinValue, 0f));
                    var (ups, downs) = (new List<Vector3>(), new List<Vector3>());
                    foreach (var mesh in mdl.Meshes)
                    {
                        for (var v = 0; v < mesh.Positions.Length && mesh.Influences > 0; v++)
                        {
                            var p = mesh.Positions[v];
                            if (MathF.Abs(p.X) > 0.003f)
                                continue;
                            var (up, down) = (0f, 0f);
                            for (var k = 0; k < mesh.Influences; k++)
                            {
                                var bone = mesh.BoneOf[v * mesh.Influences + k];
                                if (bone == MdlGeometry.NoBone)
                                    continue;
                                var name = mdl.Bones[bone];
                                var w = mesh.Weights[v * mesh.Influences + k] / 255f;
                                if (LinkEngine.UpperLips.Contains(name))
                                    up += w;
                                else if (LinkEngine.LowerLips.Contains(name))
                                    down += w;
                            }

                            if (up > 0.5f)
                                ups.Add(p);
                            else if (down > 0.5f)
                                downs.Add(p);
                        }
                    }

                    if (ups.Count == 0 || downs.Count == 0)
                    {
                        Console.WriteLine($"  no lips told apart ({ups.Count} and {downs.Count})");
                        continue;
                    }

                    var front = MathF.Max(ups.Max(p => p.Z), downs.Max(p => p.Z));
                    foreach (var p in ups.Where(p => p.Z > front - 0.006f))
                        upperLow = p.Y < upperLow.Y ? p : upperLow;
                    foreach (var p in downs.Where(p => p.Z > front - 0.006f))
                        lowerHigh = p.Y > lowerHigh.Y ? p : lowerHigh;
                    var seam = 0.5f * (upperLow.Y + lowerHigh.Y);
                    string Mm2(float x) => (x * 1000f).ToString("F1", System.Globalization.CultureInfo.InvariantCulture);
                    Console.WriteLine($"  skin: the upper lip ends {Mm2(upperLow.Y - seam)} over and the lower begins {Mm2(lowerHigh.Y - seam)} from the line they meet at; the upper lip goes up to {Mm2(ups.Max(p => p.Y) - seam)}, the lower down to {Mm2(downs.Min(p => p.Y) - seam)}; front at z {Mm2(front)}");
                    foreach (var name in LinkEngine.UpperLips.Concat(LinkEngine.LowerLips).Concat(LinkEngine.Corners).Concat(["j_f_bero_01", "j_f_bero_02", "j_f_bero_03", "j_f_ago"]).Where(n => !n.EndsWith("_r", StringComparison.Ordinal)))
                    {
                        if (body.At.TryGetValue(name, out var at))
                            Console.WriteLine($"  {name}: {Mm2(body.RestModel[at].Pos.Y - seam)} up, {Mm2(body.RestModel[at].Pos.Z - front)} ahead of the front, {Mm2(body.RestModel[at].Pos.X)} aside");
                    }

                    if (body.At.TryGetValue("j_f_bero_03", out var tip) && body.At.TryGetValue("j_f_bero_02", out var behind))
                    {
                        var (a, b) = (body.RestModel[tip].Pos, body.RestModel[behind].Pos);
                        var way = Vector3.Normalize(a - b);
                        Console.WriteLine($"  the tongue's own line comes out of the front of the lips {Mm2(a.Y + way.Y * (front - a.Z) / MathF.Max(way.Z, 0.1f) - seam)} up from where they meet");
                    }
                }
            }
        }
    }
}
