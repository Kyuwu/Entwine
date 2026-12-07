using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Entwine.Companions;

/// <summary> Why a look from a file could not be had, in words for the companion's row. </summary>
internal static class McdfProblems
{
    public const string NoFile = "Pick an MCDF file first.";
    public const string Missing = "That file is not there any more. Pick it again.";
    public const string NotMcdf = "That is not an MCDF file.";
    public const string Damaged = "That MCDF file is damaged or cut short.";
    public const string TooBig = "That MCDF file is too big.";
    public const string Unreadable = "That file could not be read.";
    public const string NoPenumbra = "Penumbra is not here, so the file's mods are left out.";

    public static string Newer(int version) => $"That MCDF is a newer kind (version {version}).";

    public static string Penumbra(string step, int code) => $"Penumbra did not take the file's mods ({step}, it answered {code}).";
}

/// <summary> One file inside an MCDF: the game paths it stands for, and how many bytes it has. </summary>
internal sealed record McdfEntry(IReadOnlyList<string> GamePaths, long Length, string Hash);

/// <summary> One file swap inside an MCDF: game paths that are to show another game file. </summary>
internal sealed record McdfSwap(IReadOnlyList<string> GamePaths, string SwapTo);

/// <summary> What an MCDF says, before its files: the look, the body, the mods' manipulations and the list of files. </summary>
internal sealed class McdfHeader
{
    public int Version { get; init; }
    public string Description { get; init; } = string.Empty;

    /// <summary> Glamourer's state, as Glamourer hands it out (base64). </summary>
    public string Glamourer { get; init; } = string.Empty;

    /// <summary> A Customize+ profile, base64 of its text; empty for none. </summary>
    public string CustomizePlus { get; init; } = string.Empty;

    /// <summary> Penumbra's manipulations, as Penumbra hands them out. </summary>
    public string Manipulations { get; init; } = string.Empty;

    public List<McdfEntry> Files { get; init; } = new();
    public List<McdfSwap> Swaps { get; init; } = new();

    public long TotalBytes
    {
        get
        {
            long total = 0;
            foreach (var file in Files)
                total += file.Length;
            return total;
        }
    }

    /// <summary> The Customize+ profile as text, or empty when there is none or it is not base64. </summary>
    public string CustomizeText()
    {
        if (CustomizePlus.Length == 0)
            return string.Empty;

        try
        {
            return Encoding.UTF8.GetString(Convert.FromBase64String(CustomizePlus));
        }
        catch (FormatException)
        {
            return string.Empty;
        }
    }
}

/// <summary> A look read from an MCDF file: what it says, and where its files were put, by game path. </summary>
internal sealed class McdfLoaded
{
    public required string Path { get; init; }
    public required McdfHeader Header { get; init; }
    public required string Folder { get; init; }

    /// <summary> Game path to the file to show for it: one of the files put in <see cref="Folder"/>, or another game path for a swap. </summary>
    public required Dictionary<string, string> Redirects { get; init; }
}

/// <summary>
/// Reading MCDF files: the files Lightless (and Mare before it) save a character's look into, for somebody else to
/// load. Such a file is an LZ4 stream in the old lz4net format, holding "MCDF", a version byte (1), the length of
/// what follows as four bytes, the description of the look as JSON (Glamourer's state, a Customize+ profile,
/// Penumbra's manipulations, and the list of files with their game paths and lengths), and then the files
/// themselves one after the other. Everything read is checked as it is read: sizes, paths, the stream itself.
/// Knows nothing of the game, so the offline checks run it.
/// </summary>
internal static class Mcdf
{
    /// <summary> The largest MCDF taken, in bytes of files: well over any one character's look. </summary>
    public const long MostBytes = 4L << 30;

    /// <summary> As many files as one MCDF may hold. </summary>
    public const int MostFiles = 20_000;

    /// <summary> The longest description taken, in bytes. </summary>
    public const int MostHeader = 64 << 20;

    public const int Version = 1;

    /// <summary> Reads what an MCDF says, from its start. Throws <see cref="McdfException"/> with words for the row when it is no MCDF or is damaged. </summary>
    public static McdfHeader ReadHeader(Stream raw)
    {
        return ReadHeader(new Lz4LegacyReader(raw));
    }

    private static McdfHeader ReadHeader(Lz4LegacyReader stream)
    {
        Span<byte> start = stackalloc byte[9];
        try
        {
            stream.ReadExactly(start);
        }
        catch (EndOfStreamException)
        {
            // Ended in the middle of what looked like the stream's first chunk: an MCDF cut short. Nothing at all: none.
            throw new McdfException(stream.Started ? McdfProblems.Damaged : McdfProblems.NotMcdf);
        }
        catch (InvalidDataException)
        {
            throw new McdfException(McdfProblems.NotMcdf);
        }

        if (start[0] != 'M' || start[1] != 'C' || start[2] != 'D' || start[3] != 'F')
            throw new McdfException(McdfProblems.NotMcdf);

        if (start[4] != Version)
            throw new McdfException(McdfProblems.Newer(start[4]));

        var length = BitConverter.ToInt32(start[5..9]);
        if (length < 2 || length > MostHeader)
            throw new McdfException(McdfProblems.Damaged);

        var json = new byte[length];
        try
        {
            stream.ReadExactly(json);
        }
        catch (Exception e) when (e is EndOfStreamException or InvalidDataException)
        {
            throw new McdfException(McdfProblems.Damaged);
        }

        return Parse(json);
    }

    /// <summary> The description of the look, from its JSON. </summary>
    public static McdfHeader Parse(byte[] json)
    {
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new McdfException(McdfProblems.Damaged);

            var files = new List<McdfEntry>();
            foreach (var file in Array(root, "Files"))
            {
                var paths = Paths(file);
                var length = Property(file, "Length") is { ValueKind: JsonValueKind.Number } number && number.TryGetInt64(out var bytes) ? bytes : -1;
                if (length < 0)
                    throw new McdfException(McdfProblems.Damaged);
                files.Add(new McdfEntry(paths, length, Text(file, "Hash")));
                if (files.Count > MostFiles)
                    throw new McdfException(McdfProblems.TooBig);
            }

            var swaps = new List<McdfSwap>();
            foreach (var swap in Array(root, "FileSwaps"))
            {
                var to = Text(swap, "FileSwapPath");
                if (GamePath(to))
                    swaps.Add(new McdfSwap(Paths(swap), to));
            }

            var header = new McdfHeader
            {
                Version = Version,
                Description = Text(root, "Description"),
                Glamourer = Text(root, "GlamourerData"),
                CustomizePlus = Text(root, "CustomizePlusData"),
                Manipulations = Text(root, "ManipulationData"),
                Files = files,
                Swaps = swaps,
            };

            if (header.TotalBytes > MostBytes)
                throw new McdfException(McdfProblems.TooBig);
            return header;
        }
        catch (JsonException)
        {
            throw new McdfException(McdfProblems.Damaged);
        }
    }

    /// <summary>
    /// Reads a whole MCDF: what it says, and its files, each put in <paramref name="folder"/> under a number of its
    /// own. Returns every game path with the file to show for it. Files of game paths that make no sense are read past
    /// and left out. Throws <see cref="McdfException"/> with words for the row.
    /// </summary>
    public static McdfLoaded Load(string path, string folder)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new McdfException(McdfProblems.NoFile);
        if (!File.Exists(path))
            throw new McdfException(McdfProblems.Missing);

        try
        {
            using var raw = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan);
            var stream = new Lz4LegacyReader(raw);
            var header = ReadHeader(stream);
            Directory.CreateDirectory(folder);
            var redirects = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var buffer = new byte[1 << 16];
            for (var i = 0; i < header.Files.Count; i++)
            {
                var entry = header.Files[i];
                var paths = new List<string>();
                foreach (var gamePath in entry.GamePaths)
                {
                    if (GamePath(gamePath))
                        paths.Add(gamePath);
                }

                var target = paths.Count > 0 ? System.IO.Path.Combine(folder, $"{i}.tmp") : null;
                using (var output = target != null ? new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16) : null)
                {
                    var left = entry.Length;
                    while (left > 0)
                    {
                        var read = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, left));
                        if (read <= 0)
                            throw new McdfException(McdfProblems.Damaged);
                        output?.Write(buffer, 0, read);
                        left -= read;
                    }
                }

                foreach (var gamePath in paths)
                    redirects[gamePath] = target!;
            }

            foreach (var swap in header.Swaps)
            {
                foreach (var gamePath in swap.GamePaths)
                {
                    if (GamePath(gamePath))
                        redirects[gamePath] = swap.SwapTo;
                }
            }

            return new McdfLoaded { Path = path, Header = header, Folder = folder, Redirects = redirects };
        }
        catch (McdfException)
        {
            throw;
        }
        catch (InvalidDataException)
        {
            throw new McdfException(McdfProblems.Damaged);
        }
        catch (EndOfStreamException)
        {
            throw new McdfException(McdfProblems.Damaged);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new McdfException(McdfProblems.Unreadable, e.Message);
        }
    }

    /// <summary> A game path that makes sense: plain characters, folders by "/", no drive, no way up out of them, not too long. </summary>
    public static bool GamePath(string? path)
    {
        if (string.IsNullOrEmpty(path) || path.Length > 260 || path.Contains("..", StringComparison.Ordinal) || path.StartsWith('/') || !path.Contains('/'))
            return false;

        foreach (var c in path)
        {
            if (c < ' ' || c > '~' || c is ':' or '\\' or '"' or '<' or '>' or '|' or '?' or '*')
                return false;
        }

        return true;
    }

    private static List<string> Paths(JsonElement entry)
    {
        var paths = new List<string>();
        foreach (var item in Array(entry, "GamePaths"))
        {
            if (item.ValueKind == JsonValueKind.String && item.GetString() is { Length: > 0 } text)
                paths.Add(text);
        }

        return paths;
    }

    private static JsonElement? Property(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object)
            return null;

        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                return property.Value;
        }

        return null;
    }

    private static string Text(JsonElement element, string name)
        => Property(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() ?? string.Empty : string.Empty;

    private static IEnumerable<JsonElement> Array(JsonElement element, string name)
        => Property(element, name) is { ValueKind: JsonValueKind.Array } value ? value.EnumerateArray() : [];
}

/// <summary> Something about an MCDF that keeps its look off, in words for the companion's row, with more for the log. </summary>
internal sealed class McdfException : Exception
{
    public McdfException(string problem, string detail = "")
        : base(problem)
    {
        Detail = detail;
    }

    public string Detail { get; }
}

/// <summary>
/// The old lz4net stream format that MCDF files are written in, read back: chunks one after the other, each with a
/// number of flags (1: compressed), its length as it was, and for a compressed one its length now, all as LEB128
/// numbers, then its bytes; a compressed chunk is one plain LZ4 block. Read only, front to back, with every length
/// checked before anything is read into place.
/// </summary>
internal sealed class Lz4LegacyReader : Stream
{
    /// <summary> The largest chunk taken, as it was before compression: lz4net writes 1 MB. </summary>
    public const int MostChunk = 32 << 20;

    private readonly Stream inner;
    private byte[] buffer = [];
    private byte[] packed = [];
    private int offset;
    private int length;
    private bool ended;

    public Lz4LegacyReader(Stream inner) => this.inner = inner;

    /// <summary> A chunk began as such a stream's chunks do: its flags and lengths made sense. </summary>
    public bool Started { get; private set; }

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] into, int start, int count) => Read(into.AsSpan(start, count));

    public override int Read(Span<byte> into)
    {
        var total = 0;
        while (into.Length > 0)
        {
            if (offset >= length && !NextChunk())
                break;

            var take = Math.Min(into.Length, length - offset);
            buffer.AsSpan(offset, take).CopyTo(into);
            offset += take;
            into = into[take..];
            total += take;
        }

        return total;
    }

    private bool NextChunk()
    {
        while (!ended)
        {
            if (!TryNumber(out var flags))
            {
                ended = true;
                return false;
            }

            if (!TryNumber(out var original) || original > MostChunk)
                throw new InvalidDataException("bad chunk length");

            var compressed = (flags & 1) != 0;
            if ((flags >> 2) != 0)
                throw new InvalidDataException("chunks of several passes are not read");

            var packedLength = original;
            if (compressed && (!TryNumber(out packedLength) || packedLength > original))
                throw new InvalidDataException("bad packed length");

            Started = true;

            if (packed.Length < (int)packedLength)
                packed = new byte[Math.Max((int)packedLength, 1 << 16)];
            inner.ReadExactly(packed, 0, (int)packedLength);

            if (buffer.Length < (int)original)
                buffer = new byte[Math.Max((int)original, 1 << 16)];
            if (compressed)
                Lz4Block.Decode(packed.AsSpan(0, (int)packedLength), buffer.AsSpan(0, (int)original));
            else
                packed.AsSpan(0, (int)packedLength).CopyTo(buffer);

            offset = 0;
            length = (int)original;
            if (length > 0)
                return true;
        }

        return false;
    }

    /// <summary> A LEB128 number: seven bits a byte, lowest first, the top bit saying more follow. False at the very end of the stream. </summary>
    private bool TryNumber(out ulong value)
    {
        value = 0;
        for (var shift = 0; shift < 64; shift += 7)
        {
            var b = inner.ReadByte();
            if (b < 0)
            {
                if (shift == 0)
                    return false;
                throw new EndOfStreamException();
            }

            value |= (ulong)(b & 0x7F) << shift;
            if ((b & 0x80) == 0)
                return true;
        }

        throw new InvalidDataException("number too long");
    }

    public override void Flush()
    {
    }

    public override long Seek(long where, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] from, int start, int count) => throw new NotSupportedException();
}

/// <summary> One plain LZ4 block decoded into a space of exactly its length as it was; anything that does not add up throws. </summary>
internal static class Lz4Block
{
    public static void Decode(ReadOnlySpan<byte> source, Span<byte> target)
    {
        var ip = 0;
        var op = 0;
        while (true)
        {
            if (ip >= source.Length)
                throw new InvalidDataException("block cut short");

            int token = source[ip++];
            var literals = token >> 4;
            if (literals == 15)
                literals += More(source, ref ip);

            if (literals > source.Length - ip || literals > target.Length - op)
                throw new InvalidDataException("literals run over");

            source.Slice(ip, literals).CopyTo(target[op..]);
            ip += literals;
            op += literals;

            // The last run has literals only.
            if (ip == source.Length)
                break;

            if (ip + 2 > source.Length)
                throw new InvalidDataException("block cut short");

            var back = source[ip] | (source[ip + 1] << 8);
            ip += 2;
            if (back == 0 || back > op)
                throw new InvalidDataException("match out of range");

            var match = (token & 15);
            if (match == 15)
                match += More(source, ref ip);
            match += 4;
            if (match > target.Length - op)
                throw new InvalidDataException("match runs over");

            // Byte by byte: a match may overlap what it writes.
            var from = op - back;
            for (var i = 0; i < match; i++)
                target[op + i] = target[from + i];
            op += match;
        }

        if (op != target.Length)
            throw new InvalidDataException("block shorter than said");
    }

    private static int More(ReadOnlySpan<byte> source, ref int ip)
    {
        var total = 0;
        int b;
        do
        {
            if (ip >= source.Length)
                throw new InvalidDataException("block cut short");
            b = source[ip++];
            total += b;
            if (total > 1 << 28)
                throw new InvalidDataException("length too long");
        }
        while (b == 255);

        return total;
    }
}
