using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.Json;

namespace Entwine.Sound;

/// <summary> One sound of the pack. </summary>
internal sealed class PackClip
{
    public string File { get; set; } = string.Empty;
    public float Seconds { get; set; }

    /// <summary> Who made it. </summary>
    public string By { get; set; } = string.Empty;
}

/// <summary> The sounds of one category, such as wet hits: one of them plays each time. </summary>
internal sealed class PackPool
{
    public string Id { get; set; } = string.Empty;
    public string Group { get; set; } = string.Empty;
    public List<PackClip> Clips { get; set; } = [];
}

/// <summary> Someone whose sounds are in the pack, and what they ask for their use. </summary>
internal sealed class PackCredit
{
    public string Name { get; set; } = string.Empty;
    public string Link { get; set; } = string.Empty;
    public string Terms { get; set; } = string.Empty;
    public List<string> Groups { get; set; } = [];
}

/// <summary> The list that comes with the pack. </summary>
internal sealed class PackList
{
    public int Version { get; set; }
    public int Rate { get; set; }
    public List<PackPool> Pools { get; set; } = [];
    public List<PackCredit> Credits { get; set; } = [];
}

/// <summary> The sounds Entwine brings along: short Ogg files inside the plugin, sorted into categories by a list (made by tools/soundpack). </summary>
internal static class SoundPack
{
    /// <summary> What every file of the pack is called inside the plugin, before its own name. </summary>
    public const string Prefix = "Entwine.SoundPack.";

    public const string ListName = "pack.json";

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary> The pack's list; null when the plugin has no pack, or its list cannot be read. </summary>
    public static PackList? ReadList(Assembly from)
    {
        try
        {
            var bytes = Bytes(from, ListName);
            if (bytes == null)
                return null;

            var list = JsonSerializer.Deserialize<PackList>(bytes, Options);
            if (list == null)
                return null;

            list.Pools ??= [];
            list.Credits ??= [];
            list.Pools.RemoveAll(pool => pool == null || string.IsNullOrWhiteSpace(pool.Id));
            foreach (var pool in list.Pools)
            {
                pool.Clips ??= [];
                pool.Clips.RemoveAll(clip => clip == null || string.IsNullOrWhiteSpace(clip.File));
            }

            return list;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary> One file of the pack as it is inside the plugin; null when it is not there. </summary>
    public static byte[]? Bytes(Assembly from, string file)
    {
        using var stream = from.GetManifestResourceStream(Prefix + file);
        if (stream == null)
            return null;

        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    /// <summary> Every category with its sounds ready for the mixer, one channel at the given rate, or only those that are wanted; a sound that cannot be read is left out and said. </summary>
    public static Dictionary<string, float[][]> Load(Assembly from, int rate, List<string> said, Func<string, bool>? wanted = null)
    {
        var pools = new Dictionary<string, float[][]>(StringComparer.Ordinal);
        var list = ReadList(from);
        if (list == null)
        {
            said.Add("the plugin has no sound pack");
            return pools;
        }

        foreach (var pool in list.Pools)
        {
            if (wanted?.Invoke(pool.Id) == false)
                continue;

            var clips = new List<float[]>(pool.Clips.Count);
            foreach (var clip in pool.Clips)
            {
                try
                {
                    var bytes = Bytes(from, clip.File);
                    var read = bytes == null ? null : ScdReader.OggVorbis(bytes, SoundFiles.MostSeconds);
                    var ready = read == null ? [] : read.Channels == 1 && read.Rate == rate ? read.Samples : OneChannel(ScdReader.ToStereo(read, rate));
                    if (pool.Id == SoundRecipes.Enter)
                        ready = FromItsStart(ready, rate);
                    if (ready.Length > 0)
                        clips.Add(ready);
                    else
                        said.Add($"{clip.File} could not be read");
                }
                catch (Exception e)
                {
                    said.Add($"{clip.File} could not be read ({e.GetType().Name})");
                }
            }

            if (clips.Count > 0)
                pools[pool.Id] = clips.ToArray();
        }

        return pools;
    }

    /// <summary> Without the quiet a recording begins with: going in is heard as it goes in, not half a stroke later. </summary>
    private static float[] FromItsStart(float[] samples, int rate)
    {
        var step = Math.Max(rate / 100, 1);
        var levels = new float[samples.Length / step];
        for (var i = 0; i < levels.Length; i++)
        {
            for (var k = i * step; k < (i + 1) * step; k++)
                levels[i] = MathF.Max(levels[i], MathF.Abs(samples[k]));
        }

        var most = 0f;
        foreach (var level in levels)
            most = MathF.Max(most, level);
        var first = Math.Max(Array.FindIndex(levels, level => level >= 0.25f * most) - 1, 0) * step;
        var made = samples[first..];
        for (var i = 0; i < Math.Min(step / 2, made.Length); i++)
            made[i] *= i / (step / 2f);
        return made;
    }

    private static float[] OneChannel(float[] stereo)
    {
        var one = new float[stereo.Length / 2];
        for (var i = 0; i < one.Length; i++)
            one[i] = 0.5f * (stereo[i * 2] + stereo[i * 2 + 1]);
        return one;
    }
}
