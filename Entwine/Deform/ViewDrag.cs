using System;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> How far the user turned a view of Entwine's own. The game's camera goes on behind the character meanwhile, and only how far that was turned since is taken from it, so the mouse, the keys and a
/// gamepad all turn the view as they always do. </summary>
internal sealed class ViewDrag
{
    /// <summary> How far up or down one can look, in radians: short of where the view would tip over. </summary>
    internal const float PitchMost = 80f * MathF.PI / 180f;

    private (float Yaw, float Pitch)? game;
    private float own;

    /// <summary> To the left of where the view goes by itself, and up from it, in radians. </summary>
    public float Yaw { get; private set; }
    public float Pitch { get; private set; }

    /// <summary> The user turned it by more than a touch of the mouse. </summary>
    public bool Used => MathF.Abs(Yaw) > 0.05f || MathF.Abs(Pitch) > 0.05f;

    public void Reset() => (game, own, Yaw, Pitch) = (null, 0f, 0f, 0f);

    /// <summary> Straight ahead again. </summary>
    public void Back() => (Yaw, Pitch) = (0f, 0f);

    /// <summary> How far up the view looks by itself: no further than it goes is turned, or the way back would do nothing at first. </summary>
    public void Limit(float ownPitch)
    {
        own = ownPitch;
        Pitch = Math.Clamp(Pitch, -PitchMost - own, PitchMost - own);
    }

    /// <summary> What the game's camera turns from here on counts, and not what it turned until now: it was put somewhere else, as group pose does. </summary>
    public void Rebase() => game = null;

    /// <summary> The game's own view of this frame: what it turned since the last one, the user turned. </summary>
    public void Turned(in Matrix4x4 view)
    {
        var way = new Vector3(-view.M13, -view.M23, -view.M33);
        if (!float.IsFinite(way.X + way.Y + way.Z) || way.LengthSquared() is < 0.5f or > 2f)
            return;

        way = Vector3.Normalize(way);
        Turned(MathF.Atan2(way.X, way.Z), MathF.Asin(Math.Clamp(way.Y, -1f, 1f)));
    }

    /// <summary> The same by the angles the game's camera looks along: round to the left from +Z, and up. </summary>
    public void Turned(float yaw, float pitch)
    {
        if (!float.IsFinite(yaw + pitch))
            return;

        var now = (Yaw: yaw, Pitch: pitch);
        if (game is { } was)
        {
            Yaw = MathF.IEEERemainder(Yaw + MathF.IEEERemainder(now.Yaw - was.Yaw, MathF.Tau), MathF.Tau);
            Pitch = Math.Clamp(Pitch + now.Pitch - was.Pitch, -PitchMost - own, PitchMost - own);
        }

        game = now;
    }
}
