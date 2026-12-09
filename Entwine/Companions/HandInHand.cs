using System;
using System.Numerics;

namespace Entwine.Companions;

/// <summary>
/// "Holds my hand while walking": where a companion walks for that. Right beside the user's free hand, as far out as
/// two people holding hands stand, a hair behind; on the side of the hand that is free, keeping the side it is on as
/// long as that hand stays free. Knows nothing of the game, so the offline checks run it.
/// </summary>
internal static class HandInHand
{
    /// <summary> From the user's middle to the companion's, sideways, in metres: two of usual size who hold hands side by side. </summary>
    public const float Beside = 0.62f;

    /// <summary> Between the two shoulders nearest each other, in metres, when two hold hands with their arms hanging. </summary>
    public const float ShoulderGap = 0.26f;

    /// <summary>
    /// How far beside the user it walks for two bodies with these shoulder widths, in metres (0 for one not known): half
    /// of each and the gap between. Small bodies walk closer together, big ones further apart.
    /// </summary>
    public static float BesideFor(float userShoulders, float companionShoulders)
    {
        if (!(userShoulders > 0.05f) || !(companionShoulders > 0.05f) || !float.IsFinite(userShoulders + companionShoulders))
            return Beside;

        return Math.Clamp((userShoulders + companionShoulders) * 0.5f + ShoulderGap, 0.44f, 1f);
    }

    /// <summary>
    /// As <see cref="BesideFor(float, float)"/>, for two whose hands hang <paramref name="handsApart"/> apart in height
    /// (metres, any sign), the lower hand's arm reaching <paramref name="lowerReach"/>: further out, so that arm reaches
    /// up out to its side to the other's hand instead of folding up under its shoulder (see LinkEngine.MoreBeside).
    /// </summary>
    public static float BesideFor(float userShoulders, float companionShoulders, float handsApart, float lowerReach)
    {
        var beside = BesideFor(userShoulders, companionShoulders);
        var more = Deform.LinkEngine.MoreBeside(handsApart, lowerReach);
        return more > 0f ? Math.Clamp(beside + more, 0.44f, 1f + Deform.LinkEngine.MoreMost) : beside;
    }

    /// <summary> How far beside the user a companion walks hand in hand, by the two bodies as last read (see <see cref="BesideFor(float, float, float, float)"/>); as for two of usual size while either is not read. </summary>
    public static float BesideFor(Deform.Member user, Deform.Member companion)
    {
        if (!Deform.LinkEngine.HandInHandBody(user, out var userShoulders, out var userHang, out var userReach)
            || !Deform.LinkEngine.HandInHandBody(companion, out var theirShoulders, out var theirHang, out var theirReach))
            return Beside;

        return BesideFor(userShoulders, theirShoulders, theirHang - userHang, theirHang > userHang ? userReach : theirReach);
    }

    /// <summary>
    /// How far beside the user it walks, going from <paramref name="current"/> toward what the two bodies ask for now
    /// (<paramref name="wanted"/>, see <see cref="BesideFor(Deform.Member, Deform.Member)"/>). The game's walk and run
    /// bob the shoulders up and down, so how high the hands hang, and with it that distance, changes with every step for
    /// two whose hands are just under or over a height apart; taken as it comes, the companion would wobble from side
    /// to side (by up to 8.6 cm in a frame, running, with one 1.1 times the user's size). So it settles over
    /// <see cref="BesideSettles"/> seconds. The first reading (<paramref name="first"/>) is taken as it is.
    /// </summary>
    public static float BesideSettled(float current, float wanted, float dt, bool first)
    {
        if (!float.IsFinite(wanted))
            return current;
        if (first || !float.IsFinite(current) || !(dt > 0f))
            return wanted;

        return current + (wanted - current) * (1f - MathF.Exp(-dt / BesideSettles));
    }

    /// <summary> How long the distance it walks beside the user takes to settle on a new one, in seconds (see <see cref="BesideSettled"/>). </summary>
    public const float BesideSettles = 1f;

    /// <summary> How far behind the user's shoulders it walks, in metres. </summary>
    public const float Back = 0.05f;

    /// <summary> Which side of the user it walks on: their right (true), their left (false), or neither when both of the user's hands are busy. </summary>
    /// <param name="rightFree"> The user's right hand is free, or holds this companion already. </param>
    /// <param name="leftFree"> The same for the left. </param>
    /// <param name="current"> The side it walks on now, if any. </param>
    /// <param name="onRight"> It stands on the user's right just now: where it starts when it has no side yet. </param>
    public static bool? Side(bool rightFree, bool leftFree, bool? current, bool onRight)
    {
        if (current is { } side && (side ? rightFree : leftFree))
            return side;

        if (rightFree && leftFree)
            return onRight;

        return rightFree ? true : leftFree ? false : null;
    }

    /// <summary> Whether a point is on the user's right, for a user standing here and heading this way (the game's rotation: 0 looks along +Z). </summary>
    public static bool OnRight(Vector3 user, float heading, Vector3 at)
    {
        var toLeft = new Vector3(MathF.Cos(heading), 0f, -MathF.Sin(heading));
        return Vector3.Dot(at - user, toLeft) < 0f;
    }

    /// <summary> The spot beside the user's hand on that side, <paramref name="beside"/> out from them (see <see cref="BesideFor"/>). </summary>
    public static Vector3 Spot(Vector3 user, float heading, bool right, float beside = Beside)
    {
        var forward = new Vector3(MathF.Sin(heading), 0f, MathF.Cos(heading));
        var toLeft = new Vector3(MathF.Cos(heading), 0f, -MathF.Sin(heading));
        return user + toLeft * (right ? -beside : beside) - forward * Back;
    }
}
