using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> Looking at the user: a character whose host says so (<see cref="Member.GazeAtLocal"/>) turns its head. </summary>
internal sealed partial class LinkEngine
{
    /// <summary> How high above the head bone the eyes are when the body has no eye bones to tell, and how far in front, in the model's own measure. </summary>
    private const float EyesAbove = 0.075f, EyesInFront = 0.07f;

    /// <summary> For this long after something was last in a mouth, in seconds, it counts as taken for the look: a stroke that takes the tip out of it for a moment does not have the
    /// look come on in between, and go again with the next. </summary>
    private const float MouthHolds = 2f;

    /// <summary> For this long, in seconds, whom it looks at is looked at where their eyes were last seen while the game draws them anew: under half a second, mostly. </summary>
    private const float SeenHolds = 1.5f;

    /// <summary> How long the eyes take to go over from on top of what a face has them do to where the look has them from straight ahead, into an animation and out of one, in seconds. </summary>
    private const float EyesWholeTime = 0.3f;

    /// <summary> Turns the heads of those who look at the user. </summary>
    private bool Gazes(List<Member> members, bool enabled, float dt)
    {
        Member? local = null;
        var any = false;
        foreach (var member in members)
        {
            if (member.IsLocal && member.Ready)
                local = member;
            any |= member.GazeAtLocal || member.LookAt != null || member.Gaze.Weight > 0f;
        }

        if (!any)
            return false;

        var hasTarget = false;
        var target = Vector3.Zero;
        // Where the eyes are as the animation has them, and where the hips and a kiss moved them last step: those come later in this one.
        if (local != null && (hasTarget = EyesOf(local.Editor!, out target, out _, out _, out _)))
            target = local.Moved(target);

        var on = false;
        foreach (var member in members)
        {
            var state = member.Gaze;
            // In an animation too, as far as a neck turns; but not with something in the mouth, nor a moment after.
            state.MouthAgo = MouthTaken(member) ? 0f : MathF.Min(state.MouthAgo + (float.IsFinite(dt) ? MathF.Max(dt, 0f) : 0f), 1e6f);
            var mouth = state.MouthAgo < MouthHolds;
            var wanted = enabled && member.GazeAtLocal && hasTarget && !ReferenceEquals(member, local) && !(member.Animated && mouth);
            var (aim, byEyes) = (target, true);

            // In an animation of the tab whoever plays it looks at whom they target, as in one the game plays: at their eyes where those are known.
            if (enabled && member is { Animated: true, LookAt: { } there } && !mouth)
            {
                (wanted, aim, byEyes) = (true, there, false);
                if (member.LookWho is { Ready: true, Editor: { } theirs } other && EyesOf(theirs, out var eyes, out _, out _, out _))
                {
                    (aim, byEyes) = (other.Moved(eyes), true);
                    (state.SeenEyes, state.SeenWho, state.SeenAway) = (aim, other, 0f);
                }
                else if (member.LookWho is { } away && ReferenceEquals(away, state.SeenWho) && state.SeenAway < SeenHolds)
                {
                    // Drawn anew for a moment, as when a sync plugin dresses them: where their eyes were. Where the game has them stand says nothing of how they lie or kneel.
                    state.SeenAway += float.IsFinite(dt) ? MathF.Max(dt, 0f) : 0f;
                    (aim, byEyes) = (state.SeenEyes, true);
                }
            }

            state.EyesShare = 0f;
            if (!wanted && state.Weight <= 0f)
            {
                (state.Told, state.RootKnown, state.ShownKnown) = (false, false, false);
                continue;
            }

            var editor = member.Editor;
            if (editor == null || !member.Ready || !EyesOf(editor, out var eyesWorld, out var head, out var headAt, out var eyeBones))
            {
                state.Reset();
                continue;
            }

            var chestBone = editor.Find("j_sebo_c");
            var below = editor.Find("j_sebo_b");
            var chest = below.Valid && editor.TryGet(below, out var spine) ? Gaze.ChestFrame(spine.Rot)
                : chestBone.Valid && editor.TryGet(chestBone, out spine) ? Gaze.ChestFrame(spine.Rot)
                : GazeFrame.Model;

            var most = (1f - Math.Clamp(member.HugWeight, 0f, 1f)) * (1f - Math.Clamp(member.KissWeight, 0f, 1f)) * (member.Emoting ? 0f : 1f);
            // In an animation laid on the body the head is the animation's: the look is a turn on top of it, never one that goes by the chest.
            var laid = member.Animated || member.Laid;
            var shoulders = laid && chestBone.Valid && editor.TryGet(chestBone, out var upper) ? Gaze.ChestFrame(upper.Rot).Forward : default;
            // Which way it looks is kept against the world, whatever turns the body's own space under it.
            state.Turned(editor.RootRotation);
            var input = new GazeInput(chest, Gaze.HeadForward(headAt.Rot), Gaze.HeadUp(headAt.Rot), headAt.Pos, editor.ToModel(eyesWorld), editor.ToModel(aim), laid, shoulders);
            var turn = Gaze.Step(state, input, wanted, most, dt);
            on |= state.Weight > 0f;
            state.EyesShare = eyeBones ? turn.Share : 0f;

            // Into an animation and out of one, with the look on, the eyes go over softly from on top of what a face has them do to from straight ahead, and back: in one frame
            // they would jump by all a face rolls them. With no look on they are as the pose they are in has them.
            if (state.Weight <= 1e-3f || !(dt > 0f) || !float.IsFinite(state.EyesWhole + state.EyesWholeVelocity))
                (state.EyesWhole, state.EyesWholeVelocity) = (laid ? 1f : 0f, 0f);
            else
                state.EyesWhole = Math.Clamp(DeformMath.Ease(state.EyesWhole, laid ? 1f : 0f, ref state.EyesWholeVelocity, dt, EyesWholeTime), 0f, 1f);

            if (wanted && !state.Told && state.Weight > 0.05f)
            {
                state.Told = true;
                Note?.Invoke($"{member.Label} turns its head toward {(member.LookAt != null ? "whom they target, who is" : "you: you are")} {Words(state.TargetYaw, state.TargetPitch)} of where its chest faces"
                             + $"{(member.Animated ? FormattableString.Invariant($", {state.TargetOff / DeformMath.RadiansPerDegree:F0} off its face as the animation has it, {(byEyes ? "at their eyes" : "by where they stand")}") : string.Empty)}"
                             + $"{(eyeBones ? string.Empty : "; its body has no eye bones, so its eyes stay as they are")}");
            }
            else if (wanted && state.Told && !state.ToldEyes && eyeBones && state.Weight > 0.9f)
            {
                // Said once the look is all there: by then whatever turns the eyes under it has had its time to.
                state.ToldEyes = true;
                if (EyesWere(editor) is { Length: > 0 } were)
                    Note?.Invoke($"{member.Label} looks at them fully now{were}");
            }
            else if (!wanted && state.Told && state.Weight <= 0.05f)
            {
                state.Told = state.ToldEyes = false;
                Note?.Invoke($"{member.Label} looks where its animation has it look again");
            }

            if (turn.IsNone)
                continue;

            if (!turn.Body.IsIdentity && chestBone.Valid && editor.TryGet(chestBone, out var chestAt))
                editor.MoveSubtree(chestBone, chestAt.Pos, chestAt.Pos, turn.Body, includeSelf: true, exclude: BoneRef.None);

            var neck = editor.Find("j_kubi");
            if (neck.Valid && editor.TryGet(neck, out var neckAt))
            {
                editor.MoveSubtree(neck, neckAt.Pos, neckAt.Pos, turn.Neck, includeSelf: true, exclude: BoneRef.None);
                if (editor.TryGet(head, out var carried))
                    editor.MoveSubtree(head, carried.Pos, carried.Pos, turn.Head, includeSelf: true, exclude: BoneRef.None);
            }
            else if (editor.TryGet(head, out var alone))
            {
                editor.MoveSubtree(head, alone.Pos, alone.Pos, Quaternion.Normalize(turn.Head * turn.Neck), includeSelf: true, exclude: BoneRef.None);
            }

        }

        return on;
    }

    /// <summary> The eyes of those who look at somebody, once the faces are written: they end where the look has them (<see cref="GazeState.EyeYaw"/>), from straight ahead in the head as it is
    /// by then, and not on top of whatever turned them before. A face that rolls the eyes up came after the look, and the eyes were then that much above whom they looked at; and what the
    /// game itself has the eyes do under an animation laid on the body is for another pose than the one that shows. As far as the look is on: with none of it the eyes are left alone. </summary>
    private static void GazeEyes(List<Member> members)
    {
        foreach (var member in members)
        {
            var state = member.Gaze;
            var share = Math.Clamp(state.EyesShare, 0f, 1f);
            state.EyesShare = 0f;
            if (!(share > 1e-4f) || member.Editor is not { } editor || !member.Ready)
                continue;

            var head = editor.Find("j_kao");
            if (!head.Valid || !editor.TryGet(head, out var headAt) || !headAt.IsFinite)
                continue;

            var turn = Gaze.EyesTurn(Gaze.HeadUp(headAt.Rot), Gaze.HeadForward(headAt.Rot), state.EyeYaw, state.EyePitch);
            foreach (var name in EyeBones)
            {
                var eye = editor.Find(name);
                if (!eye.Valid || !editor.TryGet(eye, out var now) || !now.IsFinite)
                    continue;

                // In an animation, from straight ahead: that is how the eye sits at rest on the bone it hangs on. Where that cannot be read, and in a pose of the body's own,
                // on top of how it is, as far as the look is on: there a face that rolls the eyes keeps doing so, as it always did. Into an animation and out of one, between.
                var by = Quaternion.Slerp(Quaternion.Identity, turn, share);
                var wholly = Math.Clamp(state.EyesWhole, 0f, 1f);
                if (wholly > 0f && editor.ParentOf(eye) is { Valid: true } above && editor.TryGet(above, out var carried) && carried.IsFinite && editor.TryGetRestTurn(eye, out var rest))
                {
                    var whole = Quaternion.Normalize(Quaternion.Normalize(turn * Quaternion.Normalize(carried.Rot * rest)) * Quaternion.Conjugate(Quaternion.Normalize(now.Rot)));
                    var straight = Quaternion.Slerp(Quaternion.Identity, whole.W < 0f ? Quaternion.Negate(whole) : whole, share);
                    by = wholly >= 1f ? straight : Quaternion.Slerp(by, straight, wholly);
                }

                by = Quaternion.Normalize(by);
                if (!by.IsIdentity && float.IsFinite(by.X + by.Y + by.Z + by.W))
                    editor.MoveSubtree(eye, now.Pos, now.Pos, by, includeSelf: true, exclude: BoneRef.None);
            }
        }
    }

    /// <summary> For the log: how far each eye is turned from straight ahead in the head this frame, before anything of this plugin has turned it: what the game or a posing tool
    /// has them do under the pose that shows. Nothing where they are straight. </summary>
    private static string EyesWere(PoseEditor editor)
    {
        Span<float> off = stackalloc float[2];
        for (var i = 0; i < 2; i++)
        {
            var eye = editor.Find(EyeBones[i]);
            if (!eye.Valid || !editor.TryGet(eye, out var now) || editor.ParentOf(eye) is not { Valid: true } above || !editor.TryGet(above, out var carried) || !editor.TryGetRestTurn(eye, out var rest))
                return string.Empty;

            var turned = Quaternion.Normalize(now.Rot * Quaternion.Conjugate(Quaternion.Normalize(carried.Rot * rest)));
            off[i] = 2f * MathF.Acos(Math.Clamp(MathF.Abs(turned.W), 0f, 1f)) / DeformMath.RadiansPerDegree;
        }

        return off[0] < 1f && off[1] < 1f || !float.IsFinite(off[0] + off[1]) ? string.Empty : FormattableString.Invariant($"; under that its eyes are turned {off[0]:F0} and {off[1]:F0} degrees from straight ahead by something else");
    }

    /// <summary> Something is in their mouth: then their head is where that is. </summary>
    private static bool MouthTaken(Member member)
    {
        foreach (var socket in member.Sockets)
        {
            if (socket.Occupant != null && socket.Setup.Template == PartTemplates.Mouth)
                return true;
        }

        return false;
    }

    private static readonly string[] EyeBones = ["j_f_eye_l", "j_f_eye_r"];

    /// <summary> Where a character's eyes are, in the world: between its two eye bones, or with none a little above and in front of the head bone. </summary>
    private static bool EyesOf(PoseEditor editor, out Vector3 eyes, out BoneRef head, out Xform headAt, out bool eyeBones)
    {
        eyes = default;
        headAt = default;
        eyeBones = false;
        head = editor.Find("j_kao");
        if (!head.Valid || !editor.TryGet(head, out headAt) || !headAt.IsFinite)
            return false;

        var left = editor.Find(EyeBones[0]);
        var right = editor.Find(EyeBones[1]);
        if (left.Valid && right.Valid && editor.TryGet(left, out var l) && editor.TryGet(right, out var r) && l.IsFinite && r.IsFinite)
        {
            eyeBones = true;
            eyes = editor.ToWorld((l.Pos + r.Pos) * 0.5f);
            return true;
        }

        eyes = editor.ToWorld(headAt.Pos + Gaze.HeadUp(headAt.Rot) * EyesAbove + Gaze.HeadForward(headAt.Rot) * EyesInFront);
        return true;
    }

    private static string Words(float yaw, float pitch)
    {
        var side = yaw / DeformMath.RadiansPerDegree;
        var height = pitch / DeformMath.RadiansPerDegree;
        return $"{MathF.Abs(side):F0} degrees to the {(side >= 0f ? "left" : "right")} and {MathF.Abs(height):F0} {(height >= 0f ? "up" : "down")}";
    }
}
