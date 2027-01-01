using System;
using System.IO;
using System.Numerics;
using Entwine.Cum;

namespace Entwine.Anims;

/// <summary> The joints a figure is drawn with. </summary>
internal enum FigureJoint
{
    Hips, Waist, Chest, Neck, Head, Crown,
    ShoulderL, ElbowL, HandL, FingersL,
    ShoulderR, ElbowR, HandR, FingersR,
    HipL, KneeL, FootL, ToesL,
    HipR, KneeR, FootR, ToesR,
}

/// <summary> One person of an animation as a figure that moves: where its joints are, up to 48 times over one round, in the animation's own space. Both people of an animation
/// stand on the same spot, so two of these drawn together are the pair as it plays. A longer clip shows six seconds from its middle, the same six for everybody of that length. </summary>
internal sealed class PreviewClip
{
    public const int Joints = (int)FigureJoint.ToesR + 1;
    public const int MostKeys = 48;

    /// <summary> The bones to draw, from joint to joint. The last of the trunk is the head. </summary>
    public static readonly (FigureJoint From, FigureJoint To)[] Lines =
    [
        (FigureJoint.Hips, FigureJoint.Waist), (FigureJoint.Waist, FigureJoint.Chest), (FigureJoint.Chest, FigureJoint.Neck), (FigureJoint.Neck, FigureJoint.Head), (FigureJoint.Head, FigureJoint.Crown),
        (FigureJoint.Neck, FigureJoint.ShoulderL), (FigureJoint.ShoulderL, FigureJoint.ElbowL), (FigureJoint.ElbowL, FigureJoint.HandL), (FigureJoint.HandL, FigureJoint.FingersL),
        (FigureJoint.Neck, FigureJoint.ShoulderR), (FigureJoint.ShoulderR, FigureJoint.ElbowR), (FigureJoint.ElbowR, FigureJoint.HandR), (FigureJoint.HandR, FigureJoint.FingersR),
        (FigureJoint.Hips, FigureJoint.HipL), (FigureJoint.HipL, FigureJoint.KneeL), (FigureJoint.KneeL, FigureJoint.FootL), (FigureJoint.FootL, FigureJoint.ToesL),
        (FigureJoint.Hips, FigureJoint.HipR), (FigureJoint.HipR, FigureJoint.KneeR), (FigureJoint.KneeR, FigureJoint.FootR), (FigureJoint.FootR, FigureJoint.ToesR),
    ];

    /// <summary> The bone each joint is, and a second where it lies halfway two: a knee bends in both. The crown is above the head. </summary>
    private static readonly (string Bone, string? Halfway)[] Bones =
    [
        ("j_kosi", null), ("j_sebo_b", null), ("j_sebo_c", null), ("j_kubi", null), ("j_kao", null), ("j_kao", null),
        ("j_ude_a_l", null), ("j_ude_b_l", null), ("j_te_l", null), ("j_naka_b_l", null),
        ("j_ude_a_r", null), ("j_ude_b_r", null), ("j_te_r", null), ("j_naka_b_r", null),
        ("j_asi_a_l", null), ("j_asi_b_l", "j_asi_c_l"), ("j_asi_d_l", null), ("j_asi_e_l", null),
        ("j_asi_a_r", null), ("j_asi_b_r", "j_asi_c_r"), ("j_asi_d_r", null), ("j_asi_e_r", null),
    ];

    private const byte Version = 1;
    private const float Longest = 6f, KeysPerSecond = 12f, Step = 0.002f, Farthest = 50f, Crown = 0.2f;

    /// <summary> How long the clip is, in seconds, and how long the piece of it that is shown. </summary>
    public float Duration { get; private init; }
    public float Shown { get; private init; }

    /// <summary> The body it was made on: 801 for c0801. </summary>
    public int Model { get; private init; }
    public int Keys { get; private init; }

    /// <summary> Every joint of the first key, then those of the second, and so on. </summary>
    private readonly int[] numbers;

    private PreviewClip(int[] numbers) => this.numbers = numbers;

    /// <summary> Where every joint is, in metres, this many seconds into the preview, which goes round for ever. </summary>
    public void At(float time, Span<Vector3> joints)
    {
        var along = Keys > 1 && Shown > 0f && float.IsFinite(time) ? (time / Shown - MathF.Floor(time / Shown)) * Keys : 0f;
        var key = Math.Min((int)along, Keys - 1);
        var part = along - key;
        for (var j = 0; j < Joints; j++)
            joints[j] = Keys == 1 ? Place(0, j) : Between(Place(key + Keys - 1, j), Place(key, j), Place(key + 1, j), Place(key + 2, j), part);
    }

    private Vector3 Place(int key, int joint)
    {
        var at = 3 * (key % Keys * Joints + joint);
        return new Vector3(numbers[at], numbers[at + 1], numbers[at + 2]) * Step;
    }

    /// <summary> Smoothly from b to c, coming from a and going to d. </summary>
    private static Vector3 Between(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t) =>
        0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * (b - c) + d - a) * (t * t * t));

    // ---- making one ----

    /// <summary> Which piece of a clip is shown, in seconds. It depends on the length alone, so that both people of a pair show the same. </summary>
    public static (float Start, float Length) Window(float duration) => duration <= Longest ? (0f, duration) : ((duration - Longest) * 0.5f, Longest);

    /// <summary> Null when there is nothing to show: the clip only goes on top of others, or does not have a person's joints to move.
    /// An <see cref="InvalidDataException"/> for a movement that turns out to be damaged. </summary>
    public static PreviewClip? Make(Clip clip, IClipTracks tracks, ClipBody body)
    {
        if (clip.Additive)
            return null;

        Span<int> bones = stackalloc int[2 * Joints];
        if (!Find(body, bones))
            return null;

        // A clip of a few fingers or a face is no movement of a body.
        if (Array.IndexOf(clip.Bones, body.IndexOf("j_kosi")) < 0 && Array.IndexOf(clip.Bones, body.IndexOf("n_hara")) < 0)
            return null;

        var (start, length) = Window(clip.Duration);
        var keys = length < 0.1f || tracks.Frames < 3 ? 1 : Math.Clamp((int)MathF.Ceiling(length * KeysPerSecond), 8, MostKeys);
        var pose = new ClipPose(clip, tracks, body, bones);
        var places = new Vector3[keys * Joints];
        Span<Vector3> other = stackalloc Vector3[Joints];
        for (var k = 0; k < keys; k++)
            Take(pose, bones, start + length * k / keys, places.AsSpan(k * Joints, Joints));

        // Where the end does not come back to the beginning, the last fifth goes over into what comes before the beginning.
        Take(pose, bones, start + length, other);
        var apart = 0f;
        for (var j = 0; j < Joints; j++)
            apart = MathF.Max(apart, Vector3.Distance(other[j], places[j]));
        if (keys > 1 && apart > 0.05f)
        {
            var over = MathF.Min(0.5f, 0.2f * length);
            for (var k = 0; k < keys; k++)
            {
                var part = (length * k / keys - (length - over)) / over;
                if (part <= 0f)
                    continue;
                Take(pose, bones, start + length * k / keys - length, other);
                part = part * part * (3f - 2f * part);
                for (var j = 0; j < Joints; j++)
                    places[k * Joints + j] = Vector3.Lerp(places[k * Joints + j], other[j], part);
            }
        }

        return Of(places, keys, length, body.Model, clip.Duration);
    }

    /// <summary> Out of joints that are known: all of the first key, then those of the second. Null where one is nowhere near. </summary>
    public static PreviewClip? Of(ReadOnlySpan<Vector3> places, int keys, float shown, int model, float? duration = null)
    {
        var numbers = new int[3 * places.Length];
        for (var i = 0; i < places.Length; i++)
        {
            if (!(places[i].Length() < Farthest))
                return null;
            for (var axis = 0; axis < 3; axis++)
                numbers[3 * i + axis] = (int)MathF.Round(places[i][axis] / Step);
        }

        return new PreviewClip(numbers) { Duration = duration ?? shown, Shown = shown, Model = model, Keys = keys };
    }

    /// <summary> The two bones of a body that each joint lies between; false for a body that lacks one. </summary>
    internal static bool Find(ClipBody body, Span<int> bones)
    {
        for (var j = 0; j < Joints; j++)
        {
            bones[2 * j] = body.IndexOf(Bones[j].Bone);
            bones[2 * j + 1] = body.IndexOf(Bones[j].Halfway ?? Bones[j].Bone);
            if (bones[2 * j] < 0 || bones[2 * j + 1] < 0)
                return false;
        }

        return true;
    }

    /// <summary> Where the joints are at a moment of a clip. </summary>
    internal static void Take(ClipPose pose, ReadOnlySpan<int> bones, float time, Span<Vector3> into)
    {
        pose.Move(time);
        Take(pose.Places, pose.Turns, bones, into);
    }

    /// <summary> And on a body whose bones are there, and turned, like this. </summary>
    internal static void Take(ReadOnlySpan<Vector3> places, ReadOnlySpan<Quaternion> turns, ReadOnlySpan<int> bones, Span<Vector3> into)
    {
        for (var j = 0; j < Joints; j++)
            into[j] = (places[bones[2 * j]] + places[bones[2 * j + 1]]) * 0.5f;
        // The head's bone hangs upside down: its crown is the way its y axis does not point.
        into[(int)FigureJoint.Crown] += Vector3.Transform(new Vector3(0f, -Crown, 0f), turns[bones[2 * (int)FigureJoint.Crown]]);
    }

    // ---- bytes ----

    public byte[] Write()
    {
        var to = new NumberPacker();
        to.Plain(Version, 8);
        to.Plain((uint)Keys, 6);
        to.Plain((uint)Model, 16);
        to.Plain(BitConverter.SingleToUInt32Bits(Duration), 32);
        to.Plain(BitConverter.SingleToUInt32Bits(Shown), 32);
        var models = NumberPacker.RowModels();
        for (var i = 0; i < 3 * Joints; i++)
            to.Row(models, numbers, i, 3 * Joints, Keys);
        return to.Done();
    }

    /// <summary> Reads one back; an <see cref="InvalidDataException"/> for anything else. </summary>
    public static PreviewClip Read(ReadOnlySpan<byte> bytes)
    {
        var from = new NumberUnpacker(bytes);
        if (from.Plain(8) != Version)
            throw new InvalidDataException("a preview of another version");

        var keys = (int)from.Plain(6);
        var model = (int)from.Plain(16);
        var duration = BitConverter.UInt32BitsToSingle(from.Plain(32));
        var shown = BitConverter.UInt32BitsToSingle(from.Plain(32));
        if (keys is < 1 or > MostKeys || !(duration is >= 0f and <= ClipFile.LongestSeconds) || !(shown >= 0f && shown <= Longest))
            throw new InvalidDataException("a preview that is none");

        var numbers = new int[3 * Joints * keys];
        var models = NumberPacker.RowModels();
        for (var i = 0; i < 3 * Joints; i++)
            from.Row(models, numbers, i, 3 * Joints, keys);
        foreach (var number in numbers)
            if (Math.Abs(number) * Step > Farthest)
                throw new InvalidDataException("a preview that goes too far");
        return new PreviewClip(numbers) { Duration = duration, Shown = shown, Model = model, Keys = keys };
    }
}
