using System;
using System.Numerics;

namespace Entwine.Deform;

internal sealed partial class EnterState
{
    /// <summary> How far the head has turned to meet the plug in its mouth, in radians: up, and to the face's left; eased, with how fast that changes. </summary>
    public Vector2 HeadMeets, HeadMeetsVelocity;

    /// <summary> The turn the head last went for, kept while the plug's base is too near the lips to read a way from. </summary>
    public Vector2 HeadMeetsWant;

    /// <summary> Written to the log that the head turns to the plug, so it is said once until the mouth is shut again. </summary>
    public bool HeadMeetsNoted;
}

internal sealed partial class LinkEngine
{
    /// <summary> How much of the plug's slant at the lips the head takes up by turning to it, and how little of a slant it leaves alone, in degrees. </summary>
    private const float HeadMeetsShare = 1f, HeadMeetsFrom = 6f;

    /// <summary> The furthest the head turns to a plug: up, down and to either side, in degrees. </summary>
    public const float HeadMeetsUp = 24f, HeadMeetsDown = 16f, HeadMeetsAside = 16f;

    /// <summary> How much of the head's turn the neck does, and how long the turn takes, in seconds. </summary>
    private const float HeadMeetsNeck = 0.35f, HeadMeetsTime = 0.5f;

    /// <summary> On a face of usual size, in metres: with the plug's base nearer the lips than this, the head keeps the turn it has. </summary>
    private const float HeadMeetsNear = 0.025f;

    /// <summary> Before the jaw, where "Head leans in" is chosen: the head turns toward a plug that passes the lips at a slant, so the plug comes in straighter and the lips can close round it. </summary>
    private bool WriteHeadMeets(Member member, SocketState socket, PoseEditor editor, in BodyFrame body, float mouth)
    {
        var e = socket.Enter;
        var face = BodyFrame.OfFace(editor, body);
        var scale = FaceScale(editor);
        var want = e.HeadMeetsWant;
        const float rad = DeformMath.RadiansPerDegree;
        // The floating friend comes in square to the face as the face is: it follows the head, so the head has nothing to turn to.
        if (mouth <= 1e-4f || e.Plug is null or { Friend: true } || !socket.Owner.Setup.MouthLean)
        {
            want = Vector2.Zero;
        }
        else if (LipsAt(editor, face, out var lips) && MouthMiddle(socket, editor, out var middle)
                 && ComesFrom(PlugLine(e), face, lips, middle, out var from, out var near) && near > HeadMeetsNear * scale)
        {
            var ahead = Vector3.Dot(from, face.Front);
            if (ahead > 0.3f)
            {
                var (up, aside) = (MathF.Atan2(Vector3.Dot(from, face.Up), ahead), MathF.Atan2(Vector3.Dot(from, face.Side), ahead));
                float Taken(float angle, float most)
                    => MathF.Sign(angle) * (most * rad - Ramp(most * rad - Ramp(MathF.Abs(angle) - HeadMeetsFrom * rad, 3f * rad) * HeadMeetsShare, 3f * rad));
                want = new Vector2(Taken(up, up >= 0f ? HeadMeetsUp : HeadMeetsDown), Taken(aside, HeadMeetsAside));
            }
        }

        if (!float.IsFinite(want.X + want.Y))
            want = Vector2.Zero;
        e.HeadMeetsWant = want;
        e.HeadMeets = new Vector2(
            SpringTo(e.HeadMeets.X, want.X, ref e.HeadMeetsVelocity.X, e.MouthDt, HeadMeetsTime),
            SpringTo(e.HeadMeets.Y, want.Y, ref e.HeadMeetsVelocity.Y, e.MouthDt, HeadMeetsTime));

        var by = e.HeadMeets * Math.Clamp(mouth, 0f, 1f);
        if (!(by.Length() > 0.2f * rad))
            return false;

        var head = editor.Find("j_kao");
        if (!head.Valid || !editor.TryGet(head, out var headAt))
            return false;

        var turn = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(face.Up, by.Y) * Quaternion.CreateFromAxisAngle(face.Side, -by.X));
        var neck = editor.Find("j_kubi");
        if (neck.Valid && editor.TryGet(neck, out var neckAt))
        {
            var first = Quaternion.Slerp(Quaternion.Identity, turn, HeadMeetsNeck);
            editor.MoveSubtree(neck, neckAt.Pos, neckAt.Pos, first, includeSelf: true, exclude: BoneRef.None);
            if (editor.TryGet(head, out var carried))
                editor.MoveSubtree(head, carried.Pos, carried.Pos, Quaternion.Normalize(turn * Quaternion.Inverse(first)), includeSelf: true, exclude: BoneRef.None);
        }
        else
        {
            editor.MoveSubtree(head, headAt.Pos, headAt.Pos, turn, includeSelf: true, exclude: BoneRef.None);
        }

        if (!e.HeadMeetsNoted && e.HeadMeets.Length() > 2f * rad && mouth > 0.9f)
        {
            e.HeadMeetsNoted = true;
            Note?.Invoke($"{member.Label} \"{socket.Setup.Name}\": the head turns to the plug, {MathF.Abs(e.HeadMeets.X) / rad:F0} degrees {(e.HeadMeets.X >= 0f ? "up" : "down")}"
                         + $" and {MathF.Abs(e.HeadMeets.Y) / rad:F0} to its {(e.HeadMeets.Y >= 0f ? "left" : "right")}");
        }

        return true;
    }

    /// <summary> Where plugs aim for in the mouth before the jaw is opened for them: a spot that goes with the head and not with how wide the mouth is. </summary>
    private static bool MouthMiddle(SocketState socket, PoseEditor editor, out Vector3 middle)
    {
        middle = default;
        if (!socket.Bone.Valid || !editor.TryGet(socket.Bone, out var bone))
            return false;

        var offset = socket.Setup.Offset;
        middle = offset == Vector3.Zero ? bone.Pos : bone.Pos + Vector3.Transform(offset, bone.Rot);
        return float.IsFinite(middle.X + middle.Y + middle.Z);
    }

    /// <summary> The way from the mouth's own spot on the head out to the plug's base, as a unit, once the plug has passed the lips; and how far in front of the lips the base is. Neither end moves with the jaw or with how the plug bends. </summary>
    private static bool ComesFrom(ReadOnlySpan<Vector3> line, in BodyFrame face, float lips, Vector3 middle, out Vector3 from, out float near)
    {
        (from, near) = (default, 0f);
        if (line.Length < 2 || !AlongLine(line, face.Front, lips, out _, out _))
            return false;

        var way = line[0] - middle;
        near = Vector3.Dot(line[0], face.Front) - lips;
        if (!(way.Length() > 1e-4f))
            return false;

        from = Vector3.Normalize(way);
        return float.IsFinite(from.X + from.Y + from.Z);
    }
}
