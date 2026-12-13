using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Numerics;
using System.Text;

namespace Entwine.Deform;

/// <summary> The bones of a body as its skeleton has them at rest, in the body's own space: what a model's vertices are placed against. </summary>
internal sealed class BindPose
{
    private readonly Dictionary<string, int> index = new(StringComparer.Ordinal);
    private readonly List<string> names = new();
    private readonly List<int> parents = new();
    private readonly List<Vector3> at = new();
    private readonly List<(Quaternion Rot, Vector3 Scale)> turned = new();

    public int Count => names.Count;

    /// <summary> Adds a bone; its parent is the place in this list of the bone it hangs on, or -1. </summary>
    public void Add(string name, int parent, Vector3 position) => Add(name, parent, position, Quaternion.Identity, Vector3.One);

    /// <summary> As <see cref="Add(string, int, Vector3)"/>, with how the bone is turned and how large it is at rest, in the body's own space. </summary>
    public void Add(string name, int parent, Vector3 position, Quaternion rotation, Vector3 scale)
    {
        turned.Add((rotation, scale));
        if (string.IsNullOrEmpty(name) || index.ContainsKey(name))
        {
            names.Add(string.Empty);
            parents.Add(-1);
            at.Add(position);
            return;
        }

        index[name] = names.Count;
        names.Add(name);
        parents.Add(parent);
        at.Add(position);
    }

    /// <summary> A bone at rest, whole: where it is, how it is turned and how large. </summary>
    public bool TryGetRest(string name, out Xform rest)
    {
        rest = default;
        if (!index.TryGetValue(name, out var found))
            return false;

        var (rot, scale) = turned[found];
        var length = rot.LengthSquared();
        if (!(length > 0.9f && length < 1.1f) || !(MathF.Abs(scale.X) > 1e-4f && MathF.Abs(scale.Y) > 1e-4f && MathF.Abs(scale.Z) > 1e-4f))
            return false;

        rest = new Xform(at[found], Quaternion.Normalize(rot), scale);
        return rest.IsFinite;
    }

    public bool TryGet(string name, out Vector3 position)
    {
        if (index.TryGetValue(name, out var found))
        {
            position = at[found];
            return float.IsFinite(position.X + position.Y + position.Z);
        }

        position = default;
        return false;
    }

    /// <summary> The bone this one hangs on, or null. </summary>
    public string? ParentOf(string name)
    {
        if (!index.TryGetValue(name, out var found))
            return null;

        var parent = parents[found];
        return parent >= 0 && parent < names.Count && names[parent].Length > 0 ? names[parent] : null;
    }
}

/// <summary> The game's table of how a model made for one kind of body is reshaped to fit another (human.pbd). </summary>
internal sealed class RaceDeform
{
    /// <summary> Three rows of four: the new x, y and z from the old ones and 1. </summary>
    public readonly record struct Matrix(float M0, float M1, float M2, float M3, float M4, float M5, float M6, float M7, float M8, float M9, float M10, float M11)
    {
        public static readonly Matrix Same = new(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0);

        public Vector3 Apply(Vector3 p) => new(
            p.X * M0 + p.Y * M1 + p.Z * M2 + M3,
            p.X * M4 + p.Y * M5 + p.Z * M6 + M7,
            p.X * M8 + p.Y * M9 + p.Z * M10 + M11);
    }

    /// <summary> One step: from a kind of body to one that derives from it. </summary>
    public sealed class Step
    {
        public readonly Dictionary<string, Matrix> Bones = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Matrix> resolved = new(StringComparer.Ordinal);

        /// <summary> The matrix for a bone: its own, or that of the nearest bone above it that has one, or none at all. </summary>
        public Matrix For(string bone, BindPose? skeleton)
        {
            if (Bones.TryGetValue(bone, out var own))
                return own;

            lock (resolved)
            {
                if (resolved.TryGetValue(bone, out var known))
                    return known;
            }

            var found = Matrix.Same;
            var above = skeleton?.ParentOf(bone);
            for (var guard = 0; above != null && guard < 64; guard++)
            {
                if (Bones.TryGetValue(above, out found))
                    break;

                found = Matrix.Same;
                above = skeleton!.ParentOf(above);
            }

            lock (resolved)
                resolved[bone] = found;
            return found;
        }
    }

    private readonly Dictionary<ushort, (int Link, Step? Step)> kinds = new();
    private readonly List<(ushort Parent, ushort Entry)> links = new();
    private readonly List<ushort> entryKind = new();

    /// <summary> How many kinds of body the table knows. </summary>
    public int Count => kinds.Count;

    /// <summary> True for a kind of body the table has an entry for. </summary>
    public bool Knows(ushort kind) => kinds.ContainsKey(kind);

    public static RaceDeform? Parse(byte[]? data, out string why)
    {
        why = string.Empty;
        if (data == null || data.Length < 4)
        {
            why = "not a deformer table (too short)";
            return null;
        }

        try
        {
            var table = new RaceDeform();
            var count = BinaryPrimitives.ReadInt32LittleEndian(data);
            if (count <= 0 || count > 1024 || 4 + (long)count * 20 > data.Length)
            {
                why = "not a deformer table";
                return null;
            }

            var offsets = new int[count];
            for (var i = 0; i < count; i++)
            {
                var entry = data.AsSpan(4 + i * 12, 12);
                var kind = BinaryPrimitives.ReadUInt16LittleEndian(entry);
                var link = BinaryPrimitives.ReadUInt16LittleEndian(entry[2..]);
                offsets[i] = BinaryPrimitives.ReadInt32LittleEndian(entry[4..]);
                table.entryKind.Add(kind);
                table.kinds[kind] = (link, null);
            }

            var linksAt = 4 + count * 12;
            for (var i = 0; i < count; i++)
            {
                var link = data.AsSpan(linksAt + i * 8, 8);
                table.links.Add((BinaryPrimitives.ReadUInt16LittleEndian(link), BinaryPrimitives.ReadUInt16LittleEndian(link[6..])));
            }

            for (var i = 0; i < count; i++)
            {
                var start = offsets[i];
                if (start == 0)
                    continue;

                var bones = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(start, 4));
                if (bones < 0 || bones > 4096)
                {
                    why = "a deformer table that does not fit together";
                    return null;
                }

                var matrices = start + 4 + bones * 2 + bones * 2 % 4;
                var step = new Step();
                for (var b = 0; b < bones; b++)
                {
                    var nameAt = start + BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(start + 4 + b * 2, 2));
                    var end = nameAt;
                    while (end < data.Length && data[end] != 0)
                        end++;

                    var at = matrices + b * 48;
                    float F(int k) => BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(at + k * 4, 4));
                    step.Bones[Encoding.UTF8.GetString(data, nameAt, end - nameAt)] = new Matrix(F(0), F(1), F(2), F(3), F(4), F(5), F(6), F(7), F(8), F(9), F(10), F(11));
                }

                var kind = table.entryKind[i];
                table.kinds[kind] = (table.kinds[kind].Link, step);
            }

            return table;
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or IndexOutOfRangeException or ArgumentException or OverflowException)
        {
            why = "the deformer table is cut short or damaged";
            return null;
        }
    }

    /// <summary> The steps that take a model made for one kind of body to another, in the order they are applied. </summary>
    public IReadOnlyList<Step>? Chain(ushort from, ushort to)
    {
        var steps = new List<Step>();
        var now = to;
        for (var guard = 0; now != from; guard++)
        {
            if (guard > 16 || !kinds.TryGetValue(now, out var kind) || kind.Step == null || kind.Link < 0 || kind.Link >= links.Count)
                return null;

            steps.Add(kind.Step);
            var parent = links[kind.Link].Parent;
            if (parent == ushort.MaxValue || parent >= links.Count)
                return null;

            var entry = links[parent].Entry;
            if (entry >= entryKind.Count)
                return null;

            now = entryKind[entry];
        }

        steps.Reverse();
        return steps;
    }

    /// <summary> The kind of body a model file was made for, from its name: the four digits after a "c" that no letter stands before. </summary>
    public static ushort KindIn(string? path)
    {
        if (string.IsNullOrEmpty(path))
            return 0;

        var slash = Math.Max(path.LastIndexOf('/'), path.LastIndexOf('\\'));
        for (var pass = 0; pass < 2; pass++)
        {
            var from = pass == 0 ? slash + 1 : 0;
            var to = pass == 0 ? path.Length : slash + 1;
            for (var i = from; i + 4 < to; i++)
            {
                if (path[i] != 'c' || (i > 0 && char.IsLetter(path[i - 1])))
                    continue;

                var value = 0;
                var digits = 0;
                while (digits < 4 && i + 1 + digits < to && char.IsAsciiDigit(path[i + 1 + digits]))
                    value = value * 10 + (path[i + 1 + digits++] - '0');

                if (digits == 4 && (i + 5 >= to || !char.IsAsciiDigit(path[i + 5])) && value is > 0 and < 10000)
                    return (ushort)value;
            }
        }

        return 0;
    }
}
