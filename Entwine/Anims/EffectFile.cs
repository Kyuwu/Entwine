using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Entwine.Anims;

/// <summary> What an effect file (.avfx) says about itself: which attach points its parts go to and how long they last, the pictures it needs, and the sounds it makes. Numbers are written into copies
/// in place, and nothing moves. </summary>
internal sealed class EffectFile
{
    /// <summary> A file is no larger than this. </summary>
    public const long Largest = 32L << 20;
    private const float PerSecond = 30f;

    /// <summary> One part that is shown: from when to when in seconds, by which binder (-1 for none), and where its switch is in the file. </summary>
    private readonly record struct Item(float From, float To, int Binder, int Emitter, bool On, int SwitchAt, bool Counts, int Lights = -1)
    {
        /// <summary> It throws something out, or lights something up. </summary>
        public bool Shows => On && Counts && (Emitter >= 0 || Lights >= 0);
    }

    private readonly byte[] bytes;
    private readonly List<int> points = [];

    /// <summary> How long each binder holds on, in seconds. </summary>
    private readonly List<float> holds = [];

    /// <summary> Where a binder holds on to a target, and not to whoever makes the effect. </summary>
    private readonly List<int> targets = [];

    /// <summary> For the offline checks: a part of it holds on to a target. </summary>
    internal bool OnTarget => targets.Count > 0;
    private readonly List<Item> items = [];
    private readonly List<(string Name, int Index, int IndexAt)> emitters = [];

    /// <summary> The pictures and sound files it names, and where each name is. </summary>
    public List<(string Path, int At, int Room)> Names { get; } = [];

    private EffectFile(byte[] file) => bytes = file;

    public static EffectFile Read(byte[] file)
    {
        if (file.Length < 16 || BinaryPrimitives.ReadUInt32LittleEndian(file) != 0x41564658)
            throw new InvalidDataException("no effect file");

        var made = new EffectFile(file);
        foreach (var (name, at, size) in Blocks(file, 8, file.Length))
        {
            switch (name)
            {
                case "Bind":
                    made.points.Add(PointOf(file, at, size));
                    made.Target(at, size);
                    made.holds.Add(Blocks(file, at, at + size).Where(b => b is { Name: "Life", Size: 4 }).Select(b => Int(file, b.At) / PerSecond).FirstOrDefault(s => s > 0f, float.PositiveInfinity));
                    break;
                case "Emit": made.Emitter(at, size); break;
                case "TmLn": made.Timeline(at, size); break;
                case "Tex": made.Name(at, size); break;
            }
        }

        return made;
    }

    /// <summary> The attach point a binder goes to, or -1 for the feet. </summary>
    private static int PointOf(byte[] file, int at, int size)
    {
        foreach (var (name, from, length) in Blocks(file, at, at + size))
        {
            if (name is not ("PrpS" or "Prp1" or "PrpG" or "Prp2"))
                continue;
            var (kind, point) = (0, -1);
            foreach (var (what, where, four) in Blocks(file, from, from + length))
            {
                if (four == 4 && what == "BPTP")
                    kind = Int(file, where);
                else if (four == 4 && what == "BPID")
                    point = Int(file, where);
            }

            // Only the third kind goes by the number; the others are the feet and the ground under them.
            return kind == 3 ? point : -1;
        }

        return -1;
    }

    /// <summary> In all four of a binder's settings: 0 is whoever makes the effect, 1 their target. </summary>
    private void Target(int at, int size)
    {
        foreach (var (name, from, length) in Blocks(bytes, at, at + size))
        {
            if (name is "PrpS" or "Prp1" or "PrpG" or "Prp2")
                targets.AddRange(Blocks(bytes, from, from + length).Where(b => b is { Name: "BPT", Size: 4 } && Int(bytes, b.At) != 0).Select(b => b.At));
        }
    }

    private void Emitter(int at, int size)
    {
        var (name, index, indexAt) = (string.Empty, -1, -1);
        foreach (var (what, where, length) in Blocks(bytes, at, at + size))
        {
            if (what == "SdNm" && length > 5)
                name = Name(where, length);
            else if (what == "SdNo" && length == 4)
                (index, indexAt) = (Int(bytes, where), where);
        }

        emitters.Add((name, index, indexAt));
    }

    private string Name(int at, int size)
    {
        var end = Array.IndexOf(bytes, (byte)0, at, size);
        var path = Encoding.ASCII.GetString(bytes, at, (end < 0 ? at + size : end) - at).Replace('\\', '/').ToLowerInvariant();
        if (path.Length > 0)
            Names.Add((path, at, end < 0 ? size : end - at));
        return path;
    }

    /// <summary> Every list of parts repeats the ones before it: only the last one counts, and a switch is set in all of them. </summary>
    private void Timeline(int at, int size)
    {
        var lists = Blocks(bytes, at, at + size).Where(b => b.Name == "Item").ToArray();
        for (var l = 0; l < lists.Length; l++)
        {
            var now = new Item(0f, 0f, -1, -1, false, -1, l == lists.Length - 1);
            foreach (var (what, where, length) in Blocks(bytes, lists[l].At, lists[l].At + lists[l].Size))
            {
                if (length != 4)
                    continue;
                if (what == "bEna" && now.SwitchAt >= 0)
                {
                    items.Add(now);
                    now = now with { From = 0f, To = 0f, Binder = -1, Emitter = -1, Lights = -1 };
                }

                var value = Int(bytes, where);
                now = what switch
                {
                    "bEna" => now with { On = value != 0, SwitchAt = where },
                    "StTm" => now with { From = value / PerSecond },
                    "EdTm" => now with { To = value < 0 ? float.PositiveInfinity : value / PerSecond },
                    "BdNo" => now with { Binder = value },
                    "EmNo" => now with { Emitter = value },
                    "EfNo" => now with { Lights = value },
                    _ => now,
                };
            }

            if (now.SwitchAt >= 0)
                items.Add(now);
        }
    }

    private int PointBy(in Item item) => item.Binder >= 0 && item.Binder < points.Count ? points[item.Binder] : -1;

    /// <summary> The attach points its parts go to, each once. </summary>
    public int[] Points => items.Where(i => i.Shows).Select(i => PointBy(i)).Distinct().Take(6).ToArray();

    /// <summary> How long what goes to one of them lasts, in seconds, with a moment for what still flies; infinity for one that does not end by itself. </summary>
    public float SecondsAt(int point)
    {
        var to = items.Where(i => i.Shows && PointBy(i) == point).Select(i => i.To).DefaultIfEmpty(0f).Max();
        return to > 60f ? float.PositiveInfinity : to + 2f;
    }

    /// <summary> When it is over, in seconds: a part without an end of its own is over with what holds it to the body, as a status over a head is. Infinity where that has no end either. </summary>
    public float Ends => items.Where(i => i.Shows).Select(i => float.IsFinite(i.To) ? i.To : i.Binder >= 0 && i.Binder < holds.Count ? i.From + holds[i.Binder] : float.PositiveInfinity).DefaultIfEmpty(0f).Max();

    /// <summary> The sounds it makes: when, which file, and which of the sounds in it. </summary>
    public IEnumerable<(float At, string Path, int Index)> Sounds => items.Where(i => i is { On: true, Counts: true } && i.Emitter >= 0 && i.Emitter < emitters.Count)
        .Select(i => (i.From, emitters[i.Emitter].Name, emitters[i.Emitter].Index)).Where(s => s.Name.EndsWith(".scd", StringComparison.Ordinal) && s.Index >= 0);

    /// <summary> A copy, silent and with other names for the files it needs, each just as long as the one before. All else is as it was, for the game to put on somebody. </summary>
    public byte[] Copy(IReadOnlyDictionary<string, string> names)
    {
        var copy = (byte[])bytes.Clone();
        foreach (var emitter in emitters)
        {
            if (emitter.IndexAt >= 0)
                BinaryPrimitives.WriteInt32LittleEndian(copy.AsSpan(emitter.IndexAt), -1);
        }

        foreach (var (path, at, room) in Names)
        {
            if (names.TryGetValue(path, out var other) && other.Length == room)
                Encoding.ASCII.GetBytes(other, copy.AsSpan(at, room));
        }

        return copy;
    }

    /// <summary> The same with only what goes to one attach point, to stand in the world by itself. </summary>
    public byte[] Copy(int point, IReadOnlyDictionary<string, string> names)
    {
        var copy = Copy(names);
        foreach (var item in items)
        {
            if (item.On && PointBy(item) != point)
                BinaryPrimitives.WriteInt32LittleEndian(copy.AsSpan(item.SwitchAt), 0);
        }

        // An effect that stands in the world by itself has no target.
        foreach (var target in targets)
            BinaryPrimitives.WriteInt32LittleEndian(copy.AsSpan(target), 0);
        return copy;
    }

    private static int Int(byte[] file, int at) => BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(at));

    /// <summary> The blocks in a part of the file, each with a name of up to four letters, written backwards. </summary>
    private static IEnumerable<(string Name, int At, int Size)> Blocks(byte[] file, int from, int to)
    {
        for (var at = from; at + 8 <= to;)
        {
            var size = Int(file, at + 4);
            if (size < 0 || size > to - at - 8)
                yield break;
            var name = string.Concat(new[] { file[at + 3], file[at + 2], file[at + 1], file[at] }.Where(b => b != 0).Select(b => (char)b));
            yield return (name, at + 8, size);
            at += 8 + ((size + 3) & ~3);
        }
    }
}
