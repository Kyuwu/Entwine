using System;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.Havok.Animation.Rig;

namespace Entwine.Cum;

/// <summary> Moves one stand-in's 256 cum bones to this frame's pieces, after the game's animation and before drawing.
/// The stand-in is placed and scaled so the game's culling box holds every piece. </summary>
internal sealed unsafe class StandInBones
{
    /// <summary> The smallest scale a stand-in is drawn at: a box of 2 m round its middle. The game's sphere lags a frame behind,
    /// so it has to hold pieces that have just flown out. </summary>
    public const float LeastScale = 1f;

    /// <summary> How far inside the model's box the farthest piece stays: its reach times this is the box. </summary>
    public const float Margin = 1.25f;

    /// <summary> The scale of a piece that is folded away. </summary>
    public const float Folded = 1e-4f;

    private const int None = -1;

    private readonly short[] index = new short[CumStandInPose.Pieces];
    private nint rig;
    private int rigBones;

    /// <summary> How many of the 256 cum bones the skeleton read last had. </summary>
    public int Found { get; private set; }

    public StandInBones() => Array.Fill(index, (short)None);

    /// <summary> A piece is shown when it has a size and is somewhere. </summary>
    public static bool Shown(in CumBonePose piece)
        => (piece.Size.X > 0f || piece.Size.Y > 0f || piece.Size.Z > 0f) && float.IsFinite(piece.At.X) && float.IsFinite(piece.At.Y) && float.IsFinite(piece.At.Z)
           && float.IsFinite(piece.Size.X) && float.IsFinite(piece.Size.Y) && float.IsFinite(piece.Size.Z);

    /// <summary> How far a piece reaches round its middle, in metres: the model's own piece times its largest size. </summary>
    public static float Reach(int bone, in CumBonePose piece)
    {
        var most = MathF.Max(MathF.Abs(piece.Size.X), MathF.Max(MathF.Abs(piece.Size.Y), MathF.Abs(piece.Size.Z)));
        if (bone < CumModelWriter.FirstSplat)
            return CumModelWriter.DropRadius * most;
        if (bone < CumModelWriter.FirstRing)
            return CumModelWriter.SplatRadius * 1.15f * most;
        return CumModelWriter.RingRadius * (most + 1f); // the end caps stick out along the rope by one ring radius
    }

    /// <summary> Where the stand-in goes and how big it is drawn: the middle of its shown pieces' box, and a scale that keeps them all well inside the model's. </summary>
    public static (Vector3 Middle, float Scale, int Shown) Placement(CumStandInPose pose)
    {
        var low = new Vector3(float.MaxValue);
        var high = new Vector3(float.MinValue);
        var shown = 0;
        var bones = pose.Bones;
        for (var b = 0; b < bones.Length; b++)
        {
            ref readonly var piece = ref bones[b];
            if (!Shown(piece))
                continue;

            var reach = new Vector3(Reach(b, piece));
            low = Vector3.Min(low, piece.At - reach);
            high = Vector3.Max(high, piece.At + reach);
            shown++;
        }

        if (shown == 0)
            return (Vector3.Zero, LeastScale, 0);

        var middle = (low + high) * 0.5f;
        var half = high - middle;
        var most = MathF.Max(half.X, MathF.Max(half.Y, half.Z));
        return (middle, MathF.Max(LeastScale, Margin * most / CumModelWriter.Reach), shown);
    }

    /// <summary> The scale to set on the stand-in so the game ends up at "scale" after multiplying by the model's "own" scale.
    /// The game culls by that result; too small, and cum disappears while still in view. </summary>
    public static float DrawScale(float scale, float own)
        => float.IsFinite(own) && own > 1e-3f ? scale / own : scale;

    /// <summary> How many shown pieces reach out of a sphere: with the game's own culling sphere, those that can go while still in view. </summary>
    public static int Outside(CumStandInPose pose, Vector3 centre, float radius)
    {
        var outside = 0;
        var bones = pose.Bones;
        for (var b = 0; b < bones.Length; b++)
        {
            ref readonly var piece = ref bones[b];
            if (Shown(piece) && !(Vector3.Distance(piece.At, centre) + Reach(b, piece) <= radius))
                outside++;
        }

        return outside;
    }

    /// <summary> The live pose of the skeleton's first part, or null while it has none in step. </summary>
    private static FFXIVClientStructs.Havok.Animation.Rig.hkaPose* PoseOf(Skeleton* skeleton)
    {
        if (skeleton == null || skeleton->PartialSkeletons == null || skeleton->PartialSkeletonCount == 0)
            return null;

        var pose = skeleton->PartialSkeletons[0].GetHavokPose(0);
        return pose == null || pose->Skeleton == null || pose->ModelPose.Data == null || pose->ModelInSync == 0 ? null : pose;
    }

    /// <summary> The skeleton's first part as Havok has it, in step or not: its bone names do not need the pose. </summary>
    private static hkaSkeleton* RigOf(Skeleton* skeleton)
    {
        if (skeleton == null || skeleton->PartialSkeletons == null || skeleton->PartialSkeletonCount == 0)
            return null;

        var pose = skeleton->PartialSkeletons[0].GetHavokPose(0);
        return pose == null || pose->Skeleton == null || pose->Skeleton->Bones.Data == null ? null : pose->Skeleton;
    }

    /// <summary> Finds the 256 cum bones by name, once per skeleton the game loaded; how many there are. </summary>
    public int Find(Skeleton* skeleton)
    {
        var skeletonRig = RigOf(skeleton);
        if (skeletonRig == null)
        {
            // Nothing is kept, so the next skeleton is read anew.
            rig = 0;
            rigBones = 0;
            return Found = 0;
        }

        if ((nint)skeletonRig == rig && skeletonRig->Bones.Length == rigBones)
            return Found;

        rig = (nint)skeletonRig;
        rigBones = skeletonRig->Bones.Length;
        Array.Fill(index, (short)None);
        var found = 0;
        for (var i = 0; i < rigBones && i <= short.MaxValue; i++)
        {
            // Havok keeps a flag in the name pointer's lowest bit.
            var bone = CumBone((byte*)((ulong)skeletonRig->Bones.Data[i].Name.StringAndFlag & ~1UL));
            if (bone < 0 || index[bone] != None)
                continue;

            index[bone] = (short)i;
            found++;
        }

        return Found = found;
    }

    /// <summary> 0 to 255 for a name j_cum_000 to j_cum_255, else -1. </summary>
    internal static int CumBone(byte* name)
    {
        if (name == null)
            return -1;

        ReadOnlySpan<byte> prefix = "j_cum_"u8;
        for (var i = 0; i < prefix.Length; i++)
        {
            if (name[i] != prefix[i])
                return -1;
        }

        var value = 0;
        for (var i = 0; i < 3; i++)
        {
            var digit = name[prefix.Length + i] - '0';
            if (digit is < 0 or > 9)
                return -1;
            value = value * 10 + digit;
        }

        return name[prefix.Length + 3] == 0 && value < CumStandInPose.Pieces ? value : -1;
    }

    /// <summary> Writes every cum bone: shown pieces go to their place, hidden ones shrink to nothing.
    /// Returns false when the skeleton is not ready to be written. </summary>
    public bool Write(Skeleton* skeleton, CumStandInPose pose)
    {
        var havok = PoseOf(skeleton);
        if (havok == null || Find(skeleton) == 0)
            return false;

        var turnBack = Quaternion.Conjugate(Quaternion.Normalize(skeleton->Transform.Rotation));
        var root = (Vector3)skeleton->Transform.Position;
        var scale = ((Vector3)skeleton->Transform.Scale).Y;
        if (!float.IsFinite(scale) || scale < 1e-4f)
            return false;

        var length = havok->ModelPose.Length;
        var bones = pose.Bones;
        for (var b = 0; b < CumStandInPose.Pieces; b++)
        {
            int at = index[b];
            if (at < 0 || at >= length)
                continue;

            var target = havok->ModelPose.Data + at;
            var from = Shown(bones[b]) ? b : b >= CumStandInPose.Rings ? NearestShownRing(bones, b) : None;
            if (from != None)
            {
                ref readonly var piece = ref bones[from];
                var turn = Quaternion.Normalize(turnBack * piece.Turn);
                var size = piece.Size / scale;
                var offset = CumModelWriter.BoneOffset(b, Vector3.Transform(piece.At - root, turnBack) / scale, turn, size);
                if (float.IsFinite(offset.X) && float.IsFinite(offset.Y) && float.IsFinite(offset.Z) && float.IsFinite(turn.W))
                {
                    Set(target, offset, turn, size);
                    continue;
                }
            }

            Set(target, Vector3.Zero, Quaternion.Identity, new Vector3(Folded));
        }

        return true;
    }

    /// <summary> The shown ring of the same tube nearest to ring bone <paramref name="bone"/>, or <see cref="None"/> when the tube shows none. </summary>
    internal static int NearestShownRing(ReadOnlySpan<CumBonePose> bones, int bone)
    {
        var first = bone - (bone - CumStandInPose.Rings) % CumStandInPose.RingsPerTube;
        var last = first + CumStandInPose.RingsPerTube - 1;
        for (var step = 1; step < CumStandInPose.RingsPerTube; step++)
        {
            if (bone - step >= first && Shown(bones[bone - step]))
                return bone - step;
            if (bone + step <= last && Shown(bones[bone + step]))
                return bone + step;
        }

        return None;
    }

    /// <summary> Where a piece's middle is in the world now, as the skeleton holds it; false for a bone it does not have. </summary>
    public bool ReadBack(Skeleton* skeleton, int bone, out Vector3 world)
    {
        world = default;
        var havok = PoseOf(skeleton);
        if (havok == null || bone < 0 || bone >= CumStandInPose.Pieces || Find(skeleton) == 0)
            return false;

        int at = index[bone];
        if (at < 0 || at >= havok->ModelPose.Length)
            return false;

        var t = havok->ModelPose.Data + at;
        var move = new Vector3(t->Translation.X, t->Translation.Y, t->Translation.Z);
        var turn = new Quaternion(t->Rotation.X, t->Rotation.Y, t->Rotation.Z, t->Rotation.W);
        var size = new Vector3(t->Scale.X, t->Scale.Y, t->Scale.Z);
        var model = move + Vector3.Transform(CumModelWriter.RestCentre(bone) * size, turn);
        world = (Vector3)skeleton->Transform.Position + Vector3.Transform(model * (Vector3)skeleton->Transform.Scale, Quaternion.Normalize(skeleton->Transform.Rotation));
        return true;
    }

    private static void Set(FFXIVClientStructs.Havok.Common.Base.Math.QsTransform.hkQsTransformf* target, Vector3 move, Quaternion turn, Vector3 size)
    {
        // The fourth components stay as the game had them.
        target->Translation.X = move.X;
        target->Translation.Y = move.Y;
        target->Translation.Z = move.Z;
        target->Rotation.X = turn.X;
        target->Rotation.Y = turn.Y;
        target->Rotation.Z = turn.Z;
        target->Rotation.W = turn.W;
        target->Scale.X = size.X;
        target->Scale.Y = size.Y;
        target->Scale.Z = size.Z;
    }
}
