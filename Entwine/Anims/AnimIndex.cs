using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Entwine.Anims;

/// <summary>
/// What is known of the animation files, kept on disk so that each is opened once: by its place, size and date and the bones it was looked at with, and how two of them fit by their
/// content, and which folder they are in. A file that is new or changed is simply not found, and neither is one that was seen on another skeleton than the player has now. Whatever is wrong
/// with the kept file, it is as if there was none.
/// </summary>
internal sealed class AnimIndex(string path)
{
    /// <summary> At the front of the file. It changes when the numbers are made another way. </summary>
    private const ulong Mark = 0x3330_3030_5841_5745;

    private const int MostClips = 200_000, MostPairs = 400_000, MostBytes = 64 << 20;

    /// <summary> Before the folders, which stand behind all the rest: a file from before there were any is still good. It changes when animations are sorted another way. </summary>
    internal const int Sorting = 2;

    /// <summary> And before what is known of those for one, behind the folders. It changes when somebody alone is looked at another way (<see cref="LoneLook"/>). </summary>
    internal const int Looking = 2;

    private readonly record struct Known(long Size, long Changed, ClipFacts Facts);

    private readonly ConcurrentDictionary<string, Known> clips = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<(string, string), PairFit> pairs = new();
    private readonly ConcurrentDictionary<string, byte> used = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<(string, string), byte> usedPairs = new();
    private readonly ConcurrentDictionary<string, AnimKind> kinds = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte> usedKinds = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, LoneSigns> alone = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte> usedAlone = new(StringComparer.Ordinal);
    private volatile bool changed;

    /// <summary> What is known of a file as it is now, or null. <paramref name="bones"/> gives the print of a body's bones as they are now, 0 for a body that is not known. </summary>
    public ClipFacts? Find(string file, FileInfo now, Func<int, ulong> bones)
    {
        if (!clips.TryGetValue(file, out var known) || known.Size != now.Length || known.Changed != now.LastWriteTimeUtc.Ticks)
            return null;
        if (known.Facts.Asked != 0 && bones(known.Facts.Asked) != known.Facts.Bones)
            return null;

        used[file] = 0;
        return known.Facts;
    }

    public void Keep(string file, FileInfo now, ClipFacts facts)
    {
        clips[file] = new Known(now.Length, now.LastWriteTimeUtc.Ticks, facts);
        used[file] = 0;
        changed = true;
    }

    /// <summary> What is known of a file was wrong: it is read again. </summary>
    public void Forget(string file) => clips.TryRemove(file, out _);

    public PairFit? Find(ClipFacts a, ClipFacts b)
    {
        if (!pairs.TryGetValue((a.Key, b.Key), out var fit))
            return null;

        usedPairs[(a.Key, b.Key)] = 0;
        return fit;
    }

    public void Keep(ClipFacts a, ClipFacts b, PairFit fit)
    {
        pairs[(a.Key, b.Key)] = fit;
        usedPairs[(a.Key, b.Key)] = 0;
        changed = true;
    }

    /// <summary> Where a tile belongs: by the content of its clips, and by what else has a say in it. </summary>
    public AnimKind? Find(AnimTile tile)
    {
        var key = KeyOf(tile);
        if (!kinds.TryGetValue(key, out var kind))
            return null;

        usedKinds[key] = 0;
        return kind;
    }

    public void Keep(AnimTile tile, AnimKind kind)
    {
        var key = KeyOf(tile);
        kinds[key] = kind;
        usedKinds[key] = 0;
        changed = true;
    }

    private static string KeyOf(AnimTile tile) => $"{(int)tile.Anim.Place}{(tile.OwnSpots ? "s" : "")}|{string.Join('|', tile.Clips.Select(c => c.Key))}";

    /// <summary> What the clip of somebody alone shows. For an emote that is over by itself (<paramref name="ends"/>) more is asked than for the others. </summary>
    public LoneSigns? FindAlone(ClipFacts clip, bool ends)
    {
        var key = KeyOf(clip, ends);
        if (!alone.TryGetValue(key, out var signs))
            return null;

        usedAlone[key] = 0;
        return signs;
    }

    public void KeepAlone(ClipFacts clip, bool ends, LoneSigns signs)
    {
        var key = KeyOf(clip, ends);
        alone[key] = signs;
        usedAlone[key] = 0;
        changed = true;
    }

    private static string KeyOf(ClipFacts clip, bool ends) => ends ? clip.Key + "|" : clip.Key;

    /// <summary> Reads what was kept, once, before anything is asked for. </summary>
    public void Load()
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length is < 16 or > MostBytes)
                return;

            var bytes = File.ReadAllBytes(path);
            using var from = new BinaryReader(new MemoryStream(bytes), Encoding.UTF8);
            if (from.ReadUInt64() != Mark || from.ReadUInt64() != Sum(bytes.AsSpan(16)))
                return;

            var count = from.ReadInt32();
            if (count is < 0 or > MostClips)
                return;
            for (var i = 0; i < count; i++)
            {
                var file = from.ReadString();
                var (size, date) = (from.ReadInt64(), from.ReadInt64());
                var why = from.ReadString();
                clips[file] = new Known(size, date, new ClipFacts(why.Length > 0 ? why : null, from.ReadString(), from.ReadSingle(), from.ReadInt32(), from.ReadSingle(), from.ReadSingle(), from.ReadSingle())
                {
                    Seen = from.ReadBoolean(), Stirs = from.ReadBoolean(), Asked = from.ReadInt32(), Bones = from.ReadUInt64(), Shape = from.ReadBoolean() ? ClipShape.Read(from) : null,
                });
            }

            count = from.ReadInt32();
            if (count is < 0 or > MostPairs)
                return;
            for (var i = 0; i < count; i++)
                pairs[(from.ReadString(), from.ReadString())] = new PairFit(from.ReadSingle(), from.ReadSingle(), from.ReadSingle(), from.ReadSingle());

            if (from.BaseStream.Position == from.BaseStream.Length || from.ReadInt32() != Sorting || (count = from.ReadInt32()) is < 0 or > MostPairs)
                return;
            for (var i = 0; i < count; i++)
            {
                var (key, kind) = (from.ReadString(), new AnimKind((AnimFolder)from.ReadByte(), (AnimWays)from.ReadByte(), from.ReadBoolean()));
                if (kind.Folder is >= AnimFolder.Standing and <= AnimFolder.Bed && (kind.Ways & ~AnimWays.All) == 0)
                    kinds[key] = kind;
            }

            if (from.BaseStream.Position == from.BaseStream.Length || from.ReadInt32() != Looking || (count = from.ReadInt32()) is < 0 or > MostPairs)
                return;
            for (var i = 0; i < count; i++)
                if ((from.ReadString(), (LoneSigns)from.ReadUInt16()) is var (key, signs) && (signs & ~LoneSigns.All) == 0)
                    alone[key] = signs;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or ArgumentException)
        {
            clips.Clear();
            pairs.Clear();
            kinds.Clear();
            alone.Clear();
        }
    }

    /// <summary> Writes down what was asked for since the last time, when anything is new, and forgets the rest. Beside its place first, so that nobody finds half a file. In the middle of a look nothing is
    /// forgotten yet (<paramref name="forget"/>): the rest of it can still be asked for. </summary>
    public void Save(bool forget = true)
    {
        if (!forget)
        {
            if (changed)
                Write();
            changed = false;
            return;
        }

        var stale = clips.Count > used.Count || pairs.Count > usedPairs.Count || kinds.Count > usedKinds.Count || alone.Count > usedAlone.Count;
        if (changed || stale)
        {
            foreach (var file in clips.Keys)
                if (!used.ContainsKey(file))
                    clips.TryRemove(file, out _);
            foreach (var pair in pairs.Keys)
                if (!usedPairs.ContainsKey(pair))
                    pairs.TryRemove(pair, out _);
            foreach (var key in kinds.Keys)
                if (!usedKinds.ContainsKey(key))
                    kinds.TryRemove(key, out _);
            foreach (var key in alone.Keys)
                if (!usedAlone.ContainsKey(key))
                    alone.TryRemove(key, out _);
            Write();
        }

        used.Clear();
        usedPairs.Clear();
        usedKinds.Clear();
        usedAlone.Clear();
        changed = false;
    }

    private void Write()
    {
        var made = new MemoryStream();
        using var to = new BinaryWriter(made, Encoding.UTF8);
        to.Write(Mark);
        to.Write(0ul);
        to.Write(clips.Count);
        foreach (var (file, known) in clips)
        {
            to.Write(file);
            to.Write(known.Size);
            to.Write(known.Changed);
            var facts = known.Facts;
            to.Write(facts.Why ?? "");
            to.Write(facts.Key);
            to.Write(facts.Seconds);
            to.Write(facts.Model);
            to.Write(facts.Shaft);
            to.Write(facts.ShaftMoves);
            to.Write(facts.Open);
            to.Write(facts.Seen);
            to.Write(facts.Stirs);
            to.Write(facts.Asked);
            to.Write(facts.Bones);
            to.Write(facts.Shape != null);
            facts.Shape?.Write(to);
        }

        to.Write(pairs.Count);
        foreach (var ((a, b), fit) in pairs)
        {
            to.Write(a);
            to.Write(b);
            to.Write(fit.Gap);
            to.Write(fit.Trunk);
            to.Write(fit.Same);
            to.Write(fit.Lead);
        }

        to.Write(Sorting);
        to.Write(kinds.Count);
        foreach (var (key, kind) in kinds)
        {
            to.Write(key);
            to.Write((byte)kind.Folder);
            to.Write((byte)kind.Ways);
            to.Write(kind.Plain);
        }

        if (!alone.IsEmpty)
        {
            to.Write(Looking);
            to.Write(alone.Count);
            foreach (var (key, signs) in alone)
            {
                to.Write(key);
                to.Write((ushort)signs);
            }
        }

        to.Flush();
        var bytes = made.ToArray();
        BitConverter.TryWriteBytes(bytes.AsSpan(8), Sum(bytes.AsSpan(16)));
        var beside = path + "." + Guid.NewGuid().ToString("N")[..8];
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(beside, bytes);
            File.Move(beside, path, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Then the files are opened once more the next time.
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

    /// <summary> Fowler, Noll and Vo's sum: enough to see that a file was not written to its end. </summary>
    private static ulong Sum(ReadOnlySpan<byte> bytes)
    {
        var sum = 14695981039346656037ul;
        foreach (var b in bytes)
            sum = (sum ^ b) * 1099511628211ul;
        return sum;
    }
}
