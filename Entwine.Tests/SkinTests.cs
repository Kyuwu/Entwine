using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Entwine.Deform;
using static Entwine.Tests.BustKit;

namespace Entwine.Tests;

/// <summary> The real surface of a body: reading models, reshaping them for another kind of body. </summary>
internal static partial class SkinTests
{
    /// <summary> Where TexTools keeps the game's skeletons at rest and its reshaping tables as text, if it is installed. </summary>
    internal const string TexToolsSkeletons = @"C:\Program Files\FFXIV TexTools\FFXIV_TexTools\Skeletons";

    /// <summary> A skeleton at rest from a TexTools .skel file: one bone a line, each with its place against the bone it hangs on. </summary>
    internal static BindPose? TexToolsBind(string path)
    {
        if (!File.Exists(path))
            return null;

        var bind = new BindPose();
        var model = new List<Matrix4x4>();
        foreach (var line in File.ReadLines(path))
        {
            if (line.Length < 2)
                continue;

            using var json = JsonDocument.Parse(line);
            var root = json.RootElement;
            var m = root.GetProperty("PoseMatrix").EnumerateArray().Select(v => v.GetSingle()).ToArray();
            var local = new Matrix4x4(m[0], m[1], m[2], m[3], m[4], m[5], m[6], m[7], m[8], m[9], m[10], m[11], m[12], m[13], m[14], m[15]);
            var parent = root.GetProperty("BoneParent").GetInt32();
            var world = parent >= 0 && parent < model.Count ? local * model[parent] : local;
            model.Add(world);
            bind.Add(root.GetProperty("BoneName").GetString() ?? string.Empty, parent, world.Translation);
        }

        return bind.Count > 0 ? bind : null;
    }

    /// <summary> Every ready-made place of the kinds that are measured. </summary>
    internal static List<SpotSetup> MeasuredPlaces()
    {
        var spots = new List<SpotSetup>();
        foreach (var id in new[] { PartTemplates.Chest, PartTemplates.Butt, PartTemplates.Belly, PartTemplates.Hips, PartTemplates.Thighs, PartTemplates.InnerThighs, PartTemplates.Waist, PartTemplates.Back })
            spots.AddRange(PartTemplates.NewSpots(id));
        return spots;
    }

    private static (MdlGeometry? Model, string Why) ReadModel(string path)
    {
        try
        {
            var model = MdlGeometry.Parse(File.ReadAllBytes(path), out var why);
            return (model, why);
        }
        catch (Exception e)
        {
            return (null, e.GetType().Name);
        }
    }

    /// <summary> The words of the skin probe that are not model files; and "chain=FILE". </summary>
    private static readonly string[] ProbeWords = ["penis", "profile", "front", "bones", "allbones"];

    private const string ChainWord = "chain=";

    /// <summary> "skin [kind] [words] file.mdl ...": measures a body that shows these models. </summary>
    public static void Probe(string[] args)
    {
        ushort kind = 201;
        var job = new SurfaceJob();
        foreach (var arg in args)
        {
            if (ushort.TryParse(arg, out var number))
                kind = number;
            else if (!ProbeWords.Contains(arg) && !arg.StartsWith(ChainWord, StringComparison.Ordinal))
                job.Models.Add(new SurfaceJob.ModelSeen(arg, string.Empty, uint.MaxValue));
        }

        job.Kind = kind;
        job.PenisPlug = args.Contains("penis");
        job.Bind = TexToolsBind(Path.Combine(TexToolsSkeletons, $"c{kind:D4}b0001.skel"));

        if (args.FirstOrDefault(a => a.StartsWith(ChainWord, StringComparison.Ordinal)) is { } chainArg && job.Bind != null
            && !job.Bind.TryGet(SurfaceRules.ShaftChain[0], out _) && ReadModel(chainArg[ChainWord.Length..]).Model is { } rigged)
        {
            var sums = new Vector3[SurfaceRules.ShaftChain.Length];
            var counts = new int[SurfaceRules.ShaftChain.Length];
            foreach (var mesh in rigged.Meshes)
            {
                for (var v = 0; v < mesh.Positions.Length && mesh.Influences > 0; v++)
                {
                    var (bestBone, _) = MostCarrying(mesh, v);
                    var link = bestBone >= 0 && bestBone < rigged.Bones.Length ? Array.IndexOf(SurfaceRules.ShaftChain, rigged.Bones[bestBone]) : -1;
                    if (link >= 0)
                        (sums[link], counts[link]) = (sums[link] + mesh.Positions[v], counts[link] + 1);
                }
            }

            var at = new Vector3?[sums.Length];
            for (var i = 0; i < sums.Length; i++)
                at[i] = counts[i] > 0 ? sums[i] / counts[i] : null;
            for (var i = 0; i < at.Length; i++)
            {
                if (at[i] != null)
                    continue;
                var before = Array.FindLastIndex(at, i, a => a != null);
                var after = Array.FindIndex(at, i, a => a != null);
                at[i] = before >= 0 && after >= 0 ? (at[before]!.Value + at[after]!.Value) / 2f : before >= 0 ? at[before] : after >= 0 ? at[after] : null;
            }

            for (var i = 0; i < at.Length; i++)
            {
                if (at[i] is { } point)
                {
                    job.Bind.Add(SurfaceRules.ShaftChain[i], -1, point);
                    Console.WriteLine($"chain (estimated): {SurfaceRules.ShaftChain[i]} at {point:F3}");
                }
            }
        }

        job.Spots.AddRange(MeasuredPlaces());
        var said = new List<string>();
        var surface = SurfaceWork.Run(job, ReadModel, null, said);
        foreach (var line in said)
            Console.WriteLine(line);
        Console.WriteLine(surface == null ? "no surface" : $"{surface.Count} places");

        if (args.Contains("profile") && job.Bind != null && surface != null)
        {
            var chest = job.Spots.First(s => s.Template == PartTemplates.Chest && s.Bone.EndsWith("_l", StringComparison.Ordinal));
            if (surface.TryGet(BodySurface.KeyOf(chest), out var measure) && job.Bind.TryGet(chest.Bone, out var bone))
            {
                var cloud = ModelsCloud(job);

                var outward = Vector3.Normalize(chest.Out);
                var middle = bone + chest.Shift + measure.Aside;
                var bins = new List<float>[16];
                for (var i = 0; i < cloud.At.Count; i++)
                {
                    var off = cloud.At[i] - middle;
                    if (cloud.At[i].X < -0.01f)
                        continue;

                    var depth = Vector3.Dot(off, outward);
                    var beside = (off - outward * depth).Length();
                    var bin = (int)(beside * 100f);
                    if (bin < bins.Length && depth > 0f)
                        (bins[bin] ??= new List<float>()).Add(measure.Depth - depth);
                }

                for (var b = 0; b < bins.Length; b++)
                {
                    if (bins[b] is not { Count: > 0 } list)
                        continue;

                    list.Sort();
                    Console.WriteLine($"  {b,2}-{b + 1,2} cm out: lowest drop {list[0] * 100f:F1} cm, middle {list[list.Count / 2] * 100f:F1}, {list.Count} vertices");
                }

                var one = Vector3.Normalize(Vector3.Cross(outward, Vector3.UnitY));
                var two = Vector3.Cross(outward, one);
                var sectors = new float[8, 16];
                for (var s = 0; s < 8; s++)
                    for (var b = 0; b < 16; b++)
                        sectors[s, b] = float.NaN;
                for (var i = 0; i < cloud.At.Count; i++)
                {
                    var off = cloud.At[i] - middle;
                    if (cloud.At[i].X < -0.01f)
                        continue;

                    var depth = Vector3.Dot(off, outward);
                    var flat = off - outward * depth;
                    var bin = (int)(flat.Length() * 100f);
                    var s = (int)((MathF.Atan2(Vector3.Dot(flat, two), Vector3.Dot(flat, one)) + MathF.PI) / (MathF.PI / 4f)) & 7;
                    if (bin < 16 && depth > 0f && !(sectors[s, bin] <= measure.Depth - depth))
                        sectors[s, bin] = measure.Depth - depth;
                }

                for (var s = 0; s < 8; s++)
                {
                    var angle = -MathF.PI + (s + 0.5f) * MathF.PI / 4f;
                    var way = one * MathF.Cos(angle) + two * MathF.Sin(angle);
                    var row = string.Join(" ", Enumerable.Range(0, 16).Select(b => float.IsNaN(sectors[s, b]) ? "  -  " : $"{sectors[s, b] * 100f,5:F1}"));
                    Console.WriteLine($"  toward {way.X:+0.0;-0.0},{way.Y:+0.0;-0.0},{way.Z:+0.0;-0.0}: {row}");
                }
            }
        }

        if (args.Contains("front") && job.Bind != null)
        {
            var cloud = ModelsCloud(job);

            for (var z = 0.10f; z < 0.60f; z += 0.025f)
            {
                var (low, high, wide, count) = (float.MaxValue, float.MinValue, 0f, 0);
                for (var i = 0; i < cloud.At.Count; i++)
                {
                    var p = cloud.At[i];
                    if (p.Z < z || p.Z >= z + 0.025f || MathF.Abs(p.X) > 0.08f || p.Y < 0.6f || p.Y > 1.1f)
                        continue;
                    (low, high, wide, count) = (MathF.Min(low, p.Y), MathF.Max(high, p.Y), MathF.Max(wide, MathF.Abs(p.X)), count + 1);
                }

                if (count > 0)
                    Console.WriteLine($"  z {z:F3}: {count} vertices, height {low:F3} .. {high:F3}, half wide {wide:F3}");
            }
        }

        if (args.Contains("allbones"))
        {
            foreach (var seen in job.Models)
            {
                if (ReadModel(seen.Path).Model is not { } model)
                    continue;

                var most = new int[model.Bones.Length];
                var lows = new Vector3[model.Bones.Length];
                var highs = new Vector3[model.Bones.Length];
                Array.Fill(lows, new Vector3(float.MaxValue));
                Array.Fill(highs, new Vector3(float.MinValue));
                foreach (var mesh in model.Meshes)
                {
                    for (var v = 0; v < mesh.Positions.Length && mesh.Influences > 0; v++)
                    {
                        var (best, _) = MostCarrying(mesh, v);
                        if (best < 0 || best >= most.Length)
                            continue;
                        most[best]++;
                        (lows[best], highs[best]) = (Vector3.Min(lows[best], mesh.Positions[v]), Vector3.Max(highs[best], mesh.Positions[v]));
                    }
                }

                Console.WriteLine($"{Path.GetFileName(seen.Path)}: {model.Bones.Length} bones, attributes {string.Join(" ", model.Attributes)}");
                for (var b = 0; b < model.Bones.Length; b++)
                {
                    if (most[b] > 0)
                        Console.WriteLine($"  {model.Bones[b]}: {most[b]} vertices, {lows[b]:F3} .. {highs[b]:F3}");
                }
            }
        }

        if (args.Contains("bones") && job.Bind != null)
        {
            var cloud = ModelsCloud(job);

            for (var b = 0; b < cloud.Bones.Count; b++)
            {
                var (min, max, count) = (new Vector3(float.MaxValue), new Vector3(float.MinValue), 0);
                for (var i = 0; i < cloud.At.Count; i++)
                {
                    if (cloud.Bone[i] != b)
                        continue;

                    (min, max) = (Vector3.Min(min, cloud.At[i]), Vector3.Max(max, cloud.At[i]));
                    count++;
                }

                job.Bind.TryGet(cloud.Bones[b], out var at);
                Console.WriteLine($"  {cloud.Bones[b]}: {count} vertices, {min:F3} .. {max:F3}, bone at {at:F3}");
            }
        }
    }

    /// <summary> The bone that carries most of a vertex, and how much; -1 for none. </summary>
    private static (int Bone, int Weight) MostCarrying(MdlGeometry.Mesh mesh, int v)
    {
        var (best, bestWeight) = (-1, -1);
        for (var k = 0; k < mesh.Influences; k++)
        {
            var bone = mesh.BoneOf[v * mesh.Influences + k];
            if (bone != MdlGeometry.NoBone && mesh.Weights[v * mesh.Influences + k] > bestWeight)
                (best, bestWeight) = (bone, mesh.Weights[v * mesh.Influences + k]);
        }

        return (best, bestWeight);
    }

    /// <summary> Every model of a probe's body that can be read, in one cloud on its skeleton. </summary>
    private static SurfaceCloud ModelsCloud(SurfaceJob job)
    {
        var cloud = new SurfaceCloud();
        foreach (var seen in job.Models)
        {
            if (ReadModel(seen.Path).Model is { } model)
                cloud.Add(model, seen.Attributes, null, job.Bind!, 0);
        }

        return cloud;
    }

    /// <summary> Files of body mods on this computer, only ever read: those named in the environment variable ENTWINE_SKIN_FILES, separated by semicolons. </summary>
    private static readonly string[] SkinFiles = (Environment.GetEnvironmentVariable("ENTWINE_SKIN_FILES") ?? string.Empty)
        .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary> The model files among them: first a Rue+ body's chest and legs (c0201e0000_top.mdl, c0201e0000_dwn.mdl), then any other body models. </summary>
    internal static readonly string[] RealModels = SkinFiles.Where(f => f.EndsWith(".mdl", StringComparison.OrdinalIgnoreCase)).ToArray();

    /// <summary> That body mod's own reshaping table among them (human.pbd), or none. </summary>
    private static readonly string RealTable = SkinFiles.FirstOrDefault(f => f.EndsWith(".pbd", StringComparison.OrdinalIgnoreCase)) ?? string.Empty;

    public static void Run(T t)
    {
        RealFiles(t);
        DamagedFiles(t);
        SwitchedOffParts(t);
        MadeUpChest(t);
        OtherPlaces(t);
        WhatTheLogSays(t);
        Reshaping(t);
        ReachesThePlace(t);
        NoJumps(t);
        KeptSkin(t);
    }

    /// <summary> The skin kept of a penis and of a neck follows the bones that carry it; too little skin is not kept. </summary>
    private static void KeptSkin(T t)
    {
        var bind = new BindPose();
        bind.Add("n_root", -1, Vector3.Zero);
        var names = SurfaceRules.ShaftChain;
        const float piece = 0.03f, radius = 0.02f;
        for (var i = 0; i < names.Length; i++)
            bind.Add(names[i], i, new Vector3(0f, 0.9f, piece * i));

        const int round = 12, rings = 21;
        var (skin, triangles) = (new List<SurfaceCloud.EdgeVertex>(), new List<int>());
        for (var r = 0; r < rings; r++)
        {
            var z = piece * (names.Length - 1) * r / (rings - 1);
            var at = Math.Min((int)(z / piece + 1e-4f), names.Length - 1);
            var share = Math.Clamp(z / piece - at, 0f, 1f);
            for (var k = 0; k < round; k++)
            {
                var angle = k * 2f * MathF.PI / round;
                var p = new Vector3(radius * MathF.Cos(angle), 0.9f + radius * MathF.Sin(angle), z);
                skin.Add(share > 1e-3f && at + 1 < names.Length ? new SurfaceCloud.EdgeVertex(p, [names[at], names[at + 1]], [1f - share, share]) : new SurfaceCloud.EdgeVertex(p, [names[at]], [1f]));
                if (r == 0)
                    continue;

                var (a, b, c, d) = ((r - 1) * round + k, (r - 1) * round + (k + 1) % round, r * round + k, r * round + (k + 1) % round);
                triangles.AddRange([a, b, c, b, d, c]);
            }
        }

        var sample = ShaftSample.From(skin, triangles, bind);
        t.Check($"skin: the skin of a penis is kept with its bones: {sample?.Count ?? 0} of {skin.Count} points, {(sample?.Triangles.Length ?? 0) / 3} of {triangles.Count / 3} triangles, along a chain of {sample?.Chain.Length ?? 0} bones {(sample?.ChainAlong[^1] ?? 0f) * 100f:F1} cm long",
            sample is { Count: rings * round } && sample.Triangles.Length == triangles.Count && sample.Chain.Length == names.Length && MathF.Abs(sample.ChainAlong[^1] - piece * (names.Length - 1)) < 1e-5f);
        if (sample == null)
            return;

        Xform[] Bones(Func<string, Xform, Xform> change) => sample.Bones.Select(name => bind.TryGetRest(name, out var rest) ? change(name, rest) : default).ToArray();
        float OffLine(Vector3 p) => new Vector2(p.X, p.Y - 0.9f).Length();
        var into = new Vector3[sample.Count];
        sample.Place(Bones((_, rest) => rest), into);
        var rested = Enumerable.Range(0, into.Length).Max(v => Vector3.Distance(into[v], sample.At[v]));
        var shift = new Vector3(0.01f, 0f, 0f);
        sample.Place(Bones((_, rest) => rest with { Pos = rest.Pos + shift }), into);
        var moved = Enumerable.Range(0, into.Length).Max(v => Vector3.Distance(into[v], sample.At[v] + shift));
        sample.Place(Bones((name, rest) => name == names[2] ? rest with { Scale = new Vector3(0.5f, 0.5f, 1f) } : rest), into);
        var (thinned, kept, between) = (OffLine(into[8 * round]), OffLine(into[0]), OffLine(into[10 * round]));
        t.Check($"skin: placed by its bones at rest it lies where the model has it ({rested * 1000f:F3} mm off at the most); with every bone moved 1 cm it has moved 1 cm ({moved * 1000f:F3} mm off); with one bone half as thick the skin that bone carries is {thinned * 1000f:F1} mm from the line, the skin of the first bone still {kept * 1000f:F1}, and skin half on the next {between * 1000f:F1}",
            rested < 1e-5f && moved < 1e-5f && MathF.Abs(thinned - 0.5f * radius) < 1e-4f && MathF.Abs(kept - radius) < 1e-4f && between > 0.5f * radius + 1e-3f && between < radius - 1e-3f);
        t.Check($"skin: every point knows how far along the chain it lies ({sample.Along[8 * round] * 100f:F1} cm for the skin at the third bone, {sample.Along[^1] * 100f:F1} at the tip)",
            MathF.Abs(sample.Along[8 * round] - 8 * piece * (names.Length - 1) / (rings - 1)) < 1e-4f && MathF.Abs(sample.Along[^1] - piece * (names.Length - 1)) < 1e-4f);
        t.Check("skin: too little skin, or skin without triangles, is not kept: such a body goes by what was measured of it at rest",
            ShaftSample.From(skin.Take(SurfaceMeasure.ShaftLeast - 1).ToList(), triangles, bind) == null && ShaftSample.From(skin, [], bind) == null);

        var neckBind = new BindPose();
        neckBind.Add("n_root", -1, Vector3.Zero);
        neckBind.Add(NeckSample.Bone, 0, new Vector3(0f, 1.4f, 0f));
        var middle = new Vector3(0f, 1.42f, 0f);
        List<SurfaceCloud.EdgeVertex> Ring(int points) => Enumerable.Range(0, points)
            .Select(k => new SurfaceCloud.EdgeVertex(middle + new Vector3(MathF.Cos(k * 2f * MathF.PI / points), 0f, MathF.Sin(k * 2f * MathF.PI / points)) * 0.03f, [NeckSample.Bone], [1f])).ToList();
        var neck = NeckSample.From(Ring(96), neckBind);
        var many = NeckSample.From(Ring(5000), neckBind);
        var (inMiddle, aside, followed) = (0f, 0f, 0f);
        if (neck != null)
        {
            var placed = new Vector3[neck.Count];
            neck.Place([new Xform(new Vector3(0f, 1.4f, 0f), Quaternion.Identity, Vector3.One)], placed);
            (inMiddle, aside) = (NeckSample.Near(placed, middle), NeckSample.Near(placed, middle + new Vector3(0.01f, 0f, 0f)));
            neck.Place([new Xform(new Vector3(0.05f, 1.4f, 0f), Quaternion.Identity, Vector3.One)], placed);
            followed = NeckSample.Near(placed, middle + new Vector3(0.05f, 0f, 0f));
        }

        t.Check($"skin: the skin of a neck is kept too ({neck?.Count ?? 0} points; of 5000 only {many?.Count ?? 0}): it is {inMiddle * 1000f:F1} mm from the middle of a neck 30 mm thick, {aside * 1000f:F1} mm from a place 10 mm to the side, and with the neck bone moved 5 cm it has gone along ({followed * 1000f:F1} mm from the new middle); fewer than {NeckSample.Least} points are not kept",
            neck is { Count: 96 } && many is { Count: > 0 and <= NeckSample.Most } && MathF.Abs(inMiddle - 0.03f) < 1e-4f && MathF.Abs(aside - 0.02f) < 1e-4f && MathF.Abs(followed - 0.03f) < 1e-4f
            && NeckSample.From(Ring(NeckSample.Least - 1), neckBind) == null);
    }

    private static float MaxAbs(Vector3 v) => MathF.Max(MathF.Abs(v.X), MathF.Max(MathF.Abs(v.Y), MathF.Abs(v.Z)));

    /// <summary> The bounding box a model file gives for all of it, which the tool that wrote it worked out from the same vertices. </summary>
    private static (Vector3 Min, Vector3 Max)? FileBoxes(byte[] d)
    {
        try
        {
            var at = 0;
            uint U32() { var v = BitConverter.ToUInt32(d, at); at += 4; return v; }
            int U16() { var v = BitConverter.ToUInt16(d, at); at += 2; return v; }
            int U8() => d[at++];
            float F() { var v = BitConverter.ToSingle(d, at); at += 4; return v; }

            var version = U32();
            at = 12;
            var declarations = U16();
            at = 0x44 + declarations * 17 * 8;
            U16();
            U16();
            var strings = (int)U32();
            at += strings;
            var header = at;
            at += 4;
            int meshes = U16(), attributes = U16(), submeshes = U16(), materials = U16(), bones = U16(), tables = U16();
            int shapes = U16(), shapeMeshes = U16(), shapeValues = U16();
            U8();
            U8();
            var elementIds = U16();
            var terrainMeshes = U8();
            var flags2 = U8();
            at += 8;
            U16();
            var terrainSubmeshes = U16();
            at += 4;
            var tableTotal = U16();
            at = header + 56;
            at += elementIds * 32 + 3 * 60 + ((flags2 & 0x10) != 0 ? 3 * 40 : 0) + meshes * 36 + attributes * 4 + terrainMeshes * 20
                + submeshes * 16 + terrainSubmeshes * 12 + materials * 4 + bones * 4;
            at += version == MdlGeometry.Version5 ? tables * 132 : tables * 4 + tableTotal * 2;
            at += shapes * 16 + shapeMeshes * 12 + shapeValues * 4;
            var boneMap = (int)U32();
            at += boneMap;
            var padding = U8();
            at += padding + 32;
            var min = new Vector3(F(), F(), F());
            F();
            var max = new Vector3(F(), F(), F());
            return (min, max);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static void RealFiles(T t)
    {
        var found = RealModels.Where(File.Exists).ToArray();
        if (found.Length < 2)
        {
            Console.WriteLine($"note  skin: only {found.Length} of the real model files are on this computer: reading them is not checked");
            return;
        }

        foreach (var path in found)
        {
            var name = SurfaceWork.NameOf(path);
            var data = File.ReadAllBytes(path);
            var model = MdlGeometry.Parse(data, out var why);
            if (model == null)
            {
                t.Check($"skin: {name} is read ({why})", false);
                continue;
            }

            var (vertices, off) = (0, 0);
            foreach (var mesh in model.Meshes)
            {
                for (var v = 0; mesh.Influences > 0 && v < mesh.Positions.Length; v++)
                {
                    var sum = 0;
                    for (var k = 0; k < mesh.Influences; k++)
                        sum += mesh.Weights[v * mesh.Influences + k];
                    vertices++;
                    if (Math.Abs(sum - 255) > 3)
                        off++;
                }
            }

            t.Check($"skin: {name} is read (version {model.Version & 0xFF}, {model.Meshes.Length} meshes, {model.VertexCount} vertices, {model.Bones.Length} bones) and every vertex's weights add up to the whole of it ({off} of {vertices} do not)",
                model.VertexCount > 500 && vertices > 0 && off == 0);

            if (FileBoxes(data) is not { } boxes)
            {
                t.Check($"skin: {name}: the file's own bounding boxes can be found", false);
                continue;
            }

            var (min, max) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
            foreach (var mesh in model.Meshes)
            {
                foreach (var p in mesh.Positions)
                    (min, max) = (Vector3.Min(min, p), Vector3.Max(max, p));
            }

            var worst = MathF.Max(MaxAbs(min - boxes.Min), MaxAbs(max - boxes.Max));
            t.Check($"skin: {name}: its vertices fill the box the file itself gives to within {worst * 1000f:F2} mm ({(max - min).Y * 100f:F0} cm high)", worst < 0.001f && (max - min).Y > 0.1f);

            var wrong = 0;
            var breast = 0;
            foreach (var mesh in model.Meshes)
            {
                for (var v = 0; v < mesh.Positions.Length; v++)
                {
                    for (var k = 0; k < mesh.Influences; k++)
                    {
                        var weight = mesh.Weights[v * mesh.Influences + k];
                        if (weight < 128)
                            continue;

                        var bone = model.Bones[mesh.BoneOf[v * mesh.Influences + k]];
                        if (!bone.Contains("mune", StringComparison.Ordinal))
                            continue;

                        breast++;
                        if (mesh.Positions[v].X * SurfaceRules.SideOf(bone) < -0.005f)
                            wrong++;
                    }
                }
            }

            if (breast > 0)
                t.Check($"skin: {name}: the left breast's bones carry skin on the left and the right one's on the right ({wrong} of {breast} vertices not)", wrong == 0);
        }

        var bind = TexToolsBind(Path.Combine(TexToolsSkeletons, "c0201b0001.skel"));
        if (bind == null || RealModels.Length < 2 || !File.Exists(RealModels[0]) || !File.Exists(RealModels[1]))
        {
            Console.WriteLine("note  skin: TexTools' skeleton or the Rue+ files are not on this computer: the measure of a real body is not checked");
            return;
        }

        var job = new SurfaceJob { Kind = 201, Bind = bind };
        job.Models.Add(new SurfaceJob.ModelSeen(RealModels[0], string.Empty, uint.MaxValue));
        job.Models.Add(new SurfaceJob.ModelSeen(RealModels[1], string.Empty, uint.MaxValue));
        job.Spots.AddRange(MeasuredPlaces());
        var said = new List<string>();
        var surface = SurfaceWork.Run(job, ReadModel, null, said);
        var (left, right) = (job.Spots.First(s => s.Name == "Left side of the chest"), job.Spots.First(s => s.Name == "Right side of the chest"));
        if (surface == null || !surface.TryGet(BodySurface.KeyOf(left), out var l) || !surface.TryGet(BodySurface.KeyOf(right), out var r))
        {
            t.Check("skin: the chest of a real Rue+ body is measured", false);
            foreach (var line in said)
                Console.WriteLine($"      {line}");
            return;
        }

        t.Check($"skin: the chest of a real Rue+ body (large) stands out {l.Depth * 100f:F1} cm from its bone where the guess has {left.Depth * 100f:F1}, on both sides alike ({MathF.Abs(l.Depth - r.Depth) * 1000f:F1} mm apart), round as a ball of {l.Round * 100f:F1} cm that stands {l.Rise * 100f:F1} cm out",
            l.Depth is > 0.12f and < 0.22f && MathF.Abs(l.Depth - r.Depth) < 0.005f && l.Round is > 0.04f and < 0.12f && l.Rise > 0.02f && l.Rise <= l.Round && l.Aside.Length() < 0.05f);
        var butt = job.Spots.First(s => s.Template == PartTemplates.Butt);
        t.Check($"skin: and its buttocks and the rest are measured too ({surface.Count} of {job.Spots.Count} places)", surface.TryGet(BodySurface.KeyOf(butt), out _) && surface.Count >= 8);

        var cloud = new SurfaceCloud();
        cloud.Add(ReadModel(RealModels[0]).Model!, uint.MaxValue, null, bind, 0);
        var (spine, mune) = (0, 0);
        bind.TryGet("j_mune_l", out var muneAt);
        for (var i = 0; i < cloud.At.Count; i++)
        {
            if (cloud.At[i].X < 0.04f || Vector3.Dot(cloud.At[i] - muneAt, Vector3.Normalize(left.Out)) < 0.09f)
                continue;

            if (cloud.Bones[cloud.Bone[i]].Contains("mune", StringComparison.Ordinal))
                mune++;
            else if (cloud.Bones[cloud.Bone[i]].StartsWith("j_sebo", StringComparison.Ordinal))
                spine++;
        }

        t.Check($"skin: in that file the front of the breast hangs mostly on the spine for {spine} vertices and mostly on the breast's own bones for {mune}; all of it counts, and the bone that makes it larger is found ({(l.SwellBone.Length > 0 ? l.SwellBone : "none")}, {l.SwellDepth * 100f:F1} cm of it)",
            spine > 0 && mune > 0 && l.SwellBone.Length > 0 && l.SwellDepth > 0.005f);
    }

    private static void DamagedFiles(T t)
    {
        var real = RealModels.FirstOrDefault(File.Exists);
        var data = real != null ? File.ReadAllBytes(real) : MadeUpFile();
        var refused = 0;
        var threw = 0;
        var tries = 0;
        foreach (var share in new[] { 0.02f, 0.1f, 0.3f, 0.5f, 0.7f, 0.9f, 0.99f })
        {
            tries++;
            try
            {
                var cut = data.AsSpan(0, (int)(data.Length * share)).ToArray();
                if (MdlGeometry.Parse(cut, out var why) == null && why.Length > 0)
                    refused++;
            }
            catch (Exception)
            {
                threw++;
            }
        }

        var random = new Random(3);
        for (var run = 0; run < 40; run++)
        {
            tries++;
            var noise = new byte[random.Next(68, 4000)];
            random.NextBytes(noise);
            BitConverter.GetBytes(MdlGeometry.Version6).CopyTo(noise, 0);
            try
            {
                if (MdlGeometry.Parse(noise, out var why) == null && why.Length > 0)
                    refused++;
            }
            catch (Exception)
            {
                threw++;
            }
        }

        t.Check($"skin: a model file cut short or full of noise is refused with a reason, never read past its end ({refused} of {tries} refused, {threw} threw)", threw == 0 && refused == tries);
        t.Check("skin: nothing at all, or too little to be a model file, is refused too", MdlGeometry.Parse(null, out _) == null && MdlGeometry.Parse(new byte[10], out _) == null);
    }

    /// <summary> A model file's first bytes and noise after them, for when no real one is here: refused all the same, whole or cut short. </summary>
    private static byte[] MadeUpFile()
    {
        var data = new byte[2000];
        new Random(5).NextBytes(data);
        BitConverter.GetBytes(MdlGeometry.Version6).CopyTo(data, 0);
        return data;
    }

    /// <summary> A skeleton at rest like the game's for c0201, as far as the measured places go. </summary>
    private static BindPose MadeUpBind()
    {
        var bind = new BindPose();
        bind.Add("n_root", -1, Vector3.Zero);
        bind.Add("j_kosi", 0, new Vector3(0f, 1.037f, 0f));
        bind.Add("j_sebo_a", 0, new Vector3(0f, 1.037f, 0f));
        bind.Add("j_sebo_b", 2, new Vector3(0f, 1.158f, -0.012f));
        bind.Add("j_sebo_c", 3, new Vector3(0f, 1.284f, -0.015f));
        bind.Add("j_mune_l", 3, new Vector3(0.035f, 1.22f, -0.009f));
        bind.Add("j_mune_r", 3, new Vector3(-0.035f, 1.22f, -0.009f));
        bind.Add("j_asi_a_l", 1, new Vector3(0.086f, 0.922f, 0.017f));
        bind.Add("j_asi_a_r", 1, new Vector3(-0.086f, 0.922f, 0.017f));
        return bind;
    }

    private static PlaceMeasure? MeasureOne(SpotSetup spot, MdlGeometry model, BindPose bind, out string why)
    {
        var cloud = new SurfaceCloud();
        cloud.Add(model, uint.MaxValue, null, bind, 0);
        return SurfaceMeasure.Measure(spot, cloud, bind, out why);
    }

    private static void SwitchedOffParts(T t)
    {
        var mesh = new MdlGeometry.Mesh
        {
            Positions = Enumerable.Range(0, 7).Select(i => new Vector3(0.05f, 1.2f, 0.1f + i * 0.001f)).ToArray(),
            Influences = 4,
            BoneOf = Enumerable.Range(0, 28).Select(i => i % 4 == 0 ? (ushort)0 : MdlGeometry.NoBone).ToArray(),
            Weights = Enumerable.Range(0, 28).Select(i => i % 4 == 0 ? (byte)255 : (byte)0).ToArray(),
            Indices = [0, 1, 2, 3, 4, 5],
            Parts = [new MdlGeometry.Part(0, 3, 0), new MdlGeometry.Part(3, 3, 0b10)],
        };
        var model = new MdlGeometry { Bones = ["j_mune_l"], Attributes = ["atr_a", "atr_b"], Meshes = [mesh] };
        var cloud = new SurfaceCloud();
        cloud.Add(model, 0b01, null, null, 0);
        var off = cloud.LastKept;
        cloud.Add(model, 0b11, null, null, 0);
        t.Check($"skin: a part switched off is not measured, and a vertex no triangle shows never is ({off} kept with the part off, {cloud.LastKept} with it on, of 7)", off == 3 && cloud.LastKept == 6);
    }

    private static readonly (string, int)[] MostlySpine = [("j_sebo_b", 179), ("j_mune_l", 76)];
    private static readonly (string, int)[] Spine = [("j_sebo_b", 255)];

    private static void MadeUpChest(T t)
    {
        var bind = MadeUpBind();
        var left = PartTemplates.NewSpots(PartTemplates.Chest).First(s => s.Name == "Left side of the chest");
        var facing = Vector3.Normalize(left.Out);
        bind.TryGet("j_mune_l", out var bone);

        var up = Vector3.Normalize(Vector3.UnitY - facing * Vector3.Dot(Vector3.UnitY, facing));
        var top = bone + facing * 0.14f + up * 0.015f;
        var maker = new ModelMaker();
        Breast(maker, top, facing, 0.075f, 0.05f, MostlySpine, Spine);

        var otherFacing = Vector3.Normalize(PartTemplates.NewSpots(PartTemplates.Chest).First(s => s.Name == "Right side of the chest").Out);
        bind.TryGet("j_mune_r", out var otherBone);
        Breast(maker, otherBone + otherFacing * 0.14f + up * 0.015f, otherFacing, 0.075f, 0.05f, [("j_sebo_b", 179), ("j_mune_r", 76)], Spine, flatAround: false);

        var measure = MeasureOne(left, maker.Make(), bind, out var why);
        if (measure is not { } m)
        {
            t.Check($"skin: a made-up chest is measured ({why})", false);
            return;
        }

        t.Check($"skin: a made-up breast 14 cm out from its bone is measured at {m.Depth * 100f:F1} cm (the guess is {left.Depth * 100f:F1})", MathF.Abs(m.Depth - 0.14f) < 0.003f);
        t.Check($"skin: its middle moves to where it stands out furthest, 1.5 cm up ({Vector3.Dot(m.Aside, up) * 100f:F1} cm up, {(m.Aside - up * Vector3.Dot(m.Aside, up)).Length() * 100f:F1} cm aside), at a right angle to the way the place faces",
            MathF.Abs(Vector3.Dot(m.Aside, up) - 0.015f) < 0.005f && (m.Aside - up * Vector3.Dot(m.Aside, up)).Length() < 0.005f && MathF.Abs(Vector3.Dot(m.Aside, facing)) < 1e-4f);
        t.Check($"skin: it is round as a ball of {m.Round * 100f:F1} cm (made 7.5) that stands {m.Rise * 100f:F1} cm out of the body (made 5)",
            MathF.Abs(m.Round - 0.075f) < 0.008f && MathF.Abs(m.Rise - 0.05f) < 0.01f);
        t.Check($"skin: carried mostly by the spine, it is still measured, and the breast's own bone is what makes it larger, by the share it carries ({m.SwellBone}, {m.SwellDepth * 100f:F1} cm of the 14 at 30 %)",
            m.SwellBone == "j_mune_l" && MathF.Abs(m.SwellDepth - 0.3f * 0.14f) < 0.006f);

        var dressed = new ModelMaker();
        Breast(dressed, top, facing, 0.075f, 0.05f, MostlySpine, Spine);
        Breast(dressed, top + facing * 0.006f, facing, 0.081f, 0.056f, MostlySpine, Spine);
        var worn = MeasureOne(left, dressed.Make(), bind, out why);
        t.Check($"skin: with a garment 6 mm over the skin, what is worn is measured ({(worn?.Depth ?? 0f) * 100f:F2} cm out, the skin under it at 14.00; round as {(worn?.Round ?? 0f) * 100f:F1} cm)",
            worn is { } w && MathF.Abs(w.Depth - 0.146f) < 0.003f && MathF.Abs(w.Round - 0.081f) < 0.01f);

        var unknown = new ModelMaker();
        Breast(unknown, top, facing, 0.075f, 0.05f, [("j_sebo_b", 179), ("iv_c_mune_l", 76)], Spine);
        var modded = MeasureOne(left, unknown.Make(), bind, out why);
        t.Check($"skin: carried by a body mod's breast bone that the skeleton does not have, the chest's own bone is taken to make it larger ({modded?.SwellBone})",
            modded is { SwellBone: "j_mune_l" } x && x.SwellDepth > 0.03f);

        var few = new ModelMaker();
        for (var k = 0; k < 10; k++)
            few.Add(top + up * (k * 0.002f), MostlySpine);
        var none = MeasureOne(left, few.Make(), bind, out var fewWhy);
        var loose = new ModelMaker();
        Breast(loose, bone + facing * 0.31f, facing, 0.08f, 0.05f, MostlySpine, Spine, flatAround: false);
        var far = MeasureOne(left, loose.Make(), bind, out var looseWhy);
        var sunk = new ModelMaker();
        Breast(sunk, bone + facing * 0.005f, facing, 0.08f, 0.05f, MostlySpine, Spine, flatAround: false);
        var inside = MeasureOne(left, sunk.Make(), bind, out var sunkWhy);
        t.Check($"skin: too little skin, a garment worn loosely and skin inside where the guess has it are not used, each with its reason (\"{fewWhy}\"; \"{looseWhy}\"; \"{sunkWhy}\")",
            none == null && fewWhy.Contains("too little", StringComparison.Ordinal) && far == null && looseWhy.Contains("loosely", StringComparison.Ordinal)
            && inside == null && sunkWhy.Contains("less than the guess", StringComparison.Ordinal));

        var odd = new SpotSetup { Name = "Odd", Template = PartTemplates.Chest, Bone = "j_nothing_l", Out = facing, Depth = 0.06f };
        t.Check("skin: a place on a bone this skeleton does not have is not measured, and says so", MeasureOne(odd, maker.Make(), bind, out var oddWhy) == null && oddWhy.Contains("j_nothing_l", StringComparison.Ordinal));
    }

    private static void OtherPlaces(T t)
    {
        var bind = MadeUpBind();
        var belly = PartTemplates.NewSpots(PartTemplates.Belly)[0];
        bind.TryGet("j_sebo_a", out var spine);
        var middle = spine + belly.Shift;

        var maker = new ModelMaker();
        for (var x = -0.06f; x <= 0.06f; x += 0.006f)
        {
            for (var y = -0.06f; y <= 0.06f; y += 0.006f)
            {
                maker.Add(middle + new Vector3(x, y, 0.13f - 2f * (x * x + y * y)), ("j_sebo_a", 255));
                maker.Add(middle + new Vector3(x, y, -0.09f), ("j_sebo_a", 255));
            }
        }

        var measure = MeasureOne(belly, maker.Make(), bind, out var why);
        t.Check($"skin: a made-up belly 13 cm out is measured at {(measure?.Depth ?? 0f) * 100f:F1} cm (the guess is {belly.Depth * 100f:F1}), straight out from its bone, not round ({why})",
            measure is { } m && MathF.Abs(m.Depth - 0.13f) < 0.003f && m.Aside == Vector3.Zero && m.Round == 0f);

        var buttock = PartTemplates.NewSpots(PartTemplates.Butt).First(s => s.Name == "Left buttock");
        bind.TryGet("j_kosi", out var hips);
        var facing = Vector3.Normalize(buttock.Out);
        var butt = new ModelMaker();
        Breast(butt, hips + buttock.Shift + facing * 0.135f, facing, 0.10f, 0.07f, [("j_kosi", 255)], [("j_kosi", 255)]);
        var back = MeasureOne(buttock, butt.Make(), bind, out why);
        t.Check($"skin: a made-up buttock 13.5 cm out is measured at {(back?.Depth ?? 0f) * 100f:F1} cm, round as a ball of {(back?.Round ?? 0f) * 100f:F1} cm (made 10) ({why})",
            back is { } b && MathF.Abs(b.Depth - 0.135f) < 0.003f && MathF.Abs(b.Round - 0.10f) < 0.012f);

        var head = PartTemplates.NewSpots(PartTemplates.Head)[0];
        t.Check("skin: a place of a kind that is not measured (the head) keeps the guess", MeasureOne(head, maker.Make(), bind, out var headWhy) == null && headWhy.Length > 0);
    }

    private static string standInSaid = string.Empty, tailSaid = string.Empty;

    private static void WhatTheLogSays(T t)
    {
        var bind = MadeUpBind();
        var left = PartTemplates.NewSpots(PartTemplates.Chest).First(s => s.Name == "Left side of the chest");
        bind.TryGet("j_mune_l", out var bone);
        var facing = Vector3.Normalize(left.Out);
        var maker = new ModelMaker();
        Breast(maker, bone + facing * 0.14f, facing, 0.075f, 0.05f, MostlySpine, Spine, flatAround: false);
        var body = maker.Make();
        var hair = new ModelMaker();
        for (var k = 0; k < 40; k++)
            hair.Add(new Vector3(0f, 1.6f + k * 0.001f, 0f), ("j_kami_a", 255));

        var job = new SurfaceJob { Kind = 201, Bind = bind };
        job.Models.Add(new SurfaceJob.ModelSeen(@"C:\Some\Private Folder\Rue+\c0201e0000_top.mdl", string.Empty, uint.MaxValue));
        job.Models.Add(new SurfaceJob.ModelSeen(@"C:\Some\Private Folder\gone.mdl", string.Empty, uint.MaxValue));
        job.Models.Add(new SurfaceJob.ModelSeen("chara/human/c0201/obj/hair/h0118/model/c0201h0118_hir.mdl", string.Empty, uint.MaxValue));
        job.Spots.AddRange(PartTemplates.NewSpots(PartTemplates.Chest));
        job.Spots.AddRange(PartTemplates.NewSpots(PartTemplates.Belly));
        var said = new List<string>();
        var surface = SurfaceWork.Run(job, path => path.EndsWith("top.mdl", StringComparison.Ordinal) ? (body, string.Empty)
            : path.EndsWith("hir.mdl", StringComparison.Ordinal) ? (hair.Make(), string.Empty) : (null, "the file is not there"), null, said);

        bool Says(string start, params string[] parts) => said.Any(line => line.StartsWith(start, StringComparison.Ordinal) && parts.All(p => line.Contains(p, StringComparison.Ordinal)));
        t.Check($"skin: the log says which file each place was measured from, by its name alone, how far out it is against the guess, how round, and from how many vertices: \"{said.FirstOrDefault(l => l.StartsWith("\"Left side", StringComparison.Ordinal))}\"",
            Says("\"Left side of the chest\": measured from c0201e0000_top.mdl: stands out 14", "(guess was 6", "round as a ball of 7", "vertices"));
        t.Check("skin: and why a place was not measured, with the guess it keeps",
            Says("\"Belly\": not measured, the guess stays (11", "no model shows skin by that part's bones there"));
        t.Check("skin: a file that could not be read is named and left out, and what has nothing on a measured part is counted",
            Says("gone.mdl: could not be read (the file is not there): left out") && Says("1 more model has nothing on a measured part") && Says("c0201e0000_top.mdl: made for c0201, this kind of body"));
        t.Check($"skin: no folder of the user's is ever written down, only file names ({said.Count} lines)", said.All(line => !line.Contains("Private Folder", StringComparison.Ordinal) && !line.Contains(@"C:\", StringComparison.Ordinal)));
        t.Check($"skin: and the last line says how many places were measured (\"{said.LastOrDefault()}\")", surface != null && said.Last() == $"{surface.Count} of 3 places measured" && surface.Count == 2);

        var synced = new SurfaceJob { Kind = 1401, Bind = bind, Spots = { left } };
        synced.Models.Add(new SurfaceJob.ModelSeen(@"C:\Sync Cache\3F2A9C0D.mdl", "chara/human/c1401/obj/body/b0001/model/c1401b0001_top.mdl", uint.MaxValue));
        var syncSaid = new List<string>();
        SurfaceWork.Run(synced, _ => (body, string.Empty), null, syncSaid);
        t.Check($"skin: a sync plugin's file is named by the game's file it stands in for as well, which also says the kind of body (\"{syncSaid.FirstOrDefault()}\")",
            syncSaid.FirstOrDefault() is { } first && first.StartsWith("c1401b0001_top.mdl (file 3F2A9C0D.mdl): made for c1401, this kind of body", StringComparison.Ordinal) && syncSaid.All(l => !l.Contains("Sync Cache", StringComparison.Ordinal)));

        var shell = new ModelMaker();
        Breast(shell, bone + facing * 0.20f, facing, 0.075f, 0.05f, MostlySpine, Spine, flatAround: false);
        var coarse = shell.Make();
        float Stands(params string[] files)
        {
            var with = new SurfaceJob { Kind = 201, Bind = bind, Spots = { left } };
            foreach (var file in files)
                with.Models.Add(new SurfaceJob.ModelSeen(file, string.Empty, uint.MaxValue));
            var lines = new List<string>();
            var found = SurfaceWork.Run(with, path => (path.Contains("b0003", StringComparison.Ordinal) || path.Contains("_til", StringComparison.Ordinal) ? coarse : body, string.Empty), null, lines);
            standInSaid = lines.FirstOrDefault(l => l.Contains("stand-in", StringComparison.Ordinal)) ?? standInSaid;
            tailSaid = lines.FirstOrDefault(l => l.Contains("a tail", StringComparison.Ordinal)) ?? tailSaid;
            return found != null && found.TryGet(BodySurface.KeyOf(left), out var measure) ? measure.Depth : -1f;
        }

        var alone = Stands(@"C:\Some\Private Folder\Rue+\c0201e0000_top.mdl");
        var both = Stands(@"C:\Some\Private Folder\Rue+\c0201e0000_top.mdl", "chara/human/c0201/obj/body/b0003/model/c0201b0003_top.mdl");
        var other = Stands(@"C:\Some\Private Folder\Rue+\c0201e0000_top.mdl", "chara/human/c0201/obj/body/b0001/model/c0201b0003_top_x.mdl");
        t.Check($"skin: the game's stand-in for a whole body, which it never shows, is left out and the log says so: the chest stands out {alone * 100f:F1} cm without it listed, {both * 100f:F1} with it, and {other * 100f:F1} with a model of another name that is as far out (\"{standInSaid}\")",
            alone > 0f && MathF.Abs(both - alone) < 1e-5f && other > alone + 0.03f && standInSaid.StartsWith("c0201b0003_top.mdl: the game's stand-in", StringComparison.Ordinal));

        var tailed = Stands(@"C:\Some\Private Folder\Rue+\c0201e0000_top.mdl", @"C:\Some\Private Folder\tails\c0801t0008_til.mdl");
        t.Check($"skin: a tail's model is no skin of a place either: the chest stands out {tailed * 100f:F1} cm with one listed that hangs on the same bones (\"{tailSaid}\")",
            MathF.Abs(tailed - alone) < 1e-5f && tailSaid.StartsWith("c0801t0008_til.mdl: a tail", StringComparison.Ordinal));

        var empty = new List<string>();
        var nothing = SurfaceWork.Run(new SurfaceJob { Kind = 201, Bind = bind, Spots = { left } }, _ => (null, "never asked"), null, empty);
        var noBind = new List<string>();
        SurfaceWork.Run(new SurfaceJob { Kind = 201, Bind = null, Spots = { left }, Models = { new SurfaceJob.ModelSeen("x.mdl", string.Empty, 0) } }, _ => (null, "never asked"), null, noBind);
        t.Check($"skin: a body that shows no models yet, or whose skeleton could not be read, says so and keeps the guess (\"{empty.FirstOrDefault()}\"; \"{noBind.FirstOrDefault()}\")",
            nothing == null && empty.Count == 1 && empty[0].Contains("no models", StringComparison.Ordinal) && noBind.Count == 1 && noBind[0].Contains("skeleton", StringComparison.Ordinal));
    }

    /// <summary> A reshaping table: c0101 at the root, c0201 from it, c0401 from c0201, each with matrices for one bone. </summary>
    private static byte[] MadeUpTable()
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        (ushort Kind, short Parent, float[]? Matrix)[] kinds =
        [
            (101, -1, null),
            (201, 0, [1, 0, 0, 0, 0, 1, 0, 0.01f, 0, 0, 1, 0]),
            (401, 1, [1.02f, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1.03f, 0]),
        ];

        w.Write(kinds.Length);
        var blocks = 4 + kinds.Length * 12 + kinds.Length * 8;
        var offsets = new int[kinds.Length];
        var next = blocks;
        for (var i = 0; i < kinds.Length; i++)
        {
            offsets[i] = kinds[i].Matrix == null ? 0 : next;
            if (kinds[i].Matrix != null)
                next += 4 + 2 + 2 + 48 + 16;
        }

        for (var i = 0; i < kinds.Length; i++)
        {
            w.Write(kinds[i].Kind);
            w.Write((short)i);
            w.Write(offsets[i]);
            w.Write(1f);
        }

        for (var i = 0; i < kinds.Length; i++)
        {
            w.Write(kinds[i].Parent);
            w.Write((short)-1);
            w.Write((short)-1);
            w.Write((short)i);
        }

        foreach (var (_, _, matrix) in kinds)
        {
            if (matrix == null)
                continue;

            w.Write(1);
            w.Write((ushort)(4 + 2 + 2 + 48));
            w.Write((ushort)0);
            foreach (var value in matrix)
                w.Write(value);
            var name = System.Text.Encoding.UTF8.GetBytes("j_sebo_b\0");
            w.Write(name);
            w.Write(new byte[16 - name.Length]);
        }

        return stream.ToArray();
    }

    private static void Reshaping(T t)
    {
        t.Check("skin: the kind of body a model file was made for is read from its name, its folders, or not at all",
            RaceDeform.KindIn("c0201e0279_top.mdl") == 201 && RaceDeform.KindIn("chara/human/c1401/obj/body/b0001/model/c1401b0001_top.mdl") == 1401
            && RaceDeform.KindIn(@"E:\mods\c0801\top.mdl") == 801 && RaceDeform.KindIn("mt_c0201b0001_a.mtrl") == 201 && RaceDeform.KindIn("abc0201.mdl") == 0
            && RaceDeform.KindIn("c02011.mdl") == 0 && RaceDeform.KindIn(string.Empty) == 0);

        var table = RaceDeform.Parse(MadeUpTable(), out var why);
        if (table == null)
        {
            t.Check($"skin: a reshaping table is read ({why})", false);
            return;
        }

        var two = table.Chain(101, 401);
        var bind = MadeUpBind();
        var moved = Vector3.Zero;
        if (two is { Count: 2 })
        {
            var at = new Vector3(0.1f, 1.2f, 0.1f);
            foreach (var step in two)
                at = step.For("j_mune_l", bind).Apply(at);
            moved = at;
        }

        t.Check($"skin: a model made for c0101 shown on a c0401 body is reshaped first for c0201, then for c0401, a breast by the matrix of the spine it hangs on ({moved:F3})",
            two is { Count: 2 } && Vector3.Distance(moved, new Vector3(0.102f, 1.21f, 0.103f)) < 1e-4f);
        t.Check("skin: the same kind of body needs no reshaping, and a kind the other does not derive from cannot be reshaped",
            table.Chain(201, 201) is { Count: 0 } && table.Chain(401, 201) == null && table.Chain(201, 1401) == null && table.Knows(401) && !table.Knows(1401));
        t.Check("skin: a reshaping table cut short or of another kind is refused with a reason", RaceDeform.Parse(MadeUpTable()[..40], out var cut) == null && cut.Length > 0 && RaceDeform.Parse(new byte[8], out _) == null);

        var realWhy = string.Empty;
        if (File.Exists(RealTable) && RaceDeform.Parse(File.ReadAllBytes(RealTable), out realWhy) is { } real)
        {
            var steps = real.Chain(201, 401);
            t.Check($"skin: the Rue+ reshaping table is read ({real.Count} kinds of body) and reshapes c0201 for c0401 in one step, c0101 for c0401 in two",
                real.Knows(101) && real.Knows(201) && real.Knows(401) && real.Knows(1801) && steps is { Count: 1 } && real.Chain(101, 401) is { Count: 2 });
            var sebo = steps is { Count: 1 } && steps[0].Bones.TryGetValue("j_sebo_b", out var m) ? m : RaceDeform.Matrix.Same;
            t.Check($"skin: in it a Highlander woman's upper spine is a little broader than a Midlander's ({sebo.M0:F3} across, {sebo.M10:F3} front to back)", sebo.M0 is > 1f and < 1.1f && sebo.M10 is > 0.95f and < 1.1f);
        }
        else if (File.Exists(RealTable))
        {
            t.Check($"skin: the Rue+ reshaping table is read ({realWhy})", false);
        }
    }

    private static (World World, Member A, Member B, SpotState Place) Scene(FakeCharacter one, FakeCharacter two)
    {
        var world = new World { HandsEnabled = true, PlainHands = true };
        world.Engine.AllowActs = true;
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        a.IsLocal = true;
        b.Kin = Kin.Pair;
        foreach (var hand in b.Setup.Hands!)
            hand.Enabled = false;
        PartTemplates.SetAllow(b.Setup, PartTemplates.Chest, Allow.Grab, true);
        world.Run(2);
        return (world, a, b, b.Spots.First(s => s.Setup.Name == "Left side of the chest"));
    }

    private static float Out(SpotState place) => Vector3.Dot(place.WorldPos - place.AnchorWorld, place.WorldOut);

    /// <summary> A measure for a side of a chest: 15 cm out, 1.2 cm up, round as a ball of 7 cm that stands 5 cm out, made larger by its own bone. </summary>
    private static BodySurface Measured(SpotState place, float depth = 0.15f, float round = 0.07f, SpotState? other = null)
    {
        var surface = new BodySurface();
        foreach (var one in other == null ? [place] : new[] { place, other })
        {
            var facing = Vector3.Normalize(one.Setup.Out);
            var up = Vector3.Normalize(Vector3.UnitY - facing * Vector3.Dot(Vector3.UnitY, facing));
            surface.Set(one.Setup, new PlaceMeasure(depth, up * 0.012f, round, 0.05f, one.Setup.Bone, 0.05f, 900, 0));
        }

        return surface;
    }

    private static void ReachesThePlace(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.5f), 180f);
        var (world, _, b, place) = Scene(one, two);
        var guess = Out(place);
        b.Surface = Measured(place);
        world.Run(90);
        var facing = Vector3.Normalize(place.Setup.Out);
        var up = Vector3.Normalize(Vector3.UnitY - facing * Vector3.Dot(Vector3.UnitY, facing));
        var aside = place.WorldPos - place.AnchorWorld - place.WorldOut * Out(place);
        var upWorld = Vector3.Transform(up, place.FrameRot);
        t.Check($"skin: in the engine a measured chest place lies where the measure has it, {Out(place) * 100f:F1} cm out from its bone (the guess had it at {guess * 100f:F1}) and {Vector3.Dot(aside, upWorld) * 100f:F1} cm up",
            MathF.Abs(Out(place) - 0.15f) < 0.002f && MathF.Abs(guess - place.Setup.Depth) < 0.002f && MathF.Abs(Vector3.Dot(aside, upWorld) - 0.012f) < 0.002f);
        t.Check($"skin: and it is taken for as round as measured ({place.Round * 100f:F1} cm, standing {place.Rise * 100f:F1} cm out, {place.Dome:F2} of the way to that roundness)",
            MathF.Abs(place.Round - 0.07f) < 0.001f && MathF.Abs(place.Rise - 0.05f) < 0.001f && place.Dome > 0.99f);

        var map = new SkinMap();
        map.Build(b.Spots, s => s.Setup.Template == PartTemplates.Chest);
        var node = map.Nodes.FindIndex(n => ReferenceEquals(n.Spot, place));
        var worst = 0f;
        var facingRight = true;
        if (node >= 0)
        {
            var here = map.Nodes[node];
            var centre = here.At - here.Out * here.Round;
            foreach (var on in new[] { new Vector2(0.03f, 0f), new Vector2(0f, -0.04f), new Vector2(-0.02f, 0.02f), new Vector2(0.05f, 0.01f) })
            {
                if (map.At(node, on) is not { } point)
                    continue;

                worst = MathF.Max(worst, MathF.Abs(Vector3.Distance(point.At, centre) - here.Round));
                facingRight &= Vector3.Dot(point.Out, Vector3.Normalize(point.At - centre)) > 0.98f;
            }
        }

        t.Check($"skin: on the skin's map the place's area is the cap of that ball: points up to 5 cm from its middle lie on it (off by {worst * 1000f:F1} mm at the most) and face away from its middle",
            node >= 0 && map.Nodes[node].Round > 0f && map.Nodes[node].Radius >= SkinMap.Radius(PartTemplates.Chest) - 1e-4f && worst < 0.003f && facingRight);

        two.Rest("j_mune_l").Scale = new Vector3(1.3f);
        world.Run(20);
        var swollen = Out(place);
        two.Rest("j_mune_l").Scale = Vector3.One;
        world.Run(20);
        t.Check($"skin: made larger by its own bone's scale (1.3), the measured chest goes out by what that bone carries ({swollen * 100f:F1} cm; 15 + 0.3 x 5)", MathF.Abs(swollen - 0.165f) < 0.002f);

        var before = place.WorldPos;
        place.Setup.Offset = new Vector3(0f, 0.02f, 0f);
        world.Run(5);
        var moved = place.WorldPos - before;
        place.Setup.Offset = Vector3.Zero;
        world.Run(5);
        t.Check($"skin: the owner's own move of a measured place goes on top of the measure ({moved.Length() * 100f:F1} cm for a move of 2)", MathF.Abs(moved.Length() - 0.02f) < 0.001f && MathF.Abs(Out(place) - 0.15f) < 0.003f);

        PartTemplates.SetAllow(b.Setup, PartTemplates.Shoulders, Allow.Grab, true);
        PartTemplates.SetAllow(b.Setup, PartTemplates.Belly, Allow.Grab, true);
        world.Run(2);
        place = b.Spots.First(s => s.Setup.Name == "Left side of the chest");
        var right = b.Spots.First(s => s.Setup.Name == "Right side of the chest");
        b.Surface = Measured(place, other: right);
        world.Run(90);
        var all = new SkinMap();
        all.Build(b.Spots, s => s.Setup.Template is PartTemplates.Chest or PartTemplates.Shoulders or PartTemplates.Belly);
        var start = all.Nodes.FindIndex(n => ReferenceEquals(n.Spot, place));
        var (step, named, reached, handOvers) = (0f, 0f, 0, 0);
        foreach (var to in new[] { "Right side of the chest", "Left shoulder", "Belly" })
        {
            var target = b.Spots.First(s => s.Setup.Name == to);
            var from = all.Nodes[start];
            var line = target.WorldPos - from.At;
            var toward = Vector2.Normalize(new Vector2(Vector3.Dot(line, from.Across), Vector3.Dot(line, from.Along)));

            var (was, wasNode) = (all.At(start, Vector2.Zero)!.Value.At, start);
            var close = float.MaxValue;
            for (var far = 0.002f; far <= SkinMap.OnMost; far += 0.002f)
            {
                var (nearest, on) = all.Nearest(start, toward * far);
                var here = all.At(nearest, on)!.Value.At;
                step = MathF.Max(step, Vector3.Distance(here, was));
                if (nearest != wasNode)
                {
                    handOvers++;
                    named = MathF.Max(named, Vector3.Distance(here, all.At(start, toward * far)!.Value.At));
                }

                close = MathF.Min(close, Vector3.Distance(here, target.WorldPos));
                (was, wasNode) = (here, nearest);
            }

            if (close < 0.01f)
                reached++;
        }

        t.Check($"skin: a hand gliding from a measured chest to the other side, a shoulder and the belly goes on without a step ({step * 1000f:F1} mm for each 2 mm), arriving at each ({reached} of 3), and where it is handed over to the next place both say the same point ({handOvers} hand-overs, {named * 1000f:F1} mm apart at the most)",
            start >= 0 && step < 0.006f && reached == 3 && handOvers >= 3 && named < 0.004f);
    }

    private static void NoJumps(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.5f), 180f);
        var (world, a, b, place) = Scene(one, two);

        var hand = a.Hands[0];
        var ask = new ActAsk { Serial = 9001, Kind = ActKind.Hold, Target = b, Spot = place, Strength = 0.6f };
        hand.Asked = ask;
        for (var frame = 0; frame < 120; frame++)
        {
            ask.Quiet = 0f;
            world.Frame();
        }

        (float Place, float Palm, float Dome, float Moved) Watch(int frames)
        {
            var (most, palm, dome) = (0f, 0f, 0f);
            var (start, at, held, round) = (place.WorldPos, place.WorldPos, hand.ShownGripWorld, place.Dome);
            for (var frame = 0; frame < frames; frame++)
            {
                ask.Quiet = 0f;
                world.Frame();
                most = MathF.Max(most, Vector3.Distance(place.WorldPos, at));
                palm = MathF.Max(palm, Vector3.Distance(hand.ShownGripWorld, held));
                dome = MathF.Max(dome, MathF.Abs(place.Dome - round));
                (at, held, round) = (place.WorldPos, hand.ShownGripWorld, place.Dome);
            }

            return (most, palm, dome, Vector3.Distance(place.WorldPos, start));
        }

        var held = hand.Act is { Phase: ActPhase.Held };
        b.Surface = Measured(place);
        var comes = Watch(90);
        b.Surface = Measured(place, depth: 0.12f, round: 0.09f);
        var changes = Watch(90);
        b.Surface = null;
        var goes = Watch(90);
        t.Check($"skin: a measure that arrives while a hand holds the place takes it out softly: {comes.Moved * 100f:F1} cm in all, {comes.Place * 1000f:F1} mm in a frame at the most, the palm {comes.Palm * 1000f:F1} mm, the roundness {comes.Dome:F3}",
            held && comes.Moved > 0.06f && comes.Place < 0.006f && comes.Palm < 0.006f && comes.Dome < 0.05f);
        t.Check($"skin: a new measure (other clothes) moves it softly too: {changes.Moved * 100f:F1} cm in all, {changes.Place * 1000f:F1} mm in a frame at the most, the palm {changes.Palm * 1000f:F1} mm",
            changes.Moved > 0.02f && changes.Place < 0.005f && changes.Palm < 0.006f);
        t.Check($"skin: and one that goes (the body no longer drawn the same) brings it back to the guess softly: {goes.Moved * 100f:F1} cm, {goes.Place * 1000f:F1} mm in a frame at the most, the palm {goes.Palm * 1000f:F1} mm, ending {Out(place) * 100f:F1} cm out",
            goes.Moved > 0.03f && goes.Place < 0.005f && goes.Palm < 0.006f && MathF.Abs(Out(place) - place.Setup.Depth) < 0.002f && place.Dome < 0.01f);
    }
}
