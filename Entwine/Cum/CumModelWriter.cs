using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text;

namespace Entwine.Cum;

/// <summary>
/// The cum model, written in code: 256 pieces, each carried wholly by its own bone (j_cum_000 to j_cum_255), in a model
/// file (.mdl, version 6) laid out like the game's own monster bodies. Bones 0-63 are drops, 64-127 splats and 128-255
/// the rings of 16 rope tubes. Posing a bone places, turns and sizes its piece; <see cref="BoneOffset"/> says where.
/// </summary>
internal static class CumModelWriter
{
    public const uint Version = 0x01000006;
    public const int BoneCount = 256, Drops = 64, Splats = 64, Tubes = 16, RingsPerTube = 8;
    public const int FirstDrop = 0, FirstSplat = FirstDrop + Drops, FirstRing = FirstSplat + Splats;

    /// <summary> Meshes, one bone table each: drops, splats, tubes 0-7, tubes 8-15. A bone table holds 64 bones at the most. </summary>
    public const int MeshCount = 4, BonesPerMesh = 64;

    /// <summary> Sizes at rest, in metres; a bone's scale sets the real size. </summary>
    public const float DropRadius = 0.01f, SplatRadius = 0.01f, SplatThickness = 0.0035f, RingStep = 0.01f, RingRadius = 0.005f;

    public const int RingSides = 8;

    /// <summary> Half the side of the box the game culls the model by: big enough for every place the pieces go round the stand-in, so the stand-in's own scale alone sets it. </summary>
    public const float Reach = 1f;

    /// <summary> Bytes per vertex in the two streams: position, weights and bones; then normal, bitangent, colour and UV. </summary>
    public const int Stride0 = 16, Stride1 = 24;

    private static readonly string[] Names = MakeNames();

    public static string BoneName(int bone) => Names[bone];

    /// <summary> The bone of ring <paramref name="ring"/> of rope tube <paramref name="tube"/>. </summary>
    public static int RingBone(int tube, int ring) => FirstRing + tube * RingsPerTube + ring;

    /// <summary> Where a piece's middle lies at rest, in the bone's own space: the origin, but for rope rings, which sit one <see cref="RingStep"/> apart along z so a tube at rest looks like one. </summary>
    public static Vector3 RestCentre(int bone)
        => bone >= FirstRing ? new Vector3(0f, 0f, (bone - FirstRing) % RingsPerTube * RingStep) : Vector3.Zero;

    /// <summary>
    /// The bone's translation that puts its piece's middle at <paramref name="at"/> when the bone is also turned by
    /// <paramref name="turn"/> and scaled by <paramref name="scale"/> (the piece's rest middle, <see cref="RestCentre"/>, taken off).
    /// </summary>
    public static Vector3 BoneOffset(int bone, Vector3 at, Quaternion turn, Vector3 scale)
        => at - Vector3.Transform(RestCentre(bone) * scale, turn);

    /// <summary> The model file's name for a material of a monster body, as the game's own monster models name theirs. </summary>
    public static string MaterialName(int monster, int body) => $"/mt_m{monster:D4}b{body:D4}_a.mtrl";

    /// <summary>
    /// One vertex at rest. Bone is the model's bone; the mesh's bone table holds it at Bone % 64. Bitangent and Hand are the
    /// tangent frame as the game's own models store it: the way the texture's v runs, turned round (-dP/dv, square to the
    /// normal), and 1 or -1 for which way u runs against it (-1 where normal x u runs along v, 1 where it runs against it).
    /// </summary>
    public struct Vertex
    {
        public Vector3 At, Normal, Bitangent;
        public Vector2 Uv;
        public float Hand;
        public int Bone;
    }

    /// <summary> One mesh at rest: its vertices and its triangles, counted in its own vertices. </summary>
    public sealed class Mesh
    {
        public Vertex[] Vertices = [];
        public ushort[] Indices = [];
        public int FirstBone;
    }

    /// <summary> The four meshes at rest. </summary>
    public static Mesh[] Build()
    {
        var drops = new Maker(FirstDrop);
        var sphere = Icosphere();
        for (var i = 0; i < Drops; i++)
            AddDrop(drops, FirstDrop + i, sphere);

        var splats = new Maker(FirstSplat);
        for (var i = 0; i < Splats; i++)
            AddSplat(splats, FirstSplat + i);

        var ropesA = new Maker(RingBone(0, 0));
        var ropesB = new Maker(RingBone(Tubes / 2, 0));
        for (var t = 0; t < Tubes; t++)
            AddTube(t < Tubes / 2 ? ropesA : ropesB, t);

        return [drops.Done(), splats.Done(), ropesA.Done(), ropesB.Done()];
    }

    /// <summary> The model file, with its one material named <paramref name="material"/> (for example <see cref="MaterialName"/>). </summary>
    public static byte[] Write(string material) => Write(Build(), material);

    public static byte[] Write(Mesh[] meshes, string material)
    {
        // Vertex and index data: each mesh's two streams one after the other, then all triangles.
        var vertexData = new MemoryStream();
        var vertexWriter = new BinaryWriter(vertexData);
        var stream0 = new uint[meshes.Length];
        var stream1 = new uint[meshes.Length];
        foreach (var (mesh, m) in Numbered(meshes))
        {
            stream0[m] = (uint)vertexData.Position;
            foreach (var v in mesh.Vertices)
            {
                WriteHalf4(vertexWriter, v.At, 1f);
                vertexWriter.Write(0x000000FFu); // weights: all of it on the first bone
                vertexWriter.Write((uint)(v.Bone - mesh.FirstBone));
            }

            stream1[m] = (uint)vertexData.Position;
            foreach (var v in mesh.Vertices)
            {
                WriteHalf4(vertexWriter, v.Normal, 0f);
                vertexWriter.Write(Unit(v.Bitangent.X));
                vertexWriter.Write(Unit(v.Bitangent.Y));
                vertexWriter.Write(Unit(v.Bitangent.Z));
                vertexWriter.Write(Unit(v.Hand));
                vertexWriter.Write(uint.MaxValue); // colour: white
                vertexWriter.Write((Half)v.Uv.X);
                vertexWriter.Write((Half)v.Uv.Y);
                vertexWriter.Write((Half)(-1f)); // second UV: what the game's own models carry when there is none
                vertexWriter.Write((Half)2f);
            }
        }

        var indexData = new MemoryStream();
        var indexWriter = new BinaryWriter(indexData);
        var startIndex = new uint[meshes.Length];
        foreach (var (mesh, m) in Numbered(meshes))
        {
            startIndex[m] = (uint)(indexData.Position / 2);
            foreach (var index in mesh.Indices)
                indexWriter.Write(index);
            while (indexData.Position % 16 != 0)
                indexWriter.Write((ushort)0);
        }

        var vertexBytes = vertexData.ToArray();
        var indexBytes = indexData.ToArray();

        // Strings: bones, then the material.
        var strings = new MemoryStream();
        var boneNameAt = new uint[BoneCount];
        for (var b = 0; b < BoneCount; b++)
        {
            boneNameAt[b] = (uint)strings.Position;
            strings.Write(Encoding.ASCII.GetBytes(Names[b] + "\0"));
        }

        var materialAt = (uint)strings.Position;
        strings.Write(Encoding.ASCII.GetBytes(material + "\0"));
        while (strings.Position % 4 != 0)
            strings.WriteByte(0);

        // The part the game keeps in memory, from the strings to the bounding boxes.
        var run = new MemoryStream();
        var w = new BinaryWriter(run);
        w.Write((ushort)(BoneCount + 1));
        w.Write((ushort)0);
        w.Write((uint)strings.Length);
        w.Write(strings.ToArray());

        var radius = MathF.Sqrt(3f) * Reach;
        w.Write(radius);
        w.Write((ushort)meshes.Length); // meshes
        w.Write((ushort)0); // attributes
        w.Write((ushort)meshes.Length); // submeshes, one a mesh
        w.Write((ushort)1); // materials
        w.Write((ushort)BoneCount);
        w.Write((ushort)meshes.Length); // bone tables, one a mesh
        w.Write((ushort)0); // shapes
        w.Write((ushort)0); // shape meshes
        w.Write((ushort)0); // shape values
        w.Write((byte)1); // levels of detail
        w.Write((byte)0x04); // flags as the game's monster bodies have them: casts shadows, no waving
        w.Write((ushort)0); // element ids
        w.Write((byte)0); // terrain shadow meshes
        w.Write((byte)0); // flags 2
        w.Write(0f); // clip-out distances
        w.Write(0f);
        w.Write((ushort)0);
        w.Write((ushort)0); // terrain shadow submeshes
        w.Write(0u); // flags 3, background materials, unknown
        w.Write((ushort)(meshes.Length * BonesPerMesh)); // bone table entries together
        w.Write((ushort)0);
        w.Write((ushort)0);
        w.Write(new byte[6]);

        // Levels of detail: the first one has everything, the other two nothing.
        var lodAt = run.Position;
        w.Write((ushort)0);
        w.Write((ushort)meshes.Length);
        w.Write(0f); // model and texture distances
        w.Write(0f);
        // Water, shadow, terrain shadow and fog meshes: none, placed after the meshes as the game's own files have them.
        w.Write((ushort)meshes.Length);
        w.Write((ushort)0);
        w.Write((ushort)meshes.Length);
        w.Write((ushort)0);
        w.Write((ushort)0);
        w.Write((ushort)0);
        w.Write((ushort)meshes.Length);
        w.Write((ushort)0);
        w.Write(0u); // edge geometry size
        w.Write(0u); // edge geometry offset, filled in below
        w.Write(0u); // polygon count
        w.Write(0u);
        w.Write((uint)vertexBytes.Length);
        w.Write((uint)indexBytes.Length);
        w.Write(0u); // vertex data offset, filled in below
        w.Write(0u); // index data offset, filled in below
        w.Write(new byte[2 * 60]);

        foreach (var (mesh, m) in Numbered(meshes))
        {
            w.Write((ushort)mesh.Vertices.Length);
            w.Write((ushort)0);
            w.Write((uint)mesh.Indices.Length);
            w.Write((ushort)0); // material
            w.Write((ushort)m); // its submesh
            w.Write((ushort)1);
            w.Write((ushort)m); // its bone table
            w.Write(startIndex[m]);
            w.Write(stream0[m]);
            w.Write(stream1[m]);
            w.Write(0u);
            w.Write((byte)Stride0);
            w.Write((byte)Stride1);
            w.Write((byte)0);
            w.Write((byte)2); // streams
        }

        foreach (var (mesh, m) in Numbered(meshes))
        {
            w.Write(startIndex[m]);
            w.Write((uint)mesh.Indices.Length);
            w.Write(0u); // attributes
            w.Write((ushort)(m * BonesPerMesh)); // where its entries start in the bone map below
            w.Write((ushort)BonesPerMesh);
        }

        w.Write(materialAt);
        foreach (var at in boneNameAt)
            w.Write(at);

        // Bone tables (version 6): a header each (where its list is, counted in 4 bytes from that header; how long), then the lists.
        for (var m = 0; m < meshes.Length; m++)
        {
            w.Write((ushort)(meshes.Length - m + m * BonesPerMesh / 2));
            w.Write((ushort)BonesPerMesh);
        }

        foreach (var mesh in meshes)
        {
            for (var k = 0; k < BonesPerMesh; k++)
                w.Write((ushort)(mesh.FirstBone + k));
        }

        // The submesh bone map: each submesh's own list, the same as its table.
        w.Write((uint)(meshes.Length * BonesPerMesh * 2));
        for (var m = 0; m < meshes.Length; m++)
        {
            for (var k = 0; k < BonesPerMesh; k++)
                w.Write((ushort)k);
        }

        // The bounding boxes start 16 bytes aligned within this part, as in the game's own files.
        var pad = (int)((16 - (run.Position + 1) % 16) % 16);
        w.Write((byte)pad);
        w.Write(new byte[pad]);

        WriteBox(w, new Vector3(-Reach), new Vector3(Reach));
        WriteBox(w, new Vector3(-Reach), new Vector3(Reach));
        WriteBox(w, Vector3.Zero, Vector3.Zero, 0f);
        WriteBox(w, Vector3.Zero, Vector3.Zero, 0f);
        var (low, high) = BoneBoxes(meshes);
        for (var b = 0; b < BoneCount; b++)
            WriteBox(w, low[b], high[b]);

        // Now the offsets that depend on the size of everything before the data.
        const int headerSize = 68, declarationSize = 136;
        var stackSize = meshes.Length * declarationSize;
        var runtimeSize = (int)run.Length;
        var vertexStart = (uint)(headerSize + stackSize + runtimeSize);
        var indexStart = vertexStart + (uint)vertexBytes.Length;
        var end = indexStart + (uint)indexBytes.Length;
        run.Position = lodAt + 4 + 8 + 16 + 4;
        w.Write(indexStart);
        run.Position = lodAt + 4 + 8 + 16 + 24;
        w.Write(vertexStart);
        w.Write(indexStart);

        var file = new MemoryStream((int)end);
        var f = new BinaryWriter(file);
        f.Write(Version);
        f.Write((uint)stackSize);
        f.Write((uint)runtimeSize);
        f.Write((ushort)meshes.Length); // vertex layouts, one a mesh
        f.Write((ushort)1); // materials
        f.Write(vertexStart);
        f.Write(end);
        f.Write(end);
        f.Write(indexStart);
        f.Write(end);
        f.Write(end);
        f.Write((uint)vertexBytes.Length);
        f.Write(0u);
        f.Write(0u);
        f.Write((uint)indexBytes.Length);
        f.Write(0u);
        f.Write(0u);
        f.Write((byte)1); // levels of detail
        f.Write((byte)1); // index buffer streaming, as the game's files have it
        f.Write((byte)0); // edge geometry
        f.Write((byte)0);

        for (var m = 0; m < meshes.Length; m++)
        {
            WriteElement(f, 0, 0, 14, 0); // position, four halves
            WriteElement(f, 0, 8, 5, 1); // blend weights, four bytes
            WriteElement(f, 0, 12, 5, 2); // blend indices, four bytes
            WriteElement(f, 1, 0, 14, 3); // normal, four halves
            WriteElement(f, 1, 8, 8, 6); // bitangent, four bytes read as -1 to 1
            WriteElement(f, 1, 12, 8, 7); // colour
            WriteElement(f, 1, 16, 14, 4); // UV, four halves
            WriteElement(f, 255, 0, 0, 0); // end of the list
            f.Write(new byte[(17 - 8) * 8]);
        }

        f.Write(run.GetBuffer(), 0, runtimeSize);
        f.Write(vertexBytes);
        f.Write(indexBytes);
        return file.ToArray();
    }

    private static string[] MakeNames()
    {
        var names = new string[BoneCount];
        for (var b = 0; b < BoneCount; b++)
            names[b] = $"j_cum_{b:D3}";
        return names;
    }

    private static IEnumerable<(Mesh Mesh, int Index)> Numbered(Mesh[] meshes)
    {
        for (var m = 0; m < meshes.Length; m++)
            yield return (meshes[m], m);
    }

    private static void WriteHalf4(BinaryWriter w, Vector3 v, float last)
    {
        w.Write((Half)v.X);
        w.Write((Half)v.Y);
        w.Write((Half)v.Z);
        w.Write((Half)last);
    }

    private static byte Unit(float v) => (byte)MathF.Round(Math.Clamp(v * 0.5f + 0.5f, 0f, 1f) * 255f);

    private static void WriteElement(BinaryWriter w, byte stream, byte offset, byte type, byte usage)
    {
        w.Write(stream);
        w.Write(offset);
        w.Write(type);
        w.Write(usage);
        w.Write((byte)0);
        w.Write((byte)0);
        w.Write((ushort)0);
    }

    private static void WriteBox(BinaryWriter w, Vector3 low, Vector3 high, float last = 1f)
    {
        w.Write(low.X);
        w.Write(low.Y);
        w.Write(low.Z);
        w.Write(last);
        w.Write(high.X);
        w.Write(high.Y);
        w.Write(high.Z);
        w.Write(last);
    }

    /// <summary> Each bone's box round its own vertices, in its own space (which at rest is the model's). </summary>
    public static (Vector3[] Low, Vector3[] High) BoneBoxes(Mesh[] meshes)
    {
        var low = new Vector3[BoneCount];
        var high = new Vector3[BoneCount];
        Array.Fill(low, new Vector3(float.MaxValue));
        Array.Fill(high, new Vector3(float.MinValue));
        foreach (var mesh in meshes)
        {
            foreach (var v in mesh.Vertices)
            {
                low[v.Bone] = Vector3.Min(low[v.Bone], v.At);
                high[v.Bone] = Vector3.Max(high[v.Bone], v.At);
            }
        }

        for (var b = 0; b < BoneCount; b++)
        {
            if (low[b].X > high[b].X)
                (low[b], high[b]) = (Vector3.Zero, Vector3.Zero);
        }

        return (low, high);
    }

    /// <summary> A number from 0 to 1 that depends only on the piece and what it is for, so every computer makes the same pieces. </summary>
    internal static float Hash(int piece, int salt)
    {
        var x = (uint)piece * 0x9E3779B1u ^ (uint)salt * 0x85EBCA77u;
        x ^= x >> 16;
        x *= 0x7FEB352Du;
        x ^= x >> 15;
        x *= 0x846CA68Bu;
        x ^= x >> 16;
        return (x >> 8) / 16777216f;
    }

    private sealed class Maker(int firstBone)
    {
        public readonly List<Vertex> Vertices = new();
        public readonly List<ushort> Indices = new();

        public int Add(Vector3 at, Vector3 normal, Vector2 uv, int bone, Vector3 uDirection)
        {
            normal = Vector3.Normalize(normal);
            Vertices.Add(new Vertex { At = at, Normal = normal, Bitangent = Bitangent(normal, uDirection), Uv = uv, Hand = 1f, Bone = bone });
            return Vertices.Count - 1;
        }

        public void Triangle(int a, int b, int c)
        {
            Indices.Add((ushort)a);
            Indices.Add((ushort)b);
            Indices.Add((ushort)c);
        }

        /// <summary> The mesh, every triangle turned to face where its normals point (counter-clockwise seen from the front, as in the game's own models). </summary>
        public Mesh Done()
        {
            for (var k = 0; k < Indices.Count; k += 3)
            {
                Vertex a = Vertices[Indices[k]], b = Vertices[Indices[k + 1]], c = Vertices[Indices[k + 2]];
                if (Vector3.Dot(Vector3.Cross(b.At - a.At, c.At - a.At), a.Normal + b.Normal + c.Normal) < 0f)
                    (Indices[k + 1], Indices[k + 2]) = (Indices[k + 2], Indices[k + 1]);
            }

            TangentFrames();
            return new Mesh { Vertices = Vertices.ToArray(), Indices = Indices.ToArray(), FirstBone = firstBone };
        }

        /// <summary>
        /// Each vertex's tangent frame from the texture's directions over the triangles round it, stored as the game's own
        /// models store theirs (see <see cref="Vertex"/>). Where the texture does not run (a cap's tip), the frame from
        /// <see cref="Add"/> stays.
        /// </summary>
        private void TangentFrames()
        {
            var alongU = new Vector3[Vertices.Count];
            var alongV = new Vector3[Vertices.Count];
            for (var k = 0; k < Indices.Count; k += 3)
            {
                int a = Indices[k], b = Indices[k + 1], c = Indices[k + 2];
                var (e1, e2) = (Vertices[b].At - Vertices[a].At, Vertices[c].At - Vertices[a].At);
                var (d1, d2) = (Vertices[b].Uv - Vertices[a].Uv, Vertices[c].Uv - Vertices[a].Uv);
                var det = d1.X * d2.Y - d2.X * d1.Y;
                if (MathF.Abs(det) < 1e-12f)
                    continue;

                var u = (e1 * d2.Y - e2 * d1.Y) / det;
                var v = (e2 * d1.X - e1 * d2.X) / det;
                if (u.LengthSquared() < 1e-20f || v.LengthSquared() < 1e-20f)
                    continue;

                (u, v) = (Vector3.Normalize(u), Vector3.Normalize(v));
                foreach (var i in (ReadOnlySpan<int>)[a, b, c])
                {
                    alongU[i] += u;
                    alongV[i] += v;
                }
            }

            for (var i = 0; i < Vertices.Count; i++)
            {
                var vertex = Vertices[i];
                var n = vertex.Normal;
                var u = alongU[i] - n * Vector3.Dot(n, alongU[i]);
                var v = alongV[i] - n * Vector3.Dot(n, alongV[i]);
                if (u.LengthSquared() < 1e-8f || v.LengthSquared() < 1e-8f)
                    continue; // no texture direction here: the frame from Add stays

                v = Vector3.Normalize(v);
                vertex.Bitangent = -v;
                vertex.Hand = Vector3.Dot(Vector3.Cross(n, u), v) > 0f ? -1f : 1f;
                Vertices[i] = vertex;
            }
        }
    }

    /// <summary> The bitangent the model stores: the normal crossed with the way the texture's u runs (any way square to the normal where u runs along it). </summary>
    private static Vector3 Bitangent(Vector3 normal, Vector3 uDirection)
    {
        var tangent = uDirection - normal * Vector3.Dot(normal, uDirection);
        if (tangent.LengthSquared() < 1e-6f)
            tangent = Vector3.Cross(normal, MathF.Abs(normal.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitZ);
        return Vector3.Normalize(Vector3.Cross(normal, Vector3.Normalize(tangent)));
    }

    /// <summary> Where a piece's texture starts, different for every piece so no two look the same. </summary>
    private static Vector2 UvShift(int bone) => new(Hash(bone, 1), Hash(bone, 2));

    /// <summary> An icosahedron split once: 42 points on the unit sphere and 80 triangles. </summary>
    private static (Vector3[] Points, int[] Triangles) Icosphere()
    {
        var g = (1f + MathF.Sqrt(5f)) / 2f;
        var points = new List<Vector3>
        {
            new(-1, g, 0), new(1, g, 0), new(-1, -g, 0), new(1, -g, 0),
            new(0, -1, g), new(0, 1, g), new(0, -1, -g), new(0, 1, -g),
            new(g, 0, -1), new(g, 0, 1), new(-g, 0, -1), new(-g, 0, 1),
        };
        for (var i = 0; i < points.Count; i++)
            points[i] = Vector3.Normalize(points[i]);

        int[] faces =
        [
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11,
            1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9,
            4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        ];

        var middles = new Dictionary<long, int>();
        int Middle(int a, int b)
        {
            var key = ((long)Math.Min(a, b) << 32) | (uint)Math.Max(a, b);
            if (middles.TryGetValue(key, out var found))
                return found;
            points.Add(Vector3.Normalize(points[a] + points[b]));
            middles[key] = points.Count - 1;
            return points.Count - 1;
        }

        var split = new List<int>(faces.Length * 4);
        for (var f = 0; f < faces.Length; f += 3)
        {
            int a = faces[f], b = faces[f + 1], c = faces[f + 2];
            int ab = Middle(a, b), bc = Middle(b, c), ca = Middle(c, a);
            split.AddRange([a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca]);
        }

        return (points.ToArray(), split.ToArray());
    }

    private static void AddDrop(Maker maker, int bone, (Vector3[] Points, int[] Triangles) sphere)
    {
        var first = maker.Vertices.Count;
        var shift = UvShift(bone);
        foreach (var p in sphere.Points)
            maker.Add(p * DropRadius, p, new Vector2(p.X * 0.5f, p.Y * 0.5f) + shift, bone, Vector3.UnitX);

        for (var t = 0; t < sphere.Triangles.Length; t += 3)
            maker.Triangle(first + sphere.Triangles[t], first + sphere.Triangles[t + 1], first + sphere.Triangles[t + 2]);
    }

    /// <summary> How far out a splat's rim reaches at an angle: 5 to 7 soft lobes on a slightly uneven round, different for every splat, within 15% of the radius. </summary>
    internal static float SplatRim(int bone, float angle)
    {
        var lobes = 5 + (int)(Hash(bone, 3) * 3f);
        var big = 0.05f + 0.02f * Hash(bone, 4);
        var uneven = 0.15f - big;
        return 1f + big * MathF.Cos(lobes * angle + Hash(bone, 5) * MathF.Tau) + uneven * MathF.Cos(2f * angle + Hash(bone, 6) * MathF.Tau);
    }

    /// <summary> A splat's top: rings at these parts of its radius, each of <see cref="SplatSides"/> points (enough for 7 lobes to stay round). </summary>
    private static readonly float[] SplatRings = [0.42f, 0.78f, 1f];

    private const int SplatSides = 24;

    /// <summary> A flat soft-edged lens lying on its underside (y = 0), top up along y. </summary>
    private static void AddSplat(Maker maker, int bone)
    {
        var shift = UvShift(bone);
        Vector2 Uv(Vector3 p) => new Vector2(p.X, -p.Z) / (2f * SplatRadius) + shift;

        // The top: a middle point and three rings; the rim comes down to the underside with a rounded edge.
        var top = maker.Vertices.Count;
        var middle = new Vector3(0f, SplatThickness, 0f);
        maker.Add(middle, Vector3.UnitY, Uv(middle), bone, Vector3.UnitX);
        foreach (var f in SplatRings)
        {
            var height = SplatThickness * MathF.Pow(1f - f * f, 0.6f);
            for (var s = 0; s < SplatSides; s++)
            {
                var angle = s * MathF.Tau / SplatSides;
                var r = SplatRadius * f * SplatRim(bone, angle);
                var p = new Vector3(r * MathF.Cos(angle), height, r * MathF.Sin(angle));
                maker.Add(p, Vector3.UnitY, Uv(p), bone, Vector3.UnitX);
            }
        }

        for (var s = 0; s < SplatSides; s++)
        {
            var next = (s + 1) % SplatSides;
            maker.Triangle(top, top + 1 + next, top + 1 + s);
            for (var ring = 0; ring + 1 < SplatRings.Length; ring++)
            {
                int inner = top + 1 + ring * SplatSides, outer = inner + SplatSides;
                maker.Triangle(inner + s, inner + next, outer + next);
                maker.Triangle(inner + s, outer + next, outer + s);
            }
        }

        SmoothNormals(maker, top, maker.Vertices.Count, maker.Indices.Count - SplatSides * (1 + 2 * (SplatRings.Length - 1)) * 3);

        // The flat underside, sharing the rim's places with its own normals.
        var under = maker.Vertices.Count;
        maker.Add(Vector3.Zero, -Vector3.UnitY, Uv(Vector3.Zero), bone, Vector3.UnitX);
        var rim = top + 1 + (SplatRings.Length - 1) * SplatSides;
        for (var s = 0; s < SplatSides; s++)
        {
            var p = maker.Vertices[rim + s].At;
            maker.Add(p, -Vector3.UnitY, Uv(p), bone, Vector3.UnitX);
        }

        for (var s = 0; s < SplatSides; s++)
            maker.Triangle(under, under + 1 + s, under + 1 + (s + 1) % SplatSides);
    }

    /// <summary> Normals of a top that faces up: the average of the triangles round each vertex, for vertices first..end used by the triangles from fromIndex on. </summary>
    private static void SmoothNormals(Maker maker, int first, int end, int fromIndex)
    {
        var sums = new Vector3[end - first];
        for (var k = fromIndex; k < maker.Indices.Count; k += 3)
        {
            int a = maker.Indices[k], b = maker.Indices[k + 1], c = maker.Indices[k + 2];
            var n = Vector3.Cross(maker.Vertices[b].At - maker.Vertices[a].At, maker.Vertices[c].At - maker.Vertices[a].At);
            if (n.Y < 0f)
                n = -n;
            sums[a - first] += n;
            sums[b - first] += n;
            sums[c - first] += n;
        }

        for (var v = first; v < end; v++)
        {
            var vertex = maker.Vertices[v];
            vertex.Normal = Vector3.Normalize(sums[v - first]);
            vertex.Bitangent = Bitangent(vertex.Normal, Vector3.UnitX);
            maker.Vertices[v] = vertex;
        }
    }

    /// <summary> One rope tube: 8 rings of 8 sides along z, each ring on its own bone, closed by a rounded cap at each end. </summary>
    private static void AddTube(Maker maker, int tube)
    {
        var first = RingBone(tube, 0);
        var shift = UvShift(first);
        var around = MathF.Tau * RingRadius;

        // Rings, with the seam's column twice so the texture wraps.
        var rings = maker.Vertices.Count;
        for (var k = 0; k < RingsPerTube; k++)
        {
            for (var s = 0; s <= RingSides; s++)
            {
                var (sin, cos) = MathF.SinCos(s % RingSides * MathF.Tau / RingSides); // the seam's two columns at the very same place
                var normal = new Vector3(cos, sin, 0f);
                var p = new Vector3(RingRadius * cos, RingRadius * sin, k * RingStep);
                maker.Add(p, normal, new Vector2((float)s / RingSides, k * RingStep / around) + shift, first + k, new Vector3(-sin, cos, 0f));
            }
        }

        const int row = RingSides + 1;
        for (var k = 0; k + 1 < RingsPerTube; k++)
        {
            for (var s = 0; s < RingSides; s++)
            {
                int a = rings + k * row + s, b = a + row;
                maker.Triangle(a, a + 1, b + 1);
                maker.Triangle(a, b + 1, b);
            }
        }

        AddCap(maker, rings, first, shift, around, -1f);
        AddCap(maker, rings + (RingsPerTube - 1) * row, first + RingsPerTube - 1, shift, around, 1f);
    }

    /// <summary> A rounded cap on an end ring, out along z by <paramref name="sign"/>: a smaller ring at 45 degrees, then a point. </summary>
    private static void AddCap(Maker maker, int ring, int bone, Vector2 shift, float around, float sign)
    {
        var z = RestCentre(bone).Z;
        var c = MathF.Sqrt(0.5f);
        var half = maker.Vertices.Count;
        for (var s = 0; s <= RingSides; s++)
        {
            var (sin, cos) = MathF.SinCos(s % RingSides * MathF.Tau / RingSides);
            var p = new Vector3(RingRadius * c * cos, RingRadius * c * sin, z + sign * RingRadius * c);
            maker.Add(p, new Vector3(c * cos, c * sin, sign * c), new Vector2((float)s / RingSides, p.Z / around) + shift, bone, new Vector3(-sin, cos, 0f));
        }

        var tipAt = new Vector3(0f, 0f, z + sign * RingRadius);
        var tip = maker.Add(tipAt, new Vector3(0f, 0f, sign), new Vector2(0.5f, tipAt.Z / around) + shift, bone, Vector3.UnitX);
        for (var s = 0; s < RingSides; s++)
        {
            int a = ring + s, h = half + s;
            maker.Triangle(a, a + 1, h + 1);
            maker.Triangle(a, h + 1, h);
            maker.Triangle(h, h + 1, tip);
        }
    }
}
