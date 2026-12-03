using System;
using System.Collections.Generic;

namespace Entwine.Bones;

/// <summary> Rough kinds of bone, for showing fewer of them at a time. </summary>
internal enum BoneGroup
{
    Body,
    Ivcs,
    Face,
    Hair,
    Other,
}

/// <summary>
/// A character's bones as names and who hangs on whom, with the reasoning that turns a click on the body into a
/// usable setup: the chain below a bone, the arm above a hand. No game types, so it can be tested offline.
/// </summary>
internal sealed class BoneTree
{
    public readonly struct Node
    {
        public readonly string Name;
        public readonly int Partial;
        public readonly int Index;

        /// <summary> Position of the parent in this tree, or -1. </summary>
        public readonly int Parent;

        public readonly BoneGroup Group;

        public Node(string name, int partial, int index, int parent)
        {
            Name = name;
            Partial = partial;
            Index = index;
            Parent = parent;
            Group = Classify(name, partial);
        }
    }

    private readonly List<Node> nodes = new();
    private readonly Dictionary<string, int> byName = new(StringComparer.Ordinal);

    public int Count => nodes.Count;

    public Node this[int node] => nodes[node];

    public int Add(string name, int partial, int index, int parent)
    {
        nodes.Add(new Node(name, partial, index, parent));

        // Face and hair skeletons repeat the bone they hang on; the first one seen is the real one.
        byName.TryAdd(name, nodes.Count - 1);
        return nodes.Count - 1;
    }

    /// <summary> The bone with this name, or -1. </summary>
    public int Find(string name) => byName.TryGetValue(name, out var node) ? node : -1;

    /// <summary> True for the copy of a bone that a face or hair skeleton carries of the bone it hangs on. </summary>
    public bool IsRepeat(int node) => Find(nodes[node].Name) != node;

    public bool IsDescendant(int node, int ancestor)
    {
        var guard = 0;
        for (var k = nodes[node].Parent; k >= 0 && guard++ < 512; k = nodes[k].Parent)
        {
            if (k == ancestor)
                return true;
        }

        return false;
    }

    /// <summary>
    /// The bones from one down to the other, whichever of the two is higher up, both included.
    /// Null when neither hangs below the other: such bones cannot form one chain.
    /// </summary>
    public List<int>? PathDown(int a, int b)
    {
        if (a == b)
            return [a];

        int top, bottom;
        if (IsDescendant(b, a))
        {
            top = a;
            bottom = b;
        }
        else if (IsDescendant(a, b))
        {
            top = b;
            bottom = a;
        }
        else
        {
            return null;
        }

        var path = new List<int>();
        for (var k = bottom; k != top; k = nodes[k].Parent)
            path.Add(k);
        path.Add(top);
        path.Reverse();
        return path;
    }

    /// <summary>
    /// The chain a bone starts, by the game's naming: iv_ochinko_a is followed by iv_ochinko_b, then _c, and so on,
    /// with a trailing _l or _r kept. A bone that does not follow that pattern is a chain of one.
    /// </summary>
    public List<int> AutoChain(int start)
    {
        var chain = new List<int> { start };
        var current = start;
        while (chain.Count < 16)
        {
            var next = NextInSeries(nodes[current].Name);
            if (next == null)
                break;

            var found = Find(next);
            if (found < 0 || !IsDescendant(found, current))
                break;

            chain.Add(found);
            current = found;
        }

        return chain;
    }

    /// <summary>
    /// "stem_a" gives "stem_b", "stem_01" gives "stem_02", and a trailing _l or _r is kept; anything else gives null.
    /// </summary>
    public static string? NextInSeries(string name)
    {
        var side = string.Empty;
        var core = name;
        if (core.EndsWith("_l", StringComparison.Ordinal) || core.EndsWith("_r", StringComparison.Ordinal))
        {
            side = core[^2..];
            core = core[..^2];
        }

        // Numbered series, as the face bones use: j_f_bero_01, _02, _03.
        if (core.Length >= 4 && core[^3] == '_' && char.IsAsciiDigit(core[^2]) && char.IsAsciiDigit(core[^1]))
        {
            var number = (core[^2] - '0') * 10 + (core[^1] - '0');
            return number >= 99 ? null : string.Concat(core.AsSpan(0, core.Length - 2), (number + 1).ToString("00"), side);
        }

        if (core.Length < 3 || core[^2] != '_')
            return null;

        var letter = core[^1];
        if (letter < 'a' || letter >= 'z')
            return null;

        return string.Concat(core.AsSpan(0, core.Length - 1), ((char)(letter + 1)).ToString(), side);
    }

    /// <summary>
    /// The arm that ends in a hand: the forearm and the upper arm above it, skipping the game's helper bones
    /// (their names start with n_), and a bone in the palm to aim with. False when there are no two bones above.
    /// </summary>
    public bool ArmFor(int hand, out int upper, out int lower, out int grip)
    {
        upper = lower = grip = -1;

        var guard = 0;
        for (var k = nodes[hand].Parent; k >= 0 && guard++ < 512; k = nodes[k].Parent)
        {
            if (nodes[k].Partial != nodes[hand].Partial)
                break;
            if (nodes[k].Name.StartsWith("n_", StringComparison.Ordinal))
                continue;

            if (lower < 0)
            {
                lower = k;
            }
            else
            {
                upper = k;
                break;
            }
        }

        if (upper < 0)
            return false;

        // The middle finger's first bone lies in line with the palm; failing that, any finger will do.
        var fallback = -1;
        for (var i = 0; i < nodes.Count; i++)
        {
            if (nodes[i].Parent != hand)
                continue;

            var name = nodes[i].Name;
            if (name.StartsWith("j_naka_a", StringComparison.Ordinal))
            {
                grip = i;
                break;
            }

            if (fallback < 0 && name.StartsWith("j_", StringComparison.Ordinal))
                fallback = i;
        }

        if (grip < 0)
            grip = fallback;
        return true;
    }

    /// <summary> True when every bone hangs somewhere below the one before it. </summary>
    public bool IsChain(IReadOnlyList<int> ordered)
    {
        for (var i = 1; i < ordered.Count; i++)
        {
            if (!IsDescendant(ordered[i], ordered[i - 1]))
                return false;
        }

        return true;
    }

    /// <summary> Bones added by the IVCS skeleton and its Yet Another additions. </summary>
    public static bool IsIvcs(string name)
        => name.StartsWith("iv_", StringComparison.Ordinal) || name.StartsWith("ya_", StringComparison.Ordinal);

    public static BoneGroup Classify(string name, int partial)
    {
        if (IsIvcs(name))
            return BoneGroup.Ivcs;
        if (name.StartsWith("j_f_", StringComparison.Ordinal))
            return BoneGroup.Face;
        if (name.StartsWith("j_kami", StringComparison.Ordinal) || name.StartsWith("j_ex_h", StringComparison.Ordinal))
            return BoneGroup.Hair;

        foreach (var prefix in BodyPrefixes)
        {
            if (name.StartsWith(prefix, StringComparison.Ordinal))
                return BoneGroup.Body;
        }

        return BoneGroup.Other;
    }

    private static readonly string[] BodyPrefixes =
    [
        "n_root", "n_hara", "j_kosi", "j_sebo", "j_kubi", "j_kao", "j_ago", "j_mune", "j_sako", "j_ude", "j_te",
        "j_oya", "j_hito", "j_naka", "j_kusu", "j_ko_", "j_asi", "n_sippo",
    ];
}
