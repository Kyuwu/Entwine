using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace Entwine.Anims;

/// <summary> Previews kept on disk, one small file each, so that every animation is read once ever. They are found by what is in the animation file and not by its name:
/// a mod that moves or is put in twice keeps its previews, and one that changes gets new ones. Whatever is wrong with a kept file, it is made again. </summary>
internal sealed class PreviewCache(string folder)
{
    /// <summary> At the front of a kept file. It changes when previews are made another way. </summary>
    private static ReadOnlySpan<byte> Mark => "EWPV0001"u8;

    private const int HeadSize = 12;

    /// <summary> What could not be written, for as long as Entwine runs: a few kilobytes each, and without it no animation would ever have its picture. No more than are kept on disk. </summary>
    private readonly ConcurrentDictionary<string, byte[]> unwritten = new(StringComparer.Ordinal);
    private const int MostUnwritten = 20_000;

    /// <summary> The kind of error that keeps previews from being written, for the log; null when there was none. </summary>
    public string? Trouble { get; private set; }

    /// <summary> How a preview is found: the animation file's content, which of its animations, and the bones it was made with (<see cref="ClipBody.Print"/>). </summary>
    public static string Key(ReadOnlySpan<byte> file, int animation, ulong bones = 0)
    {
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(file, hash);
        return $"{Convert.ToHexStringLower(hash[..16])}-{animation}{(bones == 0 ? "" : $"-{bones:x16}")}";
    }

    public PreviewClip? Find(string key)
    {
        try
        {
            return Unwrap(unwritten.TryGetValue(key, out var bytes) ? bytes : Bytes(PathOf(key)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    /// <summary> Somebody else may put the same one there at this very moment, for another mod with the same animation: shut to that, it would not be there for whoever looks for it. </summary>
    private static byte[] Bytes(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1);
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }

    /// <summary> Written beside its place first and then put there, so that nobody finds half a file. On a disk that is full or not there it stays in memory, and is made again the next time. </summary>
    public void Keep(string key, PreviewClip clip)
    {
        var path = PathOf(key);
        var beside = path + "." + Guid.NewGuid().ToString("N")[..8];
        var bytes = Wrap(clip);
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(beside, bytes);
            File.Move(beside, path, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Two mods can have the same animation, and somebody else put its preview there at this very moment: then nothing is wrong.
            if (Find(key) == null)
            {
                Trouble = e.GetType().Name;
                if (unwritten.Count < MostUnwritten)
                    unwritten[key] = bytes;
            }

            try
            {
                File.Delete(beside);
            }
            catch (Exception f) when (f is IOException or UnauthorizedAccessException)
            {
                // It is not ours to delete any more either.
            }
        }
    }

    /// <summary> Throws the oldest away until there are no more than this many. </summary>
    public void Trim(int most)
    {
        try
        {
            var files = new DirectoryInfo(folder).EnumerateFiles("*.ewp").ToArray();
            foreach (var file in files.OrderByDescending(f => f.LastWriteTimeUtc).Skip(most))
                file.Delete();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The next time, then.
        }
    }

    private string PathOf(string key) => Path.Combine(folder, key + ".ewp");

    public static byte[] Wrap(PreviewClip clip)
    {
        var inside = clip.Write();
        var bytes = new byte[HeadSize + inside.Length];
        Mark.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), Sum(inside));
        inside.CopyTo(bytes, HeadSize);
        return bytes;
    }

    public static PreviewClip Unwrap(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < HeadSize || !bytes[..8].SequenceEqual(Mark) || BinaryPrimitives.ReadUInt32LittleEndian(bytes[8..]) != Sum(bytes[HeadSize..]))
            throw new InvalidDataException("not a kept preview");
        return PreviewClip.Read(bytes[HeadSize..]);
    }

    /// <summary> Fowler, Noll and Vo's sum: enough to see that a file was not written to its end. </summary>
    private static uint Sum(ReadOnlySpan<byte> bytes)
    {
        var sum = 2166136261u;
        foreach (var b in bytes)
            sum = (sum ^ b) * 16777619u;
        return sum;
    }
}
