using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;

namespace Entwine.Cum;

/// <summary> Writes the stand-ins' files to a temporary folder: model, skeleton, textures, a material per colour and a normal map
/// per see-through step. A file is written again only when it is missing or its content changed. </summary>
internal sealed class CumFiles
{
    /// <summary> Raised whenever any of the files would come out different (a builder changed), so old files are never used. </summary>
    public const int AssetVersion = 2;

    /// <summary> The model's file name: the drawn model's file must end with it. </summary>
    public const string ModelName = CumAsset.M + CumAsset.B + "_entwine_cum.mdl";

    public const string SkeletonName = "skl_" + CumAsset.M + CumAsset.B + "_entwine_cum.sklb";

    public const string MaskName = "entwine_cum_m.tex", IdName = "entwine_cum_id.tex";

    /// <summary> The normal map of a see-through step. </summary>
    public static string NormalName(int step) => $"entwine_cum_n{step:D2}.tex";

    /// <summary> Where they go: Entwine's own folder in the system's temporary folder. </summary>
    public static string DefaultFolder => Path.Combine(Path.GetTempPath(), "Entwine", "cum", $"v{AssetVersion}");

    /// <summary> What one look's files came to. </summary>
    public sealed class Prepared
    {
        /// <summary> Game path to file, for Penumbra; empty when they could not be had. </summary>
        public readonly Dictionary<string, string> Files = new(StringComparer.Ordinal);

        /// <summary> Why not, in words for the log and Diagnostics; empty when all is well. </summary>
        public string Problem = string.Empty;

        /// <summary> How many of the files were written now (the rest were there). </summary>
        public int Written;

        public int Vertices;

        public bool Ready => Problem.Length == 0 && Files.Count > 0;
    }

    private readonly Func<string, byte[]?> readGame;
    private readonly object gate = new();
    private byte[]? template, modelBytes, skeletonBytes, maskBytes, idBytes;
    private int vertices;

    public CumFiles(string folder, Func<string, byte[]?> readGame)
    {
        Folder = folder;
        this.readGame = readGame;
    }

    public string Folder { get; }

    /// <summary> A colour as a look keeps it: 5 bits a channel, so near colours share one look. </summary>
    public static Vector3 Rounded(Vector3 colour) => new(Five(colour.X) / 31f, Five(colour.Y) / 31f, Five(colour.Z) / 31f);

    /// <summary> The rounded colour and the see-through step as one number: the same for those that share a look. </summary>
    public static int Packed(Vector3 colour, int step) => (step << 15) | (Five(colour.X) << 10) | (Five(colour.Y) << 5) | Five(colour.Z);

    private static int Five(float c) => (int)MathF.Round(Math.Clamp(float.IsFinite(c) ? c : 1f, 0f, 1f) * 31f);

    /// <summary> A look's name: rrggbb of its rounded colour, then its see-through step. </summary>
    public static string Key(Vector3 colour, int step)
    {
        var c = Rounded(colour);
        return $"{Byte(c.X):x2}{Byte(c.Y):x2}{Byte(c.Z):x2}-{step:D2}";
    }

    private static byte Byte(float c) => (byte)MathF.Round(c * 255f);

    /// <summary> The files for a colour and a see-through step, written where missing or different. Safe to call from any thread. </summary>
    public Prepared Prepare(Vector3 colour, int step)
    {
        var result = new Prepared();
        var rounded = Rounded(colour);
        lock (gate)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                var model = Path.Combine(Folder, ModelName);
                var skeleton = Path.Combine(Folder, SkeletonName);
                var normal = Path.Combine(Folder, NormalName(step));
                var mask = Path.Combine(Folder, MaskName);
                var id = Path.Combine(Folder, IdName);
                var material = Path.Combine(Folder, CumMaterial.FileName(rounded));

                if (vertices == 0)
                {
                    foreach (var mesh in CumModelWriter.Build())
                        vertices += mesh.Vertices.Length;
                }

                result.Vertices = vertices;
                modelBytes ??= CumModelWriter.Write(CumModelWriter.MaterialName(CumAsset.HostModel, CumAsset.HostBody));
                result.Written += Put(model, modelBytes);

                if (skeletonBytes == null && readGame(CumAsset.Skeleton) is { } host)
                    skeletonBytes = CumSkeleton.Build(host);
                if (skeletonBytes != null)
                    result.Written += Put(skeleton, skeletonBytes);
                else if (Missing(skeleton))
                {
                    result.Problem = $"the game's skeleton {CumAsset.Skeleton} could not be read";
                    return result;
                }

                maskBytes ??= CumTex.Mask();
                idBytes ??= CumTex.Id();
                result.Written += Put(normal, CumTex.Normal(step)) + Put(mask, maskBytes) + Put(id, idBytes);

                template ??= readGame(CumMaterial.TemplateMaterial);
                if (template != null)
                {
                    if (CumMaterial.Build(template, rounded, CumAsset.NormalTexture, CumAsset.MaskTexture, CumAsset.IdTexture, out var why) is not { } built)
                    {
                        result.Problem = $"no material: {why}";
                        return result;
                    }

                    result.Written += Put(material, built);
                }
                else if (Missing(material))
                {
                    result.Problem = $"the game's material {CumMaterial.TemplateMaterial} could not be read";
                    return result;
                }

                result.Files[CumAsset.Model] = model;
                result.Files[CumAsset.Skeleton] = skeleton;
                result.Files[CumAsset.Material] = material;
                result.Files[CumAsset.NormalTexture] = normal;
                result.Files[CumAsset.MaskTexture] = mask;
                result.Files[CumAsset.IdTexture] = id;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
            {
                result.Files.Clear();
                result.Problem = $"{e.GetType().Name}: {e.Message}";
            }
        }

        return result;
    }

    internal static bool Missing(string path)
    {
        var file = new FileInfo(path);
        return !file.Exists || file.Length == 0;
    }

    /// <summary> Writes a file whole or not at all, unless it holds these very bytes already: to a new name first, then moved into place. 1 when written. </summary>
    internal static int Put(string path, byte[] bytes)
    {
        var file = new FileInfo(path);
        if (file.Exists && file.Length == bytes.Length && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
            return 0;

        var part = $"{path}.{Environment.ProcessId}.part";
        File.WriteAllBytes(part, bytes);
        File.Move(part, path, true);
        return 1;
    }
}
