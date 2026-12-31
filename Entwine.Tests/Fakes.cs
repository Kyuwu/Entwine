using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using Entwine.Deform;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.Havok.Animation.Rig;
using FFXIVClientStructs.Havok.Common.Base.Math.QsTransform;

namespace Entwine.Tests;

internal sealed class FakeBone
{
    public string Name = string.Empty;
    public int Parent = -1;
    public Vector3 Pos;
    public Quaternion Rot = Quaternion.Identity;
    public Vector3 Scale = Vector3.One;
}

internal sealed class FakePartial
{
    public readonly List<FakeBone> Bones = new();

    /// <summary> Index of the main-skeleton bone this partial hangs on, as the game records it. </summary>
    public short ConnectedParent = -1;
    public short ConnectedBone = -1;

    public FakePartial Add(string name, int parent, float x, float y, float z)
    {
        Bones.Add(new FakeBone { Name = name, Parent = parent, Pos = new Vector3(x, y, z) });
        return this;
    }

    public int IndexOf(string name) => Bones.FindIndex(b => b.Name == name);
}

/// <summary> A character made of plain memory laid out like the game's Skeleton. </summary>
internal sealed unsafe class FakeCharacter : IDisposable
{
    public readonly Skeleton* Skel;
    public readonly FakePartial[] Partials;
    private readonly hkaPose*[] poses;
    private readonly List<nint> blocks = new();

    private readonly Dictionary<int, byte[]> pastTheEnd = new();

    public FakeCharacter(Vector3 position, float yawDegrees, float scale, params FakePartial[] partials)
    {
        Partials = partials;
        poses = new hkaPose*[partials.Length];

        Skel = (Skeleton*)Alloc(sizeof(Skeleton));
        Skel->PartialSkeletonCount = (ushort)partials.Length;
        Skel->PartialSkeletons = (PartialSkeleton*)Alloc(sizeof(PartialSkeleton) * partials.Length);
        Place(position, yawDegrees, scale);

        for (var p = 0; p < partials.Length; p++)
        {
            var bones = partials[p].Bones;
            var rig = (hkaSkeleton*)Alloc(sizeof(hkaSkeleton));
            rig->ParentIndices.Data = (short*)Alloc(sizeof(short) * bones.Count);
            rig->ParentIndices.Length = bones.Count;
            rig->Bones.Data = (hkaBone*)Alloc(sizeof(hkaBone) * bones.Count);
            rig->Bones.Length = bones.Count;

            for (var i = 0; i < bones.Count; i++)
            {
                rig->ParentIndices.Data[i] = (short)bones[i].Parent;
                var utf8 = Encoding.UTF8.GetBytes(bones[i].Name + '\0');
                var text = (byte*)Alloc(utf8.Length);
                Marshal.Copy(utf8, 0, (nint)text, utf8.Length);
                rig->Bones.Data[i].Name.StringAndFlag = text;
            }

            var pose = (hkaPose*)Alloc(sizeof(hkaPose));
            pose->Skeleton = rig;
            pose->ModelPose.Data = (hkQsTransformf*)Alloc(sizeof(hkQsTransformf) * bones.Count);
            pose->ModelPose.Length = bones.Count;
            pose->LocalPose.Data = (hkQsTransformf*)Alloc(sizeof(hkQsTransformf) * bones.Count);
            pose->LocalPose.Length = bones.Count;
            pose->ModelInSync = 1;
            poses[p] = pose;

            var partial = Skel->PartialSkeletons + p;
            partial->HavokPoses[0] = (ulong)pose;
            partial->ConnectedParentBoneIndex = partials[p].ConnectedParent;
            partial->ConnectedBoneIndex = partials[p].ConnectedBone;
        }

        TakeReference();
        ResetPose();
    }

    /// <summary> Leaves the skeletons without a pose at rest of their own, as one whose rig does not say it. </summary>
    public FakeCharacter WithoutReference()
    {
        foreach (var pose in poses)
            pose->Skeleton->ReferencePose.Length = 0;
        return this;
    }

    private readonly Dictionary<string, Xform> reference = new();

    /// <summary> A bone in the skeleton's own pose at rest, in model space. </summary>
    public Xform Reference(string name) => reference[name];

    /// <summary> The skeleton's own pose at rest, as its rig carries it: every bone as it is made now, against the bone it hangs on. </summary>
    public void TakeReference()
    {
        reference.Clear();
        for (var p = 0; p < Partials.Length; p++)
        {
            var bones = Partials[p].Bones;
            var rig = poses[p]->Skeleton;
            if (rig->ReferencePose.Data == null)
                rig->ReferencePose.Data = (hkQsTransformf*)Alloc(sizeof(hkQsTransformf) * bones.Count);
            rig->ReferencePose.Length = bones.Count;
            for (var i = 0; i < bones.Count; i++)
            {
                var bone = bones[i];
                var (pos, rot) = (bone.Pos, bone.Rot);
                if (bone.Parent >= 0 && bone.Parent < bones.Count)
                {
                    var above = bones[bone.Parent];
                    var back = Quaternion.Conjugate(above.Rot);
                    (pos, rot) = (Vector3.Transform(pos - above.Pos, back), Quaternion.Normalize(back * rot));
                }

                Write(rig->ReferencePose.Data + i, pos, rot, bone.Scale);
                reference.TryAdd(bone.Name, new Xform(bone.Pos, bone.Rot, bone.Scale));
            }
        }
    }

    public void Place(Vector3 position, float yawDegrees, float scale)
    {
        Skel->Transform.Position = position;
        Skel->Transform.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yawDegrees * MathF.PI / 180f);
        Skel->Transform.Scale = new Vector3(scale);
    }

    /// <summary> What the game does every frame: builds the whole pose anew from the animation. </summary>
    public void ResetPose()
    {
        for (var p = 0; p < Partials.Length; p++)
        {
            var bones = Partials[p].Bones;
            for (var i = 0; i < bones.Count && i < poses[p]->ModelPose.Length; i++)
                Write(poses[p]->ModelPose.Data + i, bones[i].Pos, bones[i].Rot, bones[i].Scale);
        }
    }

    /// <summary> The main skeleton as the game has it once it has read an animation and nobody asked for it in model space yet: right against the bones above, and stale in model space from this bone on. </summary>
    public void OnlyLocal(int from)
    {
        var pose = poses[0];
        var bones = Partials[0].Bones;
        if (pose->BoneFlags.Data == null)
        {
            pose->BoneFlags.Data = (uint*)Alloc(sizeof(uint) * bones.Count);
            pose->BoneFlags.Length = bones.Count;
        }

        for (var i = 0; i < bones.Count; i++)
        {
            var (pos, rot) = (bones[i].Pos, bones[i].Rot);
            if (bones[i].Parent >= 0)
            {
                var above = bones[bones[i].Parent];
                var back = Quaternion.Conjugate(above.Rot);
                (pos, rot) = (Vector3.Transform(pos - above.Pos, back), Quaternion.Normalize(back * rot));
            }

            Write(pose->LocalPose.Data + i, pos, rot, bones[i].Scale);
            pose->BoneFlags.Data[i] = i >= from ? 2u : 0u;
            if (i >= from)
                Write(pose->ModelPose.Data + i, new Vector3(9f), Quaternion.Identity, Vector3.One);
        }

        pose->ModelInSync = 0;
    }

    /// <summary> And once somebody did ask: all of it is right in model space. </summary>
    public void InModel()
    {
        poses[0]->ModelInSync = 1;
        ResetPose();
    }

    /// <summary> Takes a partial skeleton's pose away, as while a part of the model is being swapped, or gives it back. </summary>
    public void PoseMissing(int partial, bool missing)
        => (Skel->PartialSkeletons + partial)->HavokPoses[0] = missing ? 0UL : (ulong)poses[partial];

    /// <summary> Cuts a partial skeleton's pose down to its first bones where it is, as when the model under a posing tool changes to one with fewer bones. </summary>
    public void ShortenPose(int partial, int bones)
    {
        var pose = poses[partial];
        pose->ModelPose.Length = bones;
        pastTheEnd[partial] = new ReadOnlySpan<byte>(pose->ModelPose.Data + bones, (Partials[partial].Bones.Count - bones) * sizeof(hkQsTransformf)).ToArray();
    }

    /// <summary> True while nothing was written past the end of a shortened pose. </summary>
    public bool PastTheEndUntouched(int partial)
    {
        var pose = poses[partial];
        var before = pastTheEnd[partial];
        return new ReadOnlySpan<byte>(pose->ModelPose.Data + pose->ModelPose.Length, before.Length).SequenceEqual(before);
    }

    private readonly Dictionary<string, FakeBone> rests = new();

    public FakeBone Rest(string name)
    {
        if (rests.TryGetValue(name, out var known))
            return known;

        foreach (var partial in Partials)
        {
            var index = partial.IndexOf(name);
            if (index >= 0)
                return rests[name] = partial.Bones[index];
        }

        throw new ArgumentException($"no bone {name}");
    }

    private readonly Dictionary<(string, int), (int Partial, int Index)> found = new();

    /// <summary> The bone as it is in the pose right now, in model space. </summary>
    public Xform Now(string name, int partial = -1)
    {
        if (found.TryGetValue((name, partial), out var at) && at.Index < poses[at.Partial]->ModelPose.Length)
        {
            var c = poses[at.Partial]->ModelPose.Data + at.Index;
            return new Xform(
                new Vector3(c->Translation.X, c->Translation.Y, c->Translation.Z),
                new Quaternion(c->Rotation.X, c->Rotation.Y, c->Rotation.Z, c->Rotation.W),
                new Vector3(c->Scale.X, c->Scale.Y, c->Scale.Z));
        }

        for (var p = 0; p < Partials.Length; p++)
        {
            if (partial >= 0 && p != partial)
                continue;

            var index = Partials[p].IndexOf(name);
            if (index < 0 || index >= poses[p]->ModelPose.Length)
                continue;

            found[(name, partial)] = (p, index);
            var t = poses[p]->ModelPose.Data + index;
            return new Xform(
                new Vector3(t->Translation.X, t->Translation.Y, t->Translation.Z),
                new Quaternion(t->Rotation.X, t->Rotation.Y, t->Rotation.Z, t->Rotation.W),
                new Vector3(t->Scale.X, t->Scale.Y, t->Scale.Z));
        }

        throw new ArgumentException($"no bone {name}");
    }

    public Vector3 World(Vector3 model)
    {
        Vector3 position = Skel->Transform.Position;
        Quaternion rotation = Skel->Transform.Rotation;
        Vector3 scale = Skel->Transform.Scale;
        return position + Vector3.Transform(model * scale, rotation);
    }

    public Vector3 WorldNow(string name, int partial = -1) => World(Now(name, partial).Pos);

    /// <summary> True when every bone holds exactly its animation value again. </summary>
    public bool PoseIsUntouched(out string firstDifference)
    {
        for (var p = 0; p < Partials.Length; p++)
        {
            var bones = Partials[p].Bones;
            for (var i = 0; i < bones.Count && i < poses[p]->ModelPose.Length; i++)
            {
                var t = poses[p]->ModelPose.Data + i;
                var pos = new Vector3(t->Translation.X, t->Translation.Y, t->Translation.Z);
                var rot = new Quaternion(t->Rotation.X, t->Rotation.Y, t->Rotation.Z, t->Rotation.W);
                var scale = new Vector3(t->Scale.X, t->Scale.Y, t->Scale.Z);
                if (pos != bones[i].Pos || rot != bones[i].Rot || scale != bones[i].Scale)
                {
                    firstDifference = $"{bones[i].Name}: pos {pos} vs {bones[i].Pos}, scale {scale} vs {bones[i].Scale}";
                    return false;
                }
            }
        }

        firstDifference = string.Empty;
        return true;
    }

    private static void Write(hkQsTransformf* t, Vector3 pos, Quaternion rot, Vector3 scale)
    {
        t->Translation.X = pos.X; t->Translation.Y = pos.Y; t->Translation.Z = pos.Z; t->Translation.W = 0f;
        t->Rotation.X = rot.X; t->Rotation.Y = rot.Y; t->Rotation.Z = rot.Z; t->Rotation.W = rot.W;
        t->Scale.X = scale.X; t->Scale.Y = scale.Y; t->Scale.Z = scale.Z; t->Scale.W = 0f;
    }

    private void* Alloc(int bytes)
    {
        var block = (nint)NativeMemory.AllocZeroed((nuint)Math.Max(bytes, 1));
        blocks.Add(block);
        return (void*)block;
    }

    public void Dispose()
    {
        foreach (var block in blocks)
            NativeMemory.Free((void*)block);
        blocks.Clear();
    }

    /// <summary> A body with a six-bone chain pointing forward (+Z), a bone hanging on the chain's base, a face and hair. </summary>
    public static FakeCharacter WithPlug(Vector3 position, float yaw, float scale = 1f, bool feet = false)
    {
        var main = new FakePartial()
            .Add("n_root", -1, 0, 0, 0)
            .Add("n_hara", 0, 0, 0.90f, 0)
            .Add("j_kosi", 1, 0, 0.90f, 0)
            .Add("j_sebo_a", 1, 0, 1.00f, 0)
            .Add("j_kubi", 3, 0, 1.30f, 0)
            .Add("j_kao", 4, 0, 1.40f, 0)
            .Add("iv_ochinko_a", 2, 0, 0.85f, 0.050f)
            .Add("iv_ochinko_b", 6, 0, 0.85f, 0.075f)
            .Add("iv_ochinko_c", 7, 0, 0.85f, 0.100f)
            .Add("iv_ochinko_d", 8, 0, 0.85f, 0.125f)
            .Add("iv_ochinko_e", 9, 0, 0.85f, 0.150f)
            .Add("iv_ochinko_f", 10, 0, 0.85f, 0.175f)
            .Add("iv_kougan_l", 6, 0.02f, 0.83f, 0.06f);
        AddArms(main);
        AddBackAndLegs(main, feet);
        return new FakeCharacter(position, yaw, scale, main, Face(main), Hair(main));
    }

    /// <summary> A body with everything a setting can be about: the chain, both sockets, and the soft parts body mods add. </summary>
    public static FakeCharacter WithEverything(Vector3 position, float yaw, float scale = 1f)
    {
        var main = new FakePartial()
            .Add("n_root", -1, 0, 0, 0)
            .Add("n_hara", 0, 0, 0.90f, 0)
            .Add("j_kosi", 1, 0, 0.90f, 0)
            .Add("j_sebo_a", 1, 0, 1.00f, 0)
            .Add("j_kubi", 3, 0, 1.30f, 0)
            .Add("j_kao", 4, 0, 1.40f, 0)
            .Add("iv_ochinko_a", 2, 0, 0.85f, 0.050f)
            .Add("iv_ochinko_b", 6, 0, 0.85f, 0.075f)
            .Add("iv_ochinko_c", 7, 0, 0.85f, 0.100f)
            .Add("iv_ochinko_d", 8, 0, 0.85f, 0.125f)
            .Add("iv_ochinko_e", 9, 0, 0.85f, 0.150f)
            .Add("iv_ochinko_f", 10, 0, 0.85f, 0.175f)
            .Add("iv_omanko", 2, 0, 0.80f, 0.03f)
            .Add("iv_koumon", 2, 0, 0.82f, -0.05f);
        AddArms(main);
        AddBackAndLegs(main);
        main.Add("iv_shiri_l", 2, 0.07f, 0.88f, -0.10f).Add("iv_shiri_r", 2, -0.07f, 0.88f, -0.10f)
            .Add("iv_daitai_phys_l", 2, 0.09f, 0.75f, 0f).Add("iv_daitai_phys_r", 2, -0.09f, 0.75f, 0f).Add("iv_fukubu_phys", 3, 0, 1.02f, 0.09f);
        return new FakeCharacter(position, yaw, scale, main, Face(main), Hair(main));
    }

    /// <summary> A body with a front and a back socket, a bone hanging on the front one, a face and hair. </summary>
    public static FakeCharacter WithSockets(Vector3 position, float yaw, float scale = 1f)
    {
        var main = new FakePartial()
            .Add("n_root", -1, 0, 0, 0)
            .Add("n_hara", 0, 0, 0.90f, 0)
            .Add("j_kosi", 1, 0, 0.90f, 0)
            .Add("j_sebo_a", 1, 0, 1.00f, 0)
            .Add("j_kubi", 3, 0, 1.30f, 0)
            .Add("j_kao", 4, 0, 1.40f, 0)
            .Add("iv_omanko", 2, 0, 0.80f, 0.03f)
            .Add("iv_kuritto", 6, 0, 0.80f, 0.05f)
            .Add("iv_koumon", 2, 0, 0.82f, -0.05f);
        AddArms(main);
        AddBackAndLegs(main);
        return new FakeCharacter(position, yaw, scale, main, Face(main), Hair(main));
    }

    /// <summary> A body with sockets sitting on the edge of a seat: everything from the hips up lowered by <paramref name="drop"/>. </summary>
    public static FakeCharacter Seated(Vector3 position, float yaw, float drop = 0.40f)
    {
        var body = WithSockets(position, yaw);
        foreach (var partial in body.Partials)
        {
            foreach (var bone in partial.Bones)
            {
                if (bone.Name != "n_root")
                    bone.Pos.Y -= drop;
            }
        }

        foreach (var side in new[] { "r", "l" })
        {
            var knee = body.Rest($"j_asi_b_{side}");
            knee.Pos = new Vector3(knee.Pos.X, body.Rest($"j_asi_a_{side}").Pos.Y + 0.02f, 0.40f);
        }

        body.ResetPose();
        return body;
    }

    /// <summary> A body for holding and petting, with the spine as the game has it and, unless <paramref name="plain"/>, the bones that give under a hand: buttocks, the backs of the thighs, a belly, a tail of five links, and ears. </summary>
    public static FakeCharacter Soft(Vector3 position, float yaw, float scale = 1f, bool plain = false)
    {
        var main = new FakePartial()
            .Add("n_root", -1, 0, 0, 0)
            .Add("n_hara", 0, 0, 0.90f, 0)
            .Add("j_kosi", 1, 0, 0.90f, 0)
            .Add("j_sebo_a", 1, 0, 1.00f, 0)
            .Add("j_sebo_b", 3, 0, 1.12f, 0)
            .Add("j_sebo_c", 4, 0, 1.24f, 0)
            .Add("j_kubi", 5, 0, 1.30f, 0)
            .Add("j_kao", 6, 0, 1.40f, 0);
        AddArms(main, "j_sebo_c");
        var chest = main.IndexOf("j_sebo_b");
        main.Add("j_mune_r", chest, -0.07f, 1.20f, 0.08f);
        main.Add("j_mune_l", chest, 0.07f, 1.20f, 0.08f);
        var hips = main.IndexOf("j_kosi");
        foreach (var (side, sign) in new[] { ("r", -1f), ("l", 1f) })
        {
            main.Add($"j_asi_a_{side}", hips, sign * 0.09f, 0.86f, 0f);
            var thigh = main.Bones.Count - 1;
            main.Add($"j_asi_b_{side}", thigh, sign * 0.10f, 0.48f, 0.01f);

            main.Add($"j_asi_c_{side}", main.Bones.Count - 1, sign * 0.10f, 0.46f, 0.0f);
            main.Add($"j_asi_d_{side}", main.Bones.Count - 1, sign * 0.10f, 0.08f, -0.01f);
            main.Add($"j_asi_e_{side}", main.Bones.Count - 1, sign * 0.10f, 0.01f, 0.08f);
            if (plain)
                continue;

            main.Add($"iv_shiri_{side}", hips, sign * 0.08f, 0.84f, -0.07f);
            main.Add($"iv_daitai_phys_{side}", thigh, sign * 0.095f, 0.70f, -0.05f);
        }

        var face = Face(main);
        if (!plain)
        {
            main.Add("iv_fukubu_phys", main.IndexOf("j_sebo_a"), 0, 0.98f, 0.08f);
            main.Add("n_sippo_a", hips, 0, 0.88f, -0.08f);
            for (var k = 1; k < 5; k++)
                main.Add($"n_sippo_{(char)('a' + k)}", main.Bones.Count - 1, 0, 0.88f - 0.03f * k, -0.08f - 0.09f * k);

            var skull = face.IndexOf("j_f_face");
            face.Add("j_mimi_l", skull, 0.075f, 1.47f, 0f).Add("j_mimi_r", skull, -0.075f, 1.47f, 0f);
        }

        return new FakeCharacter(position, yaw, scale, main, face, Hair(main));
    }

    /// <summary> <see cref="Soft"/> with the chest bones where the game's own skeleton has them (c0801). </summary>
    public static FakeCharacter Busty(Vector3 position, float yaw, float scale = 1f, bool plain = false) => MadeBusty(Soft(position, yaw, scale, plain));

    /// <summary> A body made as <see cref="Busty"/> has it: its chest bones and shoulders moved where the game's own skeleton has them. </summary>
    public static FakeCharacter MadeBusty(FakeCharacter body)
    {
        body.Rest("j_mune_l").Pos = new Vector3(0.033f, 1.177f, -0.009f);
        body.Rest("j_mune_r").Pos = new Vector3(-0.033f, 1.177f, -0.009f);
        var main = body.Partials[0];
        foreach (var (side, sign) in new[] { ("r", -1f), ("l", 1f) })
        {
            var upper = main.IndexOf($"j_ude_a_{side}");
            for (var i = 0; i < main.Bones.Count; i++)
            {
                var below = false;
                for (var p = i; p >= 0 && !below; p = main.Bones[p].Parent)
                    below = p == upper;
                if (below)
                    main.Bones[i].Pos.X -= sign * BustyShouldersIn;
            }
        }

        body.ResetPose();
        return body;
    }

    /// <summary> How much nearer the middle <see cref="Busty"/> has its arms than <see cref="Soft"/>: the shoulders 11.8 cm out, as on c0801. </summary>
    private const float BustyShouldersIn = 0.062f;

    /// <summary> The four fingers of both hands of a body curled toward the palm as an idle hand holds them. </summary>
    internal static FakeCharacter CurledFingers(FakeCharacter body, float first = 30f, float second = 40f)
    {
        var main = body.Partials[0];
        foreach (var (side, sign) in new[] { ("r", -1f), ("l", 1f) })
        {
            var axis = new Vector3(0f, 0f, -sign);
            foreach (var stem in new[] { "hito", "naka", "kusu", "ko" })
            {
                var names = new[] { $"j_{stem}_a_{side}", $"j_{stem}_b_{side}", $"iv_{stem}_c_{side}" }.Where(n => main.IndexOf(n) >= 0).Select(main.IndexOf).ToArray();
                var angles = new[] { first, second, second * 0.8f };
                var total = 0f;
                for (var k = 0; k < names.Length; k++)
                {
                    total += angles[k];
                    var turn = Quaternion.CreateFromAxisAngle(axis, angles[k] * MathF.PI / 180f);
                    var at = main.Bones[names[k]].Pos;
                    for (var j = k + 1; j < names.Length; j++)
                        main.Bones[names[j]].Pos = at + Vector3.Transform(main.Bones[names[j]].Pos - at, turn);
                    main.Bones[names[k]].Rot = Quaternion.CreateFromAxisAngle(axis, total * MathF.PI / 180f);
                }
            }
        }

        body.ResetPose();
        return body;
    }

    /// <summary> Turns a bone and all that hangs on it as one piece about where the bone is. </summary>
    private static void Turn(FakePartial main, int bone, Quaternion turn)
    {
        var at = main.Bones[bone].Pos;
        for (var i = 0; i < main.Bones.Count; i++)
        {
            var below = false;
            for (var p = i; p >= 0 && !below; p = main.Bones[p].Parent)
                below = p == bone;
            if (!below)
                continue;

            main.Bones[i].Pos = at + Vector3.Transform(main.Bones[i].Pos - at, turn);
            main.Bones[i].Rot = Quaternion.Normalize(turn * main.Bones[i].Rot);
        }
    }

    /// <summary> How far a messy animation curls each joint of each finger, in degrees: thumb, index, middle, ring, little. </summary>
    internal static readonly float[][] MessyCurls = [[25f, 35f], [10f, 70f, 25f], [55f, 5f, 60f], [0f, 65f], [70f, 20f]];

    /// <summary> Both hands of a body as a messy animation has them: every joint of every finger curled its own amount (<see cref="MessyCurls"/>). </summary>
    internal static FakeCharacter MessyFingers(FakeCharacter body)
    {
        const float degree = MathF.PI / 180f;
        var main = body.Partials[0];
        foreach (var (side, sign) in new[] { ("r", -1f), ("l", 1f) })
        {
            var stems = new[] { "oya", "hito", "naka", "kusu", "ko" };
            for (var finger = 0; finger < stems.Length; finger++)
            {
                var names = new[] { $"j_{stems[finger]}_a_{side}", $"j_{stems[finger]}_b_{side}", $"iv_{stems[finger]}_c_{side}" }.Where(n => main.IndexOf(n) >= 0).Select(main.IndexOf).ToArray();
                for (var k = 0; k < names.Length; k++)
                {
                    var from = main.Bones[k + 1 < names.Length ? names[k] : names[k - 1]].Pos;
                    var to = main.Bones[k + 1 < names.Length ? names[k + 1] : names[k]].Pos;
                    var turn = Quaternion.CreateFromAxisAngle(new Vector3(0f, 0f, -sign), MessyCurls[finger][k] * degree);
                    if (k == 0)
                        turn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, (finger % 2 == 0 ? 15f : -15f) * degree) * turn;
                    Turn(main, names[k], Quaternion.Normalize(turn * Quaternion.CreateFromAxisAngle(Vector3.Normalize(to - from), 15f * degree)));
                }
            }
        }

        body.ResetPose();
        return body;
    }

    /// <summary> The upper back, and two legs from the hips to the knees, for the places a hand can rest on; with <paramref name="feet"/> on down to the toes. </summary>
    private static void AddBackAndLegs(FakePartial main, bool feet = false)
    {
        main.Add("j_sebo_b", main.IndexOf("j_sebo_a"), 0, 1.15f, 0f);
        var chest = main.Bones.Count - 1;
        main.Add("j_mune_r", chest, -0.07f, 1.20f, 0.08f);
        main.Add("j_mune_l", chest, 0.07f, 1.20f, 0.08f);
        var hips = main.IndexOf("j_kosi");
        foreach (var (side, sign) in new[] { ("r", -1f), ("l", 1f) })
        {
            main.Add($"j_asi_a_{side}", hips, sign * 0.09f, 0.86f, 0f);
            main.Add($"j_asi_b_{side}", main.Bones.Count - 1, sign * 0.10f, 0.48f, 0.01f);
            if (!feet)
                continue;

            main.Add($"j_asi_c_{side}", main.Bones.Count - 1, sign * 0.10f, 0.46f, 0.0f);
            main.Add($"j_asi_d_{side}", main.Bones.Count - 1, sign * 0.10f, 0.08f, -0.01f);
            main.Add($"j_asi_e_{side}", main.Bones.Count - 1, sign * 0.10f, 0.01f, 0.08f);
        }
    }

    /// <summary> Two arms hanging at the sides, slightly bent: collar bone, upper arm, forearm, a twist bone on each, the hand, two bones of the middle finger and a thumb. </summary>
    internal static void AddArms(FakePartial main, string on = "j_sebo_a")
    {
        var spine = main.IndexOf(on);
        foreach (var (side, sign) in new[] { ("r", -1f), ("l", 1f) })
        {
            main.Add($"j_sako_{side}", spine, sign * 0.05f, 1.32f, 0f);
            var collar = main.Bones.Count - 1;
            main.Add($"j_ude_a_{side}", collar, sign * 0.18f, 1.30f, 0f);
            var upper = main.Bones.Count - 1;
            main.Add($"n_hkata_{side}", upper, sign * 0.19f, 1.25f, 0f);
            main.Add($"j_ude_b_{side}", upper, sign * 0.22f, 1.05f, -0.02f);
            var lower = main.Bones.Count - 1;
            main.Add($"n_hte_{side}", lower, sign * 0.235f, 0.86f, 0.02f);
            main.Add($"j_te_{side}", lower, sign * 0.24f, 0.82f, 0.03f);
            var hand = main.Bones.Count - 1;
            main.Add($"j_naka_a_{side}", hand, sign * 0.245f, 0.74f, 0.04f);
            main.Add($"j_naka_b_{side}", main.Bones.Count - 1, sign * 0.247f, 0.70f, 0.045f);
            main.Add($"iv_naka_c_{side}", main.Bones.Count - 1, sign * 0.248f, 0.672f, 0.047f);
            main.Add($"j_oya_a_{side}", hand, sign * 0.22f, 0.79f, 0.06f);
            main.Add($"j_oya_b_{side}", main.Bones.Count - 1, sign * 0.21f, 0.76f, 0.075f);

            main.Add($"j_hito_a_{side}", hand, sign * 0.245f, 0.745f, 0.055f);
            main.Add($"j_hito_b_{side}", main.Bones.Count - 1, sign * 0.246f, 0.705f, 0.058f);
            main.Add($"iv_hito_c_{side}", main.Bones.Count - 1, sign * 0.247f, 0.680f, 0.060f);
            main.Add($"j_kusu_a_{side}", hand, sign * 0.245f, 0.745f, 0.025f);
            main.Add($"j_kusu_b_{side}", main.Bones.Count - 1, sign * 0.246f, 0.707f, 0.027f);
            main.Add($"j_ko_a_{side}", hand, sign * 0.245f, 0.755f, 0.010f);
            main.Add($"j_ko_b_{side}", main.Bones.Count - 1, sign * 0.246f, 0.725f, 0.011f);
        }
    }

    internal static FakePartial Face(FakePartial main)
    {
        var face = new FakePartial { ConnectedParent = (short)main.IndexOf("j_kao"), ConnectedBone = 0 };
        return face.Add("j_kao", -1, 0, 1.40f, 0).Add("j_f_face", 0, 0, 1.45f, 0.05f)
            .Add("j_f_ago", 1, 0, 1.43f, 0.02f)
            .Add("j_f_bero_01", 2, 0, 1.42f, 0.070f)
            .Add("j_f_bero_02", 3, 0, 1.42f, 0.085f)
            .Add("j_f_bero_03", 4, 0, 1.42f, 0.100f)
            .Add("j_f_hoho_l", 1, 0.045f, 1.44f, 0.07f)
            .Add("j_f_hoho_r", 1, -0.045f, 1.44f, 0.07f);
    }

    internal static FakePartial Hair(FakePartial main)
    {
        var hair = new FakePartial { ConnectedParent = (short)main.IndexOf("j_kao"), ConnectedBone = 0 };
        return hair.Add("j_kao", -1, 0, 1.40f, 0).Add("j_kami_a", 0, 0, 1.50f, -0.05f);
    }
}

/// <summary> A body that an animation has turned round and moved inside its character: the root turned and put elsewhere, and every bone given the opposite, so each stands in the world exactly where it stood. </summary>
internal sealed unsafe class TurnedBody
{
    /// <summary> To run any suite with every body so: ENTWINE_TURNED=180,0.6 in the environment turns each root by that many degrees and puts it that far aside, in metres. What happens in the world must be the same. </summary>
    public static readonly (float Degrees, float Aside)? Everywhere = Said();

    private static (float, float)? Said()
    {
        var said = Environment.GetEnvironmentVariable("ENTWINE_TURNED")?.Split(',');
        return said is [var degrees, var aside] ? (float.Parse(degrees, CultureInfo.InvariantCulture), float.Parse(aside, CultureInfo.InvariantCulture)) : null;
    }

    private readonly FakeCharacter body;
    private readonly Xform root;
    private readonly List<(nint At, hkQsTransformf Was, hkQsTransformf Given)> bones = new();

    /// <summary> Turns the root and puts it aside, to its own left, and gives every bone but that root's own the opposite. </summary>
    public TurnedBody(FakeCharacter body, float degrees, float aside)
    {
        this.body = body;
        ref var now = ref body.Skel->Transform;
        root = new Xform(now.Position, now.Rotation, now.Scale);
        (now.Position, now.Rotation) = (root.Pos + Vector3.Transform(Vector3.UnitX * aside, root.Rot), Quaternion.Normalize(root.Rot * Quaternion.CreateFromAxisAngle(Vector3.UnitY, degrees * DeformMath.RadiansPerDegree)));
        for (var p = 0; p < body.Partials.Length; p++)
        {
            var pose = body.Skel->PartialSkeletons[p].GetHavokPose(0);
            for (var i = 0; pose != null && i < pose->ModelPose.Length; i++)
            {
                if (body.Partials[p].Bones[i].Name == "n_root")
                    continue;

                var bone = pose->ModelPose.Data + i;
                var was = *bone;
                *bone = Seen(was, root, new Xform(now.Position, now.Rotation, now.Scale));
                bones.Add(((nint)bone, was, *bone));
            }
        }
    }

    /// <summary> Gives the body its root back, with every bone where Entwine left it in the world; one it did not touch to the bit as it was. </summary>
    public void Back()
    {
        ref var now = ref body.Skel->Transform;
        foreach (var (at, was, given) in bones)
        {
            var bone = (hkQsTransformf*)at;
            var left = *bone;
            var untouched = new ReadOnlySpan<byte>(&left, sizeof(hkQsTransformf)).SequenceEqual(new ReadOnlySpan<byte>(&given, sizeof(hkQsTransformf)));
            *bone = untouched ? was : Seen(left, new Xform(now.Position, now.Rotation, now.Scale), root);
        }

        (now.Position, now.Rotation) = (root.Pos, root.Rot);
    }

    /// <summary> A bone of a body with one root as it is in the model space of another, in the same place in the world. </summary>
    private static hkQsTransformf Seen(hkQsTransformf bone, in Xform from, in Xform to)
    {
        var back = Quaternion.Conjugate(to.Rot);
        var at = Vector3.Transform(from.Pos + Vector3.Transform(new Vector3(bone.Translation.X, bone.Translation.Y, bone.Translation.Z) * from.Scale, from.Rot) - to.Pos, back) / to.Scale;
        var rot = Quaternion.Normalize(back * from.Rot * new Quaternion(bone.Rotation.X, bone.Rotation.Y, bone.Rotation.Z, bone.Rotation.W));
        (bone.Translation.X, bone.Translation.Y, bone.Translation.Z) = (at.X, at.Y, at.Z);
        (bone.Rotation.X, bone.Rotation.Y, bone.Rotation.Z, bone.Rotation.W) = (rot.X, rot.Y, rot.Z, rot.W);
        return bone;
    }
}

/// <summary> Stands in for the plugin's per-frame driver: begins the editors, steps the engine, ends the editors. </summary>
internal sealed unsafe class World
{
    public readonly List<FakeCharacter> Characters = new();
    public readonly List<Member> Members = new();
    public readonly List<PoseEditor> Editors = new();
    public readonly LinkEngine Engine = new();
    public readonly List<string> Notes = new();

    public bool Enabled = true;
    /// <summary> Off unless a test is about hands, so bodies standing close for other reasons do not take hold. </summary>
    public bool HandsEnabled;

    /// <summary> Hands hold without turning their palms or closing their fingers: the arm reach on its own. </summary>
    public bool PlainHands;

    /// <summary> Bodies open, bulge, jiggle and react by themselves as something goes in. </summary>
    public bool Reactions;
    public float BlendTime = 0.25f;
    public TestMotion Test;

    /// <summary> True: the game builds every pose anew each frame. </summary>
    public bool Regenerate = true;

    /// <summary> Characters that stay in the scene but are not drawn right now, so they have no skeleton. </summary>
    public readonly HashSet<FakeCharacter> Away = new();

    /// <summary> Run each frame after the editors began and before the engine's step, and after the step before the editors end: the plugin's frame has its own work there too (Line up). </summary>
    public Action? BeforeStep = null, AfterStep = null;

    /// <summary> To measure what the body's answer to strokes changes: with ENTWINE_NO_THRUSTS=1 in the environment that part is off in every world, as after an error in it. </summary>
    private static readonly bool NoThrusts = Environment.GetEnvironmentVariable("ENTWINE_NO_THRUSTS") == "1";

    /// <summary> Which bodies are turned so many degrees inside their characters each frame, and moved so far, as some animations have them: in the world they stand where they stood (see <see cref="TurnedBody"/>). </summary>
    public Func<int, (float Degrees, float Aside)?> Turned = _ => TurnedBody.Everywhere;

    private readonly List<TurnedBody> turned = new();

    public World()
    {
        Engine.Note = Notes.Add;
        if (NoThrusts)
            SwitchOff(EnginePart.Thrusts);
    }

    /// <summary> Switches a part of the engine off, as an error in it does. </summary>
    public void SwitchOff(EnginePart part)
        => ((bool[])typeof(LinkEngine).GetField("partOff", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(Engine)!)[(int)part] = true;

    public Member Add(FakeCharacter character, string label, CharacterSetup? setup = null)
    {
        var member = new Member(setup ?? CharacterSetup.CreateDefault(label), label);
        if (PlainHands)
        {
            foreach (var hand in member.Setup.Hands ?? [])
            {
                hand.FacePalms = false;
                hand.FingerCurl = 0f;
            }
        }

        Characters.Add(character);
        Members.Add(member);
        Editors.Add(new PoseEditor(Members.Count - 1, (ulong)Members.Count));
        return member;
    }

    public void Frame(float dt = 1f / 60f)
    {
        for (var i = 0; i < Characters.Count; i++)
        {
            if (Regenerate)
                Characters[i].ResetPose();

            if (Away.Contains(Characters[i]))
            {
                Editors[i].Begin((Skeleton*)null);
                Members[i].Editor = null;
                continue;
            }

            if (Regenerate && Turned(i) is var (degrees, aside))
                turned.Add(new TurnedBody(Characters[i], degrees, aside));
            Editors[i].Begin(Characters[i].Skel);
            Members[i].Editor = Editors[i];
        }

        Engine.AutoReactions = Reactions;
        BeforeStep?.Invoke();
        if (Enabled || Engine.HasWeight)
            Engine.Step(Members, Enabled, BlendTime, Test, dt, HandsEnabled);
        AfterStep?.Invoke();

        foreach (var editor in Editors)
            editor.End();

        // Back to the root the test knows: in the world nothing moves by it.
        foreach (var body in turned)
            body.Back();
        turned.Clear();
    }

    public void Run(int frames, float dt = 1f / 60f)
    {
        for (var k = 0; k < frames; k++)
            Frame(dt);
    }
}

internal sealed class T
{
    public int Passed, Failed;

    /// <summary> Pass "all" on the command line to also list the checks that pass, with the numbers in their names. </summary>
    public bool ShowPasses;

    public void Check(string name, bool ok)
    {
        if (ok) { Passed++; if (ShowPasses) Console.WriteLine($"ok    {name}"); }
        else { Failed++; Console.WriteLine($"FAIL  {name}"); }
    }

    public void Near(string name, float actual, float expected, float tolerance)
    {
        if (MathF.Abs(actual - expected) <= tolerance) { Passed++; if (ShowPasses) Console.WriteLine($"ok    {name}: {actual:G5}"); }
        else { Failed++; Console.WriteLine($"FAIL  {name}: got {actual:G7}, expected {expected:G7} (tolerance {tolerance:G3})"); }
    }

    public void NearV(string name, Vector3 actual, Vector3 expected, float tolerance)
    {
        if (Vector3.Distance(actual, expected) <= tolerance) Passed++;
        else { Failed++; Console.WriteLine($"FAIL  {name}: got {actual}, expected {expected} (tolerance {tolerance:G3})"); }
    }
}
