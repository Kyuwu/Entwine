using System;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> Eyes that shut. A lid's bones sit at the middle of the eyeball and turn round it, as the game's own blink turns them: moving them a few
/// millimetres leaves the eye half open. How far to turn is read from the face itself: at rest the lid bones point at the edges of the lids. </summary>
internal sealed partial class LinkEngine
{
    /// <summary> Of the way from the lower lid to the upper one: how far the upper lid comes down and the lower one comes up. More than all of it together, so the lids lie on each other. </summary>
    public const float LidDown = 0.85f, LidUp = 0.31f;

    /// <summary> How far a kiss closes the eyes, as a share of the way to shut: a little, the lids heavy and held there, so the animation's blinks do not show. </summary>
    public const float KissEyesShare = 0.45f;

    /// <summary> How far apart an eye's lids are round the eyeball, in degrees: on a face that does not tell, and the least and the most a face is believed to tell. </summary>
    public const float EyeOpenUsual = 46f, EyeOpenLeast = 18f, EyeOpenMost = 68f;

    /// <summary> Below this many degrees a face's lids tell nothing: they all point the same way at rest. </summary>
    private const float EyeOpenNone = 5f;

    /// <summary> The bones of the left eye's lids and the right one's: the upper and the lower one's middle, then outer, then inner. </summary>
    private static readonly string[][] LidBones =
    [
        ["j_f_mabup_01_l", "j_f_mabdn_01_l", "j_f_mabup_02out_l", "j_f_mabdn_02out_l", "j_f_mabup_03in_l", "j_f_mabdn_03in_l"],
        ["j_f_mabup_01_r", "j_f_mabdn_01_r", "j_f_mabup_02out_r", "j_f_mabdn_02out_r", "j_f_mabup_03in_r", "j_f_mabdn_03in_r"],
    ];

    private const int LidsOfAnEye = 6;

    /// <summary> Both eyes close, <paramref name="share"/> of the way to shut, as far as <paramref name="level"/>, 0 to 1. What the animation does with the lids, a blink, gives way to it as far. </summary>
    private static bool ShutEyes(PoseEditor editor, in BodyFrame face, float level, float share = 1f)
    {
        level = Math.Clamp(level, 0f, 1f);
        if (level <= 1e-4f)
            return false;

        // In the game the outer and inner bones of a lid hang on its middle one: where each ends is settled before any is turned, or they would turn twice.
        Span<BoneRef> lids = stackalloc BoneRef[LidsOfAnEye];
        Span<Quaternion> ends = stackalloc Quaternion[LidsOfAnEye];
        Span<bool> known = stackalloc bool[LidsOfAnEye];
        var moved = false;
        foreach (var names in LidBones)
        {
            for (var lid = 0; lid < LidsOfAnEye; lid++)
                lids[lid] = editor.Find(names[lid]);

            var open = EyeOpening(editor, face, lids);
            for (var i = 0; i < LidsOfAnEye; i++)
                known[i] = LidEnd(editor, face, lids, i, (i % 2 == 0 ? LidDown * open : -LidUp * open) * share, level, out ends[i]);

            // The middle bones come first in the list, so each is turned before what hangs on it.
            for (var i = 0; i < LidsOfAnEye; i++)
                moved |= known[i] && TurnLidTo(editor, lids[i], ends[i]);
        }

        return moved;
    }

    private static bool IsLid(ReadOnlySpan<BoneRef> lids, BoneRef bone)
    {
        foreach (var lid in lids)
        {
            if (lid.Valid && lid == bone)
                return true;
        }

        return false;
    }

    /// <summary> How a lid bone is turned at rest against the bone the eye's lids hang on, and that bone. A lid bone may hang on another lid bone. </summary>
    private static bool LidAtRest(PoseEditor editor, ReadOnlySpan<BoneRef> lids, BoneRef bone, out Quaternion rest, out BoneRef eye)
    {
        (rest, eye) = (Quaternion.Identity, BoneRef.None);
        if (!bone.Valid || !editor.TryGetRestTurn(bone, out rest))
            return false;

        var above = editor.ParentOf(bone);
        for (var guard = 0; guard < LidsOfAnEye && above.Valid && IsLid(lids, above); guard++)
        {
            if (!editor.TryGetRestTurn(above, out var higher))
                return false;

            rest = Quaternion.Normalize(higher * rest);
            above = editor.ParentOf(above);
        }

        eye = above;
        return eye.Valid;
    }

    /// <summary> The axis an eye's lids turn about, in the sense of the face's side axis. The game turns them about the eye bone's own axis, which is a little off the face's. </summary>
    private static Vector3 LidHinge(in BodyFrame face, Quaternion eye)
    {
        var own = Vector3.Transform(Vector3.UnitZ, eye);
        var along = Vector3.Dot(own, face.Side);
        return MathF.Abs(along) > 0.8f ? (along > 0f ? own : -own) : face.Side;
    }

    /// <summary> How far apart one eye's lids are in the face's own pose at rest, in radians round the eyeball: the widest of the lid's three pairs of bones. </summary>
    private static float EyeOpening(PoseEditor editor, in BodyFrame face, ReadOnlySpan<BoneRef> lids)
    {
        const float rad = DeformMath.RadiansPerDegree;
        var widest = 0f;
        for (var pair = 0; pair + 1 < lids.Length; pair += 2)
        {
            if (!LidAtRest(editor, lids, lids[pair], out var up, out var eye) || !LidAtRest(editor, lids, lids[pair + 1], out var down, out var same)
                || eye != same || !editor.TryGet(eye, out var holds))
                continue;

            // The turn from where the lower lid points to where the upper one does, as the eye's bone is turned now; about the hinge, upward is the less.
            var hold = Quaternion.Normalize(holds.Rot);
            var between = Quaternion.Normalize(hold * up * Quaternion.Conjugate(down) * Quaternion.Conjugate(hold));
            var angle = -2f * MathF.Atan2(Vector3.Dot(new Vector3(between.X, between.Y, between.Z), LidHinge(face, hold)), between.W);
            widest = MathF.Max(widest, MathF.IEEERemainder(angle, 2f * MathF.PI));
        }

        return widest > EyeOpenNone * rad ? Math.Clamp(widest, EyeOpenLeast * rad, EyeOpenMost * rad) : EyeOpenUsual * rad;
    }

    /// <summary> Where one lid bone ends: turned down by <paramref name="down"/> radians about the eye's hinge from where it is at rest (below zero: up), <paramref name="level"/> of the way from where the animation has it. </summary>
    private static bool LidEnd(PoseEditor editor, in BodyFrame face, ReadOnlySpan<BoneRef> lids, int which, float down, float level, out Quaternion end)
    {
        end = Quaternion.Identity;
        var bone = lids[which];
        if (!bone.Valid || !editor.TryGet(bone, out var now))
            return false;

        var has = Quaternion.Normalize(now.Rot);
        var (open, hinge) = (has, face.Side);
        if (LidAtRest(editor, lids, bone, out var rest, out var eye) && editor.TryGet(eye, out var holds))
        {
            var hold = Quaternion.Normalize(holds.Rot);
            (open, hinge) = (Quaternion.Normalize(hold * rest), LidHinge(face, hold));
        }

        var shut = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(hinge, down) * open);
        end = Quaternion.Normalize(Quaternion.Slerp(has, shut, level));
        return float.IsFinite(end.X + end.Y + end.Z + end.W);
    }

    /// <summary> One lid bone turned to <paramref name="end"/> from wherever it is by now: the bone it hangs on may have carried it most of the way. </summary>
    private static bool TurnLidTo(PoseEditor editor, BoneRef bone, Quaternion end)
    {
        if (!editor.TryGet(bone, out var now))
            return false;

        var turn = Quaternion.Normalize(end * Quaternion.Conjugate(Quaternion.Normalize(now.Rot)));
        if (!float.IsFinite(turn.X + turn.Y + turn.Z + turn.W) || MathF.Abs(turn.W) > 1f - 1e-7f)
            return false;

        editor.MoveSubtree(bone, now.Pos, now.Pos, turn, includeSelf: true, exclude: BoneRef.None);
        return true;
    }
}
