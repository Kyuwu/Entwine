using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using Entwine.Cum;

namespace Entwine.Companions;

/// <summary> Writes the files of the thing that circles the user to a temporary folder: the model, its paints and the skeleton that carries it.
/// They take the place of the same small game model cum is drawn with, on that one character alone. </summary>
internal sealed class OrbiterFiles : IDisposable
{
    /// <summary> Raised whenever any of the files would come out different, so a file the game may have open is never written over. </summary>
    public const int AssetVersion = 1;

    private const int PatchWide = 8, PatchHigh = 16;

    private readonly Func<string, byte[]?> readGame;
    private byte[]? template, skeletonBytes;

    /// <summary> One for all of the user's friends: two of the same model write the same files. </summary>
    private static readonly object Writing = new();

    /// <summary> Says to every game on this computer, by its name alone, that the user's own model of that id is in use here; gone by itself with the game it was made in. </summary>
    private Mutex? inUse;
    private bool disposed;

    public OrbiterFiles(string folder, Func<string, byte[]?> readGame)
    {
        Folder = folder;
        this.readGame = readGame;
    }

    public string Folder { get; }

    /// <summary> Where they go: Entwine's own folder in the system's temporary folder. </summary>
    public static string DefaultFolder => Path.Combine(Path.GetTempPath(), "Entwine", "orbiter", $"v{AssetVersion}");

    /// <summary> The model file's name: the drawn model's file must end with it. </summary>
    public static string ModelName(OrbiterModel model) => $"{CumAsset.M}{CumAsset.B}_entwine_{model.Id}.mdl";

    /// <summary> The files of a model, written where missing or different. Safe to call from any thread. </summary>
    public CumFiles.Prepared Prepare(OrbiterModel model)
    {
        var result = new CumFiles.Prepared();
        lock (Writing)
        {
            // Asked for right before Entwine unloaded: it would hold its model in use for as long as the game runs.
            if (disposed)
                return result;

            try
            {
                template ??= readGame(CumMaterial.TemplateMaterial);
                if (skeletonBytes == null && readGame(CumAsset.Skeleton) is { } host)
                    skeletonBytes = CumSkeleton.Build(host);
                if (skeletonBytes == null || template == null)
                {
                    result.Problem = $"the game's {(template == null ? CumMaterial.TemplateMaterial : CumAsset.Skeleton)} could not be read";
                    return result;
                }

                byte[]? material = null;
                if (model.Look == null)
                {
                    material = CumMaterial.Build(template, model.Paints, CumAsset.NormalTexture, CumAsset.MaskTexture, CumAsset.IdTexture, out var why);
                    if (material == null)
                    {
                        result.Problem = $"no material: {why}";
                        return result;
                    }
                }

                // Told before its files are looked at: another game may be clearing up right now.
                inUse?.Dispose();
                inUse = model.Made != null ? Told(model.Id) : null;
                var mesh = model.Build();
                result.Vertices = mesh.Vertices.Length;
                Directory.CreateDirectory(Folder);
                void Add(string gamePath, string name, byte[] bytes)
                {
                    var path = Path.Combine(Folder, name);
                    result.Written += CumFiles.Put(path, bytes);
                    result.Files[gamePath] = path;
                }

                Add(CumAsset.Model, ModelName(model), CumModelWriter.Write([mesh], CumModelWriter.MaterialName(CumAsset.HostModel, CumAsset.HostBody)));
                Add(CumAsset.Skeleton, $"skl_{CumAsset.M}{CumAsset.B}_entwine_orbiter.sklb", skeletonBytes);
                if (model.Look is { } look)
                {
                    // A model of the user's own wears its own look, read from where it lies. The paths are only for this one character, which nobody else is.
                    if (!File.Exists(look.Material))
                    {
                        result.Files.Clear();
                        result.Problem = "its material file is not there";
                        return result;
                    }

                    result.Files[CumAsset.Material] = look.Material;
                    foreach (var (gamePath, file) in look.Textures)
                    {
                        if (!File.Exists(file))
                        {
                            result.Files.Clear();
                            result.Problem = $"its texture {Path.GetFileName(file)} is not there";
                            return result;
                        }

                        result.Files[gamePath] = file;
                    }
                }
                else
                {
                    Add(CumAsset.Material, $"mt_{model.Id}.mtrl", material!);
                    Add(CumAsset.NormalTexture, "entwine_orbiter_n.tex", Normal());
                    Add(CumAsset.MaskTexture, "entwine_orbiter_m.tex", CumTex.Mask());
                    Add(CumAsset.IdTexture, "entwine_orbiter_id.tex", Id());
                }

                ClearUp(result.Files);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or InvalidOperationException)
            {
                result.Files.Clear();
                result.Problem = $"{e.GetType().Name}: {e.Message}";
            }
        }

        return result;
    }

    private static string InUse(string id) => $"Entwine.Orbiter.{id}";

    private static Mutex? Told(string id)
    {
        try
        {
            return new Mutex(false, InUse(id));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or WaitHandleCannotBeOpenedException)
        {
            // Another game shows the same model and is not to be asked, as one run by the administrator: then that one tells it.
            return null;
        }
    }

    /// <summary> The files this writes for a model of the user's own, by their whole name, and the id in it. </summary>
    private static readonly Regex OwnFile = new($@"^(?:{CumAsset.M}{CumAsset.B}_entwine_|mt_)({OwnModels.Id}-[0-9a-f]{{8}})\.(?:mdl|mtrl)\z", RegexOptions.CultureInvariant);

    /// <summary> Every save of an own model gives it a new id, and so files of a new name: those of before go, but for what this game (<paramref name="mine"/>) or another on this computer shows now. </summary>
    private void ClearUp(Dictionary<string, string> mine)
    {
        foreach (var path in Directory.GetFiles(Folder))
        {
            if (OwnFile.Match(Path.GetFileName(path)) is not { Success: true } named || mine.ContainsValue(path))
                continue;

            try
            {
                if (Mutex.TryOpenExisting(InUse(named.Groups[1].Value), out var shown))
                    shown.Dispose();
                else
                    File.Delete(path);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Open somewhere: the next time then.
            }
        }
    }

    public void Dispose()
    {
        lock (Writing)
        {
            inUse?.Dispose();
            (inUse, disposed) = (null, true);
        }
    }

    /// <summary> The normal map: flat, and solid everywhere. </summary>
    internal static byte[] Normal()
    {
        var pixels = new byte[4 * 4 * 4];
        for (var i = 0; i < 4 * 4; i++)
            CumTex.Put(pixels, i, 128, 128, 255, 255);
        return CumTex.Write(4, 4, pixels);
    }

    /// <summary> The id map: a patch for each paint, 8 across and 4 down, that points at the paint's row of the colour table.
    /// Red picks a pair of rows (17 steps each), green one of the two: 255 the first, 0 the second. </summary>
    internal static byte[] Id()
    {
        const int width = OrbiterShapes.Across * PatchWide, height = OrbiterShapes.Down * PatchHigh;
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var paint = y / PatchHigh * OrbiterShapes.Across + x / PatchWide;
                CumTex.Put(pixels, y * width + x, (byte)(17 * (paint / 2)), (byte)(paint % 2 == 0 ? 255 : 0), 0, 255);
            }
        }

        return CumTex.Write(width, height, pixels);
    }
}
