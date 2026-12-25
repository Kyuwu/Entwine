using System;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Anims;

/// <summary>
/// A chain of bones that hangs on a body, a tail or a panel of a skirt. Where it would go into the floor it lies on it, each bone on the next.
/// <para> A bone that points down has to go some way along the floor, and no rule for which way is without a leap somewhere: from straight down all ways are as near. So the way each one
/// lies is remembered. Where that would be quite another one all at once it stays, and goes there over the floor. </para>
/// Makes nothing new in a frame.
/// </summary>
internal sealed class FloorChain(int[] chain)
{
    /// <summary> How far above the floor the bones of what lies on it are, in metres. </summary>
    private const float OffFloor = 0.03f;

    /// <summary> How steeply they come out of it at the most, as a share of their length. </summary>
    private const float Rises = 0.3f;

    /// <summary> How near the floor a bone begins to give way, as a share of its length. One that came down on it upright would have to slide away at once, however slowly it came. </summary>
    private const float Gives = 0.15f;

    /// <summary> How far a bone goes on from there until it is drawn to the back of the body all it can be, as a share of its length. </summary>
    private const float Drawn = 0.35f;

    /// <summary> How fast the way of a bone may turn and still be how it moves and no leap, in radians a second; and how long it takes to go another way after one, in seconds. </summary>
    private const float Quick = 6f, Swings = 0.5f;

    // Of each bone: the way it had to go along the floor last, how far beside that way it was shown and how fast that changed, in radians, and whether it was at the floor.
    private readonly float[] ways = new float[chain.Length], beside = new float[chain.Length], speeds = new float[chain.Length];
    private readonly bool[] lay = new bool[chain.Length];
    private bool known;

    /// <summary> Nobody saw how it lay before. </summary>
    public void Forget() => known = false;

    /// <summary> Lays it on the floor. </summary>
    /// <param name="pose"> The pose, which has each bone against the one before; those that are not there are left out by <paramref name="here"/>. </param>
    /// <param name="on"> The bone the chain hangs on, in the space of the body, whose floor is at 0. </param>
    /// <param name="share"> How much of it, 0 to 1: so far up to the floor from where its lowest bone is, and it lies there just the same. </param>
    /// <param name="dt"> How long ago the last time was, in seconds. </param>
    public void Lay(Xform[] pose, bool[] here, Xform on, float share, float dt)
    {
        if (!here[chain[0]] || !(share > 0f))
        {
            known = false;
            return;
        }

        var floor = share < 1f ? OffFloor + (1f - share) * (Lowest(pose, here, on) - OffFloor) : OffFloor;
        var back = Vector3.Transform(-Vector3.UnitZ, on.Rot) with { Y = 0f };
        var at = Hangs.Under(on, pose[chain[0]]);
        for (var k = 0; k + 1 < chain.Length && here[chain[k + 1]]; k++)
        {
            var own = Vector3.Transform(pose[chain[k + 1]].Pos, at.Rot);
            var length = own.Length();
            if (length > 1e-4f)
            {
                own /= length;
                var turned = Quaternion.Normalize(DeformMath.FromToExact(own, Along(k, own, (floor - at.Pos.Y) / length, back, share, dt)) * at.Rot);
                pose[chain[k]].Rot = Quaternion.Normalize(pose[chain[k]].Rot * Quaternion.Conjugate(at.Rot) * turned);
                at.Rot = turned;
            }

            at = Hangs.Under(at, pose[chain[k + 1]]);
        }

        known = true;
    }

    /// <summary> How high the lowest of its bones is, or the floor when none is under it. The first one is not looked at: nothing here moves that. </summary>
    private float Lowest(Xform[] pose, bool[] here, Xform on)
    {
        var low = OffFloor;
        var at = Hangs.Under(on, pose[chain[0]]);
        for (var k = 1; k < chain.Length && here[chain[k]]; k++)
        {
            at = Hangs.Under(at, pose[chain[k]]);
            low = MathF.Min(low, at.Pos.Y);
        }

        return low;
    }

    /// <summary> Which way a bone goes that would go <paramref name="own"/>. <paramref name="floor"/> is how high the floor is from where the bone begins, as a share of its length. </summary>
    private Vector3 Along(int k, Vector3 own, float floor, Vector3 back, float share, float dt)
    {
        // One that begins in the floor comes out of it bit by bit.
        var low = Math.Clamp(MathF.Min(floor, Rises), -1f, 1f);
        var gives = MathF.Max(Gives * share, 1e-4f);
        var near = low - own.Y + gives;

        // Along the floor the way it goes already, and the steeper and deeper it goes down the more to the back of the body: what sways there a little would go round on the floor by a lot.
        var flat = own with { Y = 0f };
        var to = near > 0f ? flat + DeformMath.SmoothStep(0f, Drawn, near) * (0.02f + 0.5f * (1f - flat.Length())) * back : flat;
        var clear = to.Length();
        var way = clear > 1e-4f ? MathF.Atan2(to.X, to.Z) : ways[k];
        if (known)
        {
            // How it moves it goes along with at once. A leap is made up for, and that goes to nothing: slower where one way is hardly better than another, sooner where the floor goes.
            var went = Shorter(way - ways[k]);
            var pace = Quick * dt;
            if (near > 0f || lay[k])
                beside[k] = Shorter(beside[k] - went * (went * went / (went * went + pace * pace + 1e-12f)));
            beside[k] = DeformMath.Ease(beside[k], 0f, ref speeds[k], dt * MathF.Min(clear / 0.1f, 1f), Swings * share);
        }
        else
        {
            (beside[k], speeds[k]) = (0f, 0f);
        }

        (ways[k], lay[k]) = (way, near > 0f);
        if (near <= 0f && MathF.Abs(beside[k]) < 1e-4f)
            return own;

        // From as high as it goes by itself over to as high as it has to be.
        var up = near >= 2f * gives ? low : near > 0f ? own.Y + near * near / (4f * gives) : own.Y;
        var (sin, cos) = MathF.SinCos(way + beside[k]);
        return new Vector3(sin, 0f, cos) * MathF.Sqrt(MathF.Max(1f - up * up, 0f)) + Vector3.UnitY * up;
    }

    /// <summary> The same way round, by half a round at the most. </summary>
    private static float Shorter(float angle) => angle - MathF.Tau * MathF.Round(angle / MathF.Tau);
}
