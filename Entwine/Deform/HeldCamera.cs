using System;

namespace Entwine.Deform;

/// <summary> What the user changes on the game's own camera: how far off it is, how far up it looks, and what group pose turned it aside, to the right, up, and leaning to the right; and how far off it goes again
/// after the game's first person. In metres and radians. </summary>
internal readonly record struct CameraHas(float Distance, float Tilt, float Right, float Up, float Twist, float AfterInside);

/// <summary>
/// The game's own camera while a shot is drawn instead of what it sees. It is held in the middle of what it can do, and whatever the user zooms and turns there since the last frame goes to the shot: so no key,
/// wheel or stick is ever at an end, wherever the shot looks. What the user had before is given back after it, outside group pose and in it each its own. Knows nothing of the game.
/// </summary>
internal sealed class HeldCamera(ShotLook shot)
{
    /// <summary> Where it is held: so far off, in metres, or as near to that as the game lets it with room to zoom either way; and looking so far up, in radians, half way between the ends. </summary>
    internal const float Home = 6f, HomeTilt = -20f * MathF.PI / 180f;
    private const float RoomToZoom = 1f;

    /// <summary> Further than this in one frame, in metres, no user zooms: then the game put it there itself. </summary>
    private const float ZoomLeap = 3f;

    /// <summary> For how long after group pose began or ended the game still puts its camera where it wants it, in seconds. </summary>
    private const float SettlesFor = 1f;

    private const float Same = 0.01f, SameTilt = 1e-3f;

    /// <summary> What the user had before the shot; and while group pose goes on, what they had outside it, which waits for its end even where the shot goes off before that. </summary>
    private CameraHas? own, outside;

    private float home = Home, changed = SettlesFor;

    public bool Posing { get; private set; }

    /// <summary> What the game does to its camera is the user's again. </summary>
    public bool Settled => changed >= SettlesFor;

    /// <summary> A shot begins. </summary>
    public void Begin(bool posing)
    {
        (own, changed, Posing) = (null, SettlesFor, posing);
        if (!posing)
            outside = null;
    }

    /// <summary> Once a frame: whether group pose goes on. True as it begins or ends. </summary>
    public bool Watch(bool posing, float dt)
    {
        changed += dt;
        if (posing == Posing)
            return false;

        (Posing, changed) = (posing, 0f);
        if (posing)
        {
            (own, outside) = (null, own);
            return true;
        }

        // Where the shot began in group pose the user had the same camera before that, but for what group pose turned aside.
        Straight();
        (own, outside) = (outside ?? own, null);
        return true;
    }

    /// <summary> What the user has in group pose where the shot was on as it began: the camera was held then, and whatever of that is still so was not theirs but from before. </summary>
    private CameraHas Free(in CameraHas now)
        => Posing && outside is { } before
            ? now with { Distance = IsHome(now.Distance) ? before.Distance : now.Distance, Tilt = MathF.Abs(now.Tilt - HomeTilt) < SameTilt ? before.Tilt : now.Tilt }
            : now;

    /// <summary> How far off the user had it outside group pose, while that goes on; null where nothing was taken from them there. </summary>
    public float? Outside => Posing ? outside?.Distance : null;

    /// <summary> The game has it as far off as it was held. </summary>
    public bool IsHome(float distance) => MathF.Abs(distance - home) < Same;

    /// <summary> The user's since the last frame, and what the game's camera is to have now. </summary>
    /// <param name="least"> How near and how far the game lets it be. </param>
    /// <param name="restored"> The game itself put it back in this frame to how far off it was before, as it does when group pose ends, some frames before it says so. </param>
    public CameraHas Take(in CameraHas now, float least, float most, bool restored)
    {
        var to = least + RoomToZoom < most - RoomToZoom ? Math.Clamp(Home, least + RoomToZoom, most - RoomToZoom) : float.IsFinite(least + most) ? (least + most) * 0.5f : Home;
        if (own is not { } mine)
        {
            own = Free(now);
        }
        else
        {
            // That is what the user had before group pose, if the shot was not on then.
            if (restored && Posing && outside == null)
                own = mine with { Distance = now.Distance };
            if (!restored && to == home && now.Distance > 0.1f && MathF.Abs(now.Distance - home) < ZoomLeap)
                shot.Zooms(now.Distance / home);
            if (Posing)
                shot.Aside(now.Right, now.Up, now.Twist);
        }

        home = to;
        return Posing ? new CameraHas(home, HomeTilt, 0f, 0f, 0f, now.AfterInside) : now with { Distance = home, Tilt = HomeTilt };
    }

    /// <summary> The key that puts group pose's camera straight: so it is after the shot as well. </summary>
    public void Straight() => own = own is { } had ? had with { Right = 0f, Up = 0f, Twist = 0f } : null;

    /// <summary> The shot is over: what the game's camera is to have again; null where nothing was taken from it. </summary>
    /// <param name="inside"> The game draws from inside the head: there only what it goes back to is put right. </param>
    public CameraHas? GiveBack(in CameraHas now, bool inside)
    {
        if (own is not { } had)
        {
            // Off again before anything was taken in group pose.
            var free = inside ? now : Free(now);
            return free == now ? null : free;
        }

        own = null;
        var far = float.IsFinite(had.Distance) && had.Distance > 0.1f ? had.Distance : now.Distance;
        if (inside)
            return IsHome(now.AfterInside) ? now with { AfterInside = far } : null;

        return Posing ? had with { Distance = far, AfterInside = now.AfterInside } : now with { Distance = far, Tilt = had.Tilt };
    }

    /// <summary> There is something to give back once group pose is over, though the shot went off in it. </summary>
    public bool Waits => outside != null || own != null;

    /// <summary> Group pose is over, and the shot went off in it: the game put its camera back to where that was held before. Null where there is nothing to put right. </summary>
    public CameraHas? GiveLater(in CameraHas now)
    {
        if (Posing || own is not { } had)
            return null;

        own = null;
        var (far, tilt) = (IsHome(now.Distance), MathF.Abs(now.Tilt - HomeTilt) < SameTilt);
        return far || tilt ? now with { Distance = far ? had.Distance : now.Distance, Tilt = tilt ? had.Tilt : now.Tilt } : null;
    }
}
