using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace Entwine.Anims;

/// <summary> One effect, ready to be shown: a part of it for each attach point it goes to, and its sounds. <see cref="OfMod"/>: it is not the game's own. </summary>
internal sealed record ModEffect(IReadOnlyList<EffectPart> Parts, IReadOnlyList<(float At, string Path, int Index)> Sounds, bool OfMod)
{
    /// <summary> <see cref="EffectFile.Ends"/>. </summary>
    public float Ends { get; init; }
}

/// <summary> What goes to one attach point: the game path to ask for, which is Entwine's own; which files on this computer are behind that path and the others it needs; and how long it lasts. </summary>
internal sealed record EffectPart(string Path, IReadOnlyDictionary<string, string> Files, int Point, float Seconds);

/// <summary> The effect files an animation asks for: from its own mod, then any other, then the game. Mods are only read: a copy goes into Entwine's own folder,
/// under a path that begins with "begins" (as long as <see cref="Own"/>), so nothing is replaced for anybody. </summary>
internal sealed class ModEffects(string mods, string folder, Func<string, byte[]?>? game, string begins = ModEffects.Own)
{
    /// <summary> The paths of Entwine's own effects and pictures begin with this; those of the user's keys with the other, so that neither takes the place of an animation's. </summary>
    public const string Own = "vfx/ew/", OfKeys = "vfx/ek/";
    private const int MostKept = 64;

    private sealed record Place(string Mod, string File, HashSet<string>? Beside);

    private readonly object gate = new(), writes = new();
    private readonly LinkedList<(string Key, Task<ModEffect?> Effect)> kept = new();
    private Task<Dictionary<string, List<Place>>>? list;
    private Task<Dictionary<ulong, MarkedFile>>? marks;

    /// <summary> The mods changed: which file is whose is looked up anew the next time. </summary>
    public void Stale()
    {
        lock (gate)
        {
            (list, marks) = (null, null);
            kept.Clear();
        }
    }

    /// <summary> The effect with this game path, for an animation file. "choice" is what is picked in that mod,
    /// and "exactly" the very file that is meant, empty for any. </summary>
    public Task<ModEffect?> Get(string mod, string file, string path, TileChoice? choice = null, string exactly = "")
    {
        // Another picture in it is another effect.
        var key = $"{mod}|{file}|{path}|{exactly}|{choice?.Print}";
        lock (gate)
        {
            for (var node = kept.First; node != null; node = node.Next)
            {
                if (node.Value.Key != key)
                    continue;
                kept.Remove(node);
                kept.AddFirst(node);
                return node.Value.Effect;
            }

            var files = list ??= Task.Run(List);
            var effect = Task.Run(async () => Read(await files, mod, file, path, one => one == path && exactly.Length > 0 ? exactly : choice?.Of(one) is (CueFrom.File, var picked) ? picked : null, choice?.Of(path).From == CueFrom.Off));
            kept.AddFirst((key, effect));
            if (kept.Count > MostKept)
                kept.RemoveLast();
            return effect;
        }
    }

    /// <summary> The effect that a pair named: the game's own by its path, and only that where <paramref name="mods"/> is false; one out of a mod by its fingerprint, when it is in one here as well. </summary>
    public Task<ModEffect?> Named(string mod, string file, Pairing.CueName name, bool mods)
    {
        if (name.OfGame)
            return mods ? Get(mod, file, name.Path) : Task.Run(() => Read(new Dictionary<string, List<Place>>(), mod, file, name.Path, _ => null));
        if (!mods)
            return Task.FromResult<ModEffect?>(null);

        Task<Dictionary<ulong, MarkedFile>> known;
        lock (gate)
        {
            var files = list ??= Task.Run(List);
            known = marks ??= Task.Run(async () => MarkedFile.All((await files).Select(f => (f.Key, (IReadOnlyList<(string, string)>)[.. f.Value.Select(p => (p.Mod, p.File))]))));
        }

        return Task.Run(async () => (await known).TryGetValue(name.Mark, out var one) ? await Get(one.File.Length > 0 ? one.Mod : mod, one.File.Length > 0 ? string.Empty : file, one.Path, exactly: one.File) : null);
    }

    /// <summary> An effect of one mod alone, whole in one part, for the game to put on somebody. Opens files, so it is for a worker; null where it is gone or cannot be shown. </summary>
    public ModEffect? Alone(ModFiles mod, string path)
    {
        var files = new Dictionary<string, List<Place>>(StringComparer.Ordinal);
        Add(files, mod);
        return files.ContainsKey(path) ? Read(files, mod.Folder, string.Empty, path, static _ => null, whole: true) : null;
    }

    private static bool Counts(string path) => path.EndsWith(".avfx", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".atex", StringComparison.OrdinalIgnoreCase);

    private Dictionary<string, List<Place>> List()
    {
        var all = new Dictionary<string, List<Place>>(StringComparer.Ordinal);
        // Which mods have effects is found out quickly; of those everything is read, for the pictures and the animations beside them.
        foreach (var mod in ModFiles.ReadAll(mods, ".avfx").AsParallel().AsOrdered().WithDegreeOfParallelism(3).Select(m => ModFiles.Read(Path.Combine(mods, m.Folder)) ?? m))
            Add(all, mod);

        return all;
    }

    private static void Add(Dictionary<string, List<Place>> all, ModFiles mod)
    {
        foreach (var option in mod.Every())
        {
            HashSet<string>? beside = null;
            foreach (var (path, file) in option.Files)
            {
                if (!Counts(path))
                    continue;
                beside ??= option.Files.Where(f => f.Value.EndsWith(".pap", StringComparison.OrdinalIgnoreCase)).Select(f => Plain(f.Value)).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var asked = path.Replace('\\', '/').ToLowerInvariant();
                if (!all.TryGetValue(asked, out var places))
                    all[asked] = places = [];
                if (places.Count < 64)
                    places.Add(new Place(mod.Folder, file, beside));
            }
        }
    }

    private static string Plain(string file) => file.Replace('/', '\\').TrimStart('\\');

    /// <summary> Where a file lies on this computer: first from the very option the animation is from, then from its mod, then from any. </summary>
    /// <param name="picked"> The file of the mod that is picked for a path, null where nothing is said of it. </param>
    private string? Find(Dictionary<string, List<Place>> files, string mod, string animation, string path, Func<string, string?> picked)
        => picked(path) is { } one && Lies(mod, one) is { } there ? there : !files.TryGetValue(path, out var places) ? null
            : places.OrderBy(p => !string.Equals(p.Mod, mod, StringComparison.OrdinalIgnoreCase) ? 2 : p.Beside?.Contains(Plain(animation)) == true ? 0 : 1).Select(p => Lies(p.Mod, p.File)).FirstOrDefault(f => f != null);

    /// <summary> A file of a mod, never one outside of its own folder. </summary>
    private string? Lies(string mod, string file)
    {
        var root = Path.GetFullPath(Path.Combine(mods, mod)) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(root, file));
        return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) && new FileInfo(full) is { Exists: true, Length: > 0 and < EffectFile.Largest } ? full : null;
    }

    private ModEffect? Read(Dictionary<string, List<Place>> files, string mod, string animation, string path, Func<string, string?> picked, bool off = false, bool whole = false)
    {
        try
        {
            var from = off ? null : Find(files, mod, animation, path, picked);
            if ((from != null ? File.ReadAllBytes(from) : game?.Invoke(path)) is not { } bytes)
                return null;

            var effect = EffectFile.Read(bytes);
            var (names, needs) = (new Dictionary<string, string>(StringComparer.Ordinal), new Dictionary<string, string>(StringComparer.Ordinal));
            foreach (var (name, _, room) in effect.Names)
            {
                if (names.ContainsKey(name))
                    continue;

                // A sound is played by Entwine itself; the name is left as the game's own, or shown to be nobody's.
                if (Find(files, mod, animation, name, picked) is { } lies && !name.EndsWith(".scd", StringComparison.Ordinal))
                {
                    // A name too short to take the place of stays, unless it is one of the game's: that would then be another for everybody.
                    var own = OwnPath(lies, Path.GetExtension(name), room) ?? (game?.Invoke(name) == null ? name : null);
                    if (own == null || needs.TryGetValue(own, out var other) && other != lies)
                        return null;
                    (names[name], needs[own]) = (own, lies);
                }
                else if (!name.EndsWith(".scd", StringComparison.Ordinal) && game?.Invoke(name) == null)
                {
                    // The game is never sent for a picture that is nowhere.
                    return null;
                }
                else if (name.EndsWith(".scd", StringComparison.Ordinal) && game?.Invoke(name) == null)
                {
                    names[name] = new string('\0', room);
                }
            }

            var parts = new List<EffectPart>();
            foreach (var point in whole ? [-1] : effect.Points)
            {
                var copy = whole ? effect.Copy(names) : effect.Copy(point, names);
                var name = Hash(copy)[..24];
                var file = Path.Combine(folder, name + ".avfx");
                lock (writes)
                {
                    Directory.CreateDirectory(folder);
                    if (new FileInfo(file) is not { Exists: true } there || there.Length != copy.Length)
                        File.WriteAllBytes(file, copy);
                }

                parts.Add(new EffectPart($"{begins}{name}.avfx", new Dictionary<string, string>(needs, StringComparer.Ordinal) { [$"{begins}{name}.avfx"] = file }, point, effect.SecondsAt(point)));
            }

            return parts.Count == 0 ? null : new ModEffect(parts, effect.Sounds.Take(8).ToArray(), from != null || needs.Count > 0) { Ends = effect.Ends };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or IndexOutOfRangeException or OutOfMemoryException)
        {
            return null;
        }
    }

    /// <summary> A path of Entwine's own for a file, just as long as the one it takes the place of; null where that is too short for it. </summary>
    private string? OwnPath(string file, string ending, int length)
    {
        var room = length - begins.Length - ending.Length;
        return room < 5 ? null : begins + Hash(Encoding.UTF8.GetBytes(file.ToLowerInvariant())).PadRight(room, '0')[..room] + ending;
    }

    /// <summary> Fifty-two letters and digits. </summary>
    private static string Hash(byte[] of)
    {
        const string Letters = "abcdefghijklmnopqrstuvwxyz234567";
        var (made, hash, left, bits) = (new StringBuilder(), SHA256.HashData(of), 0, 0);
        foreach (var one in hash)
        {
            (left, bits) = ((left << 8 | one) & 0xFFFF, bits + 8);
            for (; bits >= 5; bits -= 5)
                made.Append(Letters[left >> (bits - 5) & 31]);
        }

        return made.ToString();
    }

    /// <summary> The copies of an earlier time are gone: nobody shows them any more. </summary>
    public static void Clear(string folder)
    {
        try
        {
            foreach (var old in Directory.Exists(folder) ? Directory.GetFiles(folder, "*.avfx*") : [])
                File.Delete(old);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // They stay until the next time.
        }
    }
}
