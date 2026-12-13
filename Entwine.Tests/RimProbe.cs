using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> "intimate rim file.mdl [more.mdl]": the edge of each opening as the plugin finds it on real models (SurfaceMeasure.Rim). </summary>
internal static class RimProbe
{
    /// <summary> The models with one opening's side bones slid apart by <paramref name="slide"/> each, as the game moves skin with its bones. </summary>
    private static void WriteObj(string path, List<MdlGeometry> models, SurfaceRules.Opening opening, float slide)
    {
        using var file = new StreamWriter(path);
        var before = 1;
        foreach (var model in models)
        {
            foreach (var mesh in model.Meshes)
            {
                for (var v = 0; v < mesh.Positions.Length; v++)
                {
                    var moved = 0f;
                    for (var k = 0; k < mesh.Influences; k++)
                    {
                        var bone = mesh.BoneOf[v * mesh.Influences + k];
                        if (bone == MdlGeometry.NoBone || bone >= model.Bones.Length)
                            continue;

                        var share = mesh.Weights[v * mesh.Influences + k] / 255f;
                        moved += model.Bones[bone] == opening.Left ? share * slide : model.Bones[bone] == opening.Right ? -share * slide : 0f;
                    }

                    var at = mesh.Positions[v];
                    file.WriteLine(FormattableString.Invariant($"v {at.X + moved:F5} {at.Y:F5} {at.Z:F5}"));
                }

                for (var i = 0; i + 2 < mesh.Indices.Length; i += 3)
                    file.WriteLine($"f {before + mesh.Indices[i]} {before + mesh.Indices[i + 1]} {before + mesh.Indices[i + 2]}");
                before += mesh.Positions.Length;
            }
        }

        Console.WriteLine($"wrote {path}");
    }

    public static void Run(string[] paths)
    {
        string? folder = null;
        if (paths.Length > 2 && paths[0] == "obj")
            (folder, paths) = (paths[1], paths[2..]);

        var cloud = new SurfaceCloud();
        var bind = new BindPose();
        bind.Add("probe_above", -1, new Vector3(0f, 2f, 0f));
        var models = new List<MdlGeometry>();
        foreach (var path in paths)
        {
            var model = MdlGeometry.Parse(File.ReadAllBytes(path), out var why);
            Console.WriteLine(model == null ? $"{Path.GetFileName(path)}: not read: {why}" : $"{Path.GetFileName(path)}: {model.VertexCount} vertices, {model.Bones.Length} bones");
            if (model != null)
                models.Add(model);
        }

        foreach (var model in models)
        {
            foreach (var bone in model.Bones)
                bind.Add(bone, 0, Vector3.Zero);
        }

        for (var m = 0; m < models.Count; m++)
            cloud.Add(models[m], uint.MaxValue, null, bind, m);
        Console.WriteLine($"{cloud.Edge.Count} vertices by the openings");

        foreach (var opening in SurfaceRules.Openings)
        {
            Console.WriteLine($"== {opening.Label}: {opening.Left}, {opening.Right} ==");
            if (SurfaceMeasure.Rim(cloud, bind, opening, out var why) is not { } rim)
            {
                Console.WriteLine($"no edge: {why}");
                continue;
            }

            var (apart, length) = SurfaceMeasure.RimSize(rim);
            Console.WriteLine($"{rim.FirstSide} and {rim.SecondSide} vertices, ends {(rim.EndAfterFirst ? "yes" : "no")}/{(rim.EndAfterSecond ? "yes" : "no")}, {length * 1000f:F0} mm long, {apart * 1000f:F1} mm apart at rest, on {rim.Bones.Length} bones: {string.Join(", ", rim.Bones)}");
            var middle = Vector3.Zero;
            foreach (var at in rim.At)
                middle += at / rim.Count;
            Console.WriteLine($"middle at ({middle.X * 1000f:F0}, {middle.Y * 1000f:F0}, {middle.Z * 1000f:F0}) mm");
            Console.WriteLine($"in its middle half the edge is {rim.HalfApart * 1000f:F1} mm from the middle and follows its side bones {rim.Carry * 100f:F0} %: "
                              + string.Join(", ", new[] { 0.015f, 0.018f, 0.024f, 0.03f }.Select(r => $"a plug {r * 2000f:F0} mm thick takes them {MathF.Max(r - rim.HalfApart, 0f) / rim.Carry * 100f:F1} cm out")));
            if (folder != null)
            {
                foreach (var slide in new[] { 0f, 0.047f, MathF.Max(0.024f - rim.HalfApart, 0f) / rim.Carry })
                    WriteObj(Path.Combine(folder, $"{opening.Label}-{slide * 1000f:F0}.obj"), models, opening, slide);
            }

            var now = new Xform[rim.Bones.Length];
            var placed = new Vector3[rim.Count];
            foreach (var slide in new[] { 0f, 0.02f, 0.048f, 0.08f })
            {
                for (var b = 0; b < now.Length; b++)
                {
                    var move = rim.Bones[b] == opening.Left ? slide : rim.Bones[b] == opening.Right ? -slide : 0f;
                    now[b] = new Xform(new Vector3(move, 0f, 0f), Quaternion.Identity, Vector3.One);
                }

                rim.Place(now, placed);
                string Row(int from, int to) => string.Join("  ", Enumerable.Range(from, to - from).Select(v => $"{(placed[v].X - middle.X) * 1000f:F0}/{(placed[v].Z - middle.Z) * 1000f:F0}/{(placed[v].Y - middle.Y) * 1000f:F0}"));
                var widest = 0f;
                for (var v = 0; v < rim.FirstSide; v++)
                {
                    for (var w = rim.SecondStart; w < rim.SecondStart + rim.SecondSide; w++)
                    {
                        if (MathF.Abs(placed[v].Z - placed[w].Z) < 0.003f)
                            widest = MathF.Max(widest, placed[v].X - placed[w].X);
                    }
                }

                Console.WriteLine($"-- side bones {slide * 100f:F1} cm out each: widest {widest * 1000f:F0} mm across (left to right / front to back / up, mm from the middle)");
                Console.WriteLine($"   one side:   {Row(0, rim.FirstSide)}{(rim.EndAfterFirst ? "   end: " + Row(rim.FirstSide, rim.FirstSide + 1) : string.Empty)}");
                Console.WriteLine($"   the other:  {Row(rim.SecondStart, rim.SecondStart + rim.SecondSide)}{(rim.EndAfterSecond ? "   end: " + Row(rim.Count - 1, rim.Count) : string.Empty)}");
            }
        }
    }
}
