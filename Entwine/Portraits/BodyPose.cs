using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Anims;
using Entwine.Cum;
using Entwine.Deform;

namespace Entwine.Portraits;

/// <summary> How somebody's body is made besides its bones at rest, as Customize+ and the sliders have it: how large each bone is, and how far each is from where it rests.
/// In the order of the bones; seen on the body itself. </summary>
internal sealed record BodyBuild(Vector3[] Sizes, Vector3[] Shifts)
{
    /// <summary> Nothing anybody can see: a hundredth of its size, or a millimetre. </summary>
    public bool Like(BodyBuild other)
    {
        if (Sizes.Length != other.Sizes.Length)
            return false;
        for (var i = 0; i < Sizes.Length; i++)
        {
            if (Vector3.Distance(Sizes[i], other.Sizes[i]) > 0.01f || Vector3.Distance(Shifts[i], other.Shifts[i]) > 0.001f)
                return false;
        }

        return true;
    }
}

/// <summary> Somebody of a preview in their own movement, made to measure: the same that <see cref="AnimPose"/> lays on a body in the game, worked out on a skeleton of numbers. </summary>
internal sealed class BodyPose
{
    private readonly FittedMotion? motion;
    private readonly ClipBody body;
    private readonly BoneTurn[] turns;
    private readonly int[] boneOf;
    private readonly Xform[] rest, local;
    private readonly Vector3[] places, restAt;
    private readonly Quaternion[] facing, restFacing;
    private readonly int hips, seat;
    private readonly (int Elbow, int Helper, int Hand, int Wrist)[] arms;
    private readonly (int Bone, int Thigh, int Side)[] panels;
    private readonly Quaternion seatTurn;
    private readonly bool skirtSaid;

    /// <summary> How large they are drawn. </summary>
    public float Size { get; }

    /// <summary> How they are made; may be told anew at any time. Null for as the bones rest. </summary>
    public BodyBuild? Build { get; set; }

    public ClipBody Body => body;
    public float Seconds => motion?.Motion.Duration ?? 0f;

    /// <summary> How much larger the bones are than the shape they carry, where the size is in the bones already. </summary>
    private readonly float grown = 1f;

    /// <summary> Somebody without a movement, who is put in a pose by <see cref="Take"/>: as large as they are, so that two of different sizes meet. </summary>
    public BodyPose(in AnimBody body) : this(null, Larger(body.Bones, body.Size), 1f) => (grown, Build) = (body.Size, body.Build);

    private static ClipBody Larger(ClipBody body, float size) => new()
    {
        Model = body.Model, Names = body.Names, Parents = body.Parents, Rest = Array.ConvertAll(body.Rest, bone => bone with { Translation = bone.Translation * size }),
    };

    public BodyPose(FittedMotion? motion, ClipBody body, float size)
    {
        (this.motion, this.body, Size) = (motion, body, size);
        var count = body.Names.Length;
        (rest, local) = (new Xform[count], new Xform[count]);
        (places, restAt, facing, restFacing) = (new Vector3[count], new Vector3[count], new Quaternion[count], new Quaternion[count]);
        for (var i = 0; i < count; i++)
        {
            var at = body.Rest[i].Translation;
            rest[i] = new Xform(new Vector3(at.X, at.Y, at.Z), Quaternion.Normalize(body.Rest[i].Rotation), Vector3.One);
        }

        Stand(rest, restAt, restFacing);
        turns = new BoneTurn[motion?.Motion.Count ?? 0];
        boneOf = new int[turns.Length];
        for (var k = 0; k < boneOf.Length; k++)
            boneOf[k] = body.IndexOf(motion!.Motion.Bone(k));
        (hips, seat) = (body.IndexOf("n_hara"), body.IndexOf("j_kosi"));
        seatTurn = hips >= 0 && seat >= 0 ? Quaternion.Normalize(rest[hips].Rot * rest[seat].Rot) : Quaternion.Identity;
        arms = [Arm("_l"), Arm("_r")];
        panels = [Panel("f", "_l", 1), Panel("s", "_l", 0), Panel("b", "_l", -1), Panel("f", "_r", 1), Panel("s", "_r", 0), Panel("b", "_r", -1)];
        motion?.Motion.Sample(0f, turns);
        for (var k = 0; k < turns.Length; k++)
            skirtSaid |= !turns[k].Unturned && motion!.Motion.Bone(k).StartsWith("j_sk_", StringComparison.Ordinal);
    }

    private (int, int, int, int) Arm(string side) => (body.IndexOf("j_ude_b" + side), body.IndexOf("n_hhiji" + side), body.IndexOf("j_te" + side), body.IndexOf("n_hte" + side));

    private (int, int, int) Panel(string panel, string side, int which) => (body.IndexOf("j_sk_" + panel + "_a" + side), body.IndexOf("j_asi_a" + side), which);

    /// <summary> Puts them in the pose a rig of the same bones is in. </summary>
    public void Take(OwnRig rig)
    {
        rest.CopyTo(local, 0);
        for (var i = 0; i < local.Length; i++)
        {
            if (rig.Local[i] != default)
                local[i].Rot = Quaternion.Normalize(rig.Local[i]);
        }

        if (hips >= 0)
            local[hips].Pos = rig.HipsLocal;
        Follow();
    }

    /// <summary> Puts them where the movement has them at a moment of it, which goes round for ever. Who has none stays as they are. </summary>
    public void Move(float time)
    {
        if (motion == null)
            return;

        var moves = motion.Motion;
        time = moves.Duration > 0f && float.IsFinite(time) ? time - MathF.Floor(time / moves.Duration) * moves.Duration : 0f;
        moves.Sample(time, turns);
        rest.CopyTo(local, 0);
        for (var k = 0; k < turns.Length; k++)
        {
            if (boneOf[k] is >= 0 and var bone)
                (local[bone].Pos, local[bone].Rot) = motion.Bone(k, turns[k], rest[bone].Pos, rest[bone].Rot);
        }

        if (hips >= 0)
            (local[hips].Pos, local[hips].Rot) = motion.Put(time, local[hips].Pos, local[hips].Rot);
        Follow();
    }

    /// <summary> What goes along by itself: the skirt, the helpers of the arms, and how the body is made. </summary>
    private void Follow()
    {
        if (!skirtSaid && seat >= 0)
            Skirt();
        foreach (var (elbow, helper, hand, wrist) in arms)
        {
            if (elbow >= 0 && helper >= 0)
                (local[helper].Rot, local[helper].Scale) = ArmHelpers.Elbow(local[elbow].Rot);
            if (hand >= 0 && wrist >= 0)
                local[wrist].Rot = ArmHelpers.Wrist(local[hand].Rot, rest[wrist].Rot);
        }

        if (Build is { } build && build.Sizes.Length == local.Length)
        {
            for (var i = 0; i < local.Length; i++)
            {
                local[i].Pos += build.Shifts[i] * grown;
                local[i].Scale *= build.Sizes[i];
            }
        }

        Stand(local, places, facing);
    }

    /// <summary> A skirt that the movement says nothing of lies on the thighs. </summary>
    private void Skirt()
    {
        foreach (var (bone, thigh, side) in panels)
        {
            if (bone < 0 || thigh < 0)
                continue;
            var turned = Quaternion.Normalize(seatTurn * local[thigh].Rot * Quaternion.Conjugate(rest[thigh].Rot) * Quaternion.Conjugate(seatTurn));
            local[bone].Rot = Quaternion.Normalize(Quaternion.Conjugate(seatTurn) * Hangs.OnThigh(turned, side) * seatTurn * rest[bone].Rot);
        }
    }

    /// <summary> From each bone against the one it hangs on to all of them in the body's own space. </summary>
    private void Stand(Xform[] from, Vector3[] at, Quaternion[] turn)
    {
        for (var i = 0; i < from.Length; i++)
        {
            var parent = body.Parents[i];
            at[i] = parent < 0 ? from[i].Pos : at[parent] + Vector3.Transform(from[i].Pos, turn[parent]);
            turn[i] = Quaternion.Normalize(parent < 0 ? from[i].Rot : turn[parent] * from[i].Rot);
        }
    }

    /// <summary> Where the joints of a figure of bones are on them, as <see cref="PreviewClip"/> has them. False for a body that lacks one. </summary>
    public bool Joints(Span<Vector3> into)
    {
        Span<int> bones = stackalloc int[2 * PreviewClip.Joints];
        if (!PreviewClip.Find(body, bones))
            return false;
        PreviewClip.Take(places, facing, bones, into);
        foreach (ref var joint in into)
            joint *= Size;
        return true;
    }

    /// <summary> Where a bone is, for what stands out of the figure; null where there is none. </summary>
    public Vector3? Place(string bone) => body.IndexOf(bone) is >= 0 and var i ? places[i] * Size : null;

    private (BodyShape Shape, int[] Bound)? boundTo;

    /// <summary> Which bone of the body carries each bone of a shape: itself, or the nearest above it that the body has. Worked out once for a shape. </summary>
    public int[] Bind(BodyShape shape)
    {
        if (boundTo is { } known && ReferenceEquals(known.Shape, shape))
            return known.Bound;

        var bound = new int[shape.Bones.Length];
        for (var b = 0; b < bound.Length; b++)
        {
            bound[b] = body.IndexOf(shape.Bones[b]);
            for (var k = 0; bound[b] < 0 && b < shape.Above.Length && k < shape.Above[b].Length; k++)
                bound[b] = body.IndexOf(shape.Above[b][k]);
            if (bound[b] < 0)
                bound[b] = Math.Max(0, body.IndexOf(shape.OnHead[b] ? "j_kao" : "j_kosi"));
        }

        boundTo = (shape, bound);
        return bound;
    }

    /// <summary> What takes the corners of a shape from rest to where they are now: three rows for each of its bones. </summary>
    public void Rows(ReadOnlySpan<int> bound, Span<Vector4> rows)
    {
        for (var b = 0; b < bound.Length; b++)
        {
            var i = bound[b];
            var (now, back) = (Matrix4x4.CreateFromQuaternion(facing[i]), Matrix4x4.CreateFromQuaternion(Quaternion.Conjugate(restFacing[i])));
            var m = back * Matrix4x4.CreateScale(local[i].Scale) * now * (Size * grown);
            var from = restAt[i] / grown;
            var at = places[i] * Size;
            rows[3 * b] = Row(m.M11, m.M21, m.M31, at.X, from);
            rows[3 * b + 1] = Row(m.M12, m.M22, m.M32, at.Y, from);
            rows[3 * b + 2] = Row(m.M13, m.M23, m.M33, at.Z, from);
        }

        static Vector4 Row(float x, float y, float z, float at, Vector3 from) => new(x, y, z, at - (x * from.X + y * from.Y + z * from.Z));
    }
}
