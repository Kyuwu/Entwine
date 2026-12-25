using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using Entwine.Anims;

namespace Entwine.Tests;

/// <summary> The bones of the game's bodies, from the game and from the skeleton mods on this computer. Read only, for the checks and pictures of animations. </summary>
internal static class AnimsBodies
{
    private const string Mods = "E:/DAWNTRAILMODS";

    private static readonly ConcurrentDictionary<int, ClipBody?> Bodies = new();

    /// <summary> The game's own skeleton of a body, by its model. </summary>
    public static ClipBody? Body(int model)
    {
        lock (Bodies)
            return Bodies.GetOrAdd(model, m => GameInstall.Read($"chara/human/c{m:D4}/skeleton/base/b0001/skl_c{m:D4}b0001.sklb") is { } bytes ? ClipBody.Read(bytes) : null);
    }

    private static Dictionary<int, ClipBody>? dressed;

    /// <summary> A body as somebody with a skeleton mod has it: of all the skeletons for it in the mods the one with the most bones, else the game's own. </summary>
    public static ClipBody? Dressed(int model)
    {
        lock (Bodies)
        {
            if (dressed == null)
            {
                dressed = new Dictionary<int, ClipBody>();
                foreach (var path in Directory.EnumerateFiles(Mods, "skl_c????b0001.sklb", SearchOption.AllDirectories))
                {
                    try
                    {
                        var body = ClipBody.Read(File.ReadAllBytes(path));
                        if (body.IndexOf("j_kosi") == 3 && (!dressed.TryGetValue(body.Model, out var known) || body.Names.Length > known.Names.Length))
                            dressed[body.Model] = body;
                    }
                    catch (InvalidDataException)
                    {
                        // A skeleton of an older game.
                    }
                }
            }
        }

        return dressed.GetValueOrDefault(model) ?? Body(model);
    }
}
