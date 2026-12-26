using System;
using System.IO;
using System.Numerics;

namespace Entwine.Anims;

/// <summary>
/// The movement of a clip without the spot it stands on and without the size of whoever it was made for: every joint as seen from the hips, eight times over one round. Two files of one
/// animation have about the same, also when one is for another body, another place or slower, and another animation has not.
/// </summary>
internal sealed class ClipShape
{
    public const int Moments = 8, Numbers = 3 * Moments * PreviewClip.Joints;

    /// <summary> Trunk and leg of a body of ordinary height, in metres: every other one is counted as if it was as tall. </summary>
    private const float Middle = 1.35f;

    /// <summary> Nearer than this, in metres, two clips are one that was written down twice. Two different ones with the least between them on this computer are 2 cm apart. </summary>
    private const float Copy = 0.01f;

    /// <summary> Every joint of the first moment, then those of the second, and so on, in millimetres. </summary>
    private readonly short[] places;

    private ClipShape(short[] places) => this.places = places;

    /// <summary> Null for a body without a person's joints, and for a movement that goes nowhere a person could. </summary>
    public static ClipShape? Of(Clip clip, IClipTracks tracks, ClipBody body)
    {
        Span<int> bones = stackalloc int[2 * PreviewClip.Joints];
        if (!PreviewClip.Find(body, bones))
            return null;

        var pose = new ClipPose(clip, tracks, body, bones);
        Span<Vector3> joints = stackalloc Vector3[PreviewClip.Joints];
        var made = new short[Numbers];
        var size = 0f;
        for (var k = 0; k < Moments; k++)
        {
            PreviewClip.Take(pose, bones, clip.Duration * k / Moments, joints);
            if (k == 0)
                size = Vector3.Distance(joints[(int)FigureJoint.Hips], joints[(int)FigureJoint.Waist]) + Vector3.Distance(joints[(int)FigureJoint.Waist], joints[(int)FigureJoint.Neck])
                    + Vector3.Distance(joints[(int)FigureJoint.HipL], joints[(int)FigureJoint.KneeL]) + Vector3.Distance(joints[(int)FigureJoint.KneeL], joints[(int)FigureJoint.FootL]);
            for (var j = 0; j < joints.Length; j++)
            {
                var from = (joints[j] - joints[(int)FigureJoint.Hips]) * (1000f * Middle / size);
                if (!(from.Length() < short.MaxValue))
                    return null;
                for (var axis = 0; axis < 3; axis++)
                    made[3 * (k * joints.Length + j) + axis] = (short)MathF.Round(from[axis]);
            }
        }

        return new ClipShape(made);
    }

    /// <summary> How far a joint of one is from the same joint of the other on average, in metres. </summary>
    public float Off(ClipShape other) => Sum(other, 0, Moments) / (1000f * Moments * PreviewClip.Joints);

    /// <summary> True when it is the very same movement. </summary>
    public bool Same(ClipShape other) => ReferenceEquals(this, other) || Sum(other, 0, 1) < 2000f * Copy * PreviewClip.Joints && Off(other) < Copy;

    /// <summary> True when a joint of one is less than this many metres from the same joint of the other on average. Most that are not are told apart by the first moments. </summary>
    public bool Near(ClipShape other, float metres)
    {
        var (sum, most) = (0f, metres * 1000f * Moments * PreviewClip.Joints);
        for (var k = 0; k < Moments && sum < most; k++)
            sum += Sum(other, k, k + 1);
        return sum < most;
    }

    private float Sum(ClipShape other, int from, int to)
    {
        var sum = 0f;
        for (var i = 3 * PreviewClip.Joints * from; i < 3 * PreviewClip.Joints * to; i += 3)
        {
            float x = places[i] - other.places[i], y = places[i + 1] - other.places[i + 1], z = places[i + 2] - other.places[i + 2];
            sum += MathF.Sqrt(x * x + y * y + z * z);
        }

        return sum;
    }

    // ---- bytes ----

    public void Write(BinaryWriter to)
    {
        foreach (var number in places)
            to.Write(number);
    }

    public static ClipShape Read(BinaryReader from)
    {
        var made = new short[Numbers];
        for (var i = 0; i < made.Length; i++)
            made[i] = from.ReadInt16();
        return new ClipShape(made);
    }
}
