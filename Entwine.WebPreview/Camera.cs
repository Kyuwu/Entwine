using System;
using System.Numerics;

namespace Entwine.WebPreview;

/// <summary> Where the scene is seen from, and where things in it show on the picture. </summary>
internal sealed class Camera
{
    private const float Fov = 34f * MathF.PI / 180f, Near = 0.08f;

    /// <summary> How far round, how high and how far off it stands, and what it looks at. </summary>
    public float Yaw = 0.42f, Pitch = 0.12f, Far = 3.75f;
    public Vector3 At = new(0f, 0.78f, 0f);

    /// <summary> The picture's size and its middle, in pixels: the middle moves over when the plugin's window takes the left side. </summary>
    public Vector2 Size = new(1280f, 720f), Middle = new(640f, 360f);

    public Vector3 Eye { get; private set; }
    public Vector3 Forward { get; private set; }
    private Vector3 right, up;
    private float focal;

    public void Settle()
    {
        var (sinYaw, cosYaw) = MathF.SinCos(Yaw);
        var (sinPitch, cosPitch) = MathF.SinCos(Pitch);
        var back = new Vector3(sinYaw * cosPitch, sinPitch, cosYaw * cosPitch);

        // A narrow picture steps back, so both still fit in it.
        var room = MathF.Max(1f, 0.74f * Size.Y / MathF.Max(2f * MathF.Min(Middle.X, Size.X - Middle.X), 1f));
        Eye = At + back * Far * room;
        Forward = -back;
        right = Vector3.Normalize(Vector3.Cross(Forward, Vector3.UnitY));
        up = Vector3.Cross(right, Forward);
        focal = Size.Y * 0.5f / MathF.Tan(Fov * 0.5f);
    }

    public float Depth(Vector3 point) => Vector3.Dot(point - Eye, Forward);

    /// <summary> How many pixels a metre is at this depth. </summary>
    public float Metre(float depth) => focal / MathF.Max(depth, Near);

    public Vector2? Project(Vector3 point)
    {
        var from = point - Eye;
        var depth = Vector3.Dot(from, Forward);
        if (depth < Near)
            return null;

        return Middle + new Vector2(Vector3.Dot(from, right), -Vector3.Dot(from, up)) * (focal / depth);
    }

    /// <summary> A line's two ends on the picture, cut off where it goes behind the eye. </summary>
    public bool Line(Vector3 a, Vector3 b, out Vector2 from, out Vector2 to)
    {
        (from, to) = (default, default);
        var (da, db) = (Depth(a), Depth(b));
        if (da < Near && db < Near)
            return false;

        if (da < Near)
            a = Vector3.Lerp(a, b, (Near * 1.01f - da) / (db - da));
        else if (db < Near)
            b = Vector3.Lerp(b, a, (Near * 1.01f - db) / (da - db));
        if (Project(a) is not { } first || Project(b) is not { } second)
            return false;

        (from, to) = (first, second);
        return true;
    }

    /// <summary> The line from the eye through a point of the picture. </summary>
    public (Vector3 From, Vector3 Way) Ray(Vector2 at)
    {
        var off = (at - Middle) / focal;
        return (Eye, Vector3.Normalize(Forward + right * off.X - up * off.Y));
    }

    /// <summary> Where on the floor a point of the picture is, or null when it shows none. </summary>
    public Vector3? Floor(Vector2 at)
    {
        var (from, way) = Ray(at);
        return way.Y < -0.02f ? from + way * (-from.Y / way.Y) : null;
    }
}
