using System;
using System.Collections.Generic;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.Havok.Animation.Rig;
using FFXIVClientStructs.Havok.Common.Base.Math.QsTransform;

namespace Entwine.Deform;

/// <summary> The game moves hair, breasts and clothes by the pose its own animation has the body in. While one of ours is laid on the body, that step is lent our pose;
/// right after it the game has its own back, and what the step moved stays moved against the bone it hangs on. </summary>
internal sealed unsafe partial class PoseEditor
{
    /// <summary> The game's own mark for a bone whose place against the one it hangs on has to be worked out anew. </summary>
    private const uint LocalStale = 1;

    /// <summary> Less than this is only how numbers are rounded, in radians and in metres. </summary>
    private const float SwungTurn = 0.0002f, SwungShift = 0.00002f;

    /// <summary> For how many frames what physics did stays when the step was not lent our pose in them. </summary>
    private const int SwingKeeps = 10;

    /// <summary> Brings all of a pose up to date in model space: the game's own function, which that step calls first as well. </summary>
    internal static Action<nint> SyncModel = static pose => ((hkaPose*)pose)->SyncModelSpace();

    /// <summary> How a bone went from one place to another, for all that hangs on it. </summary>
    private readonly record struct Carry(Quaternion Turn, Vector3 From, Vector3 To)
    {
        public static Carry Of(in Xform from, in Xform to) => new(Quaternion.Normalize(to.Rot * Quaternion.Conjugate(from.Rot)), from.Pos, to.Pos);

        public Xform Takes(in Xform bone) => new(To + Vector3.Transform(bone.Pos - From, Turn), Quaternion.Normalize(Turn * bone.Rot), bone.Scale);
    }

    private LaidBone[] lending = [];
    private int lendingCount;

    private nint lentTo;
    private readonly hkaPose*[] lentPoses = new hkaPose*[MaxPartials];
    private readonly hkQsTransformf[][] had = new hkQsTransformf[MaxPartials][], gave = new hkQsTransformf[MaxPartials][];
    private hkQsTransformf[] hadLocal = [], came = [];
    private uint[] hadFlags = [];
    private byte hadLocalInSync;

    /// <summary> For each bone while our pose is lent: which of the lent ones it is, counted from 1, which one carries it, how that one goes back, and whether it went back just as it was. </summary>
    private int[] lentAs = [], lentBy = [];
    private Carry[] goesBack = [];
    private bool[] justAsWas = [], stiff = [];

    private readonly List<int> ownJiggle = new();

    private Quaternion[] swungTurn = [];
    private Vector3[] swungShift = [];
    private bool[] swung = [];
    private bool lentSince;
    private int unlent;

    /// <summary> In how many frames on end the step was lent our pose, how many bones it moved in the last of them, and how far the furthest went, in metres; for the log. </summary>
    public int LentFor { get; private set; }
    public (int Bones, float Most) Swings { get; private set; }

    /// <summary> The pose to lend from the next step on: bones of the main skeleton, each against the one it hangs on. To be said in every frame an animation is laid. </summary>
    public void WillLend(ReadOnlySpan<LaidBone> bones)
    {
        if (lending.Length < bones.Length)
            lending = new LaidBone[bones.Length];
        bones.CopyTo(lending);
        lendingCount = bones.Length;
        unlent = lentSince ? 0 : unlent + 1;
        lentSince = false;
        if (unlent > SwingKeeps)
            ForgetSwings();
    }

    /// <summary> In the frame that runs this bone jiggles by Entwine's own hand: the game's physics leaves it alone. </summary>
    public void JigglesItself(BoneRef bone)
    {
        if (bone is { Partial: 0, Index: >= 0 })
            ownJiggle.Add(bone.Index);
    }

    /// <summary> Entwine's own hand jiggles this bone of the main skeleton now. </summary>
    public bool IsOwnJiggle(int bone) => ownJiggle.Contains(bone);

    /// <summary> How physics has a bone otherwise than the animation that was lent to it: turned in its own axes, and shifted. Only for bones of the lent pose, as a tail or a skirt. </summary>
    public bool TryGetSwing(BoneRef bone, out Quaternion turn, out Vector3 shift)
    {
        (turn, shift) = (Quaternion.Identity, Vector3.Zero);
        if (bone.Partial != 0 || (uint)bone.Index >= (uint)swung.Length || !swung[bone.Index])
            return false;

        (turn, shift) = (swungTurn[bone.Index], swungShift[bone.Index]);
        return true;
    }

    private void ForgetSwings()
    {
        Array.Clear(swung);
        (unlent, LentFor, Swings) = (0, 0, (0, 0f));
    }

    /// <summary> Just before the game's physics: the body takes the pose that was laid on it last. False, with nothing changed, when none was or the game keeps showing that one. </summary>
    public bool Lend(Skeleton* found)
    {
        lentTo = 0;
        if (lendingCount == 0 || laidCount == 0)
        {
            ForgetSwings();
            return false;
        }

        if (!SameBody(found) || lentPoses[0] == null)
            return false;

        var pose = lentPoses[0];
        var tree = trees[0]!;
        if (LaidIsHeld(pose, tree))
        {
            lentSince = true;
            return false;
        }

        var count = tree.Order.Length;
        if (lentAs.Length < count)
        {
            (lentAs, lentBy, goesBack) = (new int[count], new int[count], new Carry[count]);
            (justAsWas, stiff) = (new bool[count], new bool[count]);
            (swungTurn, swungShift, swung) = (new Quaternion[count], new Vector3[count], new bool[count]);
        }

        Keep(pose->ModelPose.Data, count, ref had[0]!);
        var local = pose->LocalPose.Data != null && pose->LocalPose.Length >= count ? pose->LocalPose.Data : null;
        if (local != null)
            Keep(local, count, ref hadLocal);
        var flags = pose->BoneFlags.Data != null && pose->BoneFlags.Length >= count ? pose->BoneFlags.Data : null;
        if (flags != null)
        {
            if (hadFlags.Length < count)
                hadFlags = new uint[count];
            new ReadOnlySpan<uint>(flags, count).CopyTo(hadFlags);
        }

        hadLocalInSync = pose->LocalInSync;
        var data = pose->ModelPose.Data;
        var fits = Take(data, local, tree, count);
        if (!fits)
        {
            PutBack(had[0], data, count);
            if (local != null)
                PutBack(hadLocal, local, count);
            return false;
        }

        Keep(data, count, ref gave[0]!);
        foreach (var (partial, root, anchor) in anchors)
        {
            if (lentPoses[partial] == null || (uint)anchor >= (uint)count || lentBy[anchor] < 0)
                continue;

            var hung = lentPoses[partial]->ModelPose.Data;
            var carry = Carry.Of(Read(had[0][anchor]), Read(data[anchor]));
            var (order, to) = (trees[partial]!.Order, trees[partial]!.End[root]);
            for (var k = trees[partial]!.First[root]; k < to; k++)
                Put(ref hung[order[k]], carry.Takes(Read(had[partial][order[k]])));
        }

        for (var p = 1; p < partialCountLent; p++)
        {
            if (lentPoses[p] != null)
                Keep(lentPoses[p]->ModelPose.Data, lentPoses[p]->ModelPose.Length, ref gave[p]!);
        }

        lentTo = (nint)found;
        return true;
    }

    private int partialCountLent;

    /// <summary> Finds the poses anew, as the ones of the last frame may be gone: only with the same rigs as when it was laid, and brought up to date as that step would do it. </summary>
    private bool SameBody(Skeleton* found)
    {
        if (found == null || (nint)found != signature[0] || found->PartialSkeletons == null || found->PartialSkeletonCount == 0)
            return false;

        partialCountLent = Math.Min((int)found->PartialSkeletonCount, MaxPartials);
        for (var p = 0; p < partialCountLent; p++)
        {
            lentPoses[p] = null;
            var pose = found->PartialSkeletons[p].GetHavokPose(LivePose);
            if (pose == null || pose->Skeleton == null || (nint)pose->Skeleton != signature[p + 1] || pose->ModelPose.Data == null || treeSeen[p] != frame
                || trees[p] is not { } tree || tree.Order.Length != pose->ModelPose.Length || p > 0 && !anchors.Exists(a => a.Partial == p && a.Root < tree.Order.Length))
                continue;

            if (pose->ModelInSync == 0)
                SyncModel((nint)pose);
            if (pose->ModelInSync == 0)
                continue;

            lentPoses[p] = pose;
            if (p > 0)
                Keep(pose->ModelPose.Data, pose->ModelPose.Length, ref had[p]!);
        }

        return true;
    }

    /// <summary> The lent bones take their turn and place from the roots down, and all else of the main skeleton goes along. False when one would be nowhere. </summary>
    private bool Take(hkQsTransformf* data, hkQsTransformf* local, Tree tree, int count)
    {
        Array.Clear(lentAs);
        for (var k = 0; k < lendingCount; k++)
        {
            if ((uint)lending[k].Index < (uint)count)
                lentAs[lending[k].Index] = k + 1;
        }

        foreach (var i in tree.Order)
        {
            int above = tree.Parents[i];
            var held = above >= 0 && above < count;
            var by = held ? lentBy[above] : -1;
            lentBy[i] = by;
            var given = lentAs[i];
            if (given == 0 && by < 0)
                continue;

            var was = Read(had[0][i]);
            var now = was;
            if (given > 0)
            {
                ref readonly var bone = ref lending[given - 1];
                var on = held ? Read(data[above]) : Nowhere;
                now = Under(on, new Xform(bone.At, bone.Turn, was.Scale));
                (lentBy[i], goesBack[i]) = (i, Carry.Of(was, now));
                if (local != null)
                    Put(ref local[i], new Xform(bone.At, bone.Turn, was.Scale));
            }
            else
            {
                now = goesBack[by].Takes(was);
            }

            if (!Sane(now))
                return false;
            Put(ref data[i], now);
        }

        return true;
    }

    /// <summary> Just after the game's physics: the body has the pose of the game's animation again, and what hangs on it keeps what physics did to it. </summary>
    public void TakeBack(Skeleton* found)
    {
        var lent = lentTo;
        lentTo = 0;
        if (lent == 0 || (nint)found != lent || found->PartialSkeletons == null)
            return;

        for (var p = 0; p < partialCountLent; p++)
        {
            var pose = p < found->PartialSkeletonCount ? found->PartialSkeletons[p].GetHavokPose(LivePose) : null;
            if (lentPoses[p] == null || pose != lentPoses[p] || (nint)pose->Skeleton != signature[p + 1])
                lentPoses[p] = null;
            else if (pose->ModelInSync == 0)
                SyncModel((nint)pose);
        }

        if (lentPoses[0] == null)
            return;

        lentSince = true;
        LentFor++;
        Swings = (0, 0f);
        var main = lentPoses[0];
        var tree = trees[0]!;
        var data = main->ModelPose.Data;
        var count = tree.Order.Length;
        Keep(data, count, ref came);
        Array.Clear(stiff);
        foreach (var i in ownJiggle)
        {
            if (i < count && lentAs[i] == 0)
                stiff[i] = true;
        }

        var local = main->LocalPose.Data != null && main->LocalPose.Length >= count ? main->LocalPose.Data : null;
        foreach (var i in tree.Order)
        {
            justAsWas[i] = false;
            var by = lentBy[i];
            if (by < 0)
                continue;

            int above = tree.Parents[i];
            var held = above >= 0 && above < count;
            var plain = !held || lentBy[above] < 0 || justAsWas[above];
            if (by == i)
            {
                GoBack(i, held ? above : -1, plain, data, local);
                continue;
            }

            // What Entwine jiggles itself is as if physics had never touched it, and all that hangs on it.
            stiff[i] |= held && stiff[above];
            var is_ = stiff[i] ? gave[0][i] : came[i];
            if (plain && Same(is_, gave[0][i]))
            {
                (data[i], justAsWas[i]) = (had[0][i], true);
                continue;
            }

            // The fourth numbers, and the size, are as physics left them.
            Put(ref data[i], goesBack[by].Takes(Read(is_)));
            Count(is_, gave[0][i]);
        }

        if (main->BoneFlags.Data != null && main->BoneFlags.Length >= count && hadFlags.Length >= count)
        {
            foreach (var i in tree.Order)
            {
                if (lentAs[i] > 0)
                    main->BoneFlags.Data[i] |= hadFlags[i] & LocalStale;
            }

            main->LocalInSync = Math.Min(main->LocalInSync, hadLocalInSync);
        }

        foreach (var (partial, root, anchor) in anchors)
        {
            if (lentPoses[partial] == null || (uint)anchor >= (uint)count || lentBy[anchor] < 0)
                continue;

            // A tool that turned the head took the face and the hair along; where none did they go back by the head as it was lent.
            var hung = lentPoses[partial]->ModelPose.Data;
            var still = Same(hung[root], gave[partial][root]);
            var carry = still ? Carry.Of(Read(gave[0][anchor]), Read(had[0][anchor])) : Carry.Of(Read(came[anchor]), Read(data[anchor]));
            var (order, to) = (trees[partial]!.Order, trees[partial]!.End[root]);
            for (var k = trees[partial]!.First[root]; k < to; k++)
            {
                var i = order[k];
                if (still && Same(hung[i], gave[partial][i]))
                {
                    hung[i] = had[partial][i];
                    continue;
                }

                Count(hung[i], gave[partial][i]);
                Put(ref hung[i], carry.Takes(Read(hung[i])));
            }
        }
    }

    /// <summary> A lent bone goes back to where the game had it. What physics or a posing tool did to it meanwhile stays on it, and is kept for <see cref="TryGetSwing"/>. </summary>
    private void GoBack(int i, int above, bool plain, hkQsTransformf* data, hkQsTransformf* local)
    {
        var (now, lent, was) = (Read(came[i]), Read(gave[0][i]), Read(had[0][i]));
        var (onNow, onLent, onWas) = above >= 0 ? (Read(came[above]), Read(gave[0][above]), Read(had[0][above])) : (Nowhere, Nowhere, Nowhere);
        var (isNow, wasLent, hung) = (Against(onNow, now), Against(onLent, lent), Against(onWas, was));
        var turned = Quaternion.Normalize(Quaternion.Conjugate(wasLent.Rot) * isNow.Rot);
        var shifted = isNow.Pos - wasLent.Pos;
        var turns = 2f * new Vector3(turned.X, turned.Y, turned.Z).Length() > SwungTurn;
        var shifts = shifted.LengthSquared() > SwungShift * SwungShift;
        swung[i] = (turns || shifts) && float.IsFinite(turned.X + turned.Y + turned.Z + turned.W + shifted.X + shifted.Y + shifted.Z);
        if (swung[i])
            (swungTurn[i], swungShift[i]) = (turned.W < 0f ? -turned : turned, shifted);

        // Lending changes no size, so one that is different now is a posing tool's, and stays.
        var size = data[i].Scale;
        (data[i], data[i].Scale) = (had[0][i], size);
        justAsWas[i] = plain && !swung[i];
        if (local != null)
        {
            size = local[i].Scale;
            (local[i], local[i].Scale) = (hadLocal[i], size);
        }

        if (!justAsWas[i])
        {
            var goes = swung[i] ? new Xform(hung.Pos + swungShift[i], Quaternion.Normalize(hung.Rot * swungTurn[i]), was.Scale) : hung;
            Put(ref data[i], Under(above >= 0 ? Read(data[above]) : Nowhere, goes));
            if (local != null && swung[i])
                Put(ref local[i], goes);
        }

        goesBack[i] = Carry.Of(now, Read(data[i]));
    }

    private void Count(in hkQsTransformf now, in hkQsTransformf lent)
    {
        if (Same(now, lent))
            return;

        var (a, b) = (now.Translation, lent.Translation);
        Swings = (Swings.Bones + 1, MathF.Max(Swings.Most, Vector3.Distance(new Vector3(a.X, a.Y, a.Z), new Vector3(b.X, b.Y, b.Z))));
    }

    private static readonly Xform Nowhere = new(Vector3.Zero, Quaternion.Identity, Vector3.One);

    private static Xform Under(in Xform on, in Xform bone) => new(on.Pos + Vector3.Transform(bone.Pos, on.Rot), Quaternion.Normalize(on.Rot * bone.Rot), bone.Scale);

    private static Xform Against(in Xform on, in Xform bone)
    {
        var back = Quaternion.Conjugate(on.Rot);
        return new Xform(Vector3.Transform(bone.Pos - on.Pos, back), Quaternion.Normalize(back * bone.Rot), bone.Scale);
    }

    private static Xform Read(in hkQsTransformf t)
        => new(new Vector3(t.Translation.X, t.Translation.Y, t.Translation.Z), new Quaternion(t.Rotation.X, t.Rotation.Y, t.Rotation.Z, t.Rotation.W), new Vector3(t.Scale.X, t.Scale.Y, t.Scale.Z));

    /// <summary> The place and the turn alone: the size and the unused fourth numbers stay. </summary>
    private static void Put(ref hkQsTransformf t, in Xform bone)
    {
        (t.Translation.X, t.Translation.Y, t.Translation.Z) = (bone.Pos.X, bone.Pos.Y, bone.Pos.Z);
        (t.Rotation.X, t.Rotation.Y, t.Rotation.Z, t.Rotation.W) = (bone.Rot.X, bone.Rot.Y, bone.Rot.Z, bone.Rot.W);
    }

    private static bool Same(in hkQsTransformf a, in hkQsTransformf b)
    {
        fixed (hkQsTransformf* one = &a, other = &b)
            return new ReadOnlySpan<byte>(one, sizeof(hkQsTransformf)).SequenceEqual(new ReadOnlySpan<byte>(other, sizeof(hkQsTransformf)));
    }

    private static void Keep(hkQsTransformf* from, int count, ref hkQsTransformf[] into)
    {
        if (into == null || into.Length < count)
            into = new hkQsTransformf[count];
        new ReadOnlySpan<hkQsTransformf>(from, count).CopyTo(into);
    }

    private static void PutBack(hkQsTransformf[] from, hkQsTransformf* into, int count) => from.AsSpan(0, count).CopyTo(new Span<hkQsTransformf>(into, count));
}
