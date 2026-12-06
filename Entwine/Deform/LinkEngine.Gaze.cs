using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

/// <summary>
/// Looking at the user: a character whose host says so (<see cref="Member.GazeAtLocal"/>) turns its head, its eyes
/// and a little of its upper body toward the head of the user's own character. The arithmetic is <see cref="Gaze"/>;
/// this reads the bones it goes by and writes the turns.
/// </summary>
internal sealed partial class LinkEngine
{
    /// <summary> How high above the head bone the eyes are when the body has no eye bones to tell, and how far in front, in the model's own measure. </summary>
    private const float EyesAbove = 0.075f, EyesInFront = 0.07f;

    /// <summary> Turns the heads of those who look at the user. True while any look is on, also one that is fading out. </summary>
    private bool Gazes(IReadOnlyList<Member> members, bool enabled, float dt)
    {
        Member? local = null;
        var any = false;
        foreach (var member in members)
        {
            if (member.IsLocal && member.Ready)
                local = member;
            any |= member.GazeAtLocal || member.Gaze.Weight > 0f;
        }

        if (!any)
            return false;

        // What is looked at: between the eyes of the user's own character, as its pose is this frame.
        var hasTarget = false;
        var target = Vector3.Zero;
        if (local != null)
            hasTarget = EyesOf(local.Editor!, out target, out _, out _, out _);

        var on = false;
        foreach (var member in members)
        {
            var state = member.Gaze;
            var wanted = enabled && member.GazeAtLocal && hasTarget && !ReferenceEquals(member, local);
            if (!wanted && state.Weight <= 0f)
            {
                state.Told = false;
                continue;
            }

            var editor = member.Editor;
            if (editor == null || !member.Ready || !EyesOf(editor, out var eyesWorld, out var head, out var headAt, out var eyeBones))
            {
                // Not drawn just now: the look starts over when it is back.
                state.Reset();
                continue;
            }

            // The upper body the head sits on, as the animation has it: its lower chest bone tells, and with none the body as a whole.
            var chestBone = editor.Find("j_sebo_c");
            var below = editor.Find("j_sebo_b");
            var chest = below.Valid && editor.TryGet(below, out var spine) ? Gaze.ChestFrame(spine.Rot)
                : chestBone.Valid && editor.TryGet(chestBone, out spine) ? Gaze.ChestFrame(spine.Rot)
                : GazeFrame.Model;

            // A hug turns the head itself, and an emote has the head to itself: the look makes way for both.
            var most = (1f - Math.Clamp(member.HugWeight, 0f, 1f)) * (member.Emoting ? 0f : 1f);
            var input = new GazeInput(chest, Gaze.HeadForward(headAt.Rot), Gaze.HeadUp(headAt.Rot), headAt.Pos, editor.ToModel(eyesWorld), editor.ToModel(target));
            var turn = Gaze.Step(state, input, wanted, most, dt);
            on |= state.Weight > 0f;

            if (wanted && !state.Told && state.Weight > 0.05f)
            {
                state.Told = true;
                Note?.Invoke($"{member.Label} turns its head toward you: you are {Words(state.TargetYaw, state.TargetPitch)} of where its chest faces"
                             + $"{(eyeBones ? string.Empty : "; its body has no eye bones, so its eyes stay as they are")}");
            }
            else if (!wanted && state.Told && state.Weight <= 0.05f)
            {
                state.Told = false;
                Note?.Invoke($"{member.Label} looks where its animation has it look again");
            }

            if (turn.IsNone)
                continue;

            // The upper body, then the neck, then the head, each about its own bone as it is by then.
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
                // No neck to share with: the head does all of it.
                editor.MoveSubtree(head, alone.Pos, alone.Pos, Quaternion.Normalize(turn.Head * turn.Neck), includeSelf: true, exclude: BoneRef.None);
            }

            if (!turn.Eyes.IsIdentity)
            {
                foreach (var name in EyeBones)
                {
                    var eye = editor.Find(name);
                    if (eye.Valid && editor.TryGet(eye, out var eyeAt))
                        editor.MoveSubtree(eye, eyeAt.Pos, eyeAt.Pos, turn.Eyes, includeSelf: true, exclude: BoneRef.None);
                }
            }
        }

        return on;
    }

    private static readonly string[] EyeBones = ["j_f_eye_l", "j_f_eye_r"];

    /// <summary>
    /// Where a character's eyes are, in the world: between its two eye bones, or with none a little above and in front
    /// of the head bone. False for a body without a head bone, or whose pose is not ready.
    /// </summary>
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
