using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Entwine.Sound;

namespace Entwine.Anims;

/// <summary> What a fingerprint that a pair sent stands for in the user's own mods: a path, or one file with that path where a mod has several of them (<see cref="TileChoice.Exactly(string, string)"/>). </summary>
internal readonly record struct MarkedFile(string Path, string Mod, string File)
{
    public static Dictionary<ulong, MarkedFile> All(IEnumerable<(string Path, IReadOnlyList<(string Mod, string File)> Places)> files)
    {
        var marks = new Dictionary<ulong, MarkedFile>();
        foreach (var (path, places) in files)
        {
            marks.TryAdd(Pairing.CueName.MarkOf(path), new MarkedFile(path, string.Empty, string.Empty));
            if (places.Count > 1)
                foreach (var (mod, file) in places)
                    marks.TryAdd(Pairing.CueName.MarkOf(TileChoice.Exactly(path, file)), new MarkedFile(path, mod, file));
        }

        return marks;
    }
}

/// <summary> The sound files the animations in the mods ask for: first out of the mod itself, then out of any other, as many use the sounds of one mod together, and then the game's own.
/// Reads the mods and writes nothing. Everything is read aside; the game's thread only asks. </summary>
internal sealed class ModSounds(string mods, Func<string, byte[]?>? game)
{
    /// <summary> So much is kept for the next time, in bytes, the one asked for last longest. Larger files than this are left alone. </summary>
    private const long MostKept = 48L << 20, Largest = 80L << 20;

    private readonly object gate = new();
    private readonly LinkedList<(string Key, Task<ModSound?> Sound)> kept = new();
    private Task<Dictionary<string, List<(string Mod, string File)>>>? list;
    private Task<Dictionary<ulong, MarkedFile>>? marks;

    /// <summary> The mods changed: which file is whose is looked up anew the next time. </summary>
    public void Stale()
    {
        lock (gate)
            (list, marks) = (null, null);
    }

    /// <summary> The sound file that a pair named: the game's own by its path, and only that where <paramref name="mods"/> is false; one out of a mod by its fingerprint, when it is in one here as well. </summary>
    public Task<ModSound?> Named(string mod, Pairing.CueName name, bool mods)
    {
        if (name.OfGame)
            return mods ? Get(mod, name.Path) : OfGame(name.Path);
        if (!mods)
            return Task.FromResult<ModSound?>(null);

        Task<Dictionary<ulong, MarkedFile>> known;
        lock (gate)
        {
            var files = list ??= Task.Run(List);
            known = marks ??= Task.Run(async () => MarkedFile.All((await files).Select(f => (f.Key, (IReadOnlyList<(string, string)>)f.Value))));
        }

        return Task.Run(async () => (await known).TryGetValue(name.Mark, out var one) ? await (one.File.Length > 0 ? Of(one.Mod, one.File) : Get(mod, one.Path)) : null);
    }

    /// <summary> This very file of a mod. </summary>
    public Task<ModSound?> Of(string mod, string file) => Kept($"file|{mod}|{file}", () => Task.Run(() => Safe(() => Bytes(mod, file) is { } bytes ? ModSound.Read(bytes, []) : null)));

    /// <summary> The game's own file with this path, whatever a mod has in its place. </summary>
    public Task<ModSound?> OfGame(string path)
        => Kept($"game only|{path}", () => Task.Run(() => game?.Invoke(path) is { } bytes ? Safe(() => ModSound.Read(bytes, [])) : null));

    /// <summary> How much the sounds of one movement that a pair sent may take together, in bytes, before no more of them are read; and how many of what pairs sent are read at once. </summary>
    private const long MostSent = 96L << 20;
    private readonly System.Threading.SemaphoreSlim lanes = new(2);

    /// <summary> The sounds one movement of a pair names, each to be read once and only when it is to be heard: a pair may name anything, as often as they like, and as long as there is. </summary>
    public Func<Pairing.CueName, Lazy<Task<ModSound?>>> Sent(string mod, bool mods)
    {
        var (all, bytes) = (new Dictionary<Pairing.CueName, Lazy<Task<ModSound?>>>(), 0L);
        return name =>
        {
            if (!all.TryGetValue(name, out var one))
                all[name] = one = new Lazy<Task<ModSound?>>(() => Task.Run(() => ReadSent(name)));
            return one;
        };

        async Task<ModSound?> ReadSent(Pairing.CueName name)
        {
            await lanes.WaitAsync();
            try
            {
                if (System.Threading.Interlocked.Read(ref bytes) > MostSent)
                    return null;
                var sound = await Named(mod, name, mods);
                System.Threading.Interlocked.Add(ref bytes, sound?.Bytes ?? 0);
                return sound;
            }
            finally
            {
                lanes.Release();
            }
        }
    }

    private static ModSound? Safe(Func<ModSound?> read)
    {
        try
        {
            return read();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or IndexOutOfRangeException or OutOfMemoryException)
        {
            return null;
        }
    }

    /// <summary> The sound file with this game path, for an animation of this mod's folder. </summary>
    public Task<ModSound?> Get(string mod, string path) => Kept($"{mod}|{path}", () =>
    {
        var files = list ??= Task.Run(List);
        return Task.Run(async () => Read(await files, mod, path));
    });

    /// <summary> What was read before, or else is read now. With the gate held it is begun, never waited for. </summary>
    private Task<ModSound?> Kept(string key, Func<Task<ModSound?>> read)
    {
        lock (gate)
        {
            for (var node = kept.First; node != null; node = node.Next)
            {
                if (node.Value.Key != key)
                    continue;
                kept.Remove(node);
                kept.AddFirst(node);
                return node.Value.Sound;
            }

            var sound = read();
            kept.AddFirst((key, sound));

            // How large it is is only known once it is read. Whoever plays one has it themself, so none is taken from anybody.
            sound.ContinueWith(_ => Trim(), TaskScheduler.Default);
            return sound;
        }
    }

    private void Trim()
    {
        lock (gate)
        {
            var bytes = 0L;
            for (var node = kept.First; node != null;)
            {
                var after = node.Next;
                bytes += node.Value.Sound is { IsCompletedSuccessfully: true, Result: { } had } ? had.Bytes : 0;
                if (bytes > MostKept)
                    kept.Remove(node);
                node = after;
            }
        }
    }

    private Dictionary<string, List<(string Mod, string File)>> List()
    {
        var all = new Dictionary<string, List<(string, string)>>(StringComparer.Ordinal);
        foreach (var mod in ModFiles.ReadAll(mods, ".scd"))
        {
            foreach (var option in mod.Groups.SelectMany(g => g.Options.Concat(g.Containers)).Prepend(mod.Default))
            {
                foreach (var (path, file) in option.Files)
                {
                    if (!path.EndsWith(".scd", StringComparison.OrdinalIgnoreCase))
                        continue;
                    var game = path.Replace('\\', '/').ToLowerInvariant();
                    if (!all.TryGetValue(game, out var places))
                        all[game] = places = [];
                    if (places.Count < 64)
                        places.Add((mod.Folder, file));
                }
            }
        }

        return all;
    }

    private ModSound? Read(Dictionary<string, List<(string Mod, string File)>> files, string mod, string path)
    {
        try
        {
            var bytes = files.TryGetValue(path, out var places)
                ? places.OrderBy(p => string.Equals(p.Mod, mod, StringComparison.OrdinalIgnoreCase) ? 0 : 1).Select(p => Bytes(p.Mod, p.File)).FirstOrDefault(b => b != null)
                : null;
            return (bytes ?? game?.Invoke(path)) is { } found ? ModSound.Read(found, []) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or IndexOutOfRangeException or OutOfMemoryException)
        {
            return null;
        }
    }

    /// <summary> A file of a mod, never one outside of its own folder. </summary>
    private byte[]? Bytes(string mod, string file)
    {
        var folder = Path.GetFullPath(Path.Combine(mods, mod)) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(folder, file));
        return full.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && new FileInfo(full) is { Exists: true, Length: < Largest } ? File.ReadAllBytes(full) : null;
    }
}
