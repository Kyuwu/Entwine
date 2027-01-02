using System;
using System.Numerics;

namespace Entwine.Recording;

/// <summary> What the frame is held by: an edge moves it, a corner sizes it. </summary>
internal enum FrameHold
{
    None,
    Edge,
    LeftTop,
    RightTop,
    LeftBottom,
    RightBottom,
}

/// <summary> The part of the screen that is recorded, in pixels from its left top, and how it is moved and sized. </summary>
internal readonly record struct FrameBox(Vector2 Min, Vector2 Max)
{
    /// <summary> The shapes to pick from: how wide each is for its height, 0 for any. </summary>
    public static readonly (string Name, float Ratio)[] Shapes = [("Free", 0f), ("16:9", 16f / 9f), ("9:16", 9f / 16f), ("1:1", 1f)];

    /// <summary> No side gets shorter than this, in pixels; and so near to the edge or the middle of the screen it goes there by itself. </summary>
    private const float Least = 120f, Snaps = 10f;

    /// <summary> How near the mouse has to be to hold an edge, and how far a corner reaches, in pixels. </summary>
    private const float Near = 7f, Corner = 22f;

    public Vector2 Size => Max - Min;
    public Vector2 Middle => (Min + Max) * 0.5f;

    /// <summary> From shares of the screen, as it is saved, and back. Anything odd is the middle of the screen. </summary>
    public static FrameBox Of(Vector4 shares, Vector2 screen)
    {
        var box = new FrameBox(new Vector2(shares.X, shares.Y) * screen, new Vector2(shares.Z, shares.W) * screen);
        return float.IsFinite(shares.X + shares.Y + shares.Z + shares.W) && box.Size.X > Least - 1f && box.Size.Y > Least - 1f ? box.Within(screen) : Largest(0, screen, 0.8f);
    }

    public Vector4 Shares(Vector2 screen) => new(Min.X / screen.X, Min.Y / screen.Y, Max.X / screen.X, Max.Y / screen.Y);

    private static FrameBox About(Vector2 middle, Vector2 size) => new(middle - size * 0.5f, middle + size * 0.5f);

    /// <summary> The largest of a shape in the middle of the screen, or so much of that. </summary>
    public static FrameBox Largest(int shape, Vector2 screen, float much = 1f)
    {
        var ratio = Shapes[shape].Ratio;
        var size = ratio <= 0f ? screen : screen.X / screen.Y > ratio ? new Vector2(screen.Y * ratio, screen.Y) : new Vector2(screen.X, screen.X / ratio);
        return About(screen * 0.5f, size * much);
    }

    /// <summary> Inside the screen: moved as far as that takes, and smaller only where it is larger than the screen. </summary>
    public FrameBox Within(Vector2 screen)
    {
        var by = MathF.Min(1f, MathF.Min(screen.X / Size.X, screen.Y / Size.Y));
        var size = Size * by;
        var min = Vector2.Clamp(Middle - size * 0.5f, Vector2.Zero, Vector2.Max(screen - size, Vector2.Zero));
        return new FrameBox(min, min + size);
    }

    /// <summary> The same place in another shape, as high as before where there is room, and never too small. </summary>
    public FrameBox As(int shape, Vector2 screen)
    {
        var ratio = Shapes[shape].Ratio;
        var high = MathF.Max(Size.Y, Least / MathF.Min(ratio > 0f ? ratio : 1f, 1f));
        return ratio <= 0f ? this : About(Middle, new Vector2(high * ratio, high)).Within(screen);
    }

    /// <summary> What the mouse would hold it by there. </summary>
    public FrameHold At(Vector2 mouse)
    {
        var (low, high) = (Min - new Vector2(Near), Max + new Vector2(Near));
        if (mouse.X < low.X || mouse.Y < low.Y || mouse.X > high.X || mouse.Y > high.Y)
            return FrameHold.None;

        var (left, right, top, bottom) = (mouse.X - Min.X < Near, Max.X - mouse.X < Near, mouse.Y - Min.Y < Near, Max.Y - mouse.Y < Near);
        if (!left && !right && !top && !bottom)
            return FrameHold.None;

        var (toLeft, toRight, toTop, toBottom) = (mouse.X - Min.X < Corner, Max.X - mouse.X < Corner, mouse.Y - Min.Y < Corner, Max.Y - mouse.Y < Corner);
        return toLeft && toTop ? FrameHold.LeftTop : toRight && toTop ? FrameHold.RightTop : toLeft && toBottom ? FrameHold.LeftBottom : toRight && toBottom ? FrameHold.RightBottom : FrameHold.Edge;
    }

    /// <summary> Held and drawn so far from where it was taken, in its shape. </summary>
    public FrameBox Drawn(FrameHold by, Vector2 way, int shape, Vector2 screen)
    {
        if (by == FrameHold.None || !float.IsFinite(way.X + way.Y))
            return this;
        if (by == FrameHold.Edge)
            return new FrameBox(Min + way, Max + way).Within(screen).Snapped(screen);

        var (left, top) = (by is FrameHold.LeftTop or FrameHold.LeftBottom, by is FrameHold.LeftTop or FrameHold.RightTop);
        var stays = new Vector2(left ? Max.X : Min.X, top ? Max.Y : Min.Y);
        var goes = new Vector2(left ? Min.X : Max.X, top ? Min.Y : Max.Y) + way;
        goes = new Vector2(Snap(goes.X, screen.X), Snap(goes.Y, screen.Y));
        var room = new Vector2(left ? stays.X : screen.X - stays.X, top ? stays.Y : screen.Y - stays.Y);
        var size = Vector2.Min(Vector2.Max(new Vector2(left ? stays.X - goes.X : goes.X - stays.X, top ? stays.Y - goes.Y : goes.Y - stays.Y), new Vector2(Least)), room);
        if (Shapes[shape].Ratio is > 0f and var ratio)
        {
            // By whichever way it was drawn further, and as far as there is room.
            var high = MathF.Max(MathF.Max(size.Y, size.X / ratio), Least / MathF.Min(ratio, 1f));
            high = MathF.Min(high, MathF.Min(room.Y, room.X / ratio));
            size = new Vector2(high * ratio, high);
        }

        var corner = stays + new Vector2(left ? -size.X : size.X, top ? -size.Y : size.Y);
        return new FrameBox(Vector2.Min(stays, corner), Vector2.Max(stays, corner));
    }

    private static float Snap(float at, float end) => MathF.Abs(at) < Snaps ? 0f : MathF.Abs(at - end) < Snaps ? end : at;

    private FrameBox Snapped(Vector2 screen)
    {
        static float By(float min, float max, float end) => min < Snaps ? -min : end - max < Snaps ? end - max : MathF.Abs(min + max - end) < Snaps ? (end - min - max) * 0.5f : 0f;
        var by = new Vector2(By(Min.X, Max.X, screen.X), By(Min.Y, Max.Y, screen.Y));
        return new FrameBox(Min + by, Max + by);
    }

    /// <summary> Something on the screen is in the picture, if only with its edge. </summary>
    public bool Covers(Vector2 min, Vector2 max) => max.X > Min.X && min.X < Max.X && max.Y > Min.Y && min.Y < Max.Y;
}
