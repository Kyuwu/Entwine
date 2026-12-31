using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Anims;

/// <summary> The folders of the tab, in their order. The first two are the user's own and lie over the others; of the rest each animation is in one:
/// an everyday one among the cuddles, unless one carries the other, and the others by how the two are (<see cref="AnimKind"/>). </summary>
internal enum AnimFolder : byte
{
    None,
    Loved,

    /// <summary> What was played last, the last one first. </summary>
    Lately,

    Cuddles,

    /// <summary> One of them stands at least, and nobody lies. </summary>
    Standing,

    /// <summary> One of them stands and holds the other one up. </summary>
    Carrying,

    /// <summary> Both sit or kneel. </summary>
    Sitting,
    OneLies,
    BothLie,

    /// <summary> Made for a chair or a bench, and for a bed: whoever wants one has to be at one. </summary>
    Seat,
    Bed,

    /// <summary> For one person: dances, and everything else somebody does alone. </summary>
    Dances,
    Solo,

    /// <summary> Entwine's own (<see cref="OwnAnims"/>). </summary>
    Own,
}

/// <summary> How the two are to each other, and how much they move: what a folder can be narrowed to. The quarter that moves least is calm, the one that moves most lively. </summary>
[Flags]
internal enum AnimWays : byte
{
    None = 0,
    Facing = 1,
    Behind = 2,
    Calm = 4,
    Lively = 8,
    All = Facing | Behind | Calm | Lively,
}

/// <summary> How an animation is, as told from its movement and the place it is made for; the user is never asked. <paramref name="Folder"/> is one from Standing to In bed, for an everyday one too; for one person it is Dances or Solo (<see cref="Solos"/>).
/// <paramref name="Plain"/>: everybody in it is seen, and does what that folder is called, so it can be the folder's picture. </summary>
internal readonly record struct AnimKind(AnimFolder Folder, AnimWays Ways, bool Plain)
{
    /// <summary> Moments of a round that are looked at. </summary>
    private const int Moments = 12;

    /// <summary> Metres a joint moves in a second, on average, of who moves most: up to the first is calm, from the second on lively. The quarters of a real list of three hundred. </summary>
    internal const float Quiet = 0.045f, Busy = 0.21f;

    /// <summary> Metres: with the hips higher than the first over the floor nobody lies on it, but up to the second on a table or on the other one, as long as no knee is as far under them as the
    /// last. Whoever bends over on their knees counts as kneeling. </summary>
    private const float Low = 0.36f, Table = 0.95f, Under = 0.17f;

    /// <summary> With every joint this high, as a share of how long their leg is, somebody is off the floor; and with the trunk this upright,
    /// or upside down, they do not lie on a table that is as high as their hips. </summary>
    private const float Off = 0.14f, Upright = 0.7f;

    /// <summary> Metres between the hips of two who are close; and how much of that goes to the side when they sit beside each other. </summary>
    private const float Close = 0.46f, Aside = 0.6f;

    /// <summary> How somebody is for most of the time. <see cref="Pose.Bends"/>: on their knees with the chest down, which is kneeling, but over somebody who lies it is lying on them. </summary>
    internal enum Pose : byte { Sits, Stands, Lies, Bends }

    /// <summary> <paramref name="clips"/>: a preview for each of them, null for one whose preview cannot be had. Of those nothing is known, and with nobody seen only the place is. </summary>
    public static AnimKind Of(AnimPlace place, bool ownSpots, IReadOnlyList<PreviewClip?> clips)
    {
        var (seen, stand, lie, bend, move) = (0, 0, 0, 0, 0f);
        foreach (var clip in clips)
        {
            if (clip == null)
                continue;
            var (pose, moves) = One(clip);
            (seen, stand, lie, bend, move) = (seen + 1, stand + (pose == Pose.Stands ? 1 : 0), lie + (pose == Pose.Lies ? 1 : 0), bend + (pose == Pose.Bends ? 1 : 0), MathF.Max(move, moves));
        }

        lie += lie > 0 ? bend : 0;
        var (folder, plain) = place == AnimPlace.Chair ? (AnimFolder.Seat, stand + lie == 0)
            : place == AnimPlace.Bed ? (AnimFolder.Bed, lie == seen)
            : clips is [{ } first, { } second] && (Carries(first, second) || Carries(second, first)) ? (AnimFolder.Carrying, true)
            : lie > 1 ? (AnimFolder.BothLie, true)
            : lie > 0 ? (AnimFolder.OneLies, true)
            : stand > 0 ? (AnimFolder.Standing, stand == seen)
            : (AnimFolder.Sitting, true);
        var ways = clips is [{ } one, { } two] && !ownSpots ? Two(one, two, stand == 2) : AnimWays.None;
        if (seen > 0)
            ways |= move <= Quiet ? AnimWays.Calm : move >= Busy ? AnimWays.Lively : AnimWays.None;
        return new AnimKind(folder, ways, plain && seen > 0 && seen == clips.Count);
    }

    /// <summary> The one stands and has the other one up in the air, for most of the time. Who lies on a table is not held; who sits upright on one looks as if, and counts. </summary>
    private static bool Carries(PreviewClip one, PreviewClip other)
    {
        Span<Vector3> joints = stackalloc Vector3[PreviewClip.Joints];
        var held = 0;
        for (var k = 0; k < Moments; k++)
        {
            other.At(other.Shown * k / Moments, joints);
            var (low, hips) = (float.MaxValue, joints[(int)FigureJoint.Hips]);
            foreach (var joint in joints)
                low = MathF.Min(low, joint.Y);
            var trunk = Vector3.Normalize(joints[(int)FigureJoint.Neck] - hips).Y;
            var knee = joints[(int)FigureJoint.KneeL];
            var leg = Vector3.Distance(joints[(int)FigureJoint.HipL], knee) + Vector3.Distance(knee, joints[(int)FigureJoint.FootL]);
            held += low > Off * leg && (hips.Y > Table || MathF.Abs(trunk) > Upright) ? 1 : 0;
        }

        return held > Moments / 2 && One(one).Pose == Pose.Stands;
    }

    /// <summary> How somebody is, and how much they move. </summary>
    internal static (Pose Pose, float Moves) One(PreviewClip clip)
    {
        Span<Vector3> now = stackalloc Vector3[PreviewClip.Joints], before = stackalloc Vector3[PreviewClip.Joints];
        var (stands, lies, bends, way) = (0, 0, 0, 0f);
        var step = MathF.Max(clip.Shown, 0.1f) / (4 * Moments);
        clip.At(0f, before);
        for (var k = 1; k <= 4 * Moments; k++)
        {
            clip.At(k * step, now);
            for (var j = 0; j < now.Length; j++)
                way += Vector3.Distance(now[j], before[j]);
            now.CopyTo(before);
            if (k % 4 != 0)
                continue;

            var hips = now[(int)FigureJoint.Hips];
            var trunk = Vector3.Normalize(now[(int)FigureJoint.Neck] - hips).Y;
            if (Leg(now, FigureJoint.HipL) || Leg(now, FigureJoint.HipR))
                stands++;
            else if (trunk < 0.45f && hips.Y < Table && MathF.Max(Knee(now, FigureJoint.HipL), Knee(now, FigureJoint.HipR)) is var under && (hips.Y < Low || under < Under))
            {
                lies++;
                bends += Front(now).Y < -0.3f && (hips.Y >= Low || hips.Y > 0.2f && under > Under) ? 1 : 0;
            }
        }

        var pose = stands > Moments / 2 ? Pose.Stands : lies <= Moments / 2 ? Pose.Sits : 2 * bends > lies ? Pose.Bends : Pose.Lies;
        return (pose, way / (4 * Moments * PreviewClip.Joints * step));

        // A leg somebody stands on: the foot is well under the hip and on the floor, and neither thigh nor shin lies.
        static bool Leg(ReadOnlySpan<Vector3> joints, FigureJoint hip)
        {
            var (top, knee, foot) = (joints[(int)hip], joints[(int)hip + 1], joints[(int)hip + 2]);
            return foot.Y < 0.35f && top.Y - foot.Y > 0.55f && Down(top, knee) > 0.55f && Down(knee, foot) > 0.55f;
        }

        // How far a knee is under its hip.
        static float Knee(ReadOnlySpan<Vector3> joints, FigureJoint hip) => joints[(int)hip].Y - joints[(int)hip + 1].Y;

        static float Down(Vector3 from, Vector3 to) => (from.Y - to.Y) / MathF.Max(Vector3.Distance(from, to), 1e-4f);
    }

    /// <summary> Face to face or one behind the other, by where their chests are turned while they are close. Neither when that changes, or side by side.
    /// Counts only the distance over the floor, as one can be much larger or on their knees. </summary>
    private static AnimWays Two(PreviewClip one, PreviewClip two, bool stand)
    {
        Span<Vector3> a = stackalloc Vector3[PreviewClip.Joints], b = stackalloc Vector3[PreviewClip.Joints];
        var (same, apart, floor, head, along, ahead, aside) = (0f, 0f, 0f, 0f, 0f, 0f, 0f);
        for (var k = 0; k < Moments; k++)
        {
            one.At(one.Shown * k / Moments, a);
            two.At(two.Shown * k / Moments, b);
            var (frontA, frontB) = (Front(a), Front(b));
            var (hips, chests) = (b[(int)FigureJoint.Hips] - a[(int)FigureJoint.Hips], b[(int)FigureJoint.Chest] - a[(int)FigureJoint.Chest]);
            var across = Vector3.Normalize(a[(int)FigureJoint.ShoulderL] - a[(int)FigureJoint.ShoulderR]);
            same += Vector3.Dot(frontA, frontB) / Moments;
            apart += hips.Length() / Moments;
            floor += (hips with { Y = 0f }).Length() / Moments;
            head += MathF.Min(Vector3.Distance(a[(int)FigureJoint.Head], b[(int)FigureJoint.Hips]), Vector3.Distance(b[(int)FigureJoint.Head], a[(int)FigureJoint.Hips])) / Moments;
            along += Vector3.Dot(Trunk(a), Trunk(b)) / Moments;
            ahead += Vector3.Dot(chests, frontA - frontB) / Moments;
            aside += MathF.Abs(Vector3.Dot(hips, across)) / Moments;
        }

        apart = stand ? floor : apart;
        return (head > 0.5f ? floor : apart) > Close || MathF.Abs(same) < 0.25f ? AnimWays.None
            : same < 0f ? ahead > 0f && along > -0.6f ? AnimWays.Facing : AnimWays.None
            : aside > Aside * MathF.Max(apart, 0.2f) ? AnimWays.None : AnimWays.Behind;

        static Vector3 Trunk(ReadOnlySpan<Vector3> joints) => Vector3.Normalize(joints[(int)FigureJoint.Neck] - joints[(int)FigureJoint.Hips]);
    }

    private static Vector3 Front(ReadOnlySpan<Vector3> joints)
    {
        var up = joints[(int)FigureJoint.Neck] - joints[(int)FigureJoint.Waist];
        var front = Vector3.Cross(joints[(int)FigureJoint.ShoulderL] - joints[(int)FigureJoint.ShoulderR], up);
        return front.LengthSquared() > 1e-8f ? Vector3.Normalize(front) : Vector3.Zero;
    }
}
