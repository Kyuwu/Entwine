using System;
using System.IO;

namespace Entwine.Anims;

/// <summary> Reads animation files one after another into the same piece of memory: they come by the thousand and can be tens of megabytes, and a new array for each
/// would have the game stop now and then to clear them up. What the last file gave is over with the next one, so this is for one thread, one file at a time. </summary>
internal sealed class ClipReader
{
    /// <summary> Memory above this is not held on to for the next file. </summary>
    private const int MostKept = 32 << 20;

    private byte[] room = [];

    /// <summary> The last file could not be opened or read to its end: it says nothing about the file, for somebody else may only be writing or looking at it, so it is worth another try. </summary>
    public bool Missed { get; private set; }

    /// <summary> A file's bytes, good until the next file is read. An <see cref="InvalidDataException"/> for one that is not there, cannot be read or is too large. </summary>
    public ReadOnlyMemory<byte> Load(string path)
    {
        Missed = false;
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
            var length = file.Length;
            if (length > ClipFile.LargestFile)
                throw new InvalidDataException($"an animation file of {length >> 20} MB");

            if (room.Length < length || room.Length > MostKept)
                room = GC.AllocateUninitializedArray<byte>((int)(room.Length == 0 ? length : Math.Max(length, Math.Min(length * 3 / 2, MostKept))));
            var got = file.ReadAtLeast(room.AsSpan(0, (int)length), (int)length, false);
            if (got < length)
                throw new IOException("it got shorter while it was read");
            return room.AsMemory(0, got);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            // Not in the system's own words: those have the file's whole place in them, and with it the name of a mod for adults and of the user.
            Missed = true;
            throw new InvalidDataException($"the animation file cannot be read ({e.GetType().Name})", e);
        }
    }
}
