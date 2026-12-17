using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using Entwine.Cum;
using Entwine.Tests;

namespace Entwine.Preview;

/// <summary>
/// "cum-assets": writes the cum's files as the plugin makes them (model, material, textures) into a folder, and an .obj
/// of all 256 pieces in a test pose for a look in Blender: a grid of drops, a ring of splats on the floor, 16 ropes.
/// </summary>
internal static class CumAssets
{
    /// <summary> A cream white, as the colour picker shows it. </summary>
    private static readonly Vector3 Colour = new(0.93f, 0.93f, 0.9f);

    public static int Run(string folder, string? host)
    {
        Directory.CreateDirectory(folder);
        var (monster, body) = (CumAsset.HostModel, CumAsset.HostBody);
        if (host is { Length: 10 } && host[0] == 'm' && host[5] == 'b'
            && int.TryParse(host.AsSpan(1, 4), out var m) && int.TryParse(host.AsSpan(6, 4), out var b))
            (monster, body) = (m, b);
        else if (host != null)
            Console.WriteLine($"\"{host}\" is not a monster and body like {CumAsset.M}{CumAsset.B}: the files name the stand-ins' host, {CumAsset.M}{CumAsset.B}.");

        var meshes = CumModelWriter.Build();
        var model = CumModelWriter.Write(meshes, CumModelWriter.MaterialName(monster, body));
        File.WriteAllBytes(Path.Combine(folder, "cum.mdl"), model);
        File.WriteAllBytes(Path.Combine(folder, "entwine_cum_n.tex"), CumTex.Normal());
        File.WriteAllBytes(Path.Combine(folder, "entwine_cum_m.tex"), CumTex.Mask());
        File.WriteAllBytes(Path.Combine(folder, "entwine_cum_id.tex"), CumTex.Id());
        Console.WriteLine($"cum.mdl: {meshes.Sum(x => x.Vertices.Length)} vertices, {meshes.Sum(x => x.Indices.Length) / 3} triangles, {CumModelWriter.BoneCount} bones, {model.Length} bytes");

        if (GameInstall.Read(CumMaterial.TemplateMaterial) is not { } template)
        {
            Console.WriteLine("The game is not on this computer: no material written.");
        }
        else
        {
            var paths = CumMaterial.TexturePaths(monster, body);
            if (CumMaterial.Build(template, Colour, paths.Normal, paths.Mask, paths.Id, out var why) is { } material)
            {
                File.WriteAllBytes(Path.Combine(folder, CumMaterial.FileName(Colour)), material);
                Console.WriteLine($"{CumMaterial.FileName(Colour)}: from {CumMaterial.TemplateMaterial}");
            }
            else
            {
                Console.WriteLine($"No material: {why}");
            }
        }

        File.WriteAllText(Path.Combine(folder, "cum.obj"), Obj(meshes));
        Console.WriteLine($"cum.obj: the pieces in a test pose. Files in {folder}");
        return 0;
    }

    /// <summary> Where the test pose puts a bone: its piece's middle, turn and size. </summary>
    private static (Vector3 At, Quaternion Turn, Vector3 Scale) Pose(int bone)
    {
        float H(int salt) => CumModelWriter.Hash(bone, 100 + salt);
        if (bone < CumModelWriter.FirstSplat)
        {
            // Drops: an 8 by 8 wall in front, some stretched as if flying.
            var i = bone - CumModelWriter.FirstDrop;
            var at = new Vector3((i % 8 - 3.5f) * 0.05f, 1.0f + (i / 8 - 3.5f) * 0.05f, 0.25f);
            var size = 0.6f + 1.4f * H(0);
            var turn = Quaternion.CreateFromYawPitchRoll(H(1) * 6.3f, H(2) * 6.3f, 0f);
            return (at, turn, new Vector3(size, size * (1f + 0.8f * H(3)), size));
        }

        if (bone < CumModelWriter.FirstRing)
        {
            // Splats: two rings on the floor, flattened and turned every which way.
            var i = bone - CumModelWriter.FirstSplat;
            var angle = i * MathF.Tau / 64f;
            var reach = 0.22f + 0.16f * (i % 2) + 0.03f * H(0);
            var size = 1.2f + 1.3f * H(1);
            return (new Vector3(MathF.Cos(angle) * reach, 0f, MathF.Sin(angle) * reach), Quaternion.CreateFromAxisAngle(Vector3.UnitY, H(2) * MathF.Tau), new Vector3(size, 0.6f + 0.8f * H(3), size));
        }

        // Ropes: 16 S-shaped ropes side by side, thick at the start and thinner at the end.
        var tube = (bone - CumModelWriter.FirstRing) / CumModelWriter.RingsPerTube;
        var ring = (bone - CumModelWriter.FirstRing) % CumModelWriter.RingsPerTube;
        Vector3 Curve(float u) => new(
            (tube - 7.5f) * 0.045f + 0.03f * MathF.Sin(u * MathF.PI * 2f + tube),
            0.45f + 0.35f * u,
            -0.2f + 0.06f * MathF.Sin(u * MathF.PI * 1.5f + tube * 0.7f));
        var along = (float)ring / (CumModelWriter.RingsPerTube - 1);
        var direction = Vector3.Normalize(Curve(along + 0.01f) - Curve(along - 0.01f));
        var thick = 1.8f - 0.9f * along;
        return (Curve(along), Turn(Vector3.UnitZ, direction), new Vector3(thick));
    }

    /// <summary> The shortest turn that takes <paramref name="from"/> to <paramref name="to"/> (both whole). </summary>
    private static Quaternion Turn(Vector3 from, Vector3 to)
    {
        var dot = Vector3.Dot(from, to);
        if (dot < -0.9999f)
            return Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI);
        var axis = Vector3.Cross(from, to);
        return Quaternion.Normalize(new Quaternion(axis, 1f + dot));
    }

    private static string Obj(CumModelWriter.Mesh[] meshes)
    {
        var text = new StringBuilder();
        var c = CultureInfo.InvariantCulture;
        text.AppendLine("# Entwine cum pieces in a test pose: each vertex moved by its bone as the game skins it");
        string[] names = ["drops", "splats", "ropes_a", "ropes_b"];
        var first = 1;
        for (var m = 0; m < meshes.Length; m++)
        {
            text.Append(c, $"o {names[m]}\n");
            foreach (var v in meshes[m].Vertices)
            {
                var (at, turn, scale) = Pose(v.Bone);
                var p = CumModelWriter.BoneOffset(v.Bone, at, turn, scale) + Vector3.Transform(v.At * scale, turn);
                var n = Vector3.Normalize(Vector3.Transform(v.Normal / scale, turn));
                text.Append(c, $"v {p.X:F6} {p.Y:F6} {p.Z:F6}\nvn {n.X:F4} {n.Y:F4} {n.Z:F4}\nvt {v.Uv.X:F4} {v.Uv.Y:F4}\n");
            }

            for (var k = 0; k < meshes[m].Indices.Length; k += 3)
            {
                int a = first + meshes[m].Indices[k], b = first + meshes[m].Indices[k + 1], d = first + meshes[m].Indices[k + 2];
                text.Append(c, $"f {a}/{a}/{a} {b}/{b}/{b} {d}/{d}/{d}\n");
            }

            first += meshes[m].Vertices.Length;
        }

        return text.ToString();
    }
}
