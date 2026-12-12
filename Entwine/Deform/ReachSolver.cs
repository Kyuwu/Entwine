using System;
using System.Numerics;

namespace Entwine.Deform;

/// <summary>
/// Bends an arm so its hand lands on a point: shoulder, elbow and wrist, with both bones keeping their length.
/// Pure maths in one coordinate space; nothing here touches the game.
/// </summary>
internal static class ReachSolver
{
    /// <summary>
    /// The arm never locks quite straight, and never folds quite flat. How far a hand reaches is worked out with
    /// the same share of the straight arm, so the two always agree.
    /// </summary>
    public const float AlmostStraight = 0.998f;
    private const float AlmostFolded = 1.05f;

    /// <summary>
    /// Places the elbow and the wrist so the wrist is at <paramref name="target"/>, or as close as the arm can get.
    /// The elbow stays on the side it is on now, which keeps the bend looking like the pose it came from.
    /// </summary>
    /// <param name="shoulder"> Start of the upper arm; it does not move. </param>
    /// <param name="elbow"> Where the elbow is now. </param>
    /// <param name="wrist"> Where the wrist is now. </param>
    /// <param name="target"> Where the wrist should go. </param>
    /// <param name="newElbow"> Where the elbow goes. </param>
    /// <param name="newWrist"> Where the wrist goes. </param>
    /// <param name="side"> Which side of the shoulder-to-wrist line the elbow goes to, when the caller knows better than the pose it came from. Zero otherwise. </param>
    /// <returns> How far short of the target the wrist stays, 0 when it gets there. </returns>
    public static float Solve(Vector3 shoulder, Vector3 elbow, Vector3 wrist, Vector3 target, out Vector3 newElbow, out Vector3 newWrist, Vector3 side = default)
    {
        var upper = Vector3.Distance(shoulder, elbow);
        var lower = Vector3.Distance(elbow, wrist);
        newElbow = elbow;
        newWrist = wrist;

        if (!(upper > 1e-5f) || !(lower > 1e-5f))
            return Vector3.Distance(wrist, target);

        var direction = Direction(shoulder, wrist, target);
        var wanted = Vector3.Distance(target, shoulder);

        // The elbow sits on a circle around the shoulder-to-wrist line. Keep it on the side it is on now.
        side -= direction * Vector3.Dot(side, direction);
        if (side.LengthSquared() < 1e-10f)
            side = Side(shoulder, elbow, direction, out _);

        side = Vector3.Normalize(side);
        var distance = Place(shoulder, upper, lower, direction, wanted, side, out newElbow, out newWrist);
        return MathF.Abs(wanted - distance);
    }

    /// <summary>
    /// Where the elbow and the wrist of an arm go for a wrist <paramref name="wanted"/> away from the shoulder along
    /// <paramref name="direction"/> (unit length), the elbow on <paramref name="side"/> of that line (not along it). Returns
    /// how far out the wrist gets: never quite straight, never quite folded.
    /// </summary>
    public static float ElbowAt(Vector3 shoulder, float upper, float lower, Vector3 direction, float wanted, Vector3 side, out Vector3 elbow, out Vector3 wrist)
    {
        side -= direction * Vector3.Dot(side, direction);
        if (side.LengthSquared() < 1e-10f)
            side = Vector3.Cross(direction, Vector3.UnitX).LengthSquared() > 1e-4f ? Vector3.Cross(direction, Vector3.UnitX) : Vector3.Cross(direction, Vector3.UnitY);
        return Place(shoulder, upper, lower, direction, wanted, Vector3.Normalize(side), out elbow, out wrist);
    }

    /// <summary> As <see cref="ElbowAt"/>, with <paramref name="side"/> unit length and at a right angle to the line already. </summary>
    private static float Place(Vector3 shoulder, float upper, float lower, Vector3 direction, float wanted, Vector3 side, out Vector3 elbow, out Vector3 wrist)
    {
        var longest = (upper + lower) * AlmostStraight;
        var shortest = MathF.Abs(upper - lower) * AlmostFolded + 1e-4f;
        var distance = Math.Clamp(wanted, MathF.Min(shortest, longest), longest);
        var along = (upper * upper - lower * lower + distance * distance) / (2f * distance);
        var out2 = upper * upper - along * along;
        var outward = out2 > 0f ? MathF.Sqrt(out2) : 0f;
        elbow = shoulder + direction * along + side * outward;
        wrist = shoulder + direction * distance;
        return distance;
    }

    /// <summary> The unit direction from the shoulder to where the wrist should go. </summary>
    public static Vector3 Direction(Vector3 shoulder, Vector3 wrist, Vector3 target)
    {
        var toTarget = target - shoulder;
        var wanted = toTarget.Length();
        if (wanted > 1e-6f)
            return toTarget / wanted;

        // The target sits on the shoulder: keep pointing where the arm points now.
        var current = wrist - shoulder;
        return current.LengthSquared() > 1e-10f ? Vector3.Normalize(current) : Vector3.UnitY;
    }

    /// <summary>
    /// The side the elbow is on in the pose it came from: the unit direction from the shoulder-to-wrist line out
    /// to the elbow. <paramref name="clear"/> says how much that is worth, from 0 for an upper arm that points
    /// straight along the line, where the pose gives no side at all, to 1.
    /// </summary>
    public static Vector3 Side(Vector3 shoulder, Vector3 elbow, Vector3 direction, out float clear)
    {
        var side = elbow - shoulder;
        var upper = side.Length();
        side -= direction * Vector3.Dot(side, direction);
        clear = upper > 1e-5f ? Math.Clamp(side.Length() / upper, 0f, 1f) : 0f;
        if (side.LengthSquared() < 1e-10f)
        {
            // The arm points straight at the target: any side will do, down is what elbows usually do.
            side = -Vector3.UnitY - direction * Vector3.Dot(-Vector3.UnitY, direction);
            if (side.LengthSquared() < 1e-10f)
                side = Vector3.UnitX - direction * Vector3.Dot(Vector3.UnitX, direction);
        }

        return Vector3.Normalize(side);
    }
}
