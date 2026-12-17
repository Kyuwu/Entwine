using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Cum;
using ModelChara = Lumina.Excel.Sheets.ModelChara;

namespace Entwine.Tests;

/// <summary>
/// The cum stand-in's skeleton file: Havok's tagfile read and written back byte for byte, the host's skeleton from the game, and the
/// built file with its 256 cum bones. A made-up skeleton is checked always; the game's own files where the game is on this computer.
/// </summary>
internal static class CumSkeletonTests
{
    public static void Run(T t)
    {
        var madeUp = MadeUpSklb(5);
        MadeUp(t, madeUp);
        Corrupt(t, "made-up", madeUp);
        TurnedRoot(t);
        Limits(t);

        if (GameInstall.Data == null)
        {
            Console.WriteLine("note  cum skeleton: the game was not found on this computer, so its own skeletons were not checked");
            return;
        }

        Reference(t);
        var host = Host(t);
        if (host == null)
            return;

        Built(t, host);
        EveryMonster(t);
        Corrupt(t, "host", host);
    }

    // ---- a made-up skeleton, laid out as the game's ----

    /// <summary> A root that rests 30 degrees turned and moved, as no game skeleton has it so far. </summary>
    private static readonly QsTransform RootRest = new(new Vector4(0.1f, 0.2f, -0.3f, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 6f), Vector4.One);

    private static HkTagfile MadeUpTagfile(int count, bool turnedRoot = false)
    {
        var file = new HkTagfile { Version = 3 };
        HkClass Add(string name, int version, HkClass? parent, params HkMember[] members)
        {
            var type = new HkClass { Name = name, Version = version, Parent = parent };
            type.Members.AddRange(members);
            file.Classes.Add(type);
            file.Order.Add(file.Classes.Count);
            return type;
        }

        HkMember M(string name, int type, string? className = null) => new(name, type, 0, className);
        const int A = HkTagfile.ArrayFlag;

        var rootType = Add("hkRootLevelContainer", 0, null, M("namedVariants", A | HkTagfile.Struct, "hkRootLevelContainerNamedVariant"));
        var variantType = Add("hkRootLevelContainerNamedVariant", 1, null, M("name", HkTagfile.CString), M("className", HkTagfile.CString),
            M("variant", HkTagfile.Object, "hkReferencedObject"));
        var baseType = Add("hkBaseObject", 0, null);
        var referenced = Add("hkReferencedObject", 0, baseType, M("memSizeAndFlags", HkTagfile.Void), M("referenceCount", HkTagfile.Void));
        var containerType = Add("hkaAnimationContainer", 1, referenced, M("skeletons", A | HkTagfile.Object, "hkaSkeleton"),
            M("animations", A | HkTagfile.Object, "hkaAnimation"));
        var skeletonType = Add("hkaSkeleton", 3, referenced, M("name", HkTagfile.CString), M("parentIndices", A | HkTagfile.Int),
            M("bones", A | HkTagfile.Struct, "hkaBone"), M("referencePose", A | HkTagfile.Vec12), M("referenceFloats", A | HkTagfile.Real),
            M("floatSlots", A | HkTagfile.CString), M("localFrames", A | HkTagfile.Struct, "hkaSkeletonLocalFrameOnBone"));
        var boneType = Add("hkaBone", 0, null, M("name", HkTagfile.CString), M("lockTranslation", HkTagfile.Byte));
        Add("hkaSkeletonLocalFrameOnBone", 0, null, M("localFrame", HkTagfile.Object, "hkLocalFrame"), M("boneIndex", HkTagfile.Int));

        HkObject Top(HkClass type)
        {
            var obj = new HkObject(type) { Tag = 4 };
            file.Objects.Add(obj);
            file.Order.Add(-file.Objects.Count);
            return obj;
        }

        var root = Top(rootType);
        var variant = new HkObject(variantType);
        variant.Set("name", "Merged Animation Container");
        variant.Set("className", "hkaAnimationContainer");
        variant.Set("variant", new HkRef(2));
        root.Set("namedVariants", new HkArray { Count = 1, Items = new[] { variant } });

        var container = Top(containerType);
        container.Set("skeletons", new HkArray { Count = 1, Items = new[] { new HkRef(3) } });

        var skeleton = Top(skeletonType);
        skeleton.Set("name", "skeleton");
        var parents = new long[count];
        var bones = new HkObject[count];
        var pose = new float[12 * count];
        for (var i = 0; i < count; i++)
        {
            parents[i] = i - 1;
            bones[i] = new HkObject(boneType);
            bones[i].Set("name", i == 0 ? "n_root" : $"j_made_{i}");
            bones[i].Set("lockTranslation", (byte)(i == 1 ? 1 : 0));
            pose.AsSpan(12 * i, 12).Fill(0f);
            pose[12 * i + 1] = 0.1f * i;
            pose[12 * i + 7] = 1f;
            pose.AsSpan(12 * i + 8, 3).Fill(1f);
        }

        if (turnedRoot)
        {
            var (move, turn) = (RootRest.Translation, RootRest.Rotation);
            (pose[0], pose[1], pose[2], pose[3]) = (move.X, move.Y, move.Z, 0f);
            (pose[4], pose[5], pose[6], pose[7]) = (turn.X, turn.Y, turn.Z, turn.W);
        }

        skeleton.Set("parentIndices", new HkArray { Count = count, Items = parents });
        skeleton.Set("bones", new HkArray { Count = count, Items = bones });
        skeleton.Set("referencePose", new HkArray { Count = count, Items = pose });
        skeleton.Set("referenceFloats", new HkArray { Count = 1, Items = new[] { 0.5f } });
        skeleton.Set("floatSlots", new HkArray { Count = 1, Items = new string?[] { "slot" } });
        return file;
    }

    /// <summary> A made-up skeleton file: the header with two animation layers as the game's monsters have them (the root alone, then the rest), then the tagfile. </summary>
    internal static byte[] MadeUpSklb(int count, bool turnedRoot = false)
    {
        var havok = MadeUpTagfile(count, turnedRoot).Write();
        var head = new byte[0x60];
        "blks0031"u8.CopyTo(head);
        BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(0x08), 0x30);
        BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(0x0C), head.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(head.AsSpan(0x14), 0x10000 | 9999);
        var layers = head.AsSpan(0x30);
        "hpla"u8.CopyTo(layers);
        BinaryPrimitives.WriteUInt16LittleEndian(layers[4..], 2);
        BinaryPrimitives.WriteUInt16LittleEndian(layers[6..], 10);
        BinaryPrimitives.WriteUInt16LittleEndian(layers[8..], 18);
        BinaryPrimitives.WriteUInt32LittleEndian(layers[10..], 0);
        BinaryPrimitives.WriteUInt16LittleEndian(layers[14..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(layers[16..], 0);
        BinaryPrimitives.WriteUInt32LittleEndian(layers[18..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(layers[22..], (ushort)(count - 1));
        for (var i = 1; i < count; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(layers[(24 + 2 * (i - 1))..], (ushort)i);
        return [.. head, .. havok];
    }

    /// <summary> Havok's numbers in a tagfile: the sign in the lowest bit, six bits, then seven bits a byte. </summary>
    private static void Number(List<byte> into, long value)
    {
        var magnitude = (ulong)Math.Abs(value);
        var first = (int)((magnitude & 0x3F) << 1) | (value < 0 ? 1 : 0);
        magnitude >>= 6;
        into.Add((byte)(first | (magnitude != 0 ? 0x80 : 0)));
        while (magnitude != 0)
        {
            var next = (int)(magnitude & 0x7F);
            magnitude >>= 7;
            into.Add((byte)(next | (magnitude != 0 ? 0x80 : 0)));
        }
    }

    /// <summary> Broken tagfiles that once got past the reader: a string named by a place far out of range, and a class with too many members. </summary>
    private static void Limits(T t)
    {
        List<byte> Start()
        {
            var bytes = new List<byte>(HkTagfile.Magic.ToArray());
            Number(bytes, 1);
            Number(bytes, 3);
            Number(bytes, 2);
            return bytes;
        }

        var far = Start();
        Number(far, int.MinValue);
        Number(far, 7);
        t.Check("tagfile: a class name given as string number -2147483648 is refused cleanly", Throws(() => HkTagfile.Read(far.ToArray())));

        var farther = Start();
        Number(farther, long.MinValue + 1);
        t.Check("tagfile: ...and one past what a number can say", Throws(() => HkTagfile.Read(farther.ToArray())));

        var wide = Start();
        Number(wide, 1);
        wide.Add((byte)'x');
        Number(wide, 0);
        Number(wide, 0);
        Number(wide, 5000);
        wide.AddRange(new byte[20_000]);
        t.Check("tagfile: a class of 5000 members is refused", Throws(() => HkTagfile.Read(wide.ToArray())));
    }

    /// <summary> A root that rests turned and moved: the cum bones' rest undoes it, so they still rest on nothing in the model's space. </summary>
    private static void TurnedRoot(T t)
    {
        var sklb = MadeUpSklb(4, turnedRoot: true);
        var built = CumSkeleton.Build(sklb);
        CheckBuilt(t, "made-up, root turned", sklb, built);
        var skeleton = HavokSkeleton.Read(HkTagfile.Read(SklbFile.Read(built).Havok));
        var rest = skeleton.ReferencePose[4];
        var undone = RootRest.Then(rest);
        t.Check("made-up, root turned: a cum bone's own rest is the root's undone",
            Vector4.Distance(undone.Translation, Vector4.Zero) < 1e-5f && MathF.Abs(Quaternion.Dot(undone.Rotation, Quaternion.Identity)) > 1f - 1e-6f
            && rest.Rotation != Quaternion.Identity);
    }

    private static void MadeUp(T t, byte[] sklb)
    {
        var file = SklbFile.Read(sklb);
        var tag = HkTagfile.Read(file.Havok);
        t.Check("made-up: the tagfile reads back to the same bytes", tag.Write().AsSpan().SequenceEqual(file.Havok) && tag.Length == file.Havok.Length);

        var skeleton = HavokSkeleton.Read(tag);
        t.Check("made-up: bones, parents, rest poses, float slots and the named variant read back",
            skeleton.Bones.Length == 5 && skeleton.Bones[1] == new HkBone("j_made_1", true) && skeleton.Parents.SequenceEqual([-1, 0, 1, 2, 3])
            && MathF.Abs(skeleton.ReferencePose[4].Translation.Y - 0.4f) < 1e-6f && skeleton.ReferenceFloats.SequenceEqual([0.5f])
            && skeleton.FloatSlots.SequenceEqual(["slot"]) && skeleton.Name == "skeleton" && skeleton.Skeletons == 1
            && skeleton.Variants.SequenceEqual([("Merged Animation Container", "hkaAnimationContainer")]));

        var built = CumSkeleton.Build(sklb);
        CheckBuilt(t, "made-up", sklb, built);
        t.Check("made-up: building is the same every time", CumSkeleton.Build(sklb).AsSpan().SequenceEqual(built));
        t.Check("made-up: a skeleton that has the cum bones already is refused", Throws(() => CumSkeleton.Build(built)));
        var again = HavokSkeleton.Read(HkTagfile.Read(SklbFile.Read(built).Havok));
        var plain = again.ReferencePose.Skip(5).All(r => BitConverter.SingleToInt32Bits(r.Translation.X) == 0 && BitConverter.SingleToInt32Bits(r.Translation.Y) == 0
            && BitConverter.SingleToInt32Bits(r.Translation.Z) == 0 && BitConverter.SingleToInt32Bits(r.Rotation.X) == 0 && BitConverter.SingleToInt32Bits(r.Rotation.Y) == 0
            && BitConverter.SingleToInt32Bits(r.Rotation.Z) == 0 && r.Rotation.W == 1f);
        t.Check("made-up: on a root at rest the cum bones rest at plain zeros (no -0)", plain);
        t.Check("made-up: the host's float slots and lock on translation stay", again.FloatSlots.SequenceEqual(["slot"]) && again.Bones[1].LockTranslation
            && !again.Bones[^1].LockTranslation);
    }

    /// <summary> The built file against its host: same header, the host's bones as they were, then the 256 cum bones on the root with no rest pose. </summary>
    private static void CheckBuilt(T t, string what, byte[] hostBytes, byte[] builtBytes)
    {
        var host = SklbFile.Read(hostBytes);
        var built = SklbFile.Read(builtBytes);
        t.Check($"{what}: the built file keeps the host's header and layers byte for byte", built.Head.AsSpan().SequenceEqual(host.Head));

        var hostTag = HkTagfile.Read(host.Havok);
        var builtTag = HkTagfile.Read(built.Havok);
        t.Check($"{what}: the built tagfile reads back to the same bytes", builtTag.Write().AsSpan().SequenceEqual(built.Havok));
        t.Check($"{what}: the built tagfile has the host's classes and objects in the same order",
            builtTag.Classes.Select(c => c.Name).SequenceEqual(hostTag.Classes.Select(c => c.Name)) && builtTag.Order.SequenceEqual(hostTag.Order)
            && builtTag.Objects.Select(o => o.Class.Name).SequenceEqual(hostTag.Objects.Select(o => o.Class.Name)));

        var a = HavokSkeleton.Read(hostTag);
        var b = HavokSkeleton.Read(builtTag);
        var n = a.Bones.Length;
        t.Check($"{what}: {n} host bones and {CumSkeleton.Count} cum bones ({b.Bones.Length})", b.Bones.Length == n + CumSkeleton.Count);
        t.Check($"{what}: the host's bones, parents and rest poses are unchanged",
            b.Bones.Take(n).SequenceEqual(a.Bones) && b.Parents.Take(n).SequenceEqual(a.Parents) && b.ReferencePose.Take(n).SequenceEqual(a.ReferencePose));

        var root = Array.IndexOf(a.Parents, -1);
        var names = true;
        var parents = true;
        var worst = 0f;
        for (var i = 0; i < CumSkeleton.Count; i++)
        {
            names &= b.Bones[n + i].Name == $"j_cum_{i:D3}" && b.IndexOf($"j_cum_{i:D3}") == n + i;
            parents &= b.Parents[n + i] == root;
            var model = b.ModelRest(n + i);
            worst = MathF.Max(worst, MathF.Max(Vector4.Distance(model.Translation, Vector4.Zero), 1f - MathF.Abs(Quaternion.Dot(model.Rotation, Quaternion.Identity))));
            worst = MathF.Max(worst, Vector3.Distance(new Vector3(model.Scale.X, model.Scale.Y, model.Scale.Z), Vector3.One));
        }

        t.Check($"{what}: the cum bones are j_cum_000 to j_cum_255, in order", names);
        t.Check($"{what}: each cum bone is a child of the host's root bone ({a.Bones[root].Name})", parents);
        t.Check($"{what}: each cum bone rests on nothing in the model's own space, as the cum model is made for (worst {worst:E1})", worst < 1e-5f);

        var layers = built.Layers;
        t.Check($"{what}: the animation layers are the host's ({host.Layers.Length}), and no cum bone is in one (CumSkeleton.InLayers is {CumSkeleton.InLayers})",
            !CumSkeleton.InLayers && layers.Length == host.Layers.Length && layers.Zip(host.Layers).All(p => p.First.Id == p.Second.Id && p.First.Bones.SequenceEqual(p.Second.Bones))
            && layers.All(layer => layer.Bones.All(bone => bone < n)));
        t.Check($"{what}: the float slots, reference floats and local frames stay",
            b.FloatSlots.SequenceEqual(a.FloatSlots) && b.ReferenceFloats.SequenceEqual(a.ReferenceFloats) && b.LocalFrames == a.LocalFrames);
    }

    // ---- the game's own files ----

    /// <summary> A skeleton of the game's that a known mod ships unchanged: the format was learnt from it. </summary>
    private static void Reference(T t)
    {
        var bytes = GameInstall.Read("chara/monster/m8179/skeleton/base/b0001/skl_m8179b0001.sklb");
        if (bytes == null)
        {
            t.Check("reference: the game has skl_m8179b0001.sklb", false);
            return;
        }

        var file = SklbFile.Read(bytes);
        var tag = HkTagfile.Read(file.Havok);
        t.Check($"reference: the game's m8179 skeleton ({bytes.Length} bytes) reads and writes back byte for byte",
            tag.Length == file.Havok.Length && tag.Write().AsSpan().SequenceEqual(file.Havok) && file.Write().AsSpan().SequenceEqual(bytes));

        var skeleton = HavokSkeleton.Read(tag);
        t.Check($"reference: its header, classes and skeleton are as seen ({tag.Classes.Count} classes, {tag.Objects.Count} objects)",
            file.Version == "0031" && file.SkeletonId == (0x10000 | 8179) && file.Head.Length == 0x70 && tag.Classes.Count == 31 && tag.Objects.Count == 3 && skeleton.Name == "skeleton" && skeleton.Bones.Length == 20
            && skeleton.Bones[0].Name == "n_root" && skeleton.Bones[8].Name == "j_gun" && skeleton.Parents[8] == 1 && skeleton.Parents[19] == 18
            && skeleton.ReferencePose[2].Rotation.X is > 0.707f and < 0.708f);
    }

    private static byte[]? Host(T t)
    {
        var bytes = GameInstall.Read(CumAsset.Skeleton);
        t.Check($"host: the game has {CumAsset.Skeleton}", bytes != null);
        if (bytes == null)
            return null;

        var file = SklbFile.Read(bytes);
        var skeleton = HavokSkeleton.Read(HkTagfile.Read(file.Havok));
        t.Check($"host: its skeleton has {CumAsset.HostBones} bones, n_root first ({string.Join(", ", skeleton.Bones.Select(b => b.Name))})",
            skeleton.Bones.Length == CumAsset.HostBones && skeleton.Bones[0].Name == "n_root" && skeleton.Parents[0] == -1 && file.SkeletonId == CumAsset.HostSkeletonId);

        var rows = GameInstall.Data!.GetExcelSheet<ModelChara>();
        var row = rows?.GetRowOrDefault(CumAsset.HostRow);
        t.Check($"host: ModelChara row {CumAsset.HostRow} is monster {CumAsset.M}, body {CumAsset.B}",
            row is { } r && r.Type == CumAsset.HostType && r.Model == CumAsset.HostModel && r.Base == CumAsset.HostBody);
        t.Check("host: the monster has no other body",
            rows != null && !rows.Any(r => r.Type == CumAsset.HostType && r.Model == CumAsset.HostModel && r.Base != CumAsset.HostBody)
            && !GameInstall.Data.FileExists($"{CumAsset.Folder}/skeleton/base/b0002/skl_{CumAsset.M}b0002.sklb"));
        t.Check("host: its model and material are where the swap expects them",
            GameInstall.Data.FileExists(CumAsset.Model) && GameInstall.Data.FileExists(CumAsset.Material));
        t.Check("host: the body has no effect of its own", !GameInstall.Data.FileExists($"{CumAsset.Folder}/obj/body/{CumAsset.B}/vfx/eff/vm0001.avfx"));
        t.Check("host: the paths are the host's numbers", CumAsset.M == $"m{CumAsset.HostModel:D4}" && CumAsset.B == $"b{CumAsset.HostBody:D4}");

        // The row's variant picks the body's imc entry: its material set (v0001, where our material is put) and no effect.
        var imc = GameInstall.Read($"{CumAsset.Folder}/obj/body/{CumAsset.B}/{CumAsset.B}.imc");
        var variant = row?.Variant ?? -1;
        var (material, vfx) = imc is { Length: >= 4 } && variant >= 0 ? ImcEntry(imc, variant) : (-1, -1);
        t.Check($"host: {CumAsset.B}.imc gives row {CumAsset.HostRow}'s variant {variant} material set {material} (v0001) and effect {vfx} (none)",
            material == 1 && vfx == 0 && CumAsset.Material.Contains("/material/v0001/", StringComparison.Ordinal));
        t.Check($"host: its skeleton's animation layers ({string.Join("; ", file.Layers.Select(l => $"{l.Id}: {string.Join(",", l.Bones)}"))}) hold only its own bones",
            file.Layers.Length > 0 && file.Layers.All(l => l.Bones.All(bone => bone < CumAsset.HostBones)));
        return bytes;
    }

    private static void Built(T t, byte[] host)
    {
        var built = CumSkeleton.Build(host);
        CheckBuilt(t, "host", host, built);
        t.Check($"host: the built file is {built.Length} bytes, under 24 KB", built.Length < 24 * 1024);
    }

    /// <summary> Every monster's base skeleton: read, written back byte for byte, and built on. </summary>
    private static void EveryMonster(T t)
    {
        var rows = GameInstall.Data!.GetExcelSheet<ModelChara>();
        if (rows == null)
            return;

        var seen = new HashSet<string>();
        var read = 0;
        var failed = new List<string>();
        var clock = Stopwatch.StartNew();
        foreach (var row in rows)
        {
            if (row.Type != 3)
                continue;

            var path = $"chara/monster/m{row.Model:D4}/skeleton/base/b{row.Base:D4}/skl_m{row.Model:D4}b{row.Base:D4}.sklb";
            if (!seen.Add(path) || GameInstall.Read(path) is not { } bytes)
                continue;

            read++;
            try
            {
                var file = SklbFile.Read(bytes);
                var tag = HkTagfile.Read(file.Havok);
                if (tag.Length != file.Havok.Length || !tag.Write().AsSpan().SequenceEqual(file.Havok))
                    failed.Add($"{path} does not write back the same");
                else if (HavokSkeleton.Read(HkTagfile.Read(SklbFile.Read(CumSkeleton.Build(bytes)).Havok)).Bones.Length != HavokSkeleton.Read(tag).Bones.Length + CumSkeleton.Count)
                    failed.Add($"{path} builds wrong");
            }
            catch (InvalidDataException e)
            {
                failed.Add($"{path}: {e.Message}");
            }
        }

        t.Check($"every monster: {read} skeletons of the game read, write back byte for byte and build in {clock.ElapsedMilliseconds} ms"
            + (failed.Count > 0 ? $"; {failed.Count} did not, first {failed[0]}" : ""), read > 1000 && failed.Count == 0);
    }

    // ---- broken files ----

    /// <summary> A broken file is refused with InvalidDataException: cut short anywhere, or with bytes changed at random. </summary>
    private static void Corrupt(T t, string what, byte[] good)
    {
        var cutOk = true;
        string? cutWhy = null;
        for (var length = 0; length < good.Length; length++)
        {
            try
            {
                CumSkeleton.Build(good.AsSpan(0, length));
                cutOk = false;
                cutWhy ??= $"cut at {length} was built";
            }
            catch (InvalidDataException)
            {
            }
            catch (Exception e)
            {
                cutOk = false;
                cutWhy ??= $"cut at {length}: {e.GetType().Name} {e.Message}";
            }
        }

        t.Check($"{what}: cut short at any of {good.Length} places, it is refused" + (cutWhy != null ? $" ({cutWhy})" : ""), cutOk);

        var random = new Random(17);
        var refused = 0;
        var built = 0;
        string? wrong = null;
        var copy = new byte[good.Length];
        for (var round = 0; round < 3000; round++)
        {
            good.CopyTo(copy, 0);
            var changes = 1 + random.Next(4);
            for (var k = 0; k < changes; k++)
                copy[random.Next(copy.Length)] = (byte)random.Next(256);

            try
            {
                CumSkeleton.Build(copy);
                built++;
            }
            catch (InvalidDataException)
            {
                refused++;
            }
            catch (Exception e)
            {
                wrong ??= $"round {round}: {e.GetType().Name} {e.Message}";
            }
        }

        t.Check($"{what}: 3000 files with bytes changed at random are built ({built}) or refused cleanly ({refused})" + (wrong != null ? $"; {wrong}" : ""), wrong == null);
    }

    /// <summary> An imc file's entry for a variant of a body of one part: its material set and its effect (0 for none). </summary>
    private static (int Material, int Vfx) ImcEntry(byte[] imc, int variant)
    {
        var parts = Math.Max(1, System.Numerics.BitOperations.PopCount(BinaryPrimitives.ReadUInt16LittleEndian(imc.AsSpan(2))));
        var at = 4 + 6 * variant * parts;
        return at + 6 <= imc.Length ? (imc[at], imc[at + 4]) : (-1, -1);
    }

    private static bool Throws(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch (InvalidDataException)
        {
            return true;
        }
    }
}
