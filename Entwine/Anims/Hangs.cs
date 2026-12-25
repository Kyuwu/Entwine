using System;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Anims;

/// <summary> What hangs on a body: a skirt that no movement says anything of lies on the thighs. For the floor there is <see cref="FloorChain"/>. </summary>
internal static class Hangs
{
    /// <summary> How far a panel of a skirt goes along with a thigh that moves away from under it, and how far the one at the side goes with any. </summary>
    private const float Leaves = 0.25f, Side = 0.6f;

    /// <summary> How a panel of a skirt is turned with the thigh under it, in the space of the body. <paramref name="thigh"/>: how far that is turned from where it is at rest. <paramref name="panel"/>:
    /// 1 for the one in front, -1 for the one behind, 0 for the one at the side. </summary>
    public static Quaternion OnThigh(Quaternion thigh, int panel)
    {
        // Without what the thigh turns about itself.
        var about = new Quaternion(0f, thigh.Y, 0f, thigh.W);
        var swing = about.LengthSquared() > 1e-6f ? Quaternion.Normalize(thigh * Quaternion.Conjugate(Quaternion.Normalize(about))) : thigh;
        var ahead = Vector3.Transform(-Vector3.UnitY, swing).Z;
        var share = panel == 0 ? Side : Leaves + (1f - Leaves) * DeformMath.SmoothStep(-0.2f, 0.2f, ahead * panel);
        return Quaternion.Slerp(Quaternion.Identity, swing, share);
    }

    /// <summary> Where a bone is that is given against the one it hangs on. </summary>
    public static Xform Under(in Xform above, in Xform local)
        => new(above.Pos + Vector3.Transform(local.Pos, above.Rot), Quaternion.Normalize(above.Rot * local.Rot), local.Scale);
}
