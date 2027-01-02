using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Entwine.Anims;

namespace Entwine.Pops;

/// <summary> An effect a key or a moment can show: the folder of its mod and what that is called, its game path in there, and a name to read. </summary>
internal sealed record PopEffect(string Mod, string ModName, string Path, string Name);

/// <summary> What came of opening one: the effect, or that it is not in that mod any more. Neither for one that cannot be shown. </summary>
internal sealed record PopOpened(ModEffect? Effect, bool Gone);

/// <summary> Finds the effects in the user's mods that are soon over by themselves, and opens one. Only reads the mods, and never on the game's thread. </summary>
internal sealed class PopFinder(string mods, string copies, Func<string, byte[]?> game, Func<string, bool> inGame)
{
    /// <summary> Longer than this, in seconds, is no effect for a key or a moment: a status over a head stays for ten. </summary>
    public const float Longest = 10.5f;

    private sealed record Kept(ulong Print, IReadOnlyList<(PopEffect Effect, ulong File)> Effects);

    private readonly ModEffects effects = new(mods, copies, game, ModEffects.OfKeys);
    private readonly ConcurrentDictionary<string, Kept> known = new(StringComparer.OrdinalIgnoreCase);
    private Task look = Task.CompletedTask;
    private volatile IReadOnlyList<PopEffect>? found;

    /// <summary> What was found, by name; null before the first look is over. The same list until there is another one. </summary>
    public IReadOnlyList<PopEffect>? Found => found;

    /// <summary> The kind of error that ended the last look, for the log; null for none. </summary>
    public string? Failed { get; private set; }

    /// <summary> Looks through the mods, aside; those that did not change since the last time are not read again. On the game's thread. </summary>
    public Task Look() => look.IsCompleted ? look = Task.Run(LookThrough) : look;

    private void LookThrough()
    {
        try
        {
            var folders = new DirectoryInfo(mods).GetDirectories().Where(f => !f.Name.StartsWith('.')).OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToArray();
            var read = new Kept[folders.Length];
            Parallel.For(0, folders.Length, ModFiles.AFew, i =>
            {
                var print = ModFiles.Print(folders[i]);
                read[i] = known.TryGetValue(folders[i].Name, out var before) && before.Print == print ? before : known[folders[i].Name] = new Kept(print, In(folders[i].FullName));
            });

            // The same file is in many mods of one maker: it is listed once.
            var seen = new HashSet<(string, ulong)>();
            Failed = null;
            found = [.. read.SelectMany(m => m.Effects).Where(e => seen.Add((e.Effect.Path, e.File))).Select(e => e.Effect)
                .OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ThenBy(e => e.ModName, StringComparer.OrdinalIgnoreCase)];
        }
        catch (Exception e)
        {
            // Its words may have the name of a mod for adults in them: only the kind is for the log.
            Failed = e.GetBaseException().GetType().Name;
            found ??= [];
        }
    }

    /// <summary> Those in one mod, each with what tells its file from others. </summary>
    private IReadOnlyList<(PopEffect, ulong)> In(string folder)
    {
        // Most mods have no effect at all, which is found out quickly.
        if (ModFiles.Read(folder, ".avfx") is not { } few || ModFiles.Read(folder) is not { } mod)
            return [];

        var has = mod.Every().SelectMany(o => o.Files).Select(f => f.Key).ToHashSet(StringComparer.Ordinal);
        var all = new List<(PopEffect, ulong)>();
        foreach (var (path, file) in few.Every().SelectMany(o => o.Files).DistinctBy(f => f.Key))
        {
            if (ClipEffects.Clean(path) != path || inGame(path) || Soon(Path.Combine(folder, file), has) is not { } print)
                continue;
            all.Add((new PopEffect(mod.Folder, mod.Name, path, NameOf(path)), print));
        }

        return all;
    }

    /// <summary> The fingerprint of an effect file that is soon over and has all its pictures; null for any other. </summary>
    private ulong? Soon(string file, HashSet<string> has)
    {
        try
        {
            if (new FileInfo(file) is not { Exists: true, Length: > 0 and < EffectFile.Largest })
                return null;
            var bytes = File.ReadAllBytes(file);
            var effect = EffectFile.Read(bytes);
            var shows = effect.Ends is > 0f and <= Longest && effect.Names.TrueForAll(n => n.Path.EndsWith(".scd", StringComparison.Ordinal) || has.Contains(n.Path) || inGame(n.Path));
            return shows ? BitConverter.ToUInt64(SHA256.HashData(bytes)) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or IndexOutOfRangeException)
        {
            return null;
        }
    }

    /// <summary> A file's name to read: "two_hearts2.avfx" is "Two hearts 2". </summary>
    internal static string NameOf(string path)
    {
        var (file, made) = (Path.GetFileNameWithoutExtension(path), new StringBuilder());
        foreach (var c in file)
        {
            var sign = c is '_' or '-' or '.' or ' ';
            if (made.Length > 0 && made[^1] != ' ' && (sign || char.IsDigit(c) != char.IsDigit(made[^1])))
                made.Append(' ');
            if (!sign)
                made.Append(made.Length == 0 ? char.ToUpperInvariant(c) : c);
        }

        return made.ToString().Trim() is { Length: > 0 } name ? name : "Effect";
    }

    /// <summary> Opens one, aside. </summary>
    public Task<PopOpened> Open(string mod, string path) => Task.Run(() =>
        ModFiles.Read(Path.Combine(mods, mod)) is { } read && read.Every().Any(o => o.Files.Any(f => f.Key == path)) ? new PopOpened(effects.Alone(read, path), false) : new PopOpened(null, true));
}
