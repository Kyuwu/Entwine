using System;
using System.Numerics;

namespace Entwine.Anims;

/// <summary> The helper bones that keep an elbow and a wrist in shape. The game's own animations never move them freely: they follow from the bone they sit on, always the
/// same way (measured on 1,300 poses of its emotes), so they need not be sent, and on a clip that forgot them the arm looks better for it. </summary>
internal static class ArmHelpers
{
    /// <summary> n_hhiji: turned back by half of what the elbow (j_ude_b) bends, and larger the further that is. </summary>
    public static (Quaternion Turn, Vector3 Size) Elbow(Quaternion elbow)
    {
        if (elbow.W < 0f)
            elbow = -elbow;
        var axis = new Vector3(elbow.X, elbow.Y, elbow.Z);
        var bend = 2f * MathF.Atan2(axis.Length(), elbow.W);
        var half = axis.LengthSquared() > 1e-10f ? Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), -0.5f * bend) : Quaternion.Identity;
        return (half, new Vector3(1f, 0.930f + 0.3217f * bend, 0.969f + 0.1444f * bend));
    }

    /// <summary> n_hte: half of how far the hand (j_te) is turned round the arm, on top of how it is at rest. </summary>
    public static Quaternion Wrist(Quaternion hand, Quaternion rest)
    {
        var twist = 2f * MathF.Atan2(hand.X, hand.W);
        if (twist > MathF.PI)
            twist -= MathF.Tau;
        else if (twist < -MathF.PI)
            twist += MathF.Tau;
        return Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.5f * twist) * rest;
    }
}
