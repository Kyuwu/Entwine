using System;
using System.Numerics;
using Entwine.Anims;

namespace Entwine.Portraits;

/// <summary> From where a picture is seen: the point looked at, the eye's own axes, where that point is in the picture, and how large a metre is there a metre away. All in pixels. </summary>
internal readonly record struct BodyCamera(Vector3 LooksAt, Vector3 Back, Vector3 Right, Vector3 Up, float Far, Vector2 Middle, float Focal)
{
    /// <summary> How high the floor is that shadows fall on. </summary>
    public float Floor { get; init; }
}

/// <summary> From where a picture of people is seen, just as the figures of bones are: by the same <see cref="PairView"/>. </summary>
internal static class BodyView
{
    /// <summary> How much room stays free round them, in pixels before scaling, and how much of a picture's height nobody is taller than, in metres. </summary>
    private static readonly Vector2 Free = new(14f, 10f);
    private const float Least = 1.35f;

    /// <summary> How much smaller everybody is drawn at the most so that a long tail fits. </summary>
    private const float Smaller = 0.86f;

    public static BodyCamera Of(BodyScene scene, Vector2 room, float scale)
    {
        var (view, free) = (scene.View, room - Free * scale);
        float Each(Vector2 box) => MathF.Min(MathF.Min(free.X / box.X, free.Y / box.Y), free.Y / Least);
        var (from, to) = scene.Whole;
        var bodies = Each(view.BoxSize);
        var each = MathF.Min(bodies, MathF.Max(Each(to - from), bodies * Smaller));
        each = float.IsFinite(each) && each > 1f ? each : 1f;

        // In the middle with all that hangs on them, as far as the bodies themselves stay in the picture.
        var (half, low, high) = (free / (2f * each), view.BoxMiddle - view.BoxSize * 0.5f, view.BoxMiddle + view.BoxSize * 0.5f);
        var middle = (from + to) * 0.5f;
        middle = new Vector2(Within(middle.X, high.X - half.X, low.X + half.X), Within(middle.Y, high.Y - half.Y, low.Y + half.Y));
        var (back, right, up) = PairView.Eye(view.Round, view.High);
        return new BodyCamera(view.Middle, back, right, up, PairView.Far, room * 0.5f - new Vector2(middle.X, -middle.Y) * each, each * PairView.Far) { Floor = scene.Floor };
    }

    private static float Within(float value, float least, float most) => least > most ? (least + most) * 0.5f : Math.Clamp(value, least, most);

    /// <summary> The light on the floor somebody stands in: between what of them is lowest, and wider for who lies. </summary>
    public static (Vector3 Floor, float Wide) Light(BodyPose pose, float ground)
    {
        Span<Vector3> joints = stackalloc Vector3[PreviewClip.Joints];
        if (!pose.Joints(joints))
            return default;
        var (low, high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        foreach (var joint in joints)
            (low, high) = (Vector3.Min(low, joint), Vector3.Max(high, joint));
        var middle = low.Y > ground + 0.3f ? joints[(int)FigureJoint.Hips] : high.Y - low.Y > 1.1f ? (joints[(int)FigureJoint.FootL] + joints[(int)FigureJoint.FootR]) * 0.5f : (low + high) * 0.5f;
        var wide = high.Y - low.Y > 1.1f ? 0.42f : 0.35f * MathF.Max(high.X - low.X, high.Z - low.Z) + 0.15f;
        return (middle with { Y = ground }, low.Y > ground + 0.3f ? 0f : Math.Clamp(wide, 0.3f, 0.9f));
    }
}
