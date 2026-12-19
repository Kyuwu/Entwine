using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Entwine.Cum;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> Checks the cum files made in code (model, material, textures)
/// by reading each one back with our reader, Lumina and the Python modding scripts. </summary>
internal static class CumModelTests
{
    /// <summary> The usual see-through step. </summary>
    private static readonly int Step = CumLook.Usual.SeeThroughStep;

    /// <summary> The Python scripts that read model, material and texture files (xivmdl.py, mtrl_dump.py, xivtex.py). </summary>
    private const string Scripts = @"E:\DAWNTRAILMODS\.claude\skills\ffxiv-modding\scripts";

    private const string Material = "/mt_m0001b0001_a.mtrl";

    /// <summary> What Windows' "python" answers when Python is not installed and only its shortcut to the Store is there. </summary>
    private const int NoPython = 9009;

    private static readonly (string Normal, string Mask, string Id) Paths = CumMaterial.TexturePaths(1, 1);

    /// <summary> Vertices and triangles of one piece of each kind. </summary>
    private const int DropVertices = 42, DropTriangles = 80, SplatVertices = 98, SplatTriangles = 144, TubeVertices = 92, TubeTriangles = 160;

    public static void Run(T t)
    {
        var folder = Path.Combine(Path.GetTempPath(), $"entwine-cum-{Environment.ProcessId}");
        Directory.CreateDirectory(folder);
        try
        {
            var meshes = CumModelWriter.Build();
            var model = CumModelWriter.Write(meshes, Material);
            var modelFile = Path.Combine(folder, "cum.mdl");
            File.WriteAllBytes(modelFile, model);

            Shapes(t, meshes);
            Tangents(t, meshes);
            t.Check("cum model: written twice, the same bytes", CumModelWriter.Write(CumModelWriter.Build(), Material).AsSpan().SequenceEqual(model)
                && CumModelWriter.Write(Material).AsSpan().SequenceEqual(model));
            Placing(t, meshes);
            Layout(t, model, meshes);
            ReadBack(t, model, meshes);
            ByLumina(t, model, meshes);
            ByScript(t, modelFile, meshes);
            Textures(t, folder);
            MadeUpTemplate(t);
            GameTemplate(t, folder);
        }
        finally
        {
            try
            {
                Directory.Delete(folder, true);
            }
            catch (IOException)
            {
            }
        }
    }

    private static void Shapes(T t, CumModelWriter.Mesh[] meshes)
    {
        t.Check("cum model: four meshes of drops, splats and two halves of the ropes", meshes.Length == CumModelWriter.MeshCount);
        int[] vertices = [64 * DropVertices, 64 * SplatVertices, 8 * TubeVertices, 8 * TubeVertices];
        int[] triangles = [64 * DropTriangles, 64 * SplatTriangles, 8 * TubeTriangles, 8 * TubeTriangles];
        for (var m = 0; m < meshes.Length; m++)
        {
            t.Check($"cum model: mesh {m} has {vertices[m]} vertices ({meshes[m].Vertices.Length})", meshes[m].Vertices.Length == vertices[m]);
            t.Check($"cum model: mesh {m} has {triangles[m]} triangles ({meshes[m].Indices.Length / 3})", meshes[m].Indices.Length == triangles[m] * 3);
            t.Check($"cum model: mesh {m} uses only the 64 bones of its own table", meshes[m].Vertices.All(v => v.Bone >= meshes[m].FirstBone && v.Bone < meshes[m].FirstBone + 64));
            t.Check($"cum model: mesh {m}'s every bone carries a piece", Enumerable.Range(meshes[m].FirstBone, 64).All(b => meshes[m].Vertices.Any(v => v.Bone == b)));
            t.Check($"cum model: mesh {m} is closed, every edge between two triangles", Closed(meshes[m]));
            t.Check($"cum model: mesh {m}'s normals are whole and its bitangents square to them",
                meshes[m].Vertices.All(v => MathF.Abs(v.Normal.Length() - 1f) < 1e-4f && MathF.Abs(Vector3.Dot(v.Normal, v.Bitangent)) < 1e-3f));
        }

        var total = meshes.Sum(m => m.Vertices.Length);
        t.Check($"cum model: under 11,000 vertices in all ({total})", total < 11000);

        // Drops: round, 1 cm, facing out.
        var drops = meshes[0];
        t.Check("cum model: drops are balls of 1 cm", drops.Vertices.All(v => MathF.Abs(v.At.Length() - CumModelWriter.DropRadius) < 1e-6f && Vector3.Dot(v.Normal, v.At) > 0f));
        t.Check("cum model: drops' triangles face out (counter-clockwise from outside, as the game's)", Outward(drops, (a, _) => a));

        // Splats: a flat underside at y 0, at most 3.5 mm thick, a lobed rim within 15% of 1 cm, no two alike.
        var splats = meshes[1];
        t.Check("cum model: splats lie on y 0 and are at most 3.5 mm thick", splats.Vertices.All(v => v.At.Y >= 0f && v.At.Y <= CumModelWriter.SplatThickness + 1e-7f));
        var reach = splats.Vertices.Select(v => new Vector2(v.At.X, v.At.Z).Length()).ToArray();
        t.Check($"cum model: splat rims reach 0.85 to 1.15 cm ({reach.Max() * 100f:F2} cm at most)", reach.Max() <= CumModelWriter.SplatRadius * 1.15f + 1e-6f && reach.Max() >= CumModelWriter.SplatRadius * 0.85f);
        var lobes = Enumerable.Range(0, 64).Select(i => Enumerable.Range(0, 64).Select(k => CumModelWriter.SplatRim(CumModelWriter.FirstSplat + i, k * MathF.Tau / 64f)).ToArray()).ToArray();
        t.Check("cum model: every splat's rim is lobed (it swings by 10% or more)", lobes.All(l => l.Max() - l.Min() > 0.1f));
        t.Check("cum model: no two splats have the same rim", Enumerable.Range(0, 64).All(i => Enumerable.Range(i + 1, 63 - i).All(k => lobes[i].Zip(lobes[k]).Max(p => MathF.Abs(p.First - p.Second)) > 0.01f)));
        t.Check("cum model: splats' underside faces down and their top up", splats.Vertices.All(v => v.At.Y > 1e-6f ? v.Normal.Y > -1e-3f : true)
            && splats.Vertices.Count(v => v.Normal.Y < -0.99f) == 64 * 25);

        // Rope rings: ring k of tube t on bone 128 + 8t + k, 1 cm apart along z, 5 mm round, capped at both ends.
        var ringsRight = true;
        foreach (var mesh in meshes.Skip(2))
        {
            foreach (var v in mesh.Vertices)
            {
                var k = (v.Bone - CumModelWriter.FirstRing) % CumModelWriter.RingsPerTube;
                var centre = CumModelWriter.RestCentre(v.Bone);
                var off = v.At - centre;
                var onRing = MathF.Abs(off.Z) < 1e-6f;
                var capped = k == 0 ? off.Z <= 1e-6f : k == CumModelWriter.RingsPerTube - 1 ? off.Z >= -1e-6f : onRing;
                if (!capped || (onRing && MathF.Abs(new Vector2(off.X, off.Y).Length() - CumModelWriter.RingRadius) > 1e-6f) || off.Length() > CumModelWriter.RingRadius + 1e-6f)
                    ringsRight = false;
            }
        }

        t.Check("cum model: rope ring k sits at z = k cm, 5 mm round, with a cap past the first and last ring", ringsRight);
        const float tubeLength = (CumModelWriter.RingsPerTube - 1) * CumModelWriter.RingStep;
        t.Check("cum model: ropes' triangles face out from the tube's middle line", meshes.Skip(2).All(m => Outward(m, (a, _) => a - new Vector3(0f, 0f, Math.Clamp(a.Z, 0f, tubeLength)))));
    }

    /// <summary> Every edge, with vertices at the same place taken as one, is shared by exactly two triangles. </summary>
    private static bool Closed(CumModelWriter.Mesh mesh)
    {
        var place = new Dictionary<(int, int, int, int), int>();
        int Weld(int v)
        {
            var at = mesh.Vertices[v].At * 1e6f;
            var key = ((int)MathF.Round(at.X), (int)MathF.Round(at.Y), (int)MathF.Round(at.Z), mesh.Vertices[v].Bone);
            if (!place.TryGetValue(key, out var id))
                place[key] = id = place.Count;
            return id;
        }

        var edges = new Dictionary<(int, int), int>();
        for (var k = 0; k < mesh.Indices.Length; k += 3)
        {
            for (var e = 0; e < 3; e++)
            {
                int a = Weld(mesh.Indices[k + e]), b = Weld(mesh.Indices[k + (e + 1) % 3]);
                var key = (Math.Min(a, b), Math.Max(a, b));
                edges[key] = edges.GetValueOrDefault(key) + 1;
            }
        }

        return edges.Values.All(n => n == 2);
    }

    /// <summary> Every triangle turns counter-clockwise seen from where <paramref name="outward"/> points (from a vertex and its bone). </summary>
    private static bool Outward(CumModelWriter.Mesh mesh, Func<Vector3, int, Vector3> outward)
    {
        for (var k = 0; k < mesh.Indices.Length; k += 3)
        {
            CumModelWriter.Vertex a = mesh.Vertices[mesh.Indices[k]], b = mesh.Vertices[mesh.Indices[k + 1]], c = mesh.Vertices[mesh.Indices[k + 2]];
            var middle = (a.At + b.At + c.At) / 3f;
            var face = Vector3.Cross(b.At - a.At, c.At - a.At);
            if (Vector3.Dot(face, outward(middle, a.Bone)) <= 0f)
                return false;
        }

        return true;
    }

    /// <summary> A bone given <see cref="CumModelWriter.BoneOffset"/> puts its piece's middle where it was asked, however turned and sized. </summary>
    private static void Placing(T t, CumModelWriter.Mesh[] meshes)
    {
        var turn = Quaternion.Normalize(Quaternion.CreateFromYawPitchRoll(0.7f, -0.4f, 1.1f));
        var scale = new Vector3(1.6f, 0.8f, 2.5f);
        var at = new Vector3(0.12f, 1.31f, -0.4f);
        var worst = 0f;
        foreach (var bone in new[] { 0, 63, CumModelWriter.FirstSplat + 5, CumModelWriter.RingBone(3, 0), CumModelWriter.RingBone(3, 4), CumModelWriter.RingBone(15, 7) })
        {
            var offset = CumModelWriter.BoneOffset(bone, at, turn, scale);
            var centre = CumModelWriter.RestCentre(bone);
            var own = meshes.SelectMany(m => m.Vertices).Where(v => v.Bone == bone && (bone < CumModelWriter.FirstRing || MathF.Abs(v.At.Z - centre.Z) < 1e-6f)).ToArray();
            var posed = own.Select(v => v.At).DistinctBy(at => (MathF.Round(at.X * 1e6f), MathF.Round(at.Y * 1e6f), MathF.Round(at.Z * 1e6f))).Select(at => offset + Vector3.Transform(at * scale, turn)).ToArray();
            var middle = bone >= CumModelWriter.FirstSplat && bone < CumModelWriter.FirstRing
                ? offset + Vector3.Transform(own.First(v => v.At == Vector3.Zero).At * scale, turn)
                : posed.Aggregate(Vector3.Zero, (s, p) => s + p) / posed.Length;
            worst = MathF.Max(worst, Vector3.Distance(middle, at));
        }

        t.Check($"cum model: a posed piece's middle lands where it was asked ({worst * 1000f:F4} mm off at most)", worst < 1e-5f);
    }

    /// <summary> The file's own layout, read by hand: sizes, where the parts start, the boxes. </summary>
    private static void Layout(T t, byte[] d, CumModelWriter.Mesh[] meshes)
    {
        uint U32(int at) => BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(at));
        float F32(int at) => BinaryPrimitives.ReadSingleLittleEndian(d.AsSpan(at));
        t.Check("cum file: model version 6", U32(0) == 0x01000006);
        var stack = (int)U32(4);
        var runtime = (int)U32(8);
        var vertexStart = (int)U32(16);
        var indexStart = (int)U32(28);
        t.Check("cum file: one vertex layout a mesh", stack == 4 * 136 && BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(12)) == 4);
        t.Check("cum file: the data starts right after the header, the layouts and the part kept in memory", vertexStart == 68 + stack + runtime);
        t.Check("cum file: the triangles start right after the vertices", indexStart == vertexStart + (int)U32(40));
        t.Check("cum file: and end at the end of the file", indexStart + (int)U32(52) == d.Length);
        t.Check("cum file: one level of detail, index streaming on as in the game's files", d[64] == 1 && d[65] == 1);
        var vertices = meshes.Sum(m => m.Vertices.Length);
        t.Check($"cum file: {CumModelWriter.Stride0 + CumModelWriter.Stride1} bytes a vertex", U32(40) == vertices * (CumModelWriter.Stride0 + CumModelWriter.Stride1));

        // The bounding boxes are the last of the part kept in memory: 4 for the model, then one a bone.
        var boxes = vertexStart - (4 + CumModelWriter.BoneCount) * 32;
        t.Check("cum file: the boxes start 16 bytes aligned in the part kept in memory, as in the game's files", (boxes - 68 - stack) % 16 == 0);
        Vector3 Low(int box) => new(F32(boxes + 32 * box), F32(boxes + 32 * box + 4), F32(boxes + 32 * box + 8));
        Vector3 High(int box) => new(F32(boxes + 32 * box + 16), F32(boxes + 32 * box + 20), F32(boxes + 32 * box + 24));
        t.Check("cum file: the model's box is 1 m every way", Low(0) == new Vector3(-1f) && High(0) == new Vector3(1f) && Low(1) == new Vector3(-1f) && High(1) == new Vector3(1f));
        var (low, high) = CumModelWriter.BoneBoxes(meshes);
        t.Check("cum file: each bone's box is round its own piece", Enumerable.Range(0, CumModelWriter.BoneCount).All(b => Low(4 + b) == low[b] && High(4 + b) == high[b])
            && low[0].X < -0.009f && high[CumModelWriter.RingBone(0, 7)].Z > 0.07f);
        t.Near("cum file: the radius reaches the box's corners", F32(68 + stack + 8 + BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(68 + stack + 4))), MathF.Sqrt(3f), 1e-5f);
    }

    /// <summary> Entwine's own model reader (the one that reads bodies' skin) sees the bones, the vertices and their weights. </summary>
    private static void ReadBack(T t, byte[] d, CumModelWriter.Mesh[] meshes)
    {
        var geometry = MdlGeometry.Parse(d, out var why);
        t.Check($"cum file, read by Entwine: it reads ({why})", geometry != null);
        if (geometry == null)
            return;

        t.Check("cum file, read by Entwine: bones j_cum_000 to j_cum_255", geometry.Bones.Length == 256 && geometry.Bones.Select((name, i) => name == $"j_cum_{i:D3}").All(x => x));
        t.Check("cum file, read by Entwine: four meshes", geometry.Meshes.Length == 4);
        for (var m = 0; m < Math.Min(4, geometry.Meshes.Length); m++)
        {
            var read = geometry.Meshes[m];
            var made = meshes[m];
            t.Check($"cum file, read by Entwine: mesh {m} has all its vertices and triangles", read.Positions.Length == made.Vertices.Length && read.Indices.SequenceEqual(made.Indices));
            var oneBone = true;
            var worst = 0f;
            for (var v = 0; v < Math.Min(read.Positions.Length, made.Vertices.Length); v++)
            {
                oneBone &= read.Influences == 4 && read.BoneOf[v * 4] == made.Vertices[v].Bone && read.Weights[v * 4] == 255
                    && read.Weights[v * 4 + 1] == 0 && read.Weights[v * 4 + 2] == 0 && read.Weights[v * 4 + 3] == 0;
                worst = MathF.Max(worst, Vector3.Distance(read.Positions[v], made.Vertices[v].At));
            }

            t.Check($"cum file, read by Entwine: mesh {m}'s every vertex is carried wholly by its own bone", oneBone);
            t.Check($"cum file, read by Entwine: mesh {m}'s vertices are where they were made ({worst * 1e6f:F1} um off at most, as halves)", worst < 5e-5f);
        }
    }

    /// <summary> Lumina, which Dalamud reads the game's files with, reads it as it reads the game's own version 6 models. </summary>
    private static void ByLumina(T t, byte[] d, CumModelWriter.Mesh[] meshes)
    {
        Lumina.Data.Files.MdlFile file;
        try
        {
            file = Load<Lumina.Data.Files.MdlFile>(d);
        }
        catch (Exception e)
        {
            t.Check($"cum file, read by Lumina: it reads ({e.GetType().Name}: {e.Message})", false);
            return;
        }

        string Text(uint at) => Encoding.ASCII.GetString(file.Strings, (int)at, Array.IndexOf(file.Strings, (byte)0, (int)at) - (int)at);
        t.Check("cum file, read by Lumina: version 6, one level of detail", file.FileHeader.Version == 0x01000006 && file.FileHeader.LodCount == 1 && file.ModelHeader.LodCount == 1);
        t.Check("cum file, read by Lumina: 256 bones, 4 meshes, 4 bone tables, 1 material",
            file.ModelHeader.BoneCount == 256 && file.ModelHeader.MeshCount == 4 && file.ModelHeader.BoneTableCount == 4 && file.ModelHeader.MaterialCount == 1);
        t.Check("cum file, read by Lumina: the bones are named j_cum_000 to j_cum_255", file.BoneNameOffsets.Select((at, i) => Text(at) == $"j_cum_{i:D3}").All(x => x));
        t.Check("cum file, read by Lumina: the material", file.MaterialNameOffsets.Length == 1 && Text(file.MaterialNameOffsets[0]) == Material);
        var layoutRight = file.VertexDeclarations.All(declaration =>
        {
            var e = declaration.VertexElements;
            return e.Length == 7 && e[0] is { Stream: 0, Offset: 0, Type: 14, Usage: 0 } && e[1] is { Stream: 0, Offset: 8, Type: 5, Usage: 1 }
                && e[2] is { Stream: 0, Offset: 12, Type: 5, Usage: 2 } && e[3] is { Stream: 1, Offset: 0, Type: 14, Usage: 3 }
                && e[4] is { Stream: 1, Offset: 8, Type: 8, Usage: 6 } && e[5] is { Stream: 1, Offset: 12, Type: 8, Usage: 7 }
                && e[6] is { Stream: 1, Offset: 16, Type: 14, Usage: 4 };
        });
        t.Check("cum file, read by Lumina: the vertex layout of the game's monster bodies (halves, weight and bone bytes, bitangent, colour, UV)", layoutRight);
        var meshesRight = Enumerable.Range(0, 4).All(m => file.Meshes[m].VertexCount == meshes[m].Vertices.Length && file.Meshes[m].IndexCount == meshes[m].Indices.Length
            && file.Meshes[m].BoneTableIndex == m && file.Meshes[m].SubMeshIndex == m && file.Meshes[m].SubMeshCount == 1 && file.Meshes[m].VertexStreamCount == 2
            && file.Submeshes[m].IndexOffset == file.Meshes[m].StartIndex && file.Submeshes[m].IndexCount == meshes[m].Indices.Length && file.Submeshes[m].BoneCount == 64);
        t.Check("cum file, read by Lumina: each mesh's vertices, triangles, bone table and submesh", meshesRight);
        var lod = file.Lods[0];
        t.Check("cum file, read by Lumina: the level of detail holds the four meshes and the data", lod.MeshIndex == 0 && lod.MeshCount == 4
            && lod.VertexDataOffset == file.FileHeader.VertexOffset[0] && lod.IndexDataOffset == file.FileHeader.IndexOffset[0]
            && lod.IndexDataOffset + lod.IndexBufferSize == d.Length);

        // Lumina reads version 6 bone tables as version 5 ones; with four tables of 64 both take the same room, so what follows them reads right.
        t.Check("cum file, read by Lumina: the model's box is 1 m every way", file.BoundingBoxes.Min.SequenceEqual([-1f, -1f, -1f, 1f]) && file.BoundingBoxes.Max.SequenceEqual([1f, 1f, 1f, 1f]));
        var (low, high) = CumModelWriter.BoneBoxes(meshes);
        t.Check("cum file, read by Lumina: a box for every bone, round its piece", file.BoneBoundingBoxes.Length == 256
            && Enumerable.Range(0, 256).All(b => file.BoneBoundingBoxes[b].Min[0] == low[b].X && file.BoneBoundingBoxes[b].Max[2] == high[b].Z));
    }

    /// <summary> The modding scripts' reader (xivmdl.py) agrees: every vertex on one bone of its mesh's table, weight 1. </summary>
    private static void ByScript(T t, string file, CumModelWriter.Mesh[] meshes)
    {
        const string code = """
            import sys, json, struct
            sys.path.insert(0, sys.argv[1])
            import xivmdl
            m = xivmdl.parse(sys.argv[2]); d = m['data']; L = m['lods'][0]
            bad = 0; per = [0] * len(m['bones'])
            for me in m['meshes']:
                s0 = L['vertexDataOffset'] + me['vertexBufferOffset'][0]
                table = m['boneTables'][me['boneTableIndex']]
                for v in range(me['vertexCount']):
                    o = s0 + me['vertexBufferStride'][0] * v
                    if list(d[o + 8:o + 12]) != [255, 0, 0, 0] or d[o + 13] or d[o + 14] or d[o + 15]: bad += 1
                    per[table[d[o + 12]]] += 1
            print(json.dumps(dict(version=m['version'], runtime=m['runtimeSize'] == m['computedRuntimeSize'],
                dataStart=m['runtimeEnd'] == m['vertexOffset'][0], end=L['indexDataOffset'] + L['indexBufferSize'] == m['fileSize'],
                bones=m['bones'], tables=m['boneTables'], materials=m['materials'],
                meshes=[[me['vertexCount'], me['indexCount'], me['boneTableIndex']] for me in m['meshes']],
                box=list(struct.unpack_from('<8f', d, m['boundingBoxOff'])), badWeights=bad, perBone=per)))
            """;
        if (Python(t, code, file) is not { } output)
            return;

        using var json = JsonDocument.Parse(output);
        var r = json.RootElement;
        t.Check("cum file, read by xivmdl.py: version 6, the part kept in memory as long as the header says", r.GetProperty("version").GetUInt32() == 0x01000006 && r.GetProperty("runtime").GetBoolean());
        t.Check("cum file, read by xivmdl.py: the data starts where the header says and ends at the end", r.GetProperty("dataStart").GetBoolean() && r.GetProperty("end").GetBoolean());
        var bones = r.GetProperty("bones").EnumerateArray().Select(b => b.GetString()).ToArray();
        t.Check("cum file, read by xivmdl.py: bones j_cum_000 to j_cum_255", bones.Length == 256 && bones.Select((name, i) => name == $"j_cum_{i:D3}").All(x => x));
        var tables = r.GetProperty("tables").EnumerateArray().Select(table => table.EnumerateArray().Select(b => b.GetInt32()).ToArray()).ToArray();
        t.Check("cum file, read by xivmdl.py: four bone tables of 64, bones 0-63, 64-127, 128-191, 192-255",
            tables.Length == 4 && tables.Select((table, m) => table.SequenceEqual(Enumerable.Range(64 * m, 64))).All(x => x));
        var meshesRead = r.GetProperty("meshes").EnumerateArray().Select(me => me.EnumerateArray().Select(x => x.GetInt32()).ToArray()).ToArray();
        t.Check("cum file, read by xivmdl.py: each mesh's vertex and index counts and table",
            meshesRead.Length == 4 && meshesRead.Select((me, m) => me[0] == meshes[m].Vertices.Length && me[1] == meshes[m].Indices.Length && me[2] == m).All(x => x));
        t.Check("cum file, read by xivmdl.py: the material", r.GetProperty("materials").EnumerateArray().Select(x => x.GetString()).SequenceEqual([Material]));
        var box = r.GetProperty("box").EnumerateArray().Select(x => x.GetSingle()).ToArray();
        t.Check("cum file, read by xivmdl.py: the box is 1 m every way", box.SequenceEqual([-1f, -1f, -1f, 1f, 1f, 1f, 1f, 1f]));
        t.Check("cum file, read by xivmdl.py: every vertex has one bone at weight 1", r.GetProperty("badWeights").GetInt32() == 0);
        var per = r.GetProperty("perBone").EnumerateArray().Select(x => x.GetInt32()).ToArray();
        var expected = Enumerable.Range(0, 256).Select(b => meshes.Sum(m => m.Vertices.Count(v => v.Bone == b))).ToArray();
        t.Check("cum file, read by xivmdl.py: each bone carries its own piece's vertices (42 a drop, 98 a splat, 9 a ring and 10 more for a cap)",
            per.SequenceEqual(expected) && expected[0] == 42 && expected[64] == 98 && expected[128] == 19 && expected[129] == 9 && expected[135] == 19);
    }

    private static void Textures(T t, string folder)
    {
        var normal = CumTex.Normal(Step);
        var mask = CumTex.Mask();
        var id = CumTex.Id();
        t.Check("cum textures: the same every time", normal.SequenceEqual(CumTex.Normal(Step)) && id.SequenceEqual(CumTex.Id()));
        foreach (var (name, data, size, mips) in new[] { ("normal", normal, 128, 8), ("mask", mask, 4, 3), ("id", id, 128, 8) })
        {
            var header = data.AsSpan();
            t.Check($"cum textures: {name} is B8G8R8A8, {size}x{size}, {mips} mips", BinaryPrimitives.ReadUInt32LittleEndian(header[4..]) == CumTex.FormatBgra
                && BinaryPrimitives.ReadUInt16LittleEndian(header[8..]) == size && BinaryPrimitives.ReadUInt16LittleEndian(header[10..]) == size && header[14] == mips);
            var expectedLength = CumTex.HeaderSize + Enumerable.Range(0, mips).Sum(m => Math.Max(1, size >> m) * Math.Max(1, size >> m) * 4);
            t.Check($"cum textures: {name} holds its whole mip chain", data.Length == expectedLength);
            try
            {
                var file = Load<Lumina.Data.Files.TexFile>(data);
                t.Check($"cum textures, read by Lumina: {name}", file.Header.Width == size && file.Header.MipLevelsCount == mips && (uint)file.Header.Format == CumTex.FormatBgra);
            }
            catch (Exception e)
            {
                t.Check($"cum textures, read by Lumina: {name} ({e.Message})", false);
            }
        }

        var files = new[] { ("normal", normal), ("mask", mask), ("id", id) }.Select(x => Path.Combine(folder, $"cum_{x.Item1}.tex")).ToArray();
        File.WriteAllBytes(files[0], normal);
        File.WriteAllBytes(files[1], mask);
        File.WriteAllBytes(files[2], id);
        const string code = """
            import sys, json
            sys.path.insert(0, sys.argv[1])
            import xivtex
            out = []
            for p in sys.argv[2:]:
                d = open(p, 'rb').read(); h = xivtex.read_header(d); a = xivtex.read_rgba(p).reshape(-1, 4)
                out.append(dict(fmt=h['fmt'], w=h['w'], mips=h['mips'], mean=[float(x) for x in a.mean(0)],
                    low=[int(x) for x in a.min(0)], high=[int(x) for x in a.max(0)]))
            print(json.dumps(out))
            """;
        if (Python(t, code, files) is not { } output)
            return;

        using var json = JsonDocument.Parse(output);
        var read = json.RootElement.EnumerateArray().ToArray();
        float[] Floats(JsonElement e, string key) => e.GetProperty(key).EnumerateArray().Select(x => x.GetSingle()).ToArray();
        t.Check("cum textures, read by xivtex.py: all three, uncompressed BGRA", read.Length == 3 && read.All(r => r.GetProperty("fmt").GetInt32() == (int)CumTex.FormatBgra));
        var n = read[0];
        t.Check($"cum textures, read by xivtex.py: the normal map is nearly flat (red {Floats(n, "mean")[0]:F1}, green {Floats(n, "mean")[1]:F1}) with a faint wobble",
            MathF.Abs(Floats(n, "mean")[0] - 127.5f) < 3f && MathF.Abs(Floats(n, "mean")[1] - 127.5f) < 3f
            && Floats(n, "high")[0] - Floats(n, "low")[0] is > 6f and < 60f && Floats(n, "low")[2] == MathF.Round(CumLook.Solid(Step).Clear * 255f) && Floats(n, "high")[2] == MathF.Round(CumLook.Solid(Step).Milk * 255f) && Floats(n, "low")[3] == 255f);
        t.Check("cum textures, read by xivtex.py: the mask is full specular, the table's roughness, no occlusion", Floats(read[1], "low").All(x => x == 255f));
        var i = read[2];
        t.Check($"cum textures, read by xivtex.py: the id map stays in row pair 0 and is mostly glossy ({Floats(i, "mean")[1] / 2.55f:F0}% glossy)",
            Floats(i, "high")[0] == 0f && Floats(i, "high")[2] == 0f && Floats(i, "mean")[1] is > 255f * 0.5f and < 255f * 0.85f && Floats(i, "low")[1] == 0f && Floats(i, "high")[1] == 255f);
    }

    /// <summary> The material's making, on a template made up here: textures listed in another order, a dye table, constants to keep. </summary>
    private static void MadeUpTemplate(T t)
    {
        var template = MakeTemplate();
        var colour = new Vector3(0.9f, 0.85f, 0.6f);
        var built = CumMaterial.Build(template, colour, Paths.Normal, Paths.Mask, Paths.Id, out var why);
        t.Check($"cum material, made-up template: it builds ({why})", built != null);
        if (built == null || CumMaterial.Read(built, out why) is not { } read || CumMaterial.Read(template, out _) is not { } before)
        {
            t.Check($"cum material, made-up template: it reads back ({why})", false);
            return;
        }

        t.Check("cum material, made-up template: each texture where its sampler reads it", read.Textures.SequenceEqual([Paths.Id, Paths.Normal, Paths.Mask]));
        t.Check("cum material, made-up template: UV set, colour set, shader and its keys, constants and samplers as they were",
            read.UvSets.SequenceEqual(before.UvSets) && read.ColourSets.SequenceEqual(before.ColourSets) && read.Shader == "character.shpk"
            && KeptButSeeThrough(before.ShaderPart, read.ShaderPart) && read.Additional.SequenceEqual(before.Additional));
        t.Check("cum material, made-up template: the file says its own size", BinaryPrimitives.ReadUInt16LittleEndian(built.AsSpan(4)) == built.Length);
        Rows(t, "made-up template", read, colour);
        t.Check("cum material, made-up template: a column it does not set keeps the template's", MathF.Abs(read.Row(0, 3) - 0.7f) < 1e-3f && MathF.Abs(read.Row(1, 3) - 0.7f) < 1e-3f);
        t.Check("cum material, made-up template: no dyes", read.DataSet.AsSpan(2048).IndexOfAnyExcept((byte)0) < 0 && read.DataSet.Length == before.DataSet.Length);

        var wrong = (byte[])template.Clone();
        wrong[wrong.Length - 4 - 12 * 3 + 0] ^= 0xFF; // the first sampler (the id map's) no longer known
        t.Check("cum material, made-up template: a template without the id map's sampler is refused, saying why",
            CumMaterial.Build(wrong, colour, Paths.Normal, Paths.Mask, Paths.Id, out why) == null && why.Contains("565F8FD8", StringComparison.Ordinal));
    }

    /// <summary> The shader part is the template's, with only the see-through flag added and the solid-from value changed. </summary>
    private static bool KeptButSeeThrough(byte[] before, byte[] after)
    {
        if (before.Length != after.Length || (BinaryPrimitives.ReadUInt32LittleEndian(after.AsSpan(8)) & CumMaterial.SeeThroughFlag) == 0)
            return false;

        var back = (byte[])after.Clone();
        before.AsSpan(8, 4).CopyTo(back.AsSpan(8));
        if (SolidFromAt(before) is >= 0 and var at)
            before.AsSpan(at, 4).CopyTo(back.AsSpan(at));
        return back.SequenceEqual(before);
    }

    private static float SolidFrom(byte[] shader) => SolidFromAt(shader) is >= 0 and var at ? BinaryPrimitives.ReadSingleLittleEndian(shader.AsSpan(at)) : float.NaN;

    private static int SolidFromAt(byte[] shader)
    {
        int Short(int at) => BinaryPrimitives.ReadUInt16LittleEndian(shader.AsSpan(at));
        var constants = 12 + 8 * Short(2);
        for (var i = 0; i < Short(4); i++)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(shader.AsSpan(constants + 8 * i)) == CumMaterial.SolidFromConstant)
                return constants + 8 * Short(4) + 12 * Short(6) + Short(constants + 8 * i + 4);
        }

        return -1;
    }

    private static void Rows(T t, string what, CumMaterial.Parts read, Vector3 colour)
    {
        var linear = CumMaterial.Linear(colour);
        Vector3 Get(int row, int column) => new(read.Row(row, column), read.Row(row, column + 1), read.Row(row, column + 2));
        t.Check($"cum material, {what}: row 0 is the colour, glossy (roughness 0.1), glowing a little",
            Vector3.Distance(Get(0, 0), linear) < 2e-3f && MathF.Abs(read.Row(0, 16) - 0.1f) < 1e-3f && Vector3.Distance(Get(0, 8), linear * 0.08f) < 1e-3f && read.Row(0, 18) == 0f);
        t.Check($"cum material, {what}: row 1 is the colour a quarter darker, milky (roughness 0.3)",
            Vector3.Distance(Get(1, 0), linear * 0.75f) < 2e-3f && MathF.Abs(read.Row(1, 16) - 0.3f) < 1e-3f && Get(1, 8) == Vector3.Zero);
        t.Check($"cum material, {what}: no sheen and no tiled cloth on either", read.Row(0, 12) == 0f && read.Row(1, 12) == 0f && read.Row(0, 26) == 0f && read.Row(1, 26) == 0f);
        t.Check($"cum material, {what}: the other rows repeat the two",
            Enumerable.Range(2, 30).All(r => Enumerable.Range(0, 32).All(c => read.Row(r, c) == read.Row(r % 2, c))));
    }

    /// <summary> A small character.shpk material: textures id, normal, mask (in that order), one UV and colour set, a 32-row table and a dye table. </summary>
    internal static byte[] MakeTemplate()
    {
        var strings = new MemoryStream();
        ushort Add(string s)
        {
            var at = (ushort)strings.Position;
            strings.Write(Encoding.ASCII.GetBytes(s + "\0"));
            return at;
        }

        ushort[] textures = [Add("old/id.tex"), Add("old/norm.tex"), Add("old/mask.tex")];
        var uv = Add("map1");
        var set = Add("colorSet1");
        var shader = Add("character.shpk");
        while (strings.Length % 4 != 0)
            strings.WriteByte(0);

        var table = new byte[2048 + 128];
        for (var r = 0; r < 32; r++)
        {
            for (var c = 0; c < 32; c++)
                BinaryPrimitives.WriteHalfLittleEndian(table.AsSpan(2 * (r * 32 + c)), (Half)(c == 3 ? 0.7f : 0.5f));
        }

        table.AsSpan(2048).Fill(0xFF);
        var file = new MemoryStream();
        var w = new BinaryWriter(file);
        w.Write(0x01030000u);
        w.Write((ushort)0);
        w.Write((ushort)table.Length);
        w.Write((ushort)strings.Length);
        w.Write(shader);
        w.Write((byte)3);
        w.Write((byte)1);
        w.Write((byte)1);
        w.Write((byte)4);
        foreach (var at in textures)
        {
            w.Write(at);
            w.Write((ushort)0);
        }

        w.Write(uv);
        w.Write((ushort)0);
        w.Write(set);
        w.Write((ushort)0);
        w.Write(strings.ToArray());
        w.Write(0x4u | 0x8u | (3u << 4) | (5u << 8));
        w.Write(table);
        w.Write((ushort)4); // values
        w.Write((ushort)1); // keys
        w.Write((ushort)1); // constants
        w.Write((ushort)3); // samplers
        w.Write(0x0Du);
        w.Write(0xF52CCF05u);
        w.Write(0xA7D2FF60u);
        w.Write(0x29AC0223u);
        w.Write((ushort)0);
        w.Write((ushort)4);
        foreach (var (sampler, texture) in new[] { (CumMaterial.IdSampler, 0), (CumMaterial.NormalSampler, 1), (CumMaterial.MaskSampler, 2) })
        {
            w.Write(sampler);
            w.Write(0x000F8355u);
            w.Write((byte)texture);
            w.Write(new byte[3]);
        }

        w.Write(0.5f);
        var bytes = file.ToArray();
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), (ushort)bytes.Length);
        return bytes;
    }

    /// <summary> The material made from the game's own template, read back by Lumina and by mtrl_dump.py. </summary>
    private static void GameTemplate(T t, string folder)
    {
        if (GameInstall.Read(CumMaterial.TemplateMaterial) is not { } template)
        {
            Console.WriteLine("note  cum material: the game is not on this computer: the material from its template is not checked");
            return;
        }

        var colour = new Vector3(0.93f, 0.93f, 0.9f);
        var built = CumMaterial.Build(template, colour, Paths.Normal, Paths.Mask, Paths.Id, out var why);
        t.Check($"cum material: builds from the game's {CumMaterial.TemplateMaterial} ({why})", built != null);
        if (built == null || CumMaterial.Read(built, out why) is not { } read || CumMaterial.Read(template, out _) is not { } before)
            return;

        t.Check("cum material: our three textures, for the normal, mask and id samplers", read.Textures.SequenceEqual([Paths.Normal, Paths.Mask, Paths.Id]));
        t.Check("cum material: the game's shader keys, constants and samplers kept, but for being see-through", KeptButSeeThrough(before.ShaderPart, read.ShaderPart) && read.Keys.Length > 0);
        t.Check("cum material: nothing of it is drawn solid", SolidFrom(read.ShaderPart) == CumMaterial.SolidFrom && SolidFrom(before.ShaderPart) != CumMaterial.SolidFrom);
        Rows(t, "from the game's", read, colour);

        try
        {
            var file = Load<Lumina.Data.Files.MtrlFile>(built);
            string Text(int at) => Encoding.UTF8.GetString(file.Strings, at, Array.IndexOf(file.Strings, (byte)0, at) - at);
            t.Check("cum material, read by Lumina: the textures", file.TextureOffsets.Select(x => Text(x.Offset)).SequenceEqual([Paths.Normal, Paths.Mask, Paths.Id]));
            t.Check("cum material, read by Lumina: the shader", Text(file.FileHeader.ShaderPackageNameOffset) == "character.shpk");
            var linear = CumMaterial.Linear(colour);
            var info = file.ColorSetInfo;
            var start = MemoryMarshal.Cast<Lumina.Data.Parsing.ColorSetInfo, ushort>(MemoryMarshal.CreateSpan(ref info, 1)).ToArray();
            float Half(int at) => (float)BitConverter.UInt16BitsToHalf(start[at]);
            t.Check("cum material, read by Lumina: rows 0 and 1 (Lumina reads only the start of a Dawntrail table)",
                MathF.Abs(Half(0) - linear.X) < 2e-3f && MathF.Abs(Half(16) - 0.1f) < 1e-3f && MathF.Abs(Half(32) - linear.X * 0.75f) < 2e-3f && MathF.Abs(Half(48) - 0.3f) < 1e-3f);
        }
        catch (Exception e)
        {
            t.Check($"cum material, read by Lumina: it reads ({e.Message})", false);
        }

        var path = Path.Combine(folder, CumMaterial.FileName(colour));
        File.WriteAllBytes(path, built);
        var templatePath = Path.Combine(folder, "template.mtrl");
        File.WriteAllBytes(templatePath, template);
        if (Python(t, null, Path.Combine(Scripts, "mtrl_dump.py"), path, templatePath) is not { } dump)
            return;

        var lines = dump.Split('\n').Select(x => x.TrimEnd('\r')).ToArray();
        var ours = lines.TakeWhile(x => !x.Contains("template.mtrl", StringComparison.Ordinal)).ToArray();
        var theirs = lines.SkipWhile(x => !x.Contains("template.mtrl", StringComparison.Ordinal)).ToArray();
        t.Check("cum material, read by mtrl_dump.py: character.shpk and our three textures",
            ours.Any(x => x.StartsWith("shpk: character.shpk", StringComparison.Ordinal))
            && new[] { Paths.Normal, Paths.Mask, Paths.Id }.All(p => ours.Any(x => x.StartsWith("  tex " + p, StringComparison.Ordinal))));
        t.Check("cum material, read by mtrl_dump.py: the template's shader keys",
            ours.FirstOrDefault(x => x.StartsWith("  keys:", StringComparison.Ordinal)) is { } keys && keys == theirs.FirstOrDefault(x => x.StartsWith("  keys:", StringComparison.Ordinal)));
        t.Check("cum material, read by mtrl_dump.py: a 32x32 colour table, row 0 glossy and row 1 milky",
            ours.Any(x => x.Contains("colortable 32x32", StringComparison.Ordinal))
            && ours.Any(x => x.StartsWith("  row  0 ", StringComparison.Ordinal) && x.Contains("rough=0.100", StringComparison.Ordinal) && x.Contains("metal=0.000", StringComparison.Ordinal))
            && ours.Any(x => x.StartsWith("  row  1 ", StringComparison.Ordinal) && x.Contains("rough=0.300", StringComparison.Ordinal)));
        t.Check("cum material, read by mtrl_dump.py: no dyes", ours.Where(x => x.StartsWith("    dye ", StringComparison.Ordinal)).All(x => x.Contains("raw=00000000", StringComparison.Ordinal)));
    }

    /// <summary> A game file read by Lumina from bytes, as Dalamud reads the game's own. </summary>
    private static TFile Load<TFile>(byte[] data) where TFile : Lumina.Data.FileResource, new()
    {
        var file = new TFile();
        typeof(Lumina.Data.FileResource).GetProperty("Data")!.SetValue(file, data);
        typeof(Lumina.Data.FileResource).GetProperty("Reader")!.SetValue(file, new Lumina.Data.LuminaBinaryReader(data, Lumina.Data.Structs.PlatformId.Win32));
        file.LoadFile();
        return file;
    }

    /// <summary> Checks that each vertex's tangent points the way the game's own models store it.
    /// Skips a drop's middle triangles, where the texture flips over. </summary>
    private static void Tangents(T t, CumModelWriter.Mesh[] meshes)
    {
        int triangles = 0, counted = 0, along = 0, handed = 0;
        foreach (var mesh in meshes)
        {
            for (var k = 0; k < mesh.Indices.Length; k += 3)
            {
                var (a, b, c) = (mesh.Vertices[mesh.Indices[k]], mesh.Vertices[mesh.Indices[k + 1]], mesh.Vertices[mesh.Indices[k + 2]]);
                var (e1, e2) = (b.At - a.At, c.At - a.At);
                var (d1, d2) = (b.Uv - a.Uv, c.Uv - a.Uv);
                var det = d1.X * d2.Y - d2.X * d1.Y;
                triangles++;
                if (MathF.Abs(det) < 1e-9f || a.Hand != b.Hand || a.Hand != c.Hand)
                    continue;

                var u = Vector3.Normalize((e1 * d2.Y - e2 * d1.Y) / det);
                var v = Vector3.Normalize((e2 * d1.X - e1 * d2.X) / det);
                counted++;
                if (a.Hand == (Vector3.Dot(Vector3.Cross(a.Normal, u), v) > 0f ? -1f : 1f))
                    handed++;
                if (Vector3.Dot(Vector3.Normalize(a.Bitangent), -v) > 0.7f)
                    along++;
            }
        }

        t.Check($"cum model: the texture turns over on few triangles ({triangles - counted} of {triangles})", counted >= triangles * 0.85f);
        t.Check($"cum model: elsewhere the stored tangent runs against the texture's v, as in the game's models ({along} of {counted})", along >= counted * 0.97f);
        t.Check($"cum model: ...and its fourth part is the handedness as the game's models have it ({handed} of {counted})", handed >= counted * 0.97f);
        t.Check("cum model: the handedness is 1 or -1 on every vertex", meshes.All(m => m.Vertices.All(x => x.Hand is 1f or -1f)));
    }

    /// <summary> Runs Python on the modding scripts: <paramref name="code"/> with the scripts' folder and the files, or a script with the files. Null (with a note) where Python or the scripts are not on this computer. </summary>
    private static string? Python(T t, string? code, params string[] arguments)
    {
        if (!Directory.Exists(Scripts))
        {
            Console.WriteLine("note  cum files: the modding scripts are not on this computer: reading by them is not checked");
            return null;
        }

        var start = new ProcessStartInfo("python") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in code != null ? ["-I", "-X", "utf8", "-c", code, Scripts, .. arguments] : (string[])["-I", "-X", "utf8", .. arguments])
            start.ArgumentList.Add(a);
        try
        {
            using var process = Process.Start(start)!;
            var error = process.StandardError.ReadToEndAsync();
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode == NoPython)
            {
                Console.WriteLine("note  cum files: Python is not on this computer (only Windows' stand-in that sends people to the Store): reading by the modding scripts is not checked");
                return null;
            }

            if (process.ExitCode != 0)
            {
                t.Check($"cum files: Python ran ({error.Result.Trim()})", false);
                return null;
            }

            return output;
        }
        catch (Win32Exception)
        {
            Console.WriteLine("note  cum files: Python is not on this computer: reading by the modding scripts is not checked");
            return null;
        }
    }
}
