using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Entwine.Deform;
using static Entwine.Tests.BustKit;

namespace Entwine.Tests;

/// <summary>
/// The real surface of a body: reading models, reshaping them for another kind of body, measuring where the skin is
/// at a place, and that measure reaching the place and the skin's map without a jump.
/// </summary>
internal static partial class SkinTests
{
    /// <summary> Where TexTools keeps the game's skeletons at rest and its reshaping tables as text, if it is installed. Only ever read. </summary>
    internal const string TexToolsSkeletons = @"C:\Program Files\FFXIV TexTools\FFXIV_TexTools\Skeletons";

    /// <summary> A skeleton at rest from a TexTools .skel file: one bone a line, each with its place against the bone it hangs on. Null where the file is not there. </summary>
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

    /// <summary>
    /// "skin [kind] [words] file.mdl ...": measures a body that shows these models, on the skeleton TexTools has for that
    /// kind of body (201 where none is given), and prints what the log would say. The words:
    /// penis measures the penis too, as for a penis plug (SurfaceJob.PenisPlug);
    /// chain=rigged.mdl estimates the penis chain from a model with an erect penis rigged on it;
    /// profile prints how the left chest falls away from its middle;
    /// front prints what lies in front of the crotch, slice by slice;
    /// bones prints what each bone carries;
    /// allbones prints every bone of each model and how many vertices it carries most of.
    /// </summary>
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

        // TexTools' skeletons have no penis chain. "chain=model.mdl": where it lies, estimated from an erect penis rigged
        // on it, each bone where the skin it carries most of lies on average (a bone with none halfway between its neighbours).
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

        // How the left side of the chest falls away from its middle: for each centimetre out from the middle, how
        // far below the top the skin there lies (the middle of what is there, and the highest of it).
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

                // The same, the highest skin only, in eight directions round the middle.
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

        // What lies in front of the crotch, slice by slice going forward: how high and how wide, for a penis that is not on the chain.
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

        // Every bone of each model and how many of its vertices it carries most of, measured parts or not.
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

        // What each bone carries, for looking into a measure that did not come out.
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

    // ---- the checks ----

    /// <summary>
    /// Files of body mods on this computer, only ever read: those named in the environment variable ENTWINE_SKIN_FILES,
    /// separated by semicolons. Without it the checks that need them are left out.
    /// </summary>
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
    }

    private static float MaxAbs(Vector3 v) => MathF.Max(MathF.Abs(v.X), MathF.Max(MathF.Abs(v.Y), MathF.Abs(v.Z)));

    /// <summary>
    /// The bounding box a model file gives for all of it, which the tool that wrote it worked out from the same
    /// vertices: read here on its own, past everything the plugin reads, as Penumbra's MdlFile does. Null where the
    /// file does not get that far.
    /// </summary>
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

            // Every vertex is carried as a whole: its weights add up to all of it.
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

            // The file's own box round all of it, which the tool that wrote it worked out from the same vertices. (The
            // boxes it gives for each bone are no help: the tools that make mods write the same made-up box for all.)
            var (min, max) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
            foreach (var mesh in model.Meshes)
            {
                foreach (var p in mesh.Positions)
                    (min, max) = (Vector3.Min(min, p), Vector3.Max(max, p));
            }

            var worst = MathF.Max(MaxAbs(min - boxes.Min), MaxAbs(max - boxes.Max));
            t.Check($"skin: {name}: its vertices fill the box the file itself gives to within {worst * 1000f:F2} mm ({(max - min).Y * 100f:F0} cm high)", worst < 0.001f && (max - min).Y > 0.1f);

            // A breast's own bones carry skin on their own side only.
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

        // Measured on the skeleton the game has for that kind of body.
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

        // As the real files showed: a breast hangs on the spine behind it as well as on its own bone (a body mod's own
        // breast bone here, iv_c_mune, which the game's skeleton does not have), the spine carrying the most of much of
        // it. All of it is measured, and the bone whose scale makes it larger is still found: the chest's own.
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

        // Noise behind a header that says it is a model file.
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

    // ---- made-up models ----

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
        // Three triangles' worth on a part that is always shown, three on a part shown only while attribute 1 is on,
        // and one vertex no triangle uses (as one that only a shape key brings in).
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

        // A breast 14 cm out from its bone, 1.5 cm above the line out of it, round as a ball of 7.5 cm standing 5 cm out
        // of the body; carried as the real files have it, mostly by the spine and the lesser part by its own bone.
        var up = Vector3.Normalize(Vector3.UnitY - facing * Vector3.Dot(Vector3.UnitY, facing));
        var top = bone + facing * 0.14f + up * 0.015f;
        var maker = new ModelMaker();
        Breast(maker, top, facing, 0.075f, 0.05f, MostlySpine, Spine);

        // The other breast, mirrored: not this place's.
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

        // A garment over it: the hand lies on what is worn.
        var dressed = new ModelMaker();
        Breast(dressed, top, facing, 0.075f, 0.05f, MostlySpine, Spine);
        Breast(dressed, top + facing * 0.006f, facing, 0.081f, 0.056f, MostlySpine, Spine);
        var worn = MeasureOne(left, dressed.Make(), bind, out why);
        t.Check($"skin: with a garment 6 mm over the skin, what is worn is measured ({(worn?.Depth ?? 0f) * 100f:F2} cm out, the skin under it at 14.00; round as {(worn?.Round ?? 0f) * 100f:F1} cm)",
            worn is { } w && MathF.Abs(w.Depth - 0.146f) < 0.003f && MathF.Abs(w.Round - 0.081f) < 0.01f);

        // A body mod whose own breast bones the skeleton does not have: the chest's bone makes it larger then.
        var unknown = new ModelMaker();
        Breast(unknown, top, facing, 0.075f, 0.05f, [("j_sebo_b", 179), ("iv_c_mune_l", 76)], Spine);
        var modded = MeasureOne(left, unknown.Make(), bind, out why);
        t.Check($"skin: carried by a body mod's breast bone that the skeleton does not have, the chest's own bone is taken to make it larger ({modded?.SwellBone})",
            modded is { SwellBone: "j_mune_l" } x && x.SwellDepth > 0.03f);

        // Too little to go by, and a garment so far out that it is taken for one worn loosely: the guess stays, and why is said.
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

        // A bone the skeleton does not have.
        var odd = new SpotSetup { Name = "Odd", Template = PartTemplates.Chest, Bone = "j_nothing_l", Out = facing, Depth = 0.06f };
        t.Check("skin: a place on a bone this skeleton does not have is not measured, and says so", MeasureOne(odd, maker.Make(), bind, out var oddWhy) == null && oddWhy.Contains("j_nothing_l", StringComparison.Ordinal));
    }

    private static void OtherPlaces(T t)
    {
        var bind = MadeUpBind();
        var belly = PartTemplates.NewSpots(PartTemplates.Belly)[0];
        bind.TryGet("j_sebo_a", out var spine);
        var middle = spine + belly.Shift;

        // A belly whose skin lies 13 cm in front of its bone: a flat sheet of it, and the back of the body behind.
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

        // A buttock: round, behind the hips.
        var buttock = PartTemplates.NewSpots(PartTemplates.Butt).First(s => s.Name == "Left buttock");
        bind.TryGet("j_kosi", out var hips);
        var facing = Vector3.Normalize(buttock.Out);
        var butt = new ModelMaker();
        Breast(butt, hips + buttock.Shift + facing * 0.135f, facing, 0.10f, 0.07f, [("j_kosi", 255)], [("j_kosi", 255)]);
        var back = MeasureOne(buttock, butt.Make(), bind, out why);
        t.Check($"skin: a made-up buttock 13.5 cm out is measured at {(back?.Depth ?? 0f) * 100f:F1} cm, round as a ball of {(back?.Round ?? 0f) * 100f:F1} cm (made 10) ({why})",
            back is { } b && MathF.Abs(b.Depth - 0.135f) < 0.003f && MathF.Abs(b.Round - 0.10f) < 0.012f);

        // Places that are not measured: the guess stays.
        var head = PartTemplates.NewSpots(PartTemplates.Head)[0];
        t.Check("skin: a place of a kind that is not measured (the head) keeps the guess", MeasureOne(head, maker.Make(), bind, out var headWhy) == null && headWhy.Length > 0);
    }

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

        // A sync plugin's file, by a made-up name in a folder of its own: the game's file it stands in for says which
        // kind of body it was made for, and is named with it.
        var synced = new SurfaceJob { Kind = 1401, Bind = bind, Spots = { left } };
        synced.Models.Add(new SurfaceJob.ModelSeen(@"C:\Sync Cache\3F2A9C0D.mdl", "chara/human/c1401/obj/body/b0001/model/c1401b0001_top.mdl", uint.MaxValue));
        var syncSaid = new List<string>();
        SurfaceWork.Run(synced, _ => (body, string.Empty), null, syncSaid);
        t.Check($"skin: a sync plugin's file is named by the game's file it stands in for as well, which also says the kind of body (\"{syncSaid.FirstOrDefault()}\")",
            syncSaid.FirstOrDefault() is { } first && first.StartsWith("c1401b0001_top.mdl (file 3F2A9C0D.mdl): made for c1401, this kind of body", StringComparison.Ordinal) && syncSaid.All(l => !l.Contains("Sync Cache", StringComparison.Ordinal)));

        // Nothing to measure from: said once, nothing measured.
        var empty = new List<string>();
        var nothing = SurfaceWork.Run(new SurfaceJob { Kind = 201, Bind = bind, Spots = { left } }, _ => (null, "never asked"), null, empty);
        var noBind = new List<string>();
        SurfaceWork.Run(new SurfaceJob { Kind = 201, Bind = null, Spots = { left }, Models = { new SurfaceJob.ModelSeen("x.mdl", string.Empty, 0) } }, _ => (null, "never asked"), null, noBind);
        t.Check($"skin: a body that shows no models yet, or whose skeleton could not be read, says so and keeps the guess (\"{empty.FirstOrDefault()}\"; \"{noBind.FirstOrDefault()}\")",
            nothing == null && empty.Count == 1 && empty[0].Contains("no models", StringComparison.Ordinal) && noBind.Count == 1 && noBind[0].Contains("skeleton", StringComparison.Ordinal));
    }

    // ---- reshaping for another kind of body ----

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

            // One bone: its name's place, padding to four, its matrix, and its name.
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

        // The body mod's own table, where it is here.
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

    // ---- in the engine ----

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

        // The skin's map: the place's area is the cap of that ball, and a point on it lies on the ball.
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

        // A chest made larger by its bone's scale: the measured skin goes out by the share that bone carries.
        two.Rest("j_mune_l").Scale = new Vector3(1.3f);
        world.Run(20);
        var swollen = Out(place);
        two.Rest("j_mune_l").Scale = Vector3.One;
        world.Run(20);
        t.Check($"skin: made larger by its own bone's scale (1.3), the measured chest goes out by what that bone carries ({swollen * 100f:F1} cm; 15 + 0.3 x 5)", MathF.Abs(swollen - 0.165f) < 0.002f);

        // The owner's own move of the place still goes on top.
        var before = place.WorldPos;
        place.Setup.Offset = new Vector3(0f, 0.02f, 0f);
        world.Run(5);
        var moved = place.WorldPos - before;
        place.Setup.Offset = Vector3.Zero;
        world.Run(5);
        t.Check($"skin: the owner's own move of a measured place goes on top of the measure ({moved.Length() * 100f:F1} cm for a move of 2)", MathF.Abs(moved.Length() - 0.02f) < 0.001f && MathF.Abs(Out(place) - 0.15f) < 0.003f);

        // Both sides measured, next to a shoulder and the belly that are not: from the measured middle to each of
        // them the skin goes on without a step, and a point is the same whichever end names it.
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

            // As a hand gliding over it is: named from the place nearest to it all the way. Off a measured breast the
            // skin falls away more steeply than a guessed flat area does, so a step along it moves a little further.
            var (was, wasNode) = (all.At(start, Vector2.Zero)!.Value.At, start);
            var close = float.MaxValue;
            for (var far = 0.002f; far <= SkinMap.OnMost; far += 0.002f)
            {
                var (nearest, on) = all.Nearest(start, toward * far);
                var here = all.At(nearest, on)!.Value.At;
                step = MathF.Max(step, Vector3.Distance(here, was));
                if (nearest != wasNode)
                {
                    // Where it is handed over, the place it came from says the same.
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

        // A hand holds the place all the while.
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
