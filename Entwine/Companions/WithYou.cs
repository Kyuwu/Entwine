using System;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Companions;

/// <summary> Puts a companion where the user stands for as long as an animation plays on the two, and back where it stood afterwards. Only ever the companion: the user stays where they are.
/// Without the game, so the checks can run it. </summary>
internal sealed class WithYou
{
    /// <summary> How long it takes to get there, and back, in seconds. </summary>
    public const float GoesIn = 0.4f, BackIn = 0.3f;

    /// <summary> From further off than this, in metres, it is put there at once: it would only streak across. </summary>
    public const float Leaps = 6f;

    private Vector3 from;
    private float fromFacing, ramp, raise, up;
    private bool returns;

    /// <summary> It stands with the user, or is on its way there. </summary>
    public bool On { get; private set; }

    /// <summary> It is all the way there. </summary>
    public bool There => On && ramp >= 1f;

    /// <summary> It is not where it would be by itself: with the user, or on its way there or back. </summary>
    public bool Away => On || returns;

    /// <summary> Where it stood before, and is again afterwards: where the user's pairs see it all the time. </summary>
    public Vector3 Home { get; private set; }
    public float HomeFacing { get; private set; }

    /// <summary> How high it has to be put for the two to meet as the animation has them: that is laid on both as they are drawn, and shoes may raise the user above their place, or a seat. One
    /// that stands on its own feet by the animation stays on the ground all the same, for there it would float. Asked once a frame before <see cref="Step"/>; from the one to the other it goes
    /// softly. </summary>
    /// <param name="ground"> How high the user's place is, and <paramref name="drawn"/> how high the user is drawn. </param>
    /// <param name="own"> How far above its own place the companion is drawn. More than shoes do, or below it, and one on its own feet is not on the ground: that is made good as well. </param>
    public float Height(float ground, float drawn, float own, bool onFeet, float dt)
    {
        var step = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) / GoesIn : 0f;
        raise = !On ? onFeet ? 0f : 1f : Math.Clamp(raise + (onFeet ? -step : step), 0f, 1f);
        var (share, sunk) = (LineUpMath.Ease(raise), own - Math.Clamp(own, 0f, LinkEngine.LiftMost));
        up = (drawn - own - ground) * share - sunk * (1f - share);
        return ground + up;
    }

    /// <summary> One frame. True when it was put somewhere: then nothing else moves it. </summary>
    /// <param name="wanted"> An animation plays on it and the user. </param>
    public bool Step(bool wanted, Steering steer, Vector3 user, float userFacing, float dt)
    {
        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) : 0f;
        wanted &= float.IsFinite(user.X + user.Y + user.Z + userFacing);
        if (wanted && !On)
        {
            if (!returns)
                (Home, HomeFacing) = (steer.Position, steer.Facing);
            (On, returns) = (true, false);
            Leave(steer);
            ramp = Vector3.Distance(from, user) > Leaps ? 1f : 0f;
        }
        else if (!wanted && On)
        {
            (On, returns) = (false, true);
            Leave(steer);
            ramp = Vector3.Distance(from, Home) > Leaps ? 1f : 0f;
        }

        if (!Away)
            return false;

        ramp = MathF.Min(1f, ramp + dt / (On ? GoesIn : BackIn));
        var (at, facing) = LineUpMath.CompanionStep(from, fromFacing, On ? user : Home, On ? userFacing : HomeFacing, LineUpMath.Ease(ramp));
        steer.Place(at, facing);
        if (returns && ramp >= 1f)
        {
            returns = false;
            steer.Rouse();
        }

        return true;
    }

    /// <summary> On its way there it is somewhere else than it was: it goes on from here. </summary>
    public void Rejoin(Steering steer)
    {
        Leave(steer);
        ramp = 0f;
    }

    private void Leave(Steering steer) => (from, fromFacing) = (steer.Position, steer.Facing);

    /// <summary> The same in group pose, where posing tools may move it: it is put there once, at once. After that only its height goes on with what is played, for one may stand in this
    /// animation and lie in the next, and not where a tool has <paramref name="moved"/> it. True when it was put somewhere. </summary>
    /// <param name="user"> Where the user's copy is drawn, wherever a tool has put it, and <paramref name="shoes"/> how far above the ground under it that is. </param>
    /// <param name="own"> How far above its own place the companion is drawn. </param>
    public bool Pose(Steering steer, Vector3 user, float userFacing, float shoes, float own, bool onFeet, bool moved, float dt)
    {
        if (On && (moved || raise == (onFeet ? 0f : 1f)))
            return false;

        var was = up;
        var height = Height(user.Y - shoes, user.Y, own, onFeet, dt);
        if (On)
            (user, userFacing) = (steer.Position + new Vector3(0f, up - was, 0f), steer.Facing);
        else
            user.Y = height;
        Put(steer, user, userFacing);
        return true;
    }

    /// <summary> Puts it there at once, as for a companion in group pose, which nothing moves after that. </summary>
    public void Put(Steering steer, Vector3 user, float userFacing)
    {
        if (!Away)
            (Home, HomeFacing) = (steer.Position, steer.Facing);
        (On, returns, ramp) = (true, false, 1f);
        steer.Place(user, userFacing);
    }

    /// <summary> It stays where it is, or something else has it now: nothing brings it back. </summary>
    public void Forget() => On = returns = false;
}

/// <summary> How far from its place a companion is drawn. The game says so itself, but not all of it: who sits on a chair has their place on the seat and is drawn before it and below, and a companion
/// made after a user who sits may have that as well. So it is also looked at where it really is drawn, while it stands still. Without the game, so the checks can run it. </summary>
internal sealed class DrawnShift
{
    /// <summary> Less than this is nothing, and more is no seat but a companion that was only just moved, in metres; and for so many frames nothing of it changes before it is believed. </summary>
    private const float Least = 0.02f, Most = 1.5f;
    private const int Frames = 4;

    private Vector3 placed, seen;
    private int still;

    /// <summary> What the game does not say. </summary>
    public Vector3 Beyond { get; private set; }

    /// <summary> It stood still for long enough to be looked at. </summary>
    public bool Known => still >= Frames;

    /// <summary> Once a frame, before it is moved: its place, where it is drawn (not finite for not at all), and how far off that is by the game's word. How far it is altogether. </summary>
    public Vector3 Step(Vector3 place, Vector3 drawn, Vector3 said)
    {
        var beyond = drawn - place - said;
        if (!float.IsFinite(beyond.X + beyond.Y + beyond.Z))
        {
            still = 0;
            return said + Beyond;
        }

        still = Vector3.Distance(place, placed) < 1e-3f && Vector3.Distance(beyond, seen) < 2e-3f ? Math.Min(still + 1, Frames) : 0;
        (placed, seen) = (place, beyond);
        if (Known && beyond.Length() < Most)
            Beyond = beyond.Length() > Least ? beyond : Vector3.Zero;
        return said + Beyond;
    }
}
