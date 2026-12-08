using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text;

namespace Entwine.Tests;

/// <summary>
/// A body for "Entwine.Tests.exe bench": every bone the engine looks for, laid out as on the game's own skeleton with
/// IVCS, and, when asked, as many bones as a body in the game really has, hanging where they hang there. Made from
/// the checks' own bodies it has 97 bones in its main skeleton; a body in the game has a few hundred (the user's own,
/// with nofflebones and YAS: 455, read from its skeleton file), and what moving a bone costs goes by that number.
/// </summary>
internal static class BenchBody
{
    /// <summary> How a body in the game is built, read from a skeleton file (.sklb): the bones' names and what each hangs on. </summary>
    internal sealed class Tree
    {
        public readonly List<string> Names = new();
        public readonly List<int> Parents = new();
        public string From = string.Empty;
    }

    /// <summary>
    /// How many bones hang below each of these on the user's own body (skl_c0801b0001.sklb of nofflebones + YAS, 455
    /// bones, 6.6 deep on average): what a made-up body is filled up to when no file is given. Innermost first.
    /// </summary>
    private static readonly (string Bone, int Below)[] GameLike =
    [
        ("j_oya_a_{s}", 4), ("j_hito_a_{s}", 6), ("j_naka_a_{s}", 6), ("j_kusu_a_{s}", 6), ("j_ko_a_{s}", 6),
        ("n_hte_{s}", 2), ("j_te_{s}", 47), ("j_ude_b_{s}", 58), ("j_ude_a_{s}", 67), ("j_sako_{s}", 73),
        ("j_mune_{s}", 7), ("j_kao", 24), ("j_kubi", 29), ("j_sebo_c", 191), ("j_sebo_b", 218), ("j_sebo_a", 235),
        ("j_asi_e_{s}", 11), ("j_asi_d_{s}", 14), ("j_asi_c_{s}", 17), ("j_asi_b_{s}", 20), ("j_asi_a_{s}", 29),
        ("j_kosi", 214), ("n_hara", 451), ("n_root", 454),
    ];

    /// <summary> How many bones a face and a head of hair have in the game, about; and a piece of gear with bones of its own. </summary>
    private const int FaceBones = 80, HairBones = 20, GearBones = 12;

    /// <summary> Which skeleton the bodies are made on: the checks' own size, or as many bones as in the game. </summary>
    public static bool Game;

    /// <summary> With <see cref="Game"/>: a body read from a file instead of the made-up one. </summary>
    public static Tree? Real;

    public static FakeCharacter Make(Vector3 position, float yaw, float scale = 1f)
    {
        var main = MainBones();
        if (Game)
            main = Real != null ? OnTree(main, Real) : Filled(main);

        var head = (short)main.IndexOf("j_kao");
        var face = Face(head);
        var hair = new FakePartial { ConnectedParent = head, ConnectedBone = 0 }.Add("j_kao", -1, 0, 1.40f, 0).Add("j_kami_a", 0, 0, 1.50f, -0.05f);
        if (!Game)
            return new FakeCharacter(position, yaw, scale, main, face, hair);

        Fill(face, "j_f_face", FaceBones - face.Bones.Count, "j_f_x");
        Fill(hair, "j_kami_a", HairBones - hair.Bones.Count, "j_ex_h");
        var gear = new FakePartial { ConnectedParent = (short)main.IndexOf("j_sebo_c"), ConnectedBone = 0 }.Add("j_sebo_c", -1, 0, 1.24f, 0);
        Fill(gear, "j_sebo_c", GearBones - 1, "j_ex_top");
        return new FakeCharacter(position, yaw, scale, main, face, hair, gear);
    }

    /// <summary> How many bones a body made now has, in its main skeleton and in all, and how deep the main one is on average. </summary>
    public static (int Main, int All, float Depth) Size()
    {
        using var body = Make(Vector3.Zero, 0f);
        var all = 0;
        foreach (var partial in body.Partials)
            all += partial.Bones.Count;

        var bones = body.Partials[0].Bones;
        var depth = 0;
        for (var i = 0; i < bones.Count; i++)
        {
            for (var p = bones[i].Parent; p >= 0; p = bones[p].Parent)
                depth++;
        }

        return (bones.Count, all, depth / (float)bones.Count);
    }

    /// <summary> Every bone of the main skeleton the engine looks for, hanging as in the game: the checks' own bodies put together. </summary>
    private static FakePartial MainBones()
    {
        var main = new FakePartial()
            .Add("n_root", -1, 0, 0, 0)
            .Add("n_hara", 0, 0, 0.90f, 0)
            .Add("j_kosi", 1, 0, 0.90f, 0)
            .Add("j_sebo_a", 1, 0, 1.00f, 0);
        main.Add("j_sebo_b", main.IndexOf("j_sebo_a"), 0, 1.12f, 0);
        main.Add("j_sebo_c", main.IndexOf("j_sebo_b"), 0, 1.24f, 0);
        main.Add("j_kubi", main.IndexOf("j_sebo_c"), 0, 1.30f, 0);
        main.Add("j_kao", main.IndexOf("j_kubi"), 0, 1.40f, 0);
        FakeCharacter.AddArms(main, "j_sebo_c");

        var hips = main.IndexOf("j_kosi");
        var chest = main.IndexOf("j_sebo_b");
        var belly = main.IndexOf("j_sebo_a");
        main.Add("j_mune_r", chest, -0.07f, 1.20f, 0.08f);
        main.Add("j_mune_l", chest, 0.07f, 1.20f, 0.08f);
        foreach (var (side, sign) in new[] { ("r", -1f), ("l", 1f) })
        {
            // The ring and little fingers' third joints, as a body with IVCS has them: three joints a finger.
            main.Add($"iv_kusu_c_{side}", main.IndexOf($"j_kusu_b_{side}"), sign * 0.247f, 0.680f, 0.028f);
            main.Add($"iv_ko_c_{side}", main.IndexOf($"j_ko_b_{side}"), sign * 0.247f, 0.700f, 0.012f);

            main.Add($"j_asi_a_{side}", hips, sign * 0.09f, 0.86f, 0f);
            var thigh = main.Bones.Count - 1;
            main.Add($"j_asi_b_{side}", thigh, sign * 0.10f, 0.48f, 0.01f);
            main.Add($"j_asi_c_{side}", main.Bones.Count - 1, sign * 0.10f, 0.46f, 0.0f);
            main.Add($"j_asi_d_{side}", main.Bones.Count - 1, sign * 0.10f, 0.08f, -0.01f);
            main.Add($"j_asi_e_{side}", main.Bones.Count - 1, sign * 0.10f, 0.01f, 0.08f);
            var toes = main.Bones.Count - 1;
            foreach (var (toe, at) in new[] { ("oya", 0.03f), ("hito", 0.015f), ("naka", 0f), ("kusu", -0.015f), ("ko", -0.03f) })
                main.Add($"iv_asi_{toe}_a_{side}", toes, sign * (0.10f - at), 0.01f, 0.10f);
            main.Add($"iv_shiri_{side}", hips, sign * 0.08f, 0.84f, -0.07f);
            main.Add($"iv_daitai_phys_{side}", thigh, sign * 0.095f, 0.70f, -0.05f);
            main.Add($"iv_inshin_{side}", hips, sign * 0.008f, 0.80f, 0.035f);
            main.Add($"iv_koumon_{side}", hips, sign * 0.002f, 0.82f, -0.055f);
            main.Add($"iv_fukubu_phys_{side}", belly, sign * 0.04f, 0.96f, 0.02f);
        }

        main.Add("iv_omanko", hips, 0, 0.80f, 0.03f);
        main.Add("iv_kuritto", hips, 0, 0.80f, 0.05f);
        main.Add("iv_koumon", hips, 0, 0.82f, -0.05f);
        main.Add("ya_fukubu_phys", hips, 0, 0.90f, 0f);
        main.Add("iv_fukubu_phys", belly, 0, 0.96f, 0.02f);

        main.Add("iv_ochinko_a", hips, 0, 0.85f, 0.050f);
        for (var i = 1; i < 6; i++)
            main.Add($"iv_ochinko_{(char)('a' + i)}", main.Bones.Count - 1, 0, 0.85f, 0.050f + 0.025f * i);
        main.Add("iv_kougan_l", main.IndexOf("iv_ochinko_a"), 0.02f, 0.83f, 0.06f);

        main.Add("n_sippo_a", hips, 0, 0.88f, -0.08f);
        for (var k = 1; k < 5; k++)
            main.Add($"n_sippo_{(char)('a' + k)}", main.Bones.Count - 1, 0, 0.88f - 0.03f * k, -0.08f - 0.09f * k);
        return main;
    }

    /// <summary> The face: jaw, tongue, cheeks, eyes, brows, lids, lips and ears. </summary>
    private static FakePartial Face(short head)
    {
        var face = new FakePartial { ConnectedParent = head, ConnectedBone = 0 }
            .Add("j_kao", -1, 0, 1.40f, 0).Add("j_f_face", 0, 0, 1.45f, 0.05f)
            .Add("j_f_ago", 1, 0, 1.43f, 0.02f)
            .Add("j_f_bero_01", 2, 0, 1.42f, 0.070f)
            .Add("j_f_bero_02", 3, 0, 1.42f, 0.085f)
            .Add("j_f_bero_03", 4, 0, 1.42f, 0.100f)
            .Add("j_f_hoho_l", 1, 0.045f, 1.44f, 0.07f)
            .Add("j_f_hoho_r", 1, -0.045f, 1.44f, 0.07f);
        foreach (var (side, sign) in new[] { ("l", 1f), ("r", -1f) })
        {
            face.Add($"j_f_mayu_{side}", 1, sign * 0.035f, 1.52f, 0.085f);
            face.Add($"j_f_mmayu_{side}", 1, sign * 0.012f, 1.515f, 0.09f);
            face.Add($"j_f_eye_{side}", 1, sign * 0.03f, 1.49f, 0.075f);
            face.Add($"j_f_mab_{side}", 1, sign * 0.03f, 1.49f, 0.08f);
            face.Add($"j_f_mabup_01_{side}", face.Bones.Count - 1, sign * 0.03f, 1.497f, 0.085f);
            face.Add($"j_f_mabdn_01_{side}", face.IndexOf($"j_f_mab_{side}"), sign * 0.03f, 1.483f, 0.084f);
            face.Add($"j_f_ulip_01_{side}", 1, sign * 0.008f, 1.425f, 0.095f);
            face.Add($"j_f_uslip_{side}", 1, sign * 0.022f, 1.42f, 0.088f);
            face.Add($"j_f_dlip_01_{side}", 2, sign * 0.008f, 1.41f, 0.093f);
            face.Add($"j_f_dslip_{side}", 1, sign * 0.022f, 1.414f, 0.086f);
            face.Add($"j_mimi_{side}", 1, sign * 0.075f, 1.47f, 0f);
        }

        return face;
    }

    // ---- as many bones as in the game ----

    /// <summary> The body filled up with bones the engine never asks for, until as many hang below each part as in the game. </summary>
    private static FakePartial Filled(FakePartial main)
    {
        foreach (var (pattern, below) in GameLike)
        {
            foreach (var side in pattern.Contains("{s}", StringComparison.Ordinal) ? new[] { "l", "r" } : [string.Empty])
            {
                var bone = pattern.Replace("{s}", side, StringComparison.Ordinal);
                Fill(main, bone, below - Below(main, main.IndexOf(bone)), $"nf_{bone}");
            }
        }

        return main;
    }

    /// <summary> Hangs so many more bones on one: two on the bone itself, then one on the second of those, over and over, each where the bone it hangs on is. </summary>
    private static void Fill(FakePartial partial, string on, int count, string name)
    {
        var anchor = partial.IndexOf(on);
        if (anchor < 0)
            return;

        var at = partial.Bones[anchor].Pos;
        for (var k = 0; k < count; k++)
            partial.Add($"{name}_{k}", k % 3 == 2 ? partial.Bones.Count - 1 : anchor, at.X, at.Y, at.Z);
    }

    private static int Below(FakePartial partial, int bone)
    {
        var count = 0;
        for (var i = 0; i < partial.Bones.Count; i++)
        {
            for (var p = partial.Bones[i].Parent; p >= 0; p = partial.Bones[p].Parent)
            {
                if (p == bone)
                {
                    count++;
                    break;
                }
            }
        }

        return count;
    }

    /// <summary>
    /// The body's bones in the order and on the bones a skeleton from the game has them: a bone the made-up body has
    /// too is where that has it, any other sits where the bone it hangs on is. Bones only the made-up body has come
    /// after, hanging as there.
    /// </summary>
    private static FakePartial OnTree(FakePartial made, Tree tree)
    {
        var real = new FakePartial();
        for (var i = 0; i < tree.Names.Count; i++)
        {
            var name = tree.Names[i];
            var parent = tree.Parents[i];
            var had = made.IndexOf(name);
            var at = had >= 0 ? made.Bones[had].Pos : parent >= 0 ? real.Bones[parent].Pos : Vector3.Zero;
            real.Add(name, parent, at.X, at.Y, at.Z);
            if (had >= 0)
                (real.Bones[^1].Rot, real.Bones[^1].Scale) = (made.Bones[had].Rot, made.Bones[had].Scale);
        }

        foreach (var bone in made.Bones)
        {
            if (real.IndexOf(bone.Name) >= 0)
                continue;

            var parent = bone.Parent >= 0 ? real.IndexOf(made.Bones[bone.Parent].Name) : -1;
            real.Add(bone.Name, parent, bone.Pos.X, bone.Pos.Y, bone.Pos.Z);
            (real.Bones[^1].Rot, real.Bones[^1].Scale) = (bone.Rot, bone.Scale);
        }

        return real;
    }

    /// <summary>
    /// Reads the bones' names and what each hangs on out of a skeleton file of the game (.sklb): in its Havok part the
    /// names stand one after another, each with its length before it, and just before them one number a bone for the
    /// bone it hangs on. Null when the file is not laid out that way.
    /// </summary>
    public static Tree? Read(string path)
    {
        var data = File.ReadAllBytes(path);
        var start = Find(data, "\fn_root"u8);
        if (start < 0)
            return null;

        var tree = new Tree { From = Path.GetFileName(path) };
        var at = start;
        while (at < data.Length)
        {
            var from = at;
            var length = Number(data, ref at);
            if (length <= 0 || length > 64 || at + length > data.Length)
            {
                at = from;
                break;
            }

            var plain = true;
            for (var k = 0; k < length && plain; k++)
                plain = data[at + k] is > 32 and < 127;
            if (!plain)
            {
                at = from;
                break;
            }

            tree.Names.Add(Encoding.ASCII.GetString(data, at, length));
            at += length;
        }

        // The numbers end a few bytes before the names begin, and none is as high as its own place in the list.
        var count = tree.Names.Count;
        for (var first = Math.Max(0, start - 3 * count - 8); first < start - count; first++)
        {
            tree.Parents.Clear();
            var read = first;
            for (var bone = 0; bone < count; bone++)
            {
                var parent = Number(data, ref read);
                if (parent >= bone || parent < -1)
                    break;

                tree.Parents.Add(parent);
            }

            if (tree.Parents.Count == count && tree.Parents[0] == -1 && start - read <= 6)
                return tree;
        }

        return null;
    }

    /// <summary> A number as Havok writes it: the sign in the lowest bit, six bits, then seven more for every byte with its highest bit set. </summary>
    private static int Number(byte[] data, ref int at)
    {
        var b = data[at++];
        var negative = (b & 1) != 0;
        var value = (b >> 1) & 0x3f;
        var shift = 6;
        while ((b & 0x80) != 0 && at < data.Length)
        {
            b = data[at++];
            value |= (b & 0x7f) << shift;
            shift += 7;
        }

        return negative ? -value : value;
    }

    private static int Find(byte[] data, ReadOnlySpan<byte> what) => data.AsSpan().IndexOf(what);
}
