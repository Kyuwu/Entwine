using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Entwine.Anims;

/// <summary> How the options of a group go together in Penumbra. </summary>
internal enum ModGroupKind
{
    /// <summary> One option at a time. </summary>
    Single,

    /// <summary> Any number of options at once. </summary>
    Multi,

    /// <summary> Switches, with files for every mix of them (see <see cref="ModGroup.Containers"/>). </summary>
    Combining,

    /// <summary> A kind without files of its own, or one this reader does not know. </summary>
    Other,
}

/// <summary> One option of a mod: the files it puts in place, game path to path in the mod's folder. </summary>
internal sealed record ModOption(string Name, string Description, IReadOnlyList<KeyValuePair<string, string>> Files)
{
    /// <summary> Its name with every space the author put round it: that is what Penumbra knows it by. And which goes first where two switches have a file for the same path. </summary>
    public string Key { get; init; } = Name;
    public int Priority { get; init; }
}

/// <summary> A group of options as the mod's author made it. </summary>
internal sealed record ModGroup(string Name, string Description, ModGroupKind Kind, ulong Default, IReadOnlyList<ModOption> Options, IReadOnlyList<ModOption> Containers)
{
    /// <summary> As those of an option. </summary>
    public string Key { get; init; } = Name;
    public int Priority { get; init; }

    /// <summary> Its options are switches: any number of them at once. </summary>
    public bool Many => Kind is ModGroupKind.Multi or ModGroupKind.Combining;

    /// <summary> True for an option that is on before anybody chose. </summary>
    public bool OnAtFirst(int option) => Kind switch
    {
        ModGroupKind.Single => Default == (ulong)option,
        ModGroupKind.Multi => option < 64 && (Default >> option & 1) != 0,
        _ => false,
    };
}

/// <summary>
/// What a Penumbra mod's own list files say: its name, its author, and which file stands for which of the game's, by option. Nothing else of the mod is
/// opened. Reads the layout of today (FileVersion 4: all of it in meta.json) and the one before (3: meta.json, default_mod.json and group_*.json).
/// Mods are made by strangers: whatever is odd in one is left out, and what cannot be read at all is null.
/// </summary>
internal sealed record ModFiles(string Folder, string Name, string Author, string Description, ModOption Default, IReadOnlyList<ModGroup> Groups)
{
    /// <summary> The words its author filed it under: "NSFW", "Animation". </summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary> A list file bigger than this is not a list file. The biggest among some thousand mods is under 1 MB. </summary>
    private const long MaxBytes = 32 << 20;

    private const int MaxGroups = 1024, MaxOptions = 4096, MaxFiles = 400_000, MaxPath = 512, MaxText = 8192, MaxMixed = 160, MaxTags = 200;

    private static readonly JsonDocumentOptions Lenient = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip, MaxDepth = 64 };

    /// <summary> A few at a time: enough to be quick, and the game keeps its processors. </summary>
    internal static readonly ParallelOptions AFew = new() { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 4, 1, 4) };

    /// <summary>
    /// Every mod under Penumbra's folder that has a file whose game path ends in <paramref name="ending"/>, in the order of the folders' names.
    /// Takes a while (about half a second for a thousand mods): never on the game's own thread. <paramref name="shut"/> is told of every list that could not be opened this time.
    /// </summary>
    public static List<ModFiles> ReadAll(string root, string ending = ".pap", CancellationToken stop = default, Action<string>? shut = null)
    {
        string[] folders;
        try
        {
            folders = Directory.GetDirectories(root);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return [];
        }

        Array.Sort(folders, StringComparer.OrdinalIgnoreCase);
        var read = new ModFiles?[folders.Length];

        Parallel.For(0, folders.Length, AFew, (i, loop) =>
        {
            if (stop.IsCancellationRequested)
                loop.Stop();
            else if (!Path.GetFileName(folders[i]).StartsWith('.'))
                read[i] = Read(folders[i], ending, shut);
        });
        stop.ThrowIfCancellationRequested();
        return read.OfType<ModFiles>().ToList();
    }

    /// <summary>
    /// A number for the mods as they are: another one as soon as a mod comes, goes or has its lists written again. Only looks at names, sizes and dates, which takes a few
    /// hundredths of a second. The animation files themselves are not looked at: who changes one of those without its mod's lists is making a mod. 0 when the folder itself is not there.
    /// </summary>
    public static ulong Print(string root)
    {
        DirectoryInfo[] folders;
        try
        {
            folders = new DirectoryInfo(root).GetDirectories();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return 0;
        }

        var sum = 14695981039346656037ul;
        foreach (var folder in folders.OrderBy(f => f.Name, StringComparer.Ordinal))
        {
            if (folder.Name.StartsWith('.'))
                continue;

            foreach (var c in folder.Name)
                sum = (sum ^ c) * 1099511628211ul;
            try
            {
                foreach (var file in folder.EnumerateFiles("*.json").OrderBy(f => f.Name, StringComparer.Ordinal))
                    sum = ((sum ^ (ulong)file.LastWriteTimeUtc.Ticks) * 1099511628211ul ^ (ulong)file.Length) * 1099511628211ul;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A link to a drive that is away, or it is changing right now: that is a number of its own, and the others behind it count all the same.
                sum = (sum ^ 1) * 1099511628211ul;
            }
        }

        return Math.Max(sum, 1);
    }

    /// <summary> One mod, or null when its folder has no list that can be read, or nothing in it ends in <paramref name="ending"/> (empty: every file counts). <paramref name="shut"/> is told of a list that could not be opened, for somebody else may only be writing it. </summary>
    public static ModFiles? Read(string folder, string ending = "", Action<string>? shut = null)
    {
        var at = folder;
        try
        {
            using var meta = ListFile.Open(at = Path.Combine(folder, "meta.json"));
            if (meta == null)
                return null;

            // Most mods have no animation at all, and looking for the word is much quicker than taking the file apart.
            var newer = !File.Exists(Path.Combine(folder, "default_mod.json"));
            if (newer && ending.Length > 0 && !Mentions(meta.Bytes, ending))
                return null;

            if (meta.Root is not { ValueKind: JsonValueKind.Object } root)
                return null;

            var count = 0;
            ModOption start;
            var groups = new List<ModGroup>();
            if (Number(root, "FileVersion") is >= 4 || (root.TryGetProperty("Groups", out var own) && own.ValueKind == JsonValueKind.Array))
            {
                start = Option(Object(root, "DefaultData"), ending, ref count);
                foreach (var group in Items(root, "Groups", MaxGroups))
                    if (Group(group, ending, ref count) is { } made)
                        groups.Add(made);
            }
            else
            {
                using var first = ListFile.Open(at = Path.Combine(folder, "default_mod.json"));
                start = Option(first?.Root, ending, ref count);

                // Only the files Penumbra itself reads: not the copies it or others put next to them (*.json.bak).
                var files = Directory.GetFiles(at = folder, "group_*.json").Where(f => f.EndsWith(".json", StringComparison.OrdinalIgnoreCase)).ToArray();
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                foreach (var file in files.Take(MaxGroups))
                {
                    using var one = ListFile.Open(at = file);
                    if (one?.Root is { } group && Group(group, ending, ref count) is { } made)
                        groups.Add(made);
                }
            }

            if (count == 0 && ending.Length > 0)
                return null;

            var name = Text(root, "Name");
            var own2 = Path.GetFileName(folder.TrimEnd('/', '\\'));
            return new ModFiles(own2, name.Length > 0 ? name : own2, Text(root, "Author"), Text(root, "Description"), start, groups) { Tags = [.. Items(root, "ModTags", MaxTags).Select(Text).Where(t => t.Length > 0)] };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            shut?.Invoke(at);
            return null;
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or System.Security.SecurityException or InvalidOperationException)
        {
            // The last one is half of a character that takes two, in a key: it is thrown when that is held against another.
            return null;
        }
    }

    /// <summary> A list file as it is read, in memory that others were in before: they are many megabytes together, and new memory for each would have the game stop to clear it up. </summary>
    private sealed class ListFile(byte[] room, int length) : IDisposable
    {
        private JsonDocument? json;

        /// <summary> Null for a file that is not there, is empty, or is no list. </summary>
        public static ListFile? Open(string file)
        {
            var info = new FileInfo(file);
            if (!info.Exists || info.Length is 0 or > MaxBytes)
                return null;

            // While somebody else has it open for writing too: as soon as it is written it has another date, and is read again.
            using var from = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
            var length = (int)Math.Min(from.Length, MaxBytes);
            var made = new ListFile(ArrayPool<byte>.Shared.Rent(length), length);
            try
            {
                from.ReadExactly(made.Room.Span);
                return made;
            }
            catch
            {
                made.Dispose();
                throw;
            }
        }

        private Memory<byte> Room => room.AsMemory(0, length);
        public ReadOnlySpan<byte> Bytes => Room.Span;

        /// <summary> What is in it, for as long as this is not closed; null when that cannot be read. </summary>
        public JsonElement? Root => (json ??= Parse(Room))?.RootElement;

        public void Dispose()
        {
            json?.Dispose();
            ArrayPool<byte>.Shared.Return(room);
        }
    }

    private static bool Mentions(ReadOnlySpan<byte> bytes, string word)
    {
        Span<byte> small = stackalloc byte[word.Length * 3];
        var n = Encoding.UTF8.GetBytes(word.ToLowerInvariant(), small);
        if (bytes.IndexOf(small[..n]) >= 0)
            return true;

        // Written in capitals by a few tools: worth the slow look only when the quick one found nothing, and only by its first letter.
        n = Encoding.UTF8.GetBytes(word.ToUpperInvariant(), small);
        return bytes.IndexOf(small[..n]) >= 0;
    }

    private static JsonDocument? Parse(Memory<byte> file)
    {
        if (file.Span.StartsWith("\uFEFF"u8))
            file = file[3..];
        try
        {
            return JsonDocument.Parse(file, Lenient);
        }
        catch (JsonException)
        {
            // Line ends in the middle of a description: not allowed, and still written by some.
            var bytes = file.Span;
            var mended = false;
            for (var i = 0; i < bytes.Length; i++)
            {
                if (bytes[i] < 0x20)
                    (bytes[i], mended) = ((byte)' ', true);
            }

            if (!mended)
                return null;

            try
            {
                return JsonDocument.Parse(file, Lenient);
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }

    private static ModGroup? Group(JsonElement group, string ending, ref int count)
    {
        if (group.ValueKind != JsonValueKind.Object)
            return null;

        var kind = Text(group, "Type") switch
        {
            "Single" or "" => ModGroupKind.Single,
            "Multi" => ModGroupKind.Multi,
            "Combining" => ModGroupKind.Combining,
            _ => ModGroupKind.Other,
        };

        var options = new List<ModOption>();
        foreach (var option in Items(group, "Options", MaxOptions))
            options.Add(Option(option, ending, ref count));
        var containers = new List<ModOption>();
        foreach (var container in Items(group, "Containers", MaxOptions))
        {
            var made = Option(container, ending, ref count);
            containers.Add(made.Name.Length > 0 ? made : made with { Name = Mixed(options, containers.Count) });
        }

        var on = group.TryGetProperty("DefaultSettings", out var set) && set.ValueKind == JsonValueKind.Number && set.TryGetUInt64(out var bits) ? bits : 0ul;
        return new ModGroup(Text(group, "Name"), Text(group, "Description"), kind, on, options, containers) { Key = Whole(group, "Name"), Priority = Priority(group) };
    }

    /// <summary> The name of a mix of switches: the names of those that are on, as far as they fit. There are thousands of mixes of a dozen switches. </summary>
    private static string Mixed(List<ModOption> options, int mix)
    {
        var made = new StringBuilder();
        for (var i = 0; i < Math.Min(options.Count, 31) && made.Length < MaxMixed; i++)
            if ((mix >> i & 1) != 0)
                made.Append(made.Length > 0 ? " + " : "").Append(options[i].Name.AsSpan(0, Math.Min(options[i].Name.Length, MaxMixed - Math.Min(made.Length, MaxMixed))));
        return made.ToString();
    }

    private static ModOption Option(JsonElement? option, string ending, ref int count)
    {
        if (option is not { ValueKind: JsonValueKind.Object } given)
            return new ModOption("", "", []);

        List<KeyValuePair<string, string>>? files = null;
        if (Object(given, "Files") is { } listed)
        {
            foreach (var file in listed.EnumerateObject())
            {
                if (count >= MaxFiles)
                    break;
                if (file.Value.ValueKind != JsonValueKind.String || !MayEndIn(JsonMarshal.GetRawUtf8PropertyName(file), ending) || Path1(file) is not { } pair || !pair.Key.EndsWith(ending, StringComparison.Ordinal))
                    continue;

                (files ??= []).Add(pair);
                count++;
            }
        }

        return new ModOption(Text(given, "Name"), Text(given, "Description"), files ?? (IReadOnlyList<KeyValuePair<string, string>>)[]) { Key = Whole(given, "Name"), Priority = Priority(given) };
    }

    /// <summary> No file has one of these in its name. </summary>
    private static readonly SearchValues<char> NoSigns = SearchValues.Create(":\0*?\"<>|");

    /// <summary> False for a name that surely ends in something else, as most do: they need not even be made into text. One with a sign that is written in another way ("\/") may. </summary>
    private static bool MayEndIn(ReadOnlySpan<byte> name, string ending)
        => name.IndexOf((byte)'\\') >= 0 || name.Length >= ending.Length && Ascii.EqualsIgnoreCase(name[^ending.Length..], ending);

    /// <summary> A file as the mod lists it, or null for one no game path can be, or one that would lead out of the mod's folder. </summary>
    private static KeyValuePair<string, string>? Path1(JsonProperty file)
    {
        string game, local;
        try
        {
            (game, local) = (file.Name, file.Value.GetString() ?? "");
        }
        catch (InvalidOperationException)
        {
            // Half of a character that takes two: no path at all.
            return null;
        }

        if (game.Length is 0 or > MaxPath || local.Length is 0 or > MaxPath)
            return null;

        game = game.Replace('\\', '/').ToLowerInvariant();
        local = local.Replace('/', '\\');
        if (local[0] == '\\' || local.AsSpan().ContainsAny(NoSigns))
            return null;
        foreach (var step in local.AsSpan().Split('\\'))
            if (local.AsSpan(step).Trim() is ".." or "." or "")
                return null;

        return new KeyValuePair<string, string>(game, local);
    }

    private static JsonElement? Object(JsonElement from, string name)
        => from.TryGetProperty(name, out var found) && found.ValueKind == JsonValueKind.Object ? found : null;

    private static IEnumerable<JsonElement> Items(JsonElement from, string name, int most)
        => from.TryGetProperty(name, out var found) && found.ValueKind == JsonValueKind.Array ? found.EnumerateArray().Take(most) : [];

    private static long? Number(JsonElement from, string name)
        => from.TryGetProperty(name, out var found) && found.ValueKind == JsonValueKind.Number && found.TryGetInt64(out var number) ? number : null;

    private static int Priority(JsonElement from) => Number(from, "Priority") is { } number ? (int)Math.Clamp(number, int.MinValue, int.MaxValue) : 0;

    /// <summary> A name as it is written, with the spaces round it. </summary>
    private static string Whole(JsonElement from, string name)
    {
        try
        {
            return from.TryGetProperty(name, out var found) && found.ValueKind == JsonValueKind.String ? found.GetString() ?? "" : "";
        }
        catch (InvalidOperationException)
        {
            return "";
        }
    }

    private static string Text(JsonElement from, string name) => from.TryGetProperty(name, out var found) ? Text(found) : "";

    private static string Text(JsonElement found)
    {
        if (found.ValueKind != JsonValueKind.String)
            return "";

        try
        {
            var text = (found.GetString() ?? "").Trim();
            return text.Length > MaxText ? text[..MaxText] : text;
        }
        catch (InvalidOperationException)
        {
            return "";
        }
    }
}
