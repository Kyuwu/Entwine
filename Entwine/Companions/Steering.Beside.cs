using System;
using System.Numerics;

namespace Entwine.Companions;

/// <summary> Walking right beside the user, hand in hand (see <see cref="HandInHand"/>). </summary>
internal sealed partial class Steering
{
    /// <summary> Nearer to its spot than this it keeps pace beside the user; further than <see cref="BesideBeyond"/> it catches up as when following. </summary>
    public const float BesideWithin = 1.6f;

    public const float BesideBeyond = 2.4f;

    /// <summary> How hard it closes up on its spot, in metres a second for each metre off. </summary>
    public const float BesidePull = 3f;

    /// <summary> Never nearer to the user's middle than this, in metres. </summary>
    public const float BesideClear = 0.42f;

    /// <summary> How much faster or slower than the user its spot may go, in metres a second, and still be a spot swinging round them as they steer. </summary>
    public const float BesideSwingMost = 9f;

    private Vector3 besideVelocity;
    private bool besideNear;
    private Vector3 besideSpot;
    private bool besideSpotKnown;

    /// <summary> One frame of walking beside the user. </summary>
    public void FollowBeside(Vector3 spot, Vector3 user, float heading, float dt, float userSpeed = 0f)
    {
        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.1f) : 0f;
        var to = spot - Position;
        to.Y = 0f;
        var distance = to.Length();

        besideNear = placed && float.IsFinite(distance) && distance <= (besideNear ? BesideBeyond : BesideWithin);
        if (!besideNear)
        {
            besideVelocity = Vector3.Zero;
            besideSpotKnown = false;
            Rouse();
            Follow(spot, user, heading, dt, userSpeed);
            return;
        }

        Teleported = false;
        Distance = distance;
        farFor = 0f;

        userPace = Vector3.Zero;
        if (userKnown && dt > 0f)
        {
            var pace = (user - lastUser) / dt;
            pace.Y = 0f;
            var paceSpeed = pace.Length();
            if (float.IsFinite(paceSpeed) && paceSpeed <= Heading.Jump)
                userPace = pace;
        }

        lastUser = user;
        userKnown = true;

        var spotPace = userPace;
        if (besideSpotKnown && dt > 0f)
        {
            var pace = (spot - besideSpot) / dt;
            pace.Y = 0f;
            if (float.IsFinite(pace.LengthSquared()) && (pace - userPace).Length() <= BesideSwingMost)
                spotPace = pace;
        }

        besideSpot = spot;
        besideSpotKnown = true;

        var wanted = spotPace + to * BesidePull;
        var most = MathF.Max(userPace.Length() + CatchUp, WalkSpeed);
        if (wanted.Length() > most)
            wanted = Vector3.Normalize(wanted) * most;
        if (userPace.LengthSquared() < 0.01f && distance < ArriveWithin)
            wanted = Vector3.Zero;

        var change = wanted - besideVelocity;
        var limit = (Vector3.Dot(change, besideVelocity) < 0f ? Brake : Gather) * dt;
        besideVelocity += change.Length() > limit ? Vector3.Normalize(change) * limit : change;
        if (besideVelocity.LengthSquared() < 1e-4f && wanted == Vector3.Zero)
            besideVelocity = Vector3.Zero;

        Position += besideVelocity * dt;

        var fromUser = Position - user;
        fromUser.Y = 0f;
        var gap = fromUser.Length();
        if (gap < BesideClear && gap > 1e-4f)
            Position += fromUser * ((BesideClear - gap) / gap);

        Speed = besideVelocity.Length();
        Arrived = distance <= ArriveWithin && Speed < 0.3f;
        running = false;
        turning = false;

        Facing = TurnToward(Facing, heading, (Speed > 0.25f ? TurnMoving : TurnStanding) * dt);
        Gait = NextGait(Gait, Speed);
    }
}
