using System;
using System.Numerics;

namespace Entwine.Companions;

/// <summary>
/// Walking right beside the user, hand in hand (see <see cref="HandInHand"/>). Unlike following, which keeps a polite
/// distance and stays put while the user shuffles, this keeps to a spot within arm's reach of the user and goes at the
/// user's own pace: their speed, eased, plus a little to close up on the spot, so it walks when they walk and runs when
/// they run. As the user steers, its spot swings round them, forward on the outside of the bend and back on the inside:
/// it goes at the spot's pace, so it stays beside them round the bend instead of falling behind or getting ahead, where
/// the two hands would part. It faces the way the user heads, and never comes closer to them than a body's width. From
/// further off it first catches up as following does.
/// </summary>
internal sealed partial class Steering
{
    /// <summary> Nearer to its spot than this it keeps pace beside the user; further than <see cref="BesideBeyond"/> it catches up as when following. </summary>
    public const float BesideWithin = 1.6f;

    public const float BesideBeyond = 2.4f;

    /// <summary> How hard it closes up on its spot, in metres a second for each metre off. </summary>
    public const float BesidePull = 3f;

    /// <summary> Never nearer to the user's middle than this, in metres. </summary>
    public const float BesideClear = 0.42f;

    /// <summary> How much faster or slower than the user its spot may go, in metres a second, and still be a spot swinging round them as they steer: more is a spot put somewhere else, as on their other side. </summary>
    public const float BesideSwingMost = 9f;

    private Vector3 besideVelocity;
    private bool besideNear;
    private Vector3 besideSpot;
    private bool besideSpotKnown;

    /// <summary>
    /// One frame of walking beside the user. <paramref name="spot"/> is the spot beside their hand, <paramref name="user"/>
    /// where they are, <paramref name="heading"/> the way they head (to face that way too).
    /// </summary>
    public void FollowBeside(Vector3 spot, Vector3 user, float heading, float dt, float userSpeed = 0f)
    {
        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.1f) : 0f;
        var to = spot - Position;
        to.Y = 0f;
        var distance = to.Length();

        // Far off, put somewhere new, or not placed yet: as following does, which also puts it there when it is too far.
        besideNear = placed && float.IsFinite(distance) && distance <= (besideNear ? BesideBeyond : BesideWithin);
        if (!besideNear)
        {
            // On its way to the hand: off its old spot at once, wherever the user stands.
            besideVelocity = Vector3.Zero;
            besideSpotKnown = false;
            Rouse();
            Follow(spot, user, heading, dt, userSpeed);
            return;
        }

        Teleported = false;
        Distance = distance;
        farFor = 0f;

        // The user's own pace, from where they were the frame before; a jump across the map is no pace.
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

        // The spot's own pace: the user's, and the spot swinging round them as they steer.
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

        // That pace, and a little more to close up on the spot: no faster than it could brake before it.
        var wanted = spotPace + to * BesidePull;
        var most = MathF.Max(userPace.Length() + CatchUp, WalkSpeed);
        if (wanted.Length() > most)
            wanted = Vector3.Normalize(wanted) * most;
        if (userPace.LengthSquared() < 0.01f && distance < ArriveWithin)
            wanted = Vector3.Zero;

        // Eased: it gathers speed and brakes as it does when following.
        var change = wanted - besideVelocity;
        var limit = (Vector3.Dot(change, besideVelocity) < 0f ? Brake : Gather) * dt;
        besideVelocity += change.Length() > limit ? Vector3.Normalize(change) * limit : change;
        if (besideVelocity.LengthSquared() < 1e-4f && wanted == Vector3.Zero)
            besideVelocity = Vector3.Zero;

        Position += besideVelocity * dt;

        // Never into the user.
        var fromUser = Position - user;
        fromUser.Y = 0f;
        var gap = fromUser.Length();
        if (gap < BesideClear && gap > 1e-4f)
            Position += fromUser * ((BesideClear - gap) / gap);

        Speed = besideVelocity.Length();
        Arrived = distance <= ArriveWithin && Speed < 0.3f;
        running = false;
        turning = false;

        // Side by side, it faces the way the user heads: quickly while walking, unhurried standing.
        Facing = TurnToward(Facing, heading, (Speed > 0.25f ? TurnMoving : TurnStanding) * dt);
        Gait = NextGait(Gait, Speed);
    }
}
